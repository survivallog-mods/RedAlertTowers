using System;
using System.Reflection;
using HarmonyLib;
using SurvivalLog.DefenseShared;
using SurvivalLog.ModShared;

namespace SurvivalLog.RedAlertTowers;

/// <summary>核电站「99008」：五表内存注入 + 防线 Lv4 解锁登记 + 读档竞态前缀兜底（结构同磁暴线圈 / 光棱塔，
/// 数值取自 NuclearFuelMath）。登记为官方「发电机」类型（ElectricalType 3）的家电，带一行自己的电气配置，发电、扣料、
/// 存档全走官方供电系统。不登记进 ModDevices（塔设备登记表），Def 只借 ModDevices.EnsureIcon 落图标；模型走 bundle prefab
///（NuclearReactorModel 供应），全绿当拍即武装。</summary>
internal static class NuclearReactor
{
    internal const int Id = NuclearFuelMath.Id;
    internal static readonly ModDevices.Def Def = new ModDevices.Def(Id, "ra_nuclear_reactor.png");

    /// <summary>配方材料：核心芯片 9009×2 + 集成电路 20371×10 + 电线 20372×12 + 钢化玻璃 20312×8 + 碳纤维板 20378×4。</summary>
    internal static readonly int[] Materials = { 9009, 9009, 20371, 20371, 20371, 20371, 20371, 20371, 20371, 20371, 20371, 20371, 20372, 20372, 20372, 20372, 20372, 20372, 20372, 20372, 20372, 20372, 20372, 20372, 20312, 20312, 20312, 20312, 20312, 20312, 20312, 20312, 20378, 20378, 20378, 20378 };

    private const int DefenseLvKey = 4;
    private const string Lv4AppendText = "\\n新增：解锁 核电站";
    private const int UnpackAction = 100026004;
    private const string IconTex = "Assets/RuntimeAssets/Texture/Material/UI_Item_Icon_Mat_M_muban";
    private const string IconWebMat = "../../Res/Material/UI_Item_Icon_Mat_M_muban.png";

    /// <summary>专属图标的 WebUI 相对路径；null=本会话退回木板占位（ModDevices.EnsureIcon 定版）。</summary>
    private static string _iconWeb;

    /// <summary>哨兵异常的 trace 每会话只打一次。</summary>
    private static bool _sentinelTraced;

    private static string IconNow => _iconWeb ?? IconTex;
    private static string IconWebNow => _iconWeb ?? IconWebMat;

    private const string PackageModel = "Assets/RuntimeAssets/Prefabs/Furniture/P_Paperbox_009_S1_M02";

    internal static bool TryInjectFast() => EnsureTables();

    /// <summary>只读哨兵：五张表是否都已就位。</summary>
    internal static bool IsGreen()
    {
        var cm = BagTable.Cm();
        return cm != null && SentinelsGreen(cm);
    }

    private static bool EnsureTables()
    {
        var cm = BagTable.Cm();
        if (cm == null) return false;
        if (cm._Config_FurnitureElectrical_Dict == null || cm._Config_Furniture_Dict == null || cm._Config_Item_Dict == null
            || cm._Config_ProductionList_Dict == null || cm._Config_DefenseLv_Dict == null) return false;

        _iconWeb = ModDevices.EnsureIcon(Def);

        if (SentinelsGreen(cm))
        {
            NuclearReactorModel.Arm();
            return true;
        }
        Inject(cm);
        if (!SentinelsGreen(cm)) return false;
        NuclearReactorModel.Arm();
        return true;
    }

    private static bool SentinelsGreen(GameCore.HotUpdate.ConfigManager cm)
    {
        try
        {
            var lv4 = cm._Config_DefenseLv_Dict.TryGetValue(DefenseLvKey, out var row) ? row : null;
            return cm._Config_FurnitureElectrical_Dict.ContainsKey(Id) && cm._Config_Furniture_Dict.ContainsKey(Id)
                   && cm._Config_Item_Dict.ContainsKey(Id) && cm._Config_ProductionList_Dict.ContainsKey(Id)
                   && lv4 != null && Contains(lv4.unlock_recipes, Id);
        }
        catch (Exception e)
        {
            if (!_sentinelTraced)
            {
                _sentinelTraced = true;
                RedAlertTowersPlugin.Trace("[Nuclear] sentinel: " + e.GetType().Name + ": " + e.Message
                                           + "（表哨兵读取异常＝五表不算就位、核电站不武装；本会话只打这一条）");
            }
            return false;
        }
    }

