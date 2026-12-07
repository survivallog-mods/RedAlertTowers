using System;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 核电站特效组件（挂模型根）：堆芯液面上一张朝上的加色面片（CoreGlow）——开机且有料时 α 在 0.25～0.5 之间按 2 秒周期呼吸，
/// 关机或缺料时 α 0.06 静止，是开关机的可视指示。每 0.25 秒读一次状态（PowerManager.GetGeneratorState + 燃料组件 HasFuel）；
/// 本模型对应哪座核电站的找法同光棱塔 IsOwnModel（按模型实例比对，模型解析不到退回位姿比对）。异常只落 trace，不关组件。
/// </summary>
internal sealed class NuclearReactorFx : MonoBehaviour
{
    /// <summary>面片半边长 / 堆芯液面高度（包内单位，随根缩放）。</summary>
    private const float HalfSize = 1.35f, CoreY = 1.70f;

    /// <summary>运行中呼吸的 α 下限 / 上限；关机或缺料时的静止 α。</summary>
    private const float AlphaMin = 0.25f, AlphaMax = 0.5f, AlphaOff = 0.06f;

    /// <summary>呼吸周期 / 状态轮询间隔（秒）。</summary>
    private const float Period = 2f, PollSeconds = 0.25f;

    private Transform _model;
    private Mesh _mesh;
    private Material _mat;
    private Color _color;
    private float _t, _pollTimer;
    private bool _on, _ready, _boundTraced;
    private int _errCount;

    public NuclearReactorFx(IntPtr p) : base(p) { }
    public NuclearReactorFx() { }

    public void Init(AssetBundle bundle, GameObject model)
    {
        try
        {
            _model = model.transform;
            var src = LoadMat(bundle, "Assets/NuclearReactorBundle/Fx_NuclearGlow.mat");
            if (src == null)
            {
                Trace("[NuclearFx] FAIL 特效材质缺失");
                return;
            }
            _color = new Color(0.49f, 1f, 0.37f, AlphaOff);
            _mat = new Material(src);
            _mat.SetColor("_Color", _color);

            _mesh = new Mesh { name = "CoreGlow" };
            _mesh.vertices = new[]
            {
                new Vector3(-HalfSize, 0f, -HalfSize), new Vector3(-HalfSize, 0f, HalfSize),
                new Vector3(HalfSize, 0f, HalfSize), new Vector3(HalfSize, 0f, -HalfSize)
            };
            _mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
            var go = new GameObject("CoreGlow");
            go.transform.SetParent(_model, false);
            go.transform.localPosition = new Vector3(0f, CoreY, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _ready = true;
            Trace("[NuclearFx] init ok pos=" + _model.position + " scale=" + _model.lossyScale.y);
        }
        catch (Exception e) { Trace("[NuclearFx] init: " + e.GetType().Name + ": " + e.Message); }
    }

    public void Update()
    {
        if (!_ready) return;
        try
        {
            var udt = Time.unscaledDeltaTime;
            _t += udt;
            _pollTimer -= udt;
            if (_pollTimer <= 0f)
            {
                _pollTimer = PollSeconds;
                Poll();
            }
            var a = _on ? Mathf.Lerp(AlphaMin, AlphaMax, 0.5f + 0.5f * Mathf.Sin(Mathf.PI * 2f * _t / Period)) : AlphaOff;
            if (a == _color.a) return;
            _color.a = a;
            _mat.SetColor("_Color", _color);
        }
        catch (Exception e)
        {
            if (_errCount++ < 5) Trace("[NuclearFx] update: " + e.GetType().Name + ": " + e.Message);
        }
    }

    /// <summary>读一次运行状态：开机（PowerManager.GetGeneratorState）且有料（燃料组件 HasFuel）；找不到本模型的核电站按未运行。
    /// 第一次找到时打一条 bound trace，之后不再打。</summary>
    private void Poll()
    {
        var f = FindOwn();
        var on = false;
        if (f != null)
        {
            var comp = NuclearFuelGate.ComponentOf(f);
            var power = BaseSingleton<BattleLogicWorld>.Instance?._PowerManager;
            on = comp != null && power != null && power.GetGeneratorState(f.InstanceId) && comp.HasFuel();
        }
        _on = on;
        if (f == null || _boundTraced) return;
        _boundTraced = true;
        Trace("[NuclearFx] bound id=" + f.InstanceId + " on=" + _on);
    }

    /// <summary>找本组件所在模型对应的那座核电站：遍历全部逻辑体，配置行 ID 是核电站的再转家具，谁的 show 模型就是本模型。</summary>
    private Furniture FindOwn()
    {
        if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated) return null;
        var all = BaseSingleton<BattleLogicWorld>.Instance?._AgentManager?.GetAllAgent();
        if (all == null) return null;
        for (var i = 0; i < all.Count; i++)
        {
            var a = all[i];
            if (a == null || a.AgentConfigId != NuclearFuelMath.Id) continue;
            var f = a.TryCast<Furniture>();
            if (f != null && IsOwnModel(f)) return f;
        }
        return null;
    }

    /// <summary>这座家具的 show 模型是否就是本组件所在的模型根（按模型实例比对，相邻核电站不会串台；模型解析不到退回位姿比对）。</summary>
    private bool IsOwnModel(Furniture f)
    {
        GameObject obj = null;
        try
        {
            var amm = BaseSingleton<BattleShowWorld>.Instance?._AgentModelManager;
            if (amm != null)
            {
                var id = f.InstanceId;
                AgentModel m = null;
                if (f.ShowInstanceId != 0) try { m = amm.GetAgentModel(f.ShowInstanceId); } catch { }
                if (m == null) try { m = amm.GetAgentModelByLogicInstanceId(id); } catch { }
                if (m == null) try { m = amm.GetAgentModel(id); } catch { }
                if (m != null) obj = m.Obj;
            }
        }
        catch { }
        if (obj != null) return obj == gameObject;
        var p = TeslaCoilFx.GetComp<TransformComponent>(f)?.Position;
        if (p == null) return false;
        var d = p.Value - _model.position;
        return d.x * d.x + d.z * d.z <= 1f;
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
            Trace("[NuclearFx] mat " + name + ": " + e.GetType().Name + ": " + e.Message);
            return null;
        }
    }

    public void OnDestroy()
    {
        _ready = false;
        try { if (_mesh != null) Destroy(_mesh); }
        catch (Exception e) { Trace("[NuclearFx] dispose: " + e.GetType().Name + ": " + e.Message); }
        try { if (_mat != null) Destroy(_mat); }
        catch (Exception e) { Trace("[NuclearFx] dispose: " + e.GetType().Name + ": " + e.Message); }
        _mesh = null;
        _mat = null;
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
