# 更新记录（CHANGELOG）

本文件由 `.github/workflows/upstream-sync-cn.yml` 在每次检测到上游新版本并完成
自动汉化、本地化优化、编译与发布后自动追加，记录每个 CN 版本的：

- 上游基线版本、提交与发布时间
- 自动本地化结果（overlay 覆盖数、翻译覆盖率、翻译记忆库自动补全数、待翻译键）
- 本次自动构建/发布的 CN 插件与发布产物

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号格式为 `v<上游版本>-cn`。

## [v1.6.1-cn] - 2026-12-30

- **上游基线**：`MordWraith/Gamehelper` v1.6.1（上一基线 v1.6.0）；提交 `7c3eb84874`，2026-12-30T00:57:56Z；说明：Gordin sync

### 自动本地化与优化

- 已应用中文 overlay 的插件：18/37 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1172/1176 键（99.66%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 1531 条）
- 根目录主程序语言文件：241/241 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`AffinityFlow`, `AreaTracker`, `Atlas`, `AtlasRecruits`, `AtlasWorldMap`, `AutoPotion`, `CampaignHelper`, `ExchangeHelper`, `Inspector`, `ItemHighlight`, `LootTracker`, `LootValuePlus`, `MapKillCounter`, `McpBridge`, `QuickStash`, `RecruitTracker`, `SquireInfo`, `WellWise`, `Wisps`, `XPBar`
- 仍待人工翻译：4 键（运行时自动回退英文，可在下次提交中补充 `localization/overlays/` 或 `localization/tm/zh-CN.json`）
  - `HealthBars`：4 键（`settings.show_rage_darkness`、`settings.anchor_self_to_screen`、`settings.screen_offset`、`settings.screen_offset.tooltip`）

### 自动构建与发布

- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 合并上游 `v1.0.1` 全量功能（延后兑换标记/分类搜索目录/符文大师与符文锻造传奇独立定价/可选诊断定价）并重构为无外部依赖的内存 PCM 提示音（支持音量调节、自定义 WAV 与延后命中提醒）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.6.1.zip`、`PoE2-GameHelper-CN-Plugins-1.6.1.zip`

## [v1.6.0-cn.2] - 2026-12-28

- **上游基线**：`MordWraith/Gamehelper` v1.6.0（上一基线 v1.6.0）；提交 `81011bbe65`，2026-12-28T05:45:21Z；说明：Gordin Sync

### GameHelper 1.6.0（GH2 3.1.0）中文适配版 · 全量简体化与 43 款插件集成

- **上游同步至 `MordWraith/Gamehelper v1.6.0` + `Gordin/GameHelper2 v3.1.0`**（PoE 2 `1.0.1`）：
  - **`Radar` 多项增强与修复**：新增识别 `Steppe` 与 `Mire` Boss 竞技场（新 Boss 竞技场默认橙色路径），抵达预估深渊坑后自动隐藏图标与路径，修复尾随下划线阿兹莫里鬼火路径识别，防止重载覆盖自定义 Boss 列表，修复手柄模式地图层移位并新增地图诊断复制按钮。
  - **`PoBCompare` 增强**：支持悬停天赋树节点实时预览改动，改进武器基底伤害、行内物品名与时间迷失珠宝（Time-Lost Jewel）半径读取。
  - **核心反膨胀修复持久化**：`GhSimplifier` 直接对 `GameHelper.dll` 注入 `JsonHelper.CreateOrLoadJsonFile<T>` 的 `ObjectCreationHandling.Replace` IL 补丁，跨版本根治 `core_settings.json` 列表重启翻倍膨胀，同时完整保留 `MordWraith 1.6.0` 隐藏 Gordin 独立更新页与启动器防覆盖机制。
- **独立插件**：`Atlas 1.0.18`、`RunecraftHelper 1.0.11`、`LootTracker 1.0.7`、`SekhemaHelper 1.0.1` 全量简体汉化。
- **16 款社区插件全量针对 GH2 3.1.0 编译与汉化**：`AtlasWorldMap 1.0.2`、`LootValuePlus 1.0.8`、`RemnantRunes 1.2.0`、`ItemHighlight 0.7.0`、`ExchangeHelper 1.4.0`、`WellWise`、`SquireInfo`、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`、`AtlasRecruits`、`OutpostHelper`、`RecruitTracker`。
- 整包含主程序和 **43 个插件**；插件包不含主程序，适用于已升级核心的用户。两包均不含任何个人配置、缓存、日志或备份。

