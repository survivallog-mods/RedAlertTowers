using System;
using System.Collections.Generic;
using System.Reflection;
using GameCore.HotUpdate.Battle.Logic;
using HarmonyLib;
using SurvivalLog.DefenseShared;
using SurvivalLog.ModShared;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 「被全部僵尸咬」规则（spec docs/superpowers/specs/2026-12-03-split-red-alert-towers-design.md §5.4 / §6.4）：
/// ModDevices.Def.BiteByAll=true 的设备（磁暴线圈 99006、光棱塔 99007）对全部僵尸类型登记「可咬」，外加咬伤兜底补丁。
/// 官方僵尸咬塔设备的伤害不走 Config_TowerDevice，走 GlobalSetting 表 "TowerZombieAttackDevice" 行的 Params3 串
///（TowerCombatManager.ParseAttackRules：'Z:dev:dmg' 分号串 → attackRuleTable [(Z<<32)|dev]=dmg +
/// attackableDeviceIds.Add(dev)；GetDeviceBiteDamage 查表 miss=0 伤）。官方串只点名爬行者 9109 / 重甲爬行者 9110 咬电锯
/// 36004（每口 1 伤），本 mod 注入的行查表必 miss。
/// 设备分两类：阻挡型（AttackPriority>0：沙包/尖刺/电网）任何僵尸都能咬，表 miss 时按僵尸 AttackValue 兜底；
/// 可穿行型（电锯/箭塔/线圈/光棱塔）只有表内点名的僵尸会咬、无兜底。
/// 登记：对 Config_TowerZombieType 全部僵尸类型登记——类型清单每次从游戏表实读、不写死，游戏更新新增僵尸类型时自动纳入；
/// 表值恒 1 仅作"可咬"标记（补丁失效也退化为每口 1 伤而非 0 伤）。
/// 咬伤兜底：实际咬伤时 DeviceBiteDamagePatch 在 ApplyZombieBite 内把表值置 0，官方随即走自己的 AttackValue 兜底
///（与阻挡型同一条路）——伤害计算与扣耐久全程在官方 TakeDamage，mod 不算伤害。
/// 登记每 2 秒复核：官方中途重建配置表（切语言/重试）后自动重放。
/// 挂载走 RedAlertTowersPlugin.Load 的逐类自动装配（每个 [HarmonyPatch] 嵌套类独立异常隔离），本类不自建 Harmony 实例。
/// </summary>
internal static class DeviceBiteRule
{
    private const string AttackRuleKey = "TowerZombieAttackDevice";
    private const int BiteByAllMarker = 1;
    private static bool _done;
    private static int _injects;
    private const int MaxInjects = 10;

    /// <summary>正在执行 ApplyZombieBite 的僵尸（前缀置、后缀清）；DeviceBiteDamagePatch 据此只在实际咬伤时把 BiteByAll 设备的
    /// 表值置 0，让官方走 AttackValue 兜底——选塔路径（FindBiteableNearby）也查同一张表，那里不在本窗口内，仍取表值（可咬标记）。</summary>
    internal static Zombie BitingZombie;

    /// <summary>咬伤规则覆盖（RaTicker 每 2 秒调用）。</summary>
    internal static void OnStep() => EnsureBiteByAllCoverage();

