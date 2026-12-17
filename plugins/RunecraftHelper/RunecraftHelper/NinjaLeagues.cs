using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RunecraftHelper;

public static class NinjaLeagues
{
	private sealed class LeagueCacheDto
	{
		public DateTime FetchedUtc { get; set; }

		public List<NinjaLeague> Leagues { get; set; } = new List<NinjaLeague>();
	}

	private const int LeagueListTtlHours = 12;

	private const string IndexStateUrl = "https://poe.ninja/poe2/api/data/index-state";

	private static readonly NinjaLeague[] BuiltIn = new NinjaLeague[4]
	{
		new NinjaLeague
		{
			Name = "Runes of Aldur",
			Url = "runesofaldur",
			DisplayName = "Runes of Aldur",
			Hardcore = false,
			Indexed = false
		},
		new NinjaLeague
		{
			Name = "HC Runes of Aldur",
			Url = "runesofaldurhc",
			DisplayName = "HC Runes of Aldur",
			Hardcore = true,
			Indexed = false
		},
		new NinjaLeague
		{
			Name = "Standard",
			Url = "standard",
			DisplayName = "Standard",
			Hardcore = false,
			Indexed = false
		},
		new NinjaLeague
		{
			Name = "Hardcore",
			Url = "hardcore",
			DisplayName = "Hardcore",
			Hardcore = true,
			Indexed = false
		}
	};

	private static readonly string[] AlwaysOffered = new string[2] { "Standard", "Hardcore" };

	private static readonly HttpClient http = CreateHttpClient();

	private static readonly object gate = new object();

	private static IReadOnlyList<NinjaLeague> all = BuiltIn;

	private static DateTime fetchedUtc = DateTime.MinValue;

	private static PriceSyncStatus status = PriceSyncStatus.Idle;

	private static string lastError = string.Empty;

	public static int DefaultTtlHours => 12;

	public static IReadOnlyList<NinjaLeague> All
	{
		get
		{
			lock (gate)
			{
				return all;
			}
		}
	}

	public static DateTime FetchedUtc
	{
		get
		{
			lock (gate)
			{
				return fetchedUtc;
			}
		}
	}

	public static bool IsLoaded
	{
		get
		{
			lock (gate)
			{
				return fetchedUtc != DateTime.MinValue;
			}
		}
	}

	public static PriceSyncStatus Status
	{
		get
		{
			lock (gate)
			{
				return status;
			}
		}
	}

	public static string LastError
	{
		get
		{
			lock (gate)
			{
				return lastError;
			}
		}
	}

	public static bool IsStale
	{
		get
		{
			lock (gate)
			{
				if (fetchedUtc == DateTime.MinValue)
				{
					return true;
				}
				return DateTime.UtcNow - fetchedUtc > TimeSpan.FromHours(12);
			}
		}
	}

	private static HttpClient CreateHttpClient()
	{
		HttpClient httpClient = new HttpClient();
		httpClient.Timeout = TimeSpan.FromSeconds(10L);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(typeof(NinjaLeagues).Namespace + "/1.0 (gamehelper2-fork plugin)");
		return httpClient;
	}

