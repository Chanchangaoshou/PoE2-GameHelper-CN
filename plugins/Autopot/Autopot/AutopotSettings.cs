using ClickableTransparentOverlay.Win32;
using GameHelper.Plugin;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace Autopot;

public sealed class AutopotSettings : IPSettings
{
	public bool EnableAutoPot;

	public LogicMode LogicMode;

	public int HpThresholdPercent = 80;

	public int MpThresholdPercent = 50;

	public bool HpDisconnectEnabled;

	public int HpDisconnectPercent = 10;

	public bool EsDisconnectEnabled;

	public int EsDisconnectPercent = 10;

	public bool MpDisconnectEnabled;

	public int MpDisconnectPercent = 10;

	public int SafetyLogoutCooldownSeconds = 120;

	public bool SafetyLogoutRequireRecovery = true;

	public bool Key1Enabled = true;

	public VK Key1 = (VK)49;

	public bool Key2Enabled = true;

	public VK Key2 = (VK)50;

	public int Key1DelayMs = 2000;

	public int Key2DelayMs = 2000;

	public bool ShowVitalsOverlay;

	public bool RunInHideout;

	public bool BypassControllerMode;

	public Xbox360Button ControllerKey1Button = Xbox360Button.Left;

	public Xbox360Button ControllerKey2Button = Xbox360Button.Right;

	public AutopotSettings()
	{
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
	}
}
