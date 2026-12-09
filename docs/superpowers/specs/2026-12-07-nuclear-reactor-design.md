# 核电站（Nuclear Reactor）设计方案

日期：2026-12-07 · 状态：**待作者审批**（设计文档，未动工；批准后另出实施计划） · 目标 mod：SurvivalLog.RedAlertTowers

> 标【作者决议】的是作者已拍板的内容；标【实现裁定】的是写方案的人替作者做的选择，可随时推翻。
> 实证基线：gamekb `2026-12-05_27111138`（buildid 27111138 / RuntimeAssets 1.1.22650）。文中 RVA 均为该版；官方数值取自该版 `tables/`（2026-12-07 用 ConfigDumpProbe 采集，125 表 / 50296 行）。
> 配套决策记录：`docs/adr/0003-nuclear-reactor-rides-on-official-generator.md`（怎么接入游戏）、`docs/adr/0004-zombie-meat-as-private-fuel.md`（燃料怎么做）。

## 0. 一眼看懂

| | 核电站 |
|---|---|
| 是什么 | 摆在家里「大」型地面位的发电 + 储电设施，红警 2 苏联核子反应炉的复刻 |
| 燃料 | 腐肉条 / 腐肉块 / 腐肉排（只收这三种），各自带不同的**辐射值** |
| 发电 | +1600 / 10 游戏分钟（= 10 台超大型燃油发电机） |
| 储电 | 20000（= 2.5 台超大型储电装置） |
| 耗料 | 160 辐射值 / 10 游戏分钟；满仓 8 格腐肉排可连续烧 25 个游戏日 |
| 效率 | 每 1 点辐射值发 10 电，是官方最省的燃油发电机的 69 倍 |
| 怎么用 | 点家具 →「发电机面板」→ 把腐肉拖进燃料槽 → 开机；可设「储电低于 N% 自动开机」 |
| 获得 | 防线 Lv4 解锁，工作台制作「核电站包裹」 |
| 开关 | 无，装上即生效（同两座塔） |

**和两座塔的关系**：磁暴线圈、光棱塔是吃电大户（单发 20～200 电），核电站是它们的电源。

## 1. 背景与目标

磁暴线圈与光棱塔已经上线，耗电很重；家里的电靠燃油发电机（烧柴油）、太阳能、老鼠笼和蓄电池。红警系列下一件设施做核子反应炉，玩法侧是零代码；模型当时是体素复刻，后来换成作者生成的 3D 模型（§5）。

**作者决议（2026-12-07）**

1. 核电站承担**发电与储电**。
2. 界面仿官方燃油发电机；官方没有「核能」这种发电类型，由本 mod 新增。
3. 燃料暂用丧尸肉；不同丧尸肉给不同的燃值（本文叫**辐射值**），按核电站的消耗算每块肉的可用时间。
4. 不强改丧尸肉的类型、不给它加燃值属性；只在核电站的入口做限制（只放丧尸肉），辐射值表放在核电站内部。
5. 腐肉来源有限、核能效率远高于燃油：单位时间发电效率 ≥ 燃油的 10 倍（用可用时间 ≥ 10 倍来实现也可以）。
6. 数值由实现方基于燃油发电机自行定义。

**目标**

1. 一件能做、能装、能用的核电站：制作 → 拆封 → 装到「大」位 → 加腐肉 → 开关机 → 存档读档，全链路可用。
2. 发电、储电、耗料、可用时长、自动开启、缺料提醒全部走官方供电系统，面板与统计里看得见。
3. 玩家看到的界面与官方燃油发电机一致，只是文案是核电站的。
4. 数值达到「燃油 10 倍以上」。
5. 零存档写入自定义格式：删 dll 读档即还原官方原样（同两座塔的约定）。

**非目标**

- 不让腐肉进官方燃油发电机、暖炉、灶台；不改腐肉的诱饵用途与任何官方属性。
- 不新增电气类型枚举值，不另写一套供电系统。
- 不做核爆、熔毁、堆芯损毁等风险机制（见 §4.9）。
- 不给核电站单独写 Web 页面，不改任何官方 HTML / JS。
- 电力面板「储电」区首版不为核电站单列一行（见 §4.5.3）。
- 不做机器人自动加料（官方也没有这个职能）。

**反目标（做成了也算失败）**

- 任何非腐肉进了核电站，或腐肉进了官方发电机 / 暖炉 / 灶台。
- 官方家具的行为有任何变化：燃油发电机的加料、界面、结算必须逐项与装 mod 前一致。
- 界面显示的辐射值、可用时长与实际扣料对不上。
- 未安装、已拆除或不在家的核电站被算进储电容量。
- 核电站页面上的文字有一处还是「燃油 / 热值」。
- 存档里出现自定义字段。

## 2. 红警 2 原版机制核实

来源：Command & Conquer Wiki「Nuclear reactor (Red Alert 2)」（cnc.fandom.com，2026-12-07 查阅；ModEnc 同页当日未能取到，未引用）。

- 苏联的高级发电建筑，造价 $1000；发电量约为磁能反应堆（Tesla Reactor）的 13 倍，是全系列性价比最高的电厂。
- 被摧毁时发生大范围爆炸，并留下能杀伤步兵与轻装甲车辆的辐射落尘。

**本作的取舍**【实现裁定】

| 原版 | 本作 | 理由 |
|---|---|---|
| 只发电，不耗料 | 烧腐肉 | 作者要求燃料机制；腐肉原本只有诱饵一种用途 |
| 不储电 | 发电 + 储电 | 作者决议 |
| 被摧毁核爆 | 不做 | 核电站是家里的电器，官方家电不显示耐久、不被丧尸攻击，没有「被摧毁」这条路 |

## 3. 官方供电机制核实（反汇编 + 配置表）

本节全部来自 gamekb `2026-12-05_27111138` 的 `GameAssembly.dll` 反汇编与 `tables/`，是实现的事实依据。

### 3.1 电气类型与配置

`Config_Furniture` 用三个字段把一件家具接进供电系统：`IsElectrical`、`ElectricalType`、`ElectricalFurnitureID`（指向 `Config_FurnitureElectrical` 的一行）。

`ElectricalType` 枚举：Default 0 / Consumer 1 / Solar 2 / **Generator 3** / ManualPower 4 / Battery 5 / BioGenerator 6（实为老鼠笼）/ FuelHeater 7。

`Config_FurnitureElectrical` 行字段（偏移）：ID 0x10、ElectricalType 0x14、BasePower 0x18、FuelCost 0x1C、FuelSlotCount 0x20、FuelRate 0x24、InjectPower 0x28、Capacity 0x2C、AllowedRooms 0x30。`FuelCost` 在该版没有任何读取点（反汇编无调用），是摆设字段。

### 3.2 燃料组件的一生

**创建**（`Furniture.Initialize` 0x3167AA0，片段 0x3168116～0x31681B4）：家具的 `ElectricalFurnitureID > 0` 且电气行存在时——类型为 3（Generator）或 7（FuelHeater）→ 给家具加 `GeneratorFuelComponent` 并调 `OnInit(electricalFurnitureId)`；类型 6 → 加老鼠笼组件。**不需要 mod 做任何事。**

**初始化**（`GeneratorFuelComponent.OnInit` 0x30EE1F0）：从电气行读 `FuelSlotCount → BaseFuelSlots`、`FuelRate → FuelRate`，`IsFuelHeater = (行类型 == 7)`；自动开启默认关、阈值 0.3。

**槽数**（`get_MaxFuelSlots` 0x30EE6A0）= `BaseFuelSlots + 天赋加成`（`GetFuelSlotBonus` 0x30EDBF0，读主角天赋比例，即「扩容改装」）。

**燃料槽**（`GeneratorFuelSlot`）：ConfigId 0x10、Count 0x14、**BurnValue 0x18（每件的燃值）**、BurnProgress 0x1C（0～1 的消耗比例）、Item 0x20（放进时的物品快照）。

