using System;
using System.Numerics;
using GameHelper.Localization;
using GameHelper.Utils;
using ImGuiNET;
using Newtonsoft.Json;

namespace SimpleBars;

public class Config
{
	private const int MinBarScaleX = 48;

	private const int MaxBarScaleX = 500;

	private const int MinBarScaleY = 2;

	private const int MaxBarScaleY = 128;

	public bool Enable;

	public bool ShowCullStrike;

	public bool ShowText;

	public Vector4 BackgroundColor;

	public Vector4 HealthbarColor;

	public Vector4 ESColor;

	public Vector4 ManaColor;

	public bool ShowManaBar;

	public float BarGap;

	public bool UseGradientBars;

	public float BorderThicknessScale;

	public bool ShowHealthBar;

	public bool ShowESBar;

	public bool ShowTextBackground;

	public Vector4 TextBackgroundColor;

	public bool UseCircleDot;

	public float CircleRadius;

	public float CircleArcThickness;

	public float CircleScale;

	public float CircleBackgroundRadius;

	public Vector4 CircleBackgroundColor;

	public float CircleArcOffset;

	public bool UseIndividualBarScale;

	public Vector2 HealthScale;

	public Vector2 ESScale;

	public Vector2 ManaScale;

	public Vector4 TextColor;

	public Vector2 Scale;

	public Vector2 Shift;

	public Vector2 HalfOfScale;

	public int Graduations;

	public float GraduationsLocationStart;

	public Vector2 GraduationsLocationEnd;

	public bool ShowHPGraduations;

	public bool ShowESGraduations;

	public int ESGraduations;

	public Config(Vector4 healthbarcolor, int graduations, bool showText, float sizeY)
	{
		Enable = true;
		ShowCullStrike = true;
		ShowText = showText;
		BackgroundColor = new Vector4(Vector3.Zero, 1f);
		HealthbarColor = healthbarcolor;
		ESColor = new Vector4(0f, 1f, 1f, 1f);
		TextColor = new Vector4(0f, 1f, 1f, 1f);
		ManaColor = new Vector4(0f, 0.5f, 1f, 1f);
		ShowManaBar = false;
		BarGap = 2f;
		UseGradientBars = false;
		BorderThicknessScale = 1f;
		ShowHealthBar = true;
		ShowESBar = true;
		ShowTextBackground = false;
		TextBackgroundColor = new Vector4(0f, 0f, 0f, 0.6f);
		UseCircleDot = false;
		CircleRadius = 8f;
		CircleArcThickness = 2f;
		CircleScale = 1f;
		CircleBackgroundRadius = 10f;
		CircleBackgroundColor = new Vector4(0f, 0f, 0f, 1f);
		CircleArcOffset = 0f;
		Scale = new Vector2(128f, sizeY);
		HalfOfScale = Scale / 2f;
		UseIndividualBarScale = false;
		HealthScale = Scale;
		ESScale = Scale;
		ManaScale = Scale;
		Shift = new Vector2(0f, 11f);
		Graduations = graduations;
		GraduationsLocationStart = 0f;
		GraduationsLocationEnd = Vector2.Zero;
		ShowHPGraduations = true;
		ShowESGraduations = false;
		ESGraduations = 0;
		UpdateGrauationsLocationData();
	}

	public Config(Vector4 healthbarcolor, float sizeY)
		: this(healthbarcolor, 0, showText: false, sizeY)
	{
	}

	public Config(Vector4 healthbarcolor, int graduations)
		: this(healthbarcolor, graduations, showText: false, 8f)
	{
	}

	public Config(Vector4 healthbarcolor)
		: this(healthbarcolor, 0)
	{
	}

	[JsonConstructor]
	public Config()
		: this(Vector4.One)
	{
	}

