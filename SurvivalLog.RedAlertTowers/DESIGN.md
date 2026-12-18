# 红警防线 RedAlertTowers — 设计文档

> 本文档随源码存放在 mod 自己的文件夹内；**每次迭代改动必须同步更新本文档**。
> 拆分自囤鼠桃园 EndlessGuard（基线 `fa908b4`，拆分方案 `docs/superpowers/specs/2026-12-03-split-red-alert-towers-design.md`）：§2.1、§2.2 的机制文字迁自囤鼠桃园 `DESIGN.md` §2.9、§2.10，原文照搬，只改归属与文件名；其中记载的实机验证是拆分前的版本，拆分后的实机结论见 §7。
> 实证基线：gamekb `2026-10-23_26157732`（游戏 buildid 26157732 / RuntimeAssets 1.1.19611）；反汇编地址为该版 RVA，注明「实机 11-26 构建 RVA」者除外。§2.4（核电站）及 §6 中核电站相关挂点的实证基线是 gamekb `2026-12-05_27111138`（buildid 27111138 / RuntimeAssets 1.1.22650）；其余各节的地址仍是 10-23 / 11-26 基线，没有对新构建重新核实。
> 版本号由作者定（本次发布 v1.3.0 预览版）。

## 1. 功能定位

红警防线是独立的红警系列设施 mod，现含三件：前两件是防御设备，自囤鼠桃园拆出（作者决议 2026-12-03：两个 mod 定位不同，各自演进）；第三件核电站是拆分后新增的：

1. **磁暴线圈联动增伤**（CoilLink*，spec `docs/superpowers/specs/2026-11-29-coil-link-damage-design.md`）：在场磁暴线圈按台数分档提高全部线圈伤害（2 台 120% … 5 台 300%，封顶 5 台，不看距离），改配置行 + 官方 `OnInit` 重读生效、零组件直写；悬停弹窗新增一行联动提示（自有节点，不走名字通道）（§2.1）。
2. **新防御设备：光棱塔 + 接力支援网 + 扩散**（PrismTower* / PrismForward* / PrismFx*，spec `docs/superpowers/specs/2026-12-01-prism-tower-design.md`）：ID 99007 单体直线光束塔（单塔射程 6、间隔 1.8 s）；5 格内的其他光棱塔接力支援开火塔（最多 8 座），每座支援塔让这一发伤害 +150%、射程 +0.75 格（满配 12）、攻击间隔 −5%，支援塔支援一次扣半份电费并重新走攻击间隔（一座塔一个计时器）；支援 ≥2 座时命中点 2 格内扩散 30%+5%×支援数；光束随支援数增粗、接力支援光束、贴地冲击光波、散射光束（§2.2）。
3. **核电站**（Nuclear*，spec `docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md`，决策 `docs/adr/0003-nuclear-reactor-rides-on-official-generator.md`、`docs/adr/0004-zombie-meat-as-private-fuel.md`）：ID 99008，摆在家里「大」型地面位的发电 + 储电家电，登记为官方「发电机」类型并带一行自己的电气配置（电气行 99008）——发电、扣料、开关机、自动开启、缺料提醒、存档读档、电力面板发电区一行全走官方供电系统；只烧腐肉条 / 腐肉块 / 腐肉排（辐射值 8000 / 24000 / 72000），发电 +1600 / 10 游戏分钟、耗料 160 辐射值 / 10 游戏分钟、8 个燃料槽、储电 20000；制造 Lv5「工匠大师」解锁，工作台制作「核电站包裹」；复用官方燃油发电机页，只换下发的数据与文案（§2.4）。

磁暴线圈本体（ID 99006）的数值、攻击方式、模型与特效，以及两座塔的共同约定（不设开关、防线 Lv4「工事技师」解锁、需供电、可被全部僵尸啃咬且每口伤害 = 该僵尸的攻击力、不进经验升级、悬停显示名字与耐久条、可修理搬动拆除加藤蔓、数值行只在内存里注入零存档写入），见 `docs/superpowers/specs/2026-12-03-defense-towers-design.md` §0、§1。

本 mod 不含任何经验升级代码：设备经验升级与箭塔（99005）留在囤鼠桃园。

## 2. 实现原理（反汇编实证）

### 2.1 磁暴线圈联动增伤 + 悬停弹窗扩展（2026-11-29 实现，Task 1-4）

现行设计方案汇总（线圈与光棱塔对照）：`docs/superpowers/specs/2026-12-03-defense-towers-design.md`。

规则【作者决议】（spec §2）：在场磁暴线圈（99006）有几台就算几台——不看距离、楼层；封顶 5 台，全部线圈共用同一档位；只有 1 台时没有 buff，拆到只剩 1 台 buff 消失。"在场"判定【实现裁定】：当前世界里已安装且未销毁的线圈家具——断电、损坏待修、已落地未完工但还立着的照算（"存在就算"），未拆封的包裹（物品不是家具）与已销毁的不算（九步清单未覆盖这些状态，交付时另列三条显式检查）。档位数值写死在代码里（`CoilLinkMath.Multipliers`），不进 cfg：

| 在场台数 N | 1 | 2 | 3 | 4 | 5（及以上） |
|---|---|---|---|---|---|
| 伤害倍率 | ×1.0 | ×1.2 | ×1.5 | ×2.0 | ×3.0 |
| 相当于 | 100% | 120% | 150% | 200% | 300% |
| 线圈单发攻击（基础 `TeslaCoil.BaseAttack`=24） | 24 | 29 | 36 | 48 | 72 |

实证基线（spec §3）：反汇编 11-19 知识库版，并与实机 11-26 构建逐指令归一化比对，35 个相关方法全部一致；**本节地址为实机 11-26 构建 RVA**，非页首 10-23 基线。机制五层：

1. **纯数值内核**（CoilLinkMath.cs，零游戏依赖，单测 28/28）：台数→档位（夹到 1..5）→倍率 / 含 buff 攻击力；取整一律 `AwayFromZero`；基础攻击 ≤0 原样返回（不做乘法）。基础攻击单源=`TeslaCoil.BaseAttack`（原 `InjectTower` 里写死的 24 提成常量，`TeslaCoil` 与 `CoilLink` 同引）。天赋不受影响：官方公式"攻击力 × (1 + 天赋比例)"，buff 在攻击力里，天赋照常叠在最外层。
2. **状态式巡检：写行 + 官方重读**（CoilLink.cs）：逻辑状态只存一个数（另有只在病态下才写入的熔断表）**`AppliedTier`（当前已写入的档位，初值 1）**——buff 是否生效、生效到哪一档的唯一事实，伤害与悬停 buff 都读它。`RaTicker` 每 2 秒调一次 `CoilLink.OnStep()`，排在 `TeslaCoil.TryInjectFast` 之后（行注入必须先于档位写入），每步依次：
   - ① 就绪门：总开关关 / 世界未建（主菜单、读档半程）/ Agent 列表空 = 整步跳过，不改档位；② 枚举在场线圈（自带一份：`GetAllAgent()` 滤 `IsDead` → `TryCast<Furniture>` → `AgentConfigId`=线圈 id；线圈不在囤鼠桃园的经验名单，那里的 `DevicesInPlay` 枚举不到它）；③ 目标档位 `TierOf(N)`（联动不设开关、常开），期望攻击力 `BoostedAttack(BaseAttack, 档位)`；④ 取线圈 `Config_TowerDevice` 行（拿不到=返回，不改档位）。就绪探测/枚举/取组件/总开关门四个助手是囤鼠桃园 `DeviceXpRuntime` 同款 private 成员的照抄副本（spec §6：该文件不改）。
   - **行漂移核对**：行的 `Attack` ≠ 期望 → 重写行。常态零写入；官方重建配置表后 `TeslaCoil.Inject` 把行拍回基础值时由它修回，已在线圈不受影响。
   - **组件漂移核对**：逐台 `TowerDeviceComponent.Attack` ≠ 期望 → 调官方 `TowerDeviceComponent.OnInit(99006)`（0x30CC820）重读。依据（spec §3.2）：组件攻击力（+0x44）**只有一个官方写入方 `OnInit`**——从配置行重快照全部数值，同时重掷间隔抖动、重读间隔天赋、把开火计时器（+0x7C）复位；方法内无事件注册，可重复调用（囤鼠桃园升级路径 `DeviceXpRuntime.ReinitFromRow` 已在运行中调用）。开火 `TowerCombatManager.FireDevice`（0x290BE40）开头只读组件攻击力，全程不写。
   - **写入与还原不设单独路径**：档位一变，行先被行核对重写，随后全部在场线圈的组件值都与期望不符，组件核对自然让官方把每台重读一遍（等价于 spec §4.3"写行 → 逐台 OnInit → 记档位"）；之后新落地的线圈官方建组件时读到的行已含 buff，不用管。
   - **trace**：档位变了打 `[Coil] link N=<台数> tier=<档位> ×<倍率> atk <旧>→<新> reinit=<本次重读台数>` 并记 `AppliedTier`；档位没变但本轮有写入打 `[Coil] link fix N=<台数> atk <行旧值>→<期望> reinit=<本次重读台数>`。稳态（台数不变）零写入、零 trace；写入只发生在档位变化（放、拆、损毁线圈，切换开关，进档后台数与已记档位不同）或漂移修复时。
   - **收敛熔断**（`_unconverged`：线圈 InstanceId → 当时的期望值）：官方 `OnInit` 之后组件攻击力仍 ≠ 期望的线圈（只有游戏更新破坏了「OnInit=行值」才会出现）记入表，同一期望值下不再对它重读、只留一条 trace——否则每 2 秒全部重读、开火计时器被反复复位（间隔 2.2 秒 > 巡检 2 秒 = 线圈几乎不开火）；期望值变化（档位变）自动重试，表超 256 条清空。
