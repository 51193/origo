using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Logging;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;
using Origo.TestSupport;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

/// <summary>
///     Real-path regression tests for balance defects discovered during mathematical modeling
///     (sticky freeze damage multiplier, uniform reroll rarity exploit, infinite evolved blood_scythe
///     healing, uncapped topaz_gold faucet, and inner-ring weapons ignoring alchemy_tar AoE scaling).
/// </summary>
[Collection("Match3Host")]
public sealed class BalanceRegressionTests
{
    [Fact]
    public void ActiveTimeFreeze_ResetsFreezeDamageMultiplierWhenTimerExpires()
    {
        using var host = CreateBattleHost();
        var battle = host.Runtime.SessionManager.ForegroundSession!.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, ["active_time_freeze"]);

        var castRes = battle.InvokeStrategy(
            Match3Keys.AugmentCastSkillActive,
            JsonSerializer.Serialize(new CastSkillRequest("active_time_freeze")));
        Assert.Equal("\"ok\"", castRes?.ToString());
        Assert.True(battle.GetData<float>(Match3Keys.AugmentsFreezeTimer) > 5.0f);
        Assert.True(battle.GetData<float>(Match3Keys.AugmentsFreezeDamageMult) > 1.3f);

        // Advance past the 5.5s stasis duration so freeze expires completely.
        for (var i = 0; i < 70; i++)
            host.DriveFrame(0.1);

