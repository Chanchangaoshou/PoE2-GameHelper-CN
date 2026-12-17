namespace EssenceDetector
{
    using System;
    using System.Collections.Generic;
    using System.Numerics;

    /// <summary>
    ///     Which memory source reported an Essence hit.
    /// </summary>
    [Flags]
    public enum EssenceDetectionSource
    {
        None = 0,
        Preload = 1 << 0,
        TgtTile = 1 << 1,
        SleepingEntity = 1 << 2,
        AwakeEntity = 1 << 3,
    }

    /// <summary>
    ///     Snapshot of a single detected Essence monolith or Essence-imprisoned monster.
    /// </summary>
    public sealed class DetectedEssenceEntity
    {
        public uint EntityId { get; init; }
        public string MetadataPath { get; init; } = string.Empty;
        public string ShortName { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string MinimapIconName { get; init; } = string.Empty;
        public string RarityName { get; init; } = string.Empty;
        public EssenceDetectionSource Source { get; init; }
        public bool IsMonster { get; init; }
        public bool IsBeast { get; init; }
        public string MonsterCategoryLabel { get; init; } = string.Empty;
        public bool IsFrozenInMonolith { get; init; }
        public bool IsAlive { get; init; } = true;
        public bool AssociatedByMonolithProximity { get; init; }

        public bool IsSpiritKnown { get; init; }
        public double? BaseSpiritReservationPercent { get; init; }
        public double? EffectiveSpiritReservationPercent { get; init; }
        public string SpiritSource { get; init; } = string.Empty;

        public Vector2 GridPosition { get; init; }
        public Vector3 WorldPosition { get; init; }
        public float TerrainHeight { get; init; }
        public float DistanceToPlayerGrid { get; init; }
        public string DirectionLabel { get; init; } = string.Empty;

        public List<string> EssenceLabels { get; init; } = new();
        public List<FormattedModEntry> EssenceMods { get; init; } = new();
        public List<FormattedModEntry> HighlightedMods { get; init; } = new();
        public List<FormattedModEntry> OtherMods { get; init; } = new();
        public List<string> AllRawModIds { get; init; } = new();
        public string MatchReason { get; init; } = string.Empty;

        public int TotalModCount => this.EssenceMods.Count + this.HighlightedMods.Count + this.OtherMods.Count;
    }

    /// <summary>
    ///     Player Spirit / Companion reservation modifiers read from player's Stats component.
    /// </summary>
    public readonly record struct PlayerReservationProfile(
        int CompanionReservationEfficiencyPercent,
        int GlobalSpiritReservationEfficiencyPercent,
        int CompanionReservationModifierPercent)
    {
        public int TotalEfficiencyPercent => this.CompanionReservationEfficiencyPercent + this.GlobalSpiritReservationEfficiencyPercent;
    }

    /// <summary>
    ///     Whole-area Essence detection snapshot computed from preloads, TGT tiles,
    ///     sleeping entities, and awake entities (works in both Campaign Acts and Endgame Maps).
    /// </summary>
    public sealed class AreaEssenceSnapshot
    {
        public string AreaId { get; init; } = string.Empty;
        public string AreaName { get; init; } = string.Empty;
        public string AreaHash { get; init; } = string.Empty;
        public int AreaAct { get; init; }
        public int AreaLevel { get; init; }
        public bool IsEndgameMap { get; init; }
        public bool PreloadsReady { get; init; }
        public int TotalPreloadsScanned { get; init; }
        public int LastSleepingEntitiesScanned { get; init; }
        public PlayerReservationProfile PlayerReservation { get; init; }
        public EssenceDetectionSource ActiveSources { get; init; }
        public bool HasEssence => this.ActiveSources != EssenceDetectionSource.None;
        public List<string> DetectedEssenceTypes { get; init; } = new();
        public List<string> MatchedPreloadPaths { get; init; } = new();
        public List<string> MatchedTgtTiles { get; init; } = new();
        public List<Vector2> TgtTileLocations { get; init; } = new();
        public List<DetectedEssenceEntity> Entities { get; init; } = new();
    }
}
