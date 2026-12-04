# 拆分方案：红警系列防御设施独立成 mod（RedAlertTowers）

日期：2026-12-03 · 状态：**已批准（作者 2026-12-04）**，实施计划见 `docs/superpowers/plans/2026-12-04-split-red-alert-towers.md` · 源仓基线：EndlessGuard `fa908b4`
涉及仓库：`EndlessGuard`（瘦身）、`RedAlertTowers`（新建）、`suite`（仅挂点登记，见 §10）

> 标【作者决议】的是作者拍板的内容；标【实现裁定】的是替作者做的选择，可随时推翻。
> 配套决策记录：`docs/adr/0001-split-red-alert-towers-from-endlessguard.md`（为什么拆、怎么分）、`docs/adr/0002-shared-defense-code-as-source-copies.md`（公共功能怎么处理）。
> 本文只定设计，实施计划另出。文中行号以 `fa908b4` 为准。

## 1. 要做的事

把 EndlessGuard（囤鼠桃园）里的红警系列防御设施拆出来，独立成新 mod **RedAlertTowers（红警防线）**，放在独立仓库 `survivallog-mods/RedAlertTowers`，与 EndlessGuard 并列。两边都能单独安装、单独发版，同装不冲突。

**为什么拆**【作者决议 2026-12-03】：两个 mod 定位不同。红警系列后面会持续扩展红警设施；囤鼠桃园会持续扩展规划，也不排除做防御体系。放在一起越来越臃肿，两边演进互相牵制。

**范围**【作者决议 2026-12-03】：

- 迁出：磁暴线圈（99006）、光棱塔（99007），以及只为它们服务的东西——联动增伤、接力支援网、扩散、模型与特效、命中音、悬停 buff 图标行。
- 留下：箭塔（99005）和设备经验升级（沙包 / 尖刺 / 电网 / 电锯 / 箭塔）。线圈和光棱塔现在没有升级功能。
- 光棱塔模型包内嵌进 dll。
- 新项目独立于 EndlessGuard 目录，不放进当前项目。

## 2. 目标、非目标、反目标

**目标**

1. 新仓 `RedAlertTowers`：磁暴线圈、光棱塔的全部功能不依赖囤鼠桃园即可运行。
2. 囤鼠桃园瘦身后，保留的功能（沦陷防护、拾遗规划、设备经验升级、箭塔）行为与拆分前一致——设备 ID、派生等级行、账本路径与格式、cfg 键都不变。
3. 两个 mod 同装不冲突；任一单独安装都正常；卸载任一，另一个照常。
4. 已经摆下的磁暴线圈、已经买的包裹，装上新 mod 后原样可用。
5. 光棱塔模型包内嵌进 dll，发版只靠一个 dll 就完整。

**非目标**

- 不给线圈、光棱塔做经验升级。
- 不改任何机制、数值、特效表现、挂点签名——这是搬家，不是重做。
- 不把新 mod 登记进套件安装器、发版清单、ModCenter 名册（见 §10）。

**反目标（做成了也算失败）**

- 两个 mod 运行时互相依赖：公共 dll、必须按顺序加载、缺一个就报错。
- 搬家时顺手改了已经实机验证过的代码逻辑。
- 拆分后囤鼠桃园的设备掉级、换行，或箭塔行为变化。
- 玩家通过在线更新装了新版囤鼠桃园，却不知道还要装红警防线。

## 3. 现状（拆分所依据的事实）

1. **沦陷规划侧与防御侧代码零耦合**。`FallBlocker` / `FallRestorer` / `ScavengePlans` 与防御代码只共用入口类、`ModShared/BagTableRw.cs`、`ModShared/WelcomeTip.cs`。
2. **箭塔 / 经验 与 线圈 / 光棱塔 之间的真实耦合有五处**，这是拆分要动刀的地方：
   - **线圈开火管线写在经验运行时里**（`DeviceXpRuntime.cs`，经验留在囤鼠桃园）：`CoilFired` 事件（97 行）、开火窗口状态与收发（853–862、884–892、927–946）、`ZombieTakeHpDamagePatch`（973–996，窗口内记录实际受击丧尸）、`ConsumeStoredPowerPatch` 与 `RecordFireConsumptionPatch`（1002–1032，每次开火只扣一笔电）。`TeslaCoilFx` 订阅 `DeviceXpRuntime.CoilFired` 画链电。
   - **「被全部僵尸咬」规则（BiteByAll）也写在经验运行时里**：`EnsureBiteRuleCoverage` 的 BiteByAll 追加分支（290–296、302）、`BiteByAllMarker` 与 `TowerZombieTypeIds()`（345–355）、`TakeDamagePatch` 的留痕分支（804、819、825–837）、`ApplyZombieBitePatch.BitingZombie`（1044–1055）、`DeviceBiteDamagePatch`（1074–1089）。BiteByAll 设备只有线圈和光棱塔。
   - **模型供货的三个 `BattleResource.LoadGameObject` 后缀挂在箭塔模型里**（`ArrowTowerModel.cs` 204–243），`SupplyCore`（279 行起）按资源名分发给箭塔 / 线圈 / 光棱塔。
   - **设备总表 `ModDevices.All` 写死三项**（箭塔 / 线圈 / 光棱塔），被图标落盘、悬停放行、被咬规则、修理规则共用。
   - **失联模型自愈写在箭塔类里**（`ArrowTower.cs` 151–312 行，`HealModellessDevices` 及其助手）：按「经验名单或设备登记表」巡检，设备没有模型就调官方 `CreateFurnitureShow` 重建；由 `ArrowTower.OnStep` 在表注入全绿后调用（99 行）。它不是死代码——线圈表注入成功的那一拍并不武装模型（`TeslaCoil.cs` 49–56 行，武装要等下一拍），快 ticker 又在首次全绿时退役，所以注入后最长 2 秒内落地的线圈会以无模型状态出生，靠这段自愈救回。
