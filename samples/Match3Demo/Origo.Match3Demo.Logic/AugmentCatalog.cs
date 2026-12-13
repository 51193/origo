using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Origo.Match3Demo.Logic;

/// <summary>Rarity tier for Hextech-style 3-choose-1 augments.</summary>
public enum AugmentRarity
{
    Silver = 0,
    Gold = 1,
    Prismatic = 2
}

/// <summary>Immutable descriptor for one roguelike augment or active skill.</summary>
public sealed record AugmentDefinition(
    string Id,
    string Name,
    string Description,
    AugmentRarity Rarity,
    string? PrerequisiteId = null,
    string? ChainBadge = null,
    int MaxStacks = 1,
    bool IsActiveSkill = false,
    float ActiveCooldown = 0f,
    bool NeedsBoardTarget = false);

/// <summary>Serializable cooldown state for an equipped active skill slot.</summary>
public sealed class ActiveSkillSlotState
{
    public string SkillId { get; set; } = string.Empty;
    public float CooldownRemaining { get; set; }
    public float MaxCooldown { get; set; }
}

/// <summary>
///     Aggregated pure gameplay modifiers computed deterministically from the
///     player's owned augment list. Never drifts on Save/Load.
/// </summary>
public sealed class AugmentBuildStats
{
    public float DamageMultiplier { get; set; } = 1f;
    public float ComboBonusPerStep { get; set; }
    public float SpecialDamageMultiplier { get; set; } = 1f;
    public float CritChance { get; set; }
    public float CritMultiplier { get; set; } = 1.65f;
    public float OverflowMultiplier { get; set; } = 1f;

    public float EnemySpeedMultiplier { get; set; } = 1f;
    public int HeavyKnockbackThreshold { get; set; } = int.MaxValue;
    public float HeavyKnockbackDistance { get; set; }
    public float ComboFreezeSeconds { get; set; }
    public bool HasLastStand { get; set; }
    public bool TimeDilation { get; set; }

    public float AnimSpeedMultiplier { get; set; } = 1f;
    public float NaturalSpecialChance { get; set; }
    public bool Enable2x2Bomb { get; set; }
    public bool CrossLineSpecial { get; set; }
    public int BombRadius { get; set; } = 1;
    public bool FreeSwap { get; set; }
    public bool AlchemyColorBomb { get; set; }
    public int ColorBombEveryNMoves { get; set; }
    public float CooldownMultiplier { get; set; } = 1f;
    public float RedBonusDamage { get; set; }
    public float BlueCooldownReducePerGem { get; set; }
    public bool GreenDyeResonance { get; set; }
    public bool KillForgesSpecial { get; set; }
    public bool StarMeteorEnabled { get; set; }
    public bool Combo4ForgesSpecials { get; set; }

    public int TargetBoardSize { get; set; } = Match3Keys.DefaultWidth;
    public int TargetColorCount { get; set; } = Match3Keys.DefaultColorCount;
}

