using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SurvivalLog.RedAlertTowers.Tests;

/// <summary>
/// NuclearFuelMath / NuclearPageTexts 纯数值内核契约测试。
/// 断言值 = 设计 spec 定稿数值（docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md §4.1/§4.2/§4.3/§4.4/§4.5.1）。
/// 测试工程按单文件链接 NuclearFuelMath.cs 与 NuclearPageTexts.cs（同程序集 internal 直读），不引用主工程。
/// </summary>
public class NuclearFuelMathTests
{
    [Theory] [InlineData(26008, true)] [InlineData(26009, true)] [InlineData(26010, true)] [InlineData(40000, false)] [InlineData(0, false)]
    public void IsMeat_OnlyThreeRottenMeats(int id, bool expected) => Assert.Equal(expected, NuclearFuelMath.IsMeat(id));

    [Theory] [InlineData(26008, 8000)] [InlineData(26009, 24000)] [InlineData(26010, 72000)]
    [InlineData(40000, 0)] [InlineData(0, 0)] [InlineData(-1, 0)]
    public void RadiationOf_IsSpecTable(int id, int expected) => Assert.Equal(expected, NuclearFuelMath.RadiationOf(id));

    [Fact] public void TicksAndEnergyAndMinutes_AreSpecTable()
    {   // 8000/160=50 拍；总发电 = 辐射值×1600/160；1 拍 = 10 游戏分钟；满仓 8×72000
        Assert.Equal(new[] { 50, 150, 450 }, new[] { 8000, 24000, 72000 }.Select(NuclearFuelMath.TicksOf));
        Assert.Equal(new long[] { 80000, 240000, 720000 }, new[] { 8000, 24000, 72000 }.Select(NuclearFuelMath.EnergyOf));
        Assert.Equal(new[] { 500, 1500, 4500 }, new[] { 8000, 24000, 72000 }.Select(NuclearFuelMath.MinutesRemaining));
        Assert.Equal(2250, NuclearFuelMath.MinutesRemaining(36000));     // 腐肉排烧掉一半
        Assert.Equal(3600, NuclearFuelMath.TicksOf(8 * 72000));          // 满仓连续烧 25 游戏日
    }

    [Fact] public void MeetsTenTimesFuel()
    {   // 对官方最省的超大型燃油发电机：发电 160/拍、耗料 1100 热值/拍、一桶柴油 48000 总发电 160×48000/1100
        Assert.True(NuclearFuelMath.BasePowerPerTick >= 10 * 160);
        Assert.True((float)NuclearFuelMath.BasePowerPerTick / NuclearFuelMath.FuelRatePerTick >= 10 * (160f / 1100f));
        Assert.True(NuclearFuelMath.EnergyOf(NuclearFuelMath.RadiationOf(NuclearFuelMath.MeatStrip)) >= 10 * 160L * 48000 / 1100);
    }

    // Admission 是 internal 嵌套枚举，不能出现在 public 测试方法的签名里（CS0051）：按整数传入，断言前转回
    [Theory]
    [InlineData(26008, 0, 8, (int)NuclearFuelMath.Admission.Ok)] [InlineData(26010, 7, 8, (int)NuclearFuelMath.Admission.Ok)]
    [InlineData(26010, 8, 8, (int)NuclearFuelMath.Admission.Full)] [InlineData(26010, 8, 11, (int)NuclearFuelMath.Admission.Ok)]   // 扩容改装后 11 槽
    [InlineData(40000, 0, 8, (int)NuclearFuelMath.Admission.NotMeat)] [InlineData(40000, 8, 8, (int)NuclearFuelMath.Admission.NotMeat)]
    public void Admit_IsSpecTable(int configId, int slotsUsed, int maxSlots, int expected)
        => Assert.Equal((NuclearFuelMath.Admission)expected, NuclearFuelMath.Admit(configId, slotsUsed, maxSlots));

    [Fact] public void ActionFor_ByCurrentTitle()
    {
        Assert.Equal(NuclearPageTexts.Action.None, NuclearPageTexts.ActionFor(true, "反应堆控制台"));
        Assert.Equal(NuclearPageTexts.Action.ApplyNuclear, NuclearPageTexts.ActionFor(true, "燃油发电机"));
        Assert.Equal(NuclearPageTexts.Action.ApplyNuclear, NuclearPageTexts.ActionFor(true, null));
        Assert.Equal(NuclearPageTexts.Action.None, NuclearPageTexts.ActionFor(false, "燃油发电机"));
        Assert.Equal(NuclearPageTexts.Action.RestoreOfficial, NuclearPageTexts.ActionFor(false, "反应堆控制台"));
    }

    [Fact] public void Apply_WritesTenNonEmptyFields()
    {
        // 身份常量（spec §4.1）：家具 / 包裹 / 配方 / 电气行同号，模型供货按资源名分流
        Assert.Equal(99008, NuclearFuelMath.Id);
        Assert.Equal("P_NuclearReactor", NuclearFuelMath.ResName);

        var written = new List<KeyValuePair<string, string>>();
        NuclearPageTexts.Apply((k, v) => written.Add(new KeyValuePair<string, string>(k, v)));
        Assert.Equal(10, written.Count);
        // 键 = WebUI_FuelGenerator_LocalizationMsg 的属性名，逐个、按序钉死：SetText 对未知字段名静默不写，
        // 错一个页面就残留一处官方文案（测试若只数条数照样全绿）
        Assert.Equal(new[]
        {
            "pageTitle", "totalBurnLabel", "heatValueLabel", "fuelSectionTitle", "fuelSlotEmpty",
            "dragHint", "warningFuelOnly", "startBtnText", "stopBtnText", "autoStartHint"
        }, written.Select(w => w.Key));
        Assert.Equal(NuclearPageTexts.PageTitle, written.Single(w => w.Key == "pageTitle").Value);
        Assert.All(written, w => Assert.False(string.IsNullOrWhiteSpace(w.Value)));
    }
}
