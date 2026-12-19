using System;
using System.IO;
using BepInEx;
using Il2CppInterop.Runtime.Injection;
using SurvivalLog.DefenseShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>光棱塔模型供应：拦截 BattleResource.LoadGameObject 的 P_PrismTower 请求，
/// 用 bundle 里的 prefab 实例化，绑 bundle 贴图（按节点名定角色；材质由 TowerMaterials 用游戏 URP Lit 着色器 + 写死参数现场建），
/// 补官方模型根契约
///（DeviceModel，缺了就点不选），挂特效组件。退回主菜单后资源被引擎回收时自动从 bundle 重载（同线圈）。</summary>
internal static class PrismTowerModel
{
    private const float InstallScale = 0.50f;   // bundle 内 4.2m → 安装 2.1m
    private const string BundleResource = "SurvivalLog.RedAlertTowers.Resources.endlessguard_prism";

    /// <summary>外形参数（prefab 局部坐标，随安装缩放）：罩体罩住中心圆柱与镜组（底座四脚 r0.96 在 ±1.0 内），头栏锚在镜组顶上方。</summary>
    private static readonly DeviceModel.Shape PrismShape =
        new(new Vector3(2.0f, 4.2f, 2.0f), new Vector3(0f, 2.1f, 0f), 4.6f, 2.0f);

    private const string TexDir = "Assets/PrismTowerExternal/textures/01___Default_";

    private static bool _contractTraced;

    internal static GameObject Template { get; private set; }

    private static AssetBundle _bundle;
    private static Texture2D _albedo1, _normal1, _ao1, _albedo2, _normal2, _ao2, _albedo3;
    private static Material _sharedBodyMat, _sharedMetalMat, _sharedGlassMat;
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
            inst.name = "PrismTower";

            if (root != null)
            {
                inst.transform.SetParent(root.transform, false);
                if (localPos.HasValue) inst.transform.localPosition = localPos.Value;
                if (localEuler.HasValue) inst.transform.localEulerAngles = localEuler.Value;
                inst.transform.localScale = localScale.HasValue
                    ? localScale.Value * InstallScale
                    : Vector3.one * InstallScale;
            }
            else
            {
                if (localPos.HasValue) inst.transform.position = localPos.Value;
                if (localEuler.HasValue) inst.transform.eulerAngles = localEuler.Value;
                inst.transform.localScale = Vector3.one * InstallScale;
            }

