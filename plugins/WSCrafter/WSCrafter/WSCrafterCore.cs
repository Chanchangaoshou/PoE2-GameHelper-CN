using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ClickableTransparentOverlay.Win32;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.Utils;
using GameOffsets.Natives;
using GameOffsets.Objects.Components;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Newtonsoft.Json;

namespace WSCrafter;

public sealed class WSCrafterCore : PCore<WSCrafterSettings>
{
	private enum CurrencyKind
	{
		Alchemy,
		Exalted,
		Vaal
	}

	private enum CraftingState
	{
		Ready,
		NeedsAlchemy,
		NeedsExalted,
		NeedsVaal,
		MissingCurrency
	}

	private enum AutomationPhase
	{
		Idle,
		PrepareStep,
		RightClickCurrency,
		LeftClickWaystone,
		WaitForItemUpdate
	}

	private sealed record CraftingSlot(SlotInfo Slot, string Name, Rarity Rarity, int ExplicitMods, CraftingState State, string NextStep, CurrencyKind? NeededCurrency)
	{
		[CompilerGenerated]
		public void Deconstruct(out SlotInfo Slot, out string Name, out Rarity Rarity, out int ExplicitMods, out CraftingState State, out string NextStep, out CurrencyKind? NeededCurrency)
		{
			//IL_0012: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Expected I4, but got Unknown
			Slot = this.Slot;
			Name = this.Name;
			Rarity = (Rarity)(int)this.Rarity;
			ExplicitMods = this.ExplicitMods;
			State = this.State;
			NextStep = this.NextStep;
			NeededCurrency = this.NeededCurrency;
		}
	}

	private sealed record CurrencyDebugInfo(string Kind, bool IsTargetMatch, string Name, string Path, SlotInfo Slot);

	private sealed record SlotInfo(nint UiElement, nint ItemPointer, Vector2 Pos, Vector2 Size, Item Item, int Index)
	{
		public int Row
		{
			get
			{
				if (Index < 0)
				{
					return -1;
				}
				return Index / 12;
			}
		}

		public int Column
		{
			get
			{
				if (Index < 0)
				{
					return -1;
				}
				return Index % 12;
			}
		}

		public Vector2 Center => Pos + Size * 0.5f;
	}

	private static class NativeMouse
	{
		private const int MouseeventfLeftdown = 2;

		private const int MouseeventfLeftup = 4;

		private const int MouseeventfRightdown = 8;

		private const int MouseeventfRightup = 16;

		public static void LeftClick(Vector2 position)
		{
			Click(position, 2, 4);
		}

		public static void RightClick(Vector2 position)
		{
			Click(position, 8, 16);
		}

		public static bool IsKeyDown(int virtualKey)
		{
			return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
		}

		public static void FocusWindow(nint windowHandle)
		{
			if (windowHandle != IntPtr.Zero)
			{
				SetForegroundWindow(windowHandle);
			}
		}

		private static void Click(Vector2 position, int downFlag, int upFlag)
		{
			SetCursorPos((int)MathF.Round(position.X), (int)MathF.Round(position.Y));
			Thread.Sleep(20);
			mouse_event(downFlag, 0, 0, 0, 0);
			Thread.Sleep(35);
			mouse_event(upFlag, 0, 0, 0, 0);
		}

		[DllImport("user32.dll")]
		private static extern bool SetCursorPos(int x, int y);

		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(nint hWnd);

		[DllImport("user32.dll")]
		private static extern short GetAsyncKeyState(int vKey);

		[DllImport("user32.dll")]
		private static extern void mouse_event(int dwFlags, int dx, int dy, int cButtons, int dwExtraInfo);
	}

	private const int InventoryColumns = 12;

	private const int InventoryRows = 5;

	private const int InventorySlots = 60;

	private const int DefaultScanStartOffset = 32;

	private const int DefaultScanEndOffset = 1536;

	private const int KnownItemPointerOffset = 1248;

	private const long IdleScanIntervalMs = 250L;

	private const long AutomationScanIntervalMs = 100L;

	private const long CurrencyScanIntervalMs = 3000L;

	private object? handleObj;

	private MethodInfo? readStdWStringMethod;

	private readonly Dictionary<Type, MethodInfo> readMemoryMethods = new Dictionary<Type, MethodInfo>();

	private readonly Dictionary<Type, MethodInfo> tryReadMemoryMethods = new Dictionary<Type, MethodInfo>();

	private readonly Dictionary<Type, MethodInfo> readStdVectorMethods = new Dictionary<Type, MethodInfo>();

	private readonly Dictionary<nint, int> itemPointerOffsetByElement = new Dictionary<nint, int>();

	private readonly Dictionary<CurrencyKind, SlotInfo> cachedCurrencies = new Dictionary<CurrencyKind, SlotInfo>();

	private readonly List<CurrencyDebugInfo> cachedCurrencyCandidates = new List<CurrencyDebugInfo>();

	private readonly List<CraftingSlot> latestCraftingSlots = new List<CraftingSlot>();

	private readonly Dictionary<CurrencyKind, SlotInfo> latestCurrencies = new Dictionary<CurrencyKind, SlotInfo>();

	private readonly List<CurrencyDebugInfo> latestCurrencyCandidates = new List<CurrencyDebugInfo>();

	private string latestStatus = "Waiting for stash/inventory UI.";

	private nint latestGameUiAddress = IntPtr.Zero;

	private nint latestLeftPanelAddress = IntPtr.Zero;

	private nint latestRightPanelAddress = IntPtr.Zero;

	private bool latestLeftPanelVisible;

	private bool latestRightPanelVisible;

	private int latestLeftPanelItemsScanned;

	private int latestRightPanelItemsScanned;

	private nint latestInventoryGridRoot = IntPtr.Zero;

	private bool automationActive;

	private AutomationPhase automationPhase;

	private DateTime nextAutomationActionAt = DateTime.MinValue;

	private CurrencyKind pendingCurrencyKind;

	private Vector2 pendingCurrencyCenter;

	private Vector2 pendingWaystoneCenter;

	private int pendingWaystoneSlotIndex = -1;

	private int pendingWaystoneColumn = -1;

	private int pendingWaystoneRow = -1;

	private Rarity pendingWaystoneRarity;

	private int pendingWaystoneExplicitMods;

	private DateTime pendingItemUpdateDeadline = DateTime.MinValue;

	private int automationActionsSent;

	private string automationStatus = "Idle.";

	private readonly HashSet<int> vaalAttemptedSlotIndexes = new HashSet<int>();

	private string latestMemoryScanStatus = "No memory scan yet.";

	private long nextVisibleTargetsUpdateTick;

	private long nextCurrencyScanTick;

	private nint cachedCurrencyLeftPanelAddress = IntPtr.Zero;

	private nint cachedCurrencyRightPanelAddress = IntPtr.Zero;

	private int cachedLeftPanelItemsScanned;

	private int cachedRightPanelItemsScanned;

	private bool forceCurrencyRescan = true;

	private string SettingPathname => Path.Join(base.DllDirectory, "config", "settings.txt");

	public override void OnEnable(bool isGameOpened)
	{
		if (File.Exists(SettingPathname))
		{
			try
			{
				base.Settings = JsonConvert.DeserializeObject<WSCrafterSettings>(File.ReadAllText(SettingPathname)) ?? new WSCrafterSettings();
			}
			catch (Exception ex)
			{
				Console.WriteLine("[WSCrafter] Failed to load settings: " + ex.Message);
				base.Settings = new WSCrafterSettings();
			}
		}
		NormalizeSettings();
		InitReflection();
	}

