using System.Collections.Generic;
using Origo.Match3Demo.Logic;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

public sealed class BattleLogicTests
{
    [Fact]
    public void ApplyDamage_HitsClosestFirstAndSpillsOverToNextEnemy()
    {
        var eFar = new BattleEnemyState { Id = 2, Kind = BattleEnemyKind.Orc, Hp = 100, MaxHp = 100, PosX = 4.0f, PosY = 0f, Speed = 0.5f };
        eFar.SyncDistance();
        var eNear = new BattleEnemyState { Id = 1, Kind = BattleEnemyKind.Goblin, Hp = 40, MaxHp = 55, PosX = -1.5f, PosY = 0.5f, Speed = 0.7f };
        eNear.SyncDistance();
        var enemies = new List<BattleEnemyState> { eFar, eNear };

        var kills = BattleRules.ApplyDamage(enemies, damage: 70, out var firstTargetId);

        Assert.Equal(1, firstTargetId);
        Assert.Equal(1, kills);
        var survivor = Assert.Single(enemies);
        Assert.Equal(2, survivor.Id);
        Assert.Equal(70, survivor.Hp);
    }

    [Fact]
    public void AdvanceEnemies_TriggersContactWhenAnyEnemyReachesCenterSanctum()
    {
        var enemy = new BattleEnemyState { Id = 1, Kind = BattleEnemyKind.Goblin, Hp = 55, MaxHp = 55, PosX = -1.6f, PosY = 0.0f, Speed = 1.0f };
        enemy.SyncDistance();
        var enemies = new List<BattleEnemyState> { enemy };

        Assert.False(BattleRules.AdvanceEnemies(enemies, 0.2f));
        Assert.True(BattleRules.AdvanceEnemies(enemies, 0.5f));
        Assert.True(enemies[0].Distance <= Match3Keys.BattleHeroContactDistance);
    }

    [Fact]
    public void SerializeAndDeserialize_PreservesEnemyStatesExactly()
    {
        var original = new List<BattleEnemyState>
        {
            BattleRules.CreateEnemy(id: 1, stage: 1, overrideX: 3.5f, overrideY: -1.9f),
            BattleRules.CreateEnemy(id: 4, stage: 2, overrideX: -4.2f, overrideY: 2.1f)
        };
        original[0].Hp = 18;

        var json = BattleRules.SerializeEnemies(original);
        var restored = BattleRules.DeserializeEnemies(json);

        Assert.Equal(2, restored.Count);
        Assert.Equal(1, restored[0].Id);
        Assert.Equal(18, restored[0].Hp);
        Assert.Equal(3.5f, restored[0].PosX);
        Assert.Equal(-1.9f, restored[0].PosY);
        Assert.Equal(BattleEnemyKind.Orc, restored[1].Kind);
    }

    [Fact]
    public void BossMilestonesAndBansheeCurseTimersAreConfigured()
    {
        Assert.True(BattleRules.IsBossStage(3));
        Assert.True(BattleRules.IsBossStage(6));
        Assert.True(BattleRules.IsBossStage(9));
        Assert.False(BattleRules.IsBossStage(4));

        var boss9 = BattleRules.CreateBoss(id: 99, stage: 9);
        Assert.True(boss9.IsBoss);
        Assert.Equal(BattleEnemyKind.Boss, boss9.Kind);
        Assert.Equal(3, boss9.BossVariant);
        Assert.True(boss9.MaxHp >= 2500);
        Assert.True(boss9.CurseTimer > 0f);

        var banshee = BattleRules.CreateEnemy(id: 11, stage: 3);
        Assert.Equal(BattleEnemyKind.Banshee, banshee.Kind);
        Assert.True(banshee.IsElite);
        Assert.True(banshee.CurseTimer > 0f);
    }

