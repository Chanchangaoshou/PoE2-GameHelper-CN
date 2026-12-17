namespace EssenceDetector
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using System.Text;
    using System.Threading;
    using Coroutine;
    using GameHelper;
    using GameHelper.CoroutineEvents;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteEnums.Entity;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameHelper.Utils;
    using GameOffsets.Natives;
    using GameOffsets.Objects.UiElement;
    using ImGuiNET;
    using Newtonsoft.Json;

    /// <summary>
    ///     PoE 2 GameHelper2 plugin that reads game memory (LoadedFiles preloads, TGT tiles,
    ///     SleepingEntities, and AwakeEntities + Stats/ObjectMagicProperties/Buffs/MinimapIcon)
    ///     across both Campaign Acts and Endgame Maps to detect Essences, display every Essence
    ///     monster modifier in a top-left overlay, and show tamable Beast Spirit Reservation %.
    /// </summary>
    public sealed class EssenceDetectorCore : PCore<EssenceDetectorSettings>
    {
        private const ImGuiColorEditFlags CompactColorFlags = ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel;
        private const float MaxPlausibleCoordAbs = 1_000_000f;
        private static readonly Vector2 TopLeftDefaultPos = new(18f, 18f);

        private readonly object preloadLock = new();
        private readonly List<string> cachedPreloadHits = new();
        private readonly List<string> cachedPreloadTypes = new();
        private readonly ConcurrentDictionary<uint, SleepingEssenceRecord> cachedSleepingHits = new();
        private readonly BeastSpiritDatabase beastSpiritDb = new();

        private ActiveCoroutine? areaChangedCoroutine;
        private ActiveCoroutine? preloadsUpdatedCoroutine;
        private ActiveCoroutine? periodicScanCoroutine;

        private AreaEssenceSnapshot latestSnapshot = new();
        private readonly Stopwatch areaTimer = Stopwatch.StartNew();
        private readonly Stopwatch lastSleepingScanTimer = Stopwatch.StartNew();

        private string currentAreaHash = string.Empty;
        private bool preloadsReady;
        private int totalPreloadsScanned;
        private int lastSleepingScanCount;
        private bool beepedForCurrentArea;
        private bool isWindowHovered;
        private string lastDiagnosticMessage = string.Empty;

        private string newIncludeKeyword = string.Empty;
        private string newExcludeKeyword = string.Empty;
        private string newHighlightModKeyword = string.Empty;

        private string SettingsPath => Path.Join(this.DllDirectory, "config", "settings.txt");
        private string BeastSpiritTsvPath => Path.Join(this.DllDirectory, "beast_spirit.tsv");

        /// <inheritdoc />
        public override void OnEnable(bool isGameOpened)
        {
            this.LoadSettings();
            this.beastSpiritDb.LoadCustomTsv(this.BeastSpiritTsvPath);
            this.ResetAreaCache(string.Empty);

            this.areaChangedCoroutine = CoroutineHandler.Start(this.OnAreaChangedLoop(), "[EssenceDetector] AreaChanged");
            this.preloadsUpdatedCoroutine = CoroutineHandler.Start(this.OnPreloadsUpdatedLoop(), "[EssenceDetector] PreloadsUpdated");
            this.periodicScanCoroutine = CoroutineHandler.Start(this.OnPeriodicScanLoop(), "[EssenceDetector] PeriodicScan");

            if (isGameOpened && Core.States.GameCurrentState == GameStateTypes.InGameState)
            {
                this.RefreshPreloadsFromMemory();
                this.RefreshEntityAndTileSnapshot(forceSleepingScan: true);
            }
        }

        /// <inheritdoc />
        public override void OnDisable()
        {
            this.areaChangedCoroutine?.Cancel();
            this.areaChangedCoroutine = null;

            this.preloadsUpdatedCoroutine?.Cancel();
            this.preloadsUpdatedCoroutine = null;

            this.periodicScanCoroutine?.Cancel();
            this.periodicScanCoroutine = null;

            this.ResetAreaCache(string.Empty);
        }

        /// <inheritdoc />
        public override void SaveSettings()
        {
            var prevLocked = this.Settings.Locked;
            try
            {
                this.Settings.Locked = true;
                var dir = Path.GetDirectoryName(this.SettingsPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(this.SettingsPath, JsonConvert.SerializeObject(this.Settings, Formatting.Indented));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EssenceDetector] Failed to save settings: {ex.Message}");
            }
            finally
            {
                this.Settings.Locked = prevLocked;
            }
        }

        /// <inheritdoc />
        public override void DrawSettings()
        {
            ImGui.TextWrapped(this.PluginText.T(
                "settings.intro",
                "剧情地图与异界地图全通用：进图 0 秒通过预加载内存判断有无精华；扫描远距休眠与活跃精华实体，在左上角悬浮窗完整显示精华内全部词缀（中英双语+高亮关注词缀），并直接显示可驯服野兽的基础精魂保留与当前角色效率折算保留。"));
            ImGui.Separator();

            if (ImGui.CollapsingHeader(this.PluginText.Title("section.general", "左上角悬浮窗与显示选项", "EDGeneral"), ImGuiTreeNodeFlags.DefaultOpen))
            {
                ImGui.Checkbox(this.PluginText.Label("settings.enabled", "启用精华检测插件", "EDEnabled"), ref this.Settings.Enabled);
                ImGui.Checkbox(this.PluginText.Label("settings.locked", "锁定左上角悬浮窗（双击窗口也可锁定）", "EDLocked"), ref this.Settings.Locked);
                ImGui.Checkbox(this.PluginText.Label("settings.auto_resize", "锁定时自动扩展高度以显示全部精华词缀", "EDAutoResize"), ref this.Settings.AutoResizeLockedWindow);
                ImGui.DragFloat(this.PluginText.Label("settings.locked_width", "锁定窗口宽度 (px)", "EDLockedWidth"), ref this.Settings.LockedWindowWidth, 2f, 280f, 1000f, "%.0f px");
                ImGui.SliderFloat(this.PluginText.Label("settings.overlay_font_scale", "悬浮窗字体缩放", "EDOverlayFontScale"), ref this.Settings.OverlayFontScale, 0.50f, 2.00f, "%.2fx");
                ImGui.SliderFloat(this.PluginText.Label("settings.marker_font_scale", "大地图/画面标注字体缩放", "EDMarkerFontScale"), ref this.Settings.MarkerFontScale, 0.50f, 2.00f, "%.2fx");

                if (ImGui.Button(this.PluginText.Label("button.reset_topleft", "一键复位悬浮窗到左上角 (18, 18)", "EDResetTopLeft")))
                {
                    this.Settings.WindowPos = TopLeftDefaultPos;
                }

                ImGui.Separator();
                ImGui.Checkbox(this.PluginText.Label("settings.hide_not_ingame", "非游戏前台或切出地图时隐藏", "EDHideNotInGame"), ref this.Settings.HideWhenNotInGame);
                ImGui.Checkbox(this.PluginText.Label("settings.hide_town", "在城镇或藏身处时隐藏（剧情野外与异界地图均显示）", "EDHideTown"), ref this.Settings.HideInTownOrHideout);
                ImGui.Checkbox(this.PluginText.Label("settings.hide_skilltree", "打开天赋树时隐藏", "EDHideTree"), ref this.Settings.HideWhenSkillTreeOpen);
                ImGui.Checkbox(this.PluginText.Label("settings.hide_no_essence", "无精华时自动隐藏窗口（刷图建议关闭以确认无精华）", "EDHideEmpty"), ref this.Settings.HideWhenNoEssence);
                ImGui.Checkbox(this.PluginText.Label("settings.beep", "当前地图首次检测到精华时发出提示音", "EDBeep"), ref this.Settings.PlayBeepOnFirstDetect);

                ImGui.Separator();
                ImGui.Checkbox(this.PluginText.Label("settings.show_types", "显示预加载检测到的精华种类", "EDShowTypes"), ref this.Settings.ShowEssenceTypes);
                ImGui.Checkbox(this.PluginText.Label("settings.show_entities", "显示定位到的精华怪与晶柱卡片", "EDShowEntities"), ref this.Settings.ShowEntityList);
                ImGui.Checkbox(this.PluginText.Label("settings.show_all_mods", "完整展开精华内全部词缀（不只是高亮词缀）", "EDShowAllMods"), ref this.Settings.ShowAllEssenceMods);
                ImGui.Checkbox(this.PluginText.Label("settings.show_raw_mod_id", "词缀后附带英文内部词缀 ID", "EDShowRawModId"), ref this.Settings.ShowRawModId);
                ImGui.Checkbox(this.PluginText.Label("settings.show_beast_spirit", "显示精华野兽的精魂保留百分比（基础 + 角色折算）", "EDShowBeastSpirit"), ref this.Settings.ShowBeastSpiritReservation);
                ImGui.Checkbox(this.PluginText.Label("settings.hide_pure_monolith", "已定位到精华内怪物时，隐藏无独立词缀的纯晶柱条目", "EDHidePureMono"), ref this.Settings.HidePureMonolithWhenMonsterFound);
                ImGui.Checkbox(this.PluginText.Label("settings.show_sources", "显示命中来源（预加载/休眠/活跃/瓦片）", "EDShowSources"), ref this.Settings.ShowSourceBreakdown);
                ImGui.Checkbox(this.PluginText.Label("settings.show_timer", "显示进图计时器", "EDShowTimer"), ref this.Settings.ShowAreaTimer);
            }

            if (ImGui.CollapsingHeader(this.PluginText.Title("section.memory", "内存扫描与词缀抓取引擎", "EDMemory")))
            {
                ImGui.Checkbox(this.PluginText.Label("settings.enable_preload", "启用全图预加载扫描 (CurrentAreaLoadedFiles)", "EDPreload"), ref this.Settings.EnablePreloadDetection);
                ImGui.Checkbox(this.PluginText.Label("settings.enable_tgt", "启用全图地形瓦片扫描 (TgtTilesLocations)", "EDTgt"), ref this.Settings.EnableTgtTileScan);
                ImGui.Checkbox(this.PluginText.Label("settings.enable_sleeping", "启用远距休眠实体扫描 (ScanSleepingEntities)", "EDSleeping"), ref this.Settings.EnableSleepingScan);
                ImGui.Checkbox(this.PluginText.Label("settings.sleeping_mods", "远距休眠扫描时提前读取精华怪词缀与精魂保留", "EDSleepingMods"), ref this.Settings.ScanSleepingMonstersForEssenceMods);
                ImGui.Checkbox(this.PluginText.Label("settings.link_monolith", "自动关联晶柱附近的稀有/传奇怪物读取其词缀", "EDLinkMono"), ref this.Settings.AssociateNearbyRareMonstersWithMonolith);
                ImGui.DragFloat(
                    this.PluginText.Label("settings.link_radius", "晶柱关联稀有怪半径 (网格单位)", "EDLinkRadius"),
                    ref this.Settings.MonolithMonsterLinkRadius,
                    0.5f,
                    5f,
                    50f,
                    "%.1f g");
                ImGui.DragFloat(
                    this.PluginText.Label("settings.sleeping_interval", "休眠实体重扫间隔（秒）", "EDSleepingInterval"),
                    ref this.Settings.SleepingScanIntervalSeconds,
                    0.1f,
                    0.5f,
                    15.0f,
                    "%.1f s");
            }

            if (ImGui.CollapsingHeader(this.PluginText.Title("section.visuals", "大地图与屏幕指引", "EDVisuals")))
            {
                ImGui.Checkbox(this.PluginText.Label("settings.draw_largemap", "在 Tab 大地图上标记精华坐标", "EDDrawLargeMap"), ref this.Settings.DrawOnLargeMap);
                ImGui.Checkbox(this.PluginText.Label("settings.draw_largemap_line", "在大地图上绘制玩家到精华的连线", "EDDrawLargeMapLine"), ref this.Settings.DrawLargeMapGuideLine);
                ImGui.DragFloat(this.PluginText.Label("settings.largemap_radius", "大地图标记半径", "EDLargeMapRadius"), ref this.Settings.LargeMapMarkerRadius, 0.2f, 3f, 24f, "%.1f px");
                ImGui.DragFloat(this.PluginText.Label("settings.largemap_scale", "大地图缩放微调 (与 Radar 一致)", "EDLargeMapScale"), ref this.Settings.LargeMapScaleMultiplier, 0.001f, 0.1f, 2.0f, "%.3f");
                ImGui.DragFloat(this.PluginText.Label("settings.largemap_x", "大地图 X 偏移", "EDLargeMapX"), ref this.Settings.LargeMapXOffset, 0.1f, -200f, 200f, "%.1f");
                ImGui.DragFloat(this.PluginText.Label("settings.largemap_y", "大地图 Y 偏移", "EDLargeMapY"), ref this.Settings.LargeMapYOffset, 0.1f, -200f, 200f, "%.1f");

                ImGui.Separator();
                ImGui.Checkbox(this.PluginText.Label("settings.draw_world", "在游戏画面内标记精华实体", "EDDrawWorld"), ref this.Settings.DrawWorldMarker);
                ImGui.Checkbox(this.PluginText.Label("settings.draw_world_line", "在游戏画面内绘制最近精华的引导线", "EDDrawWorldLine"), ref this.Settings.DrawWorldGuideLine);
                ImGui.DragFloat(this.PluginText.Label("settings.world_radius", "画面圆圈半径", "EDWorldRadius"), ref this.Settings.WorldMarkerRadius, 0.5f, 8f, 60f, "%.1f px");

                ImGui.ColorEdit4(this.PluginText.Label("settings.color_bg", "窗口背景色", "EDColorBg"), ref this.Settings.BackgroundColor);
                ImGui.ColorEdit4(this.PluginText.Label("settings.color_found", "有精华提示色", "EDColorFound"), ref this.Settings.FoundBannerColor);
                ImGui.ColorEdit4(this.PluginText.Label("settings.color_not_found", "无精华提示色", "EDColorNotFound"), ref this.Settings.NotFoundBannerColor);
                ImGui.ColorEdit4(this.PluginText.Label("settings.color_essence_mod", "精华专属词缀色", "EDColorEssenceMod"), ref this.Settings.EssenceModColor);
                ImGui.ColorEdit4(this.PluginText.Label("settings.color_mod", "关注词缀高亮色", "EDColorMod"), ref this.Settings.HighlightModColor);
                ImGui.ColorEdit4(this.PluginText.Label("settings.color_beast", "野兽精魂保留色", "EDColorBeast"), ref this.Settings.BeastSpiritColor);
                ImGui.ColorEdit4(this.PluginText.Label("settings.color_marker", "地图/画面标记色", "EDColorMarker"), ref this.Settings.MapMarkerColor);
            }

            if (ImGui.CollapsingHeader(this.PluginText.Title("section.rules", "自定义规则与副宠高亮词缀", "EDRules")))
            {
                DrawStringListEditor("自定义包含关键词（命中即视为精华）", "EDInc", this.Settings.CustomIncludeKeywords, ref this.newIncludeKeyword);
                ImGui.Separator();
                DrawStringListEditor("自定义排除关键词（避免误报）", "EDExc", this.Settings.CustomExcludeKeywords, ref this.newExcludeKeyword);
                ImGui.Separator();
                DrawStringListEditor("精华怪稀有词缀高亮关键词", "EDHiMod", this.Settings.HighlightModKeywords, ref this.newHighlightModKeyword);
            }

            if (ImGui.CollapsingHeader(this.PluginText.Title("section.diag", "实时内存诊断与野兽精魂表", "EDDiag")))
            {
                var snap = Volatile.Read(ref this.latestSnapshot);
                var modeTag = snap.IsEndgameMap ? $"异界 Lv.{snap.AreaLevel}" : $"剧情 Act {snap.AreaAct} Lv.{snap.AreaLevel}";
                ImGui.TextWrapped($"当前区域: [{modeTag}] {snap.AreaName} ({snap.AreaId} | Hash: {snap.AreaHash})");
                ImGui.TextWrapped($"预加载状态: {(snap.PreloadsReady ? "已完成" : "等待中")} | 已扫描预加载文件: {snap.TotalPreloadsScanned}");
                ImGui.TextWrapped($"休眠实体扫描数: {snap.LastSleepingEntitiesScanned} | 命中来源: {FormatSourceFlags(snap.ActiveSources)}");
                ImGui.TextWrapped($"角色保留效率: 同伴效率 +{snap.PlayerReservation.CompanionReservationEfficiencyPercent}% | 全局精魂效率 +{snap.PlayerReservation.GlobalSpiritReservationEfficiencyPercent}% | 同伴保留增减 {snap.PlayerReservation.CompanionReservationModifierPercent:+#;-#;0}%");
                ImGui.TextWrapped($"野兽精魂表: 内置 {this.beastSpiritDb.BuiltInCount} 条 (PoE2DB核实) + 自定义 TSV {this.beastSpiritDb.CustomCount} 条");

                if (ImGui.Button("立即重扫当前图内存##EDRescanNow"))
                {
                    this.RefreshPreloadsFromMemory();
                    this.RefreshEntityAndTileSnapshot(forceSleepingScan: true);
                    this.lastDiagnosticMessage = $"已重扫 ({DateTime.Now:HH:mm:ss})";
                }

                ImGui.SameLine();
                if (ImGui.Button("重新加载 beast_spirit.tsv##EDReloadTsv"))
                {
                    var count = this.beastSpiritDb.LoadCustomTsv(this.BeastSpiritTsvPath);
                    this.RefreshEntityAndTileSnapshot(forceSleepingScan: false);
                    this.lastDiagnosticMessage = $"已重新加载 beast_spirit.tsv，自定义条目: {count}";
                }

                if (ImGui.Button("导出当前图精华内存与词缀诊断##EDDumpDiag"))
                {
                    this.DumpCurrentAreaDiagnosticPaths();
                }

                if (!string.IsNullOrEmpty(this.lastDiagnosticMessage))
                {
                    ImGui.TextColored(this.Settings.ScanningBannerColor, this.lastDiagnosticMessage);
                }

                if (snap.MatchedPreloadPaths.Count > 0 && ImGui.TreeNode($"命中的预加载路径 ({snap.MatchedPreloadPaths.Count})##EDMatchedPreloads"))
                {
                    foreach (var p in snap.MatchedPreloadPaths)
                    {
                        ImGuiHelper.DisplayTextAndCopyOnClick(p, p);
                    }

                    ImGui.TreePop();
                }

                if (snap.Entities.Count > 0 && ImGui.TreeNode($"当前精华实体与完整路径 ({snap.Entities.Count})##EDDiagEntities"))
                {
                    foreach (var e in snap.Entities)
                    {
                        var spiritTag = e.IsBeast
                            ? (e.BaseSpiritReservationPercent.HasValue ? $"基础 {e.BaseSpiritReservationPercent:0.0}%" : "未收录")
                            : $"非野兽({e.MonsterCategoryLabel})";
                        ImGuiHelper.DisplayTextAndCopyOnClick(
                            $"[{e.Source}] {e.DisplayName} | {spiritTag} | Mods={e.TotalModCount} | {e.MetadataPath}",
                            e.MetadataPath);
                    }

                    ImGui.TreePop();
                }
            }
        }

        /// <inheritdoc />
        public override void DrawUI()
        {
            if (!this.Settings.Enabled)
            {
                return;
            }

            var inGame = Core.States.GameCurrentState is GameStateTypes.InGameState or GameStateTypes.EscapeState;
            if (this.Settings.HideWhenNotInGame && this.Settings.Locked && (!Core.Process.Foreground || !inGame))
            {
                return;
            }

            if (!inGame && this.Settings.Locked)
            {
                return;
            }

            var inGameState = Core.States.InGameStateObject;
            var worldInstance = inGameState.CurrentWorldInstance;
            var areaDetails = worldInstance?.AreaDetails;
            var isTownOrHideout = areaDetails != null && (areaDetails.IsHideout || areaDetails.IsTown);

            if (this.Settings.HideInTownOrHideout && this.Settings.Locked && isTownOrHideout)
            {
                return;
            }

            if (this.Settings.HideWhenSkillTreeOpen && inGameState.GameUi.SkillTreeNodesUiElements.Count > 0)
            {
                return;
            }

            var snapshot = Volatile.Read(ref this.latestSnapshot);
            if (this.Settings.HideWhenNoEssence && this.Settings.Locked && snapshot.PreloadsReady && !snapshot.HasEssence)
            {
                return;
            }

            this.DrawTopLeftStatusWindow(snapshot, isTownOrHideout);

            if (!isTownOrHideout && snapshot.HasEssence)
            {
                if (this.Settings.DrawOnLargeMap)
                {
                    this.DrawLargeMapMarkers(snapshot);
                }

                if (this.Settings.DrawWorldMarker)
                {
                    this.DrawWorldMarkers(snapshot);
                }
            }
        }

        private void DrawTopLeftStatusWindow(AreaEssenceSnapshot snapshot, bool isTownOrHideout)
        {
            var title = this.PluginText.Title("window.title", "精华检测 (EssenceDetector)", "EssenceDetectorMainWindow");
            var bg = this.Settings.Locked && this.isWindowHovered ? Vector4.Zero : this.Settings.BackgroundColor;
            ImGui.PushStyleColor(ImGuiCol.WindowBg, bg);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, this.Settings.Locked ? 0f : 1f);

            if (this.Settings.Locked)
            {
                ImGui.SetNextWindowPos(this.Settings.WindowPos, ImGuiCond.Always);
                var flags = ImGuiHelper.TransparentWindowFlags;
                if (this.Settings.AutoResizeLockedWindow)
                {
                    var lockedWidth = Math.Clamp(this.Settings.LockedWindowWidth, 280f, 1000f);
                    ImGui.SetNextWindowSizeConstraints(
                        new Vector2(lockedWidth, 0f),
                        new Vector2(lockedWidth, 900f));
                    flags |= ImGuiWindowFlags.AlwaysAutoResize;
                }
                else
                {
                    ImGui.SetNextWindowSize(this.Settings.WindowSize, ImGuiCond.Always);
                }

                ImGui.Begin(title, flags);
                ImGui.SetWindowFontScale(Math.Clamp(this.Settings.OverlayFontScale, 0.50f, 2.00f));
                var actualSize = ImGui.GetWindowSize();
                this.isWindowHovered = ImGui.IsMouseHoveringRect(this.Settings.WindowPos, this.Settings.WindowPos + actualSize);
            }
            else
            {
                ImGui.SetNextWindowPos(this.Settings.WindowPos, ImGuiCond.FirstUseEver);
                ImGui.SetNextWindowSize(this.Settings.WindowSize, ImGuiCond.FirstUseEver);
                ImGui.Begin(title, ImGuiWindowFlags.NoSavedSettings);
                ImGui.SetWindowFontScale(Math.Clamp(this.Settings.OverlayFontScale, 0.50f, 2.00f));
                this.Settings.WindowPos = ImGui.GetWindowPos();
                this.Settings.WindowSize = ImGui.GetWindowSize();
                this.Settings.LockedWindowWidth = Math.Clamp(this.Settings.WindowSize.X, 280f, 1000f);
                this.isWindowHovered = false;

                ImGui.TextColored(this.Settings.ScanningBannerColor, "拖动调整位置/宽度，双击窗口锁定");
                ImGui.SameLine();
                ImGui.ColorEdit4("##EDBgInline", ref this.Settings.BackgroundColor, CompactColorFlags);
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && ImGui.IsWindowHovered())
                {
                    this.Settings.Locked = true;
                }

                ImGui.Separator();
            }

            if (!(this.Settings.Locked && this.isWindowHovered))
            {
                ImGui.PushTextWrapPos(0.0f);
                if (isTownOrHideout)
                {
                    ImGui.TextColored(new Vector4(0.72f, 0.74f, 0.78f, 1f), "当前位于城镇/藏身处（进入剧情野外或异界地图自动检测）");
                }
                else
                {
                    var modePrefix = snapshot.IsEndgameMap
                        ? "[异界]"
                        : snapshot.AreaAct > 0
                            ? $"[剧情 Act{snapshot.AreaAct}]"
                            : "[野外]";

                    var displayEntities = this.SelectEntitiesToDisplay(snapshot.Entities);
                    var monsterCount = displayEntities.Count(e => e.IsMonster && e.IsAlive);

                    if (snapshot.HasEssence)
                    {
                        var detail = monsterCount > 0
                            ? $" | 已读取 {monsterCount} 只精华怪词缀"
                            : displayEntities.Count > 0
                                ? $" | 已定位 {displayEntities.Count} 处精华"
                                : " | 全图内存确认有精华（靠近即出词缀）";
                        ImGui.TextColored(this.Settings.FoundBannerColor, $"[有精华] {modePrefix}{detail}");
                    }
                    else if (!snapshot.PreloadsReady && this.Settings.EnablePreloadDetection)
                    {
                        ImGui.TextColored(this.Settings.ScanningBannerColor, $"[扫描内存中...] {modePrefix}");
                    }
                    else
                    {
                        ImGui.TextColored(this.Settings.NotFoundBannerColor, $"[无精华] {modePrefix} 当前地图未检测到精华");
                    }

                    if (this.Settings.ShowAreaTimer || this.Settings.ShowSourceBreakdown)
                    {
                        var infoParts = new List<string>(4);
                        if (!string.IsNullOrEmpty(snapshot.AreaName))
                        {
                            infoParts.Add(snapshot.AreaName);
                        }

                        if (snapshot.AreaLevel > 0)
                        {
                            infoParts.Add($"Lv.{snapshot.AreaLevel}");
                        }

                        if (this.Settings.ShowAreaTimer)
                        {
                            infoParts.Add($"{this.areaTimer.Elapsed.TotalSeconds:0.0}s");
                        }

                        if (this.Settings.ShowSourceBreakdown)
                        {
                            infoParts.Add($"来源: {FormatSourceFlags(snapshot.ActiveSources)}");
                        }

                        ImGui.TextColored(new Vector4(0.76f, 0.79f, 0.85f, 1f), string.Join(" | ", infoParts));
                    }

                    if (this.Settings.ShowEssenceTypes && snapshot.DetectedEssenceTypes.Count > 0)
                    {
                        ImGui.Separator();
                        ImGui.TextColored(this.Settings.EssenceModColor, "本图精华:");
                        ImGui.SameLine();
                        ImGui.TextWrapped(string.Join(" / ", snapshot.DetectedEssenceTypes));
                    }

                    if (this.Settings.ShowEntityList)
                    {
                        if (displayEntities.Count > 0)
                        {
                            this.DrawEssenceEntityCards(displayEntities, snapshot.PlayerReservation);
                        }
                        else if (snapshot.HasEssence)
                        {
                            ImGui.Separator();
                            ImGui.TextWrapped("提示: 已由全图预加载确认本图存在精华，向地图内部移动进入扫描范围后，此处将自动展开精华怪的全部词缀与野兽精魂保留。");
                        }
                    }
                }

                ImGui.PopTextWrapPos();
            }

            ImGui.SetWindowFontScale(1.0f);
            ImGui.End();
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }

        private void DrawEssenceEntityCards(List<DetectedEssenceEntity> entities, PlayerReservationProfile playerRes)
        {
            var shown = 0;
            foreach (var entity in entities)
            {
                if (shown >= 6)
                {
                    ImGui.Separator();
                    ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1f), $"... 其余 {entities.Count - shown} 处精华未展开");
                    break;
                }

                shown++;
                ImGui.Separator();

                var stateTag = !entity.IsAlive
                    ? "已击杀"
                    : entity.IsFrozenInMonolith
                        ? "冻结中"
                        : entity.Source == EssenceDetectionSource.SleepingEntity
                            ? "远距休眠"
                            : "活跃";
                var distText = float.IsFinite(entity.DistanceToPlayerGrid)
                    ? $"{entity.DistanceToPlayerGrid:0}g {entity.DirectionLabel}"
                    : "待靠近";
                var rarityTag = string.IsNullOrEmpty(entity.RarityName) ? string.Empty : $"[{entity.RarityName}] ";
                var headerColor = !entity.IsAlive
                    ? new Vector4(0.55f, 0.55f, 0.55f, 1f)
                    : entity.HighlightedMods.Count > 0
                        ? this.Settings.HighlightModColor
                        : new Vector4(0.95f, 0.98f, 1.0f, 1f);

                ImGui.TextColored(headerColor, $"{shown}. {rarityTag}{entity.DisplayName} [{stateTag}] {distText}");

                // Beast & Spirit Reservation line
                if (this.Settings.ShowBeastSpiritReservation && entity.IsMonster)
                {
                    if (entity.IsBeast)
                    {
                        if (entity.IsSpiritKnown && entity.BaseSpiritReservationPercent.HasValue)
                        {
                            var baseText = $"基础 {entity.BaseSpiritReservationPercent.Value:0.0}%";
                            var effText = entity.EffectiveSpiritReservationPercent.HasValue
                                ? $" | 角色折算 ≈ {entity.EffectiveSpiritReservationPercent.Value:0.0}% (效率 {playerRes.TotalEfficiencyPercent:+#;-#;0}%)"
                                : string.Empty;
                            ImGui.TextColored(this.Settings.BeastSpiritColor, $"  [可驯服野兽] 精魂保留: {baseText}{effText}");
                        }
                        else
                        {
                            ImGui.TextColored(
                                this.Settings.ScanningBannerColor,
                                $"  [可驯服野兽] 精魂保留: 未收录 ({entity.ShortName}，可在 F12 复制路径写入 beast_spirit.tsv)");
                        }
                    }
                    else
                    {
                        var catLabel = string.IsNullOrEmpty(entity.MonsterCategoryLabel) ? "未知" : entity.MonsterCategoryLabel;
                        ImGui.TextColored(new Vector4(0.66f, 0.68f, 0.72f, 1f), $"  [非野兽: {catLabel}] 不可用驯兽捕获");
                    }
                }

                // Essence & Monster Mods display
                if (entity.TotalModCount > 0)
                {
                    // 1) Essence mods
                    for (var i = 0; i < entity.EssenceMods.Count; i++)
                    {
                        var mod = entity.EssenceMods[i];
                        ImGui.TextColored(this.Settings.EssenceModColor, $"  [精华] {mod.RenderText(this.Settings.ShowRawModId)}");
                    }

                    // 2) Highlighted companion/target mods
                    for (var i = 0; i < entity.HighlightedMods.Count; i++)
                    {
                        var mod = entity.HighlightedMods[i];
                        var col = mod.IsWarningMod ? this.Settings.WarningModColor : this.Settings.HighlightModColor;
                        ImGui.TextColored(col, $"  ★ {mod.RenderText(this.Settings.ShowRawModId)}");
                    }

                    // 3) All remaining rare mods on the Essence monster
                    if (this.Settings.ShowAllEssenceMods)
                    {
                        for (var i = 0; i < entity.OtherMods.Count; i++)
                        {
                            var mod = entity.OtherMods[i];
                            var col = mod.IsWarningMod
                                ? this.Settings.WarningModColor
                                : new Vector4(0.88f, 0.90f, 0.94f, 1f);
                            var bullet = mod.IsWarningMod ? "  ! " : "  • ";
                            ImGui.TextColored(col, bullet + mod.RenderText(this.Settings.ShowRawModId));
                        }
                    }
                }
                else if (entity.EssenceLabels.Count > 0)
                {
                    ImGui.TextColored(this.Settings.EssenceModColor, $"  [精华] {string.Join(" / ", entity.EssenceLabels)}");
                }
                else if (entity.Source == EssenceDetectionSource.SleepingEntity)
                {
                    ImGui.TextColored(new Vector4(0.68f, 0.72f, 0.78f, 1f), "  (休眠状态仅载入坐标，靠近网络泡泡后自动显示完整词缀)");
                }
            }
        }

        private List<DetectedEssenceEntity> SelectEntitiesToDisplay(List<DetectedEssenceEntity> allEntities)
        {
            if (!this.Settings.HidePureMonolithWhenMonsterFound)
            {
                return allEntities;
            }

            var hasMonsterWithMods = allEntities.Any(e => e.IsMonster && e.TotalModCount > 0);
            if (!hasMonsterWithMods)
            {
                return allEntities;
            }

            return allEntities
                .Where(e => e.IsMonster || e.TotalModCount > 0)
                .ToList();
        }

        private void DrawLargeMapMarkers(AreaEssenceSnapshot snapshot)
        {
            var inGameState = Core.States.InGameStateObject;
            var largeMap = inGameState.GameUi.LargeMap;
            if (!largeMap.IsVisible || inGameState.GameUi.WorldMapPanel.IsVisible)
            {
                return;
            }

            var areaInstance = inGameState.CurrentAreaInstance;
            if (!areaInstance.Player.IsValid || !areaInstance.Player.TryGetComponent<Render>(out var playerRender))
            {
                return;
            }

            var playerGrid = new Vector2(playerRender.GridPosition.X, playerRender.GridPosition.Y);
            var playerHeight = playerRender.TerrainHeight;
            var baseRes = UiElementBaseFuncs.BaseResolution;
            if (baseRes.Y <= 0 || largeMap.Size.Y <= 0)
            {
                return;
            }

            var baseDiag = Math.Sqrt((baseRes.X * baseRes.X) + (baseRes.Y * baseRes.Y));
            var largeMapDiag = baseDiag * largeMap.Size.Y / baseRes.Y;
            var largeMapRealCenter = largeMap.Center + largeMap.Shift + largeMap.DefaultShift;
            largeMapRealCenter.X += EssenceMapProjection.LargeMapXBias + this.Settings.LargeMapXOffset;
            largeMapRealCenter.Y += EssenceMapProjection.LargeMapYBias + this.Settings.LargeMapYOffset;

            var drawList = ImGui.GetBackgroundDrawList();
            var markerCol = ImGuiHelper.Color(this.Settings.MapMarkerColor);
            var textCol = ImGuiHelper.Color(new Vector4(1f, 1f, 1f, 1f));
            var shadowCol = ImGuiHelper.Color(new Vector4(0f, 0f, 0f, 0.85f));
            var radius = this.Settings.LargeMapMarkerRadius;

            if (!EssenceMapProjection.TryProjectGridToLargeMap(
                playerGrid,
                playerHeight,
                playerGrid,
                playerHeight,
                largeMapRealCenter,
                largeMapDiag,
                largeMap.Zoom,
                this.Settings.LargeMapScaleMultiplier,
                out var playerMapPos))
            {
                return;
            }

            foreach (var entity in this.SelectEntitiesToDisplay(snapshot.Entities))
            {
                if (!entity.IsAlive || entity.GridPosition == Vector2.Zero)
                {
                    continue;
                }

                if (!EssenceMapProjection.TryProjectGridToLargeMap(
                    playerGrid,
                    playerHeight,
                    entity.GridPosition,
                    entity.TerrainHeight,
                    largeMapRealCenter,
                    largeMapDiag,
                    largeMap.Zoom,
                    this.Settings.LargeMapScaleMultiplier,
                    out var targetMapPos))
                {
                    continue;
                }

                if (this.Settings.DrawLargeMapGuideLine)
                {
                    drawList.AddLine(playerMapPos, targetMapPos, markerCol, 1.5f);
                }

                DrawDiamond(drawList, targetMapPos, radius, markerCol, 2.2f);
                var spiritTag = entity.IsBeast && entity.BaseSpiritReservationPercent.HasValue
                    ? $" {entity.BaseSpiritReservationPercent:0.0}%"
                    : string.Empty;
                var starTag = entity.HighlightedMods.Count > 0 ? " ★" : string.Empty;
                var label = $"精华:{entity.ShortName}{spiritTag}{starTag}";
                var font = ImGui.GetFont();
                var markerFontSize = Math.Max(10f, ImGui.GetFontSize() * Math.Clamp(this.Settings.MarkerFontScale, 0.50f, 2.00f));
                var labelPos = new Vector2(targetMapPos.X + radius + 5f, targetMapPos.Y - (markerFontSize * 0.5f));
                drawList.AddText(font, markerFontSize, labelPos + Vector2.One, shadowCol, label);
                drawList.AddText(font, markerFontSize, labelPos, textCol, label);
            }

            foreach (var tilePos in snapshot.TgtTileLocations)
            {
                if (tilePos == Vector2.Zero)
                {
                    continue;
                }

                if (!EssenceMapProjection.TryProjectGridToLargeMap(
                    playerGrid,
                    playerHeight,
                    tilePos,
                    playerHeight,
                    largeMapRealCenter,
                    largeMapDiag,
                    largeMap.Zoom,
                    this.Settings.LargeMapScaleMultiplier,
                    out var tileMapPos))
                {
                    continue;
                }

                if (this.Settings.DrawLargeMapGuideLine)
                {
                    drawList.AddLine(playerMapPos, tileMapPos, markerCol, 1.5f);
                }

                DrawDiamond(drawList, tileMapPos, radius, markerCol, 2.2f);
                var font = ImGui.GetFont();
                var markerFontSize = Math.Max(10f, ImGui.GetFontSize() * Math.Clamp(this.Settings.MarkerFontScale, 0.50f, 2.00f));
                var labelPos = new Vector2(tileMapPos.X + radius + 5f, tileMapPos.Y - (markerFontSize * 0.5f));
                drawList.AddText(font, markerFontSize, labelPos + Vector2.One, shadowCol, "精华瓦片");
                drawList.AddText(font, markerFontSize, labelPos, textCol, "精华瓦片");
            }
        }

        private void DrawWorldMarkers(AreaEssenceSnapshot snapshot)
        {
            var inGameState = Core.States.InGameStateObject;
            var worldInstance = inGameState.CurrentWorldInstance;
            var areaInstance = inGameState.CurrentAreaInstance;
            if (worldInstance == null || !areaInstance.Player.IsValid ||
                !areaInstance.Player.TryGetComponent<Render>(out var playerRender))
            {
                return;
            }

            var winW = Core.Process.WindowArea.Width;
            var winH = Core.Process.WindowArea.Height;
            if (winW <= 0 || winH <= 0)
            {
                return;
            }

            var playerScreen = worldInstance.WorldToScreen(playerRender.WorldPosition, playerRender.TerrainHeight);
            var playerScreenValid = IsReasonableScreenPoint(playerScreen, winW, winH);

            var drawList = ImGui.GetBackgroundDrawList();
            var markerCol = ImGuiHelper.Color(this.Settings.MapMarkerColor);
            var lineCol = ImGuiHelper.Color(this.Settings.WorldLineColor);
            var textCol = ImGuiHelper.Color(new Vector4(1f, 1f, 1f, 1f));
            var shadowCol = ImGuiHelper.Color(new Vector4(0f, 0f, 0f, 0.85f));

            DetectedEssenceEntity? nearest = null;
            foreach (var entity in this.SelectEntitiesToDisplay(snapshot.Entities))
            {
                if (!entity.IsAlive || entity.WorldPosition == Vector3.Zero)
                {
                    continue;
                }

                if (nearest == null || entity.DistanceToPlayerGrid < nearest.DistanceToPlayerGrid)
                {
                    nearest = entity;
                }

                var pos = new StdTuple3D<float>
                {
                    X = entity.WorldPosition.X,
                    Y = entity.WorldPosition.Y,
                    Z = entity.WorldPosition.Z,
                };
                var screen = worldInstance.WorldToScreen(pos, entity.TerrainHeight);
                if (!IsReasonableScreenPoint(screen, winW, winH))
                {
                    continue;
                }

                drawList.AddCircle(screen, this.Settings.WorldMarkerRadius, markerCol, 28, 2.2f);
                var spiritTag = entity.IsBeast && entity.BaseSpiritReservationPercent.HasValue
                    ? $" [{entity.BaseSpiritReservationPercent:0.0}%精魂]"
                    : string.Empty;
                var label = $"精华: {entity.ShortName}{spiritTag} ({entity.DistanceToPlayerGrid:0}g)";
                var font = ImGui.GetFont();
                var baseFontSize = Math.Max(1f, ImGui.GetFontSize());
                var markerScale = Math.Clamp(this.Settings.MarkerFontScale, 0.50f, 2.00f);
                var markerFontSize = Math.Max(10f, baseFontSize * markerScale);
                var textSize = ImGui.CalcTextSize(label) * (markerFontSize / baseFontSize);
                var textPos = new Vector2(screen.X - (textSize.X * 0.5f), screen.Y - this.Settings.WorldMarkerRadius - textSize.Y - 4f);
                drawList.AddText(font, markerFontSize, textPos + Vector2.One, shadowCol, label);
                drawList.AddText(font, markerFontSize, textPos, textCol, label);
            }

            if (this.Settings.DrawWorldGuideLine && nearest != null && playerScreenValid)
            {
                var pos = new StdTuple3D<float>
                {
                    X = nearest.WorldPosition.X,
                    Y = nearest.WorldPosition.Y,
                    Z = nearest.WorldPosition.Z,
                };
                var targetScreen = worldInstance.WorldToScreen(pos, nearest.TerrainHeight);
                if (IsReasonableScreenPoint(targetScreen, winW * 2, winH * 2))
                {
                    var clamped = new Vector2(
                        Math.Clamp(targetScreen.X, 16f, winW - 16f),
                        Math.Clamp(targetScreen.Y, 16f, winH - 16f));
                    drawList.AddLine(playerScreen, clamped, lineCol, 2.0f);
                }
            }
        }

        private IEnumerator<Wait> OnAreaChangedLoop()
        {
            while (true)
            {
                yield return new Wait(RemoteEvents.AreaChanged);
                try
                {
                    var hash = Core.States.InGameStateObject.CurrentAreaInstance.AreaHash ?? string.Empty;
                    if (!string.Equals(hash, this.currentAreaHash, StringComparison.Ordinal))
                    {
                        this.ResetAreaCache(hash);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[EssenceDetector.OnAreaChanged] {ex.Message}");
                }

                yield return new Wait(0.25d);
                try
                {
                    this.RefreshEntityAndTileSnapshot(forceSleepingScan: true);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[EssenceDetector.OnAreaChanged.scan] {ex.Message}");
                }
            }
        }

        private IEnumerator<Wait> OnPreloadsUpdatedLoop()
        {
            while (true)
            {
                yield return new Wait(HybridEvents.PreloadsUpdated);
                try
                {
                    this.RefreshPreloadsFromMemory();
                    this.RefreshEntityAndTileSnapshot(forceSleepingScan: true);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[EssenceDetector.OnPreloadsUpdated] {ex.Message}");
                }
            }
        }

        private IEnumerator<Wait> OnPeriodicScanLoop()
        {
            while (true)
            {
                yield return new Wait(0.25d);
                if (!this.Settings.Enabled || Core.States.GameCurrentState != GameStateTypes.InGameState)
                {
                    continue;
                }

                try
                {
                    var areaDetails = Core.States.InGameStateObject.CurrentWorldInstance?.AreaDetails;
                    if (areaDetails != null && (areaDetails.IsTown || areaDetails.IsHideout))
                    {
                        continue;
                    }

                    var hash = Core.States.InGameStateObject.CurrentAreaInstance.AreaHash ?? string.Empty;
                    if (!string.IsNullOrEmpty(hash) && !string.Equals(hash, this.currentAreaHash, StringComparison.Ordinal))
                    {
                        this.ResetAreaCache(hash);
                        this.RefreshPreloadsFromMemory();
                    }

                    var shouldScanSleeping = this.Settings.EnableSleepingScan &&
                        this.lastSleepingScanTimer.Elapsed.TotalSeconds >= Math.Max(0.5f, this.Settings.SleepingScanIntervalSeconds);
                    this.RefreshEntityAndTileSnapshot(forceSleepingScan: shouldScanSleeping);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[EssenceDetector.OnPeriodicScan] {ex.Message}");
                }
            }
        }

        private void ResetAreaCache(string newAreaHash)
        {
            this.currentAreaHash = newAreaHash;
            this.preloadsReady = false;
            this.totalPreloadsScanned = 0;
            this.lastSleepingScanCount = 0;
            this.beepedForCurrentArea = false;
            this.areaTimer.Restart();
            this.lastSleepingScanTimer.Restart();

            lock (this.preloadLock)
            {
                this.cachedPreloadHits.Clear();
                this.cachedPreloadTypes.Clear();
            }

            this.cachedSleepingHits.Clear();

            var (areaId, areaName, areaAct, areaLevel, isEndgameMap) = ReadAreaMetadata();
            Volatile.Write(ref this.latestSnapshot, new AreaEssenceSnapshot
            {
                AreaId = areaId,
                AreaName = areaName,
                AreaHash = newAreaHash,
                AreaAct = areaAct,
                AreaLevel = areaLevel,
                IsEndgameMap = isEndgameMap,
                PreloadsReady = false,
            });
        }

        private void RefreshPreloadsFromMemory()
        {
            var matchedPaths = new List<string>();
            var detectedTypes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var total = 0;

            if (this.Settings.EnablePreloadDetection)
            {
                var pathNames = Core.CurrentAreaLoadedFiles.PathNames;
                total = pathNames.Count;
                foreach (var kv in pathNames)
                {
                    var path = kv.Key;
                    if (EssenceMatcher.IsEssencePreloadPath(
                        path,
                        this.Settings.CustomIncludeKeywords,
                        this.Settings.CustomExcludeKeywords))
                    {
                        matchedPaths.Add(path);
                        var typeLabel = EssenceMatcher.ResolveEssenceTypeLabel(path);
                        if (!string.IsNullOrEmpty(typeLabel))
                        {
                            detectedTypes.Add(typeLabel);
                        }
                    }
                }
            }

            matchedPaths.Sort(StringComparer.OrdinalIgnoreCase);

            lock (this.preloadLock)
            {
                this.cachedPreloadHits.Clear();
                this.cachedPreloadHits.AddRange(matchedPaths);
                this.cachedPreloadTypes.Clear();
                this.cachedPreloadTypes.AddRange(detectedTypes);
                this.totalPreloadsScanned = total;
                this.preloadsReady = true;
            }
        }

        private void RefreshEntityAndTileSnapshot(bool forceSleepingScan)
        {
            var areaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
            if (areaInstance.Address == IntPtr.Zero)
            {
                return;
            }

            var playerGrid = Vector2.Zero;
            var hasPlayerPos = false;
            var playerRes = ReadPlayerReservationProfile(areaInstance.Player);
            if (areaInstance.Player.IsValid && areaInstance.Player.TryGetComponent<Render>(out var playerRender))
            {
                var gp = playerRender.GridPosition;
                if (IsPlausibleGridPos(gp.X, gp.Y))
                {
                    playerGrid = new Vector2(gp.X, gp.Y);
                    hasPlayerPos = true;
                }
            }

            // 1. TGT tiles
            var matchedTiles = new List<string>();
            var tileLocations = new List<Vector2>();
            if (this.Settings.EnableTgtTileScan)
            {
                try
                {
                    foreach (var kv in areaInstance.TgtTilesLocations)
                    {
                        if (!EssenceMatcher.IsEssenceTgtTile(
                            kv.Key,
                            this.Settings.CustomIncludeKeywords,
                            this.Settings.CustomExcludeKeywords))
                        {
                            continue;
                        }

                        matchedTiles.Add(kv.Key);
                        if (kv.Value != null)
                        {
                            foreach (var pt in kv.Value)
                            {
                                if (IsPlausibleGridPos(pt.X, pt.Y))
                                {
                                    tileLocations.Add(pt);
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore transient rebuild on area transition.
                }
            }

            // 2. SleepingEntities extended scan (monoliths + sleeping rare Essence monsters)
            if (forceSleepingScan && this.Settings.EnableSleepingScan)
            {
                this.ScanSleepingEntitiesForEssence(areaInstance);
            }

            // 3. Collect known monolith anchor positions for proximity association fallback
            var monolithAnchors = new List<Vector2>(tileLocations);
            foreach (var rec in this.cachedSleepingHits.Values)
            {
                if (!rec.IsMonster && rec.GridPosition != Vector2.Zero)
                {
                    monolithAnchors.Add(rec.GridPosition);
                }
            }

            // First pass over AwakeEntities: direct Essence monoliths & confirmed Essence monsters
            var entitiesById = new Dictionary<uint, DetectedEssenceEntity>();
            var detectedTypes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidateRareMonsters = new List<Entity>();

            foreach (var entity in areaInstance.AwakeEntities.Values)
            {
                try
                {
                    if (!entity.IsValid)
                    {
                        continue;
                    }

                    var inspected = this.InspectAwakeEntity(entity, hasPlayerPos, playerGrid, playerRes, forceIncludeByProximity: false);
                    if (inspected != null)
                    {
                        entitiesById[inspected.EntityId] = inspected;
                        foreach (var lbl in inspected.EssenceLabels)
                        {
                            detectedTypes.Add(lbl);
                        }

                        if (!inspected.IsMonster && inspected.GridPosition != Vector2.Zero)
                        {
                            monolithAnchors.Add(inspected.GridPosition);
                        }
                    }
                    else if (this.Settings.AssociateNearbyRareMonstersWithMonolith &&
                             entity.EntityType == EntityTypes.Monster &&
                             entity.TryGetComponent<ObjectMagicProperties>(out var omp, false) &&
                             omp.Rarity >= Rarity.Rare)
                    {
                        candidateRareMonsters.Add(entity);
                    }
                }
                catch
                {
                    // Skip torn-read entity safely.
                }
            }

            // Second pass: associate Rare/Unique monsters sitting inside/adjacent to an Essence monolith
            if (this.Settings.AssociateNearbyRareMonstersWithMonolith &&
                monolithAnchors.Count > 0 &&
                candidateRareMonsters.Count > 0)
            {
                var linkRadiusSq = this.Settings.MonolithMonsterLinkRadius * this.Settings.MonolithMonsterLinkRadius;
                foreach (var monster in candidateRareMonsters)
                {
                    try
                    {
                        if (entitiesById.ContainsKey(monster.Id) ||
                            !monster.TryGetComponent<Render>(out var r, false))
                        {
                            continue;
                        }

                        var mGrid = new Vector2(r.GridPosition.X, r.GridPosition.Y);
                        if (!IsPlausibleGridPos(mGrid.X, mGrid.Y))
                        {
                            continue;
                        }

                        var nearMonolith = false;
                        for (var i = 0; i < monolithAnchors.Count; i++)
                        {
                            if (Vector2.DistanceSquared(mGrid, monolithAnchors[i]) <= linkRadiusSq)
                            {
                                nearMonolith = true;
                                break;
                            }
                        }

                        if (!nearMonolith)
                        {
                            continue;
                        }

                        var linked = this.InspectAwakeEntity(monster, hasPlayerPos, playerGrid, playerRes, forceIncludeByProximity: true);
                        if (linked != null)
                        {
                            entitiesById[linked.EntityId] = linked;
                            foreach (var lbl in linked.EssenceLabels)
                            {
                                detectedTypes.Add(lbl);
                            }
                        }
                    }
                    catch
                    {
                        // Skip safely.
                    }
                }
            }

            // Merge SleepingEntities that are not currently awake
            foreach (var kv in this.cachedSleepingHits)
            {
                if (entitiesById.ContainsKey(kv.Key))
                {
                    continue;
                }

                var rec = kv.Value;
                var built = this.BuildDetectedFromSleeping(rec, hasPlayerPos, playerGrid, playerRes);
                entitiesById[built.EntityId] = built;
                foreach (var lbl in built.EssenceLabels)
                {
                    detectedTypes.Add(lbl);
                }
            }

            // Combine with preloads
            List<string> preloadPathsCopy;
            bool isPreloadsReady;
            int totalPreloads;
            lock (this.preloadLock)
            {
                preloadPathsCopy = new List<string>(this.cachedPreloadHits);
                foreach (var t in this.cachedPreloadTypes)
                {
                    detectedTypes.Add(t);
                }

                isPreloadsReady = this.preloadsReady;
                totalPreloads = this.totalPreloadsScanned;
            }

            var sources = EssenceDetectionSource.None;
            if (preloadPathsCopy.Count > 0) sources |= EssenceDetectionSource.Preload;
            if (matchedTiles.Count > 0) sources |= EssenceDetectionSource.TgtTile;
            if (entitiesById.Values.Any(e => e.Source == EssenceDetectionSource.SleepingEntity)) sources |= EssenceDetectionSource.SleepingEntity;
            if (entitiesById.Values.Any(e => e.Source == EssenceDetectionSource.AwakeEntity)) sources |= EssenceDetectionSource.AwakeEntity;

            var sortedEntities = entitiesById.Values
                .OrderByDescending(e => e.IsAlive)
                .ThenByDescending(e => e.IsMonster)
                .ThenByDescending(e => e.HighlightedMods.Count > 0)
                .ThenByDescending(e => e.IsBeast)
                .ThenByDescending(e => e.TotalModCount)
                .ThenBy(e => float.IsFinite(e.DistanceToPlayerGrid) ? e.DistanceToPlayerGrid : float.MaxValue)
                .ToList();

            var (areaId, areaName, areaAct, areaLevel, isEndgameMap) = ReadAreaMetadata();
            var snapshot = new AreaEssenceSnapshot
            {
                AreaId = areaId,
                AreaName = areaName,
                AreaHash = this.currentAreaHash,
                AreaAct = areaAct,
                AreaLevel = areaLevel,
                IsEndgameMap = isEndgameMap,
                PreloadsReady = isPreloadsReady,
                TotalPreloadsScanned = totalPreloads,
                LastSleepingEntitiesScanned = this.lastSleepingScanCount,
                PlayerReservation = playerRes,
                ActiveSources = sources,
                DetectedEssenceTypes = detectedTypes.ToList(),
                MatchedPreloadPaths = preloadPathsCopy,
                MatchedTgtTiles = matchedTiles,
                TgtTileLocations = tileLocations,
                Entities = sortedEntities,
            };

            Volatile.Write(ref this.latestSnapshot, snapshot);

            if (snapshot.HasEssence && this.Settings.PlayBeepOnFirstDetect && !this.beepedForCurrentArea)
            {
                this.beepedForCurrentArea = true;
                try
                {
                    Console.Beep(1046, 120);
                }
                catch
                {
                    // Ignore audio absence.
                }
            }
        }

        private void ScanSleepingEntitiesForEssence(AreaInstance areaInstance)
        {
            this.lastSleepingScanTimer.Restart();
            var freshSleeping = new ConcurrentDictionary<uint, SleepingEssenceRecord>();
            var sleepingRareMonsters = new ConcurrentBag<SleepingEssenceRecord>();
            var includes = this.Settings.CustomIncludeKeywords.ToArray();
            var excludes = this.Settings.CustomExcludeKeywords.ToArray();
            var scanMonsters = this.Settings.ScanSleepingMonstersForEssenceMods;

            try
            {
                this.lastSleepingScanCount = areaInstance.ScanSleepingEntities(
                    path =>
                        EssenceMatcher.IsEssenceEntityPath(path, includes, excludes) ||
                        (scanMonsters && path.StartsWith("Metadata/Monsters/", StringComparison.OrdinalIgnoreCase)),
                    (key, entity) =>
                    {
                        try
                        {
                            var path = entity.Path ?? string.Empty;
                            var isPathMatch = EssenceMatcher.IsEssenceEntityPath(path, includes, excludes);
                            var isMonsterPath = path.StartsWith("Metadata/Monsters/", StringComparison.OrdinalIgnoreCase);

                            var rarityName = string.Empty;
                            var isRareOrUnique = false;
                            var rawMods = new List<(string name, (float value0, float value1) values)>();
                            var hasEssenceMod = false;

                            if (entity.TryGetComponent<ObjectMagicProperties>(out var omp, false))
                            {
                                rarityName = omp.Rarity.ToString();
                                isRareOrUnique = omp.Rarity >= Rarity.Rare;
                                if (omp.Mods != null && omp.Mods.Count > 0)
                                {
                                    foreach (var m in omp.Mods.ToArray())
                                    {
                                        if (string.IsNullOrWhiteSpace(m.name)) continue;
                                        rawMods.Add(m);
                                        if (EssenceMatcher.IsEssenceModName(m.name))
                                        {
                                            hasEssenceMod = true;
                                        }
                                    }
                                }
                            }

                            var isFrozen = false;
                            var hasEssenceStat = false;
                            if ((isPathMatch || isRareOrUnique) && entity.TryGetComponent<Stats>(out var stats, false))
                            {
                                hasEssenceStat = CheckEssenceStats(stats, out isFrozen);
                            }

                            var iconName = string.Empty;
                            var hasEssenceIcon = false;
                            if ((isPathMatch || isRareOrUnique) &&
                                entity.TryGetComponent<MinimapIcon>(out var mi, false) &&
                                !string.IsNullOrEmpty(mi.IconName))
                            {
                                iconName = mi.IconName;
                                hasEssenceIcon = EssenceMatcher.IsEssenceMinimapIcon(iconName);
                            }

                            var confirmedEssence = isPathMatch || hasEssenceMod || hasEssenceStat || hasEssenceIcon;
                            if (!confirmedEssence && !(isMonsterPath && isRareOrUnique && this.Settings.AssociateNearbyRareMonstersWithMonolith))
                            {
                                return;
                            }

                            var grid = Vector2.Zero;
                            var world = Vector3.Zero;
                            var terrainH = 0f;
                            if (entity.TryGetComponent<Render>(out var r, false))
                            {
                                if (IsPlausibleGridPos(r.GridPosition.X, r.GridPosition.Y))
                                {
                                    grid = new Vector2(r.GridPosition.X, r.GridPosition.Y);
                                }

                                if (IsPlausibleWorldPos(r.WorldPosition.X, r.WorldPosition.Y, r.WorldPosition.Z))
                                {
                                    world = new Vector3(r.WorldPosition.X, r.WorldPosition.Y, r.WorldPosition.Z);
                                }

                                if (float.IsFinite(r.TerrainHeight))
                                {
                                    terrainH = r.TerrainHeight;
                                }
                            }

                            var rec = new SleepingEssenceRecord(
                                entity.Id,
                                path,
                                iconName,
                                rarityName,
                                isMonsterPath,
                                entity.MonsterCategory,
                                isFrozen || !isMonsterPath,
                                grid,
                                world,
                                terrainH,
                                rawMods,
                                AssociatedByProximity: !confirmedEssence);

                            if (confirmedEssence)
                            {
                                freshSleeping[entity.Id] = rec;
                            }
                            else
                            {
                                sleepingRareMonsters.Add(rec);
                            }
                        }
                        catch
                        {
                            // Skip torn sleeping entity.
                        }
                    });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EssenceDetector.SleepingScan] {ex.Message}");
            }

            // Link sleeping rare monsters sitting right on a sleeping monolith
            if (this.Settings.AssociateNearbyRareMonstersWithMonolith && !sleepingRareMonsters.IsEmpty)
            {
                var anchors = freshSleeping.Values
                    .Where(v => !v.IsMonster && v.GridPosition != Vector2.Zero)
                    .Select(v => v.GridPosition)
                    .ToList();
                if (anchors.Count > 0)
                {
                    var radiusSq = this.Settings.MonolithMonsterLinkRadius * this.Settings.MonolithMonsterLinkRadius;
                    foreach (var m in sleepingRareMonsters)
                    {
                        if (m.GridPosition == Vector2.Zero || freshSleeping.ContainsKey(m.Id))
                        {
                            continue;
                        }

                        for (var i = 0; i < anchors.Count; i++)
                        {
                            if (Vector2.DistanceSquared(m.GridPosition, anchors[i]) <= radiusSq)
                            {
                                freshSleeping[m.Id] = m;
                                break;
                            }
                        }
                    }
                }
            }

            this.cachedSleepingHits.Clear();
            foreach (var kv in freshSleeping)
            {
                this.cachedSleepingHits[kv.Key] = kv.Value;
            }
        }

        private DetectedEssenceEntity? InspectAwakeEntity(
            Entity entity,
            bool hasPlayerPos,
            Vector2 playerGrid,
            PlayerReservationProfile playerRes,
            bool forceIncludeByProximity)
        {
            var path = entity.Path ?? string.Empty;
            var reasons = new List<string>(4);
            var essenceLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var matchedPath = EssenceMatcher.IsEssenceEntityPath(
                path,
                this.Settings.CustomIncludeKeywords,
                this.Settings.CustomExcludeKeywords);
            if (matchedPath)
            {
                reasons.Add("Path");
                var lbl = EssenceMatcher.ResolveEssenceTypeLabel(path);
                if (!string.IsNullOrEmpty(lbl)) essenceLabels.Add(lbl);
            }

            var iconName = string.Empty;
            if (entity.TryGetComponent<MinimapIcon>(out var minimapIcon, false) &&
                !string.IsNullOrEmpty(minimapIcon.IconName))
            {
                iconName = minimapIcon.IconName;
                if (EssenceMatcher.IsEssenceMinimapIcon(iconName))
                {
                    reasons.Add($"Icon:{iconName}");
                }
            }

            var isFrozenInMonolith = false;
            if (entity.TryGetComponent<Stats>(out var stats, false) && CheckEssenceStats(stats, out isFrozenInMonolith))
            {
                reasons.Add(isFrozenInMonolith ? "Stat:monster_inside_monolith" : "Stat:is_essence_monster");
            }

            var rarityName = string.Empty;
            var rawMods = new List<(string name, (float value0, float value1) values)>();
            if (entity.TryGetComponent<ObjectMagicProperties>(out var omp, false))
            {
                rarityName = omp.Rarity.ToString();
                if (omp.Mods != null && omp.Mods.Count > 0)
                {
                    foreach (var m in omp.Mods.ToArray())
                    {
                        if (string.IsNullOrWhiteSpace(m.name)) continue;
                        rawMods.Add(m);
                        if (EssenceMatcher.IsEssenceModName(m.name))
                        {
                            reasons.Add($"Mod:{m.name}");
                            var lbl = EssenceMatcher.ResolveEssenceTypeLabel(m.name);
                            if (!string.IsNullOrEmpty(lbl)) essenceLabels.Add(lbl);
                        }
                    }
                }
                else if (omp.ModNames != null && omp.ModNames.Count > 0)
                {
                    foreach (var modName in omp.ModNames.ToArray())
                    {
                        if (string.IsNullOrWhiteSpace(modName)) continue;
                        rawMods.Add((modName, (float.NaN, float.NaN)));
                        if (EssenceMatcher.IsEssenceModName(modName))
                        {
                            reasons.Add($"Mod:{modName}");
                            var lbl = EssenceMatcher.ResolveEssenceTypeLabel(modName);
                            if (!string.IsNullOrEmpty(lbl)) essenceLabels.Add(lbl);
                        }
                    }
                }
            }

            if (entity.TryGetComponent<Buffs>(out var buffs, false) && buffs.StatusEffects != null)
            {
                foreach (var kv in buffs.StatusEffects)
                {
                    if (EssenceMatcher.IsEssenceBuffName(kv.Key))
                    {
                        reasons.Add($"Buff:{kv.Key}");
                        if (kv.Key.Contains("monolith", StringComparison.OrdinalIgnoreCase))
                        {
                            isFrozenInMonolith = true;
                        }
                    }
                }
            }

            if (forceIncludeByProximity)
            {
                reasons.Add("NearMonolith");
            }

            if (reasons.Count == 0)
            {
                return null;
            }

            var gridPos = Vector2.Zero;
            var worldPos = Vector3.Zero;
            var terrainH = 0f;
            if (entity.TryGetComponent<Render>(out var render, false))
            {
                if (IsPlausibleGridPos(render.GridPosition.X, render.GridPosition.Y))
                {
                    gridPos = new Vector2(render.GridPosition.X, render.GridPosition.Y);
                }

                if (IsPlausibleWorldPos(render.WorldPosition.X, render.WorldPosition.Y, render.WorldPosition.Z))
                {
                    worldPos = new Vector3(render.WorldPosition.X, render.WorldPosition.Y, render.WorldPosition.Z);
                }

                if (float.IsFinite(render.TerrainHeight))
                {
                    terrainH = render.TerrainHeight;
                }
            }

            var isMonster = entity.EntityType == EntityTypes.Monster ||
                            path.StartsWith("Metadata/Monsters/", StringComparison.OrdinalIgnoreCase);
            var isAlive = entity.EntityState != EntityStates.Useless;
            if (isMonster && entity.TryGetComponent<Life>(out var life, false))
            {
                isAlive = isAlive && life.IsAlive;
            }

            return this.BuildDetectedEntity(
                entity.Id,
                path,
                iconName,
                isMonster ? rarityName : string.Empty,
                EssenceDetectionSource.AwakeEntity,
                isMonster,
                entity.MonsterCategory,
                isFrozenInMonolith,
                isAlive,
                forceIncludeByProximity,
                gridPos,
                worldPos,
                terrainH,
                hasPlayerPos,
                playerGrid,
                playerRes,
                rawMods,
                essenceLabels,
                string.Join("+", reasons.Distinct(StringComparer.Ordinal)));
        }

        private DetectedEssenceEntity BuildDetectedFromSleeping(
            SleepingEssenceRecord rec,
            bool hasPlayerPos,
            Vector2 playerGrid,
            PlayerReservationProfile playerRes)
        {
            var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pathLabel = EssenceMatcher.ResolveEssenceTypeLabel(rec.Path);
            if (!string.IsNullOrEmpty(pathLabel))
            {
                labels.Add(pathLabel);
            }

            foreach (var m in rec.RawMods)
            {
                if (EssenceMatcher.IsEssenceModName(m.name))
                {
                    var lbl = EssenceMatcher.ResolveEssenceTypeLabel(m.name);
                    if (!string.IsNullOrEmpty(lbl)) labels.Add(lbl);
                }
            }

            return this.BuildDetectedEntity(
                rec.Id,
                rec.Path,
                rec.IconName,
                rec.IsMonster ? rec.RarityName : string.Empty,
                EssenceDetectionSource.SleepingEntity,
                rec.IsMonster,
                rec.MonsterCategory,
                rec.IsFrozenInMonolith,
                isAlive: true,
                rec.AssociatedByProximity,
                rec.GridPosition,
                rec.WorldPosition,
                rec.TerrainHeight,
                hasPlayerPos,
                playerGrid,
                playerRes,
                rec.RawMods,
                labels,
                rec.AssociatedByProximity ? "SleepingNearMonolith" : "SleepingEntity");
        }

        private DetectedEssenceEntity BuildDetectedEntity(
            uint entityId,
            string path,
            string iconName,
            string rarityName,
            EssenceDetectionSource source,
            bool isMonster,
            MonsterCategory category,
            bool isFrozenInMonolith,
            bool isAlive,
            bool associatedByProximity,
            Vector2 gridPos,
            Vector3 worldPos,
            float terrainH,
            bool hasPlayerPos,
            Vector2 playerGrid,
            PlayerReservationProfile playerRes,
            List<(string name, (float value0, float value1) values)> rawMods,
            HashSet<string> essenceLabels,
            string matchReason)
        {
            var shortName = EssenceMatcher.ExtractShortEntityName(path);
            var isBeast = isMonster && category.HasFlag(MonsterCategory.Beast);
            var catLabel = FormatMonsterCategory(category);

            var displayName = shortName;
            var isSpiritKnown = false;
            double? baseSpirit = null;
            double? effectiveSpirit = null;
            var spiritSource = string.Empty;

            if (isBeast)
            {
                var lookup = this.beastSpiritDb.Lookup(
                    path,
                    playerRes.TotalEfficiencyPercent,
                    playerRes.CompanionReservationModifierPercent);
                if (lookup.IsKnown)
                {
                    displayName = lookup.DisplayName;
                    isSpiritKnown = true;
                    baseSpirit = lookup.BaseSpiritPercent;
                    effectiveSpirit = lookup.EffectiveSpiritPercent;
                    spiritSource = lookup.Source;
                }
                else
                {
                    spiritSource = lookup.Source;
                }
            }

            var formattedMods = MonsterModTranslator.FormatMods(rawMods, this.Settings.HighlightModKeywords);
            var essenceMods = new List<FormattedModEntry>();
            var highlightedMods = new List<FormattedModEntry>();
            var otherMods = new List<FormattedModEntry>();
            var allRawIds = new List<string>(formattedMods.Count);

            for (var i = 0; i < formattedMods.Count; i++)
            {
                var fm = formattedMods[i];
                allRawIds.Add(fm.RawId);
                if (fm.IsEssenceMod)
                {
                    essenceMods.Add(fm);
                    essenceLabels.Add(fm.DisplayLabel);
                }
                else if (fm.IsHighlighted)
                {
                    highlightedMods.Add(fm);
                }
                else
                {
                    otherMods.Add(fm);
                }
            }

            var dist = hasPlayerPos && gridPos != Vector2.Zero
                ? EssenceMapProjection.GridDistance(playerGrid, gridPos)
                : float.NaN;
            var dir = hasPlayerPos && gridPos != Vector2.Zero
                ? EssenceMapProjection.GetScreenDirectionLabel(playerGrid, gridPos)
                : string.Empty;

            return new DetectedEssenceEntity
            {
                EntityId = entityId,
                MetadataPath = path,
                ShortName = shortName,
                DisplayName = displayName,
                MinimapIconName = iconName,
                RarityName = rarityName,
                Source = source,
                IsMonster = isMonster,
                IsBeast = isBeast,
                MonsterCategoryLabel = catLabel,
                IsFrozenInMonolith = isFrozenInMonolith,
                IsAlive = isAlive,
                AssociatedByMonolithProximity = associatedByProximity,
                IsSpiritKnown = isSpiritKnown,
                BaseSpiritReservationPercent = baseSpirit,
                EffectiveSpiritReservationPercent = effectiveSpirit,
                SpiritSource = spiritSource,
                GridPosition = gridPos,
                WorldPosition = worldPos,
                TerrainHeight = terrainH,
                DistanceToPlayerGrid = dist,
                DirectionLabel = dir,
                EssenceLabels = essenceLabels.ToList(),
                EssenceMods = essenceMods,
                HighlightedMods = highlightedMods,
                OtherMods = otherMods,
                AllRawModIds = allRawIds,
                MatchReason = matchReason,
            };
        }

        private static PlayerReservationProfile ReadPlayerReservationProfile(Entity player)
        {
            if (player == null || !player.IsValid || !player.TryGetComponent<Stats>(out var stats, false))
            {
                return default;
            }

            var compEff = ReadStatMax(stats, GameStats.reservation_efficiency_positive_percentage_of_companion_skills);
            var globalEff = ReadStatMax(stats, GameStats.spirit_reservation_efficiency_positive_percentage);
            if (globalEff == 0)
            {
                globalEff = ReadStatMax(stats, GameStats.base_spirit_reservation_efficiency_positive_percentage);
            }

            var compResMod = ReadStatMax(stats, GameStats.companion_reservation_positive_percentage);
            return new PlayerReservationProfile(compEff, globalEff, compResMod);
        }

        private static int ReadStatMax(Stats stats, GameStats key)
        {
            var val = 0;
            if (stats.StatsChangedByBuffAndActions != null)
            {
                lock (stats.StatsChangedByBuffAndActions)
                {
                    if (stats.StatsChangedByBuffAndActions.TryGetValue(key, out var v))
                    {
                        val = v;
                    }
                }
            }

            if (val == 0 && stats.StatsChangedByItems != null)
            {
                lock (stats.StatsChangedByItems)
                {
                    if (stats.StatsChangedByItems.TryGetValue(key, out var v))
                    {
                        val = v;
                    }
                }
            }

            return val;
        }

        private static bool CheckEssenceStats(Stats stats, out bool insideMonolith)
        {
            insideMonolith = false;
            var found = false;

            if (stats.StatsChangedByBuffAndActions != null)
            {
                lock (stats.StatsChangedByBuffAndActions)
                {
                    if (stats.StatsChangedByBuffAndActions.TryGetValue(GameStats.monster_inside_monolith, out var inMono) && inMono > 0)
                    {
                        insideMonolith = true;
                        found = true;
                    }

                    if (stats.StatsChangedByBuffAndActions.TryGetValue(GameStats.is_essence_monster, out var isEss) && isEss > 0)
                    {
                        found = true;
                    }
                }
            }

            if (stats.StatsChangedByItems != null)
            {
                lock (stats.StatsChangedByItems)
                {
                    if (stats.StatsChangedByItems.TryGetValue(GameStats.monster_inside_monolith, out var inMono) && inMono > 0)
                    {
                        insideMonolith = true;
                        found = true;
                    }

                    if (stats.StatsChangedByItems.TryGetValue(GameStats.is_essence_monster, out var isEss) && isEss > 0)
                    {
                        found = true;
                    }
                }
            }

            return found;
        }

        private void DumpCurrentAreaDiagnosticPaths()
        {
            try
            {
                var snap = Volatile.Read(ref this.latestSnapshot);
                var sb = new StringBuilder();
                sb.AppendLine($"=== EssenceDetector Diagnostic Dump @ {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
                sb.AppendLine($"Area: {snap.AreaName} (Id={snap.AreaId}, Act={snap.AreaAct}, Lv={snap.AreaLevel}, Map={snap.IsEndgameMap}, Hash={snap.AreaHash})");
                sb.AppendLine($"PlayerReservation: CompanionEff=+{snap.PlayerReservation.CompanionReservationEfficiencyPercent}%, GlobalSpiritEff=+{snap.PlayerReservation.GlobalSpiritReservationEfficiencyPercent}%, CompResMod={snap.PlayerReservation.CompanionReservationModifierPercent}%");
                sb.AppendLine();

                sb.AppendLine("[Detected Essence Entities & Full Mods]");
                foreach (var e in snap.Entities)
                {
                    var spiritInfo = e.IsBeast
                        ? (e.BaseSpiritReservationPercent.HasValue ? $"Base={e.BaseSpiritReservationPercent:0.0}% Eff={e.EffectiveSpiritReservationPercent?.ToString("0.0") ?? "-"}" : "UNKNOWN_BEAST_SPIRIT")
                        : $"NotBeast({e.MonsterCategoryLabel})";
                    sb.AppendLine($"  Id={e.EntityId} Source={e.Source} Path={e.MetadataPath} Rarity={e.RarityName} {spiritInfo} Reason={e.MatchReason}");
                    foreach (var m in e.AllRawModIds)
                    {
                        sb.AppendLine($"    Mod: {m}");
                    }
                }

                sb.AppendLine();
                sb.AppendLine("[Preloads containing essence/monolith]");
                var preloadCandidates = Core.CurrentAreaLoadedFiles.PathNames.Keys
                    .Where(EssenceMatcher.IsDiagnosticCandidate)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var p in preloadCandidates)
                {
                    var matched = EssenceMatcher.IsEssencePreloadPath(p, this.Settings.CustomIncludeKeywords, this.Settings.CustomExcludeKeywords);
                    sb.AppendLine($"  {(matched ? "[HIT] " : "[SKIP]")} {p}");
                }

                sb.AppendLine();
                sb.AppendLine("[TGT Tiles containing essence/monolith]");
                foreach (var kv in Core.States.InGameStateObject.CurrentAreaInstance.TgtTilesLocations)
                {
                    if (EssenceMatcher.IsDiagnosticCandidate(kv.Key))
                    {
                        sb.AppendLine($"  {kv.Key} (count={kv.Value?.Count ?? 0})");
                    }
                }

                var dumpText = sb.ToString();
                var dumpPath = Path.Join(this.DllDirectory, "essence_diag.txt");
                File.WriteAllText(dumpPath, dumpText, Encoding.UTF8);
                ImGui.SetClipboardText(dumpText);
                this.lastDiagnosticMessage = $"已导出 {snap.Entities.Count} 个精华实体与 {preloadCandidates.Count} 条预加载候选到剪贴板及 {dumpPath}";
            }
            catch (Exception ex)
            {
                this.lastDiagnosticMessage = $"导出失败: {ex.Message}";
            }
        }

        private void LoadSettings()
        {
            if (!File.Exists(this.SettingsPath))
            {
                this.Settings = new EssenceDetectorSettings();
                return;
            }

            try
            {
                this.Settings = JsonConvert.DeserializeObject<EssenceDetectorSettings>(File.ReadAllText(this.SettingsPath))
                    ?? new EssenceDetectorSettings();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EssenceDetector] Failed to load settings: {ex.Message}");
                this.Settings = new EssenceDetectorSettings();
            }
        }

        private static (string Id, string Name, int Act, int Level, bool IsEndgameMap) ReadAreaMetadata()
        {
            try
            {
                var inGame = Core.States.InGameStateObject;
                var details = inGame.CurrentWorldInstance?.AreaDetails;
                var areaId = details?.Id ?? string.Empty;
                var areaName = !string.IsNullOrEmpty(details?.Name)
                    ? details.Name
                    : (Core.States.AreaLoading.CurrentAreaName ?? string.Empty);
                var act = details?.Act ?? 0;
                var level = inGame.CurrentAreaInstance.CurrentAreaLevel;
                var isMap = areaId.StartsWith("Map", StringComparison.OrdinalIgnoreCase) ||
                            (act == 0 && level >= 65);
                return (areaId, areaName, act, level, isMap);
            }
            catch
            {
                return (string.Empty, string.Empty, 0, 0, false);
            }
        }

        private static string FormatMonsterCategory(MonsterCategory cat)
        {
            if (cat == MonsterCategory.None)
            {
                return "未分类";
            }

            var parts = new List<string>(3);
            if (cat.HasFlag(MonsterCategory.Beast)) parts.Add("野兽");
            if (cat.HasFlag(MonsterCategory.Humanoid)) parts.Add("人形");
            if (cat.HasFlag(MonsterCategory.Undead)) parts.Add("亡灵");
            if (cat.HasFlag(MonsterCategory.Construct)) parts.Add("构装");
            if (cat.HasFlag(MonsterCategory.Demon)) parts.Add("恶魔");
            if (cat.HasFlag(MonsterCategory.Eldritch)) parts.Add("异界");
            return string.Join("/", parts);
        }

        private static void DrawStringListEditor(string header, string idPrefix, List<string> list, ref string inputBuffer)
        {
            ImGui.Text(header);
            ImGui.SetNextItemWidth(260f);
            ImGui.InputText($"##{idPrefix}Input", ref inputBuffer, 128);
            ImGui.SameLine();
            if (ImGui.Button($"添加##{idPrefix}Add"))
            {
                var trimmed = inputBuffer.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !list.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                {
                    list.Add(trimmed);
                }

                inputBuffer = string.Empty;
            }

            for (var i = list.Count - 1; i >= 0; i--)
            {
                ImGui.BulletText(list[i]);
                ImGui.SameLine();
                if (ImGui.SmallButton($"删除##{idPrefix}Del{i}"))
                {
                    list.RemoveAt(i);
                }
            }
        }

        private static void DrawDiamond(ImDrawListPtr drawList, Vector2 center, float radius, uint color, float thickness)
        {
            var top = new Vector2(center.X, center.Y - radius);
            var right = new Vector2(center.X + radius, center.Y);
            var bottom = new Vector2(center.X, center.Y + radius);
            var left = new Vector2(center.X - radius, center.Y);
            drawList.AddQuad(top, right, bottom, left, color, thickness);
        }

        private static string FormatSourceFlags(EssenceDetectionSource sources)
        {
            if (sources == EssenceDetectionSource.None)
            {
                return "无";
            }

            var parts = new List<string>(4);
            if (sources.HasFlag(EssenceDetectionSource.Preload)) parts.Add("预加载");
            if (sources.HasFlag(EssenceDetectionSource.TgtTile)) parts.Add("瓦片");
            if (sources.HasFlag(EssenceDetectionSource.SleepingEntity)) parts.Add("远距休眠");
            if (sources.HasFlag(EssenceDetectionSource.AwakeEntity)) parts.Add("活跃实体");
            return string.Join("+", parts);
        }

        private static bool IsPlausibleGridPos(float x, float y) =>
            float.IsFinite(x) && float.IsFinite(y) && x > 0f && y > 0f && x < MaxPlausibleCoordAbs && y < MaxPlausibleCoordAbs;

        private static bool IsPlausibleWorldPos(float x, float y, float z) =>
            float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z) &&
            MathF.Abs(x) < MaxPlausibleCoordAbs && MathF.Abs(y) < MaxPlausibleCoordAbs && MathF.Abs(z) < MaxPlausibleCoordAbs &&
            (MathF.Abs(x) > 0.01f || MathF.Abs(y) > 0.01f);

        private static bool IsReasonableScreenPoint(Vector2 pt, float width, float height) =>
            float.IsFinite(pt.X) && float.IsFinite(pt.Y) &&
            pt != Vector2.Zero &&
            pt.X > -width && pt.X < width * 2f &&
            pt.Y > -height && pt.Y < height * 2f;

        private sealed record SleepingEssenceRecord(
            uint Id,
            string Path,
            string IconName,
            string RarityName,
            bool IsMonster,
            MonsterCategory MonsterCategory,
            bool IsFrozenInMonolith,
            Vector2 GridPosition,
            Vector3 WorldPosition,
            float TerrainHeight,
            List<(string name, (float value0, float value1) values)> RawMods,
            bool AssociatedByProximity);
    }
}
