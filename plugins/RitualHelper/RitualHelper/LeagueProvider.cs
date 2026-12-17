using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace RitualHelper;

internal static class LeagueProvider
{
	private static readonly HttpClient Http = CreateHttpClient();

	private static readonly object Gate = new object();

	private static readonly List<string> leagues = new List<string>();

	private static bool isLoading;

	private static bool hasLoaded;

	private static DateTime nextRetryUtc = DateTime.MinValue;

	private static string currentLeague = string.Empty;

	public static IReadOnlyList<string> Leagues
	{
		get
		{
			lock (Gate)
			{
				return leagues.ToArray();
			}
		}
	}

	public static bool IsLoading => isLoading;

	public static string CurrentLeague => currentLeague;

	private static HttpClient CreateHttpClient()
	{
		return new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(20L),
			DefaultRequestHeaders = { { "User-Agent", "RitualHelper-GameHelper-Plugin" } }
		};
	}

	public static void EnsureLoaded()
	{
		lock (Gate)
		{
			if (hasLoaded || isLoading || DateTime.UtcNow < nextRetryUtc)
			{
				return;
			}
			isLoading = true;
		}
		Task.Run((Func<Task?>)LoadAsync);
	}

	public static void ForceReload()
	{
		lock (Gate)
		{
			hasLoaded = false;
			nextRetryUtc = DateTime.MinValue;
			leagues.Clear();
			if (isLoading)
			{
				return;
			}
			isLoading = true;
		}
		Task.Run((Func<Task?>)LoadAsync);
	}

	private static async Task LoadAsync()
	{
		List<string> fetched = new List<string>();
		List<string> current = new List<string>();
		try
		{
			string raw = await Http.GetStringAsync("https://api.poe2scout.com/poe2/Leagues").ConfigureAwait(continueOnCapturedContext: false);
			JToken val = JToken.Parse(raw);
			if (val.Type == JTokenType.String)
			{
				string inner = val.Value<string>();
				if (!string.IsNullOrWhiteSpace(inner))
				{
					val = JToken.Parse(inner);
				}
			}
			JArray arr = val as JArray;
			if (arr == null && val is JObject obj)
			{
				arr = (obj["value"] as JArray) ?? (obj["Value"] as JArray);
			}
			if (arr != null)
			{
				foreach (JToken item in arr)
				{
					string text = item[(object)"Value"]?.ToString();
					if (!string.IsNullOrWhiteSpace(text))
					{
						if (item[(object)"IsCurrent"]?.Value<bool?>() == true)
						{
							current.Add(text);
						}
						else
						{
							fetched.Add(text);
						}
					}
				}
			}
		}
		catch
		{
		}
		fetched.InsertRange(0, current);
		lock (Gate)
		{
			currentLeague = current.Find((string n) => !n.StartsWith("HC ", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
			leagues.Clear();
			if (fetched.Count > 0)
			{
				leagues.AddRange(fetched);
				hasLoaded = true;
			}
			else
			{
				nextRetryUtc = DateTime.UtcNow.AddSeconds(30.0);
			}
			isLoading = false;
		}
	}
}
