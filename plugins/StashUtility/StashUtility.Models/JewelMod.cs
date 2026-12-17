namespace StashUtility.Models;

public class JewelMod
{
	public string Id { get; set; }

	public string Name { get; set; }

	public string Type { get; set; }

	public string Category { get; set; }

	public string GameModId { get; set; }

	public float MinRoll { get; set; }

	public float MaxRoll { get; set; }

	public JewelMod(string id, string name)
	{
		Id = id;
		Name = name;
	}
}
