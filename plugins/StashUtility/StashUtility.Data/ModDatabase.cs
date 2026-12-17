using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using StashUtility.Models;

namespace StashUtility.Data;

public static class ModDatabase
{
	public static readonly List<WaystoneMod> AllWaystoneMods = new List<WaystoneMod>
	{
		new WaystoneMod("MapMonsterDamageAsFire", "Monsters deal % of Damage as Extra Fire")
		{
			MonsterEffectiveness = 16,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterDamageAsCold", "Monsters deal % of Damage as Extra Cold")
		{
			ItemRarity = 14,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterDamageAsLightning", "Monsters deal % of Damage as Extra Lightning")
		{
			PackSize = 8,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterDamageIncrease", "% increased Monster Damage")
		{
			MonsterRarity = 25,
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapMonsterSpeedIncrease", "Monsters have % increased Attack, Cast and Movement Speed")
		{
			PackSize = 9,
			WaystoneDropChance = 25
		},
		new WaystoneMod("MapMonsterCritIncrease", "Monsters have % increased Critical Hit Chance / Monsters have +% Critical Damage Bonus")
		{
			PackSize = 9,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterLifeIncrease", "% more Monster Life")
		{
			MonsterRarity = 23,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterElementalResistances", "+% Monster Elemental Resistances")
		{
			ItemRarity = 14,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonsterArmoured", "Monsters are Armoured")
		{
			MonsterRarity = 18,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterEvasive", "Monsters are Evasive")
		{
			PackSize = 6,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterEnergyShield", "Monsters gain % of maximum Life as Extra maximum Energy Shield")
		{
			ItemRarity = 13,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterPoisoning", "Monsters have % chance to Poison on Hit")
		{
			PackSize = 7,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonsterBleeding", "Monsters have % chance to inflict Bleeding on Hit")
		{
			MonsterEffectiveness = 13,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonsterStunAilmentThreshold", "Monsters have % increased Ailment Threshold / Monsters have % increased Stun Threshold")
		{
			MonsterEffectiveness = 13,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonsterArmourBreak", "Monsters Break Armour equal to % of Physical Damage dealt")
		{
			MonsterRarity = 19,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonsterAccuracy", "Monsters have % increased Accuracy Rating")
		{
			PackSize = 7,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonsterDamageAsChaos", "Monsters deal % of Damage as Extra Chaos")
		{
			ItemRarity = 15,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterStunBuildup", "Monsters have % increased Stun Buildup")
		{
			MonsterEffectiveness = 13,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterElementAilmentChance", "Monster have % increased Elemental Ailment Application")
		{
			ItemRarity = 11,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonsterAdditionalProjectiles", "Monsters fire # additional Projectiles")
		{
			PackSize = 9,
			WaystoneDropChance = 25
		},
		new WaystoneMod("MapMonsterIncreasedAreaOfEffect", "Monsters have % increased Area of Effect")
		{
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapPlayerEnfeeble", "Players are periodically Cursed with Enfeeble")
		{
			MonsterEffectiveness = 16,
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapPlayerTemporalChains", "Players are periodically Cursed with Temporal Chains")
		{
			PackSize = 8,
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapPlayerElementalWeakness", "Players are periodically Cursed with Elemental Weakness")
		{
			ItemRarity = 13,
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapSpreadBurningGround", "Area has patches of Ignited Ground")
		{
			MonsterEffectiveness = 15,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapSpreadChilledGround", "Area has patches of Chilled Ground")
		{
			ItemRarity = 12,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapSpreadShockedGround", "Area has patches of Shocked Ground")
		{
			PackSize = 7,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonstersElementalPenetration", "Monster Damage Penetrates % Elemental Resistances")
		{
			ItemRarity = 16,
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapPlayerMaximumResists", "-% maximum Player Resistances")
		{
			PackSize = 10,
			WaystoneDropChance = 25
		},
		new WaystoneMod("MapPlayerFlaskChargeGain", "Players gain % reduced Flask Charges")
		{
			PackSize = 7,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapPlayerRecoveryRate", "Players have % less Recovery Rate of Life and Energy Shield")
		{
			ItemRarity = 15,
			WaystoneDropChance = 20
		},
		new WaystoneMod("MapPlayerCooldownRecovery", "Players have % less Cooldown Recovery Rate")
		{
			ItemRarity = 12,
			WaystoneDropChance = 15
		},
		new WaystoneMod("MapMonstersBaseSelfCriticalMultiplier", "Monsters take % reduced Extra Damage from Critical Hits")
		{
			MonsterRarity = 18,
			WaystoneDropChance = 10
		},
		new WaystoneMod("MapMonstersCurseEffectOnSelf", "% less effect of Curses on Monsters")
		{
			ItemRarity = 10,
			WaystoneDropChance = 10
		}
	};

	public static readonly List<TabletMod> AllTabletMods = new List<TabletMod>
	{
		new TabletMod("TowerDroppedItemRarityIncrease", "% increased Rarity of Items found in Map")
		{
			MinRoll = 8f,
			MaxRoll = 12f
		},
		new TabletMod("TowerMonsterEffectiveness", "Monsters have % increased Effectiveness")
		{
			MinRoll = 10f,
			MaxRoll = 15f
		},
		new TabletMod("TowerPackSizeIncrease", "% increased Pack Size in Map")
		{
			MinRoll = 5f,
			MaxRoll = 7f
		},
		new TabletMod("TowerMagicPackIncrease", "Map has % increased Magic Monsters")
		{
			MinRoll = 30f,
			MaxRoll = 40f
		},
		new TabletMod("TowerRarePackIncrease", "Map has % increased number of Rare Monsters")
		{
			MinRoll = 25f,
			MaxRoll = 35f
		},
		new TabletMod("TowerMonsterRarityIncrease", "Map has % increased Monster Rarity")
		{
			MinRoll = 15f,
			MaxRoll = 20f
		},
		new TabletMod("TowerDroppedGoldIncrease", "% increased Gold found in Map")
		{
			MinRoll = 25f,
			MaxRoll = 35f
		},
		new TabletMod("TowerExperienceGainIncrease", "% increased Experience gain in Map")
		{
			MinRoll = 12f,
			MaxRoll = 18f
		},
		new TabletMod("TowerRareChestCount", "Map contains additional Rare Chests")
		{
			MinRoll = 2f,
			MaxRoll = 3f
		},
		new TabletMod("TowerAdditionalStoneCircle", "Map contains an additional Summoning Circle")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerAdditionalExile", "% increased Quantity of Waystones found in Map Map is inhabited by an additional Rogue Exile")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerMapBossAdditionalSpirit", "% increased Quantity of Waystones found in Map Map contains an additional Azmeri Spirit")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerMapBossAdditionalEssence", "Map contains an additional Essence % increased Quantity of Waystones found in Map")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerMapDroppedMapsIncrease", "% increased Quantity of Waystones found in Map", "suffix")
		{
			MinRoll = 30f,
			MaxRoll = 40f
		},
		new TabletMod("TowerAdditionalShrineChance", "Map has % increased chance to contain Shrines", "suffix")
		{
			MinRoll = 70f,
			MaxRoll = 100f
		},
		new TabletMod("TowerAdditionalShrine", "% reduced Pack Size in Map % increased Quantity of Waystones found in Map Map contains an additional Shrine", "suffix")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerAdditionalStrongboxChance", "Map has % increased chance to contain Strongboxes", "suffix")
		{
			MinRoll = 70f,
			MaxRoll = 100f
		},
		new TabletMod("TowerAdditionalStrongbox", "% reduced Pack Size in Map % increased Quantity of Waystones found in Map Map contains an additional Strongbox", "suffix")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerAdditionalEssenceChance", "Map has % increased chance to contain Essences", "suffix")
		{
			MinRoll = 70f,
			MaxRoll = 100f
		},
		new TabletMod("TowerAdditionalSpiritChance", "Map has % increased chance to contain Azmeri Spirits", "suffix")
		{
			MinRoll = 70f,
			MaxRoll = 100f
		},
		new TabletMod("TowerAdditionalExileChance", "Map has % increased chance to contain Rogue Exiles", "suffix")
		{
			MinRoll = 70f,
			MaxRoll = 100f
		},
		new TabletMod("TowerStoneCircleChance", "Map has % increased chance to contain a Summoning Circle", "suffix")
		{
			MinRoll = 70f,
			MaxRoll = 100f
		},
		new TabletMod("TowerMapAdditionalModifier", "Map has additional random Modifiers", "suffix")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerMapAdditionalUniqueMonsterModifier", "Unique Monsters have 1 additional Rare Modifiers", "suffix")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerRareAdditionalModChance", "Rare Monsters in Map have a % Surpassing chance to have an additional Modifier", "suffix")
		{
			MinRoll = 50f,
			MaxRoll = 80f
		},
		new TabletMod("TowerMapBossRarity", "% increased Rarity of Items dropped by Map Bosses", "suffix", "Overseer")
		{
			MinRoll = 35f,
			MaxRoll = 60f
		},
		new TabletMod("TowerMapBossQuantity", "% increased Quantity of Items dropped by Map Bosses", "suffix", "Overseer")
		{
			MinRoll = 13f,
			MaxRoll = 20f
		},
		new TabletMod("TowerMapBossExperience", "Map Bosses grant % increased Experience", "suffix", "Overseer")
		{
			MinRoll = 40f,
			MaxRoll = 80f
		},
		new TabletMod("TowerMapBossWaystoneChance", "% increased Quantity of Waystones dropped by Map Bosses", "suffix", "Overseer")
		{
			MinRoll = 18f,
			MaxRoll = 30f
		},
		new TabletMod("TowerMapBossAdditionalStrongbox", "Map contains additional Strongboxes", "suffix", "Overseer")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerMapBossAdditionalShrine", "Map contains additional Shrines", "suffix", "Overseer")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerAdditionalEssence", "Map contains additional Essences", "suffix", "Overseer")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerAdditionalAzmeriWisp", "Map contains additional Azmeri Spirits", "suffix", "Overseer")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerIncursionPackSize", "% increased Pack Size for Monsters around Vaal Beacons in Map", "suffix", "Temple")
		{
			MinRoll = 10f,
			MaxRoll = 30f
		},
		new TabletMod("TowerIncursionExtraPacks", "1 extra packs of Monsters around Vaal Beacons in Map", "suffix", "Temple")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerIncursionExtraPacksChance", "% chance for an extra packs of Monsters around Vaal Beacons in Map", "suffix", "Temple")
		{
			MinRoll = 30f,
			MaxRoll = 60f
		},
		new TabletMod("TowerIncursionSecondaryEncounters", "% increased chance Vaal Beacons summon additional Monsters in Map", "suffix", "Temple")
		{
			MinRoll = 25f,
			MaxRoll = 50f
		},
		new TabletMod("TowerIncursionTokenChance", "% chance to gain an additional Crystal from Vaal Beacons in Map", "suffix", "Temple")
		{
			MinRoll = 5f,
			MaxRoll = 10f
		},
		new TabletMod("TowerIncursionBossChance", "% chance to add a Vaal Beacon Unique Monster to the Map", "suffix", "Temple")
		{
			MinRoll = 10f,
			MaxRoll = 25f
		},
		new TabletMod("TowerIncursionRareChestChance", "% increased chance Vaal Beacon Chests are Rare in Map", "suffix", "Temple")
		{
			MinRoll = 30f,
			MaxRoll = 60f
		},
		new TabletMod("TowerBreachHivebloodQuantity", "% increased Quantity of Hiveblood found in Map", "suffix", "Breach")
		{
			MinRoll = 30f,
			MaxRoll = 60f
		},
		new TabletMod("TowerBreachWombgiftQuantity", "% increased Quantity of Wombgifts found in Map", "suffix", "Breach")
		{
			MinRoll = 30f,
			MaxRoll = 60f
		},
		new TabletMod("TowerBreachWombgiftLevelChance", "Wombgifts have % chance to drop one Level higher in Map", "suffix", "Breach")
		{
			MinRoll = 10f,
			MaxRoll = 30f
		},
		new TabletMod("TowerBreachBossChance", "Unstable Breaches in Map have % increased chance to contain Vruun, Marshal of Xesht", "suffix", "Breach")
		{
			MinRoll = 20f,
			MaxRoll = 50f
		},
		new TabletMod("TowerBreachAdditionalRares", "Unstable Breaches in Map spawn additional Rare Monsters when Stabilised", "suffix", "Breach")
		{
			MinRoll = 1f,
			MaxRoll = 3f
		},
		new TabletMod("TowerBreachRareMonsterPotency", "% increased Effectiveness of Rare Breach Monsters in Map", "suffix", "Breach")
		{
			MinRoll = 5f,
			MaxRoll = 20f
		},
		new TabletMod("TowerBreachMonsterQuantity", "Breaches in Map have % increased Pack Size", "suffix", "Breach")
		{
			MinRoll = 5f,
			MaxRoll = 15f
		},
		new TabletMod("TowerDeliriumMonsterSplinterIncrease", "% increased Stack size of Simulacrum Splinters found in Map", "suffix", "Delirium")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		},
		new TabletMod("TowerDeliriumFogDissipationDelayNew", "Delirium Fog in Map lasts additional seconds before dissipating", "suffix", "Delirium")
		{
			MinRoll = 6f,
			MaxRoll = 12f
		},
		new TabletMod("TowerDeliriumFogPersistence", "Delirium Fog in Map dissipates % slower", "suffix", "Delirium")
		{
			MinRoll = 20f,
			MaxRoll = 30f
		},
		new TabletMod("TowerDeliriumDifficultyIncrease", "Delirium Fog in Map applies % increased Deliriousness to Players", "suffix", "Delirium")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		},
		new TabletMod("TowerDeliriumPackSizeIncrease", "Delirium Monsters in Map have % increased Pack Size", "suffix", "Delirium")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		},
		new TabletMod("TowerDeliriumDoodadsIncrease", "Delirium Fog in Map spawns % increased Fracturing Mirrors", "suffix", "Delirium")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		},
		new TabletMod("TowerDeliriumRareMonsterPause", "Slaying Rare Monsters in Map pauses the Delirium Mirror Timer for seconds", "suffix", "Delirium")
		{
			MinRoll = 3f,
			MaxRoll = 5f
		},
		new TabletMod("TowerDeliriumBossChance", "Delirium Encounters in Map are % more likely to spawn Unique Bosses", "suffix", "Delirium")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		},
		new TabletMod("TowerDeliriumAdditionalShardsChance", "Delirium Fog in Map spawns % increased MirrorShards", "suffix", "Delirium")
		{
			MinRoll = 12f,
			MaxRoll = 26f
		},
		new TabletMod("TowerRitualTributeIncrease", "Monsters Sacrificed at Ritual Altars in Map grant % increased Tribute", "suffix", "Ritual")
		{
			MinRoll = 18f,
			MaxRoll = 30f
		},
		new TabletMod("TowerRitualRerollCostIncrease", "Rerolling Favours at Ritual Altars in Map costs % reduced Tribute", "suffix", "Ritual")
		{
			MinRoll = 20f,
			MaxRoll = 30f
		},
		new TabletMod("TowerRitualDeferCostIncrease", "Deferring Favours at Ritual Altars in Map costs % reduced Tribute", "suffix", "Ritual")
		{
			MinRoll = 20f,
			MaxRoll = 30f
		},
		new TabletMod("TowerRitualDeferSpeed", "Favours Deferred at Ritual Altars in Map reappear % sooner", "suffix", "Ritual")
		{
			MinRoll = 25f,
			MaxRoll = 40f
		},
		new TabletMod("TowerRitualAdditionalReroll", "Ritual Altars in Map allow rerolling Favours additional times", "suffix", "Ritual")
		{
			MinRoll = 1f,
			MaxRoll = 3f
		},
		new TabletMod("TowerRitualChanceForNoCost", "Favours Rerolled at Ritual Altars in Map have % chance to cost no Tribute", "suffix", "Ritual")
		{
			MinRoll = 3f,
			MaxRoll = 6f
		},
		new TabletMod("TowerRitualRareMonsters", "Revived Monsters from Ritual Altars in Map have % increased chance to be Magic", "suffix", "Ritual")
		{
			MinRoll = 35f,
			MaxRoll = 70f
		},
		new TabletMod("TowerRitualMagicMonsters", "Revived Monsters from Ritual Altars in Map have % increased chance to be Rare", "suffix", "Ritual")
		{
			MinRoll = 25f,
			MaxRoll = 40f
		},
		new TabletMod("TowerRitualOmenChance", "Ritual Favours in Map have % increased chance to be Omens", "suffix", "Ritual")
		{
			MinRoll = 35f,
			MaxRoll = 70f
		},
		new TabletMod("TowerAbyssMonsterIncrease", "Abysses in Map spawn % increased Monsters", "suffix", "Abyss")
		{
			MinRoll = 20f,
			MaxRoll = 30f
		},
		new TabletMod("TowerAbyssRareMonsterIncrease", "additional Rare Monsters are spawned from Abysses in Map", "suffix", "Abyss")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerAbyssEffectivenessPerChasm", "Abyssal Monsters have % increased Effectiveness for each closed Pit, up to 100%", "suffix", "Abyss")
		{
			MinRoll = 8f,
			MaxRoll = 12f
		},
		new TabletMod("TowerAbyssDepthsChance", "Abysses in Map have % increased chance to lead to an Abyssal Depths", "suffix", "Abyss")
		{
			MinRoll = 10f,
			MaxRoll = 20f
		},
		new TabletMod("TowerAbyssAdditionalChance", "Map contains an additional Abyss", "suffix", "Abyss")
		{
			MinRoll = 1f,
			MaxRoll = 1f
		},
		new TabletMod("TowerAbyssIncreasedRewards", "Abyss Pits in Map are twice as likely to have Rewards", "suffix", "Abyss"),
		new TabletMod("TowerAbyss4AdditionalChance", "Map has % chance to contain four additional Abysses", "suffix", "Abyss")
		{
			MinRoll = 20f,
			MaxRoll = 40f
		},
		new TabletMod("TowerAbyssExtraModifiers", "% increased chance for Abyssal monsters in Map to have Abyssal Modifiers", "suffix", "Abyss")
		{
			MinRoll = 20f,
			MaxRoll = 30f
		},
		new TabletMod("TowerAbyssExtraTickets", "% increased chance for Desecrated Currency from Abysses in Map", "suffix", "Abyss")
		{
			MinRoll = 20f,
			MaxRoll = 30f
		},
		new TabletMod("TowerAbyssEnhancedMonstersPerChasm", "Abyssal Monsters in Map have increased Difficulty and Reward for each closed Pit", "suffix", "Abyss"),
		new TabletMod("TowerExpeditionExplosionRadius", "% increased Expedition Explosive Area of Effect in Map", "suffix", "Expedition")
		{
			MinRoll = 5f,
			MaxRoll = 10f
		},
		new TabletMod("TowerExpeditionLogbookIncrease", "% increased Quantity of Expedition Logbooks dropped by Runic Monsters in Map", "suffix", "Expedition")
		{
			MinRoll = 15f,
			MaxRoll = 25f
		},
		new TabletMod("TowerExpeditionRunicMonsters", "Map contains % increased number of Runic Monster Markers", "suffix", "Expedition")
		{
			MinRoll = 15f,
			MaxRoll = 25f
		},
		new TabletMod("TowerExpeditionIncreasedVerisium", "Monsters from Verisium Remnants drop % increased Verisium", "suffix", "Expedition")
		{
			MinRoll = 15f,
			MaxRoll = 25f
		},
		new TabletMod("TowerExpeditionUnearthedRares", "The first # unearthed Runic Monsters will be Rare Monsters in Map", "suffix", "Expedition")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerExpeditionAdditionalSentinels", "Expeditions contain # Additional Verisium Sentries in Map", "suffix", "Expedition")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerExpeditionIncreasedMonsterRarity", "% increased Expedition Monster Rarity in Map", "suffix", "Expedition")
		{
			MinRoll = 15f,
			MaxRoll = 25f
		},
		new TabletMod("TowerExpeditionFrozenBosses", "Expeditions contain # Additional Bosses encased in ice in Map", "suffix", "Expedition")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerExpeditionBuriedStrongboxes", "Expeditions contain # buried Strongboxes in Map", "suffix", "Expedition")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerExpeditionVaalRemnants", "Expeditions contain # Vaal Relics in Map", "suffix", "Expedition")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerExpeditionChanceForVerisiumRemnant", "Expeditions have +% Surpassing chance to contain an additional Verisium Remnant", "suffix", "Expedition")
		{
			MinRoll = 30f,
			MaxRoll = 40f
		},
		new TabletMod("TowerExpeditionChanceForTwinnedElites", "Expeditions have +% Surpassing chance to Duplicate Runic Monsters in Map", "suffix", "Expedition")
		{
			MinRoll = 30f,
			MaxRoll = 40f
		},
		new TabletMod("TowerExpedition2RunicModPassoverChance", "Verisium Remnants have +% chance to add an additional Runic Modifier in Map", "suffix", "Expedition")
		{
			MinRoll = 25f,
			MaxRoll = 35f
		},
		new TabletMod("TowerExpeditionRelicModEffect", "% increased Effect of Expedition Remnants in Map", "suffix", "Expedition")
		{
			MinRoll = 12f,
			MaxRoll = 18f
		},
		new TabletMod("TowerExpeditionRareMonsters", "% increased number of Rare Expedition Monsters in Map", "suffix", "Expedition")
		{
			MinRoll = 25f,
			MaxRoll = 40f
		},
		new TabletMod("TowerExpeditionRelicIncrease", "Expeditions in Map have +Remnants", "suffix", "Expedition")
		{
			MinRoll = 1f,
			MaxRoll = 2f
		},
		new TabletMod("TowerExpeditionExplosionPlacement", "% increased Expedition Explosive Placement Range in Map", "suffix", "Expedition")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		},
		new TabletMod("TowerExpeditionArtifactIncrease", "% increased quantity of Expedition Artifacts dropped by Monsters in Map", "suffix", "Expedition")
		{
			MinRoll = 15f,
			MaxRoll = 30f
		}
	};

	public static readonly List<JewelMod> AllJewelMods = LoadJewelMods();

	private static List<JewelMod> LoadJewelMods()
	{
		try
		{
			string path = Path.GetDirectoryName(typeof(ModDatabase).Assembly.Location) ?? "";
			string[] array = new string[5]
			{
				Path.Combine(path, "Data", "jewel_mod_ranges.json"),
				Path.Combine(path, "jewel_mod_ranges.json"),
				null,
				null,
				null
			};
			InlineArray5<string> buffer = default;
			buffer[0] = AppDomain.CurrentDomain.BaseDirectory;
			buffer[1] = "Plugins";
			buffer[2] = "StashUtility";
			buffer[3] = "Data";
			buffer[4] = "jewel_mod_ranges.json";
			array[2] = Path.Combine(buffer);
			array[3] = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "StashUtility", "jewel_mod_ranges.json");
			array[4] = "c:\\Users\\Zhu Xian\\source\\repos\\GameHelper2\\Plugins\\StashUtility\\Data\\jewel_mod_ranges.json";
			string[] array2 = array;
			foreach (string path2 in array2)
			{
				if (File.Exists(path2))
				{
					List<JewelMod> list = JsonConvert.DeserializeObject<List<JewelMod>>(File.ReadAllText(path2));
					if (list != null && list.Count > 0)
					{
						return list;
					}
				}
			}
		}
		catch
		{
		}
		return new List<JewelMod>();
	}
}
