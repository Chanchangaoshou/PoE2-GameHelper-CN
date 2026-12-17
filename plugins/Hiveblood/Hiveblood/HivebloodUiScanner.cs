using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using GameHelper;
using GameHelper.RemoteObjects.UiElement;

namespace Hiveblood;

internal sealed class HivebloodUiScanner
{
	private const int UiElementChildrenOffset = 16;

	private const int UiElementFlagsOffset = 360;

	private const uint IsVisibleMask = 2048u;

	private const int MaxNodesPerScan = 6000;

	private const int MaxDepth = 22;

	private const int MaxLabelChildrenToMerge = 6;

	private static readonly string[] HivebloodKeywords = new string[5]
	{
		"hiveblood",
		"graftblood",
		"巢裔之血",
		"蜂巢之血",
		"嫁接之血"
	};

	private static readonly Regex TreeTotalPattern = new Regex(
		"(?:hiveblood|graftblood|巢裔之血|蜂巢之血|嫁接之血)\\s*[:：]\\s*([0-9][0-9\\s,.\\u00A0\\u202F\\u2009]*)",
		RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex GainPattern = new Regex(
		"(?:\\+\\s*([0-9][0-9\\s,.\\u00A0\\u202F\\u2009]*)\\s*(?:hiveblood|graftblood|巢裔之血|蜂巢之血|嫁接之血)|(?:hiveblood|graftblood|巢裔之血|蜂巢之血|嫁接之血)\\s*\\+\\s*([0-9][0-9\\s,.\\u00A0\\u202F\\u2009]*))",
		RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex DigitsOnly = new Regex("[^\\d]", RegexOptions.Compiled);

	private readonly Queue<(nint Addr, int Depth)> queue = new Queue<(nint, int)>();

	private readonly HashSet<nint> visited = new HashSet<nint>();

	private readonly List<string> textPartsScratch = new List<string>(7);

	private readonly byte[] ptrBuf = new byte[8];

	private readonly byte[] flagsBuf = new byte[4];

	private readonly byte[] vectorBuf = new byte[16];

	private nint processHandle = IntPtr.Zero;

	private int handlePid;

	private const uint ProcessVmRead = 16u;

	private const uint ProcessQueryInformation = 1024u;

	internal static bool ContainsHivebloodKeyword(string? text)
	{
		if (string.IsNullOrWhiteSpace(text) || text.Length < 4)
		{
			return false;
		}
		foreach (string kw in HivebloodKeywords)
		{
			if (text.Contains(kw, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	internal static void TryExtractFromText(string? item, out long? total, out long? gain)
	{
		total = null;
		gain = null;
		if (!ContainsHivebloodKeyword(item))
		{
			return;
		}
		Match match = TreeTotalPattern.Match(item!);
		if (match.Success && TryParseAmount(match.Groups[1].Value, out long parsedTotal))
		{
			total = parsedTotal;
		}
		Match match2 = GainPattern.Match(item!);
		if (match2.Success)
		{
			string rawGain = match2.Groups[1].Success ? match2.Groups[1].Value : match2.Groups[2].Value;
			if (TryParseAmount(rawGain, out long parsedGain) && parsedGain > 0)
			{
				gain = parsedGain;
			}
		}
	}

	internal bool TryScan(nint gameUiRoot, out long? treeTotal, List<long> gains)
	{
		treeTotal = null;
		gains.Clear();
		if (!EnsureProcess() || gameUiRoot == IntPtr.Zero)
		{
			return false;
		}
		queue.Clear();
		visited.Clear();
		queue.Enqueue((gameUiRoot, 0));
		long maxTotal = -1L;
		int scanned = 0;
		while (queue.Count > 0 && scanned < MaxNodesPerScan)
		{
			var (addr, depth) = queue.Dequeue();
			if (addr == IntPtr.Zero || !visited.Add(addr))
			{
				continue;
			}
			scanned++;
			if (IsUiElementVisible(addr))
			{
				foreach (string item in ReadCandidateTexts(addr))
				{
					TryExtractFromText(item, out long? parsedTotal, out long? parsedGain);
					if (parsedTotal.HasValue && parsedTotal.Value > maxTotal)
					{
						maxTotal = parsedTotal.Value;
					}
					if (parsedGain.HasValue && parsedGain.Value > 0)
					{
						gains.Add(parsedGain.Value);
					}
				}
			}
			if (depth >= MaxDepth || !TryReadStdVector(addr + UiElementChildrenOffset, out nint first, out nint last))
			{
				continue;
			}
			long count = ((long)last - (long)first) / 8;
			if (count <= 0 || count > 500)
			{
				continue;
			}
			for (int i = 0; i < count; i++)
			{
				nint child = ReadPtr(first + i * 8);
				if (child != IntPtr.Zero)
				{
					queue.Enqueue((child, depth + 1));
				}
			}
		}
		if (maxTotal >= 0)
		{
			treeTotal = maxTotal;
		}
		return treeTotal.HasValue || gains.Count > 0;
	}

	internal void ResetProcess()
	{
		if (processHandle != IntPtr.Zero)
		{
			CloseHandle(processHandle);
			processHandle = IntPtr.Zero;
		}
		handlePid = 0;
	}

	private IEnumerable<string> ReadCandidateTexts(nint addr)
	{
		textPartsScratch.Clear();
		string direct = UiElementBase.ReadLabelText(addr);
		if (!string.IsNullOrWhiteSpace(direct))
		{
			yield return direct;
			textPartsScratch.Add(direct);
		}
		if (!TryReadStdVector(addr + UiElementChildrenOffset, out nint first, out nint last))
		{
			yield break;
		}
		long childCount = Math.Min(((long)last - (long)first) / 8, MaxLabelChildrenToMerge);
		for (int i = 0; i < childCount; i++)
		{
			nint child = ReadPtr(first + i * 8);
			if (child != IntPtr.Zero)
			{
				string childText = UiElementBase.ReadLabelText(child);
				if (!string.IsNullOrWhiteSpace(childText))
				{
					yield return childText;
					textPartsScratch.Add(childText);
				}
			}
		}
		if (textPartsScratch.Count > 1)
		{
			yield return string.Concat(textPartsScratch);
		}
	}

	private static bool TryParseAmount(string raw, out long value)
	{
		value = 0L;
		if (string.IsNullOrWhiteSpace(raw))
		{
			return false;
		}
		string digits = DigitsOnly.Replace(raw, string.Empty);
		if (digits.Length > 0 && long.TryParse(digits, out value))
		{
			return value >= 0;
		}
		return false;
	}

	private bool EnsureProcess()
	{
		int pid = (int)Core.Process.Pid;
		if (pid == 0)
		{
			ResetProcess();
			return false;
		}
		if (pid == handlePid && processHandle != IntPtr.Zero)
		{
			return true;
		}
		ResetProcess();
		processHandle = OpenProcess(ProcessVmRead | ProcessQueryInformation, bInheritHandle: false, pid);
		if (processHandle == IntPtr.Zero)
		{
			return false;
		}
		handlePid = pid;
		return true;
	}

	private nint ReadPtr(nint addr)
	{
		if (addr == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		if (!ReadProcessMemory(processHandle, addr, ptrBuf, (uint)ptrBuf.Length, out _))
		{
			return IntPtr.Zero;
		}
		return (nint)BitConverter.ToInt64(ptrBuf, 0);
	}

	private bool IsUiElementVisible(nint addr)
	{
		return TryReadFlags(addr, out uint flags) && (flags & IsVisibleMask) != 0;
	}

	private bool TryReadFlags(nint addr, out uint flags)
	{
		flags = 0u;
		if (addr == IntPtr.Zero)
		{
			return false;
		}
		if (!ReadProcessMemory(processHandle, addr + UiElementFlagsOffset, flagsBuf, (uint)flagsBuf.Length, out _))
		{
			return false;
		}
		flags = BitConverter.ToUInt32(flagsBuf, 0);
		return true;
	}

	private bool TryReadStdVector(nint addr, out nint first, out nint last)
	{
		first = IntPtr.Zero;
		last = IntPtr.Zero;
		if (!ReadProcessMemory(processHandle, addr, vectorBuf, (uint)vectorBuf.Length, out _))
		{
			return false;
		}
		first = (nint)BitConverter.ToInt64(vectorBuf, 0);
		last = (nint)BitConverter.ToInt64(vectorBuf, 8);
		if (first == IntPtr.Zero)
		{
			return false;
		}
		ulong rawFirst = (ulong)first;
		if (rawFirst < 65536 || rawFirst > 140737488355327L)
		{
			return false;
		}
		return (long)last >= (long)first;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadProcessMemory(nint hProcess, nint lpBaseAddress, byte[] lpBuffer, uint dwSize, out int lpNumberOfBytesRead);
}
