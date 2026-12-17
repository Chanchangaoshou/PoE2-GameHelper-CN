using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LootValue;

public sealed class LootValueCore : PCore<LootValueSettings>
{
	private readonly struct LootLabel(uint entityId, Render render, string text, uint color, bool highlight)
	{
		public uint EntityId { get; } = entityId;

		public Render Render { get; } = render;

		public string Text { get; } = text;

		public uint Color { get; } = color;

		public bool Highlight { get; } = highlight;
	}

	private readonly struct SlotInfo(nint itemAddress, Vector2 position, Vector2 size, string valueText, ScrollBinding scroll)
	{
		public nint ItemAddress { get; } = itemAddress;

		public Vector2 Position { get; } = position;

		public Vector2 Size { get; } = size;

		public string ValueText { get; } = valueText;

		public ScrollBinding Scroll { get; } = scroll;
	}

	private readonly struct ExchangePriceLabel(Vector2 position, string text, uint color, bool highlight)
	{
		public Vector2 Position { get; } = position;

		public string Text { get; } = text;

		public uint Color { get; } = color;

		public bool Highlight { get; } = highlight;
	}

	private readonly struct SlotElementCandidate(nint elementAddress, nint parentAddress, ScrollBinding scroll)
	{
		public nint ElementAddress { get; } = elementAddress;

		public nint ParentAddress { get; } = parentAddress;

		public ScrollBinding Scroll { get; } = scroll;
	}

	private readonly struct ScrollBinding(nint holderAddress, nint thumbAddress, float contentHeight, float scanOffsetY, float clipTop, float clipBottom)
	{
		public bool IsActive
		{
			get
			{
				if (HolderAddress != IntPtr.Zero)
				{
					return ThumbAddress != IntPtr.Zero;
				}
				return false;
			}
		}

		public nint HolderAddress { get; } = holderAddress;

		public nint ThumbAddress { get; } = thumbAddress;

		public float ContentHeight { get; } = contentHeight;

		public float ScanOffsetY { get; } = scanOffsetY;

		public float ClipTop { get; } = clipTop;

		public float ClipBottom { get; } = clipBottom;
	}

	private readonly struct ScrollFrameState
	{
		public static ScrollFrameState None { get; } = new ScrollFrameState(IntPtr.Zero, 0f, float.NegativeInfinity, float.PositiveInfinity);

		public nint HolderAddress { get; }

		public float OffsetDeltaY { get; }

		public float ClipTop { get; }

		public float ClipBottom { get; }

		public ScrollFrameState(nint holderAddress, float offsetDeltaY, float clipTop, float clipBottom)
		{
			HolderAddress = holderAddress;
			OffsetDeltaY = offsetDeltaY;
			ClipTop = clipTop;
			ClipBottom = clipBottom;
		}
	}

	private sealed class SlotScanReport
	{
		public const int MaxSamples = 8;

		private readonly HashSet<nint> sampledPointers = new HashSet<nint>();

		public nint PanelAddress { get; }

		public int VisitedElements { get; set; }

		public int NonZeroPointers { get; set; }

		public int UniquePointers { get; set; }

		public int ScrollContainers { get; set; }

		public float ScrollOffsetY { get; set; }

		public int ValidItems { get; set; }

		public int PricedCandidates { get; set; }

		public int VisibleSlots { get; set; }

		public int RejectedCandidates { get; private set; }

		public List<string> RejectedSamples { get; } = new List<string>();

		public SlotScanReport(nint panelAddress)
		{
			PanelAddress = panelAddress;
		}

		public void AddRejected(nint elementAddress, nint itemAddress, string reason)
		{
			RejectedCandidates++;
			if (RejectedSamples.Count < 8 && sampledPointers.Add(itemAddress))
			{
				RejectedSamples.Add($"ui=0x{((IntPtr)elementAddress).ToInt64():X}  candidate=0x{((IntPtr)itemAddress).ToInt64():X}  {reason}");
			}
		}
	}

	private readonly struct TagChip(nint elementAddress, string text, uint color, bool highlight)
	{
		public nint ElementAddress { get; } = elementAddress;

		public string Text { get; } = text;

		public uint Color { get; } = color;

		public bool Highlight { get; } = highlight;
	}

	private readonly struct Tracked(Vector2 pos, Vector2 vel)
	{
		public Vector2 Pos { get; } = pos;

		public Vector2 Vel { get; } = vel;
	}

	private const string ItemPathPrefix = "Metadata/Items";

	private const string PreviousDefaultLeague = "Forbidden Rites";

	private const int CurrentLeagueMigrationVersion = 2;

	private const int UiElementItemAddressOffset = 1248;

	private static readonly int[] CurrencyExchangeRootPath = new int[3] { 114, 20, 6 };

	private static readonly int[] RitualRewardGridPath = new int[2] { 80, 13 };

	private readonly List<LootLabel> cachedLabels = new List<LootLabel>();

	private readonly Dictionary<uint, Tracked> trackWorld = new Dictionary<uint, Tracked>();

	private DateTime nextRecomputeUtc = DateTime.MinValue;

	private readonly List<string> diagSamples = new List<string>();

	private string diagSummary = string.Empty;

	private DateTime nextDiagUtc = DateTime.MinValue;

	private readonly List<TagChip> cachedTagChips = new List<TagChip>();

	private readonly Dictionary<nint, Tracked> trackTag = new Dictionary<nint, Tracked>();

	private DateTime nextTagScanUtc = DateTime.MinValue;

	private object? handleObj;

	private object? uiParentsObj;

	private MethodInfo? readUiOffsetMethod;

	private MethodInfo? readStdVectorMethod;

	private MethodInfo? readIntPtrMethod;

	private readonly HashSet<string> groundTagNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private SlotScanReport leftSlotReport = new SlotScanReport(IntPtr.Zero);

	private SlotScanReport rightSlotReport = new SlotScanReport(IntPtr.Zero);

	private SlotScanReport ritualSlotReport = new SlotScanReport(IntPtr.Zero);

	private List<SlotInfo> cachedLeftSlots = new List<SlotInfo>();

	private List<SlotInfo> cachedRightSlots = new List<SlotInfo>();

	private List<SlotInfo> cachedRitualSlots = new List<SlotInfo>();

	private nint cachedLeftPanelAddress;

	private nint cachedRightPanelAddress;

	private nint cachedRitualGridAddress;

	private DateTime nextSlotScanUtc = DateTime.MinValue;

	private readonly List<ExchangePriceLabel> cachedExchangeLabels = new List<ExchangePriceLabel>();

	private DateTime nextExchangeScanUtc = DateTime.MinValue;

	public override IReadOnlyCollection<string> ConflictsWith => new string[1] { "RitualHelper" };

	public override int ConflictPriority => 100;

	private string SettingPathname => Path.Join(base.DllDirectory, "config", "settings.txt");

	public override void OnEnable(bool isGameOpened)
	{
		bool flag = true;
		bool flag2 = false;
		if (File.Exists(SettingPathname))
		{
			try
			{
				string text = File.ReadAllText(SettingPathname);
				flag = JObject.Parse(text)["ShowStashOverlay"] == null;
				base.Settings = JsonConvert.DeserializeObject<LootValueSettings>(text) ?? new LootValueSettings();
			}
			catch (Exception ex)
			{
				Console.WriteLine("[LootValue] Failed to load settings: " + ex.Message);
				base.Settings = new LootValueSettings();
			}
		}
		flag2 |= TryMigrateLeagueDefault();
		if (flag2 | (flag && TryMigrateStashValueSettings()))
		{
			((PCore<LootValueSettings>)(object)this).SaveSettings();
		}
		PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
		PoeNinjaPriceFetcher.Initialize(base.DllDirectory);
	}

	private bool TryMigrateLeagueDefault()
	{
		if (base.Settings.LeagueMigrationVersion >= 2)
		{
			return false;
		}
		if (string.Equals(base.Settings.League, "Forbidden Rites", StringComparison.OrdinalIgnoreCase) || (!base.Settings.LeagueMigrationVersion.HasValue && string.Equals(base.Settings.League, "Runes of Aldur", StringComparison.OrdinalIgnoreCase)))
		{
			base.Settings.League = "Conquerors of Wraeclast";
		}
		base.Settings.LeagueMigrationVersion = 2;
		return true;
	}

