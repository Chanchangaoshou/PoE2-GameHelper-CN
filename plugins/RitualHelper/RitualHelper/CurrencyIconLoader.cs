using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using ClickableTransparentOverlay;
using GameHelper;

namespace RitualHelper;

internal sealed class CurrencyIconLoader
{
	private static readonly (string FileName, string Url)[] DefaultIcons = new (string, string)[3]
	{
		("divine.png", "https://web.poecdn.com//gen/image/WzI1LDE0LHsiZiI6IjJESXRlbXMvQ3VycmVuY3kvQ3VycmVuY3lNb2RWYWx1ZXMiLCJzY2FsZSI6MSwicmVhbG0iOiJwb2UyIn1d/2986e220b3/CurrencyModValues.png"),
		("exalted.png", "https://web.poecdn.com//gen/image/WzI1LDE0LHsiZiI6IjJESXRlbXMvQ3VycmVuY3kvQ3VycmVuY3lBZGRNb2RUb1JhcmUiLCJzY2FsZSI6MSwicmVhbG0iOiJwb2UyIn1d/ad7c366789/CurrencyAddModToRare.png"),
		("chaos.png", "https://web.poecdn.com//gen/image/WzI1LDE0LHsiZiI6IjJESXRlbXMvQ3VycmVuY3kvQ3VycmVuY3lSZXJvbGxSYXJlIiwic2NhbGUiOjEsInJlYWxtIjoicG9lMiJ9XQ/c0ca392a78/CurrencyRerollRare.png")
	};

	private static readonly HttpClient Http = CreateHttpClient();

	private readonly Dictionary<string, (nint Ptr, int W, int H)> textures = new Dictionary<string, (nint, int, int)>(StringComparer.OrdinalIgnoreCase);

	private string texturesPath = string.Empty;

	private bool downloadStarted;

	private volatile bool needsReload;

	public bool NeedsReload => needsReload;

	private static HttpClient CreateHttpClient()
	{
		return new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(30L),
			DefaultRequestHeaders = { { "User-Agent", "RitualHelper-GameHelper-Plugin" } }
		};
	}

	public void Initialize(string pluginDirectory)
	{
		texturesPath = Path.Combine(pluginDirectory, "Textures");
		Directory.CreateDirectory(texturesPath);
		if (!downloadStarted)
		{
			downloadStarted = true;
			Task.Run((Func<Task?>)EnsureIconFilesAsync);
		}
		Reload();
	}

	public void Reload()
	{
		needsReload = false;
		textures.Clear();
		if (!Directory.Exists(texturesPath))
		{
			return;
		}
		foreach (string item in Directory.EnumerateFiles(texturesPath, "*.png"))
		{
			try
			{
				FileInfo info = new FileInfo(item);
				if (info.Length == 0)
				{
					continue;
				}
				string fileName = Path.GetFileName(item);
				((Overlay)Core.Overlay).AddOrGetImagePointer(item, false, out nint ptr, out uint w, out uint h);
				if (ptr != IntPtr.Zero && w > 0 && h > 0)
				{
					textures[fileName] = (ptr, (int)w, (int)h);
				}
			}
			catch
			{
			}
		}
	}

	public bool TryGet(string fileName, out nint ptr, out int w, out int h)
	{
		if (textures.TryGetValue(fileName, out (nint, int, int) value))
		{
			(ptr, w, h) = value;
			return true;
		}
		ptr = IntPtr.Zero;
		w = 0;
		h = 0;
		return false;
	}

	private async Task EnsureIconFilesAsync()
	{
		bool downloadedAny = false;
		foreach (var (fileName, url) in DefaultIcons)
		{
			string path = Path.Combine(texturesPath, fileName);
			if (File.Exists(path) && new FileInfo(path).Length > 0)
			{
				continue;
			}
			try
			{
				using HttpResponseMessage response = await Http.GetAsync(url).ConfigureAwait(continueOnCapturedContext: false);
				response.EnsureSuccessStatusCode();
				byte[] bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(continueOnCapturedContext: false);
				if (bytes.Length > 0)
				{
					string tmpPath = path + ".tmp";
					await File.WriteAllBytesAsync(tmpPath, bytes).ConfigureAwait(continueOnCapturedContext: false);
					File.Move(tmpPath, path, overwrite: true);
					downloadedAny = true;
				}
			}
			catch
			{
			}
		}
		if (downloadedAny)
		{
			needsReload = true;
		}
	}
}
