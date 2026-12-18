# PoE2-GameHelper-CN

《流放之路 2》（Path of Exile 2 1.0+）GameHelper 插件简体中文适配与自研合集，配套全量插件汉化 overlay、翻译记忆库、自动简体化工具（`GhSimplifier`）与 GitHub Actions 上游自动同步构建流水线。

## 收录插件（全量 39 个：上游基础包 26 个 + 扩展插件 13 个）

> 上游 `MordWraith/Gamehelper v1.5.20` 基础包共 29 个插件，按 Manifest `remove` 列表移除 3 个废弃插件（`RuneforgeHelper`、`FarmTracker`、`MapKillCounter`）后为 26 个，本仓库全部完成中文化；另有 13 个来自其他上游/本地扩展安装的插件（`CameraZoom`、`CampaignHelper`、`CampaignHelperRegex`、`DPSMeter`、`FollowBuddy`、`HeadhunterTracking`、`LootLedger`、`McpBridge`、`NPCShortcuts`、`QuickStash`、`Tracker`、`WhereAreYouGoing`、`Wisps`），其中 4 个已预置中文 overlay、其余为原生中文。

### 1. 仓库源码构建的中文适配 / 重写插件（11 个）

| 插件 | 类型 | 核心适配、修复与汉化 |
| :--- | :--- | :--- |
| `EssenceDetector` | 自研 | 剧情/异界四层内存精华检测、左上角词缀与野兽精魂保留悬浮窗、18px 字体自适应 |
| `RunecraftHelper` | 修复+汉化 | 修复大地图 Z 轴错位、3D 视锥翻转、超宽屏/Radar 校准同步、Stat 13235 与墙边安全余量、全简体化 |
| `RitualHelper` | 修复+汉化 | 同步 PoE 2 `1.0.0c` 祭祀网格 `[80, 13]` 路径、修复 `Greater Exalted Orb` 15 倍汇率污染、`BaseItemTypeId` 语言无关路径映射、防背包误抓、堆叠计价与 `chaos.png` 图标修复；仅显示价格标签（已移除诊断定价多行调试文本） |
| `StashValueByZx0` | 修复+汉化 | 修复 1.0 槽位偏移 `1272 -> 1248` 动态探测、自动迁移旧赛季、精确汇率与中文映射 |
| `StashUtility` | 修复+汉化 | 修复繁简中文客户端引路石 `MapKeyTier15`/`階級` 阶数解析为 0 导致的高亮失效，补强珠宝/石板中文与路径兼容，全量简体语言文件 |
| `Hiveblood` | 重写+汉化 | 正则扩展匹配繁简中文「巢裔之血」与全角冒号/倒置语序，全界面中文化 |
| `LootValue` | 修复+汉化 | 同步 `1.0.0c` `[80, 13]` 祭祀网格路径、修复 15 倍汇率污染、新增 `BaseItemTypeId` 中文路径映射 |
| `WSCrafter` | 重写+汉化 | 优先偏移 `1248`，精确匹配普通崇高石并拒绝 `Greater`/`Perfect Exalted Orb`，自动化/调试/表格界面全中文化 |
| `Autopot` | 重写+汉化 | 原版纯英文，重写为 `PluginText` 本地化架构并新增 `Localization/{en-US,zh-CN}.json`（73 键，逻辑模式/状态/原因全中文） |
| `SimpleBars` | 重写+汉化 | 原版纯英文，重写为 `PluginText` 本地化架构并新增 `Localization/{en-US,zh-CN}.json`（70 键，设置项/血条标签全中文） |
| `NearestEnemyHighlight` | 重写+汉化 | 「最近敌人调试」窗口、提示与配置界面全中文化 |

### 2. 上游插件中文 overlay（20 个，无需重编 DLL）

- 基础包内直接生效（16 个）：`AmanamuVoidAlert`、`Atlas`、`Atlas2`、`AuraTracker`、`AutoHotKeyTrigger`、`Conquerors`、`HealthBars`、`LootTracker`、`LootValue`、`PickupHelper`、`PlayerBuffBar`、`PreloadAlert`、`Radar`、`RitualWispAlert`、`SekhemaHelper`、`StashUtility`
- 扩展插件预置（4 个，插件出现在上游/扩展包时自动生效）：`CampaignHelper`、`McpBridge`、`QuickStash`、`Wisps`
- 语言文件位于 `localization/overlays/<Plugin>/zh-CN.json`，另含主程序根语言文件 `localization/overlays/_root/zh-CN.json`。
- 构建时在 `GhSimplifier` 简体化之后覆盖到上游文件上，修复了上游 `zh-CN.json` 缺键/旧键/整份过时（如 `StashUtility` 旧键结构 129 个残留键被清理并按 `stashutility.*` 重建为 150 键、`Atlas` 105→256 键、`Radar` 109→111 键、`LootValue` 37→57 键等）导致的汉化失效问题；当前基础包内插件键覆盖率 100%（1475/1475），根语言文件 140/140。