            ApplyMaterials(inst);
            var contract = DeviceModel.Finalize(inst, PrismShape, "prism", out _);   // 官方根契约（选取/耐久/修理/藤蔓的前提）
            AttachFx(inst);                                                         // 特效后挂：不进 ModelAnimator.Renderers
            if (!_contractTraced)
            {
                _contractTraced = true;
                Trace("[Prism] contract: " + contract);
            }
            _spawned++;
            if (_spawned <= 3)
                Trace("[Prism] model supplied #" + _spawned + " pos=" + inst.transform.position
                      + " scale=" + inst.transform.localScale);
            return inst;
        }
        catch (Exception e)
        {
            Trace("[Prism] supply: " + e.Message);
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
                Trace("[Prism] assets reclaimed by scene unload, reloaded from bundle: prefab=" + (Template != null)
                      + " tex=" + (_albedo1 != null) + "/" + (_normal2 != null) + "/" + (_albedo3 != null));
            }
            catch (Exception e) { Trace("[Prism] reload: " + e.Message); }
            return;
        }
        _loaded = true;
        try
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<PrismTowerFx>())
                ClassInjector.RegisterTypeInIl2Cpp<PrismTowerFx>();

            var path = Path.Combine(Paths.PluginPath, "RedAlertTowers", "assets", "endlessguard_prism");
            TeslaCoilModel.EnsureBundleFile(BundleResource, path, "Prism");
            if (!File.Exists(path))
            {
                Trace("[Prism] bundle missing: " + path);
                return;
            }
            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null)
            {
                Trace("[Prism] LoadFromFile null: " + path);
                return;
            }

            LoadAssets();
            if (Template != null)
                Trace("[Prism] bundle loaded prefab=" + Template.name + " tex=" + (_albedo1 != null)
                      + "/" + (_normal2 != null) + "/" + (_albedo3 != null));
        }
        catch (Exception e)
        {
            if (!_loadTraced)
            {
                _loadTraced = true;
                Trace("[Prism] load: " + e.Message);
            }
        }
    }

    private static void LoadAssets()
    {
        _sharedBodyMat = null;
        _sharedMetalMat = null;
        _sharedGlassMat = null;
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
        {
            Trace("[Prism] prefab missing in bundle");
            return;
        }
        _albedo1 = LoadTex(TexDir + "1001_albedo.jpg");
        _normal1 = LoadTex(TexDir + "1001_normal.png");
        _ao1 = LoadTex(TexDir + "1001_AO.jpg");
        _albedo2 = LoadTex(TexDir + "1002_albedo.jpg");
        _normal2 = LoadTex(TexDir + "1002_normal.png");
        _ao2 = LoadTex(TexDir + "1002_AO.jpg");
        _albedo3 = LoadTex(TexDir + "1003_albedo.jpg");
    }

    /// <summary>按节点名绑材质（贴图与离线自测 / 图标的 EGPrismMaterials.Apply 同一套）：Body=1001；HeadLower / MirrorFrame=1002 金属件；
    /// PillarGlass / MirrorGlass=1003。参数写死在 Spec 里，观感只在这里调；金属度压低不取 0.70——纯金属面夜里没有可反射的环境会发黑
    ///（2026-12-19 实机）。玻璃也按不透明面建（TowerMaterials 只出不透明面）。</summary>
    internal static void ApplyMaterials(GameObject inst)
    {
        try
        {
            var rs = inst.GetComponentsInChildren<MeshRenderer>();
            for (var i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                var n = r.gameObject.name;
                var isGlass = n == "PillarGlass" || n == "MirrorGlass";
                Material m;
                if (isGlass)
                {
                    m = _sharedGlassMat;
                    if (m == null)
                    {
                        m = TowerMaterials.Create(new TowerMaterials.Spec("Prism_Glass", Color.white, 0f, 0.80f, _albedo3));
                        if (m == null) return;   // 着色器没拿到：保留模型包的占位材质，原因见 [Lit] 那行 trace
                        _sharedGlassMat = m;
                    }
                }
                else
                {
                    var isBody = n == "Body";
                    m = isBody ? _sharedBodyMat : _sharedMetalMat;
                    if (m == null)
                    {
                        m = TowerMaterials.Create(isBody
                            ? new TowerMaterials.Spec("Prism_Body", new Color(1.55f, 1.40f, 1.40f), 0.05f, 0.40f, _albedo1, _normal1, _ao1)
                            : new TowerMaterials.Spec("Prism_Metal", new Color(1.08f, 1.08f, 1.08f), 0.20f, 0.55f, _albedo2, _normal2, _ao2));
                        if (m == null) return;
                        if (isBody) _sharedBodyMat = m;
                        else _sharedMetalMat = m;
                    }
                }
                r.sharedMaterial = m;
            }
        }
        catch (Exception e) { Trace("[Prism] material: " + e.Message); }
    }

    private static void AttachFx(GameObject inst)
    {
        try
        {
            if (inst.GetComponent<PrismTowerFx>() != null) return;
            var fx = inst.AddComponent<PrismTowerFx>();
            fx.Init(_bundle, inst);
        }
        catch (Exception e) { Trace("[Prism] fx: " + e.Message); }
    }

    private static Texture2D LoadTex(string name)
    {
        try
        {
            var o = _bundle.LoadAsset(name);
            return o == null ? null : o.TryCast<Texture2D>();
        }
        catch { return null; }
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