    [Fact]
    public void TwoDimensionalAoe_ChainLightning_AndPositiveZoneVulnerabilityWork()
    {
        // Positive-only 2D quadrant vulnerability: matching in the same 2D quadrant grants 1.25x, never penalizes (< 1.0x).
        Assert.Equal(1.25f, BattleRules.ComputeZoneVulnerabilityMultiplier(2.2f, 1.8f, 0.5f, 0.4f));
        Assert.Equal(1.0f, BattleRules.ComputeZoneVulnerabilityMultiplier(-2.2f, -1.8f, 0.5f, 0.4f));

        var e1 = new BattleEnemyState { Id = 1, Hp = 50, MaxHp = 50, PosX = 2.5f, PosY = 0.0f };
        var e2 = new BattleEnemyState { Id = 2, Hp = 50, MaxHp = 50, PosX = 3.1f, PosY = 0.5f };
        var e3 = new BattleEnemyState { Id = 3, Hp = 50, MaxHp = 50, PosX = -4.2f, PosY = -2.5f };
        e1.SyncDistance();
        e2.SyncDistance();
        e3.SyncDistance();
        var enemies = new List<BattleEnemyState> { e1, e2, e3 };

        var (cx, cy) = BattleRules.FindDensestCluster(enemies, radius: 1.5f);
        Assert.True(cx > 2.0f && cy >= 0.0f);

        var aoeKills = BattleRules.Apply2DAoeDamage(enemies, 2.5f, 0.0f, radius: 1.5f, damage: 30, knockback: 1.0f, slowSeconds: 2.0f);
        Assert.Equal(0, aoeKills);
        Assert.Equal(20, enemies[0].Hp);
        Assert.Equal(20, enemies[1].Hp);
        Assert.Equal(50, enemies[2].Hp); // Outside 2D radius
        Assert.True(enemies[0].SlowTimer > 0f);

        var chainKills = BattleRules.Apply2DChainLightning(enemies, maxTargets: 2, damage: 25, out var pts);
        Assert.Equal(2, chainKills);
        Assert.Equal(2, pts.Count);
        Assert.Single(enemies);
    }

    [Fact]
    public void MercenaryCircularFormationAndCategorizedShopWork()
    {
        var p0 = BattleRules.GetMercenaryPosition(0, 3, 0);
        var p1 = BattleRules.GetMercenaryPosition(1, 3, 0);
        var p2 = BattleRules.GetMercenaryPosition(2, 3, 0);
        var dist01 = System.MathF.Sqrt((p0.X - p1.X) * (p0.X - p1.X) + (p0.Y - p1.Y) * (p0.Y - p1.Y));
        var dist12 = System.MathF.Sqrt((p1.X - p2.X) * (p1.X - p2.X) + (p1.Y - p2.Y) * (p1.Y - p2.Y));
        Assert.True(dist01 > 1.0f);
        Assert.True(dist12 > 1.0f);
        Assert.Equal(0, ArsenalCatalog.GetMercenaryGemColor("merc_whip"));
        Assert.Equal(1, ArsenalCatalog.GetMercenaryGemColor("merc_crossbow"));
        Assert.Equal(2, ArsenalCatalog.GetMercenaryGemColor("merc_nun"));
        Assert.Equal(3, ArsenalCatalog.GetMercenaryGemColor("merc_paladin"));

        var rng = new System.Random(42);
        var offers = ArsenalCatalog.RollShopOffers([], [], [], [], maxMercs: 3, sanctumHp: 5, maxSanctumHp: 5, priceMultiplier: 1.0f, rng.Next);
        Assert.InRange(offers.Count, 4, ArsenalCatalog.ShopShelfTotalSlots);
        Assert.Contains(offers, o => o.Kind == ShopOfferKind.Weapon && o.SlotIndex is >= 0 and <= 2);
        Assert.Contains(offers, o => o.Kind == ShopOfferKind.Accessory && o.SlotIndex is >= 3 and <= 5);
        Assert.Contains(offers, o => o.Kind == ShopOfferKind.Mercenary && o.SlotIndex is >= 6 and <= 8);
        Assert.Contains(offers, o => o.Kind is ShopOfferKind.SanctumHeal or ShopOfferKind.AugmentScroll && o.SlotIndex is >= 9 and <= 11);
    }

    [Fact]
    public void ArsenalCatalog_WeaponEvolutionAndMercenaryStarsWork()
    {
        var weapon = new OwnedWeaponState { Id = "silver_crossbow", Level = 4, Evolved = false };
        var accessories = new List<string> { "silver_quiver" };

        Assert.False(ArsenalCatalog.CanEvolve(weapon, accessories, requiredLevel: 5));
        Assert.True(ArsenalCatalog.CanEvolve(weapon, accessories, requiredLevel: 4)); // Master Relic Smith!

        weapon.Level = 5;
        Assert.True(ArsenalCatalog.CanEvolve(weapon, accessories, requiredLevel: 5));
        Assert.Equal(1, ArsenalCatalog.StarForCopies(1));
        Assert.Equal(2, ArsenalCatalog.StarForCopies(2));
        Assert.Equal(3, ArsenalCatalog.StarForCopies(4));
    }

