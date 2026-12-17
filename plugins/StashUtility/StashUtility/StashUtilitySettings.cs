using System.Collections.Generic;
using System.Numerics;
using GameHelper.Plugin;
using StashUtility.Models;

namespace StashUtility;

public sealed class StashUtilitySettings : IPSettings
{
	public bool EnableWaystoneManager = true;

	public bool EnableTabletManager = true;

	public bool EnableTabletUI = true;

	public bool DisableBadTabletHighlight;

	public bool ShowOverlayInBackground;

	public string PathString = "2,0,0,0,1,1,45,0,1";

	public int MinTier = 1;

	public bool FilterMaxRevives;

	public int MaxRevivesAvailable;

	public bool FilterMinItemRarity;

	public int MinItemRarity;

	public bool FilterMaxItemRarity;

	public int MaxItemRarity = 200;

	public bool FilterMinPackSize;

	public int MinPackSize;

	public bool FilterMaxPackSize;

	public int MaxPackSize = 100;

	public bool FilterMinMonsterRarity;

	public int MinMonsterRarity;

	public bool FilterMaxMonsterRarity;

	public int MaxMonsterRarity = 100;

	public bool FilterMinMonsterEffectiveness;

	public int MinMonsterEffectiveness;

	public bool FilterMaxMonsterEffectiveness;

	public int MaxMonsterEffectiveness = 100;

	public bool FilterMinWaystoneDropChance;

	public int MinWaystoneDropChance;

	public bool FilterMaxWaystoneDropChance;

	public int MaxWaystoneDropChance = 300;

	public bool FilterMinExplicitMods;

	public int MinExplicitMods;

	public bool FilterMaxExplicitMods;

	public int MaxExplicitMods = 10;

	public bool FilterGreatRarity;

	public int MinGreatRarity = 30;

	public bool FilterGreatPackSize;

	public int MinGreatPackSize = 20;

	public bool FilterGreatMonstRarity;

	public int MinGreatMonstRarity = 20;

	public bool FilterGreatEffect;

	public int MinGreatEffect = 15;

	public bool FilterGreatDropChance;

	public int MinGreatDropChance = 120;

	public bool FilterGreatExplicitMods;

	public int MinGreatExplicitMods;

	public bool FilterGreatMaxExplicitMods;

	public int MaxGreatExplicitMods = 10;

	public int GreatIndicatorPosition;

	public float GreatIndicatorSize = 20f;

	public bool FilterTabletGreat;

	public int MinTabletGoodMods = 2;

	public int MinTabletGoodModsToHighlight = 1;

	public Vector4 GoodColor = new Vector4(0f, 0.85f, 1f, 1f);

	public Vector4 BadColor = new Vector4(1f, 0.25f, 0f, 1f);

	public Vector4 TabletGoodColor = new Vector4(0.85f, 0.2f, 1f, 1f);

	public Vector4 TabletBadColor = new Vector4(0.75f, 0f, 0.15f, 1f);

	public Vector4 NeutralColor = new Vector4(1f, 1f, 0f, 0.7f);

	public Vector4 NormalRarityColor = new Vector4(0.8f, 0.8f, 0.8f, 1f);

	public Vector4 MagicRarityColor = new Vector4(0.4f, 0.6f, 1f, 1f);

	public Vector4 RareRarityColor = new Vector4(1f, 0.85f, 0f, 1f);

	public Vector4 ColorGreat = new Vector4(10f / 255f, 212f / 255f, 7f / 255f, 1f);

	public Vector4 TabletColorGreat = new Vector4(1f, 200f / 255f, 0f, 1f);

	public float BorderThickness = 3f;

	public float BorderMargin = 4f;

	public float RarityIndicatorSize = 10f;

	public bool ShowRarityBorder = true;

	public bool ShowModBorder = true;

	public bool ShowTabletModBorder = true;

	public bool HideNormalWaystones;

	public int FrameStyleBad;

	public int FrameStyleGood;

	public int ScanStartOffset = 32;

	public int ScanEndOffset = 1536;

	public bool RedTakesPriority = true;

	public bool RequireAllGoodMods;

	public bool FilterBadModsOnlyOnHighlighted;

	public List<string> GoodModPatterns = new List<string>();

	public List<string> BadModPatterns = new List<string>();

	public List<string> TabletGoodModPatterns = new List<string>();

	public List<string> TabletBadModPatterns = new List<string>();

	public List<string> TabletGodModPatterns = new List<string>();

	public Dictionary<string, float> TabletModRequiredMinRolls = new Dictionary<string, float>();

	public int MinGoodModsToIgnoreBad = 3;

	public bool EnableJewelManager = true;

	public int MinJewelGoodModsToHighlight = 1;

	public bool FilterJewelGreat;

	public int MinJewelGoodMods = 2;

	public Vector4 JewelGoodColor = new Vector4(0f, 1f, 0.4f, 1f);

	public Vector4 JewelBadColor = new Vector4(1f, 0.2f, 0.2f, 1f);

	public Vector4 JewelColorGreat = new Vector4(1f, 0.84f, 0f, 1f);

	public List<string> JewelGoodModPatterns = new List<string>();

	public List<string> JewelBadModPatterns = new List<string>();

	public Dictionary<string, float> JewelModRequiredMinRolls = new Dictionary<string, float>();

	public Dictionary<string, List<JewelGroup>> JewelCategoryGroups = new Dictionary<string, List<JewelGroup>>();

	public bool EnableDebugProbe;

	public bool EnableMerchantPurchasePanel;

	public static readonly string[] TabletTypes = new string[8] { "Breach Tablet", "Expedition Tablet", "Delirium Tablet", "Ritual Tablet", "Irradiated Tablet", "Overseer Tablet", "Abyss Tablet", "Temple Tablet" };

	public Dictionary<string, TabletProfile> TabletProfiles = new Dictionary<string, TabletProfile>();
}
