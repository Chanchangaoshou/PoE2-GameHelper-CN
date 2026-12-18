using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using ClickableTransparentOverlay.Win32;
using GameHelper;
using GameHelper.Plugin;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.FilesStructures;
using GameHelper.Utils;
using ImGuiNET;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using Newtonsoft.Json;

namespace Autopot;

public sealed class AutopotCore : PCore<AutopotSettings>
{
	private readonly Stopwatch key1Cooldown = Stopwatch.StartNew();

	private readonly Stopwatch key2Cooldown = Stopwatch.StartNew();

	private VitalsSnapshot lastVitals;

	private string serviceStatus = "Stopped";

	private string statusDetail = string.Empty;

	private bool safetyLogoutTriggered;

	private readonly Stopwatch safetyLogoutCooldown = new Stopwatch();

	private bool safetyLogoutWaitingRecovery;

	private ViGEmClient? _vigemClient;

	private IXbox360Controller? _vigemController;

	private bool _vigemReady;

	private bool _vigemInitAttempted;

	private string _vigemStatus = string.Empty;

	private readonly object _vigemLock = new object();

	private string SettingPathname => Path.Join(base.DllDirectory, "config", "settings.txt");

	public override void OnDisable()
	{
		DisposeViGEm();
	}

	public override void OnEnable(bool isGameOpened)
	{
		if (File.Exists(SettingPathname))
		{
			string text = File.ReadAllText(SettingPathname);
			base.Settings = JsonConvert.DeserializeObject<AutopotSettings>(text) ?? new AutopotSettings();
		}
		if (base.Settings.BypassControllerMode)
		{
			InitializeViGEm();
		}
	}

	public override void SaveSettings()
	{
		string directoryName = Path.GetDirectoryName(SettingPathname);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		File.WriteAllText(SettingPathname, JsonConvert.SerializeObject((object)base.Settings, (Formatting)1));
	}

	private void InitializeViGEm()
	{
		if (_vigemReady || _vigemInitAttempted)
		{
			return;
		}
		_vigemInitAttempted = true;
		try
		{
			_vigemClient = new ViGEmClient();
			_vigemController = _vigemClient.CreateXbox360Controller();
			_vigemController.Connect();
			_vigemReady = true;
			_vigemStatus = PluginText.T("autopot.vigem.connected", "Virtual controller connected");
		}
		catch (Exception ex)
		{
			DisposeViGEm();
			_vigemStatus = PluginText.T("autopot.vigem.failed", "Failed: ") + ex.Message;
		}
	}

	private void DisposeViGEm()
	{
		try
		{
			_vigemController?.Disconnect();
		}
		catch
		{
		}
		try
		{
			_vigemClient?.Dispose();
		}
		catch
		{
		}
		_vigemController = null;
		_vigemClient = null;
		_vigemReady = false;
		_vigemInitAttempted = false;
	}

	private bool PressViGEmButton(Xbox360Button button)
	{
		if (!_vigemReady || _vigemController == null)
		{
			return false;
		}
		try
		{
			lock (_vigemLock)
			{
				_vigemController.SetButtonState(button, pressed: true);
				_vigemController.SubmitReport();
			}
			Task.Run(async () =>
			{
				await Task.Delay(100);
				try
				{
					lock (_vigemLock)
					{
						_vigemController?.SetButtonState(button, pressed: false);
						_vigemController?.SubmitReport();
					}
				}
				catch
				{
				}
			});
			return true;
		}
		catch
		{
			return false;
		}
	}

	public override void DrawSettings()
	{
		RefreshVitals();
		ImGui.Columns(2, "autopot_settings", false);
		DrawVitalsColumn();
		ImGui.NextColumn();
		DrawConfigurationColumn();
		ImGui.Columns(1);
	}

	public override void DrawUI()
	{
		if (base.Settings.BypassControllerMode && !_vigemReady)
		{
			InitializeViGEm();
		}
		else if (!base.Settings.BypassControllerMode && _vigemReady)
		{
			DisposeViGEm();
		}
		RefreshVitals();
		UpdateServiceStatus();
		if (base.Settings.ShowVitalsOverlay && lastVitals.Valid)
		{
			DrawVitalsOverlay();
		}
		if (!TrySafetyLogout() && base.Settings.EnableAutoPot && CanExecute(out string _) && (!Core.GHSettings.EnableControllerMode || base.Settings.BypassControllerMode) && !Core.States.InGameStateObject.GameUi.ChatParent.IsChatActive && lastVitals.Valid)
		{
			EvaluateTriggers();
		}
	}

