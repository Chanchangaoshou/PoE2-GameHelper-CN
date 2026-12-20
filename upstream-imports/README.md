# 上游正式版本快照｜2026-12-20

本分支以 Git submodule 固定上游正式版原始碼。不把上游 DLL 覆蓋進中文版本，不改 `main`、打包流程、既有標籤、發行檔或本機繁中版。下列快照尚未整合、未跑 CLR 或遊戲實測。檢出本分支後，在儲存庫根目錄執行 `git submodule update --init` 即可取出各快照。未提交無關整合分支或無正式版本的 HEAD。

| 快照 | 正式版 | 輸入與相容性 |
| --- | --- | --- |
| Atlas | [1.0.7](https://github.com/yokkenUA/Atlas/releases/tag/1.0.7) · `ac821ffdb3` | 現有 backport 為 1.0.1；1.0.7 修正空軍隊欄位，新版需 Gordin 3.0.9+ |
| LootTracker | [1.0.2](https://github.com/yokkenUA/LootTracker/releases/tag/1.0.2) · `085cf1cb04` | 現有相容層為 1.0.1；新版計價改為混沌石，需保留舊紀錄及門檻語義 |
| RunecraftHelper | [1.0.1](https://github.com/yokkenUA/RunecraftHelper/releases/tag/1.0.1) · `fd7f4120b2` | 追蹤提交落後 2 個；CN 自編版本，不能用上游 DLL 直接覆蓋 |
| StashUtility | [v1.8.0](https://github.com/AlexanderHel/StashUtility/releases/tag/v1.8.0) · `480e46d88d` | 獨立上游已發布；CN 自編版未記錄同一基線，匯入作比對，不宣稱其功能落後 |

## 本體與基礎外掛
- [MordWraith v1.5.22](https://github.com/MordWraith/Gamehelper/releases/tag/v1.5.22) 已納入簡中版 v1.5.22-cn。MordWraith 主線與已追蹤提交相同。該上游不再預裝 Atlas、LootTracker、RunecraftHelper。Atlas2 不是 Atlas；不能互換。
- [Gordin v3.0.10](https://github.com/Gordin/GameHelper2/releases/tag/v3.0.10) 已包含在 MordWraith v1.5.22；與 Gordin 主線比對無額外提交。本體與其打包的外掛（例如 Radar、Atlas2、Conquerors）不重複拉取。
- [SekhemaHelper 1.0](https://github.com/yokkenUA/SekhemaHelper/releases/tag/1.0) 與追蹤提交相同。
- 本庫自編外掛有獨立改動並非上游的二進位鏡像；未以第三方相似名稱的外掛覆蓋。真正整合前須保留簡中覆蓋、設定及相容層，並重新打包驗證。

## 其餘可辨識公開來源
以下是候選／歷史來源；公開版號不表示目前在 CN 安裝包內、比 CN 改寫版更新，或已驗證與當前 GameHelper 相容。CampaignHelper、FollowBuddy、McpBridge、NPCShortcuts 可查到原始碼，但此次未找到正式 Release。CameraZoom、LootLedger 未能從本庫追蹤檔或 README 核實唯一上游；未猜測下載。

| 外掛 | 候選來源 | 版本 |
| --- | --- | --- |
| CampaignHelper | [YunaAUbot/campaignhelper2](https://github.com/YunaAUbot/campaignhelper2) | 無正式 Release |
| CampaignHelperRegex | [meloman766/poe2-campaign-helper-regex](https://github.com/meloman766/poe2-campaign-helper-regex) | v3.8.0 |
| DPSMeter | [derekShaheen/DPSMeter](https://github.com/derekShaheen/DPSMeter) | v0.1.3.1 |
| FollowBuddy | [derekShaheen/FollowBuddy](https://github.com/derekShaheen/FollowBuddy) | 無正式 Release |
| HeadhunterTracking | [derekShaheen/HeadhunterTracking](https://github.com/derekShaheen/HeadhunterTracking) | v1.0.0 |
| McpBridge | [yokkenUA/McpBridge](https://github.com/yokkenUA/McpBridge) | 無正式 Release |
| NPCShortcuts | [derekShaheen/NPCShortcuts](https://github.com/derekShaheen/NPCShortcuts) | 無正式 Release |
| QuickStash | [gahehe/GameHelper2Fork](https://github.com/gahehe/GameHelper2Fork) | 1.0-v1.0.4（整合分支版本，非 QuickStash 自身版號；與 1.0-v1.0.2 比對無 QuickStash 目錄改動） |
| Tracker | [hyper911/Tracker-GH2](https://github.com/hyper911/Tracker-GH2) | v1.0.4 |
| WhereAreYouGoing | [derekShaheen/WhereAreYouGoing](https://github.com/derekShaheen/WhereAreYouGoing) | v0.1.0.1 |
| Wisps | [InfernalVoooid/Wisps](https://github.com/InfernalVoooid/Wisps) | v1.1.0 |
| StashUtility | [AlexanderHel/StashUtility](https://github.com/AlexanderHel/StashUtility) | v1.8.0 |
| StashValueByZx0 | [zx0CF1/StashValue](https://github.com/zx0CF1/StashValue) | v1.1.2 |
| RitualHelper | [AlexanderHel/RitualHelper](https://github.com/AlexanderHel/RitualHelper) | v1.5.5 |
| AuraTracker | [derekShaheen/AuraTracker](https://github.com/derekShaheen/AuraTracker) | v1.3.8.10 |
| SimpleBars | [Reynbow/simplebars](https://github.com/Reynbow/simplebars) | 此網址未能核實 |
| NearestEnemyHighlight | [arrw2Dknee/NearestEnemyHighlight](https://github.com/arrw2Dknee/NearestEnemyHighlight) | [v1](https://github.com/arrw2Dknee/NearestEnemyHighlight/releases/tag/v1)；CN 本庫另行重寫 |
| AutoPot | [zeaxth1bee/GameHelper2-AutoPotion](https://github.com/zeaxth1bee/GameHelper2-AutoPotion) | v1.0 |