**加料**（`AddFuel(configId, count, burnValue, snapshot)` 0x30ED940）：槽满返回 false；否则新建一槽并原样存下传入的燃值。**方法内没有任何校验**——校验在调用方（§3.3）。全游戏只有两个调用方：`Furniture.OnFuelGeneratorFuelAdd` 与 `Furniture.OnHeaterFuelAdd`。

**扣料**（`ConsumeFuel(burnValueToConsume)` 0x30EDA40）：从第一槽起逐槽扣。某槽剩余 = `(1 − BurnProgress) × Count × BurnValue`；不够扣就整槽耗尽并移出，继续扣下一槽；够扣则 `BurnProgress += 本次 / (Count × BurnValue)`。

**可用时长**（`GetRemainingGameSeconds` 0x30EDC90）= `各槽剩余燃值之和 ÷ FuelRate × 600`。600 = `GAME_SECONDS_PER_TICK`，即 **1 tick = 10 游戏分钟**。

**存档**：组件实现 `IComponentSave`（`SaveGame` 0x30EE340 / `LoadGame` 0x30EDE90），槽里的燃值随存档走。

**结论**：槽内存的就是「放进那一刻给的每件燃值」。核电站只要在加料那一刻把内部辐射值递给 `AddFuel`，之后的扣料、进度条、可用时长、存档读档全是官方原生逻辑。

### 3.3 加料的三个关口

| 关口 | 位置 | 管什么 | 判定依据 |
|---|---|---|---|
| 界面·拖放 | `FuelGenerator.html` 的拖放拦截器（JS） | 背包物品能不能拖进料槽 | 页面收到的 `burnable` 标记 |
| 界面·点击 | `Reducer_Web_FuelGenerator.CheckFuelAdmission` 0x2C32350 | 拖放、右键、快速转移前的提示（「仅接受可燃物品」「燃料槽已满」） | `Config_Item.Burnable`（偏移 0xC8） |
| 逻辑·入口 | `Furniture.OnFuelGeneratorFuelAdd(long itemId)` 0x3170830 | **真正把物品放进槽里** | `Config_Item.Burnable` |

`burnable` 标记的来源：`Reducer_Web_FuelGenerator.RefreshBagItems` 0x2C339F0 给每件背包物品建一条 `Data_Web_FuelGenerator_Item`，其中 `Burnable`（0x70）= `Config_Item.Burnable`，`BurnValue`（0x78）= `CalcEffectiveBurnValue`（0x2C322F0：物品实例燃值或配置燃值 × 剩余使用次数比例）。

`OnFuelGeneratorFuelAdd` 的七步：① 取燃料组件，没有即返回；② 取物品数据与配置行，没有即返回；③ `Burnable` 为假即返回；④ 任务道具即返回；⑤ 燃值 = `ItemValueDisplayHelper.GetEffectiveBurnValue`（0x27E99A0）；⑥ `AddFuel(配置 ID, 1, 燃值, BuildFuelItemSnapshot())`（快照 0x31599C0）；⑦ 成功则 `ItemManager.CostItem(ownerId, itemId, 1, false)` 扣物品，再 `NotifyFuelGeneratorFuelUpdated()`（0x316B5F0）。每次加 **1 件**。

**结论**：逻辑层只有一个入口。页面动作 `RA_FuelAdd` 先过 `CheckFuelAdmission`，通过后向家具实例发通知 5001（`EventDispatcherTools.NotifyInstance`），家具收到后调用 `OnFuelGeneratorFuelAdd`。核电站的入口限制与辐射值表都落在 `OnFuelGeneratorFuelAdd` 这一个方法上；界面两处只影响「看起来能不能放」和提示文字。

### 3.4 结算

每 10 游戏分钟一次（`OnTenMinuteUpdate` 0x2844890 → `SettlePower` 0x2846120）：

1. **储电容量**（`CalculateCapacity` 0x283E590）：遍历在家且通电的电气家具，**只有类型 5（蓄电池）的行把 `Capacity` 累加进去**。发电机的 `Capacity` 被无视。
2. **自动开启**（`TryAutoStartGenerators` 0x28472E0）：开了自动开启且储电低于阈值的发电机被打开。
3. **发电量**（`CalculateGeneration` 0x283E9A0）：类型 3 且 `GeneratorStates[实例] == true` → 累加 `BasePower × 发电机效率天赋`；太阳能、老鼠笼各走各的分支。
4. **用电量**（`CalculateConsumption` 0x283E750）。
5. 储电 = 上一轮储电 + 发电 − 用电，上限为容量。
6. **扣料**（`ConsumeGeneratorFuel` 0x2840880）：类型 3 / 7 且开着的发电机——有料：`ConsumeFuel((1 − 省料天赋) × FuelRate)`，然后结算烧尽的槽、刷新界面、缺料预警；没料：发「燃料耗尽」通知并把它关掉。储电已满时另有一条「蓄电池已满」的通知与关机分支（页面提示语「蓄电池充满后自动关机，省油」对应的行为）。
7. 同步全屋用电设备的通电状态，必要时上「停电」标记。

面板页面上的两个数（`Furniture.BuildFuelGeneratorPanelData` 0x3159440）：发电量 = `BasePower × (1 + 发电机效率天赋)`，耗料 = `FuelRate`。

**停电恢复门槛**（`GetRecoverThreshold` 0x2841DF0、`CanRecoverPower` 0x283ECA0）：门槛 = 用电量 × 固定倍率，与储电容量无关。核电站容量再大也不会抬高恢复门槛。

### 3.5 界面

**页面**：`UI/FuelGenerator/FuelGenerator.html`，WebView 页，UIKey `FuelGenerator`。数据驱动，页面本身没有任何家具专属内容：

- 消息：`WebUI_FuelGenerator_BagMsg`（背包物品含 `burnable / burnValue`、燃料槽、槽数、耗料速率、家具名）、`_StateMsg`（运行状态、发电量 / 耗料、总燃值、可用分钟、自动开启、是否有蓄电池）、`_LocalizationMsg`（27 个文案字段）。
- 事件：`FUEL_ADD`、`FUEL_RETURN`、`TOGGLE_POWER`、`SET_AUTO_START`、`ITEM_CLICK`。
- 文案全部由 C# 下发：`WebUI_FuelGenerator.InitLocalText`（0x2EE46E0）从本地化键取值填进 `_LocalizationMsg`（VM 字段 0x70），键名如 `SR_Web_FuelGenerator_PageTitle`、`SR_Web_FuelGenerator_TotalBurn`。

**打开路径**：家具按钮 `FurnitureFunc` 1755「发电机面板」→ 动作 1935（效果 8019 `Action/Open_FuelGeneratorPanel`）→ `LogicAdapter.OnBtOpenFuelGenerator(FuelGeneratorPanelData)` → `Ac_Item_GetFuelGeneratorBagList` → `Ac_FuelGenerator_Open`（带 `TargetId / ElectricalFurnitureId / FurnitureName / MaxFuelSlots`）→ `Reducer_Web_FuelGenerator.RA_Open`（0x2C33050）。页面状态 `State_Web_FuelGenerator` 里记着 `CurrentFurnitureId`（0x20）与 `ElectricalFurnitureId`（0x28）。

**电力面板**（`CoreUI1.html`）：`PowerManager.CollectFacilitiesJson`（0x283EEF0）拼一段 JSON——`{"gen":[{"id","name","status","power"}],"bat":[{"id","name","status","val","max"}],"use":[…]}`。发电区一行 = 名字 + 状态（运行 / 待机 / 关闭…）+ `+X /10min`。**面板没有「发电类型」一栏**，设施靠名字区分。

### 3.6 官方数值（tables/，本版）

**发电机**（燃料 = 柴油，热值 48000）：

| 设备 | 电气行 | 发电 / 10min | 耗料 / 10min | 槽 | 一桶柴油可烧 | 一桶柴油总发电 | 每 1 热值发电 |
|---|---|---|---|---|---|---|---|
| 小型燃油发电机 | 2 | 40 | 336 | 3 | 142.9 tick ≈ 23.8 游戏小时 | 5714 | 0.119 |
| 中型燃油发电机 | 7 | 80 | 600 | 5 | 80.0 tick ≈ 13.3 游戏小时 | 6400 | 0.133 |
| 超大型燃油发电机 | 16 | 160 | 1100 | 8 | 43.6 tick ≈ 7.3 游戏小时 | 6982 | 0.145 |