### 自动本地化与优化

- 已应用中文 overlay 的插件：35/37 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：2170/2170 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 2129 条）
- 根目录主程序语言文件：241/241 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`CampaignHelper`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 合并上游 `v1.0.1` 全量功能（延后兑换标记/分类搜索目录/符文大师与符文锻造传奇独立定价/可选诊断定价）并重构为无外部依赖的内存 PCM 提示音（支持音量调节、自定义 WAV 与延后命中提醒）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.6.0.zip`、`PoE2-GameHelper-CN-Plugins-1.6.0.zip`

## [v1.6.0-cn] - 2026-12-28

- **上游基线**：`MordWraith/Gamehelper` v1.6.0（上一基线 v1.6.0）；提交 `81011bbe65`，2026-12-28T05:45:21Z；说明：Gordin Sync

### GameHelper 1.6.0（GH2 3.1.0）中文适配版 · 全量简体化与 43 款插件集成

- **上游同步至 `MordWraith/Gamehelper v1.6.0` + `Gordin/GameHelper2 v3.1.0`**（PoE 2 `1.0.1`）：
  - **`Radar` 多项增强与修复**：新增识别 `Steppe` 与 `Mire` Boss 竞技场（新 Boss 竞技场默认橙色路径），抵达预估深渊坑后自动隐藏图标与路径，修复尾随下划线阿兹莫里鬼火路径识别，防止重载覆盖自定义 Boss 列表，修复手柄模式地图层移位并新增地图诊断复制按钮。
  - **`PoBCompare` 增强**：支持悬停天赋树节点实时预览改动，改进武器基底伤害、行内物品名与时间迷失珠宝（Time-Lost Jewel）半径读取。
  - **核心反膨胀修复持久化**：`GhSimplifier` 直接对 `GameHelper.dll` 注入 `JsonHelper.CreateOrLoadJsonFile<T>` 的 `ObjectCreationHandling.Replace` IL 补丁，跨版本根治 `core_settings.json` 列表重启翻倍膨胀，同时完整保留 `MordWraith 1.6.0` 隐藏 Gordin 独立更新页与启动器防覆盖机制。
- **独立插件**：`Atlas 1.0.18`、`RunecraftHelper 1.0.11`、`LootTracker 1.0.7`、`SekhemaHelper 1.0.1` 全量简体汉化。
- **16 款社区插件全量针对 GH2 3.1.0 编译与汉化**：`AtlasWorldMap 1.0.2`、`LootValuePlus 1.0.8`、`RemnantRunes 1.2.0`、`ItemHighlight 0.7.0`、`ExchangeHelper 1.4.0`、`WellWise`、`SquireInfo`、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`、`AtlasRecruits`、`OutpostHelper`、`RecruitTracker`。
- 整包含主程序和 **43 个插件**；插件包不含主程序，适用于已升级核心的用户。两包均不含任何个人配置、缓存、日志或备份。

### 自动本地化与优化