3. **公共功能的实现方式都是「只管自己、只增不改」**，逐项结论见 §8.1。
4. **模型包**：线圈已内嵌（csproj `EmbeddedResource`，运行时 `EnsureBundleFile` 解压到 `BepInEx\plugins\EndlessGuard\assets\` 再 `LoadFromFile`）；光棱塔只从磁盘读（`PrismTowerModel.cs:109`），csproj 没有内嵌；`release.ps1` 只打包 dll。所以光棱塔照现状发版会没有模型。光棱塔尚未发版（CHANGELOG「未定号」节）。
5. **发版现状**：v1.8.0 已对外发布（GitHub Release 2026-12-02，COS 版本台账有 1.8.0），含箭塔与磁暴线圈；套件安装器仍钉 1.7.0（`suite/version.json` pins）。
6. **现存隐患**：`ModShared/TeslaFx*.cs`、`ModShared/PrismFx*.cs` 共 8 个文件只在本仓，不在中枢 `suite\ModShared`；`suite/tools/push_modshared.ps1` 用 `robocopy /MIR` 镜像，下次运行会把它们当多余文件删掉并提交推送。
7. **资产工程** `_tools/EGAssets`：Unity 工程；外部模型贴图约 117 MB 与 Library 约 1.4 GB 不入库，但在本机磁盘上。
8. **挂点登记**：`suite/tools/gamekb/moddeps.json` 的 EndlessGuard 条目含悬停、修理挂点（套件硬规则：改挂钩点必须同步）。

## 4. 方案对比

### 4.1 公共功能怎么在两个 mod 之间共用

| 方案 | 做法 | 代价 | 结论 |
|---|---|---|---|
| **A. 源码级复制（选定）** | 公共代码放一套同源文件 `DefenseShared/`，两个仓各带一份内容完全相同的副本，各自编译进自己的 dll | 两份副本要同步（靠 `diff` 验证与「改动源」约定）；公共文件不能直接引用各自入口类 | 运行时零依赖，沿用套件现有约定（`BagTableRw`、`WelcomeTip` 就是编译时链入、各编各的） |
| B. 公共 dll | 另出一个 `SurvivalLog.DefenseShared.dll`，两个 mod 都引用它 | 两个 mod 各自更新后对公共 dll 的版本要求会错位；加载顺序、「删 dll 即还原」、ModCenter 在线换 dll 都要多照顾一层；安装器要多装一个文件 | 否决 |
| C. 宿主-寄居 | 一个 mod 当宿主提供公共服务，另一个用反射软依赖它 | 装了寄居 mod 却没装宿主时功能残缺，违背「任一单独安装都正常」 | 否决 |

**同源文件放哪**【实现裁定】：拆分时放两个仓各自的 `DefenseShared/` 目录，改动源定为红警仓；等新 mod 入套时再收进中枢 `suite\ModShared`，走现有同步脚本（届时 `DefenseShared/` 目录撤销）。不现在就进中枢的原因：`push_modshared.ps1` 的推送名单就是套件安装器的 mod 名单，现在进中枢等于同时要做入套登记。

**不能放 `ModShared/` 目录**：该目录会被 `push_modshared.ps1` 整体镜像，中枢没有的文件会被删（现状第 6 条）。

### 4.2 新仓的 git 历史

| 方案 | 结论 |
|---|---|
| **全新历史（选定）** | 首个提交注明拆分来源（`拆分自 EndlessGuard@fa908b4`），完整历史留在 EndlessGuard 仓。先例：套件从 mod_stack 拆分时各仓首批提交均为 `sync from mod_stack @<sha>` |
| 用 `git filter-repo` 按路径保留历史 | 本机未装该工具；文件在历史上跨目录、多次改名，过滤结果不完整。否决 |

## 5. 文件去向总表

### 5.1 迁出到 RedAlertTowers

| 类别 | 内容 | 搬过去后 |
|---|---|---|
| 运行时（16 个） | `TeslaCoil.cs`、`TeslaCoilModel.cs`、`TeslaCoilFx.cs`、`CoilLink.cs`、`CoilLinkMath.cs`、`PrismTower.cs`、`PrismTowerModel.cs`、`PrismTowerFx.cs`、`PrismForward.cs`、`PrismForwardMath.cs`、`PrismFireEvent.cs`、`PrismHitSound.cs`、`DeviceHeadBarExt.cs`、`DeviceHoverContent.cs`、`DeviceHoverRow.cs`、`HoverIcons.cs` | 原样搬；命名空间、入口类引用、`EndlessGuardPlugin.*` 改到新入口；对经验内核的引用按 §6.4 去掉 |
| 特效共享源码（8 个） | `ModShared/TeslaFx*.cs`（Geo、Meshes、Rig、Painter、CoilArcs）、`ModShared/PrismFx*.cs`（Geo、Rig、Painter）——mod 运行时与 Unity 离线自测共用同一份 | 放 `FxShared/`；命名空间保持 `SurvivalLog.ModShared` 不动（Unity 工程自测脚本 `using` 的是它）；`selftest.ps1` 的源路径同步改 |
| 资源 | `Resources/eg_tesla_coil.png`、`eg_prism_tower.png`、`eg_buff_coil_link.png`；`_tools/EGAssets/BundleOutput/endlessguard_tesla`、`endlessguard_prism` | 文件名不改（理由见 §6.1） |
| 资产工程 | `_tools/EGAssets/` 整目录（含未入库的贴图、Library、`Assets/Shared`）、`_tools/fx_review.py`、`_tools/prism_review.py`；`.gitignore` 的 EGAssets 段 | **文件系统移动**，不是只拷 git 跟踪文件 |
| 单测 | `CoilLinkMathTests.cs`、`PrismForwardMathTests.cs` | 进新测试工程 |
| 文档 | specs：`2026-11-29-coil-link-damage-design`、`2026-12-01-prism-tower-design`（含 `assets/` 配图）、`2026-12-03-defense-towers-design`；plans：`2026-11-29-coil-link-damage`、`2026-12-01-prism-tower`；`DESIGN.md` §2.9、§2.10 | 每篇迁走的文档顶部加一行归属说明（2026-12-03 起归属 `SurvivalLog.RedAlertTowers`），正文不改 |

### 5.2 留在 EndlessGuard

| 类别 | 内容 |
|---|---|
| 沦陷规划 | `FallBlocker.cs`、`FallRestorer.cs`、`ScavengePlans.cs`、`scavenge_plans.json` |
| 经验与箭塔 | `DeviceXpMath.cs`、`DeviceXpStore.cs`、`DeviceXpRuntime.cs`（删线圈与 BiteByAll 分支，见 §7.2）、`DeviceXpHover.cs`、`ArrowTower.cs`（自愈段移出到公共文件，见 §7.3）、`ArrowTowerModel.cs`（去掉线圈 / 光棱塔分发）、`ArrowTowerFx.cs`、`ArrowTowerFxMath.cs`、`TowerTextures.cs`、`TowerModelDiag.cs`、`TowerSelDiag.cs` |
| 入口 | `EndlessGuardPlugin.cs`（去掉线圈 / 光棱塔接线，见 §7.1） |
| 资源与工具 | `Resources/eg_arrow_tower.png`、`_tools/make_icon.py`（通用图标裁切脚本，箭塔图标仍可能重出；红警仓需要时复制一份） |
| 单测 | `DeviceXpMathTests.cs`、`DeviceXpStoreTests.cs`、`ArrowTowerFxMathTests.cs` |
| 文档 | specs / plans 的 2026-10-30 两篇（防御升级 + 箭塔）；`ModShared/BagTableRw.cs`、`WelcomeTip.cs`、`README.md`（恢复为中枢镜像） |

### 5.3 公共代码（两边各一份、内容完全相同）：`DefenseShared/`

共 7 个源文件 + 1 个单测文件。

| 文件 | 职责 | 相对现状的改动 |
|---|---|---|
| `DefenseHost.cs`（新） | 宿主注入点 `internal static class DefenseHost`，公共代码向宿主要东西的唯一入口：`Action<string> Trace`（落自证文件）、`Func<string> SlotKey`（当前存档槽标识，自愈计数随换档清零）。两个都是 `Action` / `Func` 字段，由各 mod 在 `Load()` 最前面赋值 | 无 |
| `DeviceModel.cs` | 模型根契约（选取 / 拆除 / 搬动 / 耐久 / 修理 / 藤蔓的前提）：`Finalize` / `EnsureContract` / `Sweep` / `Shape` | 命名空间改 `SurvivalLog.DefenseShared`；4 处 trace 改走 `DefenseHost.Trace` |
| `ModDeviceHover.cs` | `Furniture.CanShowOnHit` 后缀：装藤蔓后自己的设备仍可悬浮、Alt 选中 | 同上（1 处 trace） |
| `ModDevices.cs` | 设备登记表（纯 BCL，不碰磁盘）：`Def`、`Register(Def)`、`All`、`IsModDevice`、`IsCandidate`、`BiteByAll`、钩子 `BaseCfgOf`（`Func<int,int>`，派生等级行归一，默认恒等）与 `ExtraDevices`（`Func<int,bool>`，登记表之外也要当成本 mod 设备的判定，默认空）、`Clear()`（测试用） | 去掉写死的三项，改由各 mod 在 `Load()` 里登记；`Def` 的图标内嵌资源名按程序集名推导。拆成纯逻辑文件是为了能被测试工程按单文件链接（套件既有做法） |
| `ModDevices.Icons.cs` | 登记表的图标落盘部分（`partial`）：`EnsureIcon(Def)`、`ReadEmbeddedIcon(string)` | 内容自 `ModDevices.cs` 原样移出；trace 改走 `DefenseHost.Trace` |
| `DeviceRepairRule.cs` | 修理算料表覆盖：本 mod 登记的设备追加进 GlobalSetting「TowerDeviceRepairHpPerUnit」 | 派生等级行部分与 `FindRecipePatch` 移出，见 5.4；`Parse` / `Fmt` 提为 `internal` 供囤鼠桃园的派生行部分复用 |
| `DeviceModelHeal.cs` | 失联模型自愈：`HealModellessDevices()`（原 `ArrowTower.cs` 151–312 行整段迁入，含尝试计数、放弃名单、三键试解、官方 `CreateFurnitureShow` 重建） | trace 改走 `DefenseHost.Trace`；候选设备改为 `ModDevices.IsCandidate`（登记表或 `ExtraDevices` 钩子）；换档判定改读 `DefenseHost.SlotKey`。**调用时机不变：由调用方在自己的表注入全绿之后调用**——表没注入好就重建会白白耗掉每台 3 次的尝试机会 |
| `ModDevices.Tests.cs`（新，单测） | 登记表的契约测试 `ModDevicesTests`，7 个用例：未登记不认、登记后认领、重复登记不重复加入、`BaseCfgOf` 折算派生行、`ExtraDevices` 扩展候选、`Clear` 复位钩子、图标资源名按程序集名 | 两边的测试工程都链接 `ModDevices.cs` 与本文件；主工程编译时排除 `*.Tests.cs` |

**同步规则**：改动源是红警仓；两仓 `DefenseShared/` 必须逐字节相同，验证手段是 `diff -r`（见 §11）。

**`ModDevices` 的两条约定**：① 登记与钩子注入必须发生在 `Load()` 最前面，先于任何补丁挂载与巡检（悬停放行、被咬、修理、自愈都查这张表）；② 图标内嵌资源名 = `<程序集名>.Resources.<图标文件名>`，要求各 mod 的 `RootNamespace` 与 `AssemblyName` 相同、图标放 `Resources\` 目录用默认命名（两个 mod 现状都满足）。

### 5.4 各写一份（套路相同、内容不同，不算公共代码）

| 功能 | 囤鼠桃园 | 红警防线 |
|---|---|---|
| 被僵尸咬 | 留在 `DeviceXpRuntime.EnsureBiteRuleCoverage`：箭塔基础行 + 全部派生等级行，按官方串里该僵尸的参照伤害补条目 | 新文件 `DeviceBiteRule.cs`：BiteByAll 设备对 `Config_TowerZombieType` 全部类型登记「可咬」标记 + 咬伤兜底补丁 |
| 修理的派生行部分 | 新文件 `DeviceXpRepairRule.cs`：派生等级行追加进 HpPerUnit 表；`FindTowerDeviceRecipe` 后缀（派生行查不到配方时回退基础设备配方） | 不需要（没有派生行） |
| 模型供货后缀 | `ArrowTowerModel.cs` 现有三个后缀，只管 `P_Tripo05` | 新文件 `TowerModelSupply.cs`，管 `P_TeslaCoil`、`P_PrismTower` |
| 开火管线 | `FireDevicePatch` 只留经验记账与 `DeviceFired` 事件 | 新文件 `CoilFirePipeline.cs` + 现有 `PrismFirePatch` |

## 6. 新仓 RedAlertTowers

### 6.1 标识

| 项 | 值 |
|---|---|
| 本地仓 | `E:\Game\Mod\survivallog-mods\RedAlertTowers`（与各 mod 仓并列） |
| GitHub | `survivallog-mods/RedAlertTowers`——实施时经作者确认后创建 |
| 工程目录 / 程序集 / 根命名空间 | `SurvivalLog.RedAlertTowers/`、`SurvivalLog.RedAlertTowers` |
| 插件 | `RedAlertTowersPlugin`，GUID `com.local.survivallog.redalerttowers`，Name `RedAlertTowers` |
| 中文名 | 红警防线 |
| cfg | `BepInEx\config\com.local.survivallog.redalerttowers.cfg`，只有 `General.Enabled`（总开关，默认 true）【实现裁定：功能不设开关是作者决议；总开关沿用套件每个 mod 都有的惯例】 |
| 自证文件 | `BepInEx\RedAlertTowers_trace.txt`，行前缀（`[Coil]` `[Prism]` `[Hover]` `[Repair]`）照旧 |
| 模型包落盘目录 | `BepInEx\plugins\RedAlertTowers\assets\` |
| 场景对象 | `RedAlertTowers.Ticker`、`RedAlertTowers.FastTicker` |
| 悬停自有节点 | `RA_HoverBuff`（原 `EG_HoverBuff`），图标与纹理名 `RA_BuffCoilLink`——只改字符串常量，官方代码不认识这些节点 |
| 图标与模型包文件名 | **不改**：`eg_tesla_coil.png`、`eg_prism_tower.png`、`eg_buff_coil_link.png`、`endlessguard_tesla`、`endlessguard_prism`。v1.8.0 已把图标写进玩家游戏目录，同名覆盖不留孤儿文件；模型包二进制不重打，文件名只是历史命名 |

### 6.2 目录结构

```
RedAlertTowers/
  .gitignore  LICENSE  README.md  ReleaseREADME.md  release.ps1
  SurvivalLog.RedAlertTowers/
    RedAlertTowersPlugin.cs        入口
    CoilFirePipeline.cs            新：线圈开火管线（从经验运行时剥出）
    DeviceBiteRule.cs              新：被全部僵尸咬
    TowerModelSupply.cs            新：LoadGameObject 三后缀 + 按资源名分发
    （不含任何经验代码）
    TeslaCoil*.cs  CoilLink*.cs  Prism*.cs  DeviceHeadBarExt.cs  DeviceHoverContent.cs  DeviceHoverRow.cs  HoverIcons.cs
    CHANGELOG.md  DESIGN.md  modcenter.json
    Resources/（3 张图标）
    SurvivalLog.RedAlertTowers.csproj
  DefenseShared/（7 个源文件 + 1 个单测文件，与 EndlessGuard 逐字节相同）
  FxShared/（TeslaFx*、PrismFx*，命名空间不变）
  ModShared/（BagTableRw.cs、WelcomeTip.cs——中枢镜像，与各 mod 仓一致）
  SurvivalLog.RedAlertTowers.Tests/
  _tools/EGAssets/  _tools/fx_review.py  _tools/prism_review.py
  docs/superpowers/specs|plans  docs/adr
