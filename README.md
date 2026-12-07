# 红警防线 RedAlertTowers（Survival Log MOD）

> 作者 Night · 抖音 166660371 · 免费分享 · 数值行只在内存注入，不写游戏存档 / 不改游戏文件（详见第三节）
> 版本以本仓 csproj 为准；适配游戏版本以仓库兼容说明为准。

## 一、这是干什么的

复刻红警系列防御设施的独立 mod，首版带来两件重型防御塔——**磁暴线圈**与**光棱塔**（原自「无尽守卫 / 囤鼠桃园 EndlessGuard」拆分独立）。磁暴线圈主打高压多体闪电链与全场台数联动增伤；光棱塔主打接力支援合束与高阶扩散打击。另有发电设施**核电站**：摆在家里的反应堆，烧腐肉发电、还能储电，正好给这两座吃电大户供电。

## 二、功能清单

- **防御设备「磁暴线圈」**（ID 99006）：防线 Lv4 解锁，工作台配方「磁暴线圈包裹」（电线×9 + 集成电路×6 + 钢化玻璃×6），闪电链最多电击 5 只丧尸。基础攻击 24 / 间隔 2.2 s / 射程 6 格 / 耐久 180，待机耗电 5、每次开火一笔 20 电。
- **磁暴线圈联动增伤**：在场的磁暴线圈越多，每一台的伤害越高——2 台 120%、3 台 150%、4 台 200%、5 台 300%（封顶 5 台，不看距离，摆下就算）。拆掉一台就跟着降档，只剩 1 台恢复原伤害。鼠标悬停线圈时，名字与耐久条之间显示一个联动 buff 图标「⚡ Lv.N」（N=联动台数）。放、拆后 2 秒内生效；不写游戏存档。
- **光棱塔**（ID 99007，防线 Lv4，铁皮×3+木片+碎玻璃×4）：盟军光棱塔，单体直线光束，单塔射程 6 格、间隔 1.8 s、待机耗电 5、每发 40 电。5 格内的其他光棱塔接力支援开火塔（塔连塔，最多 8 座），每座支援塔让这一发伤害 +150% 基础、射程 +0.75 格（满配 12 格）、攻击间隔 -5%（满配 1.08 s），支援塔支援一次扣 20 电并重新走一遍攻击间隔；支援 ≥2 座时命中点 2 格内其他丧尸各受合束伤害的 30%+5%×支援数（满配 70%，364），带贴地冲击光波、散射光束与命中音效，扩散目标的血条同步下降。射程内没有丧尸的塔不当主塔。光束随支援数增粗，接力光束按塔逐段画。不进经验升级。不设开关，装上即生效。模型：Ska-Ara「Red Alert 2 - Allied Prism tower」（CC BY 4.0）。
- **核电站**（ID 99008，防线 Lv4，核心芯片×2 + 集成电路×10 + 电线×12 + 钢化玻璃×8 + 碳纤维板×4）：红警 2 核子反应炉的家居版，摆在家里「大」型地面位（和超大型燃油发电机同一种位置）。发电 +1600 / 10 游戏分钟（相当于 10 台超大型燃油发电机），储电 20000（相当于 2.5 台超大型储电装置），自带 8 格燃料仓。只烧腐肉条 / 腐肉块 / 腐肉排（别的燃料不收，腐肉也进不了官方的发电机、暖炉、灶台），一块满功率分别约烧 8 游戏小时 / 25 游戏小时 / 3 个游戏日。用法：点核电站 →「发电机面板」→ 把腐肉拖进燃料槽 → 开机，可设「储电低于 N% 自动开机」。官方的发电机天赋（柴油匠人、省油心得、扩容改装）对它同样生效。不设开关，装上即生效。模型是红警 2 原版像素图的体素复刻。
- **共同约定**：两座防御塔均为防线 Lv4（「工事技师」）解锁、需供电、可被全部僵尸啃咬（每口伤害 = 该僵尸攻击力）、不进经验升级；悬停显示名字与耐久条，可修理、搬动、拆除、移植藤蔓；不设功能开关，装上即生效。

## 三、安全与还原

- 不改游戏文件：配置行与数值全部只在进程内存里注入，不写游戏存档，删 dll 读档即还原官方原样。
- **卸载前先拆掉存档里的磁暴线圈、光棱塔和核电站**：存档里已放置的设施会引用本 mod 注入的设备 ID，先拆掉再卸载可避免残留失效条目。
- 与「囤鼠桃园（EndlessGuard）」同装不冲突、互不依赖，两边各自独立运行。设备经验升级与箭塔属于囤鼠桃园，不在本 mod 内。
- 曾安装过囤鼠桃园 v1.8.0 并摆放了磁暴线圈或买了包裹的玩家：本 mod 沿用全部设备 ID、包裹与配方，装上即原样可用。

## 四、安装与卸载

