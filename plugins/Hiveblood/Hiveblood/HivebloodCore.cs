using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteObjects;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.Utils;
using ImGuiNET;
using Newtonsoft.Json;

namespace Hiveblood;

public sealed class HivebloodCore : PCore<HivebloodSettings>
{
	private const int GainDedupSeconds = 4;

	private readonly HivebloodUiScanner scanner = new HivebloodUiScanner();

	private readonly List<long> scanGainsScratch = new List<long>();

	private readonly Dictionary<string, DateTime> recentGainKeys = new Dictionary<string, DateTime>(StringComparer.Ordinal);

	private readonly Stopwatch gainSaveDebounce = Stopwatch.StartNew();

	private readonly Stopwatch uiScanTimer = Stopwatch.StartNew();

	private bool pendingTrackerSave;

	private string lastStatus = string.Empty;

	private Vector2 lastInventoryOverlayPosition;

	private bool hasLastInventoryOverlayPosition;

	private bool positionDummySeeded;

	private string SettingsPath => Path.Join(base.DllDirectory, "config", "settings.txt");

	public override void OnEnable(bool isGameOpened)
	{
		if (File.Exists(SettingsPath))
		{
			try
			{
				string text = File.ReadAllText(SettingsPath);
				base.Settings = JsonConvert.DeserializeObject<HivebloodSettings>(text) ?? new HivebloodSettings();
			}
			catch
			{
				base.Settings = new HivebloodSettings();
			}
		}
	}

	public override void OnDisable()
	{
		FlushPendingTrackerSave(force: true);
		scanner.ResetProcess();
		((PCore<HivebloodSettings>)(object)this).SaveSettings();
	}

	public override void SaveSettings()
	{
		string directoryName = Path.GetDirectoryName(SettingsPath);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		File.WriteAllText(SettingsPath, JsonConvert.SerializeObject((object)base.Settings, (Formatting)1));
	}

	public override void DrawSettings()
	{
		ImGui.PushStyleColor((ImGuiCol)0, new Vector4(1f, 0.92f, 0.2f, 1f));
		ImGui.TextWrapped("追踪巢裔之血；从创生之树与裂痕提示同步。先造访创生之树一次，以校正数量。");
		ImGui.PopStyleColor();
		ImGui.Separator();
		ImGui.Checkbox("只在开启物品栏时显示##tw_Only when inventory is open", ref base.Settings.ShowOnlyWithInventory);
		ImGui.Checkbox("关闭物品栏时也显示##tw_Also show when inventory is closed", ref base.Settings.ShowAlways);
		ImGui.SliderFloat("字体比例##tw_Font scale", ref base.Settings.OverlayFontScale, 0.75f, 1.6f, "%.2f");
		int overlayAnchor = (int)base.Settings.OverlayAnchor;
		if (ImGui.Combo("定位锚点##Position anchor", ref overlayAnchor, "物品栏左上角\0物品栏底部（金币上方）\0自定义屏幕位置\0"))
		{
			base.Settings.OverlayAnchor = (HivebloodOverlayAnchor)overlayAnchor;
		}
		ImGui.DragFloat2("相对定位点的位移（像素）##tw_Offset from anchor (px)", ref base.Settings.OverlayOffset, 1f, -400f, 400f, "%.0f");
		ImGuiHelper.ToolTip("底部锚点位于物品栏左侧边缘、金币栏正上方。可拖动 X/Y 微调。", 35f);
		ImGui.Checkbox("显示定位范例（拖拽后关闭）##tw_Show position dummy (drag, then disable)", ref base.Settings.ShowPositionDummy);
		ImGuiHelper.ToolTip("在游戏内显示可拖拽预览并保存固定屏幕坐标，同时切换为自定义屏幕位置。", 35f);
		if (base.Settings.ShowPositionDummy || base.Settings.OverlayAnchor == HivebloodOverlayAnchor.CustomScreen)
		{
			ImGui.DragFloat2("屏幕位置（像素）##tw_Screen position (px)", ref base.Settings.OverlayScreenPosition, 1f, 0f, 4000f, "%.0f");
		}
		ImGui.ColorEdit4("文字颜色##tw_Text color", ref base.Settings.TextColor);
		ImGui.Checkbox("接近上限（十万）时警示##tw_Warn near cap (100,000)", ref base.Settings.WarnNearCap);
		ImGui.SliderInt("最低警示数量##tw_Warn from amount", ref base.Settings.WarnThreshold, 80000, 100000);
		ImGuiHelper.ToolTip("超过阈值后文字变为橙红色并闪烁，即使关闭物品栏也会在最后一次位置保持显示。", 35f);
		ImGui.Checkbox("显示上次同步后获得的数量##tw_Show gains since last tree sync", ref base.Settings.ShowSessionGains);
		ImGui.Checkbox("调试状态列##tw_Debug status line", ref base.Settings.DebugStatusLine);
		ImGui.SliderInt("界面扫描间隔（毫秒）##tw_UI scan interval (ms)", ref base.Settings.ScanIntervalMs, 150, 1000);
		ImGuiHelper.ToolTip("读取游戏界面树的频率。数值越低反应越快但 CPU 占用更高（默认 300）。", 35f);
		ImGui.Separator();
		DrawStatusBlock();
		if (ImGui.Button("重置追踪##tw_Reset tracker"))
		{
			base.Settings.EstimatedAmount = 0L;
			base.Settings.HasSyncedOnce = false;
			base.Settings.LastTreeSyncUtc = DateTime.MinValue;
			base.Settings.SessionGainSinceSync = 0L;
			recentGainKeys.Clear();
			QueueTrackerSave(immediate: true);
		}
		ImGui.SameLine();
		if (ImGui.Button("立即保存##tw_Save now"))
		{
			FlushPendingTrackerSave(force: true);
			((PCore<HivebloodSettings>)(object)this).SaveSettings();
		}
	}