- 已应用中文 overlay 的插件：34/37 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：2131/2131 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 2096 条）
- 根目录主程序语言文件：241/241 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`CampaignHelper`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.6.0.zip`、`PoE2-GameHelper-CN-Plugins-1.6.0.zip`

## [v1.5.26-cn.4] - 2026-12-28

- **上游基线**：`MordWraith/Gamehelper` v1.5.26（上一基线 v1.5.26）；提交 `52e85f877d`，2026-12-26T16:13:50Z；说明：Gordin Sync

### 中文修订版 · GH2 3.0.14 内核、5 款插件上游同步升级与全量简体汉化

- **主程序内核 `GH2 3.0.14`**（保留 `1.5.26` 启动器兼容与版本标识）：同步上游技能荣耀值（`PlayerBuffBar` / `AutoHotKeyTrigger`）、`LootValue` 战争战利品估价、`Radar` 手柄与深渊坑去重修复、`Buffs.StatusEffects` 原始名合并，并保留 `JsonHelper` 反序列化列表去重修复（根治 `core_settings.json` 重启翻倍膨胀）。
- **独立插件同步升级**：
  - `Atlas` `1.0.16` → **`1.0.18`**（新增 14 键，410/410 全覆盖）：不再每帧重算路线、拖动星图增量读取+异步存盘大幅降低帧耗时；新增未查看藏身处 NEW 标记与高价值奖励横幅提醒、内容/目标与招募阶层筛选，移除重复旧势力声望窗。
  - `RunecraftHelper` `1.0.10` → **`1.0.11`**（新增 2 键，192/192 全覆盖）：新增按插槽数保留石碑并在符文策略下作为路线锚点。
  - `LootTracker 1.0.7`、`SekhemaHelper 1.0.1` 保持最新。
- **16 款社区插件同步升级与简体汉化**：
  - `AtlasWorldMap` `1.0.0` → **`1.0.2`**（新增 11 键，32/32）：联动 `Atlas`「我的分组」最短路线规划与实时侧栏开关，修复滚动 `EndChild` 绘制异常。
  - `LootValuePlus` `1.0.7` → **`1.0.8`**（新增 1 键，65/65）：新增无名先知（Nameless Seer）赠礼传奇估价覆盖层。
  - `RemnantRunes` `1.0.7` → **`1.2.0`**（源码全量简体化）：新增星图岛屿传闻 20 条评级与筛选、S+ 海船金色光环与悬停预览已知岛屿、已激活/重随石碑静默与精准符文图标高亮。
  - 其余 13 款（`ItemHighlight 0.7.0`、`ExchangeHelper 1.4.0`、`WellWise`、`SquireInfo`、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`、`AtlasRecruits`、`OutpostHelper`、`RecruitTracker`）全部保持最新并针对 `GH2 3.0.14` 编译。
- 整包含主程序和 **43 个插件**；插件包不含主程序，适用于已升级核心的用户。两包均不含任何个人配置、缓存、日志或备份。

### 自动本地化与优化

- 已应用中文 overlay 的插件：34/37 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：2129/2129 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 2062 条）
- 根目录主程序语言文件：206/206 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`CampaignHelper`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.26.zip`、`PoE2-GameHelper-CN-Plugins-1.5.26.zip`

## [v1.5.26-cn.3] - 2026-12-27

- **上游基线**：`MordWraith/Gamehelper` v1.5.26（上一基线 v1.5.26）；提交 `52e85f877d`，2026-12-26T16:13:50Z；说明：Gordin Sync

### 中文修订版 · 内核升级至 GH2 3.0.14、本地优化与 16 款社区插件整合

- **主程序内核升级至 `GH2 3.0.14`**（保留 `1.5.26` 启动器兼容与版本标识）：同步上游技能荣耀值（`PlayerBuffBar` / `AutoHotKeyTrigger`）、`LootValue` 战争战利品估价、`Radar` 手柄与深渊坑去重修复、`Buffs.StatusEffects` 原始名合并。
- **核心配置优化（上游 Bug 修复）**：修复 `JsonHelper` 反序列化列表追加导致 `core_settings.json` 中 `SpecialMiscObjPaths` / `MonstersPathsToIgnore` 每次重启翻倍膨胀的性能问题。
- **新增集成 16 款完整简体汉化社区插件**：`ItemHighlight`（物品规则高亮 `0.7.0`）、`AtlasRecruits`、`AtlasWorldMap`、`ExchangeHelper`、`LootValuePlus`、`OutpostHelper`、`RecruitTracker`、`RemnantRunes`、`SquireInfo`、`WellWise`（附 6.78 MB 词缀阶级库）、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`。
- **独立插件更新**：`LootTracker` 升级至 `1.0.7`（新增排除背包格子 3 条译文），其余保持 `Atlas 1.0.16`、`RunecraftHelper 1.0.10`、`SekhemaHelper 1.0.1`。
- 整包含主程序和 **43 个插件**；插件包不含主程序，适用于已升级核心的用户。两包均不含任何个人配置、缓存、日志或备份。