```

### 6.3 入口 `RedAlertTowersPlugin.cs`

照抄 `EndlessGuardPlugin` 的结构：逐类挂载补丁并逐类异常隔离；注入类型 + `DontDestroyOnLoad` + 独立 `GameObject` 的双 ticker（2 秒主巡检、0.25 秒快注入，`public Update` 加 `IntPtr` 双构造器）。

`Load()` 顺序：

1. `Log`；`DefenseHost.Trace = Trace`、`DefenseHost.SlotKey = <世界代数>`（必须最先，公共代码靠它们落 trace、判定换档）。世界代数 = 战斗世界从无到有的次数（主菜单进档即加一）；**不要读 `GameSaveManager.GetLastPlayFileName`**——该接口保存后会返回新档名，轮询它会把每次保存误判成换档。
2. 绑定 `General.Enabled`。
3. `ModDevices.Register`：线圈 `new Def(TeslaCoil.Id, "eg_tesla_coil.png", biteByAll: true)`、光棱塔 `new Def(PrismTower.Id, "eg_prism_tower.png", biteByAll: true)`。不注入 `BaseCfgOf`、`ExtraDevices` 钩子。
4. Harmony 逐类挂载。
5. 建 ticker。主 ticker 每 2 秒依次：`DeviceBiteRule.OnStep` → `DeviceRepairRule.OnStep` → `TeslaCoil.OnStep` → `CoilLink.OnStep`（**必须在 `TeslaCoil.OnStep` 之后**，行注入先于档位写入）→ `PrismTower.OnStep` → 线圈与光棱塔的表注入都全绿时调 `DeviceModelHeal.HealModellessDevices()`（全绿与否用 `TryInjectFast` 的返回值判断）。快 ticker 调 `TeslaCoil.TryInjectFast` / `PrismTower.TryInjectFast`，**两者都首次全绿才退役**。
6. `DeviceHoverContent.Register(CoilLink.HoverBuffs)`。
7. `WelcomeTip.Install(Log)`（套件统一署名气泡）。

### 6.4 三块新代码

**`CoilFirePipeline.cs`**——把 `DeviceXpRuntime.cs` 里的线圈开火管线原样剥过来，逻辑不改，只换归属：

| 内容 | 来源（`DeviceXpRuntime.cs`） |
|---|---|
| `CoilFired` 事件（家具实例 id、实际受击丧尸 id 列表、受击瞬间位置列表） | 97 |
| 开火窗口状态 `CoilFire` / `CoilHitIds` / `CoilHitPos` / `CoilCost` / `CoilCostDone` | 853–862 |
| `FireDevice` 前缀（识别线圈、开窗）与后缀（关窗、发 `CoilFired`、前 6 次留痕） | 884–892、927–946 |
| `Zombie.TakeHpDamage` 前缀：窗口内记录实际受击丧尸 | 973–996 |
| `PowerManager.ConsumeStoredPower` 前缀：同一次开火只扣第一笔 | 1002–1019 |
| `TowerDeviceComponent.RecordFireConsumption` 前缀：战斗面板记单笔电费 | 1021–1032 |

线圈判定从 `DeviceXpMath.BaseCfgOf(id) == TeslaCoil.Id` 改为直接比较 `AgentConfigId == TeslaCoil.Id`（线圈没有派生行）。总开关门改读 `RedAlertTowersPlugin.Enabled`。`TeslaCoilFx` 改订阅这里的 `CoilFired`。

`PrismForward.cs` 同样把两处 `DeviceXpMath.BaseCfgOf(...)`（76、281 行）改为直接比较；`CoilLink.cs` 的两处（97、136 行）同理；`DeviceHoverContent.IsCandidate` 去掉经验名单那一项，只认 `ModDevices.IsModDevice`。

**`DeviceBiteRule.cs`**——把 BiteByAll 相关代码从经验运行时剥过来：

- `EnsureBiteByAllCoverage()`（每 2 秒幂等复核）：对每个 `BiteByAll` 设备，把 `Config_TowerZombieType` 全部类型登记进 GlobalSetting「TowerZombieAttackDevice」`Params3`（`僵尸:设备:1`），串里已有该设备则跳过。僵尸类型清单每次从游戏表实读（`TowerZombieTypeIds()`，原 347–355 行）。
- `ApplyZombieBite` 前缀 / 后缀：维护「正在咬的僵尸」窗口标记（原 1044–1055 行）。
- `GetDeviceBiteDamage` 后缀：在实际咬伤的窗口内把 BiteByAll 设备的表值置 0，让官方走自己的 AttackValue 兜底（原 1074–1089 行）。

**`TowerModelSupply.cs`**——照抄 `ArrowTowerModel.cs` 204–275 的三个 `LoadGameObject` 后缀类、`VerifyPatches` 自检（后缀在挂 + `__result` 为 `ref`）与 `Supply` 入口；分发核心只保留两支：路径含 `P_TeslaCoil` 调 `TeslaCoilModel.Supply`，含 `P_PrismTower` 调 `PrismTowerModel.Supply`，都未接管时原样返回官方结果。

### 6.5 光棱塔模型包内嵌【作者决议】

与线圈同一做法：

1. csproj 增加 `<EmbeddedResource Include="..\_tools\EGAssets\BundleOutput\endlessguard_prism" LogicalName="SurvivalLog.RedAlertTowers.Resources.endlessguard_prism" />`；线圈那行改命名空间。
2. `PrismTowerModel` 加 `BundleResource` 常量；加载前调用 `EnsureBundleFile`——把线圈版私有方法提成两处共用的 `internal static void EnsureBundleFile(string resource, string path)`：目标文件缺失或长度与内嵌资源不符时，解压到 `BepInEx\plugins\RedAlertTowers\assets\endlessguard_prism`（先写临时文件再改名），然后才 `LoadFromFile`。
3. 不改成 `AssetBundle.LoadFromMemory`：线圈的内嵌解压方案已实机验证，照抄。
4. bundle 二进制不改名、不重打：包内资源按路径记录（prefab 以 `.prefab` 后缀取，贴图按 `Assets/…External/textures/…` 路径取），与落盘文件名无关。重打 bundle 需要本机未入库的贴图，本次不碰。
5. dll 体积增加约 9.4 MB（线圈 4.27 MB + 光棱塔 5.14 MB）。在线更新与 COS 上传不受影响。

### 6.6 csproj 与测试工程

- csproj 照抄 EndlessGuard 的结构：`net6.0`、`LangVersion latest`、`DebugType embedded`、interop 引用全部指向本机游戏目录（`E:\SteamLibrary\steamapps\common\Survival Log\BepInEx\…`，`Private=false`）、`0Harmony`。用不到的引用可删，留着也无害（留给执行者）。
- `Compile Include` 链入：`../DefenseShared/*.cs` 并排除 `*.Tests.cs`（7 个源文件）、`../FxShared/*.cs`（8 个）、`../ModShared/BagTableRw.cs`、`../ModShared/WelcomeTip.cs`。
- `EmbeddedResource`：3 张图标 + 2 个模型包。
- 测试工程 `SurvivalLog.RedAlertTowers.Tests`：照现有模式按单文件链接纯 BCL 代码——`CoilLinkMath.cs`、`PrismForwardMath.cs`（不引游戏 DLL），以及 `../DefenseShared/ModDevices.cs` 与 `ModDevices.Tests.cs`；搬入 `CoilLinkMathTests`、`PrismForwardMathTests`，命名空间改 `SurvivalLog.RedAlertTowers.Tests`。

### 6.7 其余脚手架

| 文件 | 做法 |
|---|---|
| `release.ps1` | 从 EndlessGuard 原样复制（脚本按仓库名推导工程名）。**必须保持 UTF-8 带 BOM**——PS5.1 读无 BOM 脚本会把中文解析坏（曾因此修复过一次） |
| `LICENSE` | 复制 EndlessGuard 的（作者自定义授权） |
| `README.md` / `ReleaseREADME.md` | 按套件各 mod 的结构新写：功能清单、安全与还原、安装卸载、署名。必须带 Ska-Ara 模型署名（CC BY 4.0，两座塔的 3D 模型作者），文案从 EndlessGuard 现有 README 迁过来 |
| `modcenter.json` | `mcSpec 2`、`suite: true`、`id` / `display`（红警防线）/ `en`（RedAlertTowers）、`summary` 与 `usage`（怎么用、提示）、`groups: []`（只有启停，没有功能开关；先例：TrapPickup、PreDisasterSpeed） |
| `.gitignore` | 套件通用的 `bin/ obj/ release/ coscli_output/` + 迁来的 EGAssets 段（Library、Temp、Logs、`Assets/Shared`、外部贴图） |
| `DESIGN.md` | 由 EndlessGuard `DESIGN.md` §2.9、§2.10 迁入重组：功能定位、实现原理、代码结构、配置项、实证档案（挂点与 RVA）、§6 的「不碰的东西」原样保留 |
| `CHANGELOG.md` | 建文件，首版小节待作者定号后写 |
| Unity 工程 | `selftest.ps1` 的共享源码路径 `ModShared` → `FxShared`；`EGHoverBadge.cs:50` 的输出路径 `SurvivalLog.EndlessGuard` → `SurvivalLog.RedAlertTowers`。工程名 `EGAssets` 与 `EG*` 类名是历史命名，不改 |

### 6.8 迁移到新仓后不改的东西

设备 ID（99006、99007）、包裹物品 ID、配方 ID、`Config_Furniture` / `Config_TowerDevice` / `Config_Item` / `Config_ProductionList` 四表注入的全部字段、防线 Lv4 解锁登记、数值、挂点签名、特效参数、Ska-Ara 模型与署名。

## 7. EndlessGuard 的改动

### 7.1 入口 `EndlessGuardPlugin.cs`

- `Load()` 开头加：`DefenseHost.Trace = Trace`；`DefenseHost.SlotKey = () => DeviceXpRuntime.SlotKey`；`ModDevices.Register(new ModDevices.Def(ArrowTower.Id, "eg_arrow_tower.png"))`；`ModDevices.BaseCfgOf = DeviceXpMath.BaseCfgOf`（箭塔的派生等级行要被认成箭塔）；`ModDevices.ExtraDevices = DeviceXpMath.IsTrackedDevice`（经验名单里的官方四件套及派生行也要被自愈覆盖）。
- 删除：`DeviceHoverContent.Register(CoilLink.HoverBuffs)`（96 行）；主 ticker 的 `TeslaCoil.OnStep`、`CoilLink.OnStep`、`PrismTower.OnStep`（131–133 行）；快 ticker 的 `TeslaCoil.TryInjectFast`、`PrismTower.TryInjectFast`（162–163 行）。
- 主 ticker 在 `DeviceRepairRule.OnStep` 之后追加 `DeviceXpRepairRule.OnStep`（派生行依赖共享部分先把箭塔基础值登记进去，顺序不能反）。

### 7.2 `DeviceXpRuntime.cs` 删线圈与 BiteByAll 分支

删除清单（对应内容全部迁到红警仓，见 §6.4）：97；290–296 与 302；345–355；804、819、825–837；853–862、884–892、927–929、940–946；973–996；1002–1032；1044–1055；1074–1089。

删后的行为必须等价于「当前版本在场内没有线圈、没有任何 BiteByAll 设备时的行为」：`FireDevicePatch` 只留经验快照、击杀追加、`DeviceFired` 事件；`EnsureBiteRuleCoverage` 只留箭塔基础行、箭塔派生行、官方四件套派生行；`ApplyZombieBitePatch` 只留尖刺反伤入账。相关注释里提到线圈 / BiteByAll 的段落一并清掉。

### 7.3 其他代码改动

| 文件 | 改动 |
|---|---|
| `ArrowTowerModel.cs` | `SupplyCore` 删除线圈、光棱塔两个分发分支（286–297 行） |
| `ArrowTower.cs` | 151–312 行的失联模型自愈整段移入 `DefenseShared/DeviceModelHeal.cs`；`OnStep` 第 99 行改为调用 `DeviceModelHeal.HealModellessDevices()`（调用时机、位置不变）。原本引用的 `ModDevices.Arrow` 不再存在，改为本类持有 `Def` |
| `DeviceRepairRule.cs` → `DeviceXpRepairRule.cs` | 派生等级行追加与 `FindRecipePatch` 移到新文件；共享部分留在 `DefenseShared/DeviceRepairRule.cs` |
| 引用公共类型的文件（`ArrowTower.cs`、`ArrowTowerModel.cs`、`DeviceXpRuntime.cs`、`TowerSelDiag.cs`） | 加 `using SurvivalLog.DefenseShared;` |
| csproj | 删 3 个迁走资源与线圈模型包的 `EmbeddedResource`；随之用不到的 interop 引用（UI、UIModule、TextRenderingModule、ImageConversionModule、AssetBundleModule）可删，留给执行者 |

### 7.4 文档与清单

| 文件 | 改动 |
|---|---|
| `DESIGN.md` | 删 §1 的功能 7、8 与 §2.9、§2.10，留一行指向红警仓；§3 代码结构表、§8 实证档案去掉迁走的挂点；§9 加本次拆分记录（含 §8 的三条纪律与 ID 段约定） |
| `README.md`（根与工程内） | 功能清单、配置说明、English 节去掉线圈 / 光棱塔；Ska-Ara 署名段迁走（囤鼠桃园不再分发这两个模型）；「旧版本说明」补一句线圈 / 光棱塔已迁至红警防线 |
| `ReleaseREADME.md` | 同上；注意事项加「已摆线圈请同时安装红警防线」 |
| `CHANGELOG.md` | 「未定号」节改写：磁暴线圈、光棱塔迁出至新 mod 红警防线（RedAlertTowers）；防御设备开关撤除一条保留；箭塔与经验升级不受影响 |
| `modcenter.json` | `summary`、`usage` 去掉线圈 / 光棱塔字样 |
| `.gitignore` | 删 EGAssets 段 |
| `ModShared/README.md` | 恢复为中枢版本 |

## 8. 公共功能与同装

### 8.1 逐项核对（对照现有代码）

| 公共功能 | 拆分后归属 | 同装结论 |
|---|---|---|
| 模型根契约（选取 / 拆除 / 搬动 / 耐久 / 修理 / 藤蔓的前提） | 两边各一份 | 不冲突：只处理自己设备的模型实例，没有挂点、没有共享状态（只有一个只读数组） |
| 失联模型自愈（设备没有模型时调官方 `CreateFurnitureShow` 重建） | 两边（共享文件） | 不冲突：只管自己登记（或经钩子认领）的设备，重建走官方创作者；两边的巡检在主线程串行 |
| 悬停名字放行（装藤蔓后仍可悬浮、Alt 选中） | 两边各一份 | 不冲突：后缀只把自己设备的结果由 false 改 true，从不写 false |
| 模型供货（`LoadGameObject` 三后缀） | 两边各一份 | 不冲突：按模型资源名分流，只在官方没加载到且是自己的资源时补发 |
| 图标落盘 | 两边各一份 | 不冲突：文件名按设备区分，写同一个目录 |
| 被僵尸咬（往「TowerZombieAttackDevice」串追加条目） | 囤鼠桃园管箭塔 + 派生行；红警管线圈 / 光棱塔 | 不冲突：都是读当前串 → 只补自己缺的 → 写回，主线程串行 |
| 修理算料（往「TowerDeviceRepairHpPerUnit」串追加条目） | 两边（共享文件）+ 囤鼠桃园的派生行部分 | 不冲突：同上 |
| 防线 Lv4 解锁列表与说明文字 | 两边 | 不冲突：各自判重后追加自己的配方 ID 与文案 |
| 派生等级行回退基础配方 | 仅囤鼠桃园 | 单边 |
| 悬停 buff 图标行（`FurnitureHeadBar.ShowHp` / `OnLogicUpdate` 后缀） | 仅红警（目前唯一的 buff 来源是线圈联动） | 单边 |
| 被全部僵尸咬的兜底（`GetDeviceBiteDamage` 后缀） | 仅红警 | 单边 |
| 开火（`TowerCombatManager.FireDevice`） | 囤鼠桃园：经验记账；红警：线圈窗口 + 光棱塔支援网 | 不冲突：已是现状——经验补丁与光棱塔补丁本来就同挂一个方法、不依赖顺序；两边各自的总开关只管自己的补丁 |

Harmony 层面：两个插件各自的 Harmony ID 不同，同一方法上的多个前缀 / 后缀由 Harmony 串联，这是它的常规用法。

### 8.2 三条纪律（写进两边的 DESIGN.md，日后加功能照此办）

1. **各管各的**：设备 ID、图标文件名、UI 节点名、数据路径互不重叠。
2. **对官方共享表只做「判缺追加」**：读当前值 → 只补自己缺的 → 写回；不整体重写，不记「原值」后回写。
3. **补丁只放行、只追加，不抢写返回值**。

囤鼠桃园日后要加悬停 buff，照第 1 条：节点名用自己的前缀、只管自己的设备，两行不会叠在同一个弹窗上。

### 8.3 ID 段约定【实现裁定】

| 段 | 归属 |
|---|---|
| 99005 箭塔 | 囤鼠桃园 |
| 99112–99155（`99100 + typeIdx×10 + 等级`，typeIdx 1–5） | 囤鼠桃园的派生等级行 |
| 99006 起的 9900x / 990xx（99006 线圈、99007 光棱塔，新设施顺延） | 红警系列 |
| 99162 起（typeIdx 6、7…） | 预留给红警系列日后的派生等级行 |
| 992xx | 建议留给囤鼠桃园日后的自有设备（不占 9900x） |

## 9. 老玩家过渡

v1.8.0 已发布且含磁暴线圈（现状第 5 条），所以过渡只涉及线圈（光棱塔没发过版）。

1. **沿用全部 ID**（§6.8）：装上新 mod 后，已摆的线圈、已买的包裹原样可用。经验账本、箭塔不受影响。
2. **发版说明两边都写**：磁暴线圈、光棱塔已迁出到新 mod「红警防线」（RedAlertTowers），已摆线圈或已买包裹的存档请务必同时安装。
3. **发布顺序：先发红警防线，再发囤鼠桃园新版**——玩家通过在线更新被提示升级囤鼠桃园之前，红警防线已经可以下载。
4. **只更新囤鼠桃园、不装红警防线的玩家**：存档里的线圈指向不存在的配置行。项目内已有同类经验（`DeviceXpRuntime` 的 `ResetLevels` 注释：设备挂着不存在的行即为损坏），实际表现待实机（§11 的 V6）。若实测为崩溃或影响读档，发版说明升级为「更新前先拆掉线圈 / 光棱塔」，并评估在囤鼠桃园加一次性提示。
5. **残留文件**：旧版解压的 `BepInEx\plugins\EndlessGuard\assets\endlessguard_tesla`（约 4.3 MB）会留在玩家机器上，无害、可手删；囤鼠桃园 README 注明。
6. **卸载红警防线**前应先拆掉存档里的线圈 / 光棱塔（同第 4 条，文案待实测后定）。

## 10. suite 仓的同步范围

**本次做（套件硬规则：改挂钩点必须同步）**：`suite/tools/gamekb/moddeps.json`——EndlessGuard 条目去掉已迁走的挂点与说明（`FurnitureHeadBar.ShowHp` / `OnLogicUpdate`；`FindTowerDeviceRecipe` 留着，派生行回退仍在囤鼠桃园），新增 `RedAlertTowers` 条目，按该文件现有口径登记。

**本次不做，另开「入套登记」**：`suite/tools/get_mod_versions.ps1` 的 mod 名单、`publish.ps1` 安装器编排、`installer/installer.iss`、`install_notes.tpl.txt`、`suite/version.json`、套件 README；ModCenter 仓的名册与介绍文案；`DefenseShared/` 收进中枢 `suite\ModShared`。

## 11. 验证

**离线**

- 两仓用 `sdk\dotnet\dotnet.exe` 构建，0 错误。
- 单测全绿：囤鼠桃园 `DeviceXpMath` / `DeviceXpStore` / `ArrowTowerFxMath`；红警 `CoilLinkMath` / `PrismForwardMath`；两边的测试工程都链接并跑同一份登记表单测 `ModDevicesTests`。
- 两仓 `DefenseShared/` 目录 `diff -r` 无差异。
- 产物检查：红警 dll 的内嵌资源含 2 个模型包（合计约 9.4 MB）与 3 张图标；囤鼠桃园 dll 不再含线圈 / 光棱塔的任何资源。

**实机**（复制存档测试，硬规则：先实机再报「修好」）

| 编号 | 场景 | 通过标准 |
|---|---|---|
| V1 | 两个 mod 同装 | 线圈摆下、开火链电、联动 buff 图标随台数变化；光棱塔支援网、扩散、命中音；两者可修理、可被全部僵尸咬、装藤蔓后可悬浮与 Alt 选中；退回主菜单再读档模型自愈 |
| V2 | 只装红警防线 | 同 V1；trace 里没有 `[Tower] model heal gave up`（失联模型自愈在红警仓单独运行时照常工作） |
| V3 | 只装新版囤鼠桃园 | 箭塔摆下、升级、修理、被咬、悬停；沙包升级换行；沦陷拦截与拾遗规划照常 |
| V4 | 总开关各自独立 | 关红警防线不影响箭塔与经验；关囤鼠桃园不影响线圈 / 光棱塔 |
| V5 | 内嵌生效 | 删掉 `BepInEx\plugins\RedAlertTowers\assets\` 后启动，光棱塔模型包自动解压、模型正常 |
| V6 | 过渡 | 含已摆线圈的 v1.8.0 存档 + 只装新版囤鼠桃园：记录实际现象，据此定 §9 第 4 条文案 |
| V7 | 规则表 | 同装时 trace 里被咬规则、修理算料表各自的追加都成功、互不覆盖；无新增告警 |

## 12. 待作者定与留给执行者

**待作者定（不阻塞实施，阻塞发版）**

- 红警防线首版的版本号。
- 囤鼠桃园下一版的版本号（功能迁出，建议升次版本号）。

**实现裁定清单（替作者做的选择，可推翻）**

1. 公共代码 = `DefenseShared/` 7 个源文件 + 1 个单测文件，两边各一份；宿主要提供的四样东西（trace 出口、存档槽标识、派生等级行归一、经验名单判定）经 `DefenseHost` 与 `ModDevices` 的钩子在 `Load()` 注入；修理的派生行部分拆到囤鼠桃园专有的 `DeviceXpRepairRule.cs`。
2. 被咬规则、模型供货后缀各写一份，不算公共代码。
3. 红警仓名称：`CoilFirePipeline.cs`、`DeviceBiteRule.cs`、`TowerModelSupply.cs`；特效源码放 `FxShared/`、命名空间不动。
4. 已落到玩家磁盘的文件名不改（3 张图标、2 个模型包）；其余内部命名用新 mod 名；悬停节点改 `RA_` 前缀。
5. 红警防线保留 `General.Enabled` 总开关。
6. 全新 git 历史，首个提交注明拆分来源。
7. `DefenseShared/` 入套时再收进中枢。
8. suite 仓本次只同步 `moddeps.json`。
9. 发版顺序先红警后囤鼠桃园。
10. ID 段约定按 §8.3。

**留给执行者**

- 注释、trace 文案里残留的 `EndlessGuard` 字样如何清理；Unity 工程内部是否顺手改名（默认不改）。
- csproj 里用不到的 interop 引用删还是留。
- README、ReleaseREADME、modcenter.json 的具体措辞（事实以本文为准）。
- `moddeps.json` 新条目的具体字段。

**提交、推送、创建 GitHub 仓**：按作者规则，仅在作者明确要求时执行。