**储电**：铅酸蓄电池 1000、家用 UPS 2000、家用储电站 4000、超大型储电装置 8000。

**燃料热值阶梯**：纸片 / 木片 1500，木板 3000，劣质酒精 4000，普通酒精 / 木条 6000，烈性酒精 / 胶合板 9000，卡式气瓶 12000，柴油 48000。

**腐肉**（物品表）：

| ID | 名称 | 占格 | 重量 | 类别 | 官方用途 | 可燃 |
|---|---|---|---|---|---|---|
| 26008 | 腐肉条 | 2×1 | 1000 | 16 | 从门窗扔出，引来一小群丧尸 | 否 |
| 26009 | 腐肉块 | 2×2 | 2000 | 16 | 分量数倍于腐肉条，引来的丧尸成群 | 否 |
| 26010 | 腐肉排 | 3×2 | 1000 | 16 | 带骨的整扇腐肉，引来的规模最大 | 否 |

三者都不堆叠（`StackLimit = 1`），出现在医院 / 超市 / 学校的拾取池里，不能购买（`price = 0`、`TradeValue = 0`）。

**两座塔的耗电**（本 mod 注入行）：待机各 5；磁暴线圈每发 20；光棱塔每发 40，每座支援塔另扣 20。官方塔每发只有 0.6～3。

### 3.7 会作用到核电站的官方天赋

核电站登记为「发电机」类型，下面这些官方天赋会自动对它生效（天赋表原文）：

| 天赋 | 效果 | 对核电站 |
|---|---|---|
| 柴油匠人 Lv1～3 | 柴油发电机产电效率 +15% / 级 | 发电量 1600 → 1840 / 2080 / 2320 |
| 省油心得 | 发电机燃料消耗 −15% | 耗料 160 → 136 |
| 扩容改装 Lv1～3 | 柴油发电机的燃料槽 +1 / 级 | 槽数 8 → 9 / 10 / 11 |
| 储能大师 | 储电量上限 +50% | 对总容量生效，含核电站的 20000 |

天赋说明里写的是「柴油发电机」，对核电站也生效属于搭便车。接受【实现裁定】：不额外处理，写进玩家说明。

## 4. 规则

### 4.1 身份

| 项 | 值 | 依据 |
|---|---|---|
| 家具 / 包裹 / 配方 ID | **99008** | 99006 起顺延（ADR-0002 的 ID 段约定） |
| 电气行 ID | 99008 | `Config_FurnitureElectrical` 是独立字典，同号不冲突 |
| 名称 | 核电站 / 核电站包裹 | |
| 资源名 `ResName` | `P_NuclearReactor` | 模型供货按它分流 |
| 位置 | 家里「大」型地面位（`SlotType = 3`） | 同超大型燃油发电机、超大型储电装置 |
| 耐久 | 1000 / 1000，不显示耐久 | 同所有官方家电 |
| 安装时间 | 400 | 同超大型燃油发电机 |
| 解锁 | 防线 Lv4「工事技师」 | 同两座塔。Lv5「筑垒大师」的经验字段是 0，到没到 Lv5 不由经验决定，不拿它当门槛 |

### 4.2 发电与储电【实现裁定，首版数值】

| 项 | 值 | 对比官方 |
|---|---|---|
| 发电量 | **1600** / 10 游戏分钟 | = 10 × 超大型燃油发电机（160） |
| 储电量 | **20000** | = 2.5 × 超大型储电装置（8000） |
| 耗料 | **160 辐射值** / 10 游戏分钟 | 超大型耗 1100 热值 |
| 燃料槽 | 8 | 同超大型 |
| 每 1 辐射值发电 | **10** | 官方最好 0.145，**69 倍** |

从空充满 20000 需 12.5 tick（约 2 游戏小时，不计用电）。

### 4.3 燃料：腐肉与辐射值【作者决议 + 实现裁定数值】

腐肉的燃料值叫**辐射值**【实现裁定；作者给了「燃值 / 核值 / 更专业的称呼」三个方向】。真实核电站烧铀燃料棒，衡量它的专业词是「燃耗」，游戏里用不上；「辐射值」与官方的「热值」对得上，玩家一看就懂。

| 腐肉 | 辐射值 | 满功率可烧 | 总发电 | 一桶柴油在超大型里的 |
|---|---|---|---|---|
| 腐肉条 26008 | **8000** | 50 tick ≈ 8.3 游戏小时 | 80000 | 11.5 倍 |
| 腐肉块 26009 | **24000** | 150 tick ≈ 25 游戏小时 | 240000 | 34 倍 |
| 腐肉排 26010 | **72000** | 450 tick ≈ 75 游戏小时（3 天） | 720000 | 103 倍 |

满仓 8 块腐肉排 = 576000 辐射值，可连续烧 3600 tick = 25 个游戏日。

**对「10 倍」的核对**：

- 单位时间发电量：1600 对 160，**10 倍**。
- 每单位燃料的总发电：最小的一块腐肉条也有 **11.5 倍**（对官方最省的超大型），腐肉排 103 倍。
- 可用时间：一块腐肉排顶一桶柴油在超大型里的 10.3 倍；腐肉条只顶 1.1 倍——它胜在发电总量而不是时长。

实际游戏里储电充满后发电机会自动关机，腐肉按需消耗，以上都是「一直开机」的上限。

**调参入口**（改这三样即可，互相独立）：发电量 `BasePower`、耗料 `FuelRate`、三种腐肉的辐射值。

### 4.4 入口限制

- 核电站的燃料槽**只收 26008 / 26009 / 26010**，按配置 ID 判定，不看类别、不看可燃标记。
- 其余物品一律拒收：拖放时回弹并提示「仅接受腐肉」；右键快速转移同样被拒。
- 腐肉在别处的行为不变：仍是诱饵，仍不能进官方燃油发电机、暖炉、灶台。
- 槽满提示「燃料槽已满」。
- 点击已放入的腐肉退回背包（官方行为，退回的是放进时的物品快照）。

### 4.5 界面

#### 4.5.1 核电站页面

复用官方燃油发电机页，只换下发的数据与文案。玩家看到的是：

```
反应堆控制台 · 核电站
● 运行中
发电量 +1600/10min   耗料 -160/10min   总辐射值 101040
可用 约 6315 分钟
燃料槽（拖入腐肉 / 点击退回）
[腐肉条 ▓▓░ 63%] [腐肉块] [腐肉排] [空] [空] [空] [空] [空]
从背包拖腐肉到料槽 · 消耗进度随核电站耗料更新
自动开启：储电低于 30% 时自动开机        ◉
储电充满后自动关机，省料
[ 关闭核电站 ]
```

背包里悬停腐肉显示「辐射值 24000」，悬停非腐肉不显示燃料提示。

文案替换表【实现裁定】（字段名 = `WebUI_FuelGenerator_LocalizationMsg` 的属性）：

| 字段 | 官方（燃油发电机） | 核电站 |
|---|---|---|
| `pageTitle` | 燃油发电机 | 反应堆控制台（标题后官方会自动接家具名，成「反应堆控制台 · 核电站」；填「核电站」会变成「核电站 · 核电站」） |
| `totalBurnLabel` | 总热值 | 总辐射值 |
| `heatValueLabel` | 热值 | 辐射值 |
| `fuelSectionTitle` | 燃料槽（拖入可燃物 / 点击退回） | 燃料槽（拖入腐肉 / 点击退回） |
| `fuelSlotEmpty` | 燃烧槽 (空) | 反应堆 (空) |
| `dragHint` | 从背包拖可燃物到料槽加燃料 · 燃烧进度随发电机消耗更新 | 从背包拖腐肉到料槽 · 消耗进度随核电站耗料更新 |
| `warningFuelOnly` | 仅接受可燃物品 | 仅接受腐肉 |
| `startBtnText` / `stopBtnText` | 开启发电机 / 关闭发电机 | 开启核电站 / 关闭核电站 |
| `autoStartHint` | 蓄电池充满后自动关机，省油 | 储电充满后自动关机，省料 |