/// <summary>
///     Authoritative catalog of 24 Hextech-style augments across Silver, Gold,
///     and Prismatic tiers, featuring multi-stage prerequisite upgrade chains
///     and cooldown-based active skills.
/// </summary>
public static class AugmentCatalog
{
    public const int MaxActiveSkillSlots = 3;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly AugmentDefinition[] _all =
    [
        // ---------------- SILVER (Numeric & Chain Tier I) ----------------
        new("sharp_blade", "Sharp Arcane Blade",
            "All Match-3 attacks deal +25% base damage. (Stackable up to 3x)",
            AugmentRarity.Silver, MaxStacks: 3),

        new("combo_mastery_1", "Cascade Mastery I",
            "Each cascade combo step (x2+) grants +22% extra damage. Unlocks Cascade Chain.",
            AugmentRarity.Silver, ChainBadge: "CASCADE I"),

        new("bomb_mastery_1", "Demolitionist I",
            "Special tiles (Line, Bomb, Color Bomb) deal +35% damage. Unlocks Bomb Chain.",
            AugmentRarity.Silver, ChainBadge: "BOMB I"),

        new("frost_aura_1", "Chilling Aura I",
            "All approaching enemies move 18% slower. Unlocks Control Chain.",
            AugmentRarity.Silver, ChainBadge: "CONTROL I"),

        new("lucky_crit", "Arcane Precision I",
            "20% chance for attacks to critically strike for 1.65x damage. Unlocks Crit Chain.",
            AugmentRarity.Silver, ChainBadge: "CRIT I"),

        new("swift_board", "Quick Hands I",
            "Gem swap, clear, and fall animations are 22% faster. Unlocks Tempo Chain.",
            AugmentRarity.Silver, ChainBadge: "TEMPO I"),

        new("cd_haste", "Hextech Haste",
            "All active skill cooldowns recover 22% faster. (Stackable up to 2x)",
            AugmentRarity.Silver, MaxStacks: 2),

        new("heavy_knockback", "Concussive Blows",
            "Hits dealing 75+ damage knock the frontmost enemy back 0.85 units.",
            AugmentRarity.Silver, PrerequisiteId: "frost_aura_1", ChainBadge: "CONTROL II"),

        new("color_red_fury", "Ruby Fury",
            "Clearing Ruby Red gems grants +45% bonus damage on that attack!",
            AugmentRarity.Silver),

        new("color_blue_charge", "Sapphire Conduit",
            "Each Sapphire Blue gem cleared reduces all active skill cooldowns by 0.35s.",
            AugmentRarity.Silver),

        // ---------------- GOLD (Synergies, Rule Twists & Tier II) ----------------
        new("bomb_2x2", "Square Demolition II",
            "Any 2x2 square of matching gems now forges a 3x3 Bomb! Unlocks Mega Bomb.",
            AugmentRarity.Gold, PrerequisiteId: "bomb_mastery_1", ChainBadge: "BOMB II"),

        new("combo_frost_nova", "Frost Cascade II",
            "Reaching Combo x3+ freezes all enemies for 1.8s! Unlocks Time Dilation.",
            AugmentRarity.Gold, PrerequisiteId: "combo_mastery_1", ChainBadge: "CASCADE II"),

        new("natural_special_1", "Volatile Sky I",
            "Newly falling gems have a 5.5% chance to spawn as a Special Tile. Unlocks Prism Chain.",
            AugmentRarity.Gold, ChainBadge: "PRISM I"),

        new("dual_cross_line", "Twin Cross Beams II",
            "Line-H and Line-V tiles now fire BOTH row + column cross lasers!",
            AugmentRarity.Gold, PrerequisiteId: "natural_special_1", ChainBadge: "PRISM II"),

        new("crit_overload", "Critical Overload II",
            "+18% crit chance and critical damage rises to 2.15x!",
            AugmentRarity.Gold, PrerequisiteId: "lucky_crit", ChainBadge: "CRIT II"),

        new("color_reduce_4", "Prismatic Focus",
            "Reduces gem colors from 5 to 4 — massively boosts cascades & special tiles!",
            AugmentRarity.Gold),

        new("greedy_overflow", "Cleaving Overkill",
            "Excess damage spilling onto the next enemy is amplified by +35%!",
            AugmentRarity.Gold),

        new("last_stand", "Aegis Rebound",
            "Once per run, when an enemy touches you, blast all enemies back to mid-lane!",
            AugmentRarity.Gold),

        new("color_green_convert", "Emerald Resonance",
            "Clearing Emerald Green gems dyes a random gem into the board's dominant color.",
            AugmentRarity.Gold),

        new("overkill_detonate", "Volatile Harvest",
            "Every enemy slain automatically forges a random Line special tile on the board!",
            AugmentRarity.Gold),

        new("active_pinpoint_bomb", "[ACTIVE] Pinpoint Blast",
            "Click a gem on the board to detonate a 3x3 blast (5x5 with Mega Bomb). CD: 10s",
            AugmentRarity.Gold, IsActiveSkill: true, ActiveCooldown: 10f, NeedsBoardTarget: true),

        new("active_shockwave", "[ACTIVE] Repulsor Wave",
            "Instantly knock all enemies back 3.5 units and slow them briefly. CD: 14s",
            AugmentRarity.Gold, PrerequisiteId: "frost_aura_1", ChainBadge: "CONTROL II",
            IsActiveSkill: true, ActiveCooldown: 14f, NeedsBoardTarget: false),

        // ---------------- PRISMATIC (Game-Changing Tier III & Ultimates) ----------------
        new("board_expand_9", "Grand Board I (9x9)",
            "Expands the 3D board to 9x9 for huge chains and more specials! Unlocks 10x10.",
            AugmentRarity.Prismatic, ChainBadge: "BOARD I"),

        new("board_expand_10", "Colossal Board II (10x10)",
            "Expands the 3D board to a massive 10x10 arena of gems!",
            AugmentRarity.Prismatic, PrerequisiteId: "board_expand_9", ChainBadge: "BOARD II"),

        new("bomb_mega_5x5", "Thermobaric Core III",
            "All Bomb tiles expand from 3x3 to a massive 5x5 blast with +35% damage!",
            AugmentRarity.Prismatic, PrerequisiteId: "bomb_2x2", ChainBadge: "BOMB III"),

        new("combo_time_dilation", "Chrono Cascade III",
            "While gems are clearing or falling, enemy time freezes completely!",
            AugmentRarity.Prismatic, PrerequisiteId: "combo_frost_nova", ChainBadge: "CASCADE III"),

        new("alchemy_color_bomb", "Alchemical Prism III",
            "Color Bombs turn every gem of the target color into cross-blasting bombs!",
            AugmentRarity.Prismatic, PrerequisiteId: "dual_cross_line", ChainBadge: "PRISM III"),

        new("free_swap", "Unbound Hands II",
            "Swap ANY two adjacent gems freely — no revert penalty when no match forms!",
            AugmentRarity.Prismatic, PrerequisiteId: "swift_board", ChainBadge: "TEMPO II"),

        new("color_bomb_factory", "Prism Forge Core",
            "Every 5 valid moves automatically forges a Color Bomb on the board!",
            AugmentRarity.Prismatic),

        new("active_cross_laser", "[ACTIVE] Orbital Cross",
            "Click any gem to obliterate its entire row AND column with lasers. CD: 12s",
            AugmentRarity.Prismatic, IsActiveSkill: true, ActiveCooldown: 12f, NeedsBoardTarget: true),

        new("active_prism_forge", "[ACTIVE] Prism Transmute",
            "Click any gem on the board to transform it into a Color Bomb. CD: 15s",
            AugmentRarity.Prismatic, IsActiveSkill: true, ActiveCooldown: 15f, NeedsBoardTarget: true),

        new("active_time_freeze", "[ACTIVE] Stasis Field",
            "Freeze all enemies for 5.5s and deal +40% bonus damage during stasis. CD: 18s",
            AugmentRarity.Prismatic, IsActiveSkill: true, ActiveCooldown: 18f, NeedsBoardTarget: false),

        new("star_meteor", "Astral Meteor",
            "Every 900 total damage calls a 3D Star Meteor dealing 180 AOE damage to ALL foes!",
            AugmentRarity.Prismatic),

        new("combo_perpetual", "Perpetual Cascade II",
            "Reaching Combo x4+ automatically forges 2 random special tiles on the board!",
            AugmentRarity.Prismatic, PrerequisiteId: "combo_mastery_1", ChainBadge: "CASCADE II"),

        new("active_chaos_shuffle", "[ACTIVE] Chaos Reforge",
            "Shuffles the entire board and forges 3 random special tiles immediately! CD: 16s",
            AugmentRarity.Prismatic, IsActiveSkill: true, ActiveCooldown: 16f, NeedsBoardTarget: false)
    ];

