using System;
using System.Collections.Generic;
using ClickableTransparentOverlay.Win32;
using GameHelper.Plugin;
using Newtonsoft.Json;

namespace RunecraftHelper;

public sealed class RunecraftHelperSettings : IPSettings
{
	public string League = "Runes of Aldur";

	public bool LeaguePinned;

	public bool UseCustomLeague;

	public int CacheTtlMinutes = 60;

	public DateTime LastSyncUtc = DateTime.MinValue;

	public RewardColorMode ColorMode = RewardColorMode.Relative;

	public float OverlayXOffset;

	public PriceCurrency DisplayCurrency;

	public bool ShowGlowRunes;

	[JsonIgnore]
	public bool RuneChainEnabled = true;

	public float RuneChainBaseMonsterEx = 30f;

	[JsonIgnore]
	public bool RuneChainPowerInChain;

	[JsonIgnore]
	public float RuneChainPowerFactor = 1.5f;

	public List<RuneChainEntry> RuneChainWeights = new List<RuneChainEntry>();

	public int RuneChainDefaultsVersion;

	[JsonIgnore]
	public bool RuneChainAffectsRoute = true;

	public bool ShowWindow;

	public bool ShowMonolithRewards;

	public float MonolithRewardsMinExalted;

	public float MonolithHighlightThreshold;

	public bool DrawMonolithValueOnMap;

	public bool ShowChosenRuneOnMap = true;

	public bool ShowHoleCountOnMap;

	public bool ShowExpeditionDebug;

	public bool ShowExpeditionGridValue;

	public bool ShowExpeditionGates;

	public bool ShowExpeditionProps;

	public int ExpGateFloodMaxRadius = 36;

	public int ExpGateFloodMaxCells = 1200;

	public int ExpGateDiskRadius = 7;

	public bool ShowExpeditionHeatmap;

	public bool ShowExpeditionHeatmapMarkers;

	public int ExpHeatmapRadius = 70;

	public bool ShowExpeditionSpine;

	public bool ExpLogPlanner;

	public bool ShowExpeditionPlanner;

	public bool ExpPlannerRunHotkeyEnabled;

	public VK ExpPlannerRunHotkey = VK.LSHIFT;

	public int ExpPlacementDistancePct;

	public int ExpBlastRadiusPct;

	public int ExpTotalChargesManual = 15;

	public float ExpMonolithMinEx;

	public int ExpMonolithMinSockets = 7;

	[JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
	public List<ExpPropRule> ExpPropRules = new List<ExpPropRule>
	{
		new ExpPropRule
		{
			PathContains = "ExplodingFill",
			Radius = 55f
		},
		new ExpPropRule
		{
			PathContains = "Objects/OilWell",
			Radius = 112f
		},
		new ExpPropRule
		{
			PathContains = "Objects/FaridunExplosive",
			Radius = 74f
		}
	};

	public int ExpPropRulesVersion;

	public Dictionary<string, float> ExpRewardWeights = new Dictionary<string, float>(StringComparer.Ordinal);

	public List<WeightProfile> ExpBuffProfiles = new List<WeightProfile>();

	public string ExpActiveBuffProfile = string.Empty;

	public List<WeightProfile> ExpTargetProfiles = new List<WeightProfile>();

	public string ExpActiveTargetProfile = string.Empty;

	public int ExpMinMarkersPerSpareCharge = 2;

	public int ExpMarkerWeightWhite = 10;

	public int ExpMarkerWeightMagic = 30;

	public int ExpMarkerWeightGold = 60;

	public int ExpMarkerWeightLogbook = 100;

	[JsonIgnore]
	public bool HighlightLockedRecipeInPanel => true;

	[JsonIgnore]
	public bool HideMapValueWhenPanelOpen => true;

	[JsonIgnore]
	public bool AutoDetectCoopMode => true;

	[JsonIgnore]
	public bool EnableCoopMode => false;

	public bool SyncLargeMapCalibrationFromRadar = true;

	public float MapValueScaleMultiplier = 1f;

	public float MapValueXOffset = 0f;

	public float MapValueYOffset = 0f;

	public float MapLabelFontScale = 0.90f;

	public int ExpPlacementDistSafetyPct = 5;

	public int ExpBlastRadiusSafetyPct = 5;

	public bool ExpAvoidWallEdge = true;

	public bool ExpShow3DChargeLabels = true;
}
