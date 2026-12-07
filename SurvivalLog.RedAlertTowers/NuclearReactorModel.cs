using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站模型供应：拦截 BattleResource.LoadGameObject 的 P_NuclearReactor 请求，
/// 用体素复刻 bundle 里的 prefab 实例化（网格自带顶点色材质：不换材质），补默认根契约
///（根下没有 Collider 时按渲染包围盒加 BoxCollider，待实机校正），挂堆芯辉光特效组件。
/// 退回主菜单后资源被引擎回收时自动从 bundle 重载（同光棱塔）。</summary>
internal static class NuclearReactorModel
{
    private const float InstallScale = 0.30f;
    private const float YawOffset = 30f;
    private const string BundleResource = "SurvivalLog.RedAlertTowers.Resources.redalert_nuclear_reactor";

    private static GameObject Template;

    private static AssetBundle _bundle;
    private static bool _loaded, _armed, _loadTraced;
    private static int _spawned;
    private static readonly HashSet<string> _applianceTraced = new();
    private static bool _colliderTraced;

    internal static void Arm() => _armed = true;

    /// <summary>Harmony postfix 进入点。返回 null=未接管（调用方还原官方结果）。
    /// 实例化之后的包围盒、根契约各自包 try：它们失败只落 trace，模型照常返回；其余步骤失败则销毁已建出的实例再返回 null
    ///（不然它会留在场景里，官方又另出兜底盒）。</summary>
    internal static GameObject Supply(string path, GameObject root, bool worldStays,
        Vector3? localPos, Vector3? localEuler, Vector3? localScale)
    {
        if (!_armed) return null;
        if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return null;
        GameObject inst = null;
        try
        {
            EnsureLoaded();
            if (Template == null) return null;

            var obj = Object.Instantiate(Template);
            inst = obj == null ? null : obj.TryCast<GameObject>();
            if (inst == null) return null;
            inst.name = "NuclearReactor";

            Bounds? box = null;
            try { box = RootBounds(inst); }
            catch (Exception e) { Trace("[Nuclear] bounds: " + e.GetType().Name + ": " + e.Message + " path=" + path); }

            var yaw = new Vector3(0f, YawOffset, 0f);
            if (root != null)
            {
                inst.transform.SetParent(root.transform, false);
                if (localPos.HasValue) inst.transform.localPosition = localPos.Value;
                inst.transform.localEulerAngles = localEuler.HasValue ? localEuler.Value + yaw : yaw;
                inst.transform.localScale = localScale.HasValue
                    ? localScale.Value * InstallScale
                    : Vector3.one * InstallScale;
            }
            else
            {
                if (localPos.HasValue) inst.transform.position = localPos.Value;
                inst.transform.eulerAngles = localEuler.HasValue ? localEuler.Value + yaw : yaw;
                inst.transform.localScale = Vector3.one * InstallScale;
            }

            try { FinalizeRoot(inst, box); }
            catch (Exception e) { Trace("[Nuclear] root: " + e.GetType().Name + ": " + e.Message + " path=" + path); }
            _spawned++;
            if (_spawned <= 3)
                Trace("[Nuclear] model supplied #" + _spawned + " pos=" + inst.transform.position
                      + " scale=" + inst.transform.localScale);
            AttachFx(inst);
            return inst;
        }
        catch (Exception e)
        {
            Trace("[Nuclear] supply: " + e.GetType().Name + ": " + e.Message + " path=" + path);
            if (inst != null) Object.Destroy(inst);
            return null;
        }
    }

    private static void EnsureLoaded()
    {
        if (_loaded)
        {
            if (Template != null) return;
            if (_bundle == null) return;
            try
            {
                LoadAssets();
                Trace("[Nuclear] assets reclaimed by scene unload, reloaded from bundle: prefab=" + (Template != null));
            }
            catch (Exception e) { Trace("[Nuclear] reload: " + e.GetType().Name + ": " + e.Message); }
            return;
        }
        _loaded = true;
        try
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<NuclearReactorFx>())
                ClassInjector.RegisterTypeInIl2Cpp<NuclearReactorFx>();