3. **为什么稳 / 代价**（spec §4.6/§4.7）：组件值的写入方仍然只有官方 `OnInit`，mod 只写配置行（行是进程内存态）；没有每发动作、没有"改了再改回去"，不存在两个写入方抢同一个值；官方任何时候重建组件（读档、修理、重进）读到的行都已是含 buff 的值。零存档写入：`AgentConfigId` 不变，组件攻击力不进存档（塔设备存档数据只存开火计时器 `TowerAttackTimerSeconds`），拆 mod 无痕。代价：识别延迟最长 2 秒（最多一发按旧档位结算）；档位变化那一刻全部线圈的开火计时器被官方 `OnInit` 复位一次，各最多延后一发；面板/图鉴里读这一行攻击力的数字随档位变化（=当前实际值）。备选（未选，spec §4.8）：直接写各线圈组件攻击力 + 挂 `OnInit` 后缀补贴——mod 成为组件值的第二个写入方，违背 fixwave2 原则，还要自己维护"哪些线圈被改过"。
4. **不碰的东西**：官方伤害公式与扣血逻辑零接触——`Zombie.TakeHpDamage` 不改（本仓对该方法只挂两个只读前缀——`CoilHitCapturePatch` / `PrismHitCapturePatch`，分别捕获线圈链电名单与光棱塔主目标，不改参数、不抢返回值）；连发数、攻击间隔、射程、目标数、耗电的配置值都不变；线圈不在囤鼠桃园的经验名单，本功能不受囤鼠桃园 `Defense.XPEnabled` 影响。
5. **悬停弹窗扩展：自有节点**（DeviceHoverContent.cs + DeviceHeadBarExt.cs）：
   - **根因**（旧"补推 1114"退役，纠正囤鼠桃园 DESIGN §2.7 第 4 点旧表述）：悬停弹窗是 uGUI 头条 `FurnitureHeadBar`（不是 WebUI）。悬停 = `Furniture.OnShowName`（0x3153BC0）→ 通知 1019 → `FurnitureHeadBar.ShowHp(hp, max, showName: true)`（0x3040070）→ `Obj_Name` 激活；离开 = 通知 1013 → `Furniture_HideHeadBar`（0x2FBC140）→ `HideHp` → `Obj_Name` 失活并**用配置行名字重置名字**。名字存储 `_baseName` 的三个写入方（`SetName`/`SetDisplayName`/`SetCustomName`）都从配置行名字或玩家自定义名重新推导——旧方案"官方推完再补推"每次隐藏都被这个重置冲掉，下次显示又是官方名，这就是作者看到的"有时生效有时不生效、与官方名来回切换"的根因；且普通悬停不触发通知 1114，只有掉血、损坏路径才推送，所以补推只在挨打后恰好生效；它推翻了 2026-10-31 记录里"通道对增写已死"的判断。
   - **现行做法**：不在名字通道里加字。`DeviceHeadBarExt` 在 `Obj_Name` 下挂一个**自有 buff 图标行**（名 `RA_HoverBuff`，独立前缀——官方若按名搜 `Obj_Name` 子节点不会误中）：行下每个 buff 一格「图标 + `Lv.N`」，按登记顺序横向排；行水平居中于名字块，垂直取「名字文字底」与「耐久条顶」（血量填充图 `Img_HpValue` 实测换算到 `Obj_Name` 本地，量不到用默认间距 54；`Obj_Hp` 是罩住名字区的大容器、不能当血条量）的中点，即名字与耐久条之间。行/格子/图标是新建的 `RectTransform` 节点（图标 `Image`，Sprite 来自内嵌 PNG `Resources\eg_buff_coil_link.png`，`HoverIcons` 首次取用解码、全会话一份；解码必须走 `ImageConversion.LoadImage_Injected` 直调——本机 interop 里公开的 `LoadImage` 因 `ReadOnlySpan<T>.GetPinnableReference` 签名不一致而 JIT 失败，详见 `HoverIcons` 类头）；等级文本照官方先例 `NewTagRowText`（0x303B450）克隆 `Text_Name.gameObject` 后改属性（继承字体/材质/阴影/层；关 BestFit、字号 20、横纵溢出均 Overflow、左中对齐、金色 `#FFC94D`、`raycastTarget=false`）。行上挂 `CanvasGroup` 且 `ignoreParentGroups=true`——不随名字块的 0.5 透明度变暗（小图标半透明看不清），缩放仍继承（0.7：图标 28 → 屏上约 20px）。只写自有节点，`Text_Name` 与官方节点只读。**节点是 `Obj_Name` 的子节点，官方代码不认识它、从不改写：官方显示名字它就在、隐藏名字它就没**——显隐自动同步，不存在"事后重推"，也就不存在事件顺序问题。
   - **内容来源注册表** `DeviceHoverContent`：往弹窗里加 buff 的唯一入口——`Register(Provider)`（输入家具，输出若干 `HoverBuff`{Id, 图标 Sprite, 等级}），`Build` 按登记顺序收集（图标为 null 的条目跳过并落 trace），单来源异常落 trace 后继续下一个；后期叠加的其他 buff 同样注册一个来源，自动排进图标行。受理对象 `IsCandidate` = 本 mod 登记表里的设备（`ModDevices.IsModDevice`，即线圈与光棱塔）；普通家具不登记、不建节点。首个来源 = `CoilLink.HoverBuffs`：只读 `AppliedTier`，悬停的是线圈、未销毁、`AppliedTier` > 1 才输出一条联动 buff（等级=`AppliedTier`，显示 `Lv.N`，N=联动台数、封顶 5），否则为空（行隐藏，弹窗和现在一模一样）。显隐【实现裁定】：buff 行跟随官方名字显隐，不单独判定鼠标是否悬停（单独判定要再加两处挂点并自己同步显隐，反而引入不稳定）；官方对防御设备只在悬停时显示名字，损毁瞬间那一下的短暂显示由"未销毁"条件挡掉。
   - **两处 Harmony postfix**（`AccessTools.Method` 钉死参数类型，逐类自动装配，各自 try/catch 落 trace、同文只打首条）：① `FurnitureHeadBar.ShowHp(Int32,Int32,Boolean,Int32)`（0x3040070）——第三参 `showName` 为真时当帧反查家具（`showInstanceId` → `AgentModelManager.GetAgentModel` → `logicInstanceId` → `AgentManager.GetAgent` → `Furniture`，任一步失败取空），受理设备才登记头条（登记表键=`bar.Pointer`）并立即写入，**首帧就正确**，没有"先出弹窗再蹦出一行"；② `FurnitureHeadBar.OnLogicUpdate(Single)`（0x303BD10）——每个头条每帧都会调到这里：未登记的一次字典查询即出；登记的头条在名字块可见期间每 0.2 秒至多重取一次内容（档位变化后 0.2 秒内 buff 等级更新）；登记表清扫至多每 2 秒一次（每 64 次调用才读一次时间），头条销毁则登记项移除（节点随头条销毁）。通用规则：内容签名（buff id:等级 以 `|` 相连）与上次相同且行仍在时不写（行被外部销毁则重建重写；写入失败的内容在变化前不重试，不每 0.2 秒重抛一次）；内容由空变非空时建行、由非空变空时隐藏行；格子按 buff 数增减（多出的隐藏不销毁、复用）；非空时**先激活行再写图标、等级文本与排布**（防克隆体自带组件的 OnEnable 回写）；头条被官方转给非受理家具时旧行当场隐藏。
   - **裁定与退化**：悬停 buff 行**不判总开关**——它是"已生效档位"的只读显示，总开关运行中关掉后 buff 本局仍在（全 mod 现有约定），隐藏行会误报实际状态；开局即关则档位恒 1、无 buff 可显。`ShowHp` 后缀没挂上 → 头条不登记、buff 行不出现；`OnLogicUpdate` 后缀没挂上 → 行在悬停开始那帧正确，但悬停期间不会中途更新。两种退化都不闪。
   - **一次性取证**：本会话首次悬停到受理设备时（反查成功且为受理设备即打，不依赖 buff 行、也不依赖节点已建——单台线圈无 buff 无节点照样取证）打一条 `[Hover] node layout: showId=… logicId=… cfg=…`（先标明头条与家具，随后是 `Obj_Name` / `Text_Name` 的 rect 宽高、锚点、枢轴、本地缩放，名字的字号、BestFit 开关与上下限、对齐、两个溢出模式、颜色，耐久条顶在名字块本地的 y、图标尺寸/等级字号，末尾附两者各自的组件类型名清单），供实机微调布局常量（图标尺寸 / 字号 / 间距 / 默认间距）；反查家具得空则打一条 `[Hover] resolve fail showId=…`（同文去重）——补丁没挂上时这两种行都不会出现，据此区分；头条 prefab 在加密资源里，布局只能实机量。

**悬停稳定性对照**（spec §5.5）：

| 官方行为 | 对我方节点的影响 |
|---|---|
| 重写名字（`SetName`、`SetDisplayName`、`SetCustomName`） | 无，官方只写 `Text_Name` |
| 悬停进出、掉血降档、切楼层、过场隐藏 | 节点是 `Obj_Name` 子节点，自动同步 |
| 紧凑样式的透明度与缩放（防御位 `SlotType=10` 头条固定：`Obj_Name` 上 `CanvasGroup` 透明度 0.5、缩放 0.7，`SetTowerDeviceCompactStyle` 0x303F3F0 仅建条时调用一次） | 缩放继承；透明度被行上的 `CanvasGroup`（`ignoreParentGroups`）隔断，图标不随名字变半透明 |
| 头条销毁、模型重建 | 节点随之销毁，新头条首次显示内容时重建 |
| 官方标签行（`EnsureTagRow` 0x3038F40，也挂在 `Obj_Name` 下） | 各自独立节点；官方标签行与 buff 行都在名字下方，受理对象日后若出现标签行需实机核对是否重叠 |

**开关**：联动增伤不设开关、常开（`Defense.CoilLinkEnabled` 已于 v1.8.0 发版准备时移除，2026-12-03 作者再次确认「不要开关」）。总开关关闭沿用全 mod 现有约定：巡检停、本局已生效的档位保留、重启后干净，本功能不为它开例外。

**修理规则覆盖（`DefenseShared/DeviceRepairRule`，2026-11-29 作者实机反馈：线圈与升级过的沙包点「修理」耐久不涨）**：官方修塔先算材料，算不出来直接返回、不修不提示——`AE_RepairTowerDevice.Run`（0x31B1360）→ `TowerRepairMaterial.BuildCost`（0x29125F0）为空即返回 false。两条算料路都按设备配置 ID 查官方表：启用修理零件（GlobalSetting「TowerDeviceRepairPartItemId」.Params1 > 0）时 `GetUnits`（0x2913890）查「TowerDeviceRepairHpPerUnit」.Params3（「id:每件回耐久;…」），表 miss 按 0 件；未启用时 `ConfigManager.FindTowerDeviceRecipe`（0x2FE9200，唯一调用方即官方修理算料）按「产物→设备」查配方。本 mod 注入的行（线圈 99006、光棱塔 99007）全没登记——与被全部僵尸咬规则（§2.3）同一类问题。修法同套路：`RaTicker` 每 2 秒把本 mod 登记的设备 id 幂等追加进 HpPerUnit 表（取电锯 36004 的值——作者定；官方静态缓存检测原串变化后自动重析）。与经验开关无关（可修理性不归 XP 门）。启动打一条 `[Repair] rule partItemId=… hpPerUnit="…" costRatio="…"` 取证，登记后打 `[Repair] hpPerUnit +N 条`。派生等级行与配方回退（`FindTowerDeviceRecipe` postfix：派生行查不到时返回基础设备的配方）留在囤鼠桃园的 `DeviceXpRepairRule`。

### 2.2 新防御设备「光棱塔」+ 接力支援网 + 扩散（2026-12-01 实现，2026-12-03 重做）

Spec：`docs/superpowers/specs/2026-12-01-prism-tower-design.md`（含原版机制证据与 6 张示意图）；现行设计方案汇总（与磁暴线圈对照）：`docs/superpowers/specs/2026-12-03-defense-towers-design.md`。设备 99007（ResName `P_PrismTower`，防线 Lv4，配方铁皮×3+木片+碎玻璃×4）。

**数值与模型**：攻 40 / 间隔 1.8 s / 射程 6（单塔基础值；每座支援塔 +0.75 格、满配 12，`PrismForward` 每发临时写入）/ 单体 / HP 150 / 待机耗电 5 / 每发 40（支援塔每次支援另扣 20）/ 全部僵尸可咬。模型走 AssetBundle（Ska-Ara《Red Alert 2 - Allied Prism tower》，CC BY 4.0，两处 README 署名；bundle `endlessguard_prism` 2.1 MB，入库同线圈）：总高归一 4.2 m、安装缩放 0.50（世界高 2.1 m，底座直径 0.96 m 恰在一格内）。prefab 五节点 `Body / HeadLower / PillarGlass / MirrorRig(MirrorFrame, MirrorGlass)`——打包时（`PrismTowerBundle.Build`）按 y 切分：1002 在 2.9、1003 在 2.5，面数断言 288/132；镜组绕 Y 10°/s 旋转，螺栓环 / 标志环 / 玻璃柱静止。实证坑：Unity 的 Collada 导入把**第一个 instance_geometry 的网格挂在导入根自身上**（带 unit / up-axis 缩放旋转），导入根不能当容器销毁；dae 原始坐标的横向缩放只有纵向的 66%，底座尺寸要按导入后的包围盒量（DumpParts：Body r 0.962、MirrorFrame 2.899~4.200、MirrorGlass 3.327~4.143）。