共覆盖 10 个字段，其余 17 个（发电量、耗料、可用、约 N 分钟、燃料槽已满、自动开启等）不改。家具按钮沿用官方 1755「发电机面板」。

#### 4.5.2 电力面板

发电区出现一行「核电站 · 运行 / 待机 / 关闭 · +1600 /10min」，由官方代码自动生成。面板顶部的储电总数自动包含核电站的 20000。

#### 4.5.3 储电区单列【实现裁定：首版不做】

官方面板的「储电」区只列蓄电池类型。要让核电站在那里也出现一行，只能在 `CollectFacilitiesJson` 之后拼接它输出的 JSON 字符串，还要自己编一行「充 / 放 / 满」状态——脆弱且只为了显示。首版不做；作者若坚持，列为后续独立小任务。

> 注意：对话里曾向作者说过「核电站会同时出现在发电和储电两区」，以本节为准，储电功能不受影响。

#### 4.5.4 悬停浮窗、缺料提醒

官方发电机悬停浮窗（`FuelGenFloatData`）、缺料预警、燃料耗尽通知都是按「发电机」统一处理的，核电站自动获得，文案是通用的（「可用约 N 分钟」「燃料耗尽」），不改。

### 4.6 开关机与自动开启

全部官方行为：手动开关；自动开启（储电低于 N% 自动开机，手动关机会取消自动开启）；储电充满自动关机。核电站自带容量，页面上「需要蓄电池」的灰置条件天然满足。

### 4.7 配方与解锁【实现裁定】

- 解锁：防线 Lv4「工事技师」，等级说明追加「新增：解锁 核电站」。
- 配方「核电站包裹」：核心芯片 ×2 + 集成电路 ×10 + 电线 ×12 + 钢化玻璃 ×8 + 碳纤维板 ×4（比光棱塔高一个档次：核心芯片 1 → 2，其余翻倍左右）。
- 制作时间 `LifeMin = 150`（两座塔是 90 / 120）；发现经验 150；防御经验 40；工作台分类「电力能源」（`NoteCategory = 5`；首版照两座塔填了 6「防御设施」，2026-12-08 实机订正）。
- 包裹占格 3×3、重量 30000（两座塔是 20000）；拆封动作沿用两座塔的 `UseAction = 100026004`（效果行 `Action/Item_Generate_BagFurniture` 是通用的，按物品的 `TargetFurnitureID` 生成家具）。
- 拆除返还：集成电路 ×4、电线 ×4、钢化玻璃 ×2。

### 4.8 多座核电站

允许。每座有自己的燃料、开关、自动开启；容量累加。

### 4.9 被摧毁

不做。核电站与官方家电一样不显示耐久、不在丧尸的攻击名单里，不存在被摧毁的路径；红警原版的核爆不在本作范围。

## 5. 模型

模型已定稿（2026-12-09）：**作者生成的 RA2 核电站 3D 模型（GLB）**。

**为什么不是复刻原版资产**：红警本体没有核电站的 3D 模型——RA2 的建筑是 2D SHP 帧，只有单位有 VXL（`ra2.mix` 解包核实）；网上也没有可用的免费模型。2026-12-01～12-09 试过三条自己做的路，作者实机看过都否了，管线已删：① 体素复刻（按原版 SHP 逐像素取色，只留游戏相机看得到的面，视角偏一点就露洞）；② 帧图集贴片（立牌，换个角度就不像）；③ 程序化建模（几何体拼的，颜色和形状都对不上）。

**管线**（原始 GLB 约 200 万面、77 MB）：

| 步骤 | 做法 | 产物 |
|---|---|---|
| 减面 | `npx --yes @gltf-transform/cli@4 simplify <原始.glb> s.glb --ratio 0.05 --error 0.01`；贴图不缩，保持 4096 | 120,350 顶点 / 99,588 面的 GLB |
| 转换 | `python -I _tools/nuclear_glb.py s.glb`：右手系 → 左手系（x, y, −z，翻转绕序、UV 的 v 取反）、绕竖轴转 −45°、平移到占地中心落在原点且地面 y = 0、等比缩放到占地 3.0 m | `_tools/EGAssets/Assets/NuclearReactorExternal/glb/`：`reactor.mesh`（位置 + 法线 + UV + 索引）、`basecolor.jpg`、`normal.jpg`、`mask.jpg`（R = 金属度、G = 粗糙度） |
| 打包 | `_tools\EGAssets\build.ps1 -Method EGAssets.EGNuclearReactorGlb.BuildBundle` | bundle `redalert_nuclear_reactor`（16.7 MB）；prefab `NuclearReactorGlb`：根 → `Model` |
| 预览 | 同上，`-Method EGAssets.EGNuclearReactorGlb.Review` | `_candidates/nuclear-reactor/glb/view_*.png`（游戏相机角度，带 1.7 m 人形参照） |

原始 GLB 不入库（77 MB，在作者本机）；入库的是 `reactor.mesh` 与三张贴图，足够重打 bundle。

**定稿**：

