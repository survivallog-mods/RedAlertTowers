# 红警防线 RedAlertTowers 拆分 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把磁暴线圈、光棱塔及其专属功能从 EndlessGuard 拆成独立 mod `RedAlertTowers`（红警防线），囤鼠桃园只留沦陷防护、拾遗规划、设备经验升级与箭塔，两边同装不冲突。

**Architecture:** 新建并列仓库 `RedAlertTowers`，运行时代码原样迁入并改命名空间；公共代码做成 `DefenseShared/` 同源文件，两个仓各带一份逐字节相同的副本、各自编译；线圈开火管线与「被全部僵尸咬」规则从经验运行时里剥出来；光棱塔模型包照线圈做法内嵌进 dll。只搬家，不改机制、数值、挂点签名与特效。

**Tech Stack:** C# / .NET 6、BepInEx 6 IL2CPP、HarmonyX、Il2CppInterop、xUnit；Unity 6000.2.7f2 资产工程（只迁入，不重打模型包）；Git Bash + PowerShell 5.1 脚本。

**Spec:** `docs/superpowers/specs/2026-12-03-split-red-alert-towers-design.md`（下文「spec §」均指它）；决策记录 `docs/adr/0001-split-red-alert-towers-from-endlessguard.md`、`docs/adr/0002-shared-defense-code-as-source-copies.md`。文件结构与文件去向见 spec §5、§6.2，本计划不重复。

## 路径约定

| 简写 | 路径 |
|---|---|
| `ROOT` | `E:\Game\Mod\survivallog-mods` |
| `RA` | `ROOT\RedAlertTowers`（新仓） |
| `EG` | `ROOT\EndlessGuard`（源仓，基线 `fa908b4`） |
| `DOTNET` | `ROOT\sdk\dotnet\dotnet.exe`（必须用这个便携 SDK，系统 dotnet 是空壳） |
| `GAME` | `E:\SteamLibrary\steamapps\common\Survival Log` |

下文「源仓行号」一律指 `fa908b4` 的行号。

## Global Constraints

- **只搬家**：不改任何机制、数值、特效参数、Harmony 挂点签名；已实机验证的代码只做归属变更。删分支后的行为必须等价于「当前版本在场内没有线圈、没有 BiteByAll 设备时的行为」（spec §7.2）。
- **存档认得的东西不改**：设备 ID 99006 / 99007、包裹与配方 ID、四表注入字段全部照旧（spec §6.8）。
- **已落到玩家磁盘的文件名不改**：`eg_tesla_coil.png`、`eg_prism_tower.png`、`eg_buff_coil_link.png`、`endlessguard_tesla`、`endlessguard_prism`（spec §6.1）。模型包二进制不重打。
- **`DefenseShared/` 两仓逐字节相同**；公共文件不得引用任一 mod 的入口类，宿主经 `DefenseHost` 与 `ModDevices` 的钩子注入（spec §5.3）。
- **三条纪律**：各管各的（设备 ID、图标文件名、UI 节点名、数据路径互不重叠）；对官方共享表只做「读当前值 → 只补自己缺的 → 写回」；补丁只放行、只追加，不抢写返回值（spec §8.2）。
- **行尾与编码**：新建的 `.cs` / `.md` / `.json` / `.csproj` 一律 UTF-8 无 BOM、LF；编辑既有文件保持它原来的行尾（仓库里 README、CHANGELOG、DESIGN 是 CRLF，源码是 LF）。往 CRLF 文件里插入多行文本时尤其小心不要混入 LF——每次提交前 `git ls-files --eol <改动的文件>` 不得出现 `w/mixed`。`release.ps1`、`selftest.ps1`、`build.ps1` 原样复制，保持 UTF-8 带 BOM（PS5.1 读无 BOM 脚本会把中文解析坏）。
- **版本号由作者定**：红警仓 csproj `<Version>` 与插件 `Version` 常量填 `0.0.0` 并注释「待作者定号」；囤鼠桃园的版本号本计划不动。
- **Git**：提交格式 `<type>：<描述>`（全角冒号）。本计划只做本地提交，不 push、不建 GitHub 远程仓（作者明确要求时再做）；不 force、不硬重置。红警仓的实现提交在新分支 `feat/split-from-endlessguard` 上；囤鼠桃园在新分支 `feat/split-red-alert-towers` 上。
- **suite 仓只改不提交**：`ROOT\suite` 工作区当前有作者的未提交改动，任务 11 只编辑 `tools/gamekb/moddeps.json` 这一个文件，提交留给作者。
- **部署与实机**：往游戏目录复制 dll 前必须先关游戏；实机验证一律用复制存档；先实机再报「修好」（套件硬规则 10）。
- **只动必须动的**：你的改动造成的孤儿（`using`、字段、助手方法、注释里的旧说法）要清掉；与本次无关的既有代码一行不动，包括 `TowerSelDiag` / `TowerModelDiag` 这类诊断探针。
- **测试范围**：只跑两个测试工程（定向到受影响文件），不跑全量。基线：源仓现有 246 个用例全部通过，其中线圈 + 光棱塔 88 个随迁。

## Review Focus

spec 没有点名、但真机会咬人的五种情况。每一条都挂到了拥有对应代码的任务上。

1. **同装后两边的规则串追加互相覆盖**（被咬规则串、修理算料串）——应当两边的条目都在。任务 5、任务 8 各有一步走读确认「读当前串再追加」；实机由任务 12 的 V7 验证。
2. **囤鼠桃园的派生等级行（99112–99155）仍要被悬停放行、被咬、修理、自愈认领**——钩子漏注入就会整体失效。任务 2 的 `BaseCfgOfHook_FoldsDerivedRowsIntoBaseDevice` 与 `ExtraDevicesHook_AddsCandidatesOutsideRegistry` 钉住，任务 7 把同一份测试链接进囤鼠桃园；实机由任务 12 的 V3 验证。
3. **红警防线的总开关关着时，线圈 / 光棱塔不动作，且不留下未还原的临时写入**。任务 4 有一步走读确认所有补丁门都读 `RedAlertTowersPlugin.Enabled`；实机由任务 12 的 V4 验证。已知例外见任务 4 Step 5（线圈单笔耗电的两个补丁与光棱塔命中音，源仓既有行为，保持不改）。
4. **模型包解压失败**（目录只读、磁盘满）——应当落 trace、退回官方结果、不崩。任务 6 有一步走读确认 `EnsureBundleFile` 整体包在 try/catch 里。
5. **存档里有线圈但没装红警防线**——玩家通过在线更新只升级了囤鼠桃园。任务 12 的 V6 用复制存档记录实际现象，决定发版文案（spec §9 第 4 条）。

---

## 阶段 A：新仓 RedAlertTowers

### Task 1: 建仓与套件脚手架

**Files:**
- Create: `RA\.gitignore`、`RA\README.md`、`RA\ReleaseREADME.md`、`RA\SurvivalLog.RedAlertTowers\CHANGELOG.md`
- Copy: `EG\LICENSE` → `RA\LICENSE`；`EG\release.ps1` → `RA\release.ps1`；`ROOT\suite\ModShared\{BagTableRw.cs,WelcomeTip.cs,README.md}` → `RA\ModShared\`
- Copy（迁入文档；EG 侧到任务 9 才删）: `EG\docs\superpowers\specs\{2026-11-29-coil-link-damage-design.md,2026-12-01-prism-tower-design.md,2026-12-03-defense-towers-design.md}`、`EG\docs\superpowers\specs\assets\2026-12-01-prism-tower\`（6 张 png）、`EG\docs\superpowers\plans\{2026-11-29-coil-link-damage.md,2026-12-01-prism-tower.md}` → `RA\docs` 下同名路径
- 已在仓内: 拆分方案 spec、两份 ADR、本计划

**Interfaces:**
- Produces: 仓库本体（`main` 上一个初始提交放文档与脚手架；之后的实现都在分支 `feat/split-from-endlessguard`）；`ModShared\` 是中枢镜像，任务 3 的 csproj 链入其中两个 `.cs`。

- [ ] **Step 1: 前置检查**

Run: `git -C "$EG" status --porcelain && git -C "$EG" rev-parse --short HEAD`
Expected: 第一条无输出（工作区干净）；第二条 `fa908b4`。不满足就停，报告作者。

- [ ] **Step 2: 建仓**

Run: `cd "$RA" && git init -b main`

- [ ] **Step 3: 复制脚手架**

Run（Git Bash）: `cp "$EG/LICENSE" "$EG/release.ps1" . && mkdir -p ModShared SurvivalLog.RedAlertTowers docs/superpowers/specs docs/superpowers/plans && cp "$ROOT/suite/ModShared/BagTableRw.cs" "$ROOT/suite/ModShared/WelcomeTip.cs" "$ROOT/suite/ModShared/README.md" ModShared/`
`ModShared` 必须取中枢副本，不取 EndlessGuard 的——那份混着 8 个特效源文件（spec §3 第 6 条）。

- [ ] **Step 4: 迁入文档**

Run: `cp "$EG"/docs/superpowers/specs/{2026-11-29-coil-link-damage-design.md,2026-12-01-prism-tower-design.md,2026-12-03-defense-towers-design.md} docs/superpowers/specs/ && mkdir -p docs/superpowers/specs/assets && cp -r "$EG/docs/superpowers/specs/assets/2026-12-01-prism-tower" docs/superpowers/specs/assets/ && cp "$EG"/docs/superpowers/plans/{2026-11-29-coil-link-damage.md,2026-12-01-prism-tower.md} docs/superpowers/plans/`

在 5 篇迁入文档的第一行标题之下（空一行后）各插入一行，正文其余不动：

```markdown
> 归属说明：2026-12-03 起本功能归属 `SurvivalLog.RedAlertTowers`（红警防线），本文随功能自 EndlessGuard 迁入；拆分方案见 `docs/superpowers/specs/2026-12-03-split-red-alert-towers-design.md`。
```

- [ ] **Step 5: 写 `.gitignore`（内容固定）**

```
bin/
obj/
release/
coscli_output/