### 3. 原生中文 / 硬编码中文插件与空壳插件

> 设置界面左侧导航、插件页标题与插件管理表格中的插件名称由 `GhSimplifier convert/localize-names` 注入的 `OverlayLocalization.__CnPluginDisplayName` 统一映射到根语言覆盖中的 `plugin.display.<插件名>`（共 40 条，缺失时回退英文原名）。

- 基础包内：`WorldDrawing` 为空壳插件；`Hiveblood`、`WSCrafter` 已由本仓库源码重写为全中文界面。
- 扩展插件：`CameraZoom`、`CampaignHelperRegex`、`DPSMeter`、`FollowBuddy`、`HeadhunterTracking`、`LootLedger`、`NPCShortcuts`、`Tracker`、`WhereAreYouGoing` 为界面硬编码中文，无需额外语言文件。

## 自动上游同步、自动汉化与更新记录

- **上游清单**：[upstream-sources.json](upstream-sources.json) 追踪 `MordWraith/Gamehelper`（主分发）及 `Gordin/GameHelper2`、`yokkenUA/Atlas`、`yokkenUA/RunecraftHelper`、`yokkenUA/LootTracker`、`yokkenUA/SekhemaHelper`。
- **GitHub Actions 自动流水线**：[.github/workflows/upstream-sync-cn.yml](.github/workflows/upstream-sync-cn.yml)
  - 每 **30 分钟** 自动检查上游 Release Manifest 与各追踪仓库最新提交，实现准实时感知新版本；当 `scripts/`、`localization/`、`plugins/` 或工作流本身有推送时也会立即触发一次完整重建与校验（自动同步机器人提交仅改动记录文件，不会触发循环）。
  - 检测到 `MordWraith/Gamehelper` 发布新版本时自动执行：
    1. 下载并解压上游整包，按 Manifest `remove` 列表清理已废弃插件；
    2. 用新版 `GameHelper.dll` 重新编译仓库内全部 11 个 CN 插件（含 4 个 `PluginText` 本地化重写插件与 2 个全中文重写插件）；
    3. 运行 `tools/GhSimplifier` 对整包执行 `convert`（繁转简、合并 `zh-Hant` 缺失键、DLL 字符串简体化、写入 `UiLanguage=10` 与微软雅黑字体配置、为 `GameHelper.dll` 注入 `__CnPluginDisplayName` 使设置界面的插件列表/标题/管理表格读取 `plugin.display.*` 中文名）与 `cleanup`（删除全部繁体残留）；
    4. 运行 `scripts/localize_upstream.py`：应用 `localization/overlays/` 中文覆盖（并清理上游过时旧键）→ 构建时自动从上游/overlay 现有中英对照生成翻译记忆库（约 1450 条）并合并 `localization/tm/zh-CN.json` 人工术语表，自动补全上游新增键 → 输出 `localization-report.json` 覆盖率报告；
    5. 通过 .NET 10 CLR `verify-load` 验证全部插件可正常实例化加载；
    6. 运行 `scripts/update_changelog.py` 自动在 [CHANGELOG.md](CHANGELOG.md) 追加本次版本记录并生成 Release Notes；
    7. 将 `upstream-sources.json`、`CHANGELOG.md`、`localization-report.json` 提交并推送到 `main`（提交信息含版本、翻译覆盖率、记忆库补全数与待译键数）；
    8. 发布 `v<版本>-cn` Release，附带 `PoE2-GameHelper-CN-Full-<版本>.zip` 与 `PoE2-GameHelper-CN-Plugins-<版本>.zip`。
  - 当 `Gordin/GameHelper2` 或 `yokkenUA/*` 出现超前提交时自动创建/评论追踪 Issue。
- **更新记录**：[CHANGELOG.md](CHANGELOG.md) 保留每个 CN 版本的完整记录；`localization-report.json` 记录最近一次自动本地化的逐插件覆盖率与待翻译键。

## 本地使用

```powershell
# 1) 巡检上游版本与提交
pwsh -File scripts\check-upstream.ps1

# 2) 本地一键编译、汉化覆盖并打包（示例基线 D:\GameHelper-1.5.20）
pwsh -File scripts\build-and-package.ps1 -GameHelperDir "D:\GameHelper-1.5.20" -PackageVersion "1.5.20" -RunSimplifier -CreateZip

# 3) 仅检查本地化覆盖率（不写文件）
python scripts\localize_upstream.py --upstream "D:\GameHelper-1.5.20" --repo . --version 1.5.20 --check
```

## 目录结构

```
plugins/                     11 个 CN 插件源码工程（由 CI 用上游最新 GameHelper.dll 编译）
localization/overlays/       20 个上游插件 + 根目录主程序的中文语言覆盖文件（zh-CN.json）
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