### 自动本地化与优化

- 已应用中文 overlay 的插件：34/37 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：2101/2101 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 2038 条）
- 根目录主程序语言文件：206/206 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`CampaignHelper`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.26.zip`、`PoE2-GameHelper-CN-Plugins-1.5.26.zip`

## [v1.5.26-cn.2] - 2026-12-27

- **上游基线**：`MordWraith/Gamehelper` v1.5.26（上一基线 v1.5.26）；提交 `52e85f877d`，2026-12-26T16:13:50Z；说明：Gordin Sync

### 中文修订版 · 插件更新

- 整包含主程序和 27 个插件。插件包不含主程序，适用于已有 1.5.26 的用户。两包均不含个人配置和备份。
- Atlas 1.0.16：补译 74 项，共覆盖 396 个英文键。与 Atlas2 二选一，请勿同时启用。
- LootTracker 1.0.6：更新个人与公会仓库页提示。SekhemaHelper 1.0.1：补齐塞克玛试炼助手说明。
- 符文制作助手改用独立版 RunecraftHelper 1.0.10。请先备份原插件和配置；新版不支持旧定制校准项。
- 主程序沿用 1.5.26 的 GH2 3.0.12 内核。技能荣耀值、战争战利品等为预置译文，不代表已升级至 3.0.14。

### 自动本地化与优化

- 已应用中文 overlay 的插件：20/23 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1681/1681 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 1719 条）
- 根目录主程序语言文件：206/206 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`CampaignHelper`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.26.zip`、`PoE2-GameHelper-CN-Plugins-1.5.26.zip`

## [v1.5.26-cn] - 2026-12-26

- **上游基线**：`MordWraith/Gamehelper` v1.5.26（上一基线 v1.5.25）；提交 `52e85f877d`，2026-12-26T16:13:50Z；说明：Gordin Sync

### 自动本地化与优化

