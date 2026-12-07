# 核电站 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 给红警防线加第三件设施「核电站」（ID 99008）：摆在家里的发电 + 储电家具，烧三种腐肉，发电、扣料、可用时长、存档全部走官方供电系统。

**Architecture:** 核电站登记为官方「发电机」类型（`ElectricalType = 3`）的家具，带一行自己的电气配置。mod 只做六类事：五表注入、加料入口换皮（私有辐射值表）、页面放行与背包标记、页面文案、储电容量补丁、读档竞态前缀兜底。模型用已做好的体素 bundle `redalert_nuclear_reactor`，页面复用官方燃油发电机页。

**Tech Stack:** BepInEx 6 IL2CPP、HarmonyX、Unity 6000.2.7f2、xUnit（net6.0 单文件链接）、PowerShell 调 Unity 批处理。

**Spec:** `docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md`（配套 `docs/adr/0003-nuclear-reactor-rides-on-official-generator.md`、`docs/adr/0004-zombie-meat-as-private-fuel.md`）

## Global Constraints

- 分支：`git switch -c feat/nuclear-reactor`（工作区既有未提交的模型管线改动随行，不 stash、不回退）。
- 实证基线 gamekb `2026-12-05_27111138`，spec 里的 RVA 均为该版；本文用到的互操作签名已于 2026-12-07 用反射逐个核对过。
- ID **99008**（家具 / 包裹 / 配方 / 电气行同号）；ResName **`P_NuclearReactor`**；bundle **`redalert_nuclear_reactor`**；图标 **`ra_nuclear_reactor.png`**。
- 电气行：`ElectricalType 3`、`BasePower 1600`、`FuelRate 160`、`FuelSlotCount 8`、`Capacity 20000`、`FuelCost 0`、`InjectPower 0`、`AllowedRooms` 空。
- 辐射值：26008 腐肉条 **8000**、26009 腐肉块 **24000**、26010 腐肉排 **72000**；只收这三件，按配置 ID 判定。
- 家具行照抄官方 42002「超大型燃油发电机」，改动：`Name / Name_Local` 核电站、`ResName`、图标、描述、`FurniturePrice 0`、`PurchaseRewardSetId 0`、`ShopPage 0`、`DemoTwoMode 0`、`ElectricalFurnitureID 99008`、`RemoveGet [20371×4, 20372×4, 20312×2]`、`InCodex false`。保持 `FsmName ""`、`SlotType 3`、`InstallTime 400`、耐久 1000 / 1000、`isShowHP false`、`FurnitureFunc [1755]`、`RemoveFunc [299]`、`MoveFunc [1608]`、`PowerMode 0`、`PowerCost 0`。
- 包裹行：`Category 14`、`Size [3,3]`、`weight 30000`、`UseAction 100026004`、`TargetFurnitureID 99008`、`Model "Assets/RuntimeAssets/Prefabs/Furniture/P_Paperbox_009_S1_M02"`。
- 配方：`9009×2 + 20371×10 + 20372×12 + 20312×8 + 20378×4`；`LifeMin 150`、`discovery_exp 150`、`defense_exp 40`、`NoteCategory 6`。防线 Lv4 的 `unlock_recipes` 追加 99008，`Info_Local` 追加 `\n新增：解锁 核电站`。
- 页面文案覆盖 10 个字段，值见 Task 6 的表；`pageTitle` = **「反应堆控制台」**。
- 模型：安装缩放 **0.30**；`YawOffset` 首版 **30°**（体素管线约定相机在家具右前方 30°，见 `_tools/nuclear_voxel.py` 的 `VIEW_AZ`）。
- **不**登记进 `ModDevices`；**不**改 `DefenseShared/`、`ModShared/`、任何官方 HTML / JS；不新增 cfg 键；版本号由作者定。
- Harmony 补丁一律写成带 `[HarmonyPatch]` 的嵌套私有类 + `TargetMethod()`（`AccessTools.Method`），参数用 `__instance / __0 / __1 / __result` 位置绑定（仓库惯例）。入口 `RedAlertTowersPlugin.Load` 逐类自动装配，不手工 `Patch`。
- 注入的 MonoBehaviour：双构造器（`IntPtr` + 无参）、`Update` public、内部 try/catch 限次 trace。
- 新增文件 ≤ 300 行（辅助模块）/ ≤ 500 行（模块）。
- 编译：`E:\Game\Mod\survivallog-mods\sdk\dotnet\dotnet.exe`（不在 PATH）。Unity 只经 `_tools\EGAssets\build.ps1` 调用。读外部文件的 Python 一律 `-I`。
- 实机验证由作者操作；实现方交付构建、单测结果、trace 自证行，不自行报「修好」。
- 提交格式 `<type>：<描述>`（中文冒号）。提交步骤只在作者同意执行本计划（含提交）之后才做。

## Review Focus

