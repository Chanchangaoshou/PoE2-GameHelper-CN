using System;
using System.Reflection;
using GameHelper.RemoteObjects.States.InGameStateObjects;

namespace SimpleBars;

internal static class WorldSpaceBarVisibility
{
	private static readonly Func<ImportantUiElements, bool>? ForkShouldHide;

	static WorldSpaceBarVisibility()
	{
		PropertyInfo prop = typeof(ImportantUiElements).GetProperty("ShouldHideWorldSpaceBars", BindingFlags.Instance | BindingFlags.Public);
		if (prop?.PropertyType == typeof(bool))
		{
			ForkShouldHide = (ImportantUiElements ui) => (bool)prop.GetValue(ui);
		}
	}

	internal static bool ShouldHide(ImportantUiElements gameUi)
	{
		if (ForkShouldHide != null)
		{
			return ForkShouldHide(gameUi);
		}
		if (!gameUi.IsAnyLargePanelOpen)
		{
			return gameUi.Atlas.IsVisible;
		}
		return true;
	}
}
