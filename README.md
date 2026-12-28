# PoE2-GameHelper-CN

《流放之路 2》（Path of Exile 2 1.0+）GameHelper 插件简体中文适配与自研合集，配套全量插件汉化 overlay、翻译记忆库、自动简体化工具（`GhSimplifier`）与 GitHub Actions 上游自动同步构建流水线。

## GameHelper 1.6.0 中文版 / GH2 3.1.0

**[下载最新中文版](https://github.com/Chanchangaoshou/PoE2-GameHelper-CN/releases/latest)**

- **主程序同步至 `MordWraith/Gamehelper 1.6.0` + `Gordin/GameHelper2 v3.1.0`**：内置 `Radar`（Steppe/Mire Boss 竞技场、抵达后隐藏预估深渊坑、阿兹莫里鬼火修复、手柄地图诊断）、`PoBCompare`（悬停天赋树预览、基底伤害与时间迷失珠宝半径）与 `PlayerBuffBar`/`AutoHotKeyTrigger` 荣耀支持；保留 MordWraith 启动器并隐藏 Gordin 独立更新页防止误覆盖；`GhSimplifier` 自动对 `GameHelper.dll` 注入 `JsonHelper.ObjectCreationHandling.Replace` 补丁，跨版本根治 `core_settings.json` 列表重启膨胀。
- **整包 Full**：含 `GH2 3.1.0` 主程序和 **43 个插件**，适合新安装或整包升级。**插件包 Plugins**：含 30 个编译/独立中文插件及 `AutoHotKeyTrigger`、`PlayerBuffBar`、`Radar`、`PoBCompare` 译文，不含主程序。两包都不附个人配置、缓存、日志或备份。
- 独立插件集成 `Atlas 1.0.18`（非每帧重算路线与增量读取/异步存盘性能优化、藏身处 NEW/高价值提醒、筛选增强）、`RunecraftHelper 1.0.11`（按插槽数保留石碑）、`LootTracker 1.0.7`（排除背包格子）和 `SekhemaHelper 1.0.1`；另集成 **16 款完整简体汉化社区插件**（均针对 `GH2 3.1.0` 编译，含 `AtlasWorldMap 1.0.2`、`LootValuePlus 1.0.8`、`RemnantRunes 1.2.0`、`ItemHighlight 0.7.0`、`ExchangeHelper 1.4.0`、`WellWise`、`SquireInfo`、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`、`AtlasRecruits`、`OutpostHelper`、`RecruitTracker`）。同类重叠插件请在插件管理中按需单选启用。
- 若单独更新插件，可按[语言恢复说明](localization/standalone/README.md)复制对应文件。不要将 `Optional-zh-CN` 整个目录覆盖到 `Plugins`。

### 1. 中文适配与重写项目（本版构建其中 10 个）

| 插件 | 类型 | 核心适配、修复与汉化 |
| :--- | :--- | :--- |
| `EssenceDetector` | 自研 | 剧情/异界四层内存精华检测、左上角词缀与野兽精魂保留悬浮窗、18px 字体自适应 |
| `RunecraftHelper` | 旧定制版源码，本版不编入 | 修复大地图 Z 轴错位、3D 视锥翻转、超宽屏/Radar 校准同步、Stat 13235 与墙边安全余量、全简体化 |
| `RitualHelper` | 修复+汉化 | 同步 PoE 2 `1.0.0c` 祭祀网格 `[80, 13]` 路径、修复 `Greater Exalted Orb` 15 倍汇率污染、`BaseItemTypeId` 语言无关路径映射、防背包误抓、堆叠计价与 `chaos.png` 图标修复；仅显示价格标签（已移除诊断定价多行调试文本） |
| `StashValueByZx0` | 修复+汉化 | 修复 1.0 槽位偏移 `1272 -> 1248` 动态探测、自动迁移旧赛季、精确汇率与中文映射 |
| `StashUtility` | 修复+汉化 | 修复繁简中文客户端引路石 `MapKeyTier15`/`階級` 阶数解析为 0 导致的高亮失效，补强珠宝/石板中文与路径兼容，全量简体语言文件 |
| `Hiveblood` | 重写+汉化 | 正则扩展匹配繁简中文「巢裔之血」与全角冒号/倒置语序，全界面中文化 |
| `LootValue` | 修复+汉化 | 同步 `3.0.13` 战争战利品（War Spoils）估价、`1.0.0c` `[80, 13]` 祭祀网格路径、修复 15 倍汇率污染、新增 `BaseItemTypeId` 中文路径映射 |
| `WSCrafter` | 重写+汉化 | 优先偏移 `1248`，精确匹配普通崇高石并拒绝 `Greater`/`Perfect Exalted Orb`，自动化/调试/表格界面全中文化 |
| `Autopot` | 重写+汉化 | 原版纯英文，重写为 `PluginText` 本地化架构并新增 `Localization/{en-US,zh-CN}.json`（73 键，逻辑模式/状态/原因全中文） |
| `SimpleBars` | 重写+汉化 | 原版纯英文，重写为 `PluginText` 本地化架构并新增 `Localization/{en-US,zh-CN}.json`（70 键，设置项/血条标签全中文） |
| `NearestEnemyHighlight` | 重写+汉化 | 「最近敌人调试」窗口、提示与配置界面全中文化 |

### 2. 中文语言覆盖

- `localization/overlays/_root/zh-CN.json` 提供主界面、插件安装与更新、Git 操作、日志和 56 条插件显示名。原插件名仍用于内部标识。
- CampaignHelper、McpBridge、QuickStash 和 Wisps 仅在对应插件存在时应用，不随本次发布安装。仓库中 `plugins/Atlas` 和 `plugins/LootTracker` 的 1.0.1 回移资源仅用于旧版 1.5.20。
- 对于同名但原文变化的键，按 `legacy.json` 中的英文原文精确匹配旧译文，避免混用崇高石和混沌石，或给旧版征服者显示多余的占位符。构建会检查中英文格式参数是否一致。
- 其余外部插件的硬编码文字不在语言包覆盖范围内。仓库不分发用户的配置、缓存或游戏数据。

## 自动上游同步、自动汉化与更新记录

- **上游清单**：[upstream-sources.json](upstream-sources.json) 追踪 `MordWraith/Gamehelper`（主分发）及 `Gordin/GameHelper2`、`yokkenUA/Atlas`、`yokkenUA/RunecraftHelper`、`yokkenUA/LootTracker`、`yokkenUA/SekhemaHelper`、`MordWraith/RitualHelper` 和 `MordWraith/StashValue`。本版独立插件的版本和 SHA-256 固定在 `standaloneBundle`，仅匹配对应主程序版本时集成。其他独立源的记录不代表已合并其功能代码。
- **GitHub Actions 自动流水线**：[.github/workflows/upstream-sync-cn.yml](.github/workflows/upstream-sync-cn.yml)
  - 每 **30 分钟** 自动检查上游 Release Manifest 与各追踪仓库最新提交，实现准实时感知新版本；当 `scripts/`、`localization/`、`plugins/` 或工作流本身有推送时也会立即触发一次完整重建与校验（自动同步机器人提交仅改动记录文件，不会触发循环）。
  - 检测到 `MordWraith/Gamehelper` 发布新版本时自动执行：
    1. 下载并解压上游整包，按 Manifest `remove` 列表清理已废弃插件；
    2. 重新编译本版使用的 CN 插件，校验并集成对应的独立插件发行包；
    3. 运行 `tools/GhSimplifier` 对整包执行 `convert`（繁转简、合并 `zh-Hant` 缺失键、DLL 字符串简体化、写入 `UiLanguage=10` 与微软雅黑字体配置、为 `GameHelper.dll` 注入 `__CnPluginDisplayName` 使设置界面的插件列表/标题/管理表格读取 `plugin.display.*` 中文名）与 `cleanup`（删除全部繁体残留）；
    4. 运行 `scripts/localize_upstream.py`：应用 `localization/overlays/` 中文覆盖（并清理上游过时旧键）→ 构建时自动从上游/overlay 现有中英对照生成翻译记忆库（约 1450 条）并合并 `localization/tm/zh-CN.json` 人工术语表，自动补全上游新增键 → 输出 `localization-report.json` 覆盖率报告；
    5. 校验 ZIP 内的文件路径、隐私排除项及两包共享文件，并通过 .NET 10 CLR `verify-load` 检查插件加载；
    6. 运行 `scripts/update_changelog.py` 自动在 [CHANGELOG.md](CHANGELOG.md) 追加本次版本记录并生成 Release Notes；
    7. 将 `upstream-sources.json`、`CHANGELOG.md`、`localization-report.json` 提交并推送到 `main`（提交信息含版本、翻译覆盖率、记忆库补全数与待译键数）；
    8. 发布中文版 Release（本次为 `v1.6.0-cn`），附带 `PoE2-GameHelper-CN-Full-<版本>.zip` 与 `PoE2-GameHelper-CN-Plugins-<版本>.zip`。
  - 当追踪仓库出现新提交时自动创建/评论追踪 Issue。
- **更新记录**：[CHANGELOG.md](CHANGELOG.md) 保留每个 CN 版本的完整记录；`localization-report.json` 记录最近一次自动本地化的逐插件覆盖率与待翻译键。

## 本地使用

```powershell
# 1) 巡检上游版本与提交
pwsh -File scripts\check-upstream.ps1

# 2) 本地一键编译、汉化覆盖并打包（请使用独立解压的干净整包，构建会修改该目录）
pwsh -File scripts\build-and-package.ps1 -GameHelperDir "D:\GameHelper-1.5.26" -PackageVersion "1.5.26" -UpstreamZipPath "D:\GameHelper-1.5.26-full.zip" -RunSimplifier -CreateZip

# 3) 仅检查本地化覆盖率（不写文件）
python scripts\localize_upstream.py --upstream "D:\GameHelper-1.5.26" --repo . --version 1.5.26 --check

# 4) 校验新旧版本译文和格式参数（不需要安装游戏）
python -B -m unittest discover -s scripts
```

## 目录结构

```
plugins/                     CN 插件源码及历史兼容项目
localization/overlays/       插件及主程序中文语言覆盖文件（zh-CN.json）
localization/standalone/     独立版与定制版差异资源及使用说明
localization/tm/zh-CN.json   人工术语表（英文原文 -> 中文译文；完整翻译记忆库在构建时由现有中英对照自动生成）
scripts/check-upstream.ps1   检查上游 Release 与追踪仓库提交
scripts/build-and-package.ps1 编译、简体化、应用本地化、打包
scripts/localize_upstream.py 应用 overlay + 翻译记忆库自动补全 + 生成覆盖率报告
scripts/update_changelog.py  自动生成 CHANGELOG 条目与 Release Notes
tools/GhSimplifier/          繁转简 / 清理繁体残留 / CLR 加载验证工具
upstream-sources.json        上游追踪清单与最近同步状态
CHANGELOG.md                 版本更新记录
localization-report.json     最近一次自动本地化报告
```

## 补充翻译的方法

1. 插件级覆盖：直接编辑 `localization/overlays/<Plugin>/zh-CN.json`（或 `plugins/<Plugin>/Localization/zh-CN.json`），下次构建优先采用 overlay 译文；
2. 复用译文：构建时会自动复用上游/overlay 中已有的中英对照（英文原文相同即自动套用）；也可在 `localization/tm/zh-CN.json` 术语表中补充 `"English text": "中文译文"` 覆盖或新增映射；
3. 上游新增而尚未翻译的键会在 `CHANGELOG.md` 与 `localization-report.json` 中列出（运行时自动回退英文，不影响使用）。