	private bool TryMigrateStashValueSettings()
	{
		string text = Directory.GetParent(base.DllDirectory)?.FullName;
		if (text == null)
		{
			return false;
		}
		string[] array = new string[2] { "StashValueByZx0", "StashValue" };
		foreach (string text2 in array)
		{
			string path = Path.Join(text, text2, "config", "settings.txt");
			if (File.Exists(path))
			{
				try
				{
					JObject val = JObject.Parse(File.ReadAllText(path));
					base.Settings.ShowStashOverlay = ((JToken)val).Value<bool?>((object)"ShowOverlay") ?? base.Settings.ShowStashOverlay;
					base.Settings.ShowInventoryOverlay = ((JToken)val).Value<bool?>((object)"ShowInventoryOverlay") ?? base.Settings.ShowInventoryOverlay;
					base.Settings.HideSlotPricesOnHover = ((JToken)val).Value<bool?>((object)"HidePriceOnHover") ?? base.Settings.HideSlotPricesOnHover;
					base.Settings.ShowSlotDebugInfo = ((JToken)val).Value<bool?>((object)"ShowDebugInfo") ?? base.Settings.ShowSlotDebugInfo;
					base.Settings.SlotFontScale = ((JToken)val).Value<float?>((object)"PriceFontScale") ?? base.Settings.SlotFontScale;
					base.Settings.SlotOffsetX = ((JToken)val).Value<float?>((object)"PriceOffsetX") ?? base.Settings.SlotOffsetX;
					base.Settings.SlotOffsetY = ((JToken)val).Value<float?>((object)"PriceOffsetY") ?? base.Settings.SlotOffsetY;
					return true;
				}
				catch (Exception ex)
				{
					Console.WriteLine("[LootValue] Failed to migrate " + text2 + " settings: " + ex.Message);
				}
			}
		}
		return false;
	}

	public override void OnDisable()
	{
		cachedLabels.Clear();
		cachedTagChips.Clear();
		trackWorld.Clear();
		trackTag.Clear();
		nextRecomputeUtc = DateTime.MinValue;
		nextTagScanUtc = DateTime.MinValue;
		handleObj = null;
		uiParentsObj = null;
		readUiOffsetMethod = null;
		readStdVectorMethod = null;
		readIntPtrMethod = null;
		groundTagNames.Clear();
		cachedLeftSlots.Clear();
		cachedRightSlots.Clear();
		cachedRitualSlots.Clear();
		cachedLeftPanelAddress = IntPtr.Zero;
		cachedRightPanelAddress = IntPtr.Zero;
		cachedRitualGridAddress = IntPtr.Zero;
		nextSlotScanUtc = DateTime.MinValue;
		cachedExchangeLabels.Clear();
		nextExchangeScanUtc = DateTime.MinValue;
	}

