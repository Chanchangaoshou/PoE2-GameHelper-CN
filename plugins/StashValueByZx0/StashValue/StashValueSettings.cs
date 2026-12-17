using System.Numerics;
using GameHelper.Plugin;

namespace StashValue;

public sealed class StashValueSettings : IPSettings
{
	public bool ShowOverlay = true;

	public bool ShowInventoryOverlay;

	public bool ShowDebugInfo;

	public float MinValueEx;

	public bool HidePriceOnHover = true;

	public int PriceSource = 1;

	public string League = "Conquerors of Wraeclast";

	public int RefreshIntervalMin = 5;

	public int DisplayCurrency = 1;

	public float PriceFontScale = 1f;

	public float PriceOffsetX = 5f;

	public float PriceOffsetY = -5f;

	public Vector4 TextColor = new Vector4(1f, 235f / 255f, 140f / 255f, 1f);
}
