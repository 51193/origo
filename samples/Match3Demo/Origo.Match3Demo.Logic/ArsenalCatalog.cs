using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using Origo.Core.Snd.Metadata;

namespace Origo.Match3Demo.Logic;

/// <summary>Category of an item offered in the Blood Moon Black Market Shop.</summary>
public enum ShopOfferKind
{
    Weapon = 0,
    Accessory = 1,
    Mercenary = 2,
    SanctumHeal = 3,
    AugmentScroll = 4
}

/// <summary>Immutable descriptor for a Vampire-Survivors-style weapon and its evolved super-weapon.</summary>
public sealed record WeaponDefinition(
    string Id,
    string Name,
    string Description,
    int AffinityColor,
    string PairAccessoryId,
    string EvolvedName,
    string EvolvedDescription,
    int BaseDamage,
    int DamagePerLevel,
    float AoeRadius,
    float Knockback,
    int BaseCost,
    bool IsPrismaticExclusive = false);

/// <summary>Immutable descriptor for a passive relic accessory that pairs with a weapon for evolution.</summary>
public sealed record AccessoryDefinition(
    string Id,
    string Name,
    string Description,
    string PairWeaponId,
    int BaseCost);

/// <summary>Immutable descriptor for a deployable Gothic mercenary fighting on the 2D arena.</summary>
public sealed record MercenaryDefinition(
    string Id,
    string Name,
    string Description,
    int AffinityColor,
    int BaseDamage,
    float AttackInterval,
    float AoeRadius,
    float Knockback,
    float SlowSeconds,
    bool PurifiesCurse,
    int BaseCost);

/// <summary>Immutable, source-generated runtime state of one owned weapon.</summary>
[SndDataModel("match3.owned_weapon")]
public sealed partial record OwnedWeaponState
{
    public string Id { get; init; } = string.Empty;
    public int Level { get; init; } = 1;
    public bool Evolved { get; init; }
}

/// <summary>Immutable, source-generated collection of owned weapons persisted via SND <c>TypedData</c>.</summary>
[SndDataModel("match3.owned_weapon_list")]
public sealed partial record OwnedWeaponList(ImmutableArray<OwnedWeaponState> Items)
{
    /// <summary>Shared empty weapon list.</summary>
    public static OwnedWeaponList Empty { get; } = new([]);
}

/// <summary>Serializable runtime state of one deployed mercenary.</summary>
public sealed class OwnedMercenaryState
{
    public string Id { get; set; } = string.Empty;
    public int Copies { get; set; } = 1;
    public int Star { get; set; } = 1;
    /// <summary>2D Y-wing formation slot: -1 (Bottom), 0 (Center), +1 (Top).</summary>
    public int WingSlot { get; set; }
    public float AttackTimer { get; set; }
}

/// <summary>Immutable, source-generated runtime state of one shop shelf slot.</summary>
[SndDataModel("match3.shop_offer")]
public sealed partial record ShopOfferState
{
    public int SlotIndex { get; init; } = -1;
    public ShopOfferKind Kind { get; init; }
    public string ItemId { get; init; } = string.Empty;
    public int Cost { get; init; }
    public bool Purchased { get; init; }
    public bool Locked { get; init; }
    /// <summary>A12 Blood-Wax sealed bay requiring an extra fee (<see cref="Match3Balance.WaxSealBreakFee" />) to break.</summary>
    public bool WaxSealed { get; init; }
}

/// <summary>Immutable, source-generated collection of shop offers persisted via SND <c>TypedData</c>.</summary>
[SndDataModel("match3.shop_offer_list")]
public sealed partial record ShopOfferList(ImmutableArray<ShopOfferState> Items)
{
    /// <summary>Shared empty shop offer list.</summary>
    public static ShopOfferList Empty { get; } = new([]);
}

