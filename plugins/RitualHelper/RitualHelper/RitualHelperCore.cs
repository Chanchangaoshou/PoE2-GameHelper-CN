using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameOffsets.Objects.States.InGameState;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Newtonsoft.Json;

namespace RitualHelper;

public sealed class RitualHelperCore : PCore<RitualHelperSettings>
{
	private struct PriceLabelDraw
	{
		public Vector2 Pos;

		public string IconFile;

		public string FallbackUnitText;

		public float IconWidth;

		public float IconHeight;

		public string ValueText;

		public uint TextColor;

		public float FontSize;

		public float TextWidth;

		public string? DebugText;

		public Vector2 DebugPos;

		public float DebugFontSize;
	}

	private struct DeferFrame
	{
		public Vector2 Min;

		public Vector2 Max;
	}

	private sealed class KnownItem
	{
		public string Name = string.Empty;

		public double Chaos;

		public string Category = string.Empty;
	}

	private readonly struct RitualSlotCandidate(nint elementAddress, nint itemAddress, string itemPath, Vector2 position, Vector2 size)
	{
		public nint ElementAddress { get; } = elementAddress;

		public nint ItemAddress { get; } = itemAddress;

		public string ItemPath { get; } = itemPath;

		public Vector2 Position { get; } = position;

		public Vector2 Size { get; } = size;
	}

	private readonly Dictionary<string, List<string>> debugInventories = new Dictionary<string, List<string>>();

	private readonly HashSet<string> alertedItemsThisSession = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly CurrencyIconLoader currencyIcons = new CurrencyIconLoader();

	private static readonly int[] KnownItemAddressOffsets = new int[2] { 1248, 1272 };

	private static readonly int[] CurrencyExchangeRootPath = new int[3] { 114, 20, 6 };

	private static readonly string[] RitualSignatureTexts = new string[15]
	{
		"Rituals Remaining",
		"tribute to the king",
		"Reroll Favours",
		"Defer Item",
		"Ritual Favours",
		"剩餘祭壇",
		"剩余祭坛",
		"祭壇恩惠",
		"祭坛恩惠",
		"延遲物品",
		"延迟物品",
		"重骰恩惠",
		"重掷恩惠",
		"祭壇貢品",
		"祭坛贡品"
	};

	private MethodInfo? readUiOffsetMethod;

	private MethodInfo? readStdVectorMethod;

	private MethodInfo? readIntPtrMethod;

	private object? handleObj;

	private bool wasRitualWindowOpen;

	private Dictionary<string, string>? customNamesCache;

	private int selectedLeagueIndex = -1;

	private bool iconsReloadPending;

	private int? pendingSoundPlayback;

	private readonly List<PriceLabelDraw> cachedPriceLabels = new List<PriceLabelDraw>();

	private readonly List<DeferFrame> cachedDeferFrames = new List<DeferFrame>();

	private readonly List<string> windowItemNames = new List<string>();

	private Vector2 deferGridMin;

	private bool deferGridValid;

	private string deferInput = string.Empty;

	private string deferSearch = string.Empty;

	private readonly List<KnownItem> knownItems = new List<KnownItem>();

	private (DateTime Fetch, int Count) knownItemsStamp;

	private static readonly string[] DeferCategories = new string[7]
	{
		"Currency", "Omens", "Essences", "Runes", "Gems", "Fragments", "Uniques"
	};

	private readonly Dictionary<string, double> sessionStablePriceChaos = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	private object? uiParentsObj;

	private DateTime nextPriceRecomputeUtc = DateTime.MinValue;

	private nint scannedGridAddr = IntPtr.Zero;

	private string scannedGridSource = "None";

	private DateTime nextScanUtc = DateTime.MinValue;

	private DateTime nextOffsetProbeUtc = DateTime.MinValue;

	private int detectedItemAddressOffset = 1248;

	private string lastWindowSource = "None";

	private int lastSlotCount;

	private int lastPricedCount;

	private int lastFilteredByMinCount;

	private int lastNoPriceCount;

	private int lastDeferCount;

	private string lastRuntimeError = string.Empty;

	private string SettingPathname => Path.Join(base.DllDirectory, "config", "settings.txt");

