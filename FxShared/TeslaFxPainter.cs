using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurvivalLog.ModShared
{
    /// <summary>
    /// 磁暴线圈特效绘制器（mod 运行时与 Unity 离线自测共用同一份源码；改外观先过 EGFxSelfTest 出图自审）。
    /// 待机：贴着环组的尖角开口电弧——左右外缘各一道「括号弧」、正面一道横穿的 Z 字、偶发一条蹿向球底的短弧。
    /// 锚点相对相机方位角取（任何机位都落在环组轮廓两侧），慢漂移=弧绕着环组爬；每 0.05s 重抖形，弧恒在不闪。
    /// 警戒（射程内有目标）：弧更多、更外扩。放电：球体闪白 + 主闪电 + 逐只串联 + 目标缠电（路径由 TeslaFxGeo.Chain 给定）。
    /// 线型：待机弧=RA2 原版同款蓝紫粗线；闪电=辉光 + 蓝带 + 白亮芯。材质、元素工厂、相机取用见 TeslaFxRig。
    /// </summary>
    public sealed class TeslaFxPainter
    {
        public const int MaxChain = 5;

        private const int IdleSlots = 5;
        private const float HalfPi = Mathf.PI * 0.5f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly float[] IdleAlphas = { 0.55f, 0.55f, 0.45f, 0.40f, 0.35f };

        private readonly TeslaFxRig _rig;
        private readonly Material _glowSrc;
        private readonly TeslaFxRig.Elem[] _idle = new TeslaFxRig.Elem[IdleSlots];
        private readonly List<Vector3> _arcRaw = new List<Vector3>(16);
        private readonly List<Vector3> _arcPts = new List<Vector3>(48);
        private readonly List<Vector3> _boltPts = new List<Vector3>(65);
        private readonly List<Vector3> _boltScratch = new List<Vector3>(65);
        private readonly List<Vector3> _subPts = new List<Vector3>(33);
        private TeslaFxRig.Elem _bolt, _branch0, _branch1;
        private TeslaFxRig.Elem[] _chain, _hitArc;
        private MeshRenderer[] _hitDiscs;
        private GameObject[] _hitDiscGos;
        private Transform[] _hitDiscTrs;
        private bool[] _hitDiscActive;
        private MeshRenderer _ballFlash, _bodyFlash, _ballHalo;
        private GameObject _ballHaloGo, _ballFlashGo, _bodyFlashGo;
        private Transform _ballHaloTr;
        private Material _chainGlowMat;
        private bool _fireBuilt, _boltVisible, _ballHaloActive, _ballFlashActive, _bodyFlashActive;
        private float _lastBallFlash = -1f, _lastBodyFlash = -1f;

        public TeslaFxPainter(Transform model, Material band, Material core, Material glow, Material disc)
        {
            _glowSrc = glow;
            var r = _rig = new TeslaFxRig(model, band, core, glow, disc);
            for (var i = 0; i < IdleSlots; i++)
            {
                _idle[i] = r.NewElemWithMat("Idle" + i, r.ArcBand, r.ArcCore,
                    TeslaFxRig.SharedIdleGlow(glow, i, IdleAlphas[i]), false);
                _idle[i].LastGlow = IdleAlphas[i];
            }
            Hide();
        }

        private void EnsureFireBuilt()
        {
            if (_fireBuilt) return;
            _fireBuilt = true;
            var r = _rig;
            r.EnsureFireReady();
            _bolt = r.NewElemWithMat("Bolt", r.Band, r.Core, r.NewOwnedGlow(1f), true);
            _branch0 = r.NewElem("Branch0", r.Band, r.Core, false, true);
            _branch1 = r.NewElem("Branch1", r.Band, r.Core, false, true);
            _chainGlowMat = r.NewOwnedGlow(1f);
            _chain = new TeslaFxRig.Elem[MaxChain];
            _hitArc = new TeslaFxRig.Elem[MaxChain];
            _hitDiscs = new MeshRenderer[MaxChain];
            _hitDiscGos = new GameObject[MaxChain];
            _hitDiscTrs = new Transform[MaxChain];
            _hitDiscActive = new bool[MaxChain];
            for (var i = 0; i < MaxChain; i++)
            {
                _chain[i] = r.NewElemWithMat("Chain" + i, r.Band, r.Core, _chainGlowMat, true);
                _hitArc[i] = r.NewElem("HitArc" + i, r.Band, r.Core, false, true);
            }
            var discMesh = TeslaFxMeshes.SharedDisc8x40();
            for (var i = 0; i < MaxChain; i++)
            {
                var mr = _hitDiscs[i] = r.NewDisc("HitDisc" + i, discMesh, r.Hit, true);
                _hitDiscGos[i] = mr.gameObject;
                _hitDiscTrs[i] = mr.transform;
            }
            _ballHalo = r.NewDisc("BallHalo", discMesh, r.Halo, true);   // 面片在球心，被球体挡住中间，只露出外圈
            _ballHaloGo = _ballHalo.gameObject;
            _ballHaloTr = _ballHalo.transform;
            _ballFlash = r.NewShell("BallFlash", TeslaFxMeshes.SharedSphere28x16(),
                new Vector3(0f, TeslaFxGeo.BallY, 0f), Vector3.one * TeslaFxGeo.BallR, r.BallFlash);
            _ballFlashGo = _ballFlash.gameObject;
            _ballFlashGo.SetActive(false);
            _bodyFlash = r.NewShell("BodyFlash", TeslaFxMeshes.SharedCylinder28(),
                new Vector3(0f, TeslaFxGeo.BodyY, 0f),
                new Vector3(TeslaFxGeo.BodyR, TeslaFxGeo.BodyH, TeslaFxGeo.BodyR), r.BodyFlash);
            _bodyFlashGo = _bodyFlash.gameObject;
            _bodyFlashGo.SetActive(false);
        }

        // ───────────────────────── 帧绘制 ─────────────────────────

        /// <summary>待机/警戒：贴环电弧。t=持续流逝的时间（驱动锚点慢漂移），alert=0 待机 → 1 射程内有目标。</summary>
        public void DrawIdle(int seed, float t, float alert)
        {
            HideBolt();
            SetFlash(0f, 0f);
            var rng = new TeslaFxGeo.FastRng(seed * 131 + 7);
            DrawArcs(ref rng, t, alert);
        }

        public void DrawFire(IList<Vector3> chain, int seed, float t, float intensity) =>
            DrawFire(chain, seed, t, intensity, false);

        /// <summary>放电：球体闪白 + 主闪电 + 逐只串联 + 目标缠电（环组电弧保持跳动）。chain=躯干中心序列（首只为游戏实际目标）。</summary>
        public void DrawFire(IList<Vector3> chain, int seed, float t, float intensity, bool reducedDetail)
        {
            if (chain == null || chain.Count == 0 || intensity <= 0.01f)
            {
                HideBolt();
                SetFlash(0f, 0f);
                var ar = new TeslaFxGeo.FastRng(seed * 131 + 7);
                DrawArcs(ref ar, t, 0f);
                return;
            }
            EnsureFireBuilt();
            _boltVisible = true;
            _rig.SetFireActive(true);
            var rng = new TeslaFxGeo.FastRng(seed * 7919 + 13);
            var arcRng = new TeslaFxGeo.FastRng(seed * 131 + 7);
            DrawArcs(ref arcRng, t, 0.5f);   // 放电时弧比待机强、比警戒少，免得糊成一团
            var model = _rig.Model;
            var scale = model.lossyScale.y;
            var rot = TeslaFxRig.CamRot();
            var ball = model.TransformPoint(new Vector3(0f, TeslaFxGeo.BallY, 0f));
            var first = chain[0];
            var dir = (first - ball).normalized;
            var mainLevels = reducedDetail ? 5 : 6;
            var chainLevels = reducedDetail ? 4 : 5;
            TeslaFxGeo.BoltInto(ref rng, ball + dir * (TeslaFxGeo.BallR * scale), first, mainLevels, 0.16f, _boltPts, _boltScratch);
            Put(_bolt, _boltPts, 0.24f, 0.15f, 0.55f * intensity, 0.46f);

            var branchCount = reducedDetail ? 1 : 1 + rng.Next(2);
            for (var i = 0; i < 2; i++)
            {
                var e = i == 0 ? _branch0 : _branch1;
                if (i >= branchCount || _boltPts.Count < 20)
                {
                    e.Clear();
                    continue;
                }
                var idx = rng.Next(6, _boltPts.Count - 8);
                var anchor = _boltPts[idx];
                var d = (_boltPts[idx + 6] - anchor).normalized;
                d = (d + new Vector3(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f)) * 1.2f).normalized;
                var len = rng.Range(0.5f, 1.1f) * scale;
                TeslaFxGeo.BoltInto(ref rng, anchor, anchor + d * len, 4, 0.22f, _subPts, _boltScratch);
                Put(e, _subPts, 0.08f, 0.03f, 0f, 0.3f);
            }

            for (var i = 1; i < chain.Count; i++)
            {
                TeslaFxGeo.BoltInto(ref rng, chain[i - 1], chain[i], chainLevels, 0.22f, _subPts, _boltScratch);
                Put(_chain[i - 1], _subPts, 0.18f, 0.13f, 0.4f * intensity, 0.42f);
            }
            for (var i = chain.Count - 1; i < MaxChain; i++) _chain[i].Clear();

            var c = _rig.Hit.GetColor(ColorId);
            c.a = 0.6f * intensity;
            _rig.Hit.SetColor(ColorId, c);
            for (var i = 0; i < MaxChain; i++)
            {
                if (i >= chain.Count)
                {
                    if (_hitDiscActive[i])
                    {
                        _hitDiscActive[i] = false;
                        _hitDiscGos[i].SetActive(false);
                    }
                    _hitArc[i].Clear();
                    continue;
                }
                TeslaFxCoilArcs.LoopInto(ref rng, 6, 0.42f * scale, 0f, 0.34f * scale, 0.25f, 1.5f, 0.9f, _subPts);
                for (var k = 0; k < _subPts.Count; k++) _subPts[k] += chain[i];
                Put(_hitArc[i], _subPts, 0.06f, 0.06f, 0.3f * intensity, 0.4f);
                if (!_hitDiscActive[i])
                {
                    _hitDiscActive[i] = true;
                    _hitDiscGos[i].SetActive(true);
                }
                _hitDiscTrs[i].SetPositionAndRotation(chain[i], rot);
                _hitDiscTrs[i].localScale = Vector3.one * (rng.Range(1.3f, 1.8f) * scale);
            }

            SetFlash(0.95f * intensity, 0.50f * intensity);
            c = _rig.Halo.GetColor(ColorId);
            c.a = 0.6f * intensity;
            _rig.Halo.SetColor(ColorId, c);
            if (!_ballHaloActive)
            {
                _ballHaloActive = true;
                _ballHaloGo.SetActive(true);
            }
            _ballHaloTr.SetPositionAndRotation(ball, rot);
            _ballHaloTr.localScale = Vector3.one * (TeslaFxGeo.BallR * scale * 3.2f);
        }

        /// <summary>同随机种子的中间帧只调强弱：更新材质透明度，零网格重建。</summary>
        public void UpdateFireIntensity(float intensity)
        {
            if (!_fireBuilt || !_boltVisible) return;
            if (intensity <= 0.01f)
            {
                HideBolt();
                SetFlash(0f, 0f);
                return;
            }
            var hc = _rig.Hit.GetColor(ColorId);
            hc.a = 0.6f * intensity;
            _rig.Hit.SetColor(ColorId, hc);
            var lc = _rig.Halo.GetColor(ColorId);
            lc.a = 0.6f * intensity;
            _rig.Halo.SetColor(ColorId, lc);
            SetFlash(0.95f * intensity, 0.50f * intensity);

            var bg = _rig.GlowColor;
            bg.a = 0.55f * intensity;
            if (Mathf.Abs(bg.a - _bolt.LastGlow) > 1e-4f)
            {
                _bolt.LastGlow = bg.a;
                _bolt.GlowMat.SetColor(ColorId, bg);
            }
            var cg = _rig.GlowColor;
            cg.a = 0.4f * intensity;
            if (Mathf.Abs(cg.a - _chain[0].LastGlow) > 1e-4f)
            {
                _chainGlowMat.SetColor(ColorId, cg);
                for (var i = 0; i < MaxChain; i++) _chain[i].LastGlow = cg.a;
            }
        }

        public void SetVisible(bool visible)
        {
            _rig.SetRootActive(visible);
            if (!visible) SetFlash(0f, 0f);
        }

        /// <summary>全部隐藏。</summary>
        public void Hide()
        {
            HideArcs();
            HideBolt();
            SetFlash(0f, 0f);
        }

        public void Dispose() => _rig.Dispose();

        // ───────────────────────── 内部 ─────────────────────────

        /// <summary>贴环电弧（线型=RA2 原版：线宽≈建筑高度的 3.6%、蓝紫明暗）：左右括号弧 + 正面横穿 Z 字 +
        /// 偶发球下短弧，全部开口不闭合；警戒时正面再追加一道。</summary>
        private void DrawArcs(ref TeslaFxGeo.FastRng rng, float t, float alert)
        {
            var az = _rig.CameraAzimuth();
            var spread = 1f + 0.5f * alert;                // 警戒：弧离环更远
            const float rough = 0.012f;                    // 直线段上的细小毛刺（像素闪电感）
            var i = 0;

            // 左右括号弧：锚在环组两侧轮廓，往正面绕；一上一下方向交错（固定折点数，保证稳态 0 次 mesh.Clear）
            var leftUp = rng.Next(2) == 0;
            TeslaFxCoilArcs.StackArcInto(ref rng,
                az + HalfPi + Drift(t, 0f) + rng.Range(-0.25f, 0.25f), -rng.Range(0.9f, 1.9f),
                TeslaFxCoilArcs.RingYs[leftUp ? 0 : 2], TeslaFxCoilArcs.RingYs[leftUp ? 2 : rng.Next(2)],
                3, 1.1f, 1.32f * spread, TeslaFxCoilArcs.StackBottom + 0.04f, TeslaFxCoilArcs.StackTop, _arcRaw);
            TeslaFxGeo.RoughenInto(ref rng, _arcRaw, rough, _arcPts);
            Put(_idle[i++], _rig.ToWorld(_arcPts), 0.1365f, 0.105f, 0.55f);

            TeslaFxCoilArcs.StackArcInto(ref rng,
                az - HalfPi + Drift(t, 1f) + rng.Range(-0.25f, 0.25f), rng.Range(0.9f, 1.9f),
                TeslaFxCoilArcs.RingYs[leftUp ? 2 : 0], TeslaFxCoilArcs.RingYs[leftUp ? rng.Next(1, 3) : 2],
                3, 1.1f, 1.32f * spread, TeslaFxCoilArcs.StackBottom + 0.04f, TeslaFxCoilArcs.StackTop, _arcRaw);
            TeslaFxGeo.RoughenInto(ref rng, _arcRaw, rough, _arcPts);
            Put(_idle[i++], _rig.ToWorld(_arcPts), 0.1365f, 0.105f, 0.55f);

            // 正面横穿的 Z 字：自左轮廓横跨正面到右侧，高度贴着中层环附近
            TeslaFxCoilArcs.StackArcInto(ref rng,
                az + HalfPi + Drift(t, 2f) + rng.Range(-0.3f, 0.3f), -(Mathf.PI - rng.Range(0.1f, 0.5f)),
                rng.Range(2.0f, 2.36f), rng.Range(1.9f, 2.32f),
                3, 1.06f, 1.26f * spread, 1.96f, 2.42f, _arcRaw);
            TeslaFxGeo.RoughenInto(ref rng, _arcRaw, rough, _arcPts);
            Put(_idle[i++], _rig.ToWorld(_arcPts), 0.1155f, 0.0945f, 0.45f);

            // 蹿向球底的短弧：偶发
            if (rng.Next01() < 0.6f + 0.3f * alert)
            {
                TeslaFxCoilArcs.StemArcInto(ref rng, az + rng.Range(-0.9f, 0.9f), 2, _arcRaw);
                TeslaFxGeo.RoughenInto(ref rng, _arcRaw, rough * 0.6f, _arcPts);
                Put(_idle[i++], _rig.ToWorld(_arcPts), 0.105f, 0.0735f, 0.4f);
            }
            else _idle[i++].Clear();

            // 警戒追加：正面再来一道
            while (i < IdleSlots)
            {
                var e = _idle[i++];
                if (alert < 0.6f) { e.Clear(); continue; }
                var side = i % 2 == 0 ? 1f : -1f;
                TeslaFxCoilArcs.StackArcInto(ref rng,
                    az + side * rng.Range(0.5f, 1.1f) + Drift(t, i), -side * rng.Range(0.6f, 1.4f),
                    TeslaFxCoilArcs.RingYs[rng.Next(3)], TeslaFxCoilArcs.RingYs[rng.Next(3)],
                    2, 1.12f, 1.4f * spread, TeslaFxCoilArcs.StackBottom + 0.04f, TeslaFxCoilArcs.StackTop + 0.12f, _arcRaw);
                TeslaFxGeo.RoughenInto(ref rng, _arcRaw, rough, _arcPts);
                Put(e, _rig.ToWorld(_arcPts), 0.105f, 0.084f, 0.35f);
            }
        }

        private void HideArcs()
        {
            for (var i = 0; i < IdleSlots; i++) _idle[i].Clear();
        }

        private void HideBolt()
        {
            if (!_fireBuilt || !_boltVisible) return;
            _boltVisible = false;
            _rig.SetFireActive(false);
        }

        private void SetFlash(float ball, float body)
        {
            if (!_fireBuilt) return;
            if (ball <= 0.01f)
            {
                if (_ballFlashActive)
                {
                    _ballFlashActive = false;
                    _ballFlashGo.SetActive(false);
                }
            }
            else
            {
                if (!_ballFlashActive)
                {
                    _ballFlashActive = true;
                    _ballFlashGo.SetActive(true);
                }
                if (Mathf.Abs(ball - _lastBallFlash) > 1e-3f)
                {
                    _lastBallFlash = ball;
                    _rig.BallFlash.SetColor(ColorId, new Color(1f, 1f, 1f, ball));
                }
            }
            if (body <= 0.01f)
            {
                if (_bodyFlashActive)
                {
                    _bodyFlashActive = false;
                    _bodyFlashGo.SetActive(false);
                }
            }
            else
            {
                if (!_bodyFlashActive)
                {
                    _bodyFlashActive = true;
                    _bodyFlashGo.SetActive(true);
                }
                if (Mathf.Abs(body - _lastBodyFlash) > 1e-3f)
                {
                    _lastBodyFlash = body;
                    _rig.BodyFlash.SetColor(ColorId, new Color(0.88f, 0.94f, 1f, body));
                }
            }
        }

        /// <summary>锚点慢漂移：括号弧的根在环组轮廓两侧缓慢游走=「绕着爬」。</summary>
        private static float Drift(float t, float k)
        {
            return 0.42f * Mathf.Sin(t * 0.9f + k * 2.1f) + 0.2f * Mathf.Sin(t * 0.37f + k * 1.7f);
        }

        /// <summary>画一条三层闪电：蓝带宽 w（模型局部单位，随安装缩放；屏幕上不低于最小像素宽），
        /// 亮芯=蓝带×core，辉光透明度 glow。</summary>
        private void Put(TeslaFxRig.Elem e, List<Vector3> pts, float wStart, float wEnd, float glow,
            float core = TeslaFxRig.CoreRatio)
        {
            var cam = TeslaFxRig.CamPos();
            var ws = _rig.Width(wStart);
            var we = _rig.Width(wEnd);
            TeslaFxGeo.Ribbon(e.BandMesh, pts, cam, ws, we);
            TeslaFxGeo.Ribbon(e.CoreMesh, pts, cam, ws * core, we * core);
            var hasGlow = e.GlowMesh != null && glow > 0f;
            if (hasGlow)
            {
                if (Mathf.Abs(glow - e.LastGlow) > 1e-4f)
                {
                    e.LastGlow = glow;
                    var c = _rig.GlowColor;
                    c.a = glow;
                    e.GlowMat.SetColor(ColorId, c);
                }
                TeslaFxGeo.Ribbon(e.GlowMesh, pts, cam,
                    ws * TeslaFxRig.GlowRatio, we * TeslaFxRig.GlowRatio);
            }
            e.SetActive(true, hasGlow);
        }
    }
}