- 已应用中文 overlay 的插件：17/23 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1124/1124 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 1456 条）
- 根目录主程序语言文件：206/206 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`Atlas`, `CampaignHelper`, `LootTracker`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编全部 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.26.zip`、`PoE2-GameHelper-CN-Plugins-1.5.26.zip`

## [v1.5.25-cn] - 2026-12-24

- **上游基线**：`MordWraith/Gamehelper` v1.5.25（上一基线 v1.5.24）；提交 `07b15eb24c`，2026-12-24T06:43:30Z；说明：Gordin Sync（同步 `Gordin/GameHelper2` v3.0.12 PoE 2 1.0.1 核心偏移与 LootValue 功能更新）；同步独立源 `yokkenUA/Atlas` 1.0.15、`yokkenUA/RunecraftHelper` 1.0.9 与 `yokkenUA/LootTracker` 1.0.4 语言资源

### 自动本地化与优化

- 已应用中文 overlay 的插件：17/23 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1255/1255 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 1579 条）
- 根目录主程序语言文件：206/206 键（100.0%），自动补全 0 键；更新 `settings.about.version` 为 `适用于 PoE2 1.0.1`
- 补译 `LootValue` 5 个新键（仓库页总价值、最低总价值阈值、千位简写、商店物品诊断与商店物品估价开关）并修复 `未监定` 错字；同步独立插件 `Atlas` 1.0.15（+10 键，共 322/322）、`LootTracker` 1.0.4（+16 键，共 104/104，仓库页收益追踪）与 `RunecraftHelper` 1.0.9（+4 键，共 190/190）
- 未随本次整包安装的插件（未计入覆盖率）：`Atlas`、`CampaignHelper`、`LootTracker`、`McpBridge`、`QuickStash`、`Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 升级 `plugins/LootValue` 同步上游 v1.5.25（仓库页总价值统计、商店物品估价、千位简写、地面标签传奇匹配与故障转移），同时保留中文客户端 `BaseItemTypeId` 路径映射与防 `Greater Exalted Orb` 15 倍汇率污染修复
- 使用 v1.5.25 `GameHelper.dll` / `GameOffsets.dll` 重编全部 11 个 CN 定制插件，同步 PoE 2 `1.0.1` 核心偏移
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- 通过 .NET 10 CLR `verify-load` 验证全部 25 个插件可正常加载（25 PASS, 0 FAIL）
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas 1.0.15、LootTracker 1.0.4、RunecraftHelper 1.0.9 和 RitualHelper 1.0.0 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.25.zip`、`PoE2-GameHelper-CN-Plugins-1.5.25.zip`

## [v1.5.24-cn] - 2026-12-21

- **上游基线**：`MordWraith/Gamehelper` v1.5.24（上一基线 v1.5.23）；提交 `45aa181cb9`，2026-12-21T18:34:56Z；说明：Added new Plugin PoBCompare. It uses PoB (doesn't have to be running)…

### 自动本地化与优化

- 已应用中文 overlay 的插件：16/22 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1172/1177 键（99.58%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 1497 条）
- 根目录主程序语言文件：206/206 键（100.0%），自动补全 0 键
- 未随本次整包安装的插件（未计入覆盖率）：`Atlas`, `CampaignHelper`, `LootTracker`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：5 键（运行时自动回退英文，可在下次提交中补充 `localization/overlays/` 或 `localization/tm/zh-CN.json`）
  - `Radar`：5 键（`settings.path_window`、`paths.title`、`paths.show`、`paths.hide`、`paths.unavailable`）

### 自动构建与发布

- 自动拉取上游整包，重编全部 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.24.zip`、`PoE2-GameHelper-CN-Plugins-1.5.24.zip`

## [v1.5.23-cn] - 2026-12-20

- **上游基线**：`MordWraith/Gamehelper` v1.5.23（上一基线 v1.5.22）；提交 `dd0ef503cd`，2026-12-20T09:47:25Z。上游已将若干插件拆分为独立安装；中文整包保留原有定制版。

### 简体中文修订（2026-12-21）

- 以 GH2 3.0.10 的实际包为准。主程序 206/206，整包插件 1172/1172，补齐此前待译的 71 键；不含独立插件及硬编码文字。
- 插件管理器新增 Git、安装更新、版本检查和日志提示。修复新版管理表格的中文名称显示；不修改内部插件标识。
- Radar 补全地图内容和精华等提示，Conquerors 将固定的后排第 3 格改为使用实际位置。按英文原文区分旧版位置和计价单位，检查中英文格式参数。
- 两个压缩包另附 Optional-zh-CN 语言目录：Atlas 1.0.8（287/287）、LootTracker 1.0.2（88/88）、RunecraftHelper 1.0.2（152/152）、RitualHelper 1.0.0（74/74）。四项以发布 ZIP 验证，不强制安装、不替换中文定制版。
- RunecraftHelper 1.0.2 的发行包比同一提交的源码多 18 个英文键，已补译。LootTracker 新版使用混沌石计价，1.5.20 回移包保留崇高石。

