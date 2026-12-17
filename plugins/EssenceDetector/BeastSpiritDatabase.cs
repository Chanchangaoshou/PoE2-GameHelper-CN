namespace EssenceDetector
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;

    /// <summary>
    ///     Lookup result for a tamable Beast's Spirit Reservation percentage.
    /// </summary>
    public sealed class BeastSpiritLookupResult
    {
        public bool IsKnown { get; init; }
        public string DisplayName { get; init; } = string.Empty;
        public double? BaseSpiritPercent { get; init; }
        public double? EffectiveSpiritPercent { get; init; }
        public int? LifeMultiplierPercent { get; init; }
        public string Source { get; init; } = string.Empty;
    }

    /// <summary>
    ///     Database and calculator for PoE 2 1.0 Tame Beast Spirit Reservation percentages.
    ///     Verified PoE 2 formula across PoE2DB beast entries:
    ///       BaseSpiritPercent = Math.Floor(10.0 * Math.Sqrt(lifeMultiplierPercent)) * 0.3
    ///     Entries without verified data return IsKnown = false rather than guessing.
    ///     Supports hot-reloading extra entries from beast_spirit.tsv in the plugin folder.
    /// </summary>
    public sealed class BeastSpiritDatabase
    {
        private sealed record BeastEntry(
            string PathPrefixLower,
            string DisplayName,
            double BaseSpiritPercent,
            int? LifeMultiplierPercent,
            string Source);

        // Verified against PoE 2 1.0 MonsterCategories.tsv paths + PoE2DB Companion/Tame Beast data.
        // Ordered with more specific prefixes matched first via Lookup().
        private static readonly BeastEntry[] BuiltInEntries =
        {
            // Act 4 Whakapanu Island & Coast crabs
            new("metadata/monsters/crabmonsters/crabcoconut", "椰子蟹 (Coconut Crab)", 24.0, 65, "PoE2DB"),
            new("metadata/monsters/quillcrab/quillcrabbig", "巨型刺针巨蟹 (Large Quill Crab)", 27.6, 85, "PoE2DB"),
            new("metadata/monsters/quillcrab/quillcrab", "刺针巨蟹 / 飞刺蟹 (Quill Crab)", 24.9, 70, "PoE2DB"),

            // Low-reservation insects, swarms, grubs, leapers, apes
            new("metadata/monsters/hatchling/hatchling", "幼兽 (Hatchling)", 9.3, 10, "PoE2DB"),
            new("metadata/monsters/jellfishnettler/jellyfishnettlersmall", "发光水母 (Luminous Jellyfish)", 13.2, 20, "PoE2DB"),
            new("metadata/monsters/antcarriermonster/attachments/antroach", "蚁蟑 (Ant Roach)", 20.1, 45, "PoE2DB"),
            new("metadata/monsters/plagueswarm/blooddrone", "嗜血黄蜂 / 血蜂 (Bloodthief Wasp)", 21.0, 50, "PoE2DB"),
            new("metadata/monsters/plagueswarm/plagueswarm", "瘟疫虫群 / 蜂拥黄蜂 (Plague Swarm)", 24.9, 70, "PoE2DB"),
            new("metadata/monsters/plagueswarm/twilightorderplagueswarm", "暮光瘟疫虫群 (Twilight Plague Swarm)", 24.9, 70, "PoE2DB"),
            new("metadata/monsters/huhugrub/huhugrublarvae", "血肉幼虫 / 腐肉幼虫 (Flesh Larva)", 23.1, 60, "PoE2DB"),
            new("metadata/monsters/sandleaper02/desertleaper1", "峭壁跃者 (Crag Leaper)", 23.1, 60, "PoE2DB"),
            new("metadata/monsters/monkeys/bramble/bramblemonkey", "荆棘猿 (Bramble Ape)", 24.9, 70, "PoE2DB"),
            new("metadata/monsters/gullcarrion/gullcarrion", "腐肉海鸥 (Carrion Gull)", 24.9, 70, "PoE2DB"),
            new("metadata/monsters/ratmonster/ratmonster", "下水道老鼠 (Sewer Rat)", 25.8, 75, "PoE2DB"),

            // Medium / High reservation meta beasts & bosses
            new("metadata/monsters/hyenamonster/hyenamonster", "土狼 (Hyena)", 30.0, 100, "PoE2DB"),
            new("metadata/monsters/mantisrat/mantisrat", "螳螂鼠 (Mantis Rat)", 30.0, 100, "PoE2DB"),
            new("metadata/monsters/stonebackrhoa/", "石背罗亚 (Stoneback Rhoa)", 30.0, 100, "PoE2DB"),
            new("metadata/monsters/gorecharger/gorecharger", "恐牙野猪 (Diretusk Boar)", 39.0, 170, "PoE2DB"),
            new("metadata/monsters/leagueincursionnew/thaumaturge/gorechargerexperiment", "实验恐牙野猪 (GoreCharger)", 39.0, 170, "PoE2DB"),
            new("metadata/monsters/plaguebringer/plaguebringer", "疫源收割者 (Plague Harvester)", 42.3, 200, "PoE2DB"),
            new("metadata/monsters/plaguebringer/twilightorderplaguebringer", "暮光疫源收割者 (Twilight Plague Harvester)", 42.3, 200, "PoE2DB"),
            new("metadata/monsters/antlion", "蚁狮 (Antlion Charger)", 42.3, 200, "PoE2DB"),
            new("metadata/monsters/quadrilla/quadrillaboss", "猿神 / 碎颅者·泽寇亚 (Silverfist / Zekoa)", 47.4, 250, "PoE2DB"),
            new("metadata/monsters/quadrilla/quadrilla", "四手猩猩 (Quadrilla)", 42.3, 200, "PoE2DB"),
            new("metadata/monsters/conquerors/factionless/quadrillaconquerors", "四手猩猩 (Quadrilla)", 42.3, 200, "PoE2DB"),
            new("metadata/monsters/leagueincursionnew/viperlegionbarracks/quadrilla", "四手猩猩 (Quadrilla)", 42.3, 200, "PoE2DB"),
        };

        private readonly object syncLock = new();
        private List<BeastEntry> customEntries = new();
        private int loadedCustomCount;

        public int BuiltInCount => BuiltInEntries.Length;

        public int CustomCount
        {
            get
            {
                lock (this.syncLock)
                {
                    return this.loadedCustomCount;
                }
            }
        }

        /// <summary>
        ///     Exact verified PoE 2 formula: floor(10 * sqrt(lifeMultiplierPercent)) * 0.3%.
        /// </summary>
        public static double ComputeBaseSpiritPercentFromLifeMultiplier(int lifeMultiplierPercent)
        {
            if (lifeMultiplierPercent <= 0)
            {
                return 0.0;
            }

            return Math.Round(Math.Floor(10.0 * Math.Sqrt(lifeMultiplierPercent)) * 0.3, 1, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        ///     Computes estimated effective Spirit Reservation % after player's Companion/Spirit Reservation
        ///     Efficiency and Companion Reservation % modifiers.
        ///     Formula: basePct * (1 + companionReservationMod / 100) / (1 + totalEfficiency / 100).
        /// </summary>
        public static double ComputeEffectiveSpiritPercent(
            double baseSpiritPercent,
            int totalReservationEfficiencyPercent,
            int companionReservationModifierPercent = 0)
        {
            if (!double.IsFinite(baseSpiritPercent) || baseSpiritPercent <= 0)
            {
                return 0.0;
            }

            var mult = Math.Max(0.0, 1.0 + (companionReservationModifierPercent / 100.0));
            var denom = 1.0 + (totalReservationEfficiencyPercent / 100.0);
            if (denom <= 0.05)
            {
                denom = 0.05;
            }

            return Math.Round((baseSpiritPercent * mult) / denom, 1, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        ///     Loads optional user/exported overrides from beast_spirit.tsv in the plugin folder.
        ///     Format per line: MetadataPath&lt;TAB&gt;DisplayName&lt;TAB&gt;BaseSpiritPercent[&lt;TAB&gt;LifeMultiplierPercent]
        /// </summary>
        public int LoadCustomTsv(string filePath)
        {
            var parsed = new List<BeastEntry>();
            if (File.Exists(filePath))
            {
                foreach (var rawLine in File.ReadLines(filePath))
                {
                    var line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                    {
                        continue;
                    }

                    var cols = line.Split('\t');
                    if (cols.Length < 3)
                    {
                        continue;
                    }

                    var key = EssenceMatcher.NormalizePath(cols[0]);
                    var name = cols[1].Trim();
                    if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    var pctText = cols[2].Trim().TrimEnd('%');
                    if (!double.TryParse(pctText, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct) ||
                        !double.IsFinite(pct) || pct <= 0 || pct > 100)
                    {
                        continue;
                    }

                    int? lifeMult = null;
                    if (cols.Length >= 4 &&
                        int.TryParse(cols[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var lm) &&
                        lm > 0)
                    {
                        lifeMult = lm;
                    }

                    parsed.Add(new BeastEntry(key, name, Math.Round(pct, 1), lifeMult, "beast_spirit.tsv"));
                }
            }

            // Sort longest prefix first so specific variants override base families.
            parsed.Sort((a, b) => b.PathPrefixLower.Length.CompareTo(a.PathPrefixLower.Length));

            lock (this.syncLock)
            {
                this.customEntries = parsed;
                this.loadedCustomCount = parsed.Count;
            }

            return parsed.Count;
        }

        /// <summary>
        ///     Looks up a monster's verified Tame Beast Spirit Reservation %.
        ///     Custom TSV overrides take precedence over built-in PoE2DB entries.
        /// </summary>
        public BeastSpiritLookupResult Lookup(
            string? entityMetadataPath,
            int playerTotalReservationEfficiencyPercent,
            int playerCompanionReservationModifierPercent = 0)
        {
            var norm = EssenceMatcher.NormalizePath(entityMetadataPath);
            if (string.IsNullOrEmpty(norm))
            {
                return new BeastSpiritLookupResult { IsKnown = false, Source = "未收录" };
            }

            BeastEntry? hit = null;
            lock (this.syncLock)
            {
                hit = FindBestMatch(norm, this.customEntries);
            }

            hit ??= FindBestMatch(norm, BuiltInEntries);

            if (hit == null)
            {
                return new BeastSpiritLookupResult
                {
                    IsKnown = false,
                    DisplayName = EssenceMatcher.ExtractShortEntityName(entityMetadataPath),
                    Source = "未收录",
                };
            }

            double? effective = null;
            if (playerTotalReservationEfficiencyPercent != 0 || playerCompanionReservationModifierPercent != 0)
            {
                effective = ComputeEffectiveSpiritPercent(
                    hit.BaseSpiritPercent,
                    playerTotalReservationEfficiencyPercent,
                    playerCompanionReservationModifierPercent);
            }

            return new BeastSpiritLookupResult
            {
                IsKnown = true,
                DisplayName = hit.DisplayName,
                BaseSpiritPercent = hit.BaseSpiritPercent,
                EffectiveSpiritPercent = effective,
                LifeMultiplierPercent = hit.LifeMultiplierPercent,
                Source = hit.Source,
            };
        }

        private static BeastEntry? FindBestMatch(string normalizedPath, IReadOnlyList<BeastEntry> entries)
        {
            BeastEntry? best = null;
            var bestLen = -1;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (normalizedPath.StartsWith(entry.PathPrefixLower, StringComparison.Ordinal) ||
                    normalizedPath.Contains(entry.PathPrefixLower, StringComparison.Ordinal))
                {
                    if (entry.PathPrefixLower.Length > bestLen)
                    {
                        best = entry;
                        bestLen = entry.PathPrefixLower.Length;
                    }
                }
            }

            return best;
        }
    }
}
