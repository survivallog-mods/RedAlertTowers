using System;
using System.Reflection;
using HarmonyLib;
using GameCore.HotUpdate.Battle.Logic;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站加料入口换皮（P1，spec docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md §7.3）。
/// Furniture.OnFuelGeneratorFuelAdd 是逻辑层唯一的加料入口（页面动作 → 界面预检 → 通知 5001 → 本方法），官方在这里按
/// Config_Item.Burnable 放行并取官方燃值——腐肉不可燃，官方路径永远拒绝。前缀只拦核电站：核电站走与原方法逐步等价的流程
///（燃料组件 → 物品数据 → 辐射值表准入并定燃值 → AddFuel → CostItem → NotifyFuelGeneratorFuelUpdated）并跳过原方法，
/// 只把「可燃判定 + 官方燃值」换成 NuclearFuelMath 的辐射值表——槽里存的是辐射值，此后的扣料、可用时长、存档读档全是官方
/// 原生逻辑；非核电站一次整数比较即放行原方法（官方燃油发电机零影响）。核电站分支任何异常都落 trace 并跳过原方法：异常不漏进
/// 官方加料路径，对玩家等同原方法对不可燃物品的静默返回。
/// 挂载走 RedAlertTowersPlugin.Load 的逐类自动装配（[HarmonyPatch] 只挂下方嵌套补丁类，本外层类不带），本类不自建 Harmony 实例。</summary>
internal static class NuclearFuelGate
{
    /// <summary>前缀主体：true=跑原方法（非核电站）；false=跳过原方法（核电站——加料成功、被拒、异常都是 false）。
    /// 「不是核电站 → 放行」在 try 之外：官方家具只多一次整数比较。</summary>
    internal static bool Prefix(Furniture f, long itemId)
    {
        if (f.AgentConfigId != NuclearFuelMath.Id) return true;
        var cfgId = "?";   // 物品配置 ID：取到物品数据后记下，只给 trace 用
        try
        {
            var comp = ComponentOf(f);
            if (comp == null)
            {
                RedAlertTowersPlugin.Trace($"[Nuclear] reject id={f.InstanceId} item={cfgId} reason=no_component");
                return false;
            }
            var im = GameCore.HotUpdate.BaseSingleton<BattleLogicWorld>.Instance?._ItemManager;
            var data = im?.GetItemData(itemId);
            if (im == null || data == null)
            {
                RedAlertTowersPlugin.Trace($"[Nuclear] reject id={f.InstanceId} item={cfgId} reason=no_item");
                return false;
            }
            cfgId = data.ItemConfigId.ToString();
            var rad = NuclearFuelMath.RadiationOf(data.ItemConfigId);
            if (rad <= 0)
            {
                RedAlertTowersPlugin.Trace($"[Nuclear] reject id={f.InstanceId} item={data.ItemConfigId} reason=not_meat");
                return false;
            }
            if (!comp.AddFuel(data.ItemConfigId, 1, rad, Furniture.BuildFuelItemSnapshot(data)))
            {
                RedAlertTowersPlugin.Trace($"[Nuclear] reject id={f.InstanceId} item={data.ItemConfigId} reason=full");
                f.NotifyFuelGeneratorFuelUpdated();
                return false;
            }
            // 槽数只是成功行的附属信息：AddFuel 成功后先取好；取不到也不能打断后面的扣料
            string slots;
            try { slots = comp.GetFuelSlots().Count + "/" + comp.MaxFuelSlots; }
            catch (Exception e)
            {
                slots = "?";
                RedAlertTowersPlugin.Trace($"[Nuclear] add slots: {e.GetType().Name}: {e.Message} id={f.InstanceId}");
            }
            im.CostItem(data.OwnerId, itemId, 1, false);
            f.NotifyFuelGeneratorFuelUpdated();
            RedAlertTowersPlugin.Trace($"[Nuclear] add id={f.InstanceId} meat={data.ItemConfigId} rad={rad} slots={slots}");
            return false;
        }
        catch (Exception e)
        {
            RedAlertTowersPlugin.Trace($"[Nuclear] fuel-add: {e.GetType().Name}: {e.Message} id={f.InstanceId} item={cfgId}");
            return false;
        }
    }

    /// <summary>家具上的燃料组件：agentComponentDictionary 按 Il2CppType 直取再 TryCast（CoilLink.GetComponent 同款写法）；
    /// 取不到返回 null。</summary>
    internal static GeneratorFuelComponent ComponentOf(Furniture f)
    {
        var dict = f != null ? f.agentComponentDictionary : null;
        if (dict == null) return null;
        return dict.TryGetValue(Il2CppInterop.Runtime.Il2CppType.From(typeof(GeneratorFuelComponent)), out var raw)
            ? raw?.TryCast<GeneratorFuelComponent>() : null;
    }

    /// <summary>Harmony 前缀挂点（签名钉死，防重载 / 漂移静默 miss）：参数按位置绑定 __instance / __0，转调 NuclearFuelGate.Prefix。</summary>
    [HarmonyPatch]
    private static class FuelAddPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Furniture), "OnFuelGeneratorFuelAdd", new[] { typeof(long) });

        private static bool Prefix(Furniture __instance, long __0) => NuclearFuelGate.Prefix(__instance, __0);
    }
}