/// <summary>Immutable, source-generated breakdown of gold earned at the end of a cleared stage.</summary>
[SndDataModel("match3.stage_reward_summary")]
public sealed partial record StageRewardSummary
{
    public int ClearedStage { get; init; }
    public int BaseBounty { get; init; }
    public int ScoreBonus { get; init; }
    public int NoHitBonus { get; init; }
    public int InterestBonus { get; init; }
    public int TotalEarned => BaseBounty + ScoreBonus + NoHitBonus + InterestBonus;
}

/// <summary>
///     Authoritative catalog of 6 base weapons (+ 6 Vampire-Survivors super-weapon evolutions
///     + 2 Prismatic god-weapons), 6 relic accessories, 4 Gothic mercenaries, and shop generator.
/// </summary>
public static class ArsenalCatalog
{
    public const int MaxWeaponSlots = 4;
    public const int MaxAccessorySlots = 4;
    public const int DefaultMaxMercenaries = 3;
    public const int DefaultEvolveLevel = 4;
    public const int ShopShelfRows = 4;
    public const int ShopShelfCols = 3;
    public const int ShopShelfTotalSlots = ShopShelfRows * ShopShelfCols;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly WeaponDefinition[] _weapons =
    [
        new("silver_crossbow", "Hunter Silver Crossbow",
            "Fires twin silver bolts piercing the two closest foes. Blue gems grant +35% bonus.",
            AffinityColor: 1, PairAccessoryId: "silver_quiver",
            EvolvedName: "Blood-Moon Storm Repeater",
            EvolvedDescription: "EVOLVED: Unleashes a piercing silver volley across the plaza with heavy knockback!",
            BaseDamage: 24, DamagePerLevel: 12, AoeRadius: 0.65f, Knockback: 0.45f, BaseCost: 14),

        new("holy_water", "Consecrated Holy Water",
            "Hurls blessed flasks dealing 2D AoE splash & slow. Green gems grant +35% bonus.",
            AffinityColor: 2, PairAccessoryId: "alchemy_tar",
            EvolvedName: "Infernal Sanctum Carpet",
            EvolvedDescription: "EVOLVED: Engulfs a huge 2D zone in blue-gold flame, burning & slowing all foes!",
            BaseDamage: 20, DamagePerLevel: 10, AoeRadius: 1.85f, Knockback: 0.15f, BaseCost: 15),

        new("whirl_blade", "Whirling Silver Chakram",
            "Carves a 360-degree silver ring around the Sanctum. Red gems grant +35% bonus.",
            AffinityColor: 0, PairAccessoryId: "clockwork_gear",
            EvolvedName: "Perpetual Twin Scythes",
            EvolvedDescription: "EVOLVED: Wide blood-silver twin scythes carve across all approaching foes!",
            BaseDamage: 26, DamagePerLevel: 13, AoeRadius: 2.45f, Knockback: 0.30f, BaseCost: 16),

        new("storm_staff", "Tempest Judgement Staff",
            "Strikes with arcing chain lightning across nearby foes. Topaz gems grant +35% bonus.",
            AffinityColor: 3, PairAccessoryId: "lightning_crest",
            EvolvedName: "Celestial Thunder Prison",
            EvolvedDescription: "EVOLVED: Chains sky-lightning across 5 enemies and purifies 1 Cursed Lock!",
            BaseDamage: 22, DamagePerLevel: 11, AoeRadius: 2.35f, Knockback: 0.20f, BaseCost: 16),

        new("blood_scythe", "Vampiric Blood Reaver",
            "Cleaves the strongest threat in crimson arcs. Amethyst gems (or 4-color combos) grant +35%.",
            AffinityColor: 4, PairAccessoryId: "crimson_chalice",
            EvolvedName: "Dracula's Soul Blade Array",
            EvolvedDescription: "EVOLVED: Massive crimson cleave that restores +1 Sanctum Shield once/stage or fires a blood nova!",
            BaseDamage: 25, DamagePerLevel: 12, AoeRadius: 1.65f, Knockback: 0.35f, BaseCost: 17),

        new("sanctum_hammer", "Cathedral War Hammer",
            "Slams the stone floor with a 360-degree shockwave & strong knockback. Red gems grant +35% bonus.",
            AffinityColor: 0, PairAccessoryId: "forged_anvil",
            EvolvedName: "Earthshatter Sanctum Maul",
            EvolvedDescription: "EVOLVED: Cataclysmic 2D shockwave crushing & hurling back the entire front line!",
            BaseDamage: 28, DamagePerLevel: 14, AoeRadius: 2.60f, Knockback: 1.15f, BaseCost: 17),

        // Prismatic Exclusive God-Weapons (cannot appear in shop)
        new("longinus_spear", "Spear of Longinus",
            "PRISMATIC RELIC: Every 3 matches fires a radiant full-arena piercing lance!",
            AffinityColor: -1, PairAccessoryId: string.Empty,
            EvolvedName: "Spear of Longinus",
            EvolvedDescription: "PRISMATIC RELIC: Every 3 matches fires a radiant full-arena piercing lance!",
            BaseDamage: 120, DamagePerLevel: 30, AoeRadius: 1.35f, Knockback: 0.90f, BaseCost: 99,
            IsPrismaticExclusive: true),

        new("eclipse_watch", "Blood-Moon Eclipse Watch",
            "PRISMATIC RELIC: Slows all enemies 18% and triggers periodic 1.45s Eclipse Freeze!",
            AffinityColor: -1, PairAccessoryId: string.Empty,
            EvolvedName: "Blood-Moon Eclipse Watch",
            EvolvedDescription: "PRISMATIC RELIC: Slows all enemies 18% and triggers periodic 1.45s Eclipse Freeze!",
            BaseDamage: 65, DamagePerLevel: 20, AoeRadius: 3.50f, Knockback: 0.50f, BaseCost: 99,
            IsPrismaticExclusive: true)
    ];

