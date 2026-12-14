using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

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

/// <summary>Serializable runtime state of one owned weapon.</summary>
public sealed class OwnedWeaponState
{
    public string Id { get; set; } = string.Empty;
    public int Level { get; set; } = 1;
    public bool Evolved { get; set; }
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

/// <summary>Serializable runtime state of one shop shelf slot.</summary>
public sealed class ShopOfferState
{
    public ShopOfferKind Kind { get; set; }
    public string ItemId { get; set; } = string.Empty;
    public int Cost { get; set; }
    public bool Purchased { get; set; }
    public bool Locked { get; set; }
}

/// <summary>Serializable breakdown of gold earned at the end of a cleared stage.</summary>
public sealed class StageRewardSummary
{
    public int ClearedStage { get; set; }
    public int BaseBounty { get; set; }
    public int ScoreBonus { get; set; }
    public int NoHitBonus { get; set; }
    public int InterestBonus { get; set; }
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
    public const int DefaultEvolveLevel = 5;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly WeaponDefinition[] _weapons =
    [
        new("silver_crossbow", "Hunter Silver Crossbow",
            "Fires rapid silver bolts at the nearest foe. Blue/Red gems grant +35% bonus.",
            AffinityColor: 1, PairAccessoryId: "silver_quiver",
            EvolvedName: "Blood-Moon Storm Repeater",
            EvolvedDescription: "EVOLVED: Unleashes a piercing 5-bolt silver volley with heavy knockback!",
            BaseDamage: 24, DamagePerLevel: 12, AoeRadius: 0.65f, Knockback: 0.45f, BaseCost: 14),

        new("holy_water", "Consecrated Holy Water",
            "Hurls blessed flasks dealing 2D AoE splash & slow. Green gems grant +35% bonus.",
            AffinityColor: 2, PairAccessoryId: "alchemy_tar",
            EvolvedName: "Infernal Sanctum Carpet",
            EvolvedDescription: "EVOLVED: Engulfs a huge 2D zone in blue-gold flame, burning & slowing all foes!",
            BaseDamage: 20, DamagePerLevel: 10, AoeRadius: 1.85f, Knockback: 0.15f, BaseCost: 15),

        new("whirl_blade", "Whirling Silver Chakram",
            "Throws a spinning silver blade piercing across the 2D arena. Red gems grant +35% bonus.",
            AffinityColor: 0, PairAccessoryId: "clockwork_gear",
            EvolvedName: "Perpetual Twin Scythes",
            EvolvedDescription: "EVOLVED: Twin blood-silver scythes carve wide 2D arcs across every enemy!",
            BaseDamage: 26, DamagePerLevel: 13, AoeRadius: 1.45f, Knockback: 0.30f, BaseCost: 16),

        new("storm_staff", "Tempest Judgement Staff",
            "Strikes with arcing chain lightning across nearby foes. Topaz gems grant +35% bonus.",
            AffinityColor: 3, PairAccessoryId: "lightning_crest",
            EvolvedName: "Celestial Thunder Prison",
            EvolvedDescription: "EVOLVED: Chains sky-lightning across 5 enemies and purifies 1 Cursed Lock!",
            BaseDamage: 22, DamagePerLevel: 11, AoeRadius: 2.35f, Knockback: 0.20f, BaseCost: 16),

        new("blood_scythe", "Vampiric Blood Reaver",
            "Cleaves foes in a crimson arc and drains essence. Amethyst gems grant +35% bonus.",
            AffinityColor: 4, PairAccessoryId: "crimson_chalice",
            EvolvedName: "Dracula's Soul Blade Array",
            EvolvedDescription: "EVOLVED: Massive crimson cleave that restores Sanctum Shield or triggers blood nova!",
            BaseDamage: 25, DamagePerLevel: 12, AoeRadius: 1.65f, Knockback: 0.35f, BaseCost: 17),

        new("sanctum_hammer", "Cathedral War Hammer",
            "Slams the stone floor with a 2D shockwave & strong knockback. Red gems grant +35% bonus.",
            AffinityColor: 0, PairAccessoryId: "forged_anvil",
            EvolvedName: "Earthshatter Sanctum Maul",
            EvolvedDescription: "EVOLVED: Cataclysmic 2D shockwave crushing & hurling back the entire front line!",
            BaseDamage: 28, DamagePerLevel: 14, AoeRadius: 2.20f, Knockback: 1.15f, BaseCost: 17),

        // Prismatic Exclusive God-Weapons (cannot appear in shop)
        new("longinus_spear", "Spear of Longinus",
            "PRISMATIC RELIC: Every 3 matches fires a radiant full-arena piercing lance!",
            AffinityColor: -1, PairAccessoryId: string.Empty,
            EvolvedName: "Spear of Longinus",
            EvolvedDescription: "PRISMATIC RELIC: Every 3 matches fires a radiant full-arena piercing lance!",
            BaseDamage: 120, DamagePerLevel: 30, AoeRadius: 1.35f, Knockback: 0.90f, BaseCost: 99,
            IsPrismaticExclusive: true),

        new("eclipse_watch", "Blood-Moon Eclipse Watch",
            "PRISMATIC RELIC: Slows all enemies 25% and triggers periodic 2.5s Eclipse Freeze!",
            AffinityColor: -1, PairAccessoryId: string.Empty,
            EvolvedName: "Blood-Moon Eclipse Watch",
            EvolvedDescription: "PRISMATIC RELIC: Slows all enemies 25% and triggers periodic 2.5s Eclipse Freeze!",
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
    public static bool CanEvolve(OwnedWeaponState weapon, List<string> ownedAccessories, int requiredLevel)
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
    ///     Generates a cleanly categorized 5-slot Black Market Shop shelf:
    ///     [0..1] Weapons, [2] Relic Accessory, [3] Gothic Mercenary, [4] Supply / Scroll.
    ///     Preserves locked unpurchased items in their exact category slot.
    /// </summary>
    public static List<ShopOfferState> RollShopOffers(
        List<ShopOfferState> previousOffers,
        List<OwnedWeaponState> ownedWeapons,
        List<string> ownedAccessories,
        List<OwnedMercenaryState> ownedMercs,
        int maxMercs,
        int sanctumHp,
        int maxSanctumHp,
        float priceMultiplier,
        Func<int, int> nextInt)
    {
        ArgumentNullException.ThrowIfNull(previousOffers);
        ArgumentNullException.ThrowIfNull(ownedWeapons);
        ArgumentNullException.ThrowIfNull(ownedAccessories);
        ArgumentNullException.ThrowIfNull(ownedMercs);
        ArgumentNullException.ThrowIfNull(nextInt);

        var result = new ShopOfferState?[5];
        var usedWeapons = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < previousOffers.Count && i < 5; i++)
        {
            var prev = previousOffers[i];
            if (prev.Locked && !prev.Purchased)
            {
                result[i] = new ShopOfferState
                {
                    Kind = prev.Kind,
                    ItemId = prev.ItemId,
                    Cost = prev.Cost,
                    Purchased = false,
                    Locked = true
                };
                if (prev.Kind == ShopOfferKind.Weapon)
                    usedWeapons.Add(prev.ItemId);
            }
        }

        // Slots 0 & 1: Weapons (new or upgrades, weighted toward owned weapons)
        var weaponPool = new List<ShopOfferState>();
        foreach (var w in _weapons)
        {
            if (w.IsPrismaticExclusive || usedWeapons.Contains(w.Id))
                continue;
            var owned = ownedWeapons.Find(o => string.Equals(o.Id, w.Id, StringComparison.Ordinal));
            if (owned is not null)
            {
                if (owned.Level < DefaultEvolveLevel && !owned.Evolved)
                {
                    var offer = new ShopOfferState { Kind = ShopOfferKind.Weapon, ItemId = w.Id, Cost = ScalePrice(w.BaseCost + owned.Level * 3, priceMultiplier) };
                    weaponPool.Add(offer);
                    weaponPool.Add(offer);
                }
            }
            else if (ownedWeapons.Count < MaxWeaponSlots)
            {
                weaponPool.Add(new ShopOfferState { Kind = ShopOfferKind.Weapon, ItemId = w.Id, Cost = ScalePrice(w.BaseCost, priceMultiplier) });
            }
        }

        for (var slot = 0; slot < 2; slot++)
        {
            if (result[slot] is not null)
                continue;
            var picked = PickUnique(weaponPool, usedWeapons, nextInt);
            result[slot] = picked ?? new ShopOfferState { Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = ScalePrice(12, priceMultiplier) };
        }

        // Slot 2: Relic Accessory (weighted toward owned weapon evolution pairs!)
        if (result[2] is null)
        {
            var accPool = new List<ShopOfferState>();
            foreach (var a in _accessories)
            {
                if (ownedAccessories.Contains(a.Id) || ownedAccessories.Count >= MaxAccessorySlots)
                    continue;
                var offer = new ShopOfferState { Kind = ShopOfferKind.Accessory, ItemId = a.Id, Cost = ScalePrice(a.BaseCost, priceMultiplier) };
                accPool.Add(offer);
                if (ownedWeapons.Exists(w => string.Equals(w.Id, a.PairWeaponId, StringComparison.Ordinal)))
                    accPool.Add(offer);
            }

            result[2] = accPool.Count > 0
                ? CloneOffer(accPool[nextInt(accPool.Count)])
                : new ShopOfferState { Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = ScalePrice(12, priceMultiplier) };
        }

        // Slot 3: Gothic Mercenary (hire or star-up)
        if (result[3] is null)
        {
            var mercPool = new List<ShopOfferState>();
            foreach (var m in _mercenaries)
            {
                var owned = ownedMercs.Find(o => string.Equals(o.Id, m.Id, StringComparison.Ordinal));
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

            result[3] = mercPool.Count > 0
                ? CloneOffer(mercPool[nextInt(mercPool.Count)])
                : new ShopOfferState { Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = ScalePrice(12, priceMultiplier) };
        }

        // Slot 4: Scroll / Sanctum Supply (Hextech Scroll or Sanctum Elixir)
        if (result[4] is null)
        {
            var offerScroll = sanctumHp >= maxSanctumHp || nextInt(100) < 42;
            result[4] = offerScroll
                ? new ShopOfferState { Kind = ShopOfferKind.AugmentScroll, ItemId = "hextech_scroll", Cost = ScalePrice(34, priceMultiplier) }
                : new ShopOfferState { Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = ScalePrice(12, priceMultiplier) };
        }

        return result.Where(static o => o is not null).Select(static o => o!).ToList();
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

    public static string SerializeWeapons(List<OwnedWeaponState> list) => JsonSerializer.Serialize(list, _jsonOptions);
    public static List<OwnedWeaponState> DeserializeWeapons(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<OwnedWeaponState>>(json, _jsonOptions) ?? []);

    public static string SerializeMercenaries(List<OwnedMercenaryState> list) => JsonSerializer.Serialize(list, _jsonOptions);
    public static List<OwnedMercenaryState> DeserializeMercenaries(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<OwnedMercenaryState>>(json, _jsonOptions) ?? []);

    public static string SerializeShopOffers(List<ShopOfferState> list) => JsonSerializer.Serialize(list, _jsonOptions);
    public static List<ShopOfferState> DeserializeShopOffers(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<ShopOfferState>>(json, _jsonOptions) ?? []);

    public static string SerializeReward(StageRewardSummary? summary) =>
        summary is null ? string.Empty : JsonSerializer.Serialize(summary, _jsonOptions);
    public static StageRewardSummary? DeserializeReward(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<StageRewardSummary>(json, _jsonOptions);
}
