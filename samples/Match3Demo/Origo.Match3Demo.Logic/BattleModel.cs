using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Origo.Match3Demo.Logic;

/// <summary>Archetype of an approaching enemy on the 360-degree 2D Gothic plaza.</summary>
public enum BattleEnemyKind
{
    Goblin = 0,   // Bat-Fiend swarm (low HP, fast, spawns in packs)
    Orc = 1,      // Vampire Noble (medium HP skirmisher)
    Golem = 2,    // Blood Gargoyle Elite (high HP tank)
    Banshee = 3,  // Hex Banshee Elite (locks board gems)
    Boss = 4      // Chapter Lord Boss (Gargoyle King / Crimson Archbishop / Dracula)
}

/// <summary>Serializable runtime snapshot of one enemy on the 360-degree 2D plaza (center = 0,0).</summary>
public sealed class BattleEnemyState
{
    public int Id { get; set; }
    public BattleEnemyKind Kind { get; set; }
    public int Hp { get; set; }
    public int MaxHp { get; set; }
    /// <summary>2D X coordinate relative to the central Sanctum (0,0). Arena spans [-5.0, +5.0].</summary>
    public float PosX { get; set; }
    /// <summary>2D Y coordinate relative to the central Sanctum (0,0). Arena spans [-5.0, +5.0].</summary>
    public float PosY { get; set; }
    /// <summary>Radial distance from the central Sanctum (0,0), kept synced for fast targeting.</summary>
    public float Distance { get; set; }
    public float Speed { get; set; }
    public bool IsElite { get; set; }
    public bool IsBoss { get; set; }
    /// <summary>Chapter boss variant: 1 = Gargoyle King, 2 = Crimson Archbishop, 3 = Lord Dracula.</summary>
    public int BossVariant { get; set; }
    public float CurseTimer { get; set; }
    public float SlowTimer { get; set; }
    public float BurnTimer { get; set; }
    public float BurnDps { get; set; }
    /// <summary>Rolling leaky-bucket damage accumulator for the Boss DPS soft-cap.</summary>
    public float DpsWindowDamage { get; set; }
    /// <summary>Fraction of MaxHp allowed per second before Boss burst compression engages.</summary>
    public float DpsWindowRatio { get; set; } = 0.14f;
    /// <summary>Accumulated knockback adaptation fatigue driving diminishing returns on repeated knockbacks.</summary>
    public float KnockbackFatigue { get; set; }

    public void SyncDistance() => Distance = MathF.Sqrt(PosX * PosX + PosY * PosY);
}

/// <summary>Lightweight 2D visual FX cue emitted by weapons and mercenaries for the renderer.</summary>
public sealed class BattleVfxCue
{
    public string Kind { get; set; } = string.Empty;
    public float FromX { get; set; }
    public float FromY { get; set; }
    public float ToX { get; set; }
    public float ToY { get; set; }
    public float Radius { get; set; }
    public bool Evolved { get; set; }
    /// <summary>Deployed mercenary index (0-based) if emitted by a mercenary, or -1 for hero/weapon.</summary>
    public int MercIndex { get; set; } = -1;
    /// <summary>Triggering gem color (0=Red, 1=Blue, 2=Green, 3=Yellow, 4=Purple Synergy Burst), or -1 if autonomous.</summary>
    public int GemColor { get; set; } = -1;
}

/// <summary>
///     Pure deterministic 360-degree 2D Vampire-Survivors-style arena combat rules.
///     Hero &amp; mercenaries defend the central Sanctum Bastion at (0,0) while hordes of swarm
///     enemies mixed with elites converge from all directions.
/// </summary>
public static class BattleRules
{
    public const float ArenaHalfExtent = 6.6f;
    public const float SanctumContactRadius = 1.15f;
    public const float SpawnRingRadius = 7.45f;
    public const float MaxKnockbackRadius = ArenaHalfExtent - 0.55f;
    public const float BossMaxKnockbackRadius = ArenaHalfExtent - 1.15f;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Converts a Match-3 score increment into base attack damage.</summary>
    public static int ScoreDeltaToDamage(int deltaScore)
    {
        if (deltaScore <= 0)
            return 0;

        return Math.Max(14, deltaScore / 3);
    }