1. **官方发电机加柴油会经过加料入口的前缀**（暖炉、灶台、任何非 99008 家具同理）：必须原样放行。→ Task 4 Step 1 首行早退；Task 10 实机第 12 条。
2. **柴油想进核电站、腐肉想进官方设备**：两边都拒。→ Task 1 `Admit_IsSpecTable`（`40000 → NotMeat`）；Task 10 实机第 4 条。
3. **先开核电站页面、再开官方发电机页面**：文案必须切回官方，背包里柴油重新可拖。→ Task 1 `ActionFor_ByCurrentTitle`、`Apply_WritesTenNonEmptyFields`；Task 10 实机第 12 条。
4. **槽满时右键腐肉**：提示「燃料槽已满」且不扣物品；点了「扩容改装」天赋后按实际槽数算，不能误报满。→ Task 1 `Admit_IsSpecTable` 的 `(26010, 8, 8) → Full` 与 `(26010, 8, 11) → Ok`；Task 10 实机第 3、10 条。
5. **读档早于表注入**：核电站不能变成没有燃料组件的空壳。→ Task 3 的 `Furniture.Initialize` 前缀；Task 10 实机第 15 条。

---

### Task 1: 纯数值内核与页面文案表（TDD）

**Files:**
- Create: `SurvivalLog.RedAlertTowers/NuclearFuelMath.cs`
- Create: `SurvivalLog.RedAlertTowers/NuclearPageTexts.cs`
- Create: `SurvivalLog.RedAlertTowers.Tests/NuclearFuelMathTests.cs`
- Modify: `SurvivalLog.RedAlertTowers.Tests/SurvivalLog.RedAlertTowers.Tests.csproj`（加两行 `<Compile Include>`）

**Interfaces:**
- Produces（两个 `internal static class`，纯 BCL，零 Unity / interop 引用）：
  ```csharp
  internal static class NuclearFuelMath
  {
      internal const int Id = 99008;
      internal const string ResName = "P_NuclearReactor";
      internal const int MeatStrip = 26008, MeatChunk = 26009, MeatSlab = 26010;
      internal const int BasePowerPerTick = 1600, FuelRatePerTick = 160, FuelSlots = 8, Capacity = 20000;
      internal const int MinutesPerTick = 10;
      internal enum Admission { Ok, NotMeat, Full }
      internal static bool IsMeat(int configId);
      internal static int RadiationOf(int configId);          // 非腐肉 → 0
      internal static int TicksOf(int radiation);             // radiation / FuelRatePerTick
      internal static long EnergyOf(int radiation);           // (long)radiation * BasePowerPerTick / FuelRatePerTick
      internal static int MinutesRemaining(int radiation);    // TicksOf × MinutesPerTick
      internal static Admission Admit(int configId, int slotsUsed, int maxSlots);   // 非腐肉先判 NotMeat；slotsUsed >= maxSlots → Full
  }

  internal static class NuclearPageTexts
  {
      internal enum Action { None, ApplyNuclear, RestoreOfficial }
      internal const string PageTitle = "反应堆控制台";
      internal static Action ActionFor(bool reactorPage, string pageTitle);   // 核电站页且标题≠PageTitle→ApplyNuclear；非核电站页且标题==PageTitle→RestoreOfficial；其余 None
      internal static void Apply(System.Action<string, string> set);         // 依次调 set(字段名, 文案)，共 10 次；字段名与文案见本任务 Step 3
  }
  ```

- [ ] **Step 1: 写失败测试**（`using` 同 `PrismForwardMathTests.cs` 头部，另加 `System.Collections.Generic`；断言值 = Global Constraints 定值）

  ```csharp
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

  [Theory]
  [InlineData(26008, 0, 8, (int)NuclearFuelMath.Admission.Ok)] [InlineData(26010, 7, 8, (int)NuclearFuelMath.Admission.Ok)]
  [InlineData(26010, 8, 8, (int)NuclearFuelMath.Admission.Full)] [InlineData(26010, 8, 11, (int)NuclearFuelMath.Admission.Ok)]   // 扩容改装后 11 槽
  [InlineData(40000, 0, 8, (int)NuclearFuelMath.Admission.NotMeat)] [InlineData(40000, 8, 8, (int)NuclearFuelMath.Admission.NotMeat)]
  public void Admit_IsSpecTable(int configId, int slotsUsed, int maxSlots, int expected)   // Admission 是 internal 嵌套枚举，不能进 public 测试方法签名（CS0051），按整数传入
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
      var written = new List<KeyValuePair<string, string>>();
      NuclearPageTexts.Apply((k, v) => written.Add(new KeyValuePair<string, string>(k, v)));
      Assert.Equal(10, written.Count);
      Assert.Equal(NuclearPageTexts.PageTitle, written.Single(w => w.Key == "pageTitle").Value);
      Assert.All(written, w => Assert.False(string.IsNullOrWhiteSpace(w.Value)));
  }
  ```

- [ ] **Step 2: 跑测试确认失败**

  Run: `E:\Game\Mod\survivallog-mods\sdk\dotnet\dotnet.exe test SurvivalLog.RedAlertTowers.Tests/SurvivalLog.RedAlertTowers.Tests.csproj --filter "FullyQualifiedName~NuclearFuelMath" --nologo`
  Expected: 编译错误 `NuclearFuelMath` 未定义。

