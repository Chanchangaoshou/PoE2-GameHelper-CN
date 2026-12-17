using System;

namespace RunecraftHelper;

internal static class ExpeditionRelicCatalog
{
	public static readonly (string PathTail, string Name, string Mod)[] LogbookRemnants = new (string, string, string)[10]
	{
		("Logbook_Wastes/Objects/Sulphite", "Sulphite Stalagmite", "ExpeditionRelicUpsideSpecialSulphite"),
		("Logbook_Wastes/Objects/Totem", "Karui Totem", "ExpeditionRelicUpsideSpecialKaruiTotem"),
		("Logbook_Peninsula/Objects/GoblinRelic", "Kin Totem", "ExpeditionRelicUpsideSpecialGoblinTotem"),
		("Logbook_Heath/Objects/HeathHenge", "Runic Henge", "ExpeditionRelicUpsideSpecialRunicHenge"),
		("Logbook_Prairie/Objects/WispTrap_Wild", "Imprisoned Wild Wisp", "ExpeditionRelicUpsideSpecialAzmeriWisp"),
		("Logbook_Prairie/Objects/WispTrap_Vivid", "Imprisoned Vivid Wisp", "ExpeditionRelicUpsideSpecialAzmeriWisp"),
		("Logbook_Prairie/Objects/WispTrap_Primal", "Imprisoned Primal Wisp", "ExpeditionRelicUpsideSpecialAzmeriWisp"),
		("Logbook_Gully/Objects/DevourerSegment", "Dormant Burrower", "ExpeditionRelicUpsideSpecialDevourerTail"),
		("Logbook_Digsite/Objects/Lighthouse_Destructable", "Precursor Leyline", ""),
		("Logbook_Reef/Objects/ClamChest", "Overgrown Clam", "")
	};

	public static readonly string[] Upsides = new string[26]
	{
		"ExpeditionRelicUpsideItemQuantityChest", "ExpeditionRelicUpsideItemQuantityMonster", "ExpeditionRelicUpsideItemRarityChest", "ExpeditionRelicUpsideItemRarityMonster", "ExpeditionRelicUpsideIncreasedArtifactsChest", "ExpeditionRelicUpsideIncreasedArtifactsMonster", "ExpeditionRelicUpsideExpeditionLogbookQuantityMonster", "ExpeditionRelicUpsidePackSize", "ExpeditionRelicUpsideMagicMonsterChance", "ExpeditionRelicUpsideRareMonsterChance",
		"ExpeditionRelicUpsideElitesDuplicated", "ExpeditionRelicUpsideExperience", "ExpeditionRelicUpsideMissingLife", "ExpeditionRelicUpsideItemRarityMonsterEzomyte", "ExpeditionRelicUpsideExperienceKarui", "ExpeditionRelicUpsideMagicRareMonsterChanceGoblin", "ExpeditionRelicUpsideCorruptedDropChanceVaal", "ExpeditionRelicUpsidePreventWeaponDrops", "ExpeditionRelicUpsidePreventArmourDrops", "ExpeditionRelicUpsidePreventJewelleryDrops",
		"ExpeditionRelicUpsideSpecialDevourerTail", "ExpeditionRelicUpsideSpecialRunicHenge", "ExpeditionRelicUpsideSpecialAzmeriWisp", "ExpeditionRelicUpsideSpecialGoblinTotem", "ExpeditionRelicUpsideSpecialSulphite", "ExpeditionRelicUpsideSpecialKaruiTotem"
	};

	public static readonly string[] Downsides = new string[32]
	{
		"ExpeditionRelicDownsideImmunePhysicalDamage", "ExpeditionRelicDownsideImmuneFireDamage", "ExpeditionRelicDownsideImmuneColdDamage", "ExpeditionRelicDownsideImmuneLightningDamage", "ExpeditionRelicDownsideImmuneChaosDamage", "ExpeditionRelicDownsideFirePenetration", "ExpeditionRelicDownsideColdPenetration", "ExpeditionRelicDownsideLightningPenetration", "ExpeditionRelicDownsideChaosPenetration", "ExpeditionRelicDownsideDamageAsFire",
		"ExpeditionRelicDownsideDamageAsCold", "ExpeditionRelicDownsideDamageAsLightning", "ExpeditionRelicDownsideDamageAsChaos", "ExpeditionRelicDownsideAlwaysCrit", "ExpeditionRelicDownsideCannotBeCrit", "ExpeditionRelicDownsideCriticalAgainstFullLife", "ExpeditionRelicDownsideAvoidDamage", "ExpeditionRelicDownsideHitsCannotBeEvaded", "ExpeditionRelicDownsideCannotBeLeechedFrom", "ExpeditionRelicDownsideResistancesAndMaxResistances",
		"ExpeditionRelicDownsideArmourBreak", "ExpeditionRelicDownsideGrantNoFlaskCharges", "ExpeditionRelicDownsideElementalAilmentChance", "ExpeditionRelicDownsideBleedOnHitBleedDuration", "ExpeditionRelicDownsideAllDamagePoisonsPoisonDuration", "ExpeditionRelicDownsideElitesRandomCurseOnHit", "ExpeditionRelicDownsideImmuneToCurses", "ExpeditionRelicDownsideIncreasedLife", "ExpeditionRelicDownsideIncreasedDamage", "ExpeditionRelicDownsideIncreasedSpeed",
		"ExpeditionRelicDownsideDamageAttackCastMovementSpeedLowLife", "ExpeditionRelicDownsideRegenerateLifeEveryFourSeconds"
	};

	private static readonly string[] Prefixes = new string[4] { "ExpeditionRelicUpside", "ExpeditionRelicDownside", "ExpeditionRelicModifier", "ExpeditionRelic" };

	public static bool TryMatchLogbookRemnant(string path, out string name, out string mod)
	{
		name = string.Empty;
		mod = string.Empty;
		if (string.IsNullOrEmpty(path))
		{
			return false;
		}
		(string, string, string)[] logbookRemnants = LogbookRemnants;
		for (int i = 0; i < logbookRemnants.Length; i++)
		{
			var (value, text, text2) = logbookRemnants[i];
			if (path.EndsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				name = text;
				mod = text2;
				return true;
			}
		}
		return false;
	}

	public static bool IsUpside(string modName)
	{
		if (modName != null)
		{
			return modName.IndexOf("Upside", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static bool IsDownside(string modName)
	{
		if (modName != null)
		{
			return modName.IndexOf("Downside", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static string ShortName(string modName)
	{
		if (string.IsNullOrEmpty(modName))
		{
			return modName;
		}
		string[] prefixes = Prefixes;
		foreach (string text in prefixes)
		{
			if (modName.StartsWith(text, StringComparison.Ordinal))
			{
				return modName.Substring(text.Length);
			}
		}
		return modName;
	}
}
