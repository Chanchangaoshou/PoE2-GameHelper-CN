using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ClickableTransparentOverlay.Win32;

namespace NearestEnemyHighlight;

public class Profile
{
	public string Name { get; set; }

	public string Description { get; set; }

	public List<CursorRule> CursorRules { get; set; }

	public bool EnableCursorTracking { get; set; }

	public VK ToggleHotKey
	{
		[CompilerGenerated]
		get
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			return field;
		}
		[CompilerGenerated]
		set
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			field = value;
		}
	}

	public Profile()
	{
		Name = "New Profile";
		Description = string.Empty;
		CursorRules = new List<CursorRule>();
		EnableCursorTracking = false;
		ToggleHotKey = (VK)119;
	}

	public Profile(Profile other)
	{
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		Name = other.Name + " Copy";
		Description = other.Description;
		CursorRules = new List<CursorRule>();
		foreach (CursorRule cursorRule in other.CursorRules)
		{
			CursorRules.Add(new CursorRule(cursorRule));
		}
		EnableCursorTracking = other.EnableCursorTracking;
		ToggleHotKey = other.ToggleHotKey;
	}

	public static Profile CreateDefault()
	{
		return new Profile
		{
			Name = "Default",
			Description = "Default automation profile",
			CursorRules = new List<CursorRule>(),
			EnableCursorTracking = false,
			ToggleHotKey = (VK)119
		};
	}
}