- [ ] **Step 3: 实现 `NuclearFuelMath` 与 `NuclearPageTexts`**（签名见 Interfaces）

  `Apply` 写入的 10 个字段（字段名 = `WebUI_FuelGenerator_LocalizationMsg` 的属性名）：

  | 字段名 | 文案 |
  |---|---|
  | `pageTitle` | 反应堆控制台 |
  | `totalBurnLabel` | 总辐射值 |
  | `heatValueLabel` | 辐射值 |
  | `fuelSectionTitle` | 燃料槽（拖入腐肉 / 点击退回） |
  | `fuelSlotEmpty` | 反应堆 (空) |
  | `dragHint` | 从背包拖腐肉到料槽 · 消耗进度随核电站耗料更新 |
  | `warningFuelOnly` | 仅接受腐肉 |
  | `startBtnText` | 开启核电站 |
  | `stopBtnText` | 关闭核电站 |
  | `autoStartHint` | 储电充满后自动关机，省料 |

- [ ] **Step 4: 跑测试确认通过**

  Run: 同 Step 2。Expected: `失败: 0，通过: 21`（IsMeat 5 + RadiationOf 6 + Admit 6 + 四个各 1 项的 Fact）。

- [ ] **Step 5: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearFuelMath.cs SurvivalLog.RedAlertTowers/NuclearPageTexts.cs SurvivalLog.RedAlertTowers.Tests/
  git commit -m "test：核电站纯数值内核与页面文案表（NuclearFuelMath / NuclearPageTexts）"
  ```

### Task 2: 模型供应、图标与模型管线入库

**Files:**
- Create: `SurvivalLog.RedAlertTowers/NuclearReactorModel.cs`
- Create: `SurvivalLog.RedAlertTowers/Resources/ra_nuclear_reactor.png`（脚本生成）
- Create: `_tools/make_icon.py`（从 `../EndlessGuard/_tools/make_icon.py` 原样复制）
- Modify: `SurvivalLog.RedAlertTowers/TowerModelSupply.cs`（`SupplyCore` 加一个分支）
- Modify: `SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj`（两行 `EmbeddedResource`）
- 入库（文件已存在、尚未提交）：`_tools/nuclear_voxel*.py` ×4、`_tools/EGAssets/Assets/Editor/EGNuclearReactorVoxel.cs`（含 `.meta`）、`_tools/EGAssets/Assets/NuclearReactorBundle*`、`_tools/EGAssets/Assets/NuclearReactorExternal*`、`_tools/EGAssets/BundleOutput/redalert_nuclear_reactor`（以上未跟踪）；`.gitignore`（已跟踪文件的改动）；`docs/` 下三份新文档与本计划

**Interfaces:**
- Produces:
  ```csharp
  internal static class NuclearReactorModel
  {
      internal static void Arm();                                   // 表注入成功后调；之前 Supply 一律返回 null
      internal static GameObject Supply(string path, GameObject root, bool worldStays,
          Vector3? localPos, Vector3? localEuler, Vector3? localScale);   // 返回 null = 未接管
  }
  ```
  签名与 `PrismTowerModel.Supply` 相同，`TowerModelSupply` 按同一种方式调用。

- [ ] **Step 1: 出图标源图**——`powershell -NoProfile -ExecutionPolicy Bypass -File _tools\EGAssets\build.ps1 -Method EGAssets.EGNuclearReactorVoxel.Review`
  Expected: `_candidates\nuclear-reactor\review\unity_front.png` 出现（1024 透明底）。

- [ ] **Step 2: 裁图标**——`cp ../EndlessGuard/_tools/make_icon.py _tools/`，然后 `uv run --with pillow --with numpy python -I _tools/make_icon.py _candidates/nuclear-reactor/review/unity_front.png SurvivalLog.RedAlertTowers/Resources/ra_nuclear_reactor.png 256`
  Expected: 打印输出路径与 `(256, 256)`；看图：三座冷却塔完整、堆芯居中、无黑边。

- [ ] **Step 3: csproj 加内嵌资源**——在既有两个 bundle 的 `EmbeddedResource` 之后加：

  ```xml
  <EmbeddedResource Include="Resources\ra_nuclear_reactor.png" />
  <EmbeddedResource Include="..\_tools\EGAssets\BundleOutput\redalert_nuclear_reactor" LogicalName="SurvivalLog.RedAlertTowers.Resources.redalert_nuclear_reactor" />
  ```

- [ ] **Step 4: 实现 `NuclearReactorModel`**

  结构照 `PrismTowerModel`，差异只有这几处：
  - `InstallScale = 0.30f`；`YawOffset = 30f`；`BundleResource = "SurvivalLog.RedAlertTowers.Resources.redalert_nuclear_reactor"`；落盘文件 `RedAlertTowers\assets\redalert_nuclear_reactor`（解压用 `TeslaCoilModel.EnsureBundleFile`，标签 `"Nuclear"`）。
  - bundle 里只有网格和它的顶点色材质：不做材质替换；`LoadAssets` 只取第一个 `.prefab`。
  - 实例名 `"NuclearReactor"`。`localEuler` 有值时加上 `YawOffset`（只在 Y 轴），没值时用 `(0, YawOffset, 0)`；父子关系与缩放处理同光棱塔。
  - 默认根契约 `EnsureCollider(inst)`：根下没有任何 `Collider` 时加一个 `BoxCollider`，中心与尺寸取全部 `Renderer` 包围盒在根局部系的值（Task 8 按实测校正）。
  - 不挂特效。`Template` 被引擎回收时从 bundle 重载（同光棱塔 `EnsureLoaded` 的 `_loaded` 分支）。trace 前缀 `[Nuclear]`，前三台打 `model supplied #n pos=… scale=…`。