    private static readonly Dictionary<string, AugmentDefinition> _byId =
        _all.ToDictionary(static a => a.Id, StringComparer.Ordinal);

    /// <summary>All registered augment definitions.</summary>
    public static IReadOnlyList<AugmentDefinition> All => _all;

    /// <summary>Looks up an augment definition by ID, or returns null.</summary>
    public static AugmentDefinition? Find(string id) =>
        _byId.TryGetValue(id, out var def) ? def : null;

    /// <summary>Returns the kill threshold required to trigger the <paramref name="draftIndex" />-th (0-based) augment draft.</summary>
    public static int KillThresholdForDraft(int draftIndex) => draftIndex switch
    {
        0 => 2,
        1 => 5,
        2 => 9,
        3 => 14,
        4 => 20,
        _ => 20 + (draftIndex - 4) * 7
    };

    /// <summary>Computes the effective board and combat modifiers from <paramref name="ownedIds" />.</summary>
    public static AugmentBuildStats EvaluateStats(IReadOnlyList<string> ownedIds)
    {
        ArgumentNullException.ThrowIfNull(ownedIds);
        var stats = new AugmentBuildStats();
        foreach (var id in ownedIds)
        {
            switch (id)
            {
                case "sharp_blade":
                    stats.DamageMultiplier += 0.25f;
                    break;
                case "combo_mastery_1":
                    stats.ComboBonusPerStep += 0.22f;
                    break;
                case "bomb_mastery_1":
                    stats.SpecialDamageMultiplier += 0.35f;
                    break;
                case "frost_aura_1":
                    stats.EnemySpeedMultiplier *= 0.82f;
                    break;
                case "lucky_crit":
                    stats.CritChance += 0.20f;
                    break;
                case "crit_overload":
                    stats.CritChance += 0.18f;
                    stats.CritMultiplier = 2.15f;
                    break;
                case "swift_board":
                    stats.AnimSpeedMultiplier *= 1.22f;
                    break;
                case "cd_haste":
                    stats.CooldownMultiplier *= 0.78f;
                    break;
                case "heavy_knockback":
                    stats.HeavyKnockbackThreshold = Math.Min(stats.HeavyKnockbackThreshold, 75);
                    stats.HeavyKnockbackDistance += 0.85f;
                    break;
                case "bomb_2x2":
                    stats.Enable2x2Bomb = true;
                    break;
                case "bomb_mega_5x5":
                    stats.BombRadius = 2;
                    stats.SpecialDamageMultiplier += 0.35f;
                    break;
                case "combo_frost_nova":
                    stats.ComboFreezeSeconds += 1.8f;
                    break;
                case "combo_time_dilation":
                    stats.TimeDilation = true;
                    break;
                case "natural_special_1":
                    stats.NaturalSpecialChance += 0.055f;
                    break;
                case "dual_cross_line":
                    stats.CrossLineSpecial = true;
                    break;
                case "alchemy_color_bomb":
                    stats.AlchemyColorBomb = true;
                    break;
                case "color_reduce_4":
                    stats.TargetColorCount = 4;
                    break;
                case "greedy_overflow":
                    stats.OverflowMultiplier += 0.35f;
                    break;
                case "last_stand":
                    stats.HasLastStand = true;
                    break;
                case "free_swap":
                    stats.FreeSwap = true;
                    break;
                case "color_bomb_factory":
                    stats.ColorBombEveryNMoves = 5;
                    break;
                case "board_expand_9":
                    stats.TargetBoardSize = Math.Max(stats.TargetBoardSize, 9);
                    break;
                case "board_expand_10":
                    stats.TargetBoardSize = Math.Max(stats.TargetBoardSize, 10);
                    break;
                case "color_red_fury":
                    stats.RedBonusDamage += 0.45f;
                    break;
                case "color_blue_charge":
                    stats.BlueCooldownReducePerGem += 0.35f;
                    break;
                case "color_green_convert":
                    stats.GreenDyeResonance = true;
                    break;
                case "overkill_detonate":
                    stats.KillForgesSpecial = true;
                    break;
                case "star_meteor":
                    stats.StarMeteorEnabled = true;
                    break;
                case "combo_perpetual":
                    stats.Combo4ForgesSpecials = true;
                    break;
            }
        }

        return stats;
    }