	public override void DrawSettings()
	{
		try
		{
			LeagueProvider.EnsureLoaded();
			if (ImGui.BeginTabBar("##RitualHelperTabs"))
			{
				if (ImGui.BeginTabItem(base.PluginText.Title("tab.general", "General", "RitualHelperGeneralTab")))
				{
					ImGui.Checkbox(base.PluginText.Label("settings.show_prices", "Show Prices", "RitualHelperShowPrices"), ref base.Settings.ShowOverlay);
					ImGui.Separator();
					ImGui.Text(base.PluginText.T("section.display", "Display"));
					if (ImGui.RadioButton(base.PluginText.Label("currency.chaos", "Chaos (c)", "RitualHelperCurrencyChaos"), base.Settings.DisplayCurrency == 2))
					{
						base.Settings.DisplayCurrency = 2;
					}
					ImGui.SameLine();
					if (ImGui.RadioButton(base.PluginText.Label("currency.divine", "Divine (D)", "RitualHelperCurrencyDivine"), base.Settings.DisplayCurrency == 0))
					{
						base.Settings.DisplayCurrency = 0;
					}
					ImGui.SameLine();
					if (ImGui.RadioButton(base.PluginText.Label("currency.exalted", "Exalted (Ex)", "RitualHelperCurrencyExalted"), base.Settings.DisplayCurrency == 1))
					{
						base.Settings.DisplayCurrency = 1;
					}
					ImGui.SliderFloat(base.PluginText.Label("settings.font_scale", "Font Scale", "RitualHelperFontScale"), ref base.Settings.PriceFontScale, 0.1f, 2f);
					ImGui.SliderFloat(base.PluginText.Label("settings.offset_x", "Offset X", "RitualHelperOffsetX"), ref base.Settings.PriceOffsetX, -50f, 50f);
					ImGui.SliderFloat(base.PluginText.Label("settings.offset_y", "Offset Y", "RitualHelperOffsetY"), ref base.Settings.PriceOffsetY, -50f, 50f);
					ImGui.ColorEdit4(base.PluginText.Label("settings.text_color", "Text Color", "RitualHelperTextColor"), ref base.Settings.PriceTextColor);
					ImGui.SliderFloat(base.PluginText.Label("settings.min_display_value", "Min display value (Ex)", "RitualHelperMinDisplayValue"), ref base.Settings.MinDisplayExalted, 0f, 500f, "%.0f Ex");
					if (base.Settings.MinDisplayExalted > 0f)
					{
						double exChaos = PoeNinjaPriceFetcher.GetChaosPerExalted();
						double divChaos = Math.Max(PoeNinjaPriceFetcher.GetChaosPerDivine(), 1.0);
						double minChaos = (double)base.Settings.MinDisplayExalted * exChaos;
						double minDiv = minChaos / divChaos;
						ImGui.TextColored(new Vector4(0.85f, 0.85f, 0.55f, 1f), base.PluginText.F("settings.min_display_equiv", "Current threshold: {0:0} Ex ~= {1:0.#} c / {2:0.00} D (set to 0 to show all priced items)", new object[3]
						{
							base.Settings.MinDisplayExalted,
							minChaos,
							minDiv
						}));
						if (ImGui.Button(base.PluginText.Label("button.show_all_prices", "Set to 0 Ex (Show All)", "RitualHelperSetMinZero")))
						{
							base.Settings.MinDisplayExalted = 0f;
							nextPriceRecomputeUtc = DateTime.MinValue;
						}
					}
					ImGui.TextWrapped(base.PluginText.T("settings.display_help", "Prices are shown as value + currency orb icon (no background box)."));
					ImGui.Separator();
					ImGui.Text(base.PluginText.T("section.alert_sound", "Alert Sound"));
					ImGui.Checkbox(base.PluginText.Label("settings.enable_alert", "Enable alert", "RitualHelperEnableAlert"), ref base.Settings.PlayValueAlert);
					ImGui.SliderFloat(base.PluginText.Label("settings.alert_from_divine", "Alert from (Divine)", "RitualHelperAlertFromDivine"), ref base.Settings.AlertMinDivine, 0.05f, 50f, "%.3f");
					ImGui.Checkbox(base.PluginText.Label("settings.alert_on_defer", "Also alert when Defer rule matches", "RitualHelperAlertOnDefer"), ref base.Settings.PlayDeferAlert);
					int volumePercent = Math.Clamp((int)Math.Round(base.Settings.AlertVolume * 100f), 5, 100);
					if (ImGui.SliderInt(base.PluginText.Label("settings.alert_volume", "Alert volume", "RitualHelperAlertVolume"), ref volumePercent, 5, 100, "%d%%"))
					{
						base.Settings.AlertVolume = volumePercent / 100f;
					}
					ImGui.Text(base.PluginText.T("settings.sound", "Sound"));
					if (ImGui.RadioButton(base.PluginText.Label("sound.asterisk", "Asterisk", "RitualHelperSoundAsterisk"), base.Settings.AlertSound == 0))
					{
						base.Settings.AlertSound = 0;
					}
					ImGui.SameLine();
					if (ImGui.RadioButton(base.PluginText.Label("sound.exclamation", "Exclamation", "RitualHelperSoundExclamation"), base.Settings.AlertSound == 1))
					{
						base.Settings.AlertSound = 1;
					}
					ImGui.SameLine();
					if (ImGui.RadioButton(base.PluginText.Label("sound.hand", "Hand", "RitualHelperSoundHand"), base.Settings.AlertSound == 2))
					{
						base.Settings.AlertSound = 2;
					}
					if (ImGui.RadioButton(base.PluginText.Label("sound.question", "Question", "RitualHelperSoundQuestion"), base.Settings.AlertSound == 3))
					{
						base.Settings.AlertSound = 3;
					}
					ImGui.SameLine();
					if (ImGui.RadioButton(base.PluginText.Label("sound.beep", "Beep", "RitualHelperSoundBeep"), base.Settings.AlertSound == 4))
					{
						base.Settings.AlertSound = 4;
					}
					ImGui.SameLine();
					if (ImGui.RadioButton(base.PluginText.Label("sound.custom_wav", "Custom WAV", "RitualHelperSoundCustomWav"), base.Settings.AlertSound == 5))
					{
						base.Settings.AlertSound = 5;
					}
					if (base.Settings.AlertSound == 5)
					{
						base.Settings.CustomSoundPath ??= string.Empty;
						ImGui.SetNextItemWidth(320f);
						ImGui.InputText(base.PluginText.Label("settings.custom_wav_path", "WAV path (empty = alert.wav)", "RitualHelperCustomWavPath"), ref base.Settings.CustomSoundPath, 260u);
						ImGui.TextDisabled(base.PluginText.T("settings.custom_wav_help", "Place alert.wav in Plugins\\RitualHelper\\ or enter a full .wav file path."));
					}
					if (ImGui.Button(base.PluginText.Label("button.test_sound", "Test Sound", "RitualHelperTestSound")))
					{
						pendingSoundPlayback = base.Settings.AlertSound;
					}
					if (!string.IsNullOrEmpty(AlertSoundPlayer.LastStatus))
					{
						ImGui.SameLine();
						bool okStatus = AlertSoundPlayer.LastStatus.StartsWith("OK:", StringComparison.Ordinal);
						ImGui.TextColored(okStatus ? new Vector4(0.5f, 0.9f, 0.5f, 1f) : new Vector4(1f, 0.75f, 0.35f, 1f), AlertSoundPlayer.LastStatus);
					}
					ImGui.Separator();
					ImGui.TextWrapped(base.PluginText.T("settings.naming_help", "All items (currency and uniques) are named automatically from game memory. Prices come from poe2scout + poe.ninja; items missing there show no label (trade tools may differ)."));
					ImGui.EndTabItem();
				}
				if (ImGui.BeginTabItem(base.PluginText.Title("tab.defer", "Defer marking", "RitualHelperDeferTab")))
				{
					DrawDeferSettings();
					ImGui.EndTabItem();
				}
				if (ImGui.BeginTabItem(base.PluginText.Title("tab.data_source", "Data Source", "RitualHelperDataSourceTab")))
				{
					DrawPriceSourceSelector();
					DrawLeagueSelector();
					ImGui.SliderInt(base.PluginText.Label("settings.refresh_interval", "Refresh interval (min)", "RitualHelperRefreshInterval"), ref base.Settings.RefreshIntervalMin, 1, 120);
					if (ImGui.Button(base.PluginText.Label("button.refresh_prices", "Refresh Prices Now", "RitualHelperRefreshPrices")))
					{
						PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
						PoeNinjaPriceFetcher.ForceRefresh(base.DllDirectory, ignoreCooldown: true);
					}
					ImGui.SameLine();
					if (PoeNinjaPriceFetcher.IsFetching || LeagueProvider.IsLoading)
					{
						ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.2f, 1f), base.PluginText.T("status.loading", "Loading..."));
					}
					else if (PoeNinjaPriceFetcher.LastFetchUtc > DateTime.MinValue)
					{
						int mins = Math.Max(0, (int)(DateTime.UtcNow - PoeNinjaPriceFetcher.LastFetchUtc).TotalMinutes);
						string activeName = (PoeNinjaPriceFetcher.ActiveSource == 0) ? "poe.ninja" : "poe2scout";
						ImGui.TextColored(new Vector4(0.5f, 0.85f, 0.5f, 1f), base.PluginText.F("status.fetch_summary", "{0} items | {1} min ago", new object[2]
						{
							PoeNinjaPriceFetcher.LoadedItemCount,
							mins
						}) + $" ({activeName}, pathIdx:{PoeNinjaPriceFetcher.MetadataIndexCount})");
					}
					double divC = PoeNinjaPriceFetcher.GetChaosPerDivine();
					double exC = PoeNinjaPriceFetcher.GetChaosPerExalted();
					double divEx = (exC > 0.0) ? (divC / exC) : 0.0;
					ImGui.TextColored(new Vector4(0.75f, 0.85f, 1f, 1f), base.PluginText.F("status.rates_summary", "Rates: 1 D = {0:0.##} c | 1 Ex = {1:0.###} c | 1 D = {2:0.#} Ex", new object[3] { divC, exC, divEx }));
					if (!string.IsNullOrEmpty(PoeNinjaPriceFetcher.LastError))
					{
						ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), base.PluginText.F("status.last_error", "Last API error: {0}", new object[1] { PoeNinjaPriceFetcher.LastError }));
					}
					ImGui.TextWrapped(base.PluginText.T("settings.price_source_help", "Prices are estimates from poe2scout / poe.ninja (not live trade). Uniques use the higher of scout and ninja. Refresh after league economy shifts."));
					ImGui.EndTabItem();
				}
				if (ImGui.BeginTabItem(base.PluginText.Title("tab.advanced", "Advanced", "RitualHelperAdvancedTab")))
				{
					ImGui.Checkbox(base.PluginText.Label("settings.debug_mode", "Debug Mode (Show All Inventories)", "RitualHelperDebugMode"), ref base.Settings.DebugMode);
					ImGui.Checkbox(base.PluginText.Label("settings.diagnose_pricing", "Diagnose Pricing (label every tile)", "RitualHelperDiagnosePricing"), ref base.Settings.DiagnosePricing);
					ImGui.TextWrapped(base.PluginText.T("settings.diagnose_help", "When on, every ritual tile is labelled with its rarity, the base name read from memory, the final lookup name, and the internal id. Tiles with no price show a red 'NO PRICE'."));
					ImGui.Separator();
					ImGui.Checkbox(base.PluginText.Label("settings.force_bfs", "Force BFS window search (testing)", "RitualHelperForceBfs"), ref base.Settings.ForceBfsFallback);
					ImGui.TextWrapped(base.PluginText.T("settings.force_bfs_help", "Bypass the fast index chain and always locate the ritual window via the signature BFS fallback. Normally the fallback only engages if the index chain breaks after a patch."));
					ImGui.Separator();
					ImGui.TextColored(new Vector4(0.8f, 0.9f, 1f, 1f), base.PluginText.F("status.runtime_diag", "Window: {0} | Item offset: +0x{1:X} ({1}) | Slots: {2} | Priced: {3} | Below min: {4} | No price: {5}", new object[6]
					{
						lastWindowSource,
						detectedItemAddressOffset,
						lastSlotCount,
						lastPricedCount,
						lastFilteredByMinCount,
						lastNoPriceCount
					}) + $" | Defer: {lastDeferCount}");
					if (!string.IsNullOrEmpty(lastRuntimeError))
					{
						ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), "Runtime error: " + lastRuntimeError);
					}
					ImGui.EndTabItem();
				}
				ImGui.EndTabBar();
			}
			ImGui.Separator();
			ImGui.TextWrapped(base.PluginText.T("settings.footer_help", "This plugin reads items from the Ritual shop (Favours window) and displays prices on each item."));
		}
		finally
		{
			FlushPendingSound();
		}
	}

	private void DrawLeagueSelector()
	{
		IReadOnlyList<string> leagues = LeagueProvider.Leagues;
		if (leagues.Count == 0)
		{
			ImGui.InputText(base.PluginText.Label("settings.league", "League", "RitualHelperLeagueInput"), ref base.Settings.League, 64u);
			return;
		}
		if (!leagues.Any((string l) => string.Equals(l, base.Settings.League, StringComparison.OrdinalIgnoreCase)))
		{
			base.Settings.League = (string.IsNullOrEmpty(LeagueProvider.CurrentLeague) ? leagues[0] : LeagueProvider.CurrentLeague);
			ApplyPriceSettings();
		}
		if (selectedLeagueIndex < 0 || selectedLeagueIndex >= leagues.Count || !string.Equals(leagues[selectedLeagueIndex], base.Settings.League, StringComparison.OrdinalIgnoreCase))
		{
			selectedLeagueIndex = 0;
			for (int i = 0; i < leagues.Count; i++)
			{
				if (string.Equals(leagues[i], base.Settings.League, StringComparison.OrdinalIgnoreCase))
				{
					selectedLeagueIndex = i;
					break;
				}
			}
		}
		ImGui.SetNextItemWidth(260f);
		if (!ImGui.BeginCombo(base.PluginText.Label("settings.league", "League", "RitualHelperLeagueCombo"), leagues[selectedLeagueIndex]))
		{
			return;
		}
		for (int j = 0; j < leagues.Count; j++)
		{
			if (ImGui.Selectable(leagues[j], j == selectedLeagueIndex) && j != selectedLeagueIndex)
			{
				selectedLeagueIndex = j;
				base.Settings.League = leagues[j];
				ApplyPriceSettings();
			}
		}
		ImGui.EndCombo();
	}

	private void DrawPriceSourceSelector()
	{
		ImGui.Text(base.PluginText.T("settings.price_source", "Price source:"));
		int prev = base.Settings.PriceSource;
		if (ImGui.RadioButton("poe.ninja", base.Settings.PriceSource == 0))
		{
			base.Settings.PriceSource = 0;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton("poe2scout", base.Settings.PriceSource == 1))
		{
			base.Settings.PriceSource = 1;
		}
		if (base.Settings.PriceSource != prev)
		{
			ApplyPriceSettings();
		}
	}

	private void ApplyPriceSettings()
	{
		PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
		PoeNinjaPriceFetcher.ForceRefresh(base.DllDirectory, ignoreCooldown: true);
	}

	private void NormalizePriceSourceSetting()
	{
		if (base.Settings.PriceSource != 0 && base.Settings.PriceSource != 1)
		{
			base.Settings.PriceSource = 1;
		}
	}

	public override void DrawUI()
	{
		try
		{
			if ((!base.Settings.ShowOverlay && !base.Settings.HighlightDefer && !base.Settings.PlayValueAlert && !base.Settings.DiagnosePricing && !base.Settings.DebugMode) || (int)Core.States.GameCurrentState != 4)
			{
				return;
			}
			PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
			PoeNinjaPriceFetcher.RefreshIfNeeded();
			if (iconsReloadPending || currencyIcons.NeedsReload || !currencyIcons.TryGet("divine.png", out _, out _, out _))
			{
				currencyIcons.Reload();
				iconsReloadPending = false;
			}
			try
			{
				if (!EnsureMemoryReflection())
				{
					return;
				}
				ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
				nint gameUiAddr = (gameUi != null) ? ((RemoteObjectBase)gameUi).Address : IntPtr.Zero;
				if (gameUiAddr == IntPtr.Zero)
				{
					return;
				}

				bool windowOpen = TryLocateRitualRewardGrid(gameUi, gameUiAddr, out nint gridAddr, out string sourceTag);
				lastWindowSource = windowOpen ? sourceTag : "None";
				if (!windowOpen && wasRitualWindowOpen)
				{
					alertedItemsThisSession.Clear();
					sessionStablePriceChaos.Clear();
					cachedPriceLabels.Clear();
					cachedDeferFrames.Clear();
					windowItemNames.Clear();
					deferGridValid = false;
					nextPriceRecomputeUtc = DateTime.MinValue;
					lastSlotCount = 0;
					lastPricedCount = 0;
					lastFilteredByMinCount = 0;
					lastNoPriceCount = 0;
					lastDeferCount = 0;
				}
				wasRitualWindowOpen = windowOpen;
				if (windowOpen && (base.Settings.ShowOverlay || base.Settings.HighlightDefer || base.Settings.PlayValueAlert || base.Settings.DiagnosePricing))
				{
					DrawRitualPrices(gridAddr);
				}
				lastRuntimeError = string.Empty;
			}
			catch (Exception ex)
			{
				lastRuntimeError = ex.GetType().Name + ": " + ex.Message;
			}
			if (base.Settings.DebugMode)
			{
				UpdateDebugInventories();
				DrawDebugOverlay();
			}
		}
		finally
		{
			FlushPendingSound();
		}
	}

	private bool EnsureMemoryReflection()
	{
		if (handleObj != null && readUiOffsetMethod != null && readStdVectorMethod != null && readIntPtrMethod != null)
		{
			return true;
		}
		PoeNinjaPriceFetcher.Initialize(base.DllDirectory);
		currencyIcons.Initialize(base.DllDirectory);
		iconsReloadPending = true;
		handleObj = typeof(GameProcess).GetProperty("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Core.Process);
		if (handleObj == null)
		{
			return false;
		}
		MethodInfo[] methods = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		MethodInfo readMem = methods.FirstOrDefault((MethodInfo m) => m.Name == "ReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 1);
		MethodInfo readVec = methods.FirstOrDefault((MethodInfo m) => m.Name == "ReadStdVector" && m.IsGenericMethod);
		if (readMem == null || readVec == null)
		{
			return false;
		}
		readUiOffsetMethod = readMem.MakeGenericMethod(typeof(UiElementBaseOffset));
		readStdVectorMethod = readVec.MakeGenericMethod(typeof(nint));
		readIntPtrMethod = readMem.MakeGenericMethod(typeof(nint));
		return true;
	}

	private bool TryReadUiElement(nint addr, out UiElementBaseOffset offset)
	{
		offset = default;
		if (addr == IntPtr.Zero || readUiOffsetMethod == null || handleObj == null)
		{
			return false;
		}
		try
		{
			if (readUiOffsetMethod.Invoke(handleObj, new object[1] { addr }) is UiElementBaseOffset val)
			{
				if (val.Self != IntPtr.Zero && val.Self != addr)
				{
					return false;
				}
				offset = val;
				return true;
			}
		}
		catch
		{
		}
		return false;
	}

	private nint[]? ReadChildren(UiElementBaseOffset offset)
	{
		if (readStdVectorMethod == null || handleObj == null)
		{
			return null;
		}
		try
		{
			return readStdVectorMethod.Invoke(handleObj, new object[1] { offset.ChildrensPtr }) as nint[];
		}
		catch
		{
			return null;
		}
	}

	private nint ReadIntPtrAt(nint addr)
	{
		if (addr == IntPtr.Zero || readIntPtrMethod == null || handleObj == null)
		{
			return IntPtr.Zero;
		}
		try
		{
			return (readIntPtrMethod.Invoke(handleObj, new object[1] { addr }) is nint ptr) ? ptr : IntPtr.Zero;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}

	private bool TryLocateRitualRewardGrid(ImportantUiElements gameUi, nint gameUiAddr, out nint gridAddr, out string sourceTag)
	{
		gridAddr = IntPtr.Zero;
		sourceTag = "None";

		// 1. Fast index chains: PoE 2 1.0.0c uses GameUi[80][13]; fall back to pre-1.0.0c GameUi[76][13]
		if (!base.Settings.ForceBfsFallback && TryReadUiElement(gameUiAddr, out UiElementBaseOffset rootOff))
		{
			HashSet<nint> excludedRoots = BuildExcludedPanelRoots(gameUi, gameUiAddr);
			nint[] rootChildren = ReadChildren(rootOff);
			if (rootChildren != null)
			{
				int[] fastRootIndices = new int[2] { 80, 76 };
				for (int idx = 0; idx < fastRootIndices.Length; idx++)
				{
					int rootIndex = fastRootIndices[idx];
					if (rootChildren.Length <= rootIndex || excludedRoots.Contains(rootChildren[rootIndex]))
					{
						continue;
					}
					if (!TryReadUiElement(rootChildren[rootIndex], out UiElementBaseOffset ritualRootOff) || !UiElementBaseFuncs.IsVisibleChecker(ritualRootOff.Flags))
					{
						continue;
					}
					nint[] ritualChildren = ReadChildren(ritualRootOff);
					if (ritualChildren == null || ritualChildren.Length <= 13)
					{
						continue;
					}
					nint candidateGrid = ritualChildren[13];
					if (!excludedRoots.Contains(candidateGrid) && TryReadUiElement(candidateGrid, out UiElementBaseOffset gridOff) && UiElementBaseFuncs.IsVisibleChecker(gridOff.Flags))
					{
						if (HasValidItemSlots(candidateGrid, allowOffsetProbe: true))
						{
							gridAddr = candidateGrid;
							sourceTag = $"FastIndex[{rootIndex}][13]";
							return true;
						}
					}
				}
			}
		}

		// 2. Fallback: signature BFS (multi-language) + structure fallback (language-independent)
		if (TryScanRitualWindowThrottled(gameUi, gameUiAddr, out nint scannedAddr, out string scannedTag))
		{
			gridAddr = scannedAddr;
			sourceTag = scannedTag;
			return true;
		}
		return false;
	}

	private bool HasValidItemSlots(nint containerAddr, bool allowOffsetProbe)
	{
		if (!TryReadUiElement(containerAddr, out UiElementBaseOffset containerOff) || !UiElementBaseFuncs.IsVisibleChecker(containerOff.Flags))
		{
			return false;
		}
		nint[] directChildren = ReadChildren(containerOff);
		if (directChildren == null || directChildren.Length == 0 || directChildren.Length > 64)
		{
			return false;
		}
		if (CountValidItemsInSubtree(containerAddr, maxNodes: 160, maxDepth: 4) > 0)
		{
			return true;
		}
		if (allowOffsetProbe && DateTime.UtcNow >= nextOffsetProbeUtc)
		{
			nextOffsetProbeUtc = DateTime.UtcNow.AddSeconds(2.0);
			if (ProbeItemOffsetFromElements(directChildren))
			{
				return CountValidItemsInSubtree(containerAddr, maxNodes: 160, maxDepth: 4) > 0;
			}
		}
		return false;
	}

	private int CountValidItemsInSubtree(nint rootAddr, int maxNodes, int maxDepth)
	{
		Queue<(nint Addr, int Depth)> queue = new Queue<(nint, int)>();
		HashSet<nint> visited = new HashSet<nint>();
		HashSet<nint> uniqueItems = new HashSet<nint>();
		queue.Enqueue((rootAddr, 0));
		while (queue.Count > 0 && visited.Count < maxNodes)
		{
			var (addr, depth) = queue.Dequeue();
			if (addr == IntPtr.Zero || !visited.Add(addr) || !TryReadUiElement(addr, out UiElementBaseOffset off) || !UiElementBaseFuncs.IsVisibleChecker(off.Flags))
			{
				continue;
			}
			if (addr != rootAddr && TryReadValidatedItemAddress(addr, out nint itemAddr, out _))
			{
				uniqueItems.Add(itemAddr);
				continue;
			}
			if (depth < maxDepth)
			{
				nint[] children = ReadChildren(off);
				if (children != null)
				{
					foreach (nint child in children)
					{
						if (child != IntPtr.Zero)
						{
							queue.Enqueue((child, depth + 1));
						}
					}
				}
			}
		}
		return uniqueItems.Count;
	}

	private bool TryReadValidatedItemAddress(nint elementAddr, out nint itemAddr, out string itemPath)
	{
		itemAddr = IntPtr.Zero;
		itemPath = string.Empty;
		if (elementAddr == IntPtr.Zero)
		{
			return false;
		}

		// 1. Try cached offset first
		nint firstCandidate = ReadIntPtrAt(elementAddr + detectedItemAddressOffset);
		if (firstCandidate != IntPtr.Zero && PluginUiElementReflection.TryValidateItemAddress(firstCandidate, out itemPath, out _))
		{
			itemAddr = firstCandidate;
			return true;
		}

		// 2. Try other known offsets (1248 / 1272)
		foreach (int knownOffset in KnownItemAddressOffsets)
		{
			if (knownOffset == detectedItemAddressOffset)
			{
				continue;
			}
			nint candidate = ReadIntPtrAt(elementAddr + knownOffset);
			if (candidate != IntPtr.Zero && PluginUiElementReflection.TryValidateItemAddress(candidate, out itemPath, out _))
			{
				detectedItemAddressOffset = knownOffset;
				itemAddr = candidate;
				return true;
			}
		}
		return false;
	}

	private bool ProbeItemOffsetFromElements(nint[] elements)
	{
		if (elements == null || elements.Length == 0)
		{
			return false;
		}
		int maxSample = Math.Min(elements.Length, 12);
		// Primary window: 0x400..0x600 (covers 0x4E0 / 0x4F8 and nearby struct shifts)
		if (TryScanOffsetRange(elements, maxSample, 1024, 1536, out int found))
		{
			detectedItemAddressOffset = found;
			return true;
		}
		// Secondary window: 0x20..0x400
		if (TryScanOffsetRange(elements, maxSample, 32, 1024, out int found2))
		{
			detectedItemAddressOffset = found2;
			return true;
		}
		return false;
	}

	private bool TryScanOffsetRange(nint[] elements, int maxSample, int startOffset, int endOffset, out int foundOffset)
	{
		foundOffset = 0;
		for (int off = startOffset; off + 8 <= endOffset; off += 8)
		{
			for (int i = 0; i < maxSample; i++)
			{
				nint el = elements[i];
				if (el == IntPtr.Zero)
				{
					continue;
				}
				nint candidate = ReadIntPtrAt(el + off);
				if (candidate != IntPtr.Zero && PluginUiElementReflection.TryValidateItemAddress(candidate, out _, out _))
				{
					foundOffset = off;
					return true;
				}
			}
		}
		return false;
	}

	private List<RitualSlotCandidate> CollectRitualItemSlots(nint gridAddr)
	{
		List<RitualSlotCandidate> slots = new List<RitualSlotCandidate>();
		if (gridAddr == IntPtr.Zero)
		{
			return slots;
		}
		Queue<(nint Addr, int Depth)> queue = new Queue<(nint, int)>();
		HashSet<nint> visited = new HashSet<nint>();
		HashSet<nint> seenItems = new HashSet<nint>();
		queue.Enqueue((gridAddr, 0));

		while (queue.Count > 0 && visited.Count < 300)
		{
			var (addr, depth) = queue.Dequeue();
			if (addr == IntPtr.Zero || !visited.Add(addr) || !TryReadUiElement(addr, out UiElementBaseOffset off) || !UiElementBaseFuncs.IsVisibleChecker(off.Flags))
			{
				continue;
			}
			if (addr != gridAddr && TryReadValidatedItemAddress(addr, out nint itemAddr, out string itemPath))
			{
				if (seenItems.Add(itemAddr) && TryGetElementRect(addr, out Vector2 pos, out Vector2 size))
				{
					slots.Add(new RitualSlotCandidate(addr, itemAddr, itemPath, pos, size));
				}
				continue;
			}
			if (depth < 4)
			{
				nint[] children = ReadChildren(off);
				if (children != null)
				{
					foreach (nint child in children)
					{
						if (child != IntPtr.Zero)
						{
							queue.Enqueue((child, depth + 1));
						}
					}
				}
			}
		}
		return slots;
	}

	private bool TryGetElementRect(nint elementAddr, out Vector2 pos, out Vector2 size)
	{
		if (PluginUiElementReflection.TryGetAbsoluteRect(elementAddr, out pos, out size))
		{
			return true;
		}
		pos = Vector2.Zero;
		size = Vector2.Zero;
		try
		{
			if (uiParentsObj == null)
			{
				uiParentsObj = PluginUiElementReflection.CreateParents("fake");
			}
			object elObj = (uiParentsObj == null) ? null : PluginUiElementReflection.CreateUiElement(elementAddr, uiParentsObj);
			if (elObj == null)
			{
				return false;
			}
			pos = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(elObj);
			size = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(elObj);
			return float.IsFinite(pos.X) && float.IsFinite(pos.Y) && float.IsFinite(size.X) && float.IsFinite(size.Y) && size.X > 0f && size.Y > 0f;
		}
		catch
		{
			return false;
		}
	}

	private void DrawRitualPrices(nint gridAddr)
	{
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		const uint shadowColor = 3422552064u;
		DateTime utcNow = DateTime.UtcNow;
		int recomputeMs = Core.IsSettingsMenuOpen ? 200 : 120;
		if (utcNow < nextPriceRecomputeUtc && (cachedPriceLabels.Count > 0 || cachedDeferFrames.Count > 0 || windowItemNames.Count > 0))
		{
			DrawDeferFrames(foregroundDrawList, font, shadowColor);
			if (base.Settings.ShowOverlay || base.Settings.DiagnosePricing)
			{
				DrawPriceLabels(foregroundDrawList, font, shadowColor, cachedPriceLabels);
			}
			return;
		}
		nextPriceRecomputeUtc = utcNow.AddMilliseconds(recomputeMs);

		List<RitualSlotCandidate> slots = CollectRitualItemSlots(gridAddr);
		List<PriceLabelDraw> list = cachedPriceLabels;
		list.Clear();
		cachedDeferFrames.Clear();
		windowItemNames.Clear();
		deferGridValid = false;

		lastSlotCount = slots.Count;
		int pricedCount = 0;
		int filteredCount = 0;
		int noPriceCount = 0;
		float diagFontSize = ImGui.GetFontSize() * base.Settings.PriceFontScale * 0.8f;

		for (int i = 0; i < slots.Count; i++)
		{
			RitualSlotCandidate slot = slots[i];
			Item item = ItemModHelper.ReadFreshItem(slot.ItemAddress);
			string fullPath = (item != null && !string.IsNullOrEmpty(((Entity)item).Path)) ? ((Entity)item).Path : slot.ItemPath;
			string internalName = ExtractPathLastSegment(fullPath);
			string lookupName = string.Empty;
			string baseItemName = string.Empty;
			string baseInternalName = string.Empty;
			string artBasename = string.Empty;
			string scoutText = string.Empty;
			Rarity rarity = (Rarity)0;
			int stackCount = 1;
			List<string> modLines = null;

			if (item != null && !string.IsNullOrEmpty(fullPath))
			{
				if (((Entity)item).TryGetComponent<Mods>(out Mods modsComp, true))
				{
					rarity = modsComp.Rarity;
				}
				if (((Entity)item).TryGetComponent<Base>(out Base baseComp, true))
				{
					baseItemName = baseComp.BaseItemName?.Trim() ?? string.Empty;
					baseInternalName = baseComp.InternalName?.Trim() ?? string.Empty;
				}
				// Always read RenderItem art basename (for uniques AND non-uniques on non-English clients)
				if (((Entity)item).TryGetComponent<RenderItem>(out RenderItem renderItemComp, true))
				{
					artBasename = ExtractArtBasename(renderItemComp.ResourcePath);
				}
				if (((Entity)item).TryGetComponent<Stack>(out Stack stackComp, true) && stackComp.Count > 1)
				{
					stackCount = stackComp.Count;
				}

				lookupName = ResolveLookupName(rarity, fullPath, internalName, baseItemName, baseInternalName, artBasename);
				modLines = ItemModHelper.GetModLines(item);
				if (modLines.Count > 0 && !string.IsNullOrEmpty(lookupName))
				{
					string baseType = InferBaseTypeFromMetadataPath(fullPath);
					scoutText = BuildScoutText(lookupName, baseType);
				}
			}

			// Upstream v1.0.1: price Runemastered / Runeforged uniques by their own market entry (EN + ZH/TW safe).
			string plainName = lookupName;
			PoeNinjaPrice? price = null;
			string runicVariant = ((int)rarity == 3) ? DetectRunicVariant(baseItemName, baseInternalName, internalName) : string.Empty;
			if (runicVariant.Length > 0 && !string.IsNullOrWhiteSpace(lookupName) &&
				!lookupName.EndsWith(runicVariant, StringComparison.OrdinalIgnoreCase) &&
				PoeNinjaPriceFetcher.HasPriceDataForName($"{lookupName} {runicVariant}"))
			{
				lookupName = $"{lookupName} {runicVariant}";
				price = PoeNinjaPriceFetcher.GetPrice(lookupName);
			}

			price ??= PoeNinjaPriceFetcher.GetPrice(lookupName, modLines, internalName, fullPath, scoutText, artBasename);

			// Key by slot entity + internalName + resolved name so two uniques on one base stay separate
			// AND rerolling the Ritual window spawns fresh entity addresses that re-alert cleanly.
			string priceKey = $"{slot.ItemAddress:X}|{internalName}|{lookupName}";
			double? totalChaos = null;
			bool isDeferMatch = false;

			if (!string.IsNullOrEmpty(internalName))
			{
				if (!string.IsNullOrWhiteSpace(lookupName) && !windowItemNames.Contains(lookupName, StringComparer.OrdinalIgnoreCase))
				{
					windowItemNames.Add(lookupName);
				}
				deferGridMin = deferGridValid ? Vector2.Min(deferGridMin, slot.Position) : slot.Position;
				deferGridValid = true;
				if (price != null)
				{
					totalChaos = StabilizeSessionPrice(priceKey, price.PriceChaos * (double)stackCount);
				}
				isDeferMatch = ShouldMarkForDefer(lookupName, totalChaos ?? 0.0) ||
					(!string.Equals(plainName, lookupName, StringComparison.OrdinalIgnoreCase) && ShouldMarkForDefer(plainName, totalChaos ?? 0.0));
				if (base.Settings.HighlightDefer && isDeferMatch)
				{
					cachedDeferFrames.Add(new DeferFrame { Min = slot.Position, Max = slot.Position + slot.Size });
				}
			}

			// Evaluate alert sounds BEFORE MinDisplayExalted label filtering so alerts are never silently skipped.
			double divineVal = (totalChaos.HasValue && totalChaos.Value > 0.0)
				? (totalChaos.Value / Math.Max(PoeNinjaPriceFetcher.GetChaosPerDivine(), 1.0))
				: 0.0;
			bool meetsValueAlert = base.Settings.PlayValueAlert && totalChaos.HasValue && divineVal >= (double)base.Settings.AlertMinDivine;
			bool meetsDeferAlert = base.Settings.PlayValueAlert && base.Settings.PlayDeferAlert && isDeferMatch;
			if (meetsValueAlert || meetsDeferAlert)
			{
				string alertKey = $"{slot.ItemAddress:X}|{(string.IsNullOrEmpty(internalName) ? lookupName : internalName)}|{lookupName}";
				if (alertedItemsThisSession.Add(alertKey))
				{
					pendingSoundPlayback = base.Settings.AlertSound;
				}
			}

			if (price == null)
			{
				noPriceCount++;
				if (base.Settings.DiagnosePricing && !string.IsNullOrEmpty(internalName))
				{
					list.Add(new PriceLabelDraw
					{
						ValueText = string.Empty,
						IconFile = string.Empty,
						FallbackUnitText = string.Empty,
						DebugText = $"{rarity} NO PRICE\nbase:{(string.IsNullOrEmpty(baseItemName) ? "<none>" : baseItemName)}\nart:{(string.IsNullOrEmpty(artBasename) ? "<none>" : artBasename)}\nname:{lookupName}\nint:{internalName}",
						DebugPos = new Vector2(slot.Position.X + 2f, slot.Position.Y + 2f),
						DebugFontSize = diagFontSize
					});
				}
				continue;
			}

			pricedCount++;
			double effectiveChaos = totalChaos ?? StabilizeSessionPrice(priceKey, price.PriceChaos * (double)stackCount);
			double valueInEx = PoeNinjaPriceFetcher.GetDisplayPrice(new PoeNinjaPrice { PriceChaos = effectiveChaos }, 1).Value;

			if (base.Settings.MinDisplayExalted > 0f && valueInEx < (double)base.Settings.MinDisplayExalted)
			{
				filteredCount++;
				if (base.Settings.DiagnosePricing && !string.IsNullOrEmpty(internalName))
				{
					list.Add(new PriceLabelDraw
					{
						ValueText = string.Empty,
						IconFile = string.Empty,
						FallbackUnitText = string.Empty,
						DebugText = $"{rarity} OK (<min)\nbase:{(string.IsNullOrEmpty(baseItemName) ? "<none>" : baseItemName)}\nart:{(string.IsNullOrEmpty(artBasename) ? "<none>" : artBasename)}\nname:{lookupName}\nint:{internalName}",
						DebugPos = new Vector2(slot.Position.X + 2f, slot.Position.Y + 2f),
						DebugFontSize = diagFontSize
					});
				}
				continue;
			}

			if (!base.Settings.ShowOverlay && !base.Settings.DiagnosePricing)
			{
				continue;
			}

			(double displayVal, string displayCur) = PoeNinjaPriceFetcher.GetDisplayPrice(new PoeNinjaPrice { PriceChaos = effectiveChaos }, base.Settings.DisplayCurrency);

			float fontSize = ImGui.GetFontSize() * base.Settings.PriceFontScale;
			string valueText = (displayCur == "divine")
				? displayVal.ToString("0.000", CultureInfo.InvariantCulture)
				: displayVal.ToString("0.#", CultureInfo.InvariantCulture);

			string iconFile;
			string fallbackUnit;
			if (displayCur == "divine")
			{
				iconFile = "divine.png";
				fallbackUnit = "D";
			}
			else if (displayCur == "chaos")
			{
				iconFile = "chaos.png";
				fallbackUnit = "c";
			}
			else
			{
				iconFile = "exalted.png";
				fallbackUnit = "Ex";
			}

			float textWidth = ImGui.CalcTextSize(valueText).X * base.Settings.PriceFontScale;
			float iconWidth = fontSize;
			if (currencyIcons.TryGet(iconFile, out _, out int w, out int h) && h > 0)
			{
				iconWidth = fontSize * (float)w / (float)h;
			}

			Vector2 pos = new Vector2(slot.Position.X + base.Settings.PriceOffsetX, slot.Position.Y + slot.Size.Y - fontSize + base.Settings.PriceOffsetY);
			list.Add(new PriceLabelDraw
			{
				Pos = pos,
				IconFile = iconFile,
				FallbackUnitText = fallbackUnit,
				IconWidth = iconWidth,
				IconHeight = fontSize,
				TextWidth = textWidth,
				ValueText = base.Settings.ShowOverlay ? valueText : string.Empty,
				TextColor = ImGui.ColorConvertFloat4ToU32(base.Settings.PriceTextColor),
				FontSize = fontSize,
				DebugText = base.Settings.DiagnosePricing
					? $"{rarity} OK\nbase:{(string.IsNullOrEmpty(baseItemName) ? "<none>" : baseItemName)}\nart:{(string.IsNullOrEmpty(artBasename) ? "<none>" : artBasename)}\nname:{lookupName}\nint:{internalName}"
					: null,
				DebugPos = new Vector2(slot.Position.X + 2f, slot.Position.Y + 2f),
				DebugFontSize = diagFontSize
			});
		}

		lastPricedCount = pricedCount;
		lastFilteredByMinCount = filteredCount;
		lastNoPriceCount = noPriceCount;
		lastDeferCount = cachedDeferFrames.Count;

		DrawDeferFrames(foregroundDrawList, font, shadowColor);
		if (base.Settings.ShowOverlay || base.Settings.DiagnosePricing)
		{
			DrawPriceLabels(foregroundDrawList, font, shadowColor, list);
		}
	}

	internal static string DetectRunicVariant(string? baseItemName, string? baseInternalName, string? internalName)
	{
		if (ContainsRunemastered(baseItemName) || ContainsRunemastered(baseInternalName) || ContainsRunemastered(internalName))
		{
			return "Runemastered";
		}
		if (ContainsRuneforged(baseItemName) || ContainsRuneforged(baseInternalName) || ContainsRuneforged(internalName))
		{
			return "Runeforged";
		}
		return string.Empty;
	}

	private static bool ContainsRunemastered(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		return text.Contains("Runemastered", StringComparison.OrdinalIgnoreCase) ||
			text.Contains("符文大師", StringComparison.Ordinal) ||
			text.Contains("符文大师", StringComparison.Ordinal);
	}

	private static bool ContainsRuneforged(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		return text.Contains("Runeforged", StringComparison.OrdinalIgnoreCase) ||
			text.EndsWith("reforged", StringComparison.OrdinalIgnoreCase) ||
			text.Contains("符文鍛造", StringComparison.Ordinal) ||
			text.Contains("符文锻造", StringComparison.Ordinal);
	}

	internal bool ShouldMarkForDefer(string? itemName, double totalChaos)
	{
		string wanted = itemName?.Trim() ?? string.Empty;
		List<string>? names = base.Settings.DeferNames;
		if (wanted.Length > 0 && names != null)
		{
			for (int i = 0; i < names.Count; i++)
			{
				if (string.Equals(names[i]?.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}

		if (base.Settings.DeferMinValue > 0f && totalChaos > 0.0)
		{
			double value;
			if (base.Settings.DeferMinUnit == 1)
			{
				value = totalChaos / Math.Max(PoeNinjaPriceFetcher.GetChaosPerDivine(), 1.0);
			}
			else if (base.Settings.DeferMinUnit == 2)
			{
				value = totalChaos;
			}
			else
			{
				value = PoeNinjaPriceFetcher.GetDisplayPrice(new PoeNinjaPrice { PriceChaos = totalChaos }, 1).Value;
			}
			// Small tolerance (0.999) so exact stack matches like 10 Chaos for a 10c threshold never miss due to rounding.
			return value >= (double)base.Settings.DeferMinValue * 0.999;
		}
		return false;
	}

	private void DrawDeferFrames(ImDrawListPtr fgDraw, ImFontPtr font, uint shadowColor)
	{
		if (!base.Settings.HighlightDefer)
		{
			return;
		}
		uint color = ImGui.ColorConvertFloat4ToU32(base.Settings.DeferFrameColor);
		foreach (DeferFrame frame in cachedDeferFrames)
		{
			fgDraw.AddRect(frame.Min, frame.Max, color, 0f, ImDrawFlags.None, 3f);
		}
		if (base.Settings.ShowDeferCount && deferGridValid)
		{
			bool noRules = (base.Settings.DeferNames == null || base.Settings.DeferNames.Count == 0) && base.Settings.DeferMinValue <= 0f;
			string text = noRules
				? base.PluginText.T("defer.no_rules", "Defer marking: no rules set (Settings > RitualHelper > Defer marking)")
				: base.PluginText.F("defer.count", "To defer: {0}", new object[1] { cachedDeferFrames.Count });
			float size = ImGui.GetFontSize() * 1.1f;
			Vector2 pos = new Vector2(deferGridMin.X, deferGridMin.Y - size - 6f);
			fgDraw.AddText(font, size, pos + new Vector2(1f, 1f), shadowColor, text);
			fgDraw.AddText(font, size, pos, color, text);
		}
	}

	private void DrawDeferSettings()
	{
		ImGui.Checkbox(base.PluginText.Label("settings.defer_enable", "Frame rewards to defer", "RitualHelperDeferEnable"), ref base.Settings.HighlightDefer);
		ImGui.TextWrapped(base.PluginText.T("settings.defer_help", "Frames the rewards you want to defer in the Favours window. You defer them yourself - this plugin only highlights and never clicks."));
		ImGui.ColorEdit4(base.PluginText.Label("settings.defer_color", "Frame colour", "RitualHelperDeferColor"), ref base.Settings.DeferFrameColor);
		ImGui.Checkbox(base.PluginText.Label("settings.defer_count", "Show count above the rewards", "RitualHelperDeferCount"), ref base.Settings.ShowDeferCount);

		ImGui.Separator();
		ImGui.Text(base.PluginText.T("section.defer_value", "Defer by value"));
		ImGui.SetNextItemWidth(120f);
		ImGui.InputFloat(base.PluginText.Label("settings.defer_min_value", "Minimum value", "RitualHelperDeferMinValue"), ref base.Settings.DeferMinValue, 1f, 10f, "%.1f");
		if (base.Settings.DeferMinValue < 0f)
		{
			base.Settings.DeferMinValue = 0f;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton(base.PluginText.Label("currency.chaos_short", "Chaos", "RitualHelperDeferUnitChaos"), base.Settings.DeferMinUnit == 2))
		{
			base.Settings.DeferMinUnit = 2;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton(base.PluginText.Label("currency.exalted_short", "Exalted", "RitualHelperDeferUnitEx"), base.Settings.DeferMinUnit == 0))
		{
			base.Settings.DeferMinUnit = 0;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton(base.PluginText.Label("currency.divine_short", "Divine", "RitualHelperDeferUnitDiv"), base.Settings.DeferMinUnit == 1))
		{
			base.Settings.DeferMinUnit = 1;
		}
		ImGui.TextWrapped(base.PluginText.T("settings.defer_value_help", "Rewards worth at least this much (whole stack) are framed too. 0 turns the rule off."));

		ImGui.Separator();
		ImGui.Text(base.PluginText.T("section.defer_items", "Items to defer"));
		ImGui.SetNextItemWidth(260f);
		ImGui.InputText("##RitualHelperDeferInput", ref deferInput, 128u);
		ImGui.SameLine();
		if (ImGui.Button(base.PluginText.Label("button.defer_add", "Add", "RitualHelperDeferAdd")))
		{
			AddDeferName(deferInput);
			deferInput = string.Empty;
		}

		List<string> names = base.Settings.DeferNames ??= new List<string>();
		if (names.Count > 0)
		{
			ImGui.TextDisabled(base.PluginText.F("defer.ticked", "Ticked ({0})", new object[1] { names.Count }));
			ImGui.SameLine();
			if (ImGui.SmallButton(base.PluginText.Label("button.defer_clear", "Remove all", "RitualHelperDeferClear")))
			{
				names.Clear();
			}
		}

		for (int i = 0; i < names.Count; i++)
		{
			if (ImGui.SmallButton("x##RitualHelperDeferDel" + i))
			{
				names.RemoveAt(i);
				break;
			}
			ImGui.SameLine();
			ImGui.TextUnformatted(names[i]);
		}

		ImGui.Separator();
		DrawDeferCatalog(names);

		ImGui.Separator();
		ImGui.Text(base.PluginText.T("section.defer_window", "In the open Favours window"));
		if (windowItemNames.Count == 0)
		{
			ImGui.TextDisabled(base.PluginText.T("defer.window_empty", "Open a ritual's Favours window to list its rewards here."));
		}
		else
		{
			for (int i = 0; i < windowItemNames.Count; i++)
			{
				string name = windowItemNames[i];
				bool already = names.Exists((string n) => string.Equals(n?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
				if (already)
				{
					ImGui.TextDisabled("  " + name);
					continue;
				}
				if (ImGui.SmallButton("+##RitualHelperDeferWin" + i))
				{
					AddDeferName(name);
					break;
				}
				ImGui.SameLine();
				ImGui.TextUnformatted(name);
			}
		}
	}

	private static string CategorizeItem(string name, bool unique)
	{
		if (unique)
		{
			return "Uniques";
		}
		if (name.Contains("Omen", StringComparison.OrdinalIgnoreCase)) return "Omens";
		if (name.Contains("Essence", StringComparison.OrdinalIgnoreCase)) return "Essences";
		if (name.Contains("Rune", StringComparison.OrdinalIgnoreCase) || name.Contains("Soul Core", StringComparison.OrdinalIgnoreCase) || name.Contains("Idol", StringComparison.OrdinalIgnoreCase)) return "Runes";
		if (name.Contains("Uncut", StringComparison.OrdinalIgnoreCase) || name.Contains("Gem", StringComparison.OrdinalIgnoreCase) || name.Contains("Lineage", StringComparison.OrdinalIgnoreCase)) return "Gems";
		if (name.Contains("Splinter", StringComparison.OrdinalIgnoreCase) || name.Contains("Fragment", StringComparison.OrdinalIgnoreCase) || name.Contains("Key", StringComparison.OrdinalIgnoreCase) || name.Contains("Breachstone", StringComparison.OrdinalIgnoreCase) || name.Contains("Tablet", StringComparison.OrdinalIgnoreCase) || name.Contains("Ticket", StringComparison.OrdinalIgnoreCase) || name.Contains("Audience", StringComparison.OrdinalIgnoreCase)) return "Fragments";
		return "Currency";
	}

	private void RefreshKnownItems()
	{
		(DateTime Fetch, int Count) stamp = (PoeNinjaPriceFetcher.LastFetchUtc, PoeNinjaPriceFetcher.LoadedItemCount);
		if (stamp == knownItemsStamp && knownItems.Count > 0)
		{
			return;
		}
		knownItemsStamp = stamp;
		knownItems.Clear();
		foreach ((string name, double chaos, bool unique) in PoeNinjaPriceFetcher.GetKnownItems())
		{
			if (string.IsNullOrWhiteSpace(name) || PoeNinjaPriceFetcher.IsGenericLookupName(name))
			{
				continue;
			}
			knownItems.Add(new KnownItem { Name = name, Chaos = chaos, Category = CategorizeItem(name, unique) });
		}
		knownItems.Sort((KnownItem a, KnownItem b) => b.Chaos.CompareTo(a.Chaos));
	}

	private void DrawDeferCatalog(List<string> names)
	{
		ImGui.Text(base.PluginText.T("section.defer_catalog", "Item list (from the price data)"));
		RefreshKnownItems();
		if (knownItems.Count == 0)
		{
			ImGui.TextDisabled(base.PluginText.T("defer.catalog_empty", "No price data loaded yet (see the Data Source tab)."));
			return;
		}

		ImGui.SetNextItemWidth(260f);
		ImGui.InputText(base.PluginText.Label("settings.defer_search", "Search", "RitualHelperDeferSearch"), ref deferSearch, 64u);
		string filter = deferSearch.Trim();
		HashSet<string> ticked = new HashSet<string>(names.Select((string n) => n?.Trim() ?? string.Empty), StringComparer.OrdinalIgnoreCase);
		const int maxShown = 300;

		foreach (string category in DeferCategories)
		{
			List<KnownItem> matches = knownItems
				.Where((KnownItem k) => k.Category == category && (filter.Length == 0 || k.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
				.ToList();
			if (matches.Count == 0)
			{
				continue;
			}

			string title = base.PluginText.T("cat." + category.ToLowerInvariant(), category);
			if (filter.Length > 0)
			{
				ImGui.SetNextItemOpen(true, ImGuiCond.Always);
			}
			if (!ImGui.CollapsingHeader($"{title} ({matches.Count})##RitualHelperCat{category}"))
			{
				continue;
			}

			List<KnownItem> shown = (matches.Count > maxShown) ? matches.GetRange(0, maxShown) : matches;
			if (ImGui.SmallButton(base.PluginText.Label("button.defer_tick_all", "Tick all shown", "RitualHelperTickAll" + category)))
			{
				foreach (KnownItem item in shown)
				{
					AddDeferName(item.Name);
				}
			}
			ImGui.SameLine();
			if (ImGui.SmallButton(base.PluginText.Label("button.defer_untick_all", "Untick all shown", "RitualHelperUntickAll" + category)))
			{
				HashSet<string> remove = new HashSet<string>(shown.Select((KnownItem s) => s.Name), StringComparer.OrdinalIgnoreCase);
				names.RemoveAll((string n) => remove.Contains(n?.Trim() ?? string.Empty));
			}

			if (matches.Count > maxShown)
			{
				ImGui.TextDisabled(base.PluginText.F("defer.catalog_cap", "Showing the {0} most valuable - use the search for the rest.", new object[1] { maxShown }));
			}

			for (int i = 0; i < shown.Count; i++)
			{
				KnownItem item = shown[i];
				(double value, string unit) = PoeNinjaPriceFetcher.GetDisplayPrice(new PoeNinjaPrice { PriceChaos = item.Chaos }, base.Settings.DisplayCurrency);
				string valueText = (unit == "divine")
					? value.ToString("0.000", CultureInfo.InvariantCulture)
					: value.ToString("0.#", CultureInfo.InvariantCulture);
				bool on = ticked.Contains(item.Name);
				if (ImGui.Checkbox($"{item.Name}  ({valueText} {unit})##RitualHelperItem{category}{i}", ref on))
				{
					if (on)
					{
						AddDeferName(item.Name);
					}
					else
					{
						names.RemoveAll((string n) => string.Equals(n?.Trim(), item.Name, StringComparison.OrdinalIgnoreCase));
					}
				}
			}
		}
	}

	private void AddDeferName(string? name)
	{
		string trimmed = name?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmed))
		{
			return;
		}
		List<string> names = base.Settings.DeferNames ??= new List<string>();
		if (!names.Exists((string n) => string.Equals(n?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
		{
			names.Add(trimmed);
		}
	}

	internal string ResolveLookupName(Rarity rarity, string fullPath, string internalName, string baseItemName, string baseInternalName, string artBasename)
	{
		// 1. Unique items: resolve primarily by unique 2D art basename (language-independent)
		if ((int)rarity == 3 && !string.IsNullOrWhiteSpace(artBasename))
		{
			foreach (string variant in ArtKeyVariants(artBasename))
			{
				if (PoeNinjaPriceFetcher.TryResolveDisplayName(variant, out string displayName) && !PoeNinjaPriceFetcher.IsGenericLookupName(displayName))
				{
					return displayName;
				}
				if (PoeNinjaPriceFetcher.HasPriceDataForName(variant))
				{
					return variant;
				}
			}
		}

		// 2. Language-independent exact Metadata path / BaseItemTypeId (from poe2scout index)
		if (!string.IsNullOrWhiteSpace(fullPath) && PoeNinjaPriceFetcher.TryResolveMetadataName(fullPath, out string metaDisplay) && !PoeNinjaPriceFetcher.IsGenericLookupName(metaDisplay))
		{
			return metaDisplay;
		}
		if (!string.IsNullOrWhiteSpace(internalName) && PoeNinjaPriceFetcher.TryResolveMetadataName(internalName, out string metaBaseDisplay) && !PoeNinjaPriceFetcher.IsGenericLookupName(metaBaseDisplay))
		{
			return metaBaseDisplay;
		}

		// 3. Non-unique English BaseItemName / Base.InternalName (NEVER let non-ASCII localized names overwrite English/path lookup)
		if ((int)rarity != 3)
		{
			if (!string.IsNullOrWhiteSpace(baseItemName) && PoeNinjaPriceFetcher.ContainsAsciiLetters(baseItemName) && !PoeNinjaPriceFetcher.IsGenericLookupName(baseItemName))
			{
				return baseItemName.Trim();
			}
			if (!string.IsNullOrWhiteSpace(baseInternalName) && PoeNinjaPriceFetcher.ContainsAsciiLetters(baseInternalName) && !PoeNinjaPriceFetcher.IsGenericLookupName(baseInternalName))
			{
				return baseInternalName.Trim();
			}
		}

		// 4. Custom item_names.json + Runeforge suffix handling + icon basename fallback
		if (!string.IsNullOrWhiteSpace(internalName))
		{
			string pretty = GetPrettyName(internalName, out bool isMapped);
			if (isMapped && !PoeNinjaPriceFetcher.IsGenericLookupName(pretty))
			{
				return pretty;
			}
		}

		// 5. Art basename fallback for non-uniques (e.g. poe.ninja icon basename)
		if (!string.IsNullOrWhiteSpace(artBasename))
		{
			foreach (string variant in ArtKeyVariants(artBasename))
			{
				if (PoeNinjaPriceFetcher.TryResolveDisplayName(variant, out string artDisplay) && !PoeNinjaPriceFetcher.IsGenericLookupName(artDisplay))
				{
					return artDisplay;
				}
			}
		}

		// 6. Final fallback: spaced internalName
		if (!string.IsNullOrWhiteSpace(internalName))
		{
			return GetPrettyName(internalName, out _);
		}
		return baseItemName;
	}

	private void DrawPriceLabels(ImDrawListPtr fgDraw, ImFontPtr font, uint shadowColor, List<PriceLabelDraw> priceLabels)
	{
		foreach (PriceLabelDraw label in priceLabels)
		{
			if (!string.IsNullOrEmpty(label.ValueText))
			{
				Vector2 pos = label.Pos;
				fgDraw.AddText(font, label.FontSize, pos + new Vector2(1f, 1f), shadowColor, label.ValueText);
				fgDraw.AddText(font, label.FontSize, pos, label.TextColor, label.ValueText);
				if (currencyIcons.TryGet(label.IconFile, out nint ptr, out _, out _))
				{
					Vector2 iconMin = label.Pos + new Vector2(label.TextWidth + 3f, 0f);
					Vector2 iconMax = iconMin + new Vector2(label.IconWidth, label.IconHeight);
					fgDraw.AddImage(ptr, iconMin, iconMax);
				}
				else if (!string.IsNullOrEmpty(label.FallbackUnitText))
				{
					Vector2 unitPos = label.Pos + new Vector2(label.TextWidth + 3f, 0f);
					fgDraw.AddText(font, label.FontSize, unitPos + new Vector2(1f, 1f), shadowColor, label.FallbackUnitText);
					fgDraw.AddText(font, label.FontSize, unitPos, label.TextColor, label.FallbackUnitText);
				}
			}
			if (!string.IsNullOrEmpty(label.DebugText))
			{
				uint diagColor = label.DebugText.Contains("NO PRICE", StringComparison.Ordinal) ? 0xFF4040FFu : 0xFF40FF40u;
				fgDraw.AddText(font, label.DebugFontSize, label.DebugPos + new Vector2(1f, 1f), shadowColor, label.DebugText);
				fgDraw.AddText(font, label.DebugFontSize, label.DebugPos, diagColor, label.DebugText);
			}
		}
	}

	private string ResolveCustomSoundPath()
	{
		string configured = base.Settings.CustomSoundPath?.Trim() ?? string.Empty;
		if (!string.IsNullOrEmpty(configured))
		{
			return Path.IsPathRooted(configured) ? configured : Path.Combine(base.DllDirectory ?? string.Empty, configured);
		}
		return string.IsNullOrEmpty(base.DllDirectory) ? "alert.wav" : Path.Combine(base.DllDirectory, "alert.wav");
	}

	private void FlushPendingSound()
	{
		if (pendingSoundPlayback.HasValue)
		{
			int sound = pendingSoundPlayback.Value;
			pendingSoundPlayback = null;
			AlertSoundPlayer.Play(sound, base.Settings.AlertVolume, ResolveCustomSoundPath());
		}
	}

	private bool TryScanRitualWindowThrottled(ImportantUiElements gameUi, nint gameUiRoot, out nint gridAddr, out string sourceTag)
	{
		if (scannedGridAddr != IntPtr.Zero && IsValidRewardGrid(scannedGridAddr))
		{
			gridAddr = scannedGridAddr;
			sourceTag = scannedGridSource;
			return true;
		}
		scannedGridAddr = IntPtr.Zero;
		scannedGridSource = "None";

		DateTime utcNow = DateTime.UtcNow;
		if (utcNow >= nextScanUtc)
		{
			nextScanUtc = utcNow.AddMilliseconds(750.0);
			scannedGridAddr = FindRitualRewardGrid(gameUi, gameUiRoot, out scannedGridSource);
		}
		gridAddr = scannedGridAddr;
		sourceTag = scannedGridSource;
		return gridAddr != IntPtr.Zero;
	}

	private bool IsValidRewardGrid(nint gridAddr)
	{
		if (!TryReadUiElement(gridAddr, out UiElementBaseOffset val) || !UiElementBaseFuncs.IsVisibleChecker(val.Flags))
		{
			return false;
		}
		if (val.ParentPtr != IntPtr.Zero && TryReadUiElement(val.ParentPtr, out UiElementBaseOffset parentOff) && !UiElementBaseFuncs.IsVisibleChecker(parentOff.Flags))
		{
			return false;
		}
		nint[] children = ReadChildren(val);
		if (children == null || children.Length < 1 || children.Length > 32)
		{
			return false;
		}
		return CountValidItemsInSubtree(gridAddr, maxNodes: 120, maxDepth: 4) > 0;
	}

	private HashSet<nint> BuildExcludedPanelRoots(ImportantUiElements? gameUi, nint gameUiRoot)
	{
		HashSet<nint> excluded = new HashSet<nint>();
		try
		{
			AddPanel(gameUi?.LeftPanel);
			AddPanel(gameUi?.RightPanel);
			AddPanel(gameUi?.GenericItemContainer);
			AddPanel(gameUi?.CurrencyExchangePanel);
			AddPanel(gameUi?.TempleConsole);
			AddPanel(gameUi?.GemcuttingPanel);
			AddPanel(gameUi?.SupportGemcuttingPanel);
			AddPanel(gameUi?.ChatParent);
			nint currencyExchangeAddr = ResolveUiPath(gameUiRoot, CurrencyExchangeRootPath);
			if (currencyExchangeAddr != IntPtr.Zero)
			{
				excluded.Add(currencyExchangeAddr);
			}
		}
		catch
		{
		}
		return excluded;

		void AddPanel(UiElementBase? panel)
		{
			if (panel != null && ((RemoteObjectBase)panel).Address != IntPtr.Zero)
			{
				excluded.Add(((RemoteObjectBase)panel).Address);
			}
		}
	}

	private bool IsUnderExcludedRoot(nint elementAddr, HashSet<nint> excludedRoots)
	{
		if (elementAddr == IntPtr.Zero || excludedRoots.Count == 0)
		{
			return false;
		}
		nint curr = elementAddr;
		for (int i = 0; i < 32 && curr != IntPtr.Zero; i++)
		{
			if (excludedRoots.Contains(curr))
			{
				return true;
			}
			if (!TryReadUiElement(curr, out UiElementBaseOffset off))
			{
				break;
			}
			if (off.ParentPtr == curr)
			{
				break;
			}
			curr = off.ParentPtr;
		}
		return false;
	}

	private nint FindRitualRewardGrid(ImportantUiElements gameUi, nint gameUiRoot, out string sourceTag)
	{
		sourceTag = "None";
		if (gameUiRoot == IntPtr.Zero || readUiOffsetMethod == null || readStdVectorMethod == null)
		{
			return IntPtr.Zero;
		}

		HashSet<nint> excludedRoots = BuildExcludedPanelRoots(gameUi, gameUiRoot);
		Queue<nint> queue = new Queue<nint>();
		HashSet<nint> visited = new HashSet<nint>();
		queue.Enqueue(gameUiRoot);

		nint matchedSignatureNode = IntPtr.Zero;

		while (queue.Count > 0 && visited.Count < 16000)
		{
			nint node = queue.Dequeue();
			if (node == IntPtr.Zero || !visited.Add(node))
			{
				continue;
			}
			if (node != gameUiRoot && excludedRoots.Contains(node))
			{
				continue;
			}
			if (!TryReadUiElement(node, out UiElementBaseOffset val) || (node != gameUiRoot && !UiElementBaseFuncs.IsVisibleChecker(val.Flags)))
			{
				continue;
			}

			nint[] children = ReadChildren(val);
			if (children != null)
			{
				for (int i = 0; i < children.Length; i++)
				{
					nint child = children[i];
					if (child != IntPtr.Zero && !excludedRoots.Contains(child))
					{
						queue.Enqueue(child);
					}
				}
			}

			if (matchedSignatureNode == IntPtr.Zero && MatchesRitualSignature(node))
			{
				matchedSignatureNode = node;
			}
		}

		// Strictly require a verified Ritual signature anchor; never blindly grab arbitrary item grids (Inventory/Stash/Vendor)
		if (matchedSignatureNode == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}

		nint ancestor = matchedSignatureNode;
		for (int depth = 0; depth < 6; depth++)
		{
			if (ancestor == IntPtr.Zero || ancestor == gameUiRoot || excludedRoots.Contains(ancestor))
			{
				break;
			}
			nint found = FindRewardGridChild(ancestor, excludedRoots);
			if (found != IntPtr.Zero && !IsUnderExcludedRoot(found, excludedRoots))
			{
				sourceTag = "BfsSignature";
				return found;
			}
			if (!TryReadUiElement(ancestor, out UiElementBaseOffset ancOff) || ancOff.ParentPtr == IntPtr.Zero || ancOff.ParentPtr == gameUiRoot)
			{
				break;
			}
			ancestor = ancOff.ParentPtr;
		}

		return IntPtr.Zero;
	}

	private nint ResolveUiPath(nint rootAddr, int[] indices)
	{
		nint curr = rootAddr;
		for (int i = 0; i < indices.Length; i++)
		{
			if (!TryReadUiElement(curr, out UiElementBaseOffset off))
			{
				return IntPtr.Zero;
			}
			nint[] children = ReadChildren(off);
			if (children == null || indices[i] < 0 || indices[i] >= children.Length)
			{
				return IntPtr.Zero;
			}
			curr = children[indices[i]];
			if (curr == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
		}
		return curr;
	}

	private bool MatchesRitualSignature(nint element)
	{
		return MatchesRitualSignatureText(ReadUiElementText(element));
	}

	internal static bool MatchesRitualSignatureText(string? text)
	{
		if (string.IsNullOrWhiteSpace(text) || text.Length < 4)
		{
			return false;
		}
		foreach (string sig in RitualSignatureTexts)
		{
			if (text.Contains(sig, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private nint FindRewardGridChild(nint parent, HashSet<nint> excludedRoots)
	{
		if (!TryReadUiElement(parent, out UiElementBaseOffset val))
		{
			return IntPtr.Zero;
		}
		nint[] children = ReadChildren(val);
		if (children == null)
		{
			return IntPtr.Zero;
		}
		nint best = IntPtr.Zero;
		int bestCount = 0;
		foreach (nint child in children)
		{
			if (excludedRoots.Contains(child) || !TryReadUiElement(child, out UiElementBaseOffset childOff) || !UiElementBaseFuncs.IsVisibleChecker(childOff.Flags))
			{
				continue;
			}
			nint[] grandChildren = ReadChildren(childOff);
			if (grandChildren == null || grandChildren.Length < 1 || grandChildren.Length > 32)
			{
				continue;
			}
			int validItems = 0;
			foreach (nint grand in grandChildren)
			{
				if (TryReadValidatedItemAddress(grand, out _, out _))
				{
					validItems++;
				}
			}
			if (validItems == 0)
			{
				validItems = CountValidItemsInSubtree(child, maxNodes: 96, maxDepth: 3);
			}
			if (validItems >= 1 && validItems > bestCount && (validItems >= 2 || grandChildren.Length <= 4))
			{
				best = child;
				bestCount = validItems;
			}
		}
		return best;
	}

	private string ReadUiElementText(nint element)
	{
		try
		{
			return UiElementBase.ReadLabelText(element);
		}
		catch
		{
			return string.Empty;
		}
	}

	private static string ExtractPathLastSegment(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return string.Empty;
		}
		int idx = path.LastIndexOf('/');
		return (idx >= 0 && idx < path.Length - 1) ? path.Substring(idx + 1) : path;
	}

	private static string BuildScoutText(string itemName, string? baseType)
	{
		if (string.IsNullOrWhiteSpace(itemName))
		{
			return string.Empty;
		}
		if (string.IsNullOrWhiteSpace(baseType))
		{
			return itemName.Trim();
		}
		return itemName.Trim() + " " + baseType.Trim();
	}

	private double StabilizeSessionPrice(string priceKey, double priceChaos)
	{
		if (string.IsNullOrWhiteSpace(priceKey) || priceChaos <= 0.0)
		{
			return priceChaos;
		}
		if (sessionStablePriceChaos.TryGetValue(priceKey, out double existing) && priceChaos < existing)
		{
			return existing;
		}
		sessionStablePriceChaos[priceKey] = priceChaos;
		return priceChaos;
	}

	private static string ExtractArtBasename(string? artPath)
	{
		if (string.IsNullOrWhiteSpace(artPath))
		{
			return string.Empty;
		}
		int slash = artPath.LastIndexOfAny(new char[2] { '/', '\\' });
		string file = (slash >= 0 && slash < artPath.Length - 1) ? artPath.Substring(slash + 1) : artPath;
		int dot = file.LastIndexOf('.');
		return (dot <= 0) ? file : file.Substring(0, dot);
	}

	private static IEnumerable<string> ArtKeyVariants(string artBasename)
	{
		if (!string.IsNullOrWhiteSpace(artBasename))
		{
			yield return artBasename;
			if (artBasename.StartsWith("The", StringComparison.OrdinalIgnoreCase) && artBasename.Length > 3)
			{
				yield return artBasename.Substring(3);
			}
			else
			{
				yield return "The" + artBasename;
			}
		}
	}

	private static string InferBaseTypeFromMetadataPath(string metadataPath)
	{
		if (string.IsNullOrWhiteSpace(metadataPath))
		{
			return string.Empty;
		}
		string[] segments = metadataPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (segments.Length < 2)
		{
			return string.Empty;
		}
		return Regex.Replace(Regex.Replace(segments[^2], "([a-z])([A-Z])", "$1 $2"), "([A-Z]+)([A-Z][a-z])", "$1 $2").Trim();
	}

	private void EnsureNameCache()
	{
		if (customNamesCache != null)
		{
			return;
		}
		string path = string.IsNullOrEmpty(base.DllDirectory) ? string.Empty : Path.Combine(base.DllDirectory, "item_names.json");
		if (!string.IsNullOrEmpty(path) && File.Exists(path))
		{
			try
			{
				Dictionary<string, string> loaded = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path));
				customNamesCache = (loaded != null)
					? new Dictionary<string, string>(loaded, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				return;
			}
			catch
			{
			}
		}
		customNamesCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	private static bool TrySplitRuneforgeSuffix(string internalName, out string baseInternalName, out string suffix)
	{
		baseInternalName = internalName;
		suffix = string.Empty;
		if (internalName.EndsWith("Runeforged", StringComparison.OrdinalIgnoreCase))
		{
			baseInternalName = internalName.Substring(0, internalName.Length - "Runeforged".Length);
			suffix = "Runeforged";
			return true;
		}
		if (internalName.EndsWith("Runemastered", StringComparison.OrdinalIgnoreCase))
		{
			baseInternalName = internalName.Substring(0, internalName.Length - "Runemastered".Length);
			suffix = "Runemastered";
			return true;
		}
		if (internalName.EndsWith("reforged", StringComparison.OrdinalIgnoreCase))
		{
			baseInternalName = internalName.Substring(0, internalName.Length - "reforged".Length);
			suffix = "Runeforged";
			return true;
		}
		return false;
	}

	private string GetPrettyName(string internalName, out bool isMapped)
	{
		isMapped = false;
		EnsureNameCache();
		TrySplitRuneforgeSuffix(internalName, out string baseInternalName, out string suffix);
		if (PoeNinjaPriceFetcher.TryResolveMetadataName(internalName, out string metaName))
		{
			isMapped = true;
			return metaName;
		}
		if (customNamesCache.TryGetValue(baseInternalName, out string value) && !string.IsNullOrWhiteSpace(value))
		{
			isMapped = true;
			return string.IsNullOrEmpty(suffix) ? value : (value + " " + suffix);
		}
		if (PoeNinjaPriceFetcher.TryResolveDisplayName(internalName, out string displayName))
		{
			isMapped = true;
			return displayName;
		}
		string spaced = Regex.Replace(internalName, "([A-Z])", " $1").Trim();
		spaced = spaced.Replace("Four ", string.Empty, StringComparison.Ordinal);
		spaced = Regex.Replace(spaced, "\\d+", string.Empty).Trim();
		if (PoeNinjaPriceFetcher.IsGenericLookupName(spaced))
		{
			return internalName;
		}
		return spaced;
	}

	public override void OnDisable()
	{
		AlertSoundPlayer.Stop();
		wasRitualWindowOpen = false;
		handleObj = null;
		uiParentsObj = null;
		scannedGridAddr = IntPtr.Zero;
		scannedGridSource = "None";
		lastWindowSource = "None";
		cachedPriceLabels.Clear();
		cachedDeferFrames.Clear();
		windowItemNames.Clear();
		deferGridValid = false;
		alertedItemsThisSession.Clear();
		sessionStablePriceChaos.Clear();
	}

	public override void OnEnable(bool isGameOpened)
	{
		if (File.Exists(SettingPathname))
		{
			try
			{
				string text = File.ReadAllText(SettingPathname);
				JsonSerializerSettings jsonSettings = new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace };
				base.Settings = JsonConvert.DeserializeObject<RitualHelperSettings>(text, jsonSettings) ?? new RitualHelperSettings();
			}
			catch (Exception ex)
			{
				Console.WriteLine("[RitualHelper] Failed to load settings: " + ex.Message);
				base.Settings = new RitualHelperSettings();
			}
		}
		if (base.Settings.AlertVolume <= 0f || !float.IsFinite(base.Settings.AlertVolume))
		{
			base.Settings.AlertVolume = 0.85f;
		}
		base.Settings.DeferNames ??= new List<string>();
		base.Settings.CustomSoundPath ??= string.Empty;
		NormalizePriceSourceSetting();
		LeagueProvider.EnsureLoaded();
		PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
		PoeNinjaPriceFetcher.Initialize(base.DllDirectory);
		currencyIcons.Initialize(base.DllDirectory);
		iconsReloadPending = true;
	}

	public override void SaveSettings()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(SettingPathname) ?? string.Empty);
			File.WriteAllText(SettingPathname, JsonConvert.SerializeObject((object)base.Settings, Formatting.Indented));
		}
		catch (Exception ex)
		{
			Console.WriteLine("[RitualHelper] Failed to save settings: " + ex.Message);
		}
	}

	private void UpdateDebugInventories()
	{
		try
		{
			ServerData serverDataObject = Core.States.InGameStateObject.CurrentAreaInstance.ServerDataObject;
			if (serverDataObject == null || ((RemoteObjectBase)serverDataObject).Address == IntPtr.Zero)
			{
				return;
			}
			PropertyInfo property = typeof(ServerData).GetProperty("PlayerInventories", BindingFlags.Instance | BindingFlags.NonPublic);
			if (property == null || !(property.GetValue(serverDataObject) is Dictionary<InventoryName, nint> dictionary))
			{
				return;
			}
			PropertyInfo property2 = typeof(GameProcess).GetProperty("Handle", BindingFlags.Instance | BindingFlags.NonPublic);
			if (property2 == null)
			{
				return;
			}
			object value = property2.GetValue(Core.Process);
			if (value == null)
			{
				return;
			}
			Type type = value.GetType();
			MethodInfo methodInfo = type.GetMethod("ReadMemory", BindingFlags.Instance | BindingFlags.NonPublic)?.MakeGenericMethod(typeof(InventoryStruct));
			MethodInfo methodInfo2 = type.GetMethod("ReadStdVector", BindingFlags.Instance | BindingFlags.NonPublic)?.MakeGenericMethod(typeof(nint));
			MethodInfo methodInfo3 = type.GetMethod("ReadMemory", BindingFlags.Instance | BindingFlags.NonPublic)?.MakeGenericMethod(typeof(InventoryItemStruct));
			if (methodInfo == null || methodInfo2 == null || methodInfo3 == null)
			{
				return;
			}
			debugInventories.Clear();
			foreach (KeyValuePair<InventoryName, nint> item in dictionary)
			{
				if (item.Value == IntPtr.Zero)
				{
					continue;
				}
				object obj = methodInfo.Invoke(value, new object[1] { item.Value });
				if (obj == null)
				{
					continue;
				}
				InventoryStruct val = (InventoryStruct)obj;
				if (!(methodInfo2.Invoke(value, new object[1] { val.ItemList }) is nint[] array) || array.Length == 0)
				{
					continue;
				}
				List<string> list = new List<string>();
				foreach (nint num in array)
				{
					if (num == IntPtr.Zero)
					{
						continue;
					}
					object obj2 = methodInfo3.Invoke(value, new object[1] { num });
					if (obj2 == null)
					{
						continue;
					}
					InventoryItemStruct val2 = (InventoryItemStruct)obj2;
					if (val2.Item != IntPtr.Zero)
					{
						Item val3 = ItemModHelper.ReadFreshItem(val2.Item);
						if (val3 != null && !string.IsNullOrEmpty(((Entity)val3).Path))
						{
							list.Add(GetReadableName(((Entity)val3).Path));
						}
					}
				}
				if (list.Count > 0)
				{
					debugInventories[$"{item.Key} ({(int)item.Key})"] = list;
				}
			}
		}
		catch
		{
		}
	}

	private void DrawDebugOverlay()
	{
		ImGui.SetNextWindowSize(new Vector2(400f, 400f), (ImGuiCond)4);
		ImGuiWindowFlags flags = (ImGuiWindowFlags)4096;
		if (ImGui.Begin(base.PluginText.Title("window.debug_inventories", "Ritual Debug Inventories", "RitualHelperDebug"), ref base.Settings.DebugMode, flags))
		{
			ImGui.TextWrapped(base.PluginText.T("debug.inventories_help", "Showing all active ServerData PlayerInventories with >0 items."));
			if (ImGui.Button(base.PluginText.Label("button.dump_inventory", "Dump to inventory_dump.txt", "RitualHelperDumpInventory")))
			{
				try
				{
					string path = Path.Join(base.DllDirectory, "inventory_dump.txt");
					List<string> lines = new List<string>();
					foreach (KeyValuePair<string, List<string>> inv in debugInventories)
					{
						lines.Add($"[{inv.Key}] - {inv.Value.Count} items:");
						foreach (string item in inv.Value)
						{
							lines.Add("    - " + item);
						}
						lines.Add(string.Empty);
					}
					File.WriteAllLines(path, lines);
				}
				catch
				{
				}
			}
			ImGui.Separator();
			foreach (KeyValuePair<string, List<string>> inv2 in debugInventories)
			{
				if (!ImGui.TreeNode(base.PluginText.F("debug.inventory_node", "{0} ({1} items)", new object[2]
				{
					inv2.Key,
					inv2.Value.Count
				}) + "##RitualHelperInventory_" + inv2.Key))
				{
					continue;
				}
				foreach (string item2 in inv2.Value)
				{
					ImGui.Text("  - " + item2);
				}
				ImGui.TreePop();
			}
		}
		ImGui.End();
	}

	private static string GetReadableName(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "Unknown";
		}
		int idx = path.LastIndexOf('/');
		string tail = (idx >= 0 && idx < path.Length - 1) ? path.Substring(idx + 1) : path;
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < tail.Length; i++)
		{
			if (i > 0 && char.IsUpper(tail[i]) && !char.IsUpper(tail[i - 1]))
			{
				sb.Append(' ');
			}
			sb.Append(tail[i]);
		}
		return sb.ToString();
	}
}
