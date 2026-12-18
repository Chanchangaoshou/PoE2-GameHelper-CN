using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ClickableTransparentOverlay.Win32;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.Utils;
using GameOffsets.Natives;
using GameOffsets.Objects.States.InGameState;
using ImGuiNET;
using Newtonsoft.Json;

namespace NearestEnemyHighlight;

public sealed class NearestEnemyCore : PCore<NearestEnemySettings>
{
	private Entity nearestEnemy;

	private float nearestDistance;

	private string settingsPath;

	private int selectedRuleIndex = -1;

	private CursorRule currentExecutingRule;

	private int currentExecutingPriority;

	private LineOfSightDebugInfo lastLOSDebugInfo;

	private string newProfileName = string.Empty;

	public NearestEnemyCore()
	{
		nearestEnemy = null;
		nearestDistance = float.MaxValue;
	}

	public override void OnEnable(bool isGameOpened)
	{
		settingsPath = Path.Join(base.DllDirectory, "config", "settings.json");
		LoadSettings();
		if (base.Settings.Profiles == null || base.Settings.Profiles.Count == 0)
		{
			base.Settings.Profiles = new Dictionary<string, Profile>();
			CreateDefaultProfile();
		}
	}

	public override void OnDisable()
	{
		((PCore<NearestEnemySettings>)(object)this).SaveSettings();
		nearestEnemy = null;
	}

	public override void DrawSettings()
	{
		ImGui.Text("最近敌人高亮设置");
		ImGui.Separator();
		bool enable = base.Settings.Enable;
		if (ImGui.Checkbox("启用插件##NEH_Enable", ref enable))
		{
			base.Settings.Enable = enable;
		}
		ImGui.Separator();
		if (ImGui.BeginTabBar("MainSettingsTabs"))
		{
			if (ImGui.BeginTabItem("目标锁定##NEH_Target"))
			{
				DrawVisualSettings();
				ImGui.EndTabItem();
			}
			if (ImGui.BeginTabItem("自动化与配置##NEH_Auto"))
			{
				DrawAutomationSettings();
				ImGui.EndTabItem();
			}
			if (ImGui.BeginTabItem("调试信息##NEH_Debug"))
			{
				DrawDebugSettings();
				ImGui.EndTabItem();
			}
			ImGui.EndTabBar();
		}
	}

