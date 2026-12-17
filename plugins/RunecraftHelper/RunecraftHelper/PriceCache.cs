using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RunecraftHelper;

public sealed class PriceCache
{
	private sealed class PriceCacheDto
	{
		public DateTime LastSyncUtc { get; set; }

		public double DivineToExaltedRate { get; set; }

		public double ChaosToExaltedRate { get; set; }

		public string League { get; set; } = string.Empty;

		public Dictionary<string, double> Prices { get; set; } = new Dictionary<string, double>();

		public Dictionary<string, double> ArtPrices { get; set; } = new Dictionary<string, double>();

		public Dictionary<string, string> ArtNames { get; set; } = new Dictionary<string, string>();
	}

	private static readonly string[] OverviewTypes = new string[7] { "Currency", "UncutGems", "Runes", "Idols", "Verisium", "Expedition", "Ritual" };

	private static readonly HttpClient http = CreateHttpClient();

	private readonly object gate = new object();

	private Dictionary<string, double> pricesExalted = new Dictionary<string, double>(StringComparer.Ordinal);

	private Dictionary<string, double> pricesByArt = new Dictionary<string, double>(StringComparer.Ordinal);

	private Dictionary<string, string> namesByArt = new Dictionary<string, string>(StringComparer.Ordinal);

	public PriceSyncStatus Status { get; private set; }

	public DateTime LastSyncUtc { get; private set; } = DateTime.MinValue;

	public string LastError { get; private set; } = string.Empty;

	public double DivineToExaltedRate { get; private set; }

	public double ChaosToExaltedRate { get; private set; }

	public int PriceCount
	{
		get
		{
			lock (gate)
			{
				return pricesExalted.Count;
			}
		}
	}

	private static void ReadRates(JObject parsed, out double baseToEx, out double divToEx, out double chaosToEx)
	{
		JToken jToken = parsed["core"];
		JToken rates = jToken?["rates"];
		object obj;
		if (jToken == null)
		{
			obj = null;
		}
		else
		{
			JToken? jToken2 = jToken["primary"];
			obj = ((jToken2 != null) ? jToken2.Value<string>() : null);
		}
		if (obj == null)
		{
			obj = string.Empty;
		}
		string primary = (string)obj;
		baseToEx = Per("exalted");
		double num = Per("divine");
		divToEx = ((num > 0.0) ? (baseToEx / num) : 0.0);
		double num2 = Per("chaos");
		chaosToEx = ((num2 > 0.0) ? (baseToEx / num2) : 0.0);
		double Per(string ccy)
		{
			if (!string.Equals(primary, ccy, StringComparison.OrdinalIgnoreCase))
			{
				JToken jToken3 = rates;
				double? num3;
				if (jToken3 == null)
				{
					num3 = null;
				}
				else
				{
					JToken? jToken4 = jToken3[ccy];
					num3 = ((jToken4 != null) ? new double?(jToken4.Value<double>()) : ((double?)null));
				}
				double? num4 = num3;
				return num4.GetValueOrDefault();
			}
			return 1.0;
		}
	}

	private static HttpClient CreateHttpClient()
	{
		HttpClient httpClient = new HttpClient();
		httpClient.Timeout = TimeSpan.FromSeconds(30L);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("RunecraftHelper/1.0 (gamehelper2-fork plugin)");
		return httpClient;
	}

	public bool TryGetExaltedPrice(string itemName, out double exaltedPrice)
	{
		exaltedPrice = 0.0;
		if (string.IsNullOrEmpty(itemName))
		{
			return false;
		}
		string text = Normalize(itemName);
		if (text.Length == 0)
		{
			return false;
		}
		lock (gate)
		{
			return pricesExalted.TryGetValue(text, out exaltedPrice);
		}
	}

	public bool TryGetPriceByArtId(string artId, out double exaltedPrice)
	{
		exaltedPrice = 0.0;
		if (string.IsNullOrEmpty(artId))
		{
			return false;
		}
		string text = Normalize(artId);
		if (text.Length == 0)
		{
			return false;
		}
		lock (gate)
		{
			return pricesByArt.TryGetValue(text, out exaltedPrice);
		}
	}

	public bool TryGetNameByArtId(string artId, out string name)
	{
		name = string.Empty;
		if (string.IsNullOrEmpty(artId))
		{
			return false;
		}
		string text = Normalize(artId);
		if (text.Length == 0)
		{
			return false;
		}
		lock (gate)
		{
			return namesByArt.TryGetValue(text, out name);
		}
	}

