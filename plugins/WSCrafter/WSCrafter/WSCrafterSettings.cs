using System.Numerics;
using ClickableTransparentOverlay.Win32;
using GameHelper.Plugin;

namespace WSCrafter;

public sealed class WSCrafterSettings : IPSettings
{
	public bool EnableOverlay = true;

	public bool ShowInventoryHighlights = true;

	public bool ShowCurrencyHighlights = true;

	public bool ShowDebugInfo;

	public bool ApplyAlchemyToNormalMaps = true;

	public bool ApplyExaltedToRareMaps = true;

	public bool ApplyVaalAsFinalStep = true;

	public int TargetExplicitMods = 6;

	public float AutomationStartDelaySeconds = 2f;

	public int AutomationClickDelayMs = 120;

	public int AutomationStepDelayMs = 450;

	public int AutomationItemUpdateTimeoutMs = 2500;

	public VK AutomationAbortKey = (VK)119;

	public bool[] SelectedInventorySlots = CreateDefaultSelection();

	public Vector4 SelectedSlotColor = new Vector4(0.15f, 0.65f, 0.2f, 0.85f);

	public Vector4 MissingMapColor = new Vector4(0.75f, 0.2f, 0.2f, 0.85f);

	public Vector4 PendingCraftColor = new Vector4(0.95f, 0.7f, 0.15f, 0.9f);

	public Vector4 ReadyMapColor = new Vector4(0.2f, 0.85f, 0.75f, 0.9f);

	public Vector4 CurrencyColor = new Vector4(0.45f, 0.65f, 1f, 0.95f);

	public float BorderThickness = 3f;

	private static bool[] CreateDefaultSelection()
	{
		bool[] array = new bool[60];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = true;
		}
		return array;
	}

	public WSCrafterSettings()
	{
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
	}
}
