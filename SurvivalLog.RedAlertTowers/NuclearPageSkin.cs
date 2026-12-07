using System;
using System.Reflection;
using HarmonyLib;
using GameCore.HotUpdate.Battle.Logic;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站页面放行、背包标记与文案切换（spec docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md §7.4/§7.5）。
/// 核电站复用官方燃油发电机页，页面层官方按 Config_Item.Burnable 判「能不能放」——腐肉不可燃，不换皮的话页面会把腐肉全拦下。
/// CheckFuelAdmission 前缀（AdmissionPrefix）只拦核电站页面：改按辐射值表准入、拒绝时弹「仅接受腐肉 / 燃料槽已满」并跳过
/// 原方法；RefreshBagItems 后缀（BagPostfix）只在核电站页面把背包标记换成「是否腐肉 + 辐射值」；RA_Open 前缀（OpenPrefix）
/// 记下当前页面是不是核电站（RA_Open 内部就会调 RefreshBagItems，挂后缀来不及），背包标记与文案切换都读它。非核电站页面
/// 一律走官方逻辑：放行前缀一次整数比较即放行原方法，背包后缀只读一个静态标记。文案切换在 GetMsg 前缀（TextsPrefix）：
/// 页面模型是全局单例、所有发电机共用一份文案，按「当前目标 + 标题现值」判定——核电站页面就换成核电站文案，非核电站页面
/// 若标题还是核电站文案就调一次 InitLocalText() 复位；稳态只读标题、什么都不写。
/// 四个补丁的异常都落 trace、不往外抛。挂载走 RedAlertTowersPlugin.Load 的逐类自动装配（[HarmonyPatch] 只挂下方嵌套补丁类，
/// 本外层类不带），本类不自建 Harmony 实例。</summary>
internal static class NuclearPageSkin
{
    /// <summary>最近一次 RA_Open 的目标是不是核电站：背包标记与页面文案切换都读它。</summary>
    internal static bool IsReactorPage { get; private set; }

    /// <summary>最近一次 RA_Open 的目标家具实例。</summary>
    internal static long TargetId { get; private set; }

    /// <summary>CheckFuelAdmission 前缀用：复刻官方判定的拒绝（任务道具那一条对腐肉不适用，省掉），只把「可燃」换成辐射值表。
    /// 物品配置 ID 取不到按不是腐肉；已用槽数取 FuelItems.Count，上限取 FuelSlotCount（含天赋扩容）。拒绝时自己弹提示。</summary>
    internal static bool ComputeAdmission(long itemId, GameCore.HotUpdate.ReduxUI.State_Web_FuelGenerator state)
    {
        var cfgId = GameCore.HotUpdate.BaseSingleton<BattleLogicWorld>.Instance?._ItemManager?.GetItemData(itemId)?.ItemConfigId ?? 0;
        var verdict = NuclearFuelMath.Admit(cfgId, state.FuelItems.Count, state.FuelSlotCount.Value);
        if (verdict == NuclearFuelMath.Admission.NotMeat) GameCore.HotUpdate.ReduxUI.Ac_PopText_AddPopText.SendAction(NuclearPageTexts.WarningFuelOnly);
        else if (verdict == NuclearFuelMath.Admission.Full) GameCore.HotUpdate.ReduxUI.Ac_PopText_AddPopText.SendAction("燃料槽已满");
        return verdict == NuclearFuelMath.Admission.Ok;
    }

    /// <summary>RefreshBagItems 后缀用：不是核电站页面直接返回；否则按下标遍历背包，把每件的「可燃 / 燃值」换成
    /// 「是否腐肉 / 辐射值表查到的值（非腐肉为 0）」——官方填的是 Config_Item.Burnable 与官方燃值。</summary>
    internal static void MarkBag(ObservableCollections.ObservableList<GameCore.HotUpdate.ReduxUI.Data_Web_FuelGenerator_Item> bag)
    {
        if (!IsReactorPage) return;
        for (var i = 0; i < bag.Count; i++)
        {
            var it = bag[i];
            var cfg = it.ConfigId.Value;
            it.Burnable.Value = NuclearFuelMath.IsMeat(cfg);
            it.BurnValue.Value = NuclearFuelMath.RadiationOf(cfg);
        }
    }

