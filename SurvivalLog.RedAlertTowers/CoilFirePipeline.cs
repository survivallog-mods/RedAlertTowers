using System;
using System.Collections.Generic;
using System.Reflection;
using GameCore.HotUpdate.Battle.Logic;
using HarmonyLib;
using UnityEngine;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 线圈开火管线（spec docs/superpowers/specs/2026-12-03-split-red-alert-towers-design.md §6.4）：从囤鼠桃园的设备经验运行时
/// 原样剥出，逻辑不改，只换归属——线圈没有派生行，线圈判定直接比较 AgentConfigId；总开关门读 RedAlertTowersPlugin.Enabled。
/// 挂载走 RedAlertTowersPlugin.Load 的逐类自动装配（每个 [HarmonyPatch] 嵌套类独立异常隔离），本类不自建 Harmony 实例。
/// </summary>
internal static class CoilFirePipeline
{
    /// <summary>线圈开火事件（家具实例id、本次开火实际掉血的丧尸 id、其掉血瞬间的逻辑位置）：取自 Zombie.TakeHpDamage 的实际调用，
    /// 与伤害同帧——射程/目标数/闪避全由官方 FireDevice 裁定，消费者不再自行按半径索敌。本次无一受击则不触发。</summary>
    internal static event Action<long, IReadOnlyList<long>, IReadOnlyList<Vector3>> CoilFired;

    // 线圈开火窗口与实际受击快照（CoilHitCapturePatch 在窗口内逐次追加；后缀发 CoilFired 后关窗）
    internal static bool CoilFire;
    internal static readonly List<long> CoilHitIds = new();
    internal static readonly List<Vector3> CoilHitPos = new();

    // 线圈开火耗电=每次开火一笔（官方按每个命中目标各扣一次 PowerCostPerHit）：窗口内首次 ConsumeStoredPower 原样放行并记值，
    // 其后同窗调用金额置 0（CoilPowerCostPatch）；战斗面板统计 RecordFireConsumption 改记该单笔值（CoilPowerRecordPatch）
    internal static float CoilCost;
    internal static bool CoilCostDone;

    /// <summary>总开关的门（未初始化=放行）。</summary>
    private static bool GateOn() => RedAlertTowersPlugin.Enabled == null || RedAlertTowersPlugin.Enabled.Value;

    [HarmonyPatch]
    internal static class CoilFireDevicePatch
    {
        private static int _coilFireTraced;

        // 签名钉死（mdump 实测：第三参=Il2CppSystem.Collections.Generic.IReadOnlyList`1<Int64>）
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(TowerCombatManager), "FireDevice",
                new[]
                {
                    typeof(Furniture),
                    typeof(TowerDeviceComponent),
                    typeof(Il2CppSystem.Collections.Generic.IReadOnlyList<long>)
                });

        private static void Prefix(Furniture furniture)
        {
            CoilFire = false;
            try
            {
                CoilFire = furniture != null && furniture.AgentConfigId == TeslaCoil.Id;
                if (CoilFire) { CoilHitIds.Clear(); CoilHitPos.Clear(); CoilCost = 0f; CoilCostDone = false; }
            }
            catch { CoilFire = false; }
        }

        private static void Postfix(Furniture furniture)
        {
            var coilFire = CoilFire;
            CoilFire = false;
            try
            {
                if (furniture == null) return;
                if (!GateOn()) return;
                if (coilFire && CoilHitIds.Count > 0)
                {
                    try { CoilFired?.Invoke(furniture.InstanceId, CoilHitIds, CoilHitPos); }
                    catch (Exception e) { RedAlertTowersPlugin.Trace("[Coil] CoilFired 消费者异常: " + e.Message); }
                    if (_coilFireTraced++ < 6)
                        RedAlertTowersPlugin.Trace("[Coil] 开火 受击=" + CoilHitIds.Count + " 单笔耗电=" + CoilCost.ToString("0.##"));
                }
            }
            catch (Exception e) { RedAlertTowersPlugin.Trace("[Coil] FireDevice postfix: " + e.Message); }
        }
    }

    [HarmonyPatch]
    internal static class CoilHitCapturePatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Zombie), "TakeHpDamage", new[] { typeof(int), typeof(float) });

        private static void Prefix(Zombie __instance)
        {
            if (!CoilFire) return;   // 非线圈开火窗口（武器/陷阱等其他伤害源）：一次布尔比较即出
            try
            {
                var id = __instance.InstanceId;
                if (CoilHitIds.Contains(id)) return;
                var dict = __instance.agentComponentDictionary;
                if (dict == null) return;
                var tc = dict.TryGetValue(Il2CppInterop.Runtime.Il2CppType.From(typeof(TransformComponent)), out var raw)
                    ? raw?.TryCast<TransformComponent>() : null;
                if (tc == null) return;
                CoilHitIds.Add(id);
                CoilHitPos.Add(tc.Position);
            }
            catch { }
        }
    }

    [HarmonyPatch]
    internal static class CoilPowerCostPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(PowerManager), "ConsumeStoredPower", new[] { typeof(float) });

        private static void Prefix(ref float amount)
        {
            if (!CoilFire) return;   // 信号站等其他储电消耗：原样
            try
            {
                if (CoilCostDone) { amount = 0f; return; }   // 同一次开火的第 2~N 个目标：这笔电已扣
                CoilCostDone = true;
                CoilCost = amount;
            }
            catch { }
        }
    }

    [HarmonyPatch]
    internal static class CoilPowerRecordPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(TowerDeviceComponent), "RecordFireConsumption", new[] { typeof(float), typeof(float) });

        private static void Prefix(ref float __1)
        {
            if (!CoilFire) return;
            try { __1 = CoilCost; } catch { }   // 官方传「命中数×单价」，线圈改记单笔
        }
    }
}