    /// <summary>
    ///     Deterministically generates up to 3 distinct eligible augment choices,
    ///     respecting prerequisite chains, stack limits, active skill slot caps,
    ///     and giving higher weight to unlocked chain follow-ups so players can
    ///     build intentionally.
    /// </summary>
    public static List<string> GenerateDraftChoices(
        IReadOnlyList<string> ownedIds,
        IReadOnlyList<ActiveSkillSlotState> activeSkills,
        int draftNumber,
        Func<int, int> nextInt)
    {
        ArgumentNullException.ThrowIfNull(ownedIds);
        ArgumentNullException.ThrowIfNull(activeSkills);
        ArgumentNullException.ThrowIfNull(nextInt);

        var ownedCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in ownedIds)
            ownedCounts[id] = ownedCounts.GetValueOrDefault(id) + 1;

        var activeSlotsFull = activeSkills.Count >= MaxActiveSkillSlots;
        var eligible = new List<AugmentDefinition>();

        foreach (var def in _all)
        {
            var count = ownedCounts.GetValueOrDefault(def.Id);
            if (count >= def.MaxStacks)
                continue;
            if (def.IsActiveSkill && activeSlotsFull)
                continue;
            if (def.PrerequisiteId is not null && ownedCounts.GetValueOrDefault(def.PrerequisiteId) == 0)
                continue;

            eligible.Add(def);
        }

