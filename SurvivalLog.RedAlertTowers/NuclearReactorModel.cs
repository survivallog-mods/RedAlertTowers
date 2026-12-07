using System;
using System.IO;
using BepInEx;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站模型供应：拦截 BattleResource.LoadGameObject 的 P_NuclearReactor 请求，
/// 用体素复刻 bundle 里的 prefab 实例化（网格自带顶点色材质：不换材质、不挂特效），补默认根契约
///（根下没有 Collider 时按渲染包围盒加 BoxCollider，待实机校正）。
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

    internal static void Arm() => _armed = true;

    /// <summary>Harmony postfix 进入点。返回 null=未接管（调用方还原官方结果）。</summary>
    internal static GameObject Supply(string path, GameObject root, bool worldStays,
        Vector3? localPos, Vector3? localEuler, Vector3? localScale)
    {
        if (!_armed) return null;
        if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return null;
        try
        {
            EnsureLoaded();
            if (Template == null) return null;

            var obj = Object.Instantiate(Template);
            var inst = obj == null ? null : obj.TryCast<GameObject>();
            if (inst == null) return null;
            inst.name = "NuclearReactor";

            var box = RootBounds(inst);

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

            EnsureCollider(inst, box);
            _spawned++;
            if (_spawned <= 3)
                Trace("[Nuclear] model supplied #" + _spawned + " pos=" + inst.transform.position
                      + " scale=" + inst.transform.localScale);
            return inst;
        }
        catch (Exception e)
        {
            Trace("[Nuclear] supply: " + e.Message);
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
            catch (Exception e) { Trace("[Nuclear] reload: " + e.Message); }
            return;
        }
        _loaded = true;
        try
        {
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
                Trace("[Nuclear] load: " + e.Message);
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

    /// <summary>默认根契约：根下没有任何 Collider 时在根上加 BoxCollider，中心与尺寸取全部 Renderer 包围盒在根局部系的值。</summary>
    private static void EnsureCollider(GameObject inst, Bounds? box)
    {
        if (inst.GetComponentInChildren<Collider>(true) != null) return;
        var col = inst.AddComponent<BoxCollider>();
        if (!box.HasValue) return;
        col.center = box.Value.center;
        col.size = box.Value.size;
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
