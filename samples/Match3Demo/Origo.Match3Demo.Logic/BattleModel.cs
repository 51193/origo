using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Origo.Match3Demo.Logic;

/// <summary>Archetype of an approaching enemy in the side battle corridor.</summary>
public enum BattleEnemyKind
{
    Goblin = 0,
    Orc = 1,
    Golem = 2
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

        var (baseHp, baseSpeed) = kind switch
        {
            BattleEnemyKind.Orc => (120, 0.46f),
            BattleEnemyKind.Golem => (220, 0.32f),
            _ => (55, 0.68f)
        };

        var maxHp = Math.Max(20, (int)MathF.Round(baseHp * waveScale));
        return new BattleEnemyState
        {
            Id = id,
            Kind = kind,
            Hp = maxHp,
            MaxHp = maxHp,
            Distance = initialDistance,
            Speed = baseSpeed * speedScale
        };
    }

    /// <summary>Returns the spawn interval in seconds for <paramref name="wave" />.</summary>
    public static float SpawnIntervalForWave(int wave) =>
        Math.Max(2.2f, 4.4f - Math.Max(0, wave - 1) * 0.28f);

    /// <summary>
    ///     Applies <paramref name="damage" /> to the closest enemy first, carrying excess
    ///     damage over to subsequent enemies so big combos cleave through a line of foes.
    /// </summary>
    public static int ApplyDamage(List<BattleEnemyState> enemies, int damage, out int firstTargetId)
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
                kills++;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>Advances all enemies toward the hero and returns true if any reached contact distance.</summary>
    public static bool AdvanceEnemies(List<BattleEnemyState> enemies, float deltaSeconds)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        var reachedHero = false;
        foreach (var enemy in enemies)
        {
            enemy.Distance = Math.Max(0f, enemy.Distance - enemy.Speed * deltaSeconds);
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
        if (wave >= 2 && id % 3 == 0)
            return BattleEnemyKind.Orc;
        return BattleEnemyKind.Goblin;
    }
}
