using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClickableTransparentOverlay;
using GameHelper;

namespace SimpleBars;

public class TextureLoader
{
	private readonly Dictionary<string, (nint, int w, int h)> loadedTextures = new Dictionary<string, (nint, int, int)>();

	public List<string> TextureKeys => new List<string>(loadedTextures.Keys);

	public int TotalTexturesLoaded => loadedTextures.Count;

	public void cleanup(string texturesPath)
	{
		foreach (string item in loadedTextures.Keys.ToList())
		{
			string text = Path.Join(texturesPath, item);
			if (((Overlay)Core.Overlay).RemoveImage(text))
			{
				loadedTextures.Remove(item);
			}
		}
	}

	public void Load(string texturesPath)
	{
		loadedTextures.Clear();
		if (!Directory.Exists(texturesPath))
		{
			return;
		}
		nint item = default;
		uint item2 = default;
		uint item3 = default;
		foreach (string item4 in Directory.EnumerateFiles(texturesPath))
		{
			string fileName = Path.GetFileName(item4);
			((Overlay)Core.Overlay).AddOrGetImagePointer(item4, false, out item, out item2, out item3);
			loadedTextures[fileName] = (item, (int)item2, (int)item3);
		}
	}

	public (nint, int w, int h) GetTexture(string key)
	{
		return loadedTextures[key];
	}
}
