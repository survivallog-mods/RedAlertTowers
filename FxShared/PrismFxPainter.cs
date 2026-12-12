using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurvivalLog.ModShared
{
    /// <summary>
    /// 光棱塔特效绘制器（mod 运行时与 Unity 离线自测共用同一份源码；改外观先过 EGPrismSelfTest 出图自审）。
    /// 待机（Breathe）：能量柱辉光 + 镜面辉光片 2 s 周期呼吸（additive 自发光——暗玻璃上只改反照率看不出变化，实机证实），
    /// 玻璃材质 _BaseColor 同步呼吸。开火（DrawFire，phase = 0.5 s 归一）：
    /// 0~0.16 充能（竖直细光束自底座升到出射点 + 塔顶闪白）→ 0.16~0.70 主光束（三层直线、随支援数增粗）+ 支援光束
    ///（各支援塔镜组 → 主塔镜组，主光束宽度 ×(1+0.15N)、亮度 +8%/档）+ 命中闪白 → 支援 ≥2 时冲击光波（贴地、外缘半径
    /// 0.35 s 由 0.2 格扩到判定半径（PrismFxGeo.DiffusionRadius））与散射光束
    ///（命中点 → 每个扩散目标）→ 0.70~1.0 收束（核心先收、辉光淡出）。
    /// 主塔统一画全部元素；锚点（出射点 / 支援起点高度）在本类内按模型变换算，调用方只给世界坐标的逻辑位。
    /// </summary>
    public sealed class PrismFxPainter
    {
        private const float ChargeEnd = 0.16f;     // 0.08 s / 0.5 s
        private const float MainEnd = 0.70f;       // (0.08+0.27) s / 0.5 s
        private const float WaveSpan = 0.70f;      // 0.35 s / 0.5 s
        private const float ScatterSpan = 0.24f;   // 0.12 s / 0.5 s

        private static readonly Color GlowColor = new Color(0.847f, 0.753f, 0.941f, 0.45f);    // #D8C0F0
        private static readonly Color MidColor = new Color(0.910f, 0.816f, 1f, 0.85f);        // #E8D0FF
        private static readonly Color CoreColor = new Color(0.984f, 0.898f, 1f, 1f);          // #FBE5FF
        private static readonly Color SupportColor = new Color(0.784f, 0.627f, 0.941f, 0.85f); // #C8A0F0
        private static readonly Color WaveColor = new Color(0.847f, 0.753f, 0.941f, 0.7f);    // #D8C0F0
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly PrismFxRig _rig;
        private readonly PrismFxRig.Elem _main, _charge, _pillar;
        private readonly PrismFxRig.Elem[] _scatter = new PrismFxRig.Elem[PrismFxGeo.MaxSupport];
        private readonly MeshFilter[] _support = new MeshFilter[PrismFxGeo.MaxSupport];
        private readonly GameObject[] _supportGos = new GameObject[PrismFxGeo.MaxSupport];
        private readonly bool[] _supportActive = new bool[PrismFxGeo.MaxSupport];
        private readonly MeshRenderer _topFlash, _hitFlash, _wave, _mirrorGlow;
        private readonly GameObject _topFlashGo, _hitFlashGo, _waveGo, _mirrorGlowGo;
        private readonly Transform _topFlashTr, _hitFlashTr, _waveTr, _mirrorGlowTr;
        private readonly MeshRenderer[] _scatterFlash = new MeshRenderer[PrismFxGeo.MaxSupport];
        private readonly GameObject[] _scatterFlashGos = new GameObject[PrismFxGeo.MaxSupport];
        private readonly Transform[] _scatterFlashTrs = new Transform[PrismFxGeo.MaxSupport];
        private readonly bool[] _scatterFlashActive = new bool[PrismFxGeo.MaxSupport];
        private readonly Material _scatterGlowMat, _scatterMidMat, _scatterFlashMat;
        private readonly List<Vector3> _pts = new List<Vector3>();
        private readonly System.Random _rng = new System.Random(977);
        private bool _idleVisible, _fireVisible, _pillarBuilt, _mirrorPlaced;
        private bool _mainActive, _chargeActive, _topFlashActive, _hitFlashActive, _waveActive;
        private int _activeSupport, _activeScatter;
        private Vector3 _cachedModelPos, _pillarCam, _mirrorPos;
        private float _cachedScaleY = -1f;
        private Quaternion _lastMirrorRot = Quaternion.identity;

        public PrismFxPainter(Transform model, Material core, Material glow, Material ring)
        {
            var r = _rig = new PrismFxRig(model, core, glow, ring);
            var sharedCore = r.SharedCoreMat();
            var sharedSupport = r.SharedSupportMat();
            _main = r.NewElemWithMats("Main", r.OwnGlow(2998, GlowColor), r.OwnGlow(2999, MidColor), sharedCore, true);
            _charge = r.NewElemWithMats("Charge", r.OwnGlow(2998, GlowColor), r.OwnGlow(2999, MidColor), sharedCore, true);
            _pillar = r.NewElemWithMats("Pillar", r.SharedPillarGlowMat(), r.SharedPillarMidMat(), r.SharedPillarCoreMat(), false);
            _scatterGlowMat = r.OwnGlow(2998, Alpha(SupportColor, 0.5f));
            _scatterMidMat = r.OwnGlow(2999, Alpha(SupportColor, 0.8f));
            _scatterFlashMat = r.OwnRing(3002, Color.white, true);
            var disc = TeslaFxMeshes.SharedDisc6x32();
            for (var i = 0; i < _scatter.Length; i++)
            {
                _scatter[i] = r.NewElemWithMats("Scatter" + i, _scatterGlowMat, _scatterMidMat, sharedCore, true);
                var smf = _support[i] = r.NewRibbon("Support" + i, sharedSupport, true);
                _supportGos[i] = smf.gameObject;
                _supportGos[i].SetActive(false);
                var sf = _scatterFlash[i] = r.NewDiscWithMat("ScatterFlash" + i, disc, _scatterFlashMat, true);
                _scatterFlashGos[i] = sf.gameObject;
                _scatterFlashTrs[i] = sf.transform;
            }
            _topFlash = r.NewDisc("TopFlash", disc, Color.white, true, true);
            _topFlashGo = _topFlash.gameObject;
            _topFlashTr = _topFlash.transform;
            _hitFlash = r.NewDisc("HitFlash", disc, Color.white, true, true);
            _hitFlashGo = _hitFlash.gameObject;
            _hitFlashTr = _hitFlash.transform;
            _wave = r.NewDisc("Wave", PrismFxGeo.SharedRing16x40(), WaveColor, false, true);   // 亮环贴外缘：看到的环 ≈ 当前半径
            _waveGo = _wave.gameObject;
            _waveTr = _wave.transform;
            _mirrorGlow = r.NewDiscWithMat("MirrorGlow", disc, r.SharedMirrorGlowMat(), false);  // 非 overlay：被墙体 / 躯干正常遮挡
            _mirrorGlowGo = _mirrorGlow.gameObject;
            _mirrorGlowTr = _mirrorGlow.transform;
            _idleVisible = true;
            _fireVisible = true;
            Hide();
        }

        // ───────────────────────── 帧绘制 ─────────────────────────

        public void MarkMoved()
        {
            _pillarBuilt = false;
            _mirrorPlaced = false;
        }

        public void Breathe(float t, float alert) => Breathe(t, alert, true);

        /// <summary>待机呼吸（2 s 周期；警戒时幅度 +50%）：全局共享材质每拍统一改色，几何仅在移动/视角变化时刷新。</summary>
        public void Breathe(float t, float alert, bool checkModel)
        {
            if (_fireVisible) HideFire();
            if (!_idleVisible)
            {
                _idleVisible = true;
                _pillar.SetActive(true);
                _mirrorGlowGo.SetActive(true);
            }
            PrismFxRig.UpdateSharedBreathColors(_rig.Glass, _rig.GlassAlpha, t, alert, GlowColor, MidColor, CoreColor);

            var model = _rig.Model;
            if (model == null) return;
            var modelMoved = false;
            if (!_pillarBuilt || !_mirrorPlaced || checkModel)
            {
                var pos = model.position;
                var sy = model.lossyScale.y;
                if ((pos - _cachedModelPos).sqrMagnitude > 1e-6f || Mathf.Abs(sy - _cachedScaleY) > 1e-4f)
                {
                    _cachedModelPos = pos;
                    _cachedScaleY = sy;
                    modelMoved = true;
                }
            }

            var camPos = TeslaFxRig.CamPos();
            if (!_pillarBuilt || modelMoved || (camPos - _pillarCam).sqrMagnitude > 0.04f)
            {
                var from = model.TransformPoint(new Vector3(0f, PrismFxGeo.PillarY0, 0f));
                var to = model.TransformPoint(new Vector3(0f, PrismFxGeo.PillarY1, 0f));
                _pts.Clear();
                _pts.AddRange(PrismFxGeo.Line(from, to, 6));
                PutGeometry(_pillar, _pts, PrismFxGeo.PillarGlowW, PrismFxGeo.PillarGlowW * 0.5f, PrismFxGeo.PillarGlowW * 0.2f, 1f);
                _pillarCam = camPos;
                _pillarBuilt = true;
            }

            var camRot = TeslaFxRig.CamRot();
            if (!_mirrorPlaced || modelMoved)
            {
                _mirrorPos = model.TransformPoint(new Vector3(0f, PrismFxGeo.MirrorY, 0f));
                _mirrorGlowTr.localScale = Vector3.one * (PrismFxGeo.MirrorGlowD * _cachedScaleY);
                _mirrorGlowTr.SetPositionAndRotation(_mirrorPos, camRot);
                _lastMirrorRot = camRot;
                _mirrorPlaced = true;
            }
            else if (Quaternion.Angle(camRot, _lastMirrorRot) > 0.25f)
            {
                _mirrorGlowTr.SetPositionAndRotation(_mirrorPos, camRot);
                _lastMirrorRot = camRot;
            }
        }

        /// <summary>开火一帧。target = 主目标躯干中心；targetFeet = 主目标脚位（光波贴地用）；supportFrom = 各支援塔逻辑位
        ///（贴地，本类内抬到镜组高度）；supportTo = 各支援光束的终点逻辑位（接力支援才给：它连着的那座塔；缺省 = 本塔出射点）；
        /// diffusionTargets = 各扩散目标躯干中心；phase = 0..1；t = 流逝时间。</summary>
        public void DrawFire(Vector3 target, Vector3 targetFeet, IList<Vector3> supportFrom, int supportCount,
            IList<Vector3> diffusionTargets, float phase, float t, IList<Vector3> supportTo = null)
        {
            if (_idleVisible)
            {
                _idleVisible = false;
                _pillar.SetActive(false);
                _mirrorGlowGo.SetActive(false);
            }
            if (!_fireVisible)
            {
                _fireVisible = true;
                _rig.SetFireActive(true);
            }
            var model = _rig.Model;
            if (model == null) return;
            var camPos = TeslaFxRig.CamPos();
            var rot = TeslaFxRig.CamRot();
            var emit = model.TransformPoint(new Vector3(0f, PrismFxGeo.EmitY, 0f));
            var scaleY = model.lossyScale.y;
            var px = _rig.PixelSizeAt(emit);
            var bs = PrismFxGeo.BeamScaleOf(supportCount);

            if (phase < ChargeEnd)
            {
                DisableMainElems();
                var k = phase / ChargeEnd;
                var basePt = model.TransformPoint(new Vector3(0f, 0.05f, 0f));
                var tip = Vector3.Lerp(basePt, emit, k);
                _pts.Clear();
                _pts.AddRange(PrismFxGeo.Line(basePt, tip, 12));
                _charge.SetActive(true);
                _chargeActive = true;
                Put(_charge, _pts, PrismFxGeo.Width(PrismFxGeo.CoreW * 1.33f, 1f), PrismFxGeo.Width(PrismFxGeo.CoreW * 0.67f, 1f),
                    PrismFxGeo.Width(PrismFxGeo.CoreW * 0.4f, 1f), 0.9f, 1f);
                Flash(_topFlash, _topFlashGo, _topFlashTr, ref _topFlashActive, emit, 0.12f * scaleY, 0.9f, rot);
                return;
            }

            if (_chargeActive) { _chargeActive = false; _charge.SetActive(false); }
            if (_topFlashActive) { _topFlashActive = false; _topFlashGo.SetActive(false); }

            var fade = phase <= MainEnd ? 1f : 1f - (phase - MainEnd) / (1f - MainEnd);
            var coreFade = phase <= MainEnd ? 1f : Mathf.Clamp01(1f - (phase - MainEnd) / 0.15f);
            _pts.Clear();
            var lum = 1f + 0.08f * supportCount;                   // 亮度 +8%/档（spec §5.2），alpha 封顶 1
            _pts.AddRange(PrismFxGeo.Jitter(PrismFxGeo.Line(emit, target, 14), _rng, px));
            _main.SetActive(true);
            _mainActive = true;
            Put(_main, _pts, PrismFxGeo.Width(PrismFxGeo.GlowW, bs), PrismFxGeo.Width(PrismFxGeo.MidW, bs),
                PrismFxGeo.Width(PrismFxGeo.CoreW, bs), fade * lum, coreFade);

            var coreLocal = PrismFxGeo.Width(PrismFxGeo.CoreW, bs);
            var lift = Vector3.up * (PrismFxGeo.MirrorY * scaleY);
            var supW = _rig.Width(coreLocal, 2f);
            var supLimit = supportFrom != null ? Mathf.Min(supportCount, supportFrom.Count) : 0;
            if (supLimit > _support.Length) supLimit = _support.Length;
            _activeSupport = supLimit;
            for (var i = 0; i < _support.Length; i++)
            {
                if (i >= supLimit)
                {
                    if (_supportActive[i])
                    {
                        _supportActive[i] = false;
                        _supportGos[i].SetActive(false);
                    }
                    continue;
                }
                if (!_supportActive[i])
                {
                    _supportActive[i] = true;
                    _supportGos[i].SetActive(true);
                }
                _pts.Clear();
                var relay = supportTo != null && i < supportTo.Count && !float.IsNaN(supportTo[i].y);   // 接力：终点是它连着的那座塔
                _pts.AddRange(PrismFxGeo.Jitter(PrismFxGeo.Line(supportFrom[i] + lift, relay ? supportTo[i] + lift : emit, 10), _rng, px));
                TeslaFxGeo.Ribbon(_support[i].sharedMesh, _pts, camPos, supW, supW);
            }

            Flash(_hitFlash, _hitFlashGo, _hitFlashTr, ref _hitFlashActive, target, 0.35f * bs, 0.95f * fade, rot);

            if (supportCount < 2)
            {
                DisableAoE();
                return;
            }
            var wp = (phase - ChargeEnd) / WaveSpan;
            if (wp >= 0f && wp <= 1f)
            {
                var rad = Mathf.Lerp(0.2f, PrismFxGeo.DiffusionRadius, wp);   // 外缘半径 = 当前判定半径
                if (!_waveActive) { _waveActive = true; _waveGo.SetActive(true); }
                _waveTr.SetPositionAndRotation(targetFeet + Vector3.up * 0.04f, Quaternion.Euler(90f, 0f, 0f));
                _waveTr.localScale = new Vector3(rad * 2f, rad * 2f, 1f);   // Ring 是单位直径网格：缩放 = 直径
                _wave.sharedMaterial.SetColor(ColorId, Alpha(WaveColor, WaveColor.a * (1f - wp)));
            }
            else if (_waveActive)
            {
                _waveActive = false;
                _waveGo.SetActive(false);
            }

            var sp = (phase - ChargeEnd) / ScatterSpan;
            if (sp < 0f || sp > 1f || diffusionTargets == null)
            {
                DisableScatter();
                return;
            }
            var a = 1f - sp;
            var scatterLocal = PrismFxGeo.Width(PrismFxGeo.CoreW * 0.3f, bs);
            var diffLimit = Mathf.Min(diffusionTargets.Count, _scatter.Length);
            _activeScatter = diffLimit;
            for (var i = 0; i < _scatter.Length; i++)
            {
                if (i >= diffLimit)
                {
                    _scatter[i].Clear();
                    if (_scatterFlashActive[i])
                    {
                        _scatterFlashActive[i] = false;
                        _scatterFlashGos[i].SetActive(false);
                    }
                    continue;
                }
                var p = diffusionTargets[i];
                _pts.Clear();
                _pts.AddRange(PrismFxGeo.Line(target, p, 8));
                _scatter[i].SetActive(true);
                PutGeometry(_scatter[i], _pts, scatterLocal * 2.5f, scatterLocal * 1.6f, scatterLocal, 1f);
                Flash(_scatterFlash[i], _scatterFlashGos[i], _scatterFlashTrs[i], ref _scatterFlashActive[i], p, 0.12f, 0.9f * a, rot);
            }
            _scatterGlowMat.SetColor(ColorId, Alpha(SupportColor, 0.5f * a));
            _scatterMidMat.SetColor(ColorId, Alpha(SupportColor, 0.8f * a));
            _scatterFlashMat.SetColor(ColorId, new Color(1f, 1f, 1f, 0.9f * a));
        }

        /// <summary>开火中间帧只更颜色与光波尺寸，零网格重建。</summary>
        public void UpdateFireFade(Vector3 target, Vector3 targetFeet, int supportCount, float phase)
        {
            if (!_fireVisible || phase < ChargeEnd) return;
            var fade = phase <= MainEnd ? 1f : 1f - (phase - MainEnd) / (1f - MainEnd);
            var lum = 1f + 0.08f * supportCount;
            _main.GlowMat.SetColor(ColorId, Alpha(GlowColor, Mathf.Min(1f, GlowColor.a * fade * lum)));
            _main.MidMat.SetColor(ColorId, Alpha(MidColor, Mathf.Min(1f, MidColor.a * fade * lum)));
            var hitAlpha = 0.95f * fade;
            if (hitAlpha <= 0.01f)
            {
                if (_hitFlashActive) { _hitFlashActive = false; _hitFlashGo.SetActive(false); }
            }
            else if (_hitFlashActive)
            {
                _hitFlash.sharedMaterial.SetColor(ColorId, new Color(1f, 1f, 1f, hitAlpha));
            }
            if (supportCount < 2) return;
            var wp = (phase - ChargeEnd) / WaveSpan;
            if (wp >= 0f && wp <= 1f)
            {
                var rad = Mathf.Lerp(0.2f, PrismFxGeo.DiffusionRadius, wp);
                if (!_waveActive) { _waveActive = true; _waveGo.SetActive(true); }
                _waveTr.SetPositionAndRotation(targetFeet + Vector3.up * 0.04f, Quaternion.Euler(90f, 0f, 0f));
                _waveTr.localScale = new Vector3(rad * 2f, rad * 2f, 1f);
                _wave.sharedMaterial.SetColor(ColorId, Alpha(WaveColor, WaveColor.a * (1f - wp)));
            }
            else if (_waveActive)
            {
                _waveActive = false;
                _waveGo.SetActive(false);
            }
            var sp = (phase - ChargeEnd) / ScatterSpan;
            if (sp < 0f || sp > 1f)
            {
                DisableScatter();
            }
            else if (_activeScatter > 0)
            {
                var a = 1f - sp;
                _scatterGlowMat.SetColor(ColorId, Alpha(SupportColor, 0.5f * a));
                _scatterMidMat.SetColor(ColorId, Alpha(SupportColor, 0.8f * a));
                _scatterFlashMat.SetColor(ColorId, new Color(1f, 1f, 1f, 0.9f * a));
            }
        }

        /// <summary>全部隐藏（直接失活分组节点，保留网格顶点以复用快路）。</summary>
        public void Hide()
        {
            _pillarBuilt = false;
            _mirrorPlaced = false;
            if (_idleVisible)
            {
                _idleVisible = false;
                _pillar.SetActive(false);
                _mirrorGlowGo.SetActive(false);
            }
            HideFire();
        }

        public void Dispose() => _rig.Dispose();

        // ───────────────────────── 内部 ─────────────────────────

        private void HideFire()
        {
            if (!_fireVisible) return;
            _fireVisible = false;
            _rig.SetFireActive(false);
        }

        private void DisableMainElems()
        {
            if (_mainActive) { _mainActive = false; _main.SetActive(false); }
            if (_hitFlashActive) { _hitFlashActive = false; _hitFlashGo.SetActive(false); }
            for (var i = 0; i < _activeSupport; i++)
            {
                if (_supportActive[i]) { _supportActive[i] = false; _supportGos[i].SetActive(false); }
            }
            _activeSupport = 0;
            DisableAoE();
        }

        private void DisableAoE()
        {
            if (_waveActive) { _waveActive = false; _waveGo.SetActive(false); }
            DisableScatter();
        }

        private void DisableScatter()
        {
            for (var i = 0; i < _activeScatter; i++)
            {
                _scatter[i].Clear();
                if (_scatterFlashActive[i])
                {
                    _scatterFlashActive[i] = false;
                    _scatterFlashGos[i].SetActive(false);
                }
            }
            _activeScatter = 0;
        }

        private void PutGeometry(PrismFxRig.Elem e, List<Vector3> pts, float glowLocal, float midLocal, float coreLocal,
            float coreFade)
        {
            var camPos = TeslaFxRig.CamPos();
            var gs = _rig.Width(glowLocal, 8f);
            var ms = _rig.Width(midLocal, 4f);
            var cs = _rig.Width(coreLocal * coreFade, 2f);
            TeslaFxGeo.Ribbon(e.GlowMesh, pts, camPos, gs, gs);
            TeslaFxGeo.Ribbon(e.MidMesh, pts, camPos, ms, ms);
            TeslaFxGeo.Ribbon(e.CoreMesh, pts, camPos, cs, cs);
        }

        /// <summary>画一条三层直线光束：三层局部宽（随安装缩放，屏幕上不低于最小像素），fade 作用于辉光 / 中带透明度，
        /// coreFade 作用于核心宽度（核心先收）。</summary>
        private void Put(PrismFxRig.Elem e, List<Vector3> pts, float glowLocal, float midLocal, float coreLocal,
            float fade, float coreFade)
        {
            PutGeometry(e, pts, glowLocal, midLocal, coreLocal, coreFade);
            e.GlowMat.SetColor(ColorId, Alpha(GlowColor, Mathf.Min(1f, GlowColor.a * fade)));
            e.MidMat.SetColor(ColorId, Alpha(MidColor, Mathf.Min(1f, MidColor.a * fade)));
        }

        private static void Flash(MeshRenderer mr, GameObject go, Transform tr, ref bool active,
            Vector3 at, float diameter, float alpha, Quaternion rot)
        {
            if (alpha <= 0.01f)
            {
                if (active) { active = false; go.SetActive(false); }
                return;
            }
            if (!active) { active = true; go.SetActive(true); }
            tr.SetPositionAndRotation(at, rot);
            tr.localScale = Vector3.one * diameter;
            mr.sharedMaterial.SetColor(ColorId, new Color(1f, 1f, 1f, alpha));
        }

        private static Color Alpha(Color c, float a)
        {
            c.a = a;
            return c;
        }
    }
}