    private static readonly AccessoryDefinition[] _accessories =
    [
        new("silver_quiver", "Piercing Silver Quiver",
            "+20% all weapon damage. Pairs with Hunter Silver Crossbow for Evolution.",
            "silver_crossbow", BaseCost: 14),

        new("alchemy_tar", "Alchemist's Pitch Flask",
            "+22% AoE radius & slow duration. Pairs with Consecrated Holy Water for Evolution.",
            "holy_water", BaseCost: 14),

        new("clockwork_gear", "Cathedral Clockwork Gear",
            "+18% mercenary attack speed & weapon tempo. Pairs with Whirling Silver Chakram.",
            "whirl_blade", BaseCost: 14),

        new("lightning_crest", "Storm Conductor Crest",
            "+14% critical hit chance. Pairs with Tempest Judgement Staff for Evolution.",
            "storm_staff", BaseCost: 15),

        new("crimson_chalice", "Crimson Sanctum Chalice",
            "+1 Max Sanctum Shield & restores +1 Shield after each stage. Pairs with Blood Reaver.",
            "blood_scythe", BaseCost: 16),

        new("forged_anvil", "Blessed Iron Anvil",
            "+30% knockback force on all hits. Pairs with Cathedral War Hammer for Evolution.",
            "sanctum_hammer", BaseCost: 15)
    ];