    /// <summary>RA_Open 前缀挂点（参数按位置绑定 __0）：进任何发电机页都先记下目标，是核电站再落一条 trace。
    /// 异常落 trace 不往外抛——抛了页面打不开。</summary>
    [HarmonyPatch]
    private static class OpenPrefix
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Reducer_Web_FuelGenerator), "RA_Open");

        private static void Prefix(GameCore.HotUpdate.ReduxUI.Ac_FuelGenerator_Open __0)
        {
            try
            {
                IsReactorPage = __0.ElectricalFurnitureId == NuclearFuelMath.Id;
                TargetId = __0.TargetId;
                if (IsReactorPage)
                    RedAlertTowersPlugin.Trace($"[Nuclear] page skin target={TargetId} elec={NuclearFuelMath.Id}");
            }
            catch (Exception e) { RedAlertTowersPlugin.Trace("[Nuclear] page open: " + e.GetType().Name + ": " + e.Message); }
        }
    }

    /// <summary>CheckFuelAdmission 前缀挂点：true=跑原方法（非核电站页面、异常）；false=跳过原方法（核电站页面，结论写在 __result）。
    /// 「不是核电站页面 → 放行」在 try 之外：官方发电机页面只多一次整数比较。异常时返回 true 改跑官方原判定——官方对腐肉按
    /// 不可燃拒绝，安全。</summary>
    [HarmonyPatch]
    private static class AdmissionPrefix
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Reducer_Web_FuelGenerator), "CheckFuelAdmission");

        private static bool Prefix(long __0, GameCore.HotUpdate.ReduxUI.State_Web_FuelGenerator __1, ref bool __result)
        {
            if (__1.ElectricalFurnitureId != NuclearFuelMath.Id) return true;
            try { __result = ComputeAdmission(__0, __1); return false; }
            catch (Exception e) { RedAlertTowersPlugin.Trace($"[Nuclear] page admission: {e.GetType().Name}: {e.Message} id={TargetId}"); return true; }
        }
    }

    /// <summary>RefreshBagItems 后缀挂点（官方调它的两处：RA_Open 末尾与 RA_RefreshBag）。异常落 trace 不往外抛——抛了只是标记没打上。</summary>
    [HarmonyPatch]
    private static class BagPostfix
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Reducer_Web_FuelGenerator), "RefreshBagItems");

        private static void Postfix(ObservableCollections.ObservableList<GameCore.HotUpdate.ReduxUI.Data_Web_FuelGenerator_Item> __1)
        {
            try { MarkBag(__1); }
            catch (Exception e) { RedAlertTowersPlugin.Trace($"[Nuclear] page bag: {e.GetType().Name}: {e.Message} id={TargetId}"); }
        }
    }

    /// <summary>GetMsg 前缀挂点：页面模型是全局单例，所有发电机共用一份文案，按「当前目标 + 标题现值」判定——核电站页面且标题不是
    /// 核电站标题 → 覆盖 10 个字段并标待发送；非核电站页面且标题是核电站标题 → 调一次官方 InitLocalText() 复位（它自己会标发送）；
    /// 其余不动：稳态只读标题一个字段、什么都不写，因为 InitLocalText() 结尾会标发送，不能每次 GetMsg 都调（框架若逐帧轮询就反复重发）。
    /// 异常落 trace 不往外抛——抛了官方发电机页面收不到任何消息。</summary>
    [HarmonyPatch]
    private static class TextsPrefix
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.WebUI_FuelGenerator), "GetMsg");

        private static void Prefix(GameCore.HotUpdate.ReduxUI.WebUI_FuelGenerator __instance)
        {
            try
            {
                var msg = __instance._LocalizationMsg;
                if (msg == null) return;
                switch (NuclearPageTexts.ActionFor(IsReactorPage, msg.pageTitle))
                {
                    case NuclearPageTexts.Action.ApplyNuclear:
                        NuclearPageTexts.Apply((k, v) => SetText(msg, k, v));
                        msg.WaitForSend = true;
                        break;
                    case NuclearPageTexts.Action.RestoreOfficial:
                        __instance.InitLocalText();
                        break;
                }
            }
            catch (Exception e) { RedAlertTowersPlugin.Trace($"[Nuclear] page texts: {e.GetType().Name}: {e.Message} id={TargetId}"); }
        }

        /// <summary>Apply 的 set 回调：字段名 → msg 的同名属性，未知名字不写。</summary>
        private static void SetText(GameCore.HotUpdate.ReduxUI.WebUI_FuelGenerator_LocalizationMsg msg, string k, string v)
        {
            switch (k)
            {
                case "pageTitle":
                    msg.pageTitle = v;
                    break;
                case "totalBurnLabel":
                    msg.totalBurnLabel = v;
                    break;
                case "heatValueLabel":
                    msg.heatValueLabel = v;
                    break;
                case "fuelSectionTitle":
                    msg.fuelSectionTitle = v;
                    break;
                case "fuelSlotEmpty":
                    msg.fuelSlotEmpty = v;
                    break;
                case "dragHint":
                    msg.dragHint = v;
                    break;
                case "warningFuelOnly":
                    msg.warningFuelOnly = v;
                    break;
                case "startBtnText":
                    msg.startBtnText = v;
                    break;
                case "stopBtnText":
                    msg.stopBtnText = v;
                    break;
                case "autoStartHint":
                    msg.autoStartHint = v;
                    break;
            }
        }
    }
}