	public static bool TryLoadFromDisk(string path, int ttlHours)
	{
		try
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return false;
			}
			string value = File.ReadAllText(path);
			if (string.IsNullOrWhiteSpace(value))
			{
				return false;
			}
			LeagueCacheDto leagueCacheDto = JsonConvert.DeserializeObject<LeagueCacheDto>(value);
			if (leagueCacheDto?.Leagues == null || leagueCacheDto.Leagues.Count == 0)
			{
				return false;
			}
			List<NinjaLeague> list = Sanitize(leagueCacheDto.Leagues);
			if (list.Count == 0)
			{
				return false;
			}
			lock (gate)
			{
				all = list;
				fetchedUtc = leagueCacheDto.FetchedUtc;
				status = PriceSyncStatus.Ready;
			}
			return DateTime.UtcNow - leagueCacheDto.FetchedUtc <= TimeSpan.FromHours(Math.Max(1, ttlHours));
		}
		catch (Exception ex)
		{
			lock (gate)
			{
				lastError = "load failed: " + ex.Message;
			}
			return false;
		}
	}

	public static void StartRefresh(string path)
	{
		lock (gate)
		{
			if (status == PriceSyncStatus.Syncing)
			{
				return;
			}
			status = PriceSyncStatus.Syncing;
		}
		Task.Run(() => RefreshAsync(path));
	}

	public static IEnumerable<string> ComboItems(string savedLeague)
	{
		HashSet<string> seen = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
		List<string> result = new List<string>();
		Add(savedLeague);
		foreach (NinjaLeague item2 in All)
		{
			Add(item2.Name);
		}
		string[] alwaysOffered = AlwaysOffered;
		for (int i = 0; i < alwaysOffered.Length; i++)
		{
			Add(alwaysOffered[i]);
		}
		return result;
		void Add(string? name)
		{
			if (!string.IsNullOrWhiteSpace(name))
			{
				string item = name.Trim();
				if (seen.Add(item))
				{
					result.Add(item);
				}
			}
		}
	}

	public static NinjaLeague Resolve(string name)
	{
		if (!string.IsNullOrWhiteSpace(name))
		{
			foreach (NinjaLeague item in All)
			{
				if (string.Equals(item.Name, name, StringComparison.InvariantCultureIgnoreCase))
				{
					return item;
				}
			}
		}
		return new NinjaLeague
		{
			Name = (name ?? string.Empty),
			DisplayName = (name ?? string.Empty)
		};
	}

	public static string LabelOf(NinjaLeague lg)
	{
		if (lg != null)
		{
			if (!string.IsNullOrWhiteSpace(lg.DisplayName))
			{
				return lg.DisplayName;
			}
			return lg.Name;
		}
		return string.Empty;
	}

	public static bool Contains(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		foreach (NinjaLeague item in All)
		{
			if (string.Equals(item.Name, name, StringComparison.InvariantCultureIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static bool TryPickDefault(out string name)
	{
		name = string.Empty;
		IReadOnlyList<NinjaLeague> readOnlyList = All;
		foreach (NinjaLeague item in readOnlyList)
		{
			if (item.Indexed && !item.Hardcore && !string.IsNullOrWhiteSpace(item.Name))
			{
				name = item.Name;
				return true;
			}
		}
		foreach (NinjaLeague item2 in readOnlyList)
		{
			if (item2.Indexed && !string.IsNullOrWhiteSpace(item2.Name))
			{
				name = item2.Name;
				return true;
			}
		}
		return false;
	}

	private static async Task RefreshAsync(string path)
	{
		_ = 1;
		try
		{
			using HttpResponseMessage resp = await http.GetAsync("https://poe.ninja/poe2/api/data/index-state").ConfigureAwait(continueOnCapturedContext: false);
			resp.EnsureSuccessStatusCode();
			List<NinjaLeague> list = Sanitize(JObject.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false))["economyLeagues"]?.ToObject<List<NinjaLeague>>());
			if (list.Count == 0)
			{
				throw new InvalidOperationException("index-state returned no economyLeagues entries");
			}
			DateTime utcNow = DateTime.UtcNow;
			lock (gate)
			{
				all = list;
				fetchedUtc = utcNow;
				status = PriceSyncStatus.Ready;
				lastError = string.Empty;
			}
			if (!string.IsNullOrEmpty(path))
			{
				LeagueCacheDto value = new LeagueCacheDto
				{
					FetchedUtc = utcNow,
					Leagues = new List<NinjaLeague>(list)
				};
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, JsonConvert.SerializeObject(value, Formatting.Indented));
			}
		}
		catch (Exception ex)
		{
			lock (gate)
			{
				status = PriceSyncStatus.Error;
				lastError = ex.Message;
			}
		}
	}

	private static List<NinjaLeague> Sanitize(List<NinjaLeague>? raw)
	{
		List<NinjaLeague> list = new List<NinjaLeague>();
		if (raw == null)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
		foreach (NinjaLeague item in raw)
		{
			if (item != null && !string.IsNullOrWhiteSpace(item.Name))
			{
				item.Name = item.Name.Trim();
				if (hashSet.Add(item.Name))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}
}
