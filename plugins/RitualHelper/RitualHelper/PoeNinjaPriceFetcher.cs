using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RitualHelper;

public static class PoeNinjaPriceFetcher
{
	private readonly struct RatePair(double divChaos, double exChaos)
	{
		public double DivChaos { get; } = divChaos;

		public double ExChaos { get; } = exChaos;
	}

	private sealed class FetchAccumulator
	{
		public object Sync { get; } = new object();

		public Dictionary<string, double> Flat { get; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, List<UniquePriceListing>> Uniques { get; } = new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, string> MetadataNames { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, string> ArtNames { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public int SuccessfulRequests;

		public int FailedRequests;

		public string LastError = string.Empty;
	}

	public const int SourcePoeNinja = 0;

	public const int SourcePoe2Scout = 1;

	private const int CacheSchemaVersion = 3;

	private const int MaxConcurrentRequests = 6;

	private static readonly string[] ScoutCurrencyCategories = new string[17]
	{
		"currency", "ritual", "runes", "idol", "essences", "fragments", "abyss", "breach", "delirium", "expedition",
		"incursion", "ultimatum", "vaal", "vaultkeys", "verisium", "uncutgems", "lineagesupportgems"
	};

	private static readonly string[] ScoutUniqueCategories = new string[7] { "weapon", "armour", "accessory", "flask", "jewel", "map", "sanctum" };

	private static readonly string[] NinjaExchangeTypes = new string[13]
	{
		"Currency", "Ritual", "Runes", "Idols", "Essences", "Fragments", "Abyss", "Breach", "Delirium", "Expedition",
		"Ultimatum", "UncutGems", "LineageSupportGems"
	};

	private static readonly string[] NinjaStashTypes = new string[6] { "UniqueArmours", "UniqueAccessories", "UniqueCharms", "UniqueWeapons", "UniqueJewels", "UniqueFlasks" };

	private static readonly HashSet<string> GenericLookupNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Charm", "Ring", "Belt", "Wand", "Staff", "Bow", "Spear", "Gloves", "Boots", "Helmet",
		"Shield", "Quiver", "Amulet", "Focus", "Body Armour", "Quarterstaff", "Sceptre", "Mace", "Map", "Idol",
		"Omen", "Gem", "Flask", "Currency", "Rune", "Jewel", "Crossbow", "Axe", "Sword", "Dagger",
		"Claw", "Flail", "Trap", "Waystone", "Tablet", "Socketable", "Soul Core", "Distilled Emotion",
		"Strength Body Armour", "Strength Gloves", "Uncut Reservation Gem", "Uncut Skill Gem", "Uncut Support Gem", "Uncut Spirit Gem"
	};

	private static readonly Dictionary<string, string> DefaultPathBasenames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["goldenuniquecharm"] = "Rite of Passage",
		["silveruniquecharm"] = "The Fall of the Axe",
		["stoneuniquecharm"] = "For Utopia",
		["thawinguniquecharm"] = "Nascent Hope",
		["dousinguniquecharm"] = "Beira's Anguish",
		["topazuniquecharm"] = "Valako's Roar",
		["staunchinguniquecharm"] = "Sanguis Heroum",
		["groundinguniquecharm"] = "The Black Cat",
		["rubyuniquecharm"] = "Ngamahu's Chosen",
		["chaosuniquecharm"] = "Forsaken Bangle",
		["antidoteuniquecharm"] = "Arakaali's Gift",
		["sapphireuniquecharm"] = "Breath of the Mountains",
		["currencyaddmodtorare"] = "Exalted Orb",
		["currencyaddmodtorare2"] = "Greater Exalted Orb",
		["currencyaddmodtorare3"] = "Perfect Exalted Orb",
		["currencyrerollrare"] = "Chaos Orb",
		["currencyrerollrare2"] = "Greater Chaos Orb",
		["currencyrerollrare3"] = "Perfect Chaos Orb",
		["currencymodvalues"] = "Divine Orb",
		["currencyduplicate"] = "Mirror of Kalandra",
		["currencycorrupt"] = "Vaal Orb",
		["currencyupgradeitorare"] = "Orb of Alchemy",
		["currencyupgradetorare"] = "Orb of Alchemy",
		["currencyupgradetounique"] = "Orb of Chance",
		["currencyremoveamod"] = "Orb of Annulment",
		["currencyupgradetoreroll"] = "Regal Orb"
	};

	private static readonly HttpClient Http = CreateHttpClient();

	private static readonly object Gate = new object();

	private static Dictionary<string, double> flatPricesChaos = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, List<UniquePriceListing>> uniqueListingsByName = new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, string> metadataPathToItemName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, string> pathBasenameToItemName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static bool isFetching;

	private static string pluginDir = string.Empty;

	private static string cacheFilePath = string.Empty;

	private static DateTime lastFetchTime = DateTime.MinValue;

	private static int configuredSource = SourcePoe2Scout;

	private static int activeSource = SourcePoe2Scout;

	private static string configuredLeague = "Conquerors of Wraeclast";

	private static int configuredRefreshMinutes = 5;

	private static double chaosPerDivine = 25.0;

	private static double chaosPerExalted = 0.125;

	private static string lastError = string.Empty;

	public static double DivineToExaltedRate { get; private set; } = 200.0;

	public static int LoadedItemCount { get; private set; }

	public static int MetadataIndexCount { get; private set; }

	public static int ActiveSource => activeSource;

	public static DateTime LastFetchUtc => lastFetchTime;

	public static bool IsFetching => isFetching;

	public static string LastError => lastError;

	private static HttpClient CreateHttpClient()
	{
		return new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(30L),
			DefaultRequestHeaders = { { "User-Agent", "RitualHelper-GameHelper-Plugin" } }
		};
	}

	public static void Configure(int priceSource, string league, int refreshIntervalMinutes)
	{
		configuredSource = (priceSource == SourcePoeNinja) ? SourcePoeNinja : SourcePoe2Scout;
		configuredLeague = (string.IsNullOrWhiteSpace(league) ? "Conquerors of Wraeclast" : league.Trim());
		configuredRefreshMinutes = Math.Max(1, refreshIntervalMinutes);
	}

	public static void Initialize(string pluginDirectory)
	{
		pluginDir = pluginDirectory;
		cacheFilePath = Path.Combine(pluginDirectory, "price_cache.json");
		if (TryLoadCacheFromDisk())
		{
			if (NeedsIndexRebuild() || DateTime.UtcNow - lastFetchTime >= TimeSpan.FromMinutes(configuredRefreshMinutes))
			{
				StartFetch();
			}
		}
		else
		{
			StartFetch();
		}
	}

	public static void RefreshIfNeeded()
	{
		if (!isFetching && !string.IsNullOrEmpty(pluginDir) && DateTime.UtcNow - lastFetchTime >= TimeSpan.FromMinutes(configuredRefreshMinutes))
		{
			StartFetch();
		}
	}

	public static void ForceRefresh(string pluginDirectory, bool ignoreCooldown = false)
	{
		if (!isFetching && (ignoreCooldown || DateTime.UtcNow - lastFetchTime >= TimeSpan.FromSeconds(15L)))
		{
			pluginDir = pluginDirectory;
			cacheFilePath = Path.Combine(pluginDirectory, "price_cache.json");
			StartFetch();
		}
	}

	public static bool TryResolveMetadataName(string? fullOrBasename, out string displayName)
	{
		lock (Gate)
		{
			return TryResolveMetadataNameUnlocked(fullOrBasename, out displayName);
		}
	}

