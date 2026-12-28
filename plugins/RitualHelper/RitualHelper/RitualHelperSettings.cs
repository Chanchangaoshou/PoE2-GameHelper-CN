using System.Collections.Generic;
using System.Numerics;
using GameHelper.Plugin;

namespace RitualHelper;

public sealed class RitualHelperSettings : IPSettings
{
	public int PriceSource = 1;

	public string League = "Conquerors of Wraeclast";

	public int RefreshIntervalMin = 5;

	public int DisplayCurrency = 1;

	public bool ShowOverlay = true;

	public bool PlayValueAlert = true;

	public float AlertMinDivine = 1f;

	public int AlertSound = 1;

	public float AlertVolume = 0.85f;

	public bool PlayDeferAlert = true;

	public string CustomSoundPath = string.Empty;

	public bool DebugMode;

	public bool DiagnosePricing;

	public bool ForceBfsFallback;

	public float PriceFontScale = 1.025f;

	public float PriceOffsetX = 5f;

	public float PriceOffsetY = -5f;

	public Vector4 PriceTextColor = new Vector4(1f, 235f / 255f, 140f / 255f, 1f);

	public float MinDisplayExalted = 0f;

	public bool HighlightDefer = true;

	public List<string> DeferNames = new List<string>();

	public float DeferMinValue = 0f;

	public int DeferMinUnit = 0;

	public Vector4 DeferFrameColor = new Vector4(1f, 0.25f, 0.25f, 1f);

	public bool ShowDeferCount = true;
}