# Unity 资产工程（_tools/EGAssets，历史命名）：Unity 缓存、日志、同步产物不跟踪
_tools/EGAssets/Library/
_tools/EGAssets/Temp/
_tools/EGAssets/Logs/
_tools/EGAssets/obj/
_tools/EGAssets/UserSettings/
_tools/EGAssets/Assets/Shared/
_tools/EGAssets/*.log
# 外部模型的原始贴图约 60MB，不入库；来源 Sketchfab「Red Alert 2 - Soviet Tesla coil」（CC-BY，Ska-Ara），重打 bundle 需放回
_tools/EGAssets/Assets/TeslaCoilExternal/textures/
# 光棱塔原始贴图约 58MB，不入库；来源 Sketchfab「Red Alert 2 - Allied Prism tower」（CC BY 4.0，Ska-Ara），重打 bundle 需放回
# （zip 内 source/model.zip → model/textures，只取 7 张：1001/1002 的 albedo/normal/AO、1003 的 albedo）
_tools/EGAssets/Assets/PrismTowerExternal/textures/
# 离线自测的审核出图
_candidates/
```

- [ ] **Step 6: 写 `README.md` 与 `ReleaseREADME.md`**

节结构与各 mod 仓一致（一、这是干什么的 / 二、功能清单 / 三、安全与还原 / 四、安装与卸载 / 五、配置说明 / 六、English + Credits）。必须写准的事实：

- 定位：复刻红警系列防御设施的独立 mod，首版两件——磁暴线圈、光棱塔。
- 功能文案：磁暴线圈取 `EG\SurvivalLog.EndlessGuard\CHANGELOG.md` v1.8.0 节「新增：防御设备『磁暴线圈』」与 `EG\README.md` 第 20 行（联动增伤）；光棱塔逐字取同文件「未定号」节的光棱塔条目。
- 共同约定（迁入文档 `2026-12-03-defense-towers-design.md` §0 的「共同约定」）：防线 Lv4 解锁、需供电、可被全部僵尸啃咬、不进经验升级、可修理 / 搬动 / 拆除 / 移植藤蔓、不设功能开关。
- 安全与还原：数值行只在内存注入，不写游戏存档，删 dll 读档即还原；**卸载前先拆掉存档里的线圈和光棱塔**；与囤鼠桃园同装不冲突、互不依赖；设备经验升级与箭塔属于囤鼠桃园。
- 配置：只有 `General.Enabled`，文件 `BepInEx\config\com.local.survivallog.redalerttowers.cfg`。
- 迁移说明（ReleaseREADME 的注意事项）：从囤鼠桃园 v1.8.0 迁入，已摆的磁暴线圈、已买的包裹原样可用；两者请同时安装。
- 署名：Ska-Ara 模型署名逐字取 `EG\README.md` 第 90 行。
- 卸载：删 dll；可再删 `BepInEx\plugins\RedAlertTowers\assets\`。

- [ ] **Step 7: 写 `SurvivalLog.RedAlertTowers\CHANGELOG.md`（内容固定）**

```markdown
# 更新日志（SurvivalLog.RedAlertTowers / 红警防线）

> 本文件只记本 mod 的更新。版本号由作者定义，发版前在此补对应版本的小节（仓内 release.ps1 会校验）。

## 未定号（待作者定版）

- **首版**：磁暴线圈、光棱塔及其联动增伤、接力支援网、扩散、模型与特效，自 EndlessGuard（囤鼠桃园）v1.8.0 拆分迁入。设备 ID、包裹、配方与拆分前一致。
```

- [ ] **Step 8: 验证**

Run: `head -c 3 release.ps1 | xxd | head -1` → 开头是 `efbb bf`。

Run: `diff -r ModShared "$ROOT/suite/ModShared"` → 无输出。

Run: `git add -A && git status --short && git ls-files --eol | grep -v "i/-text" | grep -c "mixed"` → 文件清单与上列一致；最后一个数字是 `0`。

- [ ] **Step 9: 初始提交并开分支**

```bash
git commit -m "chore：建仓——拆分方案、决策记录、实施计划、设计文档迁入与套件脚手架（拆分自 EndlessGuard@fa908b4）"
git checkout -b feat/split-from-endlessguard
```

---

### Task 2: DefenseShared 公共代码（TDD）

**Files:**
- Create: `RA\DefenseShared\{DefenseHost.cs,DeviceModel.cs,ModDeviceHover.cs,ModDevices.cs,ModDevices.Icons.cs,DeviceRepairRule.cs,DeviceModelHeal.cs,ModDevices.Tests.cs}`
- Create: `RA\SurvivalLog.RedAlertTowers.Tests\SurvivalLog.RedAlertTowers.Tests.csproj`
- 源（只读）: `EG\SurvivalLog.EndlessGuard\{DeviceModel.cs,ModDeviceHover.cs,ModDevices.cs,DeviceRepairRule.cs}`、`ArrowTower.cs:25-46`（类头 F2 段）、`ArrowTower.cs:151-312`（自愈代码）

**Interfaces:**
- Produces（命名空间一律 `SurvivalLog.DefenseShared`；后续所有任务都依赖本任务）:

```csharp
internal static class DefenseHost
{
    internal static Action<string> Trace;   // 落宿主的自证文件；调用处一律写 DefenseHost.Trace?.Invoke(…)
    internal static Func<string> SlotKey;   // 当前存档槽标识；自愈尝试计数随它变化而清零
}

internal static partial class ModDevices   // 登记部分（ModDevices.cs，纯 BCL，不碰磁盘）
{
    internal sealed class Def { internal Def(int id, string iconFile, bool biteByAll = false); /* Id / IconFile / IconResource / BiteByAll 字段与 IconWeb 属性同现状 */ }
    internal static readonly List<Def> All;
    internal static Func<int, int> BaseCfgOf { get; set; }      // 默认：cfgId => cfgId
    internal static Func<int, bool> ExtraDevices { get; set; }  // 默认 null
    internal static void Register(Def d);                       // Id 已登记则不再加入
    internal static bool IsModDevice(int cfgId);                // 经 BaseCfgOf 归一后查登记表
    internal static bool IsCandidate(int cfgId);                // IsModDevice(cfgId) || ExtraDevices?.Invoke(cfgId) == true
    internal static bool BiteByAll(int cfgId);                  // 经 BaseCfgOf 归一后查登记表
    internal static void Clear();                               // 清空登记表，两个钩子复位；仅测试用
}

internal static partial class ModDevices   // 图标落盘部分（ModDevices.Icons.cs，BepInEx + 磁盘）
{
    internal static string EnsureIcon(Def d);
    internal static byte[] ReadEmbeddedIcon(string resourceName);
}

internal static class DeviceRepairRule
{
    internal static void OnStep();                              // = EnsureHpPerUnitCoverage()
    internal static Dictionary<int, float> Parse(string raw);   // 原 private，提为 internal
    internal static string Fmt(float v);                        // 同上
}

internal static class DeviceModelHeal { internal static void HealModellessDevices(); }
// DeviceModel、ModDeviceHoverPatch 的成员与现状完全相同
```

- [ ] **Step 1: 建测试工程并写失败的测试**

建 `RA\SurvivalLog.RedAlertTowers.Tests\SurvivalLog.RedAlertTowers.Tests.csproj`：PropertyGroup 与三个 `PackageReference` 照抄 `EG\SurvivalLog.EndlessGuard.Tests\SurvivalLog.EndlessGuard.Tests.csproj`（`AssemblyName` / `RootNamespace` 改为 `SurvivalLog.RedAlertTowers.Tests`；不要它的 `Compile` 链接行），并加：

```xml
<ItemGroup>
  <Compile Include="../DefenseShared/ModDevices.cs" />
  <Compile Include="../DefenseShared/ModDevices.Tests.cs" />
</ItemGroup>
```

写 `RA\DefenseShared\ModDevices.Tests.cs`:

```csharp
using System.Linq;
using Xunit;

namespace SurvivalLog.DefenseShared.Tests;

/// <summary>设备登记表的契约测试；两个 mod 的测试工程链接同一份。</summary>
public class ModDevicesTests
{
    private static readonly ModDevices.Def Arrow = new(99005, "eg_arrow_tower.png");
    private static readonly ModDevices.Def Coil = new(99006, "eg_tesla_coil.png", biteByAll: true);
    private static readonly ModDevices.Def Prism = new(99007, "eg_prism_tower.png", biteByAll: true);

    [Fact]
    public void UnregisteredId_IsNotAModDevice()
    {
        ModDevices.Clear();
        Assert.Empty(ModDevices.All);
        Assert.False(ModDevices.IsModDevice(99006));
        Assert.False(ModDevices.IsCandidate(99006));
        Assert.False(ModDevices.BiteByAll(99006));
    }

    [Fact]
    public void RegisteredDevices_AreRecognized()
    {
        ModDevices.Clear();
        ModDevices.Register(Coil);
        ModDevices.Register(Prism);
        ModDevices.Register(Arrow);
        Assert.Equal(3, ModDevices.All.Count);
        Assert.True(ModDevices.IsModDevice(99006));
        Assert.True(ModDevices.IsModDevice(99007));
        Assert.True(ModDevices.IsModDevice(99005));
        Assert.False(ModDevices.IsModDevice(36001));
        Assert.True(ModDevices.BiteByAll(99006));
        Assert.True(ModDevices.BiteByAll(99007));
        Assert.False(ModDevices.BiteByAll(99005));
    }

    [Fact]
    public void DuplicateRegistration_IsIgnored()
    {
        ModDevices.Clear();
        ModDevices.Register(Coil);
        ModDevices.Register(new ModDevices.Def(99006, "other.png"));
        Assert.Single(ModDevices.All);
    }

    [Fact]
    public void BaseCfgOfHook_FoldsDerivedRowsIntoBaseDevice()
    {
        ModDevices.Clear();
        ModDevices.Register(Arrow);
        ModDevices.BaseCfgOf = cfgId => cfgId == 99152 ? 99005 : cfgId;
        Assert.True(ModDevices.IsModDevice(99152));
        Assert.False(ModDevices.IsModDevice(99162));
    }

    [Fact]
    public void ExtraDevicesHook_AddsCandidatesOutsideRegistry()
    {
        ModDevices.Clear();
        ModDevices.Register(Coil);
        ModDevices.ExtraDevices = cfgId => cfgId == 36001;
        Assert.True(ModDevices.IsCandidate(36001));
        Assert.False(ModDevices.IsModDevice(36001));
        Assert.False(ModDevices.BiteByAll(36001));
    }

    [Fact]
    public void Clear_ResetsHooks()
    {
        ModDevices.Clear();
        ModDevices.BaseCfgOf = _ => 99005;
        ModDevices.ExtraDevices = _ => true;
        ModDevices.Clear();
        Assert.False(ModDevices.IsCandidate(36001));
        Assert.False(ModDevices.IsModDevice(99152));
    }