| 项 | 定稿 |
|---|---|
| 尺寸 | 按米建模：占地 3.00 × 2.99 m、高 1.17 m；安装缩放 1（`InstallScale`），不再缩放 |
| 朝向 | 烘在网格顶点里（绕竖轴 −45°），不落在模型根上——根的位姿由官方 `AgentModel.OnInit` 设定、供货后会被覆盖（2026-12-08 实机两次：根上设 30° 与 210°，进游戏是同一个背面） |
| 材质 | 专用着色器 `EG/StudioLit`（`_tools/EGAssets/Assets/Shaders/EG_StudioLit.shader`）：主光烘在材质里、不取场景的灯；金属面深色底 + 高光；环境光乘一个取自场景环境光的系数（有下限）；DepthOnly + ShadowCaster 两个 Pass。不用 URP Lit：实机发灰、金属弯管被画成灰蓝（2026-12-09 实机对照） |
| 包内嵌 | 同两座塔：bundle 作为 EmbeddedResource 进 dll（dll 约 26 MB），首次启动解压到 `BepInEx\plugins\RedAlertTowers\assets\` |
| 供货 | `TowerModelSupply` 的 `BattleResource.LoadGameObject` 三处后缀里按 `P_NuclearReactor` 分流到 `NuclearReactorModel.Supply` |
| 根契约 | 与两座塔同一套（`DeviceModel.Finalize`：罩体 `BoxCollider`、`ShowState`、`ModelAnimator`、`HeadBar` / `CenterPoint` 锚点、`NavMeshObstacle`、全链 Furniture 层），外形按模型包围盒取整（罩体 3.0 × 1.25 × 3.0 m、中心高 0.62 m）。官方家电模型根的结构与之一致（2026-12-08 实机取证）；首版只加了 `BoxCollider`、点不选，补齐后 2026-12-09 实机已能选中、打开页面、加料 |
| 图标 | `EGNuclearReactorGlb.Review` 出的游戏角度渲染图 `view_icon.png` 用 `_tools/make_icon.py` 裁 256 → `Resources\ra_nuclear_reactor.png`；落盘走 `ModDevices.EnsureIcon` 同一条路；退路同两座塔（官方木板图标）。资源用本 mod 前缀 `ra_` |

**没验证的**：专用材质、投影 Pass 在实机上的表现——12-09 的定稿构建已部署，作者尚未进游戏看（§11 第 1 条）。

## 6. 特效

不做。2026-12-08 随体素模型做过一版「堆芯辉光」（堆芯液面上一张朝上的加色面片，运行中呼吸、关机静止；`NuclearReactorFx.cs` 与 `Fx_NuclearGlow.mat`），12-09 换成作者的 3D 模型后没有移植，代码与材质一并撤掉——现行构建里核电站没有待机特效，开关机状态看发电机面板。原设计记在这里，日后要加待机特效可以从这里捡起：

- 堆芯液面上一张朝上的加色面片（现有 `EG_GlowQuad` 着色器），位置 = 堆芯中心，随安装缩放。
- 运行中：绿色（取自冷却塔顶液面的绿）α 0.25～0.5，周期 2 秒呼吸。
- 关机或缺料：α 0.06 静止。
- 状态来源：`PowerManager.GetGeneratorState(实例)` 与燃料组件的 `HasFuel()`，每 0.25 秒读一次。
- 实现备注：着色器 `EG_GlowQuad` 虽然声明了 `_Power`，源码里把衰减指数写死成 2.4，这个属性实际不可调。

## 7. 机制与实现

### 7.1 总体

核电站登记为**官方「发电机」类型的家具**，带一行自己的电气配置。结算、存档、自动开启、提醒、面板行全部由官方代码完成。mod 只做七类事：

| # | 事 | 手段 | 作用域 |
|---|---|---|---|
| P0 | 配置注入 | 五张表各加 / 改一行 | 只加自己的行 |
| P1 | 加料入口 | `Furniture.OnFuelGeneratorFuelAdd` **前缀** | 仅核电站 |
| P2 | 界面放行与标记 | `CheckFuelAdmission` 前缀、`RefreshBagItems` 后缀 | 仅核电站页面 |
| P3 | 页面文案 | `RA_Open` 前缀记目标、`GetMsg` 前缀换文案 | 仅核电站页面；官方发电机页面恢复官方文案 |
| P4 | 储电 | `PowerManager.CalculateCapacity` 后缀 | 全部（只挑核电站） |
| P5 | 模型 | `LoadGameObject` 后缀分流（已有挂点） | 仅 `P_NuclearReactor` |
| P6 | 读档竞态兜底 | `Furniture.Initialize` 前缀（先补表，再让官方初始化照常建组件、建模型） | 仅核电站，且只在表未注入时动手 |

这些补丁都带「是核电站 / 是核电站页面才动」的门，其余家具走原方法。

### 7.2 P0 配置注入（`NuclearReactor.cs`）

结构照抄两座塔的 `EnsureTables`：幂等 + 哨兵重放 + `TryInjectFast()`。

**`Config_FurnitureElectrical` 99008**（新表，本 mod 首次注入这张表）：

| 字段 | 值 |
|---|---|
| ID / ElectricalType | 99008 / 3 |
| BasePower / FuelRate / FuelSlotCount | 1600 / 160 / 8 |
| Capacity | 20000（官方代码不读，P4 读它——单一数据源） |
| FuelCost / InjectPower | 0 / 0 |
| AllowedRooms | 空列表 |

**`Config_Furniture` 99008**：逐字段照抄官方 42002「超大型燃油发电机」（官方行全文见附录 A），只改下面这些：

| 字段 | 值 |
|---|---|
| Name / Name_Local | 核电站 |
| ResName | `P_NuclearReactor` |
| ICON / 包裹图标 | `ra_nuclear_reactor.png` 落盘路径，退路木板 |
| Des / Des_Local | 核电站。以腐肉为燃料的反应堆，发电量与储电量都远超燃油发电机；八格燃料仓，腐肉烧完自动关机。 |
| FurniturePrice / PurchaseRewardSetId | 0 / 0（只能制作） |
| ShopPage / DemoTwoMode | 0 / 0 |
| ElectricalFurnitureID | 99008 |
| RemoveGet | `[20371×4, 20372×4, 20312×2]` |
| InCodex | false |

`FsmName` 留空（官方家电都是空，只有塔设备是 `Agent/Furniture_TowerDevice`）；`FurnitureFunc = [1755]`；`RemoveFunc = [299]`；`MoveFunc = [1608]`；`SlotType = 3`；`InstallTime = 400`；`PowerMode = 0`；`PowerCost = 0`；`isShowHP = false`；耐久 1000 / 1000。

**`Config_Item` 99008**：照抄光棱塔包裹的字段集，改名与描述（「拆封后可安装到「大」型地面位的核电站」）、`TargetFurnitureID = 99008`、`Size = [3,3]`、`weight = 30000`、`UseAction = 100026004`、图标同上。

**`Config_ProductionList` 99008**：§4.7。

**`Config_DefenseLv` Lv4**：`unlock_recipes` 判缺追加 99008，`Info_Local` 追加「\n新增：解锁 核电站」（与两座塔同一写法）。

**哨兵**：五张表的键都在、Lv4 的 `unlock_recipes` 含 99008，才算全绿。全绿当拍调 `NuclearReactorModel.Arm()`。

### 7.3 P1 加料入口（`NuclearFuelGate.cs`）

Harmony 前缀挂 `Furniture.OnFuelGeneratorFuelAdd(long itemId)`：

1. 家具的配置 ID 不是 99008 → 返回 true，原方法照跑（官方发电机零影响）。
2. 是核电站 → 走等价流程并返回 false（跳过原方法）：
   - 取 `GeneratorFuelComponent`、物品数据、配置行，任一为空即返回。
   - 配置 ID 不在辐射值表里 → 落一条 trace，返回。
   - `AddFuel(配置 ID, 1, 辐射值, BuildFuelItemSnapshot())`；返回 false（槽满）→ 打 trace、`NotifyFuelGeneratorFuelUpdated()`（官方在槽满时也会通知页面重读面板数据）、返回。
   - `ItemManager.CostItem(ownerId, itemId, 1, false)` → `NotifyFuelGeneratorFuelUpdated()` → 打 trace `[Nuclear] add id=<家具实例> meat=<配置 ID> rad=<辐射值> slots=<已用>/<上限>` → 返回。被拒时打 `[Nuclear] reject id=<家具实例> item=<配置 ID> reason=not_meat|full`。
   
这一步调用的全是官方公开方法，与原方法逐步等价，只把「可燃判定 + 官方燃值」换成「辐射值表」。核电站分支的主体包在 try/catch 里：异常落 trace 并返回 false，不漏进官方路径。官方第②步里的「取配置行」与第④步「任务道具判定」省略——已反汇编核实它们对三件腐肉都是空操作（腐肉的类别是 16，任务道具判定只认类别 22）。

### 7.4 P2 界面放行与标记（`NuclearPageSkin.cs`）

两个方法都是 reducer 的私有静态方法，签名以 gamekb 该版 dump 为准：

- **`Reducer_Web_FuelGenerator.CheckFuelAdmission(long itemId, State_Web_FuelGenerator state, State_Data_Item itemState)` 前缀**：`state.ElectricalFurnitureId != 99008` → 放行原方法。是核电站页面 → 复刻官方判定（任务道具那一条对腐肉不适用，省掉）：不是腐肉 → 弹「仅接受腐肉」、返回 false；槽数已达上限（`state.FuelSlotCount`，含天赋扩容）→ 弹「燃料槽已满」、返回 false；否则返回 true；返回 false 跳过原方法。弹窗沿用官方的 `Ac_PopText_AddPopText.SendAction`。
- **后缀** `Reducer_Web_FuelGenerator.RefreshBagItems(List<Data_Item> itemList, ObservableList<Data_Web_FuelGenerator_Item> targetList)`：当前页面是核电站时，遍历第二个参数：`Burnable.Value = 是否腐肉`，`BurnValue.Value = 辐射值表查到的值（非腐肉为 0）`。这个方法没有 state 参数，「当前页面是不是核电站」只能靠 §7.5 的静态标记。

官方调它的两处：`RA_Open` 末尾（打开页面时）与 `RA_RefreshBag`（页面开着时背包变了）。

### 7.5 P3 当前页面是谁、页面文案（同文件）

VM 是按页面键的单例：`WebUI_FuelGenerator` 全游戏只有一个实例，所有发电机共用，文案放在它的 `_LocalizationMsg`（字段 0x70）里。页面每次打开时，框架调 `GetMsg(WebJsonTools, String)`（0x2EE43D0），把 `WaitForSend` 为真的消息序列化后下发。

`InitLocalText()`（0x2EE46E0，VM 基类的虚方法）按当前语言把 27 个字段填成官方文案，**结尾还会把文案消息标成待发送并调 `OnMsgChange()`**。所以不能每次 `GetMsg` 都调它——框架若逐帧轮询 `GetMsg`，等于反复重发文案。

**记下当前页面是谁**：`Reducer_Web_FuelGenerator.RA_Open(Ac_FuelGenerator_Open ac, State_Web_FuelGenerator state)` **前缀**，读 `ac.ElectricalFurnitureId` 记进一个静态标记（`ac.TargetId` 一并记下备用）。必须是前缀：`RA_Open` 内部就会调 `RefreshBagItems`，挂后缀来不及，首次打开时背包标记会漏掉。页面开着时标记一直有效；每次打开新页面都先经过这里，所以不需要「关闭时清掉」的挂点。

**换文案**：`WebUI_FuelGenerator.GetMsg` **前缀**，只看 `_LocalizationMsg.pageTitle` 一个字段——

| 静态标记 | `pageTitle` 现值 | 动作 |
|---|---|---|
| 核电站 | 不是「反应堆控制台」 | 覆盖 §4.5.1 的 10 个字段，`WaitForSend = true` |
| 非核电站 | 是「反应堆控制台」 | 调一次 `InitLocalText()` 复位（它自己会标发送） |
| 其余 | — | 什么都不做（稳态零开销） |

按现值判断、不按「上次做过什么」判断，是为了扛住框架切换语言时自己重跑 `InitLocalText()`：下一次 `GetMsg` 发现标题对不上，自动补回核电站文案。

### 7.6 P4 储电（`NuclearStorage.cs`）

`PowerManager.CalculateCapacity(List<Furniture>)` 后缀：遍历入参列表，家具配置 ID 为 99008 的，取其电气行的 `Capacity` 累加到 `__result`。

- 入参就是官方筛过的「在家且通电的电气家具」，核电站的计入条件与蓄电池完全一致。
- 官方在它之后才乘「储能大师」倍率，核电站的容量自动享受。
- 储电是全屋一个池子，核电站不需要、也没有自己的电量状态。

### 7.7 P5 模型

`TowerModelSupply.SupplyCore` 加一个分支：路径含 `P_NuclearReactor` → `NuclearReactorModel.Supply`（Arm → EnsureLoaded → Instantiate → 根契约）。退菜单后资源回收自愈同两座塔。模型按米建模、朝向烘在网格里，供货时不再缩放、不再转（§5）；根契约走 `DeviceModel.Finalize`（同两座塔），外形常量 `ReactorShape` 按模型包围盒取整。核电站不带待机特效（§6）。

### 7.8 接线

- `RaTicker`（2 秒主巡检）：`PrismTower.TryInjectFast()` 之后加 `nuclearGreen = NuclearReactor.TryInjectFast()`。
- `RaFastTicker`（0.25 秒快注入）：不动。读档竞态由 §7.9 的前缀在家具初始化当时就地解决，不需要快注入。
- `DeviceModelHeal`（失联模型自愈）只管登记过的塔设备；核电站不登记，也不需要（§7.9 的前缀让模型也照常拿到）。
- **不**登记进 `ModDevices`（那是塔设备登记表，会把家具拖进被咬规则、修理规则）。图标落盘单独复用 `ModDevices.EnsureIcon`。
- 总开关：沿用全 mod 约定，门在 ticker 上。§7 的补丁里只有读档竞态前缀读总开关（§7.9）——开关关着时它不补表，存档里已有的核电站与两座塔一样失去配置行（等同卸载，README 已有「关闭前先拆掉」的提示）。模型供应 `NuclearReactorModel.Supply` 与两座塔的模型类一样读总开关（关着时不接管模型）。其余补丁（加料入口、页面放行 / 标记 / 文案、储电）不读总开关（同现有例外清单的口径：开关关着时表不注入、场上没有有效的核电站，不会触发）。

### 7.9 读档竞态兜底（`NuclearReactor.cs`）

两座塔实证过的竞态（DESIGN §2.3「快注入」）：读档时，存档里的家具可能先于表注入被实例化。对塔只是「出生时没模型」；对核电站更严重——燃料组件只在 `Furniture.Initialize` 当时电气行已存在才会创建（§3.2），而发电量只看开关、不看有没有燃料组件（§3.4）。输掉竞态的核电站是个空壳：加不进料，开机下一拍被关并提示燃料耗尽，槽里的腐肉读档读不回来。

兜底：`Furniture.Initialize(Int32, Int32, Int32, Int32, Int32, Vector3)` **前缀**——

1. 第一个参数 `configId` 不是 99008 → 立即返回 true（其余家具只多一次整数比较）。
2. 总开关关着 → 立即返回 true，不补表。开关关着读档时，存档里已有的核电站与两座塔一样失去配置行（等同卸载）。
3. 是核电站 → 同步调 `NuclearReactor.TryInjectFast()`（幂等，表已在就什么都不做）。
4. 返回 true，官方初始化照常跑。此时电气行已在，官方自己建燃料组件；注入成功当拍已调 `Arm()`，模型也照常拿到。
5. 若第 3 步真的补了表，落一条 trace `[Nuclear] pre-init inject id=<实例>`。前缀主体包在 try/catch 里：任何情况都返回 true，异常落一条 trace、绝不拦掉官方初始化（它挂在读档必经路径上）。

选前缀不选后缀：后缀只能事后手工补建组件，等于重写官方建组件的两步；前缀让官方代码在表已就位的前提下自己走一遍，组件、模型都不会漏。

### 7.10 Harmony 挂点汇总（gamekb `2026-12-05_27111138`）

新增 7 个挂点，全部登记进 `suite/tools/gamekb/moddeps.json`：

| 补丁 | 目标 | RVA |
|---|---|---|
| P1 前缀 | `Furniture::OnFuelGeneratorFuelAdd(Int64)` | 0x3170830 |
| P2 前缀 | `Reducer_Web_FuelGenerator::CheckFuelAdmission(Int64, State_Web_FuelGenerator, State_Data_Item)` | 0x2C32350 |
| P2 后缀 | `Reducer_Web_FuelGenerator::RefreshBagItems(List<Data_Item>, ObservableList<Data_Web_FuelGenerator_Item>)` | 0x2C339F0 |
| P3 记目标 | `Reducer_Web_FuelGenerator::RA_Open(Ac_FuelGenerator_Open, State_Web_FuelGenerator)` 前缀 | 0x2C33050 |
| P3 前缀 | `WebUI_FuelGenerator::GetMsg(WebJsonTools, String)` | 0x2EE43D0 |
| P4 后缀 | `PowerManager::CalculateCapacity(List<Furniture>)` | 0x283E590 |
| P6 前缀 | `Furniture::Initialize(Int32, Int32, Int32, Int32, Int32, Vector3)` | 0x3167AA0 |
| P5 后缀 | `BattleResource::LoadGameObject` ×3（已有） | 同 DESIGN §6 |

非挂点直调（全部官方公开方法）：`GeneratorFuelComponent.AddFuel`（0x30ED940）、`Furniture.BuildFuelItemSnapshot`（0x31599C0，静态）、`ItemManager.GetItemData` / `CostItem`、`Furniture.NotifyFuelGeneratorFuelUpdated`（0x316B5F0）、`Ac_PopText_AddPopText.SendAction(string)`、`WebUI_FuelGenerator.InitLocalText`（0x2EE46E0，只在从核电站文案切回官方时调一次）、`PowerManager.GetGeneratorState`（0x28417D0）。

## 8. 方案对比

### 8.1 怎么接入游戏（详见 ADR-0003）

| 方案 | 做法 | 取舍 | 结论 |
|---|---|---|---|
| **A. 官方发电机家族 + 换皮** | 登记为官方发电机类型，自带电气行；结算 / 存档 / 界面全用官方；mod 只做 §7 的七类事 | 官方逻辑零改写；补丁少且都带「是核电站才动」的门。代价：凡按「发电机」分支的官方逻辑（天赋、满电关机）核电站都跟着走 | **选** |
| B. 新增电气类型「核能 = 8」 | 枚举值写死在官方原生代码里，加不了；只能给每个按类型分支的官方方法打补丁（建组件、发电、扣料、面板、浮窗、统计……） | 分类最正统，但补丁点多而分散，漏一处就静默失效，游戏每次更新都要重新排查 | 否 |
| C. 全自定义 | 自写燃料组件、结算巡检、`PowerManager.InjectPower` 注电、克隆一个新页面 | 与官方供电两套账：面板解释不了来电，停电恢复、满电关机、缺料提醒都要重写，还要自定义存档 | 否 |

### 8.2 储电怎么进全屋容量

| 方案 | 取舍 | 结论 |
|---|---|---|
| **A. 容量计算后缀** | 一处补丁；恢复门槛、储能大师、自动开启全部自动对齐 | **选** |
| B. 登记成蓄电池类型再补发电 | 发电、扣料、建组件都要补，比 A 多得多 | 否 |
| C. 每座核电站旁生成一台隐藏蓄电池 | 占位、存档、拆除回收都是坑 | 否 |

### 8.3 燃料值从哪来（详见 ADR-0004）

| 方案 | 取舍 | 结论 |
|---|---|---|
| **A. 私有辐射值表 + 入口换皮** | 腐肉的官方属性一个字节不动；辐射值只在核电站内部有意义 | **选（作者决议）** |
| B. 把腐肉改成可燃物 | 官方发电机、暖炉、灶台也会收腐肉，诱饵被当成燃料烧掉 | 作者否决 |
| C. 新增「核燃料棒」物品，腐肉合成燃料棒 | 多一件物品、多一条配方、多一张图；作者要求腐肉直接投料 | 否 |

### 8.4 页面

| 方案 | 取舍 | 结论 |
|---|---|---|
| **A. 复用官方页，换下发的数据与文案** | 零 HTML / JS 改动；游戏改版时页面跟着官方走 | **选** |
| B. 克隆一份 `NuclearReactor.html` 由 mod 下发 | 要接管 UIKey、Url 与加载路径；官方每改一次页面都要同步 | 否 |

## 9. 代码结构【实现裁定】

| 文件 | 职责 | 预估行数 |
|---|---|---|
| `NuclearReactor.cs`（新） | 五表注入 + 防线 Lv4 解锁 + 哨兵 + `TryInjectFast()` + 读档竞态兜底 | < 300 |
| `NuclearFuelMath.cs`（新） | 纯数值内核：全部数值常量（发电 / 储电 / 耗料 / 槽数 / 辐射值表）、资源名、可烧 tick 数、总发电、入口判定（零游戏依赖，单测直测） | < 150 |
| `NuclearPageTexts.cs`（新） | 页面文案表（10 个字段）与「当前该用哪套文案」的判定（零游戏依赖，单测直测） | < 80 |
| `NuclearFuelGate.cs`（新） | P1：加料入口前缀 | < 150 |
| `NuclearPageSkin.cs`（新） | P2 / P3：界面放行、背包标记、当前页面目标、文案切换 | < 300 |
| `NuclearStorage.cs`（新） | P4：容量后缀 | < 100 |
| `NuclearReactorModel.cs`（新） | bundle 供应、根契约、资源自愈 | < 300 |
| `TowerModelSupply.cs`（改） | 加 `P_NuclearReactor` 分流 | +3 |
| `RedAlertTowersPlugin.cs`（改） | 主巡检加核电站注入 | +3 |
| `SurvivalLog.RedAlertTowers.csproj`（改） | 内嵌 bundle 与图标；引用游戏互操作程序集 `R3`、`ObservableCollections`（页面状态里 `ReactiveProperty<T>`、`ObservableList<T>` 所在的程序集，游戏自带，不是第三方依赖） | +4 |
| `SurvivalLog.RedAlertTowers.Tests/NuclearFuelMathTests.cs`（新） | 单测 | < 150 |

数值常量全部放 `NuclearFuelMath`（`BasePowerPerTick / FuelRatePerTick / Capacity / FuelSlots / 辐射值表`），注入与 P1～P4 都读它；运行时以配置行为准。

## 10. 配置与文档

- cfg：不新增键（不设开关）。
- `DESIGN.md`：§1 加功能 3；§2 加 2.4（官方供电机制证据 + 实现机制 + 挂点）；§3 代码表；§4 例外清单补核电站的补丁；§6 挂点与直调清单；§7 验证状态。DESIGN 头部的实证基线更新为 gamekb `2026-12-05_27111138`。
- `README.md` / `ReleaseREADME.md` / `CHANGELOG.md`：功能条目、卸载提示补「核电站」、天赋说明补一句「柴油匠人等发电机天赋对核电站同样生效」。
- `modcenter.json`（ModCenter 的摘要与用法说明）：`summary` 与 `usage` 现在写的是「现有两件」，补核电站一段。
- `suite/tools/gamekb/moddeps.json`：`RedAlertTowers.harmony` 追加 §7.10 新增的 7 个挂点；`configFields` 追加 `_Config_FurnitureElectrical_Dict`（行类型 `Config_FurnitureElectrical`，字段 ID / ElectricalType / BasePower / FuelSlotCount / FuelRate / Capacity）与 `_Config_DefenseLv_Dict` 的 `unlock_recipes` / `Info_Local`。
- 版本号由作者定。

## 11. 验证

**单测**（只跑新增的 `NuclearFuelMathTests`）：

- 三种腐肉的辐射值；非腐肉查表得 0。
- 可烧 tick 数 = 辐射值 ÷ 耗料；总发电 = 辐射值 × 每 tick 发电 ÷ 耗料。表值：8000 / 24000 / 72000 → 50 / 150 / 450 tick，80000 / 240000 / 720000 电。
- 「10 倍」断言：单位时间发电量 ≥ 10 × 160；每单位辐射值发电 ≥ 10 × 0.145。
- 入口判定：非腐肉拒（先于槽满判定）；槽数达到实际上限（含天赋扩容）判满；其余放行。页面文案表覆盖恰好 10 个字段，切换判定按「当前目标 + 标题现值」给出 动作 / 不动 / 复位。储电补丁靠实机第 9 条验证。

**实机**（作者操作；实现方交付构建、单测结果、trace 自证行与下面清单，不自行报「修好」）：

1. 制作与安装：Lv4 能做「核电站包裹」；拆封后能装到「大」位；外观是完整的 3D 模型（不是官方兜底方块）、颜色不发灰、地面有影子，朝向与大小合适；能选中、能搬动、拆除（返还材料）。
2. 打开面板：按钮「发电机面板」能开；标题「反应堆控制台 · 核电站」；全页没有「燃油」「热值」字样。
3. 加料：背包里拖腐肉条进料槽成功，槽内显示并带百分比；拖非腐肉回弹并提示「仅接受腐肉」；右键腐肉快速转移成功；槽满提示正确；点击槽内腐肉退回背包。
4. 腐肉进不了官方燃油发电机、暖炉、灶台；柴油进不了核电站。
5. 发电与扣料：页面显示 +1600 / −160 / 10min；过一个 10 游戏分钟结算后储电增加、腐肉进度前进；面板发电区有核电站一行，储电总数含 20000。
6. 可用时长：放一块腐肉排显示约 4500 分钟；烧掉一半后约 2250 分钟。
7. 开关机：关闭后不再发电、不再扣料；手动关机后自动开启被取消（官方行为）。
8. 自动开启：设 30%，储电降到 30% 以下自动开机；充满后自动关机。
9. 储电：拆掉核电站后面板储电总数回落 20000；装两座为 40000；储能大师生效时 ×1.5。
10. 天赋：柴油匠人、省油心得、扩容改装对核电站生效，数值与 §3.7 一致。
11. 存档读档：带料、带开关状态、带自动开启设置的核电站读档后一致。
12. 回归：先开核电站页面、再开官方燃油发电机（小型 / 中型 / 超大型）页面，后者文案必须是官方的，背包里柴油可拖、腐肉不可拖；官方发电机加料、界面、发电与装 mod 前逐项一致；暖炉、灶台不受影响；两座塔、线圈联动、光棱支援网、悬停 buff 行不变。
13. 同装：囤鼠桃园、储物直达（CabinetEverywhere）、家具重打包（FurnitureRepack）同时在场无异常。
14. 卸载：删 dll 读档无异常（零自定义存档字段）；卸载前先拆掉存档里的核电站。
15. 读档竞态（无法人为制造，靠 trace 自证）：带核电站的存档连续读档多次，若出现 `[Nuclear] pre-init inject …`，说明兜底真的接住了，此时逐项复测第 3～7 条。
16. 总开关关着、存档里已有核电站：读档无异常（核电站与两座塔一样失去配置行）；期间**不要存档**，把开关打开重启后，核电站连同料槽里的腐肉恢复正常。另拿一份备份存档验证「关着开关读档后再存档会永久丢失」（README 的说法，静态分析推断）：关着开关读档 → 存档 → 打开开关重进，确认核电站连同料槽里的腐肉是否还在。
17. 开过核电站页面再开官方发电机页面，看后者首帧的文案是否正确。
18. 关机且料槽里有腐肉时拆除核电站，确认腐肉是否丢失（静态分析：不退回，官方发电机同款）。
19. 同装储物直达时，在核电站页面右键腐肉快速转移是否可用（它的预检按可燃标记，大概率被拦）。

**trace 自证行**（前缀 `[Nuclear]`）：

- `[Nuclear] tables injected 99008 elec=99008 gen=1600 rate=160 cap=20000 slots=8 + defenseLv4 unlocked`
- `[Nuclear] add id=<家具实例> meat=<配置 ID> rad=<辐射值> slots=<已用>/<上限>`
- `[Nuclear] reject id=<家具实例> item=<配置 ID> reason=not_meat|full`
- `[Nuclear] page skin target=<家具实例> elec=99008`（每次打开核电站页面一条）
- `[Nuclear] pre-init inject id=<实例>`（只在读档竞态被前缀接住时出现）
- `[Nuclear] capacity +<容量> x<座数> (total=<全屋容量>)`（容量变化时一条，稳态不刷）
- `[Nuclear] model supplied #<n> pos=… scale=…`