	public override void OnDisable()
	{
		handleObj = null;
		readStdWStringMethod = null;
		readMemoryMethods.Clear();
		tryReadMemoryMethods.Clear();
		readStdVectorMethods.Clear();
		itemPointerOffsetByElement.Clear();
		cachedCurrencies.Clear();
		cachedCurrencyCandidates.Clear();
		latestCraftingSlots.Clear();
		latestCurrencies.Clear();
		latestCurrencyCandidates.Clear();
		StopAutomation("Disabled.");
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
			Console.WriteLine("[WSCrafter] Failed to save settings: " + ex.Message);
		}
	}

	public override void DrawSettings()
	{
		NormalizeSettings();
		int num = (int)(0u | (ImGui.Checkbox("启用覆盖层##WSC_En", ref base.Settings.EnableOverlay) ? 1u : 0u) | (ImGui.Checkbox("高亮背包内的换界石##WSC_InvHL", ref base.Settings.ShowInventoryHighlights) ? 1u : 0u) | (ImGui.Checkbox("高亮检测到的通货位置##WSC_CurHL", ref base.Settings.ShowCurrencyHighlights) ? 1u : 0u)) | (ImGui.Checkbox("显示调试窗口##WSC_Dbg", ref base.Settings.ShowDebugInfo) ? 1 : 0);
		ImGui.SeparatorText("制作流程计划");
		int num2 = (int)((uint)num | (ImGui.Checkbox("对非稀有换界石使用点金石##WSC_Alch", ref base.Settings.ApplyAlchemyToNormalMaps) ? 1u : 0u) | (ImGui.Checkbox("对稀有换界石使用崇高石直到目标词缀数##WSC_Exalt", ref base.Settings.ApplyExaltedToRareMaps) ? 1u : 0u) | (ImGui.Checkbox("最后步骤使用瓦尔宝珠##WSC_Vaal", ref base.Settings.ApplyVaalAsFinalStep) ? 1u : 0u)) | (ImGui.SliderInt("目标外显词缀数##WSC_TargetMods", ref base.Settings.TargetExplicitMods, 1, 6) ? 1 : 0);
		ImGui.SeparatorText("自动化控制");
		int num3 = (int)((uint)num2 | (ImGui.SliderFloat("启动前倒数延迟（秒）##WSC_StartDel", ref base.Settings.AutomationStartDelaySeconds, 0.5f, 5f, "%.1f") ? 1u : 0u) | (ImGui.SliderInt("点击延迟（毫秒）##WSC_ClickDel", ref base.Settings.AutomationClickDelayMs, 50, 500) ? 1u : 0u) | (ImGui.SliderInt("步骤间隔（毫秒）##WSC_StepDel", ref base.Settings.AutomationStepDelayMs, 150, 1500) ? 1u : 0u) | (ImGui.SliderInt("物品更新超时（毫秒）##WSC_Timeout", ref base.Settings.AutomationItemUpdateTimeoutMs, 500, 5000) ? 1u : 0u)) | (ImGuiHelper.NonContinuousEnumComboBox<VK>("紧急停止热键##WSC_Abort", ref base.Settings.AutomationAbortKey) ? 1 : 0);
		if (!automationActive)
		{
			if (ImGui.Button("开始制作已选取的换界石##WSC_Start"))
			{
				StartAutomation();
			}
		}
		else if (ImGui.Button("停止制作##WSC_Stop"))
		{
			StopAutomation("使用者手动停止。");
		}
		ImGui.SameLine();
		if (ImGui.Button("立即中止自动化##WSC_Kill"))
		{
			StopAutomation("使用者强制中止。");
		}
		ImGui.TextWrapped("自动化状态：" + automationStatus);
		ImGui.SeparatorText("背包格位选取");
		int num4 = (int)((uint)num3 | (DrawSelectionControls() ? 1u : 0u)) | (DrawSelectionGrid(interactive: true) ? 1 : 0);
		ImGui.SeparatorText("标记颜色");
		if (((uint)num4 | (ImGui.ColorEdit4("缺少通货颜色##WSC_MissCol", ref base.Settings.MissingMapColor) ? 1u : 0u) | (ImGui.ColorEdit4("待制作换界石颜色##WSC_PendCol", ref base.Settings.PendingCraftColor) ? 1u : 0u) | (ImGui.ColorEdit4("已完成换界石颜色##WSC_ReadyCol", ref base.Settings.ReadyMapColor) ? 1u : 0u) | (ImGui.ColorEdit4("通货格位颜色##WSC_CurCol", ref base.Settings.CurrencyColor) ? 1u : 0u) | (ImGui.SliderFloat("框线粗细##WSC_Thick", ref base.Settings.BorderThickness, 1f, 8f, "%.1f") ? 1u : 0u)) != 0)
		{
			((PCore<WSCrafterSettings>)(object)this).SaveSettings();
		}
	}

	public override void DrawUI()
	{
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Invalid comparison between Unknown and I4
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Expected I4, but got Unknown
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		if (!base.Settings.EnableOverlay)
		{
			return;
		}
		if (automationActive && NativeMouse.IsKeyDown((int)base.Settings.AutomationAbortKey))
		{
			StopAutomation($"Emergency stopped by {base.Settings.AutomationAbortKey}.");
		}
		if ((int)Core.States.GameCurrentState == 4 && (handleObj != null || InitReflection()))
		{
			if (ShouldUpdateVisibleTargets())
			{
				UpdateVisibleTargets();
			}
			UpdateAutomation();
			DrawOverlayHighlights();
			DrawAutomationStatusOverlay();
			if (base.Settings.ShowDebugInfo)
			{
				DrawDebugWindow();
			}
		}
	}

	private bool ShouldUpdateVisibleTargets()
	{
		long tickCount = Environment.TickCount64;
		if (tickCount < nextVisibleTargetsUpdateTick)
		{
			return false;
		}
		nextVisibleTargetsUpdateTick = tickCount + (automationActive ? 100 : 250);
		return true;
	}

	private void UpdateVisibleTargets()
	{
		latestCraftingSlots.Clear();
		latestCurrencies.Clear();
		latestCurrencyCandidates.Clear();
		latestStatus = "Open your currency stash tab and inventory.";
		latestGameUiAddress = IntPtr.Zero;
		latestLeftPanelAddress = IntPtr.Zero;
		latestRightPanelAddress = IntPtr.Zero;
		latestLeftPanelVisible = false;
		latestRightPanelVisible = false;
		latestLeftPanelItemsScanned = 0;
		latestRightPanelItemsScanned = 0;
		latestInventoryGridRoot = IntPtr.Zero;
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (gameUi == null || ((RemoteObjectBase)gameUi).Address == IntPtr.Zero)
		{
			return;
		}
		latestGameUiAddress = ((RemoteObjectBase)gameUi).Address;
		latestLeftPanelAddress = ((RemoteObjectBase)gameUi.LeftPanel).Address;
		latestRightPanelAddress = ((RemoteObjectBase)gameUi.RightPanel).Address;
		latestLeftPanelVisible = ((RemoteObjectBase)gameUi.LeftPanel).Address != IntPtr.Zero && IsElementVisible(((RemoteObjectBase)gameUi.LeftPanel).Address);
		latestRightPanelVisible = ((RemoteObjectBase)gameUi.RightPanel).Address != IntPtr.Zero && IsElementVisible(((RemoteObjectBase)gameUi.RightPanel).Address);
		UpdateCurrencyTargets(gameUi);
		if (!latestRightPanelVisible)
		{
			return;
		}
		nint num = (latestInventoryGridRoot = ResolveInventoryGridRoot(((RemoteObjectBase)gameUi.RightPanel).Address));
		if (num == IntPtr.Zero)
		{
			return;
		}
		foreach (SlotInfo item in (from slot in ScanDirectChildItemSlots(num)
			orderby slot.Column, slot.Row
			select slot).ToList())
		{
			if (item.Index >= 0 && item.Index < 60 && base.Settings.SelectedInventorySlots[item.Index] && IsWaystoneLike(item.Item))
			{
				latestCraftingSlots.Add(BuildCraftingSlot(item));
			}
		}
		latestStatus = $"Inventory grid found. Selected waystones: {latestCraftingSlots.Count}.";
	}

	private void UpdateCurrencyTargets(ImportantUiElements gameUi)
	{
		bool num = cachedCurrencyLeftPanelAddress != latestLeftPanelAddress || cachedCurrencyRightPanelAddress != latestRightPanelAddress;
		long tickCount = Environment.TickCount64;
		if (num || forceCurrencyRescan || tickCount >= nextCurrencyScanTick)
		{
			RescanCurrencyTargets(gameUi);
			cachedCurrencyLeftPanelAddress = latestLeftPanelAddress;
			cachedCurrencyRightPanelAddress = latestRightPanelAddress;
			nextCurrencyScanTick = tickCount + 3000;
			forceCurrencyRescan = false;
			return;
		}
		foreach (KeyValuePair<CurrencyKind, SlotInfo> cachedCurrency in cachedCurrencies)
		{
			latestCurrencies[cachedCurrency.Key] = cachedCurrency.Value;
		}
		latestCurrencyCandidates.AddRange(cachedCurrencyCandidates);
		latestLeftPanelItemsScanned = cachedLeftPanelItemsScanned;
		latestRightPanelItemsScanned = cachedRightPanelItemsScanned;
	}

	private void RescanCurrencyTargets(ImportantUiElements gameUi)
	{
		cachedCurrencies.Clear();
		cachedCurrencyCandidates.Clear();
		if (latestLeftPanelVisible)
		{
			List<SlotInfo> list = ScanItemSlots(((RemoteObjectBase)gameUi.LeftPanel).Address);
			latestLeftPanelItemsScanned = list.Count;
			foreach (SlotInfo item in list)
			{
				TrackCurrency(item);
			}
		}
		if (latestRightPanelVisible)
		{
			List<SlotInfo> list2 = ScanItemSlots(((RemoteObjectBase)gameUi.RightPanel).Address);
			latestRightPanelItemsScanned = list2.Count;
			foreach (SlotInfo item2 in list2)
			{
				TrackCurrency(item2);
			}
		}
		foreach (KeyValuePair<CurrencyKind, SlotInfo> latestCurrency in latestCurrencies)
		{
			cachedCurrencies[latestCurrency.Key] = latestCurrency.Value;
		}
		cachedCurrencyCandidates.AddRange(latestCurrencyCandidates);
		cachedLeftPanelItemsScanned = latestLeftPanelItemsScanned;
		cachedRightPanelItemsScanned = latestRightPanelItemsScanned;
	}

	private nint ResolveInventoryGridRoot(nint rightPanel)
	{
		nint num = ResolvePath(rightPanel, new int[1] { 5 });
		if (num != IntPtr.Zero && IsElementVisible(num))
		{
			nint num2 = ResolvePath(num, new int[1] { 36 });
			if (num2 != IntPtr.Zero)
			{
				return num2;
			}
		}
		nint num3 = ResolvePath(rightPanel, new int[4] { 3, 0, 0, 1 });
		if (num3 != IntPtr.Zero && IsElementVisible(num3))
		{
			return ResolvePath(num3, new int[2] { 0, 2 });
		}
		return IntPtr.Zero;
	}

	private void TrackCurrency(SlotInfo slot)
	{
		string itemNameOrFallback = GetItemNameOrFallback(slot.Item);
		if (TryGetCurrencyKind(slot.Item, out var kind))
		{
			latestCurrencyCandidates.Add(new CurrencyDebugInfo(kind.ToString(), IsTargetMatch: true, itemNameOrFallback, ((Entity)slot.Item).Path ?? string.Empty, slot));
			latestCurrencies.TryAdd(kind, slot);
		}
		else if (LooksCurrencyLike(slot.Item, itemNameOrFallback))
		{
			latestCurrencyCandidates.Add(new CurrencyDebugInfo("Unmatched", IsTargetMatch: false, itemNameOrFallback, ((Entity)slot.Item).Path ?? string.Empty, slot));
		}
	}

	private CraftingSlot BuildCraftingSlot(SlotInfo slot)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Invalid comparison between Unknown and I4
		if (!TryGetItemName(slot.Item, out string name))
		{
			name = "Unknown item";
		}
		Rarity val = (Rarity)0;
		int num = 0;
		Mods val2 = default;
		if (((Entity)slot.Item).TryGetComponent<Mods>(out val2, true))
		{
			val = val2.Rarity;
			num = val2.ExplicitMods.Count;
		}
		CraftingState state = CraftingState.Ready;
		string nextStep = "Ready";
		CurrencyKind? neededCurrency = null;
		if (IsCraftingComplete(slot))
		{
			nextStep = "Already corrupted";
		}
		else if (slot.Index >= 0 && vaalAttemptedSlotIndexes.Contains(slot.Index))
		{
			nextStep = "Vaal attempted";
		}
		else if (base.Settings.ApplyAlchemyToNormalMaps && IsBelowRare(val))
		{
			neededCurrency = CurrencyKind.Alchemy;
			state = (latestCurrencies.ContainsKey(CurrencyKind.Alchemy) ? CraftingState.NeedsAlchemy : CraftingState.MissingCurrency);
			nextStep = (latestCurrencies.ContainsKey(CurrencyKind.Alchemy) ? "Use Orb of Alchemy" : "Missing Orb of Alchemy");
		}
		else if (base.Settings.ApplyExaltedToRareMaps && (int)val == 2 && num < base.Settings.TargetExplicitMods)
		{
			neededCurrency = CurrencyKind.Exalted;
			state = (latestCurrencies.ContainsKey(CurrencyKind.Exalted) ? CraftingState.NeedsExalted : CraftingState.MissingCurrency);
			nextStep = (latestCurrencies.ContainsKey(CurrencyKind.Exalted) ? $"Use Exalted Orb ({num}/{base.Settings.TargetExplicitMods} explicit)" : "Missing Exalted Orb");
		}
		else if (base.Settings.ApplyVaalAsFinalStep)
		{
			neededCurrency = CurrencyKind.Vaal;
			state = (latestCurrencies.ContainsKey(CurrencyKind.Vaal) ? CraftingState.NeedsVaal : CraftingState.MissingCurrency);
			nextStep = (latestCurrencies.ContainsKey(CurrencyKind.Vaal) ? "Use Vaal Orb" : "Missing Vaal Orb");
		}
		return new CraftingSlot(slot, name, val, num, state, nextStep, neededCurrency);
	}

	private void StartAutomation()
	{
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		automationActive = true;
		automationPhase = AutomationPhase.PrepareStep;
		automationActionsSent = 0;
		vaalAttemptedSlotIndexes.Clear();
		forceCurrencyRescan = true;
		nextAutomationActionAt = DateTime.Now.AddSeconds(base.Settings.AutomationStartDelaySeconds);
		HideSettingsWindow();
		NativeMouse.FocusWindow(TryGetGameWindowHandle());
		automationStatus = $"Starting in {base.Settings.AutomationStartDelaySeconds:0.0}s. Focus the game window. Emergency stop: {base.Settings.AutomationAbortKey}.";
	}

	private void StopAutomation(string reason)
	{
		automationActive = false;
		automationPhase = AutomationPhase.Idle;
		nextAutomationActionAt = DateTime.MinValue;
		automationStatus = reason;
	}

	private void UpdateAutomation()
	{
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		if (!automationActive)
		{
			return;
		}
		DateTime now = DateTime.Now;
		if (now < nextAutomationActionAt)
		{
			double value = Math.Max(0.0, (nextAutomationActionAt - now).TotalSeconds);
			if (automationPhase == AutomationPhase.PrepareStep && automationActionsSent == 0)
			{
				automationStatus = $"Starting in {value:0.0}s. Focus the game window. Emergency stop: {base.Settings.AutomationAbortKey}.";
			}
			return;
		}
		if (!CanRunAutomation(out string reason))
		{
			automationStatus = reason;
			nextAutomationActionAt = now.AddMilliseconds(500.0);
			return;
		}
		switch (automationPhase)
		{
		case AutomationPhase.PrepareStep:
		{
			if (!TryPrepareNextCraftAction(out string reason2))
			{
				StopAutomation(reason2);
				break;
			}
			automationPhase = AutomationPhase.RightClickCurrency;
			nextAutomationActionAt = now;
			break;
		}
		case AutomationPhase.RightClickCurrency:
			NativeMouse.RightClick(pendingCurrencyCenter);
			automationStatus = $"Selected {pendingCurrencyKind}.";
			forceCurrencyRescan = true;
			automationPhase = AutomationPhase.LeftClickWaystone;
			nextAutomationActionAt = now.AddMilliseconds(base.Settings.AutomationClickDelayMs);
			break;
		case AutomationPhase.LeftClickWaystone:
			NativeMouse.LeftClick(pendingWaystoneCenter);
			automationActionsSent++;
			automationStatus = $"Applied {pendingCurrencyKind}. Waiting for item update...";
			automationPhase = AutomationPhase.WaitForItemUpdate;
			pendingItemUpdateDeadline = now.AddMilliseconds(base.Settings.AutomationItemUpdateTimeoutMs);
			nextAutomationActionAt = now.AddMilliseconds(base.Settings.AutomationStepDelayMs);
			break;
		case AutomationPhase.WaitForItemUpdate:
			if (IsPendingItemUpdateObserved())
			{
				automationStatus = $"{pendingCurrencyKind} confirmed on slot {pendingWaystoneColumn},{pendingWaystoneRow}.";
				automationPhase = AutomationPhase.PrepareStep;
				nextAutomationActionAt = now.AddMilliseconds(75.0);
			}
			else if (now >= pendingItemUpdateDeadline)
			{
				if (pendingCurrencyKind == CurrencyKind.Vaal && pendingWaystoneSlotIndex >= 0)
				{
					vaalAttemptedSlotIndexes.Add(pendingWaystoneSlotIndex);
					automationStatus = $"No Vaal result observed on slot {pendingWaystoneColumn},{pendingWaystoneRow}; skipping further Vaal attempts this run.";
				}
				else
				{
					automationStatus = $"No {pendingCurrencyKind} result observed on slot {pendingWaystoneColumn},{pendingWaystoneRow}; retrying.";
				}
				automationPhase = AutomationPhase.PrepareStep;
				nextAutomationActionAt = now.AddMilliseconds(150.0);
			}
			else
			{
				automationStatus = $"Waiting for {pendingCurrencyKind} result on slot {pendingWaystoneColumn},{pendingWaystoneRow}...";
				nextAutomationActionAt = now.AddMilliseconds(100.0);
			}
			break;
		}
	}

	private bool CanRunAutomation(out string reason)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		if ((int)Core.States.GameCurrentState != 4)
		{
			reason = "Waiting: game is not in-game.";
			return false;
		}
		if (!Core.Process.Foreground)
		{
			reason = "Waiting: focus the Path of Exile window.";
			return false;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (gameUi == null || ((RemoteObjectBase)gameUi).Address == IntPtr.Zero)
		{
			reason = "Waiting: game UI is not ready.";
			return false;
		}
		if (gameUi.ChatParent.IsChatActive)
		{
			reason = "Waiting: chat is active.";
			return false;
		}
		if (latestInventoryGridRoot == IntPtr.Zero)
		{
			reason = "Waiting: inventory grid is not visible.";
			return false;
		}
		reason = string.Empty;
		return true;
	}

	private void HideSettingsWindow()
	{
		try
		{
			(typeof(Core).Assembly.GetType("GameHelper.Settings.SettingsWindow")?.GetField("isSettingsWindowVisible", BindingFlags.Static | BindingFlags.NonPublic))?.SetValue(null, false);
			typeof(Core).GetProperty("IsSettingsMenuOpen", BindingFlags.Static | BindingFlags.Public)?.SetValue(null, false);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[WSCrafter] Failed to hide settings window: " + ex.Message);
		}
	}

	private nint TryGetGameWindowHandle()
	{
		try
		{
			if (((object)Core.Process).GetType().GetProperty("Information", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(Core.Process) is Process process)
			{
				return process.MainWindowHandle;
			}
		}
		catch
		{
		}
		return IntPtr.Zero;
	}

	private bool TryPrepareNextCraftAction(out string reason)
	{
		//IL_018b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0190: Unknown result type (might be due to invalid IL or missing references)
		CraftingSlot craftingSlot = (from slot in latestCraftingSlots
			where slot.NeededCurrency.HasValue
			orderby slot.Slot.Column, slot.Slot.Row
			select slot).FirstOrDefault();
		if (craftingSlot == null)
		{
			reason = $"Complete. Sent {automationActionsSent} craft action(s).";
			return false;
		}
		CurrencyKind value = craftingSlot.NeededCurrency.Value;
		if (!latestCurrencies.TryGetValue(value, out SlotInfo value2))
		{
			reason = $"Stopped: {value} is not visible.";
			return false;
		}
		if (craftingSlot.State == CraftingState.MissingCurrency)
		{
			reason = "Stopped: " + craftingSlot.NextStep + ".";
			return false;
		}
		pendingCurrencyKind = value;
		pendingCurrencyCenter = value2.Center;
		pendingWaystoneCenter = craftingSlot.Slot.Center;
		pendingWaystoneSlotIndex = craftingSlot.Slot.Index;
		pendingWaystoneColumn = craftingSlot.Slot.Column;
		pendingWaystoneRow = craftingSlot.Slot.Row;
		pendingWaystoneRarity = craftingSlot.Rarity;
		pendingWaystoneExplicitMods = craftingSlot.ExplicitMods;
		automationStatus = $"{craftingSlot.NextStep} on slot {craftingSlot.Slot.Column},{craftingSlot.Slot.Row}.";
		reason = string.Empty;
		return true;
	}

	private bool IsPendingItemUpdateObserved()
	{
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Invalid comparison between Unknown and I4
		if (pendingWaystoneSlotIndex < 0)
		{
			return true;
		}
		CraftingSlot craftingSlot = latestCraftingSlots.FirstOrDefault((CraftingSlot slot) => slot.Slot.Index == pendingWaystoneSlotIndex);
		if (craftingSlot == null)
		{
			return false;
		}
		return pendingCurrencyKind switch
		{
			CurrencyKind.Alchemy => (int)craftingSlot.Rarity == 2, 
			CurrencyKind.Exalted => craftingSlot.ExplicitMods > pendingWaystoneExplicitMods || craftingSlot.ExplicitMods >= base.Settings.TargetExplicitMods, 
			CurrencyKind.Vaal => IsCorrupted(craftingSlot.Slot.Item), 
			_ => true, 
		};
	}

	private void DrawDebugWindow()
	{
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		ImGui.SetNextWindowSize(new Vector2(660f, 520f), (ImGuiCond)4);
		ImGui.Begin("WSCrafter Debugger");
		ImGui.Text($"Game State: {Core.States.GameCurrentState}");
		ImGui.Text($"Handle ready: {handleObj != null}");
		ImGui.Text($"GameUi: 0x{((IntPtr)latestGameUiAddress).ToInt64():X}");
		ImGui.Text($"LeftPanel: 0x{((IntPtr)latestLeftPanelAddress).ToInt64():X} | Visible: {latestLeftPanelVisible} | Items scanned: {latestLeftPanelItemsScanned}");
		ImGui.Text($"RightPanel: 0x{((IntPtr)latestRightPanelAddress).ToInt64():X} | Visible: {latestRightPanelVisible} | Items scanned: {latestRightPanelItemsScanned}");
		ImGui.Text($"InventoryGridRoot: 0x{((IntPtr)latestInventoryGridRoot).ToInt64():X}");
		ImGui.Text("Planner status: " + latestStatus);
		ImGui.SeparatorText("Target Currency Detection");
		DrawDebugCurrencyTarget(CurrencyKind.Alchemy, "Orb of Alchemy");
		DrawDebugCurrencyTarget(CurrencyKind.Exalted, "Exalted Orb");
		DrawDebugCurrencyTarget(CurrencyKind.Vaal, "Vaal Orb");
		ImGui.SeparatorText($"Selected Waystones ({latestCraftingSlots.Count})");
		DrawDebugWaystoneTable();
		ImGui.SeparatorText("Waystone Memory Scanner");
		ImGui.TextWrapped("Dump the currently visible selected waystones. Put a corrupted and clean waystone in selected slots, then compare their blocks in the output file.");
		if (ImGui.Button("Dump visible waystone memory scan"))
		{
			DumpVisibleWaystoneMemoryScan();
		}
		ImGui.TextWrapped(latestMemoryScanStatus);
		ImGui.SeparatorText($"Currency Candidates ({latestCurrencyCandidates.Count})");
		if (latestCurrencyCandidates.Count == 0)
		{
			ImGui.TextWrapped("No target or currency-like items were detected in the visible left/right panels. Open the currency tab and make sure the stash/inventory panels are visible.");
			ImGui.End();
			return;
		}
		if (ImGui.BeginTable("WSCrafterCurrencyDebugTable", 7, (ImGuiTableFlags)33556417, new Vector2(0f, 260f)))
		{
			ImGui.TableSetupColumn("Kind");
			ImGui.TableSetupColumn("Match");
			ImGui.TableSetupColumn("Name");
			ImGui.TableSetupColumn("Path");
			ImGui.TableSetupColumn("Ptr");
			ImGui.TableSetupColumn("Pos");
			ImGui.TableSetupColumn("Size");
			ImGui.TableHeadersRow();
			foreach (CurrencyDebugInfo item in latestCurrencyCandidates.Take(100))
			{
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImGui.TextUnformatted(item.Kind);
				ImGui.TableNextColumn();
				ImGui.TextColored(item.IsTargetMatch ? new Vector4(0.35f, 1f, 0.35f, 1f) : new Vector4(1f, 0.75f, 0.25f, 1f), item.IsTargetMatch ? "yes" : "no");
				ImGui.TableNextColumn();
				ImGui.TextUnformatted(item.Name);
				ImGui.TableNextColumn();
				ImGui.TextUnformatted(item.Path);
				ImGui.TableNextColumn();
				ImGui.Text($"0x{((IntPtr)item.Slot.ItemPointer).ToInt64():X}");
				ImGui.TableNextColumn();
				ImGui.Text($"{item.Slot.Pos.X:0},{item.Slot.Pos.Y:0}");
				ImGui.TableNextColumn();
				ImGui.Text($"{item.Slot.Size.X:0}x{item.Slot.Size.Y:0}");
			}
			ImGui.EndTable();
		}
		if (latestCurrencyCandidates.Count > 100)
		{
			ImGui.Text($"Showing first 100 of {latestCurrencyCandidates.Count} candidates.");
		}
		ImGui.End();
	}

	private void DrawDebugWaystoneTable()
	{
		//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f0: Unknown result type (might be due to invalid IL or missing references)
		if (latestCraftingSlots.Count == 0)
		{
			ImGui.TextWrapped("No selected waystone slots were detected in the visible inventory grid.");
		}
		else
		{
			if (!ImGui.BeginTable("WSCrafterWaystoneDebugTable", 10, (ImGuiTableFlags)33556417, new Vector2(0f, 180f)))
			{
				return;
			}
			ImGui.TableSetupColumn("Slot");
			ImGui.TableSetupColumn("Selected");
			ImGui.TableSetupColumn("Name");
			ImGui.TableSetupColumn("Rarity");
			ImGui.TableSetupColumn("Explicit");
			ImGui.TableSetupColumn("Corrupted");
			ImGui.TableSetupColumn("Vaal tried");
			ImGui.TableSetupColumn("Next");
			ImGui.TableSetupColumn("Ptr");
			ImGui.TableSetupColumn("Corrupt evidence");
			ImGui.TableHeadersRow();
			foreach (CraftingSlot item in latestCraftingSlots.Take(100))
			{
				bool flag = item.Slot.Index >= 0 && item.Slot.Index < base.Settings.SelectedInventorySlots.Length && base.Settings.SelectedInventorySlots[item.Slot.Index];
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImGui.Text($"{item.Slot.Column},{item.Slot.Row} ({item.Slot.Index})");
				ImGui.TableNextColumn();
				ImGui.TextColored(flag ? new Vector4(0.35f, 1f, 0.35f, 1f) : new Vector4(1f, 0.35f, 0.35f, 1f), flag ? "yes" : "no");
				ImGui.TableNextColumn();
				ImGui.TextUnformatted(item.Name);
				ImGui.TableNextColumn();
				ImGui.TextUnformatted(((object)item.Rarity/*cast due to constrained. prefix*/).ToString());
				ImGui.TableNextColumn();
				ImGui.Text(item.ExplicitMods.ToString());
				ImGui.TableNextColumn();
				bool flag2 = IsCorrupted(item.Slot.Item);
				ImGui.TextColored(flag2 ? new Vector4(0.35f, 1f, 0.35f, 1f) : new Vector4(1f, 0.75f, 0.25f, 1f), flag2 ? "yes" : "no");
				ImGui.TableNextColumn();
				ImGui.Text((item.Slot.Index >= 0 && vaalAttemptedSlotIndexes.Contains(item.Slot.Index)) ? "yes" : "no");
				ImGui.TableNextColumn();
				ImGui.TextUnformatted(item.NextStep);
				ImGui.TableNextColumn();
				ImGui.Text($"0x{((IntPtr)item.Slot.ItemPointer).ToInt64():X}");
				ImGui.TableNextColumn();
				ImGui.TextWrapped(GetCorruptionEvidence(item.Slot.Item));
			}
			ImGui.EndTable();
		}
	}

	private void DumpVisibleWaystoneMemoryScan()
	{
		List<CraftingSlot> list = (from slot in latestCraftingSlots
			orderby slot.Slot.Column, slot.Slot.Row
			select slot).ToList();
		if (list.Count == 0)
		{
			latestMemoryScanStatus = "No visible selected waystones to scan.";
			return;
		}
		try
		{
			string text = Path.Combine(base.DllDirectory, "config");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "waystone_corruption_scan.txt");
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("=== WSCrafter Waystone Corruption Scan ===");
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
			handler.AppendLiteral("Time: ");
			handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss.fff");
			stringBuilder3.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(11, 1, stringBuilder2);
			handler.AppendLiteral("Waystones: ");
			handler.AppendFormatted(list.Count);
			stringBuilder4.AppendLine(ref handler);
			stringBuilder.AppendLine("Tip: compare a known clean waystone block against a known corrupted waystone block.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Known corruption stat enum values checked by WSCrafter:");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
			handler.AppendLiteral("  map_is_corrupted = ");
			handler.AppendFormatted(2444);
			stringBuilder5.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(30, 1, stringBuilder2);
			handler.AppendLiteral("  map_is_corrupted_waystone = ");
			handler.AppendFormatted(26762);
			stringBuilder6.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(53, 1, stringBuilder2);
			handler.AppendLiteral("  map_corrupted_waystone_additional_mods_positive_ = ");
			handler.AppendFormatted(25729);
			stringBuilder7.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(52, 1, stringBuilder2);
			handler.AppendLiteral("  map_corrupted_waystone_world_area_is_random_map = ");
			handler.AppendFormatted(25730);
			stringBuilder8.AppendLine(ref handler);
			stringBuilder.AppendLine();
			foreach (CraftingSlot item in list)
			{
				AppendWaystoneMemoryScan(stringBuilder, item);
			}
			File.WriteAllText(text2, stringBuilder.ToString());
			latestMemoryScanStatus = $"Wrote {list.Count} waystone scan(s) to {text2}";
		}
		catch (Exception ex)
		{
			latestMemoryScanStatus = "Memory scan failed: " + ex.Message;
		}
	}

	private void AppendWaystoneMemoryScan(StringBuilder sb, CraftingSlot craft)
	{
		//IL_0183: Unknown result type (might be due to invalid IL or missing references)
		//IL_031a: Unknown result type (might be due to invalid IL or missing references)
		//IL_039a: Unknown result type (might be due to invalid IL or missing references)
		Item item = craft.Slot.Item;
		sb.AppendLine("--------------------------------------------------------------------------------");
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(27, 3, stringBuilder);
		handler.AppendLiteral("Slot: column=");
		handler.AppendFormatted(craft.Slot.Column);
		handler.AppendLiteral(", row=");
		handler.AppendFormatted(craft.Slot.Row);
		handler.AppendLiteral(", index=");
		handler.AppendFormatted(craft.Slot.Index);
		stringBuilder2.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder3 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder);
		handler.AppendLiteral("Entity: 0x");
		handler.AppendFormatted(((IntPtr)craft.Slot.ItemPointer).ToInt64(), "X");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder4 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder);
		handler.AppendLiteral("Name: ");
		handler.AppendFormatted(craft.Name);
		stringBuilder4.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder5 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder);
		handler.AppendLiteral("Path: ");
		handler.AppendFormatted(((Entity)item).Path);
		stringBuilder5.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder6 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder);
		handler.AppendLiteral("Planner: ");
		handler.AppendFormatted(craft.NextStep);
		stringBuilder6.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder7 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder);
		handler.AppendLiteral("Rarity: ");
		handler.AppendFormatted<Rarity>(craft.Rarity);
		stringBuilder7.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder8 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder);
		handler.AppendLiteral("ExplicitMods: ");
		handler.AppendFormatted(craft.ExplicitMods);
		stringBuilder8.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder9 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(23, 1, stringBuilder);
		handler.AppendLiteral("WSCrafter IsCorrupted: ");
		handler.AppendFormatted(IsCorrupted(item));
		stringBuilder9.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder10 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder);
		handler.AppendLiteral("Corruption evidence: ");
		handler.AppendFormatted(GetCorruptionEvidence(item));
		stringBuilder10.AppendLine(ref handler);
		sb.AppendLine();
		Base val = default;
		if (((Entity)item).TryGetComponent<Base>(out val, false))
		{
			sb.AppendLine("[Base]");
			stringBuilder = sb;
			StringBuilder stringBuilder11 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(16, 1, stringBuilder);
			handler.AppendLiteral("  BaseItemName: ");
			handler.AppendFormatted(val.BaseItemName);
			stringBuilder11.AppendLine(ref handler);
			stringBuilder = sb;
			StringBuilder stringBuilder12 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(16, 1, stringBuilder);
			handler.AppendLiteral("  InternalName: ");
			handler.AppendFormatted(val.InternalName);
			stringBuilder12.AppendLine(ref handler);
			sb.AppendLine();
		}
		Stats val2 = default;
		if (((Entity)item).TryGetComponent<Stats>(out val2, false))
		{
			AppendStats(sb, "[StatsChangedByItems]", val2.StatsChangedByItems);
			AppendStats(sb, "[StatsChangedByBuffAndActions]", val2.StatsChangedByBuffAndActions);
		}
		ObjectMagicProperties val3 = default;
		if (((Entity)item).TryGetComponent<ObjectMagicProperties>(out val3, false))
		{
			sb.AppendLine("[ObjectMagicProperties]");
			stringBuilder = sb;
			StringBuilder stringBuilder13 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder);
			handler.AppendLiteral("  Rarity: ");
			handler.AppendFormatted<Rarity>(val3.Rarity);
			stringBuilder13.AppendLine(ref handler);
			AppendStats(sb, "  ModStats", val3.ModStats);
			AppendModNames(sb, "  ModNames", val3.ModNames);
			AppendMods(sb, "  Mods", val3.Mods);
		}
		Mods val4 = default;
		if (((Entity)item).TryGetComponent<Mods>(out val4, false))
		{
			sb.AppendLine("[Mods]");
			stringBuilder = sb;
			StringBuilder stringBuilder14 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder);
			handler.AppendLiteral("  Rarity: ");
			handler.AppendFormatted<Rarity>(val4.Rarity);
			stringBuilder14.AppendLine(ref handler);
			AppendMods(sb, "  ImplicitMods", val4.ImplicitMods);
			AppendMods(sb, "  ExplicitMods", val4.ExplicitMods);
			AppendMods(sb, "  EnchantMods", val4.EnchantMods);
			AppendMods(sb, "  HellscapeMods", val4.HellscapeMods);
			AppendStatsFromModsOffset(sb, val4);
		}
		Dictionary<string, nint> componentAddresses = GetComponentAddresses(item);
		sb.AppendLine("[Component Addresses]");
		if (componentAddresses.Count == 0)
		{
			sb.AppendLine("  (none/reflection failed)");
		}
		else
		{
			foreach (KeyValuePair<string, nint> item2 in componentAddresses.OrderBy((KeyValuePair<string, nint> pair) => pair.Key, StringComparer.OrdinalIgnoreCase))
			{
				stringBuilder = sb;
				StringBuilder stringBuilder15 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(6, 2, stringBuilder);
				handler.AppendLiteral("  ");
				handler.AppendFormatted(item2.Key);
				handler.AppendLiteral(": 0x");
				handler.AppendFormatted(((IntPtr)item2.Value).ToInt64(), "X");
				stringBuilder15.AppendLine(ref handler);
			}
		}
		sb.AppendLine();
		sb.AppendLine("[Raw Component Dumps]");
		string[] array = new string[8] { "Base", "Mods", "ObjectMagicProperties", "Stats", "Map", "LocalStats", "Quality", "Stack" };
		foreach (string text in array)
		{
			if (componentAddresses.TryGetValue(text, out var value) && value != IntPtr.Zero)
			{
				AppendRawMemoryDump(sb, text, value, 256);
				if (TryReadMemory<nint>(value + 16, out nint result) && IsReasonablePointer(result))
				{
					AppendRawMemoryDump(sb, text + "+0x10 pointer target", result, 256);
				}
			}
		}
		sb.AppendLine();
	}

	private void AppendStatsFromModsOffset(StringBuilder sb, Mods mods)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			ModsOffsets val = ReadMemory<ModsOffsets>(((RemoteObjectBase)mods).Address);
			StatArrayStruct[] array = ReadStdVector<StatArrayStruct>(val.Details0.StatsFromMods);
			sb.AppendLine("  StatsFromMods raw vector:");
			if (array.Length == 0)
			{
				sb.AppendLine("    (none)");
				return;
			}
			foreach (StatArrayStruct item in array.OrderBy((StatArrayStruct stat) =>
			{
				//IL_0000: Unknown result type (might be due to invalid IL or missing references)
				return stat.key;
			}).Take(200))
			{
				GameStats value = (GameStats)item.key;
				StringBuilder stringBuilder = sb;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(10, 3, stringBuilder);
				handler.AppendLiteral("    ");
				handler.AppendFormatted<GameStats>(value);
				handler.AppendLiteral(" (");
				handler.AppendFormatted(item.key);
				handler.AppendLiteral(") = ");
				handler.AppendFormatted(item.value);
				stringBuilder2.AppendLine(ref handler);
			}
		}
		catch (Exception ex)
		{
			StringBuilder stringBuilder = sb;
			StringBuilder stringBuilder3 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(37, 1, stringBuilder);
			handler.AppendLiteral("  StatsFromMods raw vector: failed (");
			handler.AppendFormatted(ex.Message);
			handler.AppendLiteral(")");
			stringBuilder3.AppendLine(ref handler);
		}
	}

	private void AppendRawMemoryDump(StringBuilder sb, string label, nint address, int byteCount)
	{
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(16, 3, stringBuilder);
		handler.AppendLiteral("  [");
		handler.AppendFormatted(label);
		handler.AppendLiteral("] 0x");
		handler.AppendFormatted(((IntPtr)address).ToInt64(), "X");
		handler.AppendLiteral(" (");
		handler.AppendFormatted(byteCount, "X");
		handler.AppendLiteral(" bytes)");
		stringBuilder2.AppendLine(ref handler);
		for (int i = 0; i < byteCount; i += 8)
		{
			nint num = address + i;
			bool flag = TryReadMemory<long>(num, out var result);
			bool flag2 = TryReadMemory<int>(num, out var result2);
			bool flag3 = TryReadMemory<int>(num + 4, out var result3);
			if (!flag && !flag2 && !flag3)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder);
				handler.AppendLiteral("    +0x");
				handler.AppendFormatted(i, "X3");
				handler.AppendLiteral(": unreadable");
				stringBuilder3.AppendLine(ref handler);
				continue;
			}
			string value = CorruptionProbeMarker(result2, result3);
			stringBuilder = sb;
			StringBuilder stringBuilder4 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(28, 5, stringBuilder);
			handler.AppendLiteral("    +0x");
			handler.AppendFormatted(i, "X3");
			handler.AppendLiteral(": qword=0x");
			handler.AppendFormatted(result, "X16");
			handler.AppendLiteral(" int32=(");
			handler.AppendFormatted(result2);
			handler.AppendLiteral(", ");
			handler.AppendFormatted(result3);
			handler.AppendLiteral(")");
			handler.AppendFormatted(value);
			stringBuilder4.AppendLine(ref handler);
		}
	}

	private static string CorruptionProbeMarker(int left, int right)
	{
		List<string> list = new List<string>();
		AddCorruptionProbeHit(list, left);
		AddCorruptionProbeHit(list, right);
		if (list.Count != 0)
		{
			return "  <-- " + string.Join(", ", list);
		}
		return string.Empty;
	}

	private static void AddCorruptionProbeHit(List<string> hits, int value)
	{
		switch (value)
		{
		case 2444:
			hits.Add("map_is_corrupted id");
			break;
		case 26762:
			hits.Add("map_is_corrupted_waystone id");
			break;
		case 25729:
			hits.Add("map_corrupted_waystone_additional_mods_positive_ id");
			break;
		case 25730:
			hits.Add("map_corrupted_waystone_world_area_is_random_map id");
			break;
		}
	}

	private static void AppendStats(StringBuilder sb, string title, Dictionary<GameStats, int> stats)
	{
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Expected I4, but got Unknown
		sb.AppendLine(title);
		if (stats == null || stats.Count == 0)
		{
			sb.AppendLine("  (none)");
			return;
		}
		foreach (KeyValuePair<GameStats, int> item in stats.Where((KeyValuePair<GameStats, int> pair) => pair.Value != 0).OrderBy((KeyValuePair<GameStats, int> pair) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Expected I4, but got Unknown
			return (int)pair.Key;
		}).Take(200))
		{
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, sb);
			handler.AppendLiteral("  ");
			handler.AppendFormatted<GameStats>(item.Key);
			handler.AppendLiteral(" (");
			handler.AppendFormatted((int)item.Key);
			handler.AppendLiteral(") = ");
			handler.AppendFormatted(item.Value);
			sb.AppendLine(ref handler);
		}
	}

	private static void AppendModNames(StringBuilder sb, string title, HashSet<string> modNames)
	{
		sb.AppendLine(title);
		if (modNames == null || modNames.Count == 0)
		{
			sb.AppendLine("    (none)");
			return;
		}
		foreach (string item in modNames.OrderBy((string name) => name, StringComparer.OrdinalIgnoreCase).Take(200))
		{
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(4, 1, sb);
			handler.AppendLiteral("    ");
			handler.AppendFormatted(item);
			sb.AppendLine(ref handler);
		}
	}

	private static void AppendMods(StringBuilder sb, string title, List<(string name, (float value0, float value1) values)> mods)
	{
		sb.AppendLine(title);
		if (mods == null || mods.Count == 0)
		{
			sb.AppendLine("    (none)");
			return;
		}
		foreach (var item in mods.Take(200))
		{
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(10, 3, sb);
			handler.AppendLiteral("    ");
			handler.AppendFormatted(item.name);
			handler.AppendLiteral(": (");
			handler.AppendFormatted(item.values.value0);
			handler.AppendLiteral(", ");
			handler.AppendFormatted(item.values.value1);
			handler.AppendLiteral(")");
			sb.AppendLine(ref handler);
		}
	}

	private static Dictionary<string, nint> GetComponentAddresses(Item item)
	{
		if (typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(item) is ConcurrentDictionary<string, nint> source)
		{
			return source.ToDictionary((KeyValuePair<string, nint> pair) => pair.Key, (KeyValuePair<string, nint> pair) => pair.Value, StringComparer.OrdinalIgnoreCase);
		}
		return new Dictionary<string, nint>(StringComparer.OrdinalIgnoreCase);
	}

	private void DrawDebugCurrencyTarget(CurrencyKind kind, string label)
	{
		if (!latestCurrencies.TryGetValue(kind, out SlotInfo value))
		{
			ImGui.TextColored(new Vector4(1f, 0.35f, 0.35f, 1f), label + ": missing");
			return;
		}
		string itemNameOrFallback = GetItemNameOrFallback(value.Item);
		ImGui.TextColored(new Vector4(0.35f, 1f, 0.35f, 1f), $"{label}: found | Name: {itemNameOrFallback} | Ptr: 0x{((IntPtr)value.ItemPointer).ToInt64():X} | Rect: {value.Pos.X:0},{value.Pos.Y:0} {value.Size.X:0}x{value.Size.Y:0}");
		ImGui.TextWrapped("Path: " + ((Entity)value.Item).Path);
	}

	private bool DrawSelectionControls()
	{
		bool result = false;
		if (ImGui.Button("全部清除##WSC_ClrAll"))
		{
			Array.Fill(base.Settings.SelectedInventorySlots, value: false);
			result = true;
		}
		ImGui.SameLine();
		if (ImGui.Button("全部选取##WSC_SelAll"))
		{
			Array.Fill(base.Settings.SelectedInventorySlots, value: true);
			result = true;
		}
		ImGui.SameLine();
		if (ImGui.Button("左侧 5 栏##WSC_L5"))
		{
			SelectColumns(0, 4);
			result = true;
		}
		ImGui.SameLine();
		if (ImGui.Button("右侧 5 栏##WSC_R5"))
		{
			SelectColumns(7, 11);
			result = true;
		}
		return result;
	}

	private bool DrawSelectionGrid(bool interactive)
	{
		bool flag = false;
		Vector2 vector = new Vector2(25f, 25f);
		ImGui.PushStyleVar((ImGuiStyleVar)14, new Vector2(3f, 3f));
		for (int i = 0; i < 5; i++)
		{
			for (int j = 0; j < 12; j++)
			{
				int num = i * 12 + j;
				bool flag2 = base.Settings.SelectedInventorySlots[num];
				Vector4 vector2 = (flag2 ? base.Settings.SelectedSlotColor : new Vector4(0.18f, 0.2f, 0.22f, 0.95f));
				ImGui.PushStyleColor((ImGuiCol)21, vector2);
				ImGui.PushStyleColor((ImGuiCol)22, flag2 ? new Vector4(0.25f, 0.8f, 0.3f, 1f) : new Vector4(0.32f, 0.35f, 0.38f, 1f));
				ImGui.PushStyleColor((ImGuiCol)23, flag2 ? new Vector4(0.12f, 0.48f, 0.16f, 1f) : new Vector4(0.12f, 0.13f, 0.14f, 1f));
				if (ImGui.Button($"##WSCrafter_slot_{num}", vector) & interactive)
				{
					base.Settings.SelectedInventorySlots[num] = !flag2;
					flag = true;
				}
				ImGui.PopStyleColor(3);
				if (ImGui.IsItemHovered())
				{
					ImGui.SetTooltip($"第 {j + 1} 栏，第 {i + 1} 列");
				}
				if (j < 11)
				{
					ImGui.SameLine();
				}
			}
		}
		ImGui.PopStyleVar();
		if (flag)
		{
			((PCore<WSCrafterSettings>)(object)this).SaveSettings();
		}
		return flag;
	}

	private void DrawOverlayHighlights()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		if (base.Settings.ShowCurrencyHighlights)
		{
			foreach (var (currencyKind2, slotInfo2) in latestCurrencies)
			{
				DrawSlotBox(foregroundDrawList, slotInfo2.Pos, slotInfo2.Size, base.Settings.CurrencyColor, currencyKind2.ToString());
			}
		}
		if (!base.Settings.ShowInventoryHighlights)
		{
			return;
		}
		foreach (CraftingSlot latestCraftingSlot in latestCraftingSlots)
		{
			Vector4 color = latestCraftingSlot.State switch
			{
				CraftingState.Ready => base.Settings.ReadyMapColor, 
				CraftingState.MissingCurrency => base.Settings.MissingMapColor, 
				_ => base.Settings.PendingCraftColor, 
			};
			DrawSlotBox(foregroundDrawList, latestCraftingSlot.Slot.Pos, latestCraftingSlot.Slot.Size, color, latestCraftingSlot.NextStep);
		}
	}

	private void DrawAutomationStatusOverlay()
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		if (automationActive)
		{
			ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
			string text = "换界石制作助手：" + automationStatus;
			Vector2 vector = new Vector2(24f, 120f);
			Vector2 vector2 = ImGui.CalcTextSize(text);
			foregroundDrawList.AddRectFilled(vector - new Vector2(8f, 5f), vector + vector2 + new Vector2(8f, 5f), 3422552064u, 4f);
			foregroundDrawList.AddText(vector, uint.MaxValue, text);
		}
	}

	private void DrawSlotBox(ImDrawListPtr drawList, Vector2 pos, Vector2 size, Vector4 color, string label)
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		uint num = ImGui.ColorConvertFloat4ToU32(color);
		drawList.AddRect(pos, pos + size, num, 0f, (ImDrawFlags)0, base.Settings.BorderThickness);
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize();
		Vector2 vector = ImGui.CalcTextSize(label);
		Vector2 vector2 = pos + new Vector2(2f, Math.Max(0f, size.Y - fontSize - 2f));
		drawList.AddRectFilled(vector2 - new Vector2(2f, 1f), vector2 + new Vector2(vector.X + 4f, fontSize + 1f), 2952790016u, 3f);
		drawList.AddText(font, fontSize, vector2, uint.MaxValue, label);
	}

	private List<SlotInfo> ScanDirectChildItemSlots(nint gridRoot)
	{
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		List<SlotInfo> list = new List<SlotInfo>();
		if (gridRoot == IntPtr.Zero)
		{
			return list;
		}
		Vector2 gridPos = default;
		Vector2 vector = default;
		if (!PluginUiElementReflection.TryGetAbsoluteRect(gridRoot, out gridPos, out vector) || vector.X <= 0f || vector.Y <= 0f)
		{
			return list;
		}
		Vector2 cellSize = new Vector2(vector.X / 12f, vector.Y / 5f);
		if (cellSize.X <= 0f || cellSize.Y <= 0f)
		{
			return list;
		}
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(gridRoot);
		nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
		Vector2 pos = default;
		Vector2 size = default;
		foreach (nint num in array)
		{
			if (num == IntPtr.Zero || !IsElementVisible(num) || !PluginUiElementReflection.TryGetAbsoluteRect(num, out pos, out size) || size.X <= 0f || size.Y <= 0f)
			{
				continue;
			}
			nint itemAddressFromElement = GetItemAddressFromElement(num);
			if (itemAddressFromElement == IntPtr.Zero)
			{
				continue;
			}
			Item val2 = ReadFreshItem(itemAddressFromElement);
			if (val2 != null)
			{
				int num2 = TryGetInventorySlotIndexFromPosition(pos, size, gridPos, cellSize);
				if (num2 >= 0)
				{
					list.Add(new SlotInfo(num, itemAddressFromElement, pos, size, val2, num2));
				}
			}
		}
		return (from slot in list
			group slot by slot.Index into @group
			select @group.OrderByDescending((SlotInfo slot) => slot.Size.X * slot.Size.Y).First()).ToList();
	}

	private static int TryGetInventorySlotIndexFromPosition(Vector2 pos, Vector2 size, Vector2 gridPos, Vector2 cellSize)
	{
		Vector2 vector = pos + size * 0.5f - gridPos;
		int num = (int)MathF.Floor(vector.X / cellSize.X);
		int num2 = (int)MathF.Floor(vector.Y / cellSize.Y);
		if (num < 0 || num >= 12 || num2 < 0 || num2 >= 5)
		{
			return -1;
		}
		return num2 * 12 + num;
	}

	private List<SlotInfo> ScanItemSlots(nint panelAddr)
	{
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		List<SlotInfo> list = new List<SlotInfo>();
		if (panelAddr == IntPtr.Zero)
		{
			return list;
		}
		Queue<(nint, nint)> queue = new Queue<(nint, nint)>();
		HashSet<nint> hashSet = new HashSet<nint>();
		queue.Enqueue((panelAddr, IntPtr.Zero));
		Vector2 pos = default;
		Vector2 size = default;
		Vector2 vector = default;
		Vector2 vector2 = default;
		while (queue.Count > 0 && hashSet.Count < 5000)
		{
			var (num, num2) = queue.Dequeue();
			if (num == IntPtr.Zero || !hashSet.Add(num))
			{
				continue;
			}
			UiElementBaseOffset val;
			try
			{
				val = ReadMemory<UiElementBaseOffset>(num);
			}
			catch
			{
				continue;
			}
			if (!UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				continue;
			}
			nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
			foreach (nint item in array)
			{
				queue.Enqueue((item, num));
			}
			nint itemAddressFromElement = GetItemAddressFromElement(num);
			if (itemAddressFromElement == IntPtr.Zero)
			{
				continue;
			}
			Item val2 = ReadFreshItem(itemAddressFromElement);
			if (val2 != null && !string.IsNullOrEmpty(((Entity)val2).Path) && ((Entity)val2).Path.StartsWith("Metadata/Items", StringComparison.OrdinalIgnoreCase) && PluginUiElementReflection.TryGetAbsoluteRect(num, out pos, out size))
			{
				if (num2 != IntPtr.Zero && PluginUiElementReflection.TryGetAbsoluteRect(num2, out vector, out vector2) && vector2.X >= 20f && vector2.Y >= 20f && vector2.X <= 256f && vector2.Y <= 256f)
				{
					pos = vector;
					size = vector2;
				}
				list.Add(new SlotInfo(num, itemAddressFromElement, pos, size, val2, -1));
			}
		}
		return (from x in list
			group x by x.ItemPointer into x
			select x.OrderByDescending((SlotInfo slot) => slot.Size.X * slot.Size.Y).First()).ToList();
	}

	private nint GetItemAddressFromElement(nint elementAddr)
	{
		if (elementAddr == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		if (TryReadMemory<nint>(elementAddr + 1272, out nint result) && IsValidItemEntity(result))
		{
			itemPointerOffsetByElement[elementAddr] = 1272;
			return result;
		}
		if (itemPointerOffsetByElement.TryGetValue(elementAddr, out var value))
		{
			if (TryReadMemory<nint>(elementAddr + value, out nint result2) && IsValidItemEntity(result2))
			{
				return result2;
			}
			itemPointerOffsetByElement.Remove(elementAddr);
		}
		for (int i = 32; i + 8 <= 1536; i += 8)
		{
			if (TryReadMemory<nint>(elementAddr + i, out nint result3) && IsValidItemEntity(result3))
			{
				itemPointerOffsetByElement[elementAddr] = i;
				return result3;
			}
		}
		return IntPtr.Zero;
	}

	private bool IsValidItemEntity(nint address)
	{
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		if (!IsReasonablePointer(address))
		{
			return false;
		}
		try
		{
			if (!TryReadMemory<nint>(address + 8, out nint result) || !IsReasonablePointer(result))
			{
				return false;
			}
			if (!TryReadMemory<StdWString>(result + 8, out StdWString result2))
			{
				return false;
			}
			return ReadStdWString(result2).StartsWith("Metadata/Items", StringComparison.Ordinal);
		}
		catch
		{
			return false;
		}
	}

	private bool InitReflection()
	{
		try
		{
			handleObj = ((object)Core.Process).GetType().GetProperty("Handle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(Core.Process);
			if (handleObj == null)
			{
				return false;
			}
			readStdWStringMethod = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "ReadStdWString" && m.GetParameters().Length == 1);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private T ReadMemory<T>(nint address) where T : unmanaged
	{
		if (handleObj == null)
		{
			return default;
		}
		if (!readMemoryMethods.TryGetValue(typeof(T), out MethodInfo value))
		{
			value = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "ReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 1)
				.MakeGenericMethod(typeof(T));
			readMemoryMethods[typeof(T)] = value;
		}
		return (T)value.Invoke(handleObj, new object[1] { address });
	}

	private bool TryReadMemory<T>(nint address, out T result) where T : unmanaged
	{
		result = default;
		if (handleObj == null)
		{
			return false;
		}
		try
		{
			if (!tryReadMemoryMethods.TryGetValue(typeof(T), out MethodInfo value))
			{
				value = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "TryReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 2)
					.MakeGenericMethod(typeof(T));
				tryReadMemoryMethods[typeof(T)] = value;
			}
			object[] array = new object[2]
			{
				address,
				default(T)
			};
			bool result2 = (bool)value.Invoke(handleObj, array);
			result = (T)array[1];
			return result2;
		}
		catch
		{
			result = default;
			return false;
		}
	}

	private T[] ReadStdVector<T>(StdVector nativeContainer) where T : unmanaged
	{
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		if (handleObj == null)
		{
			return Array.Empty<T>();
		}
		if (!readStdVectorMethods.TryGetValue(typeof(T), out MethodInfo value))
		{
			value = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "ReadStdVector" && m.IsGenericMethod)
				.MakeGenericMethod(typeof(T));
			readStdVectorMethods[typeof(T)] = value;
		}
		return (T[])value.Invoke(handleObj, new object[1] { nativeContainer });
	}

	private string ReadStdWString(StdWString nativeContainer)
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			return (readStdWStringMethod?.Invoke(handleObj, new object[1] { nativeContainer }) as string) ?? string.Empty;
		}
		catch
		{
			return string.Empty;
		}
	}

	private nint ResolvePath(nint root, int[] path)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		nint num = root;
		foreach (int num2 in path)
		{
			if (num == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			UiElementBaseOffset val;
			try
			{
				val = ReadMemory<UiElementBaseOffset>(num);
			}
			catch
			{
				return IntPtr.Zero;
			}
			nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
			if (num2 < 0 || num2 >= array.Length)
			{
				return IntPtr.Zero;
			}
			num = array[num2];
		}
		return num;
	}

	private bool IsElementVisible(nint element)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		if (element == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(element);
			return UiElementBaseFuncs.IsVisibleChecker(val.Flags);
		}
		catch
		{
			return false;
		}
	}

	private void SelectColumns(int firstColumn, int lastColumn)
	{
		Array.Fill(base.Settings.SelectedInventorySlots, value: false);
		for (int i = 0; i < 5; i++)
		{
			for (int j = firstColumn; j <= lastColumn; j++)
			{
				base.Settings.SelectedInventorySlots[i * 12 + j] = true;
			}
		}
	}

	private void NormalizeSettings()
	{
		if (base.Settings.SelectedInventorySlots == null || base.Settings.SelectedInventorySlots.Length != 60)
		{
			bool[] array = base.Settings.SelectedInventorySlots ?? Array.Empty<bool>();
			base.Settings.SelectedInventorySlots = new bool[60];
			for (int i = 0; i < base.Settings.SelectedInventorySlots.Length; i++)
			{
				base.Settings.SelectedInventorySlots[i] = i >= array.Length || array[i];
			}
		}
		base.Settings.TargetExplicitMods = Math.Clamp(base.Settings.TargetExplicitMods, 1, 6);
		base.Settings.AutomationStartDelaySeconds = Math.Clamp(base.Settings.AutomationStartDelaySeconds, 0.5f, 5f);
		base.Settings.AutomationClickDelayMs = Math.Clamp(base.Settings.AutomationClickDelayMs, 50, 500);
		base.Settings.AutomationStepDelayMs = Math.Clamp(base.Settings.AutomationStepDelayMs, 150, 1500);
		base.Settings.AutomationItemUpdateTimeoutMs = Math.Clamp(base.Settings.AutomationItemUpdateTimeoutMs, 500, 5000);
	}

	private static bool IsWaystoneLike(Item item)
	{
		string text = ((Entity)item).Path ?? string.Empty;
		if (text.Contains("Waystone", StringComparison.OrdinalIgnoreCase) || text.Contains("MapKey", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (TryGetItemName(item, out string name))
		{
			return name.Contains("Waystone", StringComparison.OrdinalIgnoreCase) || name.Contains("引路石") || name.Contains("換界石") || name.Contains("换界石");
		}
		return false;
	}

	private bool IsCraftingComplete(SlotInfo slot)
	{
		return IsCorrupted(slot.Item);
	}

	private bool IsCorrupted(Item item)
	{
		if (HasBaseCorruptedFlag(item))
		{
			return true;
		}
		Stats val = default;
		if (((Entity)item).TryGetComponent<Stats>(out val, false) && (HasPositiveStat(val.StatsChangedByItems, (GameStats)2444) || HasPositiveStat(val.StatsChangedByItems, (GameStats)26762) || HasPositiveStat(val.StatsChangedByBuffAndActions, (GameStats)2444) || HasPositiveStat(val.StatsChangedByBuffAndActions, (GameStats)26762)))
		{
			return true;
		}
		ObjectMagicProperties val2 = default;
		if (((Entity)item).TryGetComponent<ObjectMagicProperties>(out val2, false) && (HasPositiveStat(val2.ModStats, (GameStats)2444) || HasPositiveStat(val2.ModStats, (GameStats)26762) || HasPositiveStat(val2.ModStats, (GameStats)25729) || HasPositiveStat(val2.ModStats, (GameStats)25730) || val2.ModNames.Any((string x) => x.Contains("corrupt", StringComparison.OrdinalIgnoreCase))))
		{
			return true;
		}
		Mods val3 = default;
		if (((Entity)item).TryGetComponent<Mods>(out val3, false))
		{
			if (!val3.ImplicitMods.Any(((string name, (float value0, float value1) values) x) => x.name.Contains("corrupted", StringComparison.OrdinalIgnoreCase)) && !val3.ExplicitMods.Any(((string name, (float value0, float value1) values) x) => x.name.Contains("corrupted", StringComparison.OrdinalIgnoreCase)) && !val3.EnchantMods.Any(((string name, (float value0, float value1) values) x) => x.name.Contains("corrupted", StringComparison.OrdinalIgnoreCase)))
			{
				return val3.HellscapeMods.Any(((string name, (float value0, float value1) values) x) => x.name.Contains("corrupted", StringComparison.OrdinalIgnoreCase));
			}
			return true;
		}
		return false;
	}

	private string GetCorruptionEvidence(Item item)
	{
		List<string> list = new List<string>();
		if (TryReadBaseItemFlags(item, ReadMemory<long>, out var flags))
		{
			list.Add($"Base+0xC0=0x{flags:X16}");
		}
		Stats val = default;
		if (((Entity)item).TryGetComponent<Stats>(out val, false))
		{
			AddCorruptionStats(list, "Stats.Items", val.StatsChangedByItems);
			AddCorruptionStats(list, "Stats.Buffs", val.StatsChangedByBuffAndActions);
		}
		ObjectMagicProperties val2 = default;
		if (((Entity)item).TryGetComponent<ObjectMagicProperties>(out val2, false))
		{
			AddCorruptionStats(list, "OMP", val2.ModStats);
			list.AddRange((from name in val2.ModNames
				where name.Contains("corrupt", StringComparison.OrdinalIgnoreCase)
				select "OMP.Mod:" + name).Take(8));
		}
		Mods val3 = default;
		if (((Entity)item).TryGetComponent<Mods>(out val3, false))
		{
			AddCorruptionModNames(list, "Implicit", val3.ImplicitMods);
			AddCorruptionModNames(list, "Explicit", val3.ExplicitMods);
			AddCorruptionModNames(list, "Enchant", val3.EnchantMods);
			AddCorruptionModNames(list, "Hellscape", val3.HellscapeMods);
		}
		if (list.Count != 0)
		{
			return string.Join(" | ", list.Take(12));
		}
		return "(none)";
	}

	private bool HasBaseCorruptedFlag(Item item)
	{
		if (TryReadBaseItemFlags(item, ReadMemory<long>, out var flags))
		{
			return (flags & 0x100000000000000L) != 0;
		}
		return false;
	}

	private static bool TryReadBaseItemFlags(Item item, Func<nint, long> readInt64, out long flags)
	{
		flags = 0L;
		Base val = default;
		if (!((Entity)item).TryGetComponent<Base>(out val, false) || ((RemoteObjectBase)val).Address == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			flags = readInt64(((RemoteObjectBase)val).Address + 192);
			return true;
		}
		catch
		{
			flags = 0L;
			return false;
		}
	}

	private static void AddCorruptionStats(List<string> evidence, string source, Dictionary<GameStats, int> stats)
	{
		if (stats != null)
		{
			evidence.AddRange(stats.Where((KeyValuePair<GameStats, int> pair) =>
			{
				//IL_000b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				return pair.Value != 0 && ((object)pair.Key/*cast due to constrained. prefix*/).ToString().Contains("corrupt", StringComparison.OrdinalIgnoreCase);
			}).Select((KeyValuePair<GameStats, int> pair) =>
			{
				//IL_0026: Unknown result type (might be due to invalid IL or missing references)
				return $"{source}.{pair.Key}={pair.Value}";
			}).Take(8));
		}
	}

	private static void AddCorruptionModNames(List<string> evidence, string source, List<(string name, (float value0, float value1) values)> mods)
	{
		evidence.AddRange((from mod in mods
			where mod.name.Contains("corrupt", StringComparison.OrdinalIgnoreCase)
			select source + ":" + mod.name).Take(8));
	}

	private static bool HasPositiveStat(Dictionary<GameStats, int> stats, GameStats stat)
	{
		//IL_0004: Unknown result type (might be due to invalid IL or missing references)
		if (stats != null && stats.TryGetValue(stat, out var value))
		{
			return value > 0;
		}
		return false;
	}

	private static bool IsBelowRare(Rarity rarity)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0003: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Invalid comparison between Unknown and I4
		if ((int)rarity != 0)
		{
			return (int)rarity == 1;
		}
		return true;
	}

	internal static bool TryClassifyCurrencyByNameAndPath(string? name, string? path, out string kindName)
	{
		kindName = string.Empty;
		if (TryClassifyCurrencyCore(name ?? string.Empty, path ?? string.Empty, out CurrencyKind kind))
		{
			kindName = kind.ToString();
			return true;
		}
		return false;
	}

	private static bool TryGetCurrencyKind(Item item, out CurrencyKind kind)
	{
		string path = ((Entity)item).Path ?? string.Empty;
		TryGetItemName(item, out string name);
		return TryClassifyCurrencyCore(name ?? string.Empty, path, out kind);
	}

	private static bool TryClassifyCurrencyCore(string name, string path, out CurrencyKind kind)
	{
		kind = CurrencyKind.Alchemy;
		string trimmedName = name.Trim();
		string lastSegment = path.Contains('/') ? path.Substring(path.LastIndexOf('/') + 1) : path;
		bool isUpgradedTier = trimmedName.Contains("Greater", StringComparison.OrdinalIgnoreCase)
			|| trimmedName.Contains("Perfect", StringComparison.OrdinalIgnoreCase)
			|| trimmedName.Contains("高階") || trimmedName.Contains("高阶")
			|| trimmedName.Contains("完美")
			|| lastSegment.EndsWith("2", StringComparison.Ordinal)
			|| lastSegment.EndsWith("3", StringComparison.Ordinal);

		if (isUpgradedTier)
		{
			return false;
		}
		if (string.Equals(lastSegment, "CurrencyUpgradeToRare", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(trimmedName, "Orb of Alchemy", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(trimmedName, "點金石", StringComparison.Ordinal)
			|| string.Equals(trimmedName, "点金石", StringComparison.Ordinal))
		{
			kind = CurrencyKind.Alchemy;
			return true;
		}
		if (string.Equals(lastSegment, "CurrencyAddModToRare", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(trimmedName, "Exalted Orb", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(trimmedName, "崇高石", StringComparison.Ordinal))
		{
			kind = CurrencyKind.Exalted;
			return true;
		}
		if (string.Equals(lastSegment, "CurrencyCorrupt", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(trimmedName, "Vaal Orb", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(trimmedName, "瓦爾寶珠", StringComparison.Ordinal)
			|| string.Equals(trimmedName, "瓦尔宝珠", StringComparison.Ordinal))
		{
			kind = CurrencyKind.Vaal;
			return true;
		}
		return false;
	}

	private static bool TryGetItemName(Item item, out string name)
	{
		name = string.Empty;
		Base val = default;
		if (((Entity)item).TryGetComponent<Base>(out val, true))
		{
			name = val.BaseItemName?.Trim() ?? string.Empty;
			return !string.IsNullOrWhiteSpace(name);
		}
		return false;
	}

	private static string GetItemNameOrFallback(Item item)
	{
		if (!TryGetItemName(item, out string name))
		{
			return "(no BaseItemName)";
		}
		return name;
	}

	private static bool LooksCurrencyLike(Item item, string name)
	{
		string text = ((Entity)item).Path ?? string.Empty;
		string text2 = name + " " + text;
		if (!text2.Contains("Currency", StringComparison.OrdinalIgnoreCase))
		{
			return text2.Contains("Orb", StringComparison.OrdinalIgnoreCase);
		}
		return true;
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

	private static bool IsReasonablePointer(nint ptr)
	{
		ulong num = (ulong)((IntPtr)ptr).ToInt64();
		if (ptr != IntPtr.Zero && num >= 65536)
		{
			return num <= 140737488355327L;
		}
		return false;
	}
}
