using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using ClickableTransparentOverlay;
using Coroutine;
using GameHelper;
using GameHelper.CoroutineEvents;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteEnums.Entity;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.Utils;
using GameOffsets.Natives;
using GameOffsets.Objects.Components;
using GameOffsets.Objects.States.InGameState;
using ImGuiNET;
using Newtonsoft.Json;

namespace SimpleBars;

public sealed class SimpleBars : PCore<SimpleBarsSettings>
{
	private readonly List<string> textureToValidate = new List<string> { "full_bar.png", "hollow_bar.png" };

	private int poiMonsterConfigToDelete;

	private int poiMonsterConfigToAdd;

	private float graduationsThickness;

	private Vector2 fontSize = Vector2.Zero;

	private readonly TextureLoader textures = new TextureLoader();

	private readonly Dictionary<uint, Vector2> bPositions = new Dictionary<uint, Vector2>();

	private ActiveCoroutine? onAreaChange;

	private string SettingPathname => Path.Join(base.DllDirectory, "config", "settings.txt");

	private string TexturesPath => Path.Join(base.DllDirectory, "Textures");

	public override void DrawSettings()
	{
		ImGui.Text(PluginText.T("simplebars.tip.game_bars", "Turn off in game health bars for best result."));
		ImGui.Text(PluginText.T("simplebars.tip.builtin", "Disable the built-in HealthBars plugin when using SimpleBars."));
		ImGui.Text(PluginText.T("simplebars.tip.reload", "Enable/Disable plugin to reload textures."));
		ImGui.Text(PluginText.F("simplebars.textures_loaded", "Total Textures loaded: {0}", textures.TotalTexturesLoaded));
		if (ImGui.CollapsingHeader(PluginText.T("simplebars.section.common", "Common Configuration")) && ImGui.BeginTable("common_config_table", 2))
		{
			ImGui.TableNextColumn();
			ImGui.Checkbox(PluginText.T("simplebars.draw_in_town", "Draw healthbars in town"), ref base.Settings.DrawInTown);
			ImGui.TableNextColumn();
			ImGui.Checkbox(PluginText.T("simplebars.draw_in_hideout", "Draw healthbars in hideout"), ref base.Settings.DrawInHideout);
			ImGui.TableNextColumn();
			ImGui.Checkbox(PluginText.T("simplebars.draw_in_background", "Draw healthbars when game is in background"), ref base.Settings.DrawWhenGameInBackground);
			ImGui.TableNextColumn();
			ImGui.Checkbox(PluginText.T("simplebars.interpolate", "Interpolate position"), ref base.Settings.InterpolatePosition);
			ImGuiHelper.ToolTip(PluginText.T("simplebars.interpolate_tooltip", "Enable this if your healthbar is stuttering."), 35f);
			if (base.Settings.InterpolatePosition && ImGui.DragInt(PluginText.T("simplebars.interpolation_rate", "Interpolation Rate"), ref base.Settings.InterpolationRate, 1f, 1, 1000))
			{
				if (base.Settings.InterpolationRate <= 0)
				{
					base.Settings.InterpolationRate = 1;
				}
				else if (base.Settings.InterpolationRate >= 1000)
				{
					base.Settings.InterpolationRate = 1000;
				}
			}
			ImGui.TableNextColumn();
			ImGui.Text(PluginText.T("simplebars.rarity_header", "white       magic      rare         unique"));
			ImGui.DragInt4(PluginText.T("simplebars.cull_strike", "Cull Strike (%health)"), ref base.Settings.CullingStrikeRangePerRarity[0], 1f, 0, 100);
			ImGui.TableNextColumn();
			ImGui.Checkbox(PluginText.T("simplebars.gradient_global", "Use gradient textures globally"), ref base.Settings.UseGradientBarsGlobal);
			ImGui.TableNextColumn();
			ImGui.EndTable();
		}
		if (ImGui.CollapsingHeader(PluginText.T("simplebars.section.monster", "Monster Configuration")) && ImGui.BeginTabBar("monster_config"))
		{
			foreach (KeyValuePair<string, Config> item in base.Settings.Monster)
			{
				if (ImGui.BeginTabItem(TabLabel(item.Key)))
				{
					item.Value.Draw(PluginText, isSelf: false, textures, base.Settings.UseGradientBarsGlobal);
					ImGui.EndTabItem();
				}
			}
			ImGui.EndTabBar();
		}
		if (ImGui.CollapsingHeader(PluginText.T("simplebars.section.poi", "POI Configuration")))
		{
			ImGui.SetNextItemWidth(ImGui.GetFontSize() * 10f);
			if (ImGui.InputInt(PluginText.Label("simplebars.group_number", "Group Number", "poimonsterconfig"), ref poiMonsterConfigToAdd) && poiMonsterConfigToAdd < 0)
			{
				poiMonsterConfigToAdd = 0;
			}
			ImGui.SameLine();
			if (ImGui.Button(PluginText.T("simplebars.add", "Add")))
			{
				base.Settings.POIMonster.TryAdd(poiMonsterConfigToAdd, new Config());
			}
			if (ImGui.BeginTabBar("poimonster_config", (ImGuiTabBarFlags)2))
			{
				foreach (KeyValuePair<int, Config> item2 in base.Settings.POIMonster)
				{
					string obj = ((item2.Key < 0) ? PluginText.T("simplebars.default_group", "Default") : PluginText.F("simplebars.group", "Group {0}", item2.Key));
					bool flag = true;
					if (ImGui.BeginTabItem(obj, ref flag, (ImGuiTabItemFlags)256))
					{
						item2.Value.Draw(PluginText, isSelf: false, textures, base.Settings.UseGradientBarsGlobal);
						ImGui.EndTabItem();
					}
					if (item2.Key >= 0 && !flag)
					{
						poiMonsterConfigToDelete = item2.Key;
						ImGui.OpenPopup("POIConfigHealthbarDeleteConfirmation");
					}
				}
				DrawConfirmationPopup();
				ImGui.EndTabBar();
			}
		}
		if (!ImGui.CollapsingHeader(PluginText.T("simplebars.section.player", "Player Configuration")) || !ImGui.BeginTabBar("player_config"))
		{
			return;
		}
		foreach (KeyValuePair<string, Config> item3 in base.Settings.Player)
		{
			if (ImGui.BeginTabItem(item3.Key))
			{
				item3.Value.Draw(PluginText, item3.Key == "self", textures, base.Settings.UseGradientBarsGlobal);
				ImGui.EndTabItem();
			}
		}
		ImGui.EndTabBar();
	}

