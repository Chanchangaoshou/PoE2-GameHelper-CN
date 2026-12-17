using System;
using System.Media;
using System.Runtime.InteropServices;

namespace RitualHelper;

internal static class AlertSoundPlayer
{
	private const uint MbIconHand = 16u;

	private const uint MbIconQuestion = 32u;

	private const uint MbIconExclamation = 48u;

	private const uint MbIconAsterisk = 64u;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool MessageBeep(uint uType);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool Beep(uint frequency, uint duration);

	public static void Play(int soundType)
	{
		try
		{
			uint uType;
			switch (soundType)
			{
			case 4:
				if (!Beep(880u, 180u))
				{
					Console.Beep(880, 180);
				}
				return;
			case 1:
				uType = 48u;
				break;
			case 2:
				uType = 16u;
				break;
			case 3:
				uType = 32u;
				break;
			default:
				uType = 64u;
				break;
			}
			if (!MessageBeep(uType))
			{
				PlaySystemSoundFallback(soundType);
			}
		}
		catch
		{
			try
			{
				PlaySystemSoundFallback(soundType);
			}
			catch
			{
			}
		}
	}

	private static void PlaySystemSoundFallback(int soundType)
	{
		switch (soundType)
		{
		case 1:
			SystemSounds.Exclamation.Play();
			break;
		case 2:
			SystemSounds.Hand.Play();
			break;
		case 3:
			SystemSounds.Question.Play();
			break;
		case 4:
			Console.Beep(880, 180);
			break;
		default:
			SystemSounds.Asterisk.Play();
			break;
		}
	}
}
