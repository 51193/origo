using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>JSON payload for buying a Black Market Shop offer.</summary>
public sealed record ShopBuyRequest(int OfferIndex);

/// <summary>JSON payload for toggling lock state on a Black Market Shop offer.</summary>
public sealed record ShopLockRequest(int OfferIndex);

/// <summary>JSON payload for evolving a max-level weapon via Blood-Moon Forge.</summary>
public sealed record ShopEvolveRequest(string WeaponId);

/// <summary>JSON payload for cycling a deployed mercenary's 2D formation wing.</summary>
public sealed record ShopMercWingRequest(int MercIndex);

/// <summary>JSON payload for per-slot independent Hextech Augment reroll.</summary>
public sealed record AugmentRerollRequest(int SlotIndex);

/// <summary>ActiveStrategy to purchase an item from the Blood-Moon Black Market Shop.</summary>
[StrategyIndex(Match3Keys.ShopBuyActive)]
public sealed class ShopBuyActiveStrategy : ActiveStrategyJsonBase<ShopBuyRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, ShopBuyRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);

        if (!entity.TryGetData<bool>(Match3Keys.BattleShopOpen, out var shopOpen) || !shopOpen)
            return ActiveStrategyResults.Err("shop_closed");

        var offers = ArsenalCatalog.DeserializeShopOffers(entity.TryGetData<string>(Match3Keys.BattleShopOffersJson, out var offersJson) ? offersJson : null);
        if (input.OfferIndex < 0 || input.OfferIndex >= offers.Count)
            return ActiveStrategyResults.Err("invalid_offer_index");

        var offer = offers[input.OfferIndex];
        if (offer.Purchased)
            return ActiveStrategyResults.Err("already_purchased");

        var ascension = Match3Balance.ClampAscension(entity.TryGetData<int>(Match3Keys.BattleAscension, out var rawAsc) ? rawAsc : 0);
        var ascProfile = Match3Balance.GetProfile(ascension);
        var gold = entity.TryGetData<int>(Match3Keys.BattleGold, out var g) ? g : 0;
        var totalCost = offer.Cost + (offer.WaxSealed ? Match3Balance.WaxSealBreakFee : 0);
        if (gold < totalCost)
            return ActiveStrategyResults.Err("insufficient_gold");

        var stats = BoardStateHelper.GetAugmentStats(entity);
        var maxWeaponLevel = ArsenalCatalog.DefaultEvolveLevel + ascProfile.WeaponEvolveLevelBonus;
        var weapons = ArsenalCatalog.DeserializeWeapons(entity.TryGetData<string>(Match3Keys.BattleWeaponsJson, out var weaponsJson) ? weaponsJson : null);
        var accessories = AugmentCatalog.DeserializeStringList(entity.TryGetData<string>(Match3Keys.BattleAccessoriesJson, out var accessoriesJson) ? accessoriesJson : null);
        var mercs = ArsenalCatalog.DeserializeMercenaries(entity.TryGetData<string>(Match3Keys.BattleMercenariesJson, out var mercsJson) ? mercsJson : null);

        switch (offer.Kind)
        {
            case ShopOfferKind.Weapon:
                var existingW = weapons.Find(w => string.Equals(w.Id, offer.ItemId, StringComparison.Ordinal));
                if (existingW is not null)
                {
                    if (existingW.Level >= maxWeaponLevel || existingW.Evolved)
                        return ActiveStrategyResults.Err("weapon_maxed");
                    existingW.Level++;
                }
                else
                {
                    if (weapons.Count >= ArsenalCatalog.MaxWeaponSlots)
                        return ActiveStrategyResults.Err("weapon_slots_full");
                    weapons.Add(new OwnedWeaponState { Id = offer.ItemId, Level = 1, Evolved = false });
                }

                entity.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons(weapons));
                break;

            case ShopOfferKind.Accessory:
                if (accessories.Contains(offer.ItemId) || accessories.Count >= ArsenalCatalog.MaxAccessorySlots)
                    return ActiveStrategyResults.Err("accessory_unavailable");
                accessories.Add(offer.ItemId);
                entity.SetData(Match3Keys.BattleAccessoriesJson, AugmentCatalog.SerializeStringList(accessories));
                if (string.Equals(offer.ItemId, "crimson_chalice", StringComparison.Ordinal))
                {
                    var maxHp = (entity.TryGetData<int>(Match3Keys.BattleSanctumMaxHp, out var rawMaxHp) ? rawMaxHp : 0) + 1;
                    var hp = Math.Min(maxHp, (entity.TryGetData<int>(Match3Keys.BattleSanctumHp, out var rawHp) ? rawHp : 0) + 1);
                    entity.SetData(Match3Keys.BattleSanctumMaxHp, maxHp);
                    entity.SetData(Match3Keys.BattleSanctumHp, hp);
                }

                break;

            case ShopOfferKind.Mercenary:
                var existingM = mercs.Find(m => string.Equals(m.Id, offer.ItemId, StringComparison.Ordinal));
                if (existingM is not null)
                {
                    if (existingM.Star >= 3)
                        return ActiveStrategyResults.Err("merc_maxed");
                    existingM.Copies++;
                    existingM.Star = ArsenalCatalog.StarForCopies(existingM.Copies);
                }
                else
                {
                    if (mercs.Count >= stats.MaxMercenaries)
                        return ActiveStrategyResults.Err("merc_slots_full");
                    int[] defaultWings = [0, 1, -1, 1, -1];
                    var wing = defaultWings[mercs.Count % defaultWings.Length];
                    mercs.Add(new OwnedMercenaryState { Id = offer.ItemId, Copies = 1, Star = 1, WingSlot = wing });
                }

                entity.SetData(Match3Keys.BattleMercenariesJson, ArsenalCatalog.SerializeMercenaries(mercs));
                break;

            case ShopOfferKind.SanctumHeal:
                var curHp = entity.TryGetData<int>(Match3Keys.BattleSanctumHp, out var rawCurHp) ? rawCurHp : 0;
                var capHp = Math.Max(ascProfile.StartingSanctumHp, entity.TryGetData<int>(Match3Keys.BattleSanctumMaxHp, out var rawCapHp) ? rawCapHp : 0);
                if (curHp < capHp)
                {
                    entity.SetData(Match3Keys.BattleSanctumHp, Math.Min(capHp, curHp + 2));
                }
                else if (capHp < 10)
                {
                    // At full HP, Sanctum Elixir reinforces the barrier (+1 Max HP & +1 HP, up to 10)!
                    entity.SetData(Match3Keys.BattleSanctumMaxHp, capHp + 1);
                    entity.SetData(Match3Keys.BattleSanctumHp, capHp + 1);
                }
                else
                {
                    return ActiveStrategyResults.Err("sanctum_maxed");
                }
                break;

            case ShopOfferKind.AugmentScroll:
                entity.SetData(Match3Keys.BattleScrollsBought, (entity.TryGetData<int>(Match3Keys.BattleScrollsBought, out var scrolls) ? scrolls : 0) + 1);
                entity.SetData(Match3Keys.BattleStageScrollBought, true);
                var ownedAugs = AugmentCatalog.DeserializeStringList(entity.TryGetData<string>(Match3Keys.AugmentsOwnedJson, out var ownedJson) ? ownedJson : null);
                var skills = AugmentCatalog.DeserializeActiveSkills(entity.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson, out var skillsJson) ? skillsJson : null);
                BattleControllerStrategy.OpenAugmentDraft(entity, ownedAugs, skills);
                break;
        }

        offer.Purchased = true;
        offer.Locked = false;
        offer.WaxSealed = false;
        var goldAfter = gold - totalCost;
        entity.SetData(Match3Keys.BattleGold, goldAfter);
        entity.SetData(Match3Keys.BattleShopOffersJson, ArsenalCatalog.SerializeShopOffers(offers));
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("shop_buy", new Dictionary<string, object?>
            {
                ["offer_idx"] = input.OfferIndex,
                ["slot_idx"] = offer.SlotIndex,
                ["kind"] = offer.Kind.ToString(),
                ["item_id"] = offer.ItemId,
                ["cost"] = totalCost,
                ["gold_before"] = gold,
                ["gold_after"] = goldAfter,
                ["accepted"] = true
            });
        }

        ctx.Logger.Log(LogLevel.Info, "Match3Shop", $"Purchased {offer.Kind}:{offer.ItemId} for {totalCost}g.");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to reroll the unlocked shelves of the Black Market Shop.</summary>