### 自动构建与发布

- 自动拉取上游整包，重编全部 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.23.zip`、`PoE2-GameHelper-CN-Plugins-1.5.23.zip`

## [v1.5.22-cn] - 2026-12-19

- **上游基线**：`MordWraith/Gamehelper` v1.5.22（上一基线 v1.5.21）；提交 `a14287cfec`，2026-12-19T20:19:24Z；说明：Merge remote main (release v1.5.22)

### 自动本地化与优化

- 已应用中文 overlay 的插件：16/22 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1162/1172 键（99.15%）
- 翻译记忆库自动补全上游新增键：3 个（记忆库条目 1426 条）
- 根目录主程序语言文件：145/206 键（70.39%），自动补全 3 键
- 上游已移除/改名的 overlay 插件（已跳过）：`Atlas`, `CampaignHelper`, `LootTracker`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：71 键（运行时自动回退英文，可在下次提交中补充 `localization/overlays/` 或 `localization/tm/zh-CN.json`）
  - `Radar`：10 键（`settings.map_content`、`settings.content_offset`、`settings.content_size`、`content.title`、`content.unknown_spirit`）

### 自动构建与发布

- 自动拉取上游整包，重编全部 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.22.zip`、`PoE2-GameHelper-CN-Plugins-1.5.22.zip`

## [v1.5.21-cn] - 2026-12-18

- **上游基线**：`MordWraith/Gamehelper` v1.5.21（上一基线 v1.5.20）；提交 `73a3203f94`，2026-12-18T14:20:37Z；说明：Yokken Update

### 自动本地化与优化

- 已应用中文 overlay 的插件：18/22 个（根目录主程序语言文件 overlay：已应用）
- 插件翻译覆盖率：1488/1488 键（100.0%）
- 翻译记忆库自动补全上游新增键：0 个（记忆库条目 1476 条）
- 清理上游已过时的旧键（如旧键结构残留）：129 个
- 根目录主程序语言文件：140/140 键（100.0%），自动补全 0 键
- 上游已移除/改名的 overlay 插件（已跳过）：`CampaignHelper`, `McpBridge`, `QuickStash`, `Wisps`
- 仍待人工翻译：0 键（全部键均有中文译文）

### 自动构建与发布