	public void Draw(PluginLocalization loc, bool isSelf = false, TextureLoader? textures = null, bool useGradientGlobal = false)
	{
		//IL_0666: Unknown result type (might be due to invalid IL or missing references)
		//IL_066b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a05: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a0a: Unknown result type (might be due to invalid IL or missing references)
		ImGui.Text(loc.T("simplebars.config.note", "NOTE: For going above/below the limit, or for manual editing, press CTRL + Left Mouse Button click."));
		if (ImGui.BeginTable("config_table", 2))
		{
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.enable_bars", "Enable bars"), ref Enable);
			ImGui.TableNextColumn();
			ImGuiHelper.Vector2SliderInt(loc.T("simplebars.config.shift", "Shift (x, y)"), ImGui.GetColumnWidth(), ref Shift, -4000, 4000, -2500, 2500, (ImGuiSliderFlags)32);
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.use_gradient", "Use gradient textures"), ref UseGradientBars);
			ImGui.TableNextColumn();
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.use_circle_dot", "Use circle dot"), ref UseCircleDot);
			ImGui.TableNextColumn();
			ImGui.DragFloat(loc.T("simplebars.config.circle_scale", "Circle scale"), ref CircleScale, 0.01f, 0.5f, 3f, "%.2fx");
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.DragFloat(loc.T("simplebars.config.bg_radius", "Background radius"), ref CircleBackgroundRadius, 0.5f, 0f, 128f, "%.1f px");
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.bg_dot", "Background dot"), ref CircleBackgroundColor);
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.DragFloat(loc.T("simplebars.config.arc_offset", "Arc offset (px)"), ref CircleArcOffset, 0.5f, 0f, 128f, "%.1f px");
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.show_es", "Show Energy Shield"), ref ShowESBar);
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.es_bar", "ES Bar"), ref ESColor);
			if (isSelf && UseIndividualBarScale)
			{
				ImGuiHelper.Vector2SliderInt(loc.T("simplebars.config.es_scale", "ES Scale (x, y)"), ImGui.GetColumnWidth(), ref ESScale, 48, 500, 2, 128, (ImGuiSliderFlags)32);
			}
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.show_health", "Show Health"), ref ShowHealthBar);
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.healthbar", "Healthbar"), ref HealthbarColor);
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.background", "Background"), ref BackgroundColor);
			if (isSelf && UseIndividualBarScale)
			{
				if (ImGuiHelper.Vector2SliderInt(loc.T("simplebars.config.health_scale", "Health Scale (x, y)"), ImGui.GetColumnWidth(), ref HealthScale, 48, 500, 2, 128, (ImGuiSliderFlags)32))
				{
					UpdateGrauationsLocationData();
				}
			}
			else if (ImGuiHelper.Vector2SliderInt(loc.T("simplebars.config.scale", "Scale (x, y)"), ImGui.GetColumnWidth(), ref Scale, 48, 500, 2, 128, (ImGuiSliderFlags)32))
			{
				UpdateGrauationsLocationData();
			}
			ImGuiHelper.ToolTip(loc.T("simplebars.config.scale_tooltip", "By default texture is of height 16, If increasing the Y axis ruins the texture, feel free to modify the texture height via your fav texture editor. This doesn't apply to x axis."), 35f);
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.show_mana", "Show Mana"), ref ShowManaBar);
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.mana_bar", "Mana Bar"), ref ManaColor);
			if (isSelf && UseIndividualBarScale)
			{
				ImGuiHelper.Vector2SliderInt(loc.T("simplebars.config.mana_scale", "Mana Scale (x, y)"), ImGui.GetColumnWidth(), ref ManaScale, 48, 500, 2, 128, (ImGuiSliderFlags)32);
			}
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.cull_strike", "Visualize Culling Strike Range"), ref ShowCullStrike);
			ImGui.TableNextColumn();
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.show_text", "Show health+ES (absolute) as text"), ref ShowText);
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.text_color", "Text Color"), ref TextColor);
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.show_text_bg", "Show text background"), ref ShowTextBackground);
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.ColorEdit4(loc.T("simplebars.config.text_bg", "Text background"), ref TextBackgroundColor);
			ImGui.TableNextColumn();
			ImGui.Checkbox(loc.T("simplebars.config.hp_grad", "HP Gradation Marks"), ref ShowHPGraduations);
			ImGuiHelper.ToolTip(loc.T("simplebars.config.grad_tooltip", "Graduation thickness depends on Font size. Also, Gradation marks are expensive to draw."), 35f);
			ImGui.TableNextColumn();
			if (ShowHPGraduations)
			{
				if (ImGui.DragInt(loc.Label("simplebars.config.hp_marks", "HP Marks", "hpgrad"), ref Graduations, 0.05f, 0, 9))
				{
					UpdateGrauationsLocationData();
				}
			}
			else
			{
				ImGui.Text("");
			}
			if (isSelf)
			{
				ImGui.TableNextColumn();
				ImGui.Checkbox(loc.T("simplebars.config.es_grad", "ES Gradation Marks"), ref ShowESGraduations);
				ImGui.TableNextColumn();
				if (ShowESGraduations)
				{
					ImGui.DragInt(loc.Label("simplebars.config.es_marks", "ES Marks", "esgrad"), ref ESGraduations, 0.05f, 0, 9);
				}
				else
				{
					ImGui.Text("");
				}
			}
			ImGui.TableNextColumn();
			ImGui.DragFloat(loc.T("simplebars.config.bar_gap", "Bar Gap (px)"), ref BarGap, 0.5f, 0f, 12f);
			ImGui.TableNextColumn();
			ImGui.Text("");
			ImGui.TableNextColumn();
			ImGui.DragFloat(loc.T("simplebars.config.border_thickness", "Border thickness"), ref BorderThicknessScale, 0.05f, 0.25f, 4f);
			ImGui.TableNextColumn();
			ImGui.Text("");
			if (isSelf)
			{
				ImGui.TableNextColumn();
				ImGui.Checkbox(loc.T("simplebars.config.use_individual", "Use individual bar scales (self)"), ref UseIndividualBarScale);
				ImGui.TableNextColumn();
				ImGui.Text(UseIndividualBarScale ? loc.T("simplebars.config.using_individual", "Using individual scales above") : loc.T("simplebars.config.uses_main", "Uses main Scale/Health Scale"));
			}
			ImGui.EndTable();
		}
		ImGui.Separator();
		ImGui.Text(loc.T("simplebars.config.preview", "Preview"));
		float num = 1f;
		float num2 = MathF.Max(1f, ImGui.GetFontSize() / 12f) * BorderThicknessScale;
		float num3 = ImGui.GetFontSize() / 9f;
		Vector2 vector = ((UseIndividualBarScale & isSelf) ? HealthScale : Scale);
		Vector2 vector2 = ((UseIndividualBarScale & isSelf) ? ESScale : Scale);
		Vector2 vector3 = ((UseIndividualBarScale & isSelf) ? ManaScale : Scale);
		bool showHealthBar = ShowHealthBar;
		bool showESBar = ShowESBar;
		bool showManaBar = ShowManaBar;
		if (UseCircleDot)
		{
			float num4 = ((CircleRadius > 0f) ? CircleRadius : MathF.Max(6f, vector.Y)) * CircleScale;
			float num5 = MathF.Max(1f, CircleArcThickness * CircleScale);
			float num6 = MathF.Max(0f, CircleBackgroundRadius);
			float num7 = MathF.Max(num4, num6) * 2f + num5 * 2f + 20f;
			ImGui.BeginChild($"preview_{GetHashCode()}", new Vector2(MathF.Max(220f, ImGui.GetContentRegionAvail().X), num7), (ImGuiChildFlags)1);
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			Vector2 vector4 = ImGui.GetCursorScreenPos() + new Vector2(40f, num7 / 2f);
			float num8 = 65f;
			float num9 = 40f;
			float num10 = 75f;
			if (num6 > 0f)
			{
				windowDrawList.AddCircleFilled(vector4, num6, ImGuiHelper.Color(CircleBackgroundColor));
			}
			windowDrawList.AddCircleFilled(vector4, num4, ImGuiHelper.Color(BackgroundColor));
			windowDrawList.AddCircle(vector4, num4, 4278190080u, 64, num2);
			if (showHealthBar)
			{
				float num11 = (float)Math.PI * 2f * (num8 / 100f);
				float num12 = -(float)Math.PI / 2f;
				windowDrawList.PathClear();
				windowDrawList.PathArcTo(vector4, num4, num12, num12 + num11, 48);
				windowDrawList.PathLineTo(vector4);
				windowDrawList.PathFillConvex(ImGuiHelper.Color(HealthbarColor));
			}
			if (showESBar)
			{
				float num13 = -(float)Math.PI;
				float num14 = (float)Math.PI * (num9 / 100f);
				float num15 = num4 + MathF.Max(0f, CircleArcOffset) + num5 / 2f;
				windowDrawList.PathClear();
				windowDrawList.PathArcTo(vector4, num15, num13, num13 + num14, 32);
				windowDrawList.PathStroke(ImGuiHelper.Color(ESColor), (ImDrawFlags)0, num5);
			}
			if (showManaBar)
			{
				float num16 = 0f;
				float num17 = (float)Math.PI * (num10 / 100f);
				float num18 = num4 + MathF.Max(0f, CircleArcOffset) + num5 / 2f;
				windowDrawList.PathClear();
				windowDrawList.PathArcTo(vector4, num18, num16, num16 + num17, 32);
				windowDrawList.PathStroke(ImGuiHelper.Color(ManaColor), (ImDrawFlags)0, num5);
			}
			if (ShowText)
			{
				string text = "123.4K";
				Vector2 vector5 = ImGui.CalcTextSize(text);
				Vector2 vector6 = new Vector2(2f, 2f);
				float num19 = 1f;
				Vector2 vector7 = new Vector2(vector4.X - num4, vector4.Y - num4 - (vector5.Y + vector6.Y * 2f + num19));
				Vector2 vector8 = new Vector2(vector4.X - num4 + (vector5.X + vector6.X * 2f), vector4.Y - num4 - num19);
				Vector2 vector9 = vector7 + vector6;
				if (ShowTextBackground)
				{
					windowDrawList.AddRectFilled(vector7, vector8, ImGuiHelper.Color(TextBackgroundColor));
				}
				windowDrawList.AddText(vector9, ImGuiHelper.Color(TextColor), text);
			}
			ImGui.EndChild();
			return;
		}
		float num20 = ((showHealthBar & showESBar) ? (vector2.Y + BarGap) : 0f);
		float num21 = ((showHealthBar & showManaBar) ? (vector3.Y + BarGap) : 0f);
		float num22 = (showHealthBar ? vector.Y : 0f);
		float num23 = ((!showHealthBar) ? ((showESBar ? vector2.Y : 0f) + (showManaBar ? vector3.Y : 0f)) : 0f);
		float num24 = num20 + num22 + num21 + num23 + 8f;
		MathF.Max(vector.X, MathF.Max(showESBar ? vector2.X : 0f, showManaBar ? vector3.X : 0f));
		ImGui.BeginChild($"preview_{GetHashCode()}", new Vector2(MathF.Max(220f, ImGui.GetContentRegionAvail().X), num24 + 16f), (ImGuiChildFlags)1);
		ImDrawListPtr windowDrawList2 = ImGui.GetWindowDrawList();
		Vector2 vector10 = ImGui.GetCursorScreenPos() + new Vector2(8f, 8f + num20 + ((!showHealthBar) ? ((0f - num23) / 2f) : 0f));
		float num25 = 65f;
		float num26 = 40f;
		float num27 = 75f;
		Vector2 vector11 = vector10;
		Vector2 vector12 = vector11 + vector;
		bool flag = useGradientGlobal || UseGradientBars;
		if (showHealthBar)
		{
			windowDrawList2.AddRectFilled(vector11, vector12, ImGuiHelper.Color(BackgroundColor));
			if (flag && textures != null)
			{
				nint item = textures.GetTexture("full_bar.png").Item1;
				windowDrawList2.AddImage(item, vector11, vector11 + new Vector2(vector.X * (num25 / 100f), vector.Y), Vector2.Zero, Vector2.One, ImGuiHelper.Color(HealthbarColor));
			}
			else
			{
				windowDrawList2.AddRectFilled(vector11, vector11 + new Vector2(vector.X * (num25 / 100f), vector.Y), ImGuiHelper.Color(HealthbarColor));
			}
			windowDrawList2.AddRect(vector11 - new Vector2(num, num), vector12 + new Vector2(num, num), 4278190080u, 0f, (ImDrawFlags)0, num2);
		}
		Vector2 vector13 = vector11 - Vector2.UnitY;
		float num28 = ((UseIndividualBarScale & isSelf) ? (vector.X / ((float)Graduations + 1f)) : GraduationsLocationStart);
		Vector2 vector14 = ((UseIndividualBarScale & isSelf) ? (Vector2.UnitY * vector.Y) : GraduationsLocationEnd);
		if (ShowHPGraduations)
		{
			for (int i = 0; i < Graduations; i++)
			{
				vector13.X += num28;
				windowDrawList2.AddLine(vector13, vector13 + vector14, 4278190080u, num3);
			}
		}
		float y;
		if (showHealthBar)
		{
			y = vector2.Y + BarGap;
		}
		else
		{
			y = (showManaBar ? vector2.Y : (vector2.Y / 2f));
		}
		Vector2 vector15 = vector10 - new Vector2(0f, y);
		if (showESBar)
		{
			Vector2 vector16 = vector15 + vector2;
			if (flag && textures != null)
			{
				nint item2 = textures.GetTexture("full_bar.png").Item1;
				windowDrawList2.AddImage(item2, vector15, vector15 + new Vector2(vector2.X * (num26 / 100f), vector2.Y), Vector2.Zero, Vector2.One, ImGuiHelper.Color(ESColor));
			}
			else
			{
				windowDrawList2.AddRectFilled(vector15, vector15 + new Vector2(vector2.X * (num26 / 100f), vector2.Y), ImGuiHelper.Color(ESColor));
			}
			windowDrawList2.AddRect(vector15 - new Vector2(num, num), vector16 + new Vector2(num, num), 4278190080u, 0f, (ImDrawFlags)0, num2);
		}
		if ((isSelf & showESBar) && ShowESGraduations && ESGraduations > 0)
		{
			float num29 = vector2.X / ((float)ESGraduations + 1f);
			Vector2 vector17 = Vector2.UnitY * vector2.Y;
			Vector2 vector18 = vector15 - Vector2.UnitY;
			for (int j = 0; j < ESGraduations; j++)
			{
				vector18.X += num29;
				windowDrawList2.AddLine(vector18, vector18 + vector17, 4278190080u, num3);
			}
		}
		if (showManaBar)
		{
			Vector2 vector19 = (showHealthBar ? (vector10 + new Vector2(0f, vector.Y + BarGap)) : (vector10 + new Vector2(0f, showESBar ? 0f : (0f - vector3.Y / 2f))));
			Vector2 vector20 = vector19 + vector3;
			if (flag && textures != null)
			{
				nint item3 = textures.GetTexture("full_bar.png").Item1;
				windowDrawList2.AddImage(item3, vector19, vector19 + new Vector2(vector3.X * (num27 / 100f), vector3.Y), Vector2.Zero, Vector2.One, ImGuiHelper.Color(ManaColor));
			}
			else
			{
				windowDrawList2.AddRectFilled(vector19, vector19 + new Vector2(vector3.X * (num27 / 100f), vector3.Y), ImGuiHelper.Color(ManaColor));
			}
			windowDrawList2.AddRect(vector19 - new Vector2(num, num), vector20 + new Vector2(num, num), 4278190080u, 0f, (ImDrawFlags)0, num2);
		}
		if (ShowText)
		{
			Vector2 vector21;
			if (showESBar)
			{
				vector21 = (showHealthBar ? (vector10 - new Vector2(0f, vector2.Y + BarGap)) : (vector10 - new Vector2(0f, showManaBar ? vector2.Y : (vector2.Y / 2f))));
			}
			else if (showHealthBar)
			{
				vector21 = vector11;
			}
			else
			{
				vector21 = (showManaBar ? (vector10 + new Vector2(0f, showHealthBar ? (vector.Y + BarGap) : 0f)) : vector10);
			}
			string text2 = "123.4K";
			Vector2 vector22 = ImGui.CalcTextSize(text2);
			Vector2 vector23 = new Vector2(2f, 2f);
			float num30 = 1f;
			Vector2 vector24 = new Vector2(vector21.X, vector21.Y - (vector22.Y + vector23.Y * 2f + num30));
			Vector2 vector25 = new Vector2(vector21.X + (vector22.X + vector23.X * 2f), vector21.Y - num30);
			Vector2 vector26 = vector24 + vector23;
			if (ShowTextBackground)
			{
				windowDrawList2.AddRectFilled(vector24, vector25, ImGuiHelper.Color(TextBackgroundColor));
			}
			windowDrawList2.AddText(vector26, ImGuiHelper.Color(TextColor), text2);
		}
		ImGui.EndChild();
	}

	private void UpdateGrauationsLocationData()
	{
		GraduationsLocationStart = Scale.X / (float)(Graduations + 1);
		GraduationsLocationEnd = Vector2.UnitY * Scale.Y;
		HalfOfScale = Scale / 2f;
	}
}