- [ ] **Step 5: `TowerModelSupply.SupplyCore` 加分支**——判 `path.IndexOf(NuclearFuelMath.ResName, StringComparison.Ordinal) >= 0` 时调 `NuclearReactorModel.Supply(...)`，返回 null 则原样返回 `fallback`；核验 trace 的触发条件也加上这个资源名。

- [ ] **Step 6: 编译**

  Run: `E:\Game\Mod\survivallog-mods\sdk\dotnet\dotnet.exe build SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj -c Release --nologo`
  Expected: `已成功生成`、`0 个错误`。

- [ ] **Step 7: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearReactorModel.cs SurvivalLog.RedAlertTowers/Resources/ra_nuclear_reactor.png SurvivalLog.RedAlertTowers/TowerModelSupply.cs SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj _tools/ .gitignore docs/
  git commit -m "feat：核电站模型供应、图标内嵌，体素复刻管线入库"
  ```

### Task 3: 五表注入、读档竞态兜底与主巡检接线

**Files:**
- Create: `SurvivalLog.RedAlertTowers/NuclearReactor.cs`
- Modify: `SurvivalLog.RedAlertTowers/RedAlertTowersPlugin.cs`（`RaTicker.Update` 加一步）

**Interfaces:**
- Consumes: `NuclearFuelMath`（Task 1）的全部常量；`NuclearReactorModel.Arm()`（Task 2）。
- Produces:
  ```csharp
  internal static class NuclearReactor
  {
      internal const int Id = NuclearFuelMath.Id;
      internal static readonly ModDevices.Def Def = new ModDevices.Def(Id, "ra_nuclear_reactor.png");   // 只给 EnsureIcon 用，不 Register
      internal static bool IsGreen();            // 只读哨兵：五张表是否都已就位
      internal static bool TryInjectFast();      // 未绿则注入，返回注入后是否全绿
  }
  ```

- [ ] **Step 1: 实现 `EnsureTables` / 哨兵 / `TryInjectFast`**——结构照抄 `TeslaCoil.EnsureTables`（`TeslaCoil.cs:36-73`），取五张表：`_Config_Furniture_Dict`、`_Config_FurnitureElectrical_Dict`、`_Config_Item_Dict`、`_Config_ProductionList_Dict`、`_Config_DefenseLv_Dict`。图标先走 `ModDevices.EnsureIcon(Def)`。全绿时调 `NuclearReactorModel.Arm()`。成功打一条 `[Nuclear] tables injected 99008 elec=99008 gen=1600 rate=160 cap=20000 slots=8 + defenseLv4 unlocked`。

- [ ] **Step 2: 写五处注入**（值 = Global Constraints）
  - 电气行：`new GameCore.HotUpdate.Config_FurnitureElectrical()`，九个属性按约束逐个赋值，`AllowedRooms` 给空列表。
  - 家具行：字段集照 `PrismTower.InjectFurniture`，值照约束；`ResName` 用 `NuclearFuelMath.ResName`；描述 `核电站。以腐肉为燃料的反应堆，发电量与储电量都远超燃油发电机；八格燃料仓，腐肉烧完自动关机。`；`ICON` 用 `Def.IconWeb`，落盘失败退两座塔同款木板图标。
  - 包裹行：字段集照 `PrismTower.InjectItem`；名称「核电站包裹」；`ItemDes2` = `拆封后可安装到「大」型地面位的核电站`。
  - 配方行：字段集照 `PrismTower.InjectRecipe`；`ShopName`「核电站包裹」。
  - Lv4 解锁：照 `PrismTower.UnlockDefenseLv4`，追加文字 `\n新增：解锁 核电站`。

- [ ] **Step 3: 加读档竞态前缀**——`NuclearReactor.cs` 内嵌套私有补丁类 `InitPrefix`：`TargetMethod` = `AccessTools.Method(typeof(GameCore.HotUpdate.Battle.Logic.Furniture), "Initialize", new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(UnityEngine.Vector3) })`；`static bool Prefix(GameCore.HotUpdate.Battle.Logic.Furniture __instance, int __0)`，依次：
  1. `__0 != Id` → `return true`（其余家具只多一次整数比较）。
  2. 总开关关着（`RedAlertTowersPlugin.Enabled` 为 false）→ `return true`，不补表。关着开关读档时，存档里已有的核电站与两座塔一样失去配置行（等同卸载）。
  3. `if (!IsGreen()) Trace("[Nuclear] pre-init inject id=" + __instance.InstanceId);`，再调 `TryInjectFast()`，`return true`。
  4. 第 3 步包在 try/catch 里：任何情况都返回 true，异常落一条 `[Nuclear] pre-init: <消息>`、绝不拦掉官方初始化（它挂在读档必经路径上）。

- [ ] **Step 4: 接线**——`RaTicker.Update` 里 `PrismTower.TryInjectFast()` 之后加一行：`try { NuclearReactor.TryInjectFast(); } catch (Exception e) { RedAlertTowersPlugin.Trace("ticker Nuclear: " + e.Message); }`。失联模型自愈的条件（`coilGreen && prismGreen`）不动。

- [ ] **Step 5: 编译**

  Run: 同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 6: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearReactor.cs SurvivalLog.RedAlertTowers/RedAlertTowersPlugin.cs
  git commit -m "feat：核电站五表注入、防线 Lv4 解锁与读档竞态前缀兜底"
  ```

