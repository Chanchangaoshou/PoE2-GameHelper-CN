using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Autopot;

internal static class InputDeviceStatus
{
	private struct XINPUT_STATE
	{
		public uint dwPacketNumber;

		public XINPUT_GAMEPAD Gamepad;
	}

	private struct XINPUT_GAMEPAD
	{
		public ushort wButtons;

		public byte bLeftTrigger;

		public byte bRightTrigger;

		public short sThumbLX;

		public short sThumbLY;

		public short sThumbRX;

		public short sThumbRY;
	}

	private const string ViGEmServiceName = "ViGEmBus";

	private const string ViGEmDownloadUrl = "https://github.com/ViGEm/ViGEmBus/releases";

	public static string ViGEmDownloadLink => "https://github.com/ViGEm/ViGEmBus/releases";

	public static bool IsViGEmBusInstalled()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\ViGEmBus");
			return registryKey != null;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsControllerConnected()
	{
		XINPUT_STATE pState = default;
		return XInputGetState(0, ref pState) == 0;
	}

	[DllImport("xinput1_4.dll")]
	private static extern int XInputGetState(int dwUserIndex, ref XINPUT_STATE pState);
}
