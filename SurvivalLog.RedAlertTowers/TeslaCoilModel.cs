using System;
using System.IO;
using BepInEx;
using Il2CppInterop.Runtime.Injection;
using SurvivalLog.DefenseShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>磁暴线圈模型供应：拦截 BattleResource.LoadGameObject 的 P_TeslaCoil 请求，
/// 用 bundle 里的 prefab 实例化，克隆游戏 URP Lit 绑 bundle 贴图，补官方模型根契约（DeviceModel，缺了就点不选），
/// 挂攻击特效组件。</summary>
internal static class TeslaCoilModel
{
    private const float InstallScale = 0.56f;   // bundle 内 4.1m → 安装 2.3m
    private const string BundleResource = "SurvivalLog.RedAlertTowers.Resources.endlessguard_tesla";

    /// <summary>外形参数（prefab 局部坐标，随安装缩放）：罩体罩住塔身与红板，头栏锚在球顶上方。</summary>
    private static readonly DeviceModel.Shape CoilShape =
        new(new Vector3(1.4f, 4.1f, 1.4f), new Vector3(0f, 2.05f, 0f), 4.5f, 2.0f);

    private static bool _contractTraced;

    internal static GameObject Template { get; private set; }

    private static AssetBundle _bundle;
    private static Texture2D _albedo1, _normal1, _ao1, _albedo2, _ao2;
    private static Material _urpLit, _sharedMetalMat, _sharedBodyMat;
    private static bool _loaded, _armed, _loadTraced, _matTraced;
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
            inst.name = "TeslaCoil";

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