	public override void SaveSettings()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(SettingPathname) ?? string.Empty);
			File.WriteAllText(SettingPathname, JsonConvert.SerializeObject((object)base.Settings, (Formatting)1));
		}
		catch (Exception ex)
		{
			Console.WriteLine("[LootValue] Failed to save settings: " + ex.Message);
		}
	}

	public override void DrawSettings()
	{
		ImGui.Checkbox(base.PluginText.Label("settings.show_overlay", "Show value over ground items", "LootValueShowOverlay"), ref base.Settings.ShowOverlay);
		ImGui.Checkbox(base.PluginText.Label("settings.anchor_to_loot_tags", "Anchor to loot labels (no overlap when items pile up)", "LootValueAnchorToLootTags"), ref base.Settings.AnchorToLootTags);
		ImGui.Checkbox(base.PluginText.Label("settings.show_stash_overlay", "Show value over stash items", "LootValueShowStashOverlay"), ref base.Settings.ShowStashOverlay);
		ImGui.Checkbox(base.PluginText.Label("settings.show_inventory_overlay", "Show value over inventory items", "LootValueShowInventoryOverlay"), ref base.Settings.ShowInventoryOverlay);
		ImGui.Checkbox(base.PluginText.Label("settings.show_ritual_overlay", "Show value over Ritual rewards", "LootValueShowRitualOverlay"), ref base.Settings.ShowRitualOverlay);
		ImGui.Checkbox(base.PluginText.Label("settings.show_currency_exchange_overlay", "Show owned-stack values in Currency Exchange", "LootValueShowCurrencyExchangeOverlay"), ref base.Settings.ShowCurrencyExchangeOverlay);
		ImGui.Checkbox(base.PluginText.Label("settings.hide_when_game_unfocused", "Hide values when game is not focused", "LootValueHideWhenGameUnfocused"), ref base.Settings.HideWhenGameInBackground);
		ImGui.Checkbox(base.PluginText.Label("settings.hide_slot_prices_on_hover", "Hide item-panel values while hovering an item", "LootValueHideSlotPricesOnHover"), ref base.Settings.HideSlotPricesOnHover);
		ImGui.Checkbox(base.PluginText.Label("settings.reveal_unidentified_uniques", "Reveal unidentified uniques (by art)", "LootValueRevealUnidentifiedUniques"), ref base.Settings.RevealUnidentifiedUniques);
		ImGui.Checkbox(base.PluginText.Label("settings.diagnostics_window", "Diagnostics window", "LootValueDiagnosticsWindow"), ref base.Settings.DiagnosticsMode);
		ImGui.Checkbox(base.PluginText.Label("settings.slot_diagnostics", "Item-panel slot diagnostics", "LootValueSlotDiagnostics"), ref base.Settings.ShowSlotDebugInfo);
		ImGui.Separator();
		ImGui.Text(base.PluginText.T("section.display", "Display"));
		if (ImGui.RadioButton(base.PluginText.Label("currency.chaos", "Chaos", "LootValueCurrencyChaos"), base.Settings.DisplayCurrency == 2))
		{
			base.Settings.DisplayCurrency = 2;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton(base.PluginText.Label("currency.exalted", "Exalted", "LootValueCurrencyExalted"), base.Settings.DisplayCurrency == 1))
		{
			base.Settings.DisplayCurrency = 1;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton(base.PluginText.Label("currency.divine", "Divine", "LootValueCurrencyDivine"), base.Settings.DisplayCurrency == 0))
		{
			base.Settings.DisplayCurrency = 0;
		}
		ImGui.SliderFloat(base.PluginText.Label("settings.min_value_to_show", "Min value to show (ex)", "LootValueMinValueToShow"), ref base.Settings.MinValueEx, 0f, 50f, "%.2f");
		ImGui.SliderFloat(base.PluginText.Label("settings.highlight_from", "Highlight from (ex)", "LootValueHighlightFrom"), ref base.Settings.HighlightMinEx, 0f, 200f, "%.1f");
		ImGui.SliderFloat(base.PluginText.Label("settings.font_size", "Font size", "LootValueFontSize"), ref base.Settings.FontSize, 8f, 48f, "%.0f");
		ImGui.SliderFloat(base.PluginText.Label("settings.highlight_font_size", "Highlight font size", "LootValueHighlightFontSize"), ref base.Settings.HighlightFontSize, 8f, 64f, "%.0f");
		ImGui.Checkbox(base.PluginText.Label("settings.highlight_bold", "Highlight bold", "LootValueHighlightBold"), ref base.Settings.HighlightBold);
		ImGui.SliderFloat(base.PluginText.Label("settings.vertical_offset", "Vertical offset", "LootValueVerticalOffset"), ref base.Settings.OffsetY, -50f, 50f);
		ImGui.SliderFloat(base.PluginText.Label("settings.slot_font_scale", "Stash/inventory font scale", "LootValueSlotFontScale"), ref base.Settings.SlotFontScale, 0.5f, 2f, "%.2f");
		ImGui.SliderFloat(base.PluginText.Label("settings.slot_horizontal_offset", "Stash/inventory horizontal offset", "LootValueSlotOffsetX"), ref base.Settings.SlotOffsetX, -50f, 50f);
		ImGui.SliderFloat(base.PluginText.Label("settings.slot_vertical_offset", "Stash/inventory vertical offset", "LootValueSlotOffsetY"), ref base.Settings.SlotOffsetY, -50f, 50f);
		ImGui.Checkbox(base.PluginText.Label("settings.smooth_label_motion", "Smooth label motion (velocity tracking)", "LootValueSmoothLabelMotion"), ref base.Settings.InterpolatePosition);
		if (base.Settings.InterpolatePosition)
		{
			ImGui.SliderInt(base.PluginText.Label("settings.jitter_filter", "Jitter filter (lower=stronger, no lag)", "LootValueJitterFilter"), ref base.Settings.InterpolationRate, 1, 1000);
		}
		ImGui.SliderInt(base.PluginText.Label("settings.rescan_interval", "Rescan interval (ms)", "LootValueRescanInterval"), ref base.Settings.RescanIntervalMs, 16, 1000);
		ImGui.TextDisabled(base.PluginText.T("settings.rescan_interval.tooltip", "Positions redraw every frame; rescan only re-detects items/prices."));
		ImGui.SliderInt(base.PluginText.Label("settings.slot_rescan_interval", "Stash/inventory rescan interval (ms)", "LootValueSlotRescanInterval"), ref base.Settings.SlotRescanIntervalMs, 100, 2000);
		ImGui.TextDisabled(base.PluginText.T("settings.slot_rescan_interval.tooltip", "Cached slot values draw every frame; panel traversal and pricing run at this interval."));
		ImGui.ColorEdit4(base.PluginText.Label("settings.text_color", "Text color", "LootValueTextColor"), ref base.Settings.TextColor);
		ImGui.ColorEdit4(base.PluginText.Label("settings.highlight_color", "Highlight color", "LootValueHighlightColor"), ref base.Settings.HighlightColor);
		ImGui.Separator();
		ImGui.Text(base.PluginText.T("section.price_source", "Price source"));
		if (ImGui.RadioButton("poe2scout", base.Settings.PriceSource == 1))
		{
			base.Settings.PriceSource = 1;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton("poe.ninja", base.Settings.PriceSource == 0))
		{
			base.Settings.PriceSource = 0;
		}
		if (PoeNinjaPriceFetcher.IsUsingFallback)
		{
			ImGui.TextColored(new Vector4(0.9f, 0.7f, 0.2f, 1f), base.PluginText.F("status.automatic_fallback", "Automatic fallback active: {0}", new object[1] { PoeNinjaPriceFetcher.ActiveSourceName }));
		}
		ImGui.InputText(base.PluginText.Label("settings.league", "League", "LootValueLeague"), ref base.Settings.League, 64u);
		ImGui.SliderInt(base.PluginText.Label("settings.refresh_interval", "Refresh interval (min)", "LootValueRefreshInterval"), ref base.Settings.RefreshIntervalMin, 1, 120);
		if (ImGui.Button(base.PluginText.Label("button.refresh_prices_now", "Refresh prices now", "LootValueRefreshPricesNow")))
		{
			PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
			PoeNinjaPriceFetcher.ForceRefresh(base.DllDirectory, ignoreCooldown: true);
		}
		ImGui.SameLine();
		if (PoeNinjaPriceFetcher.IsFetching)
		{
			string text = (PoeNinjaPriceFetcher.IsFailingOver ? base.PluginText.F("status.switching_provider", "Switching to {0}...", new object[1] { PoeNinjaPriceFetcher.ActiveSourceName }) : base.PluginText.F("status.loading_provider", "Loading from {0}...", new object[1] { PoeNinjaPriceFetcher.ActiveSourceName }));
			ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.2f, 1f), text);
		}
		else if (PoeNinjaPriceFetcher.LastFetchUtc > DateTime.MinValue)
		{
			int num = Math.Max(0, (int)(DateTime.UtcNow - PoeNinjaPriceFetcher.LastFetchUtc).TotalMinutes);
			ImGui.TextColored(new Vector4(0.5f, 0.8f, 0.5f, 1f), base.PluginText.F("status.loaded_items", "{0} items | {1} min ago", new object[2]
			{
				PoeNinjaPriceFetcher.LoadedItemCount,
				num
			}));
		}
	}

	public override void DrawUI()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		if ((int)Core.States.GameCurrentState != 4)
		{
			return;
		}
		PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
		PoeNinjaPriceFetcher.RefreshIfNeeded();
		if (base.Settings.DiagnosticsMode)
		{
			RunDiagnostics();
			DrawDiagnosticsWindow();
		}
		if (base.Settings.HideWhenGameInBackground && !Core.Process.Foreground)
		{
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		if (base.Settings.ShowOverlay && base.Settings.AnchorToLootTags)
		{
			if (EnsureReflection())
			{
				if (utcNow >= nextTagScanUtc)
				{
					nextTagScanUtc = utcNow.AddMilliseconds(Math.Max(16, base.Settings.RescanIntervalMs));
					ScanLootTags();
				}
				DrawTagChips();
			}
		}
		else if (base.Settings.ShowOverlay)
		{
			if (utcNow >= nextRecomputeUtc)
			{
				nextRecomputeUtc = utcNow.AddMilliseconds(Math.Max(16, base.Settings.RescanIntervalMs));
				RecomputeLabels();
			}
			DrawLabels();
		}
		if (base.Settings.ShowStashOverlay || base.Settings.ShowInventoryOverlay || base.Settings.ShowRitualOverlay || base.Settings.ShowSlotDebugInfo)
		{
			DrawItemSlotValues();
		}
		if (base.Settings.ShowCurrencyExchangeOverlay)
		{
			DrawCurrencyExchangeValues();
		}
	}

	private void RecomputeLabels()
	{
		cachedLabels.Clear();
		WorldItem val = default;
		Render render = default;
		foreach (Entity value in Core.States.InGameStateObject.CurrentAreaInstance.AwakeEntities.Values)
		{
			if (value.TryGetComponent<WorldItem>(out val, true) && val.ItemEntityAddress != IntPtr.Zero && value.TryGetComponent<Render>(out render, true))
			{
				Item val2 = ReadFreshItem(val.ItemEntityAddress);
				if (val2 != null && TryPriceItem(val2, out double valueEx, out string label) && !(valueEx < (double)base.Settings.MinValueEx))
				{
					bool flag = valueEx >= (double)base.Settings.HighlightMinEx;
					uint color = ImGui.ColorConvertFloat4ToU32(flag ? base.Settings.HighlightColor : base.Settings.TextColor);
					cachedLabels.Add(new LootLabel(value.Id, render, label, color, flag));
				}
			}
		}
		if (trackWorld.Count <= 0)
		{
			return;
		}
		HashSet<uint> live = new HashSet<uint>(cachedLabels.Count);
		foreach (LootLabel cachedLabel in cachedLabels)
		{
			live.Add(cachedLabel.EntityId);
		}
		trackWorld.Keys.Where((uint k) => !live.Contains(k)).ToList().ForEach((uint k) =>
		{
			trackWorld.Remove(k);
		});
	}

	private void DrawLabels()
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0110: Unknown result type (might be due to invalid IL or missing references)
		//IL_0111: Unknown result type (might be due to invalid IL or missing references)
		if (cachedLabels.Count == 0)
		{
			return;
		}
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize();
		WorldData currentWorldInstance = Core.States.InGameStateObject.CurrentWorldInstance;
		foreach (LootLabel cachedLabel in cachedLabels)
		{
			Vector2 vector = currentWorldInstance.WorldToScreen(cachedLabel.Render.WorldPosition, cachedLabel.Render.TerrainHeight);
			if (!(vector == Vector2.Zero))
			{
				if (base.Settings.InterpolatePosition)
				{
					vector = Track(trackWorld, cachedLabel.EntityId, vector, base.Settings.InterpolationRate);
				}
				float num = (cachedLabel.Highlight ? base.Settings.HighlightFontSize : base.Settings.FontSize);
				float num2 = ImGui.CalcTextSize(cachedLabel.Text).X * (num / fontSize);
				Vector2 pos = new Vector2(vector.X - num2 / 2f, vector.Y + base.Settings.OffsetY);
				DrawValueLabel(backgroundDrawList, font, fontSize, pos, cachedLabel.Text, cachedLabel.Color, cachedLabel.Highlight);
			}
		}
	}

	private void DrawValueLabel(ImDrawListPtr fg, ImFontPtr font, float baseSize, Vector2 pos, string text, uint color, bool highlight)
	{
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		float num = (highlight ? base.Settings.HighlightFontSize : base.Settings.FontSize);
		bool num2 = highlight && base.Settings.HighlightBold;
		float num3 = ImGui.CalcTextSize(text).X * (num / baseSize);
		fg.AddRectFilled(pos - new Vector2(3f, 1f), pos + new Vector2(num3 + 3f, num + 1f), 2952790016u, 3f);
		fg.AddText(font, num, pos + new Vector2(1f, 1f), 3422552064u, text);
		fg.AddText(font, num, pos, color, text);
		if (num2)
		{
			fg.AddText(font, num, pos + new Vector2(1f, 0f), color, text);
		}
	}

	private bool EnsureReflection()
	{
		if (handleObj != null)
		{
			return true;
		}
		handleObj = typeof(GameProcess).GetProperty("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Core.Process);
		if (handleObj == null)
		{
			return false;
		}
		MethodInfo[] methods = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		MethodInfo methodInfo = methods.First((MethodInfo m) => m.Name == "ReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 1);
		MethodInfo methodInfo2 = methods.First((MethodInfo m) => m.Name == "ReadStdVector" && m.IsGenericMethod);
		readUiOffsetMethod = methodInfo.MakeGenericMethod(typeof(UiElementBaseOffset));
		readStdVectorMethod = methodInfo2.MakeGenericMethod(typeof(nint));
		readIntPtrMethod = methodInfo.MakeGenericMethod(typeof(nint));
		return true;
	}

	private void ScanLootTags()
	{
		//IL_00e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
		cachedTagChips.Clear();
		RefreshGroundTagNames();
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		nint address = ((RemoteObjectBase)gameUi).Address;
		nint address2 = ((RemoteObjectBase)gameUi.LeftPanel).Address;
		nint address3 = ((RemoteObjectBase)gameUi.RightPanel).Address;
		if (address == IntPtr.Zero || readUiOffsetMethod == null || readStdVectorMethod == null)
		{
			return;
		}
		Queue<nint> queue = new Queue<nint>();
		HashSet<nint> hashSet = new HashSet<nint>();
		queue.Enqueue(address);
		while (queue.Count > 0 && hashSet.Count < 20000)
		{
			nint num = queue.Dequeue();
			if (num == IntPtr.Zero || !hashSet.Add(num) || (num != address && (num == address2 || num == address3)) || !(readUiOffsetMethod.Invoke(handleObj, new object[1] { num }) is UiElementBaseOffset val) || (num != address && !UiElementBaseFuncs.IsVisibleChecker(val.Flags)))
			{
				continue;
			}
			if (readStdVectorMethod.Invoke(handleObj, new object[1] { val.ChildrensPtr }) is nint[] array)
			{
				nint[] array2 = array;
				foreach (nint item in array2)
				{
					queue.Enqueue(item);
				}
			}
			string text = UiElementBase.ReadLabelText(num);
			if (text.Length >= 3)
			{
				string text2 = text.Split('\n')[0].Trim();
				if (text2.Length >= 3 && TryPriceTagText(text2, out string chipText, out uint color, out bool highlight))
				{
					cachedTagChips.Add(new TagChip(num, chipText, color, highlight));
				}
			}
		}
		if (trackTag.Count <= 0)
		{
			return;
		}
		HashSet<nint> live = new HashSet<nint>(cachedTagChips.Count);
		foreach (TagChip cachedTagChip in cachedTagChips)
		{
			live.Add(cachedTagChip.ElementAddress);
		}
		trackTag.Keys.Where((nint k) => !live.Contains(k)).ToList().ForEach((nint k) =>
		{
			trackTag.Remove(k);
		});
	}

	private bool TryPriceTagText(string text, out string chipText, out uint color, out bool highlight)
	{
		chipText = string.Empty;
		color = 0u;
		highlight = false;
		int result = 1;
		string text2 = text;
		Match match = Regex.Match(text, "^(\\d+)\\s*x\\s+(.+)$", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			int.TryParse(match.Groups[1].Value, out result);
			text2 = match.Groups[2].Value;
		}
		text2 = text2.Trim();
		if (text2.Length < 3)
		{
			return false;
		}
		if (!groundTagNames.Contains(text2))
		{
			return false;
		}
		PoeNinjaPrice price = PoeNinjaPriceFetcher.GetPrice(text2);
		if (price == null)
		{
			return false;
		}
		PoeNinjaPrice price2 = new PoeNinjaPrice
		{
			PriceChaos = price.PriceChaos * (double)Math.Max(1, result)
		};
		double item = PoeNinjaPriceFetcher.GetDisplayPrice(price2, 1).Value;
		if (item < (double)base.Settings.MinValueEx)
		{
			return false;
		}
		(double Value, string Currency) displayPrice = PoeNinjaPriceFetcher.GetDisplayPrice(price2, base.Settings.DisplayCurrency);
		double item2 = displayPrice.Value;
		string item3 = displayPrice.Currency;
		chipText = FormatValue(item2, item3);
		highlight = item >= (double)base.Settings.HighlightMinEx;
		color = ImGui.ColorConvertFloat4ToU32(highlight ? base.Settings.HighlightColor : base.Settings.TextColor);
		return true;
	}

	private void DrawTagChips()
	{
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bb: Unknown result type (might be due to invalid IL or missing references)
		if (cachedTagChips.Count == 0)
		{
			return;
		}
		if (uiParentsObj == null)
		{
			uiParentsObj = PluginUiElementReflection.CreateParents("fake");
		}
		if (uiParentsObj == null)
		{
			return;
		}
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize();
		foreach (TagChip cachedTagChip in cachedTagChips)
		{
			if (!(readUiOffsetMethod.Invoke(handleObj, new object[1] { cachedTagChip.ElementAddress }) is UiElementBaseOffset val) || (val.Self != IntPtr.Zero && val.Self != cachedTagChip.ElementAddress) || !UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				continue;
			}
			try
			{
				object obj = PluginUiElementReflection.CreateUiElement(cachedTagChip.ElementAddress, uiParentsObj);
				if (obj == null)
				{
					continue;
				}
				Vector2 vector = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
				Vector2 vector2 = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
				if (!(vector2.X <= 0f) && !(vector == Vector2.Zero))
				{
					float num = (cachedTagChip.Highlight ? base.Settings.HighlightFontSize : base.Settings.FontSize);
					Vector2 vector3 = new Vector2(vector.X + vector2.X + 6f, vector.Y + (vector2.Y - num) / 2f);
					if (base.Settings.InterpolatePosition)
					{
						vector3 = Track(trackTag, cachedTagChip.ElementAddress, vector3, base.Settings.InterpolationRate);
					}
					DrawValueLabel(backgroundDrawList, font, fontSize, vector3, cachedTagChip.Text, cachedTagChip.Color, cachedTagChip.Highlight);
				}
			}
			catch
			{
			}
		}
	}

	private void RefreshGroundTagNames()
	{
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Invalid comparison between Unknown and I4
		groundTagNames.Clear();
		WorldItem val = default;
		Base val3 = default;
		Mods val4 = default;
		RenderItem val5 = default;
		foreach (Entity value in Core.States.InGameStateObject.CurrentAreaInstance.AwakeEntities.Values)
		{
			if (!value.TryGetComponent<WorldItem>(out val, true) || val.ItemEntityAddress == IntPtr.Zero)
			{
				continue;
			}
			Item val2 = ReadFreshItem(val.ItemEntityAddress);
			if (val2 == null)
			{
				continue;
			}
			if (((Entity)val2).TryGetComponent<Base>(out val3, true) && !string.IsNullOrWhiteSpace(val3.BaseItemName))
			{
				groundTagNames.Add(val3.BaseItemName.Trim());
			}
			if (!((Entity)val2).TryGetComponent<Mods>(out val4, true) || (int)val4.Rarity != 3 || !((Entity)val2).TryGetComponent<RenderItem>(out val5, true))
			{
				continue;
			}
			foreach (string item in ArtKeyVariants(ExtractArtBasename(val5.ResourcePath)))
			{
				if (PoeNinjaPriceFetcher.TryResolveDisplayName(item, out string displayName) && !PoeNinjaPriceFetcher.IsGenericLookupName(displayName))
				{
					groundTagNames.Add(displayName.Trim());
				}
			}
		}
	}

	private void DrawCurrencyExchangeValues()
	{
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		if (!EnsureReflection())
		{
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow >= nextExchangeScanUtc)
		{
			nextExchangeScanUtc = utcNow.AddMilliseconds(Math.Clamp(base.Settings.SlotRescanIntervalMs, 100, 2000));
			ScanCurrencyExchange();
		}
		if (cachedExchangeLabels.Count == 0)
		{
			return;
		}
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize();
		foreach (ExchangePriceLabel cachedExchangeLabel in cachedExchangeLabels)
		{
			DrawValueLabel(backgroundDrawList, font, fontSize, cachedExchangeLabel.Position, cachedExchangeLabel.Text, cachedExchangeLabel.Color, cachedExchangeLabel.Highlight);
		}
	}

	private void ScanCurrencyExchange()
	{
		cachedExchangeLabels.Clear();
		nint num = ResolveUiPath(((RemoteObjectBase)Core.States.InGameStateObject.GameUi).Address, CurrencyExchangeRootPath);
		if (num == IntPtr.Zero || !TryGetVisibleChildren(num, out nint[] children) || children.Length <= 1)
		{
			return;
		}
		nint address = children[1];
		Vector2 vector = default;
		Vector2 vector2 = default;
		if (!TryGetVisibleChildren(address, out nint[] children2) || !PluginUiElementReflection.TryGetAbsoluteRect(num, out vector, out vector2))
		{
			return;
		}
		Vector2 vector3 = vector + vector2;
		nint[] array = children2;
		Vector2 vector4 = default;
		Vector2 vector5 = default;
		foreach (nint address2 in array)
		{
			if (!TryGetVisibleChildren(address2, out nint[] children3))
			{
				continue;
			}
			nint[] array2 = children3;
			foreach (nint address3 in array2)
			{
				if (!TryGetVisibleChildren(address3, out nint[] children4))
				{
					continue;
				}
				for (int k = 1; k < children4.Length; k++)
				{
					nint address4 = children4[k];
					if (!TryGetVisibleChildren(address4, out nint[] children5) || children5.Length <= 1)
					{
						continue;
					}
					nint num2 = children5[0];
					nint num3 = children5[1];
					if (!TryGetVisibleChildren(num3, out nint[] children6) || children6.Length == 0)
					{
						continue;
					}
					string text = UiElementBase.ReadLabelText(num2).Split('\n')[0].Trim();
					string text2 = UiElementBase.ReadLabelText(children6[0]);
					if (text.Length >= 2 && TryParseOwnedAmount(text2, out var amount) && amount > 0 && TryPriceNamedStack(text, amount, out string text3, out uint color, out bool highlight) && PluginUiElementReflection.TryGetAbsoluteRect(num3, out vector4, out vector5))
					{
						Vector2 vector6 = vector4 + vector5 * 0.5f;
						if (!(vector6.X < vector.X) && !(vector6.X > vector3.X) && !(vector6.Y < vector.Y) && !(vector6.Y > vector3.Y))
						{
							float num4 = (highlight ? base.Settings.HighlightFontSize : base.Settings.FontSize);
							Vector2 position = new Vector2(vector4.X + base.Settings.SlotOffsetX, vector4.Y + vector5.Y - num4 + base.Settings.SlotOffsetY);
							cachedExchangeLabels.Add(new ExchangePriceLabel(position, text3, color, highlight));
						}
					}
				}
			}
		}
	}

	private bool TryGetVisibleChildren(nint address, out nint[] children)
	{
		return TryGetChildren(address, requireVisible: true, out children);
	}

	private bool TryGetChildren(nint address, bool requireVisible, out nint[] children)
	{
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		children = Array.Empty<nint>();
		if (address == IntPtr.Zero || readUiOffsetMethod == null || readStdVectorMethod == null || !(readUiOffsetMethod.Invoke(handleObj, new object[1] { address }) is UiElementBaseOffset val) || (requireVisible && !UiElementBaseFuncs.IsVisibleChecker(val.Flags)))
		{
			return false;
		}
		children = (readStdVectorMethod.Invoke(handleObj, new object[1] { val.ChildrensPtr }) as nint[]) ?? Array.Empty<nint>();
		return true;
	}

	private nint ResolveUiPath(nint root, IReadOnlyList<int> path)
	{
		nint num = root;
		foreach (int item in path)
		{
			if (!TryGetChildren(num, requireVisible: false, out nint[] children) || item < 0 || item >= children.Length)
			{
				return IntPtr.Zero;
			}
			num = children[item];
		}
		return num;
	}

	private static bool TryParseOwnedAmount(string text, out long amount)
	{
		amount = 0L;
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		string text2 = Regex.Replace(text, "[^0-9]", string.Empty);
		if (text2.Length > 0)
		{
			return long.TryParse(text2, NumberStyles.None, CultureInfo.InvariantCulture, out amount);
		}
		return false;
	}

	private bool TryPriceNamedStack(string itemName, long amount, out string text, out uint color, out bool highlight)
	{
		text = string.Empty;
		color = 0u;
		highlight = false;
		PoeNinjaPrice price = PoeNinjaPriceFetcher.GetPrice(itemName);
		if (price == null)
		{
			return false;
		}
		PoeNinjaPrice price2 = new PoeNinjaPrice
		{
			PriceChaos = price.PriceChaos * (double)amount
		};
		double item = PoeNinjaPriceFetcher.GetDisplayPrice(price2, 1).Value;
		if (item < (double)base.Settings.MinValueEx)
		{
			return false;
		}
		(double Value, string Currency) displayPrice = PoeNinjaPriceFetcher.GetDisplayPrice(price2, base.Settings.DisplayCurrency);
		double item2 = displayPrice.Value;
		string item3 = displayPrice.Currency;
		text = FormatValue(item2, item3);
		highlight = item >= (double)base.Settings.HighlightMinEx;
		color = ImGui.ColorConvertFloat4ToU32(highlight ? base.Settings.HighlightColor : base.Settings.TextColor);
		return true;
	}

	private void DrawItemSlotValues()
	{
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (((RemoteObjectBase)gameUi).Address == IntPtr.Zero || !EnsureReflection())
		{
			return;
		}
		bool num = base.Settings.ShowStashOverlay || base.Settings.ShowSlotDebugInfo;
		bool flag = base.Settings.ShowInventoryOverlay || base.Settings.ShowSlotDebugInfo;
		bool flag2 = base.Settings.ShowRitualOverlay || base.Settings.ShowSlotDebugInfo;
		nint num2 = ((num && gameUi.LeftPanel.IsVisible) ? ((RemoteObjectBase)gameUi.LeftPanel).Address : IntPtr.Zero);
		nint num3 = ((flag && gameUi.RightPanel.IsVisible) ? ((RemoteObjectBase)gameUi.RightPanel).Address : IntPtr.Zero);
		nint num4 = (flag2 ? ResolveVisibleRitualRewardGrid(((RemoteObjectBase)gameUi).Address) : IntPtr.Zero);
		if (num2 != cachedLeftPanelAddress || num3 != cachedRightPanelAddress || num4 != cachedRitualGridAddress)
		{
			cachedLeftPanelAddress = num2;
			cachedRightPanelAddress = num3;
			cachedRitualGridAddress = num4;
			nextSlotScanUtc = DateTime.MinValue;
		}
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow >= nextSlotScanUtc)
		{
			nextSlotScanUtc = utcNow.AddMilliseconds(Math.Clamp(base.Settings.SlotRescanIntervalMs, 100, 2000));
			if (num2 != IntPtr.Zero)
			{
				cachedLeftSlots = ScanItemSlots(num2, gameUi.LeftPanel.Position, gameUi.LeftPanel.Size, out leftSlotReport);
			}
			else
			{
				cachedLeftSlots.Clear();
				leftSlotReport = new SlotScanReport(IntPtr.Zero);
			}
			if (num3 != IntPtr.Zero)
			{
				cachedRightSlots = ScanItemSlots(num3, gameUi.RightPanel.Position, gameUi.RightPanel.Size, out rightSlotReport);
			}
			else
			{
				cachedRightSlots.Clear();
				rightSlotReport = new SlotScanReport(IntPtr.Zero);
			}
			Vector2 panelPosition = default;
			Vector2 panelSize = default;
			if (num4 != IntPtr.Zero && PluginUiElementReflection.TryGetAbsoluteRect(num4, out panelPosition, out panelSize))
			{
				cachedRitualSlots = ScanItemSlots(num4, panelPosition, panelSize, out ritualSlotReport);
			}
			else
			{
				cachedRitualSlots.Clear();
				ritualSlotReport = new SlotScanReport(IntPtr.Zero);
			}
		}
		ScrollFrameState scrollFrameState = GetScrollFrameState(cachedLeftSlots);
		ScrollFrameState scrollFrameState2 = GetScrollFrameState(cachedRightSlots);
		ScrollFrameState scrollFrameState3 = GetScrollFrameState(cachedRitualSlots);
		bool hidePrices = base.Settings.HideSlotPricesOnHover && (IsAnySlotHovered(cachedLeftSlots, scrollFrameState) || IsAnySlotHovered(cachedRightSlots, scrollFrameState2) || IsAnySlotHovered(cachedRitualSlots, scrollFrameState3));
		DrawItemSlots(cachedLeftSlots, base.Settings.ShowStashOverlay, hidePrices, scrollFrameState);
		DrawItemSlots(cachedRightSlots, base.Settings.ShowInventoryOverlay, hidePrices, scrollFrameState2);
		DrawItemSlots(cachedRitualSlots, base.Settings.ShowRitualOverlay, hidePrices, scrollFrameState3);
		if (base.Settings.ShowSlotDebugInfo)
		{
			DrawSlotDiagnosticsWindow();
		}
	}

	private nint ResolveVisibleRitualRewardGrid(nint gameUiAddress)
	{
		nint num = ResolveUiPath(gameUiAddress, RitualRewardGridPath);
		bool flag = !TryGetVisibleChildren(num, out nint[] children);
		if (!flag)
		{
			int num2 = children.Length;
			bool flag2 = ((num2 < 1 || num2 > 32) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return IntPtr.Zero;
		}
		nint[] array = children;
		string text = default;
		string text2 = default;
		foreach (nint num3 in array)
		{
			if (readIntPtrMethod?.Invoke(handleObj, new object[1] { num3 + 1248 }) is nint num4 && num4 != IntPtr.Zero && PluginUiElementReflection.TryValidateItemAddress(num4, out text, out text2))
			{
				return num;
			}
		}
		return IntPtr.Zero;
	}

	private List<SlotInfo> ScanItemSlots(nint panelAddress, Vector2 panelPosition, Vector2 panelSize, out SlotScanReport report)
	{
		//IL_00ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0121: Unknown result type (might be due to invalid IL or missing references)
		report = new SlotScanReport(panelAddress);
		Dictionary<nint, List<SlotElementCandidate>> dictionary = new Dictionary<nint, List<SlotElementCandidate>>();
		if (panelAddress == IntPtr.Zero || readUiOffsetMethod == null || readStdVectorMethod == null || readIntPtrMethod == null)
		{
			return new List<SlotInfo>();
		}
		Queue<(nint, nint, ScrollBinding)> queue = new Queue<(nint, nint, ScrollBinding)>();
		HashSet<nint> hashSet = new HashSet<nint>();
		queue.Enqueue((panelAddress, IntPtr.Zero, default));
		while (queue.Count > 0 && hashSet.Count < 5000)
		{
			var (num, parentAddress, scrollBinding) = queue.Dequeue();
			if (num == IntPtr.Zero || !hashSet.Add(num))
			{
				continue;
			}
			report.VisitedElements++;
			if (!(readUiOffsetMethod.Invoke(handleObj, new object[1] { num }) is UiElementBaseOffset val) || !UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				continue;
			}
			if (readStdVectorMethod.Invoke(handleObj, new object[1] { val.ChildrensPtr }) is nint[] array)
			{
				bool flag = TryGetScrollContainer(array, out var itemsAddress, out var scroll);
				if (flag)
				{
					report.ScrollContainers++;
					report.ScrollOffsetY = scroll.ScanOffsetY;
				}
				nint[] array2 = array;
				foreach (nint num2 in array2)
				{
					if (flag && num2 == itemsAddress)
					{
						queue.Enqueue((num2, num, scroll));
					}
					else
					{
						queue.Enqueue((num2, num, scrollBinding));
					}
				}
			}
			nint num3 = ((readIntPtrMethod.Invoke(handleObj, new object[1] { num + 1248 }) is nint num4) ? num4 : IntPtr.Zero);
			if (num3 != IntPtr.Zero)
			{
				report.NonZeroPointers++;
				if (!dictionary.TryGetValue(num3, out var value))
				{
					value = (dictionary[num3] = new List<SlotElementCandidate>());
				}
				value.Add(new SlotElementCandidate(num, parentAddress, scrollBinding));
			}
		}
		report.UniquePointers = dictionary.Count;
		Vector2 vector = panelPosition + panelSize;
		List<SlotInfo> list2 = new List<SlotInfo>();
		string text = default;
		string reason = default;
		foreach (var (num6, list4) in dictionary)
		{
			bool flag2 = false;
			Vector2 position = Vector2.Zero;
			Vector2 size = Vector2.Zero;
			ScrollBinding scroll2 = default;
			nint elementAddress = list4[0].ElementAddress;
			foreach (SlotElementCandidate item in list4)
			{
				if (TryGetSlotRect(item, out var position2, out var size2))
				{
					Vector2 vector2 = position2 + size2 * 0.5f;
					if (!(vector2.X < panelPosition.X) && !(vector2.X > vector.X) && (item.Scroll.IsActive || (!(vector2.Y < panelPosition.Y) && !(vector2.Y > vector.Y))))
					{
						elementAddress = item.ElementAddress;
						position = position2;
						size = size2;
						scroll2 = item.Scroll;
						flag2 = true;
						break;
					}
				}
			}
			if (!flag2)
			{
				continue;
			}
			if (!PluginUiElementReflection.TryValidateItemAddress(num6, out text, out reason))
			{
				report.AddRejected(elementAddress, num6, reason);
				continue;
			}
			Item val2 = ReadFreshItem(num6);
			if (val2 == null || string.IsNullOrEmpty(((Entity)val2).Path) || !((Entity)val2).Path.StartsWith("Metadata/Items", StringComparison.OrdinalIgnoreCase))
			{
				report.AddRejected(elementAddress, num6, "item changed after validation");
				continue;
			}
			report.ValidItems++;
			if (TryPriceItem(val2, out double valueEx, out string label, includeUniqueName: false) && !(valueEx < (double)base.Settings.MinValueEx))
			{
				report.PricedCandidates++;
				list2.Add(new SlotInfo(num6, position, size, label, scroll2));
			}
		}
		report.VisibleSlots = list2.Count;
		return list2;
	}

	private bool TryGetScrollContainer(nint[] children, out nint itemsAddress, out ScrollBinding scroll)
	{
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		itemsAddress = IntPtr.Zero;
		scroll = default;
		if (children.Length <= 2 || children[1] == IntPtr.Zero || children[2] == IntPtr.Zero || readUiOffsetMethod == null || readStdVectorMethod == null)
		{
			return false;
		}
		nint num = children[1];
		nint num2 = children[2];
		if (!(readUiOffsetMethod.Invoke(handleObj, new object[1] { num2 }) is UiElementBaseOffset val) || !UiElementBaseFuncs.IsVisibleChecker(val.Flags) || !(readStdVectorMethod.Invoke(handleObj, new object[1] { val.ChildrensPtr }) is nint[] array) || array.Length == 0 || array[0] == IntPtr.Zero)
		{
			return false;
		}
		nint num3 = array[0];
		Vector2 vector = default;
		Vector2 vector2 = default;
		Vector2 vector3 = default;
		Vector2 vector4 = default;
		Vector2 vector5 = default;
		Vector2 vector6 = default;
		if (!PluginUiElementReflection.TryGetAbsoluteRect(num, out vector, out vector2) || !PluginUiElementReflection.TryGetAbsoluteRect(num2, out vector3, out vector4) || !PluginUiElementReflection.TryGetAbsoluteRect(num3, out vector5, out vector6))
		{
			return false;
		}
		if (vector4.X < 4f || vector4.X > 64f || vector4.Y < 40f || vector6.X < 2f || vector6.X > vector4.X * 1.5f || vector6.Y < 8f || vector6.Y >= vector4.Y || vector2.Y <= vector4.Y + 1f || vector3.X < vector.X || vector5.Y < vector3.Y - 2f || vector5.Y + vector6.Y > vector3.Y + vector4.Y + 2f)
		{
			return false;
		}
		float num4 = vector4.Y - vector6.Y;
		float num5 = vector2.Y - vector4.Y;
		if (num4 <= 0f || num5 <= 0f)
		{
			return false;
		}
		float num6 = Math.Clamp((vector5.Y - vector3.Y) / num4, 0f, 1f);
		itemsAddress = num;
		scroll = new ScrollBinding(num2, num3, vector2.Y, num6 * num5, vector3.Y, vector3.Y + vector4.Y);
		if (float.IsFinite(scroll.ScanOffsetY))
		{
			return scroll.ClipBottom > scroll.ClipTop;
		}
		return false;
	}

	private static bool TryGetSlotRect(SlotElementCandidate candidate, out Vector2 position, out Vector2 size)
	{
		if (!PluginUiElementReflection.TryGetAbsoluteRect(candidate.ElementAddress, out position, out size))
		{
			return false;
		}
		Vector2 vector = default;
		Vector2 vector2 = default;
		if (candidate.ParentAddress != IntPtr.Zero && PluginUiElementReflection.TryGetAbsoluteRect(candidate.ParentAddress, out vector, out vector2) && vector2.X >= 20f && vector2.Y >= 20f && ((vector2.X <= 160f && vector2.Y <= 256f) || (vector2.X <= 256f && vector2.Y <= 160f)))
		{
			position = vector;
			size = vector2;
		}
		position.Y -= candidate.Scroll.ScanOffsetY;
		return true;
	}

	private static bool IsAnySlotHovered(IReadOnlyList<SlotInfo> slots, ScrollFrameState scroll)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		ImGuiIOPtr iO = ImGui.GetIO();
		Vector2 mousePos = iO.MousePos;
		foreach (SlotInfo slot in slots)
		{
			Vector2 liveSlotPosition = GetLiveSlotPosition(slot, scroll);
			float num = liveSlotPosition.Y + slot.Size.Y * 0.5f;
			if (!(num < scroll.ClipTop) && !(num > scroll.ClipBottom) && mousePos.X >= liveSlotPosition.X && mousePos.X <= liveSlotPosition.X + slot.Size.X && mousePos.Y >= liveSlotPosition.Y && mousePos.Y <= liveSlotPosition.Y + slot.Size.Y)
			{
				return true;
			}
		}
		return false;
	}

	private static ScrollFrameState GetScrollFrameState(IReadOnlyList<SlotInfo> slots)
	{
		Vector2 vector = default;
		Vector2 vector2 = default;
		Vector2 vector3 = default;
		Vector2 vector4 = default;
		foreach (SlotInfo slot in slots)
		{
			ScrollBinding scroll = slot.Scroll;
			if (scroll.IsActive)
			{
				if (!PluginUiElementReflection.TryGetAbsoluteRect(scroll.HolderAddress, out vector, out vector2) || !PluginUiElementReflection.TryGetAbsoluteRect(scroll.ThumbAddress, out vector3, out vector4))
				{
					return new ScrollFrameState(scroll.HolderAddress, 0f, scroll.ClipTop, scroll.ClipBottom);
				}
				float num = vector2.Y - vector4.Y;
				float num2 = scroll.ContentHeight - vector2.Y;
				if (num <= 0f || num2 <= 0f)
				{
					return new ScrollFrameState(scroll.HolderAddress, 0f, vector.Y, vector.Y + vector2.Y);
				}
				float num3 = Math.Clamp((vector3.Y - vector.Y) / num, 0f, 1f) * num2;
				return new ScrollFrameState(scroll.HolderAddress, num3 - scroll.ScanOffsetY, vector.Y, vector.Y + vector2.Y);
			}
		}
		return ScrollFrameState.None;
	}

	private static Vector2 GetLiveSlotPosition(SlotInfo slot, ScrollFrameState scroll)
	{
		if (!slot.Scroll.IsActive || slot.Scroll.HolderAddress != scroll.HolderAddress)
		{
			return slot.Position;
		}
		return slot.Position - new Vector2(0f, scroll.OffsetDeltaY);
	}

	private void DrawSlotDiagnosticsWindow()
	{
		ImGui.SetNextWindowSize(new Vector2(720f, 420f), (ImGuiCond)4);
		if (ImGui.Begin(base.PluginText.Title("diagnostics.slots.window_title", "LootValue Slot Diagnostics", "LootValueSlotDiagnostics"), ref base.Settings.ShowSlotDebugInfo))
		{
			DrawSlotScanReport(base.PluginText.T("diagnostics.slots.left_panel", "Left panel (stash)"), leftSlotReport);
			ImGui.Separator();
			DrawSlotScanReport(base.PluginText.T("diagnostics.slots.right_panel", "Right panel (inventory)"), rightSlotReport);
			ImGui.Separator();
			DrawSlotScanReport(base.PluginText.T("diagnostics.slots.ritual_rewards", "Ritual rewards"), ritualSlotReport);
		}
		ImGui.End();
	}

	private void DrawSlotScanReport(string label, SlotScanReport report)
	{
		ImGui.TextUnformatted($"{label}: 0x{((IntPtr)report.PanelAddress).ToInt64():X}");
		ImGui.TextUnformatted(base.PluginText.F("diagnostics.slots.summary", "UI elements={0}  non-zero +0x{1:X}={2}  unique pointers={3}  valid items={4}  priced={5}  visible={6}  scroll views={7}  scroll Y={8:0.0}", new object[9] { report.VisitedElements, 1248, report.NonZeroPointers, report.UniquePointers, report.ValidItems, report.PricedCandidates, report.VisibleSlots, report.ScrollContainers, report.ScrollOffsetY }));
		ImGui.TextUnformatted(base.PluginText.F("diagnostics.slots.rejected", "Rejected candidates={0} (showing up to {1})", new object[2] { report.RejectedCandidates, 8 }));
		foreach (string rejectedSample in report.RejectedSamples)
		{
			ImGui.TextUnformatted(rejectedSample);
		}
	}

	private void DrawItemSlots(IReadOnlyList<SlotInfo> slots, bool drawPrices, bool hidePrices, ScrollFrameState scroll)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_01aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d5: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float num = ImGui.GetFontSize() * base.Settings.SlotFontScale;
		uint num2 = ImGui.ColorConvertFloat4ToU32(base.Settings.TextColor);
		foreach (SlotInfo slot in slots)
		{
			Vector2 liveSlotPosition = GetLiveSlotPosition(slot, scroll);
			float num3 = liveSlotPosition.Y + slot.Size.Y * 0.5f;
			if (!(num3 < scroll.ClipTop) && !(num3 > scroll.ClipBottom))
			{
				if (base.Settings.ShowSlotDebugInfo)
				{
					backgroundDrawList.AddRect(liveSlotPosition, liveSlotPosition + slot.Size, 4294902015u, 0f, (ImDrawFlags)0, 2f);
					backgroundDrawList.AddText(font, num, liveSlotPosition, uint.MaxValue, $"E: {((IntPtr)slot.ItemAddress).ToInt64():X}");
				}
				if (!(!drawPrices | hidePrices))
				{
					float num4 = ImGui.CalcTextSize(slot.ValueText).X * base.Settings.SlotFontScale;
					Vector2 vector = new Vector2(liveSlotPosition.X + base.Settings.SlotOffsetX, liveSlotPosition.Y + slot.Size.Y - num + base.Settings.SlotOffsetY);
					backgroundDrawList.AddRectFilled(vector - new Vector2(3f, 1f), vector + new Vector2(num4 + 3f, num + 1f), 2952790016u, 3f);
					backgroundDrawList.AddText(font, num, vector + new Vector2(1f, 1f), 3422552064u, slot.ValueText);
					backgroundDrawList.AddText(font, num, vector, num2, slot.ValueText);
				}
			}
		}
	}

	private static string FormatValue(double value, string currency)
	{
		if (!(currency == "divine"))
		{
			if (currency == "chaos")
			{
				return value.ToString("0.#", CultureInfo.InvariantCulture) + " c";
			}
			return value.ToString("0.#", CultureInfo.InvariantCulture) + " ex";
		}
		return value.ToString("0.00", CultureInfo.InvariantCulture) + " div";
	}

	private static Vector2 Track<TKey>(Dictionary<TKey, Tracked> dict, TKey key, Vector2 measure, int rate) where TKey : notnull
	{
		float num = Math.Clamp((float)rate / 1000f, 0.01f, 1f);
		float num2 = num * num / (2f - num);
		if (dict.TryGetValue(key, out var value))
		{
			Vector2 vector = value.Pos + value.Vel;
			Vector2 vector2 = measure - vector;
			if (vector2.LengthSquared() <= 22500f)
			{
				Vector2 vector3 = vector + vector2 * num;
				Vector2 vel = value.Vel + vector2 * num2;
				dict[key] = new Tracked(vector3, vel);
				return vector3;
			}
		}
		dict[key] = new Tracked(measure, Vector2.Zero);
		return measure;
	}

	private void RunDiagnostics()
	{
		//IL_02bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c2: Invalid comparison between Unknown and I4
		//IL_00fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_0203: Unknown result type (might be due to invalid IL or missing references)
		//IL_0195: Unknown result type (might be due to invalid IL or missing references)
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow < nextDiagUtc)
		{
			return;
		}
		nextDiagUtc = utcNow.AddMilliseconds(500.0);
		diagSamples.Clear();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		WorldItem val = default;
		Mods val3 = default;
		Base val4 = default;
		RenderItem val5 = default;
		foreach (Entity value4 in Core.States.InGameStateObject.CurrentAreaInstance.AwakeEntities.Values)
		{
			num++;
			string obj = value4.Path ?? string.Empty;
			if (obj.Contains("WorldItem", StringComparison.Ordinal))
			{
				num2++;
			}
			if (obj.StartsWith("Metadata/Items", StringComparison.Ordinal))
			{
				num3++;
			}
			if (!value4.TryGetComponent<WorldItem>(out val, true) || val.ItemEntityAddress == IntPtr.Zero)
			{
				continue;
			}
			num4++;
			Item val2 = ReadFreshItem(val.ItemEntityAddress);
			if (val2 == null)
			{
				continue;
			}
			num5++;
			Rarity value = (Rarity)(((Entity)val2).TryGetComponent<Mods>(out val3, true) ? ((int)val3.Rarity) : 0);
			string value2 = (((Entity)val2).TryGetComponent<Base>(out val4, true) ? val4.BaseItemName : string.Empty);
			string value3 = (((Entity)val2).TryGetComponent<RenderItem>(out val5, true) ? ExtractArtBasename(val5.ResourcePath) : string.Empty);
			bool flag = TryPriceItem(val2, out double valueEx, out string label);
			if (flag)
			{
				num6++;
				if (valueEx < (double)base.Settings.MinValueEx)
				{
					num7++;
				}
			}
			if (diagSamples.Count < 20)
			{
				diagSamples.Add(flag ? $"{value} {value2} [art={value3}] -> {label} ({valueEx:0.##} ex)" : $"{value} {value2} [art={value3}] -> {base.PluginText.T("diagnostics.no_price", "NO PRICE")}");
			}
		}
		diagSummary = base.PluginText.F("diagnostics.summary.ingame", "InGame={0}  PanelOpen={1}", new object[2]
		{
			(int)Core.States.GameCurrentState == 4,
			Core.States.InGameStateObject.GameUi.IsAnyLargePanelOpen
		}) + "\n" + base.PluginText.F("diagnostics.summary.awake_entities", "AwakeEntities={0}", new object[1] { num }) + "\n" + base.PluginText.F("diagnostics.summary.paths", "path contains 'WorldItem'={0}    path starts 'Metadata/Items'={1}", new object[2] { num2, num3 }) + "\n" + base.PluginText.F("diagnostics.summary.components", "WorldItem component (inner!=0)={0}    inner item read OK={1}", new object[2] { num4, num5 }) + "\n" + base.PluginText.F("diagnostics.summary.pricing", "priced={0}    belowFloor(<{1}ex)={2}    would draw={3}", new object[4]
		{
			num6,
			base.Settings.MinValueEx,
			num7,
			num6 - num7
		}) + "\n" + base.PluginText.F("diagnostics.summary.price_db", "priceDB items={0}  fetching={1}", new object[2]
		{
			PoeNinjaPriceFetcher.LoadedItemCount,
			PoeNinjaPriceFetcher.IsFetching
		});
	}

	private void DrawDiagnosticsWindow()
	{
		ImGui.SetNextWindowSize(new Vector2(580f, 440f), (ImGuiCond)4);
		if (ImGui.Begin(base.PluginText.Title("diagnostics.window_title", "LootValue Diagnostics", "LootValueDiagnostics"), ref base.Settings.DiagnosticsMode))
		{
			ImGui.TextUnformatted(diagSummary);
			ImGui.Separator();
			ImGui.TextUnformatted(base.PluginText.F("diagnostics.samples", "Samples ({0}):", new object[1] { diagSamples.Count }));
			foreach (string diagSample in diagSamples)
			{
				ImGui.TextUnformatted(diagSample);
			}
		}
		ImGui.End();
	}

	private bool TryPriceItem(Item item, out double valueEx, out string label, bool includeUniqueName = true)
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Invalid comparison between Unknown and I4
		//IL_01b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b2: Invalid comparison between Unknown and I4
		valueEx = 0.0;
		label = string.Empty;
		Rarity val = (Rarity)0;
		Mods val2 = default;
		if (((Entity)item).TryGetComponent<Mods>(out val2, true))
		{
			val = val2.Rarity;
		}
		Base val3 = default;
		string obj = string.Empty;
		string baseInternal = string.Empty;
		if (((Entity)item).TryGetComponent<Base>(out val3, true))
		{
			obj = val3.BaseItemName?.Trim() ?? string.Empty;
			baseInternal = val3.InternalName?.Trim() ?? string.Empty;
		}
		RenderItem val4 = default;
		string text = (((Entity)item).TryGetComponent<RenderItem>(out val4, true) ? ExtractArtBasename(val4.ResourcePath) : string.Empty);
		string text2 = ((Entity)item).Path ?? string.Empty;
		string internalPathBasename = (text2.Contains('/') ? text2.Substring(text2.LastIndexOf('/') + 1) : text2);
		string text3 = ResolveLootLookupName(val, text2, internalPathBasename, obj, baseInternal, text);
		if (string.IsNullOrWhiteSpace(text3) && string.IsNullOrWhiteSpace(internalPathBasename) && string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		List<string> modLines = ItemModHelper.GetModLines(item);
		PoeNinjaPrice price = PoeNinjaPriceFetcher.GetPrice(text3, modLines, internalPathBasename, text2, null, text);
		if (price == null)
		{
			return false;
		}
		Stack val5 = default;
		int num = ((!((Entity)item).TryGetComponent<Stack>(out val5, true) || val5.Count <= 1) ? 1 : val5.Count);
		double priceChaos = price.PriceChaos * (double)num;
		PoeNinjaPrice price2 = new PoeNinjaPrice
		{
			PriceChaos = priceChaos
		};
		(double Value, string Currency) displayPrice = PoeNinjaPriceFetcher.GetDisplayPrice(price2, base.Settings.DisplayCurrency);
		double item2 = displayPrice.Value;
		string item3 = displayPrice.Currency;
		double item4 = PoeNinjaPriceFetcher.GetDisplayPrice(price2, 1).Value;
		valueEx = item4;
		string text4 = FormatValue(item2, item3);
		string text5 = ((includeUniqueName && (int)val == 3 && base.Settings.RevealUnidentifiedUniques) ? (text3 + " — ") : string.Empty);
		label = text5 + text4;
		return true;
	}

	internal static string ResolveLootLookupName(Rarity rarity, string fullPath, string internalPathBasename, string baseItemName, string baseInternalName, string artBasename)
	{
		if ((int)rarity == 3 && !string.IsNullOrEmpty(artBasename))
		{
			foreach (string item in ArtKeyVariants(artBasename))
			{
				if (PoeNinjaPriceFetcher.TryResolveDisplayName(item, out string displayName) && !PoeNinjaPriceFetcher.IsGenericLookupName(displayName))
				{
					return displayName;
				}
				if (PoeNinjaPriceFetcher.HasPriceDataForName(item))
				{
					return item;
				}
			}
		}
		if (!string.IsNullOrWhiteSpace(fullPath) && PoeNinjaPriceFetcher.TryResolveMetadataName(fullPath, out string metaDisplay) && !PoeNinjaPriceFetcher.IsGenericLookupName(metaDisplay))
		{
			return metaDisplay;
		}
		if (!string.IsNullOrWhiteSpace(internalPathBasename) && PoeNinjaPriceFetcher.TryResolveMetadataName(internalPathBasename, out string metaBase) && !PoeNinjaPriceFetcher.IsGenericLookupName(metaBase))
		{
			return metaBase;
		}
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
		if (!string.IsNullOrWhiteSpace(artBasename))
		{
			foreach (string item2 in ArtKeyVariants(artBasename))
			{
				if (PoeNinjaPriceFetcher.TryResolveDisplayName(item2, out string artDisplay) && !PoeNinjaPriceFetcher.IsGenericLookupName(artDisplay))
				{
					return artDisplay;
				}
			}
		}
		return !string.IsNullOrWhiteSpace(internalPathBasename) ? internalPathBasename : baseItemName;
	}

	private static Item? ReadFreshItem(nint itemAddress)
	{
		if (itemAddress == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			object? obj = Activator.CreateInstance(typeof(Item), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[1] { itemAddress }, null);
			return (Item?)((obj is Item) ? obj : null);
		}
		catch
		{
			return null;
		}
	}

	private static string ExtractArtBasename(string? artPath)
	{
		if (string.IsNullOrWhiteSpace(artPath))
		{
			return string.Empty;
		}
		int num = artPath.LastIndexOfAny(new char[2] { '/', '\\' });
		string text = ((num >= 0 && num < artPath.Length - 1) ? artPath.Substring(num + 1) : artPath);
		int num2 = text.LastIndexOf('.');
		if (num2 <= 0)
		{
			return text;
		}
		return text.Substring(0, num2);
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
}
