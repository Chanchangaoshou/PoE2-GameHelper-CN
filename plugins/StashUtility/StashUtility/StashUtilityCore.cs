using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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
using StashUtility.Data;
using StashUtility.Models;

namespace StashUtility;

public sealed class StashUtilityCore : PCore<StashUtilitySettings>
{
	private struct CoopDebugInfo
	{
		public bool IsCoopMode;

		public nint P1LeftPanel;

		public nint P1StashTabsContainer;

		public nint P1ActiveTab;

		public string P1Status;

		public List<string> P1TabsInfo;

		public nint P2RightPanel;

		public nint P2StashTabsContainer;

		public nint P2ActiveTab;

		public string P2Status;

		public List<string> P2TabsInfo;
	}

	private struct SinglePlayerDebugInfo
	{
		public nint LeftPanel;

		public string StashTabsPath;

		public nint StashTabsContainer;

		public nint ActiveTab;

		public string Status;
	}

	private class ModsData
	{
		[JsonProperty("DatabaseMods")]
		public List<string> DatabaseMods { get; set; } = new List<string>();

		[JsonProperty("Translations")]
		public Dictionary<string, string> Translations { get; set; } = new Dictionary<string, string>();
	}

	private object handleObj;

	private MethodInfo readStdWStringMethod;

	private object uiParentsObj;

	private object uiParentsObjP2;

	private object currentUiParentsObj;

	private MethodInfo updateCacheMethod;

	private readonly Dictionary<Type, MethodInfo> readMemoryMethods = new Dictionary<Type, MethodInfo>();

	private readonly Dictionary<Type, MethodInfo> readStdVectorMethods = new Dictionary<Type, MethodInfo>();

	private readonly Dictionary<Type, MethodInfo> tryReadMemoryMethods = new Dictionary<Type, MethodInfo>();

	private CoopDebugInfo coopDebug = new CoopDebugInfo
	{
		P1TabsInfo = new List<string>(),
		P2TabsInfo = new List<string>()
	};

	private SinglePlayerDebugInfo spDebug;

	private readonly List<string> probeLog = new List<string>();

	private string waystoneSearchTerm = string.Empty;

	private string tabletSearchTerm = string.Empty;

	private readonly Dictionary<string, string> jewelCategorySearchTerms = new Dictionary<string, string>();

	private readonly Dictionary<string, int> jewelCategorySelectedIndices = new Dictionary<string, int>();

	private readonly List<int> currentDebugPath = new List<int>();

	private string explorerRootAddressStr = string.Empty;

	private bool debugHoveredCurrentElement;

	private bool debugHoveredAllChildren;

	private int debugHoveredChildIndex = -1;

	private nint debugCurrentAddress = IntPtr.Zero;

	private readonly List<nint> debugChildrenAddresses = new List<nint>();

	private Item lastHoveredWaystone;

	private bool freezeHoveredWaystone;

	private static bool hasClearedDumpFile = false;

	private static Dictionary<string, string> MapModTranslations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static readonly Regex RangeRegex = new Regex("\\([^)]*\\)", RegexOptions.Compiled);

	private static readonly Regex DigitsRegex = new Regex("\\d+", RegexOptions.Compiled);

	private static readonly Regex CleanRegex = new Regex("[^a-zA-Z%\\s]", RegexOptions.Compiled);

	private static readonly Regex SpacesRegex = new Regex("\\s+", RegexOptions.Compiled);

	private string SettingPathname => Path.Combine(base.DllDirectory, "config", "settings.txt");

	public override void OnDisable()
	{
	}

