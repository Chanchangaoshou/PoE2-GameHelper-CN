using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LootValue;

public static class PoeNinjaPriceFetcher
{
	public const int SourcePoeNinja = 0;

	public const int SourcePoe2Scout = 1;

	private const string ScoutApiBaseUrl = "https://api.poe2scout.com/poe2";

	private const int CacheSchemaVersion = 4;

	private static readonly string[] ScoutCurrencyCategories =
	{
		"currency", "ritual", "runes", "idol", "essences", "fragments", "abyss", "breach",
		"delirium", "expedition", "incursion", "ultimatum", "vaal", "vaultkeys", "verisium",
		"uncutgems", "lineagesupportgems",
	};

	private static readonly string[] ScoutUniqueCategories =
	{
		"weapon", "armour", "accessory", "flask", "jewel", "map", "sanctum",
	};

	private static readonly string[] NinjaExchangeTypes =
	{
		"Currency", "Ritual", "Runes", "Idols", "Essences", "Fragments", "Abyss", "Breach",
		"Delirium", "Expedition", "Ultimatum", "UncutGems", "Forgemarks", "Verisium",
		"LineageSupportGems", "SoulCores",
	};

	private static readonly string[] NinjaStashTypes =
	{
		"UniqueArmours", "UniqueAccessories", "UniqueCharms", "UniqueWeapons",
		"UniqueJewels", "UniqueFlasks", "UniqueTablets",
	};

