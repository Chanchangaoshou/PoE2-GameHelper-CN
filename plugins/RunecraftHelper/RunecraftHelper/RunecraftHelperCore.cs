using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClickableTransparentOverlay.Win32;
using GameHelper;
using GameHelper.Localization;
using GameHelper.Plugin;
using GameHelper.RemoteEnums;
using GameHelper.RemoteEnums.Entity;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.Utils;
using GameOffsets.Natives;
using GameOffsets.Objects.States.InGameState;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RunecraftHelper;

public sealed class RunecraftHelperCore : PCore<RunecraftHelperSettings>
{
	private readonly record struct Recipe(int Count, nint RowAddress, string MetaId, string DdsArt, string Name, string Id);

	private enum ExpKind
	{
		Detonator,
		Charge,
		Chest,
		Marker,
		Remnant,
		Monolith,
		Sentinel
	}

	private readonly struct ExpItem(ExpKind kind, Vector2 pos, StdTuple3D<float> world, string info, double value, int chainIndex, float straight, float path, float cost)
	{
		public ExpKind Kind { get; } = kind;

		public Vector2 Pos { get; } = pos;

		public StdTuple3D<float> World { get; } = world;

		public string Info { get; } = info;

		public double Value { get; } = value;

		public int ChainIndex { get; } = chainIndex;

		public float Straight { get; } = straight;

		public float Path { get; } = path;

		public float Cost { get; } = cost;
	}

	private readonly struct ExpGate(Vector2 grid, float worldZ, bool blocked, List<(int, int)>? footprint)
	{
		public Vector2 Grid { get; } = grid;

		public float WorldZ { get; } = worldZ;

		public bool Blocked { get; } = blocked;

		public List<(int, int)>? Footprint { get; } = footprint;
	}

	private sealed class ExpHeatLayer
	{
		public double[]? Grid;

		public int Nx;

		public int Ny;

		public float MinX;

		public float MinY;

		public float Step;

		public string Sig = string.Empty;
	}

	private readonly struct ExpRoutePoint(Vector2 grid, StdTuple3D<float> world, double marginal, int captured, Vector2 targetGrid, float targetWorldZ, string dbg, bool sentinel = false)
	{
		public Vector2 Grid { get; } = grid;

		public StdTuple3D<float> World { get; } = world;

		public double Marginal { get; } = marginal;

		public int Captured { get; } = captured;

		public Vector2 TargetGrid { get; } = targetGrid;

		public float TargetWorldZ { get; } = targetWorldZ;

		public string Dbg { get; } = dbg;

		public bool Sentinel { get; } = sentinel;
	}

	private sealed class ExpPathCache
	{
		private readonly ConcurrentDictionary<object, int> doorIds = new ConcurrentDictionary<object, int>(ReferenceEqualityComparer.Instance);

		private int nextDoorId;

		public readonly ConcurrentDictionary<(int, int, int, int, int), float> Length = new ConcurrentDictionary<(int, int, int, int, int), float>();

		public readonly ConcurrentDictionary<(int, int, int, int, int), List<Vector2>?> Path = new ConcurrentDictionary<(int, int, int, int, int), List<Vector2>>();

		public readonly ConcurrentDictionary<(int, int, int, int, int), float> ReachLen = new ConcurrentDictionary<(int, int, int, int, int), float>();

		private readonly ConcurrentDictionary<int, int[]?> components = new ConcurrentDictionary<int, int[]>();

		private long calls;

		private long hits;

		private long aStarTicks;

		private const long MaxLabelCells = 16000000L;

		public long Calls => Interlocked.Read(in calls);

		public long Hits => Interlocked.Read(in hits);

		public long AStarTicks => Interlocked.Read(in aStarTicks);

		public void Miss()
		{
			Interlocked.Increment(ref calls);
		}

		public void Hit()
		{
			Interlocked.Increment(ref hits);
		}

		public void AddAStarTicks(long t)
		{
			Interlocked.Add(ref aStarTicks, t);
		}

		public int DoorId(HashSet<(int, int)>? doors)
		{
			if (doors == null)
			{
				return 0;
			}
			return doorIds.GetOrAdd(doors, (object _) => Interlocked.Increment(ref nextDoorId));
		}

		public int[]? Components(byte[] data, int bpr, HashSet<(int, int)>? doors, int doorId)
		{
			if (components.TryGetValue(doorId, out int[] value))
			{
				return value;
			}
			int num = bpr * 2;
			int num2 = ((bpr > 0) ? (data.Length / bpr) : 0);
			int[] array = null;
			if (num > 0 && num2 > 0 && (long)num * (long)num2 <= 16000000)
			{
				array = new int[num * num2];
				for (int i = 0; i < array.Length; i++)
				{
					array[i] = -1;
				}
				Stack<int> stack = new Stack<int>();
				int num3 = 0;
				for (int j = 0; j < num2; j++)
				{
					for (int k = 0; k < num; k++)
					{
						int num4 = j * num + k;
						if (array[num4] != -1)
						{
							continue;
						}
						if (!LineWalker.IsWalkable(data, bpr, k, j, doors))
						{
							array[num4] = -2;
							continue;
						}
						int num5 = (array[num4] = num3++);
						stack.Push(num4);
						while (stack.Count > 0)
						{
							int num6 = stack.Pop();
							int num7 = num6 % num;
							int num8 = num6 / num;
							for (int l = -1; l <= 1; l++)
							{
								for (int m = -1; m <= 1; m++)
								{
									if (m == 0 && l == 0)
									{
										continue;
									}
									int num9 = num7 + m;
									int num10 = num8 + l;
									if (num9 < 0 || num10 < 0 || num9 >= num || num10 >= num2)
									{
										continue;
									}
									int num11 = num10 * num + num9;
									if (array[num11] == -1)
									{
										if (!LineWalker.IsWalkable(data, bpr, num9, num10, doors))
										{
											array[num11] = -2;
											continue;
										}
										array[num11] = num5;
										stack.Push(num11);
									}
								}
							}
						}
					}
				}
			}
			components[doorId] = array;
			return array;
		}
	}

	private sealed class ExpRouteInputs
	{
		public byte[]? WalkData;

		public int Bpr;

		public HashSet<(int, int)>? Doors;

		public bool HasDetonator;

		public Vector2 DetonatorPos;

		public StdTuple3D<float> DetonatorWorld;

		public int Budget;

		public float EffDist;

		public float EffRadius;

		public float StepDist;

		public List<Vector2> TPos = new List<Vector2>();

		public List<StdTuple3D<float>> TWorld = new List<StdTuple3D<float>>();

		public List<double> TW = new List<double>();

		public List<int> TWaves = new List<int>();

		public List<double> TUplift = new List<double>();

		public List<double> TReward = new List<double>();

		public List<Vector2> PropPos = new List<Vector2>();

		public List<float> PropRadius = new List<float>();

		public List<int> TRuneId = new List<int>();

		public bool ChainOrder;

		public float ChainBaseEx;

		public List<bool> TPrimary = new List<bool>();

		public List<bool> TSentinel = new List<bool>();

		public bool MarkerCoverageMode;

		public int MinMarkers = 2;

		public bool AvoidWallEdge;

		public List<ExpGateInput> Gates = new List<ExpGateInput>();

		public List<string>? Log;
	}

	private sealed class ExpGateInput
	{
		public Vector2 Center;

		public float WorldZ;

		public HashSet<(int, int)> Footprint = new HashSet<(int, int)>();
	}

	private sealed class ExpRouteResult
	{
		public List<ExpRoutePoint> Route = new List<ExpRoutePoint>();

		public double Weight;

		public int Covered;

		public int Targets;

		public bool HaveStart;

		public float NearestStraight = -1f;

		public float NearestPath = -1f;

		public List<string>? Log;

		public double ComputeMs;

		public long AStarCalls;

		public long AStarHits;

		public double AStarMs;

		public string Phase = string.Empty;

		public List<Vector2> SpinePts = new List<Vector2>();

		public List<float> SpineZs = new List<float>();

		public List<int> SpineAnchorIdx = new List<int>();
	}

	private readonly struct ExpCachedTarget(Vector2 pos, StdTuple3D<float> world, ExpKind kind, string info, double value, float groundZ = 0f, int waves = 0, double uplift = 0.0, int runeId = -1, double reward = 0.0, int sockets = 0)
	{
		public Vector2 Pos { get; } = pos;

		public StdTuple3D<float> World { get; } = world;

		public ExpKind Kind { get; } = kind;

		public string Info { get; } = info;

		public double Value { get; } = value;

		public float GroundZ { get; } = groundZ;

		public int Waves { get; } = waves;

		public double Uplift { get; } = uplift;

		public double Reward { get; } = reward;

		public int Sockets { get; } = sockets;

		public int RuneId { get; } = runeId;
	}

	private enum OfferDrop
	{
		Offered,
		NoRuneAtAnchor,
		SizeOverHoles,
		AnchorMismatch,
		LevelBand,
		PartialWeights,
		AreaTags
	}

	private enum MapRuneMode
	{
		None,
		Replace,
		Append
	}

	private sealed class MonoFile
	{
		public Dictionary<string, string>? runes { get; set; }

		public List<MonoRecipe>? recipes { get; set; }

		public List<RuneWeight>? runeWeights { get; set; }
	}

	private sealed class RuneWeight
	{
		public int rune { get; set; }

		public int pos { get; set; }

		public int size { get; set; }

		public int minLevel { get; set; }
	}

	private sealed class MonoRecipe
	{
		public int row { get; set; }

		public string id { get; set; } = string.Empty;

		public int size { get; set; }

		public int category { get; set; }

		public List<int>? runeIdx { get; set; }

		public List<string>? runes { get; set; }

		public MonoReward? reward { get; set; }

		public int rewardCount { get; set; }

		public string description { get; set; } = string.Empty;

		public int minLevel { get; set; }

		public int maxLevel { get; set; }

		public List<int>? areaTags { get; set; }
	}

	private sealed class MonoReward
	{
		public int idx { get; set; }

		public string id { get; set; } = string.Empty;

		public string name { get; set; } = string.Empty;
	}

	private sealed class MonoView
	{
		public long EntityId;

		public uint EntityNum;

		public string Path = string.Empty;

		public long StationAddr;

		public float Distance;

		public Vector2 GridPos;

		public float TerrainHeight;

		public bool HasPos;

		public double Best;

		public double BestOffered;

		public int HoleCount;

		public int SocketsState = -1;

		public int AreaLevel;

		public int Field40 = int.MinValue;

		public int Field44 = int.MinValue;

		public int GlowCount = -1;

		public int Activated = -1;

		public int RecipeMode = -1;

		public bool IsForeign;

		public int AnchorIdx = -1;

		public int AnchorPos = -1;

		public string AnchorName = "?";

		public bool IsUnique;

		public bool IsRerolled;

		public bool PanelOpen;

		public string SelectedRecipeId = string.Empty;

		public string StationDiag = string.Empty;

		public string SmStates = string.Empty;

		public bool RunesEmpowered;

		public double BestCombined;

		public double ChainBestEx;

		public string ChainBestRune = string.Empty;

		public string ChainBestRecipeId = string.Empty;

		public int ExpectedWaves;

		public List<MonoCand> Candidates = new List<MonoCand>();

		public List<string> GlowRuneLabels = new List<string>();

		public List<int> GlowSockets = new List<int>();

		public List<MonoRecipe> Offered = new List<MonoRecipe>();
	}

	private sealed class MonoCand
	{
		public string Reward = string.Empty;

		public int Count;

		public int Size;

		public double UnitEx;

		public bool Priced;

		public string Runes = string.Empty;

		public int Row;

		public int Category;

		public int RewardIdx = -1;

		public string RewardId = string.Empty;

		public int MinLevel;

		public int MaxLevel;

		public bool Full;

		public string PriceVia = string.Empty;
	}

	private const int BugReportStationBytes = 224;

	private const int BugReportMaxOffers = 40;

	private const int BugReportMaxBigRows = 48;

	private const int BugReportBigHoles = 8;

	private HashSet<string>? bigRecipeIds;

	private string bugReportText = string.Empty;

	private bool bugReportOpen;

	private bool bugReportCopied;

	private static readonly uint[] PanelFlagFingerprints = new uint[5] { 4599537u, 5254899u, 5254903u, 5517041u, 5254897u };

	private const int GateStep = 0;

	private const int ViewportStep = 2;

	private nint resolvedViewport;

	private bool coopActive;

	private bool coopOtherKnown;

	private Vector2 coopOtherPos;

	private float coopOtherHeight;

	private nint coopPanelRoot;

	private long coopSearchNextTicks;

	private const int ScrollOffsetFieldOffset = 264;

	private Vector2 viewportScrollOffset;

	private const int NameWStringOffset = 856;

	private const int UiElementChildrenOffset = 16;

	private const int CoopSearchMaxDepth = 4;

	private const int CoopSearchMaxChildren = 100;

	private const long CoopSearchIntervalMs = 500L;

	private const float CoopOffCentrePx = 35f;

	private const int UiElementFlagsOffset = 360;

	private const int IsVisibleBit = 11;

	private const uint IsVisibleMask = 2048u;

	private const int TableRowsVectorOffset = 40;

	private const int DatPathOffset = 8;

	private const int BaseItemTypeStride = 365;

	private const int BaseItemTypeIdOffset = 0;

	private const int BaseItemTypeNameOffset = 32;

	private const int BaseItemTypeArtOffset = 120;

	private const int ArtSubPathOffset = 8;

	private const int RecipeRowBackPtrOffset = 1328;

	private const int RecipeRewardItemOffset = 44;

	private const int RecipeMinLevelOffset = 36;

	private const int RecipeMaxLevelOffset = 40;

	private nint processHandle = IntPtr.Zero;

	private int handlePid;

	private readonly List<Recipe> recipes = new List<Recipe>();

	private readonly PriceCache priceCache = new PriceCache();

	private DateTime nextAutoRefreshCheckUtc = DateTime.MinValue;

	private DateTime nextLeagueCheckUtc = DateTime.MinValue;

	private DateTime lastSeenLeagueListUtc = DateTime.MinValue;

	private string leagueNoteFrom = string.Empty;

	private string leagueNoteTo = string.Empty;

	private Dictionary<string, (string MetaId, string DdsArt)> nameToArtId = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

	private DateTime nameToArtNextTryUtc = DateTime.MinValue;

	private Dictionary<string, string> metaToLocalName = new Dictionary<string, string>(StringComparer.Ordinal);

	private DateTime metaToLocalNextTryUtc = DateTime.MinValue;

	private PluginLocalization? loc;

	private const string MonolithDevicePath = "Expedition2Encounter";

	private readonly Dictionary<long, UiElementBaseOffset> frameBaseCache = new Dictionary<long, UiElementBaseOffset>();

	private readonly List<(Vector2 Pos, Vector2 Size, double Total, bool Priced, bool Locked, string Rune, bool BestPrice, bool BestRune, uint RuneColor)> overlayRows = new List<(Vector2, Vector2, double, bool, bool, string, bool, bool, uint)>();

	private readonly List<(nint Addr, double Total, bool Priced, bool Locked, string Rune, double RuneMult, bool ChainRune)> rowScratch = new List<(nint, double, bool, bool, string, double, bool)>();

	private readonly Dictionary<long, (Vector2 Pos, Vector2 Size, int StaleFrames)> lastGoodGeom = new Dictionary<long, (Vector2, Vector2, int)>();

	private const int MaxStaleGeomFrames = 6;

	private const uint ColorWhite = uint.MaxValue;

	private const uint ColorGreen = 4283826005u;

	private const uint ColorYellow = 4283826175u;

	private const uint ColorRed = 4282401023u;

	private const uint ColorShadow = 3422552064u;

	private const uint ColorPriceBg = 3858759680u;

	private const uint ColorGold = 4278245375u;

	private const uint ColorGlowRune = 4283288831u;

	private const uint ColorRuneNeutral = 4288322202u;

	private string lockedPanelMetaId = string.Empty;

	private string lockedPanelName = string.Empty;

	private const float MonolithMapBgAlpha = 0.55f;

	private static readonly int UiBaseSize = Unsafe.SizeOf<UiElementBaseOffset>();

	private readonly byte[] uiBaseBuf = new byte[UiBaseSize];

	private Dictionary<string, string> metaIdToEnglish = new Dictionary<string, string>(StringComparer.Ordinal);

	private const uint PROCESS_VM_READ = 16u;

	private const uint PROCESS_QUERY_INFORMATION = 1024u;

	private static readonly int[] ExpWidgetPath = new int[4] { 97, 9, 17, 1 };

	private const int ExpControllerOffset = 864;

	private const int ExpCtrlPlacementStateOffset = 480;

	private const int ExpPlacementTotalOffset = 104;

	private const int ExpPlacementPlacedVecOffset = 64;

	private const int ExpCtrlTypeIdOffset = 48;

	private const int ExpCtrlTypeId = 51;

	private const int ExpCtrlManagerOffset = 72;

	private static readonly int[] ServerDataExpCtrlOffsets = new int[3] { 10032, 9624, 9752 };

	private const int ServerDataScanStart = 9216;

	private const int ServerDataScanEnd = 10240;

	private const int AreaMapModsVecOffset = 360;

	private const int StatMapExpeditionExplosiveRadiusPct = 13234;

	private const int StatMapExpeditionExplosiveAoEPct = 13235;

	private const int StatMapExpeditionPlacementRangePct = 13448;

	private const string ExpDetonatorPath = "Metadata/MiscellaneousObjects/Expedition/ExpeditionDetonator";

	private const string ExpExplosivePath = "Metadata/MiscellaneousObjects/Expedition/ExpeditionExplosive";

	private const string ExpMarkerPath = "Metadata/MiscellaneousObjects/Expedition/ExpeditionMarker";

	private const string ExpRelicPath = "Metadata/MiscellaneousObjects/Expedition/ExpeditionRelic";

	private const string ExpMonolithPath = "Expedition2Encounter";

	private const string ExpSentinelPath = "Sentinel/SentinelRandomEncounterObject";

	private const string ExpPropScanLeague = "Leagues/Expedition/";

	private const string ExpPropScanObjects = "/Objects/";

	private static readonly Dictionary<string, string> ExpRewardLabels = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["RewardChestCurrency"] = "通货",
		["RewardChestCurrencyRare"] = "通货（稀有）",
		["RewardChestGeneric"] = "通用宝箱",
		["RewardChestUnique"] = "暗金装备",
		["RewardChestGems"] = "宝石",
		["RewardChestMaps"] = "地图 / 换界石",
		["RewardChestTrinkets"] = "饰品",
		["RewardChestArmour"] = "护甲",
		["RewardChestWeapons"] = "武器",
		["RewardChestRunes"] = "符文",
		["RewardChestBreach"] = "裂隙",
		["RewardChestRitual"] = "祭祀",
		["RewardChestExpedition"] = "探险"
	};

	private const float ExpDefaultRewardWeight = 1f;

	private static readonly Dictionary<string, float> ExpDefaultRewardWeights = new Dictionary<string, float>(StringComparer.Ordinal)
	{
		["RewardChestCurrencyRare"] = 40f,
		["RewardChestArmour"] = 10f,
		["RewardChestWeapons"] = 10f,
		["RewardChestCurrency"] = 25f
	};

	private const float ExpBasePlacementDistanceGrand = 108f;

	private const float ExpBasePlacementDistanceNormal = 90f;

	private const float ExpBaseBlastRadiusGrand = 37f;

	private const float ExpBaseBlastRadiusNormal = 30f;

	private string expAreaTagId = string.Empty;

	private bool expAreaTagIsLogbook;

	private const float ExpStepMarginGrid = 1f;

	private readonly List<ExpItem> expItems = new List<ExpItem>();

	private DateTime expNextScanUtc = DateTime.MinValue;

	private bool expHasDetonator;

	private bool expDetonatorActivated;

	private Vector2 expDetonatorPos;

	private int expTotalCharges;

	private int expPlacedFromCtrl;

	private int expPlacedFromEntities;

	private readonly HashSet<uint> expPlacedIds = new HashSet<uint>();

	private bool expCtrlResolved;

	private string expCtrlSource = "none";

	private nint expCtrlVtable;

	private bool expHudResolved;

	private int expHudTotal;

	private int expHudRemaining;

	private int expPlacedMax;

	private string expScanStatus = "idle";

	private byte[]? expWalkData;

	private int expBpr;

	private HashSet<(int, int)>? expDoors;

	private readonly List<ExpGate> expGates = new List<ExpGate>();

	private readonly Dictionary<uint, List<(int, int)>> expGateFootprints = new Dictionary<uint, List<(int, int)>>();

	private string expGateFloodSig = string.Empty;

	private string expRelicSig = string.Empty;

	private string expProfileInput = string.Empty;

	private string expInventorySig = string.Empty;

	private string expMarkerHeightSig = string.Empty;

	private readonly ExpHeatLayer expHeatAll = new ExpHeatLayer();

	private readonly ExpHeatLayer expHeatMarkers = new ExpHeatLayer();

	private StdTuple3D<float> expDetonatorWorld;

	private float expDetonatorTerrainHeight;

	private int expBlastAoEPct;

	private Vector2 expLastPlacedPos;

	private bool expHasLastPlacedPos;

	private DateTime expNextRadarSyncUtc = DateTime.MinValue;

	private string expRadarSyncStatus = string.Empty;

	private readonly List<(Vector2 Pos, float Radius)> expProps = new List<(Vector2, float)>();

	private readonly SortedSet<string> expPropUnmatched = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly List<ExpRoutePoint> expRoute = new List<ExpRoutePoint>();

	private readonly List<Vector2> expSpinePts = new List<Vector2>();

	private readonly List<float> expSpineZs = new List<float>();

	private readonly List<int> expSpineAnchorIdx = new List<int>();

	private double expRouteWeight;

	private int expRouteCovered;

	private int expRouteTargets;

	private string expRouteFingerprint = string.Empty;

	private volatile bool expComputing;

	private readonly object expResultLock = new object();

	private ExpRouteResult? expPendingResult;

	private string expPendingFingerprint = string.Empty;

	private double expLastComputeMs;

	private double expLastAStarMs;

	private long expLastAStarCalls;

	private long expLastAStarHits;

	private string expLastPhase = string.Empty;

	[ThreadStatic]
	private static ExpPathCache? expCache;

	private readonly Dictionary<long, ExpCachedTarget> expTargetCache = new Dictionary<long, ExpCachedTarget>();

	private string expCachedAreaHash = string.Empty;

	private readonly Dictionary<string, nint> expRewardIconCache = new Dictionary<string, nint>(StringComparer.Ordinal);

	private const float ExpWorldPerGrid = 10.869565f;

	private const int ExpPropRulesRevision = 2;

	private static readonly (string PathContains, float Radius)[] ExpPropRuleAdditions = new (string, float)[2]
	{
		("Objects/OilWell", 112f),
		("Objects/FaridunExplosive", 74f)
	};

	private string expLogPath = string.Empty;

	private int expLogLines;

	private const int ExpGrandChargeThreshold = 10;

	private const float ExpSpineStep = 4f;

	private const double ExpChargeOpportunityEx = 8.0;

	private Dictionary<string, string> relicModNames = new Dictionary<string, string>(StringComparer.Ordinal);

	private bool relicModNamesLoadTried;

	private const int StationOwnerOffset = 16;

	private const int StationAnchorRefOffset = 40;

	private const int StationAnchorHolderOffset = 48;

	private const int StationHoleCountOffset = 56;

	private const int StationAnchorPosOffset = 60;

	private const int StationSelectedRecipeOffset = 96;

	private const int StationRecipeModeOffset = 88;

	private const int StationRunesEmpoweredOffset = 93;

	private const int StationPanelOpenOffset = 184;

	private const int StateMachineListenerVecOffset = 32;

	private const int StationListenerSubOffset = 160;

	private const int ExpeditionRuneStride = 124;

	private const int RuneCount = 34;

	private static readonly string[] AllRuneNames = new string[34]
	{
		"Fire", "Cold", "Lightning", "Tempest", "Momentum", "Bloodletting", "Stone", "Adaptive", "Arcane", "Toxic",
		"Electrocuting", "Protective", "Cyclonic", "Vision", "Tidal", "Rebirth", "Prismatic", "Gasp", "Moon", "Celestial",
		"Opulent", "Rage", "Wisdom", "Sky", "Earth", "Life", "Bond", "Ward", "Soul", "Death",
		"Oath", "Time", "Power", "Bait"
	};

	private static readonly Dictionary<string, string> RuneEffects = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["Fire"] = "怪物获得额外火焰伤害",
		["Cold"] = "怪物获得额外冰霜伤害",
		["Lightning"] = "怪物获得额外闪电伤害",
		["Tempest"] = "击中感电与冰缓；怪物免疫感电",
		["Momentum"] = "移速提高、无法被减速并减速玩家",
		["Bloodletting"] = "生命偷取 + 击中施加腐化之血",
		["Stone"] = "力量转护甲 + 极高眩晕门槛",
		["Adaptive"] = "自适应所受元素抗性",
		["Arcane"] = "部分最大生命转化为能量护盾",
		["Toxic"] = "所有伤害均可中毒 + 中毒几率",
		["Electrocuting"] = "闪电伤害 + 触电控制",
		["Protective"] = "特殊效果（服务端）",
		["Cyclonic"] = "特殊效果（服务端）",
		["Vision"] = "反射诅咒、感电与冰缓",
		["Tidal"] = "特殊效果（服务端）",
		["Rebirth"] = "复活机制（服务端）",
		["Prismatic"] = "全元素抗性 + 随机元素伤害",
		["Gasp"] = "火山效果：火焰伤害 + 点燃",
		["Moon"] = "特殊效果（服务端）",
		["Celestial"] = "特殊效果（服务端）",
		["Opulent"] = "富饶奖励词缀（大幅增加掉落）",
		["Rage"] = "特殊效果（服务端）",
		["Wisdom"] = "击杀额外经验值",
		["Sky"] = "特殊效果（服务端）",
		["Earth"] = "特殊效果（服务端）",
		["Life"] = "提高坦度 + 生命回复",
		["Bond"] = "死亡时传递稀有词缀并治疗附近稀有怪",
		["Ward"] = "生命转为结界；结界存在时更强",
		["Soul"] = "灵魂联结（共享增益）",
		["Death"] = "特殊效果（服务端）",
		["Oath"] = "特殊效果（服务端）",
		["Time"] = "特殊效果（服务端）",
		["Power"] = "力量增幅（强化连锁中的其他符文）",
		["Bait"] = "占位符文（无怪物增益）"
	};

	private const int MaxGlowRuneLabels = 3;

	private List<MonoRecipe> monolithRecipes = new List<MonoRecipe>();

	private const int AreaContentTagsVecOffset = 272;

	private readonly HashSet<int> areaContentTags = new HashSet<int>();

	private string areaContentTagsHash = string.Empty;

	private bool areaContentTagsOk;

	private readonly List<double> monoPriceScratch = new List<double>();

	private Dictionary<int, string> runeNames = new Dictionary<int, string>();

	private Dictionary<long, int> partialMinLevel = new Dictionary<long, int>();

	private bool monolithLoadTried;

	private List<MonoView> monolithViews = new List<MonoView>();

	private DateTime nextMonolithScanUtc = DateTime.MinValue;

	private const double MapCameraAngle = 0.6754424205218056;

	private readonly List<(string Text, uint Col, float Width)> mapLabelParts = new List<(string, uint, float)>();

	private const string MapLabelSeparator = " | ";

	private int monolithDebugSel;

	private static readonly RuneChainEntry[] DefaultRuneChainWeights = new RuneChainEntry[11]
	{
		new RuneChainEntry
		{
			Rune = "Opulent",
			LootMult = 1.35f
		},
		new RuneChainEntry
		{
			Rune = "Bond",
			LootMult = 1.25f
		},
		new RuneChainEntry
		{
			Rune = "Power",
			LootMult = 1.3f
		},
		new RuneChainEntry
		{
			Rune = "Time",
			LootMult = 1.18f
		},
		new RuneChainEntry
		{
			Rune = "Death",
			LootMult = 1.27f
		},
		new RuneChainEntry
		{
			Rune = "Rebirth",
			LootMult = 1.1f
		},
		new RuneChainEntry
		{
			Rune = "Wisdom",
			LootMult = 0.95f,
			Avoid = true
		},
		new RuneChainEntry
		{
			Rune = "Oath",
			LootMult = 1.15f
		},
		new RuneChainEntry
		{
			Rune = "Bait",
			LootMult = 1f,
			Avoid = true
		},
		new RuneChainEntry
		{
			Rune = "Life",
			LootMult = 1.05f
		},
		new RuneChainEntry
		{
			Rune = "Soul",
			LootMult = 1.05f
		}
	};

	private const int RuneChainDefaultsRevision = 1;

	private static readonly (string Rune, float Superseded, float Corrected, bool Avoid)[] RuneChainDefaultFixes = new (string, float, float, bool)[2]
	{
		("Death", 1.15f, 1.27f, false),
		("Oath", 0.75f, 1.15f, false)
	};

	private readonly Dictionary<long, int> runeChainWavesAhead = new Dictionary<long, int>();

	private int runeChainWavesTotal;

	private readonly HashSet<long> runeChainPowerUpstream = new HashSet<long>();

	private readonly Dictionary<long, double> runeChainUpliftAhead = new Dictionary<long, double>();

	private const string RuneChainPowerName = "Power";

	private readonly Dictionary<long, ulong> runeChainActiveMask = new Dictionary<long, ulong>();

	private ulong runeChainLockedMask;

	private readonly Dictionary<long, ulong> runeChainLockedBit = new Dictionary<long, ulong>();

	private static readonly Dictionary<string, int> RuneIndexByName = BuildRuneIndex();

	private static readonly Vector4 ColorAvoidRuneText = new Vector4(1f, 0.42f, 0.42f, 1f);

	private static bool IsAnyLargePanelOpen => Core.States.InGameStateObject.GameUi.IsAnyLargePanelOpen;

	private string SettingPathname => Path.Join(DllDirectory, "config", "settings.txt");

	private string PriceCachePathname => Path.Join(DllDirectory, "config", "prices.json");

	private string LeagueCachePathname => Path.Join(DllDirectory, "config", "leagues.json");

	private PluginLocalization Loc => loc ?? (loc = new PluginLocalization(DllDirectory));

	private bool HasBigMonolith()
	{
		foreach (MonoView monolithView in monolithViews)
		{
			if (monolithView.HoleCount >= 8)
			{
				return true;
			}
		}
		if (recipes.Count == 0)
		{
			return false;
		}
		if (bigRecipeIds == null)
		{
			bigRecipeIds = new HashSet<string>(StringComparer.Ordinal);
			foreach (MonoRecipe monolithRecipe in monolithRecipes)
			{
				if (monolithRecipe.size >= 8)
				{
					bigRecipeIds.Add(monolithRecipe.id);
				}
			}
		}
		foreach (Recipe recipe in recipes)
		{
			if (!string.IsNullOrEmpty(recipe.Id) && bigRecipeIds.Contains(recipe.Id))
			{
				return true;
			}
		}
		return false;
	}

	private void OpenBugReport(MonoView? focus)
	{
		bugReportText = BuildBugReport(focus);
		bugReportCopied = false;
		try
		{
			ImGui.SetClipboardText(bugReportText);
			bugReportCopied = true;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[RunecraftHelper] clipboard copy failed: " + ex.Message);
		}
		bugReportOpen = true;
	}

	private void DrawBugReportWindow()
	{
		if (!bugReportOpen)
		{
			return;
		}
		ImGui.SetNextWindowSize(new Vector2(760f, 560f), ImGuiCond.FirstUseEver);
		bool p_open = bugReportOpen;
		if (ImGui.Begin("Monolith bug report###RunecraftBugReport", ref p_open))
		{
			ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.82f, 0.32f, 1f));
			ImGui.Text("将此信息传给插件开发者");
			ImGui.PopStyleColor();
			ImGui.TextWrapped(bugReportCopied ? "已复制至剪贴板，可以直接粘贴。此处不含帐号识别信息。" : "Clipboard copy failed — select the text below and copy it manually.");
			if (ImGui.Button("复制至剪贴板##tw_Copy to clipboard"))
			{
				try
				{
					ImGui.SetClipboardText(bugReportText);
					bugReportCopied = true;
				}
				catch (Exception ex)
				{
					Console.WriteLine("[RunecraftHelper] clipboard copy failed: " + ex.Message);
				}
			}
			ImGui.SameLine();
			if (ImGui.Button("刷新##tw_Refresh"))
			{
				bugReportText = BuildBugReport(null);
			}
			ImGui.SameLine();
			if (ImGui.Button("关闭##tw_Close"))
			{
				p_open = false;
			}
			ImGui.SameLine();
			ImGui.TextDisabled($"{bugReportText.Length} chars");
			ImGui.Separator();
			Vector2 contentRegionAvail = ImGui.GetContentRegionAvail();
			ImGui.InputTextMultiline("##RunecraftBugReportText", ref bugReportText, (uint)Math.Max(8192, bugReportText.Length + 1024), new Vector2(contentRegionAvail.X, Math.Max(120f, contentRegionAvail.Y - 2f)), ImGuiInputTextFlags.ReadOnly);
		}
		ImGui.End();
		bugReportOpen = p_open;
	}

	private string BuildBugReport(MonoView? focus)
	{
		StringBuilder stringBuilder = new StringBuilder(32768);
		stringBuilder.AppendLine("=== RunecraftHelper monolith bug report ===");
		stringBuilder.AppendLine("Paste the whole block. Plain text, no account data.");
		stringBuilder.AppendLine();
		AppendReportEnvironment(stringBuilder);
		MonoView monoView = focus;
		if (monoView == null)
		{
			monoView = monolithViews.Find((MonoView v) => v.PanelOpen);
		}
		if (monoView == null)
		{
			foreach (MonoView monolithView in monolithViews)
			{
				if (monolithView.HoleCount >= 8 && (monoView == null || monolithView.HoleCount > monoView.HoleCount))
				{
					monoView = monolithView;
				}
			}
		}
		if (monoView == null && monolithViews.Count > 0)
		{
			monoView = monolithViews[0];
		}
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
		handler.AppendLiteral("monoliths in area: ");
		handler.AppendFormatted(monolithViews.Count);
		stringBuilder3.AppendLine(ref handler);
		for (int num = 0; num < monolithViews.Count; num++)
		{
			MonoView monoView2 = monolithViews[num];
			if (monoView2 == monoView || monoView2.HoleCount >= 8 || monoView2.PanelOpen)
			{
				AppendMonolithDetail(stringBuilder, monoView2, num + 1, monoView2 == monoView);
				continue;
			}
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(39, 8, stringBuilder2);
			handler.AppendLiteral("  #");
			handler.AppendFormatted(num + 1);
			handler.AppendLiteral("  N=");
			handler.AppendFormatted(monoView2.HoleCount);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(monoView2.AnchorName);
			handler.AppendLiteral(" p=");
			handler.AppendFormatted(monoView2.AnchorPos);
			handler.AppendLiteral(" dist=");
			handler.AppendFormatted(monoView2.Distance, "F0");
			handler.AppendLiteral(" ");
			handler.AppendLiteral("mode=");
			handler.AppendFormatted(monoView2.RecipeMode);
			handler.AppendLiteral(" offers=");
			handler.AppendFormatted(monoView2.Candidates.Count);
			handler.AppendLiteral(" best=");
			handler.AppendFormatted(monoView2.Best, "F1");
			handler.AppendLiteral("ex");
			stringBuilder4.AppendLine(ref handler);
		}
		stringBuilder.AppendLine();
		AppendPanelRows(stringBuilder, monoView);
		return stringBuilder.ToString();
	}

	private void AppendReportEnvironment(StringBuilder sb)
	{
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder);
		handler.AppendLiteral("when       : ");
		handler.AppendFormatted(DateTime.UtcNow, "yyyy-MM-dd HH:mm:ss");
		handler.AppendLiteral("Z");
		stringBuilder2.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder3 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(29, 1, stringBuilder);
		handler.AppendLiteral("plugin     : RunecraftHelper ");
		handler.AppendFormatted(AsmVersion(typeof(RunecraftHelperCore)));
		stringBuilder3.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder4 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder);
		handler.AppendLiteral("GameHelper : ");
		handler.AppendFormatted(AsmVersion(typeof(Core)));
		stringBuilder4.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder5 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder);
		handler.AppendLiteral("game exe   : ");
		handler.AppendFormatted(GameExeLine());
		stringBuilder5.AppendLine(ref handler);
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		string empty = string.Empty;
		try
		{
			empty = Core.States.AreaLoading.CurrentAreaName;
		}
		catch (Exception)
		{
			empty = "?";
		}
		stringBuilder = sb;
		StringBuilder stringBuilder6 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(28, 3, stringBuilder);
		handler.AppendLiteral("area       : \"");
		handler.AppendFormatted(string.IsNullOrEmpty(empty) ? "(name unavailable)" : empty);
		handler.AppendLiteral("\" ");
		handler.AppendLiteral("lvl=");
		handler.AppendFormatted(currentAreaInstance?.CurrentAreaLevel ?? 0);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("addr=0x");
		handler.AppendFormatted(((IntPtr)(currentAreaInstance?.Address ?? IntPtr.Zero)).ToInt64(), "X");
		stringBuilder6.AppendLine(ref handler);
		sb.AppendLine($"area tags  : [{string.Join(",", areaContentTags)}] read_ok={areaContentTagsOk}" + "   (HF9 per-area recipe gate; read_ok=false means the gate is not enforced)");
		stringBuilder = sb;
		StringBuilder stringBuilder7 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(62, 6, stringBuilder);
		handler.AppendLiteral("prices     : league=\"");
		handler.AppendFormatted(Settings.League);
		handler.AppendLiteral("\" custom=");
		handler.AppendFormatted(Settings.UseCustomLeague);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("status=");
		handler.AppendFormatted(priceCache.Status);
		handler.AppendLiteral(" names=");
		handler.AppendFormatted(priceCache.PriceCount);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("div->ex=");
		handler.AppendFormatted(priceCache.DivineToExaltedRate, "F1");
		handler.AppendLiteral(" ");
		handler.AppendLiteral("synced=");
		handler.AppendFormatted((priceCache.LastSyncUtc == DateTime.MinValue) ? "never" : (priceCache.LastSyncUtc.ToString("yyyy-MM-dd HH:mm") + "Z"));
		stringBuilder7.AppendLine(ref handler);
		if (!string.IsNullOrEmpty(priceCache.LastError))
		{
			stringBuilder = sb;
			StringBuilder stringBuilder8 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder);
			handler.AppendLiteral("price error: ");
			handler.AppendFormatted(priceCache.LastError);
			stringBuilder8.AppendLine(ref handler);
		}
		stringBuilder = sb;
		StringBuilder stringBuilder9 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(45, 4, stringBuilder);
		handler.AppendLiteral("catalog    : ");
		handler.AppendFormatted(CatalogLine(DllDirectory));
		handler.AppendLiteral(" recipes=");
		handler.AppendFormatted(monolithRecipes.Count);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("weightRows=");
		handler.AppendFormatted(partialMinLevel.Count);
		handler.AppendLiteral(" runeNames=");
		handler.AppendFormatted(runeNames.Count);
		stringBuilder9.AppendLine(ref handler);
		SortedDictionary<int, int> sortedDictionary = new SortedDictionary<int, int>();
		foreach (MonoRecipe monolithRecipe in monolithRecipes)
		{
			sortedDictionary[monolithRecipe.size] = ((!sortedDictionary.TryGetValue(monolithRecipe.size, out var value)) ? 1 : (value + 1));
		}
		StringBuilder stringBuilder10 = new StringBuilder();
		foreach (KeyValuePair<int, int> item in sortedDictionary)
		{
			if (stringBuilder10.Length > 0)
			{
				stringBuilder10.Append(' ');
			}
			stringBuilder10.Append(item.Key).Append(':').Append(item.Value);
		}
		stringBuilder = sb;
		StringBuilder stringBuilder11 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder);
		handler.AppendLiteral("cat sizes  : ");
		handler.AppendFormatted(stringBuilder10);
		stringBuilder11.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder12 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(53, 4, stringBuilder);
		handler.AppendLiteral("settings   : minEx=");
		handler.AppendFormatted(Settings.MonolithRewardsMinExalted);
		handler.AppendLiteral(" colorMode=");
		handler.AppendFormatted(Settings.ColorMode);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("runeChain=");
		handler.AppendFormatted(Settings.RuneChainEnabled);
		handler.AppendLiteral(" foreground=");
		handler.AppendFormatted(Core.Process.Foreground);
		stringBuilder12.AppendLine(ref handler);
		sb.AppendLine();
	}

	private void AppendMonolithDetail(StringBuilder sb, MonoView v, int ordinal, bool isTarget)
	{
		sb.AppendLine();
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(28, 3, stringBuilder);
		handler.AppendLiteral("--- monolith #");
		handler.AppendFormatted(ordinal);
		handler.AppendLiteral("  N=");
		handler.AppendFormatted(v.HoleCount);
		handler.AppendLiteral(" holes");
		handler.AppendFormatted(isTarget ? "   <<< REPORTED" : string.Empty);
		handler.AppendLiteral(" ---");
		stringBuilder2.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder3 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder);
		handler.AppendLiteral("  path      : ");
		handler.AppendFormatted(v.Path);
		stringBuilder3.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder4 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(40, 4, stringBuilder);
		handler.AppendLiteral("  device    : 0x");
		handler.AppendFormatted(v.EntityId, "X");
		handler.AppendLiteral("  id=");
		handler.AppendFormatted(v.EntityNum);
		handler.AppendLiteral("  station=0x");
		handler.AppendFormatted(v.StationAddr, "X");
		handler.AppendLiteral("  dist=");
		handler.AppendFormatted(v.Distance, "F0");
		stringBuilder4.AppendLine(ref handler);
		sb.AppendLine($"  holes     : N={v.HoleCount} (station+0x{56:X2})   SM sockets={v.SocketsState}" + "   [the SM state caps at 6 by design; N is the authoritative one]");
		sb.AppendLine($"  anchor    : {v.AnchorName} idx={v.AnchorIdx} pos={v.AnchorPos}" + ((v.AnchorPos >= 0) ? $" (hole {v.AnchorPos + 1} of {v.HoleCount})" : string.Empty) + $"  unique={v.IsUnique}");
		stringBuilder = sb;
		StringBuilder stringBuilder5 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(106, 6, stringBuilder);
		handler.AppendLiteral("  state     : mode=");
		handler.AppendFormatted(v.RecipeMode);
		handler.AppendLiteral(" (dig=1 unique=3 standalone=0)  foreign=");
		handler.AppendFormatted(v.IsForeign);
		handler.AppendLiteral("  ");
		handler.AppendLiteral("rerolled=");
		handler.AppendFormatted(v.IsRerolled);
		handler.AppendLiteral("  activated=");
		handler.AppendFormatted(v.Activated);
		handler.AppendLiteral("  empowered=");
		handler.AppendFormatted(v.RunesEmpowered);
		handler.AppendLiteral("  panelOpen=");
		handler.AppendFormatted(v.PanelOpen);
		stringBuilder5.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder6 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder);
		handler.AppendLiteral("  selected  : ");
		handler.AppendFormatted(string.IsNullOrEmpty(v.SelectedRecipeId) ? "(none — every offer still open)" : (v.SelectedRecipeId + "   [COMMITTED: the window then shows ONLY this reward]"));
		stringBuilder6.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder7 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(41, 3, stringBuilder);
		handler.AppendLiteral("  glow      : count=");
		handler.AppendFormatted(v.GlowCount);
		handler.AppendLiteral(" sockets=[");
		handler.AppendFormatted(string.Join(",", v.GlowSockets));
		handler.AppendLiteral("] labels=[");
		handler.AppendFormatted(string.Join(" | ", v.GlowRuneLabels));
		handler.AppendLiteral("]");
		stringBuilder7.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder8 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(27, 2, stringBuilder);
		handler.AppendLiteral("  raw       : +0x40=");
		handler.AppendFormatted(FmtI(v.Field40));
		handler.AppendLiteral(" +0x44=");
		handler.AppendFormatted(FmtI(v.Field44));
		stringBuilder8.AppendLine(ref handler);
		if (!string.IsNullOrEmpty(v.SmStates))
		{
			stringBuilder = sb;
			StringBuilder stringBuilder9 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder);
			handler.AppendLiteral("  SM states : ");
			handler.AppendFormatted(v.SmStates);
			stringBuilder9.AppendLine(ref handler);
		}
		if (!string.IsNullOrEmpty(v.StationDiag))
		{
			stringBuilder = sb;
			StringBuilder stringBuilder10 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(18, 1, stringBuilder);
			handler.AppendLiteral("  RESOLVE FAILED: ");
			handler.AppendFormatted(v.StationDiag);
			stringBuilder10.AppendLine(ref handler);
		}
		AppendStationBytes(sb, v);
		double num = 0.0;
		string value = "—";
		int num2 = 0;
		foreach (MonoCand candidate in v.Candidates)
		{
			if (!candidate.Priced)
			{
				num2++;
			}
			else if (candidate.UnitEx * (double)candidate.Count > num)
			{
				num = candidate.UnitEx * (double)candidate.Count;
				value = $"{candidate.Reward} x{candidate.Count}";
			}
		}
		stringBuilder = sb;
		StringBuilder stringBuilder11 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(44, 4, stringBuilder);
		handler.AppendLiteral("  window    : ");
		handler.AppendFormatted(v.Candidates.Count);
		handler.AppendLiteral(" row(s), ");
		handler.AppendFormatted(num2);
		handler.AppendLiteral(" unpriced, best=");
		handler.AppendFormatted(num, "F1");
		handler.AppendLiteral("ex (");
		handler.AppendFormatted(value);
		handler.AppendLiteral(")");
		stringBuilder11.AppendLine(ref handler);
		int[] array = new int[8];
		bool isUnique = v.IsUnique;
		foreach (MonoRecipe monolithRecipe in monolithRecipes)
		{
			OfferDrop offerDrop = OfferVerdict(v, monolithRecipe, v.AreaLevel, isUnique);
			array[(int)offerDrop]++;
		}
		stringBuilder = sb;
		StringBuilder stringBuilder12 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(106, 7, stringBuilder);
		handler.AppendLiteral("  rule      : offered=");
		handler.AppendFormatted(array[0]);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("sizeOverHoles=");
		handler.AppendFormatted(array[2]);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("anchorMismatch=");
		handler.AppendFormatted(array[3]);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("noRuneAtAnchor=");
		handler.AppendFormatted(array[1]);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("levelBand=");
		handler.AppendFormatted(array[4]);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("partialWeights=");
		handler.AppendFormatted(array[5]);
		handler.AppendLiteral(" ");
		handler.AppendLiteral("areaTags=");
		handler.AppendFormatted(array[6]);
		stringBuilder12.AppendLine(ref handler);
		stringBuilder = sb;
		StringBuilder stringBuilder13 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(25, 1, stringBuilder);
		handler.AppendLiteral("  offers (top ");
		handler.AppendFormatted(40);
		handler.AppendLiteral(" by value):");
		stringBuilder13.AppendLine(ref handler);
		int num3 = 0;
		foreach (MonoCand candidate2 in v.Candidates)
		{
			if (num3 >= 40)
			{
				break;
			}
			num3++;
			string value2 = (candidate2.Priced ? (candidate2.UnitEx * (double)candidate2.Count).ToString("F1", CultureInfo.InvariantCulture).PadLeft(10) : "  UNPRICED");
			stringBuilder = sb;
			StringBuilder stringBuilder14 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(52, 12, stringBuilder);
			handler.AppendLiteral("    ");
			handler.AppendFormatted(value2);
			handler.AppendLiteral("  row");
			handler.AppendFormatted(candidate2.Row);
			handler.AppendLiteral(" size");
			handler.AppendFormatted(candidate2.Size);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(candidate2.Full ? "N " : "RW");
			handler.AppendLiteral(" cat");
			handler.AppendFormatted(candidate2.Category);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(candidate2.Reward);
			handler.AppendLiteral(" x");
			handler.AppendFormatted(candidate2.Count);
			handler.AppendLiteral("  meta=");
			handler.AppendFormatted(candidate2.RewardId);
			handler.AppendLiteral("  lvl");
			handler.AppendFormatted(candidate2.MinLevel);
			handler.AppendLiteral("-");
			handler.AppendFormatted(candidate2.MaxLevel);
			handler.AppendLiteral("  ");
			handler.AppendLiteral("price_via=");
			handler.AppendFormatted(candidate2.PriceVia);
			handler.AppendLiteral("  | ");
			handler.AppendFormatted(MarkAnchor(candidate2.Runes, v.AnchorPos));
			stringBuilder14.AppendLine(ref handler);
		}
		if (v.Candidates.Count > num3)
		{
			stringBuilder = sb;
			StringBuilder stringBuilder15 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(12, 1, stringBuilder);
			handler.AppendLiteral("    (+");
			handler.AppendFormatted(v.Candidates.Count - num3);
			handler.AppendLiteral(" more)");
			stringBuilder15.AppendLine(ref handler);
		}
		stringBuilder = sb;
		StringBuilder stringBuilder16 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(51, 1, stringBuilder);
		handler.AppendLiteral("  catalog rows with size >= ");
		handler.AppendFormatted(7);
		handler.AppendLiteral(", and the verdict here:");
		stringBuilder16.AppendLine(ref handler);
		int num4 = 0;
		foreach (MonoRecipe monolithRecipe2 in monolithRecipes)
		{
			if (monolithRecipe2.size >= 7)
			{
				if (num4 >= 48)
				{
					sb.AppendLine("    (truncated)");
					break;
				}
				num4++;
				OfferDrop verdict = OfferVerdict(v, monolithRecipe2, v.AreaLevel, isUnique);
				stringBuilder = sb;
				StringBuilder stringBuilder17 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 4, stringBuilder);
				handler.AppendLiteral("    row");
				handler.AppendFormatted(monolithRecipe2.row);
				handler.AppendLiteral(" size");
				handler.AppendFormatted(monolithRecipe2.size);
				handler.AppendLiteral(" ");
				handler.AppendFormatted<string>(monolithRecipe2.id, -34);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(VerdictDetail(verdict, v, monolithRecipe2));
				stringBuilder17.AppendLine(ref handler);
			}
		}
	}

	private string VerdictDetail(OfferDrop verdict, MonoView v, MonoRecipe rec)
	{
		switch (verdict)
		{
		case OfferDrop.Offered:
			return "OFFERED";
		case OfferDrop.SizeOverHoles:
			return $"dropped: size {rec.size} > N {v.HoleCount}";
		case OfferDrop.NoRuneAtAnchor:
			return $"dropped: recipe has {rec.runeIdx?.Count ?? 0} rune(s), the anchor sits at index {v.AnchorPos}";
		case OfferDrop.AnchorMismatch:
		{
			string value = ((rec.runeIdx != null && v.AnchorPos >= 0 && v.AnchorPos < rec.runeIdx.Count) ? (RuneNameByIndex(rec.runeIdx[v.AnchorPos]) ?? $"#{rec.runeIdx[v.AnchorPos]}") : "?");
			return $"dropped: wants {value} at hole {v.AnchorPos + 1}, the anchor is {v.AnchorName}";
		}
		case OfferDrop.LevelBand:
			return $"dropped: area lvl {v.AreaLevel} outside {rec.minLevel}-{rec.maxLevel}";
		case OfferDrop.PartialWeights:
			return $"dropped: no RunesWeights row for (rune {v.AnchorIdx}, pos {v.AnchorPos + 1}, size {rec.size}) at lvl {v.AreaLevel}";
		case OfferDrop.AreaTags:
			return $"dropped: needs an area tag from [{string.Join(",", rec.areaTags ?? new List<int>())}], the area has [{string.Join(",", areaContentTags)}]";
		default:
			return verdict.ToString();
		}
	}

	private void AppendStationBytes(StringBuilder sb, MonoView v)
	{
		if (v.StationAddr == 0L || !EnsureProcess())
		{
			return;
		}
		byte[] array = new byte[224];
		if (!ReadProcessMemory(processHandle, (nint)v.StationAddr, array, (uint)array.Length, out var _))
		{
			sb.AppendLine("  station bytes: READ FAILED");
			return;
		}
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(25, 1, sb);
		handler.AppendLiteral("  station bytes 0x00..0x");
		handler.AppendFormatted(223, "X2");
		handler.AppendLiteral(":");
		sb.AppendLine(ref handler);
		for (int i = 0; i < array.Length; i += 16)
		{
			StringBuilder stringBuilder = new StringBuilder(64);
			stringBuilder.Append("    +").Append(i.ToString("X2")).Append("  ");
			for (int j = 0; j < 16; j++)
			{
				stringBuilder.Append(array[i + j].ToString("X2"));
				stringBuilder.Append((j == 7) ? "  " : " ");
			}
			sb.AppendLine(stringBuilder.ToString());
		}
	}

	private void AppendPanelRows(StringBuilder sb, MonoView? target)
	{
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(58, 1, stringBuilder);
		handler.AppendLiteral("--- live Runeshape Combinations panel: ");
		handler.AppendFormatted(recipes.Count);
		handler.AppendLiteral(" visible row(s) ---");
		stringBuilder2.AppendLine(ref handler);
		if (recipes.Count == 0)
		{
			sb.AppendLine("  EMPTY — the panel was not open (or the game lost focus, which clears the rows).");
			sb.AppendLine("  For the useful version of this report: stand at the monolith, OPEN its Runeshape");
			sb.AppendLine("  Combinations panel, and press the button again with the panel still open.");
			return;
		}
		int num = 0;
		int num2 = 0;
		foreach (Recipe recipe in recipes)
		{
			Recipe r = recipe;
			var (num3, value) = TraceRecipePrice(in r);
			if (string.IsNullOrEmpty(r.Id))
			{
				num++;
			}
			MonoRecipe monoRecipe = (string.IsNullOrEmpty(r.Id) ? null : monolithRecipes.Find((MonoRecipe x) => string.Equals(x.id, r.Id, StringComparison.Ordinal)));
			if (monoRecipe != null && monoRecipe.size > num2)
			{
				num2 = monoRecipe.size;
			}
			string value2 = ((num3 > 0.0) ? num3.ToString("F1", CultureInfo.InvariantCulture).PadLeft(10) : "         —");
			stringBuilder = sb;
			StringBuilder stringBuilder3 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(43, 7, stringBuilder);
			handler.AppendLiteral("  x");
			handler.AppendFormatted(r.Count);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(value2);
			handler.AppendLiteral("  size");
			handler.AppendFormatted((monoRecipe != null) ? monoRecipe.size.ToString() : "?");
			handler.AppendLiteral("  ");
			handler.AppendLiteral("id=");
			handler.AppendFormatted(string.IsNullOrEmpty(r.Id) ? "(none)" : r.Id);
			handler.AppendLiteral("  ");
			handler.AppendLiteral("meta=");
			handler.AppendFormatted(string.IsNullOrEmpty(r.MetaId) ? "—" : r.MetaId);
			handler.AppendLiteral("  ");
			handler.AppendLiteral("dds=");
			handler.AppendFormatted(string.IsNullOrEmpty(r.DdsArt) ? "—" : r.DdsArt);
			handler.AppendLiteral("  price_branch=");
			handler.AppendFormatted(value);
			stringBuilder3.AppendLine(ref handler);
		}
		if (num2 > 0)
		{
			sb.AppendLine($"  panel implies at least {num2} hole(s) (largest recipe the game lists here)" + ((target != null && num2 > target.HoleCount) ? $"   <<< we read N={target.HoleCount} — HOLE COUNT UNDER-READ" : string.Empty));
		}
		if (num > 0)
		{
			stringBuilder = sb;
			StringBuilder stringBuilder4 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(141, 2, stringBuilder);
			handler.AppendLiteral("  !! ");
			handler.AppendFormatted(num);
			handler.AppendLiteral(" row(s) gave no recipe Id — the row->recipe back-pointer offset ");
			handler.AppendLiteral("(0x");
			handler.AppendFormatted(1328, "X");
			handler.AppendLiteral(") is probably stale for this build, and nothing below can be trusted.");
			stringBuilder4.AppendLine(ref handler);
		}
		if (target == null)
		{
			return;
		}
		sb.AppendLine();
		stringBuilder = sb;
		StringBuilder stringBuilder5 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(53, 3, stringBuilder);
		handler.AppendLiteral("--- panel vs offer rule (monolith N=");
		handler.AppendFormatted(target.HoleCount);
		handler.AppendLiteral(", anchor ");
		handler.AppendFormatted(target.AnchorName);
		handler.AppendLiteral(" p=");
		handler.AppendFormatted(target.AnchorPos);
		handler.AppendLiteral(") ---");
		stringBuilder5.AppendLine(ref handler);
		sb.AppendLine("  (only 'in panel but rejected' is a fault — the panel scrolls, so the other direction is normal)");
		int num4 = 0;
		int num5 = 0;
		bool isUnique = target.IsUnique;
		foreach (Recipe recipe2 in recipes)
		{
			Recipe r2 = recipe2;
			if (string.IsNullOrEmpty(r2.Id))
			{
				continue;
			}
			MonoRecipe monoRecipe2 = monolithRecipes.Find((MonoRecipe x) => string.Equals(x.id, r2.Id, StringComparison.Ordinal));
			if (monoRecipe2 == null)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder6 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(96, 1, stringBuilder);
				handler.AppendLiteral("  UNKNOWN RECIPE: panel row \"");
				handler.AppendFormatted(r2.Id);
				handler.AppendLiteral("\" is not in the catalog — the plugin's data is older than the game.");
				stringBuilder6.AppendLine(ref handler);
				num4++;
				continue;
			}
			OfferDrop offerDrop = OfferVerdict(target, monoRecipe2, target.AreaLevel, isUnique);
			if (offerDrop != OfferDrop.Offered)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder7 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(47, 5, stringBuilder);
				handler.AppendLiteral("  REJECTED BUT OFFERED IN GAME: ");
				handler.AppendFormatted(monoRecipe2.id);
				handler.AppendLiteral(" (size");
				handler.AppendFormatted(monoRecipe2.size);
				handler.AppendLiteral(", ");
				handler.AppendFormatted(monoRecipe2.reward?.name ?? monoRecipe2.description);
				handler.AppendLiteral(" x");
				handler.AppendFormatted(Math.Max(1, monoRecipe2.rewardCount));
				handler.AppendLiteral(") ");
				handler.AppendLiteral("-> ");
				handler.AppendFormatted(VerdictDetail(offerDrop, target, monoRecipe2));
				stringBuilder7.AppendLine(ref handler);
				num4++;
				continue;
			}
			(double price, string branch) tuple2 = TraceRecipePrice(in r2);
			double item = tuple2.price;
			string item2 = tuple2.branch;
			double exaltedPrice = 0.0;
			bool flag = monoRecipe2.reward != null && !string.IsNullOrEmpty(monoRecipe2.reward.name) && priceCache.TryGetExaltedPrice(monoRecipe2.reward.name, out exaltedPrice) && exaltedPrice > 0.0;
			if (!flag && item > 0.0)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder8 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(68, 4, stringBuilder);
				handler.AppendLiteral("  PRICE GAP: ");
				handler.AppendFormatted(monoRecipe2.id);
				handler.AppendLiteral(" panel=");
				handler.AppendFormatted(item, "F1");
				handler.AppendLiteral("ex via ");
				handler.AppendFormatted(item2);
				handler.AppendLiteral(", window=UNPRICED ");
				handler.AppendLiteral("(name lookup \"");
				handler.AppendFormatted(monoRecipe2.reward?.name);
				handler.AppendLiteral("\" missed)");
				stringBuilder8.AppendLine(ref handler);
				num5++;
			}
			else if (flag && item > 0.0 && Math.Abs(exaltedPrice - item) > Math.Max(0.5, item * 0.02))
			{
				stringBuilder = sb;
				StringBuilder stringBuilder9 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(50, 5, stringBuilder);
				handler.AppendLiteral("  PRICE DIFF: ");
				handler.AppendFormatted(monoRecipe2.id);
				handler.AppendLiteral(" panel=");
				handler.AppendFormatted(item, "F1");
				handler.AppendLiteral("ex via ");
				handler.AppendFormatted(item2);
				handler.AppendLiteral(", ");
				handler.AppendLiteral("window=");
				handler.AppendFormatted(exaltedPrice, "F1");
				handler.AppendLiteral("ex by name \"");
				handler.AppendFormatted(monoRecipe2.reward?.name);
				handler.AppendLiteral("\"");
				stringBuilder9.AppendLine(ref handler);
				num5++;
			}
		}
		if (num4 == 0 && num5 == 0)
		{
			sb.AppendLine("  no disagreement on the visible rows — scroll the panel to the expensive recipe and press again.");
			return;
		}
		stringBuilder = sb;
		StringBuilder stringBuilder10 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(49, 2, stringBuilder);
		handler.AppendLiteral("  => ");
		handler.AppendFormatted(num4);
		handler.AppendLiteral(" offer-rule fault(s), ");
		handler.AppendFormatted(num5);
		handler.AppendLiteral(" price disagreement(s)");
		stringBuilder10.AppendLine(ref handler);
	}

	private static string AsmVersion(Type t)
	{
		try
		{
			string text = t.Assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), inherit: false).OfType<AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
			if (!string.IsNullOrWhiteSpace(text))
			{
				int num = text.IndexOf('+');
				return (num >= 0) ? text.Substring(0, num) : text;
			}
			return t.Assembly.GetName().Version?.ToString() ?? "?";
		}
		catch (Exception)
		{
			return "?";
		}
	}

	private static string GameExeLine()
	{
		try
		{
			int pid = (int)Core.Process.Pid;
			if (pid == 0)
			{
				return "not attached";
			}
			using Process process = Process.GetProcessById(pid);
			string text = process.MainModule?.FileName;
			if (!string.IsNullOrEmpty(text))
			{
				FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(text);
				return $"{Path.GetFileName(text)} v{versionInfo.FileVersion ?? "?"} built {File.GetLastWriteTimeUtc(text):yyyy-MM-dd HH:mm}Z (pid {pid})";
			}
			return $"pid {pid} (module unavailable)";
		}
		catch (Exception ex)
		{
			return "unavailable (" + ex.GetType().Name + ")";
		}
	}

	private static string CatalogLine(string dir)
	{
		try
		{
			string text = Path.Join(dir, "expedition2_recipes.json");
			if (!File.Exists(text))
			{
				return "expedition2_recipes.json MISSING";
			}
			FileInfo fileInfo = new FileInfo(text);
			return $"json {fileInfo.Length}B {fileInfo.LastWriteTimeUtc:yyyy-MM-dd}";
		}
		catch (Exception ex)
		{
			return "json ? (" + ex.GetType().Name + ")";
		}
	}

	private string L(string key, string fallback)
	{
		return Loc.T(key, fallback);
	}

	private string LF(string key, string fallback, params object[] args)
	{
		return Loc.F(key, fallback, args);
	}

	public override void OnEnable(bool isGameOpened)
	{
		if (File.Exists(SettingPathname))
		{
			string value = File.ReadAllText(SettingPathname);
			Settings = JsonConvert.DeserializeObject<RunecraftHelperSettings>(value) ?? new RunecraftHelperSettings();
		}
		if (Settings.SyncLargeMapCalibrationFromRadar)
		{
			SyncCalibrationFromRadar(force: true);
		}
		if (!NinjaLeagues.TryLoadFromDisk(LeagueCachePathname, NinjaLeagues.DefaultTtlHours))
		{
			NinjaLeagues.StartRefresh(LeagueCachePathname);
		}
		MaybeAdoptIndexedLeague();
		if (!priceCache.TryLoadFromDisk(PriceCachePathname, Settings.CacheTtlMinutes, Settings.League))
		{
			priceCache.StartRefresh(Settings.League, PriceCachePathname);
		}
	}

	public override void OnDisable()
	{
		ResetHandle();
	}

	public override void SaveSettings()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(SettingPathname));
		Settings.LastSyncUtc = priceCache.LastSyncUtc;
		File.WriteAllText(SettingPathname, JsonConvert.SerializeObject(Settings, Formatting.Indented));
	}

	public override void DrawSettings()
	{
		ImGui.TextWrapped(L("settings.intro", "RunecraftHelper: while the in-game Runeshape Combinations panel is open, the poe.ninja Exalted price is drawn on the right edge of each visible reward row. The reward name shown is the game's own (any client language)."));
		ImGui.Spacing();
		ImGui.Separator();
		if (ImGui.CollapsingHeader(Loc.Title("settings.poeninja", "poe.ninja settings", "rh_poeninja")))
		{
			DrawLeaguePicker();
			ImGui.SliderInt(L("settings.refresh_interval", "Refresh interval (min)"), ref Settings.CacheTtlMinutes, 5, 60);
			ImGui.Spacing();
			PriceSyncStatus status = priceCache.Status;
			DateTime lastSyncUtc = priceCache.LastSyncUtc;
			string text = status switch
			{
				PriceSyncStatus.Syncing => L("status.syncing", "syncing…"), 
				PriceSyncStatus.Ready => (lastSyncUtc == DateTime.MinValue) ? L("status.ready_nodata", "ready (no data yet)") : LF("status.updated_ago", "updated {0} ago", FormatRelative(lastSyncUtc)), 
				PriceSyncStatus.Error => LF("status.error", "error: {0}", priceCache.LastError), 
				_ => L("status.idle", "idle"), 
			};
			ImGui.Text(LF("status.label", "Status: {0}", text));
			if (status == PriceSyncStatus.Error && priceCache.LastError.Contains("returned 0 rows", StringComparison.Ordinal))
			{
				ImGui.TextWrapped(L("status.zero_rows", "poe.ninja answered, but has no rows for this league. Check the league name: it must be\nthe API name with spaces (\"Runes of Aldur\"), not the web slug (\"runesofaldur\")."));
			}
			ImGui.Text(LF("status.items_cached", "Items cached: {0}", priceCache.PriceCount));
			if (priceCache.DivineToExaltedRate > 0.0)
			{
				ImGui.Text(LF("status.divine_rate", "1 Divine = {0:F2} Exalted", priceCache.DivineToExaltedRate));
			}
			ImGui.BeginDisabled(status == PriceSyncStatus.Syncing);
			if (ImGui.Button(L("settings.refresh_now", "Refresh now")))
			{
				priceCache.StartRefresh(Settings.League, PriceCachePathname);
			}
			ImGui.EndDisabled();
		}
		ImGui.Spacing();
		if (!ImGui.BeginTabBar("rh_settings_tabs"))
		{
			return;
		}
		if (ImGui.BeginTabItem(Loc.Title("tab.monoliths", "Runestone monoliths", "rh_tab_monoliths")))
		{
			ImGui.Spacing();
			ImGui.TextDisabled(L("mono.map_value_hint", "Paints each monolith's best value (ex) on the large-map overlay"));
			ImGui.Checkbox(L("mono.draw_on_map", "Draw value on map overlay"), ref Settings.DrawMonolithValueOnMap);
			if (Settings.DrawMonolithValueOnMap)
			{
				ImGui.Indent();
				ImGui.Checkbox(L("mono.show_holes_on_map", "Show socket count"), ref Settings.ShowHoleCountOnMap);
				ImGui.TextDisabled(L("mono.show_holes_hint", "Prefixes the label with the socket count: \"[5] 49 ex\""));
				ImGui.Spacing();
				ImGui.Checkbox(L("mono.chosen_rune_on_map", "Name the committed rune"), ref Settings.ShowChosenRuneOnMap);
				ImGui.TextDisabled(L("mono.chosen_rune_hint", "A monolith whose chosen recipe is not its best-paying one was taken for the rune,\nso the label names that rune instead of a price that undersells it: \"[5] Opulent\".\nA monolith sealed by a currency reroll shows both, since neither can change any\nmore and its recipe was force-picked at random: \"[5] 49 ex | Opulent\"."));
				ImGui.Unindent();
			}
			ImGui.Spacing();
			ImGui.Checkbox(L("mono.show_glow_runes", "Show glow runes"), ref Settings.ShowGlowRunes);
			if (Settings.ShowGlowRunes)
			{
				ImGui.TextDisabled(L("mono.glow_hint", "Labels a monolith on the large map with the rune(s) it would propagate from its gold\nsocket, best first, joined by \" | \". Only runes the rune-chain table values above\n1.00 are shown — a monolith with nothing worth propagating stays unlabelled."));
			}
			ImGui.Separator();
			ImGui.Spacing();
			ImGui.Checkbox(L("mono.show_rewards", "Show monolith reward window"), ref Settings.ShowMonolithRewards);
			if (Settings.ShowMonolithRewards)
			{
				int current_item = (int)Settings.ColorMode;
				string items_separated_by_zeros = L("mono.price_off", "Off") + "\0" + L("mono.price_relative", "Relative (vs. median on screen)") + "\0" + L("mono.price_absolute", "Absolute (Exalted thresholds)") + "\0";
				if (ImGui.Combo(L("mono.price_color", "Price color"), ref current_item, items_separated_by_zeros))
				{
					Settings.ColorMode = (RewardColorMode)current_item;
				}
				ImGui.SliderFloat(L("mono.price_x", "Price X offset"), ref Settings.OverlayXOffset, -400f, 400f, "%.0f px");
				int current_item2 = (int)Settings.DisplayCurrency;
				string items_separated_by_zeros2 = L("mono.currency_exalted", "Exalted Orb") + "\0" + L("mono.currency_chaos", "Chaos Orb") + "\0" + L("mono.currency_divine", "Divine Orb") + "\0";
				if (ImGui.Combo(L("mono.price_currency", "Price currency"), ref current_item2, items_separated_by_zeros2))
				{
					Settings.DisplayCurrency = (PriceCurrency)current_item2;
				}
				if (Settings.DisplayCurrency != PriceCurrency.Exalted && ExaltedPerDisplayUnit() <= 0.0)
				{
					ImGui.TextDisabled(L("mono.currency_no_rate", "No poe.ninja rate for this currency yet: prices stay in Exalted until the next price refresh."));
				}
				ImGui.SliderFloat(L("mono.hide_under", "Hide rewards under (ex)"), ref Settings.MonolithRewardsMinExalted, 0f, 50f, "%.0f ex");
				ImGui.InputFloat(L("mono.highlight_threshold", "Highlight threshold (ex)"), ref Settings.MonolithHighlightThreshold, 1f, 10f, "%.0f");
				if (Settings.MonolithHighlightThreshold < 0f)
				{
					Settings.MonolithHighlightThreshold = 0f;
				}
				ImGui.TextDisabled(L("mono.highlight_threshold_hint", "Tints a monolith's header by its best reward value: green at/above the\nthreshold, yellow from 0.6× up to it, none below. 0 = off (use Price color)."));
			}
			ImGui.EndTabItem();
		}
		if (ImGui.BeginTabItem(Loc.Title("tab.expedition", "Expedition", "rh_tab_expedition")))
		{
			ImGui.Spacing();
			ImGui.TextDisabled(L("exp.planner_caption", "Explosive-chain route planner"));
			ImGui.Checkbox(L("exp.show_planner", "Show route planner"), ref Settings.ShowExpeditionPlanner);
			if (Settings.ShowExpeditionPlanner)
			{
				ImGui.TextDisabled(L("exp.planner_hint", "A planner window appears while the in-game explosive HUD is visible"));
				ImGui.Checkbox(L("exp.run_hotkey", "Run hotkey"), ref Settings.ExpPlannerRunHotkeyEnabled);
				if (Settings.ExpPlannerRunHotkeyEnabled)
				{
					ImGui.Indent();
					ImGui.SetNextItemWidth(220f);
					ImGuiHelper.NonContinuousEnumComboBox(L("exp.run_hotkey_key", "Key"), ref Settings.ExpPlannerRunHotkey);
					ImGui.TextDisabled(L("exp.run_hotkey_hint", "Rebuilds the route without the mouse, and works while the planner window is\ncollapsed. It listens only during an expedition, before the detonator is\npressed, so a key the game uses elsewhere (Shift) is usually fine here."));
					ImGui.Unindent();
				}
				if (ImGui.CollapsingHeader(Loc.Title("exp.reward_profile", "Reward / target profile", "rh_exp_reward")))
				{
					DrawExpeditionTargetProfileSettings();
				}
				if (ImGui.CollapsingHeader(Loc.Title("exp.buff_profile", "Relic buff profile", "rh_exp_buff")))
				{
					DrawExpeditionBuffProfileSettings();
				}
				DrawRuneChainSection();
				if (ImGui.CollapsingHeader(Loc.Title("exp.calibration_header", "大地图校准与炸药放雷容错", "rh_exp_calibration")))
				{
					ImGui.Indent();
					ImGui.Checkbox(L("exp.sync_radar", "自动同步 Radar 插件的大地图缩放与偏移（推荐）"), ref Settings.SyncLargeMapCalibrationFromRadar);
					if (Settings.SyncLargeMapCalibrationFromRadar)
					{
						ImGui.SameLine();
						if (ImGui.SmallButton(L("exp.sync_radar_now", "立即同步")))
						{
							SyncCalibrationFromRadar(force: true);
						}
					}
					if (!string.IsNullOrEmpty(expRadarSyncStatus))
					{
						ImGui.TextDisabled(expRadarSyncStatus);
					}
					ImGui.BeginDisabled(Settings.SyncLargeMapCalibrationFromRadar);
					ImGui.SetNextItemWidth(160f);
					ImGui.DragFloat(L("exp.map_scale", "大地图缩放修正"), ref Settings.MapValueScaleMultiplier, 0.001f, 0.1f, 2f, "%.3f");
					ImGui.SetNextItemWidth(160f);
					ImGui.DragFloat(L("exp.map_offset_x", "大地图 X 偏移"), ref Settings.MapValueXOffset, 0.2f, -200f, 200f, "%.1f");
					ImGui.SetNextItemWidth(160f);
					ImGui.DragFloat(L("exp.map_offset_y", "大地图 Y 偏移"), ref Settings.MapValueYOffset, 0.2f, -200f, 200f, "%.1f");
					ImGui.EndDisabled();
					ImGui.SetNextItemWidth(160f);
					ImGui.SliderFloat(L("exp.map_label_scale", "地图标签字体缩放"), ref Settings.MapLabelFontScale, 0.5f, 2f, "%.2fx");
					ImGui.Separator();
					ImGui.SetNextItemWidth(160f);
					ImGui.SliderInt(L("exp.safety_dist", "放置距离安全余量（%）"), ref Settings.ExpPlacementDistSafetyPct, 0, 25, "%d%%");
					ImGui.TextDisabled(L("exp.safety_dist_hint", "适当留出余量（默认 5%）可避免手动前一颗放偏几格导致下一颗超出极限红线。"));
					ImGui.SetNextItemWidth(160f);
					ImGui.SliderInt(L("exp.safety_radius", "爆炸半径安全余量（%）"), ref Settings.ExpBlastRadiusSafetyPct, 0, 25, "%d%%");
					ImGui.TextDisabled(L("exp.safety_radius_hint", "避免规划落点卡死在 100% 爆炸边缘，稍微偏一点也能稳定炸到目标。"));
					ImGui.Checkbox(L("exp.avoid_wall", "避开紧贴墙体/障碍物边缘落点"), ref Settings.ExpAvoidWallEdge);
					ImGui.Checkbox(L("exp.show_3d_labels", "在 3D 地面靶心显示炸药序号与超距告警"), ref Settings.ExpShow3DChargeLabels);
					ImGui.Unindent();
				}
			}
			ImGui.Separator();
			ImGui.Spacing();
			if (ImGui.CollapsingHeader(Loc.Title("common.debug", "Debug", "rh_exp_debug")))
			{
				ImGui.Checkbox(L("exp.show_grid_value", "Show grid value"), ref Settings.ShowExpeditionGridValue);
				ImGui.Checkbox(L("exp.show_spine", "Show route spine (Router)"), ref Settings.ShowExpeditionSpine);
				if (Settings.ShowExpeditionSpine)
				{
					ImGui.TextDisabled(L("exp.spine_hint", "Large map (Tab): draws the Router's strict-spine polyline (cyan) — the path\nwalked (detonator → anchors), shown separately from the charge placements."));
				}
				ImGui.Checkbox(L("exp.log_planner", "Log planner decisions"), ref Settings.ExpLogPlanner);
				if (Settings.ExpLogPlanner)
				{
					ImGui.TextDisabled(L("exp.log_hint", "Writes a full decision trace on each Run (every candidate, its score,\nrejections, gate openings, final pick) to expedition_planner_log.txt in the\nplugin folder. For debugging why the route chose a path."));
					if (expLogLines > 0)
					{
						ImGui.TextDisabled(LF("exp.log_lines", "planner log: {0} lines", expLogLines));
						ImGui.SameLine();
						if (ImGui.SmallButton(L("exp.open_log", "open log")))
						{
							try
							{
								Process.Start(new ProcessStartInfo(expLogPath)
								{
									UseShellExecute = true
								});
							}
							catch
							{
							}
						}
						ImGui.SameLine();
						if (ImGui.SmallButton(L("exp.copy_path", "copy path")))
						{
							ImGui.SetClipboardText(expLogPath);
						}
					}
				}
			}
			ImGui.EndTabItem();
		}
		ImGui.EndTabBar();
	}

	private void DrawLeaguePicker()
	{
		if (Settings.UseCustomLeague)
		{
			if (ImGui.InputText(Loc.Label("settings.league", "League", "RhLeagueInput"), ref Settings.League, 64u))
			{
				Settings.LeaguePinned = true;
			}
			if (ImGui.IsItemDeactivatedAfterEdit())
			{
				priceCache.StartRefresh(Settings.League, PriceCachePathname);
			}
			ImGui.TextDisabled(L("settings.custom_league_hint", "Enter poe.ninja's API name, with spaces (\"Runes of Aldur\") — not the web slug\n(\"runesofaldur\"), which the API answers with an empty result."));
		}
		else
		{
			List<NinjaLeague> list = new List<NinjaLeague>();
			List<NinjaLeague> list2 = new List<NinjaLeague>();
			foreach (string item in NinjaLeagues.ComboItems(Settings.League))
			{
				NinjaLeague ninjaLeague = NinjaLeagues.Resolve(item);
				(ninjaLeague.Hardcore ? list2 : list).Add(ninjaLeague);
			}
			if (ImGui.BeginCombo(Loc.Label("settings.league", "League", "RhLeagueCombo"), Settings.League))
			{
				Group(L("settings.league_softcore", "Softcore"), list);
				Group(L("settings.league_hardcore", "Hardcore"), list2);
				ImGui.EndCombo();
			}
			ImGui.TextDisabled(L("settings.league_hint", "Prices are fetched for exactly this poe.ninja league."));
		}
		ImGui.Checkbox(Loc.Label("settings.custom_league", "Type the league name manually", "RhCustomLeague"), ref Settings.UseCustomLeague);
		PriceSyncStatus status = NinjaLeagues.Status;
		ImGui.BeginDisabled(status == PriceSyncStatus.Syncing);
		if (ImGui.Button(Loc.Label("settings.refresh_leagues", "Refresh league list", "RhRefreshLeagues")))
		{
			NinjaLeagues.StartRefresh(LeagueCachePathname);
		}
		ImGui.EndDisabled();
		string fmt = status switch
		{
			PriceSyncStatus.Syncing => L("settings.leagues_loading", "loading league list…"), 
			PriceSyncStatus.Error => NinjaLeagues.IsLoaded ? LF("settings.leagues_offline_cached", "offline — using cached list ({0} old)", FormatRelative(NinjaLeagues.FetchedUtc)) : L("settings.leagues_offline_builtin", "offline — using built-in list"), 
			_ => (!NinjaLeagues.IsLoaded) ? L("settings.leagues_offline_builtin", "offline — using built-in list") : LF("settings.leagues_ok", "{0} leagues, updated {1} ago", NinjaLeagues.All.Count, FormatRelative(NinjaLeagues.FetchedUtc)), 
		};
		ImGui.SameLine();
		ImGui.TextDisabled(fmt);
		if (!string.IsNullOrEmpty(leagueNoteTo))
		{
			ImGui.TextWrapped(LF("settings.league_adopted", "League \"{0}\" is gone from poe.ninja; switched to \"{1}\".", leagueNoteFrom, leagueNoteTo));
		}
		void Group(string header, List<NinjaLeague> items)
		{
			if (items.Count == 0)
			{
				return;
			}
			ImGui.SeparatorText(header);
			foreach (NinjaLeague item2 in items)
			{
				bool flag = string.Equals(item2.Name, Settings.League, StringComparison.OrdinalIgnoreCase);
				if (ImGui.IsWindowAppearing() & flag)
				{
					ImGui.SetScrollHereY();
				}
				if (ImGui.Selectable(NinjaLeagues.LabelOf(item2) + "##lg_" + item2.Name, flag) && !flag)
				{
					Settings.League = item2.Name;
					Settings.LeaguePinned = true;
					leagueNoteFrom = string.Empty;
					leagueNoteTo = string.Empty;
					priceCache.StartRefresh(Settings.League, PriceCachePathname);
				}
			}
		}
	}

	public override void DrawUI()
	{
		if (Core.States.GameCurrentState != GameStateTypes.InGameState)
		{
			recipes.Clear();
			return;
		}
		MaybeAutoRefreshPrices();
		if (!Core.Process.Foreground && Process.GetCurrentProcess().MainWindowHandle != GetForegroundWindow())
		{
			recipes.Clear();
		}
		else
		{
			if (!EnsureProcess())
			{
				return;
			}
			UpdateCoopState();
			nint num = ResolvePanel();
			bool flag = num != IntPtr.Zero;
			bool flag2 = flag && Settings.HighlightLockedRecipeInPanel;
			if ((Settings.ShowMonolithRewards || Settings.ShowWindow || Settings.DrawMonolithValueOnMap || Settings.ShowGlowRunes) | flag2)
			{
				DrawMonolithRewards(flag);
			}
			if (flag2)
			{
				ResolveLockedPanelReward();
			}
			else
			{
				lockedPanelMetaId = string.Empty;
				lockedPanelName = string.Empty;
			}
			if (Settings.ShowExpeditionDebug || Settings.ShowExpeditionGridValue || Settings.ShowExpeditionPlanner || Settings.ShowExpeditionGates || Settings.ShowExpeditionProps || Settings.ShowExpeditionHeatmap || Settings.ShowExpeditionHeatmapMarkers)
			{
				ExpeditionTick();
			}
			if (!flag)
			{
				recipes.Clear();
				return;
			}
			BuildNameToArtIfNeeded(num);
			ReadVisibleRecipes(num);
			if (recipes.Count != 0)
			{
				DrawOverlay();
			}
		}
	}

	private nint ResolvePanel()
	{
		nint address = Core.States.InGameStateObject.GameUi.Address;
		resolvedViewport = IntPtr.Zero;
		if (address == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		nint num = WalkFp(address, PanelFlagFingerprints, 0, 0);
		if (num != IntPtr.Zero)
		{
			return num;
		}
		if (!coopActive)
		{
			return IntPtr.Zero;
		}
		if (coopPanelRoot != IntPtr.Zero)
		{
			num = WalkFp(coopPanelRoot, PanelFlagFingerprints, 0, 0);
			if (num != IntPtr.Zero)
			{
				return num;
			}
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		nint[] array = new nint[2]
		{
			gameUi.LeftPanel.Address,
			gameUi.RightPanel.Address
		};
		nint[] array2 = array;
		foreach (nint num2 in array2)
		{
			if (num2 == IntPtr.Zero)
			{
				continue;
			}
			nint childPath = GetChildPath(num2, 3, 8, 0);
			if (childPath != IntPtr.Zero)
			{
				num = WalkFp(childPath, PanelFlagFingerprints, 0, 0);
				if (num != IntPtr.Zero)
				{
					coopPanelRoot = childPath;
					return num;
				}
			}
		}
		if (Environment.TickCount64 < coopSearchNextTicks)
		{
			return IntPtr.Zero;
		}
		coopSearchNextTicks = Environment.TickCount64 + 500;
		array2 = array;
		foreach (nint num3 in array2)
		{
			if (num3 != IntPtr.Zero)
			{
				num = SearchPanelUnderRoot(num3, 4, out var hitRoot);
				if (num != IntPtr.Zero)
				{
					coopPanelRoot = hitRoot;
					return num;
				}
			}
		}
		return IntPtr.Zero;
	}

	private nint GetChildPath(nint addr, params int[] indices)
	{
		nint num = addr;
		foreach (int index in indices)
		{
			if (num == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			num = GetChild(num, index);
		}
		return num;
	}

	private nint SearchPanelUnderRoot(nint root, int maxDepth, out nint hitRoot)
	{
		hitRoot = IntPtr.Zero;
		if (root == IntPtr.Zero || maxDepth < 0)
		{
			return IntPtr.Zero;
		}
		nint num = WalkFp(root, PanelFlagFingerprints, 0, 0);
		if (num != IntPtr.Zero)
		{
			hitRoot = root;
			return num;
		}
		if (maxDepth == 0)
		{
			return IntPtr.Zero;
		}
		if (!TryReadStdVector(root + 16, out var first, out var last))
		{
			return IntPtr.Zero;
		}
		long num2 = ((long)last - (long)first) / 8;
		if (num2 <= 0 || num2 > 100)
		{
			return IntPtr.Zero;
		}
		for (int i = 0; i < num2; i++)
		{
			nint num3 = ReadPtr(first + i * 8);
			if (num3 != IntPtr.Zero)
			{
				num = SearchPanelUnderRoot(num3, maxDepth - 1, out hitRoot);
				if (num != IntPtr.Zero)
				{
					return num;
				}
			}
		}
		return IntPtr.Zero;
	}

	private nint WalkFp(nint parentAddr, uint[] fps, int gateStep, int step)
	{
		if (step == fps.Length)
		{
			if (!IsRecipesContainer(parentAddr))
			{
				return IntPtr.Zero;
			}
			return parentAddr;
		}
		if (!TryReadStdVector(parentAddr + 16, out var first, out var last))
		{
			return IntPtr.Zero;
		}
		long num = ((long)last - (long)first) / 8;
		if (num <= 0 || num > 4000)
		{
			return IntPtr.Zero;
		}
		uint num2 = fps[step] & 0xFFFFF7FFu;
		for (int i = 0; i < 2; i++)
		{
			bool flag = i == 0;
			for (int j = 0; j < num; j++)
			{
				nint num3 = ReadPtr(first + j * 8);
				if (num3 == IntPtr.Zero || !TryReadFlags(num3, out var flags) || (flags & 0xFFFFF7FFu) != num2)
				{
					continue;
				}
				bool flag2 = (flags & 0x800) != 0;
				if (flag2 != flag || (step == gateStep && !flag2))
				{
					continue;
				}
				nint num4 = WalkFp(num3, fps, gateStep, step + 1);
				if (num4 != IntPtr.Zero)
				{
					if (step == 2)
					{
						resolvedViewport = num3;
					}
					return num4;
				}
			}
		}
		return IntPtr.Zero;
	}

	private bool IsRecipesContainer(nint addr)
	{
		if (!TryReadStdVector(addr + 16, out var first, out var last))
		{
			return false;
		}
		long num = ((long)last - (long)first) / 8;
		if (num <= 0 || num > 4000)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			nint num2 = ReadPtr(first + i * 8);
			if (num2 != IntPtr.Zero)
			{
				nint child = GetChild(num2, 0);
				if (child != IntPtr.Zero && !string.IsNullOrEmpty(ReadStdWString(child + 856)))
				{
					return true;
				}
			}
		}
		return false;
	}

	private nint GetChild(nint addr, int index)
	{
		if (addr == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		if (!TryReadStdVector(addr + 16, out var first, out var last))
		{
			return IntPtr.Zero;
		}
		long num = ((long)last - (long)first) / 8;
		if (index < 0 || index >= num)
		{
			return IntPtr.Zero;
		}
		return ReadPtr(first + index * 8);
	}

	private void ReadVisibleRecipes(nint panel)
	{
		recipes.Clear();
		if (!TryReadStdVector(panel + 16, out var first, out var last))
		{
			return;
		}
		long num = ((long)last - (long)first) / 8;
		if (num <= 0 || num > 4000)
		{
			return;
		}
		for (int i = 0; i < num; i++)
		{
			nint num2 = ReadPtr(first + i * 8);
			if (num2 == IntPtr.Zero || !IsUiElementVisible(num2))
			{
				continue;
			}
			nint child = GetChild(num2, 0);
			if (child == IntPtr.Zero)
			{
				continue;
			}
			string text = ReadStdWString(child + 856);
			if (string.IsNullOrEmpty(text))
			{
				continue;
			}
			ParseNameAndCount(text, out int count, out string name);
			string metaId = string.Empty;
			string ddsArt = string.Empty;
			string id = string.Empty;
			nint num3 = ReadPtr(num2 + 1328);
			if (num3 != IntPtr.Zero)
			{
				id = ReadUtf16Z(ReadPtr(num3), 64);
				nint num4 = ReadPtr(num3 + 44);
				if (num4 != IntPtr.Zero)
				{
					metaId = LastMetaSegment(ReadUtf16Z(ReadPtr(num4 + 0), 128));
					nint num5 = ReadPtr(num4 + 120);
					if (num5 != IntPtr.Zero)
					{
						ddsArt = ArtIdFromDdsPath(ReadUtf16Z(ReadPtr(num5 + 8), 128));
					}
					string text2 = ReadUtf16Z(ReadPtr(num4 + 32), 64);
					if (!string.IsNullOrEmpty(text2))
					{
						name = text2;
					}
				}
			}
			recipes.Add(new Recipe(count, num2, metaId, ddsArt, name, id));
		}
	}

	private void BuildNameToArtIfNeeded(nint panel)
	{
		if (nameToArtId.Count > 0)
		{
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow < nameToArtNextTryUtc)
		{
			return;
		}
		nameToArtNextTryUtc = utcNow.AddSeconds(2.0);
		nint recipeHandle = FindRecipeTableHandle(panel);
		nint num = FindBaseItemTypesHandle(panel, recipeHandle);
		if (num == IntPtr.Zero)
		{
			return;
		}
		nint num2 = ReadPtr(num + 40);
		nint num3 = ReadPtr(num2);
		nint num4 = ReadPtr(num2 + 8);
		if (num3 == IntPtr.Zero || (long)num4 <= (long)num3)
		{
			return;
		}
		long num5 = ((long)num4 - (long)num3) / 365;
		if (num5 <= 0 || num5 > 200000)
		{
			return;
		}
		Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
		for (long num6 = 0L; num6 < num5; num6++)
		{
			nint num7 = num3 + (nint)(num6 * 365);
			string text = ReadUtf16Z(ReadPtr(num7 + 32), 64);
			if (text.Length >= 2)
			{
				string text2 = LastMetaSegment(ReadUtf16Z(ReadPtr(num7 + 0), 128));
				nint num8 = ReadPtr(num7 + 120);
				string text3 = ((num8 == IntPtr.Zero) ? string.Empty : ArtIdFromDdsPath(ReadUtf16Z(ReadPtr(num8 + 8), 128)));
				if (text2.Length != 0 || text3.Length != 0)
				{
					dictionary[text.Trim()] = (text2, text3);
				}
			}
		}
		if (dictionary.Count > 0)
		{
			nameToArtId = dictionary;
		}
	}

	private nint FindDatHandle(nint root1, nint root2, Func<string, bool> pathMatch)
	{
		HashSet<long> hashSet = new HashSet<long>();
		Queue<(nint, int)> queue = new Queue<(nint, int)>();
		if (root1 != IntPtr.Zero && hashSet.Add(root1))
		{
			queue.Enqueue((root1, 0));
		}
		if (root2 != IntPtr.Zero && hashSet.Add(root2))
		{
			queue.Enqueue((root2, 0));
		}
		int num = 0;
		while (queue.Count > 0 && num < 80000)
		{
			(nint, int) tuple = queue.Dequeue();
			nint item = tuple.Item1;
			int item2 = tuple.Item2;
			num++;
			if (IsExeAddr(ReadPtr(item)))
			{
				nint num2 = ReadPtr(item + 8);
				if (num2 != IntPtr.Zero)
				{
					string arg = ReadUtf16Z(num2, 96);
					if (pathMatch(arg))
					{
						return item;
					}
				}
			}
			if (item2 >= 8)
			{
				continue;
			}
			byte[] array = new byte[384];
			if (!ReadProcessMemory(processHandle, item, array, (uint)array.Length, out var lpNumberOfBytesRead))
			{
				continue;
			}
			for (int i = 0; i + 8 <= lpNumberOfBytesRead; i += 8)
			{
				long num3 = BitConverter.ToInt64(array, i);
				if ((ulong)num3 >= 65536uL && (ulong)num3 <= 140737488355327uL && hashSet.Add(num3))
				{
					queue.Enqueue(((nint)num3, item2 + 1));
				}
			}
		}
		return IntPtr.Zero;
	}

	private nint FindRecipeTableHandle(nint panel)
	{
		return FindDatHandle(panel, IntPtr.Zero, (string s) => s.EndsWith("Balance/Expedition2Recipes.dat", StringComparison.Ordinal));
	}

	private nint FindBaseItemTypesHandle(nint panel, nint recipeHandle)
	{
		return FindDatHandle(panel, recipeHandle, (string s) => s.EndsWith("Balance/BaseItemTypes.dat", StringComparison.Ordinal));
	}

	private static bool IsExeAddr(nint p)
	{
		if ((ulong)p >= 140668768878592uL)
		{
			return (ulong)p < 140737488355328uL;
		}
		return false;
	}

	private string ReadUtf16Z(nint ptr, int maxChars)
	{
		if (ptr == IntPtr.Zero)
		{
			return string.Empty;
		}
		ulong num = (ulong)ptr;
		if (num < 65536 || num > 140737488355327L)
		{
			return string.Empty;
		}
		byte[] array = new byte[maxChars * 2];
		if (!ReadProcessMemory(processHandle, ptr, array, (uint)array.Length, out var lpNumberOfBytesRead))
		{
			return string.Empty;
		}
		int num2 = lpNumberOfBytesRead / 2;
		StringBuilder stringBuilder = new StringBuilder(num2);
		for (int i = 0; i < num2; i++)
		{
			char c = (char)BitConverter.ToUInt16(array, i * 2);
			if (c == '\0')
			{
				break;
			}
			stringBuilder.Append(c);
		}
		return stringBuilder.ToString();
	}

	private void MaybeAutoRefreshPrices()
	{
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow < nextAutoRefreshCheckUtc)
		{
			return;
		}
		nextAutoRefreshCheckUtc = utcNow.AddMinutes(1.0);
		if (utcNow >= nextLeagueCheckUtc)
		{
			nextLeagueCheckUtc = utcNow.AddMinutes(1.0);
			bool isLoaded = NinjaLeagues.IsLoaded;
			DateTime fetchedUtc = NinjaLeagues.FetchedUtc;
			if (NinjaLeagues.IsStale && NinjaLeagues.Status != PriceSyncStatus.Syncing)
			{
				NinjaLeagues.StartRefresh(LeagueCachePathname);
			}
			else if (NinjaLeagues.IsLoaded && (!isLoaded || fetchedUtc != lastSeenLeagueListUtc) && !Settings.LeaguePinned && !Settings.UseCustomLeague && !NinjaLeagues.Contains(Settings.League))
			{
				MaybeAdoptIndexedLeague();
			}
			lastSeenLeagueListUtc = NinjaLeagues.FetchedUtc;
		}
		if (priceCache.Status != PriceSyncStatus.Syncing)
		{
			TimeSpan timeSpan = TimeSpan.FromMinutes(Math.Max(1, Settings.CacheTtlMinutes));
			if (!(priceCache.LastSyncUtc != DateTime.MinValue) || !(utcNow - priceCache.LastSyncUtc < timeSpan))
			{
				priceCache.StartRefresh(Settings.League, PriceCachePathname);
			}
		}
	}

	private void MaybeAdoptIndexedLeague()
	{
		if (!Settings.LeaguePinned && !Settings.UseCustomLeague && NinjaLeagues.IsLoaded)
		{
			lastSeenLeagueListUtc = NinjaLeagues.FetchedUtc;
			string name;
			if (NinjaLeagues.Contains(Settings.League))
			{
				Settings.LeaguePinned = true;
			}
			else if (NinjaLeagues.TryPickDefault(out name) && !string.Equals(name, Settings.League, StringComparison.OrdinalIgnoreCase))
			{
				string league = Settings.League;
				Settings.League = name;
				Settings.LeaguePinned = true;
				leagueNoteFrom = league;
				leagueNoteTo = name;
				priceCache.StartRefresh(Settings.League, PriceCachePathname);
			}
		}
	}

	private void DrawOverlay()
	{
		frameBaseCache.Clear();
		overlayRows.Clear();
		viewportScrollOffset = ReadScrollOffset(resolvedViewport);
		rowScratch.Clear();
		foreach (Recipe recipe in recipes)
		{
			Recipe r = recipe;
			bool flag = TryGetRecipePrice(in r, out var unit);
			bool item = (lockedPanelMetaId.Length > 0 && string.Equals(r.MetaId, lockedPanelMetaId, StringComparison.Ordinal)) || (lockedPanelName.Length > 0 && string.Equals(r.Name, lockedPanelName, StringComparison.Ordinal));
			string text = GlowRuneLabelForRecipe(r.Id);
			double item2 = 1.0;
			bool flag2 = TryGetPropagatedRuneForRecipeId(r.Id, out string rune, out double mult, out bool taken);
			if (flag2)
			{
				text = (taken ? (rune + " " + L("panel.rune_taken", "(taken)")) : rune);
				item2 = mult;
			}
			if (flag || !string.IsNullOrEmpty(text))
			{
				rowScratch.Add((r.RowAddress, flag ? (unit * (double)Math.Max(1, r.Count)) : 0.0, flag, item, text, item2, flag2));
			}
		}
		if (rowScratch.Count == 0)
		{
			return;
		}
		double num = double.NegativeInfinity;
		foreach (var item8 in rowScratch)
		{
			if (item8.Priced && item8.Total > num)
			{
				num = item8.Total;
			}
		}
		double num2 = 1.0;
		foreach (var item9 in rowScratch)
		{
			if (item9.RuneMult > num2)
			{
				num2 = item9.RuneMult;
			}
		}
		double median = 0.0;
		if (Settings.ColorMode == RewardColorMode.Relative)
		{
			median = MedianOf(rowScratch);
		}
		foreach (var (addr, num3, flag3, item3, item4, num4, flag4) in rowScratch)
		{
			if (TryResolveRowGeometry(addr, out var pos, out var size))
			{
				bool item5 = flag3 && num3 >= num && num > double.NegativeInfinity;
				bool item6 = num2 > 1.0 && num4 >= num2;
				uint item7;
				if (flag4)
				{
					if (num4 > 1.0)
					{
						item7 = 4283288831u;
					}
					else
					{
						item7 = ((num4 < 1.0) ? 4282401023u : 4288322202u);
					}
				}
				else
				{
					item7 = 4283288831u;
				}
				overlayRows.Add((pos, size, num3, flag3, item3, item4, item5, item6, item7));
			}
		}
		if (overlayRows.Count == 0)
		{
			return;
		}
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize();
		Vector2 pos2 = default;
		Vector2 size2 = default;
		bool flag5 = resolvedViewport != IntPtr.Zero && TryResolveRowGeometry(resolvedViewport, out pos2, out size2);
		float num5 = (flag5 ? pos2.Y : 0f);
		float num6 = (flag5 ? (pos2.Y + size2.Y) : 0f);
		foreach (var overlayRow in overlayRows)
		{
			if (flag5)
			{
				float num7 = overlayRow.Pos.Y + overlayRow.Size.Y * 0.5f;
				if (num7 < num5 || num7 > num6)
				{
					continue;
				}
			}
			float num8 = Math.Clamp(overlayRow.Size.Y * 0.5f, 12f, 40f);
			float num9 = num8 / fontSize;
			string text2 = (overlayRow.Priced ? FormatPrice(overlayRow.Total) : string.Empty);
			Vector2 vector = (overlayRow.Priced ? (ImGui.CalcTextSize(text2) * num9) : Vector2.Zero);
			float num10 = ((vector.Y > 0f) ? vector.Y : (ImGui.CalcTextSize("0").Y * num9));
			float num11 = 6f * num9;
			float x = overlayRow.Pos.X + overlayRow.Size.X - vector.X - num11 + Settings.OverlayXOffset;
			float y = overlayRow.Pos.Y + (overlayRow.Size.Y - num10) * 0.5f;
			Vector2 vector2 = new Vector2(x, y);
			Vector2 vector3 = new Vector2(4f * num9, 2f * num9);
			if (overlayRow.Priced)
			{
				uint col = PickColor(overlayRow.Total, median);
				foregroundDrawList.AddRectFilled(vector2 - vector3, vector2 + vector + vector3, 3858759680u, 3f * num9);
				if (overlayRow.BestPrice)
				{
					Vector2 vector4 = vector3 + new Vector2(2f * num9, 2f * num9);
					foregroundDrawList.AddRect(vector2 - vector4, vector2 + vector + vector4, 4283826005u, 4f * num9, ImDrawFlags.None, 2f * num9);
				}
				if (overlayRow.Locked)
				{
					foregroundDrawList.AddRect(vector2 - vector3, vector2 + vector + vector3, 4278245375u, 3f * num9, ImDrawFlags.None, 2f * num9);
				}
				foregroundDrawList.AddText(font, num8, vector2 + new Vector2(1f, 1f), 3422552064u, text2);
				foregroundDrawList.AddText(font, num8, vector2, col, text2);
			}
			if (!string.IsNullOrEmpty(overlayRow.Rune))
			{
				Vector2 vector5 = ImGui.CalcTextSize(overlayRow.Rune) * num9;
				Vector2 vector6 = new Vector2(vector2.X + vector.X + vector3.X + 8f * num9, y);
				foregroundDrawList.AddRectFilled(vector6 - vector3, vector6 + vector5 + vector3, 3858759680u, 3f * num9);
				if (overlayRow.BestRune)
				{
					foregroundDrawList.AddRect(vector6 - vector3, vector6 + vector5 + vector3, 4283288831u, 3f * num9, ImDrawFlags.None, 2f * num9);
				}
				else if (overlayRow.Locked && !overlayRow.Priced)
				{
					foregroundDrawList.AddRect(vector6 - vector3, vector6 + vector5 + vector3, 4278245375u, 3f * num9, ImDrawFlags.None, 2f * num9);
				}
				foregroundDrawList.AddText(font, num8, vector6 + new Vector2(1f, 1f), 3422552064u, overlayRow.Rune);
				foregroundDrawList.AddText(font, num8, vector6, overlayRow.RuneColor, overlayRow.Rune);
			}
		}
	}

	private bool TryResolveRowGeometry(nint addr, out Vector2 pos, out Vector2 size)
	{
		pos = default;
		size = default;
		if (addr == IntPtr.Zero)
		{
			return false;
		}
		long key = addr;
		if (TryReadUiBase(addr, out var ui))
		{
			if ((ui.Flags & 0x800) == 0)
			{
				lastGoodGeom.Remove(key);
				return false;
			}
			Vector2 vector = ScaledSize(in ui);
			if (vector.X > 1f && vector.Y > 1f && TryScreenPosition(in ui, out var screen) && !float.IsNaN(screen.X) && !float.IsNaN(screen.Y))
			{
				pos = screen;
				size = vector;
				lastGoodGeom[key] = (screen, vector, 0);
				return true;
			}
		}
		if (lastGoodGeom.TryGetValue(key, out (Vector2, Vector2, int) value) && value.Item3 < 6)
		{
			(pos, size, _) = value;
			lastGoodGeom[key] = (value.Item1, value.Item2, value.Item3 + 1);
			return true;
		}
		lastGoodGeom.Remove(key);
		return false;
	}

	private uint PickColor(double total, double median)
	{
		switch (Settings.ColorMode)
		{
		case RewardColorMode.Absolute:
			if (total >= 5.0)
			{
				return 4283826005u;
			}
			if (total < 0.5)
			{
				return 4282401023u;
			}
			return 4283826175u;
		case RewardColorMode.Relative:
		{
			if (median <= 0.0)
			{
				return uint.MaxValue;
			}
			double num = total / median;
			if (num >= 1.3)
			{
				return 4283826005u;
			}
			if (num <= 0.7)
			{
				return 4282401023u;
			}
			return 4283826175u;
		}
		default:
			return uint.MaxValue;
		}
	}

	private static double MedianOf(List<(nint Addr, double Total, bool Priced, bool Locked, string Rune, double RuneMult, bool ChainRune)> rows)
	{
		List<double> list = new List<double>(rows.Count);
		foreach (var row in rows)
		{
			if (row.Priced)
			{
				list.Add(row.Total);
			}
		}
		if (list.Count == 0)
		{
			return 0.0;
		}
		double[] array = list.ToArray();
		Array.Sort(array);
		int num = array.Length;
		if (num % 2 != 1)
		{
			return (array[num / 2 - 1] + array[num / 2]) * 0.5;
		}
		return array[num / 2];
	}

	private static float CurrentGameCull()
	{
		float cull = Core.States.InGameStateObject?.GameUi?.LargeMap?.Position.X ?? 0f;
		return (float.IsFinite(cull) && cull >= 0f && cull < 2000f) ? cull : 0f;
	}

	private static (float W, float H) ScaleValue(byte index, float multiplier)
	{
		float cull = CurrentGameCull();
		float width = Core.Process.WindowArea.Width - cull * 2f;
		float height = Core.Process.WindowArea.Height;
		if (width <= 0f || height <= 0f)
		{
			ImGuiIOPtr iO = ImGui.GetIO();
			width = iO.DisplaySize.X;
			height = iO.DisplaySize.Y;
		}
		float num = width / (float)UiElementBaseFuncs.BaseResolution.X;
		float num2 = height / (float)UiElementBaseFuncs.BaseResolution.Y;
		float num3 = multiplier;
		float num4 = multiplier;
		switch (index)
		{
		case 1:
			num3 *= num;
			num4 *= num;
			break;
		case 2:
			num3 *= num2;
			num4 *= num2;
			break;
		case 3:
			num3 *= num;
			num4 *= num2;
			break;
		}
		return (W: num3, H: num4);
	}

	private Vector2 ScaledSize(in UiElementBaseOffset el)
	{
		var (num, num2) = ScaleValue(el.ScaleIndex, el.LocalScaleMultiplier);
		return new Vector2(el.UnscaledSize.X * num, el.UnscaledSize.Y * num2);
	}

	private bool TryScreenPosition(in UiElementBaseOffset el, out Vector2 screen)
	{
		if (!TryGetUnscaledPosition(in el, 0, out var pos))
		{
			screen = default;
			return false;
		}
		(float W, float H) tuple = ScaleValue(el.ScaleIndex, el.LocalScaleMultiplier);
		float item = tuple.W;
		float item2 = tuple.H;
		screen = new Vector2(pos.X * item + CurrentGameCull(), pos.Y * item2);
		return true;
	}

	private bool TryGetUnscaledPosition(in UiElementBaseOffset el, int depth, out Vector2 pos)
	{
		Vector2 vector = new Vector2(el.RelativePosition.X, el.RelativePosition.Y);
		if (el.ParentPtr == IntPtr.Zero || depth >= 64)
		{
			pos = vector;
			return true;
		}
		if (!TryReadBaseCached(el.ParentPtr, out var ui))
		{
			pos = vector;
			return false;
		}
		if (!TryGetUnscaledPosition(in ui, depth + 1, out var pos2))
		{
			pos = vector;
			return false;
		}
		bool flag = UiElementBaseFuncs.ShouldModifyPos(el.Flags);
		if (flag)
		{
			pos2 += new Vector2(ui.PositionModifier.X, ui.PositionModifier.Y);
		}
		if (el.ParentPtr == resolvedViewport && !flag)
		{
			pos2 += viewportScrollOffset;
		}
		if (ui.ScaleIndex == el.ScaleIndex && ui.LocalScaleMultiplier == el.LocalScaleMultiplier)
		{
			pos = pos2 + vector;
			return true;
		}
		(float W, float H) tuple = ScaleValue(ui.ScaleIndex, ui.LocalScaleMultiplier);
		float item = tuple.W;
		float item2 = tuple.H;
		(float W, float H) tuple2 = ScaleValue(el.ScaleIndex, el.LocalScaleMultiplier);
		float item3 = tuple2.W;
		float item4 = tuple2.H;
		pos = new Vector2(pos2.X * item / item3 + vector.X, pos2.Y * item2 / item4 + vector.Y);
		return true;
	}

	private bool TryReadBaseCached(nint addr, out UiElementBaseOffset ui)
	{
		if (frameBaseCache.TryGetValue(addr, out ui))
		{
			return true;
		}
		if (!TryReadUiBase(addr, out ui))
		{
			return false;
		}
		frameBaseCache[addr] = ui;
		return true;
	}

	private bool TryReadUiBase(nint addr, out UiElementBaseOffset ui)
	{
		ui = default;
		ulong num = (ulong)addr;
		if (num < 65536 || num > 140737488355327L)
		{
			return false;
		}
		if (!ReadProcessMemory(processHandle, addr, uiBaseBuf, (uint)UiBaseSize, out var lpNumberOfBytesRead) || lpNumberOfBytesRead < UiBaseSize)
		{
			return false;
		}
		ui = MemoryMarshal.Read<UiElementBaseOffset>(uiBaseBuf);
		return true;
	}

	private Vector2 ReadScrollOffset(nint addr)
	{
		if (addr == IntPtr.Zero)
		{
			return Vector2.Zero;
		}
		byte[] array = new byte[8];
		if (!ReadProcessMemory(processHandle, addr + 264, array, (uint)array.Length, out var _))
		{
			return Vector2.Zero;
		}
		return new Vector2(BitConverter.ToSingle(array, 0), BitConverter.ToSingle(array, 4));
	}

	private static void ParseNameAndCount(string raw, out int count, out string name)
	{
		count = 1;
		name = raw?.Trim() ?? string.Empty;
		if (name.Length == 0)
		{
			return;
		}
		int i;
		for (i = 0; i < name.Length && char.IsDigit(name[i]); i++)
		{
		}
		if (i > 0 && i < name.Length && (name[i] == 'x' || name[i] == 'X') && int.TryParse(name.AsSpan(0, i), out var result) && result > 0)
		{
			count = result;
			name = name.Substring(i + 1).TrimStart();
			return;
		}
		string obj = name;
		if (obj[obj.Length - 1] == ')')
		{
			int num = name.LastIndexOf('(');
			if (num > 0 && int.TryParse(name.Substring(num + 1, name.Length - num - 2).Trim(), out var result2) && result2 > 0)
			{
				count = result2;
				name = name.Substring(0, num).TrimEnd();
			}
		}
	}

	private static string LastMetaSegment(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return string.Empty;
		}
		int num = path.LastIndexOf('/');
		if (num < 0)
		{
			return path;
		}
		return path.Substring(num + 1);
	}

	private static string ArtIdFromDdsPath(string path)
	{
		string text = LastMetaSegment(path);
		int num = text.LastIndexOf('.');
		if (num <= 0)
		{
			return text;
		}
		return text.Substring(0, num);
	}

	private bool TryGetRecipePrice(in Recipe r, out double unit)
	{
		if (IsUncutGem(r.MetaId))
		{
			int num = UncutGemLevel(r.MetaId);
			if (num < 0)
			{
				unit = 0.0;
				return false;
			}
			if (!string.IsNullOrEmpty(r.DdsArt) && priceCache.TryGetPriceByArtId(r.DdsArt + num, out unit) && unit > 0.0)
			{
				return true;
			}
			if (TryPriceByMetaEnglish(r.MetaId, out unit))
			{
				return true;
			}
			unit = 0.0;
			return false;
		}
		if (!string.IsNullOrEmpty(r.MetaId) && priceCache.TryGetPriceByArtId(r.MetaId, out unit) && unit > 0.0)
		{
			return true;
		}
		int num2 = LevelFromMetaId(r.MetaId);
		if (num2 >= 0)
		{
			if (!string.IsNullOrEmpty(r.DdsArt) && priceCache.TryGetPriceByArtId(r.DdsArt + num2, out unit) && unit > 0.0)
			{
				return true;
			}
		}
		else if (!string.IsNullOrEmpty(r.DdsArt) && priceCache.TryGetPriceByArtId(r.DdsArt, out unit) && unit > 0.0)
		{
			return true;
		}
		if (TryPriceByMetaEnglish(r.MetaId, out unit))
		{
			return true;
		}
		if (priceCache.TryGetExaltedPrice(r.Name, out unit) && unit > 0.0)
		{
			return true;
		}
		unit = 0.0;
		return false;
	}

	private bool TryPriceByMetaEnglish(string metaId, out double unit)
	{
		unit = 0.0;
		if (string.IsNullOrEmpty(metaId))
		{
			return false;
		}
		BuildMetaIdToEnglishIfNeeded();
		if (metaIdToEnglish.TryGetValue(metaId, out string value) && priceCache.TryGetExaltedPrice(value, out unit))
		{
			return unit > 0.0;
		}
		return false;
	}

	private (double price, string branch) TraceRecipePrice(in Recipe r)
	{
		if (IsUncutGem(r.MetaId))
		{
			int num = UncutGemLevel(r.MetaId);
			if (num < 0)
			{
				return (price: 0.0, branch: "uncut base/quest (no level)");
			}
			if (!string.IsNullOrEmpty(r.DdsArt) && priceCache.TryGetPriceByArtId(r.DdsArt + num, out var exaltedPrice) && exaltedPrice > 0.0)
			{
				return (price: exaltedPrice, branch: $"uncut dds+lvl [{r.DdsArt}{num}]");
			}
			if (TryPriceByMetaEnglish(r.MetaId, out var unit))
			{
				return (price: unit, branch: "uncut meta→eng");
			}
			return (price: 0.0, branch: $"uncut MISS lvl={num} dds={r.DdsArt}");
		}
		if (!string.IsNullOrEmpty(r.MetaId) && priceCache.TryGetPriceByArtId(r.MetaId, out var exaltedPrice2) && exaltedPrice2 > 0.0)
		{
			return (price: exaltedPrice2, branch: "metaId [" + r.MetaId + "]");
		}
		int num2 = LevelFromMetaId(r.MetaId);
		double exaltedPrice4;
		if (num2 >= 0)
		{
			if (!string.IsNullOrEmpty(r.DdsArt) && priceCache.TryGetPriceByArtId(r.DdsArt + num2, out var exaltedPrice3) && exaltedPrice3 > 0.0)
			{
				return (price: exaltedPrice3, branch: $"dds+lvl [{r.DdsArt}{num2}]");
			}
		}
		else if (!string.IsNullOrEmpty(r.DdsArt) && priceCache.TryGetPriceByArtId(r.DdsArt, out exaltedPrice4) && exaltedPrice4 > 0.0)
		{
			return (price: exaltedPrice4, branch: "dds bare [" + r.DdsArt + "]");
		}
		if (!string.IsNullOrEmpty(r.MetaId))
		{
			BuildMetaIdToEnglishIfNeeded();
			if (metaIdToEnglish.TryGetValue(r.MetaId, out string value) && priceCache.TryGetExaltedPrice(value, out var exaltedPrice5) && exaltedPrice5 > 0.0)
			{
				return (price: exaltedPrice5, branch: "meta→eng [" + value + "]");
			}
		}
		if (priceCache.TryGetExaltedPrice(r.Name, out var exaltedPrice6) && exaltedPrice6 > 0.0)
		{
			return (price: exaltedPrice6, branch: "name [" + r.Name + "]");
		}
		return (price: 0.0, branch: "none");
	}

	private void BuildMetaIdToEnglishIfNeeded()
	{
		if (metaIdToEnglish.Count > 0 || !LoadMonolithData())
		{
			return;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (MonoRecipe monolithRecipe in monolithRecipes)
		{
			string text = monolithRecipe?.reward?.id;
			string value = monolithRecipe?.reward?.name;
			if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(value))
			{
				string text2 = LastMetaSegment(text);
				if (text2.Length > 0)
				{
					dictionary[text2] = value;
				}
			}
		}
		if (dictionary.Count > 0)
		{
			metaIdToEnglish = dictionary;
		}
	}

	private static int LevelFromMetaId(string metaId)
	{
		if (string.IsNullOrEmpty(metaId))
		{
			return -1;
		}
		int num = metaId.Length;
		while (num > 0 && char.IsDigit(metaId[num - 1]))
		{
			num--;
		}
		if (num == metaId.Length)
		{
			return -1;
		}
		if (num < "Level".Length || !metaId.AsSpan(num - "Level".Length, "Level".Length).SequenceEqual("Level"))
		{
			return -1;
		}
		if (!int.TryParse(metaId.AsSpan(num), out var result))
		{
			return -1;
		}
		return result;
	}

	private static bool IsUncutGem(string metaId)
	{
		if (!string.IsNullOrEmpty(metaId))
		{
			if (!metaId.StartsWith("SkillGemUncut", StringComparison.Ordinal) && !metaId.StartsWith("SupportGemUncut", StringComparison.Ordinal))
			{
				return metaId.StartsWith("ReservationGemUncut", StringComparison.Ordinal);
			}
			return true;
		}
		return false;
	}

	private static int UncutGemLevel(string metaId)
	{
		if (string.IsNullOrEmpty(metaId))
		{
			return -1;
		}
		int num = metaId.Length;
		while (num > 0 && char.IsDigit(metaId[num - 1]))
		{
			num--;
		}
		if (num == metaId.Length)
		{
			return -1;
		}
		if (!int.TryParse(metaId.AsSpan(num), out var result))
		{
			return -1;
		}
		return result;
	}

	private double ExaltedPerDisplayUnit()
	{
		switch (Settings.DisplayCurrency)
		{
		case PriceCurrency.Divine:
			return priceCache.DivineToExaltedRate;
		case PriceCurrency.Chaos:
		{
			if (priceCache.ChaosToExaltedRate > 0.0)
			{
				return priceCache.ChaosToExaltedRate;
			}
			if (!priceCache.TryGetExaltedPrice("Chaos Orb", out var exaltedPrice) || !(exaltedPrice > 0.0))
			{
				return 0.0;
			}
			return exaltedPrice;
		}
		default:
			return 1.0;
		}
	}

	private (double Value, string Suffix) ToDisplayCurrency(double exalted)
	{
		double num = ExaltedPerDisplayUnit();
		if (num <= 0.0 || Settings.DisplayCurrency == PriceCurrency.Exalted)
		{
			return (Value: exalted, Suffix: "ex");
		}
		return (Value: exalted / num, Suffix: (Settings.DisplayCurrency == PriceCurrency.Divine) ? "div" : "c");
	}

	private string FormatPrice(double exalted)
	{
		var (value, text) = ToDisplayCurrency(exalted);
		return FormatAmount(value) + " " + text;
	}

	private string FormatPriceShort(double exalted)
	{
		return FormatAmountShort(exalted) + " " + ToDisplayCurrency(exalted).Suffix;
	}

	private string FormatAmountShort(double exalted)
	{
		var (num, text) = ToDisplayCurrency(exalted);
		if (!(num >= 10.0) && !(text == "ex"))
		{
			return FormatAmount(num);
		}
		return num.ToString("F0");
	}

	private string DisplayCurrencySuffix()
	{
		return ToDisplayCurrency(1.0).Suffix;
	}

	private static string FormatAmount(double value)
	{
		if (value >= 100.0)
		{
			return $"{value:F0}";
		}
		int digits = ((value >= 1.0) ? 1 : ((value >= 0.1) ? 2 : 3));
		string text = Math.Round(value, digits, MidpointRounding.AwayFromZero).ToString("0.###");
		string numberDecimalSeparator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
		if (!text.Contains(numberDecimalSeparator))
		{
			text = text + numberDecimalSeparator + "0";
		}
		return text;
	}

	private static string FormatRelative(DateTime utc)
	{
		TimeSpan timeSpan = DateTime.UtcNow - utc;
		if (!(timeSpan.TotalSeconds < 60.0))
		{
			if (!(timeSpan.TotalMinutes < 60.0))
			{
				if (!(timeSpan.TotalHours < 24.0))
				{
					return $"{(int)timeSpan.TotalDays}d";
				}
				return $"{(int)timeSpan.TotalHours}h";
			}
			return $"{(int)timeSpan.TotalMinutes}m";
		}
		return $"{(int)timeSpan.TotalSeconds}s";
	}

	private bool EnsureProcess()
	{
		int pid = (int)Core.Process.Pid;
		if (pid == 0)
		{
			if (handlePid != 0)
			{
				ResetHandle();
			}
			return false;
		}
		if (pid == handlePid && processHandle != IntPtr.Zero)
		{
			return true;
		}
		ResetHandle();
		processHandle = OpenProcess(1040u, bInheritHandle: false, pid);
		if (processHandle == IntPtr.Zero)
		{
			return false;
		}
		handlePid = pid;
		return true;
	}

	private void ResetHandle()
	{
		if (processHandle != IntPtr.Zero)
		{
			CloseHandle(processHandle);
			processHandle = IntPtr.Zero;
		}
		handlePid = 0;
		lastGoodGeom.Clear();
		nameToArtId = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
		nameToArtNextTryUtc = DateTime.MinValue;
		metaToLocalName = new Dictionary<string, string>(StringComparer.Ordinal);
		metaToLocalNextTryUtc = DateTime.MinValue;
	}

	private bool IsUiElementVisible(nint addr)
	{
		if (TryReadFlags(addr, out var flags))
		{
			return (flags & 0x800) != 0;
		}
		return false;
	}

	private bool TryReadFlags(nint addr, out uint flags)
	{
		flags = 0u;
		if (addr == IntPtr.Zero)
		{
			return false;
		}
		byte[] array = new byte[4];
		if (!ReadProcessMemory(processHandle, addr + 360, array, (uint)array.Length, out var _))
		{
			return false;
		}
		flags = BitConverter.ToUInt32(array, 0);
		return true;
	}

	private nint ReadPtr(nint addr)
	{
		if (addr == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		byte[] array = new byte[8];
		if (!ReadProcessMemory(processHandle, addr, array, (uint)array.Length, out var _))
		{
			return IntPtr.Zero;
		}
		return (nint)BitConverter.ToInt64(array, 0);
	}

	private bool TryReadStdVector(nint addr, out nint first, out nint last)
	{
		first = IntPtr.Zero;
		last = IntPtr.Zero;
		byte[] array = new byte[16];
		if (!ReadProcessMemory(processHandle, addr, array, (uint)array.Length, out var _))
		{
			return false;
		}
		first = (nint)BitConverter.ToInt64(array, 0);
		last = (nint)BitConverter.ToInt64(array, 8);
		if (first == IntPtr.Zero)
		{
			return false;
		}
		ulong num = (ulong)first;
		if (num < 65536 || num > 140737488355327L)
		{
			return false;
		}
		if ((long)last < (long)first)
		{
			return false;
		}
		return true;
	}

	private long StateMachineNamedStateValue(nint smComponentAddr, string stateName)
	{
		if (smComponentAddr == IntPtr.Zero)
		{
			return 0L;
		}
		if (!TryReadStdVector(smComponentAddr + 352, out var first, out var last))
		{
			return 0L;
		}
		long num = ((long)last - (long)first) / 8;
		if (num <= 0 || num > 256)
		{
			return 0L;
		}
		byte[] array = new byte[num * 8];
		if (!ReadProcessMemory(processHandle, first, array, (uint)array.Length, out var lpNumberOfBytesRead))
		{
			return 0L;
		}
		byte[] array2 = new byte[8];
		if (!ReadProcessMemory(processHandle, smComponentAddr + 344, array2, 8u, out lpNumberOfBytesRead))
		{
			return 0L;
		}
		long num2 = BitConverter.ToInt64(array2, 0);
		if (num2 < 65536)
		{
			return 0L;
		}
		if (!ReadProcessMemory(processHandle, (nint)(num2 + 16), array2, 8u, out lpNumberOfBytesRead))
		{
			return 0L;
		}
		long num3 = BitConverter.ToInt64(array2, 0);
		if (num3 < 65536)
		{
			return 0L;
		}
		for (int i = 0; i < num; i++)
		{
			if (ReadStdStringNarrow((nint)(num3 + i * 192)) == stateName)
			{
				return BitConverter.ToInt64(array, i * 8);
			}
		}
		return 0L;
	}

	private string ReadStdStringNarrow(nint addr)
	{
		byte[] array = new byte[32];
		if (!ReadProcessMemory(processHandle, addr, array, (uint)array.Length, out var lpNumberOfBytesRead))
		{
			return string.Empty;
		}
		int num = BitConverter.ToInt32(array, 16);
		if (num <= 0 || num > 256)
		{
			return string.Empty;
		}
		int num2 = BitConverter.ToInt32(array, 24);
		if (num2 < num)
		{
			return string.Empty;
		}
		if (num2 < 16)
		{
			return Encoding.ASCII.GetString(array, 0, Math.Min(num, 16));
		}
		long num3 = BitConverter.ToInt64(array, 0);
		if (num3 < 65536 || num3 > 140737488355327L)
		{
			return string.Empty;
		}
		byte[] array2 = new byte[num];
		if (!ReadProcessMemory(processHandle, (nint)num3, array2, (uint)array2.Length, out lpNumberOfBytesRead))
		{
			return string.Empty;
		}
		return Encoding.ASCII.GetString(array2);
	}

	private string ReadStdWString(nint addr)
	{
		byte[] array = new byte[32];
		if (!ReadProcessMemory(processHandle, addr, array, (uint)array.Length, out var lpNumberOfBytesRead))
		{
			return string.Empty;
		}
		int num = BitConverter.ToInt32(array, 16);
		if (num <= 0 || num > 256)
		{
			return string.Empty;
		}
		int num2 = BitConverter.ToInt32(array, 24);
		if (num2 < num)
		{
			return string.Empty;
		}
		if (num2 < 8)
		{
			int count = Math.Min(num * 2, 16);
			return Encoding.Unicode.GetString(array, 0, count);
		}
		long num3 = BitConverter.ToInt64(array, 0);
		if (num3 < 65536 || num3 > 140737488355327L)
		{
			return string.Empty;
		}
		byte[] array2 = new byte[num * 2];
		if (!ReadProcessMemory(processHandle, (nint)num3, array2, (uint)array2.Length, out lpNumberOfBytesRead))
		{
			return string.Empty;
		}
		return Encoding.Unicode.GetString(array2);
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadProcessMemory(nint hProcess, nint lpBaseAddress, byte[] lpBuffer, uint dwSize, out int lpNumberOfBytesRead);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	private void UpdateCoopState()
	{
		coopActive = false;
		coopOtherKnown = false;
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (currentAreaInstance?.Player == null || !currentAreaInstance.Player.TryGetComponent<Render>(out Render component))
		{
			return;
		}
		Entity entity = null;
		foreach (Entity value in currentAreaInstance.AwakeEntities.Values)
		{
			if (value.EntitySubtype == EntitySubtypes.PlayerOther)
			{
				entity = value;
				break;
			}
		}
		if (IsLocalCoopActive(component, entity != null))
		{
			coopActive = true;
			if (entity != null && entity.TryGetComponent<Render>(out Render component2))
			{
				coopOtherPos = new Vector2(component2.GridPosition.X, component2.GridPosition.Y);
				coopOtherHeight = component2.TerrainHeight;
				coopOtherKnown = true;
			}
		}
	}

	private bool IsLocalCoopActive(Render playerRender, bool hasOtherPlayer)
	{
		if (!Settings.AutoDetectCoopMode)
		{
			return Settings.EnableCoopMode;
		}
		if (!Core.GHSettings.EnableControllerMode || !hasOtherPlayer)
		{
			return false;
		}
		WorldData currentWorldInstance = Core.States.InGameStateObject.CurrentWorldInstance;
		if (currentWorldInstance == null || currentWorldInstance.Address == IntPtr.Zero)
		{
			return false;
		}
		Vector2 vector = currentWorldInstance.WorldToScreen(playerRender.WorldPosition, playerRender.TerrainHeight);
		if (vector == Vector2.Zero)
		{
			return false;
		}
		Vector2 value = new Vector2((float)Core.Process.WindowArea.Width / 2f, (float)Core.Process.WindowArea.Height / 2f);
		return Vector2.Distance(vector, value) > 35f;
	}

	private bool GetTrackingPosAndHeight(out Vector2 trackingPos, out float trackingHeight)
	{
		trackingPos = Vector2.Zero;
		trackingHeight = 0f;
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (currentAreaInstance?.Player == null || !currentAreaInstance.Player.TryGetComponent<Render>(out Render component))
		{
			return false;
		}
		trackingPos = new Vector2(component.GridPosition.X, component.GridPosition.Y);
		trackingHeight = component.TerrainHeight;
		if (coopActive && coopOtherKnown)
		{
			trackingPos = (trackingPos + coopOtherPos) / 2f;
			trackingHeight = (trackingHeight + coopOtherHeight) / 2f;
		}
		return true;
	}

	private static string ExpRewardLabel(string icon)
	{
		if (!ExpRewardLabels.TryGetValue(icon, out string value))
		{
			if (!icon.StartsWith("RewardChest", StringComparison.Ordinal))
			{
				return icon;
			}
			return icon.Substring("RewardChest".Length);
		}
		return value;
	}

	private WeightProfile ExpActiveTargetProfile()
	{
		RunecraftHelperSettings s = Settings;
		if (s.ExpTargetProfiles.Count == 0)
		{
			WeightProfile weightProfile = new WeightProfile
			{
				Name = "Default"
			};
			foreach (KeyValuePair<string, float> expRewardWeight in s.ExpRewardWeights)
			{
				weightProfile.Weights[expRewardWeight.Key] = expRewardWeight.Value;
			}
			s.ExpTargetProfiles.Add(weightProfile);
			s.ExpActiveTargetProfile = weightProfile.Name;
		}
		return s.ExpTargetProfiles.Find((WeightProfile p) => string.Equals(p.Name, s.ExpActiveTargetProfile, StringComparison.Ordinal)) ?? s.ExpTargetProfiles[0];
	}

	private float ExpEffectiveRewardWeight(string icon)
	{
		if (!ExpActiveTargetProfile().Weights.TryGetValue(icon, out var value))
		{
			if (!ExpDefaultRewardWeights.TryGetValue(icon, out var value2))
			{
				return 1f;
			}
			return value2;
		}
		return value;
	}

	private static float ExpMarkerPoleOffset(in ExpCachedTarget t)
	{
		return t.World.Z - t.GroundZ;
	}

	private float ExpMarkerBaselineZ()
	{
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		int num = 0;
		int num2 = 0;
		bool flag = false;
		foreach (ExpCachedTarget value2 in expTargetCache.Values)
		{
			ExpCachedTarget t = value2;
			if (t.Kind == ExpKind.Marker)
			{
				flag = true;
				int num3 = (int)Math.Round(ExpMarkerPoleOffset(in t));
				dictionary.TryGetValue(num3, out var value);
				value = (dictionary[num3] = value + 1);
				if (value > num2)
				{
					num2 = value;
					num = num3;
				}
			}
		}
		if (!flag)
		{
			return float.NaN;
		}
		return num;
	}

	private double ExpMarkerTierWeight(float poleOffset, float baseline, out string tier)
	{
		RunecraftHelperSettings settings = Settings;
		if (float.IsNaN(baseline))
		{
			tier = "white";
			return settings.ExpMarkerWeightWhite;
		}
		float num = baseline - poleOffset;
		if (num >= 45f)
		{
			tier = "logbook";
			return settings.ExpMarkerWeightLogbook;
		}
		if (num >= 24f)
		{
			tier = "gold";
			return settings.ExpMarkerWeightGold;
		}
		if (num >= 19f)
		{
			tier = "magic";
			return settings.ExpMarkerWeightMagic;
		}
		if (num >= 4f)
		{
			tier = "white";
			return settings.ExpMarkerWeightWhite;
		}
		tier = "tiny";
		return 0.0;
	}

	private WeightProfile? ExpActiveBuffProfile()
	{
		List<WeightProfile> expBuffProfiles = Settings.ExpBuffProfiles;
		if (expBuffProfiles == null || expBuffProfiles.Count == 0)
		{
			return null;
		}
		return expBuffProfiles.Find((WeightProfile p) => string.Equals(p.Name, Settings.ExpActiveBuffProfile, StringComparison.Ordinal)) ?? expBuffProfiles[0];
	}

	private double ExpRelicNetWeight(string modsJoined)
	{
		if (string.IsNullOrEmpty(modsJoined))
		{
			return 0.0;
		}
		WeightProfile weightProfile = ExpActiveBuffProfile();
		if (weightProfile == null || weightProfile.Weights.Count == 0)
		{
			return 0.0;
		}
		double num = 0.0;
		string[] array = modsJoined.Split(';', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			if (weightProfile.Weights.TryGetValue(text, out var value) && value != 0f)
			{
				if (ExpeditionRelicCatalog.IsUpside(text))
				{
					num += (double)value;
				}
				else if (ExpeditionRelicCatalog.IsDownside(text))
				{
					num -= (double)value;
				}
			}
		}
		return num;
	}

	private nint GetRewardIconTexture(string icon)
	{
		if (expRewardIconCache.TryGetValue(icon, out var value))
		{
			return value;
		}
		nint num = IntPtr.Zero;
		try
		{
			string text = Path.Join(DllDirectory, "icons", icon + ".png");
			if (File.Exists(text))
			{
				Core.Overlay.AddOrGetImagePointer(text, srgb: false, out var handle, out var _, out var _);
				num = handle;
			}
		}
		catch
		{
			num = IntPtr.Zero;
		}
		expRewardIconCache[icon] = num;
		return num;
	}

	private bool ExpCurrentIsGrand()
	{
		if (!ExpAreaIsLogbook())
		{
			if (expCtrlResolved || expHudResolved)
			{
				return ExpIsGrand(ExpEffectiveTotal());
			}
			return false;
		}
		return true;
	}

	private bool ExpAreaIsLogbook()
	{
		string id = Core.States.InGameStateObject.CurrentWorldInstance.AreaDetails.Id;
		if (string.IsNullOrEmpty(id))
		{
			return false;
		}
		if (string.Equals(id, expAreaTagId, StringComparison.Ordinal))
		{
			return expAreaTagIsLogbook;
		}
		bool result = false;
		IReadOnlyList<string> readOnlyList = WorldAreaTags.GetMeta(id)?.Tags;
		if (readOnlyList != null)
		{
			for (int i = 0; i < readOnlyList.Count; i++)
			{
				if (string.Equals(readOnlyList[i], "expedition", StringComparison.Ordinal))
				{
					result = true;
					break;
				}
			}
		}
		expAreaTagId = id;
		expAreaTagIsLogbook = result;
		return result;
	}

	private bool ExpCurrentIsNormal()
	{
		if (!ExpAreaIsLogbook() && (expCtrlResolved || expHudResolved))
		{
			return !ExpIsGrand(ExpEffectiveTotal());
		}
		return false;
	}

	private float ExpBasePlacementDistance()
	{
		if (!ExpCurrentIsGrand())
		{
			return 90f;
		}
		return 108f;
	}

	private float ExpBaseBlastRadius()
	{
		if (!ExpCurrentIsGrand())
		{
			return 30f;
		}
		return 37f;
	}

	private float ExpEffectivePlacementDistance(bool applySafety = true)
	{
		float raw = ExpBasePlacementDistance() * (1f + (float)Settings.ExpPlacementDistancePct / 100f);
		if (!applySafety)
		{
			return raw;
		}
		float safety = Math.Clamp(Settings.ExpPlacementDistSafetyPct, 0, 30) / 100f;
		return Math.Max(10f, raw * (1f - safety));
	}

	private float ExpEffectiveBlastRadius(bool applySafety = true)
	{
		float radMult = 1f + (float)Settings.ExpBlastRadiusPct / 100f;
		float aoeMult = ((expBlastAoEPct > 0) ? MathF.Sqrt(1f + (float)expBlastAoEPct / 100f) : 1f);
		float raw = ExpBaseBlastRadius() * radMult * aoeMult;
		if (!applySafety)
		{
			return raw;
		}
		float safety = Math.Clamp(Settings.ExpBlastRadiusSafetyPct, 0, 30) / 100f;
		return Math.Max(5f, raw * (1f - safety));
	}

	private void SyncCalibrationFromRadar(bool force = false)
	{
		DateTime utcNow = DateTime.UtcNow;
		if (!force && utcNow < expNextRadarSyncUtc)
		{
			return;
		}
		expNextRadarSyncUtc = utcNow.AddSeconds(5.0);
		try
		{
			string pluginsRoot = Directory.GetParent(DllDirectory)?.FullName ?? DllDirectory;
			string radarCfg = Path.Join(pluginsRoot, "Radar", "config", "settings.txt");
			if (!File.Exists(radarCfg))
			{
				expRadarSyncStatus = L("exp.sync_radar_missing", "未找到 Radar 配置文件，使用当前手动校准值");
				return;
			}
			JObject obj = JObject.Parse(File.ReadAllText(radarCfg));
			float scale = obj.Value<float?>("LargeMapScaleMultiplier") ?? 1f;
			float ox = obj.Value<float?>("LargeMapXOffset") ?? 0f;
			float oy = obj.Value<float?>("LargeMapYOffset") ?? 0f;
			if (scale > 0.05f && scale < 5f)
			{
				Settings.MapValueScaleMultiplier = scale;
			}
			Settings.MapValueXOffset = ox;
			Settings.MapValueYOffset = oy;
			expRadarSyncStatus = LF("exp.sync_radar_ok", "已同步 Radar 校准：缩放 {0:F3}，偏移 ({1:F1}, {2:F1})", Settings.MapValueScaleMultiplier, Settings.MapValueXOffset, Settings.MapValueYOffset);
		}
		catch (Exception ex)
		{
			expRadarSyncStatus = LF("exp.sync_radar_err", "同步 Radar 失败：{0}", ex.Message);
		}
	}

	private void ExpeditionTick()
	{
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow >= expNextScanUtc)
		{
			ScanExpedition();
			expNextScanUtc = utcNow.AddMilliseconds(500.0);
		}
		bool isAnyLargePanelOpen = IsAnyLargePanelOpen;
		if (Settings.ShowExpeditionDebug)
		{
			DrawExpeditionDebugWindow();
		}
		if (Settings.ShowExpeditionGridValue && !isAnyLargePanelOpen)
		{
			DrawExpeditionGridValues();
		}
		if (Settings.ShowExpeditionPlanner)
		{
			DrawExpeditionPlannerWindow();
		}
		if (Settings.ShowExpeditionGates && !isAnyLargePanelOpen)
		{
			DrawExpeditionGatesLargeMap();
		}
		if (Settings.ShowExpeditionProps && !isAnyLargePanelOpen)
		{
			DrawExpeditionPropsLargeMap();
		}
		if ((Settings.ShowExpeditionHeatmap || Settings.ShowExpeditionHeatmapMarkers) && !isAnyLargePanelOpen)
		{
			DrawExpeditionHeatmapLargeMap();
		}
	}

	private void ScanExpedition()
	{
		EnsurePropRuleDefaults();
		expItems.Clear();
		expPlacedFromEntities = 0;
		expScanStatus = "scanning";
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (currentAreaInstance == null)
		{
			expScanStatus = "no area";
			return;
		}
		ApplyExpeditionMapMods(currentAreaInstance.Address);
		if (currentAreaInstance.AreaHash != expCachedAreaHash)
		{
			expCachedAreaHash = currentAreaInstance.AreaHash;
			expTargetCache.Clear();
			expHasDetonator = false;
			expDetonatorActivated = false;
			expRoute.Clear();
			expSpinePts.Clear();
			expSpineZs.Clear();
			expSpineAnchorIdx.Clear();
			expRouteFingerprint = string.Empty;
			expPlacedMax = 0;
			expHudTotal = 0;
			expHudRemaining = 0;
			expPlacedIds.Clear();
			expGateFootprints.Clear();
			lock (expResultLock)
			{
				expPendingResult = null;
			}
			expComputing = false;
		}
		EnsureExpeditionMonoliths();
		Dictionary<long, double> dictionary = new Dictionary<long, double>();
		Dictionary<long, double> dictionary2 = new Dictionary<long, double>();
		Dictionary<long, int> dictionary3 = new Dictionary<long, int>();
		Dictionary<long, (int, double, int)> dictionary4 = new Dictionary<long, (int, double, int)>();
		HashSet<long> hashSet = new HashSet<long>();
		foreach (MonoView monolithView in monolithViews)
		{
			if (monolithView.IsForeign)
			{
				hashSet.Add(monolithView.EntityId);
				continue;
			}
			dictionary[monolithView.EntityId] = ExpMonolithRouteValue(monolithView);
			dictionary2[monolithView.EntityId] = monolithView.Best;
			dictionary3[monolithView.EntityId] = monolithView.HoleCount;
			RuneChainRouteUplift(monolithView, out var runeId, out var uplift);
			dictionary4[monolithView.EntityId] = (RuneChainWavesOf(monolithView), uplift, runeId);
		}
		List<(ExpKind, Vector2, StdTuple3D<float>, string, double)> list = new List<(ExpKind, Vector2, StdTuple3D<float>, string, double)>();
		List<(Vector2, StdTuple3D<float>, uint)> list2 = new List<(Vector2, StdTuple3D<float>, uint)>();
		List<(int, int, float, bool, uint)> list3 = new List<(int, int, float, bool, uint)>();
		List<(Vector2, ObjectMagicProperties)> list4 = new List<(Vector2, ObjectMagicProperties)>();
		expProps.Clear();
		expPropUnmatched.Clear();
		foreach (KeyValuePair<EntityNodeKey, Entity> awakeEntity in currentAreaInstance.AwakeEntities)
		{
			Entity value = awakeEntity.Value;
			if (value == null || !value.IsValid || !value.TryGetComponent<Render>(out Render component))
			{
				continue;
			}
			Vector2 vector = new Vector2(component.GridPosition.X, component.GridPosition.Y);
			StdTuple3D<float> worldPosition = component.WorldPosition;
			float terrainHeight = component.TerrainHeight;
			string text = value.Path ?? string.Empty;
			if (text.IndexOf("DevourerSegment", StringComparison.OrdinalIgnoreCase) >= 0 && value.TryGetComponent<TriggerableBlockage>(out TriggerableBlockage component2))
			{
				list3.Add(((int)Math.Round(vector.X), (int)Math.Round(vector.Y), worldPosition.Z, component2.IsBlocked, value.Id));
			}
			if (text.IndexOf("Leagues/Expedition/", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("/Objects/", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				float num = ExpPropRadiusFor(text);
				if (num > 0f)
				{
					expProps.Add((vector, num));
					continue;
				}
				expPropUnmatched.Add(text);
			}
			string name;
			string mod;
			if (text.Equals("Metadata/MiscellaneousObjects/Expedition/ExpeditionDetonator", StringComparison.OrdinalIgnoreCase))
			{
				expHasDetonator = true;
				expDetonatorPos = vector;
				expDetonatorWorld = worldPosition;
				expDetonatorTerrainHeight = terrainHeight;
				if (!expDetonatorActivated && value.TryGetComponent<StateMachine>(out StateMachine component3) && StateMachineNamedStateValue(component3.Address, "activated") != 0L)
				{
					expDetonatorActivated = true;
				}
				list.Add((ExpKind.Detonator, vector, worldPosition, "detonator", 0.0));
			}
			else if (text.Equals("Metadata/MiscellaneousObjects/Expedition/ExpeditionExplosive", StringComparison.OrdinalIgnoreCase))
			{
				expPlacedIds.Add(value.Id);
				list2.Add((vector, worldPosition, value.Id));
			}
			else if (text.IndexOf("Expedition2Encounter", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				if (hashSet.Contains(((IntPtr)value.Address).ToInt64()))
				{
					expTargetCache.Remove(value.Id);
					continue;
				}
				dictionary.TryGetValue(((IntPtr)value.Address).ToInt64(), out var value2);
				dictionary2.TryGetValue(((IntPtr)value.Address).ToInt64(), out var value3);
				dictionary3.TryGetValue(((IntPtr)value.Address).ToInt64(), out var value4);
				list.Add((ExpKind.Monolith, vector, worldPosition, "monolith", value2));
				double value5 = value2;
				double reward = value3;
				int num2 = value4;
				dictionary4.TryGetValue(((IntPtr)value.Address).ToInt64(), out var value6);
				if (value2 <= 0.0 && expTargetCache.TryGetValue(value.Id, out var value7))
				{
					value5 = value7.Value;
					reward = value7.Reward;
					if (num2 <= 0)
					{
						num2 = value7.Sockets;
					}
					if (value6.Item1 <= 0)
					{
						value6 = (value7.Waves, value7.Uplift, value7.RuneId);
					}
				}
				expTargetCache[value.Id] = new ExpCachedTarget(vector, worldPosition, ExpKind.Monolith, "monolith", value5, 0f, value6.Item1, value6.Item2, value6.Item3, reward, num2);
			}
			else if (value.EntitySubtype == EntitySubtypes.ExpeditionChest || text.StartsWith("Metadata/Chests/LeaguesExpedition", StringComparison.OrdinalIgnoreCase))
			{
				list.Add((ExpKind.Chest, vector, worldPosition, ChestInfo(text), 0.0));
			}
			else if (text.IndexOf("Sentinel/SentinelRandomEncounterObject", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				list.Add((ExpKind.Sentinel, vector, worldPosition, "sentinel", 0.0));
				expTargetCache[value.Id] = new ExpCachedTarget(vector, worldPosition, ExpKind.Sentinel, "sentinel", 0.0);
			}
			else if (value.EntityCustomGroup == 100 || text.IndexOf("Metadata/MiscellaneousObjects/Expedition/ExpeditionMarker", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				string text2 = ((value.TryGetComponent<MinimapIcon>(out MinimapIcon component4) && !string.IsNullOrEmpty(component4.IconName)) ? component4.IconName : "marker");
				list.Add((ExpKind.Marker, vector, worldPosition, text2, 0.0));
				expTargetCache[value.Id] = new ExpCachedTarget(vector, worldPosition, ExpKind.Marker, text2, 0.0, terrainHeight);
			}
			else if (ExpeditionRelicCatalog.TryMatchLogbookRemnant(text, out name, out mod))
			{
				string text3 = string.Empty;
				if (value.TryGetComponent<ObjectMagicProperties>(out ObjectMagicProperties component5))
				{
					text3 = string.Join(';', component5.ModNames);
					if (Settings.ShowExpeditionDebug)
					{
						list4.Add((vector, component5));
					}
				}
				if (string.IsNullOrEmpty(text3))
				{
					text3 = mod;
				}
				list.Add((ExpKind.Remnant, vector, worldPosition, text3, 0.0));
				expTargetCache[value.Id] = new ExpCachedTarget(vector, worldPosition, ExpKind.Remnant, text3, 0.0);
			}
			else
			{
				if (value.EntityCustomGroup != 101 && text.IndexOf("Metadata/MiscellaneousObjects/Expedition/ExpeditionRelic", StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}
				string text4 = string.Empty;
				if (value.TryGetComponent<ObjectMagicProperties>(out ObjectMagicProperties component6))
				{
					text4 = string.Join(';', component6.ModNames);
					if (Settings.ShowExpeditionDebug)
					{
						list4.Add((vector, component6));
					}
				}
				if (string.IsNullOrEmpty(text4) && expTargetCache.TryGetValue(value.Id, out var value8) && value8.Kind == ExpKind.Remnant)
				{
					text4 = value8.Info;
				}
				list.Add((ExpKind.Remnant, vector, worldPosition, text4, 0.0));
				expTargetCache[value.Id] = new ExpCachedTarget(vector, worldPosition, ExpKind.Remnant, text4, 0.0);
			}
		}
		expPlacedFromEntities = expPlacedIds.Count;
		byte[] gridWalkableData = currentAreaInstance.GridWalkableData;
		int bytesPerRow = currentAreaInstance.TerrainMetadata.BytesPerRow;
		bool flag = gridWalkableData != null && gridWalkableData.Length != 0 && bytesPerRow > 0;
		HashSet<(int, int)> doors = (flag ? LineWalker.BuildDoorOverrideMap(currentAreaInstance) : null);
		expWalkData = (flag ? gridWalkableData : null);
		expBpr = bytesPerRow;
		expDoors = doors;
		int num3 = Math.Max(50, Settings.ExpGateFloodMaxCells);
		int num4 = Math.Max(3, Settings.ExpGateFloodMaxRadius);
		int num5 = Math.Max(1, Settings.ExpGateDiskRadius);
		string text5 = $"{num3}|{num4}|{num5}";
		if (text5 != expGateFloodSig)
		{
			expGateFootprints.Clear();
			expGateFloodSig = text5;
		}
		expGates.Clear();
		if (flag && list3.Count > 0)
		{
			foreach (var item2 in list3)
			{
				List<(int, int)> value9 = null;
				if (item2.Item4)
				{
					if (!expGateFootprints.TryGetValue(item2.Item5, out value9))
					{
						value9 = FloodBlockerFootprint(gridWalkableData, bytesPerRow, item2.Item1, item2.Item2, num3, num4, num5);
						expGateFootprints[item2.Item5] = value9;
					}
				}
				else
				{
					expGateFootprints.Remove(item2.Item5);
				}
				expGates.Add(new ExpGate(new Vector2(item2.Item1, item2.Item2), item2.Item3, item2.Item4, value9));
			}
		}
		foreach (var item3 in list)
		{
			float straight = (expHasDetonator ? Vector2.Distance(expDetonatorPos, item3.Item2) : (-1f));
			expItems.Add(new ExpItem(item3.Item1, item3.Item2, item3.Item3, item3.Item4, item3.Item5, -1, straight, -1f, -1f));
		}
		list2.Sort(((Vector2 Pos, StdTuple3D<float> World, uint Id) a, (Vector2 Pos, StdTuple3D<float> World, uint Id) b) => a.Id.CompareTo(b.Id));
		Vector2 item = expDetonatorPos;
		for (int num6 = 0; num6 < list2.Count; num6++)
		{
			(Vector2, StdTuple3D<float>, uint) tuple = list2[num6];
			float straight2 = -1f;
			float path = -1f;
			float cost = -1f;
			if (expHasDetonator || num6 > 0)
			{
				straight2 = Vector2.Distance(item, tuple.Item1);
				if (flag)
				{
					path = ExpPathLength(gridWalkableData, bytesPerRow, doors, item, tuple.Item1);
					cost = ExpPathCost(gridWalkableData, bytesPerRow, doors, item, tuple.Item1);
				}
			}
			expItems.Add(new ExpItem(ExpKind.Charge, tuple.Item1, tuple.Item2, $"charge (id {tuple.Item3})", 0.0, num6 + 1, straight2, path, cost));
			item = tuple.Item1;
		}
		expLastPlacedPos = ((list2.Count > 0) ? list2[list2.Count - 1].Item1 : expDetonatorPos);
		expHasLastPlacedPos = list2.Count > 0 || expHasDetonator;
		expCtrlResolved = TryReadExpeditionCounts(out expTotalCharges, out expPlacedFromCtrl);
		int remaining = 0;
		expHudResolved = !expCtrlResolved && TryReadExpeditionHudRemaining(out remaining);
		if (expHudResolved)
		{
			expHudRemaining = remaining;
			expHudTotal = Math.Max(expHudTotal, remaining + expPlacedFromEntities);
		}
		int num7;
		if (expCtrlResolved)
		{
			num7 = expPlacedFromCtrl;
		}
		else
		{
			num7 = (expHudResolved ? Math.Max(0, expHudTotal - remaining) : expPlacedFromEntities);
		}
		if (expCtrlResolved || expHudResolved)
		{
			expPlacedMax = num7;
		}
		else
		{
			// Allow undo rollback when detonator is nearby in bubble; keep high-water mark only if walked far away
			bool detonatorVisible = list.Exists(((ExpKind, Vector2, StdTuple3D<float>, string, double) x) => x.Item1 == ExpKind.Detonator);
			expPlacedMax = (detonatorVisible ? list2.Count : Math.Max(expPlacedMax, num7));
		}
		expScanStatus = (flag ? $"{expItems.Count} 个目标" : $"{expItems.Count} 个目标（无可行走网格）");
	}

	private void ApplyExpeditionMapMods(nint areaAddr)
	{
		if (areaAddr == IntPtr.Zero || processHandle == IntPtr.Zero)
		{
			return;
		}
		byte[] array = new byte[16];
		if (!ReadProcessMemory(processHandle, areaAddr + 360, array, (uint)array.Length, out var lpNumberOfBytesRead))
		{
			return;
		}
		long num = BitConverter.ToInt64(array, 0);
		long num2 = BitConverter.ToInt64(array, 8);
		if (num == 0L && num2 == 0L)
		{
			Settings.ExpPlacementDistancePct = 0;
			Settings.ExpBlastRadiusPct = 0;
			expBlastAoEPct = 0;
			return;
		}
		ulong num3 = (ulong)num;
		if (num3 < 65536 || num3 > 140737488355327L)
		{
			return;
		}
		long num4 = num2 - num;
		if (num4 <= 0 || num4 % 8 != 0L || num4 > 32768)
		{
			return;
		}
		byte[] array2 = new byte[num4];
		if (!ReadProcessMemory(processHandle, (nint)num, array2, (uint)array2.Length, out lpNumberOfBytesRead))
		{
			return;
		}
		int num5 = 0;
		int num6 = 0;
		int aoePct = 0;
		for (int i = 0; i + 8 <= array2.Length; i += 8)
		{
			int num7 = BitConverter.ToInt32(array2, i);
			int num8 = BitConverter.ToInt32(array2, i + 4);
			switch (num7)
			{
			case 13448:
				num5 += num8;
				break;
			case 13234:
				num6 += num8;
				break;
			case 13235:
				aoePct += num8;
				break;
			}
		}
		Settings.ExpPlacementDistancePct = num5;
		Settings.ExpBlastRadiusPct = num6;
		expBlastAoEPct = aoePct;
	}

	private void DumpExpeditionRelics(List<(Vector2 Pos, ObjectMagicProperties Omp)> relics)
	{
		relics.Sort(((Vector2 Pos, ObjectMagicProperties Omp) a, (Vector2 Pos, ObjectMagicProperties Omp) b) => (a.Pos.X == b.Pos.X) ? a.Pos.Y.CompareTo(b.Pos.Y) : a.Pos.X.CompareTo(b.Pos.X));
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = new StringBuilder();
		StringBuilder stringBuilder3 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder3;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(62, 1, stringBuilder3);
		handler.AppendLiteral("=== EXPEDITION RELICS === ");
		handler.AppendFormatted(relics.Count);
		handler.AppendLiteral(" relics  (+ = Upside / - = Downside)");
		stringBuilder4.AppendLine(ref handler);
		int num = 1;
		foreach (var relic in relics)
		{
			Vector2 item = relic.Pos;
			ObjectMagicProperties item2 = relic.Omp;
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			List<string> list3 = new List<string>();
			foreach (string modName in item2.ModNames)
			{
				if (modName.IndexOf("Upside", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					list.Add(modName);
				}
				else if (modName.IndexOf("Downside", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					list2.Add(modName);
				}
				else
				{
					list3.Add(modName);
				}
			}
			list.Sort();
			list2.Sort();
			list3.Sort();
			stringBuilder3 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder3;
			handler = new StringBuilder.AppendInterpolatedStringHandler(20, 5, stringBuilder3);
			handler.AppendLiteral("RELIC #");
			handler.AppendFormatted(num);
			handler.AppendLiteral(" @ (");
			handler.AppendFormatted(item.X, "F0");
			handler.AppendLiteral(",");
			handler.AppendFormatted(item.Y, "F0");
			handler.AppendLiteral(")  +");
			handler.AppendFormatted(list.Count);
			handler.AppendLiteral(" / -");
			handler.AppendFormatted(list2.Count);
			stringBuilder5.AppendLine(ref handler);
			foreach (string item3 in list)
			{
				stringBuilder3 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder3;
				handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder3);
				handler.AppendLiteral("    + ");
				handler.AppendFormatted(item3);
				stringBuilder6.AppendLine(ref handler);
			}
			foreach (string item4 in list2)
			{
				stringBuilder3 = stringBuilder;
				StringBuilder stringBuilder7 = stringBuilder3;
				handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder3);
				handler.AppendLiteral("    - ");
				handler.AppendFormatted(item4);
				stringBuilder7.AppendLine(ref handler);
			}
			foreach (string item5 in list3)
			{
				stringBuilder3 = stringBuilder;
				StringBuilder stringBuilder8 = stringBuilder3;
				handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder3);
				handler.AppendLiteral("    ? ");
				handler.AppendFormatted(item5);
				stringBuilder8.AppendLine(ref handler);
			}
			stringBuilder2.Append(item.X).Append(',').Append(item.Y)
				.Append('|');
			foreach (string item6 in list)
			{
				stringBuilder2.Append('+').Append(item6);
			}
			foreach (string item7 in list2)
			{
				stringBuilder2.Append('-').Append(item7);
			}
			foreach (string item8 in list3)
			{
				stringBuilder2.Append('?').Append(item8);
			}
			stringBuilder2.Append(';');
			num++;
		}
		string text = stringBuilder2.ToString();
		if (text == expRelicSig)
		{
			return;
		}
		expRelicSig = text;
		try
		{
			File.WriteAllText(Path.Join(DllDirectory, "expedition_relics.txt"), stringBuilder.ToString());
		}
		catch
		{
		}
	}

	private static float ExpPathLength(byte[]? data, int bytesPerRow, HashSet<(int, int)>? doors, Vector2 a, Vector2 b)
	{
		if (data == null)
		{
			return -1f;
		}
		ExpPathCache expPathCache = expCache;
		(int, int, int, int, int) key = default;
		if (expPathCache != null)
		{
			int num = expPathCache.DoorId(doors);
			int num2 = (int)Math.Round(a.X);
			int num3 = (int)Math.Round(a.Y);
			int num4 = (int)Math.Round(b.X);
			int num5 = (int)Math.Round(b.Y);
			key = (num, num2, num3, num4, num5);
			if (expPathCache.Length.TryGetValue(key, out var value))
			{
				expPathCache.Hit();
				return value;
			}
			int[] array = expPathCache.Components(data, bytesPerRow, doors, num);
			if (array != null)
			{
				int num6 = bytesPerRow * 2;
				int num7 = data.Length / bytesPerRow;
				if ((uint)num2 < (uint)num6 && (uint)num3 < (uint)num7 && (uint)num4 < (uint)num6 && (uint)num5 < (uint)num7)
				{
					int num8 = array[num3 * num6 + num2];
					int num9 = array[num5 * num6 + num4];
					if (num8 >= 0 && num9 >= 0 && num8 != num9)
					{
						expPathCache.Length[key] = -1f;
						return -1f;
					}
				}
			}
		}
		long timestamp = Stopwatch.GetTimestamp();
		List<Vector2> list = WalkablePathfinder.FindPath(data, bytesPerRow, a, b, doors);
		float num10 = 0f;
		if (list == null || list.Count < 2)
		{
			num10 = -1f;
		}
		else
		{
			for (int i = 1; i < list.Count; i++)
			{
				num10 += Vector2.Distance(list[i - 1], list[i]);
			}
		}
		if (expPathCache != null)
		{
			expPathCache.Miss();
			expPathCache.AddAStarTicks(Stopwatch.GetTimestamp() - timestamp);
			expPathCache.Length[key] = num10;
		}
		return num10;
	}

	private static float ExpPathCost(byte[]? data, int bytesPerRow, HashSet<(int, int)>? doors, Vector2 a, Vector2 b)
	{
		if (data == null)
		{
			return -1f;
		}
		return WalkablePathfinder.FindPathCost(data, bytesPerRow, a, b, doors);
	}

	private static List<(int, int)> FloodBlockerFootprint(byte[] data, int bpr, int cx, int cy, int maxCells, int maxRadius, int diskRadius)
	{
		int num = -1;
		int item = -1;
		for (int i = 0; i <= 4; i++)
		{
			if (num >= 0)
			{
				break;
			}
			for (int j = -i; j <= i; j++)
			{
				if (num >= 0)
				{
					break;
				}
				for (int k = -i; k <= i; k++)
				{
					int num2 = cx + k;
					int num3 = cy + j;
					if (num2 >= 0 && num3 >= 0 && !LineWalker.IsWalkable(data, bpr, num2, num3))
					{
						num = num2;
						item = num3;
						break;
					}
				}
			}
		}
		if (num < 0)
		{
			return new List<(int, int)>();
		}
		HashSet<(int, int)> seen = new HashSet<(int, int)> { (num, item) };
		Stack<(int, int)> stack = new Stack<(int, int)>();
		stack.Push((num, item));
		List<(int, int)> list = new List<(int, int)>();
		while (stack.Count > 0)
		{
			var (num4, num5) = stack.Pop();
			if (Math.Abs(num4 - cx) <= maxRadius && Math.Abs(num5 - cy) <= maxRadius)
			{
				list.Add((num4, num5));
				if (list.Count > maxCells)
				{
					return DiskFootprint(cx, cy, diskRadius);
				}
				Try(num4 + 1, num5);
				Try(num4 - 1, num5);
				Try(num4, num5 + 1);
				Try(num4, num5 - 1);
			}
		}
		return list;
		void Try(int nx, int ny)
		{
			if (nx >= 0 && ny >= 0 && !seen.Contains((nx, ny)) && !LineWalker.IsWalkable(data, bpr, nx, ny))
			{
				seen.Add((nx, ny));
				stack.Push((nx, ny));
			}
		}
	}

	private static List<(int, int)> DiskFootprint(int cx, int cy, int r)
	{
		List<(int, int)> list = new List<(int, int)>();
		for (int i = -r; i <= r; i++)
		{
			for (int j = -r; j <= r; j++)
			{
				if (j * j + i * i <= r * r && cx + j >= 0 && cy + i >= 0)
				{
					list.Add((cx + j, cy + i));
				}
			}
		}
		return list;
	}

	private static string ChestInfo(string path)
	{
		if (!path.Contains("LeagueFaction", StringComparison.OrdinalIgnoreCase))
		{
			return "chest";
		}
		return "logbook chest";
	}

	private void EnsureExpeditionMonoliths()
	{
		if (LoadMonolithData())
		{
			DateTime utcNow = DateTime.UtcNow;
			if (utcNow >= nextMonolithScanUtc)
			{
				monolithViews = EnumerateMonoliths();
				nextMonolithScanUtc = utcNow.AddMilliseconds(750.0);
			}
		}
	}

	private bool TryGetExpeditionWidget(out nint widget)
	{
		widget = IntPtr.Zero;
		nint num = Core.States.InGameStateObject.GameUi.Address;
		if (num == IntPtr.Zero)
		{
			return false;
		}
		int[] expWidgetPath = ExpWidgetPath;
		foreach (int index in expWidgetPath)
		{
			num = GetChild(num, index);
			if (num == IntPtr.Zero)
			{
				return false;
			}
		}
		widget = num;
		return true;
	}

	private bool TryGetExpeditionController(out nint controller)
	{
		controller = IntPtr.Zero;
		nint num = Core.States.InGameStateObject.CurrentAreaInstance?.ServerDataObject?.Address ?? IntPtr.Zero;
		if (num != IntPtr.Zero)
		{
			int[] serverDataExpCtrlOffsets = ServerDataExpCtrlOffsets;
			foreach (int num2 in serverDataExpCtrlOffsets)
			{
				nint num3 = ReadPtr(num + num2);
				if (ExpControllerLooksValid(num3, num))
				{
					CaptureControllerVtable(num3);
					expCtrlSource = $"GH serverData+0x{num2:x}";
					controller = num3;
					return true;
				}
			}
		}
		if (num != IntPtr.Zero)
		{
			for (int j = 9216; j <= 10240; j += 8)
			{
				nint num4 = ReadPtr(num + j);
				if (ExpControllerLooksValid(num4, num))
				{
					CaptureControllerVtable(num4);
					expCtrlSource = $"serverData+0x{j:x} (scan)";
					controller = num4;
					return true;
				}
			}
		}
		if (TryGetExpeditionWidget(out var widget))
		{
			nint num5 = ReadPtr(widget + 864);
			if (ExpControllerLooksValid(num5, num))
			{
				CaptureControllerVtable(num5);
				expCtrlSource = $"widget+0x{864:x}";
				controller = num5;
				return true;
			}
		}
		expCtrlSource = "none";
		return false;
	}

	private bool ExpControllerLooksValid(nint c, nint serverData)
	{
		if (c == IntPtr.Zero)
		{
			return false;
		}
		if (!TryReadI32(c + 48, out var val) || val != 51)
		{
			return false;
		}
		if (serverData == IntPtr.Zero)
		{
			return ReadPtr(c) != IntPtr.Zero;
		}
		return ReadPtr(c + 72) == serverData;
	}

	private bool TryGetExpPlacementState(nint c, out nint state)
	{
		state = IntPtr.Zero;
		if (c == IntPtr.Zero)
		{
			return false;
		}
		nint num = ReadPtr(c + 480);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		if (ReadPtr(num) == IntPtr.Zero)
		{
			return false;
		}
		state = num;
		return true;
	}

	private bool TryReadPlacedCount(nint state, out int placed)
	{
		placed = 0;
		byte[] array = new byte[16];
		if (!ReadProcessMemory(processHandle, state + 64, array, (uint)array.Length, out var _))
		{
			return false;
		}
		long num = BitConverter.ToInt64(array, 0);
		long num2 = BitConverter.ToInt64(array, 8);
		if (num == 0L && num2 == 0L)
		{
			return true;
		}
		ulong num3 = (ulong)num;
		if (num3 < 65536 || num3 > 140737488355327L)
		{
			return false;
		}
		long num4 = num2 - num;
		if (num4 < 0 || num4 % 8 != 0L)
		{
			return false;
		}
		placed = (int)(num4 / 8);
		return true;
	}

	private void CaptureControllerVtable(nint c)
	{
		if (expCtrlVtable == IntPtr.Zero)
		{
			nint num = ReadPtr(c);
			if (num != IntPtr.Zero)
			{
				expCtrlVtable = num;
			}
		}
	}

	private bool TryReadExpeditionCounts(out int total, out int placed)
	{
		total = 0;
		placed = 0;
		if (!TryGetExpeditionController(out var controller))
		{
			return false;
		}
		if (!TryGetExpPlacementState(controller, out var state))
		{
			return false;
		}
		if (TryReadI32(state + 104, out var val))
		{
			int num = val & 0xFF;
			if (num >= 1 && num <= 64)
			{
				total = num;
			}
		}
		TryReadPlacedCount(state, out placed);
		return true;
	}

	private bool TryReadExpeditionHudRemaining(out int remaining)
	{
		remaining = 0;
		if (!TryGetExpeditionWidget(out var widget))
		{
			return false;
		}
		for (int i = 0; i < 3; i++)
		{
			widget = GetChild(widget, 0);
			if (widget == IntPtr.Zero)
			{
				return false;
			}
		}
		string text = ReadStdWString(widget + 1168);
		if (string.IsNullOrEmpty(text))
		{
			text = ReadStdWString(widget + 856);
		}
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		int num = 0;
		bool flag = false;
		string text2 = text;
		foreach (char c in text2)
		{
			if (c >= '0' && c <= '9')
			{
				num = num * 10 + (c - 48);
				flag = true;
			}
			else if (flag)
			{
				break;
			}
		}
		if (!flag || num > 999)
		{
			return false;
		}
		remaining = num;
		return true;
	}

	private void DrawExpeditionGridValues()
	{
		WorldData currentWorldInstance = Core.States.InGameStateObject.CurrentWorldInstance;
		if (currentWorldInstance == null)
		{
			return;
		}
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		foreach (ExpItem expItem in expItems)
		{
			if (expItem.Kind == ExpKind.Charge && !(expItem.Straight < 0f))
			{
				Vector2 vector = currentWorldInstance.WorldToScreen(expItem.World);
				string text = ((expItem.Path >= 0f) ? $"S{expItem.Straight:F0} P{expItem.Path:F0} C{expItem.Cost:F0}" : $"S{expItem.Straight:F0}");
				Vector2 vector2 = ImGui.CalcTextSize(text);
				Vector2 vector3 = new Vector2(vector.X - vector2.X * 0.5f, vector.Y - vector2.Y - 10f);
				backgroundDrawList.AddRectFilled(vector3 - new Vector2(3f, 1f), vector3 + vector2 + new Vector2(3f, 1f), 3422552064u);
				backgroundDrawList.AddText(vector3 + new Vector2(1f, 1f), 4278190080u, text);
				backgroundDrawList.AddText(vector3, 4278245375u, text);
			}
		}
	}

	private void DrawExpeditionDebugWindow()
	{
		ImGui.SetNextWindowSize(new Vector2(500f, 470f), ImGuiCond.FirstUseEver);
		if (!ImGui.Begin("探险调试###RunecraftExpeditionDebug"))
		{
			ImGui.End();
			return;
		}
		ImGui.Text("扫描状态：" + expScanStatus);
		ImGui.Separator();
		if (expHasDetonator)
		{
			ImGui.Text($"起爆器坐标：({expDetonatorPos.X:F0}, {expDetonatorPos.Y:F0})");
		}
		else
		{
			ImGui.TextDisabled("找不到起爆器");
		}
		if (expCtrlResolved)
		{
			int value = expTotalCharges - expPlacedFromCtrl;
			ImGui.Text($"炸药计数：总计 {expTotalCharges} · 已放 {expPlacedFromCtrl}（控制器）/ {expPlacedFromEntities}（实体）· 剩余 {value}");
			ImGui.TextDisabled("控制器来源：" + expCtrlSource);
		}
		else
		{
			ImGui.TextDisabled($"炸药计数：未解析控制器 · 已放 {expPlacedFromEntities}（实体）");
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		foreach (ExpItem expItem in expItems)
		{
			switch (expItem.Kind)
			{
			case ExpKind.Chest:
				num++;
				break;
			case ExpKind.Marker:
				num2++;
				break;
			case ExpKind.Remnant:
				num3++;
				break;
			case ExpKind.Monolith:
				num4++;
				break;
			}
		}
		ImGui.Separator();
		ImGui.Text($"已发现目标 — 宝箱 {num} · 标记 {num2} · 遗物 {num3} · 石碑 {num4}");
		if (expProps.Count > 0 || expPropUnmatched.Count > 0)
		{
			ImGui.Text($"可引爆对象 — 已匹配 {expProps.Count} 个");
			if (expProps.Count > 0 && ImGui.IsItemHovered())
			{
				StringBuilder stringBuilder = new StringBuilder();
				foreach (var expProp in expProps)
				{
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder2);
					handler.AppendLiteral("(");
					handler.AppendFormatted(expProp.Pos.X, "F0");
					handler.AppendLiteral(", ");
					handler.AppendFormatted(expProp.Pos.Y, "F0");
					handler.AppendLiteral(")  r=");
					handler.AppendFormatted(expProp.Radius, "F0");
					stringBuilder2.AppendLine(ref handler);
				}
				ImGui.SetTooltip(stringBuilder.ToString().TrimEnd());
			}
			if (expPropUnmatched.Count > 0)
			{
				ImGui.TextColored(new Vector4(1f, 0.72f, 0.2f, 1f), $"有 {expPropUnmatched.Count} 个探险场景对象未匹配规则：");
				foreach (string item in expPropUnmatched)
				{
					int num5 = item.LastIndexOf('/');
					string fmt = ((num5 >= 0 && num5 + 1 < item.Length) ? item.Substring(num5 + 1) : item);
					ImGui.Bullet();
					ImGui.TextDisabled(fmt);
					if (ImGui.IsItemHovered())
					{
						ImGui.SetTooltip(item + "\n\n（点击复制完整路径）");
					}
					if (ImGui.IsItemClicked())
					{
						ImGui.SetClipboardText(item);
					}
				}
				ImGui.TextDisabled("此处显示场景对象；只有确实能爆炸的对象才需要加入规则。");
			}
		}
		ImGui.TextDisabled("炸药距离依序为直线、可行走路径与原始路径成本，皆从上一个连锁节点开始计算。");
		ImGui.Spacing();
		if (ImGui.BeginTable("expitems", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY))
		{
			ImGui.TableSetupColumn("类型", ImGuiTableColumnFlags.WidthFixed, 64f);
			ImGui.TableSetupColumn("格", ImGuiTableColumnFlags.WidthFixed, 88f);
			ImGui.TableSetupColumn("S", ImGuiTableColumnFlags.WidthFixed, 42f);
			ImGui.TableSetupColumn("P", ImGuiTableColumnFlags.WidthFixed, 42f);
			ImGui.TableSetupColumn("C", ImGuiTableColumnFlags.WidthFixed, 42f);
			ImGui.TableSetupColumn("信息", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupScrollFreeze(0, 1);
			ImGui.TableHeadersRow();
			foreach (ExpItem expItem2 in expItems)
			{
				ImGui.TableNextRow();
				ImGui.TableSetColumnIndex(0);
				ImGui.Text((expItem2.Kind == ExpKind.Charge) ? $"chg#{expItem2.ChainIndex}" : expItem2.Kind.ToString());
				ImGui.TableSetColumnIndex(1);
				ImGui.Text($"{expItem2.Pos.X:F0}, {expItem2.Pos.Y:F0}");
				ImGui.TableSetColumnIndex(2);
				ImGui.Text((expItem2.Straight >= 0f) ? expItem2.Straight.ToString("F0") : "-");
				ImGui.TableSetColumnIndex(3);
				ImGui.Text((expItem2.Path >= 0f) ? expItem2.Path.ToString("F0") : "-");
				ImGui.TableSetColumnIndex(4);
				ImGui.Text((expItem2.Cost >= 0f) ? expItem2.Cost.ToString("F0") : "-");
				ImGui.TableSetColumnIndex(5);
				ImGui.Text((expItem2.Value > 0.0) ? $"{expItem2.Info}  ({expItem2.Value:F0} ex)" : expItem2.Info);
			}
			ImGui.EndTable();
		}
		ImGui.End();
	}

	private static float ExpDistSq(Vector2 a, Vector2 b)
	{
		float num = a.X - b.X;
		float num2 = a.Y - b.Y;
		return num * num + num2 * num2;
	}

	private static double ExpCoverGain(ExpRouteInputs inp, bool[] captured, Vector2 p, float r2, out int count)
	{
		List<Vector2> tPos = inp.TPos;
		List<double> tW = inp.TW;
		List<int> fired = ExpTriggeredProps(inp, p, r2);
		double num = 0.0;
		count = 0;
		for (int i = 0; i < tPos.Count; i++)
		{
			if (!captured[i] && (ExpDistSq(p, tPos[i]) <= r2 || ExpPropCovers(inp, fired, tPos[i])))
			{
				num += tW[i];
				count++;
			}
		}
		return num;
	}

	private static bool ExpPlacementWorthwhile(ExpRouteInputs inp, bool[] captured, Vector2 p, float r2)
	{
		if (!inp.MarkerCoverageMode)
		{
			return true;
		}
		List<Vector2> tPos = inp.TPos;
		List<bool> tPrimary = inp.TPrimary;
		List<int> fired = ExpTriggeredProps(inp, p, r2);
		int num = 0;
		for (int i = 0; i < tPos.Count; i++)
		{
			if (!captured[i] && (!(ExpDistSq(p, tPos[i]) > r2) || ExpPropCovers(inp, fired, tPos[i])))
			{
				if (i < tPrimary.Count && tPrimary[i])
				{
					return true;
				}
				num++;
			}
		}
		return num >= inp.MinMarkers;
	}

	private static Vector2 ExpCentroidOfCovered(List<Vector2> tPos, bool[] captured, Vector2 around, float r2)
	{
		float num = 0f;
		float num2 = 0f;
		int num3 = 0;
		for (int i = 0; i < tPos.Count; i++)
		{
			if (!captured[i] && ExpDistSq(around, tPos[i]) <= r2)
			{
				num += tPos[i].X;
				num2 += tPos[i].Y;
				num3++;
			}
		}
		if (num3 <= 0)
		{
			return around;
		}
		return new Vector2(num / (float)num3, num2 / (float)num3);
	}

	private static Vector2 ExpMaxCoverPoint(ExpRouteInputs inp, bool[] captured, Vector2 node, Vector2 c0, float r2, float effDist, out float reach)
	{
		byte[] walkData = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		List<Vector2> tPos = inp.TPos;
		List<double> tW = inp.TW;
		int count = tPos.Count;
		float num = 4f * r2;
		Vector2 result = c0;
		double num2 = ExpCoverGain(inp, captured, c0, r2, out var count2);
		reach = ExpReach(walkData, bpr, doors, node, c0, effDist);
		double num3 = 0.0;
		float num4 = 0f;
		float num5 = 0f;
		List<int> list = new List<int>();
		for (int i = 0; i < count; i++)
		{
			if (!captured[i] && !(ExpDistSq(c0, tPos[i]) > num))
			{
				list.Add(i);
				num3 += tW[i];
				num4 += (float)((double)tPos[i].X * tW[i]);
				num5 += (float)((double)tPos[i].Y * tW[i]);
			}
		}
		List<Vector2> list2 = new List<Vector2>();
		for (int j = 0; j < list.Count; j++)
		{
			list2.Add(Vector2.Lerp(c0, tPos[list[j]], 0.5f));
			for (int k = j + 1; k < list.Count; k++)
			{
				list2.Add(Vector2.Lerp(tPos[list[j]], tPos[list[k]], 0.5f));
			}
		}
		if (num3 > 0.0)
		{
			list2.Add(new Vector2(num4 / (float)num3, num5 / (float)num3));
		}
		foreach (Vector2 item in list2)
		{
			double num6 = ExpCoverGain(inp, captured, item, r2, out count2);
			if (!(num6 <= num2))
			{
				float num7 = ExpReach(walkData, bpr, doors, node, item, effDist);
				if (!(num7 < 0f))
				{
					result = item;
					num2 = num6;
					reach = num7;
				}
			}
		}
		return result;
	}

	private static float ExpReach(byte[]? data, int bpr, HashSet<(int, int)>? doors, Vector2 a, Vector2 b, float maxDist)
	{
		if (data == null)
		{
			float num = Vector2.Distance(a, b);
			if (!(num <= maxDist))
			{
				return -1f;
			}
			return num;
		}
		ExpPathCache expPathCache = expCache;
		(int, int, int, int, int) key = default;
		if (expPathCache != null)
		{
			key = (expPathCache.DoorId(doors), (int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X), (int)Math.Round(b.Y));
			if (expPathCache.ReachLen.TryGetValue(key, out var value))
			{
				expPathCache.Hit();
				return value;
			}
		}
		long timestamp = Stopwatch.GetTimestamp();
		List<Vector2> list = WalkablePathfinder.FindPath(data, bpr, a, b, doors, 1000000, maxDist * 1.5f);
		float num2;
		if (list == null || list.Count < 2)
		{
			num2 = -1f;
		}
		else
		{
			float num3 = 0f;
			for (int i = 1; i < list.Count; i++)
			{
				num3 += Vector2.Distance(list[i - 1], list[i]);
			}
			num2 = ((num3 <= maxDist) ? num3 : (-1f));
		}
		if (expPathCache != null)
		{
			expPathCache.Miss();
			expPathCache.AddAStarTicks(Stopwatch.GetTimestamp() - timestamp);
			expPathCache.ReachLen[key] = num2;
		}
		return num2;
	}

	private static float ExpFullPath(byte[]? data, int bpr, HashSet<(int, int)>? doors, Vector2 a, Vector2 b)
	{
		if (data != null)
		{
			return ExpPathLength(data, bpr, doors, a, b);
		}
		return Vector2.Distance(a, b);
	}

	private static HashSet<(int, int)>? ExpDoorsAllGatesOpen(HashSet<(int, int)>? doors, List<ExpGateInput> gates)
	{
		if (gates == null || gates.Count == 0)
		{
			return doors;
		}
		HashSet<(int, int)> hashSet = ((doors != null) ? new HashSet<(int, int)>(doors) : new HashSet<(int, int)>());
		foreach (ExpGateInput gate in gates)
		{
			foreach (var item in gate.Footprint)
			{
				hashSet.Add(item);
			}
		}
		return hashSet;
	}

	private static void ExpLog(ExpRouteInputs inp, string msg)
	{
		inp.Log?.Add(msg);
	}

	private static StdTuple3D<float> ExpGridToWorld(Vector2 g, float z)
	{
		return new StdTuple3D<float>
		{
			X = g.X * 10.869565f,
			Y = g.Y * 10.869565f,
			Z = z
		};
	}

	private static bool ExpIsWalkable(byte[]? data, int bpr, HashSet<(int, int)>? doors, Vector2 grid)
	{
		if (data == null)
		{
			return true;
		}
		int num = (int)(grid.X + 0.5f);
		int num2 = (int)(grid.Y + 0.5f);
		if (num < 0 || num2 < 0)
		{
			return false;
		}
		return LineWalker.IsWalkable(data, bpr, num, num2, doors);
	}

	private static bool ExpHasPlacementClearance(byte[]? data, int bpr, HashSet<(int, int)>? doors, Vector2 grid)
	{
		if (data == null)
		{
			return true;
		}
		int x = (int)(grid.X + 0.5f);
		int y = (int)(grid.Y + 0.5f);
		if (x < 1 || y < 1)
		{
			return false;
		}
		return LineWalker.IsWalkable(data, bpr, x, y, doors)
			&& LineWalker.IsWalkable(data, bpr, x - 1, y, doors)
			&& LineWalker.IsWalkable(data, bpr, x + 1, y, doors)
			&& LineWalker.IsWalkable(data, bpr, x, y - 1, doors)
			&& LineWalker.IsWalkable(data, bpr, x, y + 1, doors);
	}

	private static bool ExpStepToward(byte[]? data, int bpr, HashSet<(int, int)>? doors, Vector2 from, Vector2 toward, float maxDist, out Vector2 step)
	{
		return ExpStepToward(data, bpr, doors, doors, from, toward, maxDist, out step);
	}

	private static bool ExpStepToward(byte[]? data, int bpr, HashSet<(int, int)>? pathDoors, HashSet<(int, int)>? walkDoors, Vector2 from, Vector2 toward, float maxDist, out Vector2 step)
	{
		step = from;
		if (data == null)
		{
			float num = Vector2.Distance(from, toward);
			if (num <= 1f)
			{
				return false;
			}
			step = Vector2.Lerp(from, toward, Math.Min(1f, maxDist / num));
			return Vector2.Distance(from, step) > 1f;
		}
		ExpPathCache expPathCache = expCache;
		List<Vector2> value;
		if (expPathCache != null)
		{
			(int, int, int, int, int) key = (expPathCache.DoorId(pathDoors), (int)Math.Round(from.X), (int)Math.Round(from.Y), (int)Math.Round(toward.X), (int)Math.Round(toward.Y));
			if (expPathCache.Path.TryGetValue(key, out value))
			{
				expPathCache.Hit();
			}
			else
			{
				long timestamp = Stopwatch.GetTimestamp();
				value = WalkablePathfinder.FindPath(data, bpr, from, toward, pathDoors);
				expPathCache.Miss();
				expPathCache.AddAStarTicks(Stopwatch.GetTimestamp() - timestamp);
				expPathCache.Path[key] = value;
			}
		}
		else
		{
			value = WalkablePathfinder.FindPath(data, bpr, from, toward, pathDoors);
		}
		if (value == null || value.Count < 2)
		{
			return false;
		}
		bool flag = pathDoors != walkDoors;
		float num2 = 0f;
		Vector2 vector = from;
		Vector2 value2 = value[0];
		for (int i = 1; i < value.Count; i++)
		{
			Vector2 value3 = value[i - 1];
			Vector2 value4 = value[i];
			float num3 = Vector2.Distance(value3, value4);
			int num4 = Math.Max(1, (int)Math.Ceiling(num3));
			for (int j = 1; j <= num4; j++)
			{
				Vector2 vector2 = Vector2.Lerp(value3, value4, (float)j / (float)num4);
				float num5 = Vector2.Distance(value2, vector2);
				if (num2 + num5 > maxDist)
				{
					Vector2 vector3 = Vector2.Lerp(value2, vector2, (num5 <= 0.001f) ? 0f : ((maxDist - num2) / num5));
					if (ExpIsWalkable(data, bpr, walkDoors, vector3))
					{
						vector = vector3;
					}
					step = vector;
					return Vector2.Distance(from, step) > 1f;
				}
				if (!ExpIsWalkable(data, bpr, walkDoors, vector2))
				{
					if (flag && ExpIsWalkable(data, bpr, pathDoors, vector2))
					{
						step = vector;
						return Vector2.Distance(from, step) > 1f;
					}
					num2 += num5;
					value2 = vector2;
				}
				else
				{
					num2 += num5;
					value2 = vector2;
					vector = vector2;
				}
			}
		}
		step = vector;
		return Vector2.Distance(from, step) > 1f;
	}

	private string BuildRouteFingerprint()
	{
		RunecraftHelperSettings settings = Settings;
		Vector2 vector = expDetonatorPos;
		int num = 0;
		double num2 = 0.0;
		SortedDictionary<string, int> sortedDictionary = new SortedDictionary<string, int>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (ExpCachedTarget value4 in expTargetCache.Values)
		{
			if (value4.Kind == ExpKind.Monolith)
			{
				num++;
				num2 += value4.Value;
			}
			else if (value4.Kind == ExpKind.Marker && !string.IsNullOrEmpty(value4.Info))
			{
				sortedDictionary.TryGetValue(value4.Info, out var value);
				sortedDictionary[value4.Info] = value + 1;
			}
			else if (value4.Kind == ExpKind.Remnant && !string.IsNullOrEmpty(value4.Info))
			{
				list.Add(value4.Info);
			}
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (KeyValuePair<string, int> item in sortedDictionary)
		{
			stringBuilder.Append(item.Key).Append(':').Append(item.Value)
				.Append(',');
		}
		WeightProfile weightProfile = ExpActiveTargetProfile();
		StringBuilder stringBuilder2 = new StringBuilder();
		stringBuilder2.Append(weightProfile.Name).Append(':');
		foreach (KeyValuePair<string, float> item2 in new SortedDictionary<string, float>(weightProfile.Weights, StringComparer.Ordinal))
		{
			stringBuilder2.Append(item2.Key).Append('=').Append(item2.Value.ToString("F2"))
				.Append(',');
		}
		list.Sort(StringComparer.Ordinal);
		string value2 = string.Join("|", list);
		WeightProfile weightProfile2 = ExpActiveBuffProfile();
		StringBuilder stringBuilder3 = new StringBuilder();
		stringBuilder3.Append(weightProfile2?.Name ?? "-").Append(':');
		if (weightProfile2 != null)
		{
			foreach (KeyValuePair<string, float> item3 in new SortedDictionary<string, float>(weightProfile2.Weights, StringComparer.Ordinal))
			{
				stringBuilder3.Append(item3.Key).Append('=').Append(item3.Value.ToString("F2"))
					.Append(',');
			}
		}
		string value3 = ((settings.RuneChainEnabled && settings.RuneChainAffectsRoute) ? $"1,{settings.RuneChainBaseMonsterEx:F2},{settings.RuneChainPowerInChain},{settings.RuneChainPowerFactor:F2}" : "0");
		double num3 = 0.0;
		foreach (var expProp in expProps)
		{
			num3 += (double)expProp.Radius;
		}
		return $"{settings.ExpPlacementDistancePct}|{settings.ExpBlastRadiusPct}|{expBlastAoEPct}|{settings.ExpPlacementDistSafetyPct}|{settings.ExpBlastRadiusSafetyPct}|{settings.ExpAvoidWallEdge}|{settings.ExpMonolithMinEx}|{settings.ExpMonolithMinSockets}|{expProps.Count},{num3:F0}|{stringBuilder2}|{stringBuilder}|{num}|{num2:F0}|{vector.X:F0},{vector.Y:F0}|{ExpEffectiveTotal()}|{expCtrlResolved}|{expHasDetonator}|{settings.ExpMinMarkersPerSpareCharge}|{stringBuilder3}|{value2}|{value3}";
	}

	private int ExpEffectiveTotal()
	{
		if (!expCtrlResolved)
		{
			if (!expHudResolved)
			{
				return Settings.ExpTotalChargesManual;
			}
			return expHudTotal;
		}
		return expTotalCharges;
	}

	private int ExpNextIndex()
	{
		return expPlacedMax;
	}

	private ExpRouteInputs BuildRouteInputs()
	{
		RunecraftHelperSettings settings = Settings;
		float num = ExpEffectivePlacementDistance(applySafety: true);
		float effRadius = ExpEffectiveBlastRadius(applySafety: true);
		ExpRouteInputs expRouteInputs = new ExpRouteInputs
		{
			WalkData = expWalkData,
			Bpr = expBpr,
			Doors = expDoors,
			HasDetonator = expHasDetonator,
			DetonatorPos = expDetonatorPos,
			DetonatorWorld = expDetonatorWorld,
			Budget = (expHasDetonator ? ExpEffectiveTotal() : 0),
			EffDist = num,
			EffRadius = effRadius,
			StepDist = Math.Max(1f, num - 1.5f),
			MarkerCoverageMode = !ExpIsGrand(expHasDetonator ? ExpEffectiveTotal() : 0),
			MinMarkers = ((!ExpIsGrand(expHasDetonator ? ExpEffectiveTotal() : 0)) ? 1 : Math.Max(1, settings.ExpMinMarkersPerSpareCharge)),
			AvoidWallEdge = settings.ExpAvoidWallEdge,
			ChainOrder = (settings.RuneChainEnabled && settings.RuneChainAffectsRoute),
			ChainBaseEx = settings.RuneChainBaseMonsterEx,
			Log = (settings.ExpLogPlanner ? new List<string>() : null)
		};
		foreach (var expProp in expProps)
		{
			expRouteInputs.PropPos.Add(expProp.Pos);
			expRouteInputs.PropRadius.Add(expProp.Radius);
		}
		if (expGates.Count > 0 && expDoors != null)
		{
			HashSet<(int, int)> hashSet = new HashSet<(int, int)>(expDoors);
			foreach (ExpGate expGate in expGates)
			{
				if (!expGate.Blocked)
				{
					continue;
				}
				int num2 = (int)expGate.Grid.X;
				int num3 = (int)expGate.Grid.Y;
				for (int i = -2; i <= 2; i++)
				{
					for (int j = -2; j <= 2; j++)
					{
						hashSet.Remove((num2 + i, num3 + j));
					}
				}
				if (expGate.Footprint == null)
				{
					continue;
				}
				foreach (var item in expGate.Footprint)
				{
					hashSet.Remove(item);
				}
			}
			expRouteInputs.Doors = hashSet;
		}
		foreach (ExpGate expGate2 in expGates)
		{
			if (expGate2.Blocked && expGate2.Footprint != null && expGate2.Footprint.Count != 0)
			{
				expRouteInputs.Gates.Add(new ExpGateInput
				{
					Center = expGate2.Grid,
					WorldZ = expGate2.WorldZ,
					Footprint = new HashSet<(int, int)>(expGate2.Footprint)
				});
			}
		}
		float num4 = ExpMarkerBaselineZ();
		bool flag = expRouteInputs.MarkerCoverageMode;
		if (flag)
		{
			bool flag2 = false;
			foreach (ExpCachedTarget value in expTargetCache.Values)
			{
				ExpCachedTarget t = value;
				if (t.Kind == ExpKind.Marker)
				{
					ExpMarkerTierWeight(ExpMarkerPoleOffset(in t), num4, out string tier);
					if (tier == "logbook")
					{
						flag2 = true;
						break;
					}
				}
			}
			flag = flag2;
		}
		ExpFillRouteTargets(expRouteInputs, num4, flag);
		if (expProps.Count > 0)
		{
			ExpLog(expRouteInputs, $"exploding props: {expProps.Count}");
			foreach (var expProp2 in expProps)
			{
				ExpLog(expRouteInputs, $"  prop ({expProp2.Pos.X:F0},{expProp2.Pos.Y:F0}) r={expProp2.Radius:F0} · {ExpCountUncoveredRaw(expRouteInputs, expProp2.Pos, expProp2.Radius)} routed target(s) inside it");
			}
		}
		if (expPropUnmatched.Count > 0)
		{
			ExpLog(expRouteInputs, $"expedition objects matching no rule: {expPropUnmatched.Count} ({string.Join(", ", expPropUnmatched)})");
		}
		return expRouteInputs;
	}

	private void ExpFillRouteTargets(ExpRouteInputs inp, float markerBaseline, bool sentinelWorthwhile)
	{
		RunecraftHelperSettings settings = Settings;
		List<int> list = new List<int>();
		bool flag = false;
		foreach (ExpCachedTarget value in expTargetCache.Values)
		{
			ExpCachedTarget t = value;
			double num = 0.0;
			bool flag2 = false;
			if (t.Kind == ExpKind.Monolith)
			{
				if (t.Value > 0.0)
				{
					num = t.Value;
					bool flag3 = t.Value >= (double)settings.ExpMonolithMinEx;
					bool flag4 = settings.ExpMonolithMinSockets > 0 && t.Sockets >= settings.ExpMonolithMinSockets;
					if (flag3)
					{
						flag = true;
					}
					flag2 = flag3 | flag4;
					ExpLog(inp, $"[gate] monolith ({t.Pos.X:F0},{t.Pos.Y:F0}) recipe {t.Reward:F0} ex, with rune {t.Value:F0} ex, {t.Sockets} sockets ⇒ " + (flag2 ? ("ANCHOR (" + (flag3 ? $"≥ {settings.ExpMonolithMinEx:F0} ex" : string.Empty) + ((flag3 & flag4) ? ", " : string.Empty) + (flag4 ? $"≥ {settings.ExpMonolithMinSockets} sockets" : string.Empty) + ")") : "pickup only (under both gates)"));
				}
			}
			else if (t.Kind == ExpKind.Marker)
			{
				num = (inp.MarkerCoverageMode ? ExpMarkerTierWeight(ExpMarkerPoleOffset(in t), markerBaseline, out string _) : ((double)ExpEffectiveRewardWeight(t.Info)));
			}
			else if (t.Kind == ExpKind.Sentinel)
			{
				if (sentinelWorthwhile)
				{
					num = (double)settings.ExpMarkerWeightLogbook * 1.5 + 1.0;
					flag2 = true;
				}
			}
			else if (t.Kind == ExpKind.Remnant)
			{
				double num2 = ExpRelicNetWeight(t.Info);
				if (num2 > 0.0)
				{
					num = num2;
					flag2 = true;
				}
			}
			if (!(num <= 0.0))
			{
				if (t.Kind == ExpKind.Monolith)
				{
					list.Add(inp.TPos.Count);
				}
				inp.TPos.Add(t.Pos);
				inp.TWorld.Add(t.World);
				inp.TW.Add(num);
				inp.TPrimary.Add(flag2);
				inp.TSentinel.Add(t.Kind == ExpKind.Sentinel);
				inp.TWaves.Add(t.Waves);
				inp.TUplift.Add(t.Uplift);
				inp.TRuneId.Add(t.RuneId);
				inp.TReward.Add((t.Kind == ExpKind.Monolith) ? t.Reward : num);
			}
		}
		if (!flag && list.Count > 0)
		{
			List<int> list2 = list.FindAll((int i) => inp.TUplift[i] > 0.0);
			List<int> list3 = ((list2.Count > 0) ? list2 : list);
			foreach (int item in list3)
			{
				inp.TPrimary[item] = true;
			}
			ExpLog(inp, $"[fallback] nothing on this map is worth ≥ {settings.ExpMonolithMinEx:F0} ex — promoted {list3.Count} of {list.Count} monolith(s) to route drivers ({((list2.Count > 0) ? "the rune carriers" : "all of them; none carries a rune")}), so the run still collects runes");
		}
		bool flag5 = false;
		for (int num3 = 0; num3 < inp.TPrimary.Count; num3++)
		{
			if (inp.TPrimary[num3])
			{
				flag5 = true;
				break;
			}
		}
		if (!flag5 && inp.TPrimary.Count > 0)
		{
			int num4 = 0;
			for (int num5 = 0; num5 < inp.TPrimary.Count; num5++)
			{
				inp.TPrimary[num5] = true;
				num4++;
			}
			ExpLog(inp, $"[fallback] no primary anchors — promoted {num4} reward flag(s) to route drivers");
		}
	}

	private void EnsurePropRuleDefaults()
	{
		RunecraftHelperSettings settings = Settings;
		if (settings.ExpPropRulesVersion >= 2)
		{
			return;
		}
		RunecraftHelperSettings runecraftHelperSettings = settings;
		if (runecraftHelperSettings.ExpPropRules == null)
		{
			runecraftHelperSettings.ExpPropRules = new List<ExpPropRule>();
		}
		(string, float)[] expPropRuleAdditions = ExpPropRuleAdditions;
		for (int i = 0; i < expPropRuleAdditions.Length; i++)
		{
			var (pathContains, radius) = expPropRuleAdditions[i];
			if (!settings.ExpPropRules.Exists((ExpPropRule r) => string.Equals(r.PathContains, pathContains, StringComparison.OrdinalIgnoreCase)))
			{
				settings.ExpPropRules.Add(new ExpPropRule
				{
					PathContains = pathContains,
					Radius = radius
				});
			}
		}
		settings.ExpPropRulesVersion = 2;
	}

	private float ExpPropRadiusFor(string path)
	{
		List<ExpPropRule> expPropRules = Settings.ExpPropRules;
		if (expPropRules == null)
		{
			return 0f;
		}
		for (int i = 0; i < expPropRules.Count; i++)
		{
			ExpPropRule expPropRule = expPropRules[i];
			if (expPropRule.Enabled && !string.IsNullOrWhiteSpace(expPropRule.PathContains) && !(expPropRule.Radius <= 0f) && path.IndexOf(expPropRule.PathContains, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return expPropRule.Radius;
			}
		}
		return 0f;
	}

	private double ExpMonolithRouteValue(MonoView mv)
	{
		if (!Settings.RuneChainEnabled || !Settings.RuneChainAffectsRoute)
		{
			return mv.Best;
		}
		return Math.Max(mv.Best, mv.BestCombined);
	}

	private void LaunchRouteCompute(string fingerprint)
	{
		if (expComputing)
		{
			return;
		}
		ExpRouteInputs inp = BuildRouteInputs();
		expComputing = true;
		Task.Run(() =>
		{
			ExpRouteResult expRouteResult;
			try
			{
				expRouteResult = ExpComputeRoute(inp);
			}
			catch
			{
				expRouteResult = new ExpRouteResult();
			}
			lock (expResultLock)
			{
				expPendingResult = expRouteResult;
				expPendingFingerprint = fingerprint;
			}
		});
	}

	private void ApplyPendingRouteResult()
	{
		ExpRouteResult expRouteResult;
		string text;
		lock (expResultLock)
		{
			if (expPendingResult == null)
			{
				return;
			}
			expRouteResult = expPendingResult;
			text = expPendingFingerprint;
			expPendingResult = null;
		}
		expRoute.Clear();
		expRoute.AddRange(expRouteResult.Route);
		expSpinePts.Clear();
		expSpinePts.AddRange(expRouteResult.SpinePts);
		expSpineZs.Clear();
		expSpineZs.AddRange(expRouteResult.SpineZs);
		expSpineAnchorIdx.Clear();
		expSpineAnchorIdx.AddRange(expRouteResult.SpineAnchorIdx);
		expRouteWeight = expRouteResult.Weight;
		expRouteCovered = expRouteResult.Covered;
		expRouteTargets = expRouteResult.Targets;
		expRouteFingerprint = text;
		expLastComputeMs = expRouteResult.ComputeMs;
		expLastAStarMs = expRouteResult.AStarMs;
		expLastAStarCalls = expRouteResult.AStarCalls;
		expLastAStarHits = expRouteResult.AStarHits;
		expLastPhase = expRouteResult.Phase;
		expComputing = false;
		if (expRouteResult.Log != null)
		{
			try
			{
				string path = Path.Join(DllDirectory, "expedition_planner_log.txt");
				File.WriteAllLines(path, expRouteResult.Log);
				expLogPath = path;
				expLogLines = expRouteResult.Log.Count;
			}
			catch
			{
			}
		}
	}

	private static bool ExpIsGrand(int totalCharges)
	{
		return totalCharges >= 10;
	}

	private static ExpRouteResult ExpComputeRoute(ExpRouteInputs inp)
	{
		ExpPathCache expPathCache = (expCache = new ExpPathCache());
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			ExpRouteResult expRouteResult = ComputeRouteSpine(inp);
			stopwatch.Stop();
			expRouteResult.ComputeMs = stopwatch.Elapsed.TotalMilliseconds;
			expRouteResult.AStarCalls = expPathCache.Calls;
			expRouteResult.AStarHits = expPathCache.Hits;
			expRouteResult.AStarMs = (double)expPathCache.AStarTicks * 1000.0 / (double)Stopwatch.Frequency;
			inp.Log?.Add($"=== TIMING === {expRouteResult.ComputeMs:F0} ms · A* {expPathCache.Calls} run = {expRouteResult.AStarMs:F0} ms summed + {expPathCache.Hits} cached ({expPathCache.Calls + expPathCache.Hits} queries)");
			inp.Log?.Add("=== PHASES === " + expRouteResult.Phase);
			return expRouteResult;
		}
		finally
		{
			expCache = null;
		}
	}

	private static void ExpBuildSpinePolyline(ExpRouteInputs inp, List<Vector2> ordered, out List<Vector2> pts, out List<float> zs, out List<int> anchorIdx)
	{
		pts = new List<Vector2>();
		zs = new List<float>();
		anchorIdx = new List<int>();
		byte[] walkData = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		pts.Add(inp.DetonatorPos);
		zs.Add(inp.DetonatorWorld.Z);
		Vector2 vector = inp.DetonatorPos;
		float num = inp.DetonatorWorld.Z;
		foreach (Vector2 item in ordered)
		{
			float num2 = num;
			for (int i = 0; i < inp.TPos.Count; i++)
			{
				if (inp.TPos[i] == item)
				{
					num2 = inp.TWorld[i].Z;
					break;
				}
			}
			List<Vector2> list = ((walkData != null) ? WalkablePathfinder.FindPath(walkData, bpr, vector, item, doors) : null);
			List<Vector2> list2 = ((list != null && list.Count >= 2) ? list : new List<Vector2> { vector, item });
			float num3 = 0f;
			for (int j = 1; j < list2.Count; j++)
			{
				num3 += Vector2.Distance(list2[j - 1], list2[j]);
			}
			float num4 = 0f;
			for (int k = 1; k < list2.Count; k++)
			{
				Vector2 value = list2[k - 1];
				Vector2 value2 = list2[k];
				float num5 = Vector2.Distance(value, value2);
				int num6 = Math.Max(1, (int)Math.Ceiling(num5 / 4f));
				for (int l = 1; l <= num6; l++)
				{
					float amount = (float)l / (float)num6;
					num4 += num5 / (float)num6;
					float num7 = ((num3 > 0f) ? (num4 / num3) : 1f);
					pts.Add(Vector2.Lerp(value, value2, amount));
					zs.Add(num + (num2 - num) * num7);
				}
			}
			anchorIdx.Add(pts.Count - 1);
			vector = item;
			num = num2;
		}
	}

	private static List<int>? ExpTriggeredProps(ExpRouteInputs inp, Vector2 pos, float r2)
	{
		List<Vector2> propPos = inp.PropPos;
		if (propPos.Count == 0)
		{
			return null;
		}
		List<int> list = null;
		for (int i = 0; i < propPos.Count; i++)
		{
			if (ExpDistSq(pos, propPos[i]) <= r2)
			{
				(list ?? (list = new List<int>())).Add(i);
			}
		}
		return list;
	}

	private static int ExpCountUncoveredRaw(ExpRouteInputs inp, Vector2 propPos, float radius)
	{
		float num = radius * radius;
		int num2 = 0;
		for (int i = 0; i < inp.TPos.Count; i++)
		{
			if (ExpDistSq(propPos, inp.TPos[i]) <= num)
			{
				num2++;
			}
		}
		return num2;
	}

	private static bool ExpPropCovers(ExpRouteInputs inp, List<int>? fired, Vector2 t)
	{
		if (fired == null)
		{
			return false;
		}
		for (int i = 0; i < fired.Count; i++)
		{
			float num = inp.PropRadius[fired[i]];
			if (ExpDistSq(inp.PropPos[fired[i]], t) <= num * num)
			{
				return true;
			}
		}
		return false;
	}

	private static double ExpCommitAt(ExpRouteInputs inp, bool[] captured, List<ExpRoutePoint> route, Vector2 pos, float placeZ, float r2, bool isBridge, float reach, string note, bool sentinel = false)
	{
		List<Vector2> tPos = inp.TPos;
		List<double> tW = inp.TW;
		List<int> list = ExpTriggeredProps(inp, pos, r2);
		double num = 0.0;
		int num2 = 0;
		int num3 = 0;
		for (int i = 0; i < tPos.Count; i++)
		{
			if (captured[i])
			{
				continue;
			}
			bool flag = ExpDistSq(pos, tPos[i]) <= r2;
			if (flag || ExpPropCovers(inp, list, tPos[i]))
			{
				if (!flag)
				{
					num3++;
				}
				captured[i] = true;
				num2++;
				num += tW[i];
			}
		}
		StdTuple3D<float> world = ExpGridToWorld(pos, placeZ);
		string value = (isBridge ? "bridge" : "cover");
		string value2 = ((list != null) ? ($" · sets off {list.Count} prop(s)" + ((num3 > 0) ? $", +{num3} tgt via their blast" : string.Empty)) : string.Empty);
		route.Add(new ExpRoutePoint(pos, world, num, num2, pos, placeZ, $"{value} {num2} tgt · {num:F0} ex · reach {reach:F0}/{inp.EffDist:F0}{note}{value2}", sentinel));
		return num;
	}

	private static List<ExpRoutePoint> ExpPlaceAlongSpine(ExpRouteInputs inp, List<Vector2> pts, List<float> zs, List<int> anchorIdx, List<Vector2> ordered, float r2, bool[] captured, out double weight)
	{
		weight = 0.0;
		List<ExpRoutePoint> list = new List<ExpRoutePoint>();
		int count = pts.Count;
		if (count == 0 || ordered.Count == 0)
		{
			return list;
		}
		byte[] walkData = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		float effDist = inp.EffDist;
		float effRadius = inp.EffRadius;
		int[] array = new int[ordered.Count];
		for (int i = 0; i < ordered.Count; i++)
		{
			array[i] = -1;
			for (int j = 0; j < inp.TPos.Count; j++)
			{
				if (inp.TPos[j] == ordered[i])
				{
					array[i] = j;
					break;
				}
			}
		}
		ExpLog(inp, $"--- PLACER (forward sweep) effDist={effDist:F0} effRadius={effRadius:F0} polyCells={count} ---");
		int num = (int)Math.Ceiling(2f * effRadius / 4f) + 4;
		Vector2 a = inp.DetonatorPos;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		while (num3 < ordered.Count && list.Count < inp.Budget && ++num4 <= count + ordered.Count + 8)
		{
			int num5 = array[num3];
			if (num5 >= 0 && captured[num5])
			{
				num3++;
				continue;
			}
			int num6 = Math.Min(anchorIdx[num3], count - 1);
			Vector2 vector = ((num5 >= 0) ? inp.TPos[num5] : pts[num6]);
			int num7 = -1;
			float reach = 0f;
			double num8 = double.NegativeInfinity;
			Vector2 vector2 = default;
			float placeZ = 0f;
			int count2;
			for (int num9 = Math.Min(count - 1, num6 + num); num9 > num2; num9--)
			{
				List<int> fired = ExpTriggeredProps(inp, pts[num9], r2);
				if (!(ExpDistSq(pts[num9], vector) > r2) || ExpPropCovers(inp, fired, vector))
				{
					double clearanceBonus = (inp.AvoidWallEdge && ExpHasPlacementClearance(walkData, bpr, doors, pts[num9])) ? 0.005 : 0.0;
					double num10 = ExpCoverGain(inp, captured, pts[num9], r2, out count2) + clearanceBonus + (double)num9 * 1E-06;
					if (!(num10 <= num8))
					{
						float num11 = ExpReach(walkData, bpr, doors, a, pts[num9], effDist);
						if (!(num11 < 0f))
						{
							num8 = num10;
							num7 = num9;
							reach = num11;
							vector2 = pts[num9];
							placeZ = zs[num9];
						}
					}
				}
			}
			int count3 = inp.TPos.Count;
			float num12 = 2f * effRadius;
			for (int k = 0; k < count3; k++)
			{
				if (captured[k] || inp.TPrimary[k])
				{
					continue;
				}
				float num13 = Vector2.Distance(vector, inp.TPos[k]);
				if (num13 < 0.001f || num13 > num12)
				{
					continue;
				}
				Vector2 vector3 = (inp.TPos[k] - vector) / num13;
				Vector2 vector4 = vector + vector3 * Math.Min(num13, effRadius * 0.98f);
				if (ExpDistSq(vector4, vector) > r2 || ExpDistSq(vector4, inp.TPos[k]) > r2 || !ExpIsWalkable(walkData, bpr, doors, vector4))
				{
					continue;
				}
				double clearanceBonus2 = (inp.AvoidWallEdge && ExpHasPlacementClearance(walkData, bpr, doors, vector4)) ? 0.005 : 0.0;
				double num14 = ExpCoverGain(inp, captured, vector4, r2, out count2) + clearanceBonus2;
				if (!(num14 <= num8))
				{
					float num15 = ExpReach(walkData, bpr, doors, a, vector4, effDist);
					if (!(num15 < 0f))
					{
						num8 = num14;
						reach = num15;
						vector2 = vector4;
						num7 = num6;
						placeZ = ((num5 >= 0) ? inp.TWorld[num5].Z : zs[Math.Min(num6, count - 1)]);
					}
				}
			}
			if (num7 >= 0)
			{
				double value = ((num5 >= 0) ? inp.TW[num5] : 0.0);
				bool flag = num5 >= 0 && num5 < inp.TSentinel.Count && inp.TSentinel[num5];
				weight += ExpCommitAt(inp, captured, list, vector2, placeZ, r2, isBridge: false, reach, flag ? $" · SENTINEL buff {value:F0} ex @edge" : $" · anchor {value:F0} ex @edge", flag);
				a = vector2;
				num2 = num7;
				int num16 = 0;
				while (num3 < ordered.Count && (array[num3] < 0 || captured[array[num3]]))
				{
					num3++;
					num16++;
				}
				if (num16 > 1)
				{
					ExpLog(inp, $"    (one blast covered {num16} anchors)");
				}
				continue;
			}
			int num17 = -1;
			float num18 = 0f;
			for (int num19 = num6; num19 > num2; num19--)
			{
				float num20 = ExpReach(walkData, bpr, doors, a, pts[num19], effDist);
				if (num20 >= 0f)
				{
					num17 = num19;
					num18 = num20;
					break;
				}
			}
			if (num17 < 0)
			{
				ExpLog(inp, $"  MISSED anchor {((num5 >= 0) ? inp.TW[num5] : 0.0):F0} ex ({vector.X:F0},{vector.Y:F0}) — can't advance");
				num3++;
				continue;
			}
			int num21 = (int)Math.Ceiling(effRadius / 4f);
			int num22 = num17;
			int num23 = ExpCountUncovered(inp, captured, pts[num17], r2);
			for (int num24 = num17 - 1; num24 >= Math.Max(num2 + 1, num17 - num21); num24--)
			{
				int num25 = ExpCountUncovered(inp, captured, pts[num24], r2);
				if (num25 > num23)
				{
					num23 = num25;
					num22 = num24;
				}
			}
			float reach2 = ((num22 == num17) ? num18 : ExpReach(walkData, bpr, doors, a, pts[num22], effDist));
			weight += ExpCommitAt(inp, captured, list, pts[num22], zs[num22], r2, isBridge: true, reach2, (num23 > 0) ? " → toward anchor (+grabs en-route)" : " → toward anchor");
			a = pts[num22];
			num2 = num22;
		}
		return list;
	}

	private static int ExpCountUncovered(ExpRouteInputs inp, bool[] captured, Vector2 pos, float r2)
	{
		List<Vector2> tPos = inp.TPos;
		List<int> fired = ExpTriggeredProps(inp, pos, r2);
		int num = 0;
		for (int i = 0; i < tPos.Count; i++)
		{
			if (!captured[i] && (ExpDistSq(pos, tPos[i]) <= r2 || ExpPropCovers(inp, fired, tPos[i])))
			{
				num++;
			}
		}
		return num;
	}

	private static double ExpSpareOptimize(ExpRouteInputs inp, List<ExpRoutePoint> route, bool[] captured, float r2)
	{
		int num = inp.Budget - route.Count;
		if (num <= 0)
		{
			ExpLog(inp, "--- SPARE optimise (Algorithm 3): no spare charges ---");
			return 0.0;
		}
		byte[] walkData = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		List<Vector2> tPos = inp.TPos;
		List<double> tW = inp.TW;
		List<StdTuple3D<float>> tWorld = inp.TWorld;
		float effDist = inp.EffDist;
		float stepDist = inp.StepDist;
		float effRadius = inp.EffRadius;
		int count = tPos.Count;
		int num2 = Math.Max(1, inp.MinMarkers);
		double num3 = 0.0;
		ExpLog(inp, $"--- SPARE optimise (Algorithm 3): {num} spare, gate ≥{num2}, budget-aware, branch from nearest charge ---");
		int num4 = 0;
		while (inp.Budget - route.Count > 0 && num4++ < num + 8)
		{
			int num5 = inp.Budget - route.Count;
			int minEdge = 0;
			for (int i = 0; i < route.Count; i++)
			{
				if (route[i].Sentinel)
				{
					minEdge = i;
				}
			}
			Vector2 vector = default;
			double num6 = 0.0;
			double value = 0.0;
			int value2 = 0;
			int value3 = 0;
			float placeZ = 0f;
			float num7 = float.MaxValue;
			int num8 = -1;
			for (int j = 0; j < count; j++)
			{
				if (captured[j])
				{
					continue;
				}
				Vector2 vector2 = tPos[j];
				int num9 = 0;
				double num10 = 0.0;
				List<int> fired = ExpTriggeredProps(inp, vector2, r2);
				for (int k = 0; k < count; k++)
				{
					if (!captured[k] && (ExpDistSq(vector2, tPos[k]) <= r2 || ExpPropCovers(inp, fired, tPos[k])))
					{
						num9++;
						num10 += tW[k];
					}
				}
				if (num9 < num2 || num10 <= 0.0)
				{
					continue;
				}
				int num11 = ExpBestDetourEdge(inp, route, vector2, effDist, minEdge, out var outPath, out var _, out var totalHops);
				if (num11 >= 0 && totalHops <= num5)
				{
					double num12 = num10 / (double)totalHops;
					if (num12 > num6 + 1E-09 || (num12 > num6 - 1E-09 && outPath < num7))
					{
						num6 = num12;
						vector = vector2;
						value = num10;
						value2 = num9;
						value3 = totalHops;
						placeZ = tWorld[j].Z;
						num7 = outPath;
						num8 = num11;
					}
				}
			}
			if (num6 <= 0.0 || num8 < 0)
			{
				ExpLog(inp, $"  no affordable cluster ≥{num2} within {num5} charge(s) — STOP, {num5} spare left unused");
				break;
			}
			Vector2 vector3 = route[num8].Grid;
			float z = route[num8].World.Z;
			bool flag = num8 >= route.Count - 1;
			ExpLog(inp, $"  → cluster ({vector.X:F0},{vector.Y:F0}) ×{value2} {value:F0} ex, ~{value3} charge(s) from #{num8 + 1}{(flag ? " (terminal spur)" : $" → rejoin #{num8 + 2}")} (path {num7:F0}, {num6:F0} ex/charge)");
			bool[] sourceArray = (bool[])captured.Clone();
			double num13 = num3;
			List<ExpRoutePoint> list = new List<ExpRoutePoint>();
			bool flag2 = false;
			bool flag3 = false;
			while (inp.Budget - (route.Count + list.Count) > 0)
			{
				if (ExpReach(walkData, bpr, doors, vector3, vector, effDist) >= 0f)
				{
					Vector2 vector4 = ExpMaxCoverPoint(inp, captured, vector3, vector, r2, effDist, out var reach);
					num3 += ExpCommitAt(inp, captured, list, vector4, placeZ, r2, isBridge: false, reach, " · SPARE harvest");
					vector3 = vector4;
					flag3 = true;
					break;
				}
				if (!ExpStepToward(walkData, bpr, doors, vector3, vector, stepDist, out var step))
				{
					flag2 = true;
					break;
				}
				float num14 = ExpFullPath(walkData, bpr, doors, vector3, vector);
				int num15 = Math.Max(1, (int)Math.Ceiling(num14 / effDist));
				Vector2 vector5 = step;
				double num16 = ExpCoverGain(inp, captured, step, r2, out var count2);
				float num17 = ExpReach(walkData, bpr, doors, vector3, step, effDist);
				for (int l = 0; l < count; l++)
				{
					if (captured[l])
					{
						continue;
					}
					float num18 = Vector2.Distance(vector3, tPos[l]);
					if (num18 - effRadius > effDist)
					{
						continue;
					}
					float num19 = ((num18 > 1f) ? Math.Min(1f, effRadius / num18) : 1f);
					for (float num20 = 0f; num20 <= num19 + 0.001f; num20 += 0.1f)
					{
						Vector2 vector6 = Vector2.Lerp(tPos[l], vector3, num20);
						if (!ExpIsWalkable(walkData, bpr, doors, vector6))
						{
							continue;
						}
						float num21 = ExpReach(walkData, bpr, doors, vector3, vector6, effDist);
						if (num21 < 0f)
						{
							continue;
						}
						double num22 = ExpCoverGain(inp, captured, vector6, r2, out count2);
						if (num22 > num16)
						{
							float num23 = ExpFullPath(walkData, bpr, doors, vector6, vector);
							if (num23 >= 0f && 1 + (int)Math.Ceiling(num23 / effDist) <= num15)
							{
								vector5 = vector6;
								num16 = num22;
								num17 = num21;
							}
						}
						break;
					}
				}
				if (num17 < 0f)
				{
					flag2 = true;
					break;
				}
				bool flag4 = num16 > 0.0;
				float placeZ2 = z;
				for (int m = 0; m < count; m++)
				{
					if (!captured[m] && ExpDistSq(vector5, tPos[m]) <= 4f)
					{
						placeZ2 = tWorld[m].Z;
						break;
					}
				}
				num3 += ExpCommitAt(inp, captured, list, vector5, placeZ2, r2, isBridge: true, num17, flag4 ? " · SPARE bridge→cluster (+grabs)" : " · SPARE bridge→cluster");
				vector3 = vector5;
			}
			if (!flag3)
			{
				flag2 = true;
			}
			if (!flag2 && !flag)
			{
				Vector2 grid = route[num8 + 1].Grid;
				while (ExpReach(walkData, bpr, doors, vector3, grid, effDist) < 0f && inp.Budget - (route.Count + list.Count) > 0)
				{
					if (!ExpStepToward(walkData, bpr, doors, vector3, grid, stepDist, out var step2))
					{
						flag2 = true;
						break;
					}
					float num24 = ExpReach(walkData, bpr, doors, vector3, step2, effDist);
					if (num24 < 0f)
					{
						flag2 = true;
						break;
					}
					float placeZ3 = z;
					for (int n = 0; n < count; n++)
					{
						if (!captured[n] && ExpDistSq(step2, tPos[n]) <= 4f)
						{
							placeZ3 = tWorld[n].Z;
							break;
						}
					}
					num3 += ExpCommitAt(inp, captured, list, step2, placeZ3, r2, isBridge: true, num24, " · SPARE reconnect");
					vector3 = step2;
				}
				if (!flag2 && ExpReach(walkData, bpr, doors, vector3, grid, effDist) < 0f)
				{
					flag2 = true;
				}
			}
			if (flag2)
			{
				Array.Copy(sourceArray, captured, captured.Length);
				num3 = num13;
				ExpLog(inp, "  detour can't complete/reconnect within budget — skip, STOP");
				break;
			}
			if (list.Count > 0)
			{
				route.InsertRange(num8 + 1, list);
			}
		}
		return num3;
	}

	private static int ExpBestDetourEdge(ExpRouteInputs inp, List<ExpRoutePoint> route, Vector2 cand, float effDist, int minEdge, out float outPath, out float reconnectPath, out int totalHops)
	{
		byte[] walkData = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		outPath = -1f;
		reconnectPath = 0f;
		totalHops = 0;
		if (route.Count == 0)
		{
			return -1;
		}
		int[] array = new int[5];
		float[] array2 = new float[5];
		for (int i = 0; i < 5; i++)
		{
			array[i] = -1;
			array2[i] = float.MaxValue;
		}
		for (int j = minEdge; j < route.Count; j++)
		{
			float num = Vector2.Distance(route[j].Grid, cand);
			for (int k = 0; k < 5; k++)
			{
				if (num < array2[k])
				{
					for (int num2 = 4; num2 > k; num2--)
					{
						array2[num2] = array2[num2 - 1];
						array[num2] = array[num2 - 1];
					}
					array2[k] = num;
					array[k] = j;
					break;
				}
			}
		}
		int num3 = -1;
		int num4 = int.MaxValue;
		float num5 = -1f;
		float num6 = 0f;
		for (int l = 0; l < 5; l++)
		{
			int num7 = array[l];
			if (num7 < 0)
			{
				continue;
			}
			float num8 = ExpFullPath(walkData, bpr, doors, route[num7].Grid, cand);
			if (num8 < 0f)
			{
				continue;
			}
			int num9 = Math.Max(1, (int)Math.Ceiling(num8 / effDist));
			float num10 = 0f;
			int num11 = 0;
			if (num7 != route.Count - 1)
			{
				num10 = ExpFullPath(walkData, bpr, doors, cand, route[num7 + 1].Grid);
				if (num10 < 0f)
				{
					continue;
				}
				num11 = Math.Max(0, (int)Math.Ceiling(num10 / effDist) - 1);
			}
			int num12 = num9 + num11;
			if (num12 < num4)
			{
				num4 = num12;
				num3 = num7;
				num5 = num8;
				num6 = num10;
			}
		}
		if (num3 < 0)
		{
			return -1;
		}
		outPath = num5;
		reconnectPath = num6;
		totalHops = Math.Max(1, num4);
		return num3;
	}

	private static ExpRouteResult ComputeRouteSpine(ExpRouteInputs inp)
	{
		ExpRouteResult expRouteResult = new ExpRouteResult
		{
			HaveStart = inp.HasDetonator,
			Targets = inp.TPos.Count
		};
		int count = inp.TPos.Count;
		if (inp.Budget <= 0 || !inp.HasDetonator || count == 0)
		{
			expRouteResult.Log = inp.Log;
			return expRouteResult;
		}
		float effDist = inp.EffDist;
		float effRadius = inp.EffRadius;
		float num = effRadius * effRadius;
		Vector2 detonatorPos = inp.DetonatorPos;
		byte[] walkData = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		List<int> list = new List<int>();
		for (int i = 0; i < count; i++)
		{
			if (inp.TPrimary[i])
			{
				list.Add(i);
			}
		}
		ExpLog(inp, $"=== SPINE PLAN (new) === budget={inp.Budget} effDist={effDist:F0} effRadius={effRadius:F0} anchors={list.Count} markers={count - list.Count} det=({detonatorPos.X:F0},{detonatorPos.Y:F0})");
		if (list.Count == 0)
		{
			ExpLog(inp, "  no valuable anchors (monolith/relic) — nothing to route");
			expRouteResult.Log = inp.Log;
			return expRouteResult;
		}
		List<Vector2> list2 = new List<Vector2>(list.Count);
		foreach (int item in list)
		{
			list2.Add(inp.TPos[item]);
		}
		List<Vector2> list3 = ExpTourOrder(inp, list2, out List<int> orderIdx, out float[] ddet, out float[,] dmat);
		List<int> list4 = ExpChainReorder(inp, list, orderIdx, ddet, dmat);
		if (list4 != null)
		{
			list3.Clear();
			foreach (int item2 in list4)
			{
				list3.Add(list2[item2]);
			}
		}
		for (int num2 = list.Count - 1; num2 >= 0; num2--)
		{
			if (inp.TSentinel[list[num2]])
			{
				Vector2 vector = inp.TPos[list[num2]];
				if (list3.Count <= 0 || !(list3[0] == vector))
				{
					list3.Remove(vector);
					list3.Insert(0, vector);
					ExpLog(inp, $"  [sentinel] pinned buff anchor ({vector.X:F0},{vector.Y:F0}) FIRST — detonate ASAP for drone uptime");
				}
			}
		}
		ExpBuildSpinePolyline(inp, list3, out List<Vector2> pts, out List<float> zs, out List<int> anchorIdx);
		expRouteResult.SpinePts = pts;
		expRouteResult.SpineZs = zs;
		expRouteResult.SpineAnchorIdx = anchorIdx;
		float num3 = 0f;
		for (int j = 1; j < pts.Count; j++)
		{
			num3 += Vector2.Distance(pts[j - 1], pts[j]);
		}
		ExpLog(inp, $"--- ROUTER polyline === {pts.Count} cells, {list3.Count} segments, total≈{num3:F0} grid ---");
		ExpLog(inp, "--- SPINE order (det → anchors) ---");
		Vector2 vector2 = detonatorPos;
		float num4 = 0f;
		int num5 = 0;
		for (int k = 0; k < list3.Count; k++)
		{
			Vector2 vector3 = list3[k];
			double value = 0.0;
			foreach (int item3 in list)
			{
				if (inp.TPos[item3] == vector3)
				{
					value = inp.TW[item3];
					break;
				}
			}
			float num6 = ExpFullPath(walkData, bpr, doors, vector2, vector3);
			if (num6 < 0f)
			{
				num6 = Vector2.Distance(vector2, vector3);
			}
			int num7 = Math.Max(1, (int)Math.Ceiling(num6 / effDist));
			num4 += num6;
			num5 += num7;
			ExpLog(inp, $"  #{k + 1} {value,7:F0} ex  ({vector3.X:F0},{vector3.Y:F0})  hop={num6:F0} (~{num7} charge{((num7 == 1) ? string.Empty : "s")})  cumCharges≈{num5}");
			vector2 = vector3;
		}
		int num8 = (int)Math.Ceiling(num4 / effDist);
		ExpLog(inp, $"  spine total path≈{num4:F0}, charges≈{num8} (per-hop ceil sum {num5}, over-counts) / budget {inp.Budget}" + ((num8 > inp.Budget) ? "  ⚠ over budget — far/cheap anchors should be dropped (pruning = next brick)" : string.Empty));
		bool[] array = new bool[count];
		List<ExpRoutePoint> list5 = ExpPlaceAlongSpine(inp, pts, zs, anchorIdx, list3, num, array, out var weight);
		int num9 = 0;
		foreach (int item4 in list)
		{
			if (array[item4])
			{
				num9++;
			}
		}
		ExpLog(inp, $"--- LAID (spine) === {list5.Count} charges, anchors covered {num9}/{list.Count} ---");
		foreach (int item5 in list)
		{
			if (!array[item5])
			{
				ExpLog(inp, $"  MISSED anchor {inp.TW[item5]:F0} ex ({inp.TPos[item5].X:F0},{inp.TPos[item5].Y:F0}) — out of budget or unreachable");
			}
		}
		weight += ExpSpareOptimize(inp, list5, array, num);
		int num10 = 0;
		bool[] array2 = new bool[count];
		foreach (ExpRoutePoint item6 in list5)
		{
			List<int> fired = ExpTriggeredProps(inp, item6.Grid, num);
			for (int l = 0; l < count; l++)
			{
				if (!array2[l] && (ExpDistSq(item6.Grid, inp.TPos[l]) <= num || ExpPropCovers(inp, fired, inp.TPos[l])))
				{
					array2[l] = true;
					num10++;
				}
			}
		}
		expRouteResult.Route = list5;
		expRouteResult.Weight = weight;
		expRouteResult.Covered = num10;
		int value2 = inp.Budget - list5.Count;
		expRouteResult.Phase = $"spine: anchors {num9}/{list.Count}, {list5.Count} charges, {value2} spare";
		ExpLog(inp, $"=== FINAL (spine) === {list5.Count} charges, weight={weight:F0}, covered={num10}/{count}, spare={value2} left unplaced");
		for (int m = 0; m < list5.Count; m++)
		{
			ExpLog(inp, $"  #{m + 1} ({list5[m].Grid.X:F0},{list5[m].Grid.Y:F0}) {list5[m].Marginal:F0} ex · {list5[m].Captured} tgt · {list5[m].Dbg}");
		}
		if (inp.Log != null)
		{
			Vector2 value3 = ((list5.Count > 0) ? list5[list5.Count - 1].Grid : detonatorPos);
			int num11 = 0;
			for (int n = 0; n < count; n++)
			{
				if (!inp.TPrimary[n] && !array[n])
				{
					num11++;
				}
			}
			ExpLog(inp, $"--- SECONDARY targets ({count - list.Count} markers, {num11} uncaptured) — pos · weight · state · dDet · dEnd ---");
			for (int num12 = 0; num12 < count; num12++)
			{
				if (!inp.TPrimary[num12])
				{
					float value4 = Vector2.Distance(detonatorPos, inp.TPos[num12]);
					float value5 = Vector2.Distance(value3, inp.TPos[num12]);
					ExpLog(inp, $"  ({inp.TPos[num12].X:F0},{inp.TPos[num12].Y:F0}) {inp.TW[num12]:F0} ex · {(array[num12] ? "GRABBED" : "missed ")} · dDet {value4:F0} · dEnd {value5:F0}");
				}
			}
		}
		expRouteResult.Log = inp.Log;
		return expRouteResult;
	}

	private static List<Vector2> ExpTourOrder(ExpRouteInputs inp, List<Vector2> stops, out List<int> orderIdx, out float[] ddet, out float[,] dmat)
	{
		byte[] data = inp.WalkData;
		int bpr = inp.Bpr;
		HashSet<(int, int)> doors = inp.Doors;
		int m = stops.Count;
		orderIdx = new List<int>(m);
		for (int i = 0; i < m; i++)
		{
			orderIdx.Add(i);
		}
		ddet = new float[m];
		dmat = new float[m, m];
		if (m <= 2)
		{
			for (int j = 0; j < m; j++)
			{
				ddet[j] = ExpTourDist(inp, inp.DetonatorPos, stops[j]);
				for (int k = j + 1; k < m; k++)
				{
					float num = ExpTourDist(inp, stops[j], stops[k]);
					dmat[j, k] = num;
					dmat[k, j] = num;
				}
			}
			return new List<Vector2>(stops);
		}
		float[,] dmatL = dmat;
		float[] ddetL = ddet;
		Parallel.For(0, m, (int num15) =>
		{
			ddetL[num15] = Dist(inp.DetonatorPos, stops[num15]);
			for (int l = num15 + 1; l < m; l++)
			{
				float num16 = Dist(stops[num15], stops[l]);
				dmatL[num15, l] = num16;
				dmatL[l, num15] = num16;
			}
		});
		bool[] array = new bool[m];
		List<int> list = new List<int>(m);
		int num2 = -1;
		for (int num3 = 0; num3 < m; num3++)
		{
			int num4 = -1;
			float num5 = float.MaxValue;
			for (int num6 = 0; num6 < m; num6++)
			{
				if (!array[num6])
				{
					float num7 = ((num2 < 0) ? ddet[num6] : dmat[num2, num6]);
					if (num7 < num5)
					{
						num5 = num7;
						num4 = num6;
					}
				}
			}
			if (num4 < 0)
			{
				break;
			}
			array[num4] = true;
			list.Add(num4);
			num2 = num4;
		}
		bool flag = true;
		int num8 = 0;
		while (flag && num8++ < 60)
		{
			flag = false;
			for (int num9 = 0; num9 < list.Count - 1; num9++)
			{
				for (int num10 = num9 + 1; num10 < list.Count; num10++)
				{
					float num11 = ((num9 == 0) ? ddet[list[num9]] : dmat[list[num9 - 1], list[num9]]);
					float num12 = ((num9 == 0) ? ddet[list[num10]] : dmat[list[num9 - 1], list[num10]]);
					bool flag2 = num10 + 1 < list.Count;
					float num13 = (flag2 ? dmat[list[num10], list[num10 + 1]] : 0f);
					float num14 = (flag2 ? dmat[list[num9], list[num10 + 1]] : 0f);
					if (num12 + num14 + 0.001f < num11 + num13)
					{
						list.Reverse(num9, num10 - num9 + 1);
						flag = true;
					}
				}
			}
		}
		orderIdx = list;
		List<Vector2> list2 = new List<Vector2>(m);
		foreach (int item in list)
		{
			list2.Add(stops[item]);
		}
		return list2;
		float Dist(Vector2 a, Vector2 b)
		{
			float num15 = ExpFullPath(data, bpr, doors, a, b);
			if (!(num15 < 0f))
			{
				return num15;
			}
			return Vector2.Distance(a, b) * 4f;
		}
	}

	private static float ExpTourDist(ExpRouteInputs inp, Vector2 a, Vector2 b)
	{
		float num = ExpFullPath(inp.WalkData, inp.Bpr, inp.Doors, a, b);
		if (!(num < 0f))
		{
			return num;
		}
		return Vector2.Distance(a, b) * 4f;
	}

	private static List<int>? ExpChainReorder(ExpRouteInputs inp, List<int> anchors, List<int> geo, float[] ddet, float[,] dmat)
	{
		if (!inp.ChainOrder || inp.ChainBaseEx <= 0f || geo.Count < 2)
		{
			return null;
		}
		bool flag = false;
		foreach (int item3 in geo)
		{
			if (inp.TUplift[anchors[item3]] > 0.0)
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return null;
		}
		float effDist = Math.Max(1f, inp.EffDist);
		List<int> list = new List<int>(geo);
		list.Reverse();
		List<int> list2 = Climb(geo);
		double num = J(list2);
		List<int> list3 = Climb(list);
		double num2 = J(list3);
		if (num2 > num)
		{
			list2 = list3;
			num = num2;
		}
		double num3 = J(geo);
		(double, int, int) tuple = Score(geo);
		(double, int, int) tuple2 = Score(list2);
		int num4 = (int)Math.Ceiling(Walk(geo) / effDist);
		int num5 = (int)Math.Ceiling(Walk(list2) / effDist);
		ExpLog(inp, $"--- ORDER (chain-aware) --- budget {inp.Budget} chg" + ((num4 > inp.Budget) ? $", the full tour needs {num4} ⇒ orders are scored on the part that fits" : string.Empty));
		ExpLog(inp, $"  geometric: {tuple.Item1:F0} ex over {tuple.Item2} chg reaching {tuple.Item3}/{geo.Count} anchors ⇒ J={num3:F0}  |  best: {tuple2.Item1:F0} ex over {tuple2.Item2} chg reaching {tuple2.Item3}/{geo.Count} ⇒ J={num:F0}" + ((num5 != num4) ? $"  (full tours {num4} vs {num5} chg)" : string.Empty));
		if (!(num > num3 + 1E-06))
		{
			ExpLog(inp, "  keeping the geometric order (no order propagates more than it costs)");
			return null;
		}
		ExpLog(inp, $"  REORDERED: +{tuple2.Item1 - tuple.Item1:F0} ex for {tuple2.Item2 - tuple.Item2:+0;-0;0} charge(s) @ {8.0:F0} ex" + ((tuple2.Item3 != tuple.Item3) ? $", reaching {tuple2.Item3} anchors instead of {tuple.Item3}" : string.Empty));
		return list2;
		List<int> Climb(List<int> start)
		{
			List<int> list4 = new List<int>(start);
			double num6 = J(list4);
			bool flag2 = true;
			int num7 = 0;
			while (flag2 && num7++ < 40)
			{
				flag2 = false;
				for (int i = 0; i < list4.Count - 1; i++)
				{
					if (flag2)
					{
						break;
					}
					for (int j = i + 1; j < list4.Count; j++)
					{
						if (flag2)
						{
							break;
						}
						list4.Reverse(i, j - i + 1);
						double num8 = J(list4);
						if (num8 > num6 + 1E-06)
						{
							num6 = num8;
							flag2 = true;
						}
						else
						{
							list4.Reverse(i, j - i + 1);
						}
					}
				}
				for (int k = 0; k < list4.Count; k++)
				{
					if (flag2)
					{
						break;
					}
					int item = list4[k];
					list4.RemoveAt(k);
					for (int l = 0; l <= list4.Count; l++)
					{
						if (flag2)
						{
							break;
						}
						list4.Insert(l, item);
						double num9 = J(list4);
						if (num9 > num6 + 1E-06)
						{
							num6 = num9;
							flag2 = true;
						}
						else
						{
							list4.RemoveAt(l);
						}
					}
					if (!flag2)
					{
						list4.Insert(k, item);
					}
				}
			}
			return list4;
		}
		double J(List<int> ord)
		{
			(double, int, int) tuple3 = Score(ord);
			return tuple3.Item1 - 8.0 * (double)tuple3.Item2;
		}
		(double Value, int Charges, int Reached) Score(List<int> ord)
		{
			double num6 = 0.0;
			double num7 = 0.0;
			double num8 = 0.0;
			ulong num9 = 0uL;
			float num10 = 0f;
			int item = 0;
			int item2 = 0;
			for (int i = 0; i < ord.Count; i++)
			{
				num10 += ((i == 0) ? ddet[ord[0]] : dmat[ord[i - 1], ord[i]]);
				int num11 = Math.Max(1, (int)Math.Ceiling(num10 / effDist));
				if (num11 > inp.Budget)
				{
					break;
				}
				item = num11;
				item2 = i + 1;
				int index = anchors[ord[i]];
				double num12 = inp.TUplift[index];
				int num13 = inp.TRuneId[index];
				if (num12 > 0.0 && num13 >= 0 && num13 < 64)
				{
					ulong num14 = (ulong)(1L << num13);
					if ((num9 & num14) != 0L)
					{
						num12 = 0.0;
					}
					else
					{
						num9 |= num14;
					}
				}
				num6 += num12;
				num7 += (double)inp.TWaves[index] * num6;
				num8 += inp.TReward[index];
			}
			return (Value: (double)inp.ChainBaseEx * num7 + num8, Charges: item, Reached: item2);
		}
		float Walk(List<int> ord)
		{
			float num6 = ddet[ord[0]];
			for (int i = 1; i < ord.Count; i++)
			{
				num6 += dmat[ord[i - 1], ord[i]];
			}
			return num6;
		}
	}

	private void DrawExpeditionRouteLargeMap()
	{
		if (expRoute.Count == 0)
		{
			return;
		}
		if (Settings.SyncLargeMapCalibrationFromRadar)
		{
			SyncCalibrationFromRadar();
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		LargeMapUiElement largeMap = gameUi.LargeMap;
		if (largeMap == null || !largeMap.IsVisible || gameUi.WorldMapPanel.IsVisible || !GetTrackingPosAndHeight(out var trackingPos, out var trackingHeight))
		{
			return;
		}
		StdTuple2D<double> baseResolution = UiElementBaseFuncs.BaseResolution;
		double num = Math.Sqrt(baseResolution.X * baseResolution.X + baseResolution.Y * baseResolution.Y) * (double)largeMap.Size.Y / baseResolution.Y;
		if (num <= 0.0)
		{
			return;
		}
		float num2 = Settings.MapValueScaleMultiplier * largeMap.Zoom * 0.187812f;
		if (num2 <= 0f)
		{
			return;
		}
		float num3 = 240f / num2;
		float cos = (float)(num * Math.Cos(0.6754424205218056) / (double)num3);
		float sin = (float)(num * Math.Sin(0.6754424205218056) / (double)num3);
		Vector2 center = largeMap.Center + largeMap.Shift + largeMap.DefaultShift;
		center.X += 0.6f + Settings.MapValueXOffset;
		center.Y += 0.3f + Settings.MapValueYOffset;
		float[][] heights = Core.States.InGameStateObject.CurrentAreaInstance?.GridHeightData;
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		int num4 = ExpNextIndex();
		Vector2 vector = Project(expDetonatorPos, GroundHeight(expDetonatorPos.X, expDetonatorPos.Y, expDetonatorTerrainHeight));
		foregroundDrawList.AddCircleFilled(vector, 4f, uint.MaxValue);
		if (Settings.ShowExpeditionSpine && expSpinePts.Count >= 2)
		{
			Vector2 p = Project(expSpinePts[0], GroundHeight(expSpinePts[0].X, expSpinePts[0].Y, trackingHeight));
			for (int i = 1; i < expSpinePts.Count; i++)
			{
				Vector2 pt = expSpinePts[i];
				Vector2 vector2 = Project(pt, GroundHeight(pt.X, pt.Y, trackingHeight));
				foregroundDrawList.AddLine(p, vector2, 3439315968u, 2f);
				p = vector2;
			}
		}
		float num5 = ExpEffectiveBlastRadius(applySafety: false);
		for (int j = 0; j < expRoute.Count; j++)
		{
			Vector2 grid = expRoute[j].Grid;
			Vector2 p2 = default;
			for (int k = 0; k <= 24; k++)
			{
				double num6 = Math.PI * 2.0 * (double)k / 24.0;
				float rx = grid.X + num5 * (float)Math.Cos(num6);
				float ry = grid.Y + num5 * (float)Math.Sin(num6);
				Vector2 vector3 = Project(new Vector2(rx, ry), GroundHeight(rx, ry, trackingHeight));
				if (k > 0)
				{
					foregroundDrawList.AddLine(p2, vector3, 855693311u, 1f);
				}
				p2 = vector3;
			}
		}
		for (int l = 0; l < expRoute.Count; l++)
		{
			ExpRoutePoint expRoutePoint = expRoute[l];
			Vector2 vector4 = Project(expRoutePoint.Grid, GroundHeight(expRoutePoint.Grid.X, expRoutePoint.Grid.Y, trackingHeight));
			bool flag = l < num4;
			bool flag2 = l == num4;
			uint col = (flag ? 1435011208u : 4278245375u);
			uint col2;
			if (flag)
			{
				col2 = 4287137928u;
			}
			else
			{
				col2 = (flag2 ? 4278255360u : 4281348351u);
			}
			foregroundDrawList.AddLine(vector, vector4, col, 2f);
			foregroundDrawList.AddCircleFilled(vector4, flag2 ? 8f : 6f, col2);
			string text = (l + 1).ToString();
			Vector2 vector5 = ImGui.CalcTextSize(text);
			foregroundDrawList.AddText(vector4 - vector5 * 0.5f + new Vector2(1f, 1f), 4278190080u, text);
			foregroundDrawList.AddText(vector4 - vector5 * 0.5f, uint.MaxValue, text);
			vector = vector4;
		}
		float GroundHeight(float gx, float gy, float fallback)
		{
			if (heights != null)
			{
				int ix = (int)(gx + 0.5f);
				int iy = (int)(gy + 0.5f);
				if (iy >= 0 && iy < heights.Length && heights[iy] != null && ix >= 0 && ix < heights[iy].Length)
				{
					return heights[iy][ix];
				}
			}
			return fallback;
		}
		Vector2 Project(Vector2 vector7, float num8)
		{
			Vector2 vector6 = vector7 - trackingPos;
			float num7 = (num8 - trackingHeight) / 10.86957f;
			return center + new Vector2((vector6.X - vector6.Y) * cos, (num7 - (vector6.X + vector6.Y)) * sin);
		}
	}

	private void DrawExpeditionPropsLargeMap()
	{
		if (expProps.Count == 0)
		{
			return;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		LargeMapUiElement largeMap = gameUi.LargeMap;
		if (largeMap == null || !largeMap.IsVisible || gameUi.WorldMapPanel.IsVisible)
		{
			return;
		}
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (!GetTrackingPosAndHeight(out var trackingPos, out var trackingHeight))
		{
			return;
		}
		StdTuple2D<double> baseResolution = UiElementBaseFuncs.BaseResolution;
		double num = Math.Sqrt(baseResolution.X * baseResolution.X + baseResolution.Y * baseResolution.Y) * (double)largeMap.Size.Y / baseResolution.Y;
		if (num <= 0.0)
		{
			return;
		}
		float num2 = Settings.MapValueScaleMultiplier * largeMap.Zoom * 0.187812f;
		if (num2 <= 0f)
		{
			return;
		}
		float num3 = 240f / num2;
		float cos = (float)(num * Math.Cos(0.6754424205218056) / (double)num3);
		float sin = (float)(num * Math.Sin(0.6754424205218056) / (double)num3);
		Vector2 center = largeMap.Center + largeMap.Shift + largeMap.DefaultShift;
		center.X += 0.6f + Settings.MapValueXOffset;
		center.Y += 0.3f + Settings.MapValueYOffset;
		float[][] heights = currentAreaInstance.GridHeightData;
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		foreach (var expProp in expProps)
		{
			Vector2[] array = new Vector2[28];
			for (int i = 0; i < 28; i++)
			{
				double num4 = Math.PI * 2.0 * (double)i / 28.0;
				array[i] = Project(new Vector2(expProp.Pos.X + (float)((double)expProp.Radius * Math.Cos(num4)), expProp.Pos.Y + (float)((double)expProp.Radius * Math.Sin(num4))));
			}
			for (int j = 0; j < 28; j++)
			{
				foregroundDrawList.AddLine(array[j], array[(j + 1) % 28], 4282163455u, 1.5f);
			}
			Vector2 center2 = Project(expProp.Pos);
			foregroundDrawList.AddCircleFilled(center2, 4f, 4278190080u);
			foregroundDrawList.AddCircleFilled(center2, 3f, 4282163455u);
		}
		float HeightAt(float x, float y)
		{
			int num5 = (int)Math.Round(x);
			int num6 = (int)Math.Round(y);
			if (heights != null && num6 >= 0 && num6 < heights.Length && heights[num6] != null && num5 >= 0 && num5 < heights[num6].Length)
			{
				return heights[num6][num5];
			}
			return trackingHeight;
		}
		Vector2 Project(Vector2 g)
		{
			float num5 = (HeightAt(g.X, g.Y) - trackingHeight) / 10.86957f;
			float num6 = g.X - trackingPos.X;
			float num7 = g.Y - trackingPos.Y;
			return center + new Vector2((num6 - num7) * cos, (num5 - (num6 + num7)) * sin);
		}
	}

	private void DrawExpeditionGatesLargeMap()
	{
		if (expGates.Count == 0)
		{
			return;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		LargeMapUiElement largeMap = gameUi.LargeMap;
		if (largeMap == null || !largeMap.IsVisible || gameUi.WorldMapPanel.IsVisible)
		{
			return;
		}
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (!GetTrackingPosAndHeight(out var trackingPos, out var trackingHeight))
		{
			return;
		}
		StdTuple2D<double> baseResolution = UiElementBaseFuncs.BaseResolution;
		double num = Math.Sqrt(baseResolution.X * baseResolution.X + baseResolution.Y * baseResolution.Y) * (double)largeMap.Size.Y / baseResolution.Y;
		if (num <= 0.0)
		{
			return;
		}
		float num2 = Settings.MapValueScaleMultiplier * largeMap.Zoom * 0.187812f;
		if (num2 <= 0f)
		{
			return;
		}
		float num3 = 240f / num2;
		float cos = (float)(num * Math.Cos(0.6754424205218056) / (double)num3);
		float sin = (float)(num * Math.Sin(0.6754424205218056) / (double)num3);
		Vector2 center = largeMap.Center + largeMap.Shift + largeMap.DefaultShift;
		center.X += 0.6f + Settings.MapValueXOffset;
		center.Y += 0.3f + Settings.MapValueYOffset;
		float[][] heights = currentAreaInstance.GridHeightData;
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		float num4 = Math.Max(1f, 0.5f * (float)Math.Sqrt(cos * cos + sin * sin));
		foreach (ExpGate expGate in expGates)
		{
			if (expGate.Blocked && expGate.Footprint != null)
			{
				foreach (var item3 in expGate.Footprint)
				{
					int item = item3.Item1;
					int item2 = item3.Item2;
					Vector2 vector = Project(item, item2);
					foregroundDrawList.AddRectFilled(vector - new Vector2(num4, num4), vector + new Vector2(num4, num4), 1429221631u);
				}
			}
			Vector2 center2 = Project((int)expGate.Grid.X, (int)expGate.Grid.Y);
			uint col = (expGate.Blocked ? 4281348351u : 4281401136u);
			foregroundDrawList.AddCircle(center2, 5f, 4278190080u, 16, 3f);
			foregroundDrawList.AddCircle(center2, 5f, col, 16, 2f);
		}
		float HeightAt(int x, int y)
		{
			if (heights != null && y >= 0 && y < heights.Length && heights[y] != null && x >= 0 && x < heights[y].Length)
			{
				return heights[y][x];
			}
			return trackingHeight;
		}
		Vector2 Project(int gx, int gy)
		{
			float num5 = (HeightAt(gx, gy) - trackingHeight) / 10.86957f;
			float num6 = (float)gx - trackingPos.X;
			float num7 = (float)gy - trackingPos.Y;
			return center + new Vector2((num6 - num7) * cos, (num5 - (num6 + num7)) * sin);
		}
	}

	private List<(Vector2 Pos, float Z, double Weight, bool Primary, ExpKind Kind, string Info)> ExpCollectWeightedTargets()
	{
		List<(Vector2, float, double, bool, ExpKind, string)> list = new List<(Vector2, float, double, bool, ExpKind, string)>();
		RunecraftHelperSettings settings = Settings;
		float baseline = ExpMarkerBaselineZ();
		foreach (ExpCachedTarget value in expTargetCache.Values)
		{
			ExpCachedTarget t = value;
			double num = 0.0;
			bool item = false;
			if (t.Kind == ExpKind.Monolith)
			{
				if (t.Value > 0.0)
				{
					num = t.Value;
					item = t.Value >= (double)settings.ExpMonolithMinEx || (settings.ExpMonolithMinSockets > 0 && t.Sockets >= settings.ExpMonolithMinSockets);
				}
			}
			else if (t.Kind == ExpKind.Marker)
			{
				num = ExpMarkerTierWeight(ExpMarkerPoleOffset(in t), baseline, out string _);
			}
			else if (t.Kind == ExpKind.Remnant)
			{
				double num2 = ExpRelicNetWeight(t.Info);
				if (num2 > 0.0)
				{
					num = num2;
					item = true;
				}
			}
			if (!(num <= 0.0))
			{
				list.Add((t.Pos, t.World.Z, num, item, t.Kind, t.Info));
			}
		}
		return list;
	}

	private static uint ExpHeatColor(double t, bool cool)
	{
		t = Math.Clamp(t, 0.0, 1.0);
		byte b = (byte)(40.0 + 150.0 * t);
		if (cool)
		{
			byte b2 = (byte)(255.0 * t);
			return (uint)((b << 24) | 0xFF0000 | b2);
		}
		byte b3;
		byte b4;
		if (t < 0.5)
		{
			b3 = (byte)(255.0 * (t / 0.5));
			b4 = byte.MaxValue;
		}
		else
		{
			b3 = byte.MaxValue;
			b4 = (byte)(255.0 * (1.0 - (t - 0.5) / 0.5));
		}
		return (uint)((b << 24) | (b4 << 8) | b3);
	}

	private bool ExpRebuildHeatLayer(ExpHeatLayer layer, List<(Vector2 Pos, float Z, double Weight, bool Primary, ExpKind Kind, string Info)> targets, float sigma)
	{
		double num = (float)targets.Count + sigma;
		foreach (var target in targets)
		{
			num += target.Weight + (double)target.Pos.X + (double)target.Pos.Y;
		}
		string text = num.ToString("F1");
		if (text == layer.Sig && layer.Grid != null)
		{
			return layer.Nx > 0;
		}
		layer.Sig = text;
		if (targets.Count == 0)
		{
			layer.Grid = null;
			layer.Nx = 0;
			return false;
		}
		float num2 = float.MaxValue;
		float num3 = float.MaxValue;
		float num4 = float.MinValue;
		float num5 = float.MinValue;
		foreach (var target2 in targets)
		{
			if (target2.Pos.X < num2)
			{
				num2 = target2.Pos.X;
			}
			if (target2.Pos.X > num4)
			{
				num4 = target2.Pos.X;
			}
			if (target2.Pos.Y < num3)
			{
				num3 = target2.Pos.Y;
			}
			if (target2.Pos.Y > num5)
			{
				num5 = target2.Pos.Y;
			}
		}
		float num6 = sigma * 1.5f;
		num2 -= num6;
		num3 -= num6;
		num4 += num6;
		num5 += num6;
		float num7 = Math.Max(1f, num4 - num2);
		float num8 = Math.Max(1f, num5 - num3);
		float num9 = Math.Max(12f, Math.Max(num7, num8) / 64f);
		int num10 = Math.Min(64, (int)(num7 / num9) + 1);
		int num11 = Math.Min(64, (int)(num8 / num9) + 1);
		if (num10 <= 0 || num11 <= 0)
		{
			layer.Grid = null;
			layer.Nx = 0;
			return false;
		}
		double[] array = new double[num10 * num11];
		double num12 = 1.0 / (2.0 * (double)sigma * (double)sigma);
		double num13 = 0.0;
		for (int i = 0; i < num11; i++)
		{
			float num14 = num3 + ((float)i + 0.5f) * num9;
			for (int j = 0; j < num10; j++)
			{
				float num15 = num2 + ((float)j + 0.5f) * num9;
				double num16 = 0.0;
				foreach (var target3 in targets)
				{
					float num17 = num15 - target3.Pos.X;
					float num18 = num14 - target3.Pos.Y;
					num16 += target3.Weight * Math.Exp((0.0 - ((double)num17 * (double)num17 + (double)num18 * (double)num18)) * num12);
				}
				array[i * num10 + j] = num16;
				if (num16 > num13)
				{
					num13 = num16;
				}
			}
		}
		if (num13 <= 0.0)
		{
			layer.Grid = null;
			layer.Nx = 0;
			return false;
		}
		for (int k = 0; k < array.Length; k++)
		{
			array[k] /= num13;
		}
		layer.Grid = array;
		layer.Nx = num10;
		layer.Ny = num11;
		layer.MinX = num2;
		layer.MinY = num3;
		layer.Step = num9;
		return true;
	}

	private static void ExpDrawHeatLayer(ExpHeatLayer layer, Func<float, float, Vector2> project, bool cool)
	{
		if (layer.Grid == null || layer.Nx <= 0)
		{
			return;
		}
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		int nx = layer.Nx;
		int ny = layer.Ny;
		float step = layer.Step;
		float num = 0.5f * step;
		for (int i = 0; i < ny; i++)
		{
			float num2 = layer.MinY + ((float)i + 0.5f) * step;
			for (int j = 0; j < nx; j++)
			{
				double num3 = layer.Grid[i * nx + j];
				if (!(num3 < 0.06))
				{
					float num4 = layer.MinX + ((float)j + 0.5f) * step;
					Vector2 p = project(num4 - num, num2 - num);
					Vector2 p2 = project(num4 + num, num2 - num);
					Vector2 p3 = project(num4 + num, num2 + num);
					Vector2 p4 = project(num4 - num, num2 + num);
					foregroundDrawList.AddQuadFilled(p, p2, p3, p4, ExpHeatColor(num3, cool));
				}
			}
		}
	}

	private void DrawExpeditionHeatmapLargeMap()
	{
		List<(Vector2, float, double, bool, ExpKind, string)> list = ExpCollectWeightedTargets();
		DumpExpeditionInventory(list);
		bool showExpeditionHeatmap = Settings.ShowExpeditionHeatmap;
		bool showExpeditionHeatmapMarkers = Settings.ShowExpeditionHeatmapMarkers;
		if (!showExpeditionHeatmap && !showExpeditionHeatmapMarkers)
		{
			return;
		}
		float sigma = Math.Max(8f, Settings.ExpHeatmapRadius);
		bool flag = showExpeditionHeatmap && ExpRebuildHeatLayer(expHeatAll, list, sigma);
		bool flag2 = false;
		if (showExpeditionHeatmapMarkers)
		{
			List<(Vector2, float, double, bool, ExpKind, string)> targets = list.FindAll(((Vector2 Pos, float Z, double Weight, bool Primary, ExpKind Kind, string Info) t) => t.Kind != ExpKind.Monolith);
			flag2 = ExpRebuildHeatLayer(expHeatMarkers, targets, sigma);
		}
		if (!flag && !flag2)
		{
			return;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		LargeMapUiElement largeMap = gameUi.LargeMap;
		if (largeMap == null || !largeMap.IsVisible || gameUi.WorldMapPanel.IsVisible)
		{
			return;
		}
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (!GetTrackingPosAndHeight(out var trackingPos, out var trackingHeight))
		{
			return;
		}
		StdTuple2D<double> baseResolution = UiElementBaseFuncs.BaseResolution;
		double num = Math.Sqrt(baseResolution.X * baseResolution.X + baseResolution.Y * baseResolution.Y) * (double)largeMap.Size.Y / baseResolution.Y;
		if (num <= 0.0)
		{
			return;
		}
		float num2 = Settings.MapValueScaleMultiplier * largeMap.Zoom * 0.187812f;
		float cos;
		float sin;
		Vector2 center;
		float[][] heights;
		if (!(num2 <= 0f))
		{
			float num3 = 240f / num2;
			cos = (float)(num * Math.Cos(0.6754424205218056) / (double)num3);
			sin = (float)(num * Math.Sin(0.6754424205218056) / (double)num3);
			center = largeMap.Center + largeMap.Shift + largeMap.DefaultShift;
			center.X += 0.6f + Settings.MapValueXOffset;
			center.Y += 0.3f + Settings.MapValueYOffset;
			heights = currentAreaInstance.GridHeightData;
			if (flag)
			{
				ExpDrawHeatLayer(expHeatAll, Project, cool: false);
			}
			if (flag2)
			{
				ExpDrawHeatLayer(expHeatMarkers, Project, cool: true);
			}
		}
		float HeightAt(int x, int y)
		{
			if (heights != null && y >= 0 && y < heights.Length && heights[y] != null && x >= 0 && x < heights[y].Length)
			{
				return heights[y][x];
			}
			return trackingHeight;
		}
		Vector2 Project(float gx, float gy)
		{
			float num4 = (HeightAt((int)gx, (int)gy) - trackingHeight) / 10.86957f;
			float num5 = gx - trackingPos.X;
			float num6 = gy - trackingPos.Y;
			return center + new Vector2((num5 - num6) * cos, (num4 - (num5 + num6)) * sin);
		}
	}

	private void DumpExpeditionInventory(List<(Vector2 Pos, float Z, double Weight, bool Primary, ExpKind Kind, string Info)> targets)
	{
		Vector2 value = expDetonatorPos;
		List<(Vector2, double)> list = new List<(Vector2, double)>();
		List<(Vector2, double, string)> list2 = new List<(Vector2, double, string)>();
		Dictionary<string, (int, double)> dictionary = new Dictionary<string, (int, double)>(StringComparer.Ordinal);
		foreach (var target in targets)
		{
			if (target.Kind == ExpKind.Monolith)
			{
				list.Add((target.Pos, target.Weight));
			}
			else if (target.Kind == ExpKind.Remnant)
			{
				list2.Add((target.Pos, target.Weight, target.Info));
			}
			else if (target.Kind == ExpKind.Marker)
			{
				dictionary.TryGetValue(target.Info, out var value2);
				dictionary[target.Info] = (value2.Item1 + 1, value2.Item2 + target.Weight);
			}
		}
		list.Sort(((Vector2 Pos, double W) a, (Vector2 Pos, double W) b) => b.W.CompareTo(a.W));
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(59, 3, stringBuilder2);
		handler.AppendLiteral("=== EXPEDITION INVENTORY === detonator=(");
		handler.AppendFormatted(value.X, "F0");
		handler.AppendLiteral(",");
		handler.AppendFormatted(value.Y, "F0");
		handler.AppendLiteral(") weightedTargets=");
		handler.AppendFormatted(targets.Count);
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(31, 1, stringBuilder2);
		handler.AppendLiteral("-- monoliths (");
		handler.AppendFormatted(list.Count);
		handler.AppendLiteral(") sorted by ex --");
		stringBuilder4.AppendLine(ref handler);
		foreach (var item in list)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(21, 4, stringBuilder2);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(item.Item2, 7, "F0");
			handler.AppendLiteral(" ex  (");
			handler.AppendFormatted(item.Item1.X, "F0");
			handler.AppendLiteral(",");
			handler.AppendFormatted(item.Item1.Y, "F0");
			handler.AppendLiteral(")  straight=");
			handler.AppendFormatted(Vector2.Distance(value, item.Item1), "F0");
			stringBuilder5.AppendLine(ref handler);
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(31, 1, stringBuilder2);
		handler.AppendLiteral("-- relics (");
		handler.AppendFormatted(list2.Count);
		handler.AppendLiteral(") net buff weight --");
		stringBuilder6.AppendLine(ref handler);
		foreach (var item2 in list2)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(21, 4, stringBuilder2);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(item2.Item2, 7, "F0");
			handler.AppendLiteral("     (");
			handler.AppendFormatted(item2.Item1.X, "F0");
			handler.AppendLiteral(",");
			handler.AppendFormatted(item2.Item1.Y, "F0");
			handler.AppendLiteral(")  straight=");
			handler.AppendFormatted(Vector2.Distance(value, item2.Item1), "F0");
			stringBuilder7.AppendLine(ref handler);
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(45, 1, stringBuilder2);
		handler.AppendLiteral("-- reward markers grouped by icon (");
		handler.AppendFormatted(dictionary.Count);
		handler.AppendLiteral(" types) --");
		stringBuilder8.AppendLine(ref handler);
		foreach (KeyValuePair<string, (int, double)> item3 in dictionary)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder9 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder2);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(item3.Value.Item2, 7, "F0");
			handler.AppendLiteral(" w  ×");
			handler.AppendFormatted(item3.Value.Item1, -3);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(ExpShortIcon(item3.Key));
			stringBuilder9.AppendLine(ref handler);
		}
		string text = stringBuilder.ToString();
		if (text == expInventorySig)
		{
			return;
		}
		expInventorySig = text;
		try
		{
			File.WriteAllText(Path.Join(DllDirectory, "expedition_inventory.txt"), text);
		}
		catch
		{
		}
	}

	private static string ExpShortIcon(string icon)
	{
		if (string.IsNullOrEmpty(icon))
		{
			return "(none)";
		}
		int num = icon.LastIndexOfAny(new char[2] { '/', '\\' });
		if (num < 0 || num + 1 >= icon.Length)
		{
			return icon;
		}
		return icon.Substring(num + 1);
	}

	private void DrawExpeditionNextPointWorld()
	{
		if (expRoute.Count == 0)
		{
			return;
		}
		WorldData currentWorldInstance = Core.States.InGameStateObject.CurrentWorldInstance;
		if (currentWorldInstance == null)
		{
			return;
		}
		int num = ExpNextIndex();
		if (num < 0 || num >= expRoute.Count)
		{
			return;
		}
		int winW = Core.Process.WindowArea.Width;
		int winH = Core.Process.WindowArea.Height;
		if (winW <= 0 || winH <= 0)
		{
			return;
		}
		float fallbackZ = 0f;
		if (GetTrackingPosAndHeight(out var _, out var trackingHeight))
		{
			fallbackZ = trackingHeight;
		}
		ExpRoutePoint rp = expRoute[num];
		ImDrawListPtr backgroundDrawList = ImGui.GetBackgroundDrawList();
		float num2 = ExpEffectiveBlastRadius(applySafety: false);
		float[][] heights = Core.States.InGameStateObject.CurrentAreaInstance?.GridHeightData;
		float maxSegLen = MathF.Max(winW, winH) * 0.9f;
		bool prevValid = false;
		Vector2 p = default;
		for (int i = 0; i <= 36; i++)
		{
			double num3 = Math.PI * 2.0 * (double)i / 36.0;
			float num4 = rp.Grid.X + num2 * (float)Math.Cos(num3);
			float num5 = rp.Grid.Y + num2 * (float)Math.Sin(num3);
			Vector2 vector = currentWorldInstance.WorldToScreen(new StdTuple3D<float>
			{
				X = num4 * 10.869565f,
				Y = num5 * 10.869565f,
				Z = GroundZ(num4, num5)
			});
			bool curValid = IsPlausibleScreenPoint(vector, winW, winH);
			if (i > 0 && prevValid && curValid && Vector2.Distance(p, vector) <= maxSegLen)
			{
				backgroundDrawList.AddLine(p, vector, 4278245375u, 2f);
			}
			p = vector;
			prevValid = curValid;
		}
		Vector2 center = currentWorldInstance.WorldToScreen(ExpGridToWorld(rp.Grid, GroundZ(rp.Grid.X, rp.Grid.Y)));
		if (IsPlausibleScreenPoint(center, winW, winH))
		{
			float rawMaxDist = ExpEffectivePlacementDistance(applySafety: false);
			float straightFromLast = (expHasLastPlacedPos ? Vector2.Distance(expLastPlacedPos, rp.Grid) : 0f);
			bool overMaxRange = expHasLastPlacedPos && straightFromLast > rawMaxDist;
			uint ringCol = (overMaxRange ? 4280303871u : 4281348351u); // red-orange if over range, cyan-gold otherwise
			backgroundDrawList.AddCircle(center, 16f, 4278190080u, 24, 5f);
			backgroundDrawList.AddCircle(center, 16f, ringCol, 24, 3f);
			backgroundDrawList.AddCircleFilled(center, 4f, uint.MaxValue);
			if (Settings.ExpShow3DChargeLabels)
			{
				string label = (overMaxRange
					? $"#{num + 1} 超出距离({straightFromLast:F0}/{rawMaxDist:F0}格) 请按执行重算"
					: $"#{num + 1}");
				Vector2 tSize = ImGui.CalcTextSize(label);
				Vector2 tPos = new Vector2(center.X - tSize.X * 0.5f, center.Y - 22f - tSize.Y);
				backgroundDrawList.AddRectFilled(tPos - new Vector2(4f, 2f), tPos + tSize + new Vector2(4f, 2f), 3422552064u, 3f);
				backgroundDrawList.AddText(tPos + Vector2.One, 4278190080u, label);
				backgroundDrawList.AddText(tPos, overMaxRange ? 4281348351u : uint.MaxValue, label);
			}
		}
		float GroundZ(float gx, float gy)
		{
			int num6 = (int)(gx + 0.5f);
			int num7 = (int)(gy + 0.5f);
			if (heights != null && num7 >= 0 && num7 < heights.Length && heights[num7] != null && num6 >= 0 && num6 < heights[num7].Length)
			{
				return heights[num7][num6];
			}
			return fallbackZ;
		}
		static bool IsPlausibleScreenPoint(Vector2 pt, int w, int h)
		{
			return float.IsFinite(pt.X) && float.IsFinite(pt.Y)
				&& pt.X >= (float)(-w) && pt.X <= (float)(w * 2)
				&& pt.Y >= (float)(-h) && pt.Y <= (float)(h * 2);
		}
	}

	private void DrawExpeditionTargetProfileSettings()
	{
		RunecraftHelperSettings settings = Settings;
		ImGui.TextDisabled(L("prof.reward_hint", "Weight each reward marker (0 = ignore, blank types default to 1). Monoliths are\nvalued by their real reward price — this profile only weights the markers."));
		ExpActiveTargetProfile();
		WeightProfile profile = ExpProfilePicker("target", settings.ExpTargetProfiles, ref settings.ExpActiveTargetProfile, "Default");
		DrawRewardWeightTable(profile);
	}

	private void DrawRewardWeightTable(WeightProfile profile)
	{
		SortedDictionary<string, int> sortedDictionary = new SortedDictionary<string, int>(StringComparer.Ordinal);
		foreach (ExpCachedTarget value3 in expTargetCache.Values)
		{
			if (value3.Kind == ExpKind.Marker && !string.IsNullOrEmpty(value3.Info))
			{
				sortedDictionary.TryGetValue(value3.Info, out var value);
				sortedDictionary[value3.Info] = value + 1;
			}
		}
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		foreach (string key in sortedDictionary.Keys)
		{
			sortedSet.Add(key);
		}
		foreach (string key2 in profile.Weights.Keys)
		{
			sortedSet.Add(key2);
		}
		foreach (string key3 in ExpDefaultRewardWeights.Keys)
		{
			sortedSet.Add(key3);
		}
		float num = ImGui.GetTextLineHeight() + 4f;
		if (sortedSet.Count == 0)
		{
			ImGui.TextDisabled(L("prof.no_markers", "(no reward markers discovered yet)"));
		}
		else if (ImGui.BeginTable("exprewards", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY, new Vector2(0f, (float)Math.Min(sortedSet.Count + 1, 9) * ImGui.GetFrameHeightWithSpacing())))
		{
			ImGui.TableSetupColumn("奖励", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("权重", ImGuiTableColumnFlags.WidthFixed, 120f);
			ImGui.TableSetupColumn("##rm", ImGuiTableColumnFlags.WidthFixed, 22f);
			ImGui.TableSetupScrollFreeze(0, 1);
			ImGui.TableHeadersRow();
			string text = null;
			foreach (string item in sortedSet)
			{
				ImGui.TableNextRow();
				ImGui.TableSetColumnIndex(0);
				nint rewardIconTexture = GetRewardIconTexture(item);
				if (rewardIconTexture != IntPtr.Zero)
				{
					ImGui.Image(rewardIconTexture, new Vector2(num, num));
					ImGui.SameLine();
				}
				ImGui.AlignTextToFramePadding();
				ImGui.Text(ExpRewardLabel(item));
				int num2 = (sortedDictionary.TryGetValue(item, out var value2) ? value2 : 0);
				if (num2 > 0)
				{
					ImGui.SameLine();
					ImGui.TextColored(new Vector4(0.45f, 0.85f, 0.45f, 1f), $"×{num2}");
				}
				ImGui.TableSetColumnIndex(1);
				float v = ExpEffectiveRewardWeight(item);
				ImGui.SetNextItemWidth(112f);
				if (ImGui.InputFloat("##w_" + item, ref v, 1f, 10f, "%.0f"))
				{
					if (v < 0f)
					{
						v = 0f;
					}
					profile.Weights[item] = v;
				}
				ImGui.TableSetColumnIndex(2);
				if (profile.Weights.ContainsKey(item))
				{
					if (ImGui.SmallButton("×##rm_" + item))
					{
						text = item;
					}
					if (ImGui.IsItemHovered())
					{
						ImGui.SetTooltip("从表格移除");
					}
				}
			}
			ImGui.EndTable();
			if (text != null)
			{
				profile.Weights.Remove(text);
			}
		}
		if (ImGui.BeginCombo("添加奖励类型##tw_Add reward type", "+ add…", ImGuiComboFlags.HeightLarge))
		{
			foreach (KeyValuePair<string, string> expRewardLabel in ExpRewardLabels)
			{
				if (!sortedSet.Contains(expRewardLabel.Key))
				{
					nint rewardIconTexture2 = GetRewardIconTexture(expRewardLabel.Key);
					if (rewardIconTexture2 != IntPtr.Zero)
					{
						ImGui.Image(rewardIconTexture2, new Vector2(num, num));
						ImGui.SameLine();
					}
					if (ImGui.Selectable(expRewardLabel.Value))
					{
						profile.Weights[expRewardLabel.Key] = ExpEffectiveRewardWeight(expRewardLabel.Key);
					}
				}
			}
			ImGui.EndCombo();
		}
		ImGui.SameLine();
		if (ImGui.SmallButton(Loc.Label("prof.reset_values", "reset values", "rh_reset_vals")))
		{
			profile.Weights.Clear();
		}
		ImGui.SameLine();
		if (ImGui.SmallButton(Loc.Label("prof.reload_icons", "reload icons", "rh_reload_icons")))
		{
			expRewardIconCache.Clear();
		}
	}

	private void ExpProfileCombo(string id, List<WeightProfile> profiles, ref string activeName, string label, string defaultName)
	{
		if (profiles.Count == 0)
		{
			profiles.Add(new WeightProfile
			{
				Name = defaultName
			});
		}
		string active = activeName;
		int num = profiles.FindIndex((WeightProfile p) => string.Equals(p.Name, active, StringComparison.Ordinal));
		if (num < 0)
		{
			num = 0;
			activeName = profiles[0].Name;
		}
		ImGui.SetNextItemWidth(200f);
		if (!ImGui.BeginCombo(label + "##" + id, profiles[num].Name))
		{
			return;
		}
		for (int num2 = 0; num2 < profiles.Count; num2++)
		{
			if (ImGui.Selectable(profiles[num2].Name, num2 == num))
			{
				activeName = profiles[num2].Name;
			}
		}
		ImGui.EndCombo();
	}

	private void LoadRelicModNamesIfNeeded()
	{
		if (relicModNamesLoadTried)
		{
			return;
		}
		relicModNamesLoadTried = true;
		try
		{
			string path = Path.Join(DllDirectory, "relic_mods_en.json");
			if (File.Exists(path))
			{
				Dictionary<string, string> dictionary = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path));
				if (dictionary != null)
				{
					relicModNames = new Dictionary<string, string>(dictionary, StringComparer.Ordinal);
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[RunecraftHelper] relic_mods_en.json load failed: " + ex.Message);
		}
	}

	private string RelicModLabel(string mod)
	{
		if (!relicModNames.TryGetValue(mod, out string value) || string.IsNullOrEmpty(value))
		{
			return ExpeditionRelicCatalog.ShortName(mod);
		}
		return value;
	}

	private void DrawExpeditionBuffProfileSettings()
	{
		RunecraftHelperSettings settings = Settings;
		LoadRelicModNamesIfNeeded();
		ImGui.TextDisabled(L("prof.buff_hint", "Weight each relic mod (a plain weight, not ex). A relic becomes a route target when its\nΣ(+ weights) − Σ(− weights) is > 0; otherwise it's ignored. Both columns take positive\nnumbers — the − column is an avoidance penalty. Stored by internal mod id (any language)."));
		Dictionary<string, float> weights = ExpProfilePicker("buff", settings.ExpBuffProfiles, ref settings.ExpActiveBuffProfile, "Default").Weights;
		int num = Math.Max(ExpeditionRelicCatalog.Upsides.Length, ExpeditionRelicCatalog.Downsides.Length);
		if (ImGui.BeginTable("expbuffs", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY, new Vector2(0f, (float)Math.Min(num + 1, 8) * ImGui.GetFrameHeightWithSpacing())))
		{
			ImGui.TableSetupColumn(L("prof.buff_upside", "Upside  (+)"), ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn(L("prof.buff_downside", "Downside  (−)"), ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupScrollFreeze(0, 1);
			ImGui.TableHeadersRow();
			for (int i = 0; i < num; i++)
			{
				ImGui.TableNextRow();
				ImGui.TableSetColumnIndex(0);
				if (i < ExpeditionRelicCatalog.Upsides.Length)
				{
					DrawBuffWeightCell(weights, ExpeditionRelicCatalog.Upsides[i]);
				}
				ImGui.TableSetColumnIndex(1);
				if (i < ExpeditionRelicCatalog.Downsides.Length)
				{
					DrawBuffWeightCell(weights, ExpeditionRelicCatalog.Downsides[i]);
				}
			}
			ImGui.EndTable();
		}
		if (ImGui.SmallButton(Loc.Label("prof.clear_weights", "clear weights", "buff")))
		{
			weights.Clear();
		}
	}

	private void DrawBuffWeightCell(Dictionary<string, float> w, string mod)
	{
		w.TryGetValue(mod, out var value);
		ImGui.SetNextItemWidth(64f);
		if (ImGui.InputFloat("##bw_" + mod, ref value, 0f, 0f, "%.0f"))
		{
			if (value < 0f)
			{
				value = 0f;
			}
			if (value == 0f)
			{
				w.Remove(mod);
			}
			else
			{
				w[mod] = value;
			}
		}
		ImGui.SameLine();
		ImGui.AlignTextToFramePadding();
		ImGui.TextUnformatted(RelicModLabel(mod));
	}

	private WeightProfile ExpProfilePicker(string id, List<WeightProfile> profiles, ref string activeName, string defaultName)
	{
		if (profiles.Count == 0)
		{
			profiles.Add(new WeightProfile
			{
				Name = defaultName
			});
		}
		string active = activeName;
		int num = profiles.FindIndex((WeightProfile p) => string.Equals(p.Name, active, StringComparison.Ordinal));
		if (num < 0)
		{
			num = 0;
			activeName = profiles[0].Name;
		}
		ImGui.SetNextItemWidth(180f);
		if (ImGui.BeginCombo("profile##" + id, profiles[num].Name))
		{
			for (int num2 = 0; num2 < profiles.Count; num2++)
			{
				if (ImGui.Selectable(profiles[num2].Name, num2 == num))
				{
					num = num2;
					activeName = profiles[num2].Name;
				}
			}
			ImGui.EndCombo();
		}
		ImGui.SameLine();
		if (ImGui.SmallButton(L("prof.new", "new") + "##" + id))
		{
			expProfileInput = string.Empty;
			ImGui.OpenPopup("newprofile##" + id);
		}
		ImGui.SameLine();
		if (ImGui.SmallButton(L("prof.rename", "rename") + "##" + id))
		{
			expProfileInput = profiles[num].Name;
			ImGui.OpenPopup("renameprofile##" + id);
		}
		ImGui.SameLine();
		if (ImGui.SmallButton(L("prof.dup", "dup") + "##" + id))
		{
			WeightProfile weightProfile = new WeightProfile
			{
				Name = profiles[num].Name + " copy",
				Weights = new Dictionary<string, float>(profiles[num].Weights, StringComparer.Ordinal)
			};
			profiles.Add(weightProfile);
			num = profiles.Count - 1;
			activeName = weightProfile.Name;
		}
		ImGui.SameLine();
		ImGui.BeginDisabled(profiles.Count <= 1);
		if (ImGui.SmallButton(L("prof.del", "del") + "##" + id))
		{
			profiles.RemoveAt(num);
			num = Math.Clamp(num, 0, profiles.Count - 1);
			activeName = profiles[num].Name;
		}
		ImGui.EndDisabled();
		if (ExpProfileNamePopup("newprofile##" + id, L("prof.popup_new", "New profile name"), ref expProfileInput, out string result) && !ProfileNameExists(profiles, result))
		{
			profiles.Add(new WeightProfile
			{
				Name = result
			});
			num = profiles.Count - 1;
			activeName = result;
		}
		if (ExpProfileNamePopup("renameprofile##" + id, L("prof.popup_rename", "Rename profile"), ref expProfileInput, out string result2) && (string.Equals(result2, profiles[num].Name, StringComparison.Ordinal) || !ProfileNameExists(profiles, result2)))
		{
			profiles[num].Name = result2;
			activeName = result2;
		}
		return profiles[num];
	}

	private static bool ProfileNameExists(List<WeightProfile> profiles, string name)
	{
		return profiles.Exists((WeightProfile p) => string.Equals(p.Name, name, StringComparison.Ordinal));
	}

	private static bool ExpProfileNamePopup(string popupId, string label, ref string buf, out string result)
	{
		result = string.Empty;
		bool result2 = false;
		if (ImGui.BeginPopup(popupId))
		{
			ImGui.TextUnformatted(label + ":");
			if (ImGui.IsWindowAppearing())
			{
				ImGui.SetKeyboardFocusHere();
			}
			ImGui.SetNextItemWidth(220f);
			bool flag = ImGui.InputText("##" + popupId + "_in", ref buf, 48u, ImGuiInputTextFlags.EnterReturnsTrue);
			bool num = ImGui.Button("Save##" + popupId) | flag;
			ImGui.SameLine();
			bool flag2 = ImGui.Button("Cancel##" + popupId);
			if (num && !string.IsNullOrWhiteSpace(buf))
			{
				result = buf.Trim();
				result2 = true;
				ImGui.CloseCurrentPopup();
			}
			else if (flag2)
			{
				ImGui.CloseCurrentPopup();
			}
			ImGui.EndPopup();
		}
		return result2;
	}

	private void DrawExpeditionPlannerWindow()
	{
		if (!expHasDetonator || expDetonatorActivated)
		{
			return;
		}
		ApplyPendingRouteResult();
		DrawExpeditionRouteLargeMap();
		DrawExpeditionNextPointWorld();
		RunecraftHelperSettings settings = Settings;
		string text = BuildRouteFingerprint();
		bool flag = text != expRouteFingerprint;
		if (settings.ExpPlannerRunHotkeyEnabled && Utils.IsKeyPressedAndNotTimeout(settings.ExpPlannerRunHotkey))
		{
			LaunchRouteCompute(text);
		}
		ImGui.SetNextWindowSize(new Vector2(340f, 0f), ImGuiCond.FirstUseEver);
		if (!ImGui.Begin(Loc.Title("exp.planner_title", "Expedition Planner", "RunecraftExpeditionPlanner")))
		{
			ImGui.End();
			return;
		}
		if (expCtrlResolved)
		{
			int num = expTotalCharges - expPlacedFromCtrl;
			ImGui.Text(LF("exp.charges_ctrl", "Charges: {0} left / {1} total", num, expTotalCharges) + (ExpIsGrand(expTotalCharges) ? L("exp.grand_suffix", "  (Grand)") : string.Empty));
		}
		else if (expHudResolved)
		{
			int num2 = Math.Max(0, expHudTotal - expPlacedFromEntities);
			ImGui.Text(LF("exp.charges_hud", "Charges: {0} left / {1} total (HUD) · {2} placed", num2, expHudTotal, expPlacedFromEntities));
		}
		else
		{
			int num3 = Math.Max(0, settings.ExpTotalChargesManual - expPlacedFromEntities);
			ImGui.Text(LF("exp.charges_manual", "Charges: {0} left / {1} (manual) · {2} placed", num3, settings.ExpTotalChargesManual, expPlacedFromEntities));
		}
		string runBtnLabel = (expComputing ? L("exp.cooking", "Cooking...") : (flag ? L("exp.run_stale", "Run*") : L("exp.run", "Run")));
		float runBtnWidth = Math.Max(78f, ImGui.CalcTextSize(runBtnLabel).X + 20f);
		ImGui.SameLine();
		ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), ImGui.GetWindowWidth() - runBtnWidth - ImGui.GetStyle().WindowPadding.X - 6f));
		if (expComputing)
		{
			ImGui.BeginDisabled();
			ImGui.Button(runBtnLabel, new Vector2(runBtnWidth, 0f));
			ImGui.EndDisabled();
		}
		else
		{
			if (flag)
			{
				ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.2f, 0.55f, 0.2f, 1f));
				ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.26f, 0.7f, 0.26f, 1f));
				ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.16f, 0.45f, 0.16f, 1f));
			}
			if (ImGui.Button(runBtnLabel, new Vector2(runBtnWidth, 0f)))
			{
				LaunchRouteCompute(text);
			}
			if (flag)
			{
				ImGui.PopStyleColor(3);
			}
			if (ImGui.IsItemHovered())
			{
				string text2 = (flag ? L("exp.run_tip_stale", "Settings changed — click to (re)build the route.") : L("exp.run_tip_ok", "Route is up to date."));
				if (settings.ExpPlannerRunHotkeyEnabled)
				{
					text2 = text2 + "\n" + LF("exp.run_tip_hotkey", "Hotkey: {0}", settings.ExpPlannerRunHotkey);
				}
				ImGui.SetTooltip(text2);
			}
		}
		if (!expCtrlResolved && !expHudResolved)
		{
			ImGui.SetNextItemWidth(120f);
			if (ImGui.InputInt(L("exp.total_manual", "Total charges (manual)"), ref settings.ExpTotalChargesManual) && settings.ExpTotalChargesManual < 1)
			{
				settings.ExpTotalChargesManual = 1;
			}
			ImGui.TextDisabled(L("exp.manual_hint", "Controller + HUD unreadable — set total to match the in-game counter, then Run."));
		}
		if (expLastComputeMs > 0.0)
		{
			ImGui.TextDisabled(LF("exp.last_plan", "last plan: {0:F0} ms · A* {1} run = {2:F0} ms · {3} cached", expLastComputeMs, expLastAStarCalls, expLastAStarMs, expLastAStarHits));
			if (expLastPhase.Length > 0)
			{
				ImGui.TextDisabled(expLastPhase);
			}
		}
		ImGui.SeparatorText(L("exp.map_mods", "Map modifiers (auto)"));
		ImGui.Text(LF("exp.map_mods_values", "Placement dist +%: {0}    Blast radius +%: {1}", settings.ExpPlacementDistancePct, settings.ExpBlastRadiusPct) + ((expBlastAoEPct > 0) ? $"    范围面积 +{expBlastAoEPct}%" : string.Empty));
		ImGui.TextDisabled(L("exp.map_mods_hint", "auto-detected from the map's Expedition modifiers"));
		float num4 = ExpEffectivePlacementDistance(applySafety: true);
		float num5 = ExpEffectiveBlastRadius(applySafety: true);
		ImGui.TextDisabled(LF("exp.eff_values", "→ distance {0:F0} grid · radius {1:F0} grid · {2} base  (auto each map)", num4, num5, ExpCurrentIsGrand() ? L("exp.base_grand", "Grand") : L("exp.base_normal", "normal")));
		ImGui.SeparatorText(L("exp.targets_to_route", "Targets to route"));
		ImGui.InputFloat(L("exp.monolith_min", "Monolith min (ex)"), ref settings.ExpMonolithMinEx, 1f, 10f, "%.0f");
		if (settings.ExpMonolithMinEx < 0f)
		{
			settings.ExpMonolithMinEx = 0f;
		}
		ImGui.TextDisabled(L("exp.monolith_min_hint", "Value that makes a monolith worth a DETOUR -- its recipe PLUS the rune it would\npropagate, so a cheap monolith holding Opulent still qualifies. Under the bar it is\nstill planned for, picked up when a blast covers it, never struck off. If nothing on\nthe map clears the bar, the rune carriers are routed so the run still collects runes."));
		ImGui.SetNextItemWidth(120f);
		ImGui.InputInt(L("exp.monolith_min_sockets", "… or sockets ≥"), ref settings.ExpMonolithMinSockets);
		if (settings.ExpMonolithMinSockets < 0)
		{
			settings.ExpMonolithMinSockets = 0;
		}
		if (settings.ExpMonolithMinSockets > 10)
		{
			settings.ExpMonolithMinSockets = 10;
		}
		ImGui.TextDisabled(L("exp.monolith_min_sockets_hint", "A monolith this big is a detour target whatever its recipe is worth: it spawns one\nwave per socket, and those waves carry every rune propagated before them, so the\nplanner ends the chain on it. Pick a recipe that FILLS the sockets when you get\nthere -- the waves follow the recipe length, not the hole count. 0 = off."));
		if (!ExpCurrentIsNormal())
		{
			ImGui.Spacing();
			ImGui.TextDisabled(L("exp.weight_profiles_hint", "Weight profiles (create / edit the tables in Settings → Show route planner):"));
			ExpProfileCombo("plantarget", settings.ExpTargetProfiles, ref settings.ExpActiveTargetProfile, L("exp.reward_profile_combo", "Reward profile"), "Default");
			ExpProfileCombo("planbuff", settings.ExpBuffProfiles, ref settings.ExpActiveBuffProfile, L("exp.buff_profile_combo", "Buff profile"), "Default");
			ImGui.Spacing();
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt(L("exp.min_markers", "Min markers / spare charge"), ref settings.ExpMinMarkersPerSpareCharge, 1, 3);
			if (settings.ExpMinMarkersPerSpareCharge < 1)
			{
				settings.ExpMinMarkersPerSpareCharge = 1;
			}
			if (settings.ExpMinMarkersPerSpareCharge > 3)
			{
				settings.ExpMinMarkersPerSpareCharge = 3;
			}
			ImGui.TextDisabled(L("exp.min_markers_hint", "After monoliths, a spare charge is used only if it covers this many\nmarkers at once (normal maps; Grand routes every weighted target)."));
		}
		if (!ExpCurrentIsGrand())
		{
			ImGui.Spacing();
			ImGui.SeparatorText(L("exp.expedition_targets", "Expedition targets"));
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt(L("exp.marker_white", "White remnant chests"), ref settings.ExpMarkerWeightWhite, 0, 500);
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt(L("exp.marker_magic", "Magic remnant chests"), ref settings.ExpMarkerWeightMagic, 0, 500);
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt(L("exp.marker_gold", "Gold remnant chests"), ref settings.ExpMarkerWeightGold, 0, 500);
			ImGui.SetNextItemWidth(120f);
			ImGui.SliderInt(L("exp.marker_logbook", "Logbook flag (tall 2▲)"), ref settings.ExpMarkerWeightLogbook, 0, 1000);
		}
		ImGui.Spacing();
		ImGui.SeparatorText(L("exp.props", "Exploding props (barrels, crates)"));
		ImGui.TextDisabled(L("exp.props_hint", "A charge that reaches one of these sets it off, and its blast takes everything in ITS\nradius -- so the planner can cover a far cluster with one charge. The chain does NOT\ncontinue from the prop. Names and radii differ per tileset: Expedition Debug lists the\nexpedition objects on the map that no rule matched, so you can add the ones that explode."));
		ImGui.Checkbox(L("exp.props_draw", "Draw props and their radius on the map"), ref settings.ShowExpeditionProps);
		List<ExpPropRule> expPropRules = settings.ExpPropRules;
		if (expPropRules != null)
		{
			int num6 = -1;
			for (int i = 0; i < expPropRules.Count; i++)
			{
				ExpPropRule expPropRule = expPropRules[i];
				ImGui.PushID($"exprop{i}");
				ImGui.Checkbox("##on", ref expPropRule.Enabled);
				ImGui.SameLine();
				ImGui.SetNextItemWidth(200f);
				ImGui.InputText("##path", ref expPropRule.PathContains, 128u);
				if (ImGui.IsItemHovered())
				{
					ImGui.SetTooltip(L("exp.props_path_tip", "Any part of the entity path, case-insensitive.\nThe tileset prefix differs per map, so match the leaf: \"ExplodingFill\"."));
				}
				ImGui.SameLine();
				ImGui.SetNextItemWidth(90f);
				ImGui.InputFloat("##r", ref expPropRule.Radius, 1f, 5f, "%.0f");
				if (expPropRule.Radius < 0f)
				{
					expPropRule.Radius = 0f;
				}
				if (ImGui.IsItemHovered())
				{
					ImGui.SetTooltip(L("exp.props_radius_tip", "Blast radius in grid units (our own charge is 30 normal / 37 Grand).\nToo large and the plan promises coverage the dig will not deliver."));
				}
				ImGui.SameLine();
				if (ImGui.Button(L("exp.props_remove", "remove")))
				{
					num6 = i;
				}
				ImGui.PopID();
			}
			if (num6 >= 0)
			{
				expPropRules.RemoveAt(num6);
			}
			if (ImGui.Button(L("exp.props_add", "Add prop rule")))
			{
				expPropRules.Add(new ExpPropRule
				{
					PathContains = string.Empty,
					Radius = 55f
				});
			}
		}
		ImGui.End();
	}

	private string? RuneNameByIndex(int idx)
	{
		if (!runeNames.TryGetValue(idx, out string value))
		{
			if (idx < 0 || idx >= AllRuneNames.Length)
			{
				return null;
			}
			return AllRuneNames[idx];
		}
		return value;
	}

	private void RefreshAreaContentTags()
	{
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (currentAreaInstance == null || currentAreaInstance.Address == IntPtr.Zero)
		{
			areaContentTagsOk = false;
			return;
		}
		string text = currentAreaInstance.AreaHash ?? string.Empty;
		if (areaContentTagsOk && text == areaContentTagsHash)
		{
			return;
		}
		areaContentTagsHash = text;
		areaContentTags.Clear();
		areaContentTagsOk = false;
		if (!TryReadStdVector(currentAreaInstance.Address + 272, out var first, out var last))
		{
			return;
		}
		long num = (long)last - (long)first;
		if (num < 0 || num % 4 != 0L || num > 4096)
		{
			return;
		}
		if (num == 0L)
		{
			areaContentTagsOk = true;
			return;
		}
		byte[] array = new byte[num];
		if (ReadProcessMemory(processHandle, first, array, (uint)array.Length, out var _))
		{
			for (int i = 0; i + 4 <= array.Length; i += 4)
			{
				areaContentTags.Add(BitConverter.ToInt32(array, i));
			}
			areaContentTagsOk = true;
		}
	}

	private bool AreaAllowsRecipe(MonoRecipe rec)
	{
		List<int> areaTags = rec.areaTags;
		if (areaTags == null || areaTags.Count == 0)
		{
			return true;
		}
		if (!areaContentTagsOk)
		{
			return true;
		}
		for (int i = 0; i < areaTags.Count; i++)
		{
			if (areaContentTags.Contains(areaTags[i]))
			{
				return true;
			}
		}
		return false;
	}

	private bool LoadMonolithData()
	{
		if (monolithRecipes.Count > 0)
		{
			return true;
		}
		if (monolithLoadTried)
		{
			return false;
		}
		monolithLoadTried = true;
		try
		{
			string path = Path.Join(DllDirectory, "expedition2_recipes.json");
			if (!File.Exists(path))
			{
				return false;
			}
			MonoFile monoFile = JsonConvert.DeserializeObject<MonoFile>(File.ReadAllText(path));
			if (monoFile?.recipes == null)
			{
				return false;
			}
			monolithRecipes = monoFile.recipes;
			runeNames = new Dictionary<int, string>();
			if (monoFile.runes != null)
			{
				foreach (KeyValuePair<string, string> rune in monoFile.runes)
				{
					if (int.TryParse(rune.Key, out var result))
					{
						runeNames[result] = rune.Value;
					}
				}
			}
			partialMinLevel = new Dictionary<long, int>();
			if (monoFile.runeWeights != null)
			{
				foreach (RuneWeight runeWeight in monoFile.runeWeights)
				{
					long key = PartialKey(runeWeight.rune, runeWeight.pos, runeWeight.size);
					if (!partialMinLevel.TryGetValue(key, out var value) || runeWeight.minLevel < value)
					{
						partialMinLevel[key] = runeWeight.minLevel;
					}
				}
			}
			return monolithRecipes.Count > 0;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[RunecraftHelper] recipe json load failed: " + ex.Message);
			return false;
		}
	}

	private void DrawMonolithRewards(bool combinationsPanelOpen)
	{
		if (LoadMonolithData())
		{
			BuildMetaToLocalNameIfNeeded();
			EnsureRuneChainDefaults();
			DateTime utcNow = DateTime.UtcNow;
			if (utcNow >= nextMonolithScanUtc)
			{
				monolithViews = EnumerateMonoliths();
				nextMonolithScanUtc = utcNow.AddMilliseconds(750.0);
			}
			if ((Settings.DrawMonolithValueOnMap || Settings.ShowGlowRunes) && !(Settings.HideMapValueWhenPanelOpen & combinationsPanelOpen) && !IsAnyLargePanelOpen)
			{
				DrawMonolithMapLabels();
			}
			if (Settings.ShowMonolithRewards)
			{
				DrawMonolithRewardsWindow();
			}
			if (Settings.ShowWindow)
			{
				DrawMonolithDebugWindow();
				DrawOverlayRowsDebugWindow();
			}
			DrawBugReportWindow();
		}
	}

	private void DrawMonolithMapLabels()
	{
		if (monolithViews.Count == 0)
		{
			return;
		}
		ImportantUiElements gameUi = Core.States.InGameStateObject.GameUi;
		LargeMapUiElement largeMap = gameUi.LargeMap;
		if (largeMap == null || !largeMap.IsVisible || gameUi.WorldMapPanel.IsVisible || !GetTrackingPosAndHeight(out var trackingPos, out var trackingHeight))
		{
			return;
		}
		StdTuple2D<double> baseResolution = UiElementBaseFuncs.BaseResolution;
		double num = Math.Sqrt(baseResolution.X * baseResolution.X + baseResolution.Y * baseResolution.Y) * (double)largeMap.Size.Y / baseResolution.Y;
		if (num <= 0.0)
		{
			return;
		}
		float num2 = Settings.MapValueScaleMultiplier * largeMap.Zoom * 0.187812f;
		if (num2 <= 0f)
		{
			return;
		}
		float num3 = 240f / num2;
		float num4 = (float)(num * Math.Cos(0.6754424205218056) / (double)num3);
		float num5 = (float)(num * Math.Sin(0.6754424205218056) / (double)num3);
		Vector2 vector = largeMap.Center + largeMap.Shift + largeMap.DefaultShift;
		vector.X += 0.6f + Settings.MapValueXOffset;
		vector.Y += 0.3f + Settings.MapValueYOffset;
		ImDrawListPtr foregroundDrawList = ImGui.GetForegroundDrawList();
		ImFontPtr font = ImGui.GetFont();
		float fontSize = ImGui.GetFontSize();
		float num6 = fontSize * Math.Clamp(Settings.MapLabelFontScale, 0.5f, 3f);
		float num7 = num6 / fontSize;
		double num8 = 0.0;
		foreach (MonoView monolithView in monolithViews)
		{
			if (monolithView.Activated != 5 && monolithView.Best > num8)
			{
				num8 = monolithView.Best;
			}
		}
		Vector4 col = ImGui.GetStyle().Colors[2];
		col.W = 0.55f;
		uint colorU = ImGui.GetColorU32(col);
		uint colorU2 = ImGui.GetColorU32(new Vector4(1f, 0.8f, 0.3f, 1f));
		bool drawMonolithValueOnMap = Settings.DrawMonolithValueOnMap;
		bool showGlowRunes = Settings.ShowGlowRunes;
		foreach (MonoView monolithView2 in monolithViews)
		{
			if (!monolithView2.HasPos || monolithView2.Activated == 5)
			{
				continue;
			}
			string rune = string.Empty;
			uint color = 0u;
			MapRuneMode mapRuneMode = ((drawMonolithValueOnMap && Settings.ShowChosenRuneOnMap) ? ResolveMapRune(monolithView2, out rune, out color) : MapRuneMode.None);
			bool flag = drawMonolithValueOnMap && (mapRuneMode == MapRuneMode.Replace || monolithView2.Best > 0.0);
			bool flag2 = showGlowRunes && mapRuneMode == MapRuneMode.None && monolithView2.GlowRuneLabels.Count > 0;
			if (!flag && !flag2)
			{
				continue;
			}
			Vector2 vector2 = monolithView2.GridPos - trackingPos;
			float num9 = (monolithView2.TerrainHeight - trackingHeight) / 10.86957f;
			Vector2 vector3 = new Vector2((vector2.X - vector2.Y) * num4, (num9 - (vector2.X + vector2.Y)) * num5);
			Vector2 vector4 = vector + vector3;
			Vector2 vector5 = new Vector2(3f, 1f);
			float num10 = vector4.Y + 6f;
			if (flag)
			{
				List<(string, uint, float)> list = mapLabelParts;
				list.Clear();
				string text = ((Settings.ShowHoleCountOnMap && monolithView2.HoleCount > 0) ? $"[{monolithView2.HoleCount}] " : string.Empty);
				if (mapRuneMode == MapRuneMode.Replace)
				{
					string text2 = text + rune;
					list.Add((text2, color, ImGui.CalcTextSize(text2).X * num7));
				}
				else
				{
					string text3 = text + FormatPriceShort(monolithView2.Best);
					list.Add((text3, MonolithValueColor(monolithView2.Best, num8, out var _), ImGui.CalcTextSize(text3).X * num7));
					if (mapRuneMode == MapRuneMode.Append)
					{
						list.Add((" | ", 4288322202u, ImGui.CalcTextSize(" | ").X * num7));
						list.Add((rune, color, ImGui.CalcTextSize(rune).X * num7));
					}
				}
				float num11 = 0f;
				foreach (var item in list)
				{
					num11 += item.Item3;
				}
				Vector2 vector6 = new Vector2(num11, num6);
				Vector2 vector7 = new Vector2(vector4.X - num11 * 0.5f, num10);
				foregroundDrawList.AddRectFilled(vector7 - vector5, vector7 + vector6 + vector5, colorU, 2f);
				float num12 = vector7.X;
				foreach (var item2 in list)
				{
					Vector2 vector8 = new Vector2(num12, vector7.Y);
					foregroundDrawList.AddText(font, num6, vector8 + new Vector2(1f, 1f), 3422552064u, item2.Item1);
					foregroundDrawList.AddText(font, num6, vector8, item2.Item2, item2.Item1);
					num12 += item2.Item3;
				}
			}
			if (flag2)
			{
				string text4 = string.Join(" | ", monolithView2.GlowRuneLabels);
				Vector2 vector9 = ImGui.CalcTextSize(text4) * num7;
				Vector2 vector10 = new Vector2(vector4.X - vector9.X * 0.5f, num10 - num6 - 3f);
				foregroundDrawList.AddRectFilled(vector10 - vector5, vector10 + vector9 + vector5, colorU, 2f);
				foregroundDrawList.AddText(font, num6, vector10 + new Vector2(1f, 1f), 3422552064u, text4);
				foregroundDrawList.AddText(font, num6, vector10, colorU2, text4);
			}
		}
	}

	private void DrawMonolithRewardsWindow()
	{
		if (monolithViews.Count == 0)
		{
			return;
		}
		ImGui.SetNextWindowSizeConstraints(new Vector2(260f, 0f), new Vector2(640f, 900f));
		if (ImGui.Begin("石碑奖励", ImGuiWindowFlags.AlwaysAutoResize))
		{
			if (HasBigMonolith())
			{
				if (ImGui.Button("复制错误回报数据##tw_Copy for bug report"))
				{
					OpenBugReport(null);
				}
				if (ImGui.IsItemHovered())
				{
					ImGui.SetTooltip("附近有至少八个插槽的石碑。先打开游戏中的符文组合面板，再按此按钮。面板开启后，报告才可以比对游戏与插件的配方列表。");
				}
				ImGui.Separator();
			}
			float monolithRewardsMinExalted = Settings.MonolithRewardsMinExalted;
			bool flag = Settings.ColorMode != RewardColorMode.Off;
			double median = 0.0;
			double num = 0.0;
			if (flag && Settings.ColorMode == RewardColorMode.Relative)
			{
				monoPriceScratch.Clear();
				foreach (MonoView monolithView in monolithViews)
				{
					double num2 = 0.0;
					foreach (MonoCand candidate in monolithView.Candidates)
					{
						if (candidate.Priced)
						{
							double num3 = candidate.UnitEx * (double)candidate.Count;
							monoPriceScratch.Add(num3);
							if (num3 > num2)
							{
								num2 = num3;
							}
						}
					}
					if (num2 > num)
					{
						num = num2;
					}
				}
				median = MedianOfDoubles(monoPriceScratch);
			}
			foreach (MonoView monolithView2 in monolithViews)
			{
				double num4 = 0.0;
				foreach (MonoCand candidate2 in monolithView2.Candidates)
				{
					if (candidate2.Priced)
					{
						num4 = Math.Max(num4, candidate2.UnitEx * (double)candidate2.Count);
					}
				}
				string value = (monolithView2.PanelOpen ? "▶ " : string.Empty);
				string label;
				if (monolithView2.IsRerolled && monolithView2.Candidates.Count > 0)
				{
					label = $"{value}[locked] {monolithView2.Candidates[0].Reward}  ·  {monolithView2.Distance:F0}  ·  {FormatPriceShort(num4)}###m{monolithView2.EntityId}";
				}
				else if (monolithView2.IsUnique)
				{
					label = $"{value}Unique Monolith  ·  {monolithView2.HoleCount} holes  ·  {monolithView2.Distance:F0}  ·  best {FormatPriceShort(num4)}###m{monolithView2.EntityId}";
				}
				else
				{
					label = ((monolithView2.AnchorIdx < 0) ? $"{value}(anchor ?)  ·  {monolithView2.HoleCount} holes  ·  {monolithView2.Distance:F0}###m{monolithView2.EntityId}" : $"{value}{monolithView2.AnchorName}  ·  hole {monolithView2.AnchorPos + 1}/{monolithView2.HoleCount}  ·  {monolithView2.Distance:F0}  ·  best {FormatPriceShort(num4)}###m{monolithView2.EntityId}");
				}
				uint col = MonolithValueColor(num4, num, out var tinted);
				if (tinted)
				{
					ImGui.PushStyleColor(ImGuiCol.Text, col);
				}
				bool flag2 = ImGui.CollapsingHeader(label, ImGuiTreeNodeFlags.None);
				if (tinted)
				{
					ImGui.PopStyleColor();
				}
				if (!flag2)
				{
					continue;
				}
				if (monolithView2.AnchorIdx < 0 && !monolithView2.IsUnique && (!monolithView2.IsRerolled || monolithView2.Candidates.Count <= 0))
				{
					ImGui.TextDisabled("找不到定位点（石碑不可用）");
				}
				else
				{
					if (!ImGui.BeginTable($"t{monolithView2.EntityId}", 4, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.RowBg, new Vector2(430f, 0f)))
					{
						continue;
					}
					ImGui.TableSetupColumn("奖励", ImGuiTableColumnFlags.WidthStretch);
					ImGui.TableSetupColumn("x", ImGuiTableColumnFlags.WidthFixed, 26f);
					ImGui.TableSetupColumn("Unit, " + DisplayCurrencySuffix(), ImGuiTableColumnFlags.WidthFixed, 58f);
					ImGui.TableSetupColumn("Total, " + DisplayCurrencySuffix(), ImGuiTableColumnFlags.WidthFixed, 62f);
					ImGui.TableHeadersRow();
					int num5 = 0;
					foreach (MonoCand candidate3 in monolithView2.Candidates)
					{
						double num6 = candidate3.UnitEx * (double)candidate3.Count;
						if ((!candidate3.Priced || !(num6 < (double)monolithRewardsMinExalted)) && (candidate3.Priced || !(monolithRewardsMinExalted > 0f)))
						{
							ImGui.TableNextRow();
							ImGui.TableSetColumnIndex(0);
							ImGui.Text(candidate3.Reward);
							if (ImGui.IsItemHovered())
							{
								ImGui.SetTooltip($"[{candidate3.Size}] {candidate3.Runes}");
							}
							ImGui.TableSetColumnIndex(1);
							ImGui.Text(candidate3.Count.ToString());
							ImGui.TableSetColumnIndex(2);
							ImGui.Text(candidate3.Priced ? FormatAmountShort(candidate3.UnitEx) : "—");
							ImGui.TableSetColumnIndex(3);
							if (candidate3.Priced & flag)
							{
								ImGui.PushStyleColor(ImGuiCol.Text, PickColor(num6, median));
								ImGui.Text(FormatAmountShort(num6));
								ImGui.PopStyleColor();
							}
							else
							{
								ImGui.Text(candidate3.Priced ? FormatAmountShort(num6) : "—");
							}
							num5++;
						}
					}
					if (num5 == 0)
					{
						ImGui.TableNextRow();
						ImGui.TableSetColumnIndex(0);
						ImGui.TextDisabled("（没有项目达到阈值）");
					}
					ImGui.EndTable();
				}
			}
		}
		ImGui.End();
	}

	private void DrawMonolithDebugWindow()
	{
		ImGui.SetNextWindowSize(new Vector2(680f, 460f), ImGuiCond.FirstUseEver);
		if (!ImGui.Begin("石碑调试###RunecraftMonolithDebug"))
		{
			ImGui.End();
			return;
		}
		if (monolithViews.Count == 0)
		{
			ImGui.TextDisabled("此区域未检测到石碑。");
			ImGui.End();
			return;
		}
		string[] array = new string[monolithViews.Count];
		for (int i = 0; i < array.Length; i++)
		{
			MonoView monoView = monolithViews[i];
			ref string reference = ref array[i];
			string text;
			if (monoView.IsUnique)
			{
				text = $"Unique  {monoView.HoleCount}h  ({monoView.Distance:F0})";
			}
			else
			{
				text = ((monoView.AnchorIdx >= 0) ? $"{monoView.AnchorName}  hole {monoView.AnchorPos + 1}/{monoView.HoleCount}  ({monoView.Distance:F0})" : $"(anchor ?)  {monoView.HoleCount}h  ({monoView.Distance:F0})");
			}
			reference = text;
		}
		if (monolithDebugSel < 0 || monolithDebugSel >= array.Length)
		{
			monolithDebugSel = 0;
		}
		ImGui.SetNextItemWidth(420f);
		ImGui.Combo("Monolith", ref monolithDebugSel, array, array.Length);
		MonoView monoView2 = monolithViews[monolithDebugSel];
		Vector4 col = new Vector4(1f, 0.45f, 0.45f, 1f);
		Vector4 col2 = new Vector4(0.6f, 0.6f, 0.6f, 1f);
		ImGui.Separator();
		if (monoView2.IsUnique)
		{
			ImGui.Text($"Unique monolith (no anchor) — offers all recipes with size <= N ({monoView2.HoleCount}).");
		}
		else if (monoView2.AnchorIdx < 0)
		{
			ImGui.TextColored(col, "Anchor not resolved — no recipes.");
			if (!string.IsNullOrEmpty(monoView2.StationDiag))
			{
				ImGui.TextColored(col, "  why: " + monoView2.StationDiag);
			}
		}
		else
		{
			ImGui.Text($"Anchor: {monoView2.AnchorName} (idx {monoView2.AnchorIdx})    p={monoView2.AnchorPos}  (hole {monoView2.AnchorPos + 1})");
		}
		if (monoView2.SocketsState >= 0 && monoView2.SocketsState != monoView2.HoleCount)
		{
			ImGui.TextColored(col, $"N = {monoView2.HoleCount}  (station +0x38)    sockets state = {monoView2.SocketsState}   <- differ");
		}
		else
		{
			ImGui.Text($"N = {monoView2.HoleCount}    sockets state = {monoView2.SocketsState}");
		}
		ImGui.Text($"Area level: {monoView2.AreaLevel}");
		if (monoView2.IsForeign)
		{
			ImGui.TextColored(col, "FOREIGN monolith (recipe-mode 0) — standalone \"additional\", not part of the Expedition dig, excluded from the route");
		}
		ImGui.TextColored(col2, $"device 0x{monoView2.EntityId:X}   station 0x{monoView2.StationAddr:X}   mode={monoView2.RecipeMode}   emp={monoView2.RunesEmpowered}   chainFrame={RuneChainHighlightActive(monoView2)}   activated={monoView2.Activated}   glow={monoView2.GlowCount}   +0x40={FmtI(monoView2.Field40)}  +0x44={FmtI(monoView2.Field44)}");
		if (!string.IsNullOrEmpty(monoView2.SmStates))
		{
			ImGui.TextColored(col2, "SM states: " + monoView2.SmStates);
		}
		if (ImGui.Button("复制报告##tw_Copy report"))
		{
			OpenBugReport(monoView2);
		}
		ImGui.SameLine();
		ImGui.TextDisabled($"{monoView2.Candidates.Count} recipe(s) offered");
		ImGui.Separator();
		if (ImGui.BeginTable("mdbg", 8, ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY))
		{
			ImGui.TableSetupColumn("列", ImGuiTableColumnFlags.WidthFixed, 44f);
			ImGui.TableSetupColumn("大小", ImGuiTableColumnFlags.WidthFixed, 26f);
			ImGui.TableSetupColumn("关卡", ImGuiTableColumnFlags.WidthFixed, 40f);
			ImGui.TableSetupColumn("分类", ImGuiTableColumnFlags.WidthFixed, 28f);
			ImGui.TableSetupColumn("奖励", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("关联键／识别码", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("等级", ImGuiTableColumnFlags.WidthFixed, 56f);
			ImGui.TableSetupColumn("插槽（定位点以括号标示）", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupScrollFreeze(0, 1);
			ImGui.TableHeadersRow();
			foreach (MonoCand candidate in monoView2.Candidates)
			{
				ImGui.TableNextRow();
				ImGui.TableSetColumnIndex(0);
				ImGui.Text(candidate.Row.ToString());
				ImGui.TableSetColumnIndex(1);
				ImGui.Text(candidate.Size.ToString());
				ImGui.TableSetColumnIndex(2);
				ImGui.Text(candidate.Full ? "N" : "RW");
				ImGui.TableSetColumnIndex(3);
				ImGui.Text(candidate.Category.ToString());
				ImGui.TableSetColumnIndex(4);
				ImGui.Text(candidate.Reward);
				ImGui.TableSetColumnIndex(5);
				ImGui.TextColored(col2, $"{candidate.RewardIdx} / {candidate.RewardId}");
				ImGui.TableSetColumnIndex(6);
				ImGui.Text($"{candidate.MinLevel}-{candidate.MaxLevel}");
				ImGui.TableSetColumnIndex(7);
				ImGui.Text(MarkAnchor(candidate.Runes, monoView2.AnchorPos));
			}
			if (monoView2.Candidates.Count == 0)
			{
				ImGui.TableNextRow();
				ImGui.TableSetColumnIndex(4);
				ImGui.TextDisabled("（无配方）");
			}
			ImGui.EndTable();
		}
		ImGui.End();
	}

	private void DrawOverlayRowsDebugWindow()
	{
		ImGui.SetNextWindowSize(new Vector2(640f, 320f), ImGuiCond.FirstUseEver);
		if (!ImGui.Begin("覆盖层数据列调试###RunecraftOverlayRowsDebug"))
		{
			ImGui.End();
			return;
		}
		ImGui.Text($"Combinations panel rows: {recipes.Count}  (open the panel to populate)");
		if (recipes.Count > 0 && ImGui.BeginTable("ovrows", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY))
		{
			ImGui.TableSetupColumn("x", ImGuiTableColumnFlags.WidthFixed, 24f);
			ImGui.TableSetupColumn("解析出的名称", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("元数据识别码", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("贴图资源", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("崇高石", ImGuiTableColumnFlags.WidthFixed, 64f);
			ImGui.TableSetupColumn("分支", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupScrollFreeze(0, 1);
			ImGui.TableHeadersRow();
			foreach (Recipe recipe in recipes)
			{
				Recipe r = recipe;
				var (num, fmt) = TraceRecipePrice(in r);
				ImGui.TableNextRow();
				ImGui.TableSetColumnIndex(0);
				ImGui.Text(r.Count.ToString());
				ImGui.TableSetColumnIndex(1);
				ImGui.Text(r.Name);
				ImGui.TableSetColumnIndex(2);
				ImGui.Text(string.IsNullOrEmpty(r.MetaId) ? "—" : r.MetaId);
				ImGui.TableSetColumnIndex(3);
				ImGui.Text(string.IsNullOrEmpty(r.DdsArt) ? "—" : r.DdsArt);
				ImGui.TableSetColumnIndex(4);
				ImGui.Text((num > 0.0) ? num.ToString("0.###") : "—");
				ImGui.TableSetColumnIndex(5);
				ImGui.Text(fmt);
			}
			ImGui.EndTable();
		}
		ImGui.End();
	}

	private static string FmtI(int x)
	{
		if (x != int.MinValue)
		{
			return x.ToString();
		}
		return "?";
	}

	private static string MarkAnchor(string runes, int pos)
	{
		if (string.IsNullOrEmpty(runes) || pos < 0)
		{
			return runes;
		}
		string[] array = runes.Split(" · ");
		if (pos >= array.Length)
		{
			return runes;
		}
		array[pos] = "[" + array[pos] + "]";
		return string.Join(" · ", array);
	}

	private List<MonoView> EnumerateMonoliths()
	{
		RuneChainRebuildWavesAhead();
		List<MonoView> list = new List<MonoView>();
		AreaInstance currentAreaInstance = Core.States.InGameStateObject.CurrentAreaInstance;
		if (currentAreaInstance == null)
		{
			return list;
		}
		int currentAreaLevel = currentAreaInstance.CurrentAreaLevel;
		Vector2 value = default;
		bool flag = false;
		if (currentAreaInstance.Player != null && currentAreaInstance.Player.TryGetComponent<Render>(out Render component))
		{
			value = new Vector2(component.GridPosition.X, component.GridPosition.Y);
			flag = true;
		}
		foreach (KeyValuePair<EntityNodeKey, Entity> awakeEntity in currentAreaInstance.AwakeEntities)
		{
			Entity value2 = awakeEntity.Value;
			if (value2 == null || !value2.IsValid || value2.EntityState == EntityStates.Useless)
			{
				continue;
			}
			string path = value2.Path;
			if (string.IsNullOrEmpty(path) || path.IndexOf("Expedition2Encounter", StringComparison.OrdinalIgnoreCase) < 0 || !value2.TryGetComponent<StateMachine>(out StateMachine component2))
			{
				continue;
			}
			MonoView monoView = new MonoView
			{
				EntityId = ((IntPtr)value2.Address).ToInt64(),
				EntityNum = value2.Id,
				Path = path,
				AreaLevel = currentAreaLevel
			};
			bool flag2 = false;
			StringBuilder stringBuilder = new StringBuilder();
			foreach (StateMachineState state in component2.States)
			{
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Append(", ");
				}
				stringBuilder.Append(state.Name).Append('=').Append(state.Value);
				if (string.Equals(state.Name, "sockets", StringComparison.OrdinalIgnoreCase))
				{
					monoView.SocketsState = (int)state.Value;
					monoView.HoleCount = (int)state.Value;
				}
				else if (string.Equals(state.Name, "activated", StringComparison.OrdinalIgnoreCase))
				{
					monoView.Activated = (int)state.Value;
					flag2 = state.Value >= 7;
				}
				else if (string.Equals(state.Name, "is_rerolled", StringComparison.OrdinalIgnoreCase))
				{
					monoView.IsRerolled = state.Value != 0;
				}
			}
			monoView.SmStates = stringBuilder.ToString();
			if (flag2)
			{
				continue;
			}
			if (value2.TryGetComponent<Render>(out Render component3))
			{
				monoView.GridPos = new Vector2(component3.GridPosition.X, component3.GridPosition.Y);
				monoView.TerrainHeight = component3.TerrainHeight;
				monoView.HasPos = true;
				if (flag)
				{
					monoView.Distance = Vector2.Distance(value, monoView.GridPos);
				}
			}
			if (TryResolveStation(component2, value2.Address, out nint station, out string diag))
			{
				monoView.StationAddr = ((IntPtr)station).ToInt64();
				if (TryReadI32(station + 56, out var val) && val > 0 && val <= 16)
				{
					monoView.HoleCount = val;
				}
				if (TryReadI32(station + 64, out var val2))
				{
					monoView.Field40 = val2;
				}
				if (TryReadI32(station + 68, out var val3))
				{
					monoView.Field44 = val3;
				}
				nint num = ReadPtr(station + 64);
				nint num2 = ReadPtr(station + 72);
				monoView.GlowCount = (int)((num != IntPtr.Zero && (long)num2 > (long)num) ? (((long)num2 - (long)num) / 4) : 0);
				if (TryReadI32(station + 88, out var val4))
				{
					monoView.RecipeMode = val4;
				}
				if (TryReadU8(station + 93, out var val5))
				{
					monoView.RunesEmpowered = val5 != 0;
				}
				monoView.PanelOpen = IsExeAddr(ReadPtr(station + 184));
				RefreshAreaContentTags();
				int idx;
				int pos;
				string diag2;
				if (ReadPtr(station + 40) == IntPtr.Zero && monoView.HoleCount > 0)
				{
					monoView.IsUnique = true;
					BuildCandidatesUnique(monoView, currentAreaLevel);
				}
				else if (TryReadAnchor(station, out idx, out pos, out diag2))
				{
					monoView.AnchorIdx = idx;
					monoView.AnchorPos = pos;
					monoView.AnchorName = (runeNames.TryGetValue(idx, out string value3) ? value3 : $"#{idx}");
					BuildCandidates(monoView, currentAreaLevel);
				}
				else
				{
					monoView.StationDiag = "station resolved, anchor read failed: " + diag2;
				}
				if (TryReadSelectedRecipeId(station, out string selId))
				{
					monoView.SelectedRecipeId = selId;
					MonoRecipe monoRecipe = monolithRecipes.Find((MonoRecipe r) => string.Equals(r.id, selId, StringComparison.Ordinal));
					if (monoRecipe != null)
					{
						foreach (MonoCand candidate in monoView.Candidates)
						{
							if (candidate.Priced)
							{
								monoView.BestOffered = Math.Max(monoView.BestOffered, candidate.UnitEx * (double)candidate.Count);
							}
						}
						monoView.Candidates.Clear();
						AddCandidate(monoView, monoRecipe);
						if (monoView.AnchorIdx < 0)
						{
							monoView.StationDiag = string.Empty;
						}
					}
				}
				ResolveGlowRunes(monoView, station);
			}
			else
			{
				monoView.StationDiag = diag;
			}
			double num3 = 0.0;
			foreach (MonoCand candidate2 in monoView.Candidates)
			{
				if (candidate2.Priced)
				{
					num3 = Math.Max(num3, candidate2.UnitEx * (double)candidate2.Count);
				}
			}
			monoView.Best = num3;
			RuneChainResolveBest(monoView);
			if (monoView.RecipeMode == 0)
			{
				monoView.IsForeign = true;
			}
			list.Add(monoView);
		}
		list.Sort((MonoView a, MonoView b) => a.Distance.CompareTo(b.Distance));
		return list;
	}

	private bool TryResolveStation(StateMachine sm, nint deviceAddr, out nint station, out string diag)
	{
		station = IntPtr.Zero;
		diag = string.Empty;
		if (sm == null || sm.Address == IntPtr.Zero)
		{
			diag = "SM component null";
			return false;
		}
		if (!TryReadStdVector(sm.Address + 32, out var first, out var last))
		{
			diag = "SM listener vector (+0x20) unreadable";
			return false;
		}
		long num = ((long)last - (long)first) / 8;
		if (num <= 0 || num > 256)
		{
			diag = $"listener vector size out of range (n={num})";
			return false;
		}
		for (long num2 = 0L; num2 < num; num2++)
		{
			nint num3 = ReadPtr(first + (nint)(num2 * 8));
			if (num3 == IntPtr.Zero)
			{
				continue;
			}
			nint num4 = ReadPtr(num3);
			if (num4 != IntPtr.Zero)
			{
				nint num5 = num4 - 160;
				if (ReadPtr(num5 + 16) == deviceAddr)
				{
					station = num5;
					return true;
				}
			}
		}
		diag = $"no listener matched device ({num} checked)";
		return false;
	}

	private bool TryReadAnchor(nint station, out int idx, out int pos, out string diag)
	{
		idx = -1;
		pos = -1;
		diag = string.Empty;
		if (station == IntPtr.Zero)
		{
			diag = "station null";
			return false;
		}
		TryReadI32(station + 60, out pos);
		nint num = ReadPtr(station + 40);
		if (num == IntPtr.Zero)
		{
			diag = "rune row ptr null at +0x28 (no rune socketed?)";
			return false;
		}
		nint num2 = ReadPtr(station + 48);
		if (num2 == IntPtr.Zero)
		{
			diag = "holder null at +0x30";
			return false;
		}
		nint num3 = ReadPtr(num2 + 40);
		if (num3 == IntPtr.Zero)
		{
			diag = "rune table ptr null at holder+0x28";
			return false;
		}
		long num4 = ((IntPtr)ReadPtr(num3)).ToInt64();
		if (num4 == 0L)
		{
			diag = "rune table base 0";
			return false;
		}
		long num5 = ((IntPtr)num).ToInt64() - num4;
		if (num5 < 0 || num5 % 124 != 0L)
		{
			diag = $"rowPtr-base misaligned (delta=0x{num5:X})";
			return false;
		}
		long num6 = num5 / 124;
		if (num6 < 0 || num6 >= 34)
		{
			diag = $"rune index out of range (i={num6}, pos={pos})";
			return false;
		}
		idx = (int)num6;
		return true;
	}

	private void BuildCandidates(MonoView v, int areaLevel)
	{
		if (v.AnchorIdx < 0 || v.AnchorPos < 0 || v.HoleCount <= 0)
		{
			return;
		}
		foreach (MonoRecipe monolithRecipe in monolithRecipes)
		{
			if (OfferVerdict(v, monolithRecipe, areaLevel, skipAnchor: false) == OfferDrop.Offered)
			{
				AddCandidate(v, monolithRecipe);
			}
		}
		v.Candidates.Sort((MonoCand a, MonoCand b) => (b.UnitEx * (double)b.Count).CompareTo(a.UnitEx * (double)a.Count));
	}

	private OfferDrop OfferVerdict(MonoView v, MonoRecipe rec, int areaLevel, bool skipAnchor)
	{
		if (rec.size > v.HoleCount)
		{
			return OfferDrop.SizeOverHoles;
		}
		if (areaLevel > 0 && rec.maxLevel > 0 && (areaLevel < rec.minLevel || areaLevel > rec.maxLevel))
		{
			return OfferDrop.LevelBand;
		}
		if (!skipAnchor)
		{
			if (rec.runeIdx == null || rec.runeIdx.Count <= v.AnchorPos)
			{
				return OfferDrop.NoRuneAtAnchor;
			}
			if (rec.runeIdx[v.AnchorPos] != v.AnchorIdx)
			{
				return OfferDrop.AnchorMismatch;
			}
			if (rec.size != v.HoleCount && !IsPartialAllowed(v.AnchorIdx, v.AnchorPos, rec.size, areaLevel))
			{
				return OfferDrop.PartialWeights;
			}
		}
		if (!AreaAllowsRecipe(rec))
		{
			return OfferDrop.AreaTags;
		}
		return OfferDrop.Offered;
	}

	private void BuildCandidatesUnique(MonoView v, int areaLevel)
	{
		if (v.HoleCount <= 0)
		{
			return;
		}
		foreach (MonoRecipe monolithRecipe in monolithRecipes)
		{
			if (OfferVerdict(v, monolithRecipe, areaLevel, skipAnchor: true) == OfferDrop.Offered)
			{
				AddCandidate(v, monolithRecipe);
			}
		}
		v.Candidates.Sort((MonoCand a, MonoCand b) => (b.UnitEx * (double)b.Count).CompareTo(a.UnitEx * (double)a.Count));
	}

	private void AddCandidate(MonoView v, MonoRecipe rec)
	{
		v.Offered.Add(rec);
		MonoCand monoCand = new MonoCand
		{
			Size = rec.size,
			Count = Math.Max(1, rec.rewardCount),
			Runes = ((rec.runes != null) ? string.Join(" · ", rec.runes) : string.Empty),
			Row = rec.row,
			Category = rec.category,
			RewardIdx = (rec.reward?.idx ?? (-1)),
			RewardId = (rec.reward?.id ?? string.Empty),
			MinLevel = rec.minLevel,
			MaxLevel = rec.maxLevel,
			Full = (rec.size == v.HoleCount)
		};
		if (rec.reward != null && !string.IsNullOrEmpty(rec.reward.name))
		{
			monoCand.Reward = ((!string.IsNullOrEmpty(rec.reward.id) && metaToLocalName.TryGetValue(rec.reward.id, out string value)) ? value : rec.reward.name);
			if (priceCache.TryGetExaltedPrice(rec.reward.name, out var exaltedPrice) && exaltedPrice > 0.0)
			{
				monoCand.UnitEx = exaltedPrice;
				monoCand.Priced = true;
				monoCand.PriceVia = "name";
			}
			else
			{
				monoCand.PriceVia = "MISS name=\"" + rec.reward.name + "\" meta=" + LastMetaSegment(rec.reward.id);
			}
		}
		else
		{
			monoCand.Reward = (string.IsNullOrEmpty(rec.description) ? ("(unique) " + rec.id) : rec.description);
		}
		v.Candidates.Add(monoCand);
	}

	private void BuildMetaToLocalNameIfNeeded()
	{
		if (metaToLocalName.Count > 0)
		{
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow < metaToLocalNextTryUtc)
		{
			return;
		}
		metaToLocalNextTryUtc = utcNow.AddSeconds(2.0);
		if (!EnsureProcess())
		{
			return;
		}
		nint address = Core.CurrentAreaLoadedFiles.Address;
		if (address == IntPtr.Zero)
		{
			return;
		}
		nint num = FindBaseItemTypesHandle(address, IntPtr.Zero);
		if (num == IntPtr.Zero)
		{
			return;
		}
		nint num2 = ReadPtr(num + 40);
		nint num3 = ReadPtr(num2);
		nint num4 = ReadPtr(num2 + 8);
		if (num3 == IntPtr.Zero || (long)num4 <= (long)num3)
		{
			return;
		}
		long num5 = ((long)num4 - (long)num3) / 365;
		if (num5 <= 0 || num5 > 200000)
		{
			return;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		for (long num6 = 0L; num6 < num5; num6++)
		{
			nint num7 = num3 + (nint)(num6 * 365);
			string text = ReadUtf16Z(ReadPtr(num7 + 0), 128);
			if (text.Length != 0)
			{
				string text2 = ReadUtf16Z(ReadPtr(num7 + 32), 64);
				if (text2.Length >= 2)
				{
					dictionary[text] = text2.Trim();
				}
			}
		}
		if (dictionary.Count > 0)
		{
			metaToLocalName = dictionary;
		}
	}

	private bool IsPartialAllowed(int idx, int pos, int size, int areaLevel)
	{
		if (!partialMinLevel.TryGetValue(PartialKey(idx, pos + 1, size), out var value))
		{
			return false;
		}
		if (areaLevel > 0)
		{
			return areaLevel >= value;
		}
		return true;
	}

	private static long PartialKey(int rune, int pos1Based, int size)
	{
		return ((long)rune << 16) | ((long)pos1Based << 8) | (uint)size;
	}

	private uint MonolithValueColor(double best, double maxBest, out bool tinted)
	{
		tinted = false;
		if (best <= 0.0)
		{
			return uint.MaxValue;
		}
		float monolithHighlightThreshold = Settings.MonolithHighlightThreshold;
		if (monolithHighlightThreshold > 0f)
		{
			if (best >= (double)monolithHighlightThreshold)
			{
				tinted = true;
				return 4283826005u;
			}
			if (best >= (double)(0.6f * monolithHighlightThreshold))
			{
				tinted = true;
				return 4283826175u;
			}
			return uint.MaxValue;
		}
		if (Settings.ColorMode != RewardColorMode.Off)
		{
			tinted = true;
			return PickHeaderColor(best, maxBest);
		}
		return uint.MaxValue;
	}

	private uint PickHeaderColor(double best, double maxBest)
	{
		if (Settings.ColorMode == RewardColorMode.Absolute)
		{
			return PickColor(best, 0.0);
		}
		if (Settings.ColorMode == RewardColorMode.Relative)
		{
			if (maxBest <= 0.0)
			{
				return uint.MaxValue;
			}
			double num = best / maxBest;
			if (num >= 0.5)
			{
				return 4283826005u;
			}
			if (num <= 0.2)
			{
				return 4282401023u;
			}
			return 4283826175u;
		}
		return uint.MaxValue;
	}

	private static double MedianOfDoubles(List<double> v)
	{
		if (v.Count == 0)
		{
			return 0.0;
		}
		v.Sort();
		int count = v.Count;
		if (count % 2 != 1)
		{
			return (v[count / 2 - 1] + v[count / 2]) * 0.5;
		}
		return v[count / 2];
	}

	private bool TryReadSelectedRecipeId(nint station, out string id)
	{
		id = string.Empty;
		if (station == IntPtr.Zero)
		{
			return false;
		}
		nint num = ReadPtr(station + 96);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		nint num2 = ReadPtr(num);
		if (num2 == IntPtr.Zero)
		{
			return false;
		}
		string text = ReadUtf16Z(num2, 64);
		if (text.Length < 3)
		{
			return false;
		}
		id = text;
		return true;
	}

	private void ResolveGlowRunes(MonoView v, nint station)
	{
		v.GlowRuneLabels.Clear();
		v.GlowSockets.Clear();
		bool showGlowRunes = Settings.ShowGlowRunes;
		bool flag = Settings.DrawMonolithValueOnMap && Settings.ShowChosenRuneOnMap;
		if ((!showGlowRunes && !Settings.RuneChainEnabled && !flag) || station == IntPtr.Zero)
		{
			return;
		}
		nint num = ReadPtr(station + 64);
		nint num2 = ReadPtr(station + 72);
		if (num == IntPtr.Zero || (long)num2 <= (long)num)
		{
			return;
		}
		int num3 = (int)(((long)num2 - (long)num) / 4);
		if (num3 <= 0 || num3 > 16)
		{
			return;
		}
		List<int> list = null;
		if (TryReadSelectedRecipeId(station, out string selId))
		{
			list = monolithRecipes.Find((MonoRecipe r) => string.Equals(r.id, selId, StringComparison.Ordinal))?.runeIdx;
		}
		List<int> runeIdxAtGlow = new List<int>();
		for (int num4 = 0; num4 < num3; num4++)
		{
			if (!TryReadI32(num + num4 * 4, out var val) || val < 0)
			{
				continue;
			}
			if (!v.GlowSockets.Contains(val))
			{
				v.GlowSockets.Add(val);
			}
			if (list != null)
			{
				if (val < list.Count)
				{
					Consider(list[val]);
				}
				continue;
			}
			if (val == v.AnchorPos && v.AnchorIdx >= 0)
			{
				Consider(v.AnchorIdx);
			}
			foreach (MonoRecipe item in v.Offered)
			{
				if (item.runeIdx != null && val < item.runeIdx.Count)
				{
					Consider(item.runeIdx[val]);
				}
			}
		}
		if (!showGlowRunes || runeIdxAtGlow.Count == 0 || !RuneChainHighlightActive(v))
		{
			return;
		}
		List<(string, double)> list2 = new List<(string, double)>();
		foreach (int item2 in runeIdxAtGlow)
		{
			string name = RuneNameByIndex(item2);
			if (name != null)
			{
				double num5 = RuneChainEffMultAt(v.EntityId, name, v.RunesEmpowered);
				if (!(num5 <= 1.0) && !list2.Exists(((string Name, double Mult) x) => string.Equals(x.Name, name, StringComparison.Ordinal)))
				{
					list2.Add((name, num5));
				}
			}
		}
		list2.Sort(((string Name, double Mult) a, (string Name, double Mult) b) => b.Mult.CompareTo(a.Mult));
		for (int num6 = 0; num6 < list2.Count && num6 < 3; num6++)
		{
			v.GlowRuneLabels.Add(list2[num6].Item1);
		}
		void Consider(int ri)
		{
			if (ri >= 0 && !runeIdxAtGlow.Contains(ri))
			{
				runeIdxAtGlow.Add(ri);
			}
		}
	}

	private MapRuneMode ResolveMapRune(MonoView v, out string rune, out uint color)
	{
		rune = string.Empty;
		color = 4283288831u;
		if (string.IsNullOrEmpty(v.SelectedRecipeId))
		{
			return MapRuneMode.None;
		}
		if (!RuneChainHighlightActive(v) || v.GlowSockets.Count == 0)
		{
			return MapRuneMode.None;
		}
		MonoRecipe monoRecipe = monolithRecipes.Find((MonoRecipe r) => string.Equals(r.id, v.SelectedRecipeId, StringComparison.Ordinal));
		if (monoRecipe == null)
		{
			return MapRuneMode.None;
		}
		rune = RuneChainPropagatedRune(v, monoRecipe);
		if (string.IsNullOrEmpty(rune))
		{
			return MapRuneMode.None;
		}
		double num = RuneChainEffMultAt(v.EntityId, rune, v.RunesEmpowered);
		ref uint reference = ref color;
		int num2;
		if (num > 1.0)
		{
			num2 = -11678465;
		}
		else
		{
			num2 = ((num < 1.0) ? (-12566273) : (-6645094));
		}
		reference = (uint)num2;
		if (v.IsRerolled)
		{
			if (!(v.Best > 0.0))
			{
				return MapRuneMode.Replace;
			}
			return MapRuneMode.Append;
		}
		if (!(v.BestOffered > 0.0) || !(v.Best < v.BestOffered))
		{
			return MapRuneMode.None;
		}
		return MapRuneMode.Replace;
	}

	private string GlowRuneLabelForRecipe(string recipeId)
	{
		if (!Settings.ShowGlowRunes || string.IsNullOrEmpty(recipeId))
		{
			return string.Empty;
		}
		MonoView monoView = monolithViews.Find((MonoView v) => v.PanelOpen);
		if (monoView == null || monoView.GlowSockets.Count == 0)
		{
			return string.Empty;
		}
		if (!RuneChainHighlightActive(monoView))
		{
			return string.Empty;
		}
		MonoRecipe monoRecipe = monolithRecipes.Find((MonoRecipe m) => string.Equals(m.id, recipeId, StringComparison.Ordinal));
		if (monoRecipe?.runeIdx == null)
		{
			return string.Empty;
		}
		string text = RuneChainPropagatedRune(monoView, monoRecipe);
		if (!(RuneChainEffMult(text, monoView.RunesEmpowered) > 1.0))
		{
			return string.Empty;
		}
		return text;
	}

	private void ResolveLockedPanelReward()
	{
		lockedPanelMetaId = string.Empty;
		lockedPanelName = string.Empty;
		foreach (MonoView v in monolithViews)
		{
			if (v.PanelOpen && v.IsRerolled && !string.IsNullOrEmpty(v.SelectedRecipeId))
			{
				MonoRecipe monoRecipe = monolithRecipes.Find((MonoRecipe r) => string.Equals(r.id, v.SelectedRecipeId, StringComparison.Ordinal));
				string text = monoRecipe?.reward?.id;
				lockedPanelMetaId = (string.IsNullOrEmpty(text) ? string.Empty : LastMetaSegment(text));
				lockedPanelName = monoRecipe?.reward?.name ?? string.Empty;
				break;
			}
		}
	}

	private bool TryReadI32(nint addr, out int val)
	{
		val = 0;
		if (addr == IntPtr.Zero)
		{
			return false;
		}
		byte[] array = new byte[4];
		if (!ReadProcessMemory(processHandle, addr, array, (uint)array.Length, out var _))
		{
			return false;
		}
		val = BitConverter.ToInt32(array, 0);
		return true;
	}

	private bool TryReadU8(nint addr, out byte val)
	{
		val = 0;
		if (addr == IntPtr.Zero)
		{
			return false;
		}
		byte[] array = new byte[1];
		if (!ReadProcessMemory(processHandle, addr, array, 1u, out var _))
		{
			return false;
		}
		val = array[0];
		return true;
	}

	private void EnsureRuneChainDefaults()
	{
		if (Settings.RuneChainDefaultsVersion < 1)
		{
			(string, float, float, bool)[] runeChainDefaultFixes = RuneChainDefaultFixes;
			for (int i = 0; i < runeChainDefaultFixes.Length; i++)
			{
				(string, float, float, bool) tuple = runeChainDefaultFixes[i];
				string rune = tuple.Item1;
				float item = tuple.Item2;
				float item2 = tuple.Item3;
				bool item3 = tuple.Item4;
				RuneChainEntry runeChainEntry = Settings.RuneChainWeights.Find((RuneChainEntry e) => string.Equals(e.Rune, rune, StringComparison.Ordinal));
				if (runeChainEntry != null && Math.Abs(runeChainEntry.LootMult - item) < 0.0001f)
				{
					runeChainEntry.LootMult = item2;
					runeChainEntry.Avoid = item3;
				}
			}
			Settings.RuneChainDefaultsVersion = 1;
		}
		RuneChainEntry[] defaultRuneChainWeights = DefaultRuneChainWeights;
		foreach (RuneChainEntry d in defaultRuneChainWeights)
		{
			if (!Settings.RuneChainWeights.Exists((RuneChainEntry e) => string.Equals(e.Rune, d.Rune, StringComparison.Ordinal)))
			{
				Settings.RuneChainWeights.Add(new RuneChainEntry
				{
					Rune = d.Rune,
					LootMult = d.LootMult,
					Avoid = d.Avoid
				});
			}
		}
	}

	private RuneChainEntry? RuneChainEntryFor(string rune)
	{
		if (!string.IsNullOrEmpty(rune))
		{
			return Settings.RuneChainWeights.Find((RuneChainEntry e) => string.Equals(e.Rune, rune, StringComparison.Ordinal));
		}
		return null;
	}

	private static bool RuneChainHighlightActive(MonoView v)
	{
		if (v.RecipeMode != 1)
		{
			return v.RecipeMode == 2;
		}
		return true;
	}

	private double RuneChainEffMult(string rune, bool empowered)
	{
		RuneChainEntry runeChainEntry = RuneChainEntryFor(rune);
		if (runeChainEntry == null)
		{
			return 1.0;
		}
		double num = ((empowered || Settings.RuneChainPowerInChain) ? ((double)Math.Max(1f, Settings.RuneChainPowerFactor)) : 1.0);
		return 1.0 + ((double)runeChainEntry.LootMult - 1.0) * num;
	}

	private int RuneChainChargesLeft()
	{
		int num = (expCtrlResolved ? expTotalCharges : Settings.ExpTotalChargesManual);
		int num2 = (expCtrlResolved ? expPlacedFromCtrl : expPlacedFromEntities);
		if (num <= 0)
		{
			return 0;
		}
		return Math.Clamp(num - num2, 0, 64);
	}

	private static Dictionary<string, int> BuildRuneIndex()
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(AllRuneNames.Length, StringComparer.Ordinal);
		for (int i = 0; i < AllRuneNames.Length && i < 64; i++)
		{
			dictionary[AllRuneNames[i]] = i;
		}
		return dictionary;
	}

	private static ulong RuneChainBit(string rune)
	{
		if (!RuneIndexByName.TryGetValue(rune, out var value))
		{
			return 0uL;
		}
		return (ulong)(1L << value);
	}

	private static int RuneChainIdOf(string rune)
	{
		if (!RuneIndexByName.TryGetValue(rune, out var value))
		{
			return -1;
		}
		return value;
	}

	private void RuneChainRouteUplift(MonoView v, out int runeId, out double uplift)
	{
		runeId = -1;
		uplift = 0.0;
		if (!Settings.RuneChainEnabled || v.GlowSockets.Count == 0 || !RuneChainHighlightActive(v))
		{
			return;
		}
		string text = RuneChainLockedRune(v);
		if (!string.IsNullOrEmpty(text))
		{
			runeId = RuneChainIdOf(text);
			uplift = Math.Max(0.0, RuneChainEffMult(text, v.RunesEmpowered) - 1.0);
			return;
		}
		foreach (MonoRecipe item in v.Offered)
		{
			if (item.runeIdx == null)
			{
				continue;
			}
			foreach (int glowSocket in v.GlowSockets)
			{
				if (glowSocket < 0 || glowSocket >= item.runeIdx.Count)
				{
					continue;
				}
				string text2 = RuneNameByIndex(item.runeIdx[glowSocket]);
				if (text2 != null)
				{
					double num = RuneChainEffMult(text2, v.RunesEmpowered) - 1.0;
					if (num > uplift)
					{
						uplift = num;
						runeId = RuneChainIdOf(text2);
					}
				}
			}
		}
	}

	private bool RuneChainIsDuplicate(long monoId, string rune)
	{
		if (string.IsNullOrEmpty(rune))
		{
			return false;
		}
		ulong num = RuneChainBit(rune);
		if (num == 0L)
		{
			return false;
		}
		runeChainLockedBit.TryGetValue(monoId, out var value);
		if ((runeChainLockedMask & ~value & num) != 0L)
		{
			return true;
		}
		if (runeChainActiveMask.TryGetValue(monoId, out var value2))
		{
			return (value2 & num) != 0;
		}
		return false;
	}

	private string RuneChainLockedRune(MonoView v)
	{
		if (string.IsNullOrEmpty(v.SelectedRecipeId) || v.GlowSockets.Count == 0)
		{
			return string.Empty;
		}
		if (!RuneChainHighlightActive(v))
		{
			return string.Empty;
		}
		MonoRecipe monoRecipe = v.Offered.Find((MonoRecipe r) => string.Equals(r.id, v.SelectedRecipeId, StringComparison.Ordinal)) ?? monolithRecipes.Find((MonoRecipe r) => string.Equals(r.id, v.SelectedRecipeId, StringComparison.Ordinal));
		if (monoRecipe?.runeIdx == null)
		{
			return string.Empty;
		}
		string result = string.Empty;
		double num = double.NegativeInfinity;
		foreach (int glowSocket in v.GlowSockets)
		{
			if (glowSocket < 0 || glowSocket >= monoRecipe.runeIdx.Count)
			{
				continue;
			}
			string text = RuneNameByIndex(monoRecipe.runeIdx[glowSocket]);
			if (text != null)
			{
				double num2 = RuneChainEffMult(text, v.RunesEmpowered);
				if (num2 > num)
				{
					num = num2;
					result = text;
				}
			}
		}
		return result;
	}

	private double RuneChainEffMultAt(long monoId, string rune, bool empowered)
	{
		if (!RuneChainIsDuplicate(monoId, rune))
		{
			return RuneChainEffMult(rune, empowered || runeChainPowerUpstream.Contains(monoId));
		}
		return 1.0;
	}

	private double RuneChainDownstreamPacks(int recipeSize, long monoId)
	{
		int num = Math.Max(1, recipeSize);
		if (runeChainWavesAhead.TryGetValue(monoId, out var value))
		{
			return num + value;
		}
		return num + Math.Max(0, runeChainWavesTotal - num);
	}

	private void RuneChainRebuildWavesAhead()
	{
		runeChainWavesAhead.Clear();
		runeChainUpliftAhead.Clear();
		runeChainPowerUpstream.Clear();
		runeChainActiveMask.Clear();
		runeChainLockedBit.Clear();
		runeChainLockedMask = 0uL;
		runeChainWavesTotal = 0;
		foreach (MonoView monolithView in monolithViews)
		{
			if (!monolithView.IsForeign)
			{
				runeChainWavesTotal += RuneChainWavesOf(monolithView);
				ulong num = RuneChainBit(RuneChainLockedRune(monolithView));
				if (num != 0L)
				{
					runeChainLockedBit[monolithView.EntityId] = num;
					runeChainLockedMask |= num;
				}
			}
		}
		if (expSpineAnchorIdx.Count == 0 || expSpinePts.Count == 0)
		{
			return;
		}
		List<MonoView> list = new List<MonoView>();
		foreach (int item in expSpineAnchorIdx)
		{
			if (item < 0 || item >= expSpinePts.Count)
			{
				continue;
			}
			Vector2 value = expSpinePts[item];
			MonoView monoView = null;
			float num2 = float.MaxValue;
			foreach (MonoView monolithView2 in monolithViews)
			{
				if (monolithView2.HasPos && !monolithView2.IsForeign)
				{
					float num3 = Vector2.DistanceSquared(monolithView2.GridPos, value);
					if (num3 < num2)
					{
						num2 = num3;
						monoView = monolithView2;
					}
				}
			}
			if (monoView != null && !(num2 > 16f) && !list.Contains(monoView))
			{
				list.Add(monoView);
			}
		}
		bool flag = false;
		ulong num4 = 0uL;
		foreach (MonoView item2 in list)
		{
			if (flag)
			{
				runeChainPowerUpstream.Add(item2.EntityId);
			}
			runeChainActiveMask[item2.EntityId] = num4;
			string text = RuneChainLockedRune(item2);
			if (string.IsNullOrEmpty(text))
			{
				text = item2.ChainBestRune;
			}
			if (!string.IsNullOrEmpty(text))
			{
				if (string.Equals(text, "Power", StringComparison.Ordinal))
				{
					flag = true;
				}
				num4 |= RuneChainBit(text);
			}
		}
		int num5 = 0;
		double num6 = 0.0;
		for (int num7 = list.Count - 1; num7 >= 0; num7--)
		{
			MonoView monoView2 = list[num7];
			runeChainWavesAhead[monoView2.EntityId] = num5;
			runeChainUpliftAhead[monoView2.EntityId] = num6;
			num5 += RuneChainWavesOf(monoView2);
			string text2 = RuneChainLockedRune(monoView2);
			if (string.IsNullOrEmpty(text2))
			{
				text2 = monoView2.ChainBestRune;
			}
			if (!string.IsNullOrEmpty(text2) && !string.Equals(text2, "Power", StringComparison.Ordinal) && !RuneChainIsDuplicate(monoView2.EntityId, text2))
			{
				num6 += RuneChainExPerWave(text2, empowered: false) * (double)num5;
			}
		}
	}

	private static int RuneChainWavesOf(MonoView v)
	{
		if (v.ExpectedWaves <= 0)
		{
			return Math.Max(1, v.HoleCount);
		}
		return v.ExpectedWaves;
	}

	private double RuneChainEx(string rune, int recipeSize, bool empowered, long monoId)
	{
		if (string.IsNullOrEmpty(rune))
		{
			return 0.0;
		}
		if (RuneChainIsDuplicate(monoId, rune))
		{
			return 0.0;
		}
		bool flag = empowered || runeChainPowerUpstream.Contains(monoId);
		double num = RuneChainExPerWave(rune, flag) * RuneChainDownstreamPacks(recipeSize, monoId);
		if (string.Equals(rune, "Power", StringComparison.Ordinal) && !flag && runeChainUpliftAhead.TryGetValue(monoId, out var value))
		{
			num += ((double)Math.Max(1f, Settings.RuneChainPowerFactor) - 1.0) * value;
		}
		return num;
	}

	private double RuneChainExPerWave(string rune, bool empowered)
	{
		return (double)Settings.RuneChainBaseMonsterEx * (RuneChainEffMult(rune, empowered) - 1.0);
	}

	private string RuneChainPropagatedRune(MonoView v, MonoRecipe rec)
	{
		if (rec.runeIdx == null || v.GlowSockets.Count == 0)
		{
			return string.Empty;
		}
		string result = string.Empty;
		double num = double.NegativeInfinity;
		foreach (int glowSocket in v.GlowSockets)
		{
			if (glowSocket < 0 || glowSocket >= rec.runeIdx.Count)
			{
				continue;
			}
			string text = RuneNameByIndex(rec.runeIdx[glowSocket]);
			if (text != null)
			{
				double num2 = RuneChainEffMultAt(v.EntityId, text, v.RunesEmpowered);
				if (num2 > num)
				{
					num = num2;
					result = text;
				}
			}
		}
		return result;
	}

	private bool TryGetPropagatedRuneForRecipeId(string recipeId, out string rune, out double mult, out bool taken)
	{
		rune = string.Empty;
		mult = 1.0;
		taken = false;
		if (!Settings.RuneChainEnabled || string.IsNullOrEmpty(recipeId))
		{
			return false;
		}
		MonoView monoView = monolithViews.Find((MonoView v) => v.PanelOpen);
		if (monoView == null || monoView.GlowSockets.Count == 0)
		{
			return false;
		}
		if (!RuneChainHighlightActive(monoView))
		{
			return false;
		}
		MonoRecipe monoRecipe = monolithRecipes.Find((MonoRecipe m) => string.Equals(m.id, recipeId, StringComparison.Ordinal));
		if (monoRecipe == null)
		{
			return false;
		}
		rune = RuneChainPropagatedRune(monoView, monoRecipe);
		if (string.IsNullOrEmpty(rune))
		{
			return false;
		}
		taken = RuneChainIsDuplicate(monoView.EntityId, rune) && RuneChainEffMult(rune, monoView.RunesEmpowered) > 1.0;
		mult = RuneChainEffMultAt(monoView.EntityId, rune, monoView.RunesEmpowered);
		return true;
	}

	private void RuneChainResolveBest(MonoView v)
	{
		v.ChainBestEx = 0.0;
		v.ChainBestRune = string.Empty;
		v.ChainBestRecipeId = string.Empty;
		v.BestCombined = v.Best;
		v.ExpectedWaves = RuneChainExpectedWaves(v);
		if (!Settings.RuneChainEnabled || v.GlowSockets.Count == 0 || v.Offered.Count == 0 || !RuneChainHighlightActive(v))
		{
			return;
		}
		double num = double.NegativeInfinity;
		foreach (MonoRecipe item in v.Offered)
		{
			string text = RuneChainPropagatedRune(v, item);
			double num2 = (string.IsNullOrEmpty(text) ? 0.0 : RuneChainEx(text, item.size, v.RunesEmpowered, v.EntityId));
			double num3 = 0.0;
			if (item.reward != null && !string.IsNullOrEmpty(item.reward.name) && priceCache.TryGetExaltedPrice(item.reward.name, out var exaltedPrice) && exaltedPrice > 0.0)
			{
				num3 = exaltedPrice * (double)Math.Max(1, item.rewardCount);
			}
			double num4 = num3 + num2;
			if (num4 > num)
			{
				num = num4;
				v.ChainBestEx = num2;
				v.ChainBestRune = text;
				v.ChainBestRecipeId = item.id;
			}
		}
		if (num > double.NegativeInfinity)
		{
			v.BestCombined = num;
		}
		MonoRecipe monoRecipe = v.Offered.Find((MonoRecipe r) => string.Equals(r.id, v.ChainBestRecipeId, StringComparison.Ordinal));
		if (monoRecipe != null && monoRecipe.size > 0)
		{
			v.ExpectedWaves = monoRecipe.size;
		}
	}

	private int RuneChainExpectedWaves(MonoView v)
	{
		if (!string.IsNullOrEmpty(v.SelectedRecipeId))
		{
			MonoRecipe monoRecipe = monolithRecipes.Find((MonoRecipe r) => string.Equals(r.id, v.SelectedRecipeId, StringComparison.Ordinal));
			if (monoRecipe != null && monoRecipe.size > 0)
			{
				return monoRecipe.size;
			}
		}
		return Math.Max(1, v.HoleCount);
	}

	private void DrawRuneChainSection()
	{
		if (ImGui.CollapsingHeader(Loc.Title("runechain.header", "Rune settings", "rh_runechain_header")))
		{
			ImGui.Spacing();
			ImGui.Indent();
			DrawRuneChainBody();
			ImGui.Unindent();
		}
	}

	private void DrawRuneChainBody()
	{
		RunecraftHelperSettings settings = Settings;
		EnsureRuneChainDefaults();
		ImGui.TextDisabled(L("runechain.enable_hint", "The gold-framed socket marks the rune that propagates to every pack unearthed LATER in\nthe chain, and buffing those monsters raises their drops. In the panel the GREEN frame\nkeeps meaning \"most valuable reward\"; an AMBER frame around a rune name marks the\nstrongest rune this monolith can propagate. Two separate calls, not one merged number."));
		ImGui.InputFloat(L("runechain.base_ex", "Loot per monster pack (ex)"), ref settings.RuneChainBaseMonsterEx, 0.5f, 2f, "%.2f");
		if (settings.RuneChainBaseMonsterEx < 0f)
		{
			settings.RuneChainBaseMonsterEx = 0f;
		}
		ImGui.TextDisabled(L("runechain.base_ex_hint", "Expected drop value of ONE pack of Runic monsters. The chain value scales linearly with\nthis, so it is the main calibration knob — measure it, don't trust the default."));
		ImGui.Separator();
		ImGui.Spacing();
		ImGui.TextDisabled(L("runechain.table_hint", "Loot multiplier per propagated rune, and the same weight as the ex it adds to ONE buffed\nwave (edit either — they are one number). 1.00× / 0 ex = no loot effect (pure danger); below\n1.00 is a net cost (Wisdom buys experience with a slot a loot rune could use).\nMagnitudes are server-side, so calibrate the ex column — it is the half you can measure."));
		DrawRuneChainTable();
	}

	private void DrawRuneChainTable()
	{
		List<RuneChainEntry> runeChainWeights = Settings.RuneChainWeights;
		string removeKey = null;
		if (ImGui.BeginTable("runechain", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY, new Vector2(0f, (float)Math.Min(runeChainWeights.Count + 1, 12) * ImGui.GetFrameHeightWithSpacing())))
		{
			ImGui.TableSetupColumn("符文", ImGuiTableColumnFlags.WidthFixed, 110f);
			ImGui.TableSetupColumn("掉落倍率 ×", ImGuiTableColumnFlags.WidthFixed, 90f);
			ImGui.TableSetupColumn("每波崇高石", ImGuiTableColumnFlags.WidthFixed, 92f);
			ImGui.TableSetupColumn("避开", ImGuiTableColumnFlags.WidthFixed, 50f);
			ImGui.TableSetupColumn("效果", ImGuiTableColumnFlags.WidthStretch);
			ImGui.TableSetupColumn("##rm", ImGuiTableColumnFlags.WidthFixed, 26f);
			ImGui.TableSetupScrollFreeze(0, 1);
			ImGui.TableHeadersRow();
			foreach (RuneChainEntry e in runeChainWeights)
			{
				ImGui.TableNextRow();
				ImGui.PushID(e.Rune);
				ImGui.TableSetColumnIndex(0);
				ImGui.AlignTextToFramePadding();
				if (e.Avoid)
				{
					ImGui.TextColored(ColorAvoidRuneText, e.Rune);
				}
				else
				{
					ImGui.TextUnformatted(e.Rune);
				}
				ImGui.TableSetColumnIndex(1);
				ImGui.SetNextItemWidth(70f);
				float v = e.LootMult;
				if (ImGui.InputFloat("##m", ref v, 0f, 0f, "%.2f"))
				{
					e.LootMult = Math.Clamp(v, 0f, 10f);
				}
				ImGui.TableSetColumnIndex(2);
				ImGui.SetNextItemWidth(70f);
				float num = Math.Max(0.01f, Settings.RuneChainBaseMonsterEx);
				float v2 = (e.LootMult - 1f) * num;
				if (ImGui.InputFloat("##ex", ref v2, 0f, 0f, "%.1f"))
				{
					e.LootMult = Math.Clamp(1f + v2 / num, 0f, 10f);
				}
				ImGui.TableSetColumnIndex(3);
				bool v3 = e.Avoid;
				if (ImGui.Checkbox("##av", ref v3))
				{
					e.Avoid = v3;
				}
				ImGui.TableSetColumnIndex(4);
				ImGui.AlignTextToFramePadding();
				ImGui.TextDisabled(RuneEffects.TryGetValue(e.Rune, out string value) ? value : string.Empty);
				ImGui.TableSetColumnIndex(5);
				if (Array.FindIndex(DefaultRuneChainWeights, (RuneChainEntry d) => string.Equals(d.Rune, e.Rune, StringComparison.Ordinal)) < 0)
				{
					if (ImGui.SmallButton("×"))
					{
						removeKey = e.Rune;
					}
					if (ImGui.IsItemHovered())
					{
						ImGui.SetTooltip("从表格移除");
					}
				}
				ImGui.PopID();
			}
			ImGui.EndTable();
		}
		if (removeKey != null)
		{
			runeChainWeights.RemoveAll((RuneChainEntry runeChainEntry) => string.Equals(runeChainEntry.Rune, removeKey, StringComparison.Ordinal));
		}
		if (ImGui.BeginCombo("添加符文##rc", "+ 添加…", ImGuiComboFlags.HeightLarge))
		{
			string[] allRuneNames = AllRuneNames;
			foreach (string name in allRuneNames)
			{
				if (!runeChainWeights.Exists((RuneChainEntry runeChainEntry) => string.Equals(runeChainEntry.Rune, name, StringComparison.Ordinal)))
				{
					string text = (RuneEffects.TryGetValue(name, out string value2) ? value2 : string.Empty);
					if (ImGui.Selectable(name + "  —  " + text))
					{
						runeChainWeights.Add(new RuneChainEntry
						{
							Rune = name,
							LootMult = 1f
						});
					}
				}
			}
			ImGui.EndCombo();
		}
		if (ImGui.SmallButton(L("runechain.reset", "Reset to tier-list defaults")))
		{
			runeChainWeights.Clear();
			EnsureRuneChainDefaults();
		}
	}
}