        Assert.Equal(0f, battle.GetData<float>(Match3Keys.AugmentsFreezeTimer));
        Assert.Equal(1.0f, battle.GetData<float>(Match3Keys.AugmentsFreezeDamageMult));
    }

    [Fact]
    public void RollReplacementChoice_PreservesDraftRarityWeightsInsteadOfUniformSampling()
    {
        var rng = new Random(2026);
        var prismaticCount = 0;
        const int trials = 1200;
        var current = new List<string> { "sharp_blade", "lucky_crit", "swift_board" };

        for (var i = 0; i < trials; i++)
        {
            var pick = AugmentCatalog.RollReplacementChoice([], [], current, draftNumber: 0, minRarity: null, max => rng.Next(max));
            Assert.NotNull(pick);
            var def = AugmentCatalog.Find(pick!);
            Assert.NotNull(def);
            if (def!.Rarity == AugmentRarity.Prismatic)
                prismaticCount++;
        }

        // At Draft #0, weighted Prismatic rate is ~10-12%; uniform bug inflated it to ~28.6%.
        var prismaticRate = (double)prismaticCount / trials;
        Assert.InRange(prismaticRate, 0.04, 0.18);
    }

    [Fact]
    public void EvolvedBloodScythe_CapsSanctumHealToAtMostOncePerStage()
    {
        using var host = CreateBattleHost();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, []);

        battle.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons(
            [new OwnedWeaponState { Id = "blood_scythe", Level = 5, Evolved = true }]));
        battle.SetData(Match3Keys.BattleSanctumMaxHp, 5);
        battle.SetData(Match3Keys.BattleSanctumHp, 2);

        // Place a tanky enemy so 3 consecutive Match-3 score clears all trigger blood_scythe.
        var tank = new BattleEnemyState { Id = 10, Kind = BattleEnemyKind.Golem, Hp = 5000, MaxHp = 5000, PosX = 4.5f, PosY = 0f, Speed = 0.05f };
        tank.SyncDistance();
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([tank]));

        var score = board.GetData<int>(Match3Keys.BoardScore);
        for (var step = 0; step < 3; step++)
        {
            score += 60;
            board.SetData(Match3Keys.BoardCombo, 1);
            board.SetData(Match3Keys.BoardClearWaveIndex, 0);
            board.SetData(Match3Keys.BoardLastClearCount, 3);
            board.SetData(Match3Keys.BoardLastClearedColors, "0,0,0,0,3");
            board.SetData(Match3Keys.BoardScore, score);
            host.DriveFrame(0.05);
        }

        // Evolved blood_scythe may restore at most +1 Shield per stage (2 -> 3), never unlimited heals (2 -> 5).
        Assert.Equal(3, battle.GetData<int>(Match3Keys.BattleSanctumHp));
    }

    [Fact]
    public void TopazGold_RespectsPerStageFaucetCap()
    {
        using var host = CreateBattleHost();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, ["topaz_gold"]);

        var tank = new BattleEnemyState { Id = 10, Kind = BattleEnemyKind.Golem, Hp = 5000, MaxHp = 5000, PosX = 5.0f, PosY = 0f, Speed = 0.01f };
        tank.SyncDistance();
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([tank]));

        var startGold = battle.GetData<int>(Match3Keys.BattleGold);
        var score = board.GetData<int>(Match3Keys.BoardScore);
        for (var step = 0; step < 30; step++)
        {
            score += 30;
            board.SetData(Match3Keys.BoardCombo, 1);
            board.SetData(Match3Keys.BoardClearWaveIndex, 0);
            board.SetData(Match3Keys.BoardLastClearCount, 3);
            board.SetData(Match3Keys.BoardLastClearedColors, "0,0,0,3,0");
            board.SetData(Match3Keys.BoardScore, score);
            host.DriveFrame(0.05);
        }

        var earned = battle.GetData<int>(Match3Keys.BattleGold) - startGold;
        Assert.InRange(earned, 10, 24);
    }

    [Fact]
    public void WhirlBladeAndSanctumHammer_HonorAlchemyTarAoeMultiplier()
    {
        using var host = CreateBattleHost();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, []);

        // Equip whirl_blade + alchemy_tar (+22% AoE): base ring 2.45 * 1.22 = 2.989 > 2.85!
        battle.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons(
            [new OwnedWeaponState { Id = "whirl_blade", Level = 1, Evolved = false }]));
        battle.SetData(Match3Keys.BattleAccessoriesJson, AugmentCatalog.SerializeStringList(["alchemy_tar"]));

        // Place two enemies: closer bait so primary hero bolt hits bait, plus target at R=2.85 for whirl_blade ring check.
        var bait = new BattleEnemyState { Id = 1, Kind = BattleEnemyKind.Golem, Hp = 500, MaxHp = 500, PosX = 1.8f, PosY = 0f, Speed = 0f };
        bait.SyncDistance();
        var outer = new BattleEnemyState { Id = 2, Kind = BattleEnemyKind.Golem, Hp = 500, MaxHp = 500, PosX = -2.85f, PosY = 0f, Speed = 0f };
        outer.SyncDistance();
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([bait, outer]));

        var score = board.GetData<int>(Match3Keys.BoardScore) + 30;
        board.SetData(Match3Keys.BoardCombo, 1);
        board.SetData(Match3Keys.BoardClearWaveIndex, 0);
        board.SetData(Match3Keys.BoardLastClearCount, 3);
        board.SetData(Match3Keys.BoardLastClearedColors, "3,0,0,0,0");
        board.SetData(Match3Keys.BoardScore, score);
        host.DriveFrame(0.05);

        var updated = BattleRules.DeserializeEnemies(battle.GetData<string>(Match3Keys.BattleEnemiesJson));
        var outerAfter = updated.Find(static e => e.Id == 2);
        Assert.NotNull(outerAfter);
        Assert.True(outerAfter!.Hp < 500, $"Expected whirl_blade with alchemy_tar to hit enemy at R=2.85, but HP remained {outerAfter.Hp}.");
    }

    [Fact]
    public void ThreeBucketDamageAndBossLeakyBucketCap_BoundBurstOutput()
    {
        var stacked = AugmentCatalog.EvaluateStats(
        [
            "sharp_blade", "sharp_blade", "combo_mastery_1", "bomb_mastery_1",
            "color_red_fury", "lucky_crit", "crit_overload", "blood_loan"
        ]);
        var mult = Match3Balance.ComputeThreeBucketDamageMultiplier(
            stacked, accDamageMult: 1.20f, combo: 4, clearCount: 5,
            freezeTimer: 2.0f, freezeDamageMult: 1.40f, redMatched: true, isCrit: true);

        // Three-bucket formula stays bounded well below the old 8-way product (~16x+).
        Assert.InRange(mult, 6.0f, 13.0f);

        // Leaky-bucket Boss DPS cap prevents single-frame deletion of Dracula (5,200 HP).
        var dracula = BattleRules.CreateBoss(id: 99, stage: 9, ascension: 0);
        var enemies = new List<BattleEnemyState> { dracula };
        var kills = BattleRules.ApplyDamage(enemies, damage: 10000, out _);
        Assert.Equal(0, kills);
        Assert.Single(enemies);
        Assert.True(dracula.Hp > dracula.MaxHp * 0.65f, $"Expected Boss soft-cap to absorb burst, remaining HP={dracula.Hp}/{dracula.MaxHp}.");

        // Draining the leaky bucket over 1.2s restores full normal-hit damage headroom.
        BattleRules.TickBossDpsBuckets(enemies, 1.2f);
        Assert.True(dracula.DpsWindowDamage < dracula.MaxHp * 0.10f);
    }

    [Fact]
    public void FourColorBoard_PreservesAmethystBurstAndBloodScytheAffinity()
    {
        using var host = CreateBattleHost();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, ["color_reduce_4"]);

        Assert.Equal(AugmentRarity.Prismatic, AugmentCatalog.Find("color_reduce_4")!.Rarity);
        board.SetData(Match3Keys.BoardColorCount, 4);
        battle.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons(
            [new OwnedWeaponState { Id = "blood_scythe", Level = 1, Evolved = false }]));
        battle.SetData(Match3Keys.BattleMercenariesJson, ArsenalCatalog.SerializeMercenaries(
            [new OwnedMercenaryState { Id = "merc_crossbow", Copies = 1, Star = 1, AttackTimer = 99f }]));

        var target = new BattleEnemyState { Id = 1, Kind = BattleEnemyKind.Golem, Hp = 500, MaxHp = 500, PosX = 3.5f, PosY = 0f, Speed = 0f };
        target.SyncDistance();
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([target]));

        // Clear Red gems only (no Blue, no Purple) at Combo x3 on a 4-color board:
        // must STILL trigger merc_crossbow via 4-color squad synergy burst!
        board.SetData(Match3Keys.BoardCombo, 3);
        board.SetData(Match3Keys.BoardLastDispatchedWaveIndex, 0);
        board.SetData(Match3Keys.BoardLastClearCount, 3);
        board.SetData(Match3Keys.BoardLastClearedColors, "3,0,0,0,0");
        board.SetData(Match3Keys.BoardScore, board.GetData<int>(Match3Keys.BoardScore) + 45);
        host.DriveFrame(0.05);

        var cues = BattleRules.DeserializeVfxCues(
            battle.TryGetData<string>(Match3Keys.BattleVfxEventsJson, out var cuesJson) ? cuesJson : null);
        Assert.Contains(cues, static c => c.Kind == "merc_crossbow" && c.GemColor == 4);
    }

    [Fact]
    public void SubWaveNormalization_FiresWeaponsOnlyOnFirstWaveOfLayer()
    {
        using var host = CreateBattleHost();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, []);

        battle.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons(
            [new OwnedWeaponState { Id = "holy_water", Level = 1, Evolved = false }]));
        var tank = new BattleEnemyState { Id = 1, Kind = BattleEnemyKind.Golem, Hp = 1000, MaxHp = 1000, PosX = 4.0f, PosY = 0f, Speed = 0f };
        tank.SyncDistance();
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([tank]));

        // Wave 0 of cascade layer: holy_water fires once.
        board.SetData(Match3Keys.BoardCombo, 1);
        board.SetData(Match3Keys.BoardLastDispatchedWaveIndex, 0);
        board.SetData(Match3Keys.BoardLastClearedColors, "0,0,3,0,0");
        board.SetData(Match3Keys.BoardScore, board.GetData<int>(Match3Keys.BoardScore) + 30);
        host.DriveFrame(0.05);
        var wave0Cues = BattleRules.DeserializeVfxCues(
            battle.TryGetData<string>(Match3Keys.BattleVfxEventsJson, out var wave0Json) ? wave0Json : null);
        Assert.Contains(wave0Cues, static c => c.Kind == "holy_water");

        // Wave 1 (BFS sub-wave of same layer): Hero bolt still hits, but holy_water must NOT re-fire.
        var seqBefore = battle.TryGetData<int>(Match3Keys.BattleVfxSeq, out var sBefore) ? sBefore : 0;
        board.SetData(Match3Keys.BoardLastDispatchedWaveIndex, 1);
        board.SetData(Match3Keys.BoardScore, board.GetData<int>(Match3Keys.BoardScore) + 30);
        host.DriveFrame(0.05);
        Assert.Equal(seqBefore, battle.TryGetData<int>(Match3Keys.BattleVfxSeq, out var sAfter) ? sAfter : 0);
    }

    [Fact]
    public void TimeDilationAndBossFreezeResilience_NeverStallBossCompletely()
    {
        using var host = CreateBattleHost();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, ["combo_mastery_1", "combo_frost_nova", "combo_time_dilation"]);

        var boss = BattleRules.CreateBoss(id: 50, stage: 3, ascension: 0);
        var startDist = boss.Distance;
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([boss]));
        battle.SetData(Match3Keys.AugmentsFreezeTimer, 3.0f);
        board.SetData(Match3Keys.BoardPhase, Match3Keys.PhaseClearing);

        for (var i = 0; i < 15; i++)
            host.DriveFrame(0.1);

        var updated = BattleRules.DeserializeEnemies(battle.GetData<string>(Match3Keys.BattleEnemiesJson));
        var bossAfter = updated.Find(static e => e.IsBoss);
        Assert.NotNull(bossAfter);
        Assert.True(bossAfter!.Distance < startDist, $"Boss must retain partial advance speed even during freeze + time dilation (start={startDist:F2}, after={bossAfter.Distance:F2}).");
    }

    [Fact]
    public void EscalatingScrollPricingAndAscensionScaling_WorkCorrectly()
    {
        Assert.Equal(34, Match3Balance.ComputeScrollBaseCost(0));
        Assert.Equal(56, Match3Balance.ComputeScrollBaseCost(1));
        Assert.Equal(78, Match3Balance.ComputeScrollBaseCost(2));
        Assert.Equal(4, ArsenalCatalog.DefaultEvolveLevel);
        Assert.Equal(16, Match3Balance.AllAscensionTiers.Count);
        Assert.Equal(10, Match3Balance.ComputeMaxLockedTiles(ascension: 10, 9));
        Assert.Equal(12, Match3Balance.ComputeMaxLockedTiles(ascension: 10, 10));

        Assert.Equal(1.0f, ArsenalCatalog.DamageMultiplierForCopies(1));
        Assert.Equal(1.70f, ArsenalCatalog.DamageMultiplierForCopies(2));
        Assert.Equal(2.15f, ArsenalCatalog.DamageMultiplierForCopies(3));
        Assert.Equal(2.75f, ArsenalCatalog.DamageMultiplierForCopies(4));

        var a0Mob = BattleRules.CreateEnemy(id: 4, stage: 5, ascension: 0);
        var a15Mob = BattleRules.CreateEnemy(id: 4, stage: 5, ascension: 15);
        Assert.True(a15Mob.MaxHp > a0Mob.MaxHp * 1.45f);

        var a0Boss = BattleRules.CreateBoss(id: 99, stage: 9, ascension: 0);
        var a15Boss = BattleRules.CreateBoss(id: 99, stage: 9, ascension: 15);
        Assert.True(a15Boss.MaxHp > a0Boss.MaxHp * 1.50f);

        // Once stageScrollBought == true, RollShopOffers must not offer another hextech_scroll during that shop visit.
        var rng = new Random(7);
        for (var i = 0; i < 15; i++)
        {
            var offers = ArsenalCatalog.RollShopOffers([], [], [], [], 3, 5, 5, 1f, max => rng.Next(max), scrollsBought: 1, stageScrollBought: true);
            Assert.DoesNotContain(offers, static o => o.Kind == ShopOfferKind.AugmentScroll);
        }
    }

    [Fact]
    public void AscensionTiers_EnforceCoreMechanicRulesAcrossA2ToA15()
    {
        // A2: Starting Sanctum HP = 4; A4: Reroll cost = 8, Price x1.15; A9: Evolve bonus +1; A15: Double-Lord & no auto-heal.
        Assert.Equal(5, Match3Balance.GetProfile(0).StartingSanctumHp);
        Assert.Equal(4, Match3Balance.GetProfile(2).StartingSanctumHp);
        Assert.Equal(8, Match3Balance.GetProfile(4).ShopBaseRerollCost);
        Assert.Equal(2, Match3Balance.GetProfile(8).CurseSealLayers);
        Assert.Equal(1, Match3Balance.GetProfile(9).WeaponEvolveLevelBonus);
        Assert.True(Match3Balance.GetProfile(15).FinalDoubleLordTrial);
        Assert.True(Match3Balance.GetProfile(15).DisableStageAutoHeal);

        // A6: Elite knockback triggers temporary Iron Poise armor (-40% damage taken) and tighter knockback factor.
        var elite = new BattleEnemyState { Id = 80, Kind = BattleEnemyKind.Golem, Hp = 500, MaxHp = 500, PosX = 3.0f, PosY = 0f, IsElite = true };
        elite.SyncDistance();
        BattleRules.KnockbackAll([elite], 1.0f, ascension: 6);
        Assert.True(elite.PoiseArmorTimer > 1.0f, "A6 Elite must gain Iron Poise armor when knocked back.");

        // A11: Scarlet Frenzy accelerates foes within inner Sanctum ring.
        var near = new BattleEnemyState { Id = 81, Kind = BattleEnemyKind.Goblin, Hp = 40, MaxHp = 40, PosX = 2.0f, PosY = 0f, Speed = 0.5f };
        var far = new BattleEnemyState { Id = 82, Kind = BattleEnemyKind.Goblin, Hp = 40, MaxHp = 40, PosX = 5.0f, PosY = 0f, Speed = 0.5f };
        BattleRules.AdvanceEnemies([near, far], 0.5f, scarletFrenzy: true);
        Assert.True(near.InFrenzy);
        Assert.False(far.InFrenzy);
        Assert.True((2.0f - near.Distance) > (5.0f - far.Distance) * 1.35f);

        // A12: Wax-sealed bay generated when sealOneBay=true.
        var rng = new Random(19);
        var sealedOffers = ArsenalCatalog.RollShopOffers([], [], [], [], 3, 4, 4, 1.15f, max => rng.Next(max), sealOneBay: true);
        Assert.Equal(1, sealedOffers.Count(static o => o.WaxSealed));

        // A13: Chromatic Ward Elite takes 2.0x break damage from matching color vs 0.65x from mismatched color.
        var wardEliteA = BattleRules.CreateEnemy(id: 12, stage: 5, overrideX: 3.0f, overrideY: 0f, ascension: 13, kindOverride: BattleEnemyKind.Golem);
        var wardEliteB = BattleRules.CreateEnemy(id: 12, stage: 5, overrideX: 3.0f, overrideY: 0f, ascension: 13, kindOverride: BattleEnemyKind.Golem);
        Assert.True(wardEliteA.WardColor is >= 0 and <= 3 && wardEliteA.WardHp > 0);
        var matchColor = wardEliteA.WardColor;
        var wrongColor = (matchColor + 1) % 4;
        BattleRules.ApplyDamage([wardEliteA], 60, out _, attackColor: matchColor);
        BattleRules.ApplyDamage([wardEliteB], 60, out _, attackColor: wrongColor);
        Assert.True(wardEliteA.WardHp < wardEliteB.WardHp, "Matching gem color must shred Chromatic Ward faster.");

        // A7: Shared draft reroll pool + A10 Bloodstone unswappable + A14 Boss Phase-2 mechanic via live OrigoHost.
        using var host = CreateBattleHost("ascension-mechanics-e2e");
        host.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 14);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        battle.InvokeStrategy(Match3Keys.BattleResetActive);
        Assert.Equal(14, battle.GetData<int>(Match3Keys.BattleAscension));
        Assert.Equal(4, battle.GetData<int>(Match3Keys.BattleSanctumMaxHp));
        Assert.Equal(1, battle.GetData<int>(Match3Keys.AugmentsRerollsLeft)); // A7 shared 1-reroll pool

        // Pick first augment, then verify A14 Boss Phase-2 spawns Bloodstones/escorts below 55% HP.
        var choices = AugmentCatalog.DeserializeStringList(battle.GetData<string>(Match3Keys.AugmentsPendingChoicesJson));
        battle.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(choices[0])));
        var boss = BattleRules.CreateBoss(id: 700, stage: 3, ascension: 14);
        boss.Hp = (int)(boss.MaxHp * 0.45f);
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([boss]));
        host.DriveFrame(0.05);

        Assert.Equal(1, battle.GetData<int>(Match3Keys.BattleBossPhase2Seq));
        var enemiesAfterPhase2 = BattleRules.DeserializeEnemies(battle.GetData<string>(Match3Keys.BattleEnemiesJson));
        Assert.True(enemiesAfterPhase2.Count >= 5, "A14 Gargoyle King Phase-2 must summon Bat-Fiend escorts.");
        var hasBloodstone = session.GetEntities().Any(static e =>
            !e.IsPendingKill && e.TryGetData<bool>(Match3Keys.TileBloodstone, out var bs) && bs);
        Assert.True(hasBloodstone, "A14 Gargoyle King Phase-2 must drop Bloodstone obstacles onto the board.");
    }

    [Fact]
    public void Ascension8And10_DoubleLayerCurseCracksAndBloodstoneShattersForGoldAndCd()
    {
        using var host = CreateBattleHost("a8-a10-board-test");
        host.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 10);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        StartBattleWithAugments(battle, ["active_shockwave"]);
        battle.SetData(Match3Keys.BattleGold, 10);
        battle.SetData(Match3Keys.AugmentsActiveSkillsJson,
            AugmentCatalog.SerializeActiveSkills([new ActiveSkillSlotState { SkillId = "active_shockwave", CooldownRemaining = 10f, MaxCooldown = 12f }]));

        // Construct a deterministic horizontal 3-match at (0,0)-(2,0) via swapping (2,0) with (2,1),
        // with an A8 2-layer locked tile adjacent at (1,1) and an A10 Bloodstone adjacent at (0,1)!
        var tiles = new Dictionary<CellPos, ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || !e.TryGetData<string>(Match3Keys.TileKind, out var kind) || kind != "tile")
                continue;
            tiles[new CellPos(e.GetData<int>(Match3Keys.TileGridX), e.GetData<int>(Match3Keys.TileGridY))] = e;
            e.SetData(Match3Keys.TileSpecial, (int)SpecialKind.None);
            e.SetData(Match3Keys.TileLocked, false);
            e.SetData(Match3Keys.TileLockLayers, 0);
            e.SetData(Match3Keys.TileBloodstone, false);
        }

        // Fill checkerboard with colors 2/3 so only our scripted color-0 match fires.
        for (var x = 0; x < 8; x++)
        {
            for (var y = 0; y < 8; y++)
                tiles[new CellPos(x, y)].SetData(Match3Keys.TileColor, 2 + ((x + y) % 2));
        }

        tiles[new CellPos(0, 0)].SetData(Match3Keys.TileColor, 0);
        tiles[new CellPos(1, 0)].SetData(Match3Keys.TileColor, 0);
        tiles[new CellPos(2, 0)].SetData(Match3Keys.TileColor, 1);
        tiles[new CellPos(2, 1)].SetData(Match3Keys.TileColor, 0);

        // Place an A10 Bloodstone at (0,1) — verify direct swap with it is rejected!
        var bloodstoneTile = tiles[new CellPos(0, 1)];
        bloodstoneTile.SetData(Match3Keys.TileColor, Match3Keys.BloodstoneColor);
        bloodstoneTile.SetData(Match3Keys.TileBloodstone, true);
        var blockedSwap = board.InvokeStrategy(Match3Keys.BoardTrySwapActive, JsonSerializer.Serialize(new SwapRequest(0, 1, 0, 0)));
        Assert.Contains("Bloodstone", blockedSwap?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        // Place an A8 2-layer Cursed Lock at (1,1) adjacent to our match.
        var doubleLockedTile = tiles[new CellPos(1, 1)];
        doubleLockedTile.SetData(Match3Keys.TileLocked, true);
        doubleLockedTile.SetData(Match3Keys.TileLockLayers, 2);

        // Execute the match at (0,0)-(2,0): adjacent (1,1) should crack 2->1 and (0,1) Bloodstone should shatter!
        var okSwap = board.InvokeStrategy(Match3Keys.BoardTrySwapActive, JsonSerializer.Serialize(new SwapRequest(2, 0, 2, 1)));
        Assert.Equal("\"ok\"", okSwap?.ToString());

        for (var i = 0; i < 60; i++)
        {
            host.DriveFrame(0.05);
            if (string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
                break;
        }

        // After 1 adjacent clear, double-locked tile cracked from 2 -> 1 (still locked!).
        Assert.True(doubleLockedTile.TryGetData<bool>(Match3Keys.TileLocked, out var isLocked) && isLocked, "A8 2-layer curse should still remain locked after 1 crack.");
        Assert.Equal(1, doubleLockedTile.TryGetData<int>(Match3Keys.TileLockLayers, out var layers) ? layers : 0);

        // Bloodstone at (0,1) shattered and awarded +3g and -1.5s active skill cooldown!
        Assert.True(bloodstoneTile.IsPendingKill || !bloodstoneTile.TryGetData<bool>(Match3Keys.TileBloodstone, out var stillBloodstone) || !stillBloodstone);
        Assert.True(battle.GetData<int>(Match3Keys.BattleGold) >= 13, "Shattering A10 Bloodstone must award +3 gold.");
        var skills = AugmentCatalog.DeserializeActiveSkills(
            battle.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson, out var skillsJson) ? skillsJson : null);
        Assert.True(skills[0].CooldownRemaining <= 8.51f, $"Shattering A10 Bloodstone must reduce active skill cooldown by 1.5s (actual={skills[0].CooldownRemaining:F2}).");
    }

    [Fact]
    public void BattlefieldTempoCalibration_ProvidesGenerousReactionWindowAndScaledDamage()
    {
        // Calm battlefield tempo: even fastest Bat-Fiend swarmers give generous reaction time across the arena
        // so Match-3 cascades never starve the player of tactical space, while Hero/weapon damage scales in lockstep.
        var a0Bat = BattleRules.CreateEnemy(id: 1, stage: 1, ascension: 0, kindOverride: BattleEnemyKind.Goblin);
        var a15Bat = BattleRules.CreateEnemy(id: 1, stage: 8, ascension: 15, kindOverride: BattleEnemyKind.Goblin);
        var a15Boss = BattleRules.CreateBoss(id: 2, stage: 9, ascension: 15);

        Assert.True(a0Bat.Speed <= 0.45f, $"A0 Stage 1 Bat-Fiend speed {a0Bat.Speed:F3} exceeded 0.45.");
        Assert.True(a15Bat.Speed <= 0.65f, $"A15 Stage 8 Bat-Fiend speed {a15Bat.Speed:F3} exceeded 0.65.");
        Assert.True(a15Boss.Speed <= 0.30f, $"A15 Stage 9 Boss speed {a15Boss.Speed:F3} exceeded 0.30.");
        Assert.True(BattleRules.SpawnIntervalForWave(1, ascension: 0) >= 3.2f);
        Assert.True(BattleRules.SpawnIntervalForWave(8, ascension: 15) >= 1.1f);
        Assert.Equal(24, BattleRules.ScoreDeltaToDamage(100));
    }

    [Fact]
    public void AutoCastActiveSkills_TriggersSmartlyAndRespectsToggle()
    {
        using var host = CreateBattleHost("autocast-test-seed");
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;

        StartBattleWithAugments(battle, ["active_shockwave"]);
        Assert.True(battle.TryGetData<bool>(Match3Keys.BattleAutoCastSkills, out var autoCastOn) && autoCastOn);

        // Place an enemy within close threat range (2.5 <= 3.2): smart auto-cast should fire shockwave automatically!
        var closeEnemy = BattleRules.CreateEnemy(id: 50, stage: 2, overrideX: 2.5f, overrideY: 0f);
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([closeEnemy]));

        host.DriveFrame(0.05);

        var skillsAfter = AugmentCatalog.DeserializeActiveSkills(
            battle.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson, out var skillsAfterJson) ? skillsAfterJson : null);
        Assert.Single(skillsAfter);
        Assert.True(skillsAfter[0].CooldownRemaining > 5f, "Auto-cast shockwave should have fired and entered cooldown.");
        var enemiesAfter = BattleRules.DeserializeEnemies(
            battle.TryGetData<string>(Match3Keys.BattleEnemiesJson, out var enemiesAfterJson) ? enemiesAfterJson : null);
        Assert.True(enemiesAfter[0].Distance > 4.0f, "Auto-cast shockwave should have knocked the close enemy back.");

        // Toggle Auto-Cast OFF, reset cooldown, place close enemy again: must NOT auto-fire while manual!
        battle.InvokeStrategy(Match3Keys.BattleToggleAutoCastActive);
        Assert.False(battle.TryGetData<bool>(Match3Keys.BattleAutoCastSkills, out var autoCastOff) && autoCastOff);
        skillsAfter[0].CooldownRemaining = 0f;
        battle.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skillsAfter));
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([BattleRules.CreateEnemy(id: 51, stage: 2, overrideX: 2.5f, overrideY: 0f)]));

        host.DriveFrame(0.05);

        var skillsManual = AugmentCatalog.DeserializeActiveSkills(
            battle.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson, out var skillsManualJson) ? skillsManualJson : null);
        Assert.Equal(0f, skillsManual[0].CooldownRemaining, precision: 3);
    }

    [Fact]
    public void TelemetryBus_CapturesFullBehavioralEventPipeline()
    {
        var recorded = new List<Match3TelemetryEvent>();
        void OnEvent(Match3TelemetryEvent ev) => recorded.Add(ev);

        Match3Telemetry.EventEmitted += OnEvent;
        try
        {
            using var host = CreateBattleHost("telemetry-e2e-seed");
            var session = host.Runtime.SessionManager.ForegroundSession!;
            var board = session.FindByName(Match3Keys.BoardEntityName)!;
            var battle = session.FindByName(Match3Keys.BattleEntityName)!;

            battle.InvokeStrategy(Match3Keys.BattleResetActive);
            var draft = AugmentCatalog.DeserializeStringList(battle.GetData<string>(Match3Keys.AugmentsPendingChoicesJson));
            Assert.NotEmpty(draft);
            battle.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(draft[0])));

            // Run 1.2s of live combat + 1 valid swap so heartbeat, swap, cascade, move_settled, and attack_volley all fire!
            for (var i = 0; i < 12; i++)
                host.DriveFrame(0.1);

            var grid = BoardStateHelper.BuildGrid(board, out _);
            var swapped = false;
            for (var x = 0; x < 7 && !swapped; x++)
            {
                for (var y = 0; y < 8 && !swapped; y++)
                {
                    var clone = (TileCell?[,])grid.Clone();
                    (clone[x, y], clone[x + 1, y]) = (clone[x + 1, y], clone[x, y]);
                    if (MatchResolver.Resolve(clone, new CellPos(x, y), new CellPos(x + 1, y)).HasMatches)
                    {
                        board.InvokeStrategy(Match3Keys.BoardTrySwapActive, JsonSerializer.Serialize(new SwapRequest(x, y, x + 1, y)));
                        swapped = true;
                    }
                }
            }

            Assert.True(swapped);
            for (var i = 0; i < 80; i++)
                host.DriveFrame(0.05);

            // Clear Stage 1 -> verify stage_clear & shop_buy telemetry
            battle.SetData(Match3Keys.BattleStageSpawned, battle.GetData<int>(Match3Keys.BattleStageQuota));
            battle.SetData(Match3Keys.BattleEnemiesJson, "[]");
            host.DriveFrame(0.05);

            Assert.Contains(recorded, static e => e.Event == "run_start");
            Assert.Contains(recorded, static e => e.Event == "draft_opened");
            Assert.Contains(recorded, static e => e.Event == "draft_pick");
            Assert.Contains(recorded, static e => e.Event == "battle_heartbeat");
            Assert.Contains(recorded, static e => e.Event == "board_swap_resolved");
            Assert.Contains(recorded, static e => e.Event == "board_cascade_wave");
            Assert.Contains(recorded, static e => e.Event == "board_move_settled");
            Assert.Contains(recorded, static e => e.Event == "battle_attack_volley");
            Assert.Contains(recorded, static e => e.Event == "battle_stage_clear");

            // Every serialized JSONL line must parse back as valid JSON!
            foreach (var ev in recorded)
            {
                var line = Match3Telemetry.SerializeLine(ev);
                Assert.DoesNotContain("\n", line, StringComparison.Ordinal);
                using var doc = JsonDocument.Parse(line);
                Assert.Equal(1, doc.RootElement.GetProperty("schema").GetInt32());
            }
        }
        finally
        {
            Match3Telemetry.EventEmitted -= OnEvent;
        }
    }

    [Fact]
    public void TelemetryThinkTime_ExcludesShopAndPause_AndPauseFreezesBattle()
    {
        var captured = new List<Match3TelemetryEvent>();
        void OnEvent(Match3TelemetryEvent ev) => captured.Add(ev);
        Match3Telemetry.EventEmitted += OnEvent;
        try
        {
            using var host = CreateBattleHost("telemetry-pause-fix-seed");
            var session = host.Runtime.SessionManager.ForegroundSession!;
            var board = session.FindByName(Match3Keys.BoardEntityName)!;
            var battle = session.FindByName(Match3Keys.BattleEntityName)!;

            // Sit in Main Menu for 3.0s: think_time_ms must NOT accumulate.
            for (var i = 0; i < 30; i++)
                host.DriveFrame(0.1);

            StartBattleWithAugments(battle, []);

            // Sit in Shop for 4.0s: think_time_ms must NOT accumulate.
            battle.SetData(Match3Keys.BattleShopOpen, true);
            for (var i = 0; i < 40; i++)
                host.DriveFrame(0.1);
            battle.SetData(Match3Keys.BattleShopOpen, false);

            // Toggle Pause on, tick 3.0s: enemies, battle clock, and think_time_ms must freeze!
            var pauseRes = battle.InvokeStrategy(Match3Keys.BattleTogglePauseActive);
            Assert.Equal("ok", pauseRes?.ToString());
            Assert.True(battle.TryGetData<bool>(Match3Keys.BattlePaused, out var pausedOn) && pausedOn);
            var enemiesBeforePause = BattleRules.DeserializeEnemies(
                battle.TryGetData<string>(Match3Keys.BattleEnemiesJson, out var enemiesBeforeJson) ? enemiesBeforeJson : null);
            var distBefore = enemiesBeforePause[0].Distance;
            var clockBefore = Match3Telemetry.ElapsedSeconds;

            for (var i = 0; i < 30; i++)
                host.DriveFrame(0.1);

            var enemiesAfterPause = BattleRules.DeserializeEnemies(
                battle.TryGetData<string>(Match3Keys.BattleEnemiesJson, out var enemiesAfterPauseJson) ? enemiesAfterPauseJson : null);
            Assert.Equal(distBefore, enemiesAfterPause[0].Distance, precision: 4);
            Assert.Equal(clockBefore, Match3Telemetry.ElapsedSeconds, precision: 4);

            // Resume pause, think actively for 0.5s, then submit a swap and verify think_time_ms ≈ 500ms (not 10,500ms!).
            battle.InvokeStrategy(Match3Keys.BattleTogglePauseActive);
            Assert.False(battle.TryGetData<bool>(Match3Keys.BattlePaused, out var pausedOff) && pausedOff);
            for (var i = 0; i < 5; i++)
                host.DriveFrame(0.1);

            board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive, JsonSerializer.Serialize(new SpawnSpecialRequest(2, 2, "bomb_3x3")));
            board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive, JsonSerializer.Serialize(new SpawnSpecialRequest(2, 3, "line_h")));
            board.InvokeStrategy(Match3Keys.BoardTrySwapActive, JsonSerializer.Serialize(new SwapRequest(2, 2, 2, 3)));
            for (var i = 0; i < 3; i++)
                host.DriveFrame(0.1);

            var swapEv = captured.FindLast(static e => e.Event == "board_swap_resolved");
            Assert.NotNull(swapEv);
            var thinkMs = Convert.ToInt32(swapEv!.Data["think_time_ms"], System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(thinkMs, 350, 750);
            Assert.Equal(2, captured.FindAll(static e => e.Event == "battle_pause_toggled").Count);
        }
        finally
        {
            Match3Telemetry.EventEmitted -= OnEvent;
        }
    }

    internal static OrigoHost CreateBattleHost(string seed = "balance-test-seed")
    {
        var fs = new MemoryFileSystem();
        fs.WriteAllText("/entry/entry.json",
            """
            {
              "levels": {
                "board": { "snd_scene": "/initial/levels/board/snd_scene.json", "type": "main_menu" }
              },
              "main_menu_level": "board"
            }
            """,
            overwrite: true);

        fs.WriteAllText("/initial/levels/board/snd_scene.json",
            $$"""
            [
              {
                "name": "board",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": ["match3.board.controller"],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": {
                  "pairs": {
                    "board.seed": { "type": "String", "data": "{{seed}}" }
                  }
                }
              },
              {
                "name": "score_hud",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": ["match3.hud.init"],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": { "pairs": {} }
              },
              {
                "name": "battle",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": ["match3.battle.controller"],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": { "pairs": {} }
              }
            ]
            """,
            overwrite: true);

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Match3BalanceTest", "0.2.0", ":3"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            AutoDiscoverStrategies = false,
            EntryConfigPath = "/entry/entry.json",
            InitialSaveRootPath = "/initial",
            SaveRootPath = "/saves",
            ConfigureStartupRegistry = (mapping, converters) =>
                Origo.Core.Snd.Metadata.SndDataModelRegistration.RegisterFromAssembly(
                    typeof(StageRewardSummary).Assembly, mapping, converters)
        });

        var world = host.Runtime.SndWorld;
        world.RegisterStrategy(() => new BoardControllerStrategy());
        world.RegisterStrategy(() => new BoardTrySwapActiveStrategy());
        world.RegisterStrategy(() => new BoardSpawnSpecialActiveStrategy());
        world.RegisterStrategy(() => new BoardResetActiveStrategy());
        world.RegisterStrategy(() => new BoardDumpActiveStrategy());
        world.RegisterStrategy(() => new BoardApplySkillActiveStrategy());
        world.RegisterStrategy(() => new BoardApplyConfigActiveStrategy());
        world.RegisterStrategy(() => new BattleControllerStrategy());
        world.RegisterStrategy(() => new BattleResetActiveStrategy());
        world.RegisterStrategy(() => new BattleStartActiveStrategy());
        world.RegisterStrategy(() => new BattleReturnMenuActiveStrategy());
        world.RegisterStrategy(() => new BattleTogglePauseActiveStrategy());
        world.RegisterStrategy(() => new BattleToggleAutoCastActiveStrategy());
        world.RegisterStrategy(() => new BattleEnterEndlessActiveStrategy());
        world.RegisterStrategy(() => new AugmentPickActiveStrategy());
        world.RegisterStrategy(() => new AugmentRerollActiveStrategy());
        world.RegisterStrategy(() => new AugmentCastSkillActiveStrategy());
        world.RegisterStrategy(() => new ShopBuyActiveStrategy());
        world.RegisterStrategy(() => new ShopRerollActiveStrategy());
        world.RegisterStrategy(() => new ShopToggleLockActiveStrategy());
        world.RegisterStrategy(() => new ShopEvolveActiveStrategy());
        world.RegisterStrategy(() => new ShopCycleMercWingActiveStrategy());
        world.RegisterStrategy(() => new ShopNextStageActiveStrategy());
        world.RegisterStrategy(() => new FlowPushStrategy());
        world.RegisterStrategy(() => new FlowPopStrategy());
        world.RegisterStrategy(() => new ScoreWatcherObserverStrategy());
        world.RegisterStrategy(() => new HudInitStrategy());
        world.RegisterStrategy(() => new SpecialLineHStrategy());
        world.RegisterStrategy(() => new SpecialLineVStrategy());
        world.RegisterStrategy(() => new SpecialBombStrategy());
        world.RegisterStrategy(() => new SpecialColorBombStrategy());

        host.Bootstrap();
        host.DriveFrame(0);
        return host;
    }

    internal static void StartBattleWithAugments(ISndEntity battle, List<string> augmentIds)
    {
        battle.InvokeStrategy(Match3Keys.BattleStartActive);
        battle.SetData(Match3Keys.AugmentsPendingChoicesJson, "[]");
        battle.SetData(Match3Keys.AugmentsSlotRerollsJson, "[]");
        battle.SetData(Match3Keys.AugmentsOwnedJson, AugmentCatalog.SerializeStringList(augmentIds));

        var skills = new List<ActiveSkillSlotState>();
        var stats = AugmentCatalog.EvaluateStats(augmentIds);
        foreach (var id in augmentIds)
        {
            var def = AugmentCatalog.Find(id);
            if (def is { IsActiveSkill: true })
            {
                skills.Add(new ActiveSkillSlotState
                {
                    SkillId = def.Id,
                    CooldownRemaining = 0f,
                    MaxCooldown = Math.Max(2f, def.ActiveCooldown * stats.CooldownMultiplier)
                });
            }
        }

        battle.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));
    }
}