    /// <summary>
    ///     Returns the horde kill quota (excluding boss) for <paramref name="stage" /> (1..9+).
    ///     Ramps from approachable opening skirmishes into Vampire-Survivors-style late-game monster tides.
    /// </summary>
    public static int EnemyQuotaForStage(int stage) => stage switch
    {
        1 => 28,
        2 => 40,
        3 => 44, // + Chapter 1 Boss (Blood Gargoyle King)
        4 => 64,
        5 => 82,
        6 => 74, // + Chapter 2 Boss (Crimson Archbishop)
        7 => 108,
        8 => 132,
        9 => 116, // + Chapter 3 Final Boss (Lord Dracula)
        _ => Math.Min(320, 140 + (stage - 9) * 26)
    };

    /// <summary>Returns how many swarm foes spawn per wave pulse for <paramref name="stage" /> and <paramref name="difficulty" />.</summary>
    public static int PackSizeForStage(int stage, BattleDifficulty difficulty = BattleDifficulty.Normal)
    {
        var basePack = stage switch
        {
            1 => 3,
            2 => 4,
            3 => 5,
            4 => 6,
            5 => 7,
            6 => 8,
            7 => 10,
            8 => 12,
            9 => 13,
            _ => Math.Min(18, 13 + (stage - 9))
        };
        if (difficulty != BattleDifficulty.BloodMoon)
            return basePack;
        return stage >= 4 ? basePack + 2 : (stage >= 2 ? basePack + 1 : basePack);
    }

    /// <summary>Returns true if <paramref name="stage" /> culminates in a Chapter Boss (Stages 3, 6, 9...).</summary>
    public static bool IsBossStage(int stage) => stage > 0 && stage % 3 == 0;

    /// <summary>Compatibility alias for Boss stage check.</summary>
    public static bool IsBossWave(int wave) => IsBossStage(wave);

    /// <summary>Returns (Chapter, SubStage) for a 1-based <paramref name="stage" />.</summary>
    public static (int Chapter, int SubStage) FormatStage(int stage)
    {
        var s = Math.Max(1, stage);
        return ((s - 1) / 3 + 1, (s - 1) % 3 + 1);
    }

    /// <summary>
    ///     Creates a deterministic enemy spawned on the 360-degree outer perimeter of the 2D plaza.
    ///     Swarm enemies have crisp low HP for satisfying horde clearing; elites carry high HP.
    /// </summary>
    public static BattleEnemyState CreateEnemy(
        int id,
        int stage,
        float? overrideX = null,
        float? overrideY = null,
        BattleDifficulty difficulty = BattleDifficulty.Normal)
    {
        var kind = SelectEnemyKind(id, stage);
        var profile = Match3Balance.GetProfile(difficulty);
        var stageScale = Match3Balance.StageHpScale(stage, difficulty);
        var speedScale = (1f + Math.Min(8, Math.Max(0, stage - 1)) * 0.035f) * profile.EnemySpeedMultiplier;

        // Crisp fragile swarm packs mixed with sturdy Nobles and towering Elites (Golem / Banshee)
        var (baseHp, baseSpeed, curseInterval, isElite) = kind switch
        {
            BattleEnemyKind.Orc => (34, 0.42f, 0f, false),
            BattleEnemyKind.Banshee => (104, 0.36f, 6.2f, true),
            BattleEnemyKind.Golem => (178, 0.29f, 0f, true),
            _ => (13, 0.56f, 0f, false) // Swarm Bat-Fiend: surges in dense tides and pops cleanly!
        };

        // Mix 360-degree golden-angle surround with organic swarm pack clustering & radial stagger!
        var packCluster = (id / 3) * 2.3999632f;
        var intraPackJitter = ((id % 3) - 1) * 0.28f;
        var angle = stage >= 4 ? (packCluster + intraPackJitter) : (id * 2.3999632f);
        var spawnRadius = SpawnRingRadius + (id % 4) * 0.16f;
        var px = overrideX ?? MathF.Cos(angle) * spawnRadius;
        var py = overrideY ?? MathF.Sin(angle) * spawnRadius;

        var maxHp = Math.Max(12, (int)MathF.Round(baseHp * stageScale));
        var enemy = new BattleEnemyState
        {
            Id = id,
            Kind = kind,
            Hp = maxHp,
            MaxHp = maxHp,
            PosX = px,
            PosY = py,
            Speed = baseSpeed * speedScale,
            IsElite = isElite,
            IsBoss = false,
            CurseTimer = curseInterval
        };
        enemy.SyncDistance();
        return enemy;
    }

