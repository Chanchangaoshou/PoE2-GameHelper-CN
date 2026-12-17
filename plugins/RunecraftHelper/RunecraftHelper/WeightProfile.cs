using System;
using System.Collections.Generic;

namespace RunecraftHelper;

public sealed class WeightProfile
{
	public string Name = "Default";

	public Dictionary<string, float> Weights = new Dictionary<string, float>(StringComparer.Ordinal);
}
