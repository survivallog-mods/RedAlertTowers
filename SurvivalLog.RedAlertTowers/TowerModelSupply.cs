using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 模型补发：Harmony POSTFIX 挂三个 BattleResource.LoadGameObject 重载（1 / 3 / 5 参），按资源名分发给本 mod 的模型供应
///（含 P_TeslaCoil → TeslaCoilModel.Supply；含 P_PrismTower → PrismTowerModel.Supply；含 P_NuclearReactor →
/// NuclearReactorModel.Supply），未接管时原样返回官方结果。
/// 机制裁定：原方法全量照跑、其余路径零扰动；选 POSTFIX 而非 PREFIX 的理由：PREFIX skip 需自补三重载的
/// SetParent/AddDict 语义（漂移面更大）。资源名走子串宽松匹配（家具行 ResName 原样进 LoadGameObject 的具体串格式无旁证，
/// 全路径/裸名两种可能都兼容）。失败模式（两态均隔离）：补丁未挂载（interop 漂移/签名变化）→ 原方法照常返 null →
/// 官方兜底盒，留痕靠入口 Load() 逐类挂载的「patch 挂载失败」trace（VerifyPatches 只在 SupplyCore 里被调用——三个重载
/// 全没挂上时它跑不到，只在还有 postfix 在跑时才核验告警）；postfix 内异常 → catch 后原样放行 __result，游戏无感。
/// 校验口径：VerifyPatches 双重核验=①三重载 postfix 在挂（PatchInfo.Postfixes）②我方 Postfix 的 __result 参数 IsByRef
///（ref 缺失=回写无效的静态防线）；postfix 内打印≠回写成功的终证是场景出现该实例而非兜底盒，作者试玩核对。
/// 注意：[HarmonyPatch] 只挂在下方三个嵌套补丁类上（RedAlertTowersPlugin.Load 逐类自动装配按该特性扫描）；
/// 本外层类不带，否则会触发"TargetMethod 未找到"的假告警。
/// </summary>
internal static class TowerModelSupply
{
    /// <summary>核验三重载补丁闭环（见类头「校验口径」）：①目标方法在、postfix 在挂；
    /// ②我方 Postfix 的 __result 参数为 ref（IsByRef）——按值声明=只读副本，回写无效（成功假象防线）。</summary>
    private static bool VerifyPatches()
    {
        try
        {
            var t = typeof(GameCore.HotUpdate.Battle.BattleResource);
            (Func<MethodBase>, Type)[] checks =
            {
                (() => AccessTools.Method(t, "LoadGameObject", new[] { typeof(string) }),
                    typeof(LoadGameObject_String)),
                (() => AccessTools.Method(t, "LoadGameObject",
                        new[] { typeof(string), typeof(GameObject), typeof(bool) }),
                    typeof(LoadGameObject_Root_Bool)),
                (() => AccessTools.Method(t, "LoadGameObject",
                        new[]
                        {
                            typeof(string), typeof(GameObject), typeof(Vector3),
                            typeof(Vector3), typeof(Vector3)
                        }),
                    typeof(LoadGameObject_Root_PosEulerScale))
            };
            foreach (var (finder, patchType) in checks)
            {
                var mi = finder();
                var info = mi == null ? null : Harmony.GetPatchInfo(mi);
                if (info == null || info.Postfixes.Count == 0) return false;
                var pm = patchType.GetMethod("Postfix",
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (pm == null) return false;
                var byRef = false;
                foreach (var p in pm.GetParameters())
                    if (p.Name == "__result" && p.ParameterType.IsByRef) { byRef = true; break; }
                if (!byRef) return false;
            }
            return true;
        }
        catch { return false; }
    }

    // ── 三个重载的 postfix（插值参数用 __N 位置绑定，免疫 interop 参数名漂移）──

    [HarmonyPatch]
    private sealed class LoadGameObject_String
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.Battle.BattleResource), "LoadGameObject",
                new[] { typeof(string) });

        private static void Postfix(string __0, ref GameObject __result) =>
            __result = Supply(path: __0, fallback: __result, root: null, worldStays: false,
                localPos: null, localEuler: null, localScale: null);
    }

    [HarmonyPatch]
    private sealed class LoadGameObject_Root_Bool
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.Battle.BattleResource), "LoadGameObject",
                new[] { typeof(string), typeof(GameObject), typeof(bool) });

        private static void Postfix(string __0, GameObject __1, bool __2, ref GameObject __result) =>
            __result = Supply(path: __0, fallback: __result, root: __1, worldStays: __2,
                localPos: null, localEuler: null, localScale: null);
    }

    [HarmonyPatch]
    private sealed class LoadGameObject_Root_PosEulerScale
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.Battle.BattleResource), "LoadGameObject",
                new[]
                {
                    typeof(string), typeof(GameObject), typeof(Vector3),
                    typeof(Vector3), typeof(Vector3)
                });

        private static void Postfix(string __0, GameObject __1, Vector3 __2, Vector3 __3, Vector3 __4,
            ref GameObject __result) =>
            __result = Supply(path: __0, fallback: __result, root: __1, worldStays: false,
                localPos: __2, localEuler: __3, localScale: __4);
    }

    /// <summary>补发入口；核心见 SupplyCore。</summary>
    private static GameObject Supply(string path, GameObject fallback, GameObject root, bool worldStays,
        Vector3? localPos, Vector3? localEuler, Vector3? localScale)
    {
        return SupplyCore(path, fallback, root, worldStays, localPos, localEuler, localScale);
    }

    private static bool _verifyTraced;

    /// <summary>补发核心（只分发）：原结果非空或路径为空即原样返回（每个非空结果都先交 NuclearReactorModel.TraceApplianceOnce——
    /// 只认两个官方家电名、每路径一次的筛选在它里面）；路径含线圈 / 光棱塔 / 核电站资源名时交各自的模型供应（它们未接管时
    /// 返回 null），未接管则原样返回官方值。任何异常→原样放行官方值。</summary>
    private static GameObject SupplyCore(string path, GameObject fallback, GameObject root, bool worldStays,
        Vector3? localPos, Vector3? localEuler, Vector3? localScale)
    {
        try
        {
            if (fallback != null) NuclearReactorModel.TraceApplianceOnce(path, fallback);
            if (fallback != null || path == null) return fallback;
            if (!_verifyTraced && (path.IndexOf(TeslaCoil.ResName, StringComparison.Ordinal) >= 0
                                || path.IndexOf(PrismTower.ResName, StringComparison.Ordinal) >= 0
                                || path.IndexOf(NuclearFuelMath.ResName, StringComparison.Ordinal) >= 0))
            {
                _verifyTraced = true;
                RedAlertTowersPlugin.Trace("[RA] model supply patches verify=" + VerifyPatches());
            }
            if (path.IndexOf(TeslaCoil.ResName, StringComparison.Ordinal) >= 0)
            {
                var coil = TeslaCoilModel.Supply(path, root, worldStays, localPos, localEuler, localScale);
                if (coil != null) return coil;
                return fallback;
            }
            if (path.IndexOf(PrismTower.ResName, StringComparison.Ordinal) >= 0)
            {
                var prism = PrismTowerModel.Supply(path, root, worldStays, localPos, localEuler, localScale);
                if (prism != null) return prism;
                return fallback;
            }
            if (path.IndexOf(NuclearFuelMath.ResName, StringComparison.Ordinal) >= 0)
            {
                var nuclear = NuclearReactorModel.Supply(path, root, worldStays, localPos, localEuler, localScale);
                if (nuclear != null) return nuclear;
                return fallback;
            }
            return fallback;
        }
        catch (Exception e)
        {
            RedAlertTowersPlugin.Trace("[RA] supply: " + e.Message);
            return fallback;
        }
    }
}
