using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Newtonsoft.Json;

namespace StashValue;

public sealed class StashValueCore : PCore<StashValueSettings>
{
	private struct SlotInfo
	{
		public nint El;

		public nint Ptr;

		public Vector2 Pos;

		public Vector2 Size;

		public string ValueText;
	}

	private static readonly int[] KnownItemAddressOffsets = new int[2] { 1248, 1272 };

	private static readonly HashSet<string> LegacyLeagues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Runes of Aldur",
		"Forbidden Rites",
		"Dawn of the Hunt",
		"Fate of the Vaal",
		"Rise of the Abyssal"
	};

	private object? handleObj;

	private object? uiParentsObj;

	private MethodInfo? readUiOffsetMethod;

	private MethodInfo? readStdVectorMethod;

	private MethodInfo? readIntPtrMethod;

	private Inventory? stashInventory;

	private int detectedItemOffset = 1248;

	private List<SlotInfo> cachedLeftSlots = new List<SlotInfo>();

	private List<SlotInfo> cachedRightSlots = new List<SlotInfo>();

	private DateTime nextScanUtc = DateTime.MinValue;

	private nint lastLeftAddr = IntPtr.Zero;

	private nint lastRightAddr = IntPtr.Zero;

	private string SettingPathname => Path.Join(base.DllDirectory, "config", "settings.txt");

	public override void OnEnable(bool isGameOpened)
	{
		bool migrated = false;
		if (File.Exists(SettingPathname))
		{
			try
			{
				base.Settings = JsonConvert.DeserializeObject<StashValueSettings>(File.ReadAllText(SettingPathname)) ?? new StashValueSettings();
			}
			catch (Exception ex)
			{
				Console.WriteLine("[StashValue] Failed to load settings: " + ex.Message);
				base.Settings = new StashValueSettings();
			}
		}
		if (string.IsNullOrWhiteSpace(base.Settings.League) || LegacyLeagues.Contains(base.Settings.League.Trim()))
		{
			base.Settings.League = "Conquerors of Wraeclast";
			migrated = true;
		}
		if (migrated)
		{
			((PCore<StashValueSettings>)(object)this).SaveSettings();
		}
		PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
		PoeNinjaPriceFetcher.Initialize(base.DllDirectory);
	}

	public override void OnDisable()
	{
		handleObj = null;
		uiParentsObj = null;
		readUiOffsetMethod = null;
		readStdVectorMethod = null;
		readIntPtrMethod = null;
		stashInventory = null;
		cachedLeftSlots.Clear();
		cachedRightSlots.Clear();
		nextScanUtc = DateTime.MinValue;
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
			Console.WriteLine("[StashValue] Failed to save settings: " + ex.Message);
		}
	}

	public override void DrawSettings()
	{
		bool changed = false;
		changed |= ImGui.Checkbox("显示仓库物品估价##tw_Show stash item prices", ref base.Settings.ShowOverlay);
		changed |= ImGui.Checkbox("显示物品栏估价##tw_Show inventory item prices", ref base.Settings.ShowInventoryOverlay);
		changed |= ImGui.Checkbox("光标停在物品上时隐藏价格##tw_Hide price when hovering item", ref base.Settings.HidePriceOnHover);
		float maxVal = base.Settings.DisplayCurrency switch
		{
			0 => 100f,
			1 => 200f,
			_ => 1000f,
		};
		string unit = base.Settings.DisplayCurrency switch
		{
			0 => "div",
			1 => "ex",
			_ => "c",
		};
		base.Settings.MinValueEx = Math.Clamp(base.Settings.MinValueEx, 0f, maxVal);
		changed |= ImGui.SliderFloat("最低显示价值 (" + unit + ")##threshold", ref base.Settings.MinValueEx, 0f, maxVal, "%.2f " + unit);
		changed |= ImGui.Checkbox("显示调试信息（方框与诊断）##tw_Show Debug Info (Draw Boxes & Diagnostics)", ref base.Settings.ShowDebugInfo);
		ImGui.Separator();
		ImGui.Text("显示通货");
		if (ImGui.RadioButton("混沌 (c)##SV_Chaos", base.Settings.DisplayCurrency == 2))
		{
			base.Settings.DisplayCurrency = 2;
			changed = true;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton("崇高 (ex)##SV_Exalted", base.Settings.DisplayCurrency == 1))
		{
			base.Settings.DisplayCurrency = 1;
			changed = true;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton("神圣 (div)##SV_Divine", base.Settings.DisplayCurrency == 0))
		{
			base.Settings.DisplayCurrency = 0;
			changed = true;
		}
		changed |= ImGui.SliderFloat("字体比例##tw_Font Scale", ref base.Settings.PriceFontScale, 0.5f, 2f, "%.2f");
		changed |= ImGui.SliderFloat("水平位移##tw_Horizontal Offset", ref base.Settings.PriceOffsetX, -50f, 50f);
		changed |= ImGui.SliderFloat("垂直位移##tw_Vertical Offset", ref base.Settings.PriceOffsetY, -50f, 50f);
		changed |= ImGui.ColorEdit4("文字颜色##tw_Text Color", ref base.Settings.TextColor);
		ImGui.Separator();
		ImGui.Text("价格来源");
		int prevSource = base.Settings.PriceSource;
		if (ImGui.RadioButton("poe2scout##SV_Scout", base.Settings.PriceSource == 1))
		{
			base.Settings.PriceSource = 1;
			changed = true;
		}
		ImGui.SameLine();
		if (ImGui.RadioButton("poe.ninja##SV_Ninja", base.Settings.PriceSource == 0))
		{
			base.Settings.PriceSource = 0;
			changed = true;
		}
		changed |= ImGui.InputText("赛季##tw_League", ref base.Settings.League, 64u);
		if (changed | ImGui.SliderInt("刷新间隔（分钟）##tw_Refresh interval (min)", ref base.Settings.RefreshIntervalMin, 1, 120))
		{
			((PCore<StashValueSettings>)(object)this).SaveSettings();
			nextScanUtc = DateTime.MinValue;
			if (base.Settings.PriceSource != prevSource)
			{
				PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
				PoeNinjaPriceFetcher.ForceRefresh(base.DllDirectory, ignoreCooldown: true);
			}
		}
		if (ImGui.Button("立即刷新价格##tw_Refresh prices now"))
		{
			PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
			PoeNinjaPriceFetcher.ForceRefresh(base.DllDirectory, ignoreCooldown: true);
		}
		ImGui.SameLine();
		if (PoeNinjaPriceFetcher.IsFetching)
		{
			ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.2f, 1f), "加载中...");
		}
		else if (PoeNinjaPriceFetcher.LastFetchUtc > DateTime.MinValue)
		{
			int mins = Math.Max(0, (int)(DateTime.UtcNow - PoeNinjaPriceFetcher.LastFetchUtc).TotalMinutes);
			string active = (PoeNinjaPriceFetcher.ActiveSource == 0) ? "poe.ninja" : "poe2scout";
			ImGui.TextColored(new Vector4(0.5f, 0.85f, 0.5f, 1f), $"{PoeNinjaPriceFetcher.LoadedItemCount} 个物品 | {mins} 分钟前 ({active}, 路径索引:{PoeNinjaPriceFetcher.MetadataIndexCount})");
		}
		double divC = PoeNinjaPriceFetcher.GetChaosPerDivine();
		double exC = PoeNinjaPriceFetcher.GetChaosPerExalted();
		double divEx = (exC > 0.0) ? (divC / exC) : 0.0;
		ImGui.TextColored(new Vector4(0.75f, 0.85f, 1f, 1f), $"当前汇率：1 D = {divC:0.##} c | 1 Ex = {exC:0.###} c | 1 D = {divEx:0.#} Ex | 槽位偏移：+0x{detectedItemOffset:X}");
		if (!string.IsNullOrEmpty(PoeNinjaPriceFetcher.LastError))
		{
			ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), "最近接口错误：" + PoeNinjaPriceFetcher.LastError);
		}
	}

	private void DrawDebugWindow()
	{
		ImGui.Begin("仓库估价调试");
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (gameUi != null)
		{
			ImGui.Text($"LeftPanel: {((IntPtr)((RemoteObjectBase)gameUi.LeftPanel).Address).ToString("X")} | Visible: {gameUi.LeftPanel.IsVisible} | Slots: {cachedLeftSlots.Count}");
			ImGui.Text($"RightPanel: {((IntPtr)((RemoteObjectBase)gameUi.RightPanel).Address).ToString("X")} | Visible: {gameUi.RightPanel.IsVisible} | Slots: {cachedRightSlots.Count}");
			ImGui.Text($"Detected item offset: +0x{detectedItemOffset:X} ({detectedItemOffset})");
		}
		else
		{
			ImGui.Text("游戏界面未加载");
		}
		ServerData serverDataObject = Core.States.InGameStateObject.CurrentAreaInstance.ServerDataObject;
		if (serverDataObject != null)
		{
			Dictionary<InventoryName, nint> dictionary = typeof(ServerData).GetProperty("PlayerInventories", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(serverDataObject) as Dictionary<InventoryName, nint>;
			ImGui.Text("PlayerInventories: " + ((dictionary != null) ? "已找到" : "未找到"));
			if (dictionary != null)
			{
				foreach (KeyValuePair<InventoryName, nint> item in dictionary)
				{
					ImGui.Text($"Inv {item.Key} ({(int)item.Key}): {((IntPtr)item.Value).ToString("X")}");
				}
				if (stashInventory != null)
				{
					ImGui.Text("Stash Inventory Address: " + ((IntPtr)((RemoteObjectBase)stashInventory).Address).ToString("X"));
					ImGui.Text($"Stash Inventory Items: {stashInventory.Items.Count}");
				}
			}
		}
		else
		{
			ImGui.Text("服务器数据未加载");
		}
		ImGui.End();
	}

	public override void DrawUI()
	{
		if ((int)Core.States.GameCurrentState != 4)
		{
			return;
		}
		PoeNinjaPriceFetcher.Configure(base.Settings.PriceSource, base.Settings.League ?? string.Empty, base.Settings.RefreshIntervalMin);
		PoeNinjaPriceFetcher.RefreshIfNeeded();
		if (base.Settings.ShowDebugInfo)
		{
			DrawDebugWindow();
		}
		if (!base.Settings.ShowOverlay && !base.Settings.ShowInventoryOverlay && !base.Settings.ShowDebugInfo)
		{
			return;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (gameUi == null || ((RemoteObjectBase)gameUi).Address == IntPtr.Zero || !EnsureReflection())
		{
			return;
		}

		nint leftAddr = (gameUi.LeftPanel.IsVisible && (base.Settings.ShowOverlay || base.Settings.ShowDebugInfo)) ? ((RemoteObjectBase)gameUi.LeftPanel).Address : IntPtr.Zero;
		nint rightAddr = (gameUi.RightPanel.IsVisible && (base.Settings.ShowInventoryOverlay || base.Settings.ShowDebugInfo)) ? ((RemoteObjectBase)gameUi.RightPanel).Address : IntPtr.Zero;

		if (leftAddr != lastLeftAddr || rightAddr != lastRightAddr)
		{
			lastLeftAddr = leftAddr;
			lastRightAddr = rightAddr;
			nextScanUtc = DateTime.MinValue;
		}

		DateTime utcNow = DateTime.UtcNow;
		if (utcNow >= nextScanUtc)
		{
			nextScanUtc = utcNow.AddMilliseconds(150.0);
			cachedLeftSlots = (leftAddr != IntPtr.Zero) ? ScanSlots(leftAddr) : new List<SlotInfo>();
			cachedRightSlots = (rightAddr != IntPtr.Zero) ? ScanSlots(rightAddr) : new List<SlotInfo>();
		}

		Vector2 mousePos = ImGui.GetIO().MousePos;
		bool anyHovered = IsAnySlotHovered(cachedLeftSlots, mousePos) || IsAnySlotHovered(cachedRightSlots, mousePos);
		bool hideOnHoverActive = base.Settings.HidePriceOnHover && anyHovered;

		if (leftAddr != IntPtr.Zero)
		{
			DrawSlots(cachedLeftSlots, base.Settings.ShowDebugInfo, base.Settings.ShowOverlay, hideOnHoverActive);
		}
		if (rightAddr != IntPtr.Zero)
		{
			DrawSlots(cachedRightSlots, base.Settings.ShowDebugInfo, base.Settings.ShowInventoryOverlay, hideOnHoverActive);
		}
	}

	private static bool IsAnySlotHovered(List<SlotInfo> slots, Vector2 mousePos)
	{
		for (int i = 0; i < slots.Count; i++)
		{
			SlotInfo s = slots[i];
			if (mousePos.X >= s.Pos.X && mousePos.X <= s.Pos.X + s.Size.X && mousePos.Y >= s.Pos.Y && mousePos.Y <= s.Pos.Y + s.Size.Y)
			{
				return true;
			}
		}
		return false;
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

	private nint ReadIntPtrAt(nint addr)
	{
		try
		{
			return (readIntPtrMethod?.Invoke(handleObj, new object[1] { addr }) is nint ptr) ? ptr : IntPtr.Zero;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}

	private bool TryReadValidatedItemAddress(nint elementAddr, out nint itemAddr)
	{
		itemAddr = IntPtr.Zero;
		if (elementAddr == IntPtr.Zero)
		{
			return false;
		}
		nint first = ReadIntPtrAt(elementAddr + detectedItemOffset);
		if (first != IntPtr.Zero && PluginUiElementReflection.TryValidateItemAddress(first, out _, out _))
		{
			itemAddr = first;
			return true;
		}
		foreach (int known in KnownItemAddressOffsets)
		{
			if (known == detectedItemOffset)
			{
				continue;
			}
			nint candidate = ReadIntPtrAt(elementAddr + known);
			if (candidate != IntPtr.Zero && PluginUiElementReflection.TryValidateItemAddress(candidate, out _, out _))
			{
				detectedItemOffset = known;
				itemAddr = candidate;
				return true;
			}
		}
		return false;
	}

	private bool TryGetSlotRect(nint elementAddr, out Vector2 pos, out Vector2 size)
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
			object obj = (uiParentsObj == null) ? null : PluginUiElementReflection.CreateUiElement(elementAddr, uiParentsObj);
			if (obj == null)
			{
				return false;
			}
			pos = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
			size = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
			return float.IsFinite(pos.X) && float.IsFinite(pos.Y) && float.IsFinite(size.X) && float.IsFinite(size.Y) && size.X > 0f && size.Y > 0f;
		}
		catch
		{
			return false;
		}
	}

	private List<SlotInfo> ScanSlots(nint panelAddr)
	{
		List<SlotInfo> list = new List<SlotInfo>();
		if (panelAddr == IntPtr.Zero)
		{
			return list;
		}
		Queue<nint> queue = new Queue<nint>();
		HashSet<nint> visited = new HashSet<nint>();
		HashSet<nint> seenItems = new HashSet<nint>();
		queue.Enqueue(panelAddr);

		while (queue.Count > 0 && visited.Count < 5000)
		{
			nint node = queue.Dequeue();
			if (node == IntPtr.Zero || !visited.Add(node))
			{
				continue;
			}
			if (!(readUiOffsetMethod?.Invoke(handleObj, new object[1] { node }) is UiElementBaseOffset val) || !UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				continue;
			}
			if (readStdVectorMethod?.Invoke(handleObj, new object[1] { val.ChildrensPtr }) is nint[] children)
			{
				foreach (nint child in children)
				{
					if (child != IntPtr.Zero)
					{
						queue.Enqueue(child);
					}
				}
			}
			if (!TryReadValidatedItemAddress(node, out nint itemPtr) || !seenItems.Add(itemPtr))
			{
				continue;
			}
			Item item = ItemModHelper.ReadFreshItem(itemPtr);
			if (item == null || string.IsNullOrEmpty(((Entity)item).Path) || !((Entity)item).Path.StartsWith("Metadata/Items", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (!TryGetSlotRect(node, out Vector2 pos, out Vector2 size))
			{
				continue;
			}
			if (TryPriceItem(item, out string valueText))
			{
				list.Add(new SlotInfo
				{
					El = node,
					Ptr = itemPtr,
					Pos = pos,
					Size = size,
					ValueText = valueText
				});
			}
		}
		return list;
	}

	private void DrawSlots(List<SlotInfo> slots, bool drawDebugBoxes, bool drawPrices, bool hideOnHoverActive)
	{
		ImDrawListPtr fg = ImGui.GetForegroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize() * base.Settings.PriceFontScale;
		foreach (SlotInfo slot in slots)
		{
			if (drawDebugBoxes)
			{
				fg.AddRect(slot.Pos, slot.Pos + slot.Size, 4294902015u, 0f, (ImDrawFlags)0, 2f);
				fg.AddText(font, fontSize, slot.Pos, uint.MaxValue, "E: " + ((IntPtr)slot.Ptr).ToString("X"));
			}
			if (!drawPrices || hideOnHoverActive)
			{
				continue;
			}
			string valueText = slot.ValueText;
			if (!string.IsNullOrEmpty(valueText))
			{
				try
				{
					float textW = ImGui.CalcTextSize(valueText).X * base.Settings.PriceFontScale;
					Vector2 pos = new Vector2(slot.Pos.X + base.Settings.PriceOffsetX, slot.Pos.Y + slot.Size.Y - fontSize + base.Settings.PriceOffsetY);
					fg.AddRectFilled(pos - new Vector2(3f, 1f), pos + new Vector2(textW + 3f, fontSize + 1f), 2952790016u, 3f);
					fg.AddText(font, fontSize, pos + new Vector2(1f, 1f), 3422552064u, valueText);
					fg.AddText(font, fontSize, pos, ImGui.ColorConvertFloat4ToU32(base.Settings.TextColor), valueText);
				}
				catch
				{
				}
			}
		}
	}

	internal static string ResolveLookupName(Rarity rarity, string fullPath, string internalPathBasename, string baseItemName, string baseInternalName, string artBasename)
	{
		// 1. Uniques: resolve via 2D art basename (language-independent)
		if ((int)rarity == 3 && !string.IsNullOrEmpty(artBasename))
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

		// 2. Language-independent MetadataPath / BaseItemTypeId
		if (!string.IsNullOrWhiteSpace(fullPath) && PoeNinjaPriceFetcher.TryResolveMetadataName(fullPath, out string metaDisplay) && !PoeNinjaPriceFetcher.IsGenericLookupName(metaDisplay))
		{
			return metaDisplay;
		}
		if (!string.IsNullOrWhiteSpace(internalPathBasename) && PoeNinjaPriceFetcher.TryResolveMetadataName(internalPathBasename, out string metaBase) && !PoeNinjaPriceFetcher.IsGenericLookupName(metaBase))
		{
			return metaBase;
		}

		// 3. Non-unique English BaseItemName / Base.InternalName (never let localized CJK overwrite English)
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

		// 4. Art basename fallback for non-uniques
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

		return !string.IsNullOrWhiteSpace(internalPathBasename) ? internalPathBasename : baseItemName;
	}

	private bool TryPriceItem(Item item, out string valueText)
	{
		valueText = string.Empty;
		Rarity rarity = (Rarity)0;
		if (((Entity)item).TryGetComponent<Mods>(out Mods modsComp, true))
		{
			rarity = modsComp.Rarity;
		}
		string baseItemName = string.Empty;
		string baseInternalName = string.Empty;
		if (((Entity)item).TryGetComponent<Base>(out Base baseComp, true))
		{
			baseItemName = baseComp.BaseItemName?.Trim() ?? string.Empty;
			baseInternalName = baseComp.InternalName?.Trim() ?? string.Empty;
		}
		string artBasename = ((Entity)item).TryGetComponent<RenderItem>(out RenderItem renderComp, true)
			? ExtractArtBasename(renderComp.ResourcePath)
			: string.Empty;
		string fullPath = ((Entity)item).Path ?? string.Empty;
		string internalPathBasename = fullPath.Contains('/') ? fullPath.Substring(fullPath.LastIndexOf('/') + 1) : fullPath;

		string lookupName = ResolveLookupName(rarity, fullPath, internalPathBasename, baseItemName, baseInternalName, artBasename);
		List<string> modLines = ItemModHelper.GetModLines(item);
		PoeNinjaPrice price = PoeNinjaPriceFetcher.GetPrice(lookupName, modLines, internalPathBasename, fullPath, null, artBasename);
		if (price == null)
		{
			return false;
		}
		int stackCount = (((Entity)item).TryGetComponent<Stack>(out Stack stackComp, true) && stackComp.Count > 1) ? stackComp.Count : 1;
		double totalChaos = price.PriceChaos * (double)stackCount;
		(double displayVal, string currency) = PoeNinjaPriceFetcher.GetDisplayPrice(new PoeNinjaPrice { PriceChaos = totalChaos }, base.Settings.DisplayCurrency);
		if (base.Settings.MinValueEx > 0f && displayVal < (double)base.Settings.MinValueEx)
		{
			return false;
		}
		valueText = FormatValue(displayVal, currency);
		return true;
	}

	private static string FormatValue(double value, string currency)
	{
		if (currency == "divine")
		{
			return value.ToString("0.00", CultureInfo.InvariantCulture) + " div";
		}
		if (currency == "chaos")
		{
			return value.ToString("0.#", CultureInfo.InvariantCulture) + " c";
		}
		return value.ToString("0.#", CultureInfo.InvariantCulture) + " ex";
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
}