## 12. 风险与未知

| 风险 | 对策 |
|---|---|
| ~~bundle prefab 没有碰撞体与交互组件~~（已解决） | 照官方家电模型根补齐根契约（`DeviceModel.Finalize`，§7.7）；2026-12-09 实机已能选中、打开页面、加料 |
| **专用材质 `EG/StudioLit` 没在实机验证过**：主 Pass 走 SRPDefaultUnlit（同 `EG/UnlitOpaque`，这条路实机验证过），但环境光系数与投影 Pass 的实际表现要进游戏看 | 实机 §11 第 1 条；不合适时只调材质常量或着色器，模型不用动 |
| **`GetMsg` 的调用频率未核**：若框架每帧轮询，前缀必须稳态零开销 | 前缀稳态只读一个字段、什么都不写；只在标题与当前目标不符时才动手（§7.5） |
| 页面文案是 VM 单例上的状态：先开核电站、再开官方发电机时，文案必须切回官方 | 切回时调一次官方 `InitLocalText()` 复位；§11 第 12 条专测这个顺序 |
| **页面刚打开的一瞬可能先闪一下官方文案**：页面自带中文兜底文字（「燃油发电机」），收到下发的文案后才替换 | 官方页面本来就是这个顺序，页面 JS 不改；实机看是否可接受 |
| **读档早于表注入**：燃料组件只在初始化当时电气行已存在才会创建，输掉竞态的核电站是空壳 | §7.9 的前缀在官方初始化之前同步补表，组件与模型都由官方照常创建 |
| **料槽里的腐肉会不会继续腐败**：腐肉带腐败阈值，腐败产物是基础肥料 | 实现期实测；若会，进槽时把快照的腐败状态冻结（官方燃料酒精带保质期，官方应有同样处理，先查它） |
| **关机带料拆除不退料**：拆除路径不调 `Furniture.RestoreFuelItemToBag`（`TryGetDemolishBlockTip` 只拦运行中的），关机且带料时拆除，料槽里的腐肉不退回背包 | 官方发电机同款；要不要加提示或拦截由作者定（§11 第 18 条实机确认） |
| **储物直达（CabinetEverywhere）** 会往所有 `FuelGenerator` 页面注入「燃料柜页签」，其加料校验按物品的可燃标记 | 核电站页面上该页签点腐肉只会提示失败（不丢物品）；家具重打包（FurnitureRepack）对燃料槽非空的家具不给打包，不冲突；是否对核电站页面隐藏该页签，留给作者定 |
| 官方「满电关机」分支的精确条件未逐指令核 | 行为对核电站是良性的（省料）；实机看 §11 第 8 条 |
| 天赋说明写「柴油发电机」却对核电站生效 | 写进玩家说明，不改官方文案 |
| 游戏更新改了 §7.10 任一签名 | 对应补丁挂载失败并落 trace（逐类异常隔离是现有机制），表现为加料被拒或界面未换皮，不会错乱；挂点已要求登记进 moddeps.json |
| 腐肉不可购买、不堆叠、单个占 2～6 格 | 这是作者要的「来源有限」；数值可按实机再调 |