    /// <summary>Creates a Chapter Boss on the outer edge of the 2D plaza.</summary>
    public static BattleEnemyState CreateBoss(int id, int stage, BattleDifficulty difficulty = BattleDifficulty.Normal)
    {
        var tier = Math.Max(1, (stage + 2) / 3);
        var variant = ((tier - 1) % 3) + 1;
        var profile = Match3Balance.GetProfile(difficulty);
        var baseHp = tier switch
        {
            1 => 750,
            2 => 2200,
            3 => 5200,
            _ => 5200 + (tier - 3) * 2600
        };
        var maxHp = Math.Max(500, (int)MathF.Round(baseHp * profile.BossHpMultiplier));
        var speed = Math.Min(0.42f, (0.20f + (tier - 1) * 0.025f) * profile.EnemySpeedMultiplier);
        var boss = new BattleEnemyState
        {
            Id = id,
            Kind = BattleEnemyKind.Boss,
            Hp = maxHp,
            MaxHp = maxHp,
            PosX = SpawnRingRadius,
            PosY = 0f,
            Speed = speed,
            IsElite = true,
            IsBoss = true,
            BossVariant = variant,
            CurseTimer = tier >= 2 ? 5.2f : 0f,
            DpsWindowRatio = profile.BossDpsWindowRatio
        };
        boss.SyncDistance();
        return boss;
    }

    /// <summary>Drains leaky-bucket Boss DPS soft-cap windows over <paramref name="deltaSeconds" />.</summary>
    public static void TickBossDpsBuckets(List<BattleEnemyState> enemies, float deltaSeconds)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (deltaSeconds <= 0f)
            return;

