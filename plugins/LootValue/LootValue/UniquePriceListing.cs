using System.Collections.Generic;

namespace LootValue;

internal sealed class UniquePriceListing
{
	public string Name { get; set; } = string.Empty;

	public string Text { get; set; } = string.Empty;

	public string BaseType { get; set; } = string.Empty;

	public double PriceChaos { get; set; }

	public List<string> ExplicitMods { get; set; } = new List<string>();
}