	private void DrawVitalsColumn()
	{
		//IL_00fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_012d: Unknown result type (might be due to invalid IL or missing references)
		ImGui.SeparatorText(PluginText.T("autopot.section.current_vitals", "Current Vitals"));
		DrawVitalBar(PluginText.T("autopot.vital.life", "Life"), lastVitals.HpPercent, new Vector4(0.85f, 0.15f, 0.15f, 1f));
		DrawVitalBar(PluginText.T("autopot.vital.es", "Energy Shield"), lastVitals.EsPercent, new Vector4(0.92f, 0.92f, 0.92f, 1f));
		DrawVitalBar(PluginText.T("autopot.vital.mana", "Mana"), lastVitals.MpPercent, new Vector4(0.2f, 0.45f, 0.95f, 1f));
		ImGui.Spacing();
		ImGui.SeparatorText(PluginText.T("autopot.section.vitals_overlay", "Vitals Overlay"));
		ImGui.Checkbox(PluginText.T("autopot.show_in_game", "Show in game"), ref base.Settings.ShowVitalsOverlay);
		ImGui.Spacing();
		ImGui.SeparatorText(PluginText.T("autopot.section.input_device", "Input Device"));
		DrawDeviceStatus();
		ImGui.Spacing();
		ImGui.SeparatorText(PluginText.T("autopot.section.bound_keys", "Bound Keys"));
		ImGui.Text(PluginText.F("autopot.key1", "Key 1: {0}", base.Settings.Key1));
		ImGui.Text(PluginText.F("autopot.key2", "Key 2: {0}", base.Settings.Key2));
	}

	private void DrawConfigurationColumn()
	{
		ImGui.SeparatorText(PluginText.T("autopot.section.configuration", "Configuration"));
		ImGui.Checkbox(PluginText.T("autopot.enable", "Enable AutoPot"), ref base.Settings.EnableAutoPot);
		ImGui.SameLine();
		ImGui.TextColored((base.Settings.EnableAutoPot && serviceStatus == "Running") ? new Vector4(0.3f, 1f, 0.3f, 1f) : new Vector4(0.7f, 0.7f, 0.7f, 1f), PluginText.T("autopot.service_status", "Service Status: ") + LocalizeServiceStatus(serviceStatus));
		if (!string.IsNullOrEmpty(statusDetail))
		{
			ImGuiHelper.ToolTip(statusDetail, 35f);
		}
		ImGui.Spacing();
		DrawLogicModeCombo();
		ImGui.Spacing();
		DrawThresholdSliders();
		ImGui.Spacing();
		ImGui.SeparatorText(PluginText.T("autopot.section.safety", "Safety (Auto-Logout)"));
		ImGui.TextDisabled(PluginText.T("autopot.safety.desc", "Returns to character select via connection drop."));
		DrawSafetyLogoutRow(ref base.Settings.HpDisconnectEnabled, ref base.Settings.HpDisconnectPercent, "##hpdc", PluginText.T("autopot.short.hp", "HP"));
		DrawSafetyLogoutRow(ref base.Settings.EsDisconnectEnabled, ref base.Settings.EsDisconnectPercent, "##esdc", PluginText.T("autopot.short.es", "ES"));
		DrawSafetyLogoutRow(ref base.Settings.MpDisconnectEnabled, ref base.Settings.MpDisconnectPercent, "##mpdc", PluginText.T("autopot.short.mp", "MP"));
		ImGui.SetNextItemWidth(220f);
		ImGui.SliderInt(PluginText.T("autopot.cooldown_after_logout", "Cooldown after logout"), ref base.Settings.SafetyLogoutCooldownSeconds, 0, 600, (base.Settings.SafetyLogoutCooldownSeconds <= 0) ? PluginText.T("autopot.off", "Off") : PluginText.F("autopot.seconds", "{0} s", base.Settings.SafetyLogoutCooldownSeconds));
		ImGuiHelper.ToolTip(PluginText.T("autopot.cooldown_tooltip", "Prevents instant re-logout after reconnecting with low life/mana. 0 disables the timer."), 35f);
		ImGui.Checkbox(PluginText.T("autopot.rearm", "Re-arm only after vitals recover"), ref base.Settings.SafetyLogoutRequireRecovery);
		ImGuiHelper.ToolTip(PluginText.T("autopot.rearm_tooltip", "After a logout, auto-logout stays disabled until each enabled vital is above its threshold again."), 35f);
		ImGui.Spacing();
		ImGui.SeparatorText(PluginText.T("autopot.section.hotkeys", "Hotkeys"));
		DrawHotkeyRow("key1", PluginText.T("autopot.hotkey.key1", "Key 1 (Life/Hybrid)"), ref base.Settings.Key1Enabled, ref base.Settings.Key1);
		DrawHotkeyRow("key2", PluginText.T("autopot.hotkey.key2", "Key 2 (Mana/Utility)"), ref base.Settings.Key2Enabled, ref base.Settings.Key2);
		ImGui.Spacing();
		ImGui.SeparatorText(PluginText.T("autopot.section.input_delays", "Input Delays"));
		ImGui.SetNextItemWidth(220f);
		ImGui.SliderInt(PluginText.T("autopot.key1_delay", "Key1 Delay"), ref base.Settings.Key1DelayMs, 100, 10000, PluginText.F("autopot.ms", "{0} ms", base.Settings.Key1DelayMs));
		ImGui.SetNextItemWidth(220f);
		ImGui.SliderInt(PluginText.T("autopot.key2_delay", "Key2 Delay"), ref base.Settings.Key2DelayMs, 100, 10000, PluginText.F("autopot.ms", "{0} ms", base.Settings.Key2DelayMs));
		ImGui.Spacing();
		ImGui.Checkbox(PluginText.T("autopot.run_in_hideout", "Run in hideout"), ref base.Settings.RunInHideout);
	}