    /// <summary>BiteByAll 设备的「可咬」登记（幂等复核）：读当前 Params3 → 只追加自己缺的「僵尸:设备:1」→ 写回。
    /// 不置 done 的三种提前返回——表未装好 / 僵尸类型清单不可用（下轮再试）、全部已覆盖（每 2 秒复核，官方重建配置表后
    /// 自动重放）；置 done 的四种——行缺失、Params3 为空、追加超限、异常（病态不重试刷屏，各打一条 trace）。</summary>
    private static void EnsureBiteByAllCoverage()
    {
        if (_done) return;
        try
        {
            var dict = BagTable.Cm()?._Config_GlobalSetting_Dict;
            if (dict == null || dict.Count == 0) return;   // 装表中，下轮再试（不置 done）
            if (!dict.TryGetValue(AttackRuleKey, out var row) || row == null)
            {
                _done = true;
                RedAlertTowersPlugin.Trace("[RA] biteRule miss: GlobalSetting 无 " + AttackRuleKey + " 行（表版本差异，跳过）");
                return;
            }
            var raw = row.Params3;
            if (string.IsNullOrEmpty(raw))
            {
                _done = true;
                RedAlertTowersPlugin.Trace("[RA] biteRule miss: " + AttackRuleKey + ".Params3 为空（跳过）");
                return;
            }

            var adds = new List<string>();
            foreach (var d in ModDevices.All)
            {
                if (!d.BiteByAll || raw.Contains(d.Id + ":")) continue;   // 非 BiteByAll 设备 / 串里已有该设备：跳过
                var zombieTypes = TowerZombieTypeIds();
                if (zombieTypes == null) return;   // 僵尸类型表装表中，下轮再试（不置 done）
                foreach (var z in zombieTypes) adds.Add(z + ":" + d.Id + ":" + BiteByAllMarker);
            }
            if (adds.Count == 0) return;   // 已全部覆盖（不置 done：每 2 秒复核，官方重建配置表后自动重放）
            if (++_injects > MaxInjects)
            {
                _done = true;   // 正常每会话 1 次（官方重建表一次 +1）；连续超限=登记未保留，停手防刷
                RedAlertTowersPlugin.Trace("[RA] biteRule 重放超限，停止复核");
                return;
            }
            row.Params3 = raw.TrimEnd(';') + ";" + string.Join(";", adds);   // 只补自己缺的：当前串 + 追加条目
            RedAlertTowersPlugin.Trace("[RA] biteRule +" + adds.Count + " 条（线圈/光棱塔可被全部僵尸咬；EnsureAttackRules 将自动重析）");
        }
        catch (Exception e)
        {
            _done = true;   // 病态不重试刷屏；一次 trace 留痕
            RedAlertTowersPlugin.Trace("[RA] biteRule: " + e.Message);
        }
    }

    /// <summary>僵尸类型清单：Config_TowerZombieType 的全部键；表未装好/为空=null。</summary>
    private static List<int> TowerZombieTypeIds()
    {
        var dict = BagTable.Cm()?._Config_TowerZombieType_Dict;
        if (dict == null || dict.Count == 0) return null;
        var ids = new List<int>();
        foreach (var pair in dict) ids.Add(pair.Key);
        return ids.Count > 0 ? ids : null;
    }

    // =====================================================================
    // 锚点 1：TowerCombatManager.ApplyZombieBite（「正在咬」窗口：前缀置、后缀清）
    // =====================================================================

    /// <summary>前缀记下正在咬的僵尸、后缀清掉——给 DeviceBiteDamagePatch 区分「实际咬伤」与「选塔路径」。</summary>
    [HarmonyPatch]
    internal static class BiteWindowPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(TowerCombatManager), "ApplyZombieBite", new[] { typeof(Zombie) });

        private static void Prefix(Zombie zombie) => BitingZombie = zombie;

        private static void Postfix()
        {
            BitingZombie = null;
        }
    }

    // =====================================================================
    // 锚点 2：TowerCombatManager.GetDeviceBiteDamage（BiteByAll 设备实际咬伤时表值置 0 → 官方 ApplyZombieBite 走自己的 AttackValue 兜底）
    // =====================================================================

    [HarmonyPatch]
    internal static class DeviceBiteDamagePatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(TowerCombatManager), "GetDeviceBiteDamage", new[] { typeof(int), typeof(int) });

        private static void Postfix(int __1, ref int __result)
        {
            try
            {
                if (BitingZombie == null || !ModDevices.BiteByAll(__1)) return;   // 选塔路径/非 BiteByAll 设备：表值原样
                __result = 0;   // 官方对 ≤0 的表值自行兜底为 zombie.AttackValue（沙包/尖刺/电网同一条路）；伤害与扣耐久全在官方
            }
            catch (Exception e) { RedAlertTowersPlugin.Trace("[RA] biteDamage: " + e.Message); }
        }
    }
}
