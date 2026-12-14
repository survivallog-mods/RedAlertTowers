using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using SurvivalLog.ModShared;
using UnityEngine;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 光棱塔特效组件（挂模型根）：待机镜组旋转 + 能量柱 / 镜面呼吸辉光 + 警戒扫描；只在收到本塔的 PrismFired（与伤害同帧）时画开火。
/// 形态绘制全部委托 PrismFxPainter（与离线自测共用源码，改外观只动 FxShared）。
/// 事件载荷是回收对象：收到即拷贝到本组件的列表，下一次开火前不再依赖它。
/// </summary>
internal sealed class PrismTowerFx : MonoBehaviour
{
    private const float DefaultRange = 6.0f;    // 配置行读不到时的兜底（=PrismTower.InjectTower 的 AttackRange，单塔基础射程）
    private const float FireTime = 0.5f;
    private const float RigDegPerSec = 10f;

    private static float _range = -1f;

    /// <summary>索敌半径=配置行射程（塔座起算的水平半径）。</summary>
    private static float SearchRange
    {
        get
        {
            if (_range < 0f)
            {
                _range = DefaultRange;
                try
                {
                    var td = BaseSingleton<ConfigManager>.Instance?.FindTowerDevice(PrismTower.Id);
                    if (td != null && td.AttackRange > 0f) _range = td.AttackRange;
                }
                catch { }
            }
            return _range;
        }
    }

    private Transform _model;
    private Transform _rig;
    private PrismFxPainter _painter;
    private float _stateT, _scanTimer, _alert, _t, _rotAcc;
    private bool _firing, _ready, _hasTarget, _wasCharge;
    private int _errCount, _posWarmup, _lastFireStep = int.MinValue;
    private long _boundId;
    private Vector3 _cachedPos;
    private readonly List<Vector3> _supportFrom = new();
    private readonly List<Vector3> _supportTo = new();
    private readonly List<Vector3> _diffTargets = new();
    private Vector3 _target, _targetFeet;
    private int _supportCount;

    private static int _alertFrame = -1;
    private static float _prevMaxAlert, _curMaxAlert;
    private static readonly List<PrismTowerFx> _instances = new();
    private static readonly Dictionary<long, PrismTowerFx> _byId = new();
    private static string _routeWorldKey;
    private static bool _subscribed;

    public PrismTowerFx(IntPtr p) : base(p) { }
    public PrismTowerFx() { }

    public void Init(AssetBundle bundle, GameObject model)
    {
        try
        {
            _model = model.transform;
            var core = LoadMat(bundle, "Assets/PrismTowerBundle/Fx_PrismCore.mat");
            var glow = LoadMat(bundle, "Assets/PrismTowerBundle/Fx_PrismGlow.mat");
            var ring = LoadMat(bundle, "Assets/PrismTowerBundle/Fx_PrismRing.mat");
            if (core == null || glow == null || ring == null)
            {
                Trace("[PrismFx] FAIL 特效材质缺失 core=" + (core != null) + " glow=" + (glow != null) + " ring=" + (ring != null));
                return;
            }
            _rig = FindDeep(_model, "MirrorRig");
            if (TeslaFxRig.CameraProvider == null) TeslaFxRig.CameraProvider = TeslaCoilFx.ResolveMainCamera;
            _painter = new PrismFxPainter(_model, core, glow, ring);
            if (!_instances.Contains(this)) _instances.Add(this);
            if (!_subscribed)
            {
                PrismForward.PrismFired += DispatchPrismFired;
                _subscribed = true;
            }
            _painter.Hide();
            _cachedPos = _model.position;
            _posWarmup = 3;
            _ready = true;
            Trace("[PrismFx] init ok pos=" + _cachedPos + " scale=" + _model.lossyScale.y + " rig=" + (_rig != null)
                  + " glass=" + (_painter != null));
        }
        catch (Exception e) { Trace("[PrismFx] init: " + e.Message); }
    }

