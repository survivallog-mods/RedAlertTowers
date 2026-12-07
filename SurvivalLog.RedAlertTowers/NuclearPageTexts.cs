namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 核电站页面文案表与切换判定——纯数值内核（spec §4.5.1/§7.5：
/// docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md）。核电站复用官方燃油发电机页，只换下发的文案，
/// 页面文案前缀消费本类，不自带逻辑。
/// 纯托管 BCL 代码：零 BepInEx/Il2Cpp/UnityEngine 引用——Tests 工程按单文件链接（与 PrismForwardMath 同模式）。
/// </summary>
internal static class NuclearPageTexts
{
    /// <summary>文案动作：None 不动；ApplyNuclear 换成核电站文案；RestoreOfficial 复位成官方文案。</summary>
    internal enum Action { None, ApplyNuclear, RestoreOfficial }

    /// <summary>核电站页面标题（标题后官方会自动接家具名，成「反应堆控制台 · 核电站」）。</summary>
    internal const string PageTitle = "反应堆控制台";

    /// <summary>「仅接受腐肉」：页面文案的 warningFuelOnly 字段，也是页面准入拒绝非腐肉时的弹窗文字。</summary>
    internal const string WarningFuelOnly = "仅接受腐肉";

    /// <summary>按「当前页面是不是核电站页」与「标题现值」判定文案动作：核电站页且标题不是 PageTitle → ApplyNuclear；
    /// 非核电站页且标题是 PageTitle → RestoreOfficial；其余 None。</summary>
    internal static Action ActionFor(bool reactorPage, string pageTitle)
    {
        if (reactorPage) return pageTitle == PageTitle ? Action.None : Action.ApplyNuclear;
        return pageTitle == PageTitle ? Action.RestoreOfficial : Action.None;
    }

    /// <summary>把 10 个字段的核电站文案依次经 set(字段名, 文案) 写出（字段名 = WebUI_FuelGenerator_LocalizationMsg 的属性名，spec §4.5.1）。</summary>
    internal static void Apply(System.Action<string, string> set)
    {
        set("pageTitle", PageTitle);
        set("totalBurnLabel", "总辐射值");
        set("heatValueLabel", "辐射值");
        set("fuelSectionTitle", "燃料槽（拖入腐肉 / 点击退回）");
        set("fuelSlotEmpty", "反应堆 (空)");
        set("dragHint", "从背包拖腐肉到料槽 · 消耗进度随核电站耗料更新");
        set("warningFuelOnly", WarningFuelOnly);
        set("startBtnText", "开启核电站");
        set("stopBtnText", "关闭核电站");
        set("autoStartHint", "储电充满后自动关机，省料");
    }
}
