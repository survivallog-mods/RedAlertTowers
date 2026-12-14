using System;
using Xunit;

namespace SurvivalLog.RedAlertTowers.Tests;

public class WaveMeatMathTests
{
    [Theory]
    [InlineData(71001, 26008)]
    [InlineData(71002, 26008)]
    [InlineData(71003, 26008)]
    [InlineData(71008, 26008)]
    [InlineData(71053, 26008)]
    [InlineData(71054, 26008)]
    [InlineData(71055, 26008)]
    [InlineData(71004, 26009)]
    [InlineData(71005, 26009)]
    [InlineData(71009, 26009)]
    [InlineData(71056, 26009)]
    [InlineData(71057, 26009)]
    [InlineData(71058, 26009)]
    [InlineData(71071, 26009)]
    [InlineData(71072, 26009)]
    [InlineData(71006, 26010)]
    [InlineData(71007, 26010)]
    [InlineData(71010, 26010)]
    [InlineData(71059, 26010)]
    [InlineData(71060, 26010)]
    [InlineData(71061, 26010)]
    [InlineData(71062, 26010)]
    [InlineData(71063, 26010)]
    [InlineData(71064, 26010)]
    [InlineData(71065, 26010)]
    [InlineData(71066, 26010)]
    [InlineData(71067, 26010)]
    [InlineData(71068, 26010)]
    [InlineData(71069, 26010)]
    [InlineData(71070, 26010)]
    public void GuaranteedMeatOf_MapsAllWaveRewardSets(int rewardSetId, int expectedMeatId)
        => Assert.Equal(expectedMeatId, WaveMeatMath.GuaranteedMeatOf(rewardSetId));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(70007)]
    [InlineData(71011)]
    [InlineData(71012)]
    [InlineData(48000)]
    [InlineData(71111)]
    public void GuaranteedMeatOf_IgnoresNonWaveRewardSets(int rewardSetId)
        => Assert.Equal(0, WaveMeatMath.GuaranteedMeatOf(rewardSetId));

    [Fact]
    public void ResolveMissingMeat_GrantsWhenAbsent_SkipsWhenAnyMeatPresent()
    {
        Assert.Equal(26008, WaveMeatMath.ResolveMissingMeat(71001, Array.Empty<int>()));
        Assert.Equal(26009, WaveMeatMath.ResolveMissingMeat(71004, new[] { 20001, 20310 }));
        Assert.Equal(0, WaveMeatMath.ResolveMissingMeat(71001, new[] { 26008 }));
        Assert.Equal(0, WaveMeatMath.ResolveMissingMeat(71006, new[] { 26008 }));
        Assert.Equal(0, WaveMeatMath.ResolveMissingMeat(71004, new[] { 20001, 26010 }));
        Assert.Equal(0, WaveMeatMath.ResolveMissingMeat(71011, Array.Empty<int>()));
    }
}