    public void Update()
    {
        if (!_ready) return;
        try
        {
            var udt = Time.unscaledDeltaTime;     // 待机用真实时间：暂停时镜组仍在转、仍在呼吸
            _t += udt;
            var checkModel = false;
            if (_posWarmup > 0)
            {
                _posWarmup--;
                checkModel = true;
            }
            _scanTimer -= udt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 0.3f;
                checkModel = true;
            }
            if (checkModel)
            {
                var pos = _model.position;
                if ((pos - _cachedPos).sqrMagnitude > 1e-6f)
                {
                    _cachedPos = pos;
                    _painter.MarkMoved();
                }
                if (_scanTimer >= 0.299f)
                    _hasTarget = TowerWorldCache.HasZombieInRange(_cachedPos, SearchRange, 0.25f);
            }
            _alert += ((_hasTarget ? 1f : 0f) - _alert) * Mathf.Clamp01(udt * 6f);

            var frame = Time.frameCount;
            if (frame != _alertFrame)
            {
                _alertFrame = frame;
                _prevMaxAlert = _curMaxAlert;
                _curMaxAlert = 0f;
            }
            if (_alert > _curMaxAlert) _curMaxAlert = _alert;
            var sharedAlert = Mathf.Round(Mathf.Max(_prevMaxAlert, _curMaxAlert) * 20f) * 0.05f;
            var breathT = Mathf.Floor(Time.unscaledTime * 20f) * 0.05f;

            if (_firing)
            {
                _stateT += Time.deltaTime;       // 开火节奏随暂停冻结
                var phase = _stateT / FireTime;
                if (phase >= 1f)
                {
                    _firing = false;
                    _painter.Hide();
                    _painter.Breathe(breathT, sharedAlert, true);
                }
                else
                {
                    var isCharge = phase < 0.16f;
                    var step = isCharge ? (int)(_stateT / 0.03f) : (int)(_stateT / 0.04f);
                    if (step != _lastFireStep || isCharge != _wasCharge)
                    {
                        _lastFireStep = step;
                        _wasCharge = isCharge;
                        _painter.DrawFire(_target, _targetFeet, _supportFrom, _supportCount, _diffTargets, phase, _t, _supportTo);
                    }
                    else
                    {
                        _painter.UpdateFireFade(_target, _targetFeet, _supportCount, phase);
                    }
                }
            }
            else
            {
                if (_rig != null)
                {
                    _rotAcc += udt;
                    if (_rotAcc >= 0.05f)
                    {
                        _rig.Rotate(0f, RigDegPerSec * _rotAcc, 0f, Space.World);   // 20Hz 旋转镜组（每步 ~0.5°）
                        _rotAcc = 0f;
                    }
                }
                _painter.Breathe(breathT, sharedAlert, checkModel);
            }
        }
        catch (Exception e)
        {
            if (_errCount++ < 5) Trace("[PrismFx] update: " + e.Message);
        }
    }

    private static void DispatchPrismFired(PrismFireEvent e)
    {
        if (e == null || float.IsNaN(e.Target.y)) return;
        var wk = WorldGeneration.Key;
        if (wk != _routeWorldKey)
        {
            _routeWorldKey = wk;
            _byId.Clear();
        }
        if (!_byId.TryGetValue(e.MainId, out var fx) || fx == null || !fx._ready)
        {
            fx = BindOwner(e.MainId);
            if (fx != null)
            {
                fx._boundId = e.MainId;
                _byId[e.MainId] = fx;
            }
        }
        if (fx != null && fx._ready) fx.HandlePrismFired(e);
    }

    private static PrismTowerFx BindOwner(long furnitureId)
    {
        var obj = ResolveModelObj(furnitureId);
        if (obj != null)
        {
            for (var i = 0; i < _instances.Count; i++)
            {
                var fx = _instances[i];
                if (fx != null && fx._ready && fx.gameObject == obj) return fx;
            }
        }
        var dxz = OwnLogicPos(furnitureId);
        if (!dxz.HasValue) return null;
        for (var i = 0; i < _instances.Count; i++)
        {
            var fx = _instances[i];
            if (fx == null || !fx._ready || fx._model == null) continue;
            var d = dxz.Value - fx._model.position;
            if (d.x * d.x + d.z * d.z <= 1f) return fx;
        }
        return null;
    }

    /// <summary>只认本塔（该家具的 show 模型=本组件所在模型）：收到即拷贝载荷，进入 0.5 s 开火序列。</summary>
    private void HandlePrismFired(PrismFireEvent e)
    {
        try
        {
            if (!_ready) return;
            _target = e.Target;
            _targetFeet = e.TargetFeet;
            _supportCount = e.SupportCount;
            _supportFrom.Clear();
            _supportFrom.AddRange(e.SupporterOrigins);
            _supportTo.Clear();
            _supportTo.AddRange(e.SupporterTo);
            _diffTargets.Clear();
            _diffTargets.AddRange(e.DiffusionTargets);
            _stateT = 0f;
            _lastFireStep = int.MinValue;
            _wasCharge = false;
            _firing = true;
        }
        catch (Exception ex) { if (_errCount++ < 5) Trace("[PrismFx] fired: " + ex.Message); }
    }

    /// <summary>解析家具 show 模型根（供 O(1) 懒绑定用）。</summary>
    private static GameObject ResolveModelObj(long furnitureId)
    {
        try
        {
            var amm = BaseSingleton<BattleShowWorld>.Instance?._AgentModelManager;
            if (amm != null)
            {
                long showId = 0;
                try
                {
                    var f = BaseSingleton<BattleLogicWorld>.Instance?._AgentManager?.GetAgent(furnitureId)?.TryCast<Furniture>();
                    showId = f != null ? f.ShowInstanceId : 0;
                }
                catch { }
                AgentModel m = null;
                if (showId != 0) try { m = amm.GetAgentModel(showId); } catch { }
                if (m == null) try { m = amm.GetAgentModelByLogicInstanceId(furnitureId); } catch { }
                if (m == null) try { m = amm.GetAgentModel(furnitureId); } catch { }
                if (m != null) return m.Obj;
            }
        }
        catch { }
        return null;
    }

    /// <summary>按名找后代（含失活）：模型经 DeviceModel.Finalize 后现有子件被整体归入 State01 节点，
    /// Transform.Find 只搜直接子节点会落空（首版实机 rig=False，镜组不转）。</summary>
    private static Transform FindDeep(Transform root, string name)
    {
        var all = root.GetComponentsInChildren<Transform>(true);
        for (var i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].name == name) return all[i];
        return null;
    }

    private static Vector3? OwnLogicPos(long furnitureId)
    {
        try
        {
            var a = BaseSingleton<BattleLogicWorld>.Instance?._AgentManager?.GetAgent(furnitureId);
            return TeslaCoilFx.GetComp<TransformComponent>(a)?.Position;
        }
        catch { return null; }
    }

    private static Material LoadMat(AssetBundle bundle, string name)
    {
        try
        {
            var o = bundle.LoadAsset(name);
            return o == null ? null : o.TryCast<Material>();
        }
        catch (Exception e)
        {
            Trace("[PrismFx] mat " + name + ": " + e.Message);
            return null;
        }
    }

    public void OnDestroy()
    {
        _instances.Remove(this);
        if (_boundId != 0 && _byId.TryGetValue(_boundId, out var cur) && cur == this) _byId.Remove(_boundId);
        if (_instances.Count == 0 && _subscribed)
        {
            try { PrismForward.PrismFired -= DispatchPrismFired; } catch { }
            _subscribed = false;
            _byId.Clear();
        }
        try { if (_painter != null) _painter.Dispose(); }
        catch (Exception e) { Trace("[PrismFx] dispose: " + e.Message); }
        _painter = null;
        _ready = false;
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