[StrategyIndex(Match3Keys.ShopRerollActive)]
public sealed class ShopRerollActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!entity.TryGetData<bool>(Match3Keys.BattleShopOpen, out var shopOpen) || !shopOpen)
            return ActiveStrategyResults.Err("shop_closed");

        var freeRerolls = entity.TryGetData<int>(Match3Keys.BattleShopFreeRerolls, out var rawFree) ? rawFree : 0;
        var rerollCost = Math.Max(2, entity.TryGetData<int>(Match3Keys.BattleShopRerollCost, out var rawCost) ? rawCost : 0);
        var gold = entity.TryGetData<int>(Match3Keys.BattleGold, out var rawGold) ? rawGold : 0;

        var usedFree = freeRerolls > 0;
        var paidCost = 0;
        if (usedFree)
        {
            entity.SetData(Match3Keys.BattleShopFreeRerolls, freeRerolls - 1);
        }
        else
        {
            if (gold < rerollCost)
                return ActiveStrategyResults.Err("insufficient_gold");
            paidCost = rerollCost;
            entity.SetData(Match3Keys.BattleGold, gold - rerollCost);
            entity.SetData(Match3Keys.BattleShopRerollCost, rerollCost + 2);
        }

        BattleControllerStrategy.RollShopShelf(entity, preserveLocked: true);
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("shop_reroll", new Dictionary<string, object?>
            {
                ["free_used"] = usedFree,
                ["cost"] = paidCost,
                ["gold_after"] = entity.TryGetData<int>(Match3Keys.BattleGold, out var goldAfter) ? goldAfter : 0
            });
        }

        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to lock or unlock a Black Market Shop slot for the next stage.</summary>
