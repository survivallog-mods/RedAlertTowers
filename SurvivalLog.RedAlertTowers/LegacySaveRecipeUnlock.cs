using System;
using System.Reflection;
using HarmonyLib;

namespace SurvivalLog.RedAlertTowers;

/// <summary>游戏 12-17 版起给「旧规则存档」（GameKey.IsLegacyRecipeRuleSave＝存档版本早于冬季版）加了配方锁：
/// GameKey.IsRecipeLockedForCurrentSave 只放行硬编码的在线基线 OnlineRecipeBaseline 与 LegacyAllowedWinterRecipes，
/// 其余配方（本 mod 三个、官方箭塔 99005 等）在工作台 RefreshRecipeList 里被整条跳过，配方直接消失。
/// 这里只放行本 mod 的三个配方，官方配方不动。门=Enabled 总开关。</summary>
[HarmonyPatch]
internal static class LegacySaveRecipeUnlock
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(GameCore.HotUpdate.GameKey), "IsRecipeLockedForCurrentSave");

    private static void Postfix(int recipeId, ref bool __result)
    {
        if (!__result) return;
        if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return;
        if (recipeId != TeslaCoil.Id && recipeId != PrismTower.Id && recipeId != NuclearReactor.Id) return;
        __result = false;
    }
}