**材质模板洗净（2026-12-18，玩家反馈防御设施整体变成黄色、还有别的颜色）**：两座塔的 URP Lit 材质都克隆自 `TeslaCoilModel.FindLit()`——场景里第一个 `Universal Render Pipeline/Lit` 材质（找不到再退任一带 `_BaseColor` 的 URP 材质）。模板是从玩家场景里顺手抓的，各家不同；克隆后只设底图 / `_BaseColor` / `_Metallic` / `_Smoothness`（光棱玻璃另设透明），模板自带的自发光、金属 / 高光贴图、细节贴图、底图 UV 原样继承——自发光最符合「整体发黄、各家颜色不同」。排除项：官方染色对两座塔不生效（`AgentModel.Furniture_SetDye` 只认带 `FurnitureDyePalette` 的模型，12-17 基线反汇编；可涂白名单 `FurnitureDyeable` 也不含两座塔）；官方着色（僵尸受击 / 受伤变色）走 `MaterialPropertyBlock`，逐渲染器、不碰共享材质；本 mod 特效代码只写特效材质。修法：三处克隆点（线圈金属 / 身体、光棱玻璃、光棱身体 / 金属各一处 `new Material(_urpLit)`）改走 `TeslaCoilModel.CloneLit`——关 `_EMISSION`、`_EmissionColor` 置黑，关 `_DETAIL_MULX2` / `_DETAIL_LQ` / `_DETAIL_HI`、清 `_DetailAlbedoMap` / `_DetailNormalMap` / `_DetailMask`，`_BaseMap_ST` 归一。模板选取不变，金属 / 高光贴图、混合 / 队列 / 法线 / AO 照旧继承。自证行 `[Lit] template name=… shader=… queue=… emission=… metallicMap=… detail=…`（每次选模板一条，记的是洗之前的模板实况）。**金属 / 高光贴图为什么不清（2026-12-19 作者实机「太暗了」）**：首版连 `_METALLICSPECGLOSSMAP` 一起关、清了 `_MetallicGlossMap` / `_SpecGlossMap`，部署后塔在夜里发黑。作者机器的自证行：模板是 `M_OilBarrel_004_S1_T1_M01_1`（油桶材质），`emission=False metallicMap=True detail=False`——自发光、细节贴图本来就没有，唯一被改掉的是金属贴图；此前金属度 / 光滑度一直由这张贴图决定（`_METALLICSPECGLOSSMAP` 开着时 `_Metallic` 浮点值不生效），清掉后代码里金属件的 `_Metallic` 0.70 第一次真正生效，纯金属面夜里没有可反射的环境就发黑。已改回不清，作者机器的观感应回到改动前。**遗留**：金属 / 光滑度仍随各人场景的模板走（模板没有金属贴图时，金属件按 0.70 发黑）——要全玩家一致，得把这两个值定成不依赖模板的数并实机调，未做。**没验到的**：玩家那台机器上具体继承的是哪一项没有直接证据；改回后的实机观感待作者确认。

**原版机制**（rulesmd.ini + ModEnc，spec §2）：单塔单体直线光束（`[PrismShot]` 120 / ROF 45 / Range 8，无 CellSpread）；支援合束——主塔开火时，副武器射程（=主射程）内最多 `PrismSupportMax=8` 座同类塔向主塔炮口发支援光束（零伤害），支援塔 `PrismSupportDelay` 帧内不能开火、不能支援；伤害 = 主武器 × (1 + 支援塔数 × `PrismSupportModifier` 150%)，线性加算、不链式。原版**无**合束增粗与溅射（散射是光棱坦克三星 `[SuperComet]` 的能力）——增粗与扩散是本 mod 扩展【作者决议】；接力支援、攻速与射程递增是 2026-12-03 的 mod 扩展（原版不链式）。

**攻击方式【作者决议】**：每发实时判定，不是线圈的常驻档位。`PrismForward.PrismFirePatch`（Harmony prefix / postfix / finalizer）挂 `TowerCombatManager.FireDevice`，与线圈的 `CoilFirePipeline.CoilFireDevicePatch`、囤鼠桃园的 `FireDevicePatch`（经验记账）同方法、**不挂顺序属性**（光棱塔不在经验名单，囤鼠桃园那个补丁读到的 Attack 只影响被 `Award` 丢弃的 xp；`DeviceFired` 由囤鼠桃园的 `ArrowTowerFx` 按家具 id 忽略；无目标跳过时另一个 prefix 的状态无害）：
- prefix（2026-12-03 重做：一座塔一个计时器，支援也算攻击）：非光棱塔一次比较即出；总开关关 → 放行（光棱塔自身不设开关，2026-12-03 作者决议：注入、模型、支援网一律常开）；否则 ① 接力选网——全部其他光棱塔为候选，`PrismForwardMath.PickNetwork` 从主塔逐层外扩：先收直连的（每跳水平 ≤ 5 格且同层 |Δy|≤1.5，按离主塔由近到远），不满 8 座再从已入选的塔往外接，满 8 或连不出去即停，每座记下「上家」（直连 = 主塔，接力 = 它连着的那座塔）；② 射程内没丧尸 → 返回 false 跳过原方法（官方空放照样调 `FireDevice`，不拦的话整张网会被空放轮着清掉计时器）；③ 主塔与每座支援塔都重新走一个攻击间隔：冷却 = 各自间隔 × (1 − 5%N)，主塔读官方刚重掷的 `CurrentIntervalSeconds`，支援塔先调官方 `RerollAttackInterval()` 再预置计时器（每座拿新的随机间隔，主塔才会轮换）；支援塔各扣 `PowerCostPerHit × 0.5 × (1 − 官方 2 组电费折扣)`，直调 `PowerManager.ConsumeStoredPower` + `TowerDeviceComponent.RecordFireConsumption(CombatClockSeconds, 电费)`（战斗面板统计）；④ 置主目标捕获窗口（原方法执行期间第一次 `Zombie.TakeHpDamage` 的丧尸即主目标，`PrismHitCapturePatch`；**`aliveIds` 是全场存活清单不是受击目标**，首版取 `aliveIds[0]` 实机把光束 / 光波 / 扩散画到了远处丧尸身上，2026-12-02 修正；未捕获 = 闪避 / 无命中，本发不扩散不显示）；⑤ 最后两句临时写 `AttackRangeSqr = Range(N)²`、`Attack = Round(40×(1+1.5N))`（AwayFromZero）。N=0 的发不碰计时器、不写射程。没有独立的支援锁定（首版的锁定表 + −0.1 s 余量已删）。
- postfix（原方法正常返回）：N≥2 时对命中点 2 格内、同层、非主目标的丧尸各调一次 `Zombie.TakeHpDamage(Round(合束攻击力×(30%+5%N)))`（N=2 时 40%、N=8 时 70%；固定值、不过护甲、不含天赋——作者 2026-12-03 定），发 `PrismFired`（载荷 `PrismFireEvent`，回收对象，处理器当帧拷贝）。扩散命中的表现同步：扣血后直调 `TowerDefenseShowManager.OnDeviceFired(设备 showId, 丧尸 showId, 受击后 HP/MaxHP)`——它是官方 `FireDevice` 每次扣血后所发 35004 通知的唯一处理者，血条 / 受击反馈 / 音效都靠它，而 `Zombie.TakeHpDamage` 自身只改 HP 字段（首版只扣血，圈内丧尸血条不动，实机「扩散没生效」）。不走 `NotifyGlobal<long,long,float>`：interop 泛型调用与 2026-12-02 夜的全局音量事故时间吻合，不再用。
- 命中音效 `PrismHitSoundPatch`（`TowerDefenseShowManager.PlayStrikeFx` postfix）：官方命中音按设备 ID 只认尖刺 / 电网 / 电锯，mod ID 走默认分支静默；光棱塔命中后调官方 `PlayDeviceHitSfx(电网)` 复用其选音 / 节流 / 音量（游戏音频库无光束类音效，取电网命中音）。v1.3.3 起暂不编译：游戏 12-16 更新给 `PlayDeviceHitSfx` 加了必填参数，待适配，期间命中无声。
- `Attack` / `AttackRangeSqr` 还原双落点：postfix 在扩散 / 事件之前幂等还原并清 `_pending`（正常路径）；finalizer 兜底（任何路径都跑，含原方法抛异常——Harmony 此时只跑 finalizer；本 mod 此前无 finalizer 先例，IL2CPP 运行时未实证，不把还原只押在它身上）。prefix 首行 `if (_pending) return true` 防上一发未还原或嵌套调用覆盖 `_baseAttack`。实机对账：`fire N=1 atk 40→100` 的下一行 base 必须回到 40。
- 官方计时器实证（11-19 build `TickDevices` 0x2910270；2026-12-03 反汇编更正）：设备每 0.25 s 巡检一次，`AttackTimerSeconds`(+0x7C) 是**自上次开火起已过秒数**——每轮 `[rbx+7C] += dt`，够 `CurrentIntervalSeconds`（`RerollAttackInterval` 0x30CB2B0 = 配置间隔 × `RandomFloat(0.8, 1.2)` × (1 − 天赋)，只写 +0x80）就减掉阈值、重掷、`FireDevice`，最多 4 发追帧；**调用前不看有没有目标**；电网供电时阈值 = 间隔，备用电时 ×2。所以「下一次开火提前到 间隔×(1−c)」= 把计时器预置成 间隔×c。（旧文「`[rbx+7C]-=dt`」方向记反，「被跳过的塔丢一整发」的结论不变。）

**特效**（`FxShared/PrismFxGeo / PrismFxRig / PrismFxPainter`，离线自测 `EGPrismSelfTest` 共用同一份源码：几何断言 + 标定相机 28 帧 + `prism_review.py` 与原版并排审核图）：待机镜组旋转（节点经 `Finalize` 归入 `State01`，按名递归找，`Transform.Find` 实机落空）+ 能量柱辉光 / 镜面辉光片 additive 透明度呼吸（周期 2 s，警戒幅度 +50%；暗玻璃上只改反照率看不出变化，实机修正）+ 玻璃材质 `_BaseColor` 亮度在 [0.8,1.0] 同步呼吸（LDR 下不能超 1）；开火 0.5 s = 充能 0.08（竖直细光束自底座升到出射点 + 塔顶闪白）→ 主光束 0.27（三层直线 8%/4%/1.5% 塔高、宽度 ×(1+0.15N)、屏幕最小 8/4/2 px；支援光束由主塔统一画；命中闪白 ZTest Always 盖在躯干上）→ 收束 0.15；N≥2 时贴地冲击光波（0.35 s 外缘半径 0.2→2 格 = 判定半径，亮环贴外缘；自测断言终态世界半径 = 判定半径）+ 散射光束（宽=核心 30%，0.12 s）；开火时镜组锁角。网格对象一次性创建、每帧原地重填（线圈版每帧 new Mesh）。

**六件事**：`PrismTower.Def` 登记进 `ModDevices`（`BiteByAll`；图标落盘 / 被咬 / 修理规则 / 失联模型自愈自动覆盖）；表注入成功当拍即 `PrismTowerModel.Arm()`（不等下一 tick）、`DeviceModel.Finalize`（罩体 2.0×4.2×2.0 局部）、`TowerModelSupply.SupplyCore` 分流、`PrismTowerModel` 含退菜单后资源回收自愈（同线圈）。不进经验名单，不注册悬停 buff 来源。悬停名字与 Alt 选中由 `ModDeviceHover`（`Furniture.CanShowOnHit` postfix）放行：官方只在「配置行绑定了家具事件 / 剧情激活 / 操作按钮非空」时才显示，mod 设备没有事件，光棱塔满血时唯一常驻按钮是「移植藤蔓」，装上后按钮消失即永不显示（实机根因，2026-12-03；箭塔 / 线圈装藤蔓同病）。

