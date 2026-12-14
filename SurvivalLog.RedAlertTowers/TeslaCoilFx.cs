using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using SurvivalLog.ModShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 磁暴线圈特效组件（挂模型根）：扫目标 / 取丧尸躯干中心 / 状态机 / 与设备真实开火对拍。
/// 形态绘制全部委托 TeslaFxPainter（与离线自测共用源码，改外观只动 FxShared）。
/// 节奏：待机=贴环电弧持续跳，射程内有目标则加强（警戒）；只在收到本塔的 CoilFired（与伤害同帧）时放电。
/// 链电路径=TeslaFxGeo.Chain：只走本次开火实际掉血的丧尸（CoilFirePipeline.CoilFired），由近到远逐只串联，最多 5 只——
/// 特效范围与攻击范围因此恒等；待机警戒的索敌半径读配置行射程（与官方 FireDevice 同口径：逻辑坐标水平距离）。
/// </summary>
internal sealed class TeslaCoilFx : MonoBehaviour
{
    private const float DefaultRange = 6.0f;    // 配置行读不到时的兜底（=TeslaCoil.InjectTower 的 AttackRange）
    private const float FireTime = 0.35f;
    private const float CooldownTime = 0.25f;

    private enum FxState { Idle, Fire, Cooldown }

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
                    var td = BaseSingleton<ConfigManager>.Instance?.FindTowerDevice(TeslaCoil.Id);
                    if (td != null && td.AttackRange > 0f) _range = td.AttackRange;
                }
                catch { }
            }
            return _range;
        }
    }

    private Transform _model;
    private TeslaFxPainter _painter;
    private FxState _state = FxState.Idle;
    private float _stateT, _scanTimer, _t, _ft, _seed, _alert;
    private readonly List<Vector3> _hits = new();
    private readonly List<Vector3> _chain = new();
    private bool _syncFire, _ready, _hasTarget, _visible = true;
    private int _errCount;
    private int _lastFireSeed = int.MinValue;
    private int _lastIdleTick = int.MinValue;
    private long _boundId;
    private int _slot;
    private Vector3 _cachedPos;
    private int _posWarmup;

    private static int _nextSlot;
    private static int _fireFrame = -1, _prevFiringCount, _curFiringCount;
    private static bool _camTraced;
    private static readonly List<TeslaCoilFx> _instances = new();
    private static readonly Dictionary<long, TeslaCoilFx> _byId = new();
    private static string _routeWorldKey;
    private static bool _subscribed;

    /// <summary>丧尸 instanceId → 躯干中心相对逻辑位置的高度（同类丧尸身高一致，量一次缓存）。</summary>
    private static readonly Dictionary<long, float> BodyOffset = new();

    public TeslaCoilFx(IntPtr p) : base(p) { }
    public TeslaCoilFx() { }

    public void Init(AssetBundle bundle, GameObject model)
    {
        try
        {
            _model = model.transform;
            var band = LoadMat(bundle, "Assets/TeslaCoilBundle/Fx_BoltBlue.mat");
            var glow = LoadMat(bundle, "Assets/TeslaCoilBundle/Fx_BoltGlow.mat");
            var core = LoadMat(bundle, "Assets/TeslaCoilBundle/Fx_BoltCore.mat");
            var disc = LoadMat(bundle, "Assets/TeslaCoilBundle/Fx_Disc.mat");
            if (band == null || glow == null || core == null || disc == null)
            {
                Trace("[TeslaFx] FAIL 特效材质缺失 band=" + (band != null) + " glow=" + (glow != null)
                      + " core=" + (core != null) + " disc=" + (disc != null));
                return;
            }
            if (TeslaFxRig.CameraProvider == null) TeslaFxRig.CameraProvider = ResolveMainCamera;
            _painter = new TeslaFxPainter(_model, band, core, glow, disc);
            if (!_instances.Contains(this)) _instances.Add(this);
            if (!_subscribed)
            {
                CoilFirePipeline.CoilFired += DispatchCoilFired;
                _subscribed = true;
            }
            _painter.Hide();
            _slot = _nextSlot++;
            _lastIdleTick = int.MinValue;
            _visible = true;
            _cachedPos = _model.position;
            _posWarmup = 3;
            _ready = true;
            if (_nextSlot <= 3)
                Trace("[TeslaFx] init ok pos=" + _cachedPos + " scale=" + _model.lossyScale.y);
        }
        catch (Exception e) { Trace("[TeslaFx] init: " + e.Message); }
    }

    public void OnEnable()
    {
        _lastIdleTick = int.MinValue;
        _lastFireSeed = int.MinValue;
    }

    public void OnDisable()
    {
        if (!_ready || _painter == null) return;
        _visible = false;
        _painter.SetVisible(false);
    }

    public void Update()
    {
        if (!_ready) return;
        try
        {
            var dt = Time.deltaTime;              // 缩放时间：放电节奏随暂停冻结
            var udt = Time.unscaledDeltaTime;     // 待机电弧用真实时间：暂停时也持续跳（冻帧的闪电像根铁丝）
            _t += udt;
            _ft += dt;
            _stateT += dt;
            if (_posWarmup > 0)
            {
                _posWarmup--;
                _cachedPos = _model.position;
            }
            _scanTimer -= dt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 0.3f;
                _cachedPos = _model.position;
                _hasTarget = TowerWorldCache.HasZombieInRange(_cachedPos, SearchRange, 0.25f);
            }
            _alert += ((_hasTarget ? 1f : 0f) - _alert) * Mathf.Clamp01(udt * 6f);

            var frame = Time.frameCount;
            if (frame != _fireFrame)
            {
                _fireFrame = frame;
                _prevFiringCount = _curFiringCount;
                _curFiringCount = 0;
            }

            // 只跟设备真实开火（与伤害同帧，链电已在事件里按实际受击清单建好）；冷却期的事件丢弃（设备间隔 2.2s 远大于整轮 0.6s）
            if (_syncFire && _state != FxState.Fire) Enter(FxState.Fire);
            _syncFire = false;

            if (_state != FxState.Idle) _curFiringCount++;
            var vis = _state == FxState.Idle
                ? TeslaFxRig.IsInView(_cachedPos + Vector3.up * 1.3f, 0.35f)
                : IsFireInView();
            if (!_camTraced && _posWarmup == 0)
            {
                _camTraced = true;
                var c = TeslaFxRig.ActiveCamera();
                Trace("[TeslaFx] cam=" + (c != null ? c.name + " depth=" + c.depth + " ortho=" + c.orthographic + " mask=0x" + c.cullingMask.ToString("X") : "null")
                      + " pos=" + _cachedPos + " vis=" + vis);
            }
            if (vis != _visible)
            {
                _visible = vis;
                _painter.SetVisible(vis);
                if (vis)
                {
                    _lastIdleTick = int.MinValue;
                    _lastFireSeed = int.MinValue;
                }
            }

            var reduced = _prevFiringCount > 12;
            switch (_state)
            {
                case FxState.Fire:
                {
                    if (_visible)
                    {
                        var intensity = Mathf.Clamp01(_stateT / 0.05f);
                        var seed = (int)(_ft / 0.04f);
                        if (seed != _lastFireSeed)
                        {
                            _lastFireSeed = seed;
                            _painter.DrawFire(_chain, seed, _t, intensity, reduced);
                        }
                        else
                        {
                            _painter.UpdateFireIntensity(intensity);
                        }
                    }
                    if (_stateT >= FireTime) Enter(FxState.Cooldown);
                    break;
                }
                case FxState.Cooldown:
                {
                    if (_visible)
                    {
                        var intensity = Mathf.Clamp01(1f - _stateT / CooldownTime);
                        var seed = (int)(_ft / 0.04f);
                        if (seed != _lastFireSeed)
                        {
                            _lastFireSeed = seed;
                            _painter.DrawFire(_chain, seed, _t, intensity, reduced);
                        }
                        else
                        {
                            _painter.UpdateFireIntensity(intensity);
                        }
                    }
                    if (_stateT >= CooldownTime) Enter(FxState.Idle);
                    break;
                }
                default:
                {
                    if (!_visible) break;
                    var count = _instances.Count;
                    var interval = count <= 16 ? 0.085f : count <= 32 ? 0.11f : 0.135f;
                    var phase = (_slot & 7) * (interval * 0.125f);
                    var tick = (int)((_t + phase) / interval);
                    if (tick != _lastIdleTick)
                    {
                        _lastIdleTick = tick;
                        _seed++;
                        _painter.DrawIdle((int)_seed, _t, _alert);
                    }
                    break;
                }
            }
        }
        catch (Exception e)
        {
            if (_errCount++ < 5) Trace("[TeslaFx] update: " + e.Message);
        }
    }

    internal static Camera ResolveMainCamera()
    {
        try
        {
            if (!BaseSingleton<BattleShowWorld>.IsInstanceCreated) return null;
            return BaseSingleton<BattleShowWorld>.Instance?._CameraManager?.main;
        }
        catch { return null; }
    }

    private bool IsFireInView()
    {
        if (TeslaFxRig.IsInView(_cachedPos + Vector3.up * 1.3f, 0.45f)) return true;
        for (var i = 0; i < _chain.Count; i++)
            if (TeslaFxRig.IsInView(_chain[i], 0.35f)) return true;
        return false;
    }

    private void Enter(FxState s)
    {
        _state = s;
        _stateT = 0f;
        if (s == FxState.Fire) _lastFireSeed = int.MinValue;
        if (s == FxState.Idle) _lastIdleTick = int.MinValue;    // 回待机立即画，不留空窗
    }

    private static void DispatchCoilFired(long furnitureId, IReadOnlyList<long> ids, IReadOnlyList<Vector3> pos)
    {
        if (ids == null || pos == null || ids.Count == 0) return;
        var wk = WorldGeneration.Key;
        if (wk != _routeWorldKey)
        {
            _routeWorldKey = wk;
            _byId.Clear();
            for (var i = _instances.Count - 1; i >= 0; i--)
                if (_instances[i] == null || !_instances[i]._ready) _instances.RemoveAt(i);
        }
        if (!_byId.TryGetValue(furnitureId, out var fx) || fx == null || !fx._ready)
        {
            fx = BindOwner(furnitureId);
            if (fx != null)
            {
                fx._boundId = furnitureId;
                _byId[furnitureId] = fx;
            }
        }
        if (fx != null && fx._ready) fx.HandleCoilFired(ids, pos);
    }

    private static TeslaCoilFx BindOwner(long furnitureId)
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

    /// <summary>只认本塔（该家具的 show 模型=本组件所在模型）：受击点=官方本次开火实际掉血的丧尸，取掉血瞬间的逻辑位置 + 躯干高。
    /// 位置在事件回调里立刻取齐（清单是逻辑侧复用的缓冲，下次开火即清）。</summary>
    private void HandleCoilFired(IReadOnlyList<long> ids, IReadOnlyList<Vector3> pos)
    {
        try
        {
            if (_model == null || !_ready) return;
            _hits.Clear();
            for (var i = 0; i < ids.Count && i < pos.Count; i++)
            {
                var p = pos[i];
                _hits.Add(p + Vector3.up * BodyHeightOf(ids[i], p));
            }
            _chain.Clear();
            _chain.AddRange(TeslaFxGeo.Chain(_hits, _model.position, null, float.MaxValue, TeslaFxPainter.MaxChain));
            _syncFire = _chain.Count > 0;
        }
        catch (Exception e) { if (_errCount++ < 5) Trace("[TeslaFx] fired: " + e.Message); }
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

    private static Vector3? OwnLogicPos(long furnitureId)
    {
        try
        {
            var a = BaseSingleton<BattleLogicWorld>.Instance?._AgentManager?.GetAgent(furnitureId);
            var dict = a != null ? a.agentComponentDictionary : null;
            if (dict == null) return null;
            var tc = dict.TryGetValue(Il2CppType.From(typeof(TransformComponent)), out var raw) ? raw?.TryCast<TransformComponent>() : null;
            return tc != null ? tc.Position : (Vector3?)null;
        }
        catch { return null; }
    }

    /// <summary>躯干中心高度=模型 Renderer 包围盒中心 − 逻辑位置；取不到模型时按 0.9m。
    /// 闪电落点用这个值，保证链电穿躯干而不是从头顶连过去。按丧尸 instanceId 缓存——受击即死的丧尸模型已回收，靠缓存值落点。
    /// internal static：光棱塔（PrismForward）复用同一份缓存与量法。</summary>
    internal static float BodyHeightOf(long id, Vector3 pos)
    {
        if (id != 0 && BodyOffset.TryGetValue(id, out var cached)) return cached;
        var off = 0.9f;
        try
        {
            var amm = BaseSingleton<BattleShowWorld>.Instance?._AgentModelManager;
            AgentModel m = null;
            if (amm != null)
            {
                try { m = amm.GetAgentModelByLogicInstanceId(id); } catch { }
                if (m == null) try { m = amm.GetAgentModel(id); } catch { }
            }
            var obj = m != null ? m.Obj : null;
            if (obj != null)
            {
                var rs = obj.GetComponentsInChildren<Renderer>();
                var has = false;
                var b = new Bounds();
                for (var i = 0; i < rs.Length; i++)
                {
                    var r = rs[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (has) b.Encapsulate(r.bounds);
                    else { b = r.bounds; has = true; }
                }
                if (has && b.size.y > 0.2f)
                    off = Mathf.Clamp(b.center.y - pos.y, 0.25f, 1.5f);
            }
        }
        catch { }
        if (id != 0)
        {
            if (BodyOffset.Count > 512) BodyOffset.Clear();
            BodyOffset[id] = off;
        }
        return off;
    }

    /// <summary>组件按 Type 索引直达（internal：光棱塔 PrismForward 复用）。</summary>
    internal static T GetComp<T>(BaseAgent a) where T : BaseEntity
    {
        try
        {
            var dict = a != null ? a.agentComponentDictionary : null;
            if (dict == null) return null;
            return dict.TryGetValue(Il2CppType.From(typeof(T)), out var raw) ? raw?.TryCast<T>() : null;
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
            Trace("[TeslaFx] mat " + name + ": " + e.Message);
            return null;
        }
    }

    public void OnDestroy()
    {
        _instances.Remove(this);
        if (_boundId != 0 && _byId.TryGetValue(_boundId, out var cur) && cur == this) _byId.Remove(_boundId);
        if (_instances.Count == 0 && _subscribed)
        {
            try { CoilFirePipeline.CoilFired -= DispatchCoilFired; } catch { }
            _subscribed = false;
            _byId.Clear();
        }
        try { if (_painter != null) _painter.Dispose(); }
        catch (Exception e) { Trace("[TeslaFx] dispose: " + e.Message); }
        _painter = null;
        _ready = false;
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