	public override void DrawUI()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		if ((int)Core.States.GameCurrentState != 4 || (!Core.Process.Foreground && Process.GetCurrentProcess().MainWindowHandle != GetForegroundWindow()))
		{
			return;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		if (((RemoteObjectBase)gameUi).Address == IntPtr.Zero)
		{
			return;
		}
		if (!base.Settings.ShowPositionDummy)
		{
			positionDummySeeded = false;
		}
		bool isVisible = gameUi.RightPanel.IsVisible;
		bool flag = IsCapWarningActive();
		bool showPositionDummy = base.Settings.ShowPositionDummy;
		if (ShouldScanUi(isVisible, flag, showPositionDummy))
		{
			UpdateTracker(((RemoteObjectBase)gameUi).Address);
		}
		FlushPendingTrackerSave();
		if ((!base.Settings.ShowOnlyWithInventory || isVisible || base.Settings.ShowAlways || flag || showPositionDummy) && ShouldDrawOverlay(isVisible, showPositionDummy))
		{
			if (showPositionDummy)
			{
				EnsurePositionDummySeeded(gameUi.RightPanel, isVisible);
				DrawPositionDummy();
			}
			else
			{
				DrawOverlay(gameUi.RightPanel, isVisible);
			}
		}
	}

	private bool ShouldScanUi(bool inventoryOpen, bool nearCap, bool positioningDummy)
	{
		int val = Math.Clamp(base.Settings.ScanIntervalMs, 150, 2000);
		val = ((!(((inventoryOpen | positioningDummy) || base.Settings.ShowAlways) | nearCap)) ? Math.Max(val, 400) : Math.Min(val, 250));
		if (uiScanTimer.ElapsedMilliseconds < val)
		{
			return false;
		}
		uiScanTimer.Restart();
		return true;
	}