        foreach (var enemy in enemies)
        {
            if (!enemy.IsBoss || enemy.DpsWindowDamage <= 0f)
                continue;
            var drainRate = MathF.Max(80f, enemy.MaxHp * MathF.Max(0.05f, enemy.DpsWindowRatio));
            enemy.DpsWindowDamage = Math.Max(0f, enemy.DpsWindowDamage - drainRate * deltaSeconds);
        }
    }

    /// <summary>Applies damage to a single enemy, enforcing Boss burst compression when applicable.</summary>
    private static int DealDamageToEnemy(BattleEnemyState enemy, int rawDamage)
    {
        if (rawDamage <= 0 || enemy.Hp <= 0)
            return 0;

        var effective = rawDamage;
        if (enemy.IsBoss)
        {
            effective = Match3Balance.CompressBossBurstDamage(
                rawDamage, enemy.MaxHp, enemy.DpsWindowDamage, enemy.DpsWindowRatio, out var updatedWindow);
            enemy.DpsWindowDamage = updatedWindow;
        }

        var dealt = Math.Min(enemy.Hp, effective);
        enemy.Hp -= dealt;
        return dealt;
    }

    /// <summary>Returns the horde pack spawn interval in seconds for <paramref name="stage" /> and <paramref name="difficulty" />.</summary>
    public static float SpawnIntervalForWave(int stage, BattleDifficulty difficulty = BattleDifficulty.Normal)
    {
        var baseInterval = Math.Max(1.05f, 2.60f - Math.Max(0, stage - 1) * 0.18f);
        return Math.Max(0.82f, baseInterval * Match3Balance.GetProfile(difficulty).SpawnIntervalMultiplier);
    }

    /// <summary>
    ///     Positive-only 2D quadrant vulnerability bonus: enemies in the same 2D direction
    ///     as the player's Match-3 clear receive +25% bonus vulnerability damage (never < 1.0x!).
    /// </summary>
    public static float ComputeZoneVulnerabilityMultiplier(float enemyPosX, float enemyPosY, float? matchNormX, float? matchNormY)
    {
        if (matchNormX is null || matchNormY is null)
            return 1f;

        var targetX = Math.Clamp(matchNormX.Value, -1f, 1f) * (ArenaHalfExtent * 0.65f);
        var targetY = Math.Clamp(matchNormY.Value, -1f, 1f) * (ArenaHalfExtent * 0.65f);
        var dx = enemyPosX - targetX;
        var dy = enemyPosY - targetY;
        return (dx * dx + dy * dy) <= 10.5f ? 1.25f : 1f;
    }

    /// <summary>Applies damage starting from the enemy closest to the central Sanctum (0,0), spilling over.</summary>
    public static int ApplyDamage(
        List<BattleEnemyState> enemies,
        int damage,
        out int firstTargetId,
        float overflowMultiplier = 1f,
        float? matchNormX = null,
        float? matchNormY = null)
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

            var zoneMult = ComputeZoneVulnerabilityMultiplier(enemy.PosX, enemy.PosY, matchNormX, matchNormY);
            var effectiveBudget = (int)MathF.Round(remaining * zoneMult);
            if (enemy.IsBoss)
            {
                _ = DealDamageToEnemy(enemy, effectiveBudget);
                remaining = 0;
            }
            else
            {
                var dealt = Math.Min(enemy.Hp, effectiveBudget);
                enemy.Hp -= dealt;
                var rawSpent = (int)MathF.Ceiling(dealt / zoneMult);
                remaining = Math.Max(0, remaining - rawSpent);
            }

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

    /// <summary>Finds the 2D position of the densest enemy cluster (ideal for AoE weapons like Holy Water!).</summary>
    public static (float X, float Y) FindDensestCluster(List<BattleEnemyState> enemies, float radius)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0)
            return (2.2f, 0f);

        var r2 = radius * radius;
        var bestIdx = 0;
        var bestScore = -1;
        for (var i = 0; i < enemies.Count; i++)
        {
            var count = 0;
            for (var j = 0; j < enemies.Count; j++)
            {
                var dx = enemies[j].PosX - enemies[i].PosX;
                var dy = enemies[j].PosY - enemies[i].PosY;
                if (dx * dx + dy * dy <= r2)
                    count++;
            }

            if (count > bestScore)
            {
                bestScore = count;
                bestIdx = i;
            }
        }

        return (enemies[bestIdx].PosX, enemies[bestIdx].PosY);
    }

    /// <summary>Finds the highest-HP enemy on the 2D plaza (ideal for elite-slaying weapons like Blood Reaver!).</summary>
    public static BattleEnemyState? FindHighestHpEnemy(List<BattleEnemyState> enemies)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0)
            return null;

        var best = enemies[0];
        for (var i = 1; i < enemies.Count; i++)
        {
            if (enemies[i].Hp > best.Hp)
                best = enemies[i];
        }

        return best;
    }

    /// <summary>Finds the enemy closest in 2D Euclidean space to <paramref name="originX" />, <paramref name="originY" />.</summary>
    public static BattleEnemyState? FindNearestTo(List<BattleEnemyState> enemies, float originX, float originY)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0)
            return null;

        var best = enemies[0];
        var bestD2 = (best.PosX - originX) * (best.PosX - originX) + (best.PosY - originY) * (best.PosY - originY);
        for (var i = 1; i < enemies.Count; i++)
        {
            var dx = enemies[i].PosX - originX;
            var dy = enemies[i].PosY - originY;
            var d2 = dx * dx + dy * dy;
            if (d2 < bestD2)
            {
                bestD2 = d2;
                best = enemies[i];
            }
        }

        return best;
    }

    /// <summary>Applies true 2D circular AoE damage, outward radial knockback from (0,0), slow, and burn.</summary>
    public static int Apply2DAoeDamage(
        List<BattleEnemyState> enemies,
        float centerX,
        float centerY,
        float radius,
        int damage,
        float knockback = 0f,
        float slowSeconds = 0f,
        float burnDps = 0f,
        float burnSeconds = 0f)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0)
            return 0;

        var r2 = radius * radius;
        var kills = 0;
        foreach (var enemy in enemies)
        {
            var dx = enemy.PosX - centerX;
            var dy = enemy.PosY - centerY;
            if (dx * dx + dy * dy > r2)
                continue;

            _ = DealDamageToEnemy(enemy, damage);
            if (knockback > 0f)
                PushRadiallyOutward(enemy, knockback);
            if (slowSeconds > 0f)
                enemy.SlowTimer = Math.Max(enemy.SlowTimer, slowSeconds);
            if (burnDps > 0f && burnSeconds > 0f)
            {
                enemy.BurnDps = Math.Max(enemy.BurnDps, burnDps);
                enemy.BurnTimer = Math.Max(enemy.BurnTimer, burnSeconds);
            }

            if (enemy.Hp <= 0)
                kills++;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>
    ///     Applies a 2D piercing ray/beam starting at (0,0) aimed toward (<paramref name="dirX" />, <paramref name="dirY" />)
    ///     with half-width <paramref name="halfWidth" />.
    /// </summary>
    public static int Apply2DPierceRay(
        List<BattleEnemyState> enemies,
        float dirX,
        float dirY,
        float halfWidth,
        int damage,
        float knockback = 0f)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0 || damage <= 0)
            return 0;

        var len = MathF.Sqrt(dirX * dirX + dirY * dirY);
        var nx = len > 0.001f ? dirX / len : 1f;
        var ny = len > 0.001f ? dirY / len : 0f;

        var kills = 0;
        foreach (var enemy in enemies)
        {
            var proj = enemy.PosX * nx + enemy.PosY * ny;
            if (proj < -0.3f)
                continue;
            var perp = MathF.Abs(enemy.PosX * (-ny) + enemy.PosY * nx);
            if (perp > halfWidth)
                continue;

            _ = DealDamageToEnemy(enemy, damage);
            if (knockback > 0f)
                PushRadiallyOutward(enemy, knockback);
            if (enemy.Hp <= 0)
                kills++;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>Applies 2D chain lightning jumping across up to <paramref name="maxTargets" /> enemies.</summary>
    public static int Apply2DChainLightning(
        List<BattleEnemyState> enemies,
        int maxTargets,
        int damage,
        out List<(float X, float Y)> hitPoints)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        hitPoints = [];
        if (enemies.Count == 0 || damage <= 0 || maxTargets <= 0)
            return 0;

        var visited = new HashSet<int>();
        enemies.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var current = enemies[0];
        var kills = 0;

        for (var step = 0; step < maxTargets && current is not null; step++)
        {
            visited.Add(current.Id);
            hitPoints.Add((current.PosX, current.PosY));
            _ = DealDamageToEnemy(current, damage);
            if (current.Hp <= 0)
                kills++;

            BattleEnemyState? next = null;
            var bestDist2 = float.MaxValue;
            foreach (var cand in enemies)
            {
                if (visited.Contains(cand.Id))
                    continue;
                var dx = cand.PosX - current.PosX;
                var dy = cand.PosY - current.PosY;
                var d2 = dx * dx + dy * dy;
                if (d2 < bestDist2)
                {
                    bestDist2 = d2;
                    next = cand;
                }
            }

            current = next;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>Knocks the closest enemy radially outward from the central Sanctum.</summary>
    public static void KnockbackClosest(List<BattleEnemyState> enemies, float amount)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (enemies.Count == 0 || amount <= 0f)
            return;

        enemies.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        PushRadiallyOutward(enemies[0], amount);
    }

    /// <summary>
    ///     Knocks all surviving enemies radially outward from the central Sanctum.
    ///     Normal combat skills obey Boss/Elite resistance and adaptation; emergency Sanctum ward
    ///     blasts (<paramref name="isSanctumWard" /> = true) guarantee <paramref name="minDistance" />
    ///     breathing room while still clamping strictly inside the visible arena.
    /// </summary>
    public static void KnockbackAll(List<BattleEnemyState> enemies, float amount, float minDistance = 0f, bool isSanctumWard = false)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        foreach (var enemy in enemies)
        {
            PushRadiallyOutward(enemy, amount, ignoreResistance: isSanctumWard);
            if (minDistance > 0f && enemy.Distance < minDistance)
            {
                var maxRadius = enemy.IsBoss ? BossMaxKnockbackRadius : MaxKnockbackRadius;
                var clampedMin = MathF.Min(minDistance, maxRadius);
                var scale = clampedMin / MathF.Max(0.01f, enemy.Distance);
                enemy.PosX = Math.Clamp(enemy.PosX * scale, -maxRadius, maxRadius);
                enemy.PosY = Math.Clamp(enemy.PosY * scale, -maxRadius, maxRadius);
                enemy.SyncDistance();
            }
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
            _ = DealDamageToEnemy(enemy, damage);
            if (enemy.Hp <= 0)
                kills++;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return kills;
    }

    /// <summary>
    ///     Moves all enemies along 2D vectors converging toward the central Sanctum (0,0),
    ///     applying burn DoT and slow timers, and returns true if any reached contact radius.
    /// </summary>
    public static bool AdvanceEnemies(
        List<BattleEnemyState> enemies,
        float deltaSeconds,
        float speedMultiplier = 1f,
        float bossSpeedMultiplier = -1f)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        var reachedSanctum = false;
        foreach (var enemy in enemies)
        {
            var effectiveSpeedMult = enemy.IsBoss && bossSpeedMultiplier >= 0f
                ? bossSpeedMultiplier
                : speedMultiplier;
            var slowMult = enemy.SlowTimer > 0f ? 0.52f : 1f;
            if (enemy.SlowTimer > 0f)
                enemy.SlowTimer = Math.Max(0f, enemy.SlowTimer - deltaSeconds);

            if (enemy.KnockbackFatigue > 0f)
                enemy.KnockbackFatigue = Math.Max(0f, enemy.KnockbackFatigue - deltaSeconds * Match3Balance.KnockbackFatigueDecayPerSecond);

            if (enemy.BurnTimer > 0f)
            {
                enemy.BurnTimer = Math.Max(0f, enemy.BurnTimer - deltaSeconds);
                _ = DealDamageToEnemy(enemy, Math.Max(1, (int)MathF.Round(enemy.BurnDps * deltaSeconds)));
            }

            enemy.SyncDistance();
            var step = enemy.Speed * effectiveSpeedMult * slowMult * deltaSeconds;
            if (enemy.Distance > 0.001f)
            {
                var newDist = Math.Max(0f, enemy.Distance - step);
                var ratio = newDist / enemy.Distance;
                enemy.PosX *= ratio;
                enemy.PosY *= ratio;
                enemy.Distance = newDist;
            }

            if (enemy.Hp > 0 && enemy.Distance <= SanctumContactRadius)
                reachedSanctum = true;
        }

        enemies.RemoveAll(static e => e.Hp <= 0);
        return reachedSanctum;
    }

    /// <summary>Computes the evenly-spaced circular parapet position on the Sanctum Bastion for mercenary <paramref name="index" />.</summary>
    public static (float X, float Y) GetMercenaryPosition(int index, int totalCount, int wingOffset)
    {
        var count = Math.Max(1, totalCount);
        var baseAngle = (index * MathF.Tau / count) + wingOffset * 0.55f;
        const float radius = 0.72f;
        return (MathF.Cos(baseAngle) * radius, MathF.Sin(baseAngle) * radius);
    }

    private static void PushRadiallyOutward(BattleEnemyState enemy, float amount, bool ignoreResistance = false)
    {
        if (amount <= 0f)
            return;

        enemy.SyncDistance();
        var effective = amount;
        if (!ignoreResistance)
        {
            effective = Match3Balance.ComputeEffectiveKnockback(
                amount, enemy.IsBoss, enemy.IsElite, enemy.KnockbackFatigue, out var nextFatigue);
            enemy.KnockbackFatigue = nextFatigue;
            if (effective <= 0.0001f)
                return;
        }

        var maxRadius = enemy.IsBoss ? BossMaxKnockbackRadius : MaxKnockbackRadius;
        // Enemies still walking in from the outer border cannot be pushed further off-map!
        if (enemy.Distance >= maxRadius)
            return;

        var nx = enemy.Distance > 0.001f ? enemy.PosX / enemy.Distance : 1f;
        var ny = enemy.Distance > 0.001f ? enemy.PosY / enemy.Distance : 0f;
        var newDist = MathF.Min(maxRadius, enemy.Distance + effective);
        enemy.PosX = Math.Clamp(nx * newDist, -maxRadius, maxRadius);
        enemy.PosY = Math.Clamp(ny * newDist, -maxRadius, maxRadius);
        enemy.SyncDistance();
    }

    public static string SerializeEnemies(List<BattleEnemyState> enemies) =>
        JsonSerializer.Serialize(enemies, _jsonOptions);

    public static List<BattleEnemyState> DeserializeEnemies(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<BattleEnemyState>>(json, _jsonOptions) ?? []);

    public static string SerializeVfxCues(List<BattleVfxCue> cues) =>
        JsonSerializer.Serialize(cues, _jsonOptions);

    public static List<BattleVfxCue> DeserializeVfxCues(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<BattleVfxCue>>(json, _jsonOptions) ?? []);

    private static BattleEnemyKind SelectEnemyKind(int id, int stage)
    {
        // Dense Vampire-Survivors Bat-Fiend & Noble tides punctuated by imposing Elites!
        if (stage >= 3 && id % 12 == 0)
            return BattleEnemyKind.Golem;
        if (stage >= 2 && id % 11 == 0)
            return BattleEnemyKind.Banshee;
        if (stage >= 5 ? (id % 5 == 0) : (id % 4 == 0))
            return BattleEnemyKind.Orc;
        return BattleEnemyKind.Goblin;
    }
}