    private static void Inject(GameCore.HotUpdate.ConfigManager cm)
    {
        try
        {
            InjectElectrical(cm._Config_FurnitureElectrical_Dict);
            InjectFurniture(cm._Config_Furniture_Dict);
            InjectItem(cm._Config_Item_Dict);
            InjectRecipe(cm._Config_ProductionList_Dict);
            var lv4 = UnlockDefenseLv4(cm._Config_DefenseLv_Dict);
            RedAlertTowersPlugin.Trace($"[Nuclear] tables injected {Id} elec={Id} gen={NuclearFuelMath.BasePowerPerTick} rate={NuclearFuelMath.FuelRatePerTick} cap={NuclearFuelMath.Capacity} slots={NuclearFuelMath.FuelSlots}"
                                       + (lv4 ? " + defenseLv4 unlocked" : " defenseLv4 row missing"));
        }
        catch (Exception e) { RedAlertTowersPlugin.Trace("[Nuclear] Inject: " + e.GetType().Name + ": " + e.Message); }
    }

    /// <summary>电气行：官方「发电机」类型；五个数值取自 NuclearFuelMath（单一数据源）。</summary>
    private static void InjectElectrical(Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_FurnitureElectrical> el)
    {
        if (!el.TryGetValue(Id, out var e) || e == null)
        {
            e = new GameCore.HotUpdate.Config_FurnitureElectrical();
            el[Id] = e;
        }
        e.ID = Id;
        e.ElectricalType = 3;
        e.BasePower = NuclearFuelMath.BasePowerPerTick;
        e.FuelCost = 0f;
        e.FuelSlotCount = NuclearFuelMath.FuelSlots;
        e.FuelRate = NuclearFuelMath.FuelRatePerTick;
        e.InjectPower = 0f;
        e.Capacity = NuclearFuelMath.Capacity;
        e.AllowedRooms = L();
    }

    private static void InjectFurniture(Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_Furniture> fu)
    {
        if (!fu.TryGetValue(Id, out var f) || f == null)
        {
            f = new GameCore.HotUpdate.Config_Furniture();
            fu[Id] = f;
        }
        f.ID = Id;
        f.Name = "核电站"; f.Name_Local = "核电站";
        f.FsmName = "";
        f.Story = 0;
        f.ResName = NuclearFuelMath.ResName;
        f.BagResName = "P_WoodBox_03";
        f.ICON = IconWebNow;
        f.FurniturePrice = 0;
        f.PawnPrice = 0;
        f.PurchaseRewardSetId = 0;
        f.InstallTime = 400;
        f.Des = "核电站。以腐肉为燃料的反应堆，发电量与储电量都远超燃油发电机；八格燃料仓，腐肉烧完自动关机。";
        f.Des_Local = f.Des;
        f.FurnitureType = 0;
        f.ShopPage = 0;
        f.DemoTwoMode = 0;
        f.SlotType = 3;
        f.isAutoSilence = false;
        f.isShowName = true;
        f.ShowStorage = 0;
        f.isShowHP = false;
        f.FurnitureHP = 1000; f.FurnitureHPMax = 1000;
        f.FurnitureLowHP = ""; f.FurnitureLowHP_Local = "";
        f.isFurnitureDead = false;
        f.FurnitureDeadText = ""; f.FurnitureDeadText_Local = "";
        f.FurnitureFunc = L(1755);
        f.RemoveFunc = L(299);
        f.MoveFunc = L(1608);
        f.RemoveGet = L(20371, 20371, 20371, 20371, 20372, 20372, 20372, 20372, 20312, 20312);
        f.ActionId = 2;
        f.ActionPos = "";
        f.PlantFurnitureID = 0;
        f.CookFurnitureID = 0;
        f.VaseCapacity = 0;
        f.BagId = 0;
        f.IsElectrical = true;
        f.ElectricalType = 3;
        f.ColdRate = 0f;
        f.PowerCost = 0;
        f.PowerMode = 0;
        f.HeatOutput = 0;
        f.ElectricalFurnitureID = NuclearFuelMath.Id;
        f.RestoreCoeff = 0f;
        f.DefReduceCoeff = 0f;
        f.InCodex = false;
        f.LootRandomGroupId = 0;
        f.LootRandomGroupId_P1 = 0; f.LootRandomGroupId_P2 = 0; f.LootRandomGroupId_P3 = 0; f.LootRandomGroupId_P4 = 0;
        f.LootRandomCount = 0;
        f.RotProductOverride = L();
        f.RotSourceSubCategory = L();
        f.BagAcceptCategory = 0;
        f.RobotPlayerID = 0;
    }