	private void UpdateTracker(nint gameUiRoot)
	{
		if (!scanner.TryScan(gameUiRoot, out var treeTotal, scanGainsScratch))
		{
			return;
		}
		bool flag = false;
		bool immediate = false;
		if (treeTotal.HasValue)
		{
			long num = Math.Clamp(treeTotal.Value, 0L, 100000L);
			if (base.Settings.EstimatedAmount != num || !base.Settings.HasSyncedOnce)
			{
				base.Settings.EstimatedAmount = num;
				base.Settings.HasSyncedOnce = true;
				base.Settings.LastTreeSyncUtc = DateTime.UtcNow;
				base.Settings.SessionGainSinceSync = 0L;
				recentGainKeys.Clear();
				flag = true;
				immediate = true;
				lastStatus = $"已从创生之树同步：{num:N0}";
			}
		}
		foreach (long item in scanGainsScratch)
		{
			string key = $"+{item}";
			DateTime utcNow = DateTime.UtcNow;
			if (!recentGainKeys.TryGetValue(key, out var value) || !((utcNow - value).TotalSeconds < 4.0))
			{
				recentGainKeys[key] = utcNow;
				base.Settings.EstimatedAmount = Math.Clamp(base.Settings.EstimatedAmount + item, 0L, 100000L);
				base.Settings.SessionGainSinceSync += item;
				if (!base.Settings.HasSyncedOnce)
				{
					base.Settings.HasSyncedOnce = true;
				}
				flag = true;
				lastStatus = $"+{item:N0} 巢裔之血";
			}
		}
		if (flag)
		{
			QueueTrackerSave(immediate);
		}
	}

	private void QueueTrackerSave(bool immediate)
	{
		pendingTrackerSave = true;
		if (immediate)
		{
			FlushPendingTrackerSave(force: true);
		}
	}

	private void FlushPendingTrackerSave(bool force = false)
	{
		if (pendingTrackerSave && (force || !(gainSaveDebounce.Elapsed.TotalSeconds < 1.5)))
		{
			((PCore<HivebloodSettings>)(object)this).SaveSettings();
			pendingTrackerSave = false;
			gainSaveDebounce.Restart();
		}
	}

	private bool ShouldDrawOverlay(bool inventoryOpen, bool positioningDummy)
	{
		if (positioningDummy)
		{
			return true;
		}
		if (!base.Settings.HasSyncedOnce && base.Settings.EstimatedAmount <= 0)
		{
			return base.Settings.DebugStatusLine;
		}
		if (base.Settings.ShowOnlyWithInventory && !inventoryOpen && !base.Settings.ShowAlways && !IsCapWarningActive())
		{
			return false;
		}
		return true;
	}

	private bool IsCapWarningActive()
	{
		if (base.Settings.WarnNearCap && base.Settings.HasSyncedOnce)
		{
			return base.Settings.EstimatedAmount >= base.Settings.WarnThreshold;
		}
		return false;
	}

	private static float CapWarningBlinkAlpha()
	{
		if (Environment.TickCount / 500 % 2 != 0)
		{
			return 0.4f;
		}
		return 1f;
	}