	private void DrawLogicModeCombo()
	{
		if (!ImGui.BeginCombo(PluginText.T("autopot.logic_mode", "Logic Mode"), LogicModeLabels.Display(base.Settings.LogicMode, PluginText)))
		{
			return;
		}
		LogicMode[] all = LogicModeLabels.All;
		foreach (LogicMode logicMode in all)
		{
			bool flag = base.Settings.LogicMode == logicMode;
			if (ImGui.Selectable(LogicModeLabels.Display(logicMode, PluginText), flag))
			{
				base.Settings.LogicMode = logicMode;
			}
			if (flag)
			{
				ImGui.SetItemDefaultFocus();
			}
		}
		ImGui.EndCombo();
	}

	private void DrawThresholdSliders()
	{
		LogicMode logicMode = base.Settings.LogicMode;
		bool flag = (((uint)logicMode <= 3u || (uint)(logicMode - 5) <= 1u) ? true : false);
		bool flag2 = flag;
		logicMode = base.Settings.LogicMode;
		flag = ((logicMode == LogicMode.ManaAndLife || (uint)(logicMode - 4) <= 2u) ? true : false);
		bool flag3 = flag;
		if (flag2)
		{
			string text = base.Settings.LogicMode switch
			{
				LogicMode.EnergyShield => PluginText.T("autopot.short.es", "ES"), 
				LogicMode.ManaAndEs => PluginText.T("autopot.short.es", "ES"), 
				LogicMode.HybridLifeEs => PluginText.T("autopot.short.life_es", "Life+ES"), 
				_ => PluginText.T("autopot.short.hp", "HP"), 
			};
			ImGui.SetNextItemWidth(220f);
			ImGui.SliderInt("##hpthresh", ref base.Settings.HpThresholdPercent, 1, 99, text + " %d%%");
		}
		if (flag3)
		{
			ImGui.SetNextItemWidth(220f);
			ImGui.SliderInt("##mpthresh", ref base.Settings.MpThresholdPercent, 1, 99, PluginText.T("autopot.format.mp", "MP %d%%"));
		}
	}

	private void DrawSafetyLogoutRow(ref bool enabled, ref int thresholdPercent, string sliderId, string vitalLabel)
	{
		ImGui.Checkbox("##en" + sliderId, ref enabled);
		ImGui.SameLine();
		ImGui.Text(PluginText.T("autopot.logout_at", "Logout at"));
		ImGui.SameLine();
		ImGui.SetNextItemWidth(180f);
		ImGui.SliderInt(sliderId, ref thresholdPercent, 1, 99, "%d%% " + vitalLabel);
	}

