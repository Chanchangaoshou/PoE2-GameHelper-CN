using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RitualHelper;

internal static class AlertSoundPlayer
{
	public const int SoundAsterisk = 0;
	public const int SoundExclamation = 1;
	public const int SoundHand = 2;
	public const int SoundQuestion = 3;
	public const int SoundBeep = 4;
	public const int SoundCustomWav = 5;

	private const int SampleRate = 44100;
	private const uint SndAsync = 0x0001u;
	private const uint SndNoDefault = 0x0002u;
	private const uint SndMemory = 0x0004u;
	private const uint MbIconHand = 0x00000010u;
	private const uint MbIconExclamation = 0x00000030u;
	private const uint MbIconAsterisk = 0x00000040u;

	private static readonly object Sync = new object();
	private static GCHandle activeHandle;
	private static bool hasActiveHandle;

	public static string LastStatus { get; private set; } = string.Empty;

	public static DateTime LastPlayUtc { get; private set; } = DateTime.MinValue;

	[DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool PlaySoundW(nint pszSound, nint hmod, uint fdwSound);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool MessageBeep(uint uType);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool Beep(uint frequency, uint duration);

	public static void Play(int soundType, float volume = 0.85f, string? customWavPath = null)
	{
		float clampedVol = Math.Clamp(volume, 0.05f, 1.0f);
		int volPct = (int)Math.Round(clampedVol * 100f);

		try
		{
			byte[]? wavBytes = null;
			string sourceLabel = string.Empty;

			if (soundType == SoundCustomWav)
			{
				if (TryLoadCustomWav(customWavPath, clampedVol, out byte[] customBytes, out string customError))
				{
					wavBytes = customBytes;
					sourceLabel = $"WAV ({Path.GetFileName(customWavPath)}, {volPct}%)";
				}
				else
				{
					wavBytes = BuildPresetWav(SoundExclamation, clampedVol);
					sourceLabel = $"{customError} -> fallback #1 ({volPct}%)";
				}
			}
			else
			{
				int normalizedPreset = NormalizePreset(soundType);
				wavBytes = BuildPresetWav(normalizedPreset, clampedVol);
				sourceLabel = $"PCM #{normalizedPreset} ({volPct}%)";
			}

			if (PlayMemoryWav(wavBytes, out int win32Err))
			{
				LastStatus = "OK: " + sourceLabel;
				LastPlayUtc = DateTime.UtcNow;
				return;
			}

			LastStatus = $"PlaySoundW err={win32Err}, fallback";
			LastPlayUtc = DateTime.UtcNow;
			PlayFallbackAsync(soundType);
		}
		catch (Exception ex)
		{
			LastStatus = "Err: " + ex.Message;
			LastPlayUtc = DateTime.UtcNow;
			PlayFallbackAsync(soundType);
		}
	}

	public static void Stop()
	{
		lock (Sync)
		{
			try
			{
				PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0u);
			}
			catch
			{
			}
			ReleaseActiveHandleUnlocked();
		}
	}