	public bool TryLoadFromDisk(string filePath, int ttlMinutes, string expectedLeague)
	{
		try
		{
			if (!File.Exists(filePath))
			{
				return false;
			}
			PriceCacheDto priceCacheDto = JsonConvert.DeserializeObject<PriceCacheDto>(File.ReadAllText(filePath));
			if (priceCacheDto == null || priceCacheDto.Prices == null)
			{
				return false;
			}
			if (!string.Equals(priceCacheDto.League ?? string.Empty, expectedLeague ?? string.Empty, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			lock (gate)
			{
				pricesExalted = new Dictionary<string, double>(priceCacheDto.Prices, StringComparer.Ordinal);
				pricesByArt = ((priceCacheDto.ArtPrices != null) ? new Dictionary<string, double>(priceCacheDto.ArtPrices, StringComparer.Ordinal) : new Dictionary<string, double>(StringComparer.Ordinal));
				namesByArt = ((priceCacheDto.ArtNames != null) ? new Dictionary<string, string>(priceCacheDto.ArtNames, StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal));
				DivineToExaltedRate = priceCacheDto.DivineToExaltedRate;
				ChaosToExaltedRate = priceCacheDto.ChaosToExaltedRate;
				LastSyncUtc = priceCacheDto.LastSyncUtc;
				Status = PriceSyncStatus.Ready;
			}
			return DateTime.UtcNow - LastSyncUtc <= TimeSpan.FromMinutes(Math.Max(1, ttlMinutes));
		}
		catch (Exception ex)
		{
			lock (gate)
			{
				LastError = "load failed: " + ex.Message;
			}
			return false;
		}
	}

	public void StartRefresh(string league, string filePath)
	{
		lock (gate)
		{
			if (Status == PriceSyncStatus.Syncing)
			{
				return;
			}
			Status = PriceSyncStatus.Syncing;
		}
		Task.Run(() => RefreshAsync(league, filePath));
	}

	private async Task RefreshAsync(string league, string filePath)
	{
		_ = 1;
		try
		{
			if (string.IsNullOrWhiteSpace(league))
			{
				throw new InvalidOperationException("League name is empty.");
			}
			Dictionary<string, double> aggregated = new Dictionary<string, double>(StringComparer.Ordinal);
			Dictionary<string, double> aggregatedArt = new Dictionary<string, double>(StringComparer.Ordinal);
			Dictionary<string, string> aggregatedArtNames = new Dictionary<string, string>(StringComparer.Ordinal);
			double divToEx = 0.0;
			double chaosToEx = 0.0;
			string leagueName = league.Trim();
			string leagueParam = Uri.EscapeDataString(leagueName).Replace("%20", "+");
			List<string> failedTypes = new List<string>();
			int typesOk = 0;
			int rowsTotal = 0;
			string[] overviewTypes = OverviewTypes;
			foreach (string type in overviewTypes)
			{
				try
				{
					string requestUri = "https://poe.ninja/poe2/api/economy/exchange/current/overview?league=" + leagueParam + "&type=" + type;
					using HttpResponseMessage resp = await http.GetAsync(requestUri).ConfigureAwait(continueOnCapturedContext: false);
					resp.EnsureSuccessStatusCode();
					JObject jObject = JObject.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false));
					typesOk++;
					rowsTotal += (jObject["lines"] as JArray)?.Count ?? 0;
					ReadRates(jObject, out var baseToEx, out var divToEx2, out var chaosToEx2);
					if (divToEx2 > 0.0)
					{
						divToEx = divToEx2;
					}
					if (chaosToEx2 > 0.0)
					{
						chaosToEx = chaosToEx2;
					}
					Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
					Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
					Dictionary<string, string> dictionary3 = new Dictionary<string, string>(StringComparer.Ordinal);
					if (jObject["items"] is JArray jArray)
					{
						foreach (JToken item in jArray)
						{
							JToken? jToken = item["id"];
							string text = ((jToken != null) ? jToken.Value<string>() : null);
							if (string.IsNullOrEmpty(text))
							{
								continue;
							}
							JToken? jToken2 = item["name"];
							string value = ((jToken2 != null) ? jToken2.Value<string>() : null);
							if (!string.IsNullOrEmpty(value))
							{
								dictionary[text] = value;
							}
							JToken? jToken3 = item["image"];
							string text2 = ExtractArtId((jToken3 != null) ? jToken3.Value<string>() : null);
							if (string.IsNullOrEmpty(text2))
							{
								continue;
							}
							int num = DetectCurrencyGrade(text);
							string s = (dictionary2[text] = ((num == 1 || EndsWithDigit(text2)) ? text2 : (text2 + num)));
							if (!string.IsNullOrEmpty(value))
							{
								string text4 = Normalize(s);
								if (text4.Length > 0)
								{
									aggregatedArtNames[text4] = value;
								}
							}
							int num2 = TrailingLevel(text);
							if (num2 < 0)
							{
								continue;
							}
							string s2 = (dictionary3[text] = text2 + num2);
							if (!string.IsNullOrEmpty(value))
							{
								string text6 = Normalize(s2);
								if (text6.Length > 0)
								{
									aggregatedArtNames[text6] = value;
								}
							}
						}
					}
					if (!(jObject["lines"] is JArray jArray2))
					{
						continue;
					}
					foreach (JToken item2 in jArray2)
					{
						JToken? jToken4 = item2["id"];
						string text7 = ((jToken4 != null) ? jToken4.Value<string>() : null);
						JToken? jToken5 = item2["primaryValue"];
						double valueOrDefault = ((jToken5 != null) ? jToken5.Value<double?>() : ((double?)null)).GetValueOrDefault();
						if (string.IsNullOrEmpty(text7) || valueOrDefault <= 0.0)
						{
							continue;
						}
						double value2 = valueOrDefault * baseToEx;
						if (dictionary.TryGetValue(text7, out var value3))
						{
							string text8 = Normalize(value3);
							if (text8.Length > 0)
							{
								aggregated[text8] = value2;
							}
						}
						if (dictionary2.TryGetValue(text7, out var value4))
						{
							string text9 = Normalize(value4);
							if (text9.Length > 0)
							{
								aggregatedArt[text9] = value2;
							}
						}
						if (dictionary3.TryGetValue(text7, out var value5))
						{
							string text10 = Normalize(value5);
							if (text10.Length > 0)
							{
								aggregatedArt[text10] = value2;
							}
						}
					}
				}
				catch (Exception ex)
				{
					failedTypes.Add(type + ": " + ex.Message);
				}
			}
			if (aggregated.Count == 0)
			{
				string value6 = $"{typesOk} ok/{rowsTotal} rows";
				throw new InvalidOperationException((typesOk > 0 && rowsTotal == 0) ? $"league \"{leagueName}\": API answered 200 for {typesOk} type(s) but returned 0 rows — wrong league name (use the API name, not the web slug) or no economy data for this league [{value6}]" : $"league \"{leagueName}\": no prices fetched — {typesOk} type(s) answered, {rowsTotal} row(s) total [{value6}]; failures: {string.Join("; ", failedTypes)}");
			}
			if (divToEx > 0.0)
			{
				aggregated[Normalize("Exalted Orb")] = 1.0;
				aggregated[Normalize("Divine Orb")] = divToEx;
			}
			lock (gate)
			{
				pricesExalted = aggregated;
				pricesByArt = aggregatedArt;
				namesByArt = aggregatedArtNames;
				DivineToExaltedRate = divToEx;
				ChaosToExaltedRate = chaosToEx;
				LastSyncUtc = DateTime.UtcNow;
				Status = PriceSyncStatus.Ready;
				LastError = ((failedTypes.Count == 0) ? string.Empty : ("partial — skipped " + string.Join(", ", failedTypes)));
			}
			PriceCacheDto value7 = new PriceCacheDto
			{
				League = leagueName,
				LastSyncUtc = LastSyncUtc,
				DivineToExaltedRate = divToEx,
				ChaosToExaltedRate = chaosToEx,
				Prices = aggregated,
				ArtPrices = aggregatedArt,
				ArtNames = aggregatedArtNames
			};
			Directory.CreateDirectory(Path.GetDirectoryName(filePath));
			File.WriteAllText(filePath, JsonConvert.SerializeObject(value7, Formatting.Indented));
		}
		catch (Exception ex2)
		{
			lock (gate)
			{
				Status = PriceSyncStatus.Error;
				LastError = ex2.Message;
			}
		}
	}