    private static void InjectItem(Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_Item> it)
    {
        if (!it.TryGetValue(Id, out var i) || i == null)
        {
            i = new GameCore.HotUpdate.Config_Item();
            it[Id] = i;
        }
        i.ID = Id;
        i.ItemName = "核电站包裹"; i.ItemName_Local = "核电站包裹";
        i.ItemDes1 = ""; i.ItemDes1_Local = "";
        i.ItemDes2 = "拆封后可安装到「大」型地面位的核电站"; i.ItemDes2_Local = i.ItemDes2;
        i.ValueDisplay1 = 0f; i.ValueDisplay2 = 0f; i.ValueDisplay3 = 0f; i.ValueDisplay4 = 0f; i.ValueDisplay5 = 0f;
        i.StackLimit = 1;
        i.Category = 14; i.SubCategory = 0;
        i.CanCook = false;
        i.FoodTag1 = 0; i.FoodTag2 = 0; i.FoodTag3 = 0;
        i.Size = L(3, 3);
        i.price = 0;
        i.weight = 30000;
        i.Life = -1;
        i.IT_Rot_Threshold = 0f;
        i.It_Rot_Product_Id = L();
        i.UseTimes = 1;
        i.CantUse = false;
        i.CanUsePeace = true;
        i.OverdueDebuff = L();
        i.DebuffPow = L();
        i.Taste = 0;
        i.WishPower = 0;
        i.Story = 0;
        i.DailyMax = 0;
        i.Plant = 0;
        i.Plant_Fast = 0f;
        i.Burnable = false;
        i.BurnValue = 0;
        i.Trap = 0;
        i.TargetFurnitureID = NuclearFuelMath.Id;
        i.Prey_Rarity = 0;
        i.IT_Discovery_Exp = 0;
        i.CaptureExp = 0;
        i.ItemFmodPath = "";
        i.Icon = IconNow; i.WebIcon = IconWebNow;
        i.Model = PackageModel;
        i.ConditionSetId = 0;
        i.IsHighDemand = false;
        i.TradeValue = 0;
        i.RecommendType = 0;
        i.RecommendWeight = 0;
        i.InCodex = false;
        i.DemoTwoMode = 0;
        i.VaseLife = 0;
        i.VaseMoraleRate = 0f;
        i.VaseModel = "";
        i.CanBrew = false;
        i.CutProductId = 0;
        i.TradeSellRate = 0f;
        i.KeepWeightOnUse = false;
        i.UseAction = UnpackAction;
    }

    private static void InjectRecipe(Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_ProductionList> pl)
    {
        if (!pl.TryGetValue(Id, out var r) || r == null)
        {
            r = new GameCore.HotUpdate.Config_ProductionList();
            pl[Id] = r;
        }
        r.ID = Id;
        r.ShopName = "核电站包裹"; r.ShopName_Local = "核电站包裹";
        r.DemoTwoMode = 0;
        r.IsUseable = true;
        r.MaterialList = L(Materials);
        r.ProductID = L(Id);
        r.FailedID = L();
        r.Level = 1;
        r.DiscountRate = 1f;
        r.LifeMin = 150;
        r.show_level = 0;
        r.craft_level = 0;
        r.perfect_item_id = L();
        r.perfect_rate = 0f;
        r.discovery_exp = 150;
        r.InCodex = true;
        r.NoteCategory = 5;   // 工作台页签：5=电力能源（6=防御设施）
        r.defense_exp = 40;
    }

    private static bool UnlockDefenseLv4(Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_DefenseLv> dl)
    {
        if (!dl.TryGetValue(DefenseLvKey, out var lv4) || lv4 == null) return false;
        if (lv4.unlock_recipes == null) lv4.unlock_recipes = L();
        if (!Contains(lv4.unlock_recipes, Id)) lv4.unlock_recipes.Add(Id);
        var info = lv4.Info_Local;
        if (string.IsNullOrEmpty(info)) info = "工事技师";
        if (!info.Contains("新增：解锁 核电站")) lv4.Info_Local = info + Lv4AppendText;
        return true;
    }

    private static Il2CppSystem.Collections.Generic.List<int> L(params int[] v)
    {
        var l = new Il2CppSystem.Collections.Generic.List<int>();
        foreach (var x in v) l.Add(x);
        return l;
    }

    private static bool Contains(Il2CppSystem.Collections.Generic.List<int> list, int v)
    {
        if (list == null) return false;
        for (var i = 0; i < list.Count; i++) if (list[i] == v) return true;
        return false;
    }

    /// <summary>读档竞态兜底：核电站初始化前缀——表未就位就同步补表，官方初始化照常建燃料组件、取模型；非核电站只多一次整数比较；补表出异常只落 trace，任何情况下都放行官方初始化。
    /// 门=Enabled 总开关（关着 → 不补表，照常放行官方初始化）。</summary>
    [HarmonyPatch]
    private static class InitPrefix
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(GameCore.HotUpdate.Battle.Logic.Furniture), "Initialize",
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(UnityEngine.Vector3) });

        private static bool Prefix(GameCore.HotUpdate.Battle.Logic.Furniture __instance, int __0)
        {
            if (__0 != Id) return true;
            if (RedAlertTowersPlugin.Enabled != null && !RedAlertTowersPlugin.Enabled.Value) return true;
            try
            {
                if (!IsGreen()) RedAlertTowersPlugin.Trace("[Nuclear] pre-init inject id=" + __instance.InstanceId);
                TryInjectFast();
            }
            catch (Exception e) { RedAlertTowersPlugin.Trace($"[Nuclear] pre-init: {e.GetType().Name}: {e.Message} id={__instance.InstanceId}"); }
            return true;
        }
    }
}