## 13. 留给实现者

- `OnFuelGeneratorFuelAdd` 等价复刻里各官方方法的互操作调用写法（`CostItem` 的 `ownerId` 取自物品数据的哪个字段，照 0x31709A7 处的取值）。
- 弹窗文案是直接写中文字符串，还是走 `ConstantTextTools.ToConstantText`（页面同时有英文，是否需要英文回退）。
- 切回官方文案时调一次 `InitLocalText()` 的互操作写法（公开虚方法）。
- 容量后缀每次结算都跑，要不要缓存电气行引用。
- 图标裁切脚本与落盘文件名的最终形态。
- trace 限流阈值。
- 文件若超出预估行数，按职责再拆。

## 附录 A：官方「超大型燃油发电机」配置行（照抄模板）

`Config_Furniture` ID 42002（gamekb `2026-12-05_27111138`）：

| 字段 | 值 |
|---|---|
| FsmName | "" |
| BagResName | P_WoodBox_03 |
| FurnitureType / ShopPage / DemoTwoMode | 0 / 0 / 1 |
| SlotType | 3 |
| isAutoSilence / isShowName / ShowStorage / isShowHP | false / true / 0 / false |
| FurnitureHP / FurnitureHPMax | 1000 / 1000 |
| FurnitureFunc / RemoveFunc / MoveFunc | [1755] / [299] / [1608] |
| ActionId / ActionPos | 2 / "" |
| IsElectrical / ElectricalType / ElectricalFurnitureID | true / 3 / 16 |
| ColdRate / PowerCost / PowerMode / HeatOutput | 0 / 0 / 0 / 0 |
| RestoreCoeff / DefReduceCoeff / InCodex | 0 / 0 / true |
| LootRandom* / RotProductOverride / RotSourceSubCategory / BagAcceptCategory / RobotPlayerID | 全 0 或空 |

