using System.Collections.Generic;

namespace SurvivalLog.RedAlertTowers;

/// <summary>塔防波次奖励的腐肉保底规则（纯托管数值内核，零游戏/引擎依赖）。</summary>
internal static class WaveMeatMath
{
    /// <summary>按波次奖励 RewardSet ID 映射到保底腐肉配置 ID；非塔防波次奖励返回 0。</summary>
    internal static int GuaranteedMeatOf(int rewardSetId) => rewardSetId switch
    {
        71001 or 71002 or 71003 or 71008 or 71053 or 71054 or 71055 => NuclearFuelMath.MeatStrip,
        71004 or 71005 or 71009 or 71056 or 71057 or 71058 or 71071 or 71072 => NuclearFuelMath.MeatChunk,
        71006 or 71007 or 71010 or >= 71059 and <= 71070 => NuclearFuelMath.MeatSlab,
        _ => 0
    };

    /// <summary>判断已获得物品集合中是否已包含任意一种腐肉。</summary>
    internal static bool HasAnyMeat(IEnumerable<int> itemIds)
    {
        if (itemIds == null) return false;
        foreach (var id in itemIds)
        {
            if (NuclearFuelMath.IsMeat(id)) return true;
        }
        return false;
    }

    /// <summary>计算需要补发的腐肉配置 ID：已有任意腐肉或非塔防波次奖励时返回 0。</summary>
    internal static int ResolveMissingMeat(int rewardSetId, IEnumerable<int> alreadyGrantedIds)
    {
        var meat = GuaranteedMeatOf(rewardSetId);
        return meat != 0 && !HasAnyMeat(alreadyGrantedIds) ? meat : 0;
    }

    /// <summary>腐肉配置 ID 对应的默认中文名；非腐肉返回 null。</summary>
    internal static string MeatNameOf(int configId) => configId switch
    {
        NuclearFuelMath.MeatStrip => "腐肉条",
        NuclearFuelMath.MeatChunk => "腐肉块",
        NuclearFuelMath.MeatSlab => "腐肉排",
        _ => null
    };

    /// <summary>把保底腐肉条目标追加到战报「补给」文本中（沿用官方 `; 物品×1` 格式，已存在时不重复追加）。</summary>
    internal static string AppendRewardText(string rewardText, string itemName)
    {
        if (string.IsNullOrEmpty(itemName)) return rewardText;
        var entry = itemName + "×1";
        if (string.IsNullOrEmpty(rewardText)) return entry;
        if (rewardText.Contains(itemName)) return rewardText;
        return rewardText + "; " + entry;
    }
}