        if (eligible.Count <= 3)
            return eligible.Select(static d => d.Id).ToList();

        // Determine rarity weights by draft progression (every 3rd draft guarantees high-tier excitement!).
        var prismaticRound = draftNumber > 0 && draftNumber % 3 == 2;
        var pool = new List<(AugmentDefinition Def, int Weight)>(eligible.Count);
        foreach (var def in eligible)
        {
            var baseWeight = def.Rarity switch
            {
                AugmentRarity.Silver => prismaticRound ? 10 : (draftNumber == 0 ? 55 : 35),
                AugmentRarity.Gold => prismaticRound ? 45 : (draftNumber == 0 ? 38 : 45),
                _ => prismaticRound ? 75 : (draftNumber == 0 ? 18 : 30)
            };

            // Boost follow-up chain upgrades so players feel rewarded for investing in a build path.
            if (def.PrerequisiteId is not null)
                baseWeight = (int)(baseWeight * 1.9f);

            pool.Add((def, Math.Max(1, baseWeight)));
        }

        var chosen = new List<string>(3);
        while (chosen.Count < 3 && pool.Count > 0)
        {
            var totalWeight = 0;
            foreach (var (_, w) in pool)
                totalWeight += w;

            var roll = nextInt(totalWeight);
            var acc = 0;
            var pickedIndex = pool.Count - 1;
            for (var i = 0; i < pool.Count; i++)
            {
                acc += pool[i].Weight;
                if (roll < acc)
                {
                    pickedIndex = i;
                    break;
                }
            }

            chosen.Add(pool[pickedIndex].Def.Id);
            pool.RemoveAt(pickedIndex);
        }

        return chosen;
    }

    /// <summary>Serializes a list of string IDs for SND <c>TypedData</c>.</summary>
    public static string SerializeStringList(List<string> list) =>
        JsonSerializer.Serialize(list, _jsonOptions);

    /// <summary>Deserializes a list of string IDs from SND <c>TypedData</c>.</summary>
    public static List<string> DeserializeStringList(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<string>>(json, _jsonOptions) ?? [];

    /// <summary>Serializes active skill slots for SND <c>TypedData</c>.</summary>
    public static string SerializeActiveSkills(List<ActiveSkillSlotState> slots) =>
        JsonSerializer.Serialize(slots, _jsonOptions);

    /// <summary>Deserializes active skill slots from SND <c>TypedData</c>.</summary>
    public static List<ActiveSkillSlotState> DeserializeActiveSkills(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<ActiveSkillSlotState>>(json, _jsonOptions) ?? [];
}
