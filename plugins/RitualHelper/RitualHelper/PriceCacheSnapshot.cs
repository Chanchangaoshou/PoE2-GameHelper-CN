using System;
using System.Collections.Generic;

namespace RitualHelper;

internal sealed class PriceCacheSnapshot
{
	public int CacheVersion { get; set; }

	public int PriceSource { get; set; }

	public int ActiveSource { get; set; }

	public string League { get; set; } = string.Empty;

	public DateTime LastFetchUtc { get; set; }

	public double ChaosPerDivine { get; set; }

	public double ChaosPerExalted { get; set; }

	public Dictionary<string, double> FlatPricesChaos { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, List<UniquePriceListing>> UniqueListings { get; set; } = new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> MetadataPathToItemName { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> PathBasenameToItemName { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
