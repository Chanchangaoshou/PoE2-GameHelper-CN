namespace EssenceDetector
{
    using System.Collections.Generic;
    using System.Numerics;
    using GameHelper.Plugin;

    /// <summary>
    ///     Persistent settings for EssenceDetector, saved under config/settings.txt.
    /// </summary>
    public sealed class EssenceDetectorSettings : IPSettings
    {
        public bool Enabled = true;
        public bool Locked = false;
        public bool AutoResizeLockedWindow = true;
        public bool HideWhenNotInGame = true;
        public bool HideInTownOrHideout = true;
        public bool HideWhenSkillTreeOpen = true;
        public bool HideWhenNoEssence = false;

        // Default top-left corner anchor so Essence mods & Beast Spirit are always visible at a glance.
        public Vector2 WindowPos = new(18f, 18f);
        public Vector2 WindowSize = new(460f, 260f);
        public float LockedWindowWidth = 460f;
        public float OverlayFontScale = 0.90f;
        public float MarkerFontScale = 0.85f;
        public Vector4 BackgroundColor = new(0.05f, 0.07f, 0.10f, 0.86f);

        public Vector4 FoundBannerColor = new(0.20f, 0.96f, 0.86f, 1.0f);
        public Vector4 NotFoundBannerColor = new(0.95f, 0.42f, 0.42f, 1.0f);
        public Vector4 ScanningBannerColor = new(1.0f, 0.82f, 0.30f, 1.0f);
        public Vector4 EssenceModColor = new(0.38f, 0.90f, 1.0f, 1.0f);
        public Vector4 HighlightModColor = new(1.0f, 0.86f, 0.20f, 1.0f);
        public Vector4 WarningModColor = new(1.0f, 0.38f, 0.38f, 1.0f);
        public Vector4 BeastSpiritColor = new(0.45f, 0.98f, 0.55f, 1.0f);
        public Vector4 MapMarkerColor = new(0.15f, 0.95f, 1.0f, 1.0f);
        public Vector4 WorldLineColor = new(0.15f, 0.95f, 1.0f, 0.85f);

        public bool EnablePreloadDetection = true;
        public bool EnableSleepingScan = true;
        public bool ScanSleepingMonstersForEssenceMods = true;
        public bool AssociateNearbyRareMonstersWithMonolith = true;
        public float MonolithMonsterLinkRadius = 20f;
        public bool EnableTgtTileScan = true;
        public float SleepingScanIntervalSeconds = 2.0f;

        public bool ShowEssenceTypes = true;
        public bool ShowEntityList = true;
        public bool ShowAllEssenceMods = true;
        public bool ShowRawModId = true;
        public bool ShowBeastSpiritReservation = true;
        public bool HidePureMonolithWhenMonsterFound = true;
        public bool ShowSourceBreakdown = true;
        public bool ShowAreaTimer = true;

        public bool DrawOnLargeMap = true;
        public bool DrawLargeMapGuideLine = true;
        public float LargeMapMarkerRadius = 8f;
        public float LargeMapScaleMultiplier = 1.0f;
        public float LargeMapXOffset = 0f;
        public float LargeMapYOffset = 0f;

        public bool DrawWorldMarker = true;
        public bool DrawWorldGuideLine = true;
        public float WorldMarkerRadius = 22f;

        public bool PlayBeepOnFirstDetect = false;

        /// <summary>
        ///     Extra case-insensitive substrings treated as Essence hits in preloads / entities / tiles.
        /// </summary>
        public List<string> CustomIncludeKeywords = new();

        /// <summary>
        ///     Extra case-insensitive substrings excluded from Essence matching.
        /// </summary>
        public List<string> CustomExcludeKeywords = new();

        /// <summary>
        ///     Rare monster mod substrings highlighted in gold in the top-left overlay.
        /// </summary>
        public List<string> HighlightModKeywords = new()
        {
            "Haste",
            "MonsterAuraSpeed",
            "IncreasedSpeedAura",
            "PhysicalDamageAura",
            "MonsterAuraPhysical",
            "AlwaysShock",
            "AllDamageCanShock",
            "Shock",
            "ExtraCrits",
            "MonsterExtraCrit",
            "Critical",
            "Frenzy",
            "TemporalAura",
            "TemporalBubble",
            "TimeBubble",
            "EnergyShieldAura",
            "MonsterAuraEnergyShield",
            "LifeRegen",
            "AlliesRegen",
        };
    }
}