**实机验证（2026-12-03，作者确认）**：装藤蔓后悬浮名字与耐久条恢复；合束 N=6 满编、主塔轮换；射程 9 生效（命中在 7.5~8 格）；扩散扣血 `diffusion dmg=160 … hp 1170→1010`；命中音效。六件事中修理 / 被咬 / 搬动拆除未逐项回报，无异常报告。离线：单测 222/222（拆分前囤鼠桃园全量计数；本仓现为 95）、编译 0 错误、离线自测 PASS、线圈自测回归 PASS。
  上列为当日**旧锁定版**（射程 9 直连 + 支援锁定）的结果；同日随后按作者决议改为接力支援网 + 单一计时器（见上）。**新模型实机（2026-12-03 22:24，7 塔对尸潮）**：trace 实证 `fire … N=6 atk 40→400 rng=10.5 supCost=20×6`，12 发间隔 1.03 / 1.28 s（名义 1.8 s × 0.7 = 1.26 s 落在 0.25 s 巡检档上；旧版约 1.45 s），扩散 `dmg=240`（= 400 × 60%），全程无 `idle`、无 `prefix:` / `spend:` 告警。**没验到的**：主塔轮换与接力光束——该场其余 6 塔耐久不足、随后断电，自己开不了火，12 发全由同一座塔当主塔（作者确认是塔的状态，不是机制）。自证行：`[Prism] fire … N=<n> atk 40→<合束> rng=<射程> supCost=<每座电费>×<n> sup=[…]`、`[Prism] idle …`（射程内无丧尸、不当主塔）。

### 2.3 入口、巡检与被全部僵尸咬（拆分后本仓的接线；机制文字取自囤鼠桃园同名代码的注释与拆分方案 §6.3）

**入口 `RedAlertTowersPlugin.Load()`**：① `Log`；`DefenseHost.Trace = Trace`、`DefenseHost.SlotKey = () => WorldGeneration.Key`（必须最先，公共代码靠它们落 trace、判定换档）② 绑定 `General.Enabled` ③ `ModDevices.Register(TeslaCoil.Def)` / `ModDevices.Register(PrismTower.Def)`（都是 `biteByAll: true`；不注入 `BaseCfgOf` / `ExtraDevices` 钩子）④ Harmony 逐类挂载、逐类异常隔离（`Assembly.GetTypes()` 扫带 `[HarmonyPatch]` 的类，嵌套补丁类也算）⑤ 建两个 ticker ⑥ `DeviceHoverContent.Register(CoilLink.HoverBuffs)` ⑦ `WelcomeTip.Install(Log)`。

**世界代数 `WorldGeneration`**：= 战斗世界从无到有的次数（主菜单进档即加一）。`RaTicker.Update()` 每帧读一次 `BaseSingleton<BattleLogicWorld>.IsInstanceCreated`，从假变真时代数加一；`Key = "world#" + 代数`。不读 `GameSaveManager.GetLastPlayFileName`——该接口保存后会返回新档名，轮询它会把每次保存误判成换档。

**`RaTicker`（2 秒主巡检）**：第一句是换档检测（只读，每帧都跑）；累计满 2 秒且总开关开时依次执行，每步各自 try/catch 落 trace：`DeviceBiteRule.OnStep()` → `DeviceRepairRule.OnStep()` → `coilGreen = TeslaCoil.TryInjectFast()` → `CoilLink.OnStep()`（**必须在 `TeslaCoil` 之后**，行注入先于档位写入）→ `prismGreen = PrismTower.TryInjectFast()` → `NuclearReactor.TryInjectFast()`（核电站五表注入，拆分后加，排在最后）→ 线圈与光棱塔两者都为 true 时 `DeviceModelHeal.HealModellessDevices()`（表注入全绿后才自愈：表没注入好就重建会白白耗掉每台 3 次的尝试机会；核电站不参与这个判定——它不登记进 `ModDevices`，见 §2.4）。两座塔与核电站的表注入入口自身不读总开关，门在 ticker 上。

**`RaFastTicker`（0.25 秒快注入）**：race 实证（囤鼠桃园两场 live trace，2026-10-31）——存档家具实例化可先于表注入落地，输掉竞态的会话里设备以「无模型」态出生。只跑表注入快路（两座塔的 `TryInjectFast`），同一轮两者都全绿即退役（`SetActive(false)` + `[RA] fast-inject armed→retired`），此后零开销常驻；2 秒主巡检的哨兵重放职责不受影响。门=总开关。

**被全部僵尸咬 `DeviceBiteRule`**：官方僵尸咬塔设备的伤害不走 `Config_TowerDevice`，走 GlobalSetting 表 "TowerZombieAttackDevice" 行的 Params3 串（`TowerCombatManager.ParseAttackRules`：`Z:dev:dmg` 分号串 → `attackRuleTable[(Z<<32)|dev]=dmg` + `attackableDeviceIds.Add(dev)`；`GetDeviceBiteDamage` 查表 miss = 0 伤）。2026-11-29 复核（trace 反推 + 反汇编现行版）：官方串实为 2 条——爬行者 9109 / 重甲爬行者 9110 咬电锯 36004，每口 1 伤。设备分两类：阻挡型（`AttackPriority`>0：沙包/尖刺/电网）任何僵尸都能咬，表 miss 时按僵尸 AttackValue 兜底；可穿行型（电锯/箭塔/线圈/光棱塔）只有表内点名的僵尸会咬、无兜底——故仅「参照值补表」= 只有爬行者咬且每口 1 点。`Def.BiteByAll=true` 的设备（磁暴线圈、光棱塔）对 `Config_TowerZombieType` 全部僵尸类型登记「可咬」标记——类型清单每次从游戏表实读、不写死，游戏更新新增僵尸类型时自动纳入；表值恒 1 仅作「可咬」标记（补丁失效也退化为每口 1 伤而非 0 伤）。实际咬伤时 `DeviceBiteDamagePatch` 在 `ApplyZombieBite` 内把表值置 0，官方随即走自己的 AttackValue 兜底（与阻挡型同一条路）——伤害计算与扣耐久全程在官方 TakeDamage，mod 不算伤害。登记每 2 秒复核：官方中途重建配置表（切语言/重试）后自动重放；同一会话累计追加超过 10 次即停手（连续超限 = 登记未保留，不再刷）。

### 2.4 核电站：接入官方发电机家族 + 换皮（2026-12-07～12-08 实现，Task 1-9；12-09 实机修复、模型换成作者的 3D 模型）

Spec：`docs/superpowers/specs/2026-12-07-nuclear-reactor-design.md`；决策记录 `docs/adr/0003-nuclear-reactor-rides-on-official-generator.md`（怎么接入游戏）、`docs/adr/0004-zombie-meat-as-private-fuel.md`（燃料怎么做）。**本节地址为 gamekb `2026-12-05_27111138` 的 RVA**，不是 §2.1 / §2.2 的 11-26 实机地址。家具 / 包裹 / 配方 / 电气行同为 99008（ResName `P_NuclearReactor`，制造 Lv5 解锁）。

**数值**（单源 `NuclearFuelMath`，注入与 P1～P4 都读它）：发电 1600 / 10 游戏分钟（= 10 台超大型燃油发电机）、储电 20000（= 2.5 台超大型储电装置）、耗料 160 辐射值 / 10 游戏分钟、8 个燃料槽。燃料只收腐肉条 26008 / 腐肉块 26009 / 腐肉排 26010，辐射值 8000 / 24000 / 72000（满功率各烧 50 / 150 / 450 拍 ≈ 8.3 / 25 / 75 游戏小时，总发电 80000 / 240000 / 720000；满仓 8 块腐肉排连烧 25 个游戏日）；每 1 辐射值发 10 电，是官方最省的燃油发电机（0.145）的 69 倍。配方「核电站包裹」= 核心芯片 ×3 + 集成电路 ×12 + 电线 ×6 + 钢化玻璃 ×6（制作 150、发现经验 150、防御经验 40），包裹 3×3、30000，拆除返还 集成电路 ×4 + 电线 ×4 + 钢化玻璃 ×2。调参只改 `NuclearFuelMath` 的发电 / 耗料 / 辐射值表三样，互相独立。

**接入方式【ADR-0003】**：登记为官方「发电机」类型（`ElectricalType` 3）的家电，带一行自己的 `Config_FurnitureElectrical`（本 mod 首次注入这张表）。官方代码零改写——结算、存档、自动开启、提醒、面板行全部由官方完成；mod 只做七类事（下文）。七个补丁里五个有早退——加料入口、页面准入、背包后缀、储电后缀、读档前缀——进门先判「不是核电站 / 不是核电站页面就原样返回」（储电后缀要先数一遍座数，为 0 即返回）；另两个没有早退：记当前页面目标的 `RA_Open` 前缀对任何发电机页面都只读两个属性记进静态标记（不拦原方法、不碰官方数据），页面文案的 `GetMsg` 前缀按「当前页面 + 标题现值」判定——核电站页面才覆盖文案，非核电站页面只在标题残留核电站文案时调一次官方 `InitLocalText()` 复位，其余什么都不做。

**官方供电机制**（反汇编实证，spec §3）：