### Task 4: 加料入口换皮（P1）

**Files:**
- Create: `SurvivalLog.RedAlertTowers/NuclearFuelGate.cs`

**Interfaces:**
- Consumes: `NuclearFuelMath.Id / RadiationOf`。
- Produces:
  ```csharp
  internal static class NuclearFuelGate
  {
      internal static bool Prefix(GameCore.HotUpdate.Battle.Logic.Furniture f, long itemId);   // true = 跑原方法
      internal static GameCore.HotUpdate.Battle.Logic.GeneratorFuelComponent ComponentOf(GameCore.HotUpdate.Battle.Logic.Furniture f);   // 取不到返回 null
  }
  ```

- [ ] **Step 1: 写 `Prefix`**——嵌套私有补丁类 `FuelAddPatch`，`TargetMethod` = `AccessTools.Method(typeof(GameCore.HotUpdate.Battle.Logic.Furniture), "OnFuelGeneratorFuelAdd", new[] { typeof(long) })`。`Prefix` 首行：`f.AgentConfigId != Id → return true`。是核电站则按顺序：
  1. `var comp = ComponentOf(f);` 为 null → `return false`。
  2. `var im = BaseSingleton<BattleLogicWorld>.Instance?._ItemManager; var data = im?.GetItemData(itemId);` 任一为 null → `return false`。
  3. `var rad = NuclearFuelMath.RadiationOf(data.ItemConfigId);` 不大于 0 → 打 `[Nuclear] reject id=<f.InstanceId> item=<ItemConfigId> reason=not_meat`，`return false`。
  4. `comp.AddFuel(data.ItemConfigId, 1, rad, Furniture.BuildFuelItemSnapshot(data))` 返回 false → 打 `reason=full`，`return false`。
  5. `im.CostItem(data.OwnerId, itemId, 1, false);` → `f.NotifyFuelGeneratorFuelUpdated();` → 打 `[Nuclear] add id=<f.InstanceId> meat=<ItemConfigId> rad=<rad> slots=<comp.GetFuelSlots().Count>/<comp.MaxFuelSlots>` → `return false`。

  `ComponentOf` 照 `CoilLink.cs:143-150` 的写法（`agentComponentDictionary` 按 `Il2CppType` 取，再 `TryCast`）。