            ApplyMaterials(inst, force: false);
            var contract = DeviceModel.Finalize(inst, CoilShape, "coil", out _);   // 官方根契约（选取/耐久/修理/藤蔓的前提）
            AttachFx(inst);                                                        // 特效壳后挂：不进 ModelAnimator.Renderers
            if (!_contractTraced)
            {
                _contractTraced = true;
                Trace("[Coil] contract: " + contract);
            }
            _spawned++;
            if (_spawned <= 3)
                Trace("[Coil] model supplied #" + _spawned + " pos=" + inst.transform.position
                      + " scale=" + inst.transform.localScale);
            return inst;
        }
        catch (Exception e)
        {
            Trace("[Coil] supply: " + e.Message);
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
                Trace("[Coil] assets reclaimed by scene unload, reloaded from bundle: prefab=" + (Template != null)
                      + " tex=" + (_albedo1 != null) + "/" + (_normal1 != null) + "/" + (_ao2 != null));
            }
            catch (Exception e) { Trace("[Coil] reload: " + e.Message); }
            return;
        }
        _loaded = true;
        try
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<TeslaCoilFx>())
                ClassInjector.RegisterTypeInIl2Cpp<TeslaCoilFx>();

            var path = Path.Combine(Paths.PluginPath, "RedAlertTowers", "assets", "endlessguard_tesla");
            EnsureBundleFile(BundleResource, path, "Coil");
            if (!File.Exists(path))
            {
                Trace("[Coil] bundle missing: " + path);
                return;
            }
            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null)
            {
                Trace("[Coil] LoadFromFile null: " + path);
                return;
            }

            LoadAssets();
            if (Template != null)
                Trace("[Coil] bundle loaded prefab=" + Template.name + " tex=" + (_albedo1 != null)
                      + "/" + (_normal1 != null) + "/" + (_ao2 != null));
        }
        catch (Exception e)
        {
            if (!_loadTraced)
            {
                _loadTraced = true;
                Trace("[Coil] load: " + e.Message);
            }
        }
    }

    internal static void EnsureBundleFile(string resource, string path, string tag)
    {
        try
        {
            using var s = typeof(TeslaCoilModel).Assembly.GetManifestResourceStream(resource);
            if (s == null)
            {
                Trace("[" + tag + "] bundle resource missing: " + resource);
                return;
            }
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length == s.Length) return;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp)) s.CopyTo(fs);
            File.Move(tmp, path, true);
            Trace("[" + tag + "] bundle extracted: " + path + " (" + s.Length + " bytes)");
        }
        catch (Exception e) { Trace("[" + tag + "] extract bundle: " + e.Message); }
    }

    private static void LoadAssets()
    {
        _sharedMetalMat = null;
        _sharedBodyMat = null;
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
            Trace("[Coil] prefab missing in bundle");
            return;
        }
        _albedo1 = LoadTex("Assets/TeslaCoilExternal/textures/07___Default_1001_albedo.jpg");
        _normal1 = LoadTex("Assets/TeslaCoilExternal/textures/07___Default_1001_normal.png");
        _ao1 = LoadTex("Assets/TeslaCoilExternal/textures/07___Default_1001_AO.jpg");
        _albedo2 = LoadTex("Assets/TeslaCoilExternal/textures/07___Default_1002_albedo.jpg");
        _ao2 = LoadTex("Assets/TeslaCoilExternal/textures/07___Default_1002_AO.jpg");
    }

    internal static void ApplyMaterials(GameObject inst, bool force)
    {
        try
        {
            if (_urpLit == null || force)
            {
                _urpLit = FindLit();
                _sharedMetalMat = null;
                _sharedBodyMat = null;
            }
            if (_urpLit == null)
            {
                if (!_matTraced)
                {
                    _matTraced = true;
                    Trace("[Coil] 找不到 URP Lit 模板，保留占位材质（可能显示异常）");
                }
                return;
            }
            var rs = inst.GetComponentsInChildren<MeshRenderer>();
            for (var i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                var oldName = r.sharedMaterial != null ? r.sharedMaterial.name : "";
                var isMetal = oldName.Contains("Metal") || oldName.Contains("Ball");
                var m = isMetal ? _sharedMetalMat : _sharedBodyMat;
                if (m == null)
                {
                    m = CloneLit(_urpLit);
                    var albedo = isMetal ? _albedo2 : _albedo1;
                    var ao = isMetal ? _ao2 : _ao1;
                    if (albedo != null) m.SetTexture("_BaseMap", albedo);
                    if (ao != null)
                    {
                        m.SetTexture("_OcclusionMap", ao);
                        m.EnableKeyword("_OCCLUSIONMAP");
                    }
                    if (isMetal)
                    {
                        m.SetColor("_BaseColor", Color.white);
                        m.SetFloat("_Metallic", 0.70f);
                        m.SetFloat("_Smoothness", 0.74f);
                        _sharedMetalMat = m;
                    }
                    else
                    {
                        m.SetColor("_BaseColor", new Color(1.55f, 1.40f, 1.40f));
                        m.SetFloat("_Metallic", 0.10f);
                        m.SetFloat("_Smoothness", 0.45f);
                        if (_normal1 != null)
                        {
                            m.SetTexture("_BumpMap", _normal1);
                            m.EnableKeyword("_NORMALMAP");
                        }
                        _sharedBodyMat = m;
                    }
                }
                r.sharedMaterial = m;
            }
        }
        catch (Exception e) { Trace("[Coil] material: " + e.Message); }
    }

    private static void AttachFx(GameObject inst)
    {
        try
        {
            if (inst.GetComponent<TeslaCoilFx>() != null) return;
            var fx = inst.AddComponent<TeslaCoilFx>();
            fx.Init(_bundle, inst);
        }
        catch (Exception e) { Trace("[Coil] fx: " + e.Message); }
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

    /// <summary>场景内任一 URP Lit 材质作克隆模板（internal：光棱塔 PrismTowerModel 复用）。选到的模板记一行 trace——
    /// 它是玩家场景里顺手抓的，各家不同，塔身颜色出问题先看这行。</summary>
    internal static Material FindLit()
    {
        Material fallback = null;
        var rs = Object.FindObjectsOfType<Renderer>();
        for (var i = 0; i < rs.Length; i++)
        {
            var m = rs[i] != null ? rs[i].sharedMaterial : null;
            if (m == null || m.shader == null) continue;
            var sn = m.shader.name;
            if (sn == "Universal Render Pipeline/Lit") return TraceTemplate(m);
            if (fallback == null && sn != null
                && sn.IndexOf("Universal Render Pipeline", StringComparison.OrdinalIgnoreCase) >= 0
                && m.HasProperty("_BaseColor"))
                fallback = m;
        }
        return TraceTemplate(fallback);
    }

    /// <summary>从模板克隆本 mod 自己的材质，并抹掉模板带来的颜色项：模板带着的自发光、细节贴图会乘进底色，底图 UV 也照模板的平铺走——
    /// 玩家场景里抓到什么材质不一定，塔就跟着整体发黄或发别的色（2026-12-18 玩家反馈）。金属 / 高光贴图故意不动：作者机器上
    /// 模板是油桶材质，观感全靠它的金属贴图（抹掉后下面设的 _Metallic 0.70 生效，夜里镜组发黑，2026-12-19 实机「太暗了」）。</summary>
    internal static Material CloneLit(Material template)
    {
        var m = new Material(template);
        m.DisableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        m.DisableKeyword("_DETAIL_MULX2");
        m.DisableKeyword("_DETAIL_LQ");
        m.DisableKeyword("_DETAIL_HI");
        m.SetTexture("_DetailAlbedoMap", null);
        m.SetTexture("_DetailNormalMap", null);
        m.SetTexture("_DetailMask", null);
        m.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, 0f));
        return m;
    }

    private static Material TraceTemplate(Material m)
    {
        if (m != null)
            Trace("[Lit] template name=" + m.name + " shader=" + m.shader.name + " queue=" + m.renderQueue
                  + " emission=" + m.IsKeywordEnabled("_EMISSION")
                  + " metallicMap=" + (m.GetTexture("_MetallicGlossMap") != null)
                  + " detail=" + (m.GetTexture("_DetailAlbedoMap") != null));
        return m;
    }

    private static void Trace(string s) => RedAlertTowersPlugin.Trace(s);
}
