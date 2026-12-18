using System;
using System.Runtime.InteropServices;
using GameHelper;
using GameHelper.Settings;

namespace NearestEnemyHighlight;

public static class MouseCompatibilityHelper
{
	public struct POINT(int x, int y)
	{
		public int X = x;

		public int Y = y;
	}

	public static bool SnapCursorTo(int x, int y)
	{
		try
		{
			State gHSettings = Core.GHSettings;
			if (gHSettings != null && gHSettings.EnableControllerMode)
			{
				return false;
			}
			GameProcess process = Core.Process;
			if (process != null && process.Pid == 0)
			{
				return false;
			}
			return SetCursorPos(x, y);
		}
		catch (Exception ex)
		{
			Console.WriteLine("MouseCompatibilityHelper: Error moving cursor: " + ex.Message);
			return false;
		}
	}

	public static POINT GetCursorPosition()
	{
		try
		{
			POINT lpPoint = default;
			GetCursorPos(out lpPoint);
			return lpPoint;
		}
		catch (Exception ex)
		{
			Console.WriteLine("MouseCompatibilityHelper: Error getting cursor position: " + ex.Message);
			return default;
		}
	}

	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT lpPoint);
}
