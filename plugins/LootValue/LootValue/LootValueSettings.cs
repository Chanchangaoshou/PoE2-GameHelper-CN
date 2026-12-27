using System.Numerics;
using GameHelper.Plugin;

namespace LootValue;

public sealed class LootValueSettings : IPSettings
{
	public bool ShowOverlay = true;

	public bool ShowStashOverlay = true;

	public bool ShowStashTabTotal = true;

	public float MinStashTotalEx = 0f;

	public bool CompactValues = true;

	public bool ShowInventoryOverlay;

	public bool ShowRitualOverlay = true;

	public bool ShowWarSpoilsOverlay = true;

	public bool ShowShopOverlay = true;

	public bool ShowCurrencyExchangeOverlay = true;

	public bool HideWhenGameInBackground = true;

	public bool HideSlotPricesOnHover = true;

	public bool ShowSlotDebugInfo;

	public bool AnchorToLootTags = true;

	public int PriceSource = 1;

	internal const string DefaultLeague = "Conquerors of Wraeclast";

	public string League = "Conquerors of Wraeclast";

	public int? LeagueMigrationVersion;

	public int RefreshIntervalMin = 5;

	public int DisplayCurrency = 1;

	public float MinValueEx = 1f;

	public float HighlightMinEx = 10f;

	public bool RevealUnidentifiedUniques = true;

	public bool DiagnosticsMode;

	public float FontSize = 16f;

	public float HighlightFontSize = 22f;

	public bool HighlightBold = true;

	public float OffsetY = -10f;

	public float SlotFontScale = 1f;

	public float SlotOffsetX = 5f;

	public float SlotOffsetY = -5f;

	public bool InterpolatePosition = true;

	public int InterpolationRate = 110;

	public int RescanIntervalMs = 200;

	public int SlotRescanIntervalMs = 750;

	public Vector4 TextColor = new Vector4(1f, 235f / 255f, 140f / 255f, 1f);

	public Vector4 HighlightColor = new Vector4(0.4f, 1f, 0.4f, 1f);
}
