using System;
using System.Reflection;
using HarmonyLib;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace SurvivalLog.RedAlertTowers;

/// <summary>塔防波次奖励腐肉保底（全模式通用）。
/// 在 RewardSetManager.ExecuteRandomGroupReward 作用域内，通过 ShopRandomTools.GetUniqueRandomItems 后缀把缺失的
/// 保底腐肉并入原生随机抽取结果，由官方流程统一完成入包、满包掉落、ItemAddedNotify (3008)、OpenAddItemPop (3024)
/// 与战报文本；若被小尸群过滤器等拦截导致合并清单仍无腐肉，则在 Postfix 按同等原生路径补发 1 个。</summary>
internal static class WaveMeatGuarantee
{
    [ThreadStatic] private static int _pendingMeatId;
    [ThreadStatic] private static int _fallbackMeatId;
    [ThreadStatic] private static int _activeRewardSetId;
    private static int _reportMeatId;

    private static int FirstMeatOf(Il2CppSystem.Collections.Generic.Dictionary<int, int> dict)
    {
        if (dict == null) return 0;
        if (dict.ContainsKey(NuclearFuelMath.MeatStrip)) return NuclearFuelMath.MeatStrip;
        if (dict.ContainsKey(NuclearFuelMath.MeatChunk)) return NuclearFuelMath.MeatChunk;
        if (dict.ContainsKey(NuclearFuelMath.MeatSlab)) return NuclearFuelMath.MeatSlab;
        return 0;
    }

    private static bool HasAnyMeat(Il2CppSystem.Collections.Generic.Dictionary<int, int> dict) => FirstMeatOf(dict) != 0;

