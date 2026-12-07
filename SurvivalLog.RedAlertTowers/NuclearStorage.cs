using System;
using System.Reflection;
using HarmonyLib;
using SurvivalLog.ModShared;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站储电容量（P4，spec docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md §7.6）。官方算全屋储电容量
///（PowerManager.CalculateCapacity）只把「蓄电池」类型的电气行的 Capacity 累加进去，发电机的 Capacity 被无视——核电站登记为发电机，
/// 它的储电靠本后缀补进全屋容量：数出入参里的核电站座数，按电气行的 Capacity（注入时取自 NuclearFuelMath.Capacity）累加到官方
/// 结果上。入参就是官方筛好的「在家且通电的电气家具」，核电站的计入条件与蓄电池完全一致；官方在 CalculateCapacity 返回之后才乘
///「储能大师」倍率，核电站的容量自动享受；储电是全屋一个池子，核电站没有自己的电量状态。异常落 trace 不往外抛，__result 保持
/// 官方算出的值。挂载走 RedAlertTowersPlugin.Load 的逐类自动装配（[HarmonyPatch] 只挂下方嵌套补丁类，本外层类不带），本类不
/// 自建 Harmony 实例。</summary>
internal static class NuclearStorage
{
    /// <summary>CalculateCapacity 后缀挂点（参数按位置绑定 __0，返回值 __result）：数座数 → 取电气行 → 累加 → 座数变化时落一条 trace。
    /// 官方结算与面板数据都调原方法，座数没变不打 trace（稳态不刷）。</summary>
    [HarmonyPatch]
    private static class CapacityPostfix
    {
        /// <summary>上一次数到的核电站座数（含 0）：变了才打 trace——全拆归零后，再装回同座数会再打一次。</summary>
        private static int _last;

        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.Battle.Logic.PowerManager), "CalculateCapacity");

        private static void Postfix(Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.Furniture> __0, ref float __result)
        {
            try
            {
                var n = 0;
                for (var i = 0; i < __0.Count; i++) if (__0[i].AgentConfigId == NuclearFuelMath.Id) n++;
                if (n == 0) { _last = 0; return; }
                GameCore.HotUpdate.Config_FurnitureElectrical row = null;
                BagTable.Cm()?._Config_FurnitureElectrical_Dict.TryGetValue(NuclearFuelMath.Id, out row);
                if (row == null) return;
                __result += n * row.Capacity;
                if (n == _last) return;
                _last = n;
                RedAlertTowersPlugin.Trace($"[Nuclear] capacity +{n * row.Capacity} x{n} (total={__result})");
            }
            catch (Exception e) { RedAlertTowersPlugin.Trace("[Nuclear] capacity: " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