    [Fact]
    public void DefIconResource_FollowsAssemblyName()
    {
        Assert.Equal(typeof(ModDevices).Assembly.GetName().Name + ".Resources.eg_tesla_coil.png", Coil.IconResource);
        Assert.Equal("../../Res/Icon/eg_tesla_coil.png", Coil.IconWeb);
    }
}
```

- [ ] **Step 2: 运行测试，确认失败**

Run: `cd "$RA" && "$DOTNET" test SurvivalLog.RedAlertTowers.Tests/SurvivalLog.RedAlertTowers.Tests.csproj --nologo -v q`
Expected: 编译失败，错误指向 `../DefenseShared/ModDevices.cs` 不存在。

- [ ] **Step 3: 写 `DefenseHost.cs`**——内容即 Interfaces 里的两个声明，加一句类注释（公共代码向宿主要东西的唯一入口，各 mod 在 `Load()` 最前面赋值）。

- [ ] **Step 4: 从源仓抄出其余 6 个源文件，逐个做下列改动**（除列出的改动外逐行照抄）

| 新文件 | 源 | 改动 |
|---|---|---|
| `DeviceModel.cs` | `DeviceModel.cs` 全文 | 命名空间改 `SurvivalLog.DefenseShared`；源仓 60、68、108、111 行的 `EndlessGuardPlugin.Trace(` 改 `DefenseHost.Trace?.Invoke(` |
| `ModDeviceHover.cs` | `ModDeviceHover.cs` 全文 | 命名空间；源仓 35 行 trace 同上 |
| `ModDevices.cs` | `ModDevices.cs` | 改 `partial`；只留 `Def` 与登记逻辑。`Def.IconResource` 改为 `typeof(ModDevices).Assembly.GetName().Name + ".Resources." + iconFile`；删掉写死的 `Arrow` / `Coil` / `Prism` / `All = {…}`；`IsModDevice` / `BiteByAll` 里的 `DeviceXpMath.BaseCfgOf` 换成钩子 `BaseCfgOf`；按 Interfaces 补 `Register` / `IsCandidate` / `ExtraDevices` / `Clear`。类注释里「ArrowTower / TeslaCoil」改为「各 mod 自己的设备类」 |
| `ModDevices.Icons.cs` | `ModDevices.cs` 的 `IconReady`、`EnsureIcon`（源仓 62–98 行）、`ReadEmbeddedIcon`（100–111 行） | 原样移入；`partial`；trace 改 `DefenseHost.Trace?.Invoke(` |
| `DeviceRepairRule.cs` | `DeviceRepairRule.cs` | 只留本 mod 设备那一段：`foreach (var d in ModDevices.All) { if (per.ContainsKey(d.Id) \|\| refChain <= 0f) continue; adds.Add(d.Id + ":" + Fmt(refChain)); }`；删掉 `modValue` 字典、派生等级行循环（源仓 88–98 行）与 `FindRecipePatch`（133–152 行）；`Parse` / `Fmt` 提为 `internal`；成功时的 trace 改为 `[Repair] hpPerUnit +N 条（本 mod 设备可修理）`；类注释去掉「派生等级行」与「② 后缀」两句，补一句「派生等级行与配方回退在囤鼠桃园的 `DeviceXpRepairRule`」 |
| `DeviceModelHeal.cs` | `ArrowTower.cs` 151–312 行 | 外层类名 `DeviceModelHeal`，入口 `internal static void HealModellessDevices()`，其余成员保持 private；`DeviceXpRuntime.SlotKey` 改为 `DefenseHost.SlotKey?.Invoke() ?? ""`；候选判定（源仓 239 行）改为 `!ModDevices.IsCandidate(f.AgentConfigId)`；trace 同上。类头注释 = 源仓 `ArrowTower.cs` 25–46 行（F2 段，官方 `CreateFurnitureShow` 参数逐位考证）原文 |

- [ ] **Step 5: 运行测试，确认通过**

Run: 同 Step 2。
Expected: `已通过! - 失败: 0，通过: 7，已跳过: 0，总计: 7`。

- [ ] **Step 6: 提交**

```bash
git add DefenseShared SurvivalLog.RedAlertTowers.Tests
git commit -m "feat：公共防御代码 DefenseShared（登记表契约测试）"
```

---

### Task 3: 工程骨架——csproj、特效共享源码、数值内核、测试工程、Unity 资产工程

**Files:**
- Create: `RA\SurvivalLog.RedAlertTowers\SurvivalLog.RedAlertTowers.csproj`、`RA\SurvivalLog.RedAlertTowers\modcenter.json`
- Copy: `EG\ModShared\{TeslaFxCoilArcs,TeslaFxGeo,TeslaFxMeshes,TeslaFxPainter,TeslaFxRig,PrismFxGeo,PrismFxRig,PrismFxPainter}.cs` → `RA\FxShared\`（逐字节，命名空间不动）
- Copy+改命名空间: `EG\SurvivalLog.EndlessGuard\{CoilLinkMath.cs,PrismForwardMath.cs}` → `RA\SurvivalLog.RedAlertTowers\`
- Copy: `EG\SurvivalLog.EndlessGuard.Tests\{CoilLinkMathTests.cs,PrismForwardMathTests.cs}` → `RA\SurvivalLog.RedAlertTowers.Tests\`；`EG\_tools\EGAssets\`（整目录，含未入库的贴图与 Library）→ `RA\_tools\EGAssets\`；`EG\_tools\{fx_review.py,prism_review.py}` → `RA\_tools\`
- Modify: `RA\SurvivalLog.RedAlertTowers.Tests\SurvivalLog.RedAlertTowers.Tests.csproj`、`RA\_tools\EGAssets\selftest.ps1`、`RA\_tools\EGAssets\Assets\Editor\{EGHoverBadge.cs,EGFxSelfTest.cs,EGPrismSelfTest.cs}`

**Interfaces:**
- Consumes: 任务 2 的 `DefenseShared/`。
- Produces: 能独立编译的红警工程（尚无插件入口，任务 4 加）；测试总数 95（随迁 88 + 登记表 7）。

- [ ] **Step 1: 复制文件**

Run（Git Bash；复制前确认 Unity 没开着这个工程）:

```bash
mkdir -p FxShared _tools && cp "$EG"/ModShared/{TeslaFxCoilArcs,TeslaFxGeo,TeslaFxMeshes,TeslaFxPainter,TeslaFxRig,PrismFxGeo,PrismFxRig,PrismFxPainter}.cs FxShared/
cp "$EG/SurvivalLog.EndlessGuard/"{CoilLinkMath.cs,PrismForwardMath.cs} SurvivalLog.RedAlertTowers/
cp "$EG/SurvivalLog.EndlessGuard.Tests/"{CoilLinkMathTests.cs,PrismForwardMathTests.cs} SurvivalLog.RedAlertTowers.Tests/
cp "$EG/_tools/"{fx_review.py,prism_review.py} _tools/
MSYS_NO_PATHCONV=1 robocopy "$EG/_tools/EGAssets" "_tools/EGAssets" /E /R:1 /W:1 /NFL /NDL /NP /NJH /NJS; echo "robocopy exit=$?"
```

Expected: robocopy 退出码小于 8；`du -sh _tools/EGAssets/Assets/TeslaCoilExternal/textures _tools/EGAssets/Assets/PrismTowerExternal/textures` 约为 59M 与 58M。本任务是复制不是移动，源仓此刻原封不动。

- [ ] **Step 2: 两个数值内核改命名空间**——`CoilLinkMath.cs`、`PrismForwardMath.cs` 的 `namespace` 改为 `SurvivalLog.RedAlertTowers`，其余不动。

- [ ] **Step 3: 写 csproj**

PropertyGroup 照抄 `EG\SurvivalLog.EndlessGuard\SurvivalLog.EndlessGuard.csproj` 第 3–15 行，只改三处：`AssemblyName` / `RootNamespace` = `SurvivalLog.RedAlertTowers`，`<Version>0.0.0</Version>` 后加注释 `<!-- 待作者定号 -->`。`<Reference>` 列表逐行照抄同文件第 41–108 行（一行不改；用不到的引用 `Private=false`，无害）。加：

```xml
<ItemGroup>
  <Compile Include="../DefenseShared/*.cs" Exclude="../DefenseShared/*.Tests.cs" />
  <Compile Include="../FxShared/*.cs" />
  <Compile Include="../ModShared/BagTableRw.cs" />
  <Compile Include="../ModShared/WelcomeTip.cs" />
</ItemGroup>
<ItemGroup>
  <EmbeddedResource Include="modcenter.json" />
</ItemGroup>
```

- [ ] **Step 4: 写 `modcenter.json`（内容固定）**

```json
{
  "mcSpec": 2,
  "suite": true,
  "id": "com.local.survivallog.redalerttowers",
  "display": "红警防线",
  "en": "RedAlertTowers",
  "summary": "红警系列防御设施：磁暴线圈（闪电链 + 在场联动增伤）与光棱塔（接力支援网 + 扩散）。",
  "usage": {
    "intro": "复刻红警系列防御设施的独立 mod。首版两件：磁暴线圈与光棱塔，装上即生效，不设功能开关。",
    "sections": [
      {
        "heading": "怎么用",
        "bullets": [
          "防线 Lv4「工事技师」解锁「磁暴线圈包裹」与「光棱塔包裹」，工作台制作后像其他防御设备一样摆放；需要供电",
          "磁暴线圈：在场 2~5 台时，每一台的伤害提升到 120% / 150% / 200% / 300%（不看距离，摆下就算）",
          "光棱塔：5 格内的其他光棱塔接力支援开火的那一座（最多 8 座），支援越多这一发越强、射程越远；支援 2 座以上时命中点 2 格内扩散"
        ]
      },
      {
        "heading": "提示",
        "bullets": [
          "与「无尽守卫（囤鼠桃园）」同装不冲突、互不依赖；防御设备经验升级与箭塔属于囤鼠桃园，不在本 mod",
          "不写游戏存档：删 dll 后读档即还原官方原样；卸载前请先拆掉存档里的线圈和光棱塔",
          "从囤鼠桃园 v1.8.0 迁入：已摆的磁暴线圈、已买的包裹原样可用"
        ]
      }
    ]
  },
  "groups": []
}
```

- [ ] **Step 5: 测试工程链接数值内核**

在测试 csproj 里追加：

```xml
<Compile Include="../SurvivalLog.RedAlertTowers/CoilLinkMath.cs" />
<Compile Include="../SurvivalLog.RedAlertTowers/PrismForwardMath.cs" />
```

- [ ] **Step 6: Unity 工程里的路径**

`_tools\EGAssets\selftest.ps1` 第 9 行 `"ModShared"` 改 `"FxShared"`；`Assets\Editor\EGHoverBadge.cs` 第 50 行 `"SurvivalLog.EndlessGuard"` 改 `"SurvivalLog.RedAlertTowers"`；`EGFxSelfTest.cs` 与 `EGPrismSelfTest.cs` 第 12 行注释里的 `ModShared/…Fx*` 改 `FxShared/…Fx*`。编码与行尾保持原样。

- [ ] **Step 7: 验证**

Run: `"$DOTNET" build SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj -c Release --nologo | tail -3`
Expected: `0 个错误`；产物 `SurvivalLog.RedAlertTowers\bin\Release\SurvivalLog.RedAlertTowers.dll` 存在。

Run: `"$DOTNET" test SurvivalLog.RedAlertTowers.Tests/SurvivalLog.RedAlertTowers.Tests.csproj --nologo -v q | tail -1`
Expected: `已通过! - 失败: 0，通过: 95，已跳过: 0，总计: 95`。

Run: `for f in FxShared/*.cs; do cmp -s "$f" "$EG/ModShared/$(basename "$f")" || echo "DIFF $f"; done`
Expected: 无输出。

- [ ] **Step 8: 提交**

```bash
git add SurvivalLog.RedAlertTowers SurvivalLog.RedAlertTowers.Tests FxShared _tools
git commit -m "build：红警防线工程骨架、特效共享源码、数值内核与测试工程，迁入 Unity 资产工程"
```

---

### Task 4: 迁入设备运行时、线圈开火管线、模型供货与插件入口

**Files:**
- Copy+改归属: `EG\SurvivalLog.EndlessGuard\{TeslaCoil.cs,TeslaCoilModel.cs,TeslaCoilFx.cs,PrismTower.cs,PrismTowerModel.cs,PrismTowerFx.cs,PrismForward.cs,PrismFireEvent.cs,PrismHitSound.cs}` → `RA\SurvivalLog.RedAlertTowers\`
- Create: `RA\SurvivalLog.RedAlertTowers\{CoilFirePipeline.cs,TowerModelSupply.cs,RedAlertTowersPlugin.cs}`

**Interfaces:**
- Consumes: `DefenseShared`（任务 2）、工程（任务 3）。
- Produces:

```csharp
namespace SurvivalLog.RedAlertTowers;

internal static class CoilFirePipeline
{
    internal static event Action<long, IReadOnlyList<long>, IReadOnlyList<Vector3>> CoilFired;  // 家具实例 id、实际受击丧尸 id、受击瞬间逻辑位置
    internal static bool CoilFire;                       // 线圈开火窗口
    internal static readonly List<long> CoilHitIds;
    internal static readonly List<Vector3> CoilHitPos;
    internal static float CoilCost;  internal static bool CoilCostDone;
}
// 同文件四个 [HarmonyPatch] 类：
//   CoilFireDevicePatch   → TowerCombatManager.FireDevice(Furniture, TowerDeviceComponent, IReadOnlyList<long>)   Prefix / Postfix
//   CoilHitCapturePatch   → Zombie.TakeHpDamage(int)                                                           Prefix
//   CoilPowerCostPatch    → PowerManager.ConsumeStoredPower(float)                                             Prefix(ref float amount)
//   CoilPowerRecordPatch  → TowerDeviceComponent.RecordFireConsumption(float, float)                             Prefix(ref float __1)

internal static class TowerModelSupply
{
    // 三个 [HarmonyPatch] 嵌套类 LoadGameObject_String / LoadGameObject_Root_Bool / LoadGameObject_Root_PosEulerScale
    // → GameCore.HotUpdate.Battle.BattleResource.LoadGameObject 的 1 / 3 / 5 参重载，Postfix 带 ref GameObject __result
}

public sealed class RedAlertTowersPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.redalerttowers";
    public const string Name = "RedAlertTowers";
    public const string Version = "0.0.0";   // 待作者定号（与 csproj 一致）
    internal static ManualLogSource Log;
    internal static ConfigEntry<bool> Enabled;   // General / Enabled，默认 true
    internal static void Trace(string line);     // 追加到 BepInEx\RedAlertTowers_trace.txt，格式同 EndlessGuardPlugin.Trace
}
```

- [ ] **Step 1: 复制 9 个运行时文件并改归属**（只做下列改动）

| 改动 | 位置 |
|---|---|
| `namespace` 改 `SurvivalLog.RedAlertTowers`；全文 `EndlessGuardPlugin` → `RedAlertTowersPlugin`（含注释里的 `EndlessGuardPlugin.Load`） | 9 个文件 |
| 加 `using SurvivalLog.DefenseShared;` | `TeslaCoil.cs`、`TeslaCoilModel.cs`、`PrismTower.cs`、`PrismTowerModel.cs` |
| 各加一个设备定义字段：`internal static readonly ModDevices.Def Def = new ModDevices.Def(Id, "eg_tesla_coil.png", biteByAll: true);`（光棱塔同理，文件名 `eg_prism_tower.png`）；源仓 `TeslaCoil.cs:47`、`PrismTower.cs:48` 的 `ModDevices.Coil` / `ModDevices.Prism` 改用它 | `TeslaCoil.cs`、`PrismTower.cs` |
| 模型包目录：`Path.Combine(Paths.PluginPath, "EndlessGuard", "assets", …)` 里的 `"EndlessGuard"` 改 `"RedAlertTowers"`（源仓 `TeslaCoilModel.cs:108`、`PrismTowerModel.cs:109`）；`BundleResource` 常量值改 `SurvivalLog.RedAlertTowers.Resources.endlessguard_tesla`（`TeslaCoilModel.cs:16`） | 两个 Model 文件 |
| `DeviceXpMath.BaseCfgOf(x) != PrismTower.Id` → `x != PrismTower.Id`（源仓 76、281 行） | `PrismForward.cs` |
| `DeviceXpRuntime.CoilFired` → `CoilFirePipeline.CoilFired`（源仓 81、321 行） | `TeslaCoilFx.cs` |
| `private static void EnsureBundleFile(string path)` 改为 `internal static void EnsureBundleFile(string resource, string path, string tag)`：资源名用参数 `resource`，trace 前缀用 `"[" + tag + "]"`，其余逐行照旧（源仓 137–153 行）；自己的调用点（109 行）改 `EnsureBundleFile(BundleResource, path, "Coil")` | `TeslaCoilModel.cs` |

- [ ] **Step 2: 写 `CoilFirePipeline.cs`**——逻辑逐段取自源仓 `DeviceXpRuntime.cs`，只换归属（spec §6.4）：

- `CoilFired` 事件与五个窗口状态：源仓 97、853–862 行。
- `CoilFireDevicePatch`：`TargetMethod` 同源仓 874–881 行。`Prefix(Furniture furniture)` 只做源仓 885–892 行的线圈部分（`CoilFire = furniture != null && furniture.AgentConfigId == TeslaCoil.Id`，开窗时清空四个状态）。`Postfix(Furniture furniture)` 只做源仓 927–946 行的线圈部分：先 `var coilFire = CoilFire; CoilFire = false;`，家具为空或总开关关则返回，`coilFire && CoilHitIds.Count > 0` 时发 `CoilFired` 并对前 6 次打 trace `[Coil] 开火 受击=… 单笔耗电=…`。
- `CoilHitCapturePatch`：源仓 973–996 行原样。`CoilPowerCostPatch`：1002–1019 行原样。`CoilPowerRecordPatch`：1021–1032 行原样。
- 总开关门：`private static bool GateOn() => RedAlertTowersPlugin.Enabled == null || RedAlertTowersPlugin.Enabled.Value;`

- [ ] **Step 3: 写 `TowerModelSupply.cs`**——照抄源仓 `ArrowTowerModel.cs`：三个后缀类（204–243 行）、`Supply` 入口（247–253 行，去掉 `NoteUnansweredMiss` 调用）、`VerifyPatches`（164–200 行）。`SupplyCore` 只留分发：`fallback` 非空或 `path` 为空即原样返回；路径含 `TeslaCoil.ResName` 调 `TeslaCoilModel.Supply`，含 `PrismTower.ResName` 调 `PrismTowerModel.Supply`，未接管或都不是则返回 `fallback`。首次遇到本 mod 资源名的请求时调一次 `VerifyPatches()` 并打 trace `[RA] model supply patches verify=<True/False>`。

- [ ] **Step 4: 写插件入口 `RedAlertTowersPlugin.cs`（第一版，不含 ticker；任务 5 补全）**

结构照抄源仓 `EndlessGuardPlugin.cs`：`[BepInPlugin(Guid, Name, Version)]`、`Trace` 方法、逐类挂载补丁并逐类异常隔离（`new HarmonyLib.Harmony(Guid)`，遍历 `typeof(RedAlertTowersPlugin).Assembly.GetTypes()`，带 `HarmonyPatch` 特性的类逐个 `CreateClassProcessor(t).Patch()`，失败落 trace）。`Load()` 顺序：

1. `Log = base.Log`；`DefenseHost.Trace = Trace`。
2. `Enabled = Config.Bind("General", "Enabled", true, "总开关：false=全部功能还原官方（本局已生效的改动保留，重启后完全干净）。")`。
3. `ModDevices.Register(TeslaCoil.Def)`；`ModDevices.Register(PrismTower.Def)`。
4. Harmony 逐类挂载。
5. `SurvivalLog.ModShared.WelcomeTip.Install(Log)`。
6. `Trace("loaded：cfg=" + Enabled.Value)`；`Log.LogInfo("[RedAlertTowers] 红警防线 loaded（磁暴线圈/光棱塔）")`。

- [ ] **Step 5: 走读确认总开关门**

Run: `grep -n --include=*.cs "GateOn\|Enabled" SurvivalLog.RedAlertTowers/`
检查：`CoilFirePipeline`、`PrismForward`、`TeslaCoilModel`、`PrismTowerModel` 里每个会写游戏状态或发事件的入口都读 `RedAlertTowersPlugin.Enabled`（Review Focus 3）。
**已知例外（不计入，源仓原样保持）**：`CoilPowerCostPatch` / `CoilPowerRecordPatch`（线圈单笔耗电，只受线圈开火窗口约束）与 `PrismHitSoundPatch`（光棱塔命中音）。它们在源仓里就不读总开关；启动前关开关时表不注入、场上没有线圈 / 光棱塔，不会触发；局中关开关则本局内仍生效，重启后干净。这是拆分时登记的既有行为，不是本次引入——是否补门由作者另定（在开窗处加一个 `GateOn()` 即可管住两个耗电补丁）。

- [ ] **Step 6: 验证**

Run: `"$DOTNET" build SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj -c Release --nologo | tail -3`
Expected: `0 个错误`。

Run: `grep -rn --include=*.cs "EndlessGuard\|DeviceXpMath\|DeviceXpRuntime\|ArrowTower\|P_Tripo05" SurvivalLog.RedAlertTowers FxShared DefenseShared`
Expected: 无输出（小写的图标 / 模型包文件名 `eg_…`、`endlessguard_…` 不在此列，属正常）。

Run: `"$DOTNET" test SurvivalLog.RedAlertTowers.Tests/SurvivalLog.RedAlertTowers.Tests.csproj --nologo -v q | tail -1`
Expected: `已通过! - 失败: 0，通过: 95，已跳过: 0，总计: 95`。

- [ ] **Step 7: 提交**

```bash
git add SurvivalLog.RedAlertTowers
git commit -m "feat：迁入磁暴线圈与光棱塔运行时，剥出线圈开火管线与模型供货，新增插件入口"
```

---

### Task 5: 联动增伤、悬停 buff 行、被全部僵尸咬规则、入口补全

**Files:**
- Copy+改归属: `EG\SurvivalLog.EndlessGuard\{CoilLink.cs,DeviceHeadBarExt.cs,DeviceHoverContent.cs,DeviceHoverRow.cs,HoverIcons.cs}` → `RA\SurvivalLog.RedAlertTowers\`
- Copy: `EG\SurvivalLog.EndlessGuard\Resources\{eg_tesla_coil.png,eg_prism_tower.png,eg_buff_coil_link.png}` → `RA\SurvivalLog.RedAlertTowers\Resources\`
- Create: `RA\SurvivalLog.RedAlertTowers\DeviceBiteRule.cs`、`RA\SurvivalLog.RedAlertTowers\DESIGN.md`
- Modify: `RA\SurvivalLog.RedAlertTowers\{RedAlertTowersPlugin.cs,SurvivalLog.RedAlertTowers.csproj}`

**Interfaces:**
- Consumes: `CoilFirePipeline.CoilFired`（任务 4；`TeslaCoilFx` 已订阅）、`ModDevices`、`DeviceModelHeal`、`DeviceRepairRule`（任务 2）、`TeslaCoil.TryInjectFast` / `PrismTower.TryInjectFast`（迁入文件自带，返回 bool 表示表注入是否全绿）。
- Produces:

```csharp
internal static class DeviceBiteRule
{
    internal static void OnStep();                 // = EnsureBiteByAllCoverage()，每 2 秒幂等复核
    internal static Zombie BitingZombie;           // 「正在执行 ApplyZombieBite」窗口标记
}
// 同文件两个 [HarmonyPatch] 类：
//   BiteWindowPatch       → TowerCombatManager.ApplyZombieBite(Zombie)        Prefix 置标记 / Postfix 清标记
//   DeviceBiteDamagePatch → TowerCombatManager.GetDeviceBiteDamage(int, int)  Postfix(int __1, ref int __result)
// 入口文件内另加：RaTicker（2 秒主巡检）、RaFastTicker（0.25 秒快注入）、WorldGeneration（换档检测）
```

- [ ] **Step 1: 复制 5 个文件与 3 张图标并改归属**（只做下列改动）

| 改动 | 位置 |
|---|---|
| `namespace` 改 `SurvivalLog.RedAlertTowers`；全文 `EndlessGuardPlugin` → `RedAlertTowersPlugin` | 5 个文件 |
| 加 `using SurvivalLog.DefenseShared;` | `CoilLink.cs`、`DeviceHoverContent.cs` |
| `DeviceXpMath.BaseCfgOf(f.AgentConfigId) != TeslaCoil.Id` → `f.AgentConfigId != TeslaCoil.Id`（源仓 97、136 行） | `CoilLink.cs` |
| `IsCandidate` 改为 `f != null && ModDevices.IsModDevice(f.AgentConfigId)`；类注释里「官方四件套」的说法去掉 | `DeviceHoverContent.cs:44` |
| 悬停自有节点改前缀：`"EG_HoverBuff"` → `"RA_HoverBuff"`（25 行）；`"EG_Buff"` / `"EG_Icon"` / `"EG_LvBand"` / `"EG_Lv"` → 对应的 `RA_` 前缀（82、89、98、117 行）；12 行注释同步 | `DeviceHoverRow.cs` |
| 14 行注释里的 `EG_HoverBuff` 同步 | `DeviceHeadBarExt.cs` |
| `"SurvivalLog.EndlessGuard.Resources.eg_buff_coil_link.png"` → `"SurvivalLog.RedAlertTowers.Resources.eg_buff_coil_link.png"`（30 行）；`"EG_BuffCoilLink"` → `"RA_BuffCoilLink"`（44、46 行） | `HoverIcons.cs` |

- [ ] **Step 2: 写 `DeviceBiteRule.cs`**（spec §5.4、§6.4）

- `EnsureBiteByAllCoverage()`：读 `BagTable.Cm()?._Config_GlobalSetting_Dict["TowerZombieAttackDevice"].Params3`；表未装好则下一轮再试，行缺失或为空则置 `_done` 并打一条不刷屏的 trace。对 `ModDevices.All` 里每个 `BiteByAll` 设备：串里已含 `d.Id + ":"` 则跳过；否则需要僵尸类型清单（`TowerZombieTypeIds()`，取自源仓 `DeviceXpRuntime.cs` 347–355 行；清单不可用则本轮返回、不置 `_done`），逐类型追加 `僵尸:设备:1`。**先读当前串，再只追加自己缺的。** 追加条数为 0 则返回（不置 `_done`，每 2 秒复核）；同一会话累计追加超过 10 次置 `_done`。成功时的 trace：`[RA] biteRule +N 条（线圈/光棱塔可被全部僵尸咬；EnsureAttackRules 将自动重析）`。
- `BiteWindowPatch`：逻辑取自源仓 `ApplyZombieBitePatch` 1044–1055 行的标记部分。
- `DeviceBiteDamagePatch`：源仓 1074–1089 行原样（`BitingZombie == null` 或 `!ModDevices.BiteByAll(__1)` 则不动；否则 `__result = 0`）。

- [ ] **Step 3: 入口补全**

在 `RedAlertTowersPlugin.cs` 加三个类（形态照抄源仓 `EndlessGuardPlugin.cs` 117–175 行：`ClassInjector.RegisterTypeInIl2Cpp` + `DontDestroyOnLoad` + 独立 `GameObject`；`public Update` 加 `IntPtr` 双构造器）：

- `WorldGeneration`：`internal static void Poll()` 每帧读一次 `BaseSingleton<BattleLogicWorld>.IsInstanceCreated`，从假变真时 `_gen++`；`internal static string Key => "world#" + _gen`。
- `RaTicker`（GameObject 名 `RedAlertTowers.Ticker`）：`Update()` 第一句 `WorldGeneration.Poll()`；累计满 2 秒且总开关开时依次执行，每步各自 try/catch 落 trace：`DeviceBiteRule.OnStep()` → `DeviceRepairRule.OnStep()` → `coilGreen = TeslaCoil.TryInjectFast()` → `CoilLink.OnStep()`（**必须在 `TeslaCoil` 之后**）→ `prismGreen = PrismTower.TryInjectFast()` → 两者都为 true 时 `DeviceModelHeal.HealModellessDevices()`。
- `RaFastTicker`（GameObject 名 `RedAlertTowers.FastTicker`）：累计满 0.25 秒且总开关开时调 `TeslaCoil.TryInjectFast()` 与 `PrismTower.TryInjectFast()`（各自 try/catch），**同一轮两者都返回 true 才退役**（`SetActive(false)` + 一条 trace）。

`Load()` 补两处：第 1 步加 `DefenseHost.SlotKey = () => WorldGeneration.Key;`；Harmony 挂载之后建两个 ticker；`WelcomeTip` 之前加 `DeviceHoverContent.Register(CoilLink.HoverBuffs);`。

- [ ] **Step 4: csproj 加图标内嵌**

```xml
<EmbeddedResource Include="Resources\eg_tesla_coil.png" />
<EmbeddedResource Include="Resources\eg_prism_tower.png" />
<EmbeddedResource Include="Resources\eg_buff_coil_link.png" />
```

- [ ] **Step 5: 走读确认规则串的写法**

`DeviceBiteRule.EnsureBiteByAllCoverage` 与 `DefenseShared/DeviceRepairRule` 都是「读当前 `Params3` → 只补自己缺的 → 写回」，没有记「原值」后整体重写（Review Focus 1）。

- [ ] **Step 6: 写 `SurvivalLog.RedAlertTowers\DESIGN.md`**（spec §6.7）

内容迁自源仓 `EG\SurvivalLog.EndlessGuard\DESIGN.md`，机制文字原文照搬，只改归属与文件名：

1. **功能定位**：磁暴线圈、光棱塔两件设备；共同约定引迁入文档 `2026-12-03-defense-towers-design.md` §0。
2. **实现原理**：源仓 §2.9（含「悬停稳定性对照」表、「开关」「修理规则覆盖」两段）与 §2.10 原文。
3. **代码结构**：按本仓实际文件重排——设备各自的文件不变；新增 `CoilFirePipeline.cs`（线圈开火管线，原在经验运行时）、`DeviceBiteRule.cs`、`TowerModelSupply.cs`；公共部分写明在 `DefenseShared/`（与囤鼠桃园逐字节相同）。
4. **配置项**：只有 `General.Enabled`，文件路径 `BepInEx\config\com.local.survivallog.redalerttowers.cfg`。
5. **与囤鼠桃园的同装约定**：三条纪律与 ID 段约定（引 spec §8.2、§8.3 与 `docs/adr/0002-*.md`）。
6. **实证档案**：从源仓 §8 摘出属于两座塔的挂点与非挂点调用（`FurnitureHeadBar::ShowHp` / `OnLogicUpdate`、`FireDevice` 的光棱塔补丁、`TowerDeviceComponent::OnInit` 直调、`Zombie::TakeHpDamage` 直调等），RVA 原样。
7. **验证状态**：留标题与一句「见 `2026-12-03-defense-towers-design.md` §2.8；拆分后的实机结论待任务 12 回填」。

- [ ] **Step 7: 验证**

Run: `"$DOTNET" build SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj -c Release --nologo | tail -3`
Expected: `0 个错误`。

Run: `grep -rn --include=*.cs "EndlessGuard\|DeviceXpMath\|DeviceXpRuntime\|EG_" SurvivalLog.RedAlertTowers FxShared DefenseShared`
Expected: 无输出。

Run: 任务 4 Step 6 的测试命令。Expected: `通过: 95`。

- [ ] **Step 8: 提交**

```bash
git add SurvivalLog.RedAlertTowers
git commit -m "feat：迁入线圈联动增伤与悬停 buff 行，新增被全部僵尸咬规则，补全插件入口与巡检；红警防线 DESIGN.md"
```

---

### Task 6: 光棱塔模型包内嵌进 dll

**Files:**
- Modify: `RA\SurvivalLog.RedAlertTowers\{SurvivalLog.RedAlertTowers.csproj,PrismTowerModel.cs}`

**Interfaces:**
- Consumes: `TeslaCoilModel.EnsureBundleFile(string resource, string path, string tag)`（任务 4）。
- Produces: dll 内嵌两个模型包；首次加载时解压到 `BepInEx\plugins\RedAlertTowers\assets\`。

- [ ] **Step 1: csproj 加两个模型包**

```xml
<EmbeddedResource Include="..\_tools\EGAssets\BundleOutput\endlessguard_tesla" LogicalName="SurvivalLog.RedAlertTowers.Resources.endlessguard_tesla" />
<EmbeddedResource Include="..\_tools\EGAssets\BundleOutput\endlessguard_prism" LogicalName="SurvivalLog.RedAlertTowers.Resources.endlessguard_prism" />
```

- [ ] **Step 2: `PrismTowerModel.cs` 接入解压**

加常量 `private const string BundleResource = "SurvivalLog.RedAlertTowers.Resources.endlessguard_prism";`；`EnsureLoaded()` 里 `File.Exists(path)` 判断之前（源仓 109–110 行对应位置）加 `TeslaCoilModel.EnsureBundleFile(BundleResource, path, "Prism");`。不改为 `AssetBundle.LoadFromMemory`（spec §6.5 第 3 条）。

- [ ] **Step 3: 走读确认解压失败不崩**

`TeslaCoilModel.EnsureBundleFile` 的方法体整体在 try/catch 里，catch 只落 trace；调用后 `File.Exists` 不成立时走原有的 `bundle missing` trace 分支返回（Review Focus 4）。

- [ ] **Step 4: 验证**

Run（在 `RA` 下）:

```bash
"$DOTNET" build SurvivalLog.RedAlertTowers/SurvivalLog.RedAlertTowers.csproj -c Release --nologo | tail -3
python - <<'EOF'
import pathlib
dll = pathlib.Path("SurvivalLog.RedAlertTowers/bin/Release/SurvivalLog.RedAlertTowers.dll").read_bytes()
for name in ("endlessguard_tesla", "endlessguard_prism"):
    head = pathlib.Path("_tools/EGAssets/BundleOutput", name).read_bytes()[:64]
    res = ("SurvivalLog.RedAlertTowers.Resources." + name).encode()
    print(name, "bytes-in-dll:", head in dll, "resource-name:", res in dll)
for icon in ("eg_tesla_coil.png", "eg_prism_tower.png", "eg_buff_coil_link.png"):
    print(icon, "resource-name:", ("SurvivalLog.RedAlertTowers.Resources." + icon).encode() in dll)
print("dll size:", len(dll))
EOF
```

Expected: 构建 `0 个错误`；两个模型包都是 `bytes-in-dll: True resource-name: True`；三张图标都是 `resource-name: True`；`dll size` 大于 9400000。

- [ ] **Step 5: 提交**

```bash
git add SurvivalLog.RedAlertTowers
git commit -m "build：光棱塔模型包内嵌进 dll（与线圈同做法）"
```

---

## 阶段 B：囤鼠桃园 EndlessGuard 瘦身

### Task 7: 囤鼠桃园采用 DefenseShared

**Files:**
- Copy（逐字节）: `RA\DefenseShared\*`（8 个文件）→ `EG\DefenseShared\`
- Delete: `EG\SurvivalLog.EndlessGuard\{DeviceModel.cs,ModDeviceHover.cs,ModDevices.cs,DeviceRepairRule.cs}`
- Create: `EG\SurvivalLog.EndlessGuard\DeviceXpRepairRule.cs`
- Modify: `EG\SurvivalLog.EndlessGuard\{EndlessGuardPlugin.cs,ArrowTower.cs,ArrowTowerModel.cs,DeviceXpRuntime.cs,TowerSelDiag.cs,TeslaCoil.cs,PrismTower.cs,SurvivalLog.EndlessGuard.csproj}`、`EG\SurvivalLog.EndlessGuard.Tests\SurvivalLog.EndlessGuard.Tests.csproj`

**Interfaces:**
- Consumes: 任务 2 的 `DefenseShared` 全部成员。
- Produces:

```csharp
namespace SurvivalLog.EndlessGuard;

internal static class DeviceXpRepairRule
{
    internal static void OnStep();    // = EnsureDerivedRowCoverage()
}
// 同文件 [HarmonyPatch] internal static class FindRecipePatch —— 原 DeviceRepairRule.cs 133–152 行原样
```

- [ ] **Step 1: 开分支**

Run: `cd "$EG" && git checkout -b feat/split-red-alert-towers`

- [ ] **Step 2: 公共文件落位**

Run: `mkdir -p DefenseShared && cp "$RA"/DefenseShared/* DefenseShared/ && git rm -q SurvivalLog.EndlessGuard/{DeviceModel.cs,ModDeviceHover.cs,ModDevices.cs,DeviceRepairRule.cs}`

- [ ] **Step 3: 写 `DeviceXpRepairRule.cs`**

逻辑取自源仓 `DeviceRepairRule.cs`：`EnsureDerivedRowCoverage()` = 源仓 49–114 行的骨架（表未装好返回、行缺失 / 为空置 `_done`、追加条数为 0 则返回不置 `_done`、超过 10 次置 `_done`、`row.Params3 = raw.TrimEnd(';') + ";" + string.Join(";", adds)`），中间的计算只留源仓 88–98 行：对 `DeviceXpMath.TrackedBaseIds` 的每个 `b`，`per = DeviceRepairRule.Parse(raw)` 里 `per[b]` 不大于 0 则跳过，等级 2–5 的派生行 `DeviceXpMath.RowIdFor(b, lv)` 不在 `per` 里才追加 `行号:DeviceRepairRule.Fmt(v)`。成功时的 trace 前缀 `[XP] repair hpPerUnit +N 条（派生等级行可修理）`。`FindRecipePatch` 原样放在同文件。它依赖共享部分先把箭塔的基础值登记进表，所以入口里的调用顺序不能反（Step 5）。

- [ ] **Step 4: `ArrowTower.cs` 改动**（四处都按内容定位；先删后面的代码段、再删类头，行号就不会漂移）

- 加 `using SurvivalLog.DefenseShared;`；在 `Materials` 字段下加 `internal static readonly ModDevices.Def Def = new ModDevices.Def(Id, "eg_arrow_tower.png");`；源仓 122 行 `ModDevices.EnsureIcon(ModDevices.Arrow)` 改 `ModDevices.EnsureIcon(Def)`。
- 源仓 99 行 `HealModellessDevices();` 改 `DeviceModelHeal.HealModellessDevices();`（调用时机、位置不变）。
- 删除源仓 151–312 行整段（自愈代码）。
- 类头：删除源仓 25–46 行（F2 段），原位留一行 `/// F2 失联模型自愈已迁至 DefenseShared/DeviceModelHeal.cs（两个 mod 共用；参数考证见该文件类头）。`

- [ ] **Step 5: 其余改动**

| 文件 | 改动 |
|---|---|
| `EndlessGuardPlugin.cs` | 加 `using SurvivalLog.DefenseShared;`。`Load()` 里 `Log = base.Log` 之后加：`DefenseHost.Trace = Trace; DefenseHost.SlotKey = () => DeviceXpRuntime.SlotKey; ModDevices.Register(ArrowTower.Def); ModDevices.BaseCfgOf = DeviceXpMath.BaseCfgOf; ModDevices.ExtraDevices = DeviceXpMath.IsTrackedDevice;` 以及**临时**的 `ModDevices.Register(TeslaCoil.Def); ModDevices.Register(PrismTower.Def);`（线圈 / 光棱塔代码本任务还在，任务 8 删）。主 ticker 在 `DeviceRepairRule.OnStep()` 之后追加 `try { DeviceXpRepairRule.OnStep(); } catch (Exception e) { EndlessGuardPlugin.Trace("ticker XpRepair: " + e.Message); }` |
| `TeslaCoil.cs`、`PrismTower.cs` | 各加 `Def` 字段（写法同任务 4 Step 1），源仓 47、48 行的 `ModDevices.Coil` / `ModDevices.Prism` 改用它；加 `using SurvivalLog.DefenseShared;` |
| `ArrowTowerModel.cs`、`DeviceXpRuntime.cs`、`TowerSelDiag.cs` | 只加 `using SurvivalLog.DefenseShared;` |
| `SurvivalLog.EndlessGuard.csproj` | 加 `<Compile Include="../DefenseShared/*.cs" Exclude="../DefenseShared/*.Tests.cs" />` |
| 测试 csproj | 加 `<Compile Include="../DefenseShared/ModDevices.cs" />` 与 `<Compile Include="../DefenseShared/ModDevices.Tests.cs" />` |

- [ ] **Step 6: 验证**

Run: `"$DOTNET" build SurvivalLog.EndlessGuard/SurvivalLog.EndlessGuard.csproj -c Release --nologo | tail -3`
Expected: `0 个错误`。

Run: `"$DOTNET" test SurvivalLog.EndlessGuard.Tests/SurvivalLog.EndlessGuard.Tests.csproj --nologo -v q | tail -1`
Expected: `已通过! - 失败: 0，通过: 253，已跳过: 0，总计: 253`（原 246 + 登记表 7；派生行两个用例在本仓钉住 Review Focus 2）。

Run: `diff -r "$RA/DefenseShared" DefenseShared`
Expected: 无输出。

- [ ] **Step 7: 提交**

```bash
git add -A
git commit -m "refactor：囤鼠桃园采用 DefenseShared 公共代码（登记表钩子、修理拆出派生行部分）"
```

---

### Task 8: 剥离磁暴线圈、光棱塔与「被全部僵尸咬」规则

**Files:**
- Delete: `EG\SurvivalLog.EndlessGuard\{TeslaCoil.cs,TeslaCoilModel.cs,TeslaCoilFx.cs,CoilLink.cs,CoilLinkMath.cs,PrismTower.cs,PrismTowerModel.cs,PrismTowerFx.cs,PrismForward.cs,PrismForwardMath.cs,PrismFireEvent.cs,PrismHitSound.cs,DeviceHeadBarExt.cs,DeviceHoverContent.cs,DeviceHoverRow.cs,HoverIcons.cs}`
- Delete: `EG\SurvivalLog.EndlessGuard.Tests\{CoilLinkMathTests.cs,PrismForwardMathTests.cs}`
- Modify: `EG\SurvivalLog.EndlessGuard\{DeviceXpRuntime.cs,ArrowTowerModel.cs,EndlessGuardPlugin.cs}`、`EG\SurvivalLog.EndlessGuard.Tests\SurvivalLog.EndlessGuard.Tests.csproj`

**Interfaces:**
- Consumes: 任务 7 的公共代码与 `DeviceXpRepairRule`。
- Produces: 不含任何线圈 / 光棱塔 / BiteByAll 代码的囤鼠桃园；测试总数 165（246 − 迁走的 88 + 登记表 7）。

- [ ] **Step 1: `DeviceXpRuntime.cs` 删线圈与 BiteByAll 分支**（spec §7.2；按符号定位，括号内是源仓行号）

- `CoilFired` 事件（97）及其注释。
- `EnsureBiteRuleCoverage`：`TowerZombieTypeIds()`（347–355）、`BiteByAllMarker`（345）；290–296 行的 BiteByAll 循环；302 行 `if (d.BiteByAll) continue;`；幂等判定（262 行）保持「本 mod 登记的设备全部已覆盖」的语义。注释块（217–234）里提到线圈与 BiteByAll 的句子删掉。
- `TakeDamagePatch`：`Ctx.Tracked` 字段、前缀里的 `|| !ModDevices.BiteByAll(baseCfg)`（804）、后缀里的 `if (!ctx.Tracked) { … }`（819）、`TraceBiteByAllDamage` 与 `_biteByAllTracedAt`（825–837）。
- `FireDevicePatch`：`CoilFire` / `CoilHitIds` / `CoilHitPos` / `CoilCost` / `CoilCostDone` / `_coilFireTraced`（853–862）；前缀里的线圈开窗段（886、888–892）；后缀里的关窗与发事件段（928–929、940–946）。经验快照、击杀追加、`DeviceFired` 事件原样保留。
- 整类删除：`ZombieTakeHpDamagePatch`（973–996）、`ConsumeStoredPowerPatch`（1002–1019）、`RecordFireConsumptionPatch`（1021–1032）、`DeviceBiteDamagePatch`（1074–1089）。
- `ApplyZombieBitePatch`：`BitingZombie` 字段、它的注释（1044–1045）、`Prefix` 方法与后缀第一句 `BitingZombie = null;`（1051、1055）；尖刺反伤入账部分原样保留。

- [ ] **Step 2: `ArrowTowerModel.cs` 去掉线圈 / 光棱塔分发**——删除源仓 286–297 行两个分支，`SupplyCore` 只认 `ArrowTower.ResName`。

- [ ] **Step 3: `EndlessGuardPlugin.cs` 收尾**

- 删除任务 7 临时加的 `ModDevices.Register(TeslaCoil.Def)` 与 `ModDevices.Register(PrismTower.Def)`。
- 删除源仓 96 行 `DeviceHoverContent.Register(CoilLink.HoverBuffs);`。
- 主 ticker 删除 `TeslaCoil.OnStep` / `CoilLink.OnStep` / `PrismTower.OnStep` 三步（131–133）；最终顺序：`ScavengePlans.OnConfigStep` → `DeviceXpRuntime.OnStep` → `ArrowTower.OnStep` → `DeviceRepairRule.OnStep` → `DeviceXpRepairRule.OnStep`。
- 快 ticker 只留 `if (ArrowTower.TryInjectFast()) Retire(trace: true);`（删除 162–163 行）。
- `Load()` 末尾的 trace 与 `Log.LogInfo` 文案不动。

- [ ] **Step 4: 删除文件与测试链接**

Run: `git rm -q SurvivalLog.EndlessGuard/{TeslaCoil,TeslaCoilModel,TeslaCoilFx,CoilLink,CoilLinkMath,PrismTower,PrismTowerModel,PrismTowerFx,PrismForward,PrismForwardMath,PrismFireEvent,PrismHitSound,DeviceHeadBarExt,DeviceHoverContent,DeviceHoverRow,HoverIcons}.cs SurvivalLog.EndlessGuard.Tests/{CoilLinkMathTests,PrismForwardMathTests}.cs`

测试 csproj 删掉 `CoilLinkMath.cs` 与 `PrismForwardMath.cs` 两行链接。

- [ ] **Step 5: 走读确认规则串的写法**——`EnsureBiteRuleCoverage` 仍是「读当前串 → 只补自己缺的 → 写回」（Review Focus 1）。

- [ ] **Step 6: 验证**

Run: `"$DOTNET" build SurvivalLog.EndlessGuard/SurvivalLog.EndlessGuard.csproj -c Release --nologo | tail -3`
Expected: `0 个错误`。

Run: `"$DOTNET" test SurvivalLog.EndlessGuard.Tests/SurvivalLog.EndlessGuard.Tests.csproj --nologo -v q | tail -1`
Expected: `已通过! - 失败: 0，通过: 165，已跳过: 0，总计: 165`。

Run: `grep -rnE "TeslaCoil|PrismTower|PrismForward|PrismFireEvent|PrismHitSound|CoilLink|CoilFire|DeviceHeadBarExt|DeviceHoverContent|DeviceHoverRow|HoverIcons|BiteByAll|99006|99007" SurvivalLog.EndlessGuard/*.cs`
Expected: 无输出。

- [ ] **Step 7: 提交**

```bash
git add -A
git commit -m "refactor：剥离磁暴线圈、光棱塔与被全部僵尸咬规则（迁至 RedAlertTowers）"
```

---

### Task 9: 清理资源、资产工程与迁走的文档

**Files:**
- Delete: `EG\SurvivalLog.EndlessGuard\Resources\{eg_tesla_coil.png,eg_prism_tower.png,eg_buff_coil_link.png}`；`EG\ModShared\{TeslaFx*,PrismFx*}.cs`（8 个）；`EG\_tools\EGAssets\`、`EG\_tools\{fx_review.py,prism_review.py}`；任务 1 迁走的 5 篇文档与 `specs\assets\2026-12-01-prism-tower\`；未入库的 `EG\_candidates\`
- Keep: `EG\_tools\make_icon.py`（箭塔图标的裁切脚本）
- Modify: `EG\SurvivalLog.EndlessGuard\SurvivalLog.EndlessGuard.csproj`、`EG\.gitignore`、`EG\ModShared\README.md`（恢复为中枢副本）

**Interfaces:**
- Consumes: 任务 3 已把资产工程复制到红警仓。
- Produces: 囤鼠桃园 dll 不再含任何线圈 / 光棱塔资源。

- [ ] **Step 1: 核对红警仓副本齐全后再动源仓**

Run: `du -sh "$RA/_tools/EGAssets/Assets/TeslaCoilExternal/textures" "$RA/_tools/EGAssets/Assets/PrismTowerExternal/textures"; ls "$RA/_tools/EGAssets/BundleOutput"`
Expected: 约 59M 与 58M；两个模型包文件都在。不满足就停。

- [ ] **Step 2: 删除跟踪文件**

Run:

```bash
git rm -q SurvivalLog.EndlessGuard/Resources/{eg_tesla_coil.png,eg_prism_tower.png,eg_buff_coil_link.png}
git rm -q ModShared/{TeslaFxCoilArcs,TeslaFxGeo,TeslaFxMeshes,TeslaFxPainter,TeslaFxRig,PrismFxGeo,PrismFxRig,PrismFxPainter}.cs
git rm -q -r _tools/EGAssets _tools/fx_review.py _tools/prism_review.py docs/superpowers/specs/assets docs/superpowers/specs/2026-11-29-coil-link-damage-design.md docs/superpowers/specs/2026-12-01-prism-tower-design.md docs/superpowers/specs/2026-12-03-defense-towers-design.md docs/superpowers/plans/2026-11-29-coil-link-damage.md docs/superpowers/plans/2026-12-01-prism-tower.md
```

- [ ] **Step 3: 清理未入库的残留**——`_tools\EGAssets` 下未入库的 `Library`、贴图等目录 git 不会删。Run: `rm -rf _tools/EGAssets _candidates`（`_candidates` 是线圈自测的审核出图，可再生）。

- [ ] **Step 4: csproj 与 `.gitignore`**

csproj 删除 4 行 `EmbeddedResource`（源仓 30–33 行：两张图标、buff 图标、线圈模型包）。随之用不到的 interop 引用（`UnityEngine.UI`、`UIModule`、`TextRenderingModule`、`ImageConversionModule`、`AssetBundleModule`）删不删由执行者定，留着无害。`.gitignore` 删掉 EGAssets 段（源仓第 3 行起至 `_candidates/` 行），只留 `bin/`、`obj/`、`release/`。

- [ ] **Step 5: `ModShared\README.md` 恢复为中枢副本**

Run: `cp "$ROOT/suite/ModShared/README.md" ModShared/README.md`

- [ ] **Step 6: 验证**

Run: `"$DOTNET" build SurvivalLog.EndlessGuard/SurvivalLog.EndlessGuard.csproj -c Release --nologo | tail -3`
Expected: `0 个错误`。

Run: `ls -la SurvivalLog.EndlessGuard/bin/Release/SurvivalLog.EndlessGuard.dll | awk '{print $5}'; diff -r ModShared "$ROOT/suite/ModShared"; ls _tools`
Expected: dll 小于 500000 字节；`diff` 无输出；`_tools` 下只剩 `make_icon.py`。

- [ ] **Step 7: 提交**

```bash
git add -A
git commit -m "chore：清理线圈与光棱塔的资源、特效源码、资产工程与迁走的文档"
```

---

### Task 10: 囤鼠桃园文档与清单同步

**Files:**
- Modify: `EG\README.md`（CRLF）、`EG\SurvivalLog.EndlessGuard\README.md`（CRLF）、`EG\ReleaseREADME.md`（LF）、`EG\SurvivalLog.EndlessGuard\CHANGELOG.md`（CRLF）、`EG\SurvivalLog.EndlessGuard\modcenter.json`（LF）、`EG\SurvivalLog.EndlessGuard\DESIGN.md`（CRLF）

**Interfaces:**
- Consumes: 任务 7–9 的最终形态。
- Produces: 对外交档与实际功能一致；版本号仍待作者定。

- [ ] **Step 1: `CHANGELOG.md`「未定号」节的三个条目替换为**（内容固定）

```markdown
- **调整：磁暴线圈、光棱塔迁出至新 mod「红警防线」（RedAlertTowers）**：两件红警系列防御设施及其联动增伤、接力支援网、扩散、模型与特效改由独立 mod 提供，需另行安装（下载见套件发布渠道）。**存档里已摆磁暴线圈或已买「磁暴线圈包裹」的玩家请务必同时安装红警防线**，否则这些设备会因找不到配置而无法正常工作。箭塔与防御设备经验升级不受影响，仍由本 mod 提供。
- **修复：箭塔移植藤蔓后，悬浮不再显示名字与耐久条、Alt 选不中**：官方只在「这件家具当前有可用操作按钮，或绑定了事件」时才显示悬停名字；箭塔没有事件，装上藤蔓后按钮消失就再也显示不出来。现在箭塔始终可以悬浮查看。
- **调整：箭塔不再提供开关**：装上 mod 即生效，不想要就卸载。`Defense.ArrowTowerEnabled` 已撤除，cfg 文件里残留的旧键自动忽略，无需手清。
```

- [ ] **Step 2: `README.md`（根目录）**

- 删除第 20 行（磁暴线圈联动增伤）与第 80 行（Tesla coil link damage）。
- 第 65 行「旧版本说明」里 `防御设备（箭塔、磁暴线圈、光棱塔）不设开关` 改为 `箭塔不设开关`，并在该行末尾补一句：`磁暴线圈、光棱塔已于 2026-12-04 迁至独立 mod「红警防线」（RedAlertTowers）。`
- 第 86 行 `the defense devices (arrow tower, tesla coil, prism tower) have no switches` 改为 `the arrow tower has no switch`。
- 第 90 行 Ska-Ara 署名整行删除（本 mod 不再分发这两个模型）。
- 第三节「安全与还原」末尾加一条：`- 磁暴线圈、光棱塔已迁至独立 mod「红警防线」（RedAlertTowers），本 mod 不再提供；已摆线圈的存档请同时安装红警防线。旧版留下的 BepInEx\plugins\EndlessGuard\assets\ 目录可手动删除。`

- [ ] **Step 3: 其余五个文件**

| 文件 | 改动 |
|---|---|
| `SurvivalLog.EndlessGuard\README.md` | 第 69 行 Ska-Ara 署名整行删除 |
| `ReleaseREADME.md` | 「署名」节（34–36 行：标题、署名、其后空行）整节删除；「注意事项」加一条：`已摆磁暴线圈或已买「磁暴线圈包裹」的存档，请同时安装红警防线（RedAlertTowers）` |
| `modcenter.json` | `summary` 改 `无尽模式永不沦陷 + 11 条后期拾遗规划 + 防御设备经验升级 + 新防御设备「箭塔」。`；`usage.intro` 改 `无尽模式永不沦陷（拦新沦陷、读档复活已沦陷点、清倒计时），附 11 条后期拾遗规划、防御设备经验升级，以及新防御设备「箭塔」。`；`sections[0].bullets[2]` 改 `防线 Lv4 工作台解锁新设备「箭塔」（高攻速远射程单体）` |
| `DESIGN.md` | ① 删 §1 的功能 7、8（18–19 行）与 §2.9、§2.10 全文（156–222 行），原位留一节 `### 2.9 磁暴线圈与光棱塔（已迁出）`，三句话：2026-12-04 迁至 `survivallog-mods/RedAlertTowers`；设计见该仓 `DESIGN.md` 与 `docs/superpowers/specs/`；两 mod 的公共代码与同装纪律见红警仓的 `DefenseShared/` 与 `docs/adr/0002-*.md`。② §3 代码结构表：删掉迁走的各行（`CoilLinkMath`、`CoilLink`、`DeviceHoverContent`、`HoverIcons`、`DeviceHoverRow`、`DeviceHeadBarExt`、`DeviceRepairRule`、`ModShared/PrismFx*`），表末加三行——`DefenseShared/`（7 个源文件 + 1 个单测，与红警仓逐字节相同，改动源是红警仓；含失联模型自愈 `DeviceModelHeal`，由 `ArrowTower.OnStep` 在表注入全绿后调用）、`DeviceXpRepairRule.cs`（派生等级行的修理条目与配方回退）。③ §4「不设开关、常开」那段的设备清单改为只有箭塔。④ §8 实证档案去掉 `FurnitureHeadBar::ShowHp`、`FurnitureHeadBar::OnLogicUpdate` 两行与线圈 / 光棱塔的非挂点调用。⑤ §9 末尾加一条 2026-12-04 的记录：本次拆分的范围、三条纪律（spec §8.2）、ID 段约定（spec §8.3）、`DefenseShared/` 的同步规则（改动源红警仓、`diff -r` 验证、入套后收进中枢） |

- [ ] **Step 4: 验证**

Run: `grep -n "线圈\|光棱\|Ska-Ara\|Tesla\|Prism" README.md SurvivalLog.EndlessGuard/README.md ReleaseREADME.md SurvivalLog.EndlessGuard/modcenter.json SurvivalLog.EndlessGuard/CHANGELOG.md`
Expected: 只剩有意保留的迁移说明——根 README 第 65 行那句与第三节新增的一条、CHANGELOG 三条、ReleaseREADME 新增的一条。

Run: `git ls-files --eol README.md SurvivalLog.EndlessGuard/README.md SurvivalLog.EndlessGuard/CHANGELOG.md SurvivalLog.EndlessGuard/DESIGN.md`
Expected: 四个文件仍是 `i/crlf w/crlf`。

- [ ] **Step 5: 提交**

```bash
git add -A
git commit -m "docs：囤鼠桃园文档与清单同步拆分（线圈、光棱塔迁出）"
```

---

### Task 11: suite 挂点登记（moddeps.json）

**Files:**
- Modify: `ROOT\suite\tools\gamekb\moddeps.json`（只改不提交，见 Global Constraints）

**Interfaces:**
- Consumes: 任务 4、5 的补丁类（Harmony 目标的权威来源）。
- Produces: `RedAlertTowers` 条目，供游戏版本更新时核对（`docs/07-游戏资料库gamekb.md` §7）。

- [ ] **Step 1: EndlessGuard 条目**

`harmony` 数组删掉 `FurnitureHeadBar` 的两项（`ShowHp`、`OnLogicUpdate`）；`apis` 数组删掉以 `CoilLink 在档位变化时` 与 `PrismForward 在 TowerCombatManager.FireDevice prefix` 开头的两项；`DeviceRepairRule 改写 GlobalSetting…` 那一项的文字改为 `DeviceRepairRule 改写 GlobalSetting TowerDeviceRepairHpPerUnit.Params3（追加本 mod 设备 99005 与派生等级行 99112..99155）; FindTowerDeviceRecipe postfix 派生行查不到配方时回退基础设备配方`。该条目原本就没登记箭塔与经验系统的挂点，本次不补。

- [ ] **Step 2: 新增 `RedAlertTowers` 条目**（放在 `EndlessGuard` 之后）

`harmony`（13 个参数个数，命名空间已对照游戏 dump 确认）:

```json
"harmony": [
  { "type": "GameCore.HotUpdate.Battle.Logic.Furniture", "method": "CanShowOnHit" },
  { "type": "GameCore.HotUpdate.Battle.Show.FurnitureHeadBar", "method": "ShowHp", "params": 4 },
  { "type": "GameCore.HotUpdate.Battle.Show.FurnitureHeadBar", "method": "OnLogicUpdate", "params": 1 },
  { "type": "GameCore.HotUpdate.Battle.Logic.TowerCombatManager", "method": "FireDevice", "params": 3 },
  { "type": "GameCore.HotUpdate.Battle.Logic.TowerCombatManager", "method": "ApplyZombieBite", "params": 1 },
  { "type": "GameCore.HotUpdate.Battle.Logic.TowerCombatManager", "method": "GetDeviceBiteDamage", "params": 2 },
  { "type": "GameCore.HotUpdate.Battle.Logic.Zombie", "method": "TakeHpDamage", "params": 1 },
  { "type": "GameCore.HotUpdate.Battle.Logic.PowerManager", "method": "ConsumeStoredPower", "params": 1 },
  { "type": "GameCore.HotUpdate.Battle.Logic.TowerDeviceComponent", "method": "RecordFireConsumption", "params": 2 },
  { "type": "GameCore.HotUpdate.Battle.Show.TowerDefenseShowManager", "method": "PlayStrikeFx", "params": 3 },
  { "type": "GameCore.HotUpdate.Battle.BattleResource", "method": "LoadGameObject", "params": 1 },
  { "type": "GameCore.HotUpdate.Battle.BattleResource", "method": "LoadGameObject", "params": 3 },
  { "type": "GameCore.HotUpdate.Battle.BattleResource", "method": "LoadGameObject", "params": 5 }
]
```

`configFields`：六张表各一项，`fields` 取该表被本 mod 写入的字段名——

| accessor | rowType | fields 的来源 |
|---|---|---|
| `_Config_TowerDevice_Dict` | `Config_TowerDevice` | `TeslaCoil.InjectTower`、`PrismTower.InjectTower` 赋值的字段，加 `CoilLink` 写的 `Attack` |
| `_Config_Furniture_Dict` | `Config_Furniture` | 两个 `InjectFurniture` |
| `_Config_Item_Dict` | `Config_Item` | 两个 `InjectItem` |
| `_Config_ProductionList_Dict` | `Config_ProductionList` | 两个 `InjectRecipe` |
| `_Config_DefenseLv_Dict` | `Config_DefenseLv` | `unlock_recipes`、`Info_Local` |
| `_Config_GlobalSetting_Dict` | `Config_GlobalSetting` | `Params3`（被咬规则串、修理算料串） |

字段名用 `grep -ohE '\b(t|f|i|p|lv4)\.[A-Za-z_][A-Za-z_0-9]+ ?=' SurvivalLog.RedAlertTowers/{TeslaCoil,PrismTower}.cs` 取并集后去重、去掉前缀，再与 `CoilLink.cs` 里写入配置行的字段核对。`nativeSigs` 为空数组。`apis` 写三条自由文本：`CoilLink` 写配置行并直调官方 `TowerDeviceComponent.OnInit` 重快照（原 EndlessGuard 条目那一项，去掉其中已不成立的「`Zombie.TakeHpDamage` 不挂」——红警仓对该方法挂了两个只读前缀）；`PrismForward` 的那一项同样去掉「不挂」的说法；`DeviceBiteRule 改写 GlobalSetting TowerZombieAttackDevice.Params3（追加 99006/99007 的全部僵尸类型条目）`。登记约定：`params` 记**游戏方法的总参数个数**（`PlayStrikeFx` 是 3，虽然后缀只用到前两个）。

- [ ] **Step 3: 验证**

Run: `node "$ROOT/suite/tools/gamekb/modcompat_check.js" "$ROOT/gamekb/2026-11-12_26615062" 2>&1 | grep -E "EndlessGuard|RedAlertTowers|RED"`
Expected: `EndlessGuard` 与 `RedAlertTowers` 两项都没有 RED。其他 mod 的红项与本次无关，只记录不处理。

Run: `git -C "$ROOT/suite" status --short`
Expected: 与任务开始前相比，只有 `tools/gamekb/moddeps.json` 的内容变了（该文件本来就在已修改列表里）。不提交。

---

### Task 12: 实机验证与收尾

**Files:**
- Deploy: `RA\SurvivalLog.RedAlertTowers\bin\Release\SurvivalLog.RedAlertTowers.dll`、`EG\SurvivalLog.EndlessGuard\bin\Release\SurvivalLog.EndlessGuard.dll` → `GAME\BepInEx\plugins\`
- Modify（验证记录）: `RA\SurvivalLog.RedAlertTowers\DESIGN.md`、`EG\SurvivalLog.EndlessGuard\DESIGN.md`

**Interfaces:**
- Consumes: 任务 1–11 的产物。
- Produces: spec §11 七个实机场景的结论；不通过项回到对应任务修。

- [ ] **Step 1: 部署**

游戏必须已关闭。核对产物：`ls -la "$RA/SurvivalLog.RedAlertTowers/bin/Release/SurvivalLog.RedAlertTowers.dll" "$EG/SurvivalLog.EndlessGuard/bin/Release/SurvivalLog.EndlessGuard.dll"`——前者大于 9.4 MB、后者小于 0.5 MB，且修改时间都晚于各自仓的最后一次提交。然后把两个 dll 复制到 `GAME\BepInEx\plugins\`（覆盖同名旧文件；目录里 ModCenter 留下的 `*.dll.bak-*` 不动）。复制一份测试存档备用——最好是 v1.8.0 下已经摆了磁暴线圈、箭塔，并把沙包升过级的存档。两份自证文件：`GAME\BepInEx\RedAlertTowers_trace.txt`、`GAME\BepInEx\EndlessGuard_trace.txt`。

- [ ] **Step 2: 逐项验证**（spec §11 的表；每项记「通过 / 不通过」和关键 trace 行）

| 编号 | 做法 | 通过标准 |
|---|---|---|
| V1 | 两个 mod 同装进档 | 线圈摆下、开火链电、联动 buff 图标随台数变化；光棱塔支援网、扩散、命中音；两者可修理、可被全部僵尸咬、装藤蔓后可悬浮与 Alt 选中；退回主菜单再读档模型自愈 |
| V2 | 把 `SurvivalLog.EndlessGuard.dll` 移到 `GAME\BepInEx\_disabled\` 后进档 | 同 V1；trace 没有 `[Tower] model heal gave up` |
| V3 | 还原囤鼠桃园、把 `SurvivalLog.RedAlertTowers.dll` 移到 `_disabled\` 后进档 | 箭塔摆下、升级、修理、被咬、悬停；沙包升级换行后仍可修理、可被咬、可悬浮；沦陷拦截与拾遗规划照常 |
| V4 | 两个都装，分别把 cfg 的 `General.Enabled` 改 false 进档 | 关红警防线不影响箭塔与经验；关囤鼠桃园不影响线圈 / 光棱塔 |
| V5 | 删掉 `GAME\BepInEx\plugins\RedAlertTowers\assets\` 后重启进档 | 目录自动重建，trace 有 `[Prism] bundle extracted`，光棱塔模型正常 |
| V6 | 把 `SurvivalLog.RedAlertTowers.dll` 移到 `_disabled\`，用含已摆线圈的存档进档 | 记录实际现象（读档是否正常、线圈显示成什么）——这是 spec §9 第 4 条发版文案的依据 |
| V7 | 两个都装，进档后看两份 trace | `[RA] biteRule +N 条`、`[Repair] hpPerUnit +N 条`、`[XP] biteRule +N 条`、`[XP] repair hpPerUnit +N 条` 各出现一次，没有新增告警；线圈与箭塔实际可修、可被咬 |

- [ ] **Step 3: 记录结果**

把结论写进红警仓 `DESIGN.md` 的「验证状态」节与囤鼠桃园 `DESIGN.md` §9 本次记录的末尾（各场景一行：编号、结论、日期）。V6 的现象单独写给作者。不通过的项回到对应任务修复后重测该场景。

- [ ] **Step 4: 提交（只提交文档记录）**

```bash
# 在 EG
git add SurvivalLog.EndlessGuard/DESIGN.md && git commit -m "docs：拆分实机验证记录"
# 在 RA
git add SurvivalLog.RedAlertTowers/DESIGN.md && git commit -m "docs：红警防线实机验证记录"
```

- [ ] **Step 5: 收尾（由作者决定，本计划不自动执行）**

两个分支的合并；两个版本号的定号（改 csproj `<Version>`、插件 `Version` 常量、CHANGELOG 小节标题）；创建 GitHub 仓 `survivallog-mods/RedAlertTowers` 并推送；**发版顺序先红警防线、后囤鼠桃园**；suite 仓的提交；入套登记（spec §10 的「本次不做」清单）。