	private void DrawOverlay(UiElementBase rightPanel, bool inventoryOpen)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float num = Math.Clamp(base.Settings.OverlayFontScale, 0.75f, 1.6f);
		float num2 = ImGui.GetFontSize() * num;
		BuildOverlayLines(out string line, out string line2);
		Vector2 vector = ResolveOverlayPosition(rightPanel, inventoryOpen);
		Vector4 color = ResolveOverlayColor();
		DrawOverlayLines(foregroundDrawList, font, num2, num, vector, color, line, line2);
		if (base.Settings.DebugStatusLine && !string.IsNullOrEmpty(lastStatus))
		{
			uint shadowColor = ImGui.ColorConvertFloat4ToU32(base.Settings.ShadowColor);
			Vector2 pos = vector + new Vector2(0f, 36f);
			DrawShadowedText(foregroundDrawList, font, num2 * 0.8f, pos, shadowColor, ImGui.ColorConvertFloat4ToU32(new Vector4(0.7f, 0.7f, 0.7f, 1f)), lastStatus);
		}
	}

	private void DrawPositionDummy()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0276: Unknown result type (might be due to invalid IL or missing references)
		//IL_027b: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float num = Math.Clamp(base.Settings.OverlayFontScale, 0.75f, 1.6f);
		float fontSize = ImGui.GetFontSize() * num;
		BuildOverlayLines(out string line, out string line2);
		Vector2 overlayScreenPosition = base.Settings.OverlayScreenPosition;
		Vector4 color = ResolveOverlayColor();
		Vector2 vector = ImGui.CalcTextSize(line);
		float num2 = vector.X;
		float num3 = vector.Y * (num / Math.Max(ImGui.GetFontSize(), 1f));
		if (!string.IsNullOrEmpty(line2))
		{
			Vector2 vector2 = ImGui.CalcTextSize(line2);
			num2 = MathF.Max(num2, vector2.X);
			num3 += vector2.Y * (num / Math.Max(ImGui.GetFontSize(), 1f)) * 0.9f + 2f;
		}
		DrawOverlayLines(foregroundDrawList, font, fontSize, num, overlayScreenPosition, color, line, line2);
		Vector2 vector3 = overlayScreenPosition - new Vector2(4f, 4f);
		Vector2 vector4 = overlayScreenPosition + new Vector2(num2, num3) + new Vector2(4f, 4f);
		foregroundDrawList.AddRect(vector3, vector4, ImGuiHelper.Color(new Vector4(0.4f, 0.85f, 1f, 0.85f)), 4f, (ImDrawFlags)0, 1.5f);
		string text = "拖拽移动位置，完成后在设置中关闭定位范例。";
		Vector2 vector5 = ImGui.CalcTextSize(text);
		Vector2 vector6 = new Vector2(overlayScreenPosition.X, overlayScreenPosition.Y - vector5.Y - 6f);
		foregroundDrawList.AddText(vector6 + Vector2.One, ImGuiHelper.Color(new Vector4(0f, 0f, 0f, 0.9f)), text);
		foregroundDrawList.AddText(vector6, ImGuiHelper.Color(new Vector4(0.75f, 0.9f, 1f, 0.95f)), text);
		ImGui.SetNextWindowPos(overlayScreenPosition, (ImGuiCond)1);
		ImGui.SetNextWindowSize(new Vector2(num2 + 8f, num3 + 8f), (ImGuiCond)1);
		ImGui.PushStyleVar((ImGuiStyleVar)2, Vector2.Zero);
		ImGui.PushStyleVar((ImGuiStyleVar)4, 0f);
		ImGui.PushStyleColor((ImGuiCol)2, Vector4.Zero);
		if (!ImGui.Begin("###HivebloodPositionDummy", (ImGuiWindowFlags)399))
		{
			ImGui.PopStyleColor();
			ImGui.PopStyleVar(2);
			ImGui.End();
			return;
		}
		ImGui.InvisibleButton("##drag", new Vector2(num2 + 8f, num3 + 8f));
		if (ImGui.IsItemActive() && ImGui.IsMouseDragging((ImGuiMouseButton)0))
		{
			HivebloodSettings settings = base.Settings;
			Vector2 overlayScreenPosition2 = settings.OverlayScreenPosition;
			ImGuiIOPtr iO = ImGui.GetIO();
			settings.OverlayScreenPosition = overlayScreenPosition2 + iO.MouseDelta;
		}
		bool flag = ImGui.IsItemDeactivated();
		ImGui.End();
		ImGui.PopStyleColor();
		ImGui.PopStyleVar(2);
		if (flag)
		{
			base.Settings.OverlayAnchor = HivebloodOverlayAnchor.CustomScreen;
			base.Settings.OverlayOffset = Vector2.Zero;
			lastInventoryOverlayPosition = base.Settings.OverlayScreenPosition;
			hasLastInventoryOverlayPosition = true;
			((PCore<HivebloodSettings>)(object)this).SaveSettings();
		}
	}

	private void BuildOverlayLines(out string line1, out string? line2)
	{
		line2 = null;
		if (!base.Settings.HasSyncedOnce)
		{
			line1 = "巢裔之血：请先造访创生之树";
			return;
		}
		line1 = $"巢裔之血：{base.Settings.EstimatedAmount:N0}";
		if (base.Settings.ShowSessionGains && base.Settings.SessionGainSinceSync > 0)
		{
			line2 = $"（同步后 +{base.Settings.SessionGainSinceSync:N0}）";
		}
	}

	private Vector4 ResolveOverlayColor()
	{
		Vector4 result = base.Settings.TextColor;
		if (IsCapWarningActive())
		{
			result = new Vector4(1f, 0.45f, 0.35f, 1f);
			result.W *= CapWarningBlinkAlpha();
		}
		return result;
	}

	private void DrawOverlayLines(ImDrawListPtr fg, ImFontPtr font, float fontSize, float scale, Vector2 pos, Vector4 color, string line1, string? line2)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		uint textColor = ImGui.ColorConvertFloat4ToU32(color);
		uint shadowColor = ImGui.ColorConvertFloat4ToU32(base.Settings.ShadowColor);
		DrawShadowedText(fg, font, fontSize, pos, shadowColor, textColor, line1);
		if (!string.IsNullOrEmpty(line2))
		{
			Vector2 pos2 = pos + new Vector2(0f, ImGui.CalcTextSize(line1).Y * (scale / Math.Max(ImGui.GetFontSize(), 1f)) + 2f);
			DrawShadowedText(fg, font, fontSize * 0.9f, pos2, shadowColor, textColor, line2);
		}
	}

	private void EnsurePositionDummySeeded(UiElementBase rightPanel, bool inventoryOpen)
	{
		if (positionDummySeeded)
		{
			return;
		}
		if (base.Settings.OverlayAnchor != HivebloodOverlayAnchor.CustomScreen)
		{
			if (inventoryOpen && rightPanel.Size.X > 0f)
			{
				base.Settings.OverlayScreenPosition = ResolveInventoryAnchorPosition(rightPanel);
			}
			else if (hasLastInventoryOverlayPosition)
			{
				base.Settings.OverlayScreenPosition = lastInventoryOverlayPosition;
			}
			base.Settings.OverlayAnchor = HivebloodOverlayAnchor.CustomScreen;
			base.Settings.OverlayOffset = Vector2.Zero;
		}
		positionDummySeeded = true;
	}

	private void DrawShadowedText(ImDrawListPtr draw, ImFontPtr font, float fontSize, Vector2 pos, uint shadowColor, uint textColor, string text)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		draw.AddText(font, fontSize, pos + new Vector2(1f, 1f), shadowColor, text);
		draw.AddText(font, fontSize, pos, textColor, text);
	}

	private void DrawStatusBlock()
	{
		ImGui.TextDisabled("追踪器");
		ImGui.BulletText(base.Settings.HasSyncedOnce ? $"当前估算：{base.Settings.EstimatedAmount:N0}" : "尚未校准");
		if (base.Settings.LastTreeSyncUtc != DateTime.MinValue)
		{
			ImGui.BulletText($"上次创生之树同步：{base.Settings.LastTreeSyncUtc.ToLocalTime():g}");
		}
		if (base.Settings.SessionGainSinceSync > 0)
		{
			ImGui.BulletText($"同步后获得：+{base.Settings.SessionGainSinceSync:N0}");
		}
		if (!string.IsNullOrEmpty(lastStatus))
		{
			ImGui.TextDisabled(lastStatus);
		}
	}

	private Vector2 ResolveOverlayPosition(UiElementBase rightPanel, bool inventoryOpen)
	{
		if (base.Settings.OverlayAnchor == HivebloodOverlayAnchor.CustomScreen)
		{
			return base.Settings.OverlayScreenPosition + base.Settings.OverlayOffset;
		}
		if (!inventoryOpen)
		{
			if (hasLastInventoryOverlayPosition)
			{
				return lastInventoryOverlayPosition;
			}
			return base.Settings.OverlayScreenPosition + base.Settings.OverlayOffset;
		}
		Vector2 result = (lastInventoryOverlayPosition = ResolveInventoryAnchorPosition(rightPanel));
		hasLastInventoryOverlayPosition = true;
		return result;
	}

	private Vector2 ResolveInventoryAnchorPosition(UiElementBase rightPanel)
	{
		Vector2 position = rightPanel.Position;
		Vector2 size = rightPanel.Size;
		Vector2 vector = ((base.Settings.OverlayAnchor != HivebloodOverlayAnchor.InventoryBottomNearGold) ? position : (position + new Vector2(6f, size.Y - 32f)));
		return vector + base.Settings.OverlayOffset;
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();
}
