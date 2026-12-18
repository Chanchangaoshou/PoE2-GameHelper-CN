using System.Collections.Generic;
using GameHelper.Plugin;

namespace NearestEnemyHighlight;

public class NearestEnemySettings : IPSettings
{
	public bool Enable { get; set; } = true;

	public float MaxSearchDistance { get; set; } = 100f;

	public float CircleRadius { get; set; } = 30f;

	public float CircleThickness { get; set; } = 2f;

	public byte CircleColorR { get; set; } = byte.MaxValue;

	public byte CircleColorG { get; set; }

	public byte CircleColorB { get; set; }

	public byte CircleColorA { get; set; } = 200;

	public bool ShowDebugInfo { get; set; }

	public bool PauseDuringUI { get; set; } = true;

	public bool EnableLineOfSight { get; set; } = true;

	public float LineOfSightTolerance { get; set; } = 2f;

	public bool ShowLineOfSightDebug { get; set; }

	public float NormalMonsterWeight { get; set; } = 50f;

	public float MagicMonsterWeight { get; set; } = 50f;

	public float RareMonsterWeight { get; set; } = 50f;

	public float UniqueMonsterWeight { get; set; } = 50f;

	public Dictionary<string, Profile> Profiles { get; set; }

	public string CurrentProfile { get; set; }

	public NearestEnemySettings()
	{
		Profiles = new Dictionary<string, Profile>();
		CurrentProfile = string.Empty;
	}
}
