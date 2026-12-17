using System.Collections.Generic;

namespace StashUtility;

public class TabletProfile
{
	public List<string> GoodModPatterns = new List<string>();

	public List<string> BadModPatterns = new List<string>();

	public List<string> GodModPatterns = new List<string>();

	public Dictionary<string, float> ModRequiredMinRolls = new Dictionary<string, float>();
}