- [ ] **Step 2: 编译**

  Run: 同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 3: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearFuelGate.cs
  git commit -m "feat：核电站加料入口换皮（私有辐射值表）"
  ```

### Task 5: 页面放行与背包标记（P2）

**Files:**
- Create: `SurvivalLog.RedAlertTowers/NuclearPageSkin.cs`
- Modify: `SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj`（两个 `Reference`）

**Interfaces:**
- Consumes: `NuclearFuelMath.Id / IsMeat / RadiationOf / Admit`（Task 1）。
- Produces:
  ```csharp
  internal static class NuclearPageSkin
  {
      internal static bool IsReactorPage { get; private set; }   // 最近一次 RA_Open 的目标是不是核电站
      internal static long TargetId { get; private set; }
      internal static bool ComputeAdmission(long itemId, GameCore.HotUpdate.ReduxUI.State_Web_FuelGenerator state);   // 给 CheckFuelAdmission 前缀用；拒绝时自己弹提示
      internal static void MarkBag(ObservableCollections.ObservableList<GameCore.HotUpdate.ReduxUI.Data_Web_FuelGenerator_Item> bag);   // 给 RefreshBagItems 后缀用
  }
  ```
  Task 6 在同一个文件里追加文案切换，并读 `IsReactorPage`。

- [ ] **Step 1: csproj 加引用**——照 `../CabinetEverywhere/SurvivalLog.CabinetEverywhere/SurvivalLog.CabinetEverywhere.csproj` 的写法，`HintPath` 指向 `<游戏>\BepInEx\interop\R3.dll` 与 `ObservableCollections.dll`，`<Private>false</Private>`。

- [ ] **Step 2: 写三个补丁**（都在 `NuclearPageSkin` 内的嵌套私有类，`TargetMethod` 用 `AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Reducer_Web_FuelGenerator), "<方法名>")`）
  - `OpenPrefix`：前缀，`static void Prefix(GameCore.HotUpdate.ReduxUI.Ac_FuelGenerator_Open __0)` → `IsReactorPage = __0.ElectricalFurnitureId == Id; TargetId = __0.TargetId;`；是核电站时打 `[Nuclear] page skin target=<TargetId> elec=99008`。必须是前缀（spec §7.5）。
  - `AdmissionPrefix`：前缀，`static bool Prefix(long __0, GameCore.HotUpdate.ReduxUI.State_Web_FuelGenerator __1, ref bool __result)`：`__1.ElectricalFurnitureId != Id → return true`；否则 `__result = ComputeAdmission(__0, __1); return false;`。
  - `BagPostfix`：后缀，`static void Postfix(ObservableCollections.ObservableList<GameCore.HotUpdate.ReduxUI.Data_Web_FuelGenerator_Item> __1) => MarkBag(__1);`

- [ ] **Step 3: 写 `ComputeAdmission` 与 `MarkBag`**
  - `ComputeAdmission`：取物品配置 ID 走 `BaseSingleton<BattleLogicWorld>.Instance?._ItemManager?.GetItemData(itemId)?.ItemConfigId`（取不到按 `NotMeat`）；`var verdict = NuclearFuelMath.Admit(cfgId, state.FuelItems.Count, state.FuelSlotCount.Value);`（`FuelSlotCount` 是 `ReactiveProperty<int>`，含天赋扩容）；`NotMeat` → `Ac_PopText_AddPopText.SendAction("仅接受腐肉")`；`Full` → `SendAction("燃料槽已满")`；返回 `verdict == Ok`。
  - `MarkBag`：`IsReactorPage` 为 false 直接返回；否则按下标遍历 `bag`（`Count` + 索引器）：`it.Burnable.Value = IsMeat(cfg); it.BurnValue.Value = RadiationOf(cfg);`，其中 `cfg = it.ConfigId.Value`。

- [ ] **Step 4: 编译**

  Run: 同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 5: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearPageSkin.cs SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj
  git commit -m "feat：核电站页面放行与背包标记"
  ```

### Task 6: 页面文案切换（P3）

**Files:**
- Modify: `SurvivalLog.RedAlertTowers/NuclearPageSkin.cs`

**Interfaces:**
- Consumes: `NuclearPageTexts.ActionFor / Apply / PageTitle`（Task 1）；`IsReactorPage`（Task 5）。

- [ ] **Step 1: 写 `GetMsg` 前缀**——嵌套私有补丁类 `TextsPrefix`，`TargetMethod` = `AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.WebUI_FuelGenerator), "GetMsg")`；`static void Prefix(GameCore.HotUpdate.ReduxUI.WebUI_FuelGenerator __instance)`：
  1. `var msg = __instance._LocalizationMsg;` 为 null 直接返回。
  2. `ApplyNuclear` → `NuclearPageTexts.Apply((k, v) => SetText(msg, k, v))`，然后 `msg.WaitForSend = true`。
  3. `RestoreOfficial` → `__instance.InitLocalText()`（它自己会标发送）。
  4. 其余不动。

- [ ] **Step 2: 写 `SetText`**——`switch (k)` 把 10 个字段名逐个对应到 `msg` 的同名属性（`pageTitle`、`totalBurnLabel`、`heatValueLabel`、`fuelSectionTitle`、`fuelSlotEmpty`、`dragHint`、`warningFuelOnly`、`startBtnText`、`stopBtnText`、`autoStartHint`），未知名字不写。

- [ ] **Step 3: 编译**

  Run: 同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 4: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearPageSkin.cs
  git commit -m "feat：核电站页面文案切换"
  ```

### Task 7: 储电容量补丁（P4）

**Files:**
- Create: `SurvivalLog.RedAlertTowers/NuclearStorage.cs`

**Interfaces:**
- Consumes: `NuclearFuelMath.Id`；`BagTable.Cm()`（`ModShared/BagTableRw.cs`）。

- [ ] **Step 1: 写容量后缀**——`internal static class NuclearStorage`，内嵌套私有补丁类 `CapacityPostfix`：`TargetMethod` = `AccessTools.Method(typeof(GameCore.HotUpdate.Battle.Logic.PowerManager), "CalculateCapacity")`；`static void Postfix(Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.Furniture> __0, ref float __result)`：
  1. 数出 `__0` 里 `AgentConfigId == Id` 的座数 `n`；`n == 0` 直接返回。
  2. 取电气行：`BagTable.Cm()?._Config_FurnitureElectrical_Dict.TryGetValue(Id, out var row)`；`row == null` 直接返回。
  3. `__result += n * row.Capacity;`
  4. `n` 与上次不同时打 `[Nuclear] capacity +<n × row.Capacity> x<n> (total=<__result>)`。

- [ ] **Step 2: 编译**

  Run: 同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 3: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearStorage.cs
  git commit -m "feat：核电站储电容量补丁"
  ```

### Task 8: 根契约默认版与官方家电组件树取证

