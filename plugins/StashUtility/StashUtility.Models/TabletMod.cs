namespace StashUtility.Models;

public class TabletMod
{
	public string Id { get; set; }

	public string Name { get; set; }

	public string Affix { get; set; } = "prefix";

	public string Category { get; set; } = "General";

	public float MinRoll { get; set; }

	public float MaxRoll { get; set; }

	public TabletMod(string id, string name, string affix = "prefix", string category = "General")
	{
		Id = id;
		Name = name;
		Affix = affix;
		Category = category;
	}
}
