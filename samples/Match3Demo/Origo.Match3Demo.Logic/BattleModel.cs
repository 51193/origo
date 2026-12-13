using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Origo.Match3Demo.Logic;

/// <summary>Archetype of an approaching enemy in the side battle corridor.</summary>
public enum BattleEnemyKind
{
    Goblin = 0,
    Orc = 1,
    Golem = 2,
    Banshee = 3,
    Boss = 4
}

/// <summary>Serializable runtime snapshot of one approaching enemy.</summary>
public sealed class BattleEnemyState
{
    public int Id { get; set; }
    public BattleEnemyKind Kind { get; set; }
    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public float Distance { get; set; }
    public float Speed { get; set; }
    public bool IsBoss { get; set; }
    public float CurseTimer { get; set; }
}

/// <summary>Pure deterministic battle rules for the Peglin-style side combat corridor.</summary>
public static class BattleRules
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Converts a Match-3 score increment into hero attack damage.</summary>
    public static int ScoreDeltaToDamage(int deltaScore)
    {
        if (deltaScore <= 0)
            return 0;

        // Basic 3-match (+90) deals 30 damage; combos and special clears deal massive spillover damage.
        return Math.Max(15, deltaScore / 3);
    }

    /// <summary>Creates a deterministic enemy for the given sequential ID and wave.</summary>
    public static BattleEnemyState CreateEnemy(int id, int wave, float initialDistance = Match3Keys.BattleArenaLength)
    {
        var kind = SelectEnemyKind(id, wave);
        var waveScale = 1f + Math.Max(0, wave - 1) * 0.14f;
        var speedScale = 1f + Math.Min(6, Math.Max(0, wave - 1)) * 0.06f;

        var (baseHp, baseSpeed, curseInterval) = kind switch
        {
            BattleEnemyKind.Orc => (125, 0.45f, 0f),
            BattleEnemyKind.Banshee => (105, 0.40f, 5.2f),
            BattleEnemyKind.Golem => (240, 0.31f, 0f),
            _ => (58, 0.66f, 0f)
        };

        var maxHp = Math.Max(20, (int)MathF.Round(baseHp * waveScale));
        return new BattleEnemyState
        {
            Id = id,
            Kind = kind,
            Hp = maxHp,
            MaxHp = maxHp,
            Distance = initialDistance,
            Speed = baseSpeed * speedScale,
            IsBoss = false,
            CurseTimer = curseInterval
        };
    }

    /// <summary>Creates a milestone Blood Moon Boss for waves 5, 10, 15 (and every 5 waves in Endless).</summary>
    public static BattleEnemyState CreateBoss(int id, int wave)
    {
        var tier = Math.Max(1, wave / 5);
        var maxHp = tier switch
        {
            1 => 560,
            2 => 1350,
            3 => 2600,
            _ => 2600 + (tier - 3) * 1450
        };
        var speed = Math.Min(0.38f, 0.22f + (tier - 1) * 0.03f);
        return new BattleEnemyState
        {
            Id = id,
            Kind = BattleEnemyKind.Boss,
            Hp = maxHp,
            MaxHp = maxHp,
            Distance = Match3Keys.BattleArenaLength,
            Speed = speed,
            IsBoss = true,
            CurseTimer = 4.6f
        };
    }

    /// <summary>Returns true if <paramref name="wave" /> is a Boss milestone wave (5, 10, 15...).</summary>
    public static bool IsBossWave(int wave) => wave > 0 && wave % 5 == 0;

    /// <summary>Returns the spawn interval in seconds for <paramref name="wave" />.</summary>
    public static float SpawnIntervalForWave(int wave) =>
        Math.Max(2.2f, 4.4f - Math.Max(0, wave - 1) * 0.28f);

    /// <summary>
    ///     Applies <paramref name="damage" /> to the closest enemy first, carrying excess
    ///     damage over to subsequent enemies (optionally amplified by <paramref name="overflowMultiplier" />).
    /// </summary>
    public static int ApplyDamage(
        List<BattleEnemyState> enemies,
        int damage,
        out int firstTargetId,
        float overflowMultiplier = 1f)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        firstTargetId = -1;
        if (damage <= 0 || enemies.Count == 0)
            return 0;

        enemies.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        firstTargetId = enemies[0].Id;

        var remaining = damage;
        var kills = 0;
        for (var i = 0; i < enemies.Count && remaining > 0; i++)
        {
            var enemy = enemies[i];
            if (enemy.Hp <= 0)
                continue;

            var dealt = Math.Min(enemy.Hp, remaining);
            enemy.Hp -= dealt;
            remaining -= dealt;
            if (enemy.Hp <= 0)
            {
                kills++;
                if (remaining > 0 && overflowMultiplier > 1.001f)
                    remaining = (int)MathF.Round(remaining * overflowMultiplier);
            }
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>Knocks the closest surviving enemy back by <paramref name="amount" /> units.</summary>
    public static void KnockbackClosest(List<BattleEnemyState> enemies, float amount)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0 || amount <= 0f)
            return;

        enemies.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        enemies[0].Distance = Math.Min(Match3Keys.BattleArenaLength, enemies[0].Distance + amount);
    }

    /// <summary>Knocks all surviving enemies back by <paramref name="amount" /> units (capped at arena length).</summary>
    public static void KnockbackAll(List<BattleEnemyState> enemies, float amount, float minDistance = 0f)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        foreach (var enemy in enemies)
        {
            var pushed = Math.Max(minDistance, enemy.Distance + amount);
            enemy.Distance = Math.Min(Match3Keys.BattleArenaLength, pushed);
        }
    }

    /// <summary>Deals flat AOE <paramref name="damage" /> to every surviving enemy and returns kill count.</summary>
    public static int ApplyAoeDamage(List<BattleEnemyState> enemies, int damage)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (damage <= 0 || enemies.Count == 0)
            return 0;

        var kills = 0;
        foreach (var enemy in enemies)
        {
            enemy.Hp -= damage;
            if (enemy.Hp <= 0)
                kills++;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>Advances all enemies toward the hero and returns true if any reached contact distance.</summary>
    public static bool AdvanceEnemies(List<BattleEnemyState> enemies, float deltaSeconds, float speedMultiplier = 1f)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        var reachedHero = false;
        foreach (var enemy in enemies)
        {
            enemy.Distance = Math.Max(0f, enemy.Distance - enemy.Speed * speedMultiplier * deltaSeconds);
            if (enemy.Distance <= Match3Keys.BattleHeroContactDistance)
                reachedHero = true;
        }

        return reachedHero;
    }

    /// <summary>Serializes the enemy list for storage in SND entity <c>TypedData</c>.</summary>
    public static string SerializeEnemies(List<BattleEnemyState> enemies) =>
        JsonSerializer.Serialize(enemies, _jsonOptions);

    /// <summary>Deserializes the enemy list from SND entity <c>TypedData</c>.</summary>
    public static List<BattleEnemyState> DeserializeEnemies(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        return JsonSerializer.Deserialize<List<BattleEnemyState>>(json, _jsonOptions) ?? [];
    }

    private static BattleEnemyKind SelectEnemyKind(int id, int wave)
    {
        if (wave >= 3 && id % 5 == 0)
            return BattleEnemyKind.Golem;
        if (wave >= 2 && id % 4 == 0)
            return BattleEnemyKind.Banshee;
        if (wave >= 2 && id % 3 == 0)
            return BattleEnemyKind.Orc;
        return BattleEnemyKind.Goblin;
    }
}