1. **电气类型与电气行**：`Config_Furniture` 用 `IsElectrical` / `ElectricalType` / `ElectricalFurnitureID`（指向 `Config_FurnitureElectrical` 的一行）把家具接进供电系统。`ElectricalType`：Default 0 / Consumer 1 / Solar 2 / Generator 3 / ManualPower 4 / Battery 5 / BioGenerator 6（实为老鼠笼）/ FuelHeater 7。电气行字段：ID 0x10、ElectricalType 0x14、BasePower 0x18、FuelCost 0x1C、FuelSlotCount 0x20、FuelRate 0x24、InjectPower 0x28、Capacity 0x2C、AllowedRooms 0x30；`FuelCost` 该版没有任何读取点，是摆设字段。**新增枚举值「核能」走不通**：取值写死在官方原生代码的比较指令里，加不了。
2. **燃料组件的一生**：`Furniture.Initialize`（0x3167AA0，片段 0x3168116～0x31681B4）在家具的 `ElectricalFurnitureID > 0` 且电气行存在时，给类型 3 / 7 的家具加 `GeneratorFuelComponent` 并调 `OnInit`（0x30EE1F0：读 `FuelSlotCount → BaseFuelSlots`、`FuelRate`，自动开启默认关、阈值 0.3）——**不需要 mod 做任何事**。槽数 `get_MaxFuelSlots`（0x30EE6A0）= `BaseFuelSlots + 天赋加成`（`GetFuelSlotBonus` 0x30EDBF0，即「扩容改装」）。槽 `GeneratorFuelSlot`：ConfigId 0x10、Count 0x14、**BurnValue 0x18（每件的燃值）**、BurnProgress 0x1C（0～1 的消耗比例）、Item 0x20（放进时的物品快照）。`AddFuel(configId, count, burnValue, snapshot)`（0x30ED940）槽满返回 false，否则新建一槽并**原样存下传入的燃值——方法内没有任何校验**，校验在调用方；全游戏只有 `Furniture.OnFuelGeneratorFuelAdd` 与 `Furniture.OnHeaterFuelAdd` 两个调用方。扣料 `ConsumeFuel`（0x30EDA40）从第一槽起逐槽扣，某槽剩余 = `(1 − BurnProgress) × Count × BurnValue`；可用时长 `GetRemainingGameSeconds`（0x30EDC90）= `各槽剩余燃值之和 ÷ FuelRate × 600`（`GAME_SECONDS_PER_TICK` = 600，**1 拍 = 10 游戏分钟**）。组件实现 `IComponentSave`（`SaveGame` 0x30EE340 / `LoadGame` 0x30EDE90），槽里的燃值随存档走。**结论**：槽内存的就是「放进那一刻给的每件燃值」——核电站只要在加料那一刻把内部辐射值递给 `AddFuel`，之后的扣料、进度条、可用时长、存档读档全是官方原生逻辑，零自定义存档字段。
3. **加料的三个关口**：① 界面·拖放——`FuelGenerator.html` 的拖放拦截器（JS），看页面收到的 `burnable` 标记；② 界面·点击——`Reducer_Web_FuelGenerator.CheckFuelAdmission`（0x2C32350），拖放 / 右键 / 快速转移前的提示（「仅接受可燃物品」「燃料槽已满」），判 `Config_Item.Burnable`（偏移 0xC8）；③ 逻辑·入口——`Furniture.OnFuelGeneratorFuelAdd(Int64)`（0x3170830），**真正把物品放进槽里**，同样判 `Config_Item.Burnable`。`burnable` 标记的来源：`Reducer_Web_FuelGenerator.RefreshBagItems`（0x2C339F0）给每件背包物品建一条 `Data_Web_FuelGenerator_Item`，`Burnable`（0x70）= `Config_Item.Burnable`，`BurnValue`（0x78）= `CalcEffectiveBurnValue`（0x2C322F0）。`OnFuelGeneratorFuelAdd` 七步：取燃料组件 → 取物品数据与配置行 → `Burnable` 为假即返回 → 任务道具即返回 → 燃值 = `ItemValueDisplayHelper.GetEffectiveBurnValue`（0x27E99A0）→ `AddFuel(配置 ID, 1, 燃值, BuildFuelItemSnapshot() 0x31599C0)` → 成功则 `ItemManager.CostItem` 扣 1 件、再 `NotifyFuelGeneratorFuelUpdated()`（0x316B5F0）。页面动作 `RA_FuelAdd` 先过 `CheckFuelAdmission`，通过后向家具实例发通知 5001，家具收到后调 `OnFuelGeneratorFuelAdd`。**结论**：逻辑层只有一个入口；腐肉不可燃，官方路径永远拒绝——入口限制与辐射值表都落在 `OnFuelGeneratorFuelAdd` 这一个方法上，界面两处只影响「看起来能不能放」和提示文字【ADR-0004：腐肉的官方属性一个字节不动，它在别处仍是不可燃的诱饵】。
4. **结算**（每 10 游戏分钟一次：`OnTenMinuteUpdate` 0x2844890 → `SettlePower` 0x2846120）：① 储电容量 `CalculateCapacity`（0x283E590）遍历在家且通电的电气家具，**只有类型 5（蓄电池）的行把 `Capacity` 累加进去，发电机的 `Capacity` 被无视**；② 自动开启 `TryAutoStartGenerators`（0x28472E0）；③ 发电量 `CalculateGeneration`（0x283E9A0）：类型 3 且 `GeneratorStates[实例] == true` → 累加 `BasePower × 发电机效率天赋`；④ 用电量 `CalculateConsumption`（0x283E750）；⑤ 储电 = 上轮储电 + 发电 − 用电，上限为容量；⑥ 扣料 `ConsumeGeneratorFuel`（0x2840880）：开着的发电机有料则 `ConsumeFuel((1 − 省料天赋) × FuelRate)`，没料发「燃料耗尽」通知并关掉（储电已满另有一条关机分支）；⑦ 同步全屋用电设备的通电状态。面板上的两个数（`Furniture.BuildFuelGeneratorPanelData` 0x3159440）：发电量 = `BasePower × (1 + 发电机效率天赋)`，耗料 = `FuelRate`。停电恢复门槛（`GetRecoverThreshold` 0x2841DF0）= 用电量 × 固定倍率，与储电容量无关——核电站容量再大也不会抬高恢复门槛。
5. **界面**：WebView 页 `UI/FuelGenerator/FuelGenerator.html`（UIKey `FuelGenerator`），数据驱动、页面本身没有任何家具专属内容。文案全部由 C# 下发：`WebUI_FuelGenerator.InitLocalText`（0x2EE46E0）按当前语言把 27 个字段填进 `_LocalizationMsg`（VM 字段 0x70），**结尾还会把文案消息标成待发送并调 `OnMsgChange()`**；页面每次打开时框架调 `GetMsg(WebJsonTools, String)`（0x2EE43D0），把待发送的消息序列化后下发。打开路径：家具按钮 `FurnitureFunc` 1755「发电机面板」→ 动作 1935 → `LogicAdapter.OnBtOpenFuelGenerator` → `Ac_FuelGenerator_Open`（带 `TargetId / ElectricalFurnitureId / FurnitureName / MaxFuelSlots`）→ `Reducer_Web_FuelGenerator.RA_Open`（0x2C33050）；页面状态 `State_Web_FuelGenerator` 记着 `CurrentFurnitureId`（0x20）与 `ElectricalFurnitureId`（0x28）。电力面板 `PowerManager.CollectFacilitiesJson`（0x283EEF0）拼 `gen / bat / use` 三段 JSON，面板没有「发电类型」一栏，储电区只列蓄电池。
6. **会作用到核电站的官方天赋**（登记为发电机后自动生效，搭便车，不额外处理、写进玩家说明）：柴油匠人 Lv1～3 → 发电量 1600 → 1840 / 2080 / 2320；省油心得 → 耗料 160 → 136；扩容改装 Lv1～3 → 槽数 8 → 9 / 10 / 11；储能大师 → 总容量 +50%（含核电站的 20000）。
7. **终审补充证据**（2026-12-08 反汇编，同为 12-05 基线 RVA；下次核对直接用）：
   - 页面「需要蓄电池」的条件 = `PowerManager.TotalCapacity > 0`（`Furniture.BuildFuelGeneratorPanelData` 0x3159615 处），所以只有核电站、没有蓄电池的家也能开自动开启。
   - `Furniture.Initialize` 的唯一调用方是 `AgentManager.CreateFurniture`（0x3124B60）；它先查家具行，查不到走 0x3124DBC 打一条官方 `LogError` 后返回 null——关着总开关读档时核电站整件被跳过，不存在「有 ID 没有配置行」的家具。
   - 页面消息的顺序：`OnBtOpenFuelGenerator`（0x2A91D50）先派发动作再开页；`WebUILayer.SendMessageToPage`（0x2E33750，其中 0x2E33906 处）先 `FlushDirtyLists` 再取消息——所以 `RA_Open` 前缀写的标记一定先于页面读取。
   - 拆除路径不调 `RestoreFuelItemToBag`（`TryGetDemolishBlockTip` 只拦运行中的）：关机且带料时拆除，料槽里的腐肉不退回，官方发电机同款。

**七类事**（spec §7 的 P0–P6；七个新挂点与直调清单见 §6）：

1. **P0 五表注入**（`NuclearReactor.cs`）：`Config_FurnitureElectrical` 99008（Generator 3，1600 / 160 / 8；`Capacity` 20000 官方不读、由 P4 读它——单一数据源；`FuelCost` / `InjectPower` 填 0）、`Config_Furniture` 99008（逐字段照抄官方 42002「超大型燃油发电机」，`SlotType` 3、`FurnitureFunc` [1755]、`FsmName` 留空、`InCodex` false、`RemoveGet` [集成电路 ×4, 电线 ×4, 钢化玻璃 ×2]）、`Config_Item` 99008「核电站包裹」（`TargetFurnitureID` 99008、`UseAction` 100026004、`CanUsePeace` true——同官方家电包裹，和平期也能拆封）、`Config_ProductionList` 99008（`NoteCategory` 5＝工作台「电力能源」页签；6 是防御设施；`show_level` / `craft_level` 均为 5）、`Config_ProductionLv` Lv5（`Info_Local` 追加「\n新增：解锁 核电站」；解锁等级 2026-12-12 由防线 Lv4 改为制造 Lv5「工匠大师」）。结构照抄两座塔的 `EnsureTables`：幂等 + 哨兵重放 + `TryInjectFast()`；哨兵 = 五张表的键都在、配方行 `show_level` / `craft_level` 均为 5 且 Lv5 的 `Info_Local` 含「新增：解锁 核电站」，全绿当拍调 `NuclearReactorModel.Arm()`。入口在 `RaTicker`（§2.3），自身不读总开关。
2. **P1 加料入口换皮**（`NuclearFuelGate.cs`）：前缀挂 `Furniture.OnFuelGeneratorFuelAdd(Int64)`。家具配置 ID 不是 99008 → 一次整数比较即放行原方法（官方发电机零影响）；是核电站 → 走与原方法逐步等价的流程并返回 false 跳过原方法：燃料组件 → 物品数据 → 辐射值表准入并定燃值 → `AddFuel` → `ItemManager.CostItem` → `NotifyFuelGeneratorFuelUpdated`，只把「可燃判定 + 官方燃值」换成辐射值表。槽满时同样调 `NotifyFuelGeneratorFuelUpdated()`（官方在 `AddFuel` 返回 false 时也会通知页面重读面板数据）。原方法的「取配置行」与「任务道具判定」两步省略——已反汇编核实它们对三件腐肉都是空操作（腐肉类别 16，任务道具判定只认类别 22）。核电站分支主体包在 try/catch 里：加料成功、被拒、异常都返回 false，异常不漏进官方路径。
3. **P2 界面放行与背包标记**（`NuclearPageSkin.cs`）：前缀挂 `Reducer_Web_FuelGenerator.CheckFuelAdmission`——页面状态 `ElectricalFurnitureId` 不是 99008 即放行原方法；核电站页面复刻官方判定（`NuclearFuelMath.Admit`：不是腐肉先判拒，已用槽数达到上限再判满；上限取页面状态里的 `FuelSlotCount` **实际值，含天赋扩容**），拒绝时自己弹「仅接受腐肉 / 燃料槽已满」（`Ac_PopText_AddPopText.SendAction(string)`，中文字面量）并返回 false 跳过原方法；异常时返回 true 改跑官方判定（官方对腐肉按不可燃拒绝，安全）。后缀挂 `RefreshBagItems`——当前页面是核电站时按下标遍历背包，把每件的「可燃 / 燃值」换成「是否腐肉 / 辐射值（非腐肉为 0）」；官方调它的两处是 `RA_Open` 末尾（打开页面）与 `RA_RefreshBag`（页面开着时背包变了）。
4. **P3 当前页面是谁、页面文案**（同文件）：VM 是按页面键的单例——`WebUI_FuelGenerator` 全游戏只有一个实例，所有发电机共用一份文案。前缀挂 `Reducer_Web_FuelGenerator.RA_Open(Ac_FuelGenerator_Open, State_Web_FuelGenerator)`，读 `ac.ElectricalFurnitureId` 记进静态标记 `IsReactorPage`（`ac.TargetId` 一并记下）——**必须是前缀：`RA_Open` 内部就会调 `RefreshBagItems`，挂后缀来不及，首次打开时背包标记会漏掉**；页面开着时标记一直有效，每次打开新页面都先经过这里，所以不需要「关闭时清掉」的挂点。前缀挂 `WebUI_FuelGenerator.GetMsg(WebJsonTools, String)` 换文案，只看 `_LocalizationMsg.pageTitle` 现值一个字段：核电站页且标题不是「反应堆控制台」→ 覆盖 `NuclearPageTexts` 的 10 个字段并 `WaitForSend = true`；非核电站页且标题是「反应堆控制台」→ 调一次官方 `InitLocalText()` 复位（它自己会标发送）；其余什么都不做（稳态零开销——不能每次 `GetMsg` 都调 `InitLocalText()`，框架若逐帧轮询就反复重发）。按现值判断、不按「上次做过什么」判断，扛住框架切语言时自己重跑 `InitLocalText()`。10 个字段：`pageTitle`「反应堆控制台」（标题后官方会自动接家具名，成「反应堆控制台 · 核电站」）、`totalBurnLabel`「总辐射值」、`heatValueLabel`「辐射值」、`fuelSectionTitle`「燃料槽（拖入腐肉 / 点击退回）」、`fuelSlotEmpty`「反应堆 (空)」、`dragHint`、`warningFuelOnly`「仅接受腐肉」、`startBtnText` / `stopBtnText`「开启 / 关闭核电站」、`autoStartHint`「储电充满后自动关机，省料」；其余 17 个（发电量、耗料、可用、燃料槽已满、自动开启等）不改。家具按钮沿用官方 1755「发电机面板」。
5. **P4 储电**（`NuclearStorage.cs`）：后缀挂 `PowerManager.CalculateCapacity(List<Furniture>)`，数入参里的核电站座数，按电气行的 `Capacity` 累加到官方结果上。入参就是官方筛过的「在家且通电的电气家具」，核电站的计入条件与蓄电池完全一致；官方在它返回之后才乘「储能大师」倍率，核电站的容量自动享受；储电是全屋一个池子，核电站没有自己的电量状态。**选后缀**：一处补丁，恢复门槛、储能大师、自动开启全部自动对齐；登记成蓄电池类型再补发电，则发电、扣料、建组件都要补；在旁边生成隐藏蓄电池，占位、存档、拆除回收都是坑。代价：电力面板「储电」区不单列核电站一行（要拼接官方输出的 JSON 字符串，脆弱且只为了显示；面板按「蓄电池行容量 ÷ 原始总容量」给每块电池分摊，电池各行合计会小于池子总量），储电总数里有它的份额。
6. **P5 模型**（`NuclearReactorModel.cs`；走既有的 `LoadGameObject` ×3 后缀，`TowerModelSupply.SupplyCore` 按资源名 `P_NuclearReactor` 分流）：模型是作者生成的 RA2 核电站 3D 模型（GLB）。红警本体没有核电站的 3D 资产——RA2 的建筑是 2D SHP、只有单位有 VXL（`ra2.mix` 解包核实），网上也没有可用的免费模型；2026-12-01～12-09 期间自己做的三条路（按原版 SHP 逐像素取色的体素复刻、帧图集贴片、程序化建模）作者实机看过都否了，管线已删。现行管线：GLB 经 glTF Toolkit 减面到约 10 万面 → `_tools/nuclear_glb.py` 转成网格 + 贴图（左右手系转换、缩放到占地 3.0 m、落到地面 y = 0）→ `EGNuclearReactorGlb.BuildBundle` 打成 bundle `redalert_nuclear_reactor`（内嵌进 dll，做法同两座塔；7,314,927 字节）。prefab `NuclearReactorGlb`：根 → `Model`（MeshFilter + MeshRenderer，单网格 122,990 顶点 / 91,188 面；贴图：底色 4096，法线导入时缩到 1024，金属度 / 粗糙度 512）。**按米建模，供货不再缩放**（`InstallScale` 1）：占地 3.00 × 2.71 m、高 1.06 m。**朝向烘在网格顶点里，不落在模型根上**：根的位置与朝向由官方 `AgentModel.OnInit(…, position, rotation, …)` 按家具位姿设定，供货时设在根上的角度会被覆盖（2026-12-08 实机两次：根上设 30° 与 210°，进游戏是同一个背面）。**材质**是专用着色器 `EG/StudioLit`（`_tools/EGAssets/Assets/Shaders/EG_StudioLit.shader`）：主光方向与强度烘在材质里、不取场景的灯；金属面（模型自带的金属度贴图，弯管等约 12% 的面）底色压暗偏蓝并加主光高光；环境光另乘一个取自场景环境光（`ShadeSH9`）的系数，有下限（`_AmbFloor` 0.5）——场景明暗只影响整体亮度。主 Pass 不带 LightMode 标签，URP 按 SRPDefaultUnlit 渲染（同 `EG/UnlitOpaque`，这条路实机验证过）；另有 DepthOnly 与 ShadowCaster 两个 Pass。不用 URP Lit 的原因：同一份模型绑 URP Lit 实机发灰、金属弯管被画成灰蓝（2026-12-09 实机对照）；模型预览是摄影棚灯光，按场景光照画不出那个样子。**根契约** `FinalizeRoot(inst)` = `DeviceModel.Finalize(inst, ReactorShape, "nuclear")`，与两座塔同一套：罩体 `BoxCollider`、`ShowState`、`ModelAnimator`、`HeadBar` / `CenterPoint` 锚点、`NavMeshObstacle`、全链 Furniture 层；`ReactorShape` 按模型包围盒取整（罩体 3.0 × 1.25 × 3.0 m、中心 (0, 0.62, 0)）。官方家电模型根的结构与之一致（实机 `P_ElectricalTransformer`：`Transform, BoxCollider, NavMeshObstacle, ModelAnimator, ShowState, FurnitureDyePalette`，层 14，子节点 `Mesh / HeadBar / CenterPoint / FX_Run`）；首版只加了 `BoxCollider`、全链在 0 号层，实机点不选——补齐后 2026-12-09 实机已能选中、打开页面、加料。退菜单后资源回收自愈同两座塔；`Supply` 读总开关（同两座塔）。核电站不带待机特效：早期体素模型配的堆芯辉光随体素管线一起撤掉，现行构建里没有特效组件。
7. **P6 读档竞态兜底**（`NuclearReactor.InitPrefix`）：前缀挂 `Furniture.Initialize(Int32, Int32, Int32, Int32, Int32, Vector3)`。两座塔输掉竞态只是「出生时没模型」（§2.3 快注入），对核电站更严重——燃料组件只在 `Furniture.Initialize` 当时电气行已存在才会创建（上文第 2 点），而发电量只看开关、不看有没有燃料组件，输掉竞态的核电站是个空壳：加不进料，开机下一拍被关并提示燃料耗尽，槽里的腐肉读档读不回来。前缀四步：第一个参数 `configId` 不是 99008 → 一次整数比较即返回 true；**读总开关**，关着 → 立即返回 true，不补表（存档里已有的核电站与两座塔一样失去配置行，等同卸载）；是核电站且开关开着 → 同步调 `TryInjectFast()`（幂等，表已在就什么都不做），注入成功当拍已调 `Arm()`，模型也照常拿到；返回 true，官方初始化在电气行已就位的前提下自己建组件、取模型。**选前缀不选后缀**：后缀只能事后手工补建组件，等于重写官方建组件的两步；前缀让官方代码自己走一遍，组件、模型都不会漏。主体包在 try/catch 里：任何情况都返回 true，异常落 trace、绝不拦掉官方初始化（它挂在读档必经路径上）。