其余字符串字段（Name、ICON、Des、LowHP、DeadText 等）见 §7.2 的改动表；两座塔的 `InjectFurniture` 已逐字段列过同一套字段，可对照。

## 附录 B：作者决议与实现裁定清单

**作者决议（2026-12-07）**：见 §1 的六条。

**实现裁定（可推翻）**：

1. 接入方式选「官方发电机家族 + 换皮」（§8.1）。
2. 储电用容量计算后缀（§8.2）。
3. 燃料值叫「辐射值」。
4. ID 99008、电气行同号；资源名 `P_NuclearReactor`。
5. 首版数值：发电 1600 / 储电 20000 / 耗料 160 / 8 槽；腐肉条 8000、腐肉块 24000、腐肉排 72000。
6. 摆在「大」型地面位；模型按米建模（占地 3.0 m 见方、高 1.17 m），不再缩放。
7. 防线 Lv4 解锁；配方与拆除返还；包裹 3×3、30000。
8. 被摧毁不做。
9. 发电机天赋对核电站生效，不额外处理。
10. 电力面板储电区首版不单列。
11. 家具按钮沿用官方「发电机面板」，不另起名。
12. 最小待机辉光特效（可删）——已撤，换成 3D 模型后没有移植（§6）。
13. 图标文件名用 `ra_` 前缀。
14. 读档竞态用初始化前缀就地补表，不另写自愈。
