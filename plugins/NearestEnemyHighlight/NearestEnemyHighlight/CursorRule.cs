using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using ClickableTransparentOverlay.Win32;
using Newtonsoft.Json;

namespace NearestEnemyHighlight;

public class CursorRule
{
	private readonly Stopwatch spamTimer;

	private readonly Stopwatch sequenceCooldownTimer;

	public bool Enabled { get; set; }

	public string Name { get; set; }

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

	public float SpamDelayMs { get; set; }

	public float DetectionRadiusPixels { get; set; }

	public bool ShowVisualRadius { get; set; }

	[JsonProperty]
	public bool UseKeySequence { get; set; }

	public float SequenceCooldownMs { get; set; }

	public int Priority { get; set; }

	[JsonProperty]
	public KeySequence KeySequence { get; set; }

	[JsonIgnore]
	public bool CanSpamKey => (float)spamTimer.ElapsedMilliseconds >= SpamDelayMs;

	[JsonIgnore]
	public bool CanExecuteSequence => (float)sequenceCooldownTimer.ElapsedMilliseconds >= SequenceCooldownMs;

	[JsonIgnore]
	public float SequenceCooldownRemainingMs => Math.Max(0f, SequenceCooldownMs - (float)sequenceCooldownTimer.ElapsedMilliseconds);

	public CursorRule()
	{
		spamTimer = Stopwatch.StartNew();
		Name = "New Rule";
		Key = (VK)81;
		SpamDelayMs = 100f;
		DetectionRadiusPixels = 150f;
		ShowVisualRadius = false;
		Enabled = false;
		UseKeySequence = false;
		KeySequence = new KeySequence();
		sequenceCooldownTimer = Stopwatch.StartNew();
		SequenceCooldownMs = 0f;
		Priority = 1;
	}

	public CursorRule(CursorRule other)
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		spamTimer = Stopwatch.StartNew();
		Name = other.Name + " Copy";
		Key = other.Key;
		SpamDelayMs = other.SpamDelayMs;
		DetectionRadiusPixels = other.DetectionRadiusPixels;
		ShowVisualRadius = other.ShowVisualRadius;
		Enabled = false;
		UseKeySequence = other.UseKeySequence;
		KeySequence = new KeySequence(other.KeySequence);
		sequenceCooldownTimer = Stopwatch.StartNew();
		SequenceCooldownMs = other.SequenceCooldownMs;
		Priority = other.Priority;
	}

	public void MarkKeyPressed()
	{
		spamTimer.Restart();
	}

	public void MarkSequenceCompleted()
	{
		sequenceCooldownTimer.Restart();
	}

	public static CursorRule CreateDefault()
	{
		return new CursorRule
		{
			Name = "New Rule",
			Key = (VK)81,
			SpamDelayMs = 200f,
			DetectionRadiusPixels = 120f,
			ShowVisualRadius = true,
			Enabled = false,
			UseKeySequence = false,
			KeySequence = new KeySequence(),
			SequenceCooldownMs = 0f,
			Priority = 1
		};
	}
}
