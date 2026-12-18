using GameHelper.Localization;

namespace Autopot;

internal static class LogicModeLabels
{
	public static readonly LogicMode[] All = new LogicMode[7]
	{
		LogicMode.ManaAndLife,
		LogicMode.LifeOnly,
		LogicMode.EnergyShield,
		LogicMode.HybridLifeEs,
		LogicMode.ManaOnly,
		LogicMode.ManaAndEs,
		LogicMode.LifeEsMana
	};

	public static string Display(LogicMode mode, PluginLocalization text)
	{
		return mode switch
		{
			LogicMode.ManaAndLife => text.T("logic.mana_life", "Mana + Life"),
			LogicMode.LifeOnly => text.T("logic.life_only", "Life Only"),
			LogicMode.EnergyShield => text.T("logic.energy_shield", "Energy Shield (CI/LL)"),
			LogicMode.HybridLifeEs => text.T("logic.hybrid", "Hybrid (Life & ES)"),
			LogicMode.ManaOnly => text.T("logic.mana_only", "Mana"),
			LogicMode.ManaAndEs => text.T("logic.mana_es", "Mana + ES"),
			LogicMode.LifeEsMana => text.T("logic.life_es_mana", "Life + ES + Mana"),
			_ => mode.ToString(),
		};
	}
}