	private static bool PlayMemoryWav(byte[] wavBytes, out int win32Error)
	{
		win32Error = 0;
		if (wavBytes == null || wavBytes.Length < 44)
		{
			win32Error = -1;
			return false;
		}

		lock (Sync)
		{
			PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0u);
			ReleaseActiveHandleUnlocked();

			GCHandle handle = GCHandle.Alloc(wavBytes, GCHandleType.Pinned);
			bool ok = PlaySoundW(handle.AddrOfPinnedObject(), IntPtr.Zero, SndMemory | SndAsync | SndNoDefault);
			if (!ok)
			{
				win32Error = Marshal.GetLastWin32Error();
				handle.Free();
				return false;
			}

			activeHandle = handle;
			hasActiveHandle = true;
			return true;
		}
	}

	private static void ReleaseActiveHandleUnlocked()
	{
		if (hasActiveHandle)
		{
			hasActiveHandle = false;
			try
			{
				activeHandle.Free();
			}
			catch
			{
			}
		}
	}

	private static void PlayFallbackAsync(int soundType)
	{
		ThreadPool.QueueUserWorkItem(_ =>
		{
			try
			{
				if (soundType == SoundBeep)
				{
					Beep(1046u, 140u);
					return;
				}
				uint uType = soundType switch
				{
					SoundExclamation => MbIconExclamation,
					SoundHand => MbIconHand,
					_ => MbIconAsterisk,
				};
				if (!MessageBeep(uType))
				{
					Beep(880u, 160u);
				}
			}
			catch
			{
			}
		});
	}

	private static int NormalizePreset(int soundType)
	{
		return (soundType >= SoundAsterisk && soundType <= SoundBeep) ? soundType : SoundAsterisk;
	}

	private static bool TryLoadCustomWav(string? path, float volume, out byte[] wavBytes, out string error)
	{
		wavBytes = Array.Empty<byte>();
		error = string.Empty;
		if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
		{
			error = "alert.wav missing";
			return false;
		}

		try
		{
			FileInfo info = new FileInfo(path);
			if (info.Length < 44 || info.Length > 10 * 1024 * 1024)
			{
				error = "WAV size invalid";
				return false;
			}

			byte[] raw = File.ReadAllBytes(path);
			if (raw.Length < 44 ||
				raw[0] != (byte)'R' || raw[1] != (byte)'I' || raw[2] != (byte)'F' || raw[3] != (byte)'F' ||
				raw[8] != (byte)'W' || raw[9] != (byte)'A' || raw[10] != (byte)'V' || raw[11] != (byte)'E')
			{
				error = "Not a RIFF/WAVE file";
				return false;
			}

			if (volume < 0.99f)
			{
				TryScalePcm16WavInPlace(raw, volume);
			}
			wavBytes = raw;
			return true;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name;
			return false;
		}
	}

	private static void TryScalePcm16WavInPlace(byte[] wav, float volume)
	{
		if (wav.Length < 44)
		{
			return;
		}
		short audioFormat = 0;
		short bitsPerSample = 0;
		int dataOffset = -1;
		int dataSize = 0;

		int pos = 12;
		while (pos + 8 <= wav.Length)
		{
			int chunkSize = BitConverter.ToInt32(wav, pos + 4);
			if (chunkSize < 0 || pos + 8 + chunkSize > wav.Length)
			{
				break;
			}
			if (wav[pos] == (byte)'f' && wav[pos + 1] == (byte)'m' && wav[pos + 2] == (byte)'t' && wav[pos + 3] == (byte)' ' && chunkSize >= 16)
			{
				audioFormat = BitConverter.ToInt16(wav, pos + 8);
				bitsPerSample = BitConverter.ToInt16(wav, pos + 22);
			}
			else if (wav[pos] == (byte)'d' && wav[pos + 1] == (byte)'a' && wav[pos + 2] == (byte)'t' && wav[pos + 3] == (byte)'a')
			{
				dataOffset = pos + 8;
				dataSize = chunkSize;
				break;
			}
			pos += 8 + chunkSize + (chunkSize & 1);
		}

		if (audioFormat != 1 || bitsPerSample != 16 || dataOffset < 0 || dataSize < 2)
		{
			return;
		}

		int end = Math.Min(wav.Length, dataOffset + dataSize) - 1;
		for (int i = dataOffset; i < end; i += 2)
		{
			short sample = BitConverter.ToInt16(wav, i);
			short scaled = (short)Math.Clamp(Math.Round(sample * volume), short.MinValue, short.MaxValue);
			wav[i] = (byte)(scaled & 0xFF);
			wav[i + 1] = (byte)((scaled >> 8) & 0xFF);
		}
	}

	private readonly struct ToneNote(double freqHz, double startSec, double durationSec, double gain, double harmonic2 = 0.25, double decay = 6.5)
	{
		public double FreqHz { get; } = freqHz;
		public double StartSec { get; } = startSec;
		public double DurationSec { get; } = durationSec;
		public double Gain { get; } = gain;
		public double Harmonic2 { get; } = harmonic2;
		public double Decay { get; } = decay;
	}

	internal static byte[] BuildPresetWav(int soundType, float volume)
	{
		ToneNote[] notes;
		double totalSec;

		switch (NormalizePreset(soundType))
		{
			case SoundExclamation:
				// Bright loot-drop triad chime (A5 -> C#6 -> E6)
				totalSec = 0.44;
				notes = new ToneNote[]
				{
					new ToneNote(880.00, 0.00, 0.22, 0.72, 0.28, 7.5),
					new ToneNote(1108.73, 0.09, 0.24, 0.78, 0.25, 7.0),
					new ToneNote(1318.51, 0.18, 0.26, 0.85, 0.22, 6.0)
				};
				break;

			case SoundHand:
				// Deep attention gong chord (E5 -> C5 + C4 warmth)
				totalSec = 0.42;
				notes = new ToneNote[]
				{
					new ToneNote(659.25, 0.00, 0.20, 0.75, 0.35, 6.0),
					new ToneNote(523.25, 0.13, 0.29, 0.85, 0.35, 5.5),
					new ToneNote(261.63, 0.13, 0.29, 0.35, 0.15, 5.0)
				};
				break;

			case SoundQuestion:
				// Rising double bell (G5 -> D6)
				totalSec = 0.36;
				notes = new ToneNote[]
				{
					new ToneNote(783.99, 0.00, 0.18, 0.76, 0.26, 8.0),
					new ToneNote(1174.66, 0.11, 0.25, 0.86, 0.22, 6.5)
				};
				break;

			case SoundBeep:
				// Crisp non-blocking dual electronic beep (1046.5 Hz x 2)
				totalSec = 0.32;
				notes = new ToneNote[]
				{
					new ToneNote(1046.50, 0.00, 0.11, 0.82, 0.15, 3.0),
					new ToneNote(1046.50, 0.16, 0.13, 0.86, 0.15, 3.0)
				};
				break;

			default:
				// SoundAsterisk: clean crystal two-note ding (C6 -> E6)
				totalSec = 0.34;
				notes = new ToneNote[]
				{
					new ToneNote(1046.50, 0.00, 0.18, 0.76, 0.24, 7.5),
					new ToneNote(1318.51, 0.09, 0.25, 0.84, 0.20, 6.5)
				};
				break;
		}

		int sampleCount = (int)Math.Ceiling(SampleRate * totalSec);
		int dataBytes = sampleCount * 2;
		using MemoryStream ms = new MemoryStream(44 + dataBytes);
		using BinaryWriter bw = new BinaryWriter(ms);

		bw.Write(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
		bw.Write(36 + dataBytes);
		bw.Write(new byte[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
		bw.Write(new byte[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
		bw.Write(16);
		bw.Write((short)1); // PCM
		bw.Write((short)1); // Mono
		bw.Write(SampleRate);
		bw.Write(SampleRate * 2);
		bw.Write((short)2);
		bw.Write((short)16);
		bw.Write(new byte[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
		bw.Write(dataBytes);

		double master = Math.Clamp(volume, 0.05f, 1.0f) * 0.88;
		for (int i = 0; i < sampleCount; i++)
		{
			double t = (double)i / SampleRate;
			double mixed = 0.0;
			for (int n = 0; n < notes.Length; n++)
			{
				ToneNote note = notes[n];
				double dt = t - note.StartSec;
				if (dt < 0.0 || dt > note.DurationSec)
				{
					continue;
				}
				double attack = Math.Min(1.0, dt / 0.006);
				double release = Math.Min(1.0, (note.DurationSec - dt) / 0.015);
				double env = attack * release * Math.Exp(-dt * note.Decay);
				double phase = 2.0 * Math.PI * note.FreqHz * dt;
				double wave = Math.Sin(phase) + note.Harmonic2 * Math.Sin(phase * 2.0);
				mixed += wave * env * note.Gain;
			}

			double clamped = Math.Tanh(mixed * master);
			short pcm = (short)Math.Clamp(Math.Round(clamped * 32000.0), short.MinValue, short.MaxValue);
			bw.Write(pcm);
		}

		return ms.ToArray();
	}
}