    private static int FirstMeatOf(Il2CppSystem.Collections.Generic.List<int> list)
    {
        if (list == null) return 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (NuclearFuelMath.IsMeat(list[i])) return list[i];
        }
        return 0;
    }

    private static string ResolveMeatName(int meatId)
    {
        var local = BaseSingleton<ConfigManager>.Instance?.Get_Config_Item(meatId)?.ItemName_Local;
        return string.IsNullOrEmpty(local) ? WaveMeatMath.MeatNameOf(meatId) : local;
    }

    private static void GrantFallback(int rewardSetId, int meatId, Il2CppSystem.Collections.Generic.Dictionary<int, int> mergedRewardItems)
    {
        var world = BaseSingleton<BattleLogicWorld>.Instance;
        var role = world?._AgentManager?.GetLeadingRole();
        var im = world?._ItemManager;
        var cfg = BaseSingleton<ConfigManager>.Instance?.Get_Config_Item(meatId);
        if (world == null || role == null || im == null || cfg == null)
        {
            RedAlertTowersPlugin.Trace($"[WaveMeat] fallback skip rs={rewardSetId} meat={meatId} reason=missing_ref");
            return;
        }

        var currentHour = world._GameTimeManager != null ? world._GameTimeManager.GetHour() : 0;
        var timeLeft = cfg.Life * 24;
        var added = im.TryAddItemToBag(role.InstanceId, meatId, 1, currentHour, timeLeft, 0, 1f, null, 0, null, null, 0, 0, false, false, false, false, 0);
        if (!added)
            world._DropItemManager?.DropItem(meatId, 1, currentHour, timeLeft);

        if (mergedRewardItems != null)
            mergedRewardItems[meatId] = mergedRewardItems.TryGetValue(meatId, out var prev) ? prev + 1 : 1;

        var notifyDict = new Il2CppSystem.Collections.Generic.Dictionary<int, int>();
        notifyDict[meatId] = 1;
        EventDispatcherTools.NotifyGlobal(EnumNotify_ItemBag.ItemAddedNotify, notifyDict);
        _reportMeatId = meatId;
        RedAlertTowersPlugin.Trace($"[WaveMeat] fallback rs={rewardSetId} meat={meatId} added={added}");
    }

    [HarmonyPatch]
    private static class RandomGroupRewardPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(RewardSetManager), "ExecuteRandomGroupReward", new[]
            {
                typeof(Config_RewardSet),
                typeof(Il2CppSystem.Collections.Generic.Dictionary<int, int>),
                typeof(int),
                typeof(Il2CppSystem.Func<int, bool>)
            });

        private static void Prefix(Config_RewardSet __0, Il2CppSystem.Collections.Generic.Dictionary<int, int> __1)
        {
            _pendingMeatId = 0;
            _fallbackMeatId = 0;
            _activeRewardSetId = 0;
            if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return;
            try
            {
                if (__0 == null) return;
                var meat = WaveMeatMath.GuaranteedMeatOf(__0.ID);
                if (meat == 0) return;
                _reportMeatId = 0;
                var existing = FirstMeatOf(__1);
                if (existing != 0)
                {
                    _reportMeatId = existing;
                    return;
                }
                _pendingMeatId = meat;
                _fallbackMeatId = meat;
                _activeRewardSetId = __0.ID;
            }
            catch (Exception e)
            {
                _pendingMeatId = 0;
                _fallbackMeatId = 0;
                _activeRewardSetId = 0;
                RedAlertTowersPlugin.Trace($"[WaveMeat] prefix: {e.GetType().Name}: {e.Message}");
            }
        }

        private static void Postfix(Il2CppSystem.Collections.Generic.Dictionary<int, int> __1)
        {
            try
            {
                if (_fallbackMeatId != 0 && !HasAnyMeat(__1))
                    GrantFallback(_activeRewardSetId, _fallbackMeatId, __1);
            }
            catch (Exception e)
            {
                RedAlertTowersPlugin.Trace($"[WaveMeat] postfix: {e.GetType().Name}: {e.Message} rs={_activeRewardSetId}");
            }
        }

        private static void Finalizer()
        {
            _pendingMeatId = 0;
            _fallbackMeatId = 0;
            _activeRewardSetId = 0;
        }
    }

    [HarmonyPatch]
    private static class UniqueRandomItemsPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ShopRandomTools), "GetUniqueRandomItems", new[]
            {
                typeof(Config_RandomGroup),
                typeof(int)
            });

        private static void Postfix(Il2CppSystem.Collections.Generic.List<int> __result)
        {
            if (_pendingMeatId == 0) return;
            try
            {
                var meatId = _pendingMeatId;
                _pendingMeatId = 0;
                if (__result == null) return;
                var naturalMeat = FirstMeatOf(__result);
                if (naturalMeat != 0)
                {
                    _reportMeatId = naturalMeat;
                    RedAlertTowersPlugin.Trace($"[WaveMeat] natural rs={_activeRewardSetId} meat={naturalMeat}");
                    return;
                }
                __result.Add(meatId);
                _reportMeatId = meatId;
                RedAlertTowersPlugin.Trace($"[WaveMeat] guaranteed rs={_activeRewardSetId} meat={meatId}");
            }
            catch (Exception e)
            {
                RedAlertTowersPlugin.Trace($"[WaveMeat] roll-postfix: {e.GetType().Name}: {e.Message} rs={_activeRewardSetId}");
            }
        }
    }

    [HarmonyPatch]
    private static class ReportOpenPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Ac_TowerWaveReport_WebOpen), "SendAction", new[]
            {
                typeof(int), typeof(int), typeof(int), typeof(int), typeof(string), typeof(bool)
            });

        private static void Prefix(ref string __4)
        {
            var meatId = _reportMeatId;
            _reportMeatId = 0;
            if (meatId == 0) return;
            if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return;
            try
            {
                var name = ResolveMeatName(meatId);
                __4 = WaveMeatMath.AppendRewardText(__4, name);
                RedAlertTowersPlugin.Trace($"[WaveMeat] report-append meat={meatId} name={name}");
            }
            catch (Exception e)
            {
                RedAlertTowersPlugin.Trace($"[WaveMeat] report-append: {e.GetType().Name}: {e.Message} meat={meatId}");
            }
        }
    }
}