    private static readonly MercenaryDefinition[] _mercenaries =
    [
        new("merc_paladin", "Templar Shield Guardian",
            "Topaz (Yellow) synergy • Sanctum radial shield-bash knockback & slow.",
            AffinityColor: 3, BaseDamage: 18, AttackInterval: 2.6f, AoeRadius: 2.35f, Knockback: 1.05f, SlowSeconds: 1.8f,
            PurifiesCurse: false, BaseCost: 18),

        new("merc_crossbow", "Church Arbalest",
            "Sapphire (Blue) synergy • Fires rapid silver bolts; Blue clears trigger a volley.",
            AffinityColor: 1, BaseDamage: 22, AttackInterval: 2.0f, AoeRadius: 0.65f, Knockback: 0.28f, SlowSeconds: 0f,
            PurifiesCurse: false, BaseCost: 18),

        new("merc_nun", "Exorcist Nun",
            "Emerald (Green) synergy • Hurls holy water at dense packs & purifies Cursed Locks.",
            AffinityColor: 2, BaseDamage: 16, AttackInterval: 3.1f, AoeRadius: 2.05f, Knockback: 0.12f, SlowSeconds: 2.2f,
            PurifiesCurse: true, BaseCost: 20),

        new("merc_whip", "Zealot Whip Hunter",
            "Ruby (Red) synergy • Cracks a wide silver chain-whip cleaving undead swarms.",
            AffinityColor: 0, BaseDamage: 26, AttackInterval: 2.3f, AoeRadius: 2.15f, Knockback: 0.45f, SlowSeconds: 0f,
            PurifiesCurse: false, BaseCost: 20)
    ];

    private static readonly Dictionary<string, WeaponDefinition> _weaponMap = _weapons.ToDictionary(static w => w.Id, StringComparer.Ordinal);
    private static readonly Dictionary<string, AccessoryDefinition> _accessoryMap = _accessories.ToDictionary(static a => a.Id, StringComparer.Ordinal);
    private static readonly Dictionary<string, MercenaryDefinition> _mercMap = _mercenaries.ToDictionary(static m => m.Id, StringComparer.Ordinal);

    public static IReadOnlyList<WeaponDefinition> AllWeapons => _weapons;
    public static IReadOnlyList<AccessoryDefinition> AllAccessories => _accessories;
    public static IReadOnlyList<MercenaryDefinition> AllMercenaries => _mercenaries;

    public static WeaponDefinition? FindWeapon(string id) => _weaponMap.TryGetValue(id, out var d) ? d : null;
    public static AccessoryDefinition? FindAccessory(string id) => _accessoryMap.TryGetValue(id, out var d) ? d : null;
    public static MercenaryDefinition? FindMercenary(string id) => _mercMap.TryGetValue(id, out var d) ? d : null;

    /// <summary>Returns the Match-3 gem color (0=Red, 1=Blue, 2=Green, 3=Yellow) that drives <paramref name="mercId" />.</summary>
    public static int GetMercenaryGemColor(string mercId) => FindMercenary(mercId)?.AffinityColor ?? 0;

    /// <summary>Returns true if the owned weapon is ready to evolve via Blood-Moon Forge.</summary>
    public static bool CanEvolve(OwnedWeaponState weapon, IReadOnlyList<string> ownedAccessories, int requiredLevel)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(ownedAccessories);
        if (weapon.Evolved || weapon.Level < requiredLevel)
            return false;

        var def = FindWeapon(weapon.Id);
        if (def is null || def.IsPrismaticExclusive || string.IsNullOrEmpty(def.PairAccessoryId))
            return false;

