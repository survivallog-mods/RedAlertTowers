using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using SurvivalLog.DefenseShared;
using GameCore.HotUpdate.Battle.Logic;    // BattleLogicWorld
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>红警防线：磁暴线圈 / 光棱塔 / 核电站。机制与实证见 DESIGN.md。</summary>
[BepInPlugin(Guid, Name, Version)]
public sealed class RedAlertTowersPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.redalerttowers";
    public const string Name = "RedAlertTowers";
    public const string Version = "1.3.7";   // 与 csproj 一致

    internal static new ManualLogSource Log;   // new：显式遮蔽 BasePlugin.Log 实例属性
    internal static ConfigEntry<bool> Enabled;

    public override void Load()
    {
        Log = base.Log;
        DefenseHost.Trace = Trace;
        DefenseHost.SlotKey = () => WorldGeneration.Key;
        Enabled = Config.Bind("General", "Enabled", true, "总开关：false=全部功能还原官方（本局已生效的改动保留，重启后完全干净）。");
        ModDevices.Register(TeslaCoil.Def);
        ModDevices.Register(PrismTower.Def);

        // 逐类挂载+异常隔离（2026-10-25 事故教训：PatchAll 整包挂载时单个补丁 IL 编译错会炸掉整个
        // Load()——Ticker/loaded 行全没执行，"补丁在跑轮询全无"的残废态。逐类隔离后坏一个不连坐）。
        var harmony = new HarmonyLib.Harmony(Guid);
        var mounted = 0;
        var failed = 0;
        foreach (var t in typeof(RedAlertTowersPlugin).Assembly.GetTypes())
        {
            if (!t.IsClass || !t.IsDefined(typeof(HarmonyLib.HarmonyPatch), false)) continue;
            try { harmony.CreateClassProcessor(t).Patch(); mounted++; }
            catch (Exception e) { failed++; Trace("patch 挂载失败 " + t.Name + ": " + e.Message); }
        }
        Trace("[RA] patches mounted=" + mounted + " failed=" + failed);   // 正向自证：成功挂载的补丁类数

        // 双 ticker：各挂一个独立 GameObject（快注入 ticker 退役用 SetActive(false)，不连坐主 ticker）
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<RaTicker>())
            ClassInjector.RegisterTypeInIl2Cpp<RaTicker>();
        var go = new GameObject("RedAlertTowers.Ticker");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<RaTicker>();

        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<RaFastTicker>())
            ClassInjector.RegisterTypeInIl2Cpp<RaFastTicker>();
        var fastGo = new GameObject("RedAlertTowers.FastTicker");
        Object.DontDestroyOnLoad(fastGo);
        fastGo.AddComponent<RaFastTicker>();

        DeviceHoverContent.Register(CoilLink.HoverBuffs);
        SurvivalLog.ModShared.WelcomeTip.Install(Log);

        Trace("loaded：cfg=" + Enabled.Value);
        Log.LogInfo("[RedAlertTowers] 红警防线 loaded（磁暴线圈/光棱塔/核电站）");
    }

    /// <summary>自证文件（硬规则9：不依赖 LogOutput.log）。每行带时间戳。</summary>
    internal static void Trace(string line)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(Paths.BepInExRootPath, "RedAlertTowers_trace.txt"), $"[{DateTime.Now:HH:mm:ss}] {line}\n"); }
        catch { }
    }
}

/// <summary>世界代数＝战斗世界从无到有的次数（主菜单进档即加一），经 DefenseHost.SlotKey 提供给公共代码判定换档
///（DeviceModelHeal 的自愈尝试计数随它清零）。不读 GameSaveManager.GetLastPlayFileName——该接口保存后会返回新档名，
/// 轮询它会把每次保存误判成换档。</summary>
internal static class WorldGeneration
{
    private static bool _prev;   // 上一帧 BattleLogicWorld 是否已建
    private static int _gen;

    /// <summary>当前存档槽标识 "world#&lt;代数&gt;"。</summary>
    internal static string Key => "world#" + _gen;