	public override void DrawUI()
	{
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Invalid comparison between Unknown and I4
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Invalid comparison between Unknown and I4
		//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0100: Invalid comparison between Unknown and I4
		//IL_010c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0112: Invalid comparison between Unknown and I4
		//IL_011e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0125: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Invalid comparison between Unknown and I4
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0144: Invalid comparison between Unknown and I4
		//IL_012a: Unknown result type (might be due to invalid IL or missing references)
		//IL_012d: Invalid comparison between Unknown and I4
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0153: Invalid comparison between Unknown and I4
		//IL_01d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01de: Invalid comparison between Unknown and I4
		//IL_024a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0250: Invalid comparison between Unknown and I4
		//IL_0291: Unknown result type (might be due to invalid IL or missing references)
		//IL_0296: Unknown result type (might be due to invalid IL or missing references)
		//IL_0298: Unknown result type (might be due to invalid IL or missing references)
		//IL_02af: Expected I4, but got Unknown
		//IL_0233: Unknown result type (might be due to invalid IL or missing references)
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		WorldData currentWorldInstance = Core.States.InGameStateObject.CurrentWorldInstance;
		if ((!base.Settings.DrawInTown && currentWorldInstance.AreaDetails.IsTown) || (!base.Settings.DrawInHideout && currentWorldInstance.AreaDetails.IsHideout) || (int)Core.States.GameCurrentState != 4 || (!base.Settings.DrawWhenGameInBackground && !Core.Process.Foreground) || Core.States.InGameStateObject.GameUi.SkillTreeNodesUiElements.Count > 0 || WorldSpaceBarVisibility.ShouldHide(Core.States.InGameStateObject.GameUi))
		{
			return;
		}
		UpdateOncePerDraw();
		ObjectMagicProperties val = default;
		ObjectMagicProperties val2 = default;
		foreach (KeyValuePair<EntityNodeKey, Entity> awakeEntity in currentAreaInstance.AwakeEntities)
		{
			if (!awakeEntity.Value.IsValid || (int)awakeEntity.Value.EntityState == 1 || (int)awakeEntity.Value.EntityType == 10 || (int)awakeEntity.Value.EntityState == 4)
			{
				continue;
			}
			EntityTypes entityType = awakeEntity.Value.EntityType;
			if ((int)entityType != 3)
			{
				if ((int)entityType != 5)
				{
					continue;
				}
				if ((int)awakeEntity.Value.EntitySubtype == 10)
				{
					if (!base.Settings.POIMonster.TryGetValue(awakeEntity.Value.EntityCustomGroup, out Config value))
					{
						value = base.Settings.POIMonster[-1];
					}
					DrawHealthbar(awakeEntity.Value, value, (!awakeEntity.Value.TryGetComponent<ObjectMagicProperties>(out val, true)) ? 2 : ((int)val.Rarity));
				}
				else if ((int)awakeEntity.Value.EntityState == 3)
				{
					DrawHealthbar(awakeEntity.Value, base.Settings.Monster["friendly"], 2);
				}
				else if (awakeEntity.Value.TryGetComponent<ObjectMagicProperties>(out val2, true))
				{
					Rarity rarity = val2.Rarity;
					switch ((int)rarity)
					{
					case 0:
						DrawHealthbar(awakeEntity.Value, base.Settings.Monster["white"], 0);
						break;
					case 1:
						DrawHealthbar(awakeEntity.Value, base.Settings.Monster["magic"], 1);
						break;
					case 2:
						DrawHealthbar(awakeEntity.Value, base.Settings.Monster["rare"], 2);
						break;
					case 3:
						DrawHealthbar(awakeEntity.Value, base.Settings.Monster["unique"], 3);
						break;
					}
				}
			}
			else if ((int)awakeEntity.Value.EntitySubtype == 3)
			{
				if ((int)awakeEntity.Value.EntityState == 2)
				{
					DrawHealthbar(awakeEntity.Value, base.Settings.Player["leader"], 2);
				}
				else
				{
					DrawHealthbar(awakeEntity.Value, base.Settings.Player["member"], 2);
				}
			}
			else
			{
				DrawHealthbar(awakeEntity.Value, base.Settings.Player["self"], 2, isSelf: true);
			}
		}
	}