模型根契约的最终形态要等作者实机回传 trace 才能定（见下面的「Task 8b」）。本任务先把默认版定稿，并把取证探针做成常驻的一次性 trace，这样作者的第一次实机就能把数据带回来，不用多跑一轮。

**Files:**
- Modify: `SurvivalLog.RedAlertTowers/NuclearReactorModel.cs`（`EnsureCollider` 改名并定稿；加一次性取证）
- Modify: `SurvivalLog.RedAlertTowers/TowerModelSupply.cs`（`SupplyCore` 调一次取证）

**Interfaces:**
- Consumes: `NuclearReactorModel.EnsureCollider`（Task 2）。
- Produces:
  ```csharp
  internal static void NuclearReactorModel.FinalizeRoot(GameObject inst, Bounds? box);        // 取代 EnsureCollider；box 是旋转缩放之前算好的根局部包围盒，Supply 里改调它
  internal static void NuclearReactorModel.TraceApplianceOnce(string path, GameObject obj);   // 只读；每个路径每会话只打一条
  ```

- [ ] **Step 1: `EnsureCollider` 改名 `FinalizeRoot`**——逻辑不变（根下没有任何 `Collider` 时加 `BoxCollider`，中心与尺寸取 `RootBounds` 在旋转缩放之前算好的根局部包围盒），`Supply` 改调它。第一次加（或确认已有）碰撞盒时打一条一次性的 `[Nuclear] collider center=… size=…`，之后不再打。

- [ ] **Step 2: 写 `TraceApplianceOnce`**——`path` 含 `P_FuelPowered` 或 `P_ElectricalTransformer` 且 `obj` 非空时打一条 `[Nuclear] appliance <path>: root=<根上全部组件类型名>; layer=<根 layer>; scale=<根 localScale>; bounds=<Renderer 合包围盒 center/size>; children=<子节点名:组件类型名;…>`；同一路径第二次起不再打。任何异常只落 trace，不外抛。

- [ ] **Step 3: `SupplyCore` 接上取证**——在「原结果非空即原样返回」那一处，返回前调 `NuclearReactorModel.TraceApplianceOnce(path, fallback)`。

