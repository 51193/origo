using System.Collections.Generic;
using Origo.Match3Demo.Logic;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

public sealed class BattleLogicTests
{
    [Fact]
    public void ApplyDamage_HitsClosestFirstAndSpillsOverToNextEnemy()
    {
        var enemies = new List<BattleEnemyState>
        {
            new() { Id = 2, Kind = BattleEnemyKind.Orc, Hp = 100, MaxHp = 100, Distance = 6.5f, Speed = 0.5f },
            new() { Id = 1, Kind = BattleEnemyKind.Goblin, Hp = 40, MaxHp = 55, Distance = 2.0f, Speed = 0.7f }
        };

        var kills = BattleRules.ApplyDamage(enemies, damage: 70, out var firstTargetId);

        Assert.Equal(1, firstTargetId);
        Assert.Equal(1, kills);
        var survivor = Assert.Single(enemies);
        Assert.Equal(2, survivor.Id);
        Assert.Equal(70, survivor.Hp);
    }

    [Fact]
    public void AdvanceEnemies_TriggersContactWhenAnyEnemyReachesHero()
    {
        var enemies = new List<BattleEnemyState>
        {
            new() { Id = 1, Kind = BattleEnemyKind.Goblin, Hp = 55, MaxHp = 55, Distance = 1.4f, Speed = 1.0f }
        };

        Assert.False(BattleRules.AdvanceEnemies(enemies, 0.2f));
        Assert.True(BattleRules.AdvanceEnemies(enemies, 0.5f));
        Assert.True(enemies[0].Distance <= Match3Keys.BattleHeroContactDistance);
    }

    [Fact]
    public void SerializeAndDeserialize_PreservesEnemyStatesExactly()
    {
        var original = new List<BattleEnemyState>
        {
            BattleRules.CreateEnemy(id: 1, wave: 1, initialDistance: 5.5f),
            BattleRules.CreateEnemy(id: 3, wave: 2, initialDistance: 8.8f)
        };
        original[0].Hp = 23;

        var json = BattleRules.SerializeEnemies(original);
        var restored = BattleRules.DeserializeEnemies(json);

        Assert.Equal(2, restored.Count);
        Assert.Equal(1, restored[0].Id);
        Assert.Equal(23, restored[0].Hp);
        Assert.Equal(5.5f, restored[0].Distance);
        Assert.Equal(BattleEnemyKind.Orc, restored[1].Kind);
    }

    [Fact]
    public void BossMilestonesAndBansheeCurseTimersAreConfigured()
    {
        Assert.True(BattleRules.IsBossWave(5));
        Assert.True(BattleRules.IsBossWave(10));
        Assert.True(BattleRules.IsBossWave(15));
        Assert.False(BattleRules.IsBossWave(7));

        var boss15 = BattleRules.CreateBoss(id: 99, wave: 15);
        Assert.True(boss15.IsBoss);
        Assert.Equal(BattleEnemyKind.Boss, boss15.Kind);
        Assert.True(boss15.MaxHp >= 2500);
        Assert.True(boss15.CurseTimer > 0f);

        var banshee = BattleRules.CreateEnemy(id: 4, wave: 2);
        Assert.Equal(BattleEnemyKind.Banshee, banshee.Kind);
        Assert.True(banshee.CurseTimer > 0f);
    }
}
