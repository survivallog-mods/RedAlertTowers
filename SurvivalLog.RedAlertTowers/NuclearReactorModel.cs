using System;
using System.IO;
using BepInEx;
using SurvivalLog.DefenseShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站模型供应：拦截 BattleResource.LoadGameObject 的 P_NuclearReactor 请求，
/// 用 bundle 里的 3D 模型 prefab 实例化（作者生成的 RA2 核电站模型，真几何体；材质是包里自带的专用材质 EG/StudioLit，
/// 主光烘在材质里、不依赖场景的灯），补官方模型根契约。退回主菜单后资源被引擎回收时自动从 bundle 重载（同光棱塔）。</summary>
internal static class NuclearReactorModel
{
    /// <summary>模型在包里已按米建模（占地 3.0 m 见方、高 1.17 m），不再缩放。</summary>
    private const float InstallScale = 1f;
    /// <summary>外形参数（模型根局部坐标，米）：罩体罩住整块占地，高度到塔顶；点选框与导航障碍都用它。</summary>
    private static readonly DeviceModel.Shape ReactorShape =
        new(new Vector3(3.0f, 1.25f, 3.0f), new Vector3(0f, 0.62f, 0f), 1.6f, 0.6f);
    private const string BundleResource = "SurvivalLog.RedAlertTowers.Resources.redalert_nuclear_reactor";

    private static GameObject Template;

    private static AssetBundle _bundle;
    private static bool _loaded, _armed, _loadTraced;
    private static int _spawned;
    private static bool _contractTraced;

    internal static void Arm() => _armed = true;

    /// <summary>Harmony postfix 进入点。返回 null=未接管（调用方还原官方结果）。
    /// 根契约单独包 try：失败只落 trace，模型照常返回；其余步骤失败则销毁已建出的实例再返回 null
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

            if (root != null)
            {
                inst.transform.SetParent(root.transform, false);
                if (localPos.HasValue) inst.transform.localPosition = localPos.Value;
                inst.transform.localScale = localScale.HasValue
                    ? localScale.Value * InstallScale
                    : Vector3.one * InstallScale;
            }
            else
            {
                if (localPos.HasValue) inst.transform.position = localPos.Value;
                inst.transform.localScale = Vector3.one * InstallScale;
            }
            try { FinalizeRoot(inst); }
            catch (Exception e) { Trace("[Nuclear] root: " + e.GetType().Name + ": " + e.Message + " path=" + path); }
            _spawned++;
            if (_spawned <= 3)
                Trace("[Nuclear] model supplied #" + _spawned + " pos=" + inst.transform.position
                      + " scale=" + inst.transform.localScale);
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

    /// <summary>官方模型根契约（选取 / 悬停耐久 / 拆除搬动的前提，做法同两座塔）：罩体碰撞体、ShowState、ModelAnimator、
    /// HeadBar / CenterPoint 锚点、NavMeshObstacle、全链 Furniture 层——缺层射线打不到，缺 ModelAnimator 碰撞体不登记、点不选。
    /// 契约摘要每会话打一次。</summary>
    internal static void FinalizeRoot(GameObject inst)
    {
        var contract = DeviceModel.Finalize(inst, ReactorShape, "nuclear", out _);
        if (_contractTraced) return;
        _contractTraced = true;
        Trace("[Nuclear] contract: " + contract);
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
