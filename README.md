# PoE2-GameHelper-CN

《流放之路 2》（Path of Exile 2 1.0+）GameHelper 插件中文适配与自研合集，配套自动简体化工具与 GitHub Actions 上游自动同步构建流水线。

## 收录插件（8 个）

| 插件 | 类型 | 核心适配与修复 |
| :--- | :--- | :--- |
| `EssenceDetector` | 自研 | 剧情/异界四层内存精华检测、左上角词缀与野兽精魂保留悬浮窗、18px 字体自适应 |
| `RunecraftHelper` | 修复+汉化 | 修复大地图 Z 轴错位、3D 视锥翻转、超宽屏/Radar 校准同步、Stat 13235 与墙边安全余量、全简体化 |
| `RitualHelper` | 修复+汉化 | 同步 PoE 2 `1.0.0c` 祭祀网格 `[80, 13]` 路径、修复 `Greater Exalted Orb` 15 倍汇率污染、引入 `BaseItemTypeId` 语言无关路径映射、防背包误抓、堆叠计价与 `chaos.png` 图标修复 |
| `StashValueByZx0` | 修复+汉化 | 修复 1.0 槽位偏移 `1272 -> 1248` 动态探测、自动迁移旧赛季至 `Conquerors of Wraeclast`、精确汇率与中文映射 |
| `StashUtility` | 修复 | 修复繁简中文客户端引路石 `MapKeyTier15`/`階級` 阶数解析为 0 导致的高亮失效，补强珠宝/石板中文与路径兼容 |
| `Hiveblood` | 修复+汉化 | 正则扩展匹配繁简中文「巢裔之血」与全角冒号/倒置语序，全界面汉化 |
| `LootValue` | 修复 | 同步 `1.0.0c` `[80, 13]` 祭祀网格路径、修复 15 倍汇率污染、新增 `BaseItemTypeId` 中文路径映射 |
| `WSCrafter` | 修复 | 优先偏移更新为 `1248`，精确匹配普通崇高石并拒绝 `Greater`/`Perfect Exalted Orb`，防止自动点图误消耗高价通货 |

## 自动化上游追踪与中文构建

- **上游清单**：[upstream-sources.json](upstream-sources.json) 追踪 `MordWraith/Gamehelper`、`Gordin/GameHelper2`、`yokkenUA/Atlas`、`yokkenUA/RunecraftHelper`、`yokkenUA/LootTracker`、`yokkenUA/SekhemaHelper`。
- **本地巡检上游**：
  ```powershell
  pwsh -File scripts\check-upstream.ps1
  ```
- **本地一键编译全部中文插件**：
  ```powershell
  pwsh -File scripts\build-and-package.ps1 -GameHelperDir "D:\GameHelper-1.5.18" -PackageVersion "1.5.18" -CreateZip
  ```
- **GitHub Actions 自动更新**：[.github/workflows/upstream-sync-cn.yml](.github/workflows/upstream-sync-cn.yml) 每 6 小时自动检查上游更新；当 `MordWraith/Gamehelper` 发布新版本时，自动拉取上游整包、用最新 `GameHelper.dll` 重编全部 8 个中文插件、运行 `tools/GhSimplifier` 全自动简体化并发布本仓库最新中文 Release；当 `Gordin/GameHelper2` 或 `yokkenUA/Atlas` 出现超前热更提交时自动在仓库创建追踪 Issue。