- 自动拉取上游整包，重编全部 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名
- `RitualHelper` 仅显示价格标签，已移除“诊断定价”多行调试文本（稀有度/底材/art/name/int）
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.21.zip`、`PoE2-GameHelper-CN-Plugins-1.5.21.zip`

## [v1.5.20-cn] - 2026-12-18

### 上游基线

- `MordWraith/Gamehelper` v1.5.20（提交 `dc1927824f`，2026-12-17T13:12:01Z）

### 全量插件上传与汉化修复

- 上游 `v1.5.20` 基础包 29 个插件，移除 3 个废弃插件后 **26 个** 全部完成中文化：11 个由本仓库源码构建（`EssenceDetector`、`RunecraftHelper`、`RitualHelper`、`StashValueByZx0`、`StashUtility`、`Hiveblood`、`LootValue`、`WSCrafter`、`Autopot`、`SimpleBars`、`NearestEnemyHighlight`），16 个通过中文 overlay 覆盖（`LootValue`/`StashUtility` 为源码构建 + overlay 双重保障）。
- 另为 13 个扩展/本地插件预置支持：`CampaignHelper`、`McpBridge`、`QuickStash`、`Wisps` 已内置 overlay（插件存在时自动生效），`CameraZoom`、`CampaignHelperRegex`、`DPSMeter`、`FollowBuddy`、`HeadhunterTracking`、`LootLedger`、`NPCShortcuts`、`Tracker`、`WhereAreYouGoing` 为原生中文。
- **语言文件修复（12 份 `zh-CN.json`，净增 406 条译文）**：补齐上游新增但未翻译的键，DLL 引用键覆盖率由 1005/1365 提升至 1365/1365：
  - 根目录 `Localization/zh-CN.json` 补齐 `settings.tools.offset_helper`；
  - `Atlas`（105→256 键）、`Atlas2`（11→29）、`AutoHotKeyTrigger`（98→99）、`Conquerors`（24→26）、`LootTracker`（73→85）、`LootValue`（37→57）、`PickupHelper`（26→27）、`PlayerBuffBar`（66→67）、`Radar`（109→111）、`RunecraftHelper`（88→135）；
  - `StashUtility` 按当前 `stashutility.*` 键结构重建 `zh-CN.json`（150 键，移除 129 个旧结构残留键）。
- **纯英文插件重写为本地化架构（4 个）**：`Autopot`（73 键）、`SimpleBars`（70 键）重写为 `PluginText` + `Localization/{en-US,zh-CN}.json`；`Hiveblood`（33 键）、`StashValueByZx0`（32 键）同样接入 `PluginLocalization` 并补齐中英文语言文件。
- **部分英文界面全中文化（2 个）**：`WSCrafter` 自动化状态/调试窗口/表格列/通货与稀有度标签，`NearestEnemyHighlight` 「最近敌人调试」窗口与提示。
- 6 个重写插件均通过编译（0 错误）、反射加载（唯一 `sealed PCore<T>` 实现）与程序集引用一致性校验。

### 自动本地化与优化基础设施

- 新增 `localization/overlays/`（20 个上游插件 + `_root` 主程序中文覆盖）与 `localization/tm/zh-CN.json` 人工术语表（56 条）；构建时自动从上游/overlay 现有中英对照生成约 1455 条翻译记忆。
- 新增 `scripts/localize_upstream.py`：简体化后应用 overlay，清理上游过时旧键（本次清理 `StashUtility` 旧键结构 129 个，重建为 150 键），并用翻译记忆库自动补全上游新增键，输出 `localization-report.json`（本次插件键覆盖率 100%，1475/1475；根语言文件 140/140）。
- 新增 `scripts/update_changelog.py`：每次自动同步生成 CHANGELOG 条目与 Release Notes。
- 自动流水线由每 6 小时缩短为每 **30 分钟** 检查上游（并支持推送脚本/本地化/插件变更时立即校验），检测到新版本后自动拉取、重编 11 个 CN 插件、简体化、应用本地化、CLR 验证（本次 26/26 插件 PASS）、提交推送并发布 Release。

### 自动构建与发布

- 自动拉取上游整包，重编全部 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）
- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库
- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载
- 发布产物：`PoE2-GameHelper-CN-Full-1.5.20.zip`、`PoE2-GameHelper-CN-Plugins-1.5.20.zip`

### 后续修复：插件名称中文化与祭祀助手仅显示价格

- **插件名称中文化**：上游设置界面的插件列表直接显示程序集名（英文）。`GhSimplifier` 新增 `localize-names`（`convert` 时自动执行）：向 `GameHelper.dll` 的 `OverlayLocalization` 注入 `__CnPluginDisplayName(name) => T("plugin.display." + name, name)`，并只包裹 `SettingsWindow` 的 3 处显示调用（左侧导航、页面标题、插件管理表格），不影响页面 ID、复选框 ID 与配置键；根语言覆盖新增 40 个 `plugin.display.*` 中文名称（覆盖全部 39 个插件及 `AutoPot` 程序集名变体），无译文时自动回退原名。
- **祭祀助手仅显示价格**：移除 `RitualHelper` 的“诊断定价”多行调试文本（`Unique OK / base / art / name / int`、`NO PRICE`、`<MIN`）及对应设置项与语言键，祭祀格子上只保留价格数字与通货图标；`DiagnosePricing` 旧配置项自动忽略。
- 本地化脚本保留 `plugin.*` 元数据键（不再被 overlay 清理逻辑当作过时旧键删除）。
