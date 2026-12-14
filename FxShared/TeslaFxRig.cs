using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.ModShared
{
    /// <summary>
    /// 特效台架：场景根、材质、ribbon 元素/面片工厂、相机取用与像素尺寸；每帧画什么由 TeslaFxPainter 决定。
    /// ribbon 顶点是世界坐标，所以元素全部挂在与模型无父子关系的场景根下（挂模型下会被二次变换）；
    /// 只有包住模型表面的闪白壳挂在模型下。
    /// </summary>
    public sealed class TeslaFxRig
    {
        public const float CoreRatio = 0.38f;     // 亮芯宽=蓝带宽×此比例
        public const float GlowRatio = 2.4f;      // 辉光宽=蓝带宽×此比例
        private const float MinBandPx = 4f;       // 蓝带在屏幕上的最小宽度（像素）

        private static Camera _cam, _camForTransform;
        private static Transform _camTransform;
        private static float _nextCamRefresh = -1f;
        private static Camera _camOverride;
        private static int _camFrame = -1;
        private static bool _camValid;
        private static Vector3 _camPos;
        private static Quaternion _camRot = Quaternion.identity;
        private static bool _camOrtho, _camCanCull;
        private static float _camPixelFactor;
        private static Matrix4x4 _camVP;
        public static Func<Camera> CameraProvider;

        private static Material _sharedBandSrc, _sharedCoreSrc, _sharedGlowSrc;
        private static Material _sharedBand, _sharedArcBand, _sharedCore, _sharedArcCore;
        private static readonly Material[] _sharedIdleGlows = new Material[8];
        private static readonly Color FixedGlowColor = new Color(0.45f, 0.45f, 1f, 1f);

        /// <summary>一条三层闪电：蓝带 + 亮芯（+可选辉光），各一个 MeshFilter 与固定复用 Mesh，共用同一折线。</summary>
        public sealed class Elem
        {
            public readonly MeshFilter Band, Core, Glow;   // Glow=null：这条不带辉光
            public readonly Mesh BandMesh, CoreMesh, GlowMesh;
            public readonly Material GlowMat;
            public readonly GameObject BandGo, CoreGo, GlowGo;
            internal float LastGlow = -1f;
            private bool _active = true, _glowActive = true;

            internal Elem(TeslaFxRig rig, string name, Material band, Material core, Material glowMat, bool fireGroup)
            {
                BandMesh = rig.OwnMesh(name + "Band");
                CoreMesh = rig.OwnMesh(name + "Core");
                Band = rig.Ribbon(name + "Band", BandMesh, band, fireGroup, out BandGo);
                Core = rig.Ribbon(name + "Core", CoreMesh, core, fireGroup, out CoreGo);
                GlowMat = glowMat;
                if (glowMat != null)
                {
                    GlowMesh = rig.OwnMesh(name + "Glow");
                    Glow = rig.Ribbon(name + "Glow", GlowMesh, glowMat, fireGroup, out GlowGo);
                }
            }

            public void SetActive(bool on, bool glowOn)
            {
                if (on != _active)
                {
                    _active = on;
                    if (BandGo != null) BandGo.SetActive(on);
                    if (CoreGo != null) CoreGo.SetActive(on);
                }
                var gOn = on && glowOn;
                if (GlowGo != null && gOn != _glowActive)
                {
                    _glowActive = gOn;
                    GlowGo.SetActive(gOn);
                }
            }

            public void Clear() => SetActive(false, false);
        }

        public readonly Transform Model;
        public readonly Color BandColor, GlowColor;
        public readonly Material Band, ArcBand, Core, ArcCore;
        public Material Hit { get; private set; }
        public Material Halo { get; private set; }
        public Material BallFlash { get; private set; }
        public Material BodyFlash { get; private set; }

        private readonly GameObject _root;
        private GameObject _fireRoot;
        private bool _fireActive, _fireReady;
        private bool _rootActive = true;
        private readonly Material _glowSrc, _discSrc;
        private readonly List<Material> _owned = new List<Material>();
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        private readonly List<GameObject> _shells = new List<GameObject>();

        public Material GlowSrc => _glowSrc;

        /// <param name="model">线圈模型根（决定锚点/缩放）。</param>
        /// <param name="band">bundle 的 Fx_BoltBlue（蓝带，普通混合）。</param>
        /// <param name="core">bundle 的 Fx_BoltCore（加色亮芯）。</param>
        /// <param name="glow">bundle 的 Fx_BoltGlow（加色辉光，每条弧各克隆一份以便单独调透明度）。</param>
        /// <param name="disc">bundle 的 Fx_Disc（加色面片，顶点色衰减）。</param>
        public TeslaFxRig(Transform model, Material band, Material core, Material glow, Material disc)
        {
            Model = model;
            _root = new GameObject("TeslaFx");
            _root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _root.transform.localScale = Vector3.one;

            if (band == null || core == null || glow == null || disc == null)
                throw new ArgumentNullException("material");

            if (_sharedBand == null || _sharedArcBand == null || _sharedBandSrc != band)
            {
                _sharedBandSrc = band;
                _sharedBand = new Material(band) { renderQueue = 3000 };
                var bc = _sharedBand.GetColor("_Color");
                bc.a = 0.92f;
                _sharedBand.SetColor("_Color", bc);
                _sharedArcBand = new Material(band) { renderQueue = 3000 };
                _sharedArcBand.SetColor("_Color", new Color(0.40f, 0.40f, 1f, 0.92f));
            }
            if (_sharedCore == null || _sharedArcCore == null || _sharedCoreSrc != core)
            {
                _sharedCoreSrc = core;
                _sharedCore = new Material(core) { renderQueue = 3001 };
                _sharedCore.SetColor("_Color", Color.white);
                _sharedArcCore = new Material(core) { renderQueue = 3001 };
                _sharedArcCore.SetColor("_Color", new Color(0.62f, 0.62f, 1f, 1f));
            }

            // 闪电：蓝带 + 白芯；待机弧：RA2 原版蓝紫明暗
            Band = _sharedBand;
            BandColor = Band.GetColor("_Color");
            Core = _sharedCore;
            ArcBand = _sharedArcBand;
            ArcCore = _sharedArcCore;
            GlowColor = FixedGlowColor;
            _glowSrc = glow;
            _discSrc = disc;
        }

        public void EnsureFireReady()
        {
            if (_fireReady) return;
            _fireReady = true;
            _fireRoot = new GameObject("Fire");
            _fireRoot.transform.SetParent(_root.transform, false);
            _fireRoot.SetActive(_fireActive);
            Hit = Own(_discSrc, 3002);
            Hit.SetInt("_ZTest", 8);              // Always：命中闪光盖在躯干上（闪白壳保持默认 LEqual，被前方红板正常遮挡）
            Halo = Own(_discSrc, 2999);
            BallFlash = Own(_discSrc, 3001);
            BodyFlash = Own(_discSrc, 3001);
        }

        public void SetRootActive(bool active)
        {
            if (active == _rootActive) return;
            _rootActive = active;
            if (_root != null) _root.SetActive(active);
        }

        public void SetFireActive(bool active)
        {
            if (active == _fireActive) return;
            _fireActive = active;
            if (_fireRoot != null) _fireRoot.SetActive(active);
        }

        /// <summary>新建一条闪电元素。glow=true 时自带一份辉光材质克隆（队列 2998：先画，蓝带/亮芯叠在上面）。</summary>
        public Elem NewElem(string name, Material band, Material core, bool glow, bool fireGroup = false)
        {
            if (!glow) return new Elem(this, name, band, core, null, fireGroup);
            return new Elem(this, name, band, core, NewOwnedGlow(1f), fireGroup);
        }

        /// <summary>新建闪电元素并直接使用指定辉光材质（共享或每塔私有）。</summary>
        public Elem NewElemWithMat(string name, Material band, Material core, Material glowMat, bool fireGroup = false) =>
            new Elem(this, name, band, core, glowMat, fireGroup);

        /// <summary>静态共享固定透明度待机弧辉光材质（按 slot 缓存，切场景或源材质变更自动重建）。</summary>
        public static Material SharedIdleGlow(Material src, int slot, float alpha)
        {
            if (src == null) throw new ArgumentNullException("material");
            if (_sharedGlowSrc != src)
            {
                _sharedGlowSrc = src;
                for (var i = 0; i < _sharedIdleGlows.Length; i++) _sharedIdleGlows[i] = null;
            }
            var m = _sharedIdleGlows[slot];
            if (m == null)
            {
                m = new Material(src) { renderQueue = 2998 };
                var c = FixedGlowColor;
                c.a = alpha;
                m.SetColor("_Color", c);
                _sharedIdleGlows[slot] = m;
            }
            return m;
        }

        /// <summary>新建本塔私有的可调透明度辉光材质（随本台架 Dispose 销毁）。</summary>
        public Material NewOwnedGlow(float alpha)
        {
            var g = Own(_glowSrc, 2998);
            var c = GlowColor;
            c.a = alpha;
            g.SetColor("_Color", c);
            return g;
        }

        /// <summary>挂在场景根下的面片（命中闪光/球体辉光），默认隐藏，位置朝向由绘制器每帧设。</summary>
        public MeshRenderer NewDisc(string name, Mesh mesh, Material mat, bool fireGroup = false)
        {
            if (fireGroup && _fireRoot == null) EnsureFireReady();
            var go = new GameObject(name);
            go.transform.SetParent((fireGroup ? _fireRoot : _root).transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            NoShadow(mr);
            go.SetActive(false);
            return mr;
        }

        /// <summary>包住模型某部件的壳（闪白），挂在模型下随其变换。</summary>
        public MeshRenderer NewShell(string name, Mesh mesh, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Model, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            NoShadow(mr);
            _shells.Add(go);
            return mr;
        }

        /// <summary>局部线宽 → 世界线宽：随模型缩放，但屏幕上不低于 MinBandPx 像素（拉远视角时不至于细成噪点）。</summary>
        public float Width(float local)
        {
            var at = Model.TransformPoint(new Vector3(0f, TeslaFxGeo.RingY, 0f));
            return Mathf.Max(local * Model.lossyScale.y, MinBandPx * PixelSize(at));
        }

        /// <summary>相机在模型局部坐标的方位角（x-z 平面）：待机弧的锚点相对它取，任何机位都落在环组轮廓两侧。</summary>
        public float CameraAzimuth()
        {
            var l = Model.InverseTransformPoint(CamPos());
            return Mathf.Atan2(l.z, l.x);
        }

        public List<Vector3> ToWorld(List<Vector3> local)
        {
            for (var i = 0; i < local.Count; i++) local[i] = Model.TransformPoint(local[i]);
            return local;
        }

        /// <summary>离线自测指定渲染相机（运行时不设=自动取游戏主相机）。</summary>
        public static void SetCameraOverride(Camera cam)
        {
            _camOverride = cam;
            _cam = cam;
            _camForTransform = cam;
            _camTransform = cam != null ? cam.transform : null;
            _camFrame = -1;
            _camValid = false;
            _nextCamRefresh = -1f;
        }

        private static void EnsureCameraSnapshot()
        {
            var frame = Time.frameCount;
            if (_camOverride == null && _camValid && _camFrame == frame) return;
            var cam = ActiveCamera();
            if (cam == null)
            {
                _camValid = false;
                _camPos = Vector3.up * 20f + Vector3.forward * 20f;
                _camRot = Quaternion.identity;
                return;
            }
            if (_camTransform == null || !ReferenceEquals(_camForTransform, cam))
            {
                _camForTransform = cam;
                _camTransform = cam.transform;
            }
            _camPos = _camTransform.position;
            _camRot = _camTransform.rotation;
            _camVP = cam.projectionMatrix * cam.worldToCameraMatrix;
            _camCanCull = cam.targetTexture == null && (cam.cullingMask & ~(1 << 5)) != 0;
            var h = cam.pixelHeight > 0 ? cam.pixelHeight : 2160;
            _camOrtho = cam.orthographic;
            _camPixelFactor = _camOrtho
                ? (cam.orthographicSize * 2f / h)
                : (2f * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f) / h);
            _camFrame = frame;
            _camValid = true;
        }

        /// <summary>ribbon 的侧向、面片朝向靠它；拿不到相机时侧向会错，所以不依赖 Camera.main（游戏主相机未打 MainCamera 标签）。</summary>
        public static Vector3 CamPos()
        {
            EnsureCameraSnapshot();
            return _camPos;
        }

        public static Quaternion CamRot()
        {
            EnsureCameraSnapshot();
            return _camRot;
        }

        /// <summary>世界坐标是否在当前主相机视锥内（外扩 margin 防边缘闪烁）；无相机、非 3D 主相机或覆盖相机时按可见处理。</summary>
        public static bool IsInView(Vector3 worldPos, float margin = 0.35f)
        {
            if (_camOverride != null) return true;
            EnsureCameraSnapshot();
            if (!_camValid || !_camCanCull) return true;
            var m = _camVP;
            var cw = m.m30 * worldPos.x + m.m31 * worldPos.y + m.m32 * worldPos.z + m.m33;
            if (cw <= 1e-4f) return false;
            var invW = 1f / cw;
            var nx = (m.m00 * worldPos.x + m.m01 * worldPos.y + m.m02 * worldPos.z + m.m03) * invW;
            var ny = (m.m10 * worldPos.x + m.m11 * worldPos.y + m.m12 * worldPos.z + m.m13) * invW;
            var nz = (m.m20 * worldPos.x + m.m21 * worldPos.y + m.m22 * worldPos.z + m.m23) * invW;
            var lim = 1f + margin;
            return nx >= -lim && nx <= lim && ny >= -lim && ny <= lim && nz >= -1.2f && nz <= 1.2f;
        }

        /// <summary>取相机：自测覆盖 → 宿主提供的 3D 主相机 → Camera.main → 启用的 3D Game 相机（排除 UI 与 RenderTexture），1s 缓存。</summary>
        public static Camera ActiveCamera()
        {
            if (_camOverride != null) return _camOverride;
            var now = Time.unscaledTime;
            if (_cam != null && _cam.isActiveAndEnabled && now < _nextCamRefresh) return _cam;
            _nextCamRefresh = now + 1f;
            _cam = null;
            if (CameraProvider != null)
            {
                try
                {
                    var provided = CameraProvider();
                    if (provided != null && provided.isActiveAndEnabled)
                    {
                        _cam = provided;
                        return _cam;
                    }
                }
                catch { }
            }
            var main = Camera.main;
            if (main != null && main.isActiveAndEnabled && main.targetTexture == null)
            {
                _cam = main;
                return _cam;
            }
            var cams = Camera.allCameras;
            Camera any = null;
            for (var i = 0; i < cams.Length; i++)
            {
                var c = cams[i];
                if (c == null || !c.isActiveAndEnabled) continue;
                if (any == null) any = c;
                if (c.cameraType != CameraType.Game || c.targetTexture != null) continue;
                if ((c.cullingMask & ~(1 << 5)) == 0) continue;
                if (_cam == null || c.depth < _cam.depth) _cam = c;
            }
            if (_cam == null) _cam = any;
            return _cam;
        }

        public void Dispose()
        {
            Destroy(_root);
            foreach (var go in _shells) if (go != null) Destroy(go);
            _shells.Clear();
            foreach (var m in _owned) if (m != null) Destroy(m);
            _owned.Clear();
            foreach (var m in _ownedMeshes) if (m != null) Destroy(m);
            _ownedMeshes.Clear();
        }

        /// <summary>at 处一个屏幕像素对应的世界尺寸（透视按距离，正交按 orthographicSize）。internal：光棱塔台架复用。</summary>
        internal static float PixelSize(Vector3 at)
        {
            EnsureCameraSnapshot();
            if (!_camValid) return 1f / 236f;             // 无相机：按实机标定的 4K 像素密度兜底
            if (_camOrtho) return _camPixelFactor;
            return Vector3.Distance(_camPos, at) * _camPixelFactor;
        }

        private Mesh OwnMesh(string name)
        {
            var m = new Mesh { name = name };
            m.MarkDynamic();
            _ownedMeshes.Add(m);
            return m;
        }

        private MeshFilter Ribbon(string name, Mesh mesh, Material mat, bool fireGroup, out GameObject go)
        {
            if (fireGroup && _fireRoot == null) EnsureFireReady();
            go = new GameObject(name);
            go.transform.SetParent((fireGroup ? _fireRoot : _root).transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            NoShadow(mr);
            return mf;
        }

        private Material Own(Material src, int queue)
        {
            if (src == null) throw new ArgumentNullException("material");
            var m = new Material(src) { renderQueue = queue };
            _owned.Add(m);
            return m;
        }

        private static void NoShadow(MeshRenderer mr)
        {
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static void Destroy(Object o)
        {
            if (o == null) return;
#if UNITY_EDITOR
            Object.DestroyImmediate(o);
#else
            Object.Destroy(o);
#endif
        }
    }
}
