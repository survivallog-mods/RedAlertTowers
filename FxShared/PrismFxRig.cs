using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.ModShared
{
    /// <summary>
    /// 光棱塔特效台架：场景根、材质克隆、三层 ribbon 元素 / 单层 ribbon / 面片 / 圆环工厂、像素宽度换算、玻璃材质索引。
    /// ribbon 顶点是世界坐标，元素全部挂在与模型无父子关系的场景根下（挂模型下会被二次变换）。
    /// 网格对象一次性创建、每帧原地重填（线圈版每帧 new Mesh，这里不重蹈）。
    /// </summary>
    public sealed class PrismFxRig
    {
        public readonly Transform Model;
        public readonly float GlassAlpha;

        private readonly GameObject _root, _fireRoot;
        private bool _fireActive;
        private readonly List<Material> _owned = new List<Material>();
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        private readonly List<Material> _glass = new List<Material>();
        private readonly Material _coreSrc, _glowSrc, _ringSrc;

        private static Material _sharedCoreSrc, _sharedCoreMat;
        private static Material _sharedSupportSrc, _sharedSupportMat;
        private static Material _sharedPillarGlowSrc, _sharedPillarGlow, _sharedPillarMid;
        private static Material _sharedPillarCoreSrc, _sharedPillarCore;
        private static Material _sharedMirrorSrc, _sharedMirrorGlow;
        private static int _breathFrame = -1;
        private static float _breathT = -999f, _breathAlert = -1f;
        private static Material _breathGlassRef, _breathPillarRef;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color FixedCoreColor = new Color(0.984f, 0.898f, 1f, 1f);
        private static readonly Color FixedSupportColor = new Color(0.784f, 0.627f, 0.941f, 0.85f);

        /// <summary>模型下 PillarGlass / MirrorGlass 节点的材质（多塔共享时由静默循环统一刷新 _BaseColor，保持 URP 合批）。</summary>
        public IReadOnlyList<Material> Glass => _glass;

        /// <param name="model">光棱塔模型根（决定锚点 / 缩放）。</param>
        /// <param name="core">bundle 的 Fx_PrismCore（EG/BoltRibbon，白芯）。</param>
        /// <param name="glow">bundle 的 Fx_PrismGlow（EG/BoltRibbon，中带与辉光各克隆一份改色）。</param>
        /// <param name="ring">bundle 的 Fx_PrismRing（EG/UnlitAdditive，面片 / 圆环）。</param>
        public PrismFxRig(Transform model, Material core, Material glow, Material ring)
        {
            Model = model;
            _coreSrc = core;
            _glowSrc = glow;
            _ringSrc = ring;
            GlassAlpha = 0.55f;
            _root = new GameObject("PrismFx");
            _root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _root.transform.localScale = Vector3.one;
            _fireRoot = new GameObject("Fire");
            _fireRoot.transform.SetParent(_root.transform, false);
            _fireRoot.SetActive(false);
            if (model == null) return;
            var rs = model.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null) continue;
                var n = r.gameObject.name;
                if (n != "PillarGlass" && n != "MirrorGlass") continue;
                var m = r.sharedMaterial;
                if (m != null && !_glass.Contains(m))
                {
                    _glass.Add(m);
                    if (m.HasProperty("_BaseColor")) GlassAlpha = m.GetColor("_BaseColor").a;
                }
            }
        }

        public void SetFireActive(bool active)
        {
            if (active == _fireActive) return;
            _fireActive = active;
            if (_fireRoot != null) _fireRoot.SetActive(active);
        }

        public Material SharedCoreMat()
        {
            if (_coreSrc == null) throw new ArgumentNullException("material");
            if (_sharedCoreMat == null || _sharedCoreSrc != _coreSrc)
            {
                _sharedCoreSrc = _coreSrc;
                _sharedCoreMat = new Material(_coreSrc) { renderQueue = 3000 };
                _sharedCoreMat.SetColor("_Color", FixedCoreColor);
            }
            return _sharedCoreMat;
        }

        public Material SharedSupportMat()
        {
            if (_glowSrc == null) throw new ArgumentNullException("material");
            if (_sharedSupportMat == null || _sharedSupportSrc != _glowSrc)
            {
                _sharedSupportSrc = _glowSrc;
                _sharedSupportMat = new Material(_glowSrc) { renderQueue = 3000 };
                _sharedSupportMat.SetColor("_Color", FixedSupportColor);
            }
            return _sharedSupportMat;
        }

        public Material SharedPillarGlowMat()
        {
            if (_glowSrc == null) throw new ArgumentNullException("material");
            if (_sharedPillarGlow == null || _sharedPillarMid == null || _sharedPillarGlowSrc != _glowSrc)
            {
                _sharedPillarGlowSrc = _glowSrc;
                _sharedPillarGlow = new Material(_glowSrc) { renderQueue = 2998 };
                _sharedPillarMid = new Material(_glowSrc) { renderQueue = 2999 };
            }
            return _sharedPillarGlow;
        }

        public Material SharedPillarMidMat()
        {
            SharedPillarGlowMat();
            return _sharedPillarMid;
        }

        public Material SharedPillarCoreMat()
        {
            if (_coreSrc == null) throw new ArgumentNullException("material");
            if (_sharedPillarCore == null || _sharedPillarCoreSrc != _coreSrc)
            {
                _sharedPillarCoreSrc = _coreSrc;
                _sharedPillarCore = new Material(_coreSrc) { renderQueue = 3000 };
                _sharedPillarCore.SetColor(ColorId, FixedCoreColor);
            }
            return _sharedPillarCore;
        }

        public Material SharedMirrorGlowMat()
        {
            if (_ringSrc == null) throw new ArgumentNullException("material");
            if (_sharedMirrorGlow == null || _sharedMirrorSrc != _ringSrc)
            {
                _sharedMirrorSrc = _ringSrc;
                _sharedMirrorGlow = new Material(_ringSrc) { renderQueue = 3001 };
            }
            return _sharedMirrorGlow;
        }

        public static void UpdateSharedBreathColors(IReadOnlyList<Material> glass, float glassAlpha,
            float t, float alert, Color glowBase, Color midBase, Color coreBase)
        {
            var frame = Time.frameCount;
            var g0 = glass != null && glass.Count > 0 ? glass[0] : null;
            if (frame == _breathFrame
                && Mathf.Abs(t - _breathT) < 1e-3f
                && Mathf.Abs(alert - _breathAlert) < 1e-3f
                && _sharedPillarGlow != null && _sharedPillarGlow == _breathPillarRef
                && g0 == _breathGlassRef)
                return;

            _breathFrame = frame;
            _breathT = t;
            _breathAlert = alert;
            _breathPillarRef = _sharedPillarGlow;
            _breathGlassRef = g0;

            var s = 0.5f * (1f - Mathf.Sin(Mathf.PI * t));
            var depth = 1f + 0.5f * alert;
            var k = 1f - 0.2f * s * depth;
            var a = Mathf.Clamp(0.85f - 0.6f * s * depth, 0.05f, 0.9f);
            var fade = a / glowBase.a;
            var mirrorA = Mathf.Clamp(0.38f - 0.28f * s * depth, 0.04f, 0.5f);

            if (glass != null)
            {
                var bc = new Color(k, k, k, glassAlpha);
                for (var i = 0; i < glass.Count; i++)
                {
                    var gm = glass[i];
                    if (gm != null) gm.SetColor(BaseColorId, bc);
                }
            }
            if (_sharedPillarGlow != null)
                _sharedPillarGlow.SetColor(ColorId, new Color(glowBase.r, glowBase.g, glowBase.b, Mathf.Min(1f, glowBase.a * fade)));
            if (_sharedPillarMid != null)
                _sharedPillarMid.SetColor(ColorId, new Color(midBase.r, midBase.g, midBase.b, Mathf.Min(1f, midBase.a * fade)));
            if (_sharedPillarCore != null)
                _sharedPillarCore.SetColor(ColorId, new Color(coreBase.r, coreBase.g, coreBase.b, a));
            if (_sharedMirrorGlow != null)
                _sharedMirrorGlow.SetColor(ColorId, new Color(glowBase.r, glowBase.g, glowBase.b, mirrorA));
        }

        public Material OwnGlow(int queue, Color color) => Own(_glowSrc, queue, color);

        public Material OwnRing(int queue, Color color, bool overlay = false)
        {
            var mat = Own(_ringSrc, queue, color);
            if (overlay) mat.SetInt("_ZTest", 8);
            return mat;
        }

        /// <summary>三层 ribbon 元素：辉光 / 中带 / 核心，各持自己的材质克隆（同帧不同透明度要各一份）。</summary>
        public Elem NewElem(string name, Color glowColor, Color midColor, Color coreColor, bool fireGroup = false) =>
            NewElemWithMats(name, Own(_glowSrc, 2998, glowColor), Own(_glowSrc, 2999, midColor), Own(_coreSrc, 3000, coreColor), fireGroup);

        /// <summary>三层 ribbon 元素：复用调用方传入的材质（全局静态共享或同塔共用）。</summary>
        public Elem NewElemWithMats(string name, Material glowMat, Material midMat, Material coreMat, bool fireGroup = false)
        {
            var e = new Elem();
            e.GlowMat = glowMat;
            e.MidMat = midMat;
            e.CoreMat = coreMat;
            e.GlowMesh = OwnMesh(name + "Glow");
            e.MidMesh = OwnMesh(name + "Mid");
            e.CoreMesh = OwnMesh(name + "Core");
            e.Glow = Ribbon(name + "Glow", e.GlowMesh, e.GlowMat, fireGroup, out e.GlowGo);
            e.Mid = Ribbon(name + "Mid", e.MidMesh, e.MidMat, fireGroup, out e.MidGo);
            e.Core = Ribbon(name + "Core", e.CoreMesh, e.CoreMat, fireGroup, out e.CoreGo);
            return e;
        }

        /// <summary>单层 ribbon（支援光束）。网格随元素创建，调用方用 TeslaFxGeo.Ribbon 原地重填。</summary>
        public MeshFilter NewRibbon(string name, Color color, bool fireGroup = false) =>
            NewRibbon(name, Own(_glowSrc, 3000, color), fireGroup);

        /// <summary>单层 ribbon（共用传入材质）。</summary>
        public MeshFilter NewRibbon(string name, Material mat, bool fireGroup = false) =>
            Ribbon(name, OwnMesh(name), mat, fireGroup, out _);

        /// <summary>挂在场景根下的面片（闪白）或圆环（冲击光波），默认隐藏，位置朝向由绘制器每帧设。
        /// overlay=true（命中闪光）：ZTest Always，盖在躯干上——闪光落在躯干中心，默认深度测试会被身体挡住。</summary>
        public MeshRenderer NewDisc(string name, Mesh mesh, Color color, bool overlay = false, bool fireGroup = false) =>
            NewDiscWithMat(name, mesh, OwnRing(overlay ? 3002 : 3001, color, overlay), fireGroup);

        /// <summary>面片（共用传入材质）。</summary>
        public MeshRenderer NewDiscWithMat(string name, Mesh mesh, Material mat, bool fireGroup = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent((fireGroup ? _fireRoot : _root).transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            NoShadow(mr);
            go.SetActive(false);
            return mr;
        }

        /// <summary>局部宽度 → 世界宽度：随模型缩放，但屏幕上不低于 minPx 像素（拉远视角时不至于细成噪点）。
        /// 像素密度按镜组高度处取。</summary>
        public float Width(float local, float minPx)
        {
            if (Model == null) return Mathf.Max(local, minPx / 236f);
            var at = Model.TransformPoint(new Vector3(0f, PrismFxGeo.MirrorY, 0f));
            return Mathf.Max(local * Model.lossyScale.y, minPx * TeslaFxRig.PixelSize(at));
        }

        /// <summary>世界位置处一个屏幕像素对应的世界尺寸。</summary>
        public float PixelSizeAt(Vector3 world) => TeslaFxRig.PixelSize(world);

        public void Dispose()
        {
            Destroy(_root);
            foreach (var m in _owned) if (m != null) Destroy(m);
            _owned.Clear();
            foreach (var m in _ownedMeshes) if (m != null) Destroy(m);
            _ownedMeshes.Clear();
            _glass.Clear();
        }

        public sealed class Elem
        {
            public MeshFilter Glow, Mid, Core;
            public GameObject GlowGo, MidGo, CoreGo;
            public Mesh GlowMesh, MidMesh, CoreMesh;
            public Material GlowMat, MidMat, CoreMat;
            private bool _active = true;

            public void SetActive(bool on)
            {
                if (on == _active) return;
                _active = on;
                if (GlowGo != null) GlowGo.SetActive(on);
                if (MidGo != null) MidGo.SetActive(on);
                if (CoreGo != null) CoreGo.SetActive(on);
            }

            /// <summary>失活三层物体（保留网格顶点数供下次同点数原地复用）。</summary>
            public void Clear() => SetActive(false);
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
            go = new GameObject(name);
            go.transform.SetParent((fireGroup ? _fireRoot : _root).transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            NoShadow(mr);
            return mf;
        }

        private Material Own(Material src, int queue, Color color)
        {
            if (src == null) throw new ArgumentNullException("material");
            var m = new Material(src) { renderQueue = queue };
            m.SetColor("_Color", color);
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