    [Fact]
    public void Knockback_EnforcesBossEliteResistance_MobAdaptation_AndInArenaClamp()
    {
        // 1. Bosses have heavy knockback resistance, per-hit cap, poise immunity under spam, and NEVER leave visible arena bounds.
        var boss = BattleRules.CreateBoss(id: 50, stage: 6);
        boss.PosX = 4.9f;
        boss.PosY = 0f;
        boss.SyncDistance();
        var bossList = new List<BattleEnemyState> { boss };

        var distBefore = boss.Distance;
        BattleRules.KnockbackAll(bossList, amount: 3.5f);
        var firstBossPush = boss.Distance - distBefore;
        Assert.InRange(firstBossPush, 0.05f, Match3Balance.BossMaxKnockbackPerHit + 0.001f);
        Assert.True(boss.Distance <= BattleRules.BossMaxKnockbackRadius + 0.001f);

        // Repeated heavy blasts must rapidly diminish and NEVER push the Boss past BossMaxKnockbackRadius (off-map).
        for (var i = 0; i < 8; i++)
            BattleRules.KnockbackAll(bossList, amount: 3.5f);
        Assert.True(boss.Distance <= BattleRules.BossMaxKnockbackRadius + 0.001f);
        Assert.True(System.MathF.Abs(boss.PosX) <= BattleRules.BossMaxKnockbackRadius + 0.001f);

        // Once fatigue crosses Boss poise threshold, subsequent combat knockbacks push 0 until fatigue decays.
        boss.PosX = 3.0f;
        boss.PosY = 0f;
        boss.SyncDistance();
        BattleRules.KnockbackClosest(bossList, amount: 2.0f);
        Assert.Equal(3.0f, boss.Distance, precision: 3);

        // 2. Elites take significantly reduced knockback compared to fresh normal mobs.
        var elite = new BattleEnemyState { Id = 60, Kind = BattleEnemyKind.Golem, Hp = 500, MaxHp = 500, PosX = 2.0f, PosY = 0f, IsElite = true };
        var mob = new BattleEnemyState { Id = 61, Kind = BattleEnemyKind.Goblin, Hp = 500, MaxHp = 500, PosX = 2.0f, PosY = 0f };
        elite.SyncDistance();
        mob.SyncDistance();

        BattleRules.KnockbackAll([elite, mob], amount: 1.0f);
        var elitePush = elite.Distance - 2.0f;
        var mobPush1 = mob.Distance - 2.0f;
        Assert.True(elitePush < mobPush1 * 0.5f, $"Expected Elite push ({elitePush:F3}) < 50% of normal mob push ({mobPush1:F3}).");

        // 3. Normal mobs exhibit progressive knockback adaptation (diminishing returns) under repeated knockback hits.
        mob.PosX = 2.0f;
        mob.PosY = 0f;
        mob.SyncDistance();
        BattleRules.KnockbackClosest([mob], amount: 1.0f);
        var mobPush2 = mob.Distance - 2.0f;
        mob.PosX = 2.0f;
        mob.PosY = 0f;
        mob.SyncDistance();
        BattleRules.KnockbackClosest([mob], amount: 1.0f);
        var mobPush3 = mob.Distance - 2.0f;
        Assert.True(mobPush2 < mobPush1 && mobPush3 < mobPush2,
            $"Expected diminishing knockback pushes: {mobPush1:F3} > {mobPush2:F3} > {mobPush3:F3}.");

        // 4. KnockbackFatigue persists cleanly across Save/Load serialization and slowly decays during AdvanceEnemies.
        var roundTrip = BattleRules.DeserializeEnemies(BattleRules.SerializeEnemies([mob]));
        Assert.Equal(mob.KnockbackFatigue, roundTrip[0].KnockbackFatigue, precision: 4);
        var fatigueBefore = roundTrip[0].KnockbackFatigue;
        BattleRules.AdvanceEnemies(roundTrip, deltaSeconds: 2.0f, speedMultiplier: 0f);
        Assert.True(roundTrip[0].KnockbackFatigue < fatigueBefore);
    }

    [Fact]
    public void LateGameHordeScaling_SupportsVampireSurvivorsSwarmDensity()
    {
        Assert.True(Match3Keys.BattleMaxConcurrentEnemies >= 60);
        Assert.True(BattleRules.EnemyQuotaForStage(7) >= 100);
        Assert.True(BattleRules.EnemyQuotaForStage(8) >= 120);
        Assert.True(BattleRules.PackSizeForStage(8, BattleDifficulty.Normal) >= 10);
        Assert.True(BattleRules.PackSizeForStage(8, BattleDifficulty.BloodMoon) > BattleRules.PackSizeForStage(8, BattleDifficulty.Normal));
        Assert.True(BattleRules.SpawnIntervalForWave(8, BattleDifficulty.Normal) < BattleRules.SpawnIntervalForWave(1, BattleDifficulty.Normal));
    }
}
