namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 核电站燃料与电气数值——纯数值内核（Task 1，spec §4.1/§4.2/§4.3/§4.4：
/// docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md）。身份、电气定值、三种腐肉的辐射值表与加料准入，
/// 模型供货、五表注入、加料入口、页面放行、储电补丁全部消费本类，不自带逻辑。
/// 纯托管 BCL 代码：零 BepInEx/Il2Cpp/UnityEngine 引用——Tests 工程按单文件链接（与 PrismForwardMath 同模式）。
/// 口径（spec §3.2/§3.4）：1 拍 = 10 游戏分钟，每拍发电 BasePowerPerTick、耗料 FuelRatePerTick 辐射值。
/// </summary>
internal static class NuclearFuelMath
{
    /// <summary>核电站的 ID：家具 / 包裹 / 配方 / 电气行同号（spec §4.1）。</summary>
    internal const int Id = 99008;

    /// <summary>核电站的模型资源名：模型供货按它分流（spec §4.1）。</summary>
    internal const string ResName = "P_NuclearReactor";

    /// <summary>三种腐肉的配置 ID：腐肉条 / 腐肉块 / 腐肉排（spec §3.6）。</summary>
    internal const int MeatStrip = 26008, MeatChunk = 26009, MeatSlab = 26010;

    /// <summary>电气行定值（spec §4.2）：每拍发电 1600（= 10 台超大型燃油发电机）、每拍耗料 160 辐射值、燃料槽 8、储电 20000。</summary>
    internal const int BasePowerPerTick = 1600, FuelRatePerTick = 160, FuelSlots = 8, Capacity = 20000;

    /// <summary>1 拍 = 10 游戏分钟（官方每 10 游戏分钟结算一次，spec §3.4）。</summary>
    internal const int MinutesPerTick = 10;

    /// <summary>加料准入结论：Ok 放行；NotMeat 不是腐肉；Full 燃料槽已满。</summary>
    internal enum Admission { Ok, NotMeat, Full }

    /// <summary>是否核电站燃料：按配置 ID 查辐射值表（只认三种腐肉，不看类别、不看可燃标记，spec §4.4）。</summary>
    internal static bool IsMeat(int configId) => RadiationOf(configId) > 0;

    /// <summary>辐射值表（spec §4.3）：腐肉条 8000 / 腐肉块 24000 / 腐肉排 72000；非腐肉为 0。</summary>
    internal static int RadiationOf(int configId) => configId switch
    {
        MeatStrip => 8000,
        MeatChunk => 24000,
        MeatSlab => 72000,
        _ => 0
    };

    /// <summary>这些辐射值满功率可烧的拍数：辐射值 ÷ 每拍耗料。</summary>
    internal static int TicksOf(int radiation) => radiation / FuelRatePerTick;

    /// <summary>这些辐射值烧完的总发电：辐射值 × 每拍发电 ÷ 每拍耗料。</summary>
    internal static long EnergyOf(int radiation) => (long)radiation * BasePowerPerTick / FuelRatePerTick;

    /// <summary>这些辐射值满功率可烧的游戏分钟数：拍数 × 每拍分钟数。</summary>
    internal static int MinutesRemaining(int radiation) => TicksOf(radiation) * MinutesPerTick;

    /// <summary>加料准入：非腐肉先判 NotMeat；已用槽数达到上限（含天赋扩容后的实际上限）判 Full；其余 Ok（spec §4.4）。</summary>
    internal static Admission Admit(int configId, int slotsUsed, int maxSlots)
    {
        if (!IsMeat(configId)) return Admission.NotMeat;
        return slotsUsed >= maxSlots ? Admission.Full : Admission.Ok;
    }
}