	public override void OnDisable()
	{
		textures.cleanup(TexturesPath);
		ActiveCoroutine? val = onAreaChange;
		if (val != null)
		{
			val.Cancel();
		}
		onAreaChange = null;
	}

	public override void OnEnable(bool isGameOpened)
	{
		textures.Load(TexturesPath);
		if (File.Exists(SettingPathname))
		{
			string text = File.ReadAllText(SettingPathname);
			base.Settings = JsonConvert.DeserializeObject<SimpleBarsSettings>(text) ?? new SimpleBarsSettings();
		}
		for (int i = 0; i < textureToValidate.Count; i++)
		{
			if (!textures.TextureKeys.Contains(textureToValidate[i]))
			{
				throw new Exception($"Missing texture file {textureToValidate[i]} in {TexturesPath} folder.");
			}
		}
		onAreaChange = CoroutineHandler.Start(OnAreaChange(), "", 0);
	}

	public override void SaveSettings()
	{
		string directoryName = Path.GetDirectoryName(SettingPathname);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string contents = JsonConvert.SerializeObject((object)base.Settings, (Formatting)1);
		File.WriteAllText(SettingPathname, contents);
	}

	private void DrawHealthbar(Entity entity, Config healthbarConfig, int rarity, bool isSelf = false)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		//IL_0178: Unknown result type (might be due to invalid IL or missing references)
		//IL_012a: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0300: Unknown result type (might be due to invalid IL or missing references)
		//IL_0565: Unknown result type (might be due to invalid IL or missing references)
		//IL_056a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0371: Unknown result type (might be due to invalid IL or missing references)
		//IL_0376: Unknown result type (might be due to invalid IL or missing references)
		//IL_067e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0683: Unknown result type (might be due to invalid IL or missing references)
		//IL_09ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_09c5: Unknown result type (might be due to invalid IL or missing references)
		Render val = default;
		if (!healthbarConfig.Enable || !entity.TryGetComponent<Render>(out val, true))
		{
			return;
		}
		StdTuple3D<float> worldPosition = val.WorldPosition;
		worldPosition.Z -= val.ModelBounds.Z + healthbarConfig.Shift.Y;
		Vector2 vector = Core.States.InGameStateObject.CurrentWorldInstance.WorldToScreen(worldPosition, worldPosition.Z);
		vector.X += healthbarConfig.Shift.X;
		Life val2 = default;
		if (!entity.TryGetComponent<Life>(out val2, true))
		{
			return;
		}
		if (base.Settings.InterpolatePosition)
		{
			if (bPositions.TryGetValue(entity.Id, out var value))
			{
				vector = MathHelper.Lerp(value, vector, (float)base.Settings.InterpolationRate / 1000f);
			}
			bPositions[entity.Id] = vector;
		}
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		Vector2 vector2 = ((isSelf && healthbarConfig.UseIndividualBarScale) ? healthbarConfig.HealthScale : healthbarConfig.Scale);
		Vector2 vector3 = vector2 / 2f;
		bool showHealthBar = healthbarConfig.ShowHealthBar;
		bool flag = val2.EnergyShield.Total > 0 && healthbarConfig.ShowESBar;
		bool flag2 = isSelf && healthbarConfig.ShowManaBar && val2.Mana.Total > 0;
		Vector2 vector4 = vector - vector3;
		Vector2 vector5 = vector + vector3;
		Vector2 vector6 = vector4;
		nint item = textures.GetTexture(textureToValidate[0]).Item1;
		VitalStruct val3 = val2.Health;
		int num = val3.CurrentInPercent();
		float num2 = MathF.Max(0f, MathF.Min(100f, num));
		uint num3 = ((num > base.Settings.CullingStrikeRangePerRarity[rarity] || !healthbarConfig.ShowCullStrike) ? ImGuiHelper.Color(healthbarConfig.HealthbarColor) : uint.MaxValue);
		bool flag3 = base.Settings.UseGradientBarsGlobal || healthbarConfig.UseGradientBars;
		if (healthbarConfig.UseCircleDot)
		{
			ImDrawListPtr backgroundDrawList2 = ImGui.GetBackgroundDrawList();
			float num4 = ((healthbarConfig.CircleRadius > 0f) ? healthbarConfig.CircleRadius : MathF.Max(6f, vector2.Y)) * healthbarConfig.CircleScale;
			float num5 = MathF.Max(1f, healthbarConfig.CircleArcThickness * healthbarConfig.CircleScale);
			float num6 = MathF.Max(1f, ImGui.GetFontSize() / 12f) * healthbarConfig.BorderThicknessScale;
			if (healthbarConfig.CircleBackgroundRadius > 0f)
			{
				backgroundDrawList2.AddCircleFilled(vector, healthbarConfig.CircleBackgroundRadius, ImGuiHelper.Color(healthbarConfig.CircleBackgroundColor));
			}
			backgroundDrawList2.AddCircleFilled(vector, num4, ImGuiHelper.Color(healthbarConfig.BackgroundColor));
			backgroundDrawList2.AddCircle(vector, num4, 4278190080u, 64, num6);
			if (showHealthBar)
			{
				float num7 = (float)Math.PI * 2f * ((float)num / 100f);
				float num8 = -(float)Math.PI / 2f;
				backgroundDrawList2.PathClear();
				backgroundDrawList2.PathArcTo(vector, num4, num8, num8 + num7, 64);
				backgroundDrawList2.PathLineTo(vector);
				backgroundDrawList2.PathFillConvex(num3);
			}
			if (flag)
			{
				float num9 = -(float)Math.PI;
				val3 = val2.EnergyShield;
				float num10 = (float)Math.PI * ((float)val3.CurrentInPercent() / 100f);
				float num11 = num4 + MathF.Max(0f, healthbarConfig.CircleArcOffset) + num5 / 2f;
				backgroundDrawList2.PathClear();
				backgroundDrawList2.PathArcTo(vector, num11, num9, num9 + num10, 32);
				backgroundDrawList2.PathStroke(ImGuiHelper.Color(healthbarConfig.ESColor), (ImDrawFlags)0, num5);
			}
			if (flag2)
			{
				float num12 = 0f;
				val3 = val2.Mana;
				float num13 = (float)Math.PI * ((float)val3.CurrentInPercent() / 100f);
				float num14 = num4 + MathF.Max(0f, healthbarConfig.CircleArcOffset) + num5 / 2f;
				backgroundDrawList2.PathClear();
				backgroundDrawList2.PathArcTo(vector, num14, num12, num12 + num13, 32);
				backgroundDrawList2.PathStroke(ImGuiHelper.Color(healthbarConfig.ManaColor), (ImDrawFlags)0, num5);
			}
			vector6 = vector - new Vector2(num4, num4);
		}
		else
		{
			if (showHealthBar)
			{
				backgroundDrawList.AddRectFilled(vector4, vector5, ImGuiHelper.Color(healthbarConfig.BackgroundColor));
				if (flag3)
				{
					backgroundDrawList.AddImage(item, vector4, vector5 - Vector2.UnitX * vector2 * (100f - num2) / 100f, Vector2.Zero, Vector2.One, num3);
				}
				else
				{
					Vector2 vector7 = vector4 + new Vector2(vector2.X * (num2 / 100f), vector2.Y);
					backgroundDrawList.AddRectFilled(vector4, vector7, num3);
				}
			}
			float num15 = 1f;
			float num16 = MathF.Max(1f, ImGui.GetFontSize() / 12f);
			Vector2 vector8 = ((isSelf && healthbarConfig.UseIndividualBarScale) ? healthbarConfig.ESScale : healthbarConfig.Scale);
			Vector2 vector9 = vector8 / 2f;
			Vector2 vector10;
			if (showHealthBar)
			{
				vector10 = vector - new Vector2(0f, vector2.Y * 0.5f + healthbarConfig.BarGap + vector8.Y * 0.5f);
			}
			else
			{
				vector10 = (flag2 ? (vector - new Vector2(0f, (vector8.Y + 0f) * 0.5f)) : vector);
			}
			Vector2 vector11 = vector10 - vector9;
			Vector2 vector12 = vector10 + vector9;
			if (flag)
			{
				nint item2 = textures.GetTexture(textureToValidate[0]).Item1;
				val3 = val2.EnergyShield;
				float y = val3.CurrentInPercent();
				float num17 = MathF.Max(0f, MathF.Min(100f, y));
				vector6 = vector11;
				if (flag3)
				{
					backgroundDrawList.AddImage(item2, vector11, vector12 - Vector2.UnitX * vector8 * (100f - num17) / 100f, Vector2.Zero, Vector2.One, ImGuiHelper.Color(healthbarConfig.ESColor));
				}
				else
				{
					Vector2 vector13 = vector11 + new Vector2(vector8.X * (num17 / 100f), vector8.Y);
					backgroundDrawList.AddRectFilled(vector11, vector13, ImGuiHelper.Color(healthbarConfig.ESColor));
				}
				backgroundDrawList.AddRect(vector11 - new Vector2(num15, num15), vector12 + new Vector2(num15, num15), 4278190080u, 0f, (ImDrawFlags)0, num16 * healthbarConfig.BorderThicknessScale);
			}
			if (flag2)
			{
				nint item3 = textures.GetTexture(textureToValidate[0]).Item1;
				val3 = val2.Mana;
				float y2 = val3.CurrentInPercent();
				float num18 = MathF.Max(0f, MathF.Min(100f, y2));
				float barGap = healthbarConfig.BarGap;
				Vector2 vector14 = ((isSelf && healthbarConfig.UseIndividualBarScale) ? healthbarConfig.ManaScale : healthbarConfig.Scale);
				Vector2 vector15 = vector14 / 2f;
				Vector2 vector16;
				if (showHealthBar)
				{
					vector16 = vector + new Vector2(0f, vector2.Y * 0.5f + barGap + vector14.Y * 0.5f);
				}
				else
				{
					vector16 = (flag ? (vector + new Vector2(0f, (vector14.Y + 0f) * 0.5f)) : vector);
				}
				Vector2 vector17 = vector16 - vector15;
				Vector2 vector18 = vector16 + vector15;
				if (flag3)
				{
					backgroundDrawList.AddImage(item3, vector17, vector18 - Vector2.UnitX * vector14 * (100f - num18) / 100f, Vector2.Zero, Vector2.One, ImGuiHelper.Color(healthbarConfig.ManaColor));
				}
				else
				{
					Vector2 vector19 = vector17 + new Vector2(vector14.X * (num18 / 100f), vector14.Y);
					backgroundDrawList.AddRectFilled(vector17, vector19, ImGuiHelper.Color(healthbarConfig.ManaColor));
				}
				backgroundDrawList.AddRect(vector17 - new Vector2(num15, num15), vector18 + new Vector2(num15, num15), 4278190080u, 0f, (ImDrawFlags)0, num16 * healthbarConfig.BorderThicknessScale);
			}
			Vector2 vector20 = vector4 - Vector2.UnitY;
			float num19 = 1f;
			float num20 = MathF.Max(1f, ImGui.GetFontSize() / 12f) * healthbarConfig.BorderThicknessScale;
			if (showHealthBar)
			{
				backgroundDrawList.AddRect(vector4 - new Vector2(num19, num19), vector5 + new Vector2(num19, num19), 4278190080u, 0f, (ImDrawFlags)0, num20);
			}
			float num21 = ((isSelf && healthbarConfig.UseIndividualBarScale) ? (vector2.X / ((float)healthbarConfig.Graduations + 1f)) : healthbarConfig.GraduationsLocationStart);
			Vector2 vector21 = ((isSelf && healthbarConfig.UseIndividualBarScale) ? (Vector2.UnitY * vector2.Y) : healthbarConfig.GraduationsLocationEnd);
			if (showHealthBar && healthbarConfig.ShowHPGraduations)
			{
				for (int i = 0; i < healthbarConfig.Graduations; i++)
				{
					vector20.X += num21;
					backgroundDrawList.AddLine(vector20, vector20 + vector21, 4278190080u, graduationsThickness);
				}
			}
			if ((isSelf & flag) && healthbarConfig.ShowESGraduations && healthbarConfig.ESGraduations > 0)
			{
				float num22 = vector8.X / ((float)healthbarConfig.ESGraduations + 1f);
				Vector2 vector22 = Vector2.UnitY * vector8.Y;
				Vector2 vector23 = vector11 - Vector2.UnitY;
				for (int j = 0; j < healthbarConfig.ESGraduations; j++)
				{
					vector23.X += num22;
					backgroundDrawList.AddLine(vector23, vector23 + vector22, 4278190080u, graduationsThickness);
				}
			}
		}
		if (healthbarConfig.ShowText)
		{
			string text = healthToHumanReadable(val2.Health.Current + val2.EnergyShield.Current);
			Vector2 vector24 = ImGui.CalcTextSize(text);
			Vector2 vector25 = new Vector2(2f, 2f);
			float num23 = 1f;
			Vector2 vector26 = new Vector2(vector6.X, vector6.Y - (vector24.Y + vector25.Y * 2f + num23));
			Vector2 vector27 = new Vector2(vector6.X + (vector24.X + vector25.X * 2f), vector6.Y - num23);
			Vector2 vector28 = vector26 + vector25;
			if (healthbarConfig.ShowTextBackground)
			{
				backgroundDrawList.AddRectFilled(vector26, vector27, ImGuiHelper.Color(healthbarConfig.TextBackgroundColor));
			}
			backgroundDrawList.AddText(vector28, ImGuiHelper.Color(healthbarConfig.TextColor), text);
		}
	}

	private void UpdateOncePerDraw()
	{
		graduationsThickness = ImGui.GetFontSize() / 9f;
		fontSize = new Vector2(0f, ImGui.GetFontSize());
	}

	private string healthToHumanReadable(int value)
	{
		if (value < 100000)
		{
			if (value < 100)
			{
				return $"{value}";
			}
			return $"{(float)value / 1000f:0.00}K";
		}
		return $"{(float)value / 1000000f:0.00}M";
	}

	private string TabLabel(string key)
	{
		return key switch
		{
			"white" => PluginText.T("simplebars.tab.white", "White"), 
			"magic" => PluginText.T("simplebars.tab.magic", "Magic"), 
			"rare" => PluginText.T("simplebars.tab.rare", "Rare"), 
			"unique" => PluginText.T("simplebars.tab.unique", "Unique"), 
			"friendly" => PluginText.T("simplebars.tab.friendly", "Friendly"), 
			"self" => PluginText.T("simplebars.tab.self", "Self"), 
			"leader" => PluginText.T("simplebars.tab.leader", "Leader"), 
			"member" => PluginText.T("simplebars.tab.member", "Member"), 
			_ => key, 
		};
	}

	private void DrawConfirmationPopup()
	{
		ImGui.SetNextWindowPos(new Vector2((float)((Overlay)Core.Overlay).Size.Width / 3f, (float)((Overlay)Core.Overlay).Size.Height / 3f));
		if (ImGui.BeginPopup("POIConfigHealthbarDeleteConfirmation"))
		{
			ImGui.Text(PluginText.F("simplebars.delete_confirm", "Do you want to delete group {0} POI Monster healthbar config?", poiMonsterConfigToDelete));
			ImGui.Separator();
			if (ImGui.Button(PluginText.T("simplebars.yes", "Yes"), new Vector2(ImGui.GetContentRegionAvail().X / 2f, ImGui.GetTextLineHeight() * 2f)))
			{
				base.Settings.POIMonster.Remove(poiMonsterConfigToDelete);
				ImGui.CloseCurrentPopup();
			}
			ImGui.SameLine();
			if (ImGui.Button(PluginText.T("simplebars.no", "No"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight() * 2f)))
			{
				ImGui.CloseCurrentPopup();
			}
			ImGui.EndPopup();
		}
	}

	private IEnumerator<Wait> OnAreaChange()
	{
		while (true)
		{
			yield return new Wait(RemoteEvents.AreaChanged);
			bPositions.Clear();
		}
	}
}