            var path = Path.Combine(Paths.PluginPath, "RedAlertTowers", "assets", "redalert_nuclear_reactor");
            TeslaCoilModel.EnsureBundleFile(BundleResource, path, "Nuclear");
            if (!File.Exists(path))
            {
                Trace("[Nuclear] bundle missing: " + path);
                return;
            }
            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null)
            {
                Trace("[Nuclear] LoadFromFile null: " + path);
                return;
            }

            LoadAssets();
            if (Template != null)
                Trace("[Nuclear] bundle loaded prefab=" + Template.name);
        }
        catch (Exception e)
        {
            if (!_loadTraced)
            {
                _loadTraced = true;
                Trace("[Nuclear] load: " + e.GetType().Name + ": " + e.Message);
            }
        }
    }

    private static void LoadAssets()
    {
        var names = _bundle.GetAllAssetNames();
        for (var i = 0; i < names.Length; i++)
        {
            var n = names[i];
            if (!n.ToLowerInvariant().EndsWith(".prefab")) continue;
            var o = _bundle.LoadAsset(n);
            Template = o == null ? null : o.TryCast<GameObject>();
            break;
        }
        if (Template == null)
            Trace("[Nuclear] prefab missing in bundle");
    }

    /// <summary>全部 Renderer 包围盒在根局部系的合包围盒，没有渲染器时为 null。必须在实例挂父、旋转缩放之前调：
    /// 那时实例在世界原点、单位变换，世界包围盒的八角点转回根局部系就是模型自身的包围盒。</summary>
    private static Bounds? RootBounds(GameObject inst)
    {
        var t = inst.transform;
        var b = default(Bounds);
        var has = false;
        var rs = inst.GetComponentsInChildren<Renderer>(true);
        for (var i = 0; i < rs.Length; i++)
        {
            var wb = rs[i].bounds;
            for (var c = 0; c < 8; c++)
            {
                var p = t.InverseTransformPoint(new Vector3(
                    (c & 1) == 0 ? wb.min.x : wb.max.x, (c & 2) == 0 ? wb.min.y : wb.max.y,
                    (c & 4) == 0 ? wb.min.z : wb.max.z));
                if (has) b.Encapsulate(p);
                else { b = new Bounds(p, Vector3.zero); has = true; }
            }
        }
        if (!has) return null;
        return b;
    }

    /// <summary>默认根契约：根下没有任何 Collider 时在根上加 BoxCollider，中心与尺寸取全部 Renderer 包围盒在根局部系的值
    ///（没有包围盒就只加、不设中心与尺寸）。碰撞盒第一次落定（新加或已有）后打一条 collider trace，之后不再打：
    /// 是 BoxCollider 打中心与尺寸，否则只打类型名。</summary>
    internal static void FinalizeRoot(GameObject inst, Bounds? box)
    {
        var col = inst.GetComponentInChildren<Collider>(true);
        if (col == null)
        {
            var add = inst.AddComponent<BoxCollider>();
            if (box.HasValue)
            {
                add.center = box.Value.center;
                add.size = box.Value.size;
            }
            col = add;
        }
        if (_colliderTraced) return;
        _colliderTraced = true;
        try
        {
            var boxCol = col.TryCast<BoxCollider>();
            Trace(boxCol != null
                ? "[Nuclear] collider center=" + boxCol.center + " size=" + boxCol.size
                : "[Nuclear] collider type=" + col.GetIl2CppType().Name);
        }
        catch (Exception e) { Trace("[Nuclear] collider trace: " + e.GetType().Name + ": " + e.Message); }
    }

    private static void AttachFx(GameObject inst)
    {
        try
        {
            if (inst.GetComponent<NuclearReactorFx>() != null) return;
            var fx = inst.AddComponent<NuclearReactorFx>();
            fx.Init(_bundle, inst);
        }
        catch (Exception e) { Trace("[Nuclear] fx: " + e.GetType().Name + ": " + e.Message); }
    }

    /// <summary>官方家电组件树取证（只读）：path 含 P_FuelPowered / P_ElectricalTransformer 且 obj 非空时打一条组件树 trace，
    /// 每个路径每会话只打第一条；任何异常只落 trace、不外抛。
    /// 包围盒那一段单独包：失败打 bounds=?，根下没有 Renderer 打 bounds=none，其余字段照常打出——这条行是校正根契约的唯一输入，
    /// 本会话没有第二次。</summary>
    internal static void TraceApplianceOnce(string path, GameObject obj)
    {
        try
        {
            if (obj == null || path == null
                || (path.IndexOf("P_FuelPowered", StringComparison.Ordinal) < 0
                    && path.IndexOf("P_ElectricalTransformer", StringComparison.Ordinal) < 0))
                return;
            if (!_applianceTraced.Add(path)) return;

            var b = default(Bounds);
            var has = false;
            var boundsFailed = false;
            try
            {
                var rs = obj.GetComponentsInChildren<Renderer>(true);
                for (var i = 0; i < rs.Length; i++)
                {
                    if (has) b.Encapsulate(rs[i].bounds);
                    else { b = rs[i].bounds; has = true; }
                }
            }
            catch (Exception e)
            {
                boundsFailed = true;
                Trace("[Nuclear] appliance bounds: " + e.GetType().Name + ": " + e.Message + " path=" + path);
            }

            var t = obj.transform;
            var sb = new StringBuilder();
            for (var i = 0; i < t.childCount; i++)
            {
                var child = t.GetChild(i);
                if (i > 0) sb.Append(';');
                sb.Append(child.name).Append(':').Append(CompsOf(child.gameObject));
            }
            Trace("[Nuclear] appliance " + path + ": root=" + CompsOf(obj) + "; layer=" + obj.layer
                  + "; scale=" + t.localScale + "; bounds="
                  + (boundsFailed ? "?" : has ? "center=" + b.center + " size=" + b.size : "none")
                  + "; children=" + sb);
        }
        catch (Exception e) { Trace("[Nuclear] appliance trace: " + e.GetType().Name + ": " + e.Message + " path=" + path); }
    }

    /// <summary>节点上的组件类型名清单（il2cpp 类型名，逗号分隔，缺失组件记 null）。</summary>
    private static string CompsOf(GameObject go)
    {
        var comps = go.GetComponents<Component>();
        var sb = new StringBuilder();
        for (var i = 0; i < comps.Length; i++)
        {
            if (i > 0) sb.Append(',');
            var c = comps[i];
            sb.Append(c == null ? "null" : c.GetIl2CppType().Name);
        }
        return sb.ToString();
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