	public override void OnEnable(bool isGameOpened)
	{
		hasClearedDumpFile = false;
		if (File.Exists(SettingPathname))
		{
			try
			{
				string text = File.ReadAllText(SettingPathname);
				base.Settings = JsonConvert.DeserializeObject<StashUtilitySettings>(text) ?? new StashUtilitySettings();
			}
			catch
			{
			}
		}
		if (base.Settings.ScanEndOffset < 1280)
		{
			base.Settings.ScanEndOffset = 1536;
		}
		if (base.Settings.TabletProfiles == null)
		{
			base.Settings.TabletProfiles = new Dictionary<string, TabletProfile>();
		}
		string[] tabletTypes = StashUtilitySettings.TabletTypes;
		foreach (string key in tabletTypes)
		{
			if (!base.Settings.TabletProfiles.ContainsKey(key))
			{
				base.Settings.TabletProfiles[key] = new TabletProfile();
			}
		}
		if (base.Settings.TabletGoodModPatterns != null && base.Settings.TabletGoodModPatterns.Count > 0)
		{
			tabletTypes = StashUtilitySettings.TabletTypes;
			foreach (string key2 in tabletTypes)
			{
				TabletProfile tabletProfile = base.Settings.TabletProfiles[key2];
				foreach (string tabletGoodModPattern in base.Settings.TabletGoodModPatterns)
				{
					if (!tabletProfile.GoodModPatterns.Contains(tabletGoodModPattern))
					{
						tabletProfile.GoodModPatterns.Add(tabletGoodModPattern);
					}
				}
			}
			base.Settings.TabletGoodModPatterns.Clear();
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		if (base.Settings.TabletBadModPatterns != null && base.Settings.TabletBadModPatterns.Count > 0)
		{
			tabletTypes = StashUtilitySettings.TabletTypes;
			foreach (string key3 in tabletTypes)
			{
				TabletProfile tabletProfile2 = base.Settings.TabletProfiles[key3];
				foreach (string tabletBadModPattern in base.Settings.TabletBadModPatterns)
				{
					if (!tabletProfile2.BadModPatterns.Contains(tabletBadModPattern))
					{
						tabletProfile2.BadModPatterns.Add(tabletBadModPattern);
					}
				}
			}
			base.Settings.TabletBadModPatterns.Clear();
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		if (base.Settings.TabletGodModPatterns != null && base.Settings.TabletGodModPatterns.Count > 0)
		{
			tabletTypes = StashUtilitySettings.TabletTypes;
			foreach (string key4 in tabletTypes)
			{
				TabletProfile tabletProfile3 = base.Settings.TabletProfiles[key4];
				foreach (string tabletGodModPattern in base.Settings.TabletGodModPatterns)
				{
					if (!tabletProfile3.GodModPatterns.Contains(tabletGodModPattern))
					{
						tabletProfile3.GodModPatterns.Add(tabletGodModPattern);
					}
				}
			}
			base.Settings.TabletGodModPatterns.Clear();
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		if (base.Settings.TabletModRequiredMinRolls != null && base.Settings.TabletModRequiredMinRolls.Count > 0)
		{
			tabletTypes = StashUtilitySettings.TabletTypes;
			foreach (string key5 in tabletTypes)
			{
				TabletProfile tabletProfile4 = base.Settings.TabletProfiles[key5];
				foreach (KeyValuePair<string, float> tabletModRequiredMinRoll in base.Settings.TabletModRequiredMinRolls)
				{
					tabletProfile4.ModRequiredMinRolls[tabletModRequiredMinRoll.Key] = tabletModRequiredMinRoll.Value;
				}
			}
			base.Settings.TabletModRequiredMinRolls.Clear();
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		if (base.Settings.BadModPatterns.Count > 0)
		{
			for (int j = 0; j < base.Settings.BadModPatterns.Count; j++)
			{
				string pattern = base.Settings.BadModPatterns[j];
				string normalizedPat = NormalizeForMatching(pattern);
				WaystoneMod waystoneMod = ModDatabase.AllWaystoneMods.FirstOrDefault((WaystoneMod dbMod) => NormalizeForMatching(dbMod.Name) == normalizedPat || dbMod.Id.Equals(pattern, StringComparison.OrdinalIgnoreCase));
				if (waystoneMod != null)
				{
					base.Settings.BadModPatterns[j] = waystoneMod.Id;
				}
			}
		}
		if (base.Settings.GoodModPatterns.Count > 0)
		{
			for (int num = 0; num < base.Settings.GoodModPatterns.Count; num++)
			{
				string pattern2 = base.Settings.GoodModPatterns[num];
				string normalizedPat2 = NormalizeForMatching(pattern2);
				WaystoneMod waystoneMod2 = ModDatabase.AllWaystoneMods.FirstOrDefault((WaystoneMod dbMod) => NormalizeForMatching(dbMod.Name) == normalizedPat2 || dbMod.Id.Equals(pattern2, StringComparison.OrdinalIgnoreCase));
				if (waystoneMod2 != null)
				{
					base.Settings.GoodModPatterns[num] = waystoneMod2.Id;
				}
			}
		}
		InitReflection();
	}

	public override void SaveSettings()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(SettingPathname);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string contents = JsonConvert.SerializeObject((object)base.Settings, (Formatting)1);
			File.WriteAllText(SettingPathname, contents);
		}
		catch
		{
		}
	}

	private void DrawMinMaxFilterTableRow(string label, string id, int maxSliderVal, ref bool filterMin, ref int minVal, ref bool filterMax, ref int maxVal)
	{
		ImGui.PushID(id);
		ImGui.TableNextRow();
		ImGui.TableNextColumn();
		ImGui.AlignTextToFramePadding();
		ImGui.Text(base.PluginText.T("stashutility.criteria." + id, label));
		ImGui.TableNextColumn();
		ImGui.Checkbox(base.PluginText.T("stashutility.min", "Min"), ref filterMin);
		if (filterMin)
		{
			ImGui.SameLine();
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt("##minval", ref minVal, 0, maxSliderVal);
		}
		ImGui.TableNextColumn();
		ImGui.Checkbox(base.PluginText.T("stashutility.max", "Max"), ref filterMax);
		if (filterMax)
		{
			ImGui.SameLine();
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt("##maxval", ref maxVal, 0, maxSliderVal);
		}
		ImGui.PopID();
	}

	public override void DrawSettings()
	{
		//IL_08d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_08d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_08d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_08db: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e04: Unknown result type (might be due to invalid IL or missing references)
		//IL_09cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_09e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0aa2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0aa4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b86: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b8b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b8e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b90: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ba1: Unknown result type (might be due to invalid IL or missing references)
		ImGui.Checkbox(base.PluginText.T("stashutility.show_in_bg", "Show Overlay When Game in Background"), ref base.Settings.ShowOverlayInBackground);
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.show_in_bg_tooltip", "If checked, the waystone highlights will remain visible even when the game window is in the background."), 35f);
		ImGui.Checkbox(base.PluginText.T("stashutility.enable_merchant_purchase", "Enable Merchant Purchase Panel Overlay"), ref base.Settings.EnableMerchantPurchasePanel);
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.enable_merchant_purchase_tooltip", "When checked, waystones and tablets in the active merchant purchase panel tab will be highlighted based on your criteria."), 35f);
		ImGui.Checkbox(base.PluginText.T("stashutility.enable_debug", "Enable Debug Settings"), ref base.Settings.EnableDebugProbe);
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.enable_debug_tooltip", "Enables advanced debugging options, interactive explorer, and hovered item inspector."), 35f);
		if (base.Settings.EnableDebugProbe)
		{
			ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
			if (gameUi != null && ((RemoteObjectBase)gameUi).Address != IntPtr.Zero)
			{
				ImGui.SeparatorText("目前的仓库处理诊断");
				if (Core.GHSettings.EnableControllerMode && ((RemoteObjectBase)gameUi.LeftPanel).Address != IntPtr.Zero)
				{
					ImGui.Text("双人合作：开启");
					ImGui.Text($"P1 LeftPanel: 0x{((IntPtr)coopDebug.P1LeftPanel).ToInt64():X}");
					ImGui.Text($"P1 StashTabsContainer: 0x{((IntPtr)coopDebug.P1StashTabsContainer).ToInt64():X}");
					ImGui.Text($"P1 ActiveTab: 0x{((IntPtr)coopDebug.P1ActiveTab).ToInt64():X}");
					ImGui.Text("P1 Status: " + coopDebug.P1Status);
					if (coopDebug.P1TabsInfo != null && coopDebug.P1TabsInfo.Count > 0 && ImGui.TreeNode("玩家一的仓库页明细##tw_P1 Tabs List Details"))
					{
						foreach (string item in coopDebug.P1TabsInfo)
						{
							ImGui.Text(item);
						}
						ImGui.TreePop();
					}
					ImGui.Separator();
					ImGui.Text($"P2 RightPanel: 0x{((IntPtr)coopDebug.P2RightPanel).ToInt64():X}");
					ImGui.Text($"P2 StashTabsContainer: 0x{((IntPtr)coopDebug.P2StashTabsContainer).ToInt64():X}");
					ImGui.Text($"P2 ActiveTab: 0x{((IntPtr)coopDebug.P2ActiveTab).ToInt64():X}");
					ImGui.Text("P2 Status: " + coopDebug.P2Status);
					if (coopDebug.P2TabsInfo != null && coopDebug.P2TabsInfo.Count > 0 && ImGui.TreeNode("玩家二的仓库页明细##tw_P2 Tabs List Details"))
					{
						foreach (string item2 in coopDebug.P2TabsInfo)
						{
							ImGui.Text(item2);
						}
						ImGui.TreePop();
					}
				}
				else
				{
					ImGui.Text("双人合作：关闭（单人）");
					ImGui.Text($"LeftPanel: 0x{((IntPtr)spDebug.LeftPanel).ToInt64():X}");
					ImGui.Text("StashTabsPath: " + spDebug.StashTabsPath);
					ImGui.Text($"StashTabsContainer: 0x{((IntPtr)spDebug.StashTabsContainer).ToInt64():X}");
					ImGui.Text($"ActiveTab: 0x{((IntPtr)spDebug.ActiveTab).ToInt64():X}");
					ImGui.Text("Status: " + spDebug.Status);
				}
				ImGui.Spacing();
			}
			debugHoveredCurrentElement = false;
			debugHoveredAllChildren = false;
			debugHoveredChildIndex = -1;
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.debug.explorer_header", "UI Path Offsets (Debug Explorer)")))
			{
				ImGui.SeparatorText(base.PluginText.T("stashutility.debug.path_nav", "Path Navigation"));
				string text = string.Join(",", currentDebugPath);
				if (base.Settings.PathString != text)
				{
					try
					{
						if (string.IsNullOrWhiteSpace(base.Settings.PathString))
						{
							currentDebugPath.Clear();
						}
						else
						{
							currentDebugPath.Clear();
							currentDebugPath.AddRange(base.Settings.PathString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse));
						}
					}
					catch
					{
					}
				}
				ImGui.InputText(base.PluginText.T("stashutility.debug.path_indices", "Path Indices"), ref base.Settings.PathString, 128u);
				ImGuiHelper.ToolTip(base.PluginText.T("stashutility.debug.path_indices_tooltip", "Comma-separated indices starting from the LeftPanel root. Edit manually or click through the explorer."), 35f);
				if (ImGui.Button(base.PluginText.T("stashutility.debug.reset_path", "Reset Path to Default")))
				{
					base.Settings.PathString = "2,0,0,0,1,1,45,0,1";
				}
				ImGui.SameLine();
				if (ImGui.Button(base.PluginText.T("stashutility.debug.dump_tree", "Dump UI Tree to File")))
				{
					ImportantUiElements gameUi2 = Core.States.InGameStateObject.GameUi;
					if (gameUi2 != null && ((RemoteObjectBase)gameUi2).Address != IntPtr.Zero)
					{
						if (handleObj == null)
						{
							InitReflection();
						}
						if (handleObj != null)
						{
							try
							{
								int[] path = base.Settings.PathString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
								nint num = ResolvePath(((RemoteObjectBase)gameUi2.LeftPanel).Address, path);
								if (num != IntPtr.Zero)
								{
									DumpUiTreeToFile(num);
								}
							}
							catch (Exception value)
							{
								Console.WriteLine($"[StashUtility] Dump error: {value}");
							}
						}
					}
				}
				ImGui.SeparatorText(base.PluginText.T("stashutility.debug.interactive_explorer", "Interactive Explorer"));
				ImGui.InputText(base.PluginText.T("stashutility.debug.custom_root", "Custom Root Address (Hex)"), ref explorerRootAddressStr, 64u);
				ImGuiHelper.ToolTip(base.PluginText.T("stashutility.debug.custom_root_tooltip", "Leave empty to use gameUi.LeftPanel.Address as root."), 35f);
				ImGui.Text(base.PluginText.T("stashutility.debug.breadcrumbs", "Breadcrumbs:"));
				ImGui.SameLine();
				if (ImGui.Button(base.PluginText.T("stashutility.debug.root", "Root")))
				{
					currentDebugPath.Clear();
					base.Settings.PathString = string.Join(",", currentDebugPath);
				}
				for (int i = 0; i < currentDebugPath.Count; i++)
				{
					ImGui.SameLine();
					ImGui.Text("->");
					ImGui.SameLine();
					if (ImGui.Button($"[{currentDebugPath[i]}]##path_{i}"))
					{
						List<int> collection = currentDebugPath.Take(i + 1).ToList();
						currentDebugPath.Clear();
						currentDebugPath.AddRange(collection);
						base.Settings.PathString = string.Join(",", currentDebugPath);
					}
				}
				nint explorerRootAddress = GetExplorerRootAddress();
				nint num2 = explorerRootAddress;
				bool flag = true;
				int num3 = -1;
				for (int j = 0; j < currentDebugPath.Count; j++)
				{
					if (num2 == IntPtr.Zero)
					{
						flag = false;
						num3 = j;
						break;
					}
					UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num2);
					nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
					int num4 = currentDebugPath[j];
					if (num4 < 0 || num4 >= array.Length)
					{
						flag = false;
						num3 = j;
						break;
					}
					num2 = array[num4];
				}
				debugCurrentAddress = num2;
				if (explorerRootAddress == IntPtr.Zero)
				{
					ImGui.TextColored(new Vector4(1f, 0f, 0f, 1f), base.PluginText.T("stashutility.debug.root_null", "Root address is null. (Game UI not loaded?)"));
				}
				else if (!flag)
				{
					ImGui.TextColored(new Vector4(1f, 0f, 0f, 1f), base.PluginText.F("stashutility.debug.path_failed", "Path resolution failed at index step {0}.", new object[1] { num3 }));
				}
				else if (num2 != IntPtr.Zero)
				{
					UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(num2);
					string text2 = ReadStdWString(val2.StringIdPtr);
					bool flag2 = UiElementBaseFuncs.IsVisibleChecker(val2.Flags);
					ImGui.TextColored(new Vector4(0f, 1f, 0f, 1f), base.PluginText.T("stashutility.debug.path_success", "Path resolved successfully!"));
					ImGui.SameLine();
					ImGui.SmallButton(base.PluginText.T("stashutility.debug.hover_active", "Hover me to highlight active node in game"));
					if (ImGui.IsItemHovered())
					{
						debugHoveredCurrentElement = true;
					}
					ImGuiHelper.IntPtrToImGui(base.PluginText.T("stashutility.debug.active_node_addr", "Active Node Addr"), num2);
					ImGui.Text(base.PluginText.F("stashutility.debug.string_id_visible", "String ID: {0}  |  Visible: {1}", new object[2] { text2, flag2 }));
					nint[] array2 = ReadStdVector<nint>(val2.ChildrensPtr);
					ImGui.SeparatorText(base.PluginText.F("stashutility.debug.children_count", "Children ({0})", new object[1] { array2.Length }));
					ImGui.SmallButton(base.PluginText.T("stashutility.debug.hover_all_children", "Hover me to highlight all children bounds"));
					if (ImGui.IsItemHovered())
					{
						debugHoveredAllChildren = true;
					}
					if (ImGui.BeginChild("ExplorerChildrenList", new Vector2(0f, 200f), (ImGuiChildFlags)1))
					{
						debugChildrenAddresses.Clear();
						for (int k = 0; k < array2.Length; k++)
						{
							nint num5 = array2[k];
							debugChildrenAddresses.Add(num5);
							if (num5 == IntPtr.Zero)
							{
								ImGui.Text(base.PluginText.F("stashutility.debug.null_pointer", "[{0}] Null Pointer", new object[1] { k }));
								continue;
							}
							UiElementBaseOffset val3 = ReadMemory<UiElementBaseOffset>(num5);
							string value2 = ReadStdWString(val3.StringIdPtr);
							if (UiElementBaseFuncs.IsVisibleChecker(val3.Flags))
							{
								ImGui.PushStyleColor((ImGuiCol)0, new Vector4(0f, 1f, 0f, 1f));
							}
							else
							{
								ImGui.PushStyleColor((ImGuiCol)0, new Vector4(0.7f, 0.7f, 0.7f, 1f));
							}
							if (ImGui.Selectable($"[{k}] Addr: 0x{((IntPtr)num5).ToInt64():X} | ID: {value2}##child_{k}"))
							{
								currentDebugPath.Add(k);
								base.Settings.PathString = string.Join(",", currentDebugPath);
							}
							if (ImGui.IsItemHovered())
							{
								debugHoveredChildIndex = k;
							}
							ImGui.PopStyleColor();
						}
					}
					ImGui.EndChild();
				}
			}
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.debug.waystone_inspector_header", "Hovered Waystone Inspector (Debug)")))
			{
				ImGui.Checkbox(base.PluginText.T("stashutility.debug.freeze_waystone", "Freeze Hovered Waystone"), ref freezeHoveredWaystone);
				ImGui.SameLine();
				if (ImGui.Button(base.PluginText.T("stashutility.debug.clear", "Clear")))
				{
					lastHoveredWaystone = null;
				}
				if (lastHoveredWaystone != null)
				{
					ImGui.SeparatorText(base.PluginText.T("stashutility.debug.item_details", "Item Details"));
					ImGuiHelper.IntPtrToImGui(base.PluginText.T("stashutility.debug.entity_address", "Entity Address"), ((RemoteObjectBase)lastHoveredWaystone).Address);
					ImGuiHelper.DisplayTextAndCopyOnClick("Path: " + ((Entity)lastHoveredWaystone).Path, ((Entity)lastHoveredWaystone).Path);
					Base val4 = default;
					if (((Entity)lastHoveredWaystone).TryGetComponent<Base>(out val4, true))
					{
						ImGuiHelper.DisplayTextAndCopyOnClick("Base Name: " + val4.BaseItemName, val4.BaseItemName);
						ImGuiHelper.DisplayTextAndCopyOnClick("Internal Name: " + val4.InternalName, val4.InternalName);
					}
					Mods val5 = default;
					if (((Entity)lastHoveredWaystone).TryGetComponent<Mods>(out val5, true))
					{
						ImGui.Text($"Rarity: {val5.Rarity}");
						if (val5.ImplicitMods.Count > 0 && ImGui.TreeNode("隐性词缀##tw_Implicit Mods"))
						{
							foreach (var implicitMod in val5.ImplicitMods)
							{
								ImGui.Text($"{implicitMod.Item1}: ({implicitMod.Item2.Item1}, {implicitMod.Item2.Item2})");
							}
							ImGui.TreePop();
						}
						if (val5.ExplicitMods.Count > 0 && ImGui.TreeNode("显性词缀##tw_Explicit Mods"))
						{
							foreach (var explicitMod in val5.ExplicitMods)
							{
								ImGui.Text($"{explicitMod.Item1}: ({explicitMod.Item2.Item1}, {explicitMod.Item2.Item2})");
							}
							ImGui.TreePop();
						}
						if (val5.EnchantMods.Count > 0 && ImGui.TreeNode("附魔词缀##tw_Enchant Mods"))
						{
							foreach (var enchantMod in val5.EnchantMods)
							{
								ImGui.Text($"{enchantMod.Item1}: ({enchantMod.Item2.Item1}, {enchantMod.Item2.Item2})");
							}
							ImGui.TreePop();
						}
						Dictionary<GameStats, int> statsFromMods = GetStatsFromMods(val5);
						if (statsFromMods.Count > 0)
						{
							ImGuiHelper.StatsWidget(statsFromMods, "Stats From Mods");
						}
					}
					ObjectMagicProperties val6 = default;
					if (((Entity)lastHoveredWaystone).TryGetComponent<ObjectMagicProperties>(out val6, true) && val6.ModStats.Count > 0)
					{
						ImGuiHelper.StatsWidget(val6.ModStats, "Stats From Magic Properties");
					}
					Mods val7 = default;
					if (((Entity)lastHoveredWaystone).TryGetComponent<Mods>(out val7, true))
					{
						List<(string, (float, float))> list = val7.ImplicitMods.Concat(val7.ExplicitMods).Concat(val7.EnchantMods).ToList();
						if (list.Count > 0 && ImGui.TreeNode("原始词缀数据（用于比对）##tw_Raw Game Memory Mods (For Matching)"))
						{
							foreach (var item3 in list)
							{
								ImGui.Text("Raw ID: " + item3.Item1);
							}
							ImGui.TreePop();
						}
					}
					ImGui.SeparatorText(base.PluginText.T("stashutility.debug.advanced", "Advanced"));
					if (ImGui.Button(base.PluginText.T("stashutility.debug.dump_full_memory", "Dump Full Memory To File")))
					{
						DumpAllWaystonesMemory(lastHoveredWaystone);
					}
					FieldInfo field = typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic);
					if (field != null && field.GetValue(lastHoveredWaystone) is ConcurrentDictionary<string, nint> concurrentDictionary && ImGui.TreeNode("所有元件（原始地址）##tw_All Components (Raw Addresses)"))
					{
						foreach (KeyValuePair<string, nint> item4 in concurrentDictionary)
						{
							ImGuiHelper.IntPtrToImGui(item4.Key, item4.Value);
						}
						ImGui.TreePop();
					}
				}
				else
				{
					ImGui.TextColored(new Vector4(1f, 1f, 0f, 1f), base.PluginText.T("stashutility.debug.hover_hint", "Hover over a waystone in your Stash Tab to inspect it."));
				}
			}
		}
		ImGui.Checkbox(base.PluginText.T("stashutility.enable_waystone_manager", "Enable Waystone Manager"), ref base.Settings.EnableWaystoneManager);
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.enable_waystone_manager_tooltip", "Enables or disables highlighting of waystones."), 35f);
		if (base.Settings.EnableWaystoneManager)
		{
			ImGui.Indent();
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.waystone_criteria_header", "Waystone Highlight Criteria (Normal)")))
			{
				ImGui.SliderInt(base.PluginText.T("stashutility.min_tier", "Min Tier"), ref base.Settings.MinTier, 1, 16);
				ImGuiHelper.ToolTip(base.PluginText.T("stashutility.min_tier_tooltip", "Minimum Waystone Tier to highlight (Normal rarity is always ignored if Hide Normal Waystones is checked)."), 35f);
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_revives", "Filter Revives"), ref base.Settings.FilterMaxRevives);
				if (base.Settings.FilterMaxRevives)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.max_revives", "Max Revives Allowed##val"), ref base.Settings.MaxRevivesAvailable, 0, 5);
				}
				if (ImGui.BeginTable("FiltersTable", 3, (ImGuiTableFlags)2097280))
				{
					ImGui.TableSetupColumn(base.PluginText.T("stashutility.table.criteria", "Criteria"), (ImGuiTableColumnFlags)16, 180f);
					ImGui.TableSetupColumn(base.PluginText.T("stashutility.table.min_limit", "Minimum Limit"), (ImGuiTableColumnFlags)16, 190f);
					ImGui.TableSetupColumn(base.PluginText.T("stashutility.table.max_limit", "Maximum Limit"), (ImGuiTableColumnFlags)16, 190f);
					DrawMinMaxFilterTableRow("Explicit Mods", "ExplicitMods", 10, ref base.Settings.FilterMinExplicitMods, ref base.Settings.MinExplicitMods, ref base.Settings.FilterMaxExplicitMods, ref base.Settings.MaxExplicitMods);
					DrawMinMaxFilterTableRow("Item Rarity", "ItemRarity", 200, ref base.Settings.FilterMinItemRarity, ref base.Settings.MinItemRarity, ref base.Settings.FilterMaxItemRarity, ref base.Settings.MaxItemRarity);
					DrawMinMaxFilterTableRow("Pack Size", "PackSize", 100, ref base.Settings.FilterMinPackSize, ref base.Settings.MinPackSize, ref base.Settings.FilterMaxPackSize, ref base.Settings.MaxPackSize);
					DrawMinMaxFilterTableRow("Monster Rarity", "MonsterRarity", 100, ref base.Settings.FilterMinMonsterRarity, ref base.Settings.MinMonsterRarity, ref base.Settings.FilterMaxMonsterRarity, ref base.Settings.MaxMonsterRarity);
					DrawMinMaxFilterTableRow("Monster Effectiveness", "MonsterEffectiveness", 100, ref base.Settings.FilterMinMonsterEffectiveness, ref base.Settings.MinMonsterEffectiveness, ref base.Settings.FilterMaxMonsterEffectiveness, ref base.Settings.MaxMonsterEffectiveness);
					DrawMinMaxFilterTableRow("Waystone Drop Chance", "DropChance", 300, ref base.Settings.FilterMinWaystoneDropChance, ref base.Settings.MinWaystoneDropChance, ref base.Settings.FilterMaxWaystoneDropChance, ref base.Settings.MaxWaystoneDropChance);
					ImGui.EndTable();
				}
			}
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.waystone_mod_manager_header", "Waystone Mod Filter Manager")))
			{
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_bad_mods_only_on_highlighted", "Only Filter Bad Mods on Criteria-Meeting Waystones"), ref base.Settings.FilterBadModsOnlyOnHighlighted);
				ImGuiHelper.ToolTip(base.PluginText.T("stashutility.filter_bad_mods_tooltip", "When checked, bad mod filtering is only applied to waystones that already meet the Tier and other active numerical criteria."), 35f);
				if (ImGui.BeginCombo(base.PluginText.T("stashutility.add_waystone_mod", "Add Waystone Mod"), base.PluginText.T("stashutility.select_from_database", "Select from database...")))
				{
					ImGui.InputTextWithHint("##searchWaystone", base.PluginText.T("stashutility.search_database", "Search database..."), ref waystoneSearchTerm, 64u);
					foreach (WaystoneMod item5 in ModDatabase.AllWaystoneMods.Where((WaystoneMod m) => m.Name.Contains(waystoneSearchTerm, StringComparison.OrdinalIgnoreCase) || m.Id.Contains(waystoneSearchTerm, StringComparison.OrdinalIgnoreCase)).ToList())
					{
						if (ImGui.Selectable(item5.Name + "##" + item5.Id) && !base.Settings.BadModPatterns.Contains(item5.Id) && !base.Settings.GoodModPatterns.Contains(item5.Id))
						{
							base.Settings.BadModPatterns.Add(item5.Id);
							((PCore<StashUtilitySettings>)this).SaveSettings();
						}
					}
					ImGui.EndCombo();
				}
				DrawModListUI(base.PluginText.T("stashutility.bad_mods_title", "BAD WAYSTONE MODS (RED HIGHLIGHT)"), base.Settings.BadModPatterns, base.Settings.GoodModPatterns, new Vector4(1f, 0.4f, 0.4f, 1f), isCurrentlyBad: true);
				DrawModListUI(base.PluginText.T("stashutility.good_mods_title", "GOOD WAYSTONE MODS (GREEN HIGHLIGHT)"), base.Settings.GoodModPatterns, base.Settings.BadModPatterns, new Vector4(0.4f, 1f, 0.4f, 1f), isCurrentlyBad: false);
			}
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.waystone_great_conditions_header", "Waystone GREAT Highlight Conditions")))
			{
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_explicit_mods", "Filter Great Min Explicit Mods Count"), ref base.Settings.FilterGreatExplicitMods);
				if (base.Settings.FilterGreatExplicitMods)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.min_great_explicit_mods", "Min Great Explicit Mods"), ref base.Settings.MinGreatExplicitMods, 0, 10);
				}
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_max_explicit_mods", "Filter Great Max Explicit Mods Count"), ref base.Settings.FilterGreatMaxExplicitMods);
				if (base.Settings.FilterGreatMaxExplicitMods)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.max_great_explicit_mods", "Max Great Explicit Mods"), ref base.Settings.MaxGreatExplicitMods, 0, 10);
				}
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_rarity", "Filter Great Item Rarity"), ref base.Settings.FilterGreatRarity);
				if (base.Settings.FilterGreatRarity)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.min_great_rarity", "Min Great Rarity (%)"), ref base.Settings.MinGreatRarity, 0, 200);
				}
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_pack_size", "Filter Great Pack Size"), ref base.Settings.FilterGreatPackSize);
				if (base.Settings.FilterGreatPackSize)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.min_great_pack_size", "Min Great Pack Size (%)"), ref base.Settings.MinGreatPackSize, 0, 100);
				}
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_monster_rarity", "Filter Great Monster Rarity"), ref base.Settings.FilterGreatMonstRarity);
				if (base.Settings.FilterGreatMonstRarity)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.min_great_monster_rarity", "Min Great Monster Rarity (%)"), ref base.Settings.MinGreatMonstRarity, 0, 100);
				}
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_monster_effectiveness", "Filter Great Monster Effectiveness"), ref base.Settings.FilterGreatEffect);
				if (base.Settings.FilterGreatEffect)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.min_great_monster_effectiveness", "Min Great Effectiveness (%)"), ref base.Settings.MinGreatEffect, 0, 100);
				}
				ImGui.Checkbox(base.PluginText.T("stashutility.filter_great_waystone_drop_chance", "Filter Great Waystone Drop Chance"), ref base.Settings.FilterGreatDropChance);
				if (base.Settings.FilterGreatDropChance)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					ImGui.SliderInt(base.PluginText.T("stashutility.min_great_waystone_drop_chance", "Min Great Drop Chance (%)"), ref base.Settings.MinGreatDropChance, 0, 300);
				}
			}
			ImGui.Unindent();
		}
		ImGui.Checkbox(base.PluginText.T("stashutility.enable_tablet_manager", "Enable Tablet Manager"), ref base.Settings.EnableTabletManager);
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.enable_tablet_manager_tooltip", "Enables or disables highlighting of precursor/breach tablets."), 35f);
		if (base.Settings.EnableTabletManager)
		{
			ImGui.Indent();
			ImGui.Checkbox(base.PluginText.T("stashutility.disable_bad_tablet_highlight", "Disable Bad Tablet Highlight"), ref base.Settings.DisableBadTabletHighlight);
			ImGui.Unindent();
		}
		if (base.Settings.EnableTabletManager)
		{
			ImGui.Indent();
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.tablet_mod_manager_header", "Tablet Mod Filter Manager")))
			{
				ImGui.SetNextItemWidth(150f);
				if (ImGui.SliderInt(base.PluginText.T("stashutility.min_tablet_mods_to_highlight", "Min Good Mods To Highlight"), ref base.Settings.MinTabletGoodModsToHighlight, 1, 5))
				{
					((PCore<StashUtilitySettings>)this).SaveSettings();
				}
				ImGui.SetNextItemWidth(150f);
				if (ImGui.SliderInt(base.PluginText.T("stashutility.min_good_mods_to_ignore_bad", "Min Good Mods To Ignore Bad"), ref base.Settings.MinGoodModsToIgnoreBad, 0, 6))
				{
					((PCore<StashUtilitySettings>)this).SaveSettings();
				}
				ImGuiHelper.ToolTip(base.PluginText.T("stashutility.min_good_mods_to_ignore_bad_tooltip", "If a tablet has this many good mods, it will ignore any bad mods and still be highlighted as Good/Great."), 35f);
				if (ImGui.Checkbox(base.PluginText.T("stashutility.filter_tablet_great", "Filter Tablet Great Status"), ref base.Settings.FilterTabletGreat))
				{
					((PCore<StashUtilitySettings>)this).SaveSettings();
				}
				if (base.Settings.FilterTabletGreat)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					if (ImGui.SliderInt(base.PluginText.T("stashutility.min_good_tablet_mods", "Min Good Tablet Mods Count"), ref base.Settings.MinTabletGoodMods, 1, 5))
					{
						((PCore<StashUtilitySettings>)this).SaveSettings();
					}
				}
				ImGui.Spacing();
				if (ImGui.BeginTabBar("TabletMechanicsTabs"))
				{
					string[] tabletTypes = StashUtilitySettings.TabletTypes;
					foreach (string text3 in tabletTypes)
					{
						string text4 = text3;
						string text5 = text3.Replace(" ", "");
						if (!ImGui.BeginTabItem(base.PluginText.T("stashutility.tablet.category." + text5, text4)))
						{
							continue;
						}
						TabletProfile profile = base.Settings.TabletProfiles[text3];
						Func<TabletMod, bool> predicate = text3 switch
						{
							"Breach Tablet" => (Func<TabletMod, bool>)((TabletMod m) => m.Category == "General" || m.Category == "Breach"), 
							"Expedition Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Expedition", 
							"Delirium Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Delirium", 
							"Ritual Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Ritual", 
							"Abyss Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Abyss", 
							"Temple Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Temple" || m.Category == "Incursion", 
							"Overseer Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Overseer", 
							"Irradiated Tablet" => (TabletMod m) => m.Category == "General" || m.Category == "Irradiated", 
							_ => (TabletMod m) => m.Category == "General", 
						};
						List<TabletMod> source = ModDatabase.AllTabletMods.Where(predicate).ToList();
						ImGui.InputTextWithHint("##search" + text5, base.PluginText.F("stashutility.tablet.search_category", "Search {0} Mods...", new object[1] { text4 }), ref tabletSearchTerm, 64u);
						List<TabletMod> source2 = source.Where((TabletMod m) => m.Name.Contains(tabletSearchTerm, StringComparison.OrdinalIgnoreCase) || m.Id.Contains(tabletSearchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
						List<TabletMod> list2 = source2.Where((TabletMod m) => m.Affix == "prefix").ToList();
						List<TabletMod> list3 = source2.Where((TabletMod m) => m.Affix == "suffix").ToList();
						if (ImGui.BeginTable("Table_" + text5, 2, (ImGuiTableFlags)25088))
						{
							ImGui.TableSetupColumn(base.PluginText.T("stashutility.tablet.prefixes", "Base Prefixes"));
							ImGui.TableSetupColumn(base.PluginText.T("stashutility.tablet.suffixes", "Base Suffixes"));
							ImGui.TableHeadersRow();
							ImGui.TableNextRow();
							ImGui.TableSetColumnIndex(0);
							if (ImGui.BeginChild("ChildPrefix_" + text5, new Vector2(0f, 300f), (ImGuiChildFlags)0))
							{
								foreach (TabletMod item6 in list2)
								{
									DrawModConfigRow(profile, text5, item6);
								}
							}
							ImGui.EndChild();
							ImGui.TableSetColumnIndex(1);
							if (ImGui.BeginChild("ChildSuffix_" + text5, new Vector2(0f, 300f), (ImGuiChildFlags)0))
							{
								foreach (TabletMod item7 in list3)
								{
									DrawModConfigRow(profile, text5, item7);
								}
							}
							ImGui.EndChild();
							ImGui.EndTable();
						}
						ImGui.EndTabItem();
					}
					ImGui.EndTabBar();
				}
			}
			ImGui.Unindent();
		}
		ImGui.Checkbox(base.PluginText.T("stashutility.enable_jewel_manager", "Enable Jewel Manager"), ref base.Settings.EnableJewelManager);
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.enable_jewel_manager_tooltip", "Enables or disables highlighting of Jewels in stash tabs."), 35f);
		if (base.Settings.EnableJewelManager)
		{
			ImGui.Indent();
			if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.jewel_mod_manager_header", "Jewel Mod Filter Manager")))
			{
				if (ImGui.Checkbox(base.PluginText.T("stashutility.filter_jewel_great", "Filter Jewel Great Status"), ref base.Settings.FilterJewelGreat))
				{
					((PCore<StashUtilitySettings>)this).SaveSettings();
				}
				if (base.Settings.FilterJewelGreat)
				{
					ImGui.SameLine();
					ImGui.SetCursorPosX(300f);
					ImGui.SetNextItemWidth(150f);
					if (ImGui.SliderInt(base.PluginText.T("stashutility.min_good_jewel_mods", "Min Good Jewel Mods Count"), ref base.Settings.MinJewelGoodMods, 1, 4))
					{
						((PCore<StashUtilitySettings>)this).SaveSettings();
					}
				}
				ImGui.Spacing();
				if (ImGui.BeginTabBar("JewelCategoryTabs"))
				{
					foreach (KeyValuePair<string, Func<JewelMod, bool>> item8 in new Dictionary<string, Func<JewelMod, bool>>
					{
						{
							"Sapphire",
							(JewelMod m) => m.Category == "Sapphire"
						},
						{
							"Ruby",
							(JewelMod m) => m.Category == "Ruby"
						},
						{
							"Emerald",
							(JewelMod m) => m.Category == "Emerald"
						},
						{
							"Diamond",
							(JewelMod m) => m.Category == "Diamond"
						},
						{
							"Time-Lost Sapphire",
							(JewelMod m) => m.Category == "Time-Lost Sapphire"
						},
						{
							"Time-Lost Ruby",
							(JewelMod m) => m.Category == "Time-Lost Ruby"
						},
						{
							"Time-Lost Emerald",
							(JewelMod m) => m.Category == "Time-Lost Emerald"
						},
						{
							"Time-Lost Diamond",
							(JewelMod m) => m.Category == "Time-Lost Diamond"
						}
					})
					{
						if (!ImGui.BeginTabItem(item8.Key))
						{
							continue;
						}
						string key = item8.Key;
						List<JewelMod> list4 = ModDatabase.AllJewelMods.Where(item8.Value).ToList();
						if (!base.Settings.JewelCategoryGroups.TryGetValue(key, out var value3) || value3 == null)
						{
							value3 = new List<JewelGroup>();
							base.Settings.JewelCategoryGroups[key] = value3;
						}
						if (value3.Count == 0)
						{
							JewelGroup jewelGroup = new JewelGroup
							{
								Name = "Default Profile",
								MinMatchCount = base.Settings.MinJewelGoodModsToHighlight
							};
							HashSet<string> catModIds = list4.Select((JewelMod m) => m.Id).ToHashSet();
							jewelGroup.ModPatternIds = base.Settings.JewelGoodModPatterns.Where((string id) => catModIds.Contains(id)).ToList();
							foreach (string modPatternId in jewelGroup.ModPatternIds)
							{
								if (base.Settings.JewelModRequiredMinRolls.TryGetValue(modPatternId, out var value4))
								{
									jewelGroup.ModRequiredMinRolls[modPatternId] = value4;
								}
							}
							value3.Add(jewelGroup);
							((PCore<StashUtilitySettings>)this).SaveSettings();
						}
						if (ImGui.Button("+ Add New Profile Group##add_group_" + key))
						{
							value3.Add(new JewelGroup
							{
								Name = $"Profile Group {value3.Count + 1}",
								MinMatchCount = 2
							});
							((PCore<StashUtilitySettings>)this).SaveSettings();
						}
						ImGui.Separator();
						for (int num7 = 0; num7 < value3.Count; num7++)
						{
							JewelGroup group = value3[num7];
							ImGui.PushID("Group_" + key + "_" + group.Id);
							string value5 = (string.IsNullOrWhiteSpace(group.Name) ? $"Group {num7 + 1}" : group.Name);
							if (ImGui.CollapsingHeader($"{value5} (Min Match: {group.MinMatchCount})##header_{group.Id}", (ImGuiTreeNodeFlags)32))
							{
								ImGui.Indent(10f);
								string name = group.Name ?? string.Empty;
								ImGui.SetNextItemWidth(180f);
								if (ImGui.InputText("Group Name##name_" + group.Id, ref name, 50u))
								{
									group.Name = name;
									((PCore<StashUtilitySettings>)this).SaveSettings();
								}
								ImGui.SameLine();
								ImGui.SetNextItemWidth(140f);
								int minMatchCount = group.MinMatchCount;
								if (ImGui.SliderInt("Min Match##min_" + group.Id, ref minMatchCount, 1, 4))
								{
									group.MinMatchCount = minMatchCount;
									((PCore<StashUtilitySettings>)this).SaveSettings();
								}
								if (value3.Count > 1)
								{
									ImGui.SameLine();
									if (ImGui.Button("Delete Group##del_" + group.Id))
									{
										value3.RemoveAt(num7);
										((PCore<StashUtilitySettings>)this).SaveSettings();
										ImGui.Unindent(10f);
										ImGui.PopID();
										break;
									}
								}
								string text6 = key + "_" + group.Id;
								if (!jewelCategorySearchTerms.ContainsKey(text6))
								{
									jewelCategorySearchTerms[text6] = string.Empty;
								}
								if (!jewelCategorySelectedIndices.ContainsKey(text6))
								{
									jewelCategorySelectedIndices[text6] = 0;
								}
								string filter = jewelCategorySearchTerms[text6];
								List<JewelMod> list5 = (string.IsNullOrWhiteSpace(filter) ? list4 : list4.Where((JewelMod m) => m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || m.Id.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList());
								ImGui.SetNextItemWidth(220f);
								if (ImGui.InputText("Search Mod##search_" + text6, ref filter, 100u))
								{
									jewelCategorySearchTerms[text6] = filter;
									jewelCategorySelectedIndices[text6] = 0;
								}
								if (list5.Count > 0)
								{
									int num8 = Math.Clamp(jewelCategorySelectedIndices[text6], 0, list5.Count - 1);
									string name2 = list5[num8].Name;
									ImGui.SetNextItemWidth(450f);
									if (ImGui.BeginCombo("Select Mod##combo_" + text6, name2))
									{
										for (int num9 = 0; num9 < list5.Count; num9++)
										{
											bool flag3 = num9 == num8;
											if (ImGui.Selectable(list5[num9].Name, flag3))
											{
												jewelCategorySelectedIndices[text6] = num9;
											}
											if (flag3)
											{
												ImGui.SetItemDefaultFocus();
											}
										}
										ImGui.EndCombo();
									}
									ImGui.SameLine();
									JewelMod jewelMod = list5[num8];
									if (ImGui.Button("Add Mod##add_mod_" + text6) && !group.ModPatternIds.Contains(jewelMod.Id))
									{
										group.ModPatternIds.Add(jewelMod.Id);
										((PCore<StashUtilitySettings>)this).SaveSettings();
									}
								}
								ImGui.TextColored(new Vector4(0.4f, 0.8f, 1f, 1f), $"Active Group Modifiers ({group.ModPatternIds.Count}):");
								ImGui.BeginChild("ActiveGroupMods_" + text6, new Vector2(0f, 160f), (ImGuiChildFlags)1);
								List<JewelMod> list6 = list4.Where((JewelMod m) => group.ModPatternIds.Contains(m.Id)).ToList();
								if (list6.Count == 0)
								{
									ImGui.TextDisabled("此群组尚未设置词缀。");
								}
								else
								{
									foreach (JewelMod item9 in list6)
									{
										ImGui.PushID("GrpMod_" + text6 + "_" + item9.Id);
										if (ImGui.Button(" X "))
										{
											group.ModPatternIds.Remove(item9.Id);
											((PCore<StashUtilitySettings>)this).SaveSettings();
										}
										ImGui.SameLine();
										ImGui.TextUnformatted(item9.Name);
										if (item9.MinRoll != item9.MaxRoll)
										{
											ImGui.Indent(25f);
											if (!group.ModRequiredMinRolls.ContainsKey(item9.Id))
											{
												group.ModRequiredMinRolls[item9.Id] = item9.MinRoll;
											}
											int num10 = (int)group.ModRequiredMinRolls[item9.Id];
											if (ImGui.SliderInt("Req. Min Roll##min_" + item9.Id, ref num10, (int)item9.MinRoll, (int)item9.MaxRoll))
											{
												group.ModRequiredMinRolls[item9.Id] = num10;
												((PCore<StashUtilitySettings>)this).SaveSettings();
											}
											ImGui.Unindent(25f);
										}
										ImGui.PopID();
										ImGui.Separator();
									}
								}
								ImGui.EndChild();
								ImGui.Unindent(10f);
							}
							ImGui.PopID();
							ImGui.Spacing();
						}
						ImGui.EndTabItem();
					}
					ImGui.EndTabBar();
				}
			}
			ImGui.Unindent();
		}
		if (ImGui.CollapsingHeader(base.PluginText.T("stashutility.visual_settings_header", "Overlay Visual Settings")))
		{
			ImGui.Checkbox(base.PluginText.T("stashutility.show_waystone_mod_border", "Show Waystone Mod Highlight Border"), ref base.Settings.ShowModBorder);
			ImGui.Checkbox(base.PluginText.T("stashutility.show_tablet_mod_border", "Show Tablet Mod Highlight Border"), ref base.Settings.ShowTabletModBorder);
			ImGui.Checkbox(base.PluginText.T("stashutility.show_rarity_border", "Show Rarity Corner Indicator"), ref base.Settings.ShowRarityBorder);
			if (base.Settings.ShowRarityBorder)
			{
				ImGui.SameLine();
				ImGui.SetNextItemWidth(150f);
				ImGui.SliderFloat(base.PluginText.T("stashutility.rarity_indicator_size", "Indicator Size##size"), ref base.Settings.RarityIndicatorSize, 5f, 30f);
			}
			ImGui.Checkbox(base.PluginText.T("stashutility.hide_normal_waystones", "Hide Normal (White) Waystones"), ref base.Settings.HideNormalWaystones);
			ImGui.SliderFloat(base.PluginText.T("stashutility.border_thickness", "Border Thickness"), ref base.Settings.BorderThickness, 1f, 10f);
			ImGui.SliderFloat(base.PluginText.T("stashutility.border_margin", "Border Margin"), ref base.Settings.BorderMargin, 0f, 10f);
			string[] array3 = new string[3]
			{
				base.PluginText.T("stashutility.style_solid", "Solid"),
				base.PluginText.T("stashutility.style_dashed", "Dashed"),
				base.PluginText.T("stashutility.style_dotted", "Dotted")
			};
			ImGui.Combo(base.PluginText.T("stashutility.bad_border_style", "Bad Highlight Border Style"), ref base.Settings.FrameStyleBad, array3, array3.Length);
			ImGui.Combo(base.PluginText.T("stashutility.good_border_style", "Good Highlight Border Style"), ref base.Settings.FrameStyleGood, array3, array3.Length);
			string[] array4 = new string[4]
			{
				base.PluginText.T("stashutility.pos_top_left", "Top-Left"),
				base.PluginText.T("stashutility.pos_top_right", "Top-Right"),
				base.PluginText.T("stashutility.pos_bottom_left", "Bottom-Left"),
				base.PluginText.T("stashutility.pos_bottom_right", "Bottom-Right")
			};
			ImGui.Combo(base.PluginText.T("stashutility.great_arrow_position", "GREAT Arrow Position"), ref base.Settings.GreatIndicatorPosition, array4, array4.Length);
			ImGui.SliderFloat(base.PluginText.T("stashutility.great_arrow_size", "GREAT Arrow Size"), ref base.Settings.GreatIndicatorSize, 5f, 40f);
			ImGui.SeparatorText(base.PluginText.T("stashutility.colors_section", "Colors"));
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.good_color", "Waystone Good Highlight Color"), ref base.Settings.GoodColor))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.bad_color", "Waystone Bad Highlight Color"), ref base.Settings.BadColor))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.tablet_good_color", "Tablet Good Highlight Color"), ref base.Settings.TabletGoodColor))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.tablet_bad_color", "Tablet Bad Highlight Color"), ref base.Settings.TabletBadColor))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.jewel_good_color", "Jewel Good Highlight Color"), ref base.Settings.JewelGoodColor))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.jewel_bad_color", "Jewel Bad Highlight Color"), ref base.Settings.JewelBadColor))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.waystone_great_color", "Waystone GREAT Arrow Color"), ref base.Settings.ColorGreat))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.tablet_great_color", "Tablet GREAT Arrow Color"), ref base.Settings.TabletColorGreat))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			if (ImGui.ColorEdit4(base.PluginText.T("stashutility.jewel_great_color", "Jewel GREAT Arrow Color"), ref base.Settings.JewelColorGreat))
			{
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			ImGui.ColorEdit4(base.PluginText.T("stashutility.rare_color", "Rare Rarity Color"), ref base.Settings.RareRarityColor);
			ImGui.ColorEdit4(base.PluginText.T("stashutility.magic_color", "Magic Rarity Color"), ref base.Settings.MagicRarityColor);
			ImGui.ColorEdit4(base.PluginText.T("stashutility.normal_color", "Normal Rarity Color"), ref base.Settings.NormalRarityColor);
		}
	}

	private nint GetExplorerRootAddress()
	{
		if (string.IsNullOrWhiteSpace(explorerRootAddressStr))
		{
			ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
			if (gameUi == null)
			{
				return IntPtr.Zero;
			}
			return ((RemoteObjectBase)gameUi.LeftPanel).Address;
		}
		string text = explorerRootAddressStr.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(2);
		}
		if (IntPtr.TryParse(text, NumberStyles.HexNumber, null, out var result))
		{
			return result;
		}
		return IntPtr.Zero;
	}

	private bool IsElementVisible(nint address)
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		if (address == IntPtr.Zero)
		{
			return false;
		}
		nint num = address;
		int num2 = 0;
		while (num != IntPtr.Zero && num2 < 20)
		{
			UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num);
			if (val.Self != IntPtr.Zero && val.Self != num)
			{
				return false;
			}
			if (!UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				return false;
			}
			num = val.ParentPtr;
			num2++;
		}
		return true;
	}

	private bool IsTabVisible(nint address)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		if (address == IntPtr.Zero)
		{
			return false;
		}
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(address);
		if (val.Self != IntPtr.Zero && val.Self != address)
		{
			return false;
		}
		return UiElementBaseFuncs.IsVisibleChecker(val.Flags);
	}

	private bool IsActiveTab(nint tab, out string tabType)
	{
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0161: Unknown result type (might be due to invalid IL or missing references)
		//IL_0166: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Unknown result type (might be due to invalid IL or missing references)
		//IL_016b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Unknown result type (might be due to invalid IL or missing references)
		//IL_012e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0130: Unknown result type (might be due to invalid IL or missing references)
		tabType = "Unknown";
		if (tab == IntPtr.Zero)
		{
			return false;
		}
		if (!IsElementVisible(tab))
		{
			return false;
		}
		nint num = ResolvePath(tab, new int[2] { 0, 1 });
		if (num != IntPtr.Zero)
		{
			UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num);
			if (ReadStdVector<nint>(val.ChildrensPtr).Length == 16 && HasNonZeroSize(num))
			{
				tabType = "Waystone";
				return true;
			}
		}
		nint num2 = ResolvePath(tab, new int[4] { 0, 0, 0, 1 });
		if (num2 != IntPtr.Zero)
		{
			UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(num2);
			if (ReadStdVector<nint>(val2.ChildrensPtr).Length == 6 && HasNonZeroSize(num2))
			{
				tabType = "Fragment";
				return true;
			}
		}
		nint num3 = ResolvePath(tab, new int[2]);
		if (num3 != IntPtr.Zero && HasNonZeroSize(num3))
		{
			UiElementBaseOffset val3 = ReadMemory<UiElementBaseOffset>(num3);
			nint[] array = ReadStdVector<nint>(val3.ChildrensPtr);
			if (array.Length != 0 && array.Any((nint k) => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
			{
				tabType = "Normal/Quad (0->0)";
				return true;
			}
		}
		nint num4 = ResolvePath(tab, new int[1]);
		if (num4 != IntPtr.Zero && HasNonZeroSize(num4))
		{
			UiElementBaseOffset val4 = ReadMemory<UiElementBaseOffset>(num4);
			nint[] array2 = ReadStdVector<nint>(val4.ChildrensPtr);
			if (array2.Length != 0 && array2.Any((nint k) => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
			{
				tabType = "Normal/Quad (Flat 0)";
				return true;
			}
		}
		UiElementBaseOffset val5 = ReadMemory<UiElementBaseOffset>(tab);
		nint[] array3 = ReadStdVector<nint>(val5.ChildrensPtr);
		if (array3.Length != 0 && array3.Any((nint k) => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
		{
			tabType = "Normal/Quad (Self)";
			return true;
		}
		return false;
		bool HasNonZeroSize(nint addr)
		{
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_0024: Unknown result type (might be due to invalid IL or missing references)
			//IL_0025: Unknown result type (might be due to invalid IL or missing references)
			if (addr == IntPtr.Zero)
			{
				return false;
			}
			UiElementBaseOffset val6 = ReadMemory<UiElementBaseOffset>(addr);
			if (UiElementBaseFuncs.IsVisibleChecker(val6.Flags))
			{
				return val6.UnscaledSize.X > 0f;
			}
			return false;
		}
	}

	public override void DrawUI()
	{
		//IL_0754: Unknown result type (might be due to invalid IL or missing references)
		//IL_0759: Unknown result type (might be due to invalid IL or missing references)
		//IL_075c: Unknown result type (might be due to invalid IL or missing references)
		//IL_075e: Unknown result type (might be due to invalid IL or missing references)
		if ((!base.Settings.EnableWaystoneManager && !base.Settings.EnableTabletManager && !base.Settings.EnableJewelManager && !base.Settings.EnableDebugProbe && !base.Settings.EnableMerchantPurchasePanel) || (!base.Settings.ShowOverlayInBackground && !Core.Process.Foreground))
		{
			return;
		}
		if (handleObj == null)
		{
			InitReflection();
			if (handleObj == null)
			{
				return;
			}
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (gameUi == null || ((RemoteObjectBase)gameUi).Address == IntPtr.Zero)
		{
			return;
		}
		if (updateCacheMethod != null)
		{
			if (uiParentsObj != null)
			{
				updateCacheMethod.Invoke(uiParentsObj, null);
			}
			if (uiParentsObjP2 != null)
			{
				updateCacheMethod.Invoke(uiParentsObjP2, null);
			}
		}
		if (base.Settings.EnableDebugProbe)
		{
			DrawDebugOverlay();
		}
		if (base.Settings.EnableWaystoneManager || base.Settings.EnableTabletManager || base.Settings.EnableJewelManager)
		{
			if (Core.GHSettings.EnableControllerMode && ((RemoteObjectBase)gameUi.LeftPanel).Address != IntPtr.Zero)
			{
				coopDebug.IsCoopMode = true;
				coopDebug.P1LeftPanel = ((RemoteObjectBase)gameUi.LeftPanel).Address;
				coopDebug.P2RightPanel = ((RemoteObjectBase)gameUi.RightPanel).Address;
				if (((RemoteObjectBase)gameUi.LeftPanel).Address != IntPtr.Zero && IsElementVisible(((RemoteObjectBase)gameUi.LeftPanel).Address))
				{
					currentUiParentsObj = uiParentsObj;
					nint num = ResolvePath(((RemoteObjectBase)gameUi.LeftPanel).Address, new int[4] { 3, 0, 0, 1 });
					nint num2 = ((num != IntPtr.Zero && IsElementVisible(num)) ? ResolvePath(num, new int[2] { 0, 2 }) : IntPtr.Zero);
					if (num2 != IntPtr.Zero)
					{
						ProcessNormalTab(num2);
					}
					nint num3 = ResolvePath(((RemoteObjectBase)gameUi.LeftPanel).Address, new int[4] { 3, 0, 0, 0 });
					nint num4 = ((num3 != IntPtr.Zero && IsElementVisible(num3)) ? ResolvePath(num3, new int[1] { 2 }) : IntPtr.Zero);
					if (num4 != IntPtr.Zero)
					{
						ProcessCoopStashTabs(num4, 1);
					}
					else
					{
						coopDebug.P1StashTabsContainer = IntPtr.Zero;
						coopDebug.P1Status = ((num3 == IntPtr.Zero) ? "Stash panel container path resolution failed (LeftPanel -> 3 -> 0 -> 0 -> 0)" : "Stash panel is not visible (closed)");
					}
				}
				else
				{
					coopDebug.P1Status = ((((RemoteObjectBase)gameUi.LeftPanel).Address == IntPtr.Zero) ? "LeftPanel address is null" : "LeftPanel is not visible");
				}
				if (((RemoteObjectBase)gameUi.RightPanel).Address != IntPtr.Zero && IsElementVisible(((RemoteObjectBase)gameUi.RightPanel).Address))
				{
					currentUiParentsObj = uiParentsObjP2;
					nint num5 = ResolvePath(((RemoteObjectBase)gameUi.RightPanel).Address, new int[4] { 3, 0, 0, 1 });
					nint num6 = ((num5 != IntPtr.Zero && IsElementVisible(num5)) ? ResolvePath(num5, new int[2] { 0, 2 }) : IntPtr.Zero);
					if (num6 != IntPtr.Zero)
					{
						ProcessNormalTab(num6);
					}
					nint num7 = ResolvePath(((RemoteObjectBase)gameUi.RightPanel).Address, new int[4] { 3, 0, 0, 0 });
					nint num8 = ((num7 != IntPtr.Zero && IsElementVisible(num7)) ? ResolvePath(num7, new int[1] { 2 }) : IntPtr.Zero);
					if (num8 != IntPtr.Zero)
					{
						ProcessCoopStashTabs(num8, 2);
					}
					else
					{
						coopDebug.P2StashTabsContainer = IntPtr.Zero;
						coopDebug.P2Status = ((num7 == IntPtr.Zero) ? "Stash panel container path resolution failed (RightPanel -> 3 -> 0 -> 0 -> 0)" : "Stash panel is not visible (closed)");
					}
				}
				else
				{
					coopDebug.P2Status = ((((RemoteObjectBase)gameUi.RightPanel).Address == IntPtr.Zero) ? "RightPanel address is null" : "RightPanel is not visible");
				}
			}
			else
			{
				coopDebug.IsCoopMode = false;
				spDebug.LeftPanel = ((RemoteObjectBase)gameUi.LeftPanel).Address;
				currentUiParentsObj = uiParentsObj;
				int[] array;
				try
				{
					array = base.Settings.PathString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
				}
				catch
				{
					lock (probeLog)
					{
						probeLog.Clear();
						probeLog.Add("Error: Path String is not in a valid format (must be comma-separated integers)");
						return;
					}
				}
				int[] array2;
				if (array.Length >= 12 && array[^4] == 0 && array[^3] == 0 && array[^2] == 0 && array[^1] == 1)
				{
					array2 = array.Take(array.Length - 5).ToArray();
				}
				else if (array.Length < 9 || array[^2] != 0 || array[^1] != 1)
				{
					array2 = ((array.Length >= 6) ? array.Take(6).ToArray() : new int[6] { 2, 0, 0, 0, 1, 1 });
				}
				else
				{
					array2 = array.Take(array.Length - 3).ToArray();
				}
				spDebug.StashTabsPath = string.Join(",", array2);
				nint num9 = ResolvePath(((RemoteObjectBase)gameUi.LeftPanel).Address, array2);
				if (num9 == IntPtr.Zero)
				{
					int[] array3 = new int[6] { 2, 0, 0, 0, 1, 1 };
					num9 = ResolvePath(((RemoteObjectBase)gameUi.LeftPanel).Address, array3);
					if (num9 != IntPtr.Zero)
					{
						array2 = array3;
						spDebug.StashTabsPath = string.Join(",", array3) + " (Fallback Waystone/Normal)";
					}
					else
					{
						int[] array4 = new int[7] { 2, 0, 0, 0, 0, 1, 1 };
						num9 = ResolvePath(((RemoteObjectBase)gameUi.LeftPanel).Address, array4);
						if (num9 != IntPtr.Zero)
						{
							array2 = array4;
							spDebug.StashTabsPath = string.Join(",", array4) + " (Fallback Fragment)";
						}
					}
				}
				if (num9 != IntPtr.Zero)
				{
					ProcessStashTabs(num9);
				}
				else
				{
					spDebug.StashTabsContainer = IntPtr.Zero;
					spDebug.Status = "StashTabsContainer path resolution failed for path: " + spDebug.StashTabsPath;
				}
				if (((RemoteObjectBase)gameUi.RightPanel).Address != IntPtr.Zero && IsElementVisible(((RemoteObjectBase)gameUi.RightPanel).Address))
				{
					nint num10 = ResolvePath(((RemoteObjectBase)gameUi.RightPanel).Address, new int[1] { 5 });
					nint num11 = ((num10 != IntPtr.Zero && IsElementVisible(num10)) ? ResolvePath(num10, new int[1] { 36 }) : IntPtr.Zero);
					if (num11 != IntPtr.Zero)
					{
						ProcessNormalTab(num11);
					}
				}
			}
		}
		if (!base.Settings.EnableMerchantPurchasePanel)
		{
			return;
		}
		nint num12 = ResolvePath(((RemoteObjectBase)gameUi).Address, new int[3] { 80, 8, 1 });
		if (num12 == IntPtr.Zero)
		{
			return;
		}
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num12);
		nint[] array5 = ReadStdVector<nint>(val.ChildrensPtr);
		nint num13 = IntPtr.Zero;
		nint[] array6 = array5;
		foreach (nint num14 in array6)
		{
			if (num14 != IntPtr.Zero && IsElementVisible(num14))
			{
				num13 = num14;
				break;
			}
		}
		if (num13 != IntPtr.Zero)
		{
			nint num15 = ResolvePath(num13, new int[1]);
			if (num15 != IntPtr.Zero)
			{
				ProcessNormalTab(num15);
			}
		}
	}

	private void ProcessWaystoneTab(nint[] tierKids)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_0117: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0146: Unknown result type (might be due to invalid IL or missing references)
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0152: Unknown result type (might be due to invalid IL or missing references)
		foreach (nint num in tierKids)
		{
			if (num == IntPtr.Zero)
			{
				continue;
			}
			UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num);
			if (!UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				continue;
			}
			nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
			if (array.Length == 0 || array[0] == IntPtr.Zero)
			{
				continue;
			}
			UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(array[0]);
			nint[] array2 = ReadStdVector<nint>(val2.ChildrensPtr);
			if (array2.Length <= 1 || array2[1] == IntPtr.Zero)
			{
				continue;
			}
			nint address = array2[1];
			UiElementBaseOffset val3 = ReadMemory<UiElementBaseOffset>(address);
			nint[] array3 = ReadStdVector<nint>(val3.ChildrensPtr);
			foreach (nint num2 in array3)
			{
				if (num2 == IntPtr.Zero)
				{
					continue;
				}
				UiElementBaseOffset val4 = ReadMemory<UiElementBaseOffset>(num2);
				if (!UiElementBaseFuncs.IsVisibleChecker(val4.Flags))
				{
					continue;
				}
				nint[] array4 = ReadStdVector<nint>(val4.ChildrensPtr);
				if (array4.Length == 0)
				{
					continue;
				}
				nint num3 = array4[0];
				if (num3 == IntPtr.Zero)
				{
					continue;
				}
				UiElementBaseOffset val5 = ReadMemory<UiElementBaseOffset>(num3);
				nint[] array5 = ReadStdVector<nint>(val5.ChildrensPtr);
				foreach (nint num4 in array5)
				{
					if (num4 == IntPtr.Zero)
					{
						continue;
					}
					UiElementBaseOffset val6 = ReadMemory<UiElementBaseOffset>(num4);
					if (!UiElementBaseFuncs.IsVisibleChecker(val6.Flags))
					{
						continue;
					}
					object obj = PluginUiElementReflection.CreateUiElement(num4, currentUiParentsObj);
					if (obj == null)
					{
						continue;
					}
					Vector2 vector = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
					Vector2 size = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
					if (size.X <= 0f || vector == Vector2.Zero)
					{
						continue;
					}
					nint itemAddressFromElement = GetItemAddressFromElement(num4);
					if (itemAddressFromElement != IntPtr.Zero)
					{
						Item val7 = ReadFreshItem(itemAddressFromElement);
						if (val7 != null)
						{
							EvaluateAndHighlightItem(val7, vector, size);
						}
					}
				}
			}
		}
	}

	private void ProcessFragmentTabletsTab(nint[] pages)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		foreach (nint num in pages)
		{
			if (num == IntPtr.Zero)
			{
				continue;
			}
			UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num);
			if (!UiElementBaseFuncs.IsVisibleChecker(val.Flags))
			{
				continue;
			}
			nint num2 = ResolvePath(num, new int[2]);
			if (num2 == IntPtr.Zero)
			{
				continue;
			}
			UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(num2);
			nint[] array = ReadStdVector<nint>(val2.ChildrensPtr);
			foreach (nint num3 in array)
			{
				if (num3 == IntPtr.Zero)
				{
					continue;
				}
				UiElementBaseOffset val3 = ReadMemory<UiElementBaseOffset>(num3);
				if (!UiElementBaseFuncs.IsVisibleChecker(val3.Flags))
				{
					continue;
				}
				object obj = PluginUiElementReflection.CreateUiElement(num3, currentUiParentsObj);
				if (obj == null)
				{
					continue;
				}
				Vector2 vector = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
				Vector2 size = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
				if (size.X <= 0f || vector == Vector2.Zero)
				{
					continue;
				}
				nint itemAddressFromElement = GetItemAddressFromElement(num3);
				if (itemAddressFromElement != IntPtr.Zero)
				{
					Item val4 = ReadFreshItem(itemAddressFromElement);
					if (val4 != null)
					{
						EvaluateAndHighlightItem(val4, vector, size);
					}
				}
			}
		}
	}

	private void ProcessNormalTab(nint gridRoot)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(gridRoot);
		nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
		foreach (nint num in array)
		{
			if (num == IntPtr.Zero)
			{
				continue;
			}
			UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(num);
			if (!UiElementBaseFuncs.IsVisibleChecker(val2.Flags))
			{
				continue;
			}
			object obj = PluginUiElementReflection.CreateUiElement(num, currentUiParentsObj);
			if (obj == null)
			{
				continue;
			}
			Vector2 vector = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
			Vector2 size = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
			if (size.X <= 0f || vector == Vector2.Zero)
			{
				continue;
			}
			nint itemAddressFromElement = GetItemAddressFromElement(num);
			if (itemAddressFromElement != IntPtr.Zero)
			{
				Item val3 = ReadFreshItem(itemAddressFromElement);
				if (val3 != null)
				{
					EvaluateAndHighlightItem(val3, vector, size);
				}
			}
		}
	}

	private void ProcessStashTabs(nint stashTabsContainer)
	{
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Unknown result type (might be due to invalid IL or missing references)
		//IL_0183: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_022f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0234: Unknown result type (might be due to invalid IL or missing references)
		//IL_0237: Unknown result type (might be due to invalid IL or missing references)
		//IL_0239: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_02aa: Unknown result type (might be due to invalid IL or missing references)
		spDebug.StashTabsContainer = stashTabsContainer;
		spDebug.ActiveTab = IntPtr.Zero;
		spDebug.Status = "No active tab found";
		if (stashTabsContainer == IntPtr.Zero)
		{
			return;
		}
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(stashTabsContainer);
		nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
		nint num = IntPtr.Zero;
		int value = -1;
		string value2 = "None";
		for (int i = 0; i < array.Length; i++)
		{
			nint num2 = array[i];
			if (num2 != IntPtr.Zero && IsActiveTab(num2, out var tabType))
			{
				num = num2;
				value = i;
				value2 = tabType;
				break;
			}
		}
		if (num == IntPtr.Zero)
		{
			for (int j = 0; j < array.Length; j++)
			{
				nint num3 = array[j];
				if (num3 != IntPtr.Zero && IsElementVisible(num3))
				{
					num = num3;
					value = j;
					value2 = "Fallback (Visible)";
					break;
				}
			}
		}
		spDebug.ActiveTab = num;
		if (num != IntPtr.Zero)
		{
			spDebug.Status = $"Active tab index {value} ({value2}) at 0x{((IntPtr)num).ToInt64():X}";
		}
		if (num == IntPtr.Zero)
		{
			return;
		}
		bool flag = false;
		nint num4 = ResolvePath(num, new int[2] { 0, 1 });
		if (num4 != IntPtr.Zero)
		{
			UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(num4);
			nint[] array2 = ReadStdVector<nint>(val2.ChildrensPtr);
			if (array2.Length == 16)
			{
				ProcessWaystoneTab(array2);
				flag = true;
				spDebug.Status += " | Processed: Waystone Tab";
			}
		}
		if (flag)
		{
			return;
		}
		bool flag2 = false;
		nint num5 = ResolvePath(num, new int[4] { 0, 0, 0, 1 });
		if (num5 != IntPtr.Zero)
		{
			UiElementBaseOffset val3 = ReadMemory<UiElementBaseOffset>(num5);
			nint[] array3 = ReadStdVector<nint>(val3.ChildrensPtr);
			if (array3.Length == 6)
			{
				ProcessFragmentTabletsTab(array3);
				flag2 = true;
				spDebug.Status += " | Processed: Fragment Tab";
			}
		}
		if (flag2)
		{
			return;
		}
		bool flag3 = false;
		UiElementBaseOffset val4 = ReadMemory<UiElementBaseOffset>(num);
		nint[] array4 = ReadStdVector<nint>(val4.ChildrensPtr);
		if (array4.Length != 0 && array4.Any((nint k) => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
		{
			ProcessNormalTab(num);
			flag3 = true;
			spDebug.Status += " | Processed: Flat Grid (Self)";
		}
		if (!flag3)
		{
			nint num6 = ResolvePath(num, new int[1]);
			if (num6 != IntPtr.Zero)
			{
				UiElementBaseOffset val5 = ReadMemory<UiElementBaseOffset>(num6);
				nint[] array5 = ReadStdVector<nint>(val5.ChildrensPtr);
				if (array5.Length != 0 && array5.Any((nint k) => k != IntPtr.Zero && GetItemAddressFromElement(k) != IntPtr.Zero))
				{
					ProcessNormalTab(num6);
					flag3 = true;
					spDebug.Status += " | Processed: Flat Grid (0)";
				}
			}
		}
		if (!flag3)
		{
			nint num7 = ResolvePath(num, new int[2]);
			if (num7 != IntPtr.Zero)
			{
				ProcessNormalTab(num7);
				spDebug.Status += " | Processed: Normal/Quad Tab (0->0)";
			}
			else
			{
				spDebug.Status += " | Failed: Not Waystone/Fragment, and grid resolved to null";
			}
		}
	}

	private void ProcessCoopStashTabs(nint stashTabsContainer, int playerNumber)
	{
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_03fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0402: Unknown result type (might be due to invalid IL or missing references)
		//IL_0405: Unknown result type (might be due to invalid IL or missing references)
		//IL_0407: Unknown result type (might be due to invalid IL or missing references)
		//IL_029d: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_048f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0494: Unknown result type (might be due to invalid IL or missing references)
		//IL_0497: Unknown result type (might be due to invalid IL or missing references)
		//IL_0499: Unknown result type (might be due to invalid IL or missing references)
		//IL_0522: Unknown result type (might be due to invalid IL or missing references)
		//IL_0527: Unknown result type (might be due to invalid IL or missing references)
		//IL_052a: Unknown result type (might be due to invalid IL or missing references)
		//IL_052c: Unknown result type (might be due to invalid IL or missing references)
		//IL_05bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0644: Unknown result type (might be due to invalid IL or missing references)
		//IL_0649: Unknown result type (might be due to invalid IL or missing references)
		//IL_064c: Unknown result type (might be due to invalid IL or missing references)
		//IL_064e: Unknown result type (might be due to invalid IL or missing references)
		if (playerNumber == 1)
		{
			coopDebug.P1StashTabsContainer = stashTabsContainer;
			coopDebug.P1ActiveTab = IntPtr.Zero;
			coopDebug.P1Status = "No active tab found";
		}
		else
		{
			coopDebug.P2StashTabsContainer = stashTabsContainer;
			coopDebug.P2ActiveTab = IntPtr.Zero;
			coopDebug.P2Status = "No active tab found";
		}
		if (stashTabsContainer == IntPtr.Zero)
		{
			return;
		}
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(stashTabsContainer);
		nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
		List<string> list = new List<string>();
		nint num = IntPtr.Zero;
		int value = -1;
		for (int i = 0; i < array.Length; i++)
		{
			nint num2 = array[i];
			if (num2 == IntPtr.Zero)
			{
				list.Add($"[{i}] Null");
				continue;
			}
			UiElementBaseOffset val2 = ReadMemory<UiElementBaseOffset>(num2);
			bool value2 = UiElementBaseFuncs.IsVisibleChecker(val2.Flags);
			bool value3 = IsElementVisible(num2);
			object obj = PluginUiElementReflection.CreateUiElement(num2, currentUiParentsObj);
			Vector2 vector = Vector2.Zero;
			Vector2 vector2 = Vector2.Zero;
			if (obj != null)
			{
				vector = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
				vector2 = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
			}
			list.Add($"[{i}] 0x{((IntPtr)num2).ToInt64():X} | LVis:{value2} | FVis:{value3} | Sz:{(int)vector.X}x{(int)vector.Y} | Pos:{(int)vector2.X},{(int)vector2.Y}");
		}
		string value4 = "None";
		for (int j = 0; j < array.Length; j++)
		{
			nint num3 = array[j];
			if (num3 != IntPtr.Zero && IsActiveTab(num3, out var tabType))
			{
				num = num3;
				value = j;
				value4 = tabType;
				break;
			}
		}
		if (num == IntPtr.Zero)
		{
			for (int k = 0; k < array.Length; k++)
			{
				nint num4 = array[k];
				if (num4 != IntPtr.Zero)
				{
					UiElementBaseOffset val3 = ReadMemory<UiElementBaseOffset>(num4);
					if (UiElementBaseFuncs.IsVisibleChecker(val3.Flags))
					{
						num = num4;
						value = k;
						value4 = "Fallback (Visible)";
						break;
					}
				}
			}
		}
		if (playerNumber == 1)
		{
			coopDebug.P1TabsInfo = list;
			coopDebug.P1ActiveTab = num;
			if (num != IntPtr.Zero)
			{
				coopDebug.P1Status = $"Active tab index {value} ({value4}) at 0x{((IntPtr)num).ToInt64():X}";
			}
		}
		else
		{
			coopDebug.P2TabsInfo = list;
			coopDebug.P2ActiveTab = num;
			if (num != IntPtr.Zero)
			{
				coopDebug.P2Status = $"Active tab index {value} ({value4}) at 0x{((IntPtr)num).ToInt64():X}";
			}
		}
		if (num == IntPtr.Zero)
		{
			return;
		}
		bool flag = false;
		UiElementBaseOffset val4 = ReadMemory<UiElementBaseOffset>(num);
		nint[] array2 = ReadStdVector<nint>(val4.ChildrensPtr);
		if (array2.Length != 0 && array2.Any((nint num9) => num9 != IntPtr.Zero && GetItemAddressFromElement(num9) != IntPtr.Zero))
		{
			ProcessNormalTab(num);
			flag = true;
			if (playerNumber == 1)
			{
				coopDebug.P1Status += " | Processed: Flat Grid (Self)";
			}
			else
			{
				coopDebug.P2Status += " | Processed: Flat Grid (Self)";
			}
		}
		if (!flag)
		{
			nint num5 = ResolvePath(num, new int[1]);
			if (num5 != IntPtr.Zero)
			{
				UiElementBaseOffset val5 = ReadMemory<UiElementBaseOffset>(num5);
				nint[] array3 = ReadStdVector<nint>(val5.ChildrensPtr);
				if (array3.Length != 0 && array3.Any((nint num9) => num9 != IntPtr.Zero && GetItemAddressFromElement(num9) != IntPtr.Zero))
				{
					ProcessNormalTab(num5);
					flag = true;
					if (playerNumber == 1)
					{
						coopDebug.P1Status += " | Processed: Flat Grid (Self->0)";
					}
					else
					{
						coopDebug.P2Status += " | Processed: Flat Grid (Self->0)";
					}
				}
			}
		}
		if (!flag)
		{
			nint num6 = ResolvePath(num, new int[2]);
			if (num6 != IntPtr.Zero)
			{
				UiElementBaseOffset val6 = ReadMemory<UiElementBaseOffset>(num6);
				nint[] array4 = ReadStdVector<nint>(val6.ChildrensPtr);
				if (array4.Length != 0 && array4.Any((nint num9) => num9 != IntPtr.Zero && GetItemAddressFromElement(num9) != IntPtr.Zero))
				{
					ProcessNormalTab(num6);
					flag = true;
					if (playerNumber == 1)
					{
						coopDebug.P1Status += " | Processed: Flat Grid (Self->0->0)";
					}
					else
					{
						coopDebug.P2Status += " | Processed: Flat Grid (Self->0->0)";
					}
				}
			}
		}
		if (flag)
		{
			return;
		}
		bool flag2 = false;
		nint num7 = ResolvePath(num, new int[2] { 0, 1 });
		if (num7 != IntPtr.Zero)
		{
			UiElementBaseOffset val7 = ReadMemory<UiElementBaseOffset>(num7);
			nint[] array5 = ReadStdVector<nint>(val7.ChildrensPtr);
			if (array5.Length == 16)
			{
				ProcessWaystoneTab(array5);
				flag2 = true;
				if (playerNumber == 1)
				{
					coopDebug.P1Status += " | Processed: Waystone Tab (16 tiers)";
				}
				else
				{
					coopDebug.P2Status += " | Processed: Waystone Tab (16 tiers)";
				}
			}
		}
		if (flag2)
		{
			return;
		}
		nint num8 = ResolvePath(num, new int[4] { 0, 0, 0, 1 });
		if (num8 != IntPtr.Zero)
		{
			UiElementBaseOffset val8 = ReadMemory<UiElementBaseOffset>(num8);
			nint[] array6 = ReadStdVector<nint>(val8.ChildrensPtr);
			if (array6.Length == 6)
			{
				ProcessFragmentTabletsTab(array6);
				if (playerNumber == 1)
				{
					coopDebug.P1Status += " | Processed: Fragment Tab (6 pages)";
				}
				else
				{
					coopDebug.P2Status += " | Processed: Fragment Tab (6 pages)";
				}
			}
			else if (playerNumber == 1)
			{
				coopDebug.P1Status += $" | Failed: Path 0->0->0->1 resolved but has {array6.Length} children instead of 6";
			}
			else
			{
				coopDebug.P2Status += $" | Failed: Path 0->0->0->1 resolved but has {array6.Length} children instead of 6";
			}
		}
		else if (playerNumber == 1)
		{
			coopDebug.P1Status += " | Failed: Not grid, and no nested 0->0->0->1 child found";
		}
		else
		{
			coopDebug.P2Status += " | Failed: Not grid, and no nested 0->0->0->1 child found";
		}
	}

	private void DrawDebugOverlay()
	{
		if (debugHoveredCurrentElement && debugCurrentAddress != IntPtr.Zero)
		{
			DrawDebugRect(debugCurrentAddress, new Vector4(1f, 1f, 0f, 1f), -1);
		}
		if (debugHoveredAllChildren)
		{
			for (int i = 0; i < debugChildrenAddresses.Count; i++)
			{
				DrawDebugRect(debugChildrenAddresses[i], new Vector4(1f, 0f, 0f, 1f), i);
			}
		}
		else if (debugHoveredChildIndex >= 0 && debugHoveredChildIndex < debugChildrenAddresses.Count)
		{
			DrawDebugRect(debugChildrenAddresses[debugHoveredChildIndex], new Vector4(0f, 1f, 1f, 1f), debugHoveredChildIndex);
		}
	}

	private void DrawDebugRect(nint address, Vector4 color, int indexLabel)
	{
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		if (address == IntPtr.Zero)
		{
			return;
		}
		try
		{
			object obj = PluginUiElementReflection.CreateUiElement(address, currentUiParentsObj ?? uiParentsObj);
			if (obj == null)
			{
				return;
			}
			Vector2 vector = (Vector2)PluginUiElementReflection.UiElementPositionProperty.GetValue(obj);
			Vector2 vector2 = (Vector2)PluginUiElementReflection.UiElementSizeProperty.GetValue(obj);
			if (vector2.X > 0f && vector != Vector2.Zero)
			{
				ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
				foregroundDrawList.AddRect(vector, vector + vector2, ImGuiHelper.Color(color), 0f, (ImDrawFlags)256, 3f);
				if (indexLabel >= 0)
				{
					foregroundDrawList = ImGui.GetForegroundDrawList();
					foregroundDrawList.AddText(vector, ImGuiHelper.Color(color), $"{indexLabel}");
				}
			}
		}
		catch
		{
		}
	}

	internal static int ResolveWaystoneTier(string? baseItemName, string? path)
	{
		if (!string.IsNullOrEmpty(path))
		{
			Match pathMatch = Regex.Match(path, "(?:MapKeyTier|WaystoneTier|Waystone)(\\d+)", RegexOptions.IgnoreCase);
			if (pathMatch.Success && int.TryParse(pathMatch.Groups[1].Value, out int pathTier))
			{
				return pathTier;
			}
		}
		if (!string.IsNullOrEmpty(baseItemName))
		{
			Match nameMatch = Regex.Match(baseItemName, "(?:Tier|階級|阶级|階|阶)\\s*(\\d+)", RegexOptions.IgnoreCase);
			if (nameMatch.Success && int.TryParse(nameMatch.Groups[1].Value, out int nameTier))
			{
				return nameTier;
			}
		}
		return 0;
	}

	internal static bool IsJewelItem(string? baseItemName, string? internalName, string? path)
	{
		string p = path ?? string.Empty;
		if (p.Contains("Jewel", StringComparison.OrdinalIgnoreCase) || p.Contains("TimeLost", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string i = internalName ?? string.Empty;
		if (i.Contains("Jewel", StringComparison.OrdinalIgnoreCase) || i.Contains("TimeLost", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string b = baseItemName ?? string.Empty;
		if (string.IsNullOrEmpty(b))
		{
			return false;
		}
		return b.Contains("Jewel", StringComparison.OrdinalIgnoreCase)
			|| b.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase)
			|| b.Contains("Sapphire", StringComparison.OrdinalIgnoreCase)
			|| b.Contains("Ruby", StringComparison.OrdinalIgnoreCase)
			|| b.Contains("Emerald", StringComparison.OrdinalIgnoreCase)
			|| b.Contains("Diamond", StringComparison.OrdinalIgnoreCase)
			|| b.Contains("珠寶") || b.Contains("珠宝")
			|| b.Contains("藍寶石") || b.Contains("蓝宝石")
			|| b.Contains("紅寶石") || b.Contains("红宝石")
			|| b.Contains("翠綠") || b.Contains("绿宝石")
			|| b.Contains("鑽石") || b.Contains("钻石")
			|| b.Contains("失時") || b.Contains("失时");
	}

	internal static string ResolveJewelCategory(string? baseItemName, string? internalName, string? path)
	{
		string text = $"{baseItemName ?? string.Empty} {internalName ?? string.Empty} {path ?? string.Empty}";
		bool isTimeLost = text.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase)
			|| text.Contains("TimeLost", StringComparison.OrdinalIgnoreCase)
			|| text.Contains("失時") || text.Contains("失时")
			|| text.Contains("時光") || text.Contains("时光");
		if (text.Contains("Emerald", StringComparison.OrdinalIgnoreCase) || text.Contains("JewelDex", StringComparison.OrdinalIgnoreCase) || text.Contains("翠綠") || text.Contains("绿宝石"))
		{
			return isTimeLost ? "Time-Lost Emerald" : "Emerald";
		}
		if (text.Contains("Ruby", StringComparison.OrdinalIgnoreCase) || text.Contains("JewelStr", StringComparison.OrdinalIgnoreCase) || text.Contains("紅寶石") || text.Contains("红宝石"))
		{
			return isTimeLost ? "Time-Lost Ruby" : "Ruby";
		}
		if (text.Contains("Sapphire", StringComparison.OrdinalIgnoreCase) || text.Contains("JewelInt", StringComparison.OrdinalIgnoreCase) || text.Contains("藍寶石") || text.Contains("蓝宝石"))
		{
			return isTimeLost ? "Time-Lost Sapphire" : "Sapphire";
		}
		if (text.Contains("Diamond", StringComparison.OrdinalIgnoreCase) || text.Contains("JewelStat", StringComparison.OrdinalIgnoreCase) || text.Contains("JewelAll", StringComparison.OrdinalIgnoreCase) || text.Contains("鑽石") || text.Contains("钻石"))
		{
			return isTimeLost ? "Time-Lost Diamond" : "Diamond";
		}
		return isTimeLost ? "Time-Lost Sapphire" : "Sapphire";
	}

	internal static string ResolveTabletProfileKey(string? baseItemName, string? path)
	{
		string p = path ?? string.Empty;
		if (p.Contains("BreachAugment", StringComparison.OrdinalIgnoreCase)) return "Breach Tablet";
		if (p.Contains("ExpeditionAugment", StringComparison.OrdinalIgnoreCase)) return "Expedition Tablet";
		if (p.Contains("DeliriumAugment", StringComparison.OrdinalIgnoreCase)) return "Delirium Tablet";
		if (p.Contains("RitualAugment", StringComparison.OrdinalIgnoreCase)) return "Ritual Tablet";
		if (p.Contains("GenericAugment", StringComparison.OrdinalIgnoreCase)) return "Irradiated Tablet";
		if (p.Contains("MapBossAugment", StringComparison.OrdinalIgnoreCase)) return "Overseer Tablet";
		if (p.Contains("AbyssAugment", StringComparison.OrdinalIgnoreCase)) return "Abyss Tablet";
		if (p.Contains("IncursionAugment", StringComparison.OrdinalIgnoreCase)) return "Temple Tablet";

		string b = baseItemName ?? string.Empty;
		if (b.Contains("Breach", StringComparison.OrdinalIgnoreCase) || b.Contains("裂痕") || b.Contains("裂隙")) return "Breach Tablet";
		if (b.Contains("Expedition", StringComparison.OrdinalIgnoreCase) || b.Contains("探險") || b.Contains("探险") || b.Contains("先祖")) return "Expedition Tablet";
		if (b.Contains("Delirium", StringComparison.OrdinalIgnoreCase) || b.Contains("譫妄") || b.Contains("谵妄") || b.Contains("迷霧") || b.Contains("迷雾")) return "Delirium Tablet";
		if (b.Contains("Ritual", StringComparison.OrdinalIgnoreCase) || b.Contains("祭壇") || b.Contains("祭坛") || b.Contains("祭祀")) return "Ritual Tablet";
		if (b.Contains("Irradiated", StringComparison.OrdinalIgnoreCase) || b.Contains("輻射") || b.Contains("辐射") || b.Contains("照射")) return "Irradiated Tablet";
		if (b.Contains("Overseer", StringComparison.OrdinalIgnoreCase) || b.Contains("監工") || b.Contains("监工") || b.Contains("首領") || b.Contains("首领")) return "Overseer Tablet";
		if (b.Contains("Abyss", StringComparison.OrdinalIgnoreCase) || b.Contains("深淵") || b.Contains("深渊")) return "Abyss Tablet";
		if (b.Contains("Temple", StringComparison.OrdinalIgnoreCase) || b.Contains("Incursion", StringComparison.OrdinalIgnoreCase) || b.Contains("神廟") || b.Contains("神庙")) return "Temple Tablet";
		return "Breach Tablet";
	}

	private static bool IsJewelModMatch(string gameModName, JewelMod def)
	{
		if (string.IsNullOrEmpty(gameModName) || def == null)
		{
			return false;
		}
		string text = gameModName.ToLowerInvariant();
		string text2 = (def.GameModId ?? "").ToLowerInvariant();
		string text3 = (def.Id ?? "").ToLowerInvariant();
		string text4 = (def.Name ?? "").ToLowerInvariant();
		bool flag = text.Contains("crit");
		if ((text2.Contains("crit") || text4.Contains("crit")) != flag)
		{
			return false;
		}
		bool flag2 = text.Contains("speed");
		if ((text2.Contains("speed") || text4.Contains("speed")) != flag2)
		{
			return false;
		}
		bool flag3 = text.Contains("minion");
		if ((text2.Contains("minion") || text4.Contains("minion") || text3.Contains("minion")) != flag3)
		{
			return false;
		}
		bool flag4 = text.Contains("curse");
		if ((text2.Contains("curse") || text4.Contains("curse") || text3.Contains("curse")) != flag4)
		{
			return false;
		}
		string[] array = new string[13]
		{
			"spear", "bow", "crossbow", "mace", "flail", "staff", "quarterstaff", "dagger", "sword", "axe",
			"wand", "shield", "sceptre"
		};
		foreach (string value in array)
		{
			bool flag5 = text.Contains(value);
			bool flag6 = text2.Contains(value) || text3.Contains(value) || text4.Contains(value);
			if (flag5 != flag6)
			{
				return false;
			}
		}
		if (!string.IsNullOrEmpty(text2) && (text.Equals(text2, StringComparison.OrdinalIgnoreCase) || text.Contains(text2, StringComparison.OrdinalIgnoreCase) || text2.Contains(text, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		if (!string.IsNullOrEmpty(text3) && (text.Equals(text3, StringComparison.OrdinalIgnoreCase) || text.Contains(text3, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		string text5 = text4.Split('(')[0].Trim();
		if (text5.Length > 2)
		{
			if (text.Equals(text5, StringComparison.OrdinalIgnoreCase) || text.Contains(text5, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			string text6 = (text5.StartsWith("of ", StringComparison.OrdinalIgnoreCase) ? text5.Substring(3) : text5);
			if (text6.Length > 2 && (text.Equals(text6, StringComparison.OrdinalIgnoreCase) || text.Contains(text6, StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
		}
		string text7 = (text.StartsWith("jewel") ? text.Substring(5) : text);
		string obj = (text2.StartsWith("jewel") ? text2.Substring(5) : text2);
		string text8 = text7.Replace("multiplier", "damage").Replace("multi", "damage");
		string text9 = obj.Replace("multiplier", "damage").Replace("multi", "damage");
		if (!string.IsNullOrEmpty(text9) && text9.Length > 2 && (text8.Contains(text9, StringComparison.OrdinalIgnoreCase) || text9.Contains(text8, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		string text10 = Regex.Replace(text4, "[^a-z0-9]", "").Replace("multiplier", "damage").Replace("multi", "damage");
		if (text8.Length > 3 && text10.Contains(text8, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return false;
	}

	private void EvaluateAndHighlightItem(Item item, Vector2 pos, Vector2 size)
	{
		//IL_01cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_01db: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_1285: Unknown result type (might be due to invalid IL or missing references)
		//IL_129c: Expected I4, but got Unknown
		//IL_135b: Unknown result type (might be due to invalid IL or missing references)
		//IL_1360: Unknown result type (might be due to invalid IL or missing references)
		//IL_14bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_14c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_122f: Unknown result type (might be due to invalid IL or missing references)
		Base val = default;
		if (item == null || !((Entity)item).TryGetComponent<Base>(out val, true))
		{
			return;
		}
		string baseItemName = val.BaseItemName;
		string path = ((Entity)item).Path;
		string internalName = val.InternalName;
		bool flag = (!string.IsNullOrEmpty(baseItemName) && (baseItemName.Contains("Waystone", StringComparison.OrdinalIgnoreCase) || baseItemName.Contains("引路石") || baseItemName.Contains("換界石") || baseItemName.Contains("换界石"))) || path.Contains("MapKey", StringComparison.OrdinalIgnoreCase) || path.Contains("Waystone", StringComparison.OrdinalIgnoreCase);
		bool flag2 = (!string.IsNullOrEmpty(baseItemName) && (baseItemName.Contains("Tablet", StringComparison.OrdinalIgnoreCase) || baseItemName.Contains("石碑") || baseItemName.Contains("石板"))) || path.Contains("TowerAugment", StringComparison.OrdinalIgnoreCase) || path.Contains("Tablet", StringComparison.OrdinalIgnoreCase);
		bool flag3 = IsJewelItem(baseItemName, internalName, path);
		if ((!flag && !flag2 && !flag3) || (flag && !base.Settings.EnableWaystoneManager) || (flag2 && !base.Settings.EnableTabletManager) || (flag3 && !base.Settings.EnableJewelManager))
		{
			return;
		}
		if (base.Settings.EnableDebugProbe && !freezeHoveredWaystone)
		{
			Vector2 mousePos = ImGui.GetMousePos();
			if (mousePos.X >= pos.X && mousePos.X <= pos.X + size.X && mousePos.Y >= pos.Y && mousePos.Y <= pos.Y + size.Y)
			{
				lastHoveredWaystone = item;
			}
		}
		Rarity val2 = (Rarity)0;
		Mods val3 = default;
		if (((Entity)item).TryGetComponent<Mods>(out val3, true))
		{
			val2 = val3.Rarity;
		}
		if (flag && base.Settings.HideNormalWaystones && (int)val2 == 0)
		{
			return;
		}
		int result = 0;
		if (flag)
		{
			result = ResolveWaystoneTier(baseItemName, path);
			if (result < base.Settings.MinTier)
			{
				return;
			}
		}
		bool flag4 = false;
		bool flag5 = false;
		bool flag6 = false;
		bool flag7 = false;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 5;
		int num8 = 0;
		int num9 = 0;
		int num10 = 0;
		if (val3 != null)
		{
			num8 = val3.ExplicitMods.Count;
			num7 = Math.Max(0, Math.Min(5, 6 - num8));
			Dictionary<GameStats, int> statsFromMods = GetStatsFromMods(val3);
			bool flag8 = statsFromMods.Count > 0;
			if (statsFromMods.TryGetValue((GameStats)8210, out var value))
			{
				num6 = value;
			}
			if (statsFromMods.TryGetValue((GameStats)8206, out var value2))
			{
				num2 = value2;
			}
			if (statsFromMods.TryGetValue((GameStats)8207, out var value3))
			{
				num3 = value3;
			}
			if (statsFromMods.TryGetValue((GameStats)8208, out var value4))
			{
				num4 = value4;
			}
			if (statsFromMods.TryGetValue((GameStats)8209, out var value5))
			{
				num5 = value5;
			}
			int result3 = 0;
			FieldInfo field = typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field != null && field.GetValue(item) is ConcurrentDictionary<string, nint> concurrentDictionary && concurrentDictionary.TryGetValue("Quality", out var value6) && value6 != IntPtr.Zero)
			{
				TryReadMemory<int>(value6 + 24, out result3);
			}
			num6 += result3;
			List<(string, (float, float))> list = new List<(string, (float, float))>();
			list.AddRange(val3.ImplicitMods);
			list.AddRange(val3.ExplicitMods);
			list.AddRange(val3.EnchantMods);
			new HashSet<string>();
			foreach (var mod in list)
			{
				if (string.IsNullOrEmpty(mod.Item1))
				{
					continue;
				}
				string text = mod.Item1.ToLowerInvariant();
				float num11 = (float.IsNaN(mod.Item2.Item1) ? 0f : mod.Item2.Item1);
				if (num11 == 0f)
				{
					num11 = (float.IsNaN(mod.Item2.Item2) ? 0f : mod.Item2.Item2);
				}
				int num12 = (int)num11;
				if (text.Contains("revive"))
				{
					num7 = num12;
				}
				else if (num3 == 0 && (text.Contains("packsize") || text.Contains("pack_size") || text.Contains("pack")))
				{
					num3 = num12;
				}
				if (flag)
				{
					WaystoneMod waystoneMod = ModDatabase.AllWaystoneMods.OrderByDescending((WaystoneMod d) => d.Id.Length).FirstOrDefault((WaystoneMod d) => mod.Item1.Contains(d.Id, StringComparison.OrdinalIgnoreCase));
					if (waystoneMod != null)
					{
						if (!flag8)
						{
							num2 += waystoneMod.ItemRarity;
							num3 += waystoneMod.PackSize;
							num4 += waystoneMod.MonsterRarity;
							num5 += waystoneMod.MonsterEffectiveness;
							num6 += waystoneMod.WaystoneDropChance;
						}
						if (base.Settings.BadModPatterns.Contains(waystoneMod.Id))
						{
							flag4 = true;
						}
						if (base.Settings.GoodModPatterns.Contains(waystoneMod.Id))
						{
							flag5 = true;
						}
					}
				}
				else
				{
					if (!flag2)
					{
						continue;
					}
					string key = ResolveTabletProfileKey(baseItemName, path);
					if (base.Settings.TabletProfiles == null || !base.Settings.TabletProfiles.TryGetValue(key, out var value7))
					{
						continue;
					}
					TabletMod tabletMod = ModDatabase.AllTabletMods.OrderByDescending((TabletMod d) => d.Id.Length).FirstOrDefault((TabletMod d) => mod.Item1.Contains(d.Id, StringComparison.OrdinalIgnoreCase) || (d.Id.StartsWith("Tower", StringComparison.OrdinalIgnoreCase) && mod.Item1.Contains(d.Id.Substring(5), StringComparison.OrdinalIgnoreCase)));
					if (tabletMod == null)
					{
						continue;
					}
					bool flag9 = true;
					if (tabletMod.MinRoll != tabletMod.MaxRoll && value7.ModRequiredMinRolls.TryGetValue(tabletMod.Id, out var value8))
					{
						float num13 = (float.IsNaN(mod.Item2.Item1) ? 0f : mod.Item2.Item1);
						float num14 = (float.IsNaN(mod.Item2.Item2) ? 0f : mod.Item2.Item2);
						float num15 = Math.Abs((num13 != 0f) ? num13 : num14);
						if (num15 > 0f && num15 < value8)
						{
							flag9 = false;
						}
					}
					if (value7.GodModPatterns.Contains(tabletMod.Id) & flag9)
					{
						flag7 = true;
					}
					if (value7.BadModPatterns.Contains(tabletMod.Id))
					{
						flag4 = true;
					}
					if (value7.GoodModPatterns.Contains(tabletMod.Id) & flag9)
					{
						flag5 = true;
						num9++;
					}
				}
			}
			if (flag)
			{
				bool flag10 = true;
				int num16 = 0;
				if (base.Settings.FilterGreatRarity)
				{
					num16++;
					if (num2 < base.Settings.MinGreatRarity)
					{
						flag10 = false;
					}
				}
				if (base.Settings.FilterGreatPackSize)
				{
					num16++;
					if (num3 < base.Settings.MinGreatPackSize)
					{
						flag10 = false;
					}
				}
				if (base.Settings.FilterGreatMonstRarity)
				{
					num16++;
					if (num4 < base.Settings.MinGreatMonstRarity)
					{
						flag10 = false;
					}
				}
				if (base.Settings.FilterGreatEffect)
				{
					num16++;
					if (num5 < base.Settings.MinGreatEffect)
					{
						flag10 = false;
					}
				}
				if (base.Settings.FilterGreatDropChance)
				{
					num16++;
					if (num6 < base.Settings.MinGreatDropChance)
					{
						flag10 = false;
					}
				}
				if (base.Settings.FilterGreatExplicitMods)
				{
					num16++;
					if (num8 < base.Settings.MinGreatExplicitMods)
					{
						flag10 = false;
					}
				}
				if (base.Settings.FilterGreatMaxExplicitMods)
				{
					num16++;
					if (num8 > base.Settings.MaxGreatExplicitMods)
					{
						flag10 = false;
					}
				}
				flag6 = (num16 > 0) & flag10;
			}
			else if (flag2)
			{
				if (flag7 || num9 >= base.Settings.MinGoodModsToIgnoreBad)
				{
					flag4 = false;
					flag5 = true;
				}
				if (!flag7 && num9 < base.Settings.MinTabletGoodModsToHighlight)
				{
					flag5 = false;
				}
				if (base.Settings.FilterTabletGreat)
				{
					flag6 = flag7 || num9 >= base.Settings.MinTabletGoodMods;
				}
			}
			else if (flag3)
			{
				string key2 = ResolveJewelCategory(baseItemName, internalName, path);
				bool flag12 = false;
				if (base.Settings.JewelCategoryGroups.TryGetValue(key2, out var value11) && value11 != null && value11.Count > 0)
				{
					foreach (JewelGroup item2 in value11)
					{
						if (item2.ModPatternIds == null || item2.ModPatternIds.Count == 0)
						{
							continue;
						}
						int num17 = 0;
						HashSet<string> hashSet = new HashSet<string>();
						foreach (var item3 in list)
						{
							if (string.IsNullOrEmpty(item3.Item1))
							{
								continue;
							}
							foreach (string patternId in item2.ModPatternIds)
							{
								if (hashSet.Contains(patternId))
								{
									continue;
								}
								JewelMod jewelMod = ModDatabase.AllJewelMods.FirstOrDefault((JewelMod d) => d.Id == patternId);
								if (jewelMod == null || !IsJewelModMatch(item3.Item1, jewelMod))
								{
									continue;
								}
								bool flag13 = true;
								if (jewelMod.MinRoll != jewelMod.MaxRoll && item2.ModRequiredMinRolls != null && item2.ModRequiredMinRolls.TryGetValue(jewelMod.Id, out var value12))
								{
									float num18 = (float.IsNaN(item3.Item2.Item1) ? 0f : item3.Item2.Item1);
									float num19 = (float.IsNaN(item3.Item2.Item2) ? 0f : item3.Item2.Item2);
									float num20 = Math.Abs((num18 != 0f) ? num18 : num19);
									if (num20 > 0f && num20 < value12)
									{
										flag13 = false;
									}
								}
								if (flag13)
								{
									hashSet.Add(patternId);
									num17++;
									break;
								}
							}
						}
						if (num17 >= item2.MinMatchCount)
						{
							flag12 = true;
							num10 = Math.Max(num10, num17);
							break;
						}
					}
				}
				else if (num10 >= base.Settings.MinJewelGoodModsToHighlight)
				{
					flag12 = true;
				}
				flag5 = flag12;
				if (base.Settings.FilterJewelGreat)
				{
					flag6 = num10 >= base.Settings.MinJewelGoodMods;
				}
			}
		}
		bool flag14 = true;
		if (flag)
		{
			if (base.Settings.FilterMaxRevives && num7 > base.Settings.MaxRevivesAvailable)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMinItemRarity && num2 < base.Settings.MinItemRarity)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMaxItemRarity && num2 > base.Settings.MaxItemRarity)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMinPackSize && num3 < base.Settings.MinPackSize)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMaxPackSize && num3 > base.Settings.MaxPackSize)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMinMonsterRarity && num4 < base.Settings.MinMonsterRarity)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMaxMonsterRarity && num4 > base.Settings.MaxMonsterRarity)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMinMonsterEffectiveness && num5 < base.Settings.MinMonsterEffectiveness)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMaxMonsterEffectiveness && num5 > base.Settings.MaxMonsterEffectiveness)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMinWaystoneDropChance && num6 < base.Settings.MinWaystoneDropChance)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMaxWaystoneDropChance && num6 > base.Settings.MaxWaystoneDropChance)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMinExplicitMods && num8 < base.Settings.MinExplicitMods)
			{
				flag14 = false;
			}
			if (base.Settings.FilterMaxExplicitMods && num8 > base.Settings.MaxExplicitMods)
			{
				flag14 = false;
			}
		}
		if (((flag2 | flag3) && !flag4 && !flag5) || (flag && base.Settings.FilterBadModsOnlyOnHighlighted && !flag14) || (!flag4 && !flag14))
		{
			return;
		}
		float num21 = size.X / 52f;
		float num22 = base.Settings.BorderMargin * num21;
		float num23 = 0f;
		bool flag15 = (flag && base.Settings.ShowModBorder) || (flag2 && base.Settings.ShowTabletModBorder) || (flag3 && base.Settings.EnableJewelManager);
		if (!(flag2 & flag4) || !base.Settings.DisableBadTabletHighlight)
		{
			if (flag15 && (flag4 | flag5 | flag14))
			{
				Vector4 vector;
				if (flag3)
				{
					vector = (flag4 ? base.Settings.JewelBadColor : base.Settings.JewelGoodColor);
				}
				else if (flag2)
				{
					vector = (flag4 ? base.Settings.TabletBadColor : base.Settings.TabletGoodColor);
				}
				else
				{
					vector = (flag4 ? base.Settings.BadColor : base.Settings.GoodColor);
				}
				float num24 = (flag4 ? base.Settings.BorderThickness : Math.Max(1.5f, base.Settings.BorderThickness - 0.5f));
				int style = (flag4 ? base.Settings.FrameStyleBad : base.Settings.FrameStyleGood);
				num23 = num24;
				float num25 = num24 / 2f;
				float num26 = num22 + num25;
				AddStyledRect(ImGui.GetBackgroundDrawList(), pos + new Vector2(num26, num26), pos + size - new Vector2(num26, num26), ImGuiHelper.Color(vector), num24, style);
			}
			if ((flag | flag2 | flag3) && base.Settings.ShowRarityBorder)
			{
				Vector4 vector2 = (int)val2 switch
				{
					0 => base.Settings.NormalRarityColor, 
					1 => base.Settings.MagicRarityColor, 
					2 => base.Settings.RareRarityColor, 
					3 => new Vector4(1f, 0.5f, 0f, 1f), 
					_ => base.Settings.NormalRarityColor, 
				};
				float num27 = num22 + num23;
				float rarityIndicatorSize = base.Settings.RarityIndicatorSize;
				Vector2 vector3 = pos + new Vector2(size.X - num27 - rarityIndicatorSize, num27);
				Vector2 vector4 = pos + new Vector2(size.X - num27, num27);
				Vector2 vector5 = pos + new Vector2(size.X - num27, num27 + rarityIndicatorSize);
				ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
				backgroundDrawList.AddTriangleFilled(vector3, vector4, vector5, ImGuiHelper.Color(vector2));
			}
			if (flag6)
			{
				float num28 = base.Settings.GreatIndicatorSize * num21;
				float num29 = 4f * num21;
				float num30 = ((num23 > 0f) ? num23 : 0f);
				float num31 = num22 + num30 + num29;
				float num32 = num22 + num30 + num29;
				Vector2 vector6 = base.Settings.GreatIndicatorPosition switch
				{
					0 => pos + new Vector2(num31 + num28 / 2f, num32), 
					1 => pos + new Vector2(size.X - num31 - num28 / 2f, num32 + (base.Settings.ShowRarityBorder ? base.Settings.RarityIndicatorSize : 0f)), 
					2 => pos + new Vector2(num31 + num28 / 2f, size.Y - num32 - num28), 
					3 => pos + new Vector2(size.X - num31 - num28 / 2f, size.Y - num32 - num28), 
					_ => pos + new Vector2(num31 + num28 / 2f, num32), 
				};
				ImDrawListPtr backgroundDrawList2 = ImGui.GetBackgroundDrawList();
				Vector4 vector7;
				if (flag3)
				{
					vector7 = base.Settings.JewelColorGreat;
				}
				else
				{
					vector7 = (flag2 ? base.Settings.TabletColorGreat : base.Settings.ColorGreat);
				}
				backgroundDrawList2.AddTriangleFilled(vector6, vector6 + new Vector2((0f - num28) / 2f, num28), vector6 + new Vector2(num28 / 2f, num28), ImGuiHelper.Color(vector7));
				backgroundDrawList2.AddTriangle(vector6, vector6 + new Vector2((0f - num28) / 2f, num28), vector6 + new Vector2(num28 / 2f, num28), 4278190080u, Math.Max(1f, 1.5f * num21));
			}
		}
	}

	private void AddStyledRect(ImDrawListPtr dl, Vector2 min, Vector2 max, uint color, float thickness, int style)
	{
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		float num;
		switch (style)
		{
		case 0:
			dl.AddRect(min, max, color, 3f, (ImDrawFlags)240, thickness);
			return;
		default:
			num = 4f;
			break;
		case 1:
			num = 10f;
			break;
		}
		float step = num;
		float space = ((style == 1) ? 5f : 4f);
		DrawDashedLine(dl, new Vector2(min.X, min.Y), new Vector2(max.X, min.Y), color, thickness, step, space);
		DrawDashedLine(dl, new Vector2(max.X, min.Y), new Vector2(max.X, max.Y), color, thickness, step, space);
		DrawDashedLine(dl, new Vector2(max.X, max.Y), new Vector2(min.X, max.Y), color, thickness, step, space);
		DrawDashedLine(dl, new Vector2(min.X, max.Y), new Vector2(min.X, min.Y), color, thickness, step, space);
	}

	private void DrawDashedLine(ImDrawListPtr dl, Vector2 start, Vector2 end, uint color, float thickness, float step, float space)
	{
		Vector2 vector = end - start;
		float num = vector.Length();
		if (!(num <= 0f))
		{
			Vector2 vector2 = vector / num;
			float num3;
			for (float num2 = 0f; num2 < num; num2 += num3 + space)
			{
				num3 = Math.Min(step, num - num2);
				dl.AddLine(start + vector2 * num2, start + vector2 * (num2 + num3), color, thickness);
			}
		}
	}

	private void DrawModListUI(string title, List<string> currentList, List<string> targetList, Vector4 color, bool isCurrentlyBad)
	{
		ImGui.TextColored(color, title);
		if (currentList.Count == 0)
		{
			ImGui.TextDisabled(base.PluginText.T("stashutility.list_empty", "   (List empty)"));
		}
		for (int i = 0; i < currentList.Count; i++)
		{
			string id = currentList[i];
			WaystoneMod? waystoneMod = ModDatabase.AllWaystoneMods.FirstOrDefault((WaystoneMod m) => m.Id == id);
			TabletMod tabletMod = ModDatabase.AllTabletMods.FirstOrDefault((TabletMod m) => m.Id == id);
			string text = waystoneMod?.Name ?? tabletMod?.Name ?? id;
			ImGui.PushID(title + id);
			if (ImGui.Button("X"))
			{
				currentList.RemoveAt(i);
				((PCore<StashUtilitySettings>)this).SaveSettings();
				ImGui.PopID();
				break;
			}
			ImGui.SameLine();
			ImGui.TextUnformatted(text);
			ImGui.SameLine();
			if (ImGui.SmallButton(isCurrentlyBad ? base.PluginText.T("stashutility.set_good", "Set GOOD") : base.PluginText.T("stashutility.set_bad", "Set BAD")))
			{
				targetList.Add(id);
				currentList.RemoveAt(i);
				((PCore<StashUtilitySettings>)this).SaveSettings();
				ImGui.PopID();
				break;
			}
			ImGui.PopID();
		}
	}

	private List<string> GetWaystoneModLines(Item item)
	{
		List<string> list = new List<string>();
		if (item == null)
		{
			return list;
		}
		Mods val = default;
		if (((Entity)item).TryGetComponent<Mods>(out val, true))
		{
			AddModGroup(list, val.ImplicitMods);
			AddModGroup(list, val.ExplicitMods);
			AddModGroup(list, val.EnchantMods);
		}
		ObjectMagicProperties val2 = default;
		if (((Entity)item).TryGetComponent<ObjectMagicProperties>(out val2, true))
		{
			AddModGroup(list, val2.Mods);
		}
		return list;
	}

	private void AddModGroup(List<string> lines, List<(string name, (float value0, float value1) values)> mods)
	{
		foreach (var mod in mods)
		{
			string item = mod.name;
			(float, float) item2 = mod.values;
			string text = FormatModLine(item, item2);
			if (!string.IsNullOrWhiteSpace(text))
			{
				lines.Add(text);
			}
		}
	}

	private string FormatModLine(string template, (float value0, float value1) values)
	{
		if (string.IsNullOrWhiteSpace(template))
		{
			return string.Empty;
		}
		string text = TranslateModName(template);
		string text2 = text;
		if (!float.IsNaN(values.value0))
		{
			var (num, _) = values;
			if (num < 0f && text != template && (text.Contains("less", StringComparison.OrdinalIgnoreCase) || text.Contains("reduced", StringComparison.OrdinalIgnoreCase)))
			{
				num = Math.Abs(num);
			}
			text2 = text2.Replace("{0}", FormatNumber(num), StringComparison.Ordinal);
			if (!float.IsNaN(values.value1))
			{
				float num2 = values.value1;
				if (num2 < 0f && text != template && (text.Contains("less", StringComparison.OrdinalIgnoreCase) || text.Contains("reduced", StringComparison.OrdinalIgnoreCase)))
				{
					num2 = Math.Abs(num2);
				}
				text2 = text2.Replace("{1}", FormatNumber(num2), StringComparison.Ordinal);
			}
		}
		return text2.Trim();
	}

	private string FormatNumber(float value)
	{
		if (Math.Abs(value - MathF.Round(value)) < 0.001f)
		{
			return ((int)MathF.Round(value)).ToString(CultureInfo.InvariantCulture);
		}
		return value.ToString("0.##", CultureInfo.InvariantCulture);
	}

	private Dictionary<GameStats, int> GetStatsFromMods(Mods modsComponent)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		Dictionary<GameStats, int> dictionary = new Dictionary<GameStats, int>();
		if (modsComponent == null || ((RemoteObjectBase)modsComponent).Address == IntPtr.Zero)
		{
			return dictionary;
		}
		try
		{
			ModsOffsets val = ReadMemory<ModsOffsets>(((RemoteObjectBase)modsComponent).Address);
			StatArrayStruct[] array = ReadStdVector<StatArrayStruct>(val.Details0.StatsFromMods);
			foreach (StatArrayStruct val2 in array)
			{
				dictionary[(GameStats)val2.key] = val2.value;
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static int ExtractFirstNumber(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return 0;
		}
		Match match = Regex.Match(text, "\\d+");
		if (match.Success && int.TryParse(match.Value, out var result))
		{
			return result;
		}
		return 0;
	}

	private nint GetItemAddressFromElement(nint elementAddr)
	{
		if (elementAddr == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		for (int i = base.Settings.ScanStartOffset; i + 8 <= base.Settings.ScanEndOffset; i += 8)
		{
			if (TryReadMemory<nint>(elementAddr + i, out nint result) && IsValidItemEntity(result))
			{
				return result;
			}
		}
		return IntPtr.Zero;
	}

	private bool IsValidItemEntity(nint address)
	{
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		if (address == IntPtr.Zero || (ulong)((IntPtr)address).ToInt64() < 65536uL || (ulong)((IntPtr)address).ToInt64() > 140737488355327uL)
		{
			return false;
		}
		try
		{
			if (!TryReadMemory<nint>(address + 8, out nint result))
			{
				return false;
			}
			if (result == IntPtr.Zero || (ulong)((IntPtr)result).ToInt64() < 65536uL || (ulong)((IntPtr)result).ToInt64() > 140737488355327uL)
			{
				return false;
			}
			if (!TryReadMemory<StdWString>(result + 8, out StdWString result2))
			{
				return false;
			}
			if (ReadStdWString(result2).StartsWith("Metadata/Items", StringComparison.Ordinal))
			{
				return true;
			}
		}
		catch
		{
		}
		return false;
	}

	private Item ReadFreshItem(nint itemAddress)
	{
		if (itemAddress == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			object? obj = Activator.CreateInstance(typeof(Item), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[1] { itemAddress }, null);
			return (Item)((obj is Item) ? obj : null);
		}
		catch
		{
			return null;
		}
	}

	private nint ResolvePath(nint root, int[] path)
	{
		//IL_00d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		if (root == IntPtr.Zero)
		{
			if (base.Settings.EnableDebugProbe)
			{
				lock (probeLog)
				{
					probeLog.Clear();
					probeLog.Add("Root address is Zero");
				}
			}
			return IntPtr.Zero;
		}
		nint num = root;
		if (base.Settings.EnableDebugProbe)
		{
			lock (probeLog)
			{
				probeLog.Clear();
				probeLog.Add($"Root: 0x{((IntPtr)num).ToInt64():X}");
			}
		}
		for (int i = 0; i < path.Length; i++)
		{
			int num2 = path[i];
			UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(num);
			nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
			if (base.Settings.EnableDebugProbe)
			{
				lock (probeLog)
				{
					probeLog.Add($"Step {i} [Index {num2}]: parent 0x{((IntPtr)num).ToInt64():X} has {array.Length} children");
				}
			}
			if (num2 < 0 || num2 >= array.Length)
			{
				if (base.Settings.EnableDebugProbe)
				{
					lock (probeLog)
					{
						probeLog.Add($"Error: Index {num2} out of range (0..{array.Length - 1})");
					}
				}
				return IntPtr.Zero;
			}
			num = array[num2];
			if (num != IntPtr.Zero)
			{
				continue;
			}
			if (base.Settings.EnableDebugProbe)
			{
				lock (probeLog)
				{
					probeLog.Add($"Error: Child at index {num2} is null");
				}
			}
			return IntPtr.Zero;
		}
		if (base.Settings.EnableDebugProbe)
		{
			lock (probeLog)
			{
				probeLog.Add($"Success: Resolved to 0x{((IntPtr)num).ToInt64():X}");
			}
		}
		return num;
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
			MethodInfo[] methods = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			readStdWStringMethod = methods.First((MethodInfo m) => m.Name == "ReadStdWString" && m.GetParameters().Length == 1);
			uiParentsObj = PluginUiElementReflection.CreateParents("p1");
			uiParentsObjP2 = PluginUiElementReflection.CreateParents("p2");
			currentUiParentsObj = uiParentsObj;
			Type uiElementParentsType = PluginUiElementReflection.UiElementParentsType;
			if (uiElementParentsType != null)
			{
				updateCacheMethod = uiElementParentsType.GetMethod("UpdateAllParentsParallel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private T ReadMemory<T>(nint address) where T : unmanaged
	{
		if (!readMemoryMethods.TryGetValue(typeof(T), out var value))
		{
			value = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "ReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 1)
				.MakeGenericMethod(typeof(T));
			readMemoryMethods[typeof(T)] = value;
		}
		return (T)value.Invoke(handleObj, new object[1] { address });
	}

	private bool TryReadMemory<T>(nint address, out T result) where T : unmanaged
	{
		try
		{
			if (!tryReadMemoryMethods.TryGetValue(typeof(T), out var value))
			{
				MethodInfo methodInfo = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "TryReadMemory" && m.IsGenericMethod && m.GetParameters().Length == 2);
				methodInfo = methodInfo.MakeGenericMethod(typeof(T));
				tryReadMemoryMethods[typeof(T)] = methodInfo;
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
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		if (!readStdVectorMethods.TryGetValue(typeof(T), out var value))
		{
			value = handleObj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First((MethodInfo m) => m.Name == "ReadStdVector" && m.IsGenericMethod)
				.MakeGenericMethod(typeof(T));
			readStdVectorMethods[typeof(T)] = value;
		}
		return (T[])value.Invoke(handleObj, new object[1] { nativeContainer });
	}

	private string ReadStdWString(StdWString nativeContainer)
	{
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			return (readStdWStringMethod.Invoke(handleObj, new object[1] { nativeContainer }) as string) ?? string.Empty;
		}
		catch
		{
			return string.Empty;
		}
	}

	private void DrawStringList(List<string> list)
	{
		int num = -1;
		for (int i = 0; i < list.Count; i++)
		{
			string value = list[i];
			ImGui.PushID(i);
			if (ImGui.InputText("##val", ref value, 128u))
			{
				list[i] = value;
			}
			ImGui.SameLine();
			if (ImGui.Button("移除##tw_Remove"))
			{
				num = i;
			}
			ImGui.PopID();
		}
		if (num >= 0)
		{
			list.RemoveAt(num);
		}
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	private void DumpUiTreeToFile(nint address)
	{
		if (address == IntPtr.Zero)
		{
			return;
		}
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder2);
		handler.AppendLiteral("UI Tree Dump from root: 0x");
		handler.AppendFormatted(((IntPtr)address).ToInt64(), "X");
		stringBuilder2.AppendLine(ref handler);
		DumpUiTreeRecursive(address, "", 0, stringBuilder);
		try
		{
			string text = Path.Combine(base.DllDirectory, "config");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "ui_tree_dump.txt");
			File.WriteAllText(text2, stringBuilder.ToString());
			Console.WriteLine("[StashUtility] Dumped UI tree to " + text2);
		}
		catch (Exception value)
		{
			Console.WriteLine($"[StashUtility] Failed to dump UI tree: {value}");
		}
	}

	private void DumpUiTreeRecursive(nint address, string prefix, int depth, StringBuilder sb)
	{
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_0186: Unknown result type (might be due to invalid IL or missing references)
		if (address == IntPtr.Zero || depth > 8)
		{
			return;
		}
		UiElementBaseOffset val = ReadMemory<UiElementBaseOffset>(address);
		nint[] array = ReadStdVector<nint>(val.ChildrensPtr);
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(34, 6, stringBuilder);
		handler.AppendFormatted(prefix);
		handler.AppendLiteral("Addr: 0x");
		handler.AppendFormatted(((IntPtr)address).ToInt64(), "X");
		handler.AppendLiteral(", Vis: ");
		handler.AppendFormatted(UiElementBaseFuncs.IsVisibleChecker(val.Flags));
		handler.AppendLiteral(", Kids: ");
		handler.AppendFormatted(array.Length);
		handler.AppendLiteral(", Size: <");
		handler.AppendFormatted(val.UnscaledSize.X);
		handler.AppendLiteral(",");
		handler.AppendFormatted(val.UnscaledSize.Y);
		handler.AppendLiteral(">");
		stringBuilder2.AppendLine(ref handler);
		for (int i = 0; i + 8 <= 2048; i += 8)
		{
			if (TryReadMemory<nint>(address + i, out nint result) && result != IntPtr.Zero && (ulong)((IntPtr)result).ToInt64() >= 65536uL && (ulong)((IntPtr)result).ToInt64() <= 140737488355327uL && TryReadMemory<nint>(result + 8, out nint result2) && result2 != IntPtr.Zero && (ulong)((IntPtr)result2).ToInt64() >= 65536uL && (ulong)((IntPtr)result2).ToInt64() <= 140737488355327uL && TryReadMemory<StdWString>(result2 + 8, out StdWString result3))
			{
				string text = ReadStdWString(result3);
				if (text != null && text.StartsWith("Metadata/", StringComparison.Ordinal))
				{
					stringBuilder = sb;
					StringBuilder stringBuilder3 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(71, 5, stringBuilder);
					handler.AppendFormatted(prefix);
					handler.AppendLiteral("  ==> Found Metadata Pointer at offset 0x");
					handler.AppendFormatted(i, "X");
					handler.AppendLiteral(": Entity=0x");
					handler.AppendFormatted(((IntPtr)result).ToInt64(), "X");
					handler.AppendLiteral(", Details=0x");
					handler.AppendFormatted(((IntPtr)result2).ToInt64(), "X");
					handler.AppendLiteral(", Path=");
					handler.AppendFormatted(text);
					stringBuilder3.AppendLine(ref handler);
				}
			}
		}
		for (int j = 0; j < array.Length; j++)
		{
			DumpUiTreeRecursive(array[j], prefix + $"  [{j}] ", depth + 1, sb);
		}
	}

	private void DumpAllWaystonesMemory(Item item)
	{
		//IL_057c: Unknown result type (might be due to invalid IL or missing references)
		//IL_07fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0818: Unknown result type (might be due to invalid IL or missing references)
		//IL_0822: Expected I4, but got Unknown
		//IL_074e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0768: Unknown result type (might be due to invalid IL or missing references)
		//IL_0772: Expected I4, but got Unknown
		if (item == null)
		{
			return;
		}
		try
		{
			string text = Path.Combine(base.DllDirectory, "config");
			Directory.CreateDirectory(text);
			string path = Path.Combine(text, "waystone_memory_dump.txt");
			if (!hasClearedDumpFile)
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				hasClearedDumpFile = true;
			}
			List<string> list = new List<string>();
			list.Add($"=== WAYSTONE MEMORY DUMP: {DateTime.Now} ===");
			Base val = default;
			if (((Entity)item).TryGetComponent<Base>(out val, true))
			{
				list.Add("Item Name: " + val.BaseItemName);
			}
			list.Add("Item Path: " + ((Entity)item).Path);
			FieldInfo field = typeof(Entity).GetField("componentAddresses", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field != null && field.GetValue(item) is ConcurrentDictionary<string, nint> concurrentDictionary)
			{
				list.Add("Available Components:");
				foreach (KeyValuePair<string, nint> item2 in concurrentDictionary)
				{
					list.Add($"  - {item2.Key} at 0x{((IntPtr)item2.Value).ToInt64():X}");
				}
				if (concurrentDictionary.TryGetValue("Map", out var value) && value != IntPtr.Zero)
				{
					list.Add("Map Component Hex Dump (0x80 bytes):");
					for (int i = 0; i < 128; i += 8)
					{
						TryReadMemory<long>(value + i, out var result);
						TryReadMemory<int>(value + i, out var result2);
						TryReadMemory<int>(value + i + 4, out var result3);
						list.Add($"  +0x{i:X2}: {result:X16} | int32: {result2}, {result3}");
					}
					TryReadMemory<nint>(value + 16, out nint result4);
					list.Add($"Map Component Details Pointer: 0x{((IntPtr)result4).ToInt64():X}");
					if (result4 != IntPtr.Zero)
					{
						list.Add("Map Component Details Hex Dump (0x80 bytes):");
						for (int j = 0; j < 128; j += 8)
						{
							TryReadMemory<long>(result4 + j, out var result5);
							TryReadMemory<int>(result4 + j, out var result6);
							TryReadMemory<int>(result4 + j + 4, out var result7);
							list.Add($"  Details +0x{j:X2}: {result5:X16} | int32: {result6}, {result7}");
						}
					}
				}
				if (concurrentDictionary.TryGetValue("LocalStats", out var value2) && value2 != IntPtr.Zero)
				{
					list.Add("LocalStats Component Hex Dump (0x80 bytes):");
					for (int k = 0; k < 128; k += 8)
					{
						TryReadMemory<long>(value2 + k, out var result8);
						TryReadMemory<int>(value2 + k, out var result9);
						TryReadMemory<int>(value2 + k + 4, out var result10);
						list.Add($"  +0x{k:X2}: {result8:X16} | int32: {result9}, {result10}");
					}
				}
				if (concurrentDictionary.TryGetValue("Quality", out var value3) && value3 != IntPtr.Zero)
				{
					list.Add("Quality Component Hex Dump (0x40 bytes):");
					for (int l = 0; l < 64; l += 8)
					{
						TryReadMemory<long>(value3 + l, out var result11);
						TryReadMemory<int>(value3 + l, out var result12);
						TryReadMemory<int>(value3 + l + 4, out var result13);
						list.Add($"  +0x{l:X2}: {result11:X16} | int32: {result12}, {result13}");
					}
				}
			}
			Mods val2 = default;
			if (((Entity)item).TryGetComponent<Mods>(out val2, true))
			{
				list.Add($"Rarity: {val2.Rarity}");
				list.Add("Implicit Mods:");
				foreach (var implicitMod in val2.ImplicitMods)
				{
					list.Add($"  - {implicitMod.Item1}: values = ({implicitMod.Item2.Item1}, {implicitMod.Item2.Item2})");
				}
				list.Add("Explicit Mods:");
				foreach (var explicitMod in val2.ExplicitMods)
				{
					list.Add($"  - {explicitMod.Item1}: values = ({explicitMod.Item2.Item1}, {explicitMod.Item2.Item2})");
				}
				list.Add("Mods StatsFromMods:");
				foreach (KeyValuePair<GameStats, int> statsFromMod in GetStatsFromMods(val2))
				{
					list.Add($"  - {statsFromMod.Key} ({(int)statsFromMod.Key}) = {statsFromMod.Value}");
				}
			}
			ObjectMagicProperties val3 = default;
			if (((Entity)item).TryGetComponent<ObjectMagicProperties>(out val3, true))
			{
				list.Add("ObjectMagicProperties ModStats:");
				foreach (KeyValuePair<GameStats, int> modStat in val3.ModStats)
				{
					list.Add($"  - {modStat.Key} ({(int)modStat.Key}) = {modStat.Value}");
				}
			}
			list.Add("=========================================\n");
			File.AppendAllLines(path, list);
		}
		catch
		{
		}
	}

	private static string TranslateModName(string rawName)
	{
		if (string.IsNullOrEmpty(rawName))
		{
			return string.Empty;
		}
		string text = rawName;
		while (text.Length > 0 && char.IsDigit(text[text.Length - 1]))
		{
			text = text.Substring(0, text.Length - 1);
		}
		if (MapModTranslations.TryGetValue(text, out var value))
		{
			return value;
		}
		return rawName;
	}

	private string NormalizeForMatching(string input)
	{
		if (string.IsNullOrEmpty(input))
		{
			return string.Empty;
		}
		string input2 = RangeRegex.Replace(input, "");
		input2 = DigitsRegex.Replace(input2, "");
		input2 = CleanRegex.Replace(input2, "");
		return SpacesRegex.Replace(input2, " ").Trim().ToLowerInvariant();
	}

	private static bool IsGeneralMod(TabletMod m)
	{
		if (!m.Id.Contains("Breach", StringComparison.OrdinalIgnoreCase) && !m.Id.Contains("Expedition", StringComparison.OrdinalIgnoreCase) && !m.Id.Contains("Delirium", StringComparison.OrdinalIgnoreCase) && !m.Id.Contains("Abyss", StringComparison.OrdinalIgnoreCase) && !m.Id.Contains("Incursion", StringComparison.OrdinalIgnoreCase) && !m.Id.Contains("Ritual", StringComparison.OrdinalIgnoreCase))
		{
			return !m.Id.Contains("Irradiated", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private void DrawModConfigRow(TabletProfile profile, string tabId, TabletMod mod)
	{
		bool flag = profile.GoodModPatterns.Contains(mod.Id);
		bool flag2 = profile.BadModPatterns.Contains(mod.Id);
		bool flag3 = profile.GodModPatterns.Contains(mod.Id);
		ImGui.TextWrapped(mod.Name.Replace("%", "%%"));
		if (ImGui.Checkbox(base.PluginText.Label("stashutility.tablet.good", "Good", "g_" + tabId + "_" + mod.Id), ref flag))
		{
			if (flag)
			{
				profile.GoodModPatterns.Add(mod.Id);
				profile.BadModPatterns.Remove(mod.Id);
				profile.GodModPatterns.Remove(mod.Id);
			}
			else
			{
				profile.GoodModPatterns.Remove(mod.Id);
			}
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		ImGui.SameLine(100f);
		if (ImGui.Checkbox(base.PluginText.Label("stashutility.tablet.bad", "Bad", "b_" + tabId + "_" + mod.Id), ref flag2))
		{
			if (flag2)
			{
				profile.BadModPatterns.Add(mod.Id);
				profile.GoodModPatterns.Remove(mod.Id);
				profile.GodModPatterns.Remove(mod.Id);
			}
			else
			{
				profile.BadModPatterns.Remove(mod.Id);
			}
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		ImGui.SameLine(190f);
		if (ImGui.Checkbox(base.PluginText.Label("stashutility.tablet.god", "God", "god_" + tabId + "_" + mod.Id), ref flag3))
		{
			if (flag3)
			{
				profile.GodModPatterns.Add(mod.Id);
				profile.GoodModPatterns.Remove(mod.Id);
				profile.BadModPatterns.Remove(mod.Id);
			}
			else
			{
				profile.GodModPatterns.Remove(mod.Id);
			}
			((PCore<StashUtilitySettings>)this).SaveSettings();
		}
		ImGuiHelper.ToolTip(base.PluginText.T("stashutility.tablet.god_tooltip", "A God mod immediately flags the tablet as Good/Great, ignoring any Bad mods."), 35f);
		if ((flag | flag3) && mod.MinRoll != mod.MaxRoll)
		{
			if (!profile.ModRequiredMinRolls.ContainsKey(mod.Id))
			{
				profile.ModRequiredMinRolls[mod.Id] = mod.MinRoll;
			}
			float num = profile.ModRequiredMinRolls[mod.Id];
			ImGui.Indent(20f);
			int num2 = (int)num;
			ImGui.SetNextItemWidth(150f);
			string text = (mod.Name.Contains("%") ? "%d%%" : "%d");
			if (ImGui.SliderInt("Req. Min Roll##min_" + tabId + "_" + mod.Id, ref num2, (int)mod.MinRoll, (int)mod.MaxRoll, text))
			{
				profile.ModRequiredMinRolls[mod.Id] = num2;
				((PCore<StashUtilitySettings>)this).SaveSettings();
			}
			ImGui.Unindent(20f);
		}
		ImGui.Separator();
	}
}
