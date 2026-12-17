namespace EssenceDetector
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    ///     Categorized and translated monster / Essence modifier entry for HUD display.
    /// </summary>
    public sealed class FormattedModEntry
    {
        public string RawId { get; init; } = string.Empty;
        public string DisplayLabel { get; init; } = string.Empty;
        public string ValueSuffix { get; init; } = string.Empty;
        public bool IsEssenceMod { get; init; }
        public bool IsHighlighted { get; init; }
        public bool IsWarningMod { get; init; }

        public string RenderText(bool includeRawId)
        {
            var sb = new StringBuilder(this.DisplayLabel);
            if (!string.IsNullOrEmpty(this.ValueSuffix))
            {
                sb.Append(' ').Append(this.ValueSuffix);
            }

            if (includeRawId &&
                !string.IsNullOrEmpty(this.RawId) &&
                !string.Equals(this.DisplayLabel, this.RawId, StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(" [").Append(this.RawId).Append(']');
            }

            return sb.ToString();
        }
    }

    /// <summary>
    ///     Pure translator and classifier for PoE 2 monster rare modifiers and Essence modifiers
    ///     read from ObjectMagicProperties.Mods.
    /// </summary>
    public static class MonsterModTranslator
    {
        private static readonly (string Pattern, string Label, bool IsWarning)[] KnownModRules =
        {
            // High-value companion / aura mods
            ("monsterauraspeed", "迅捷光环 (攻速/施速/移速)", false),
            ("increasedspeedaura", "迅捷光环 (攻速/施速/移速)", false),
            ("hasteaura", "迅捷光环 (攻速/施速/移速)", false),
            ("hasted", "自身迅捷 (非光环)", false),
            ("physicaldamageaura", "额外物理伤害光环", false),
            ("monsterauraphysical", "额外物理伤害光环", false),
            ("monsterauraelemental", "元素伤害光环", false),
            ("monsterauraenergyshield", "额外能量护盾光环", false),
            ("energyshieldaura", "额外能量护盾光环", false),
            ("monsterauraliferegen", "附近友方生命回复光环", false),
            ("alliesregen", "附近友方生命回复", false),
            ("monsterauraresists", "元素抗性光环", false),
            ("elementalresistanceaura", "元素抗性光环", false),
            ("chaosresistanceaura", "混沌抗性光环", false),
            ("monsterauraaccuracy", "精准光环", false),
            ("monsterauracrit", "暴击光环", false),
            ("temporalaura", "时间泡泡 / 缓行之域", false),
            ("temporalbubble", "时间泡泡 / 缓行之域", false),
            ("timebubble", "时间泡泡 / 缓行之域", false),
            ("invulnerabilityaura", "无敌光环 [避坑:易使忠诚失效]", true),
            ("cannotdie", "友军不死光环 [避坑]", true),
            ("proxshield", "近身护盾 (Proximity Shield)", false),
            ("proximityshield", "近身护盾 (Proximity Shield)", false),

            // Ailment & critical & charge mods
            ("alldamagecanshock", "所有伤害造成感电", false),
            ("alwaysshock", "必定感电", false),
            ("shocking", "感电强化", false),
            ("alldamagecanignite", "所有伤害造成点燃", false),
            ("alwaysignite", "必定点燃", false),
            ("alldamagecanchill", "所有伤害造成冰缓", false),
            ("alwaysfreeze", "必定冰冻", false),
            ("alldamagecanpoison", "所有伤害造成中毒", false),
            ("alwayspoison", "必定中毒", false),
            ("alwaysbleed", "必定流血", false),
            ("extracrits", "额外暴击", false),
            ("monsterextracrit", "额外暴击", false),
            ("monstercrit", "暴击率/暴伤强化", false),
            ("frenzy", "狂怒球 / 狂怒", false),
            ("powercharge", "暴击球 (Power Charge)", false),
            ("endurancecharge", "耐力球 (Endurance Charge)", false),
            ("souleater", "噬魂者 (Soul Eater)", false),
            ("manasiphoner", "魔力虹吸环 (Mana Siphoner)", true),
            ("siphoner", "虹吸环", false),

            // Common damage / defense rare mods
            ("extraphysical", "额外物理伤害", false),
            ("extrafire", "额外火焰伤害", false),
            ("extracold", "额外冰冷伤害", false),
            ("extralightning", "额外闪电伤害", false),
            ("extrachaos", "额外混沌伤害", false),
            ("extralife", "额外生命", false),
            ("extraenergyshield", "额外能量护盾", false),
            ("armoured", "护甲强化", false),
            ("evasive", "闪避强化", false),
            ("resistant", "抗性强化", false),
            ("fireresistant", "火焰抗性", false),
            ("coldresistant", "冰冷抗性", false),
            ("lightningresistant", "闪电抗性", false),
            ("chaosresistant", "混沌抗性", false),
            ("regenerating", "生命回复", false),
            ("leech", "生命偷取", false),
            ("hexproof", "免疫诅咒", false),
            ("unstoppable", "不可阻挡 / 免控", false),
            ("stunimmune", "免疫眩晕", false),
            ("fastattack", "快速攻击", false),
            ("fastmove", "快速移动", false),
            ("multistrike", "多重打击 / 额外攻击", false),
            ("multipleprojectiles", "多重投射物", false),
            ("volatile", "死后爆裂球 (Volatile)", true),
            ("corpseexplode", "尸体爆炸", true),
            ("mirage", "分身 / 幻影", false),
            ("clone", "分身 / 克隆", false),
            ("minion", "召唤随从", false),
            ("hinder", "缓速 / 阻碍", false),
            ("maim", "瘫痪 (Maim)", false),
            ("bleed", "流血", false),
            ("poison", "中毒", false),
            ("ignite", "点燃", false),
            ("chill", "冰缓", false),
            ("freeze", "冰冻", false),
            ("shock", "感电", false),
            ("armourbreak", "破甲", false),
            ("culling", "斩杀", false),
            ("execute", "低血斩杀", false),
            ("shroudwalker", "迷雾之体 / 闪现突袭", false),
            ("flicker", "闪现突袭", false),
            ("thorns", "荆棘反伤", false),
        };

        /// <summary>
        ///     Translates and classifies a raw list of (modId, (value0, value1)) tuples read from
        ///     ObjectMagicProperties.Mods into structured HUD display entries.
        /// </summary>
        public static List<FormattedModEntry> FormatMods(
            IEnumerable<(string name, (float value0, float value1) values)>? rawMods,
            IReadOnlyList<string>? highlightKeywords)
        {
            var result = new List<FormattedModEntry>();
            if (rawMods == null)
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (rawName, values) in rawMods)
            {
                if (string.IsNullOrWhiteSpace(rawName))
                {
                    continue;
                }

                var trimmed = rawName.Trim();
                if (!seen.Add(trimmed))
                {
                    continue;
                }

                var isEssenceMod = EssenceMatcher.IsEssenceModName(trimmed);
                var isHighlighted = MatchesAnyKeyword(trimmed, highlightKeywords);
                var (label, isWarning) = TranslateSingleMod(trimmed, isEssenceMod);

                result.Add(new FormattedModEntry
                {
                    RawId = trimmed,
                    DisplayLabel = label,
                    ValueSuffix = FormatValues(values.value0, values.value1),
                    IsEssenceMod = isEssenceMod,
                    IsHighlighted = isHighlighted,
                    IsWarningMod = isWarning,
                });
            }

            return result;
        }

        /// <summary>
        ///     Translates a single internal mod ID to a readable Chinese + English label.
        /// </summary>
        public static (string Label, bool IsWarning) TranslateSingleMod(string rawModId, bool isEssenceMod)
        {
            if (isEssenceMod)
            {
                var essenceLabel = EssenceMatcher.ResolveEssenceTypeLabel(rawModId);
                if (!string.IsNullOrEmpty(essenceLabel))
                {
                    return (essenceLabel, false);
                }

                return ($"精华词缀: {HumanizeIdentifier(rawModId)}", false);
            }

            var lower = rawModId.ToLowerInvariant();
            for (var i = 0; i < KnownModRules.Length; i++)
            {
                if (lower.Contains(KnownModRules[i].Pattern, StringComparison.Ordinal))
                {
                    return (KnownModRules[i].Label, KnownModRules[i].IsWarning);
                }
            }

            return (HumanizeIdentifier(rawModId), false);
        }

        /// <summary>
        ///     Splits a PascalCase / snake_case internal mod ID into spaced words for readability.
        /// </summary>
        public static string HumanizeIdentifier(string rawId)
        {
            if (string.IsNullOrWhiteSpace(rawId))
            {
                return string.Empty;
            }

            var s = rawId.Trim();
            foreach (var prefix in new[] { "MonsterMod", "MonsterArchnemesis", "Archnemesis", "Monster" })
            {
                if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && s.Length > prefix.Length + 2)
                {
                    s = s[prefix.Length..];
                    break;
                }
            }

            var sb = new StringBuilder(s.Length + 8);
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '_')
                {
                    sb.Append(' ');
                    continue;
                }

                if (i > 0 && char.IsUpper(c) && char.IsLower(s[i - 1]))
                {
                    sb.Append(' ');
                }

                sb.Append(c);
            }

            return sb.ToString().Trim();
        }

        private static bool MatchesAnyKeyword(string rawModId, IReadOnlyList<string>? keywords)
        {
            if (keywords == null || keywords.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < keywords.Count; i++)
            {
                var kw = keywords[i];
                if (!string.IsNullOrWhiteSpace(kw) &&
                    rawModId.Contains(kw.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string FormatValues(float v0, float v1)
        {
            var has0 = float.IsFinite(v0) && MathF.Abs(v0) > 1e-4f;
            var has1 = float.IsFinite(v1) && MathF.Abs(v1) > 1e-4f;
            if (has0 && has1)
            {
                return $"({v0:0.##}~{v1:0.##})";
            }

            if (has0)
            {
                return $"({v0:0.##})";
            }

            return string.Empty;
        }
    }
}