[StrategyIndex(Match3Keys.ShopToggleLockActive)]
public sealed class ShopToggleLockActiveStrategy : ActiveStrategyJsonBase<ShopLockRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, ShopLockRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(input);

        var offers = ArsenalCatalog.DeserializeShopOffers(entity.TryGetData<string>(Match3Keys.BattleShopOffersJson, out var offersJson) ? offersJson : null);
        if (input.OfferIndex < 0 || input.OfferIndex >= offers.Count)
            return ActiveStrategyResults.Err("invalid_offer_index");

        if (offers[input.OfferIndex].Purchased)
            return ActiveStrategyResults.Err("already_purchased");

        offers[input.OfferIndex].Locked = !offers[input.OfferIndex].Locked;
        entity.SetData(Match3Keys.BattleShopOffersJson, ArsenalCatalog.SerializeShopOffers(offers));
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("shop_lock", new Dictionary<string, object?>
            {
                ["offer_idx"] = input.OfferIndex,
                ["item_id"] = offers[input.OfferIndex].ItemId,
                ["locked"] = offers[input.OfferIndex].Locked
            });
        }

        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to perform Blood-Moon Forge weapon evolution into a Vampire-Survivors Super-Weapon.</summary>
[StrategyIndex(Match3Keys.ShopEvolveActive)]
public sealed class ShopEvolveActiveStrategy : ActiveStrategyJsonBase<ShopEvolveRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, ShopEvolveRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);

        var weapons = ArsenalCatalog.DeserializeWeapons(entity.TryGetData<string>(Match3Keys.BattleWeaponsJson, out var weaponsJson) ? weaponsJson : null);
        var accessories = AugmentCatalog.DeserializeStringList(entity.TryGetData<string>(Match3Keys.BattleAccessoriesJson, out var accessoriesJson) ? accessoriesJson : null);
        var stats = BoardStateHelper.GetAugmentStats(entity);
        var ascProfile = Match3Balance.GetProfile(entity.TryGetData<int>(Match3Keys.BattleAscension, out var rawAsc) ? rawAsc : 0);
        var requiredEvolveLevel = stats.WeaponEvolveLevel + ascProfile.WeaponEvolveLevelBonus;

        var target = weapons.Find(w => string.Equals(w.Id, input.WeaponId, StringComparison.Ordinal));
        if (target is null || !ArsenalCatalog.CanEvolve(target, accessories, requiredEvolveLevel))
            return ActiveStrategyResults.Err("not_evolvable");

        target.Evolved = true;
        entity.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons(weapons));
        if (Match3Telemetry.HasListeners)
            Match3Telemetry.Emit("shop_evolve", new Dictionary<string, object?> { ["weapon_id"] = target.Id });
        ctx.Logger.Log(LogLevel.Info, "Match3Shop", $"Blood-Moon Forge evolved weapon '{target.Id}'!");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to cycle a mercenary's 2D formation wing (-1 Bottom, 0 Center, +1 Top).</summary>
