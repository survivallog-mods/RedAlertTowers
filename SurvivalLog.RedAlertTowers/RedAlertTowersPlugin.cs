using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using SurvivalLog.DefenseShared;

namespace SurvivalLog.RedAlertTowers;

/// <summary>红警防线：磁暴线圈 / 光棱塔。机制与实证见 DESIGN.md。</summary>
[BepInPlugin(Guid, Name, Version)]
public sealed class RedAlertTowersPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.redalerttowers";
    public const string Name = "RedAlertTowers";
    public const string Version = "0.0.0";   // 待作者定号（与 csproj 一致）

    internal static new ManualLogSource Log;   // new：显式遮蔽 BasePlugin.Log 实例属性
    internal static ConfigEntry<bool> Enabled;

    public override void Load()
    {
        Log = base.Log;
        DefenseHost.Trace = Trace;
        Enabled = Config.Bind("General", "Enabled", true, "总开关：false=全部功能还原官方（本局已生效的改动保留，重启后完全干净）。");
        ModDevices.Register(TeslaCoil.Def);
        ModDevices.Register(PrismTower.Def);

        // 逐类挂载+异常隔离（2026-10-25 事故教训：PatchAll 整包挂载时单个补丁 IL 编译错会炸掉整个
        // Load()——Ticker/loaded 行全没执行，"补丁在跑轮询全无"的残废态。逐类隔离后坏一个不连坐）。
        var harmony = new HarmonyLib.Harmony(Guid);
        foreach (var t in typeof(RedAlertTowersPlugin).Assembly.GetTypes())
        {
            if (!t.IsClass || !t.IsDefined(typeof(HarmonyLib.HarmonyPatch), false)) continue;
            try { harmony.CreateClassProcessor(t).Patch(); }
            catch (Exception e) { Trace("patch 挂载失败 " + t.Name + ": " + e.Message); }
        }

        SurvivalLog.ModShared.WelcomeTip.Install(Log);

        Trace("loaded：cfg=" + Enabled.Value);
        Log.LogInfo("[RedAlertTowers] 红警防线 loaded（磁暴线圈/光棱塔）");
    }

    /// <summary>自证文件（硬规则9：不依赖 LogOutput.log）。每行带时间戳。</summary>
    internal static void Trace(string line)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(Paths.BepInExRootPath, "RedAlertTowers_trace.txt"), $"[{DateTime.Now:HH:mm:ss}] {line}\n"); }
        catch { }
    }
}
