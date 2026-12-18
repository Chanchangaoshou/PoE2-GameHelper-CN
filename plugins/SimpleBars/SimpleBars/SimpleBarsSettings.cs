using System.Collections.Generic;
using System.Numerics;
using GameHelper.Plugin;

namespace SimpleBars;

public sealed class SimpleBarsSettings : IPSettings
{
	public bool UseGradientBarsGlobal;

	public bool DrawInTown = true;

	public bool DrawInHideout = true;

	public bool DrawWhenGameInBackground;

	public int[] CullingStrikeRangePerRarity = new int[4] { 30, 20, 10, 5 };

	public bool InterpolatePosition = true;

	public int InterpolationRate = 400;

	public Dictionary<string, Config> Monster = new Dictionary<string, Config>
	{
		{
			"white",
			new Config(new Vector4(0.5f, 0f, 0f, 1f))
		},
		{
			"magic",
			new Config(new Vector4(0f, 0.5f, 1f, 1f), 10f)
		},
		{
			"rare",
			new Config(new Vector4(1f, 1f, 0f, 1f), 9, showText: true, 16f)
		},
		{
			"unique",
			new Config(new Vector4(1f, 0.5f, 0f, 1f), 9, showText: true, 16f)
		},
		{
			"friendly",
			new Config(new Vector4(0f, 1f, 0f, 1f))
			{
				Scale = new Vector2(64f, 8f),
				HalfOfScale = new Vector2(32f, 4f)
			}
		}
	};

	public Dictionary<int, Config> POIMonster = new Dictionary<int, Config> { 
	{
		-1,
		new Config(new Vector4(0.5f, 0.5f, 0.5f, 0.5f))
	} };

	public Dictionary<string, Config> Player = new Dictionary<string, Config>
	{
		{
			"self",
			new Config(new Vector4(1f, 0f, 0f, 1f))
			{
				ShowManaBar = true,
				UseIndividualBarScale = true,
				HealthScale = new Vector2(128f, 6f),
				ESScale = new Vector2(128f, 4f),
				ManaScale = new Vector2(128f, 4f)
			}
		},
		{
			"leader",
			new Config(new Vector4(1f, 0f, 1f, 1f))
		},
		{
			"member",
			new Config(new Vector4(1f, 0f, 0f, 1f))
		}
	};
}