    /// <summary>每帧读一次 BaseSingleton&lt;BattleLogicWorld&gt;.IsInstanceCreated，从假变真时代数加一。</summary>
    internal static void Poll()
    {
        try
        {
            var created = GameCore.HotUpdate.BaseSingleton<BattleLogicWorld>.IsInstanceCreated;
            if (created && !_prev) _gen++;
            _prev = created;
        }
        catch { }
    }
}

/// <summary>2 秒主巡检：规则登记、表注入、联动档位、失联模型自愈按拍执行（表未装好时各步静默跳过，下拍再试）。
/// Update 必须 public + 双构造器（RoleUnlock RoleTicker 实证模式：interop 注入类的引擎回调只桥接 public 生命周期方法
/// ——private 版在场景切换后停止回调）。门=Enabled 总开关（关=轮询停，已生效改动保留，重启干净）；每步各自 try/catch
/// 落 trace，坏一步不连坐其余步。</summary>
internal sealed class RaTicker : MonoBehaviour
{
    private float _acc;
    public RaTicker(IntPtr p) : base(p) { }
    public RaTicker() { }
    public void Update()
    {
        WorldGeneration.Poll();   // 换档检测（只读）每帧都跑，不受下面的总开关门约束
        _acc += UnityEngine.Time.unscaledDeltaTime;
        if (_acc < 2f) return;
        _acc = 0;
        if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return;
        try { DeviceBiteRule.OnStep(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Bite: " + e.Message); }
        try { DeviceRepairRule.OnStep(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Repair: " + e.Message); }
        var coilGreen = false;
        try { coilGreen = TeslaCoil.TryInjectFast(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Coil: " + e.Message); }
        try { CoilLink.OnStep(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker CoilLink: " + e.Message); }   // 必须在 TeslaCoil 之后：行注入先于档位写入
        var prismGreen = false;
        try { prismGreen = PrismTower.TryInjectFast(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Prism: " + e.Message); }
        try { NuclearReactor.TryInjectFast(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Nuclear: " + e.Message); }
        if (coilGreen && prismGreen)   // 表注入全绿后才自愈：表没注入好就重建会白白耗掉每台 3 次的尝试机会
        {
            try { DeviceModelHeal.HealModellessDevices(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Heal: " + e.Message); }
        }
    }
}

/// <summary>快注入 ticker（0.25s）：race 实证（囤鼠桃园两场 live trace，2026-10-31）——存档家具实例化可先于表注入落地
///（旧注入门=ConfigManager 就绪 + 2s 主巡检步进），输掉竞态的会话里设备以「无模型」态出生（官方 LoadGameObject miss
/// 返 null 时我方 supply 尚未 armed）。本 ticker 只跑表注入快路（TeslaCoil / PrismTower 的 TryInjectFast，不含
/// FX/heal 全量巡检），同一轮两者都全绿即退役（SetActive(false) + 一条 trace），此后零开销常驻；2s 主 ticker 的哨兵
/// 重放职责不受影响。注册模式同 RaTicker，GameObject 独立——退役 SetActive(false) 不连坐主 ticker。门=Enabled 总开关。</summary>
internal sealed class RaFastTicker : MonoBehaviour
{
    private float _acc;
    private bool _retired;
    public RaFastTicker(IntPtr p) : base(p) { }
    public RaFastTicker() { }
    public void Update()
    {
        if (_retired) return;
        _acc += UnityEngine.Time.unscaledDeltaTime;
        if (_acc < 0.25f) return;
        _acc = 0;
        if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return;
        var coilGreen = false;
        var prismGreen = false;
        try { coilGreen = TeslaCoil.TryInjectFast(); } catch (Exception e) { RedAlertTowersPlugin.Trace("[Coil] fast-inject: " + e.Message); }
        try { prismGreen = PrismTower.TryInjectFast(); } catch (Exception e) { RedAlertTowersPlugin.Trace("[Prism] fast-inject: " + e.Message); }
        if (coilGreen && prismGreen) Retire();
    }

    private void Retire()
    {
        _retired = true;
        try { gameObject.SetActive(false); } catch { }
        RedAlertTowersPlugin.Trace("[RA] fast-inject armed→retired");
    }
}