	public static string Normalize(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return string.Empty;
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			if (c >= 'A' && c <= 'Z')
			{
				stringBuilder.Append((char)(c + 32));
			}
			else if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	private static bool EndsWithDigit(string s)
	{
		if (s.Length > 0)
		{
			return char.IsDigit(s[s.Length - 1]);
		}
		return false;
	}

	private static int TrailingLevel(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return -1;
		}
		int num = id.Length;
		while (num > 0 && char.IsDigit(id[num - 1]))
		{
			num--;
		}
		if (num == id.Length || num == 0 || id[num - 1] != '-')
		{
			return -1;
		}
		if (!int.TryParse(id.AsSpan(num), out var result))
		{
			return -1;
		}
		return result;
	}

	public static int DetectCurrencyGrade(string ninjaId)
	{
		if (string.IsNullOrEmpty(ninjaId))
		{
			return 1;
		}
		if (ninjaId.StartsWith("perfect-", StringComparison.Ordinal))
		{
			return 3;
		}
		if (ninjaId.StartsWith("greater-", StringComparison.Ordinal))
		{
			return 2;
		}
		return 1;
	}

	public static string ExtractArtId(string? imageUrl)
	{
		if (string.IsNullOrEmpty(imageUrl))
		{
			return string.Empty;
		}
		string text = imageUrl;
		int num = text.IndexOf('?');
		if (num >= 0)
		{
			text = text.Substring(0, num);
		}
		int num2 = text.LastIndexOf('/');
		if (num2 >= 0)
		{
			text = text.Substring(num2 + 1);
		}
		int num3 = text.LastIndexOf('.');
		if (num3 > 0)
		{
			text = text.Substring(0, num3);
		}
		return text;
	}
}