	private static bool TryResolveMetadataNameUnlocked(string? fullOrBasename, out string displayName)
	{
		displayName = string.Empty;
		if (string.IsNullOrWhiteSpace(fullOrBasename))
		{
			return false;
		}
		string fullKey = NormalizePathKey(fullOrBasename);
		if (fullKey.Length > 0 && metadataPathToItemName.TryGetValue(fullKey, out string value) && !string.IsNullOrWhiteSpace(value))
		{
			displayName = value;
			return true;
		}
		string baseSegment = ExtractPathBasename(fullOrBasename);
		string baseKey = NormalizeKey(baseSegment);
		if (baseKey.Length > 0)
		{
			if (metadataPathToItemName.TryGetValue(baseKey, out string value2) && !string.IsNullOrWhiteSpace(value2))
			{
				displayName = value2;
				return true;
			}
			if (DefaultPathBasenames.TryGetValue(baseKey, out string value3) && !string.IsNullOrWhiteSpace(value3))
			{
				displayName = value3;
				return true;
			}
		}
		return false;
	}

	public static bool TryResolveDisplayName(string internalPathBasename, out string displayName)
	{
		lock (Gate)
		{
			return TryResolveDisplayNameCore(internalPathBasename, out displayName);
		}
	}

	private static bool TryResolveDisplayNameCore(string? internalPathBasename, out string displayName)
	{
		if (TryResolveMetadataNameUnlocked(internalPathBasename, out displayName))
		{
			return true;
		}
		displayName = string.Empty;
		if (string.IsNullOrWhiteSpace(internalPathBasename))
		{
			return false;
		}
		string key = NormalizeKey(internalPathBasename);
		if (key.Length > 0 && pathBasenameToItemName.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value))
		{
			displayName = value;
			return true;
		}
		return false;
	}

	public static bool ContainsAsciiLetters(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsGenericLookupName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return true;
		}
		string text = name.Trim();
		if (text.Length < 4 || !ContainsAsciiLetters(text))
		{
			return true;
		}
		if (GenericLookupNames.Contains(text))
		{
			return true;
		}
		if (text.StartsWith("Item ", StringComparison.Ordinal))
		{
			return true;
		}
		return false;
	}

	public static bool HasPriceDataForName(string? name)
	{
		lock (Gate)
		{
			return HasPriceDataForNameUnlocked(name);
		}
	}

	private static bool HasPriceDataForNameUnlocked(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		string key = NormalizeKey(name);
		if (key.Length == 0)
		{
			return false;
		}
		if (flatPricesChaos.ContainsKey(key) || uniqueListingsByName.ContainsKey(key))
		{
			return true;
		}
		string pathKey = NormalizePathKey(name);
		return pathKey.Length > 0 && pathKey != key && flatPricesChaos.ContainsKey(pathKey);
	}

	public static double GetDivineValue(PoeNinjaPrice price)
	{
		if (price == null)
		{
			return 0.0;
		}
		double divRate = GetChaosPerDivine();
		if (divRate <= 0.0)
		{
			return 0.0;
		}
		return price.PriceChaos / divRate;
	}

	public static List<(string Name, double PriceChaos, bool Unique)> GetKnownItems()
	{
		lock (Gate)
		{
			Dictionary<string, double> uniqueByName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, string> uniqueNormToDisplay = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (KeyValuePair<string, List<UniquePriceListing>> kv in uniqueListingsByName)
			{
				if (kv.Value == null || kv.Value.Count == 0)
				{
					continue;
				}
				string displayName = kv.Value[0].Name?.Trim() ?? string.Empty;
				if (string.IsNullOrWhiteSpace(displayName) || IsGenericLookupName(displayName))
				{
					continue;
				}
				double median = GetMedianListingPrice(kv.Value);
				if (median <= 0.0)
				{
					continue;
				}
				if (!uniqueByName.TryGetValue(displayName, out double old) || old < median)
				{
					uniqueByName[displayName] = median;
				}
				string normDisplay = NormalizeKey(displayName);
				if (normDisplay.Length > 0 && !uniqueNormToDisplay.ContainsKey(normDisplay))
				{
					uniqueNormToDisplay[normDisplay] = displayName;
				}
			}

			// Promote Runemastered / Runeforged unique entries from flatPricesChaos into the unique catalog too.
			Dictionary<string, double> nonUniqueByName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			foreach (KeyValuePair<string, double> kv in flatPricesChaos)
			{
				if (kv.Value <= 0.0 || !double.IsFinite(kv.Value))
				{
					continue;
				}
				string rawKey = kv.Key;
				if (rawKey.Contains('/', StringComparison.Ordinal))
				{
					if (metadataPathToItemName.TryGetValue(rawKey, out string metaShown) && !string.IsNullOrWhiteSpace(metaShown))
					{
						if (!uniqueByName.ContainsKey(metaShown) && (!nonUniqueByName.TryGetValue(metaShown, out double prev) || prev < kv.Value))
						{
							nonUniqueByName[metaShown] = kv.Value;
						}
					}
					continue;
				}

				string resolved = string.Empty;
				bool isRunicUnique = false;
				if (pathBasenameToItemName.TryGetValue(rawKey, out string artShown) && !string.IsNullOrWhiteSpace(artShown))
				{
					resolved = artShown.Trim();
					if (resolved.EndsWith(" Runemastered", StringComparison.OrdinalIgnoreCase) || resolved.EndsWith(" Runeforged", StringComparison.OrdinalIgnoreCase))
					{
						isRunicUnique = true;
					}
				}
				else if (metadataPathToItemName.TryGetValue(rawKey, out string metaShown2) && !string.IsNullOrWhiteSpace(metaShown2))
				{
					resolved = metaShown2.Trim();
				}
				else if (rawKey.EndsWith("runemastered", StringComparison.OrdinalIgnoreCase) && rawKey.Length > "runemastered".Length)
				{
					string baseNorm = rawKey.Substring(0, rawKey.Length - "runemastered".Length);
					if (uniqueNormToDisplay.TryGetValue(baseNorm, out string baseDisplay))
					{
						resolved = baseDisplay + " Runemastered";
						isRunicUnique = true;
					}
				}
				else if (rawKey.EndsWith("runeforged", StringComparison.OrdinalIgnoreCase) && rawKey.Length > "runeforged".Length)
				{
					string baseNorm = rawKey.Substring(0, rawKey.Length - "runeforged".Length);
					if (uniqueNormToDisplay.TryGetValue(baseNorm, out string baseDisplay))
					{
						resolved = baseDisplay + " Runeforged";
						isRunicUnique = true;
					}
				}

				if (string.IsNullOrWhiteSpace(resolved) || IsGenericLookupName(resolved))
				{
					continue;
				}
				if (isRunicUnique)
				{
					if (!uniqueByName.TryGetValue(resolved, out double prevU) || prevU < kv.Value)
					{
						uniqueByName[resolved] = kv.Value;
					}
					continue;
				}
				if (uniqueByName.ContainsKey(resolved))
				{
					if (uniqueByName[resolved] < kv.Value)
					{
						uniqueByName[resolved] = kv.Value;
					}
					continue;
				}
				if (!nonUniqueByName.TryGetValue(resolved, out double oldVal) || oldVal < kv.Value)
				{
					nonUniqueByName[resolved] = kv.Value;
				}
			}

			List<(string Name, double PriceChaos, bool Unique)> list = new List<(string, double, bool)>(uniqueByName.Count + nonUniqueByName.Count);
			foreach (KeyValuePair<string, double> kv in uniqueByName)
			{
				list.Add((kv.Key, kv.Value, true));
			}
			foreach (KeyValuePair<string, double> kv in nonUniqueByName)
			{
				list.Add((kv.Key, kv.Value, false));
			}
			return list;
		}
	}

	public static double GetChaosPerDivine()
	{
		lock (Gate)
		{
			return chaosPerDivine;
		}
	}

	public static double GetChaosPerExalted()
	{
		lock (Gate)
		{
			return chaosPerExalted;
		}
	}

	public static (double Value, string Currency) GetDisplayPrice(PoeNinjaPrice price, int displayCurrency)
	{
		if (price == null)
		{
			return (Value: 0.0, Currency: "divine");
		}
		double divRate;
		double exRate;
		lock (Gate)
		{
			divRate = chaosPerDivine;
			exRate = chaosPerExalted;
		}
		return displayCurrency switch
		{
			2 => (Value: Math.Round(price.PriceChaos, 1), Currency: "chaos"),
			1 => (Value: Math.Round((exRate > 0.0) ? (price.PriceChaos / exRate) : price.Price, 1), Currency: "ex"),
			_ => (Value: Math.Round((divRate > 0.0) ? (price.PriceChaos / divRate) : price.Price, 3), Currency: "divine"),
		};
	}

	public static PoeNinjaPrice? GetPrice(string itemName, IReadOnlyList<string>? mods = null, string? internalPathBasename = null, string? fullItemPath = null, string? scoutText = null, string? artBasename = null)
	{
		if (string.IsNullOrWhiteSpace(itemName) && string.IsNullOrWhiteSpace(internalPathBasename) && string.IsNullOrWhiteSpace(fullItemPath) && string.IsNullOrWhiteSpace(scoutText) && string.IsNullOrWhiteSpace(artBasename) && (mods == null || mods.Count == 0))
		{
			return null;
		}
		lock (Gate)
		{
			foreach (string candidate in BuildNameCandidates(itemName, internalPathBasename, fullItemPath, scoutText, artBasename))
			{
				if (!HasPriceDataForNameUnlocked(candidate))
				{
					continue;
				}
				PoeNinjaPrice price = LookupPrice(candidate, mods);
				if (price != null)
				{
					return price;
				}
				if (mods != null && mods.Count > 0)
				{
					PoeNinjaPrice byMods = LookupByModsForName(candidate, mods);
					if (byMods != null)
					{
						return byMods;
					}
				}
			}
			return null;
		}
	}

	private static List<string> BuildNameCandidates(string itemName, string? internalPathBasename, string? fullItemPath, string? scoutText, string? artBasename)
	{
		List<string> candidates = new List<string>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		// 1. Highest precision: full Metadata path / BaseItemTypeId (language-independent)
		if (!string.IsNullOrWhiteSpace(fullItemPath))
		{
			if (TryResolveMetadataNameUnlocked(fullItemPath, out string metaName))
			{
				add(metaName);
			}
			addRaw(fullItemPath);
		}
		addMetadataBasename(internalPathBasename);

		// 2. Explicit scout text / item display name (when ASCII English)
		add(scoutText);
		add(itemName);

		// 3. Remaining path segments (last to first)
		if (!string.IsNullOrWhiteSpace(fullItemPath))
		{
			string[] segments = fullItemPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
			for (int i = segments.Length - 1; i >= 0; i--)
			{
				addMetadataBasename(segments[i]);
			}
		}

		// 4. Art / icon basename fallback (handles uniques and non-unique icons on poe.ninja)
		if (!string.IsNullOrWhiteSpace(artBasename))
		{
			foreach (string variant in ArtVariants(artBasename))
			{
				if (TryResolveDisplayNameCore(variant, out string resolvedArt))
				{
					add(resolvedArt);
				}
				add(variant);
			}
		}

		return candidates;

		void add(string? value)
		{
			if (!string.IsNullOrWhiteSpace(value))
			{
				string text = value.Trim();
				if (!IsGenericLookupName(text) && seen.Add(text))
				{
					candidates.Add(text);
				}
			}
		}

		void addRaw(string? value)
		{
			if (!string.IsNullOrWhiteSpace(value))
			{
				string text = value.Trim();
				if (ContainsAsciiLetters(text) && seen.Add(text))
				{
					candidates.Add(text);
				}
			}
		}

		void addMetadataBasename(string? basename)
		{
			if (!string.IsNullOrWhiteSpace(basename))
			{
				if (TryResolveMetadataNameUnlocked(basename, out string metaResolved))
				{
					add(metaResolved);
				}
				else if (TryResolveDisplayNameCore(basename, out string fallbackResolved))
				{
					add(fallbackResolved);
				}
				add(basename);
			}
		}
	}

	private static IEnumerable<string> ArtVariants(string artBasename)
	{
		string trimmed = artBasename.Trim();
		if (trimmed.Length == 0)
		{
			yield break;
		}
		yield return trimmed;
		if (trimmed.StartsWith("The", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 3)
		{
			yield return trimmed.Substring(3);
		}
		else
		{
			yield return "The" + trimmed;
		}
	}

	private static PoeNinjaPrice? LookupPrice(string itemName, IReadOnlyList<string>? mods)
	{
		if (string.IsNullOrWhiteSpace(itemName))
		{
			return null;
		}
		string key = NormalizeKey(itemName);
		double uniqueVal = 0.0;
		if (uniqueListingsByName.TryGetValue(key, out List<UniquePriceListing> listings) && listings.Count > 0)
		{
			uniqueVal = ResolveUniquePrice(listings, mods);
		}
		flatPricesChaos.TryGetValue(key, out double flatVal);
		if (flatVal <= 0.0)
		{
			string pathKey = NormalizePathKey(itemName);
			if (pathKey.Length > 0 && pathKey != key)
			{
				flatPricesChaos.TryGetValue(pathKey, out flatVal);
			}
		}
		double best = Math.Max(uniqueVal, flatVal);
		return (best > 0.0) ? FromChaos(best) : null;
	}

	private static PoeNinjaPrice? LookupByModsForName(string itemName, IReadOnlyList<string> mods)
	{
		if (string.IsNullOrWhiteSpace(itemName) || mods == null || mods.Count == 0)
		{
			return null;
		}
		string key = NormalizeKey(itemName);
		if (!uniqueListingsByName.TryGetValue(key, out List<UniquePriceListing> listings) || listings.Count == 0)
		{
			return null;
		}
		UniquePriceListing bestListing = PickBestListingByMods(listings, mods);
		if (bestListing == null)
		{
			return null;
		}
		flatPricesChaos.TryGetValue(key, out double flatVal);
		double best = Math.Max(bestListing.PriceChaos, flatVal);
		return (best > 0.0) ? FromChaos(best) : null;
	}

	private static double ResolveUniquePrice(List<UniquePriceListing> listings, IReadOnlyList<string>? mods)
	{
		if (listings == null || listings.Count == 0)
		{
			return 0.0;
		}
		if (mods != null && mods.Count > 0)
		{
			return PickBestListingByMods(listings, mods)?.PriceChaos ?? GetMedianListingPrice(listings);
		}
		return GetMedianListingPrice(listings);
	}

	private static double GetMedianListingPrice(IEnumerable<UniquePriceListing> listings)
	{
		List<double> list = new List<double>();
		foreach (UniquePriceListing listing in listings)
		{
			if (listing.PriceChaos > 0.0)
			{
				list.Add(listing.PriceChaos);
			}
		}
		if (list.Count == 0)
		{
			return 0.0;
		}
		list.Sort();
		return list[list.Count / 2];
	}

	private static UniquePriceListing? PickBestListingByMods(IEnumerable<UniquePriceListing> listings, IReadOnlyList<string> mods)
	{
		UniquePriceListing best = null;
		int bestScore = 0;
		foreach (UniquePriceListing listing in listings)
		{
			int score = ScoreModMatch(mods, listing.ExplicitMods);
			if (score > bestScore)
			{
				bestScore = score;
				best = listing;
			}
		}
		int minScore = (mods.Count >= 4) ? 2 : 3;
		return (best != null && bestScore >= minScore) ? best : null;
	}

	private static int ScoreModMatch(IReadOnlyList<string> itemMods, IReadOnlyList<string> listingMods)
	{
		if (itemMods == null || listingMods == null || itemMods.Count == 0 || listingMods.Count == 0)
		{
			return 0;
		}
		int score = 0;
		foreach (string itemMod in itemMods)
		{
			string normItem = NormalizeMod(itemMod);
			if (normItem.Length < 4)
			{
				continue;
			}
			foreach (string listingMod in listingMods)
			{
				string normListing = NormalizeMod(listingMod);
				if (normListing == normItem)
				{
					score += 3;
					break;
				}
				if (normListing.Contains(normItem, StringComparison.Ordinal) || normItem.Contains(normListing, StringComparison.Ordinal))
				{
					score += 2;
					break;
				}
				List<int> nums1 = ExtractNumbers(itemMod);
				List<int> nums2 = ExtractNumbers(listingMod);
				if (nums1.Count > 0 && nums1.SequenceEqual(nums2))
				{
					score++;
					break;
				}
			}
		}
		return score;
	}

	private static List<int> ExtractNumbers(string text)
	{
		List<int> list = new List<int>();
		foreach (Match item in Regex.Matches(text ?? string.Empty, "-?\\d+"))
		{
			if (int.TryParse(item.Value, out int result))
			{
				list.Add(result);
			}
		}
		return list;
	}

	private static string NormalizeMod(string mod)
	{
		if (string.IsNullOrWhiteSpace(mod))
		{
			return string.Empty;
		}
		return Regex.Replace(mod.ToLowerInvariant(), "\\s+", " ").Trim();
	}

	private static PoeNinjaPrice? FromChaos(double chaosValue)
	{
		if (chaosValue <= 0.0 || !double.IsFinite(chaosValue))
		{
			return null;
		}
		PoeNinjaPrice price = new PoeNinjaPrice
		{
			PriceChaos = chaosValue
		};
		if (chaosPerDivine > 0.0 && chaosValue >= chaosPerDivine)
		{
			price.Price = chaosValue / chaosPerDivine;
			price.Currency = "divine";
			return price;
		}
		if (chaosPerExalted > 0.0 && chaosValue >= chaosPerExalted)
		{
			price.Price = chaosValue / chaosPerExalted;
			price.Currency = "ex";
			return price;
		}
		price.Price = chaosValue;
		price.Currency = "chaos";
		return price;
	}

	private static bool NeedsIndexRebuild()
	{
		lock (Gate)
		{
			return (metadataPathToItemName.Count == 0 || pathBasenameToItemName.Count == 0) && (flatPricesChaos.Count > 0 || uniqueListingsByName.Count > 0);
		}
	}

	private static void StartFetch()
	{
		if (!isFetching)
		{
			isFetching = true;
			Task.Run((Func<Task?>)FetchPricesAsync);
		}
	}

	private static async Task FetchPricesAsync()
	{
		try
		{
			int requestedSource = configuredSource;
			string league = configuredLeague;
			(FetchAccumulator acc, RatePair rates, int usedSource) result = await FetchWithFailoverAsync(requestedSource, league).ConfigureAwait(continueOnCapturedContext: false);

			int totalItems = result.acc.Flat.Count + result.acc.Uniques.Values.Sum((List<UniquePriceListing> v) => v.Count);
			if (totalItems == 0)
			{
				lock (Gate)
				{
					lastError = string.IsNullOrWhiteSpace(result.acc.LastError) ? "No price data returned from API" : result.acc.LastError;
				}
				return;
			}

			double divChaos = result.rates.DivChaos;
			double exChaos = result.rates.ExChaos;
			ReconcileRatesFromFlat(result.acc.Flat, ref divChaos, ref exChaos);

			lock (Gate)
			{
				flatPricesChaos = result.acc.Flat;
				uniqueListingsByName = result.acc.Uniques;
				metadataPathToItemName = result.acc.MetadataNames;
				pathBasenameToItemName = result.acc.ArtNames;
				activeSource = result.usedSource;
				if (divChaos > 0.0 && double.IsFinite(divChaos))
				{
					chaosPerDivine = divChaos;
				}
				if (exChaos > 0.0 && double.IsFinite(exChaos) && exChaos < chaosPerDivine)
				{
					chaosPerExalted = exChaos;
				}
				if (chaosPerExalted > 0.0)
				{
					DivineToExaltedRate = chaosPerDivine / chaosPerExalted;
				}
				LoadedItemCount = totalItems;
				MetadataIndexCount = metadataPathToItemName.Count;
				lastFetchTime = DateTime.UtcNow;
				lastError = string.Empty;
			}
			SaveCacheToDisk();
		}
		catch (Exception ex)
		{
			lock (Gate)
			{
				lastError = ex.Message;
			}
		}
		finally
		{
			isFetching = false;
		}
	}

	private static async Task<(FetchAccumulator Acc, RatePair Rates, int UsedSource)> FetchWithFailoverAsync(int primarySource, string league)
	{
		FetchAccumulator acc1 = new FetchAccumulator();
		RatePair rates1 = await FetchSingleSourceAsync(primarySource, league, acc1).ConfigureAwait(continueOnCapturedContext: false);
		if (acc1.Flat.Count > 0 || acc1.Uniques.Count > 0)
		{
			return (acc1, rates1, primarySource);
		}

		int fallbackSource = (primarySource == SourcePoe2Scout) ? SourcePoeNinja : SourcePoe2Scout;
		FetchAccumulator acc2 = new FetchAccumulator();
		RatePair rates2 = await FetchSingleSourceAsync(fallbackSource, league, acc2).ConfigureAwait(continueOnCapturedContext: false);
		if (acc2.Flat.Count > 0 || acc2.Uniques.Count > 0)
		{
			return (acc2, rates2, fallbackSource);
		}
		return (acc1, rates1, primarySource);
	}

	private static async Task<RatePair> FetchSingleSourceAsync(int source, string league, FetchAccumulator acc)
	{
		double divChaos;
		double exChaos;
		lock (Gate)
		{
			divChaos = chaosPerDivine;
			exChaos = chaosPerExalted;
		}
		if (source == SourcePoe2Scout)
		{
			RatePair scoutRates = await FetchFromScoutAsync(league, acc, divChaos, exChaos).ConfigureAwait(continueOnCapturedContext: false);
			divChaos = scoutRates.DivChaos;
			exChaos = scoutRates.ExChaos;
			if (acc.Flat.Count > 0 || acc.Uniques.Count > 0)
			{
				RatePair ninjaStashRates = await FetchNinjaStashOverviewsAsync(league, acc, divChaos, exChaos).ConfigureAwait(continueOnCapturedContext: false);
				divChaos = ninjaStashRates.DivChaos;
				exChaos = ninjaStashRates.ExChaos;
			}
			return new RatePair(divChaos, exChaos);
		}

		RatePair ninjaRates = await FetchFromNinjaAsync(league, acc, divChaos, exChaos).ConfigureAwait(continueOnCapturedContext: false);
		// Also harvest language-independent BaseItemTypeId -> English Name index from poe2scout (names only, never overwrites ninja prices)
		if (acc.Flat.Count > 0)
		{
			await FetchScoutMetadataNamesOnlyAsync(league, acc).ConfigureAwait(continueOnCapturedContext: false);
		}
		return ninjaRates;
	}

	private static async Task<RatePair> FetchFromScoutAsync(string league, FetchAccumulator acc, double divChaos, double exChaos)
	{
		string leagueEscaped = Uri.EscapeDataString(league);
		RatePair rates = await UpdateScoutRatesAsync(league, leagueEscaped, acc, divChaos, exChaos).ConfigureAwait(continueOnCapturedContext: false);
		divChaos = rates.DivChaos;
		exChaos = rates.ExChaos;

		using SemaphoreSlim sem = new SemaphoreSlim(MaxConcurrentRequests);
		List<Task> tasks = new List<Task>(ScoutCurrencyCategories.Length + ScoutUniqueCategories.Length);
		foreach (string category in ScoutCurrencyCategories)
		{
			string cat = category;
			tasks.Add(RunThrottledAsync(sem, () => FetchScoutCurrencyCategoryAsync(leagueEscaped, cat, acc, writePrices: true)));
		}
		foreach (string category2 in ScoutUniqueCategories)
		{
			string cat = category2;
			tasks.Add(RunThrottledAsync(sem, () => FetchScoutUniqueCategoryAsync(leagueEscaped, cat, acc)));
		}
		await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
		return new RatePair(divChaos, exChaos);
	}

	private static async Task FetchScoutMetadataNamesOnlyAsync(string league, FetchAccumulator acc)
	{
		string leagueEscaped = Uri.EscapeDataString(league);
		using SemaphoreSlim sem = new SemaphoreSlim(MaxConcurrentRequests);
		List<Task> tasks = new List<Task>(ScoutCurrencyCategories.Length);
		foreach (string category in ScoutCurrencyCategories)
		{
			string cat = category;
			tasks.Add(RunThrottledAsync(sem, () => FetchScoutCurrencyCategoryAsync(leagueEscaped, cat, acc, writePrices: false)));
		}
		await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
	}

	private static async Task RunThrottledAsync(SemaphoreSlim sem, Func<Task> work)
	{
		await sem.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			await work().ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			sem.Release();
		}
	}

	private static async Task<RatePair> UpdateScoutRatesAsync(string league, string leagueEscaped, FetchAccumulator acc, double divChaos, double exChaos)
	{
		try
		{
			string raw = await Http.GetStringAsync("https://api.poe2scout.com/poe2/Leagues").ConfigureAwait(continueOnCapturedContext: false);
			JToken parsed = ParseScoutResponse(raw);
			JArray arr = parsed as JArray;
			if (arr == null && parsed is JObject obj)
			{
				arr = (obj["value"] as JArray) ?? (obj["Value"] as JArray);
			}
			if (arr != null)
			{
				foreach (JToken item in arr)
				{
					if (string.Equals(((object)item[(object)"Value"])?.ToString(), league, StringComparison.OrdinalIgnoreCase))
					{
						double chaosDiv = item[(object)"ChaosDivinePrice"]?.Value<double?>() ?? 0.0;
						double divPerEx = item[(object)"DivinePrice"]?.Value<double?>() ?? 0.0;
						if (chaosDiv > 0.0)
						{
							divChaos = chaosDiv;
						}
						if (divPerEx > 0.0 && divChaos > 0.0)
						{
							exChaos = divChaos / divPerEx;
						}
						Interlocked.Increment(ref acc.SuccessfulRequests);
						break;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Interlocked.Increment(ref acc.FailedRequests);
			acc.LastError = "poe2scout/Leagues: " + ex.Message;
		}

		try
		{
			string requestUri = "https://api.poe2scout.com/poe2/Leagues/" + leagueEscaped + "/Currencies/ByCategory?Category=currency&ReferenceCurrency=chaos&PerPage=250&Page=1";
			string raw2 = await Http.GetStringAsync(requestUri).ConfigureAwait(continueOnCapturedContext: false);
			if (ParseScoutResponse(raw2) is JObject root && root["Items"] is JArray items)
			{
				foreach (JObject item in items.OfType<JObject>())
				{
					string text = item["Text"]?.ToString();
					string apiId = item["ApiId"]?.ToString();
					string baseItemTypeId = item["BaseItemTypeId"]?.ToString();
					double price = item["CurrentPrice"]?.Value<double?>() ?? 0.0;
					if (price <= 0.0)
					{
						continue;
					}
					if (IsExactDivineOrb(text, apiId, baseItemTypeId))
					{
						divChaos = price;
					}
					else if (IsExactExaltedOrb(text, apiId, baseItemTypeId))
					{
						exChaos = price;
					}
				}
				Interlocked.Increment(ref acc.SuccessfulRequests);
			}
		}
		catch (Exception ex)
		{
			Interlocked.Increment(ref acc.FailedRequests);
			acc.LastError = "poe2scout/currency: " + ex.Message;
		}

		return new RatePair(divChaos, exChaos);
	}

	private static async Task FetchScoutCurrencyCategoryAsync(string leagueEscaped, string category, FetchAccumulator acc, bool writePrices)
	{
		int page = 1;
		for (int totalPages = 1; page <= totalPages; page++)
		{
			try
			{
				string requestUri = $"https://api.poe2scout.com/poe2/Leagues/{leagueEscaped}/Currencies/ByCategory?Category={category}&ReferenceCurrency=chaos&PerPage=250&Page={page}";
				string raw = await Http.GetStringAsync(requestUri).ConfigureAwait(continueOnCapturedContext: false);
				if (!(ParseScoutResponse(raw) is JObject root))
				{
					break;
				}
				totalPages = root["Pages"]?.Value<int?>() ?? 1;
				if (!(root["Items"] is JArray items))
				{
					break;
				}
				Interlocked.Increment(ref acc.SuccessfulRequests);
				lock (acc.Sync)
				{
					foreach (JObject item in items.OfType<JObject>())
					{
						double price = item["CurrentPrice"]?.Value<double?>() ?? 0.0;
						string text = item["Text"]?.ToString();
						string apiId = item["ApiId"]?.ToString();
						string baseItemTypeId = item["BaseItemTypeId"]?.ToString();
						string iconUrl = item["IconUrl"]?.ToString();
						JObject meta = item["ItemMetadata"] as JObject;
						string metaName = meta?["name"]?.ToString();
						string metaBaseType = meta?["base_type"]?.ToString();

						IndexMetadataName(acc.MetadataNames, baseItemTypeId, text);
						IndexArtName(acc.ArtNames, text, text, overwrite: false);
						IndexArtName(acc.ArtNames, apiId, text, overwrite: false);
						IndexArtName(acc.ArtNames, ExtractIconBasename(iconUrl), text, overwrite: false);

						if (writePrices && price > 0.0)
						{
							AddFlatPrice(acc.Flat, text, price);
							AddFlatPrice(acc.Flat, apiId, price);
							AddFlatPrice(acc.Flat, metaName, price);
							if (!IsGenericLookupName(metaBaseType))
							{
								AddFlatPrice(acc.Flat, metaBaseType, price);
							}
							AddMetadataPathFlatPrice(acc.Flat, baseItemTypeId, price);
						}
					}
				}
			}
			catch (Exception ex)
			{
				Interlocked.Increment(ref acc.FailedRequests);
				acc.LastError = $"poe2scout/{category}: {ex.Message}";
				break;
			}
		}
	}

	private static async Task FetchScoutUniqueCategoryAsync(string leagueEscaped, string category, FetchAccumulator acc)
	{
		int page = 1;
		for (int totalPages = 1; page <= totalPages; page++)
		{
			try
			{
				string requestUri = $"https://api.poe2scout.com/poe2/Leagues/{leagueEscaped}/Uniques/ByCategory?Category={category}&ReferenceCurrency=chaos&PerPage=250&Page={page}";
				string raw = await Http.GetStringAsync(requestUri).ConfigureAwait(continueOnCapturedContext: false);
				if (!(ParseScoutResponse(raw) is JObject root))
				{
					break;
				}
				totalPages = root["Pages"]?.Value<int?>() ?? 1;
				if (!(root["Items"] is JArray items))
				{
					break;
				}
				Interlocked.Increment(ref acc.SuccessfulRequests);
				lock (acc.Sync)
				{
					foreach (JObject item in items.OfType<JObject>())
					{
						double price = item["CurrentPrice"]?.Value<double?>() ?? 0.0;
						if (price <= 0.0)
						{
							continue;
						}
						JObject meta = item["ItemMetadata"] as JObject;
						UniquePriceListing listing = new UniquePriceListing
						{
							Name = item["Name"]?.ToString() ?? string.Empty,
							Text = item["Text"]?.ToString() ?? string.Empty,
							BaseType = item["Type"]?.ToString() ?? meta?["base_type"]?.ToString() ?? string.Empty,
							PriceChaos = price,
							ExplicitMods = CombineModLists(ReadScoutModList(meta?["implicit_mods"]), ReadScoutModList(meta?["explicit_mods"]))
						};
						AddUniqueListing(acc.Uniques, listing);
						IndexArtName(acc.ArtNames, ExtractIconBasename(item["IconUrl"]?.ToString()), listing.Name, overwrite: true);
						IndexArtName(acc.ArtNames, listing.Name, listing.Name, overwrite: false);
					}
				}
			}
			catch (Exception ex)
			{
				Interlocked.Increment(ref acc.FailedRequests);
				acc.LastError = $"poe2scout/unique/{category}: {ex.Message}";
				break;
			}
		}
	}

	private static async Task<RatePair> FetchFromNinjaAsync(string league, FetchAccumulator acc, double divChaos, double exChaos)
	{
		string leagueParam = Uri.EscapeDataString(league).Replace("%20", "+");
		// Always fetch Currency first so core.rates + Divine/Exalted rates are exact before converting other categories
		RatePair baseRates = await FetchNinjaExchangeApi("https://poe.ninja/poe2/api/economy/exchange/current/overview?league=" + leagueParam + "&type=Currency", acc, divChaos, exChaos).ConfigureAwait(continueOnCapturedContext: false);
		divChaos = baseRates.DivChaos;
		exChaos = baseRates.ExChaos;

		using SemaphoreSlim sem = new SemaphoreSlim(MaxConcurrentRequests);
		List<Task> tasks = new List<Task>(NinjaExchangeTypes.Length + NinjaStashTypes.Length);
		foreach (string type in NinjaExchangeTypes)
		{
			if (string.Equals(type, "Currency", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string t = type;
			double d = divChaos;
			double e = exChaos;
			tasks.Add(RunThrottledAsync(sem, () => FetchNinjaExchangeApi("https://poe.ninja/poe2/api/economy/exchange/current/overview?league=" + leagueParam + "&type=" + t, acc, d, e)));
		}
		foreach (string type2 in NinjaStashTypes)
		{
			string t = type2;
			double d = divChaos;
			double e = exChaos;
			tasks.Add(RunThrottledAsync(sem, () => FetchNinjaStashApi("https://poe.ninja/poe2/api/economy/stash/current/item/overview?league=" + leagueParam + "&type=" + t, acc, d, e)));
		}
		await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
		return new RatePair(divChaos, exChaos);
	}

	private static async Task<RatePair> FetchNinjaStashOverviewsAsync(string league, FetchAccumulator acc, double divChaos, double exChaos)
	{
		string leagueParam = Uri.EscapeDataString(league).Replace("%20", "+");
		using SemaphoreSlim sem = new SemaphoreSlim(MaxConcurrentRequests);
		List<Task> tasks = new List<Task>(NinjaStashTypes.Length);
		foreach (string type in NinjaStashTypes)
		{
			string t = type;
			double d = divChaos;
			double e = exChaos;
			tasks.Add(RunThrottledAsync(sem, () => FetchNinjaStashApi("https://poe.ninja/poe2/api/economy/stash/current/item/overview?league=" + leagueParam + "&type=" + t, acc, d, e)));
		}
		await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
		return new RatePair(divChaos, exChaos);
	}

	private static async Task<RatePair> FetchNinjaExchangeApi(string url, FetchAccumulator acc, double divChaos, double exChaos)
	{
		try
		{
			string raw = await Http.GetStringAsync(url).ConfigureAwait(continueOnCapturedContext: false);
			JObject root = JObject.Parse(raw);
			string primaryCurrency = root["core"]?["primary"]?.ToString() ?? "divine";
			ApplyNinjaCoreRates(root["core"], ref divChaos, ref exChaos);

			Dictionary<string, string> idToName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, string> idToImage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			if (root["items"] is JArray items)
			{
				foreach (JToken item in items)
				{
					string id = item[(object)"id"]?.ToString();
					if (string.IsNullOrEmpty(id))
					{
						continue;
					}
					string name = item[(object)"name"]?.ToString();
					if (!string.IsNullOrEmpty(name))
					{
						idToName[id] = name;
					}
					string image = item[(object)"image"]?.ToString() ?? item[(object)"icon"]?.ToString();
					if (!string.IsNullOrEmpty(image))
					{
						idToImage[id] = image;
					}
				}
			}

			if (root["lines"] is JArray lines)
			{
				Interlocked.Increment(ref acc.SuccessfulRequests);
				lock (acc.Sync)
				{
					// Ensure core reference currencies themselves are present in flatPricesChaos
					if (divChaos > 0.0)
					{
						AddFlatPrice(acc.Flat, "Divine Orb", divChaos);
						IndexArtName(acc.ArtNames, "Divine Orb", "Divine Orb", overwrite: false);
					}
					if (exChaos > 0.0)
					{
						AddFlatPrice(acc.Flat, "Exalted Orb", exChaos);
						IndexArtName(acc.ArtNames, "Exalted Orb", "Exalted Orb", overwrite: false);
					}
					AddFlatPrice(acc.Flat, "Chaos Orb", 1.0);
					IndexArtName(acc.ArtNames, "Chaos Orb", "Chaos Orb", overwrite: false);

					foreach (JToken line in lines)
					{
						string id = line[(object)"id"]?.ToString();
						if (id == null || !idToName.TryGetValue(id, out string name))
						{
							continue;
						}
						double primaryValue = line[(object)"primaryValue"]?.Value<double?>() ?? 0.0;
						if (primaryValue <= 0.0)
						{
							continue;
						}
						double chaosPrice = PrimaryValueToChaos(primaryValue, primaryCurrency, divChaos, exChaos);
						AddFlatPrice(acc.Flat, name, chaosPrice);
						IndexArtName(acc.ArtNames, name, name, overwrite: false);
						if (idToImage.TryGetValue(id, out string imageUrl))
						{
							IndexArtName(acc.ArtNames, ExtractIconBasename(imageUrl), name, overwrite: false);
						}
						if (IsExactDivineOrb(name, id, null))
						{
							divChaos = chaosPrice;
						}
						else if (IsExactExaltedOrb(name, id, null))
						{
							exChaos = chaosPrice;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Interlocked.Increment(ref acc.FailedRequests);
			acc.LastError = "poe.ninja/exchange: " + ex.Message;
		}
		return new RatePair(divChaos, exChaos);
	}

	private static async Task FetchNinjaStashApi(string url, FetchAccumulator acc, double divChaos, double exChaos)
	{
		try
		{
			string raw = await Http.GetStringAsync(url).ConfigureAwait(continueOnCapturedContext: false);
			JObject root = JObject.Parse(raw);
			string primaryCurrency = root["core"]?["primary"]?.ToString() ?? "exalted";
			ApplyNinjaCoreRates(root["core"], ref divChaos, ref exChaos);

			if (root["lines"] is JArray lines)
			{
				Interlocked.Increment(ref acc.SuccessfulRequests);
				lock (acc.Sync)
				{
					foreach (JToken line in lines)
					{
						string name = line[(object)"name"]?.ToString();
						string baseType = line[(object)"baseType"]?.ToString() ?? string.Empty;
						double primaryValue = line[(object)"primaryValue"]?.Value<double?>() ?? 0.0;
						if (string.IsNullOrEmpty(name) || primaryValue <= 0.0)
						{
							continue;
						}
						double price = PrimaryValueToChaos(primaryValue, primaryCurrency, divChaos, exChaos);
						string key = BuildStashCacheKey(name, baseType);
						AddFlatPrice(acc.Flat, key, price);
						IndexArtName(acc.ArtNames, key, key, overwrite: false);
						string iconUrl = line[(object)"icon"]?.ToString() ?? line[(object)"image"]?.ToString();
						IndexArtName(acc.ArtNames, ExtractIconBasename(iconUrl), name, overwrite: true);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Interlocked.Increment(ref acc.FailedRequests);
			acc.LastError = "poe.ninja/stash: " + ex.Message;
		}
	}

	internal static bool IsExactDivineOrb(string? text, string? apiId, string? baseItemTypeId)
	{
		if (!string.IsNullOrWhiteSpace(text) && string.Equals(text.Trim(), "Divine Orb", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(apiId) && string.Equals(apiId.Trim(), "divine", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(baseItemTypeId) && string.Equals(baseItemTypeId.Trim(), "Metadata/Items/Currency/CurrencyModValues", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return false;
	}

	internal static bool IsExactExaltedOrb(string? text, string? apiId, string? baseItemTypeId)
	{
		if (!string.IsNullOrWhiteSpace(text) && string.Equals(text.Trim(), "Exalted Orb", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(apiId) && string.Equals(apiId.Trim(), "exalted", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(baseItemTypeId) && string.Equals(baseItemTypeId.Trim(), "Metadata/Items/Currency/CurrencyAddModToRare", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return false;
	}

	internal static void ApplyNinjaCoreRates(JToken? coreToken, ref double divChaos, ref double exChaos)
	{
		if (coreToken == null)
		{
			return;
		}
		string primary = coreToken[(object)"primary"]?.ToString() ?? "divine";
		JToken rates = coreToken[(object)"rates"];
		if (rates == null)
		{
			return;
		}
		double rateChaos = rates[(object)"chaos"]?.Value<double?>() ?? 0.0;
		double rateExalted = rates[(object)"exalted"]?.Value<double?>() ?? 0.0;
		double rateDivine = rates[(object)"divine"]?.Value<double?>() ?? 0.0;

		if (primary.Equals("divine", StringComparison.OrdinalIgnoreCase))
		{
			if (rateChaos > 0.0)
			{
				divChaos = rateChaos;
			}
			if (rateExalted > 0.0)
			{
				DivineToExaltedRate = rateExalted;
				if (divChaos > 0.0)
				{
					exChaos = divChaos / rateExalted;
				}
			}
		}
		else if (primary.Equals("exalted", StringComparison.OrdinalIgnoreCase))
		{
			if (rateChaos > 0.0)
			{
				exChaos = rateChaos;
			}
			if (rateDivine > 0.0 && exChaos > 0.0)
			{
				divChaos = exChaos / rateDivine;
				DivineToExaltedRate = 1.0 / rateDivine;
			}
		}
		else if (primary.Equals("chaos", StringComparison.OrdinalIgnoreCase))
		{
			if (rateDivine > 0.0)
			{
				divChaos = 1.0 / rateDivine;
			}
			if (rateExalted > 0.0)
			{
				exChaos = 1.0 / rateExalted;
			}
			if (divChaos > 0.0 && exChaos > 0.0)
			{
				DivineToExaltedRate = divChaos / exChaos;
			}
		}
	}

	internal static void ReconcileRatesFromFlat(Dictionary<string, double> flat, ref double divChaos, ref double exChaos)
	{
		if (flat.TryGetValue("divineorb", out double exactDiv) && exactDiv > 0.0)
		{
			divChaos = exactDiv;
		}
		if (flat.TryGetValue("exaltedorb", out double exactEx) && exactEx > 0.0 && (divChaos <= 0.0 || exactEx < divChaos))
		{
			exChaos = exactEx;
		}
	}

	private static JToken ParseScoutResponse(string json)
	{
		JToken token = JToken.Parse(json);
		if (token.Type == JTokenType.String)
		{
			string inner = token.Value<string>();
			if (!string.IsNullOrWhiteSpace(inner))
			{
				token = JToken.Parse(inner);
			}
		}
		return token;
	}

	private static List<string> ReadScoutModList(JToken? token)
	{
		List<string> list = new List<string>();
		if (!(token is JArray arr))
		{
			return list;
		}
		foreach (JToken item in arr)
		{
			string text = null;
			if (item is JValue val && val.Type == JTokenType.String)
			{
				text = val.Value<string>();
			}
			else if (item is JObject obj)
			{
				text = obj["description"]?.ToString() ?? obj["text"]?.ToString();
			}
			if (!string.IsNullOrWhiteSpace(text))
			{
				list.Add(text.Trim());
			}
		}
		return list;
	}

	private static List<string> CombineModLists(IReadOnlyList<string>? first, IReadOnlyList<string>? second)
	{
		List<string> list = new List<string>();
		if (first != null)
		{
			list.AddRange(first);
		}
		if (second != null)
		{
			list.AddRange(second);
		}
		return list;
	}

	private static void IndexMetadataName(Dictionary<string, string> metaNames, string? baseItemTypeId, string? displayName)
	{
		if (string.IsNullOrWhiteSpace(baseItemTypeId) || string.IsNullOrWhiteSpace(displayName))
		{
			return;
		}
		string trimmedName = displayName.Trim();
		string fullKey = NormalizePathKey(baseItemTypeId);
		if (fullKey.Length > 0)
		{
			metaNames[fullKey] = trimmedName;
		}
		string baseSegment = ExtractPathBasename(baseItemTypeId);
		string baseKey = NormalizeKey(baseSegment);
		if (baseKey.Length >= 4 && !IsGenericLookupName(baseSegment))
		{
			metaNames[baseKey] = trimmedName;
		}
	}

	private static void AddMetadataPathFlatPrice(Dictionary<string, double> flat, string? baseItemTypeId, double price)
	{
		if (string.IsNullOrWhiteSpace(baseItemTypeId) || price <= 0.0)
		{
			return;
		}
		string fullKey = NormalizePathKey(baseItemTypeId);
		if (fullKey.Length > 0 && (!flat.ContainsKey(fullKey) || flat[fullKey] < price))
		{
			flat[fullKey] = price;
		}
		string baseSegment = ExtractPathBasename(baseItemTypeId);
		if (!IsGenericLookupName(baseSegment))
		{
			AddFlatPrice(flat, baseSegment, price);
		}
	}

	private static void IndexArtName(Dictionary<string, string> artNames, string? key, string? displayName, bool overwrite)
	{
		if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(displayName))
		{
			return;
		}
		string norm = NormalizeKey(key);
		if (norm.Length == 0)
		{
			return;
		}
		if (overwrite || !artNames.ContainsKey(norm))
		{
			artNames[norm] = displayName.Trim();
		}
	}

	private static string ExtractPathBasename(string path)
	{
		int slash = path.LastIndexOfAny(new char[2] { '/', '\\' });
		return (slash >= 0 && slash < path.Length - 1) ? path.Substring(slash + 1) : path;
	}

	private static string ExtractIconBasename(string? iconUrl)
	{
		if (string.IsNullOrWhiteSpace(iconUrl))
		{
			return string.Empty;
		}
		string last = iconUrl.Split('?')[0].Split('/').LastOrDefault();
		if (string.IsNullOrWhiteSpace(last))
		{
			return string.Empty;
		}
		int dot = last.LastIndexOf('.');
		return (dot <= 0) ? last : last.Substring(0, dot);
	}

	private static void AddFlatPrice(Dictionary<string, double> flat, string? key, double price)
	{
		if (string.IsNullOrWhiteSpace(key) || price <= 0.0 || !double.IsFinite(price))
		{
			return;
		}
		string norm = NormalizeKey(key);
		if (norm.Length == 0)
		{
			return;
		}
		if (!flat.ContainsKey(norm) || flat[norm] < price)
		{
			flat[norm] = price;
		}
	}

	private static void AddUniqueListing(Dictionary<string, List<UniquePriceListing>> uniques, UniquePriceListing listing)
	{
		if (!string.IsNullOrWhiteSpace(listing.Name))
		{
			add(listing.Name);
			add(listing.Text);
			if (!string.IsNullOrWhiteSpace(listing.BaseType))
			{
				add(listing.Name + " " + listing.BaseType);
			}
		}

		void add(string key)
		{
			if (!string.IsNullOrWhiteSpace(key))
			{
				string norm = NormalizeKey(key);
				if (norm.Length > 0)
				{
					if (!uniques.TryGetValue(norm, out List<UniquePriceListing> list))
					{
						list = new List<UniquePriceListing>();
						uniques[norm] = list;
					}
					list.Add(listing);
				}
			}
		}
	}

	internal static double PrimaryValueToChaos(double value, string primaryCurrency, double divChaos, double exChaos)
	{
		if (primaryCurrency.Equals("chaos", StringComparison.OrdinalIgnoreCase))
		{
			return value;
		}
		if (primaryCurrency.Equals("divine", StringComparison.OrdinalIgnoreCase))
		{
			return value * ((divChaos > 0.0) ? divChaos : 1.0);
		}
		return value * ((exChaos > 0.0) ? exChaos : 0.125);
	}

	private static string BuildStashCacheKey(string name, string baseType)
	{
		if (baseType.Contains("Runeforged", StringComparison.OrdinalIgnoreCase))
		{
			return name + " Runeforged";
		}
		if (baseType.Contains("Runemastered", StringComparison.OrdinalIgnoreCase))
		{
			return name + " Runemastered";
		}
		return name;
	}

	internal static string NormalizeKey(string key)
	{
		if (string.IsNullOrWhiteSpace(key))
		{
			return string.Empty;
		}
		return Regex.Replace(key.Trim().ToLowerInvariant(), "[^a-z0-9]+", "");
	}

	internal static string NormalizePathKey(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return string.Empty;
		}
		string trimmed = path.Trim().Replace('\\', '/').ToLowerInvariant();
		if (!trimmed.Contains('/'))
		{
			return NormalizeKey(trimmed);
		}
		return Regex.Replace(trimmed, "[^a-z0-9/]+", "");
	}

	private static bool TryLoadCacheFromDisk()
	{
		if (string.IsNullOrEmpty(cacheFilePath) || !File.Exists(cacheFilePath))
		{
			return false;
		}
		try
		{
			PriceCacheSnapshot snap = JsonConvert.DeserializeObject<PriceCacheSnapshot>(File.ReadAllText(cacheFilePath));
			if (snap == null || snap.CacheVersion != CacheSchemaVersion || snap.FlatPricesChaos == null)
			{
				DeleteCacheFromDisk();
				return false;
			}
			if (snap.PriceSource != configuredSource)
			{
				return false;
			}
			if (!string.Equals(snap.League, configuredLeague, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			if (snap.ChaosPerDivine <= 0.0 || snap.ChaosPerExalted <= 0.0 || snap.ChaosPerExalted >= snap.ChaosPerDivine)
			{
				DeleteCacheFromDisk();
				return false;
			}
			lock (Gate)
			{
				flatPricesChaos = new Dictionary<string, double>(snap.FlatPricesChaos, StringComparer.OrdinalIgnoreCase);
				uniqueListingsByName = (snap.UniqueListings != null)
					? new Dictionary<string, List<UniquePriceListing>>(snap.UniqueListings, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);
				metadataPathToItemName = (snap.MetadataPathToItemName != null)
					? new Dictionary<string, string>(snap.MetadataPathToItemName, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				pathBasenameToItemName = (snap.PathBasenameToItemName != null)
					? new Dictionary<string, string>(snap.PathBasenameToItemName, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				activeSource = snap.ActiveSource;
				chaosPerDivine = snap.ChaosPerDivine;
				chaosPerExalted = snap.ChaosPerExalted;
				DivineToExaltedRate = chaosPerDivine / chaosPerExalted;
				lastFetchTime = snap.LastFetchUtc;
				LoadedItemCount = flatPricesChaos.Count + uniqueListingsByName.Values.Sum((List<UniquePriceListing> v) => v.Count);
				MetadataIndexCount = metadataPathToItemName.Count;
				lastError = string.Empty;
			}
			return true;
		}
		catch
		{
			DeleteCacheFromDisk();
			return false;
		}
	}

	private static void DeleteCacheFromDisk()
	{
		try
		{
			if (!string.IsNullOrEmpty(cacheFilePath) && File.Exists(cacheFilePath))
			{
				File.Delete(cacheFilePath);
			}
		}
		catch
		{
		}
	}

	private static void SaveCacheToDisk()
	{
		if (string.IsNullOrEmpty(cacheFilePath))
		{
			return;
		}
		try
		{
			PriceCacheSnapshot snap;
			lock (Gate)
			{
				snap = new PriceCacheSnapshot
				{
					CacheVersion = CacheSchemaVersion,
					PriceSource = configuredSource,
					ActiveSource = activeSource,
					League = configuredLeague,
					LastFetchUtc = lastFetchTime,
					ChaosPerDivine = chaosPerDivine,
					ChaosPerExalted = chaosPerExalted,
					FlatPricesChaos = new Dictionary<string, double>(flatPricesChaos, StringComparer.OrdinalIgnoreCase),
					UniqueListings = new Dictionary<string, List<UniquePriceListing>>(uniqueListingsByName, StringComparer.OrdinalIgnoreCase),
					MetadataPathToItemName = new Dictionary<string, string>(metadataPathToItemName, StringComparer.OrdinalIgnoreCase),
					PathBasenameToItemName = new Dictionary<string, string>(pathBasenameToItemName, StringComparer.OrdinalIgnoreCase)
				};
			}
			string tmpPath = cacheFilePath + ".tmp";
			File.WriteAllText(tmpPath, JsonConvert.SerializeObject((object)snap, Formatting.Indented));
			File.Move(tmpPath, cacheFilePath, overwrite: true);
		}
		catch
		{
		}
	}

	// Test helper for isolated verification without touching disk/network
	internal static void LoadSnapshotForTesting(
		double divChaos,
		double exChaos,
		Dictionary<string, double> flat,
		Dictionary<string, string>? metadataNames = null,
		Dictionary<string, string>? artNames = null,
		Dictionary<string, List<UniquePriceListing>>? uniques = null)
	{
		lock (Gate)
		{
			chaosPerDivine = divChaos;
			chaosPerExalted = exChaos;
			DivineToExaltedRate = (exChaos > 0.0) ? (divChaos / exChaos) : 0.0;
			flatPricesChaos = new Dictionary<string, double>(flat, StringComparer.OrdinalIgnoreCase);
			metadataPathToItemName = (metadataNames != null)
				? new Dictionary<string, string>(metadataNames, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			pathBasenameToItemName = (artNames != null)
				? new Dictionary<string, string>(artNames, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			uniqueListingsByName = (uniques != null)
				? new Dictionary<string, List<UniquePriceListing>>(uniques, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);
			LoadedItemCount = flatPricesChaos.Count + uniqueListingsByName.Values.Sum((List<UniquePriceListing> v) => v.Count);
			MetadataIndexCount = metadataPathToItemName.Count;
			lastFetchTime = DateTime.UtcNow;
			lastError = string.Empty;
		}
	}
}