**前置**：Steam 正版《生存日志》（AppID 4164790）+ BepInEx 6（IL2CPP）注入链（套件基座）。
- 把 `SurvivalLog.RedAlertTowers.dll` 放进 `<游戏目录>\BepInEx\plugins\`，重启游戏即生效。模型包已内嵌在 dll 内，首次启动自动解压到 `BepInEx\plugins\RedAlertTowers\assets\`，无需额外拷贝资源。

**卸载**：**先拆掉存档里的磁暴线圈、光棱塔和核电站**，再删掉 `BepInEx\plugins\SurvivalLog.RedAlertTowers.dll`；可再删 `BepInEx\plugins\RedAlertTowers\assets\` 目录。游戏更新后失效属正常，等适配新版即可；本 mod 不改任何游戏文件。

## 五、配置说明

配置文件：`BepInEx\config\com.local.survivallog.redalerttowers.cfg`（首次启动自动生成，用记事本可改）。两座防御塔和核电站都不设单独功能开关，只保留总开关。

| 节.键 | 默认 | 说明（人话） |
|---|---|---|
| General.Enabled | true | 总开关：false=停用本 mod 全部功能（重启后完全生效）。注意：存档里已摆的线圈 / 光棱塔 / 核电站在总开关关闭后同样没有配置行（等同于卸载本 mod），关闭前请先拆掉。核电站尤其注意：总开关关着读档时，这件家具会被游戏跳过并打一条官方错误日志，此时继续存档会永久丢失（连同料槽里的腐肉），关闭前请先拆掉。 |

## 六、English

**Red Alert Towers** — A standalone mod bringing iconic Red Alert defense structures to Survival Log. The initial release brought two towers: the **Tesla Coil** and the **Prism Tower** (split out from EndlessGuard); a power facility, the **Nuclear Reactor**, was added later — a home reactor that burns rotten meat to generate and store power for these power-hungry towers.

**Features**
- **Tesla Coil** (ID 99006, Defense Lv4; recipe: wire ×9 + IC ×6 + tempered glass ×6): chain lightning hitting up to 5 zombies (base ATK 24, 2.2s interval, 6-tile range, 180 HP, 5 standby power, 20 power per shot).
- **Tesla Coil Link Damage**: the more Tesla Coils are placed, the harder each one hits — 2 coils 120%, 3 150%, 4 200%, 5 300% (capped at 5, distance irrelevant). Removing one drops the tier; a lone coil deals base damage. Hovering a coil shows a link buff icon (⚡ Lv.N, N = linked coils) between its name and the durability bar. Takes effect within 2 seconds of placing or removing; never touches the game save.
- **Prism Tower** (ID 99007, Defense Lv4; recipe: iron sheet ×3 + wood chip ×1 + broken glass ×4): single-target straight beam (6-tile base range, 1.8s interval, 5 standby power, 40 power per shot). Up to 8 other Prism Towers within 5 tiles can relay-support the firing tower (chainable): each supporter adds +150% base damage, +0.75 range (up to 12 tiles), and -5% attack interval (down to 1.08s), spending 20 power and resetting its own cooldown. With ≥2 supporters, other zombies within 2 tiles of the impact point take 30% + 5%×N of the combined damage (up to 70% = 364) with ground shockwave, scatter beams, and hit SFX. Towers without targets in range never act as primary. Beam thickness scales with support count and relay beams render segment by segment.
- **Nuclear Reactor** (ID 99008, Defense Lv4; recipe: core chip ×2 + IC ×10 + wire ×12 + tempered glass ×8 + carbon fiber panel ×4): a household take on the Red Alert 2 Nuclear Reactor, placed on a "large" floor slot (the same kind as the extra-large fuel generator). Generates +1600 per 10 in-game minutes (as much as 10 extra-large fuel generators) and stores 20000 power (2.5 extra-large batteries), with 8 fuel slots. It burns rotten meat strips / chunks / slabs only — nothing else is accepted, and rotten meat still cannot go into official generators, heaters or stoves; at full output one piece lasts about 8 in-game hours / 25 in-game hours / 3 in-game days. Usage: click the reactor → "Generator Panel" → drag rotten meat into a fuel slot → start; optionally auto-start when stored power drops below N%. The official generator talents (efficiency, fuel saving, extra fuel slots) apply to it as well. No toggle, always on. The 3D model is a voxel replica of the original Red Alert 2 sprite.
- **Shared rules for both towers**: unlocked at Defense Lv4, power required, attackable by all zombie types, excluded from XP leveling, repairable / movable / dismantlable / vine-compatible, and always on with no per-feature toggles.

**Safety & Compatibility**
Config rows are injected in memory only — no game files modified, no custom save format. **Dismantle placed Tesla Coils, Prism Towers and Nuclear Reactors before uninstalling.** Fully compatible and independent from EndlessGuard (device XP leveling and Arrow Tower stay in EndlessGuard). Existing Tesla Coils and packages from EndlessGuard v1.8.0 continue to work seamlessly.

**Requirements / Install / Uninstall**
Survival Log (Steam AppID 4164790) + BepInEx 6 IL2CPP. Drop `SurvivalLog.RedAlertTowers.dll` into `BepInEx\plugins\` and restart the game (all 3D model bundles are embedded in the DLL and unpack to `BepInEx\plugins\RedAlertTowers\assets\` automatically). Uninstall: dismantle placed coils, prism towers and nuclear reactors in your save first, delete `SurvivalLog.RedAlertTowers.dll`, and optionally delete `BepInEx\plugins\RedAlertTowers\assets\`.

**Configuration**
Config file: `BepInEx\config\com.local.survivallog.redalerttowers.cfg`. Only contains `General.Enabled` (default `true`, master switch). Note: coils, prism towers and nuclear reactors already placed in a save lose their config rows when the master switch is off (same as uninstalling) — dismantle them before switching it off. The Nuclear Reactor deserves extra care: with the switch off, loading a save skips the furniture and the game logs an official error; saving again from there permanently loses the placed reactors together with the rotten meat in their fuel slots — dismantle them before switching it off.

**Credits**
By Night (Douyin 166660371). Free for personal use. Do NOT re-upload or redistribute anywhere without permission.
3D models "Red Alert 2 - Soviet Tesla coil" and "Red Alert 2 - Allied Prism tower" by Ska-Ara (https://sketchfab.com/ska-ara), licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/).