        return ownedAccessories.Contains(def.PairAccessoryId);
    }

    /// <summary>Computes the star tier (1..3) for a mercenary based on total copies acquired.</summary>
    public static int StarForCopies(int copies) => copies >= 4 ? 3 : (copies >= 2 ? 2 : 1);

    /// <summary>
    ///     Returns the smooth mercenary damage multiplier by total copies owned, ensuring
    ///     the 3rd copy provides immediate combat value on the path from 2-star to 3-star.
    /// </summary>
    public static float DamageMultiplierForCopies(int copies) => copies switch
    {
        >= 4 => 2.75f,
        3 => 2.15f,
        2 => 1.70f,
        _ => 1.0f
    };

    /// <summary>
    ///     Rolls the 4×3 (12-bay) physical Black Market Shop shelf with randomized stock counts
    ///     per shelf row (more or fewer items each visit) while preserving locked unpurchased
    ///     items in their exact fixed physical bay (<see cref="ShopOfferState.SlotIndex" />).
    /// </summary>
    public static ImmutableArray<ShopOfferState> RollShopOffers(
        IReadOnlyList<ShopOfferState> previousOffers,
        IReadOnlyList<OwnedWeaponState> ownedWeapons,
        IReadOnlyList<string> ownedAccessories,
        IReadOnlyList<OwnedMercenaryState> ownedMercs,
        int maxMercs,
        int sanctumHp,
        int maxSanctumHp,
        float priceMultiplier,
        Func<int, int> nextInt,
        int scrollsBought = 0,
        bool stageScrollBought = false,
        int maxWeaponLevel = DefaultEvolveLevel,
        bool sealOneBay = false)
    {
        ArgumentNullException.ThrowIfNull(previousOffers);
        ArgumentNullException.ThrowIfNull(ownedWeapons);
        ArgumentNullException.ThrowIfNull(ownedAccessories);
        ArgumentNullException.ThrowIfNull(ownedMercs);
        ArgumentNullException.ThrowIfNull(nextInt);

        var grid = new ShopOfferState?[ShopShelfTotalSlots];
        var usedWeapons = new HashSet<string>(StringComparer.Ordinal);
        var usedAccessories = new HashSet<string>(StringComparer.Ordinal);
        var usedMercs = new HashSet<string>(StringComparer.Ordinal);
        var usedSupply = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < previousOffers.Count; i++)
        {
            var prev = previousOffers[i];
            if (!prev.Locked || prev.Purchased)
                continue;

            var slotIdx = prev.SlotIndex is >= 0 and < ShopShelfTotalSlots
                ? prev.SlotIndex
                : InferFallbackSlot(prev.Kind, grid);
            if (slotIdx < 0 || grid[slotIdx] is not null)
                continue;

            grid[slotIdx] = new ShopOfferState
            {
                SlotIndex = slotIdx,
                Kind = prev.Kind,
                ItemId = prev.ItemId,
                Cost = prev.Cost,
                Purchased = false,
                Locked = true
            };
            switch (prev.Kind)
            {
                case ShopOfferKind.Weapon:
                    usedWeapons.Add(prev.ItemId);
                    break;
                case ShopOfferKind.Accessory:
                    usedAccessories.Add(prev.ItemId);
                    break;
                case ShopOfferKind.Mercenary:
                    usedMercs.Add(prev.ItemId);
                    break;
                default:
                    usedSupply.Add(prev.ItemId);
                    break;
            }
        }

        // Row 0 (Bays 0..2): Weapons shelf — stocks 1 to 3 unique weapons
        var weaponPool = new List<ShopOfferState>();
        foreach (var w in _weapons)
        {
            if (w.IsPrismaticExclusive || usedWeapons.Contains(w.Id))
                continue;
            var owned = FindWeaponState(ownedWeapons, w.Id);
            if (owned is not null)
            {
                if (owned.Level < maxWeaponLevel && !owned.Evolved)
                {
                    var offer = new ShopOfferState { Kind = ShopOfferKind.Weapon, ItemId = w.Id, Cost = ScalePrice(w.BaseCost + owned.Level * 3, priceMultiplier) };
                    weaponPool.Add(offer);
                    weaponPool.Add(offer);
                    weaponPool.Add(offer);
                }
            }
            else if (ownedWeapons.Count < MaxWeaponSlots)
            {
                weaponPool.Add(new ShopOfferState { Kind = ShopOfferKind.Weapon, ItemId = w.Id, Cost = ScalePrice(w.BaseCost, priceMultiplier) });
            }
        }

        var targetWeapons = RollRowStockCount(nextInt, onePct: 20, twoPct: 50);
        PopulateShelfRow(grid, row: 0, targetWeapons, weaponPool, usedWeapons, nextInt);

        // Row 1 (Bays 3..5): Relic Accessories shelf — stocks 1 to 3 unique relics
        var accPool = new List<ShopOfferState>();
        foreach (var a in _accessories)
        {
            if (ownedAccessories.Contains(a.Id) || ownedAccessories.Count >= MaxAccessorySlots || usedAccessories.Contains(a.Id))
                continue;
            var offer = new ShopOfferState { Kind = ShopOfferKind.Accessory, ItemId = a.Id, Cost = ScalePrice(a.BaseCost, priceMultiplier) };
            accPool.Add(offer);
            if (FindWeaponState(ownedWeapons, a.PairWeaponId) is not null)
            {
                accPool.Add(offer);
                accPool.Add(offer);
            }
        }

        var targetAccs = RollRowStockCount(nextInt, onePct: 35, twoPct: 45);
        PopulateShelfRow(grid, row: 1, targetAccs, accPool, usedAccessories, nextInt);

        // Row 2 (Bays 6..8): Gothic Mercenaries shelf — stocks 1 to 3 unique mercenaries
        var mercPool = new List<ShopOfferState>();
        foreach (var m in _mercenaries)
        {
            if (usedMercs.Contains(m.Id))
                continue;
            OwnedMercenaryState? owned = null;
            for (var i = 0; i < ownedMercs.Count; i++)
            {
                if (string.Equals(ownedMercs[i].Id, m.Id, StringComparison.Ordinal))
                {
                    owned = ownedMercs[i];
                    break;
                }
            }
            if (owned is not null)
            {
                if (owned.Star < 3)
                    mercPool.Add(new ShopOfferState { Kind = ShopOfferKind.Mercenary, ItemId = m.Id, Cost = ScalePrice(m.BaseCost + owned.Star * 4, priceMultiplier) });
            }
            else if (ownedMercs.Count < maxMercs)
            {
                mercPool.Add(new ShopOfferState { Kind = ShopOfferKind.Mercenary, ItemId = m.Id, Cost = ScalePrice(m.BaseCost, priceMultiplier) });
            }
        }

        var targetMercs = RollRowStockCount(nextInt, onePct: 40, twoPct: 45);
        PopulateShelfRow(grid, row: 2, targetMercs, mercPool, usedMercs, nextInt);

        // Row 3 (Bays 9..11): Supply & Scroll shelf — stocks 1 to 2 items (Elixir / Hextech Scroll, max 1 scroll/shop)
        var supplyPool = new List<ShopOfferState>();
        if (!stageScrollBought && !usedSupply.Contains("hextech_scroll"))
        {
            var scrollCost = ScalePrice(Match3Balance.ComputeScrollBaseCost(scrollsBought), priceMultiplier);
            supplyPool.Add(new ShopOfferState { Kind = ShopOfferKind.AugmentScroll, ItemId = "hextech_scroll", Cost = scrollCost });
        }
        if (!usedSupply.Contains("sanctum_elixir") && (sanctumHp < maxSanctumHp || nextInt(100) < 65))
            supplyPool.Add(new ShopOfferState { Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = ScalePrice(12, priceMultiplier) });
        if (supplyPool.Count == 0 && !usedSupply.Contains("sanctum_elixir"))
            supplyPool.Add(new ShopOfferState { Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = ScalePrice(12, priceMultiplier) });

        var targetSupply = nextInt(100) < 55 ? 1 : 2;
        PopulateShelfRow(grid, row: 3, targetSupply, supplyPool, usedSupply, nextInt);

        var result = new List<ShopOfferState>(ShopShelfTotalSlots);
        for (var i = 0; i < grid.Length; i++)
        {
            if (grid[i] is { } offer)
                result.Add(offer);
        }

        // A12: Blood-wax seal one random unlocked shelf bay (+4g fee to unseal).
        if (sealOneBay && result.Count > 0)
        {
            var sealCandidateIndices = new List<int>(result.Count);
            for (var i = 0; i < result.Count; i++)
            {
                if (!result[i].Locked && !result[i].Purchased)
                    sealCandidateIndices.Add(i);
            }
            if (sealCandidateIndices.Count > 0)
            {
                var chosenIndex = sealCandidateIndices[nextInt(sealCandidateIndices.Count)];
                result[chosenIndex] = result[chosenIndex] with { WaxSealed = true };
            }
        }

        return [.. result];
    }

    private static OwnedWeaponState? FindWeaponState(IReadOnlyList<OwnedWeaponState> weapons, string id)
    {
        for (var i = 0; i < weapons.Count; i++)
        {
            if (string.Equals(weapons[i].Id, id, StringComparison.Ordinal))
                return weapons[i];
        }
        return null;
    }

    private static int RollRowStockCount(Func<int, int> nextInt, int onePct, int twoPct)
    {
        var roll = nextInt(100);
        if (roll < onePct)
            return 1;
        return roll < onePct + twoPct ? 2 : 3;
    }

    private static void PopulateShelfRow(
        ShopOfferState?[] grid,
        int row,
        int targetCount,
        List<ShopOfferState> pool,
        HashSet<string> usedIds,
        Func<int, int> nextInt)
    {
        var rowStart = row * ShopShelfCols;
        var lockedCount = 0;
        var openBays = new List<int>(ShopShelfCols);
        for (var col = 0; col < ShopShelfCols; col++)
        {
            var idx = rowStart + col;
            if (grid[idx] is not null)
                lockedCount++;
            else
                openBays.Add(idx);
        }

        var toAdd = Math.Min(openBays.Count, Math.Max(0, targetCount - lockedCount));
        if (toAdd == 0 || pool.Count == 0)
            return;

        // Shuffle open bays on this shelf row so stocked & empty bays vary naturally
        for (var i = openBays.Count - 1; i > 0; i--)
        {
            var j = nextInt(i + 1);
            (openBays[i], openBays[j]) = (openBays[j], openBays[i]);
        }

        for (var k = 0; k < toAdd; k++)
        {
            var picked = PickUnique(pool, usedIds, nextInt);
            if (picked is null)
                break;
            grid[openBays[k]] = picked with { SlotIndex = openBays[k] };
        }
    }

    private static int InferFallbackSlot(ShopOfferKind kind, ShopOfferState?[] grid)
    {
        var row = kind switch
        {
            ShopOfferKind.Weapon => 0,
            ShopOfferKind.Accessory => 1,
            ShopOfferKind.Mercenary => 2,
            _ => 3
        };
        var rowStart = row * ShopShelfCols;
        for (var col = 0; col < ShopShelfCols; col++)
        {
            if (grid[rowStart + col] is null)
                return rowStart + col;
        }

        return -1;
    }

    private static ShopOfferState? PickUnique(List<ShopOfferState> pool, HashSet<string> usedIds, Func<int, int> nextInt)
    {
        var available = pool.FindAll(o => !usedIds.Contains(o.ItemId));
        if (available.Count == 0)
            return null;
        var chosen = available[nextInt(available.Count)];
        usedIds.Add(chosen.ItemId);
        return CloneOffer(chosen);
    }

    private static ShopOfferState CloneOffer(ShopOfferState o) => new()
    {
        Kind = o.Kind,
        ItemId = o.ItemId,
        Cost = o.Cost,
        Purchased = false,
        Locked = false
    };

    private static int ScalePrice(int baseCost, float mult) => Math.Max(4, (int)MathF.Round(baseCost * mult));

    public static string SerializeMercenaries(List<OwnedMercenaryState> list) => JsonSerializer.Serialize(list, _jsonOptions);
    public static List<OwnedMercenaryState> DeserializeMercenaries(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<OwnedMercenaryState>>(json, _jsonOptions) ?? []);
}
