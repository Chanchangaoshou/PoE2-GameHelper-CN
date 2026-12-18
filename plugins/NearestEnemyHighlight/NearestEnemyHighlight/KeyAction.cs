using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ClickableTransparentOverlay.Win32;
using GameHelper.Utils;
using Newtonsoft.Json;

namespace NearestEnemyHighlight;

public class KeyAction
{
	private struct INPUT
	{
		public int type;

		public InputUnion u;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct InputUnion
	{
		[FieldOffset(0)]
		public MOUSEINPUT mi;

		[FieldOffset(0)]
		public KEYBDINPUT ki;
	}

	private struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public uint mouseData;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private const int INPUT_KEYBOARD = 1;

	private const int KEYEVENTF_KEYDOWN = 0;

	private const int KEYEVENTF_KEYUP = 2;

	[JsonProperty]
	public VK Key
	{
		[CompilerGenerated]
		get
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			return field;
		}
		[CompilerGenerated]
		set
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			field = value;
		}
	}

	[JsonProperty]
	public int DelayMs { get; set; }

	[JsonProperty]
	public bool UseCtrl { get; set; }

	[JsonProperty]
	public bool UseAlt { get; set; }

	[JsonProperty]
	public bool UseShift { get; set; }

	[JsonProperty]
	public bool UseWin { get; set; }

	[DllImport("user32.dll")]
	private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

	public KeyAction()
	{
		Key = (VK)49;
		DelayMs = 0;
		UseCtrl = false;
		UseAlt = false;
		UseShift = false;
		UseWin = false;
	}

	public KeyAction(VK key, int delayMs = 0, bool useCtrl = false, bool useAlt = false, bool useShift = false, bool useWin = false)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		Key = key;
		DelayMs = delayMs;
		UseCtrl = useCtrl;
		UseAlt = useAlt;
		UseShift = useShift;
		UseWin = useWin;
	}

	public KeyAction(KeyAction other)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		Key = other.Key;
		DelayMs = other.DelayMs;
		UseCtrl = other.UseCtrl;
		UseAlt = other.UseAlt;
		UseShift = other.UseShift;
		UseWin = other.UseWin;
	}

	public string GetDisplayString()
	{
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		List<string> list = new List<string>();
		if (UseCtrl)
		{
			list.Add("CTRL");
		}
		if (UseAlt)
		{
			list.Add("ALT");
		}
		if (UseShift)
		{
			list.Add("SHIFT");
		}
		if (UseWin)
		{
			list.Add("WIN");
		}
		string text = ((object)Key/*cast due to constrained. prefix*/).ToString().Replace("KEY_", "");
		if (list.Count > 0)
		{
			return string.Join("+", list) + "+" + text;
		}
		return text;
	}

	public bool Execute()
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (!UseCtrl && !UseAlt && !UseShift && !UseWin)
			{
				return MiscHelper.KeyUp(Key);
			}
			List<INPUT> list = new List<INPUT>();
			if (UseCtrl)
			{
				list.Add(CreateKeyInput((VK)162, 0u));
			}
			if (UseAlt)
			{
				list.Add(CreateKeyInput((VK)164, 0u));
			}
			if (UseShift)
			{
				list.Add(CreateKeyInput((VK)160, 0u));
			}
			if (UseWin)
			{
				list.Add(CreateKeyInput((VK)91, 0u));
			}
			list.Add(CreateKeyInput(Key, 0u));
			list.Add(CreateKeyInput(Key, 2u));
			if (UseWin)
			{
				list.Add(CreateKeyInput((VK)91, 2u));
			}
			if (UseShift)
			{
				list.Add(CreateKeyInput((VK)160, 2u));
			}
			if (UseAlt)
			{
				list.Add(CreateKeyInput((VK)164, 2u));
			}
			if (UseCtrl)
			{
				list.Add(CreateKeyInput((VK)162, 2u));
			}
			return SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT))) == list.Count;
		}
		catch (Exception)
		{
			try
			{
				if (UseCtrl)
				{
					SendSingleKey((VK)162, 2u);
				}
				if (UseAlt)
				{
					SendSingleKey((VK)164, 2u);
				}
				if (UseShift)
				{
					SendSingleKey((VK)160, 2u);
				}
				if (UseWin)
				{
					SendSingleKey((VK)91, 2u);
				}
			}
			catch
			{
			}
			return false;
		}
	}

	private static INPUT CreateKeyInput(VK key, uint flags)
	{
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		return new INPUT
		{
			type = 1,
			u = new InputUnion
			{
				ki = new KEYBDINPUT
				{
					wVk = (ushort)key,
					wScan = 0,
					dwFlags = flags,
					time = 0u,
					dwExtraInfo = IntPtr.Zero
				}
			}
		};
	}

	private static void SendSingleKey(VK key, uint flags)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		INPUT[] pInputs = new INPUT[1] { CreateKeyInput(key, flags) };
		SendInput(1u, pInputs, Marshal.SizeOf(typeof(INPUT)));
	}
}