	private static void DrawHotkeyRow(string id, string label, ref bool enabled, ref VK key)
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Expected I4, but got Unknown
		ImGui.Checkbox("##en" + id, ref enabled);
		ImGui.SameLine();
		ImGui.Text(label);
		ImGui.SameLine();
		VK val = key;
		if (ImGuiHelper.NonContinuousEnumComboBox<VK>("##" + id, ref val))
		{
			key = (VK)(int)val;
		}
	}

	private void DrawDeviceStatus()
	{
		if (InputDeviceStatus.IsViGEmBusInstalled())
		{
			ImGui.TextColored(new Vector4(0.3f, 1f, 0.3f, 1f), PluginText.T("autopot.vigem.installed", "ViGEmBus: Installed"));
		}
		else
		{
			ImGui.TextColored(new Vector4(1f, 0.35f, 0.35f, 1f), PluginText.T("autopot.vigem.not_installed", "ViGEmBus: Not installed"));
			ImGui.SameLine();
			if (ImGui.SmallButton(PluginText.T("autopot.download", "[Download]")))
			{
				Process.Start(new ProcessStartInfo(InputDeviceStatus.ViGEmDownloadLink)
				{
					UseShellExecute = true
				});
			}
		}
		if (InputDeviceStatus.IsControllerConnected())
		{
			ImGui.TextColored(new Vector4(0.3f, 1f, 0.3f, 1f), PluginText.T("autopot.controller.detected", "Controller: Detected"));
		}
		else
		{
			ImGui.TextColored(new Vector4(0.6f, 0.6f, 0.6f, 1f), PluginText.T("autopot.controller.not_detected", "Controller: Not detected"));
		}
		ImGui.Spacing();
		if (Core.GHSettings.EnableControllerMode)
		{
			ImGui.TextColored(new Vector4(1f, 0.75f, 0.2f, 1f), PluginText.T("autopot.ui.controller_mode", "PoE2 UI: Controller mode"));
		}
		else
		{
			ImGui.TextColored(new Vector4(0.6f, 0.6f, 0.6f, 1f), PluginText.T("autopot.ui.keyboard_mode", "PoE2 UI: Keyboard mode"));
		}
		ImGuiHelper.ToolTip(PluginText.T("autopot.ui.mode_tooltip", "In controller mode PoE2 ignores keyboard events — enable Controller bypass below."), 35f);
		ImGui.Spacing();
		ImGui.Checkbox(PluginText.T("autopot.bypass", "Controller bypass (ViGEmBus)"), ref base.Settings.BypassControllerMode);
		ImGuiHelper.ToolTip(PluginText.T("autopot.bypass_tooltip", "Creates a virtual Xbox 360 controller via ViGEmBus and injects button presses\ninstead of keyboard events. Required when PoE2 is in controller mode.\nViGEmBus driver must be installed."), 35f);
		if (base.Settings.BypassControllerMode)
		{
			ImGui.Spacing();
			if (_vigemReady)
			{
				ImGui.TextColored(new Vector4(0.3f, 1f, 0.3f, 1f), PluginText.T("autopot.vigem.prefix", "ViGEm: ") + _vigemStatus);
			}
			else
			{
				ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), PluginText.T("autopot.vigem.prefix", "ViGEm: ") + ((_vigemStatus.Length > 0) ? _vigemStatus : PluginText.T("autopot.vigem.initializing", "Initializing...")));
			}
			ImGui.Spacing();
			ImGui.TextDisabled(PluginText.T("autopot.ctrl.key1", "HP flask / Key1 button:"));
			DrawXboxButtonCombo("##ctrlbtn1", ref base.Settings.ControllerKey1Button);
			ImGui.TextDisabled(PluginText.T("autopot.ctrl.key2", "MP flask / Key2 button:"));
			DrawXboxButtonCombo("##ctrlbtn2", ref base.Settings.ControllerKey2Button);
		}
	}

	private static void DrawXboxButtonCombo(string id, ref Xbox360Button current)
	{
		Xbox360Button[] array = new Xbox360Button[14]
		{
			Xbox360Button.A,
			Xbox360Button.B,
			Xbox360Button.X,
			Xbox360Button.Y,
			Xbox360Button.LeftShoulder,
			Xbox360Button.RightShoulder,
			Xbox360Button.Up,
			Xbox360Button.Down,
			Xbox360Button.Left,
			Xbox360Button.Right,
			Xbox360Button.Start,
			Xbox360Button.Back,
			Xbox360Button.LeftThumb,
			Xbox360Button.RightThumb
		};
		if (!ImGui.BeginCombo(id, current.ToString()))
		{
			return;
		}
		Xbox360Button[] array2 = array;
		foreach (Xbox360Button xbox360Button in array2)
		{
			bool flag = current == xbox360Button;
			if (ImGui.Selectable(xbox360Button.ToString(), flag))
			{
				current = xbox360Button;
			}
			if (flag)
			{
				ImGui.SetItemDefaultFocus();
			}
		}
		ImGui.EndCombo();
	}

	private static void DrawVitalBar(string label, int percent, Vector4 fillColor)
	{
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		ImGui.Text(label ?? "");
		float x = ImGui.GetContentRegionAvail().X;
		float num = 18f;
		Vector2 cursorScreenPos = ImGui.GetCursorScreenPos();
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		Vector2 vector = cursorScreenPos;
		Vector2 vector2 = new Vector2(cursorScreenPos.X + x, cursorScreenPos.Y + num);
		windowDrawList.AddRectFilled(vector, vector2, ImGuiHelper.Color(new Vector4(0.15f, 0.15f, 0.15f, 1f)), 3f);
		float num2 = x * (float)Math.Clamp(percent, 0, 100) / 100f;
		if (num2 > 0f)
		{
			windowDrawList.AddRectFilled(vector, new Vector2(cursorScreenPos.X + num2, cursorScreenPos.Y + num), ImGuiHelper.Color(fillColor), 3f);
		}
		string text = $"{percent}%";
		Vector2 vector3 = ImGui.CalcTextSize(text);
		windowDrawList.AddText(new Vector2(cursorScreenPos.X + (x - vector3.X) * 0.5f, cursorScreenPos.Y + (num - vector3.Y) * 0.5f), ImGuiHelper.Color(new Vector4(1f, 1f, 1f, 1f)), text);
		ImGui.Dummy(new Vector2(x, num + 4f));
	}

	private void DrawVitalsOverlay()
	{
		ImGui.SetNextWindowBgAlpha(0.55f);
		ImGui.SetNextWindowSize(new Vector2(220f, 0f), (ImGuiCond)4);
		if (!ImGui.Begin(PluginText.Title("autopot.vitals_window", "AutoPot Vitals", "AutopotVitals"), (ImGuiWindowFlags)96))
		{
			ImGui.End();
			return;
		}
		DrawVitalBar(PluginText.T("autopot.vital.life", "Life"), lastVitals.HpPercent, new Vector4(0.85f, 0.15f, 0.15f, 1f));
		DrawVitalBar(PluginText.T("autopot.short.es", "ES"), lastVitals.EsPercent, new Vector4(0.92f, 0.92f, 0.92f, 1f));
		DrawVitalBar(PluginText.T("autopot.vital.mana", "Mana"), lastVitals.MpPercent, new Vector4(0.2f, 0.45f, 0.95f, 1f));
		ImGui.End();
	}

	private void EvaluateTriggers()
	{
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		bool num = base.Settings.Key1Enabled && ShouldTriggerKey1(lastVitals);
		bool flag = base.Settings.Key2Enabled && ShouldTriggerKey2(lastVitals);
		if (num && key1Cooldown.ElapsedMilliseconds >= base.Settings.Key1DelayMs && (_vigemReady ? PressViGEmButton(base.Settings.ControllerKey1Button) : MiscHelper.KeyUp(base.Settings.Key1)))
		{
			key1Cooldown.Restart();
		}
		if (flag && key2Cooldown.ElapsedMilliseconds >= base.Settings.Key2DelayMs && (_vigemReady ? PressViGEmButton(base.Settings.ControllerKey2Button) : MiscHelper.KeyUp(base.Settings.Key2)))
		{
			key2Cooldown.Restart();
		}
	}

	private bool ShouldTriggerKey1(VitalsSnapshot v)
	{
		return base.Settings.LogicMode switch
		{
			LogicMode.ManaAndLife => v.HpPercent <= base.Settings.HpThresholdPercent, 
			LogicMode.LifeOnly => v.HpPercent <= base.Settings.HpThresholdPercent, 
			LogicMode.EnergyShield => v.EsPercent <= base.Settings.HpThresholdPercent, 
			LogicMode.HybridLifeEs => v.HybridPercent <= base.Settings.HpThresholdPercent, 
			LogicMode.ManaOnly => false, 
			LogicMode.ManaAndEs => v.EsPercent <= base.Settings.HpThresholdPercent, 
			LogicMode.LifeEsMana => v.HpPercent <= base.Settings.HpThresholdPercent || v.EsPercent <= base.Settings.HpThresholdPercent, 
			_ => false, 
		};
	}

	private bool ShouldTriggerKey2(VitalsSnapshot v)
	{
		return base.Settings.LogicMode switch
		{
			LogicMode.ManaAndLife => v.MpPercent <= base.Settings.MpThresholdPercent, 
			LogicMode.LifeOnly => false, 
			LogicMode.EnergyShield => false, 
			LogicMode.HybridLifeEs => false, 
			LogicMode.ManaOnly => v.MpPercent <= base.Settings.MpThresholdPercent, 
			LogicMode.ManaAndEs => v.MpPercent <= base.Settings.MpThresholdPercent, 
			LogicMode.LifeEsMana => v.MpPercent <= base.Settings.MpThresholdPercent, 
			_ => false, 
		};
	}

	private bool TrySafetyLogout()
	{
		if (safetyLogoutTriggered)
		{
			return true;
		}
		if (!base.Settings.HpDisconnectEnabled && !base.Settings.EsDisconnectEnabled && !base.Settings.MpDisconnectEnabled)
		{
			return false;
		}
		if (!IsSafetyLogoutRearmed())
		{
			return false;
		}
		if (!CanSafetyLogout(out string _))
		{
			return false;
		}
		if (!lastVitals.Valid)
		{
			return false;
		}
		if (base.Settings.HpDisconnectEnabled && lastVitals.HpPercent <= base.Settings.HpDisconnectPercent)
		{
			TriggerSafetyLogout("HP");
			return true;
		}
		if (base.Settings.EsDisconnectEnabled && lastVitals.HasEnergyShield && lastVitals.EsPercent <= base.Settings.EsDisconnectPercent)
		{
			TriggerSafetyLogout("ES");
			return true;
		}
		if (base.Settings.MpDisconnectEnabled && lastVitals.MpPercent <= base.Settings.MpDisconnectPercent)
		{
			TriggerSafetyLogout("MP");
			return true;
		}
		return false;
	}

	private void TriggerSafetyLogout(string vital)
	{
		safetyLogoutTriggered = true;
		safetyLogoutCooldown.Restart();
		safetyLogoutWaitingRecovery = base.Settings.SafetyLogoutRequireRecovery;
		MiscHelper.KillTCPConnectionForProcess(Core.Process.Pid);
		statusDetail = PluginText.F("autopot.reason.auto_logout", "Auto-logout triggered ({0}).", vital);
	}

	private bool IsSafetyLogoutRearmed()
	{
		if (base.Settings.SafetyLogoutCooldownSeconds > 0 && safetyLogoutCooldown.IsRunning && safetyLogoutCooldown.Elapsed.TotalSeconds < (double)base.Settings.SafetyLogoutCooldownSeconds)
		{
			return false;
		}
		if (safetyLogoutWaitingRecovery && !AreSafetyLogoutVitalsRecovered())
		{
			return false;
		}
		safetyLogoutWaitingRecovery = false;
		return true;
	}

	private bool AreSafetyLogoutVitalsRecovered()
	{
		if (!lastVitals.Valid)
		{
			return false;
		}
		if (base.Settings.HpDisconnectEnabled && lastVitals.HpPercent <= base.Settings.HpDisconnectPercent)
		{
			return false;
		}
		if (base.Settings.EsDisconnectEnabled && lastVitals.HasEnergyShield && lastVitals.EsPercent <= base.Settings.EsDisconnectPercent)
		{
			return false;
		}
		if (base.Settings.MpDisconnectEnabled && lastVitals.MpPercent <= base.Settings.MpDisconnectPercent)
		{
			return false;
		}
		return true;
	}

	private bool CanSafetyLogout(out string reason)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		if ((int)Core.States.GameCurrentState != 4)
		{
			reason = PluginText.F("autopot.reason.game_state", "Game state is {0}, not InGameState.", Core.States.GameCurrentState);
			safetyLogoutTriggered = false;
			return false;
		}
		if (Core.States.InGameStateObject.CurrentWorldInstance.AreaDetails.IsTown)
		{
			reason = PluginText.T("autopot.reason.town", "Player is in town.");
			return false;
		}
		Life val = default;
		if (!Core.States.InGameStateObject.CurrentAreaInstance.Player.TryGetComponent<Life>(out val, true))
		{
			reason = PluginText.T("autopot.reason.no_life", "Cannot read player Life component.");
			return false;
		}
		if (val.Health.Current <= 0)
		{
			reason = PluginText.T("autopot.reason.dead", "Player is dead.");
			safetyLogoutTriggered = false;
			return false;
		}
		Buffs val2 = default;
		if (Core.States.InGameStateObject.CurrentAreaInstance.Player.TryGetComponent<Buffs>(out val2, true) && val2.StatusEffects.ContainsKey("grace_period"))
		{
			reason = PluginText.T("autopot.reason.grace", "Player has grace period.");
			return false;
		}
		reason = string.Empty;
		return true;
	}

	private void RefreshVitals()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		Life life = default;
		if ((int)Core.States.GameCurrentState != 4)
		{
			lastVitals = default;
			safetyLogoutTriggered = false;
		}
		else if (Core.States.InGameStateObject.CurrentAreaInstance.Player.TryGetComponent<Life>(out life, true))
		{
			lastVitals = VitalsSnapshot.FromLife(life);
		}
		else
		{
			lastVitals = default;
		}
	}

	private void UpdateServiceStatus()
	{
		string reason;
		if (!base.Settings.EnableAutoPot)
		{
			serviceStatus = "Stopped";
			statusDetail = PluginText.T("autopot.reason.enable_to_start", "Enable AutoPot to start monitoring.");
		}
		else if (CanExecute(out reason))
		{
			serviceStatus = "Running";
			statusDetail = PluginText.T("autopot.reason.monitoring", "Monitoring vitals and pressing configured keys.");
		}
		else
		{
			serviceStatus = "Stopped";
			statusDetail = reason;
		}
	}

	private bool CanExecute(out string reason)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
		if ((int)Core.States.GameCurrentState != 4)
		{
			reason = PluginText.F("autopot.reason.game_state", "Game state is {0}, not InGameState.", Core.States.GameCurrentState);
			return false;
		}
		if (!Core.Process.Foreground)
		{
			reason = PluginText.T("autopot.reason.foreground", "Game window is not in the foreground.");
			return false;
		}
		WorldAreaDat areaDetails = Core.States.InGameStateObject.CurrentWorldInstance.AreaDetails;
		if (areaDetails.IsTown)
		{
			reason = PluginText.T("autopot.reason.town", "Player is in town.");
			return false;
		}
		if (!base.Settings.RunInHideout && areaDetails.IsHideout)
		{
			reason = PluginText.T("autopot.reason.hideout", "Player is in hideout (enable 'Run in hideout' to allow).");
			return false;
		}
		Life val = default;
		if (!Core.States.InGameStateObject.CurrentAreaInstance.Player.TryGetComponent<Life>(out val, true))
		{
			reason = PluginText.T("autopot.reason.no_life", "Cannot read player Life component.");
			return false;
		}
		if (val.Health.Current <= 0)
		{
			reason = PluginText.T("autopot.reason.dead", "Player is dead.");
			return false;
		}
		Buffs val2 = default;
		if (Core.States.InGameStateObject.CurrentAreaInstance.Player.TryGetComponent<Buffs>(out val2, true) && val2.StatusEffects.ContainsKey("grace_period"))
		{
			reason = PluginText.T("autopot.reason.grace", "Player has grace period.");
			return false;
		}
		reason = string.Empty;
		return true;
	}

	private string LocalizeServiceStatus(string status)
	{
		if (status == "Running")
		{
			return PluginText.T("autopot.status.running", "Running");
		}
		if (status == "Stopped")
		{
			return PluginText.T("autopot.status.stopped", "Stopped");
		}
		return status;
	}
}