**接线**：`RaTicker` 在光棱塔之后多一步 `NuclearReactor.TryInjectFast()`（§2.3）；`RaFastTicker` 不动（读档竞态由 P6 在家具初始化当时就地解决，不需要快注入）；**不**登记进 `ModDevices`（那是塔设备登记表，会把家具拖进被咬规则、修理规则），图标落盘单独复用 `ModDevices.EnsureIcon`；不进悬停 buff 来源；`DeviceModelHeal` 只管登记过的塔设备，核电站不需要（P6 前缀让模型也照常拿到）。cfg 不新增键。

**开关**：不设开关、常开，只受总开关约束（同两座塔）。总开关的门在 ticker、P6 前缀与模型供应上；P1～P4 的补丁不读总开关（§4 例外清单 ⑤～⑦）——它们只在核电站 / 核电站页面上才动手。

**取舍**（spec §8）：全自定义（自写燃料组件、结算巡检、`InjectPower` 注电、克隆页面）与官方供电两套账，面板解释不了来电，停电恢复、满电关机、缺料提醒都要重写，还要自定义存档；克隆一份 `NuclearReactor.html` 由 mod 下发要接管 UIKey 与加载路径，官方每改一次页面都要同步——复用官方页、只换下发的数据与文案，零 HTML / JS 改动。被摧毁 / 核爆不做（家电不显示耐久、不在丧尸的攻击名单里，没有「被摧毁」这条路）。多座核电站允许，每座有自己的燃料与开关，容量累加。

**实机验证**：待作者验证（清单与 trace 自证行见 §7）。

## 3. 代码结构

设备各自的文件沿用原名；除入口外，拆分时从囤鼠桃园剥出来的三个文件与拆分后新增的七个核电站文件都标「新」（见「来源」列）。

