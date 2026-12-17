using System;
using System.Numerics;
using GameHelper.Plugin;

namespace Hiveblood;

public sealed class HivebloodSettings : IPSettings
{
	public const long HivebloodCap = 100000L;

	public bool ShowOnlyWithInventory = true;

	public bool ShowAlways;

	public HivebloodOverlayAnchor OverlayAnchor = HivebloodOverlayAnchor.InventoryBottomNearGold;

	public Vector2 OverlayOffset = new Vector2(8f, -4f);

	public Vector2 OverlayScreenPosition = new Vector2(40f, 120f);

	public float OverlayFontScale = 1.05f;

	public Vector4 TextColor = new Vector4(0.78f, 0.45f, 0.95f, 1f);

	public Vector4 ShadowColor = new Vector4(0f, 0f, 0f, 0.85f);

	public bool WarnNearCap = true;

	public int WarnThreshold = 95000;

	public bool ShowSessionGains = true;

	public bool DebugStatusLine;

	public bool ShowPositionDummy;

	public int ScanIntervalMs = 300;

	public long EstimatedAmount;

	public bool HasSyncedOnce;

	public DateTime LastTreeSyncUtc = DateTime.MinValue;

	public long SessionGainSinceSync;
}