- [ ] **Step 4: 编译**

  Run: 同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 5: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/NuclearReactorModel.cs SurvivalLog.RedAlertTowers/TowerModelSupply.cs
  git commit -m "feat：核电站模型根契约默认版与官方家电组件树取证"
  ```

### Task 8b（交接后进行）: 根契约实测校正

本任务不在这轮执行里做，等作者实机回传 `BepInEx\RedAlertTowers_trace.txt` 中的 `[Nuclear] appliance` 行之后单独进行：

- 作者操作：把 `SurvivalLog.RedAlertTowers\bin\Release\SurvivalLog.RedAlertTowers.dll` 复制到 `<游戏>\BepInEx\plugins\` 覆盖，开游戏读一个摆了超大型燃油发电机或超大型储电装置的存档（没有就买一个摆上）。
- 按回传结果改 `FinalizeRoot`，结论写进类头注释（带 gamekb 版本）：
  - 官方家电根上有 `Collider`：照它的类型做（`BoxCollider` 取包围盒；`MeshCollider` 取合并网格）。
  - 官方根上还有别的交互组件（高亮 / 选择 / 状态脚本）：逐个照抄补上。
  - 官方根上只有 `Transform` 与 `Renderer`：维持默认的 `BoxCollider`。
- 一条 `[Nuclear] appliance` 都没有：说明官方家电不走这三个重载，另找挂点再取一次。
- 顺带看模型：朝向应看到右前 30° 的面，露洞只调 `YawOffset`（试 `-30`）；大小不合适只调 `InstallScale`（候选 `0.25` / `0.40`）。

### Task 9（可选）: 堆芯辉光待机特效

作者不要这个特效就整项跳过，其余任务不受影响。

**Files:**
- Modify: `_tools/EGAssets/Assets/Editor/EGNuclearReactorVoxel.cs`（打包时多带一个材质）
- Create: `SurvivalLog.RedAlertTowers/NuclearReactorFx.cs`
- Modify: `SurvivalLog.RedAlertTowers/NuclearReactorModel.cs`（挂特效）

**Interfaces:**
- Produces: `internal sealed class NuclearReactorFx : MonoBehaviour`，`public void Init(AssetBundle bundle, GameObject model)`（同 `PrismTowerFx.Init` 的调用方式）。

- [ ] **Step 1: 打包脚本加材质并重打 bundle**——`NuclearReactorVoxelBundle.Build` 里新建材质 `Fx_NuclearGlow`（`Shader.Find("EG/GlowQuad")`，`_Color` = `(0.49, 1.0, 0.37, 0.35)`，`_Power` = `2.4`），`MarkBundle` 它。跑 `powershell -NoProfile -ExecutionPolicy Bypass -File _tools\EGAssets\build.ps1 -Method EGAssets.EGNuclearReactorVoxel.BuildBundle`
  Expected: `build.log` 有 `[EGAssets] bundle=` 行，bundle 仍在 1.4 MB 以内。

- [ ] **Step 2: 写 `NuclearReactorFx`**——双构造器、`Update` public。`Init` 在 `model` 下建子节点 `CoreGlow`：一张 XZ 平面上的正方形面片（半边长 1.35、局部 y = 1.70，都是包内单位，随根缩放），材质取 `Assets/NuclearReactorBundle/Fx_NuclearGlow.mat` 并 `new Material` 一份供改色。每 0.25 秒读一次状态：开机且 `HasFuel()` 为真 → α 在 0.25～0.5 之间按 2 秒周期呼吸；否则 α = 0.06。模型与逻辑家具的对应、燃料组件的取法照 `PrismTowerFx` 与 `NuclearFuelGate.ComponentOf`。异常只落 trace，不关组件。

- [ ] **Step 3: `NuclearReactorModel.Supply` 末尾挂特效**——照 `PrismTowerModel.AttachFx`。

- [ ] **Step 4: 编译**——同 Task 2 Step 6。Expected: `0 个错误`。

- [ ] **Step 5: Commit**

  ```bash
  git add _tools/EGAssets/Assets/Editor/EGNuclearReactorVoxel.cs _tools/EGAssets/Assets/NuclearReactorBundle/ _tools/EGAssets/BundleOutput/redalert_nuclear_reactor SurvivalLog.RedAlertTowers/NuclearReactorFx.cs SurvivalLog.RedAlertTowers/NuclearReactorModel.cs
  git commit -m "feat：核电站堆芯辉光待机特效"
  ```

### Task 10: 文档、挂点登记与最终验证

**Files:**
- Modify: `SurvivalLog.RedAlertTowers/DESIGN.md`
- Modify: `README.md`、`ReleaseREADME.md`、`SurvivalLog.RedAlertTowers/CHANGELOG.md`、`SurvivalLog.RedAlertTowers/modcenter.json`
- Modify: `../suite/tools/gamekb/moddeps.json`（另一个 git 仓）

- [ ] **Step 1: `DESIGN.md`**——§1 功能定位加第 3 件；§2 新增 2.4「核电站」（spec §3 的官方供电机制证据、§7 的实现与挂点）；§3 代码表加六个新文件与两处改动；§4 例外清单补核电站的加料 / 页面 / 储电补丁不读总开关（读档竞态前缀读，写进 §2.4）；§6 挂点与直调清单照 spec §7.10；头部实证基线改为 gamekb `2026-12-05_27111138`；§7 验证状态等实机结果回填。

- [ ] **Step 2: 玩家文档**——`README.md` / `ReleaseREADME.md` 功能清单加「核电站」一段（发电 +1600/10min、储电 20000、烧腐肉条 / 块 / 排、防线 Lv4、发电机天赋对它同样生效），中英文两节都加；卸载提示与总开关说明里点名「已摆放的线圈和光棱塔」的地方都补上「核电站」（关总开关同样会让已有的核电站失去配置行）；`CHANGELOG.md` 加一节（版本号与日期留空给作者填）；`modcenter.json` 的 `summary` 与 `usage` 从「现有两件」改为三件并补一段「核电站：家里的电源」。

- [ ] **Step 3: `moddeps.json`**——`RedAlertTowers.harmony` 追加 7 条（`params` = 参数个数）：`Furniture.OnFuelGeneratorFuelAdd`(1)、`Furniture.Initialize`(6)、`Reducer_Web_FuelGenerator.CheckFuelAdmission`(3)、`Reducer_Web_FuelGenerator.RefreshBagItems`(2)、`Reducer_Web_FuelGenerator.RA_Open`(2)、`WebUI_FuelGenerator.GetMsg`(2)、`PowerManager.CalculateCapacity`(1)；`configFields` 追加 `_Config_FurnitureElectrical_Dict`（行类型 `Config_FurnitureElectrical`，字段 ID / ElectricalType / BasePower / FuelSlotCount / FuelRate / Capacity）与 `_Config_DefenseLv_Dict` 的 `unlock_recipes`、`Info_Local`。类型的 `namespace` 前缀照该文件既有条目的写法。

- [ ] **Step 4: 全量单测与编译**

  Run: `E:\Game\Mod\survivallog-mods\sdk\dotnet\dotnet.exe test SurvivalLog.RedAlertTowers.Tests/SurvivalLog.RedAlertTowers.Tests.csproj --nologo`
  Expected: `失败: 0，通过: 116`（95 + 21）。

- [ ] **Step 5: 作者按 spec §11 的 19 条实机清单验证**，另加 spec §12 留给实测的两条：腐肉进槽后放几个游戏日会不会变成基础肥料；拆除核电站后槽里剩余的腐肉是否退回背包。实现方交付构建、单测结果与 trace 自证行清单（spec §11 末尾）。

- [ ] **Step 6: Commit**

  ```bash
  git add SurvivalLog.RedAlertTowers/DESIGN.md README.md ReleaseREADME.md SurvivalLog.RedAlertTowers/CHANGELOG.md SurvivalLog.RedAlertTowers/modcenter.json
  git commit -m "docs：核电站设计文档、玩家说明与 ModCenter 说明"
  ```
  `../suite/tools/gamekb/moddeps.json` 在套件仓单独提交。