| 文件 | 职责 | 来源 |
|---|---|---|
| `RedAlertTowersPlugin.cs` | 入口：`General.Enabled` 绑定、`DefenseHost` 注入（Trace / SlotKey）、`ModDevices` 登记、Harmony 逐类挂载、建双 ticker、悬停来源注册、署名气泡；同文件 `WorldGeneration`（世界代数 = 换档检测）、`RaTicker`（2s 主巡检；拆分后末尾多一步核电站表注入）、`RaFastTicker`（0.25s 快注入，全绿即退役） | 新（形态照抄囤鼠桃园入口的 ticker） |
| `TeslaCoil.cs` | 磁暴线圈：99006 四表注入 + 防线 Lv4 解锁登记（幂等+哨兵重放）；`TryInjectFast()` 返回表注入是否全绿 | 原样迁入 |
| `TeslaCoilModel.cs` | 线圈 bundle prefab 供应、按节点名绑 URP Lit、根契约、挂特效、退菜单后资源自愈；`EnsureBundleFile`（内嵌模型包解压到 `BepInEx\plugins\RedAlertTowers\assets\` 再 `LoadFromFile`；光棱塔按拆分方案 §6.5 沿用同做法）；`FindLit` / `CloneLit`（两座塔共用的材质模板：场景内第一个 URP Lit 材质，克隆件抹掉自发光 / 细节贴图、底图 UV 归一，金属 / 高光贴图照旧继承，§2.2「材质模板洗净」） | 原样迁入 |
| `TeslaCoilFx.cs` | 线圈特效组件：待机贴环电弧 / 警戒 / 订阅 `CoilFirePipeline.CoilFired`（与伤害同帧）放电 | 原样迁入 |
| `CoilLinkMath.cs` | 联动增伤纯数值内核：在场台数→档位→倍率/含 buff 攻击力（零游戏依赖，单测直测 28 项） | 原样迁入 |
| `CoilLink.cs` | 联动增伤运行时：2s 巡检、`AppliedTier` 档位状态、写配置行、调官方 `OnInit` 重读、行/组件漂移核对、收敛熔断、trace；联动悬停内容来源 `HoverBuffs` | 原样迁入 |
| `CoilFirePipeline.cs` | 线圈开火管线：`FireDevice` 前缀/后缀维护开火窗口并发 `CoilFired` 事件；`Zombie.TakeHpDamage` 前缀记录实际受击丧尸；`PowerManager.ConsumeStoredPower` / `TowerDeviceComponent.RecordFireConsumption` 前缀（每次开火只扣一笔电） | 新（原在囤鼠桃园经验运行时 `DeviceXpRuntime.cs`） |
| `DeviceHoverContent.cs` | 悬停内容来源注册表：`Register(Provider)` / `IsCandidate` / `Build`（输入家具 → 若干 buff 条目，图标 + 等级） | 原样迁入 |
| `HoverIcons.cs` | 悬停 buff 图标：内嵌 PNG 首次取用解码成 Sprite（缺失/解码失败返回 null 并落 trace） | 原样迁入 |
| `DeviceHoverRow.cs` | buff 图标行的节点构建与排布：行/格子/图标节点、等级文本克隆、耐久条顶实测与居中、布局常量 | 原样迁入 |
| `DeviceHeadBarExt.cs` | 悬停弹窗扩展：`FurnitureHeadBar.ShowHp` / `OnLogicUpdate` 两处 postfix + 自有 buff 图标行（`RA_HoverBuff`，`Obj_Name` 子节点）的登记/刷新/清理 + 一次性布局取证 trace | 原样迁入 |
| `PrismTower.cs` | 光棱塔：99007 四表注入 + 防线 Lv4 解锁（幂等+哨兵重放）；`TryInjectFast()` 返回表注入是否全绿 | 原样迁入 |
| `PrismTowerModel.cs` | 光棱塔 bundle prefab 供应（由 `TowerModelSupply` 分流；模型包按拆分方案 §6.5 内嵌进 dll，做法同线圈）、按节点名绑 URP Lit、根契约、挂特效、退菜单后资源自愈 | 原样迁入 |
| `PrismTowerFx.cs` | 光棱塔特效组件（镜组旋转 / 呼吸 / 警戒扫描 / 订阅 PrismFired 画开火） | 原样迁入 |
| `PrismForward.cs` / `PrismFireEvent.cs` | 光棱塔支援网：FireDevice prefix/postfix/finalizer（接力选网、无目标跳过、合束写 Attack / AttackRangeSqr、支援塔扣电与冷却、扩散、事件） | 原样迁入 |
| `PrismForwardMath.cs` | 光棱塔纯数值内核：合束 / 扩散比例 / 射程 / 冷却 / 增粗 / 范围判定 / 接力选网（单测 60） | 原样迁入 |
| `PrismHitSound.cs` | 光棱塔命中音效：`TowerDefenseShowManager.PlayStrikeFx` postfix（v1.3.3 起暂不编译，待适配 12-16 游戏更新） | 原样迁入 |
| `NuclearReactor.cs` | 核电站：99008 五表注入（电气行 / 家具行 / 包裹 / 配方 + 制造 Lv5 解锁登记，幂等 + 哨兵重放；本 mod 首次注入 `Config_FurnitureElectrical`）；`TryInjectFast()` 返回表注入是否全绿；读档竞态前缀 `InitPrefix`（`Furniture.Initialize`，读总开关，主体 try/catch，任何情况放行官方初始化） | 新（核电站） |
| `NuclearFuelMath.cs` | 核电站纯数值内核：身份（ID / 资源名 / 三种腐肉）、电气定值（发电 / 耗料 / 槽数 / 储电）、辐射值表、加料准入 `Admit`（零游戏依赖，单测直测） | 新（核电站） |
| `NuclearPageTexts.cs` | 核电站页面文案表（10 个字段）与「当前该用哪套文案」的判定 `ActionFor`（零游戏依赖，单测直测） | 新（核电站） |
| `NuclearFuelGate.cs` | P1 加料入口：`Furniture.OnFuelGeneratorFuelAdd` 前缀（仅核电站走等价流程 + 辐射值表，其余放行）；`ComponentOf` 取家具上的燃料组件 | 新（核电站） |
| `NuclearPageSkin.cs` | P2 / P3 页面换皮：`RA_Open` 前缀记当前页面目标、`CheckFuelAdmission` 前缀放行、`RefreshBagItems` 后缀打背包标记、`GetMsg` 前缀切换文案 | 新（核电站） |
| `NuclearStorage.cs` | P4 储电：`PowerManager.CalculateCapacity` 后缀把核电站的容量累加进全屋容量 | 新（核电站） |
| `NuclearReactorModel.cs` | 核电站 bundle 供应（内嵌模型包，做法同两座塔；模型按米建模，供货不再缩放、不再转——朝向烘在网格里）、官方根契约 `FinalizeRoot`（`DeviceModel.Finalize`）、退菜单后资源自愈 | 新（核电站） |
| `DeviceBiteRule.cs` | 被全部僵尸咬：BiteByAll 设备对 `Config_TowerZombieType` 全部类型登记「可咬」标记（往「TowerZombieAttackDevice」.Params3 追加 `僵尸:设备:1`，每 2 秒幂等复核）；`ApplyZombieBite` 前缀/后缀维护「正在咬」窗口；`GetDeviceBiteDamage` 后缀（实际咬伤时表值置 0，官方走 AttackValue 兜底） | 新（原在囤鼠桃园经验运行时） |
| `TowerModelSupply.cs` | 模型供货：`BattleResource.LoadGameObject` 三个重载的 postfix，按资源名分发给 `TeslaCoilModel.Supply` / `PrismTowerModel.Supply` / `NuclearReactorModel.Supply`（核电站分支随核电站加），未接管时原样返回官方结果 | 新（原在囤鼠桃园 `ArrowTowerModel.cs`） |
| `FxShared/TeslaFx*.cs`、`FxShared/PrismFxGeo.cs` / `PrismFxRig.cs` / `PrismFxPainter.cs` | 特效共享源码：运行时与 Unity 离线自测共用同一份（命名空间保持 `SurvivalLog.ModShared`） | 原样迁入 |
| `DefenseShared/*.cs` | 公共部分（与囤鼠桃园逐字节相同）：`DefenseHost.cs`（宿主注入点）、`ModDevices.cs` / `ModDevices.Icons.cs`（设备登记表、图标落盘）、`DeviceModel.cs`（模型根契约）、`ModDeviceHover.cs`（悬停名字放行）、`DeviceRepairRule.cs`（修理算料表覆盖）、`DeviceModelHeal.cs`（失联模型自愈） | 同源副本 |
| `ModShared\WelcomeTip.cs`、`ModShared\BagTableRw.cs` | 中枢共享源码（csproj 链入；套件统一防盗署名、`BagTable.Cm()`） | 中枢镜像 |
| `SurvivalLog.RedAlertTowers.csproj` | 内嵌模型包与图标（核电站：`Resources\ra_nuclear_reactor.png`、bundle `redalert_nuclear_reactor`）；引用游戏互操作程序集 `R3`、`ObservableCollections`（页面状态里 `ReactiveProperty<T>` / `ObservableList<T>` 所在的程序集，游戏自带，不是第三方依赖）——两项均随核电站新增 | — |

单测 `SurvivalLog.RedAlertTowers.Tests`（116 项）：`CoilLinkMath`（28）、`PrismForwardMath`（60）、`NuclearFuelMath` + `NuclearPageTexts`（21，`NuclearFuelMathTests.cs`）按单文件链接；`DefenseShared/ModDevices.cs` 连同 `ModDevices.Tests.cs`（7）。

## 4. 配置项（BepInEx\config\com.local.survivallog.redalerttowers.cfg）

| 键 | 默认 | 说明 |
|---|---|---|
| `General.Enabled` | true | 总开关：false=全部功能还原官方（本局已生效的改动保留，重启后完全干净）。 |

三件设备（两座塔：注入 + 模型 + 特效；核电站：注入 + 模型）及其联动增伤、接力支援网不设开关、常开，只受总开关约束（作者决议「不要开关，装上即生效，不喜欢就卸载」）；核电站不新增 cfg 键。

已知例外（拆分前就如此，保持不改，均不读总开关）：① 线圈的「每次开火只扣一笔电」两个补丁（`CoilFirePipeline.CoilPowerCostPatch` / `CoilPowerRecordPatch`）；② 光棱塔命中音（`PrismHitSoundPatch`）；③ 被全部僵尸咬的兜底两个补丁（`DeviceBiteRule.BiteWindowPatch` / `DeviceBiteDamagePatch`）；④ 悬停名字放行（`DefenseShared\ModDeviceHover.cs`，只读显示）。它们只在场上存在线圈 / 光棱塔时才会触发：启动前关掉开关时表不注入、场上没有这两种设备，不会触发；局中关掉开关则本局内仍生效，重启后干净。

拆分后新增的例外（核电站，同样不读总开关）：⑤ 加料入口（`NuclearFuelGate.FuelAddPatch`）；⑥ 页面换皮的三个补丁——放行 `AdmissionPrefix`、背包标记 `BagPostfix`、文案切换 `TextsPrefix`（`NuclearPageSkin.cs`；同文件的 `OpenPrefix` 只记当前页面是谁）；⑦ 储电补丁（`NuclearStorage.CapacityPostfix`）。它们进门先判「是不是核电站 / 是不是核电站页面」，只在核电站上才动手：启动前关掉开关时表不注入、场上没有有效的核电站，不会触发；局中关掉开关则本局内仍生效，重启后干净。**读档竞态前缀 `NuclearReactor.InitPrefix` 读总开关**（§2.4 P6）：开关关着时不补表，存档里已有的核电站与两座塔一样失去配置行（等同卸载）。

同理，悬停 buff 行按裁定不判总开关（它是「已生效档位」的只读显示，见 §2.1「裁定与退化」）。

自证文件：`BepInEx\RedAlertTowers_trace.txt`（每行带时间戳，不依赖 LogOutput.log）。

## 5. 与囤鼠桃园的同装约定

两个 mod 各自独立：运行时零依赖、无加载顺序要求、卸载任一另一个照常。同装不冲突的逐项核对见拆分方案 §8.1，决策记录见 `docs/adr/0002-shared-defense-code-as-source-copies.md`。Harmony 层面：两个插件的 Harmony ID 不同，同一方法上的多个前缀 / 后缀由 Harmony 串联，这是它的常规用法；现有补丁都已设计为顺序无关，不挂顺序属性。

**三条纪律**（拆分方案 §8.2；日后加功能照此办）：

1. **各管各的**：设备 ID、图标文件名、UI 节点名、数据路径互不重叠。
2. **对官方共享表只做「判缺追加」**：读当前值 → 只补自己缺的 → 写回；不整体重写，不记「原值」后回写。
3. **补丁只放行、只追加，不抢写返回值**。

落在本仓：被咬规则（`DeviceBiteRule` 往「TowerZombieAttackDevice」追加线圈 / 光棱塔）与修理算料（`DefenseShared/DeviceRepairRule` 往「TowerDeviceRepairHpPerUnit」追加）都是读当前串 → 只补自己缺的 → 写回，两个 mod 的巡检在主线程串行，没有并发覆盖；悬停 buff 行的节点名用 `RA_` 前缀、只管自己的设备——囤鼠桃园日后要加悬停 buff，照第 1 条用自己的前缀，两行不会叠在同一个弹窗上。

**ID 段约定**【实现裁定】（拆分方案 §8.3）：

| 段 | 归属 |
|---|---|
| 99005 箭塔 | 囤鼠桃园 |
| 99112–99155（`99100 + typeIdx×10 + 等级`，typeIdx 1–5） | 囤鼠桃园的派生等级行 |
| 99006 起的 9900x / 990xx（99006 线圈、99007 光棱塔，新设施顺延） | 红警系列 |
| 99162 起（typeIdx 6、7…） | 预留给红警系列日后的派生等级行 |
| 992xx | 建议留给囤鼠桃园日后的自有设备（不占 9900x） |

**公共代码 `DefenseShared/`**：两个仓各带一份逐字节相同的副本，各自编译进自己的 dll（不设公共 dll，见 ADR-0002）。公共文件不引用任一 mod 的入口类：落 trace 与存档槽标识经 `DefenseHost` 在 `Load()` 注入，设备清单经 `ModDevices.Register` 登记。改动源是本仓，两边用 `diff -r` 验证同步；入套前不能放进 `ModShared/` 目录（该目录会被同步脚本整体镜像）。

## 6. 实证档案（改挂钩点/游戏更新时必查）

条目迁自囤鼠桃园 `DESIGN.md` §8 中属于两座塔的部分，RVA 原样；除注明外，地址为**实机 11-26 构建 RVA**。标「§8 未登记」的是本仓补丁类实际在挂、但囤鼠桃园 §8 没有登记的挂点（签名钉死见各类头）。核电站条目是拆分后新增的，地址为 gamekb `2026-12-05_27111138` 的 RVA（页首第二个基线）。

- **Harmony 挂钩点**（改挂必须同步 `suite/tools/gamekb/moddeps.json`，套件硬规则）：
  - 悬停 buff 行：postfix `FurnitureHeadBar::ShowHp(Int32,Int32,Boolean,Int32)`（0x3040070）；postfix `FurnitureHeadBar::OnLogicUpdate(Single)`（0x303BD10）
  - 光棱塔开火：prefix / postfix / finalizer `TowerCombatManager::FireDevice(Furniture,TowerDeviceComponent,IReadOnlyList<Int64>)`（同装时与囤鼠桃园的 `FireDevicePatch` 同方法，不挂顺序属性，顺序无关已论证，见 `PrismForward` 类头）；线圈开火窗口：同方法 prefix / postfix（`CoilFirePipeline.CoilFireDevicePatch`，同样不挂顺序属性，§8 未登记）
  - 线圈单笔耗电：prefix `PowerManager::ConsumeStoredPower(Single)`、`TowerDeviceComponent::RecordFireConsumption(Single,Single)`（`CoilPowerCostPatch` / `CoilPowerRecordPatch`；§8 未登记）
  - 实际受击捕获（只读）：prefix `Zombie::TakeHpDamage(Int32,Single)` ×2（`CoilHitCapturePatch` / `PrismHitCapturePatch`，各记各的状态互不依赖；第二参 ampScale 为游戏 12-16 更新新增，签名钉死，游戏更新后须核对；§8 未登记）
  - 光棱塔命中音：postfix `TowerDefenseShowManager::PlayStrikeFx`（`PrismHitSoundPatch`；§8 未登记）
  - 被全部僵尸咬：prefix / postfix `TowerCombatManager::ApplyZombieBite(Zombie)`（`BiteWindowPatch`；postfix 锚点 §8 已登记，本仓新增的只有 prefix，prefix §8 未登记；同装时与囤鼠桃园的 `ApplyZombieBitePatch`（尖刺反伤入账）同方法、互不依赖）；postfix `TowerCombatManager::GetDeviceBiteDamage(Int32,Int32)`（`DeviceBiteDamagePatch`；§8 未登记）
  - 模型供货：postfix `BattleResource::LoadGameObject` ×3 重载（1 / 3 / 5 参；`TowerModelSupply`。现行 RVA 见囤鼠桃园 `ArrowTowerModel` 类头 spike 结论；10-23 gamekb 的 0x2EE3910 已漂移）。核电站复用同三个后缀，12-05 基线（gamekb `2026-12-05_27111138`）的 RVA：三参重载（string, GameObject, bool）0x2FF4790、五参重载 0x2FF42A0、单参重载 0x2FF49D0（dump.cs:363388 起）
  - 悬停名字放行：postfix `Furniture::CanShowOnHit()`（11-19 版 0x313CD30；`DefenseShared/ModDeviceHover.cs`）
  - **核电站（7 个新挂点，RVA 为 gamekb `2026-12-05_27111138`，已登记进 moddeps.json；签名钉死见各类头，参数按位置绑定 `__N`）**：
    - 加料入口：prefix `Furniture::OnFuelGeneratorFuelAdd(Int64)`（0x3170830；`NuclearFuelGate.FuelAddPatch`）
    - 读档竞态兜底：prefix `Furniture::Initialize(Int32, Int32, Int32, Int32, Int32, Vector3)`（0x3167AA0；`NuclearReactor.InitPrefix`）
    - 页面放行：prefix `Reducer_Web_FuelGenerator::CheckFuelAdmission(Int64, State_Web_FuelGenerator, State_Data_Item)`（0x2C32350；`NuclearPageSkin.AdmissionPrefix`）
    - 背包标记：postfix `Reducer_Web_FuelGenerator::RefreshBagItems(List<Data_Item>, ObservableList<Data_Web_FuelGenerator_Item>)`（0x2C339F0；`NuclearPageSkin.BagPostfix`）
    - 记当前页面目标：prefix `Reducer_Web_FuelGenerator::RA_Open(Ac_FuelGenerator_Open, State_Web_FuelGenerator)`（0x2C33050；`NuclearPageSkin.OpenPrefix`）
    - 页面文案：prefix `WebUI_FuelGenerator::GetMsg(WebJsonTools, String)`（0x2EE43D0；`NuclearPageSkin.TextsPrefix`）
    - 储电容量：postfix `PowerManager::CalculateCapacity(List<Furniture>)`（0x283E590；`NuclearStorage.CapacityPostfix`）
    - 模型供货不设新挂点：复用上面的 `BattleResource::LoadGameObject` ×3 后缀，按资源名 `P_NuclearReactor` 分流到 `NuclearReactorModel.Supply`
    - 类型所在命名空间（moddeps.json 按全名登记）：`Furniture` / `PowerManager` 在 `GameCore.HotUpdate.Battle.Logic`，`Reducer_Web_FuelGenerator` / `WebUI_FuelGenerator` 在 `GameCore.HotUpdate.ReduxUI`
- **非挂点直调**：
  - `TowerDeviceComponent::OnInit(Int32)`（0x30CC820；官方公开方法，由 `CoilLink` 巡检直接调用重快照组件攻击力，不走 Harmony）
  - `Zombie::TakeHpDamage(Int32,Single)`（光棱塔扩散伤害直调，不挂不改）
  - `TowerCombatManager::TickDevices`（0x2910270，11-19 build）只读实证：计时器往上加、调 `FireDevice` 前不看目标；2026-12-03 起另直调 `TowerDeviceComponent::RerollAttackInterval()`、`PowerManager::ConsumeStoredPower(Single)`（static `GetPowerCostGroupRatio`）、`TowerDeviceComponent::RecordFireConsumption(Single,Single)`（支援塔的冷却与电费）
  - 光棱塔扩散的表现同步直调 `TowerDefenseShowManager::OnDeviceFired`、命中音直调 `TowerDefenseShowManager::PlayDeviceHitSfx`（§8 未登记，见 `PrismForward` / `PrismHitSound` 类头）
  - 失联模型自愈直调 `AgentModelManager::CreateFurnitureShow`（参数逐位考证见 `DefenseShared/DeviceModelHeal.cs` 类头，dump.cs 2026-10-23_26157732；§8 未登记）
  - 核电站（gamekb `2026-12-05_27111138` 的 RVA；全部官方公开方法，不走 Harmony）：加料等价流程里的 `GeneratorFuelComponent::AddFuel(Int32, Int32, Int32, ItemSave)`（0x30ED940——槽里存的燃值就是这里递进去的辐射值）、`Furniture::BuildFuelItemSnapshot(ItemData)`（0x31599C0，静态）、`ItemManager::GetItemData(Int64)`（0x27A4C00）、`ItemManager::CostItem(Int64, Int64, Int32, Boolean)`（0x279A280）、`Furniture::NotifyFuelGeneratorFuelUpdated()`（0x316B5F0，加料成功与槽满两个分支都调）；拒绝提示弹窗 `Ac_PopText_AddPopText::SendAction(String)`（0x2A80030）；页面文案从核电站切回官方时调一次 `WebUI_FuelGenerator::InitLocalText()`（0x2EE46E0）
- **数据注入（非挂点）**：GlobalSetting「TowerZombieAttackDevice」.Params3（追加 BiteByAll 设备的 `僵尸:设备:1`，`DeviceBiteRule`）；GlobalSetting「TowerDeviceRepairHpPerUnit」.Params3（追加本 mod 设备，`DefenseShared/DeviceRepairRule`）。配方回退 `ConfigManager::FindTowerDeviceRecipe`（0x2FE9200）的 postfix 属囤鼠桃园，本仓不挂。
- **配置表注入（非挂点，核电站）**：`Config_FurnitureElectrical` / `Config_Furniture` / `Config_Item` / `Config_ProductionList` 各一行 99008（`NuclearReactor.cs`，只加自己的行；访问器与字段见 moddeps.json）；`Config_ProductionLv` Lv5 的 `Info_Local` 追加「\n新增：解锁 核电站」。核电站不登记进 `ModDevices`，不进上面两条 GlobalSetting 追加。
- **计时器**：设备每 0.25 s 巡检一次；`RerollAttackInterval` 0x30CB2B0 = 配置间隔 × `RandomFloat(0.8, 1.2)` × (1 − 天赋)。详见 §2.2「官方计时器实证」与 `2026-12-03-defense-towers-design.md` §3。

## 7. 验证状态

见 `2026-12-03-defense-towers-design.md` §2.8；拆分后的实机结论待任务 12 回填。

**核电站（2026-12-08 实现；12-09 实机修复，模型换成作者的 3D 模型）**

- **离线**：单测 116/116（含 `NuclearFuelMath` / `NuclearPageTexts` 21 项）；主工程 Release 编译 0 警告 0 错误；bundle 已重打（`redalert_nuclear_reactor`，7,314,927 字节，内嵌进 dll 后 dll 约 11 MB）；套件 `modcompat_check.js` 对 gamekb `2026-12-05_27111138` 全绿（RED=0 WARN=0，7 个新挂点逐条 `[ok]`）。
- **实机（2026-12-09，作者）**：已修作者反馈的两处——① 工作台配方跑到「防御设施」页签：`Config_ProductionList.NoteCategory` 6 → 5；② 安装后点不选：模型根只有 `BoxCollider`、全链在 0 号层，补齐根契约（§2.4 P5）后实机 trace 证实已能选中、打开页面、加料。模型：首版体素复刻被否，贴片、程序化建模也被否，最终换成作者的 3D 模型 + 专用材质 `EG/StudioLit`。**现行构建（12-09 晚重打）作者还没进游戏看过**：模型的实际观感（颜色、明暗、地面投影）与下面清单的其余条目都待验证。清单见 `2026-12-07-nuclear-reactor-design.md` §11 的 19 条（1 制作与安装、2 打开面板、3 加料、4 腐肉与柴油互不串门、5 发电与扣料、6 可用时长、7 开关机、8 自动开启、9 储电、10 天赋、11 存档读档、12 回归、13 同装、14 卸载、15 读档竞态、16 总开关关着读档、17 页面切换后官方发电机页面的首帧文案、18 关机带料拆除时腐肉是否丢失、19 同装储物直达时右键腐肉快速转移），另加该文 §12 留给实测的一条：腐肉进槽后放几个游戏日会不会变成基础肥料（关机带料拆除不退料已进 §11 第 18 条——静态分析：不退回，官方发电机同款）。根契约已按 12-09 实机回传校正（§2.4 P5）。
- **要回传的 trace 行**（`BepInEx\RedAlertTowers_trace.txt`）：

| trace 行 | 何时出现 |
|---|---|
| `[Nuclear] tables injected 99008 elec=99008 gen=1600 rate=160 cap=20000 slots=8 + productionLv5 unlocked` | 五表注入成功，每会话一次 |
| `[RA] patches mounted=<成功数> failed=<失败数>` | 启动时一条（补丁挂载的正向自证）；预期 `mounted=22 failed=0` |
| `[Nuclear] add id=<家具实例> meat=<配置 ID> rad=<辐射值> slots=<已用>/<上限>` | 每次加料成功 |
| `[Nuclear] reject id=<家具实例> item=<配置 ID 或 ?> reason=not_meat`（或 `reason=full` / `no_component` / `no_item`） | 拒收：非腐肉 / 槽满；后两种属异常——家具上取不到燃料组件（「空壳」，此时 item 为 `?`）/ 取不到物品数据 |
| `[Nuclear] page skin target=<家具实例> elec=99008` | 每次打开核电站页面一条 |
| `[Nuclear] pre-init inject id=<实例>` | 只在读档竞态被前缀接住时出现 |
| `[Nuclear] capacity +<容量> x<座数> (total=<全屋容量>)` | 座数变化时一条，稳态不刷（全拆之后再装回同座数会再打一次）；`total=` 是乘「储能大师」倍率之前的值 |
| `[Nuclear] model supplied #<n> pos=… scale=…` | 前 3 次供货；`scale=` 应为 (1.00, 1.00, 1.00)（模型按米建模，不再缩放） |
| `[Nuclear] bundle loaded prefab=…` | 模型包加载成功 |
| `[Nuclear] contract: ShowState=ok ModelAnimator=ok(AnimatorPlayer=null) NavMeshObstacle=ok HeadBar/CenterPoint=ok` | 每会话一条：根契约补齐结果（出现 `fail:` 即缺件）；每次供货另有一条 `[Device] sweep: … on nuclear`，`layerFixed` 是改到 Furniture 层的节点数 |

- **不该出现的行**：`patch 挂载失败 <补丁类名>`（`FuelAddPatch` / `InitPrefix` / `OpenPrefix` / `AdmissionPrefix` / `BagPostfix` / `TextsPrefix` / `CapacityPostfix` 任一）；带异常信息的 `[Nuclear] Inject:` / `pre-init:` / `fuel-add:` / `page open:` / `page admission:` / `page bag:` / `page texts:` / `capacity:` / `supply:` / `load:` / `reload:` / `bundle missing` / `LoadFromFile null` / `prefab missing in bundle` / `root:` / `add slots:`、带 `fail:` 的 `[Nuclear] contract:`、`ticker Nuclear:`、`[Nuclear] sentinel: …`（表哨兵读取异常＝核电站不武装，每会话只打一条）、行尾为 `productionLv5 row missing` 的 `[Nuclear] tables injected`（五表已注入但制造 Lv5 那一行不存在）。