[StrategyIndex(Match3Keys.ShopCycleMercWingActive)]
public sealed class ShopCycleMercWingActiveStrategy : ActiveStrategyJsonBase<ShopMercWingRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, ShopMercWingRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(input);

        var mercs = ArsenalCatalog.DeserializeMercenaries(entity.TryGetData<string>(Match3Keys.BattleMercenariesJson, out var mercsJson) ? mercsJson : null);
        if (input.MercIndex < 0 || input.MercIndex >= mercs.Count)
            return ActiveStrategyResults.Err("invalid_merc_index");

        mercs[input.MercIndex].WingSlot = mercs[input.MercIndex].WingSlot switch
        {
            -1 => 0,
            0 => 1,
            _ => -1
        };
        entity.SetData(Match3Keys.BattleMercenariesJson, ArsenalCatalog.SerializeMercenaries(mercs));
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to close the Black Market Shop and launch the next battle stage.</summary>
[StrategyIndex(Match3Keys.ShopNextStageActive)]
public sealed class ShopNextStageActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!entity.TryGetData<bool>(Match3Keys.BattleShopOpen, out var shopOpen) || !shopOpen)
            return ActiveStrategyResults.Err("shop_closed");

        if (Match3Telemetry.HasListeners)
        {
            var weapons = ArsenalCatalog.DeserializeWeapons(entity.TryGetData<string>(Match3Keys.BattleWeaponsJson, out var weaponsJson) ? weaponsJson : null);
            var accessories = AugmentCatalog.DeserializeStringList(entity.TryGetData<string>(Match3Keys.BattleAccessoriesJson, out var accessoriesJson) ? accessoriesJson : null);
            var mercs = ArsenalCatalog.DeserializeMercenaries(entity.TryGetData<string>(Match3Keys.BattleMercenariesJson, out var mercsJson) ? mercsJson : null);
            Match3Telemetry.Emit("shop_exit_next_stage", new Dictionary<string, object?>
            {
                ["leaving_stage"] = entity.TryGetData<int>(Match3Keys.BattleStage, out var stage) ? stage : 0,
                ["gold_remaining"] = entity.TryGetData<int>(Match3Keys.BattleGold, out var gold) ? gold : 0,
                ["weapons_count"] = weapons.Count,
                ["accessories_count"] = accessories.Count,
                ["mercs_count"] = mercs.Count
            });
        }

        BattleControllerStrategy.AdvanceToNextStage(entity, ctx);
        return ActiveStrategyResults.Ok();
    }
}