	private static readonly HashSet<string> GenericLookupNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"Charm", "Ring", "Belt", "Wand", "Staff", "Bow", "Spear", "Gloves", "Boots", "Helmet",
		"Shield", "Quiver", "Amulet", "Focus", "Body Armour", "Quarterstaff", "Sceptre", "Mace",
		"Map", "Idol", "Omen", "Gem", "Flask", "Currency", "Rune",
	};

	private static readonly Dictionary<string, string> DefaultPathBasenames = new(StringComparer.OrdinalIgnoreCase)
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
		["currencyupgradetoreroll"] = "Regal Orb",
	};

	private static readonly HttpClient Http = CreateHttpClient();

	private static readonly object Gate = new();

	private static Dictionary<string, double> flatPricesChaos = new(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, List<UniquePriceListing>> uniqueListingsByName = new(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, string> metadataPathToItemName = new(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, string> pathBasenameToItemName = new(StringComparer.OrdinalIgnoreCase);

	private static Dictionary<string, string> uniqueArtBasenameToItemName = new(StringComparer.OrdinalIgnoreCase);

	private static bool isFetching;

	private static bool isFailingOver;

	private static string pluginDir = string.Empty;

	private static string cacheFilePath = string.Empty;

	private static DateTime lastFetchTime = DateTime.MinValue;

	private static int configuredSource = SourcePoe2Scout;

	private static int activeSource = SourcePoe2Scout;

	private static string configuredLeague = LootValueSettings.DefaultLeague;

	private static int configuredRefreshMinutes = 5;

	private static double chaosPerDivine = 25.0;

	private static double chaosPerExalted = 0.125;

	private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

	internal static double ChaosPerExalted => chaosPerExalted;

	public static double DivineToExaltedRate { get; private set; } = 200.0;

	public static int LoadedItemCount { get; private set; }

	public static int MetadataIndexCount { get; private set; }

	public static int ActiveSource => activeSource;

	public static DateTime LastFetchUtc => lastFetchTime;

	public static bool IsFetching => isFetching;

	public static bool IsFailingOver => isFailingOver;

	public static bool IsUsingFallback => activeSource != configuredSource;

	public static string ActiveSourceName => SourceName(activeSource);

	private static HttpClient CreateHttpClient()
	{
		var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
		client.DefaultRequestHeaders.Add("User-Agent", "LootValue-GameHelper-Plugin");
		return client;
	}

	private static async Task<string?> TryGetStringAsync(string url, ProviderFetchState health)
	{
		if (new Uri(url).Host == "poe.ninja")
		{
			using var timeout = new CancellationTokenSource(RequestTimeout);
			using var reply = await GameHelper.Utils.PoeNinjaRequests.GetAsync(Http, url, timeout.Token).ConfigureAwait(false);
			if (reply == null)
			{
				health.RecordRateLimit();
				Console.WriteLine($"[LootValue] {url}: rate limited");
				return null;
			}
			if (!reply.IsSuccessStatusCode)
			{
				Console.WriteLine($"[LootValue] {url}: HTTP {(int)reply.StatusCode}");
				health.RecordFailure();
				return null;
			}
			var json = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
			if (!LooksLikeJson(json))
			{
				Console.WriteLine($"[LootValue] {url}: invalid JSON response");
				health.RecordFailure();
				return null;
			}
			health.RecordSuccess();
			return json;
		}

		using var requestCancellation = new CancellationTokenSource();
		var request = Http.GetStringAsync(url, requestCancellation.Token);
		var safeRequest = request.ContinueWith(
			static completedRequest =>
			{
				if (completedRequest.Status == TaskStatus.RanToCompletion)
				{
					return completedRequest.Result;
				}
				_ = completedRequest.Exception;
				return null;
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

		if (await Task.WhenAny(safeRequest, Task.Delay(RequestTimeout)).ConfigureAwait(false) != safeRequest)
		{
			requestCancellation.Cancel();
			health.RecordFailure();
			Console.WriteLine(
				$"[LootValue] {new Uri(url).Host} request timed out after " +
				$"{RequestTimeout.TotalSeconds:0}s ({health.ConsecutiveFailures}/2 consecutive failures).");
			return null;
		}

		var response = await safeRequest.ConfigureAwait(false);
		if (response == null)
		{
			health.RecordFailure();
			Console.WriteLine(
				$"[LootValue] {new Uri(url).Host} request failed " +
				$"({health.ConsecutiveFailures}/2 consecutive failures).");
		}
		else if (!LooksLikeJson(response))
		{
			health.RecordFailure();
			Console.WriteLine(
				$"[LootValue] {new Uri(url).Host} returned a non-JSON response " +
				$"({health.ConsecutiveFailures}/2 consecutive failures).");
			return null;
		}
		else
		{
			health.RecordSuccess();
		}

		return response;
	}

	private static bool LooksLikeJson(string response)
	{
		foreach (var character in response)
		{
			if (char.IsWhiteSpace(character)) continue;
			return character is '{' or '[' or '"';
		}
		return false;
	}

	public static void Configure(int priceSource, string league, int refreshIntervalMinutes)
	{
		var normalizedSource = priceSource == SourcePoeNinja ? SourcePoeNinja : SourcePoe2Scout;
		var normalizedLeague = string.IsNullOrWhiteSpace(league) ? LootValueSettings.DefaultLeague : league.Trim();
		if (normalizedSource != configuredSource ||
			!string.Equals(normalizedLeague, configuredLeague, StringComparison.OrdinalIgnoreCase))
		{
			activeSource = normalizedSource;
		}

		configuredSource = normalizedSource;
		configuredLeague = normalizedLeague;
		configuredRefreshMinutes = Math.Max(1, refreshIntervalMinutes);
	}

	public static void Initialize(string pluginDirectory)
	{
		pluginDir = pluginDirectory;
		cacheFilePath = Path.Combine(pluginDirectory, "price_cache.json");

		if (TryLoadCacheFromDisk())
		{
			if (NeedsPathIndexRebuild() ||
				DateTime.UtcNow - lastFetchTime >= TimeSpan.FromMinutes(configuredRefreshMinutes))
			{
				StartFetch();
			}
			return;
		}

		StartFetch();
	}

	public static void RefreshIfNeeded()
	{
		if (isFetching || string.IsNullOrEmpty(pluginDir)) return;
		if (DateTime.UtcNow - lastFetchTime < TimeSpan.FromMinutes(configuredRefreshMinutes)) return;
		StartFetch();
	}

	public static void ForceRefresh(string pluginDirectory, bool ignoreCooldown = false)
	{
		if (isFetching) return;
		if (!ignoreCooldown && DateTime.UtcNow - lastFetchTime < TimeSpan.FromSeconds(15)) return;
		pluginDir = pluginDirectory;
		cacheFilePath = Path.Combine(pluginDirectory, "price_cache.json");
		StartFetch();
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
		if (string.IsNullOrWhiteSpace(fullOrBasename)) return false;

		var fullKey = NormalizePathKey(fullOrBasename);
		if (fullKey.Length > 0 && metadataPathToItemName.TryGetValue(fullKey, out var value) && !string.IsNullOrWhiteSpace(value))
		{
			displayName = value;
			return true;
		}

		var baseSegment = ExtractPathBasename(fullOrBasename);
		var baseKey = NormalizeKey(baseSegment);
		if (baseKey.Length > 0)
		{
			if (metadataPathToItemName.TryGetValue(baseKey, out var value2) && !string.IsNullOrWhiteSpace(value2))
			{
				displayName = value2;
				return true;
			}
			if (DefaultPathBasenames.TryGetValue(baseKey, out var value3) && !string.IsNullOrWhiteSpace(value3))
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

	public static bool TryResolveUniqueDisplayName(string artBasename, out string displayName)
	{
		lock (Gate)
		{
			return TryResolveUniqueDisplayNameCore(artBasename, out displayName);
		}
	}

	private static bool TryResolveUniqueDisplayNameCore(string artBasename, out string displayName)
	{
		displayName = string.Empty;
		if (string.IsNullOrWhiteSpace(artBasename)) return false;

		var normalizedKey = NormalizeKey(artBasename);
		if (DefaultPathBasenames.TryGetValue(normalizedKey, out var defaultName))
		{
			displayName = defaultName;
			return true;
		}

		if (uniqueArtBasenameToItemName.TryGetValue(normalizedKey, out var uniqueName) &&
			!string.IsNullOrWhiteSpace(uniqueName))
		{
			displayName = uniqueName;
			return true;
		}

		if (pathBasenameToItemName.TryGetValue(normalizedKey, out var resolvedName) &&
			!string.IsNullOrWhiteSpace(resolvedName))
		{
			displayName = resolvedName;
			return true;
		}

		return false;
	}

	private static bool TryResolveDisplayNameCore(string? internalPathBasename, out string displayName)
	{
		if (TryResolveMetadataNameUnlocked(internalPathBasename, out displayName))
		{
			return true;
		}

		displayName = string.Empty;
		if (string.IsNullOrWhiteSpace(internalPathBasename)) return false;

		var key = NormalizeKey(internalPathBasename);
		if (key.Length > 0 && pathBasenameToItemName.TryGetValue(key, out var resolvedName) &&
			!string.IsNullOrWhiteSpace(resolvedName))
		{
			displayName = resolvedName;
			return true;
		}

		return false;
	}

	public static bool ContainsAsciiLetters(string? text)
	{
		if (string.IsNullOrWhiteSpace(text)) return false;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) return true;
		}
		return false;
	}

	public static bool IsGenericLookupName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name)) return true;
		var trimmed = name.Trim();
		if (trimmed.Length < 4 || !ContainsAsciiLetters(trimmed)) return true;
		if (GenericLookupNames.Contains(trimmed)) return true;
		if (trimmed.StartsWith("Item ", StringComparison.Ordinal)) return true;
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
		if (string.IsNullOrWhiteSpace(name)) return false;

		var key = NormalizeKey(name);
		if (key.Length == 0) return false;

		if (flatPricesChaos.ContainsKey(key) || uniqueListingsByName.ContainsKey(key)) return true;
		var pathKey = NormalizePathKey(name);
		return pathKey.Length > 0 && pathKey != key && flatPricesChaos.ContainsKey(pathKey);
	}

	public static double GetDivineValue(PoeNinjaPrice price)
	{
		if (price == null) return 0;
		double divRate = GetChaosPerDivine();
		if (divRate <= 0) return 0;
		return price.PriceChaos / divRate;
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
		if (price == null) return (0, "divine");

		double divRate;
		double exRate;
		lock (Gate)
		{
			divRate = chaosPerDivine;
			exRate = chaosPerExalted;
		}

		if (displayCurrency == 2)
			return (Math.Round(price.PriceChaos, 1), "chaos");

		if (displayCurrency == 1)
		{
			var ex = exRate > 0 ? price.PriceChaos / exRate : price.Price;
			return (Math.Round(ex, 1), "ex");
		}

		var div = divRate > 0 ? price.PriceChaos / divRate : price.Price;
		return (Math.Round(div, 3), "divine");
	}

	public static PoeNinjaPrice? GetPrice(
		string itemName,
		IReadOnlyList<string>? mods = null,
		string? internalPathBasename = null,
		string? fullItemPath = null,
		string? scoutText = null,
		string? baseType = null)
	{
		if (string.IsNullOrWhiteSpace(itemName) &&
			string.IsNullOrWhiteSpace(internalPathBasename) &&
			string.IsNullOrWhiteSpace(fullItemPath) &&
			string.IsNullOrWhiteSpace(scoutText) &&
			(mods == null || mods.Count == 0))
		{
			return null;
		}

		lock (Gate)
		{
			foreach (var candidate in BuildNameCandidates(itemName, internalPathBasename, fullItemPath, scoutText, baseType))
			{
				if (!HasPriceDataForNameUnlocked(candidate))
				{
					continue;
				}

				var direct = LookupPrice(candidate, mods);
				if (direct != null) return direct;

				if (mods != null && mods.Count > 0)
				{
					var byMods = LookupByModsForName(candidate, mods);
					if (byMods != null) return byMods;
				}
			}

			return null;
		}
	}

	private static List<string> BuildNameCandidates(
		string itemName,
		string? internalPathBasename,
		string? fullItemPath,
		string? scoutText,
		string? baseType)
	{
		var candidates = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		void add(string? value)
		{
			if (string.IsNullOrWhiteSpace(value)) return;
			var trimmed = value.Trim();
			if (IsGenericLookupName(trimmed)) return;
			if (seen.Add(trimmed)) candidates.Add(trimmed);
		}

		void addRaw(string? value)
		{
			if (string.IsNullOrWhiteSpace(value)) return;
			var trimmed = value.Trim();
			if (ContainsAsciiLetters(trimmed) && seen.Add(trimmed)) candidates.Add(trimmed);
		}

		void addVariantCandidates(string? name)
		{
			if (string.IsNullOrWhiteSpace(name)) return;
			var trimmedName = name.Trim();
			if (IsGenericLookupName(trimmedName)) return;

			if (!string.IsNullOrWhiteSpace(baseType))
			{
				var trimmedBase = baseType.Trim();
				if (trimmedBase.Contains("Runeforged", StringComparison.OrdinalIgnoreCase))
					add($"{trimmedName} Runeforged");
				else if (trimmedBase.Contains("Runemastered", StringComparison.OrdinalIgnoreCase))
					add($"{trimmedName} Runemastered");
				else if (fullItemPath?.Contains("Verisium", StringComparison.OrdinalIgnoreCase) == true)
				{
					var forged = $"{trimmedName} Runeforged";
					var mastered = $"{trimmedName} Runemastered";
					var hasForged = flatPricesChaos.ContainsKey(NormalizeKey(forged));
					if (hasForged != flatPricesChaos.ContainsKey(NormalizeKey(mastered)))
						add(hasForged ? forged : mastered);
				}

				if (ContainsAsciiLetters(trimmedBase))
				{
					var withBase = $"{trimmedName} {trimmedBase}";
					if (!trimmedName.EndsWith($" {trimmedBase}", StringComparison.OrdinalIgnoreCase) &&
						flatPricesChaos.ContainsKey(NormalizeKey(withBase)))
					{
						add(withBase);
					}
				}
			}
			else if (fullItemPath?.Contains("Verisium", StringComparison.OrdinalIgnoreCase) == true)
			{
				var forged = $"{trimmedName} Runeforged";
				var mastered = $"{trimmedName} Runemastered";
				var hasForged = flatPricesChaos.ContainsKey(NormalizeKey(forged));
				if (hasForged != flatPricesChaos.ContainsKey(NormalizeKey(mastered)))
					add(hasForged ? forged : mastered);
			}
		}

		void addPathBasename(string? basename)
		{
			if (string.IsNullOrWhiteSpace(basename)) return;
			if (TryResolveMetadataNameUnlocked(basename, out var metaMapped))
			{
				addVariantCandidates(metaMapped);
				add(metaMapped);
			}
			else if (TryResolveDisplayNameCore(basename, out var mapped))
			{
				addVariantCandidates(mapped);
				add(mapped);
			}
			add(basename);
		}

		// 1. Language-independent full Metadata path / BaseItemTypeId first
		if (!string.IsNullOrWhiteSpace(fullItemPath))
		{
			if (TryResolveMetadataNameUnlocked(fullItemPath, out var metaName))
			{
				addVariantCandidates(metaName);
				add(metaName);
			}
			addRaw(fullItemPath);
		}
		addPathBasename(internalPathBasename);

		// 2. Display name & scout text (when ASCII English)
		addVariantCandidates(itemName);
		addVariantCandidates(scoutText);
		add(scoutText);

		if (!string.IsNullOrWhiteSpace(fullItemPath))
		{
			var segments = fullItemPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
			for (int i = segments.Length - 1; i >= 0; i--)
				addPathBasename(segments[i]);
		}

		add(itemName);
		return candidates;
	}

	private static PoeNinjaPrice? LookupPrice(string itemName, IReadOnlyList<string>? mods)
	{
		if (string.IsNullOrWhiteSpace(itemName)) return null;

		var key = NormalizeKey(itemName);
		var chaosFromUnique = 0.0;
		if (uniqueListingsByName.TryGetValue(key, out var listings) && listings.Count > 0)
		{
			chaosFromUnique = ResolveUniquePrice(listings, mods);
		}

		flatPricesChaos.TryGetValue(key, out var chaosFromFlat);
		if (chaosFromFlat <= 0)
		{
			var pathKey = NormalizePathKey(itemName);
			if (pathKey.Length > 0 && pathKey != key)
			{
				flatPricesChaos.TryGetValue(pathKey, out chaosFromFlat);
			}
		}

		var chaos = Math.Max(chaosFromUnique, chaosFromFlat);
		if (chaos > 0) return FromChaos(chaos);

		return null;
	}

	private static PoeNinjaPrice? LookupByModsForName(string itemName, IReadOnlyList<string> mods)
	{
		if (string.IsNullOrWhiteSpace(itemName) || mods == null || mods.Count == 0) return null;
		if (!uniqueListingsByName.TryGetValue(NormalizeKey(itemName), out var listings) || listings.Count == 0)
			return null;

		var best = PickBestListingByMods(listings, mods);
		if (best == null) return null;

		flatPricesChaos.TryGetValue(NormalizeKey(itemName), out var chaosFromFlat);
		var chaos = Math.Max(best.PriceChaos, chaosFromFlat);
		return chaos > 0 ? FromChaos(chaos) : null;
	}

	private static double ResolveUniquePrice(List<UniquePriceListing> listings, IReadOnlyList<string>? mods)
	{
		if (listings == null || listings.Count == 0) return 0;

		if (mods != null && mods.Count > 0)
		{
			var best = PickBestListingByMods(listings, mods);
			if (best != null)
				return best.PriceChaos;

			return GetMedianListingPrice(listings);
		}

		return GetMedianListingPrice(listings);
	}

	private static double GetMedianListingPrice(IEnumerable<UniquePriceListing> listings)
	{
		var prices = new List<double>();
		foreach (var listing in listings)
		{
			if (listing.PriceChaos > 0)
				prices.Add(listing.PriceChaos);
		}

		if (prices.Count == 0) return 0;

		prices.Sort();
		return prices[prices.Count / 2];
	}

	private static UniquePriceListing? PickBestListingByMods(
		IEnumerable<UniquePriceListing> listings,
		IReadOnlyList<string> mods)
	{
		UniquePriceListing? best = null;
		var bestScore = 0;
		foreach (var listing in listings)
		{
			var score = ScoreModMatch(mods, listing.ExplicitMods);
			if (score > bestScore)
			{
				bestScore = score;
				best = listing;
			}
		}

		var threshold = mods.Count >= 4 ? 2 : 3;
		return best != null && bestScore >= threshold ? best : null;
	}

	private static int ScoreModMatch(IReadOnlyList<string> itemMods, IReadOnlyList<string> listingMods)
	{
		if (itemMods == null || listingMods == null || itemMods.Count == 0 || listingMods.Count == 0)
			return 0;

		var score = 0;
		foreach (var itemMod in itemMods)
		{
			var itemNorm = NormalizeMod(itemMod);
			if (itemNorm.Length < 4) continue;

			foreach (var listingMod in listingMods)
			{
				var listingNorm = NormalizeMod(listingMod);
				if (listingNorm == itemNorm)
				{
					score += 3;
					break;
				}

				if (listingNorm.Contains(itemNorm, StringComparison.Ordinal) || itemNorm.Contains(listingNorm, StringComparison.Ordinal))
				{
					score += 2;
					break;
				}

				var itemNums = ExtractNumbers(itemMod);
				var listNums = ExtractNumbers(listingMod);
				if (itemNums.Count > 0 && itemNums.SequenceEqual(listNums))
				{
					score += 1;
					break;
				}
			}
		}

		return score;
	}

	private static List<int> ExtractNumbers(string text)
	{
		var nums = new List<int>();
		foreach (Match m in Regex.Matches(text ?? string.Empty, @"-?\d+"))
		{
			if (int.TryParse(m.Value, out var n)) nums.Add(n);
		}
		return nums;
	}

	private static string NormalizeMod(string mod)
	{
		if (string.IsNullOrWhiteSpace(mod)) return string.Empty;
		var s = mod.ToLowerInvariant();
		s = Regex.Replace(s, @"\s+", " ").Trim();
		return s;
	}

	private static PoeNinjaPrice? FromChaos(double chaosValue)
	{
		if (chaosValue <= 0 || !double.IsFinite(chaosValue)) return null;

		var price = new PoeNinjaPrice { PriceChaos = chaosValue };

		if (chaosPerDivine > 0 && chaosValue >= chaosPerDivine)
		{
			price.Price = chaosValue / chaosPerDivine;
			price.Currency = "divine";
			return price;
		}

		if (chaosPerExalted > 0 && chaosValue >= chaosPerExalted)
		{
			price.Price = chaosValue / chaosPerExalted;
			price.Currency = "ex";
			return price;
		}

		price.Price = chaosValue;
		price.Currency = "chaos";
		return price;
	}

	private static bool NeedsPathIndexRebuild()
	{
		lock (Gate)
		{
			return ((metadataPathToItemName.Count == 0 || pathBasenameToItemName.Count == 0) &&
					(flatPricesChaos.Count > 0 || uniqueListingsByName.Count > 0)) ||
				   (uniqueArtBasenameToItemName.Count == 0 && uniqueListingsByName.Count > 0);
		}
	}

	private static void StartFetch()
	{
		if (isFetching) return;
		isFailingOver = false;
		isFetching = true;
		Task.Run(FetchPricesAsync);
	}

	private static async Task FetchPricesAsync()
	{
		try
		{
			var flat = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			var uniques = new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);
			var metadataNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var pathNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var uniqueArtNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			double divChaos = chaosPerDivine;
			double exChaos = chaosPerExalted;
			var source = activeSource;

			var result = await FetchProviderAsync(
				source, flat, uniques, metadataNames, pathNames, uniqueArtNames, divChaos, exChaos).ConfigureAwait(false);
			if (!result.Success)
			{
				var fallbackSource = source == SourcePoe2Scout ? SourcePoeNinja : SourcePoe2Scout;
				activeSource = fallbackSource;
				isFailingOver = true;
				Console.WriteLine(
					$"[LootValue] {SourceName(source)} returned no usable prices or failed repeatedly; " +
					$"switching automatically to {SourceName(fallbackSource)}.");

				flat = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
				uniques = new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);
				metadataNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				pathNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				uniqueArtNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				result = await FetchProviderAsync(
					fallbackSource, flat, uniques, metadataNames, pathNames, uniqueArtNames, divChaos, exChaos).ConfigureAwait(false);
			}

			if (!result.Success)
			{
				return;
			}

			divChaos = result.Rates.DivChaos;
			exChaos = result.Rates.ExChaos;

			lock (Gate)
			{
				flatPricesChaos = flat;
				uniqueListingsByName = uniques;
				metadataPathToItemName = metadataNames;
				pathBasenameToItemName = pathNames;
				uniqueArtBasenameToItemName = uniqueArtNames;
				if (divChaos > 0 && double.IsFinite(divChaos))
					chaosPerDivine = divChaos;
				if (exChaos > 0 && double.IsFinite(exChaos) && exChaos < chaosPerDivine)
					chaosPerExalted = exChaos;
				if (chaosPerExalted > 0)
					DivineToExaltedRate = chaosPerDivine / chaosPerExalted;
				LoadedItemCount = flat.Count + uniques.Values.Sum(v => v.Count);
				MetadataIndexCount = metadataPathToItemName.Count;
				lastFetchTime = DateTime.UtcNow;
			}

			SaveCacheToDisk();
		}
		catch (Exception error)
		{
			LogFetchError(error);
		}
		finally
		{
			isFailingOver = false;
			isFetching = false;
		}
	}

	private static async Task<ProviderResult> FetchProviderAsync(
		int source,
		Dictionary<string, double> flat,
		Dictionary<string, List<UniquePriceListing>> uniques,
		Dictionary<string, string> metadataNames,
		Dictionary<string, string> pathNames,
		Dictionary<string, string> uniqueArtNames,
		double divChaos,
		double exChaos)
	{
		var health = new ProviderFetchState();
		RatePair rates;
		if (source == SourcePoe2Scout)
		{
			rates = await FetchFromScoutAsync(
				flat, uniques, metadataNames, pathNames, uniqueArtNames, divChaos, exChaos, health).ConfigureAwait(false);

			if (!health.FailedRepeatedly && HasUsablePrices(flat, uniques))
			{
				var mergeHealth = new ProviderFetchState();
				rates = await FetchNinjaStashOverviewsAsync(
					flat, pathNames, uniqueArtNames, rates.DivChaos, rates.ExChaos, mergeHealth).ConfigureAwait(false);
				if (!mergeHealth.FailedRepeatedly)
				{
					rates = await FetchNinjaExchangeOverviewsAsync(
						flat, pathNames, rates.DivChaos, rates.ExChaos, mergeHealth, onlyIfMissing: true, preserveRates: true).ConfigureAwait(false);
				}
			}
		}
		else
		{
			rates = await FetchFromNinjaAsync(
				flat, pathNames, uniqueArtNames, divChaos, exChaos, health).ConfigureAwait(false);
			if (!health.FailedRepeatedly && HasUsablePrices(flat, uniques))
			{
				await FetchScoutMetadataNamesOnlyAsync(metadataNames, pathNames).ConfigureAwait(false);
			}
		}

		var success = !health.FailedRepeatedly &&
					  health.SuccessfulRequests > 0 &&
					  HasUsablePrices(flat, uniques);
		return new ProviderResult(rates, success);
	}

	private static bool HasUsablePrices(
		Dictionary<string, double> flat,
		Dictionary<string, List<UniquePriceListing>> uniques) =>
		flat.Count > 0 || uniques.Values.Any(list => list.Count > 0);

	private readonly struct ProviderResult
	{
		public ProviderResult(RatePair rates, bool success)
		{
			this.Rates = rates;
			this.Success = success;
		}

		public RatePair Rates { get; }

		public bool Success { get; }
	}

	private readonly struct RatePair
	{
		public RatePair(double divChaos, double exChaos)
		{
			this.DivChaos = divChaos;
			this.ExChaos = exChaos;
		}

		public double DivChaos { get; }

		public double ExChaos { get; }
	}

	private static async Task<RatePair> FetchFromScoutAsync(
		Dictionary<string, double> flat,
		Dictionary<string, List<UniquePriceListing>> uniques,
		Dictionary<string, string> metadataNames,
		Dictionary<string, string> pathNames,
		Dictionary<string, string> uniqueArtNames,
		double divChaos,
		double exChaos,
		ProviderFetchState health)
	{
		var league = Uri.EscapeDataString(configuredLeague);
		var rates = await UpdateScoutRatesAsync(league, divChaos, exChaos, health).ConfigureAwait(false);
		divChaos = rates.DivChaos;
		exChaos = rates.ExChaos;

		if (health.FailedRepeatedly)
		{
			return rates;
		}

		foreach (var category in ScoutCurrencyCategories)
		{
			await FetchScoutCurrencyCategoryAsync(league, category, flat, metadataNames, pathNames, health, writePrices: true).ConfigureAwait(false);
			if (health.FailedRepeatedly) return new RatePair(divChaos, exChaos);
		}

		foreach (var category in ScoutUniqueCategories)
		{
			await FetchScoutUniqueCategoryAsync(league, category, uniques, pathNames, uniqueArtNames, health).ConfigureAwait(false);
			if (health.FailedRepeatedly) return new RatePair(divChaos, exChaos);
		}

		return new RatePair(divChaos, exChaos);
	}

	private static async Task FetchScoutMetadataNamesOnlyAsync(
		Dictionary<string, string> metadataNames,
		Dictionary<string, string> pathNames)
	{
		var league = Uri.EscapeDataString(configuredLeague);
		var metaHealth = new ProviderFetchState();
		var dummyFlat = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		foreach (var category in ScoutCurrencyCategories)
		{
			await FetchScoutCurrencyCategoryAsync(league, category, dummyFlat, metadataNames, pathNames, metaHealth, writePrices: false).ConfigureAwait(false);
			if (metaHealth.FailedRepeatedly) break;
		}
	}

	private static async Task<RatePair> UpdateScoutRatesAsync(
		string leagueEscaped,
		double divChaos,
		double exChaos,
		ProviderFetchState health)
	{
		try
		{
			var json = await TryGetStringAsync($"{ScoutApiBaseUrl}/Leagues", health).ConfigureAwait(false);
			if (json != null)
			{
				var token = ParseScoutResponse(json);
				var leagues = token as JArray;
				if (leagues == null && token is JObject root)
				{
					leagues = root["value"] as JArray ?? root["Value"] as JArray;
				}

				if (leagues != null)
				{
					foreach (var league in leagues)
					{
						if (!string.Equals(league["Value"]?.ToString(), configuredLeague, StringComparison.OrdinalIgnoreCase))
							continue;

						var chaosDiv = league["ChaosDivinePrice"]?.Value<double?>() ?? 0;
						if (chaosDiv > 0) divChaos = chaosDiv;

						var divEx = league["DivinePrice"]?.Value<double?>() ?? 0;
						if (divEx > 0 && chaosDiv > 0)
							exChaos = chaosDiv / divEx;
						break;
					}
				}
			}
		}
		catch (Exception error)
		{
			LogFetchError(error);
		}

		if (health.FailedRepeatedly)
		{
			return new RatePair(divChaos, exChaos);
		}

		try
		{
			var url = $"{ScoutApiBaseUrl}/Leagues/{leagueEscaped}/Currencies/ByCategory?Category=currency&ReferenceCurrency=chaos&PerPage=250&Page=1";
			var json = await TryGetStringAsync(url, health).ConfigureAwait(false);
			if (json == null) return new RatePair(divChaos, exChaos);
			var items = (ParseScoutResponse(json) as JObject)?["Items"] as JArray;
			if (items != null)
			{
				foreach (var item in items)
				{
					var text = item["Text"]?.ToString();
					var apiId = item["ApiId"]?.ToString();
					var baseItemTypeId = item["BaseItemTypeId"]?.ToString();
					var price = item["CurrentPrice"]?.Value<double?>() ?? 0;
					if (price <= 0) continue;

					if (IsExactDivineOrb(text, apiId, baseItemTypeId))
						divChaos = price;
					else if (IsExactExaltedOrb(text, apiId, baseItemTypeId))
						exChaos = price;
				}
			}
		}
		catch (Exception error)
		{
			LogFetchError(error);
		}

		return new RatePair(divChaos, exChaos);
	}

	private static JToken ParseScoutResponse(string json)
	{
		var token = JToken.Parse(json);
		if (token.Type == JTokenType.String && token.Value<string>() is { } nestedJson)
		{
			token = JToken.Parse(nestedJson);
		}
		return token;
	}

	private static async Task FetchScoutCurrencyCategoryAsync(
		string leagueEscaped,
		string category,
		Dictionary<string, double> flat,
		Dictionary<string, string> metadataNames,
		Dictionary<string, string> pathNames,
		ProviderFetchState health,
		bool writePrices = true)
	{
		var page = 1;
		var pages = 1;
		while (page <= pages)
		{
			try
			{
				var url = $"{ScoutApiBaseUrl}/Leagues/{leagueEscaped}/Currencies/ByCategory?Category={category}&ReferenceCurrency=chaos&PerPage=250&Page={page}";
				var json = await TryGetStringAsync(url, health).ConfigureAwait(false);
				if (json == null) break;
				if (ParseScoutResponse(json) is not JObject data) break;
				pages = data["Pages"]?.Value<int?>() ?? 1;

				if (data["Items"] is not JArray items) break;

				foreach (var item in items.OfType<JObject>())
				{
					var price = item["CurrentPrice"]?.Value<double?>() ?? 0;
					var text = item["Text"]?.ToString();
					var apiId = item["ApiId"]?.ToString();
					var baseItemTypeId = item["BaseItemTypeId"]?.ToString();
					var metadata = item["ItemMetadata"] as JObject;

					IndexMetadataName(metadataNames, baseItemTypeId, text);
					IndexPathName(pathNames, apiId, text, onlyIfMissing: !writePrices);
					IndexPathName(pathNames, ExtractIconBasename(item["IconUrl"]?.ToString()), text, onlyIfMissing: !writePrices);

					if (writePrices && price > 0)
					{
						AddFlatPrice(flat, text, price);
						AddFlatPrice(flat, apiId, price);
						AddFlatPrice(flat, metadata?["name"]?.ToString(), price);
						var metaBaseType = metadata?["base_type"]?.ToString();
						if (!IsGenericLookupName(metaBaseType))
							AddFlatPrice(flat, metaBaseType, price);
						AddMetadataPathFlatPrice(flat, baseItemTypeId, price);
					}
				}
			}
			catch (Exception error)
			{
				LogFetchError(error);
				break;
			}

			page++;
		}
	}

	private static async Task FetchScoutUniqueCategoryAsync(
		string leagueEscaped,
		string category,
		Dictionary<string, List<UniquePriceListing>> uniques,
		Dictionary<string, string> pathNames,
		Dictionary<string, string> uniqueArtNames,
		ProviderFetchState health)
	{
		var page = 1;
		var pages = 1;
		while (page <= pages)
		{
			try
			{
				var url = $"{ScoutApiBaseUrl}/Leagues/{leagueEscaped}/Uniques/ByCategory?Category={category}&ReferenceCurrency=chaos&PerPage=250&Page={page}";
				var json = await TryGetStringAsync(url, health).ConfigureAwait(false);
				if (json == null) break;
				if (ParseScoutResponse(json) is not JObject data) break;
				pages = data["Pages"]?.Value<int?>() ?? 1;
				if (data["Items"] is not JArray items) break;

				foreach (var item in items.OfType<JObject>())
				{
					var price = item["CurrentPrice"]?.Value<double?>() ?? 0;
					if (price <= 0) continue;

					var metadata = item["ItemMetadata"] as JObject;
					var listing = new UniquePriceListing
					{
						Name = item["Name"]?.ToString() ?? string.Empty,
						Text = item["Text"]?.ToString() ?? string.Empty,
						BaseType = item["Type"]?.ToString() ?? metadata?["base_type"]?.ToString() ?? string.Empty,
						PriceChaos = price,
						ExplicitMods = CombineModLists(
							ReadScoutModList(metadata?["implicit_mods"]),
							ReadScoutModList(metadata?["explicit_mods"])),
					};

					AddUniqueListing(uniques, listing);
					var iconBasename = ExtractIconBasename(item["IconUrl"]?.ToString());
					IndexPathName(uniqueArtNames, iconBasename, listing.Name);
					IndexPathName(uniqueArtNames, listing.Name, listing.Name);
					IndexPathName(pathNames, iconBasename, listing.Name);
					IndexPathName(pathNames, listing.Name, listing.Name);
				}
			}
			catch (Exception error)
			{
				LogFetchError(error);
				break;
			}

			page++;
		}
	}

	private static string SourceName(int source) => source == SourcePoeNinja ? "poe.ninja" : "poe2scout";

	private sealed class ProviderFetchState
	{
		private const int FailureThreshold = 2;

		public bool HasExchangeRates { get; set; }

		public int SuccessfulRequests { get; private set; }

		public int ConsecutiveFailures { get; private set; }

		public bool FailedRepeatedly => this.ConsecutiveFailures >= FailureThreshold;

		public void RecordSuccess()
		{
			this.SuccessfulRequests++;
			this.ConsecutiveFailures = 0;
		}

		public void RecordRateLimit() => this.ConsecutiveFailures = FailureThreshold;

		public void RecordFailure() => this.ConsecutiveFailures++;
	}

	private static List<string> ReadScoutModList(JToken? token)
	{
		var mods = new List<string>();
		if (token is not JArray entries) return mods;

		foreach (var entry in entries)
		{
			var description = entry switch
			{
				JValue { Type: JTokenType.String } value => value.Value<string>(),
				JObject value => value["description"]?.ToString(),
				_ => null,
			};

			if (!string.IsNullOrWhiteSpace(description))
				mods.Add(description.Trim());
		}

		return mods;
	}

	private static List<string> CombineModLists(IReadOnlyList<string>? first, IReadOnlyList<string>? second)
	{
		var mods = new List<string>();
		if (first != null) mods.AddRange(first);
		if (second != null) mods.AddRange(second);
		return mods;
	}

	private static void IndexMetadataName(Dictionary<string, string> metadataNames, string? baseItemTypeId, string? displayName)
	{
		if (string.IsNullOrWhiteSpace(baseItemTypeId) || string.IsNullOrWhiteSpace(displayName)) return;
		var fullKey = NormalizePathKey(baseItemTypeId);
		if (fullKey.Length > 0)
			metadataNames[fullKey] = displayName.Trim();
		var baseKey = NormalizeKey(ExtractPathBasename(baseItemTypeId));
		if (baseKey.Length > 0 && !metadataNames.ContainsKey(baseKey))
			metadataNames[baseKey] = displayName.Trim();
	}

	private static void AddMetadataPathFlatPrice(Dictionary<string, double> flat, string? baseItemTypeId, double price)
	{
		if (string.IsNullOrWhiteSpace(baseItemTypeId) || price <= 0 || !double.IsFinite(price)) return;
		var pathKey = NormalizePathKey(baseItemTypeId);
		if (pathKey.Length > 0 && (!flat.ContainsKey(pathKey) || flat[pathKey] < price))
			flat[pathKey] = price;
		var baseKey = NormalizeKey(ExtractPathBasename(baseItemTypeId));
		if (baseKey.Length > 0 && (!flat.ContainsKey(baseKey) || flat[baseKey] < price))
			flat[baseKey] = price;
	}

	private static void IndexPathName(
		Dictionary<string, string> pathNames,
		string? pathBasename,
		string? displayName,
		bool onlyIfMissing = false)
	{
		if (string.IsNullOrWhiteSpace(pathBasename) || string.IsNullOrWhiteSpace(displayName)) return;
		var norm = NormalizeKey(pathBasename);
		if (norm.Length == 0) return;
		if (onlyIfMissing && pathNames.ContainsKey(norm)) return;
		pathNames[norm] = displayName.Trim();
	}

	private static string ExtractPathBasename(string path)
	{
		int slash = path.LastIndexOfAny(new[] { '/', '\\' });
		return slash >= 0 && slash < path.Length - 1 ? path[(slash + 1)..] : path;
	}

	private static string ExtractIconBasename(string? iconUrl)
	{
		if (string.IsNullOrWhiteSpace(iconUrl)) return string.Empty;

		var withoutQuery = iconUrl.Split('?')[0];
		var file = withoutQuery.Split('/').LastOrDefault();
		if (string.IsNullOrWhiteSpace(file)) return string.Empty;

		file = Uri.UnescapeDataString(file);
		var dot = file.LastIndexOf('.');
		return dot > 0 ? file[..dot] : file;
	}

	private static void AddFlatPrice(
		Dictionary<string, double> flat,
		string? key,
		double price,
		bool onlyIfMissing = false)
	{
		if (string.IsNullOrWhiteSpace(key) || price <= 0 || !double.IsFinite(price)) return;
		var norm = NormalizeKey(key);
		if (norm.Length == 0) return;
		if (onlyIfMissing && flat.ContainsKey(norm)) return;
		if (!flat.ContainsKey(norm) || flat[norm] < price)
			flat[norm] = price;
	}

	private static void AddUniqueListing(Dictionary<string, List<UniquePriceListing>> uniques, UniquePriceListing listing)
	{
		if (string.IsNullOrWhiteSpace(listing.Name)) return;

		var addedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		void add(string key)
		{
			if (string.IsNullOrWhiteSpace(key)) return;
			var norm = NormalizeKey(key);
			if (norm.Length == 0 || !addedKeys.Add(norm)) return;
			if (!uniques.TryGetValue(norm, out var list))
			{
				list = new List<UniquePriceListing>();
				uniques[norm] = list;
			}
			list.Add(listing);
		}

		add(listing.Name);
		add(listing.Text);
		if (!string.IsNullOrWhiteSpace(listing.BaseType))
			add($"{listing.Name} {listing.BaseType}");
	}

	private static async Task<RatePair> FetchFromNinjaAsync(
		Dictionary<string, double> flat,
		Dictionary<string, string> pathNames,
		Dictionary<string, string> uniqueArtNames,
		double divChaos,
		double exChaos,
		ProviderFetchState health)
	{
		var rates = await FetchNinjaExchangeOverviewsAsync(
			flat, pathNames, divChaos, exChaos, health, onlyIfMissing: false, preserveRates: false).ConfigureAwait(false);
		if (health.FailedRepeatedly) return rates;

		return await FetchNinjaStashOverviewsAsync(
			flat, pathNames, uniqueArtNames, rates.DivChaos, rates.ExChaos, health).ConfigureAwait(false);
	}

	private static async Task<RatePair> FetchNinjaExchangeOverviewsAsync(
		Dictionary<string, double> flat,
		Dictionary<string, string> pathNames,
		double divChaos,
		double exChaos,
		ProviderFetchState health,
		bool onlyIfMissing,
		bool preserveRates)
	{
		var leagueParam = Uri.EscapeDataString(configuredLeague).Replace("%20", "+");

		foreach (var type in NinjaExchangeTypes)
		{
			var url = $"https://poe.ninja/poe2/api/economy/exchange/current/overview?league={leagueParam}&type={type}";
			var rates = await FetchNinjaExchangeApi(
				url, flat, pathNames, divChaos, exChaos, health, onlyIfMissing, preserveRates).ConfigureAwait(false);
			if (health.HasExchangeRates) preserveRates = true;
			divChaos = rates.DivChaos;
			exChaos = rates.ExChaos;
			if (health.FailedRepeatedly) break;
		}

		return new RatePair(divChaos, exChaos);
	}

	private static async Task<RatePair> FetchNinjaStashOverviewsAsync(
		Dictionary<string, double> flat,
		Dictionary<string, string> pathNames,
		Dictionary<string, string> uniqueArtNames,
		double divChaos,
		double exChaos,
		ProviderFetchState health)
	{
		var leagueParam = Uri.EscapeDataString(configuredLeague).Replace("%20", "+");

		foreach (var type in NinjaStashTypes)
		{
			var url = $"https://poe.ninja/poe2/api/economy/stash/current/item/overview?league={leagueParam}&type={type}";
			await FetchNinjaStashApi(
				url, flat, pathNames, uniqueArtNames, divChaos, exChaos, health).ConfigureAwait(false);
			if (health.FailedRepeatedly) break;
		}

		return new RatePair(divChaos, exChaos);
	}

	private static async Task<RatePair> FetchNinjaExchangeApi(
		string url,
		Dictionary<string, double> flat,
		Dictionary<string, string> pathNames,
		double divChaos,
		double exChaos,
		ProviderFetchState health,
		bool onlyIfMissing,
		bool preserveRates)
	{
		try
		{
			var response = await TryGetStringAsync(url, health).ConfigureAwait(false);
			if (response == null) return new RatePair(divChaos, exChaos);
			var data = JObject.Parse(response);

			var primaryCurrency = data["core"]?["primary"]?.ToString() ?? "divine";
			if (!preserveRates && primaryCurrency.Equals("divine", StringComparison.OrdinalIgnoreCase))
			{
				var chaosRate = data["core"]?["rates"]?["chaos"]?.Value<double>() ?? 0;
				var exaltedRate = data["core"]?["rates"]?["exalted"]?.Value<double>() ?? 0;
				if (chaosRate > 0 && exaltedRate > 0)
				{
					divChaos = chaosRate;
					exChaos = chaosRate / exaltedRate;
					health.HasExchangeRates = true;
				}
			}

			if (!preserveRates && !health.HasExchangeRates)
			{
				Console.WriteLine($"[LootValue] Missing exchange rates in {url}");
				health.RecordFailure();
				return new RatePair(divChaos, exChaos);
			}

			var idToName = new Dictionary<string, string>();
			var idToIcon = new Dictionary<string, string>();
			if (data["items"] is JArray itemsArray)
			{
				foreach (var item in itemsArray)
				{
					var id = item["id"]?.ToString();
					if (id == null) continue;
					var name = item["name"]?.ToString();
					if (name != null) idToName[id] = name;
					var icon = item["image"]?.ToString() ?? item["icon"]?.ToString();
					if (!string.IsNullOrEmpty(icon)) idToIcon[id] = icon;
				}
			}

			if (data["lines"] is JArray lines)
			{
				if (divChaos > 0) AddFlatPrice(flat, "Divine Orb", divChaos, onlyIfMissing);
				if (exChaos > 0) AddFlatPrice(flat, "Exalted Orb", exChaos, onlyIfMissing);
				AddFlatPrice(flat, "Chaos Orb", 1.0, onlyIfMissing);

				foreach (var line in lines)
				{
					var id = line["id"]?.ToString();
					if (id == null || !idToName.TryGetValue(id, out var name)) continue;

					var pval = line["primaryValue"]?.Value<double>() ?? 0.0;
					if (pval <= 0) continue;

					var chaos = PrimaryValueToChaos(pval, primaryCurrency, divChaos, exChaos);
					AddFlatPrice(flat, name, chaos, onlyIfMissing);
					if (idToIcon.TryGetValue(id, out var iconUrl))
						IndexPathName(pathNames, ExtractIconBasename(iconUrl), name, onlyIfMissing);
				}
			}
		}
		catch (Exception error)
		{
			health.RecordFailure();
			LogFetchError(error, url);
		}

		return new RatePair(divChaos, exChaos);
	}

	private static async Task FetchNinjaStashApi(
		string url,
		Dictionary<string, double> flat,
		Dictionary<string, string> pathNames,
		Dictionary<string, string> uniqueArtNames,
		double divChaos,
		double exChaos,
		ProviderFetchState health)
	{
		try
		{
			var response = await TryGetStringAsync(url, health).ConfigureAwait(false);
			if (response == null) return;
			var data = JObject.Parse(response);

			var primaryCurrency = data["core"]?["primary"]?.ToString() ?? "exalted";
			if (data["lines"] is JArray lines)
			{
				var baseTypesByName = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
				foreach (var line in lines)
				{
					var lineName = line["name"]?.ToString();
					var lineBase = line["baseType"]?.ToString() ?? string.Empty;
					if (string.IsNullOrEmpty(lineName) || string.IsNullOrEmpty(lineBase) || IsRunicVariant(lineBase))
						continue;

					if (!baseTypesByName.TryGetValue(lineName, out var bases))
					{
						bases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
						baseTypesByName[lineName] = bases;
					}
					bases.Add(lineBase);
				}

				foreach (var line in lines)
				{
					var name = line["name"]?.ToString();
					var baseType = line["baseType"]?.ToString() ?? string.Empty;
					var pval = line["primaryValue"]?.Value<double>() ?? 0.0;
					if (string.IsNullOrEmpty(name) || pval <= 0) continue;

					var isMultiBase = baseTypesByName.TryGetValue(name, out var bases) && bases.Count > 1;
					var chaos = PrimaryValueToChaos(pval, primaryCurrency, divChaos, exChaos);
					var cacheKey = BuildStashCacheKey(name, baseType, isMultiBase);
					AddFlatPrice(flat, cacheKey, chaos);

					var artDisplayName = isMultiBase && !IsRunicVariant(baseType) ? cacheKey : name;
					var icon = line["icon"]?.ToString() ?? line["image"]?.ToString();
					var iconBasename = ExtractIconBasename(icon);
					IndexPathName(uniqueArtNames, iconBasename, artDisplayName);
					IndexPathName(pathNames, iconBasename, artDisplayName);
				}
			}
		}
		catch (Exception error)
		{
			health.RecordFailure();
			LogFetchError(error, url);
		}
	}

	private static void LogFetchError(Exception error, [CallerMemberName] string operation = "")
	{
		Console.WriteLine($"[LootValue] {operation} failed ({error.GetType().Name}): {error.Message}");
	}

	internal static bool IsExactDivineOrb(string? text, string? apiId, string? baseItemTypeId)
	{
		if (!string.IsNullOrWhiteSpace(text) && string.Equals(text.Trim(), "Divine Orb", StringComparison.OrdinalIgnoreCase))
			return true;
		if (!string.IsNullOrWhiteSpace(apiId) && string.Equals(apiId.Trim(), "divine", StringComparison.OrdinalIgnoreCase))
			return true;
		if (!string.IsNullOrWhiteSpace(baseItemTypeId) && string.Equals(baseItemTypeId.Trim(), "Metadata/Items/Currency/CurrencyModValues", StringComparison.OrdinalIgnoreCase))
			return true;
		return false;
	}

	internal static bool IsExactExaltedOrb(string? text, string? apiId, string? baseItemTypeId)
	{
		if (!string.IsNullOrWhiteSpace(text) && string.Equals(text.Trim(), "Exalted Orb", StringComparison.OrdinalIgnoreCase))
			return true;
		if (!string.IsNullOrWhiteSpace(apiId) && string.Equals(apiId.Trim(), "exalted", StringComparison.OrdinalIgnoreCase))
			return true;
		if (!string.IsNullOrWhiteSpace(baseItemTypeId) && string.Equals(baseItemTypeId.Trim(), "Metadata/Items/Currency/CurrencyAddModToRare", StringComparison.OrdinalIgnoreCase))
			return true;
		return false;
	}

	private static bool IsRunicVariant(string baseType) =>
		baseType.Contains("Runeforged", StringComparison.OrdinalIgnoreCase) ||
		baseType.Contains("Runemastered", StringComparison.OrdinalIgnoreCase);

	internal static double PrimaryValueToChaos(double value, string primaryCurrency, double divChaos, double exChaos)
	{
		if (primaryCurrency.Equals("chaos", StringComparison.OrdinalIgnoreCase)) return value;
		if (primaryCurrency.Equals("divine", StringComparison.OrdinalIgnoreCase))
			return value * (divChaos > 0 ? divChaos : 1.0);

		return value * (exChaos > 0 ? exChaos : 0.125);
	}

	private static string BuildStashCacheKey(string name, string baseType, bool isMultiBase = false)
	{
		if (baseType.Contains("Runeforged", StringComparison.OrdinalIgnoreCase))
			return $"{name} Runeforged";

		if (baseType.Contains("Runemastered", StringComparison.OrdinalIgnoreCase))
			return $"{name} Runemastered";

		if (isMultiBase && !string.IsNullOrWhiteSpace(baseType))
			return $"{name} {baseType.Trim()}";

		return name;
	}

	internal static string NormalizeKey(string key)
	{
		if (string.IsNullOrWhiteSpace(key)) return string.Empty;
		return Regex.Replace(key.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "");
	}

	internal static string NormalizePathKey(string path)
	{
		if (string.IsNullOrWhiteSpace(path)) return string.Empty;
		var trimmed = path.Trim().Replace('\\', '/').ToLowerInvariant();
		if (!trimmed.Contains('/')) return NormalizeKey(trimmed);
		return Regex.Replace(trimmed, @"[^a-z0-9/]+", "");
	}

	private static bool TryLoadCacheFromDisk()
	{
		if (string.IsNullOrEmpty(cacheFilePath) || !File.Exists(cacheFilePath)) return false;

		try
		{
			var snapshot = JsonConvert.DeserializeObject<PriceCacheSnapshot>(File.ReadAllText(cacheFilePath));
			if (snapshot == null || snapshot.CacheVersion != CacheSchemaVersion || snapshot.FlatPricesChaos == null)
			{
				DeleteCacheFromDisk();
				return false;
			}

			if (snapshot.PriceSource != configuredSource) return false;
			if (!string.Equals(snapshot.League, configuredLeague, StringComparison.OrdinalIgnoreCase)) return false;
			if (snapshot.ChaosPerDivine <= 0 || snapshot.ChaosPerExalted <= 0 || snapshot.ChaosPerExalted >= snapshot.ChaosPerDivine)
			{
				DeleteCacheFromDisk();
				return false;
			}

			lock (Gate)
			{
				flatPricesChaos = new Dictionary<string, double>(snapshot.FlatPricesChaos, StringComparer.OrdinalIgnoreCase);
				uniqueListingsByName = snapshot.UniqueListings != null
					? new Dictionary<string, List<UniquePriceListing>>(snapshot.UniqueListings, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);
				metadataPathToItemName = snapshot.MetadataPathToItemName != null
					? new Dictionary<string, string>(snapshot.MetadataPathToItemName, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				pathBasenameToItemName = snapshot.PathBasenameToItemName != null
					? new Dictionary<string, string>(snapshot.PathBasenameToItemName, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				uniqueArtBasenameToItemName = snapshot.UniqueArtBasenameToItemName != null
					? new Dictionary<string, string>(snapshot.UniqueArtBasenameToItemName, StringComparer.OrdinalIgnoreCase)
					: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				activeSource = snapshot.ActiveSource;
				chaosPerDivine = snapshot.ChaosPerDivine;
				chaosPerExalted = snapshot.ChaosPerExalted;
				DivineToExaltedRate = chaosPerDivine / chaosPerExalted;
				lastFetchTime = snapshot.LastFetchUtc;
				LoadedItemCount = flatPricesChaos.Count + uniqueListingsByName.Values.Sum(v => v.Count);
				MetadataIndexCount = metadataPathToItemName.Count;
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
		if (string.IsNullOrEmpty(cacheFilePath)) return;

		try
		{
			PriceCacheSnapshot snapshot;
			lock (Gate)
			{
				snapshot = new PriceCacheSnapshot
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
					PathBasenameToItemName = new Dictionary<string, string>(pathBasenameToItemName, StringComparer.OrdinalIgnoreCase),
					UniqueArtBasenameToItemName = new Dictionary<string, string>(uniqueArtBasenameToItemName, StringComparer.OrdinalIgnoreCase),
				};
			}

			string tmpPath = cacheFilePath + ".tmp";
			File.WriteAllText(tmpPath, JsonConvert.SerializeObject(snapshot, Formatting.Indented));
			File.Move(tmpPath, cacheFilePath, overwrite: true);
		}
		catch
		{
		}
	}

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
			DivineToExaltedRate = exChaos > 0.0 ? divChaos / exChaos : 0.0;
			flatPricesChaos = new Dictionary<string, double>(flat, StringComparer.OrdinalIgnoreCase);
			metadataPathToItemName = metadataNames != null
				? new Dictionary<string, string>(metadataNames, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			pathBasenameToItemName = artNames != null
				? new Dictionary<string, string>(artNames, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			uniqueArtBasenameToItemName = artNames != null
				? new Dictionary<string, string>(artNames, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			uniqueListingsByName = uniques != null
				? new Dictionary<string, List<UniquePriceListing>>(uniques, StringComparer.OrdinalIgnoreCase)
				: new Dictionary<string, List<UniquePriceListing>>(StringComparer.OrdinalIgnoreCase);
			LoadedItemCount = flatPricesChaos.Count + uniqueListingsByName.Values.Sum(v => v.Count);
			MetadataIndexCount = metadataPathToItemName.Count;
			lastFetchTime = DateTime.UtcNow;
		}
	}
}