	private void DrawVisualSettings()
	{
		if (ImGui.CollapsingHeader("敌人高亮外观##NEH_Visual", (ImGuiTreeNodeFlags)32))
		{
			float maxSearchDistance = base.Settings.MaxSearchDistance;
			if (ImGui.DragFloat("最大搜索距离##NEH_MaxDist", ref maxSearchDistance, 1f, 10f, 500f, "%.1f"))
			{
				base.Settings.MaxSearchDistance = Math.Max(10f, Math.Min(500f, maxSearchDistance));
			}
			ImGuiHelper.ToolTip("搜索敌人的最大距离，点击可输入精确数值。", 35f);
			float circleRadius = base.Settings.CircleRadius;
			if (ImGui.DragFloat("高亮圆圈半径##NEH_Rad", ref circleRadius, 0.5f, 5f, 200f, "%.1f"))
			{
				base.Settings.CircleRadius = Math.Max(5f, Math.Min(200f, circleRadius));
			}
			ImGuiHelper.ToolTip("绘制在最近敌人周围的圆圈大小。", 35f);
			float circleThickness = base.Settings.CircleThickness;
			if (ImGui.DragFloat("圆圈线条粗细##NEH_Thick", ref circleThickness, 0.1f, 1f, 20f, "%.1f"))
			{
				base.Settings.CircleThickness = Math.Max(1f, Math.Min(20f, circleThickness));
			}
			ImGuiHelper.ToolTip("圆圈边框的线条宽度。", 35f);
			ImGui.Text("圆圈颜色：");
			Vector4 vector = new Vector4((float)(int)base.Settings.CircleColorR / 255f, (float)(int)base.Settings.CircleColorG / 255f, (float)(int)base.Settings.CircleColorB / 255f, (float)(int)base.Settings.CircleColorA / 255f);
			if (ImGui.ColorEdit4("##CircleColor", ref vector, (ImGuiColorEditFlags)327680))
			{
				base.Settings.CircleColorR = (byte)(vector.X * 255f);
				base.Settings.CircleColorG = (byte)(vector.Y * 255f);
				base.Settings.CircleColorB = (byte)(vector.Z * 255f);
				base.Settings.CircleColorA = (byte)(vector.W * 255f);
			}
			ImGuiHelper.ToolTip("点击开启调色盘，右键可查看更多选项。", 35f);
		}
		if (ImGui.CollapsingHeader("稀有度优先权重##NEH_Weights", (ImGuiTreeNodeFlags)32))
		{
			ImGui.TextColored(new Vector4(1f, 1f, 0f, 1f), "依怪物稀有度设置目标锁定权重：");
			ImGui.Text("权重 0 = 忽略该稀有度｜权重越高 = 优先度越高");
			ImGui.Text("评分公式 = 权重 / 距离（分数越高越优先）");
			ImGui.Spacing();
			float normalMonsterWeight = base.Settings.NormalMonsterWeight;
			if (ImGui.DragFloat("普通怪物权重##NEH_Norm", ref normalMonsterWeight, 1f, 0f, 100f, "%.0f"))
			{
				base.Settings.NormalMonsterWeight = Math.Max(0f, Math.Min(100f, normalMonsterWeight));
			}
			ImGuiHelper.ToolTip("普通（白色）怪物的优先权重，设为 0 表示忽略。", 35f);
			float magicMonsterWeight = base.Settings.MagicMonsterWeight;
			if (ImGui.DragFloat("魔法怪物权重##NEH_Mag", ref magicMonsterWeight, 1f, 0f, 100f, "%.0f"))
			{
				base.Settings.MagicMonsterWeight = Math.Max(0f, Math.Min(100f, magicMonsterWeight));
			}
			ImGuiHelper.ToolTip("魔法（蓝色）怪物的优先权重，设为 0 表示忽略。", 35f);
			float rareMonsterWeight = base.Settings.RareMonsterWeight;
			if (ImGui.DragFloat("稀有怪物权重##NEH_Rare", ref rareMonsterWeight, 1f, 0f, 100f, "%.0f"))
			{
				base.Settings.RareMonsterWeight = Math.Max(0f, Math.Min(100f, rareMonsterWeight));
			}
			ImGuiHelper.ToolTip("稀有（黄色）怪物的优先权重，设为 0 表示忽略。", 35f);
			float uniqueMonsterWeight = base.Settings.UniqueMonsterWeight;
			if (ImGui.DragFloat("传奇怪物权重##NEH_Uniq", ref uniqueMonsterWeight, 1f, 0f, 100f, "%.0f"))
			{
				base.Settings.UniqueMonsterWeight = Math.Max(0f, Math.Min(100f, uniqueMonsterWeight));
			}
			ImGuiHelper.ToolTip("传奇（橘金色）怪物的优先权重，设为 0 表示忽略。", 35f);
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1f), "设置范例：");
			ImGui.BulletText("全部设为 50：单纯锁定距离最近的怪物");
			ImGui.BulletText("传奇 = 100、其余 = 10：优先锁定传奇首领");
			ImGui.BulletText("稀有 = 0：完全忽略稀有怪物");
		}
		if (ImGui.CollapsingHeader("视线遮挡判定 (LOS)##NEH_LOS"))
		{
			bool enableLineOfSight = base.Settings.EnableLineOfSight;
			if (ImGui.Checkbox("启用视线畅通检查##NEH_EnLOS", ref enableLineOfSight))
			{
				base.Settings.EnableLineOfSight = enableLineOfSight;
			}
			ImGuiHelper.ToolTip("仅锁定视线无障碍物遮挡的敌人。", 35f);
			float lineOfSightTolerance = base.Settings.LineOfSightTolerance;
			if (ImGui.DragFloat("障碍物容许数##NEH_LOSTol", ref lineOfSightTolerance, 0.1f, 0f, 10f, "%.1f"))
			{
				base.Settings.LineOfSightTolerance = Math.Max(0f, Math.Min(10f, lineOfSightTolerance));
			}
			ImGuiHelper.ToolTip("允许穿过的障碍格数（0 = 严格无阻挡，越大越宽松）。", 35f);
			bool showLineOfSightDebug = base.Settings.ShowLineOfSightDebug;
			if (ImGui.Checkbox("显示视线检测调试线##NEH_LOSDbg", ref showLineOfSightDebug))
			{
				base.Settings.ShowLineOfSightDebug = showLineOfSightDebug;
			}
			ImGuiHelper.ToolTip("绘制视线射线调试线条。", 35f);
		}
	}

	private void DrawAutomationSettings()
	{
		//IL_038a: Unknown result type (might be due to invalid IL or missing references)
		//IL_038f: Unknown result type (might be due to invalid IL or missing references)
		//IL_03af: Unknown result type (might be due to invalid IL or missing references)
		//IL_07a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_07a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_07c9: Unknown result type (might be due to invalid IL or missing references)
		Profile currentProfile = GetCurrentProfile();
		if (ImGui.CollapsingHeader("配置文件管理##NEH_Prof", (ImGuiTreeNodeFlags)32))
		{
			ImGui.Text("目前使用配置文件：");
			ImGui.SameLine();
			ImGui.TextColored(new Vector4(0f, 1f, 0f, 1f), currentProfile.Name);
			ImGui.Spacing();
			if (ImGui.BeginCombo("选择配置文件##NEH_SelProf", base.Settings.CurrentProfile))
			{
				foreach (string key2 in base.Settings.Profiles.Keys)
				{
					bool flag = base.Settings.CurrentProfile == key2;
					if (ImGui.Selectable(key2, flag))
					{
						SetCurrentProfile(key2);
					}
					if (flag)
					{
						ImGui.SetItemDefaultFocus();
					}
				}
				ImGui.EndCombo();
			}
			ImGui.Spacing();
			if (ImGui.Button("创建新配置文件##NEH_NewProf"))
			{
				ImGui.OpenPopup("CreateProfilePopup");
			}
			ImGui.SameLine();
			if (ImGui.Button("复制目前配置文件##NEH_CloneProf"))
			{
				string text = currentProfile.Name + " Copy";
				int num = 1;
				while (base.Settings.Profiles.ContainsKey(text))
				{
					text = $"{currentProfile.Name} Copy {num}";
					num++;
				}
				CloneProfile(base.Settings.CurrentProfile, text);
			}
			ImGui.SameLine();
			if (ImGui.Button("删除目前配置文件##NEH_DelProf") && base.Settings.Profiles.Count > 1)
			{
				ImGui.OpenPopup("DeleteConfirmPopup");
			}
			if (ImGui.BeginPopup("CreateProfilePopup"))
			{
				ImGui.Text("创建新配置文件");
				ImGui.Separator();
				ImGui.InputText("配置文件名称##NEH_ProfName", ref newProfileName, 100u);
				ImGui.Spacing();
				if (ImGui.Button("创建##NEH_DoCreate") && !string.IsNullOrWhiteSpace(newProfileName) && !base.Settings.Profiles.ContainsKey(newProfileName))
				{
					CreateProfile(newProfileName);
					SetCurrentProfile(newProfileName);
					newProfileName = string.Empty;
					ImGui.CloseCurrentPopup();
				}
				ImGui.SameLine();
				if (ImGui.Button("取消##NEH_CancelCreate"))
				{
					newProfileName = string.Empty;
					ImGui.CloseCurrentPopup();
				}
				if (!string.IsNullOrWhiteSpace(newProfileName) && base.Settings.Profiles.ContainsKey(newProfileName))
				{
					ImGui.TextColored(new Vector4(1f, 0f, 0f, 1f), "此配置文件名称已存在！");
				}
				ImGui.EndPopup();
			}
			if (ImGui.BeginPopup("DeleteConfirmPopup"))
			{
				ImGui.Text("确定删除配置文件「" + base.Settings.CurrentProfile + "」？");
				ImGui.Text("此操作无法复原！");
				ImGui.Separator();
				if (ImGui.Button("确认删除##NEH_DoDel"))
				{
					string currentProfile2 = base.Settings.CurrentProfile;
					DeleteProfile(currentProfile2);
					ImGui.CloseCurrentPopup();
				}
				ImGui.SameLine();
				if (ImGui.Button("取消##NEH_CancelDel"))
				{
					ImGui.CloseCurrentPopup();
				}
				ImGui.EndPopup();
			}
		}
		ImGui.Separator();
		if (ImGui.CollapsingHeader("光标自动追踪##NEH_Cursor", (ImGuiTreeNodeFlags)32))
		{
			bool enableCursorTracking = currentProfile.EnableCursorTracking;
			if (ImGui.Checkbox("启用光标自动追踪最近敌人##NEH_EnCursor", ref enableCursorTracking))
			{
				currentProfile.EnableCursorTracking = enableCursorTracking;
			}
			ImGuiHelper.ToolTip("自动将光标移动至锁定的最近敌人位置。", 35f);
			bool pauseDuringUI = base.Settings.PauseDuringUI;
			if (ImGui.Checkbox("开启界面时自动暂停##NEH_PauseUI", ref pauseDuringUI))
			{
				base.Settings.PauseDuringUI = pauseDuringUI;
			}
			VK toggleHotKey = currentProfile.ToggleHotKey;
			ImGui.Text("切换热键：");
			ImGui.SameLine();
			if (ImGuiHelper.NonContinuousEnumComboBox<VK>("##ToggleHotKey", ref toggleHotKey))
			{
				currentProfile.ToggleHotKey = toggleHotKey;
			}
			ImGuiHelper.ToolTip("在游戏中按下此键可快速开关光标追踪。", 35f);
		}
		ImGui.Separator();
		if (ImGui.CollapsingHeader("光标检测与按键规则##NEH_Rules", (ImGuiTreeNodeFlags)32))
		{
			if (ImGui.Button("添加规则##NEH_AddRule"))
			{
				currentProfile.CursorRules.Add(CursorRule.CreateDefault());
			}
			ImGui.SameLine();
			ImGui.Text($"（此配置文件共 {currentProfile.CursorRules.Count} 条规则）");
			ImGui.Separator();
			for (int i = 0; i < currentProfile.CursorRules.Count; i++)
			{
				CursorRule cursorRule = currentProfile.CursorRules[i];
				ImGui.PushID(i);
				bool enabled = cursorRule.Enabled;
				if (ImGui.Checkbox("启用##NEH_REn", ref enabled))
				{
					cursorRule.Enabled = enabled;
				}
				ImGui.SameLine();
				string name = cursorRule.Name;
				ImGui.SetNextItemWidth(150f);
				if (ImGui.InputText("名称##NEH_RName", ref name, 100u))
				{
					cursorRule.Name = name;
				}
				ImGui.SameLine();
				int priority = cursorRule.Priority;
				ImGui.SetNextItemWidth(80f);
				if (ImGui.DragInt("优先级##NEH_RPrio", ref priority, 1f, 1, 999))
				{
					cursorRule.Priority = Math.Max(1, Math.Min(999, priority));
				}
				ImGuiHelper.ToolTip("数值越大优先级越高。", 35f);
				ImGui.SameLine();
				if (ImGui.Button("删除##NEH_RDel"))
				{
					currentProfile.CursorRules.RemoveAt(i);
					ImGui.PopID();
					break;
				}
				ImGui.Indent();
				bool useKeySequence = cursorRule.UseKeySequence;
				if (ImGui.Checkbox("使用连续按键序列（连招）##NEH_UseSeq", ref useKeySequence))
				{
					cursorRule.UseKeySequence = useKeySequence;
				}
				ImGuiHelper.ToolTip("启用后可设置多键连按序列取代单一按键。", 35f);
				if (cursorRule.UseKeySequence)
				{
					ImGui.Text("按键序列：");
					ImGui.Indent();
					if (cursorRule.KeySequence.HasActions)
					{
						for (int j = 0; j < cursorRule.KeySequence.Actions.Count; j++)
						{
							KeyAction keyAction = cursorRule.KeySequence.Actions[j];
							ImGui.PushID($"action_{i}_{j}");
							ImGui.Text($"{j + 1}.");
							ImGui.SameLine();
							KeybindCapture.DrawKeybindCapture(i * 1000 + j, keyAction, keyAction.GetDisplayString());
							ImGui.SameLine();
							int delayMs = keyAction.DelayMs;
							ImGui.SetNextItemWidth(80f);
							if (ImGui.DragInt("毫秒##NEH_ADelay", ref delayMs, 1f, 0, 5000))
							{
								keyAction.DelayMs = Math.Max(0, Math.Min(5000, delayMs));
							}
							ImGui.SameLine();
							if (ImGui.Button($"移除##action_{j}"))
							{
								cursorRule.KeySequence.RemoveAction(j);
								ImGui.PopID();
								break;
							}
							ImGui.PopID();
						}
					}
					else
					{
						ImGui.Text("序列内尚无动作");
					}
					if (ImGui.Button($"添加动作##rule_{i}"))
					{
						cursorRule.KeySequence.AddAction(new KeyAction((VK)81, 100));
					}
					ImGui.Unindent();
					ImGui.Separator();
					float sequenceCooldownMs = cursorRule.SequenceCooldownMs;
					if (ImGui.DragFloat("序列冷却（毫秒）##NEH_SeqCd", ref sequenceCooldownMs, 10f, 0f, 10000f, "%.0f"))
					{
						cursorRule.SequenceCooldownMs = Math.Max(0f, Math.Min(10000f, sequenceCooldownMs));
					}
					ImGuiHelper.ToolTip("整个按键序列完成后等待多久才能再次触发。", 35f);
				}
				else
				{
					VK key = cursorRule.Key;
					ImGui.Text("触发按键：");
					ImGui.SameLine();
					if (ImGuiHelper.NonContinuousEnumComboBox<VK>("##Key", ref key))
					{
						cursorRule.Key = key;
					}
					float spamDelayMs = cursorRule.SpamDelayMs;
					if (ImGui.DragFloat("连发间隔（毫秒）##NEH_Spam", ref spamDelayMs, 5f, 50f, 2000f, "%.0f"))
					{
						cursorRule.SpamDelayMs = Math.Max(50f, Math.Min(2000f, spamDelayMs));
					}
				}
				float detectionRadiusPixels = cursorRule.DetectionRadiusPixels;
				if (ImGui.DragFloat("检测半径（像素）##NEH_DetRad", ref detectionRadiusPixels, 5f, 50f, 800f, "%.0f"))
				{
					cursorRule.DetectionRadiusPixels = Math.Max(50f, Math.Min(800f, detectionRadiusPixels));
				}
				bool showVisualRadius = cursorRule.ShowVisualRadius;
				if (ImGui.Checkbox("显示检测半径圆圈##NEH_ShowRad", ref showVisualRadius))
				{
					cursorRule.ShowVisualRadius = showVisualRadius;
				}
				ImGui.Unindent();
				ImGui.Separator();
				ImGui.PopID();
			}
		}
		if (ImGui.Button("保存设置##NEH_Save"))
		{
			((PCore<NearestEnemySettings>)(object)this).SaveSettings();
		}
	}

	private void DrawDebugSettings()
	{
		bool showDebugInfo = base.Settings.ShowDebugInfo;
		if (ImGui.Checkbox("显示调试信息面板##NEH_ShowDbg", ref showDebugInfo))
		{
			base.Settings.ShowDebugInfo = showDebugInfo;
		}
		ImGuiHelper.ToolTip("在画面上实时显示锁定目标与规则执行状态。", 35f);
		ImGui.Spacing();
		ImGui.TextColored(new Vector4(1f, 1f, 0f, 1f), "调试面板涵盖项目：");
		ImGui.BulletText("最近敌人的距离与座标");
		ImGui.BulletText("目前启用规则的执行状态");
		ImGui.BulletText("光标追踪座标");
		ImGui.BulletText("规则命中计数");
		ImGui.BulletText("优先权重与计时信息");
	}

	public override void DrawUI()
	{
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		if (base.Settings.Enable && IsGameRunning())
		{
			FindNearestEnemy();
			if (nearestEnemy != null)
			{
				DrawCircleAroundEnemy();
			}
			ExecuteCursorRules();
			DrawCursorRuleRadii();
			if (base.Settings.ShowDebugInfo)
			{
				DrawDebugInfo();
			}
			if (base.Settings.ShowLineOfSightDebug && base.Settings.EnableLineOfSight)
			{
				DrawLineOfSightDebug();
			}
			Profile currentProfile = GetCurrentProfile();
			if (Utils.IsKeyPressedAndNotTimeout(currentProfile.ToggleHotKey, 200))
			{
				currentProfile.EnableCursorTracking = !currentProfile.EnableCursorTracking;
			}
			if (currentProfile.EnableCursorTracking && !IsUIActive())
			{
				SnapCursorToNearestEnemy();
			}
		}
	}

	public override void SaveSettings()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(settingsPath);
			if (!Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string contents = JsonConvert.SerializeObject((object)base.Settings, (Formatting)1);
			File.WriteAllText(settingsPath, contents);
		}
		catch (Exception ex)
		{
			Console.WriteLine("Failed to save settings: " + ex.Message);
		}
	}

	private void LoadSettings()
	{
		try
		{
			if (File.Exists(settingsPath))
			{
				string text = File.ReadAllText(settingsPath);
				base.Settings = JsonConvert.DeserializeObject<NearestEnemySettings>(text) ?? new NearestEnemySettings();
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Failed to load settings: " + ex.Message);
			base.Settings = new NearestEnemySettings();
		}
	}

	private bool IsGameRunning()
	{
		if (Core.Process.Pid != 0)
		{
			InGameState inGameStateObject = Core.States.InGameStateObject;
			object obj;
			if (inGameStateObject == null)
			{
				obj = null;
			}
			else
			{
				AreaInstance currentAreaInstance = inGameStateObject.CurrentAreaInstance;
				obj = ((currentAreaInstance != null) ? currentAreaInstance.Player : null);
			}
			return obj != null;
		}
		return false;
	}

	private float GetMonsterWeight(Entity entity)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Expected I4, but got Unknown
		ObjectMagicProperties val = default;
		if (!entity.TryGetComponent<ObjectMagicProperties>(out val, true))
		{
			return base.Settings.NormalMonsterWeight;
		}
		Rarity rarity = val.Rarity;
		return ((int)rarity) switch
		{
			0 => base.Settings.NormalMonsterWeight, 
			1 => base.Settings.MagicMonsterWeight, 
			2 => base.Settings.RareMonsterWeight, 
			3 => base.Settings.UniqueMonsterWeight, 
			_ => 50f, 
		};
	}

	private void FindNearestEnemy()
	{
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Invalid comparison between Unknown and I4
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c0: Invalid comparison between Unknown and I4
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Invalid comparison between Unknown and I4
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f5: Invalid comparison between Unknown and I4
		nearestEnemy = null;
		nearestDistance = float.MaxValue;
		lastLOSDebugInfo = null;
		float num = 0f;
		Entity val = null;
		float num2 = float.MaxValue;
		try
		{
			Entity player = Core.States.InGameStateObject.CurrentAreaInstance.Player;
			if (player == null || !player.IsValid)
			{
				return;
			}
			ConcurrentDictionary<EntityNodeKey, Entity> awakeEntities = Core.States.InGameStateObject.CurrentAreaInstance.AwakeEntities;
			if (awakeEntities == null)
			{
				return;
			}
			Life val2 = default;
			foreach (Entity item in awakeEntities.Values.Where((Entity e) => e != null && e.IsValid))
			{
				if ((int)item.EntityType != 5 || (int)item.EntityState == 1 || !item.TryGetComponent<Life>(out val2, true) || !val2.IsAlive || (int)item.EntityState == 3 || (int)item.EntityState == 4)
				{
					continue;
				}
				float monsterWeight = GetMonsterWeight(item);
				if (monsterWeight <= 0f)
				{
					continue;
				}
				int num3 = player.DistanceFrom(item);
				if ((float)num3 > base.Settings.MaxSearchDistance)
				{
					continue;
				}
				float num4 = monsterWeight / Math.Max(num3, 0.1f);
				if (!(num4 > num))
				{
					continue;
				}
				if (base.Settings.EnableLineOfSight)
				{
					if (LineOfSightChecker.HasLineOfSight(player, item, base.Settings.LineOfSightTolerance, out LineOfSightDebugInfo debugInfo))
					{
						num = num4;
						val = item;
						num2 = num3;
						if (base.Settings.ShowLineOfSightDebug)
						{
							lastLOSDebugInfo = debugInfo;
						}
					}
				}
				else
				{
					num = num4;
					val = item;
					num2 = num3;
				}
			}
			nearestEnemy = val;
			nearestDistance = num2;
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error finding nearest enemy: " + ex.Message);
		}
	}

	private List<Entity> FindEnemiesAroundCursor(float radiusPixels)
	{
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Invalid comparison between Unknown and I4
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Invalid comparison between Unknown and I4
		//IL_00c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Invalid comparison between Unknown and I4
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Invalid comparison between Unknown and I4
		//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_0115: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		List<Entity> result = new List<Entity>();
		try
		{
			MouseCompatibilityHelper.POINT cursorPosition = MouseCompatibilityHelper.GetCursorPosition();
			if (cursorPosition.X == 0 && cursorPosition.Y == 0)
			{
				return result;
			}
			ConcurrentDictionary<EntityNodeKey, Entity> awakeEntities = Core.States.InGameStateObject.CurrentAreaInstance.AwakeEntities;
			if (awakeEntities == null)
			{
				return result;
			}
			List<(Entity, float, float)> list = new List<(Entity, float, float)>();
			Life val = default;
			Render val2 = default;
			foreach (Entity item2 in awakeEntities.Values.Where((Entity e) => e != null && e.IsValid))
			{
				if ((int)item2.EntityType != 5 || (int)item2.EntityState == 1 || !item2.TryGetComponent<Life>(out val, true) || !val.IsAlive || (int)item2.EntityState == 3 || (int)item2.EntityState == 4)
				{
					continue;
				}
				float monsterWeight = GetMonsterWeight(item2);
				if (!(monsterWeight <= 0f) && item2.TryGetComponent<Render>(out val2, true))
				{
					StdTuple3D<float> worldPosition = val2.WorldPosition;
					Vector2 vector = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(new Vector2(worldPosition.X, worldPosition.Y), worldPosition.Z);
					float num = vector.X - (float)cursorPosition.X;
					float num2 = vector.Y - (float)cursorPosition.Y;
					float num3 = (float)Math.Sqrt(num * num + num2 * num2);
					if (num3 <= radiusPixels)
					{
						float item = monsterWeight / Math.Max(num3, 0.1f);
						list.Add((item2, item, num3));
					}
				}
			}
			result = list.OrderByDescending(((Entity entity, float score, float distance) c) => c.score).Select(((Entity entity, float score, float distance) c) => c.entity).ToList();
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error finding enemies around cursor: " + ex.Message);
		}
		return result;
	}

	private void ExecuteCursorRules()
	{
		//IL_01c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0239: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Profile currentProfile = GetCurrentProfile();
			if (currentProfile.CursorRules == null || currentProfile.CursorRules.Count == 0)
			{
				return;
			}
			foreach (CursorRule rule in from r in currentProfile.CursorRules
				where r.Enabled
				orderby r.Priority descending
				select r)
			{
				List<Entity> list = FindEnemiesAroundCursor(rule.DetectionRadiusPixels);
				if (list.Count <= 0)
				{
					continue;
				}
				if (rule.UseKeySequence && rule.KeySequence.HasActions)
				{
					if (rule.KeySequence.IsExecuting || !rule.CanExecuteSequence || !ShouldExecuteRule(rule))
					{
						continue;
					}
					SetExecutingRule(rule);
					if (base.Settings.ShowDebugInfo)
					{
						Console.WriteLine($"Starting sequence for rule '{rule.Name}' (priority {rule.Priority})");
					}
					Task.Run(() => rule.KeySequence.Execute((string msg) =>
					{
						if (base.Settings.ShowDebugInfo)
						{
							Console.WriteLine("Rule '" + rule.Name + "' sequence: " + msg);
						}
					}, () =>
					{
						rule.MarkSequenceCompleted();
						ClearExecutingRule();
						if (base.Settings.ShowDebugInfo)
						{
							Console.WriteLine("Rule '" + rule.Name + "' sequence completed, cooldown started");
						}
					}));
					break;
				}
				if (rule.CanSpamKey && ShouldExecuteRule(rule) && MiscHelper.KeyUp(rule.Key))
				{
					SetExecutingRule(rule);
					rule.MarkKeyPressed();
					ClearExecutingRule();
					if (base.Settings.ShowDebugInfo)
					{
						Console.WriteLine($"Rule '{rule.Name}' pressed {rule.Key} (priority {rule.Priority}) - {list.Count} enemies in radius");
					}
					break;
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error executing cursor rules: " + ex.Message);
		}
	}

	private void DrawCursorRuleRadii()
	{
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Profile currentProfile = GetCurrentProfile();
			if (currentProfile.CursorRules == null || currentProfile.CursorRules.Count == 0)
			{
				return;
			}
			MouseCompatibilityHelper.POINT cursorPosition = MouseCompatibilityHelper.GetCursorPosition();
			if (cursorPosition.X == 0 && cursorPosition.Y == 0)
			{
				return;
			}
			ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
			Vector2 vector = new Vector2(cursorPosition.X, cursorPosition.Y);
			for (int i = 0; i < currentProfile.CursorRules.Count; i++)
			{
				CursorRule cursorRule = currentProfile.CursorRules[i];
				if (cursorRule.Enabled && cursorRule.ShowVisualRadius)
				{
					uint num = (i % 6) switch
					{
						0 => ImGuiHelper.Color(255u, 100u, 100u, 128u), 
						1 => ImGuiHelper.Color(100u, 255u, 100u, 128u), 
						2 => ImGuiHelper.Color(100u, 100u, 255u, 128u), 
						3 => ImGuiHelper.Color(255u, 255u, 100u, 128u), 
						4 => ImGuiHelper.Color(255u, 100u, 255u, 128u), 
						5 => ImGuiHelper.Color(100u, 255u, 255u, 128u), 
						_ => ImGuiHelper.Color(200u, 200u, 200u, 128u), 
					};
					foregroundDrawList.AddCircle(vector, cursorRule.DetectionRadiusPixels, num, 0, 2f);
					if (cursorRule.DetectionRadiusPixels > 100f)
					{
						Vector2 vector2 = new Vector2(vector.X + cursorRule.DetectionRadiusPixels * 0.7f, vector.Y - cursorRule.DetectionRadiusPixels * 0.7f);
						foregroundDrawList.AddText(vector2, num, cursorRule.Name);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error drawing cursor rule radii: " + ex.Message);
		}
	}

	private void DrawCircleAroundEnemy()
	{
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Render val = default;
			if (nearestEnemy != null && nearestEnemy.IsValid && nearestEnemy.TryGetComponent<Render>(out val, true))
			{
				StdTuple3D<float> worldPosition = val.WorldPosition;
				Vector2 vector = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(new Vector2(worldPosition.X, worldPosition.Y), worldPosition.Z);
				if (!(vector == Vector2.Zero))
				{
					uint num = ImGuiHelper.Color((uint)base.Settings.CircleColorR, (uint)base.Settings.CircleColorG, (uint)base.Settings.CircleColorB, (uint)base.Settings.CircleColorA);
					ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
					foregroundDrawList.AddCircle(vector, base.Settings.CircleRadius, num, 0, base.Settings.CircleThickness);
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error drawing circle: " + ex.Message);
		}
	}

	private void DrawLineOfSightDebug()
	{
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e7: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (lastLOSDebugInfo == null || nearestEnemy == null || !nearestEnemy.IsValid)
			{
				return;
			}
			InGameState inGameStateObject = Core.States.InGameStateObject;
			AreaInstance val = ((inGameStateObject != null) ? inGameStateObject.CurrentAreaInstance : null);
			Render val2 = default;
			Render val3 = default;
			if (val == null || !val.Player.TryGetComponent<Render>(out val2, true) || !nearestEnemy.TryGetComponent<Render>(out val3, true))
			{
				return;
			}
			StdTuple3D<float> worldPosition = val2.WorldPosition;
			StdTuple3D<float> worldPosition2 = val3.WorldPosition;
			Vector2 vector = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(new Vector2(worldPosition.X, worldPosition.Y), worldPosition.Z);
			Vector2 vector2 = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(new Vector2(worldPosition2.X, worldPosition2.Y), worldPosition2.Z);
			if (vector == Vector2.Zero || vector2 == Vector2.Zero)
			{
				return;
			}
			ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
			uint num;
			if (lastLOSDebugInfo.HasLineOfSight)
			{
				num = ((lastLOSDebugInfo.BlockedTileCount <= 0) ? ImGuiHelper.Color(0u, 255u, 0u, 200u) : ImGuiHelper.Color(255u, 255u, 0u, 200u));
			}
			else
			{
				num = ImGuiHelper.Color(255u, 0u, 0u, 200u);
			}
			backgroundDrawList.AddLine(vector, vector2, num, 2f);
			if (lastLOSDebugInfo.BlockedPositions.Count <= 0)
			{
				return;
			}
			float worldToGridConvertor = val.WorldToGridConvertor;
			uint num2 = ImGuiHelper.Color(255u, 0u, 0u, 255u);
			foreach (Vector2 blockedPosition in lastLOSDebugInfo.BlockedPositions)
			{
				Vector2 vector3 = new Vector2(blockedPosition.X * worldToGridConvertor, blockedPosition.Y * worldToGridConvertor);
				Vector2 vector4 = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(vector3, worldPosition.Z);
				if (vector4 != Vector2.Zero)
				{
					backgroundDrawList.AddCircleFilled(vector4, 3f, num2);
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error drawing LOS debug: " + ex.Message);
		}
	}

	private void DrawDebugInfo()
	{
		//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		//IL_01de: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0325: Unknown result type (might be due to invalid IL or missing references)
		//IL_0331: Unknown result type (might be due to invalid IL or missing references)
		//IL_0342: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b7: Invalid comparison between Unknown and I4
		//IL_04bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c5: Invalid comparison between Unknown and I4
		//IL_04cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_04d5: Invalid comparison between Unknown and I4
		//IL_04df: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e5: Invalid comparison between Unknown and I4
		//IL_0a4f: Unknown result type (might be due to invalid IL or missing references)
		//IL_09a4: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			ImGui.Begin("最近敌人调试");
			if (nearestEnemy != null)
			{
				ImGui.Text("已找到最近敌人：是");
				ImGui.Text($"距离：{nearestDistance:F1}");
				ImGui.Text($"实体 ID：{nearestEnemy.Id}");
				ImGui.Text("实体路径：" + nearestEnemy.Path);
				ImGui.Separator();
				ImGui.Text("实体状态信息：");
				ImGui.Text($"实体状态：{nearestEnemy.EntityState}");
				ImGui.Text($"实体类型：{nearestEnemy.EntityType}");
				ImGui.Text($"实体子类型：{nearestEnemy.EntitySubtype}");
				ImGui.Text($"是否有效：{nearestEnemy.IsValid}");
				Life val = default;
				if (nearestEnemy.TryGetComponent<Life>(out val, true))
				{
					ImGui.Text($"是否存活：{val.IsAlive}");
					ImGui.Text($"生命：{val.Health.Current}/{val.Health.Total}");
				}
				else
				{
					ImGui.Text("未找到生命组件！");
				}
				Positioned val2 = default;
				if (nearestEnemy.TryGetComponent<Positioned>(out val2, true))
				{
					ImGui.Text($"是否友好：{val2.IsFriendly}");
				}
				Render val3 = default;
				if (nearestEnemy.TryGetComponent<Render>(out val3, true))
				{
					ImGui.Separator();
					ImGui.Text("位置信息：");
					ImGui.Text($"世界坐标：({val3.WorldPosition.X:F1}, {val3.WorldPosition.Y:F1}, {val3.WorldPosition.Z:F1})");
					Vector2 vector = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(new Vector2(val3.WorldPosition.X, val3.WorldPosition.Y), val3.WorldPosition.Z);
					ImGui.Text($"屏幕坐标：({vector.X:F1}, {vector.Y:F1})");
				}
			}
			else
			{
				ImGui.Text("已找到最近敌人：否");
				ImGui.Text($"搜索距离：{base.Settings.MaxSearchDistance:F1}");
			}
			InGameState inGameStateObject = Core.States.InGameStateObject;
			int? num;
			if (inGameStateObject == null)
			{
				num = null;
			}
			else
			{
				AreaInstance currentAreaInstance = inGameStateObject.CurrentAreaInstance;
				num = ((currentAreaInstance == null) ? ((int?)null) : currentAreaInstance.AwakeEntities?.Count);
			}
			int? num2 = num;
			int valueOrDefault = num2.GetValueOrDefault();
			int num3 = 0;
			int num4 = 0;
			int num5 = 0;
			int num6 = 0;
			InGameState inGameStateObject2 = Core.States.InGameStateObject;
			object obj;
			if (inGameStateObject2 == null)
			{
				obj = null;
			}
			else
			{
				AreaInstance currentAreaInstance2 = inGameStateObject2.CurrentAreaInstance;
				obj = ((currentAreaInstance2 != null) ? currentAreaInstance2.AwakeEntities : null);
			}
			if (obj != null)
			{
				foreach (Entity value5 in Core.States.InGameStateObject.CurrentAreaInstance.AwakeEntities.Values)
				{
					if (value5 != null && (int)value5.EntityType == 5)
					{
						num3++;
						if ((int)value5.EntityState == 1)
						{
							num4++;
						}
						else if ((int)value5.EntityState == 3)
						{
							num5++;
						}
						else if ((int)value5.EntityState == 4)
						{
							num6++;
						}
					}
				}
			}
			ImGui.Separator();
			ImGui.Text("实体统计：");
			ImGui.Text($"实体总数：{valueOrDefault}");
			ImGui.Text($"怪物总数：{num3}");
			ImGui.Text($"已死亡怪物（已过滤）：{num4}");
			ImGui.Text($"友好怪物（已过滤）：{num5}");
			ImGui.Text($"隐藏 Boss（已过滤）：{num6}");
			ImGui.Text($"可选中怪物：{num3 - num4 - num5 - num6}");
			ImGui.Separator();
			ImGui.Text("光标规则调试：");
			Profile currentProfile = GetCurrentProfile();
			ImGui.Text("当前配置：" + currentProfile.Name);
			ImGui.Text($"规则总数：{currentProfile.CursorRules?.Count ?? 0}");
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(14, 1);
			defaultInterpolatedStringHandler.AppendLiteral("已启用规则：");
			List<CursorRule> cursorRules = currentProfile.CursorRules;
			defaultInterpolatedStringHandler.AppendFormatted((cursorRules != null) ? Enumerable.Count(cursorRules, (CursorRule r) => r.Enabled) : 0);
			ImGui.Text(defaultInterpolatedStringHandler.ToStringAndClear());
			MouseCompatibilityHelper.POINT cursorPosition = MouseCompatibilityHelper.GetCursorPosition();
			ImGui.Text($"光标位置：({cursorPosition.X}, {cursorPosition.Y})");
			if (currentProfile.CursorRules != null && currentProfile.CursorRules.Count > 0)
			{
				ImGui.Separator();
				if (currentExecutingRule != null)
				{
					ImGui.TextColored(new Vector4(1f, 1f, 0f, 1f), $"正在执行：{currentExecutingRule.Name}（优先级 {currentExecutingPriority}）");
				}
				else
				{
					ImGui.Text("正在执行：无");
				}
				ImGui.Text("规则状态：");
				foreach (CursorRule cursorRule in currentProfile.CursorRules)
				{
					if (cursorRule.Enabled)
					{
						List<Entity> list = FindEnemiesAroundCursor(cursorRule.DetectionRadiusPixels);
						bool flag = currentExecutingRule == cursorRule;
						Vector4 vector2 = (flag ? new Vector4(1f, 1f, 0f, 1f) : new Vector4(0f, 1f, 0f, 1f));
						if (cursorRule.UseKeySequence)
						{
							string value = (cursorRule.CanExecuteSequence ? "就绪" : $"冷却中：{cursorRule.SequenceCooldownRemainingMs:F0}ms");
							string value2 = (flag ? " [执行中]" : "");
							ImGui.TextColored(vector2, $"{cursorRule.Name}（序列，P{cursorRule.Priority}）：{list.Count} 个敌人，{value}{value2}");
						}
						else
						{
							string value3 = (cursorRule.CanSpamKey ? "就绪" : "连发冷却中");
							string value4 = (flag ? " [执行中]" : "");
							ImGui.TextColored(vector2, $"{cursorRule.Name}（{cursorRule.Key}，P{cursorRule.Priority}）：{list.Count} 个敌人，{value3}{value4}");
						}
					}
					else
					{
						ImGui.TextColored(new Vector4(0.5f, 0.5f, 0.5f, 1f), $"{cursorRule.Name}（{cursorRule.Key}）：已禁用");
					}
				}
			}
			if (base.Settings.EnableLineOfSight)
			{
				ImGui.Separator();
				ImGui.Text("视线调试：");
				if (lastLOSDebugInfo != null)
				{
					ImGui.Text("视线状态：" + (lastLOSDebugInfo.HasLineOfSight ? "通畅" : "受阻"));
					ImGui.Text($"受阻格子：{lastLOSDebugInfo.BlockedTileCount}");
					ImGui.Text($"容差：{lastLOSDebugInfo.ToleranceUsed:F1}");
					ImGui.Text($"路径长度：{lastLOSDebugInfo.PathPositions.Count} 格");
					if (lastLOSDebugInfo.HasLineOfSight)
					{
						if (lastLOSDebugInfo.BlockedTileCount > 0)
						{
							ImGui.TextColored(new Vector4(1f, 1f, 0f, 1f), "状态：容差通过");
						}
						else
						{
							ImGui.TextColored(new Vector4(0f, 1f, 0f, 1f), "状态：路径通畅");
						}
					}
					else
					{
						ImGui.TextColored(new Vector4(1f, 0f, 0f, 1f), "状态：路径受阻");
					}
				}
				else
				{
					ImGui.Text("暂无视线数据");
				}
			}
			ImGui.End();
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error drawing debug info: " + ex.Message);
		}
	}

	private bool IsUIActive()
	{
		if (!base.Settings.PauseDuringUI)
		{
			return false;
		}
		try
		{
			InGameState inGameStateObject = Core.States.InGameStateObject;
			bool? flag;
			if (inGameStateObject == null)
			{
				flag = null;
			}
			else
			{
				ImportantUiElements gameUi = inGameStateObject.GameUi;
				if (gameUi == null)
				{
					flag = null;
				}
				else
				{
					ChatParentUiElement chatParent = gameUi.ChatParent;
					flag = ((chatParent != null) ? new bool?(chatParent.IsChatActive) : ((bool?)null));
				}
			}
			bool? flag2 = flag;
			return flag2 == true;
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error checking UI state: " + ex.Message);
			return false;
		}
	}

	private void SnapCursorToNearestEnemy()
	{
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Render val = default;
			if (nearestEnemy != null && nearestEnemy.IsValid && nearestEnemy.TryGetComponent<Render>(out val, true))
			{
				StdTuple3D<float> worldPosition = val.WorldPosition;
				Vector2 vector = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(new Vector2(worldPosition.X, worldPosition.Y), worldPosition.Z);
				if (!(vector == Vector2.Zero))
				{
					MouseCompatibilityHelper.SnapCursorTo((int)vector.X, (int)vector.Y);
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error snapping cursor to enemy: " + ex.Message);
		}
	}

	private void ClearExecutingRule()
	{
		currentExecutingRule = null;
		currentExecutingPriority = 0;
	}

	private bool ShouldExecuteRule(CursorRule rule)
	{
		if (currentExecutingRule == null)
		{
			return true;
		}
		if (rule.Priority >= currentExecutingPriority)
		{
			InterruptCurrentRule();
			return true;
		}
		return false;
	}

	private void InterruptCurrentRule()
	{
		if (currentExecutingRule != null)
		{
			if (base.Settings.ShowDebugInfo)
			{
				Console.WriteLine($"Interrupting rule '{currentExecutingRule.Name}' (priority {currentExecutingPriority})");
			}
			if (currentExecutingRule.UseKeySequence && currentExecutingRule.KeySequence.IsExecuting)
			{
				currentExecutingRule.KeySequence.Cancel();
			}
			ClearExecutingRule();
		}
	}

	private void SetExecutingRule(CursorRule rule)
	{
		currentExecutingRule = rule;
		currentExecutingPriority = rule.Priority;
	}

	private Profile GetCurrentProfile()
	{
		if (base.Settings.Profiles == null)
		{
			base.Settings.Profiles = new Dictionary<string, Profile>();
		}
		if (base.Settings.Profiles.Count == 0)
		{
			CreateDefaultProfile();
		}
		if (string.IsNullOrEmpty(base.Settings.CurrentProfile) || !base.Settings.Profiles.ContainsKey(base.Settings.CurrentProfile))
		{
			base.Settings.CurrentProfile = base.Settings.Profiles.Keys.First();
		}
		return base.Settings.Profiles[base.Settings.CurrentProfile];
	}

	private void SetCurrentProfile(string profileName)
	{
		if (base.Settings.Profiles.ContainsKey(profileName))
		{
			InterruptCurrentRule();
			ClearExecutingRule();
			base.Settings.CurrentProfile = profileName;
			Console.WriteLine("Switched to profile: " + profileName);
		}
	}

	private void CreateProfile(string name, string description = "")
	{
		if (!base.Settings.Profiles.ContainsKey(name))
		{
			Profile value = new Profile
			{
				Name = name,
				Description = description,
				CursorRules = new List<CursorRule>(),
				EnableCursorTracking = false,
				ToggleHotKey = (VK)119
			};
			base.Settings.Profiles.Add(name, value);
			Console.WriteLine("Created profile: " + name);
		}
	}

	private void CloneProfile(string sourceName, string newName)
	{
		if (base.Settings.Profiles.ContainsKey(sourceName) && !base.Settings.Profiles.ContainsKey(newName))
		{
			Profile value = new Profile(base.Settings.Profiles[sourceName])
			{
				Name = newName
			};
			base.Settings.Profiles.Add(newName, value);
			Console.WriteLine($"Cloned profile '{sourceName}' to '{newName}'");
		}
	}

	private void DeleteProfile(string name)
	{
		if (base.Settings.Profiles.Count <= 1)
		{
			Console.WriteLine("Cannot delete the last profile");
		}
		else if (base.Settings.Profiles.ContainsKey(name))
		{
			base.Settings.Profiles.Remove(name);
			if (base.Settings.CurrentProfile == name)
			{
				base.Settings.CurrentProfile = base.Settings.Profiles.Keys.First();
			}
			Console.WriteLine("Deleted profile: " + name);
		}
	}

	private void CreateDefaultProfile()
	{
		if (!base.Settings.Profiles.ContainsKey("Default"))
		{
			Profile value = Profile.CreateDefault();
			base.Settings.Profiles.Add("Default", value);
			base.Settings.CurrentProfile = "Default";
			Console.WriteLine("Created default profile");
		}
	}
}
