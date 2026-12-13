using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>
///     SND lifecycle strategy driving the side battle corridor. Runs immediately
///     after <see cref="Match3Keys.BoardControllerStrategy" /> so Match-3 score
///     gains deal damage to approaching enemies on the exact same frame, and all
///     combat state persists cleanly through Origo Save/Load.
/// </summary>
[StrategyIndex(Match3Keys.BattleControllerStrategy, After = [Match3Keys.BoardControllerStrategy])]
public sealed class BattleControllerStrategy : LifecycleStrategyBase
{
    /// <inheritdoc />
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.AddActiveStrategy(Match3Keys.BattleResetActive);
        InitializeBattle(entity);
    }

    /// <inheritdoc />
    public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!entity.HasActiveStrategy(Match3Keys.BattleResetActive))
            entity.AddActiveStrategy(Match3Keys.BattleResetActive);
    }

    /// <inheritdoc />
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        var dt = (float)Math.Clamp(delta, 0.0, 0.1);

        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var boardScore = board?.TryGetData<int>(Match3Keys.BoardScore).value ?? 0;
        var lastScore = entity.TryGetData<int>(Match3Keys.BattleLastBoardScore).value;

        if (boardScore < lastScore)
        {
            InitializeBattle(entity, boardScore);
            return;
        }

        if (entity.TryGetData<bool>(Match3Keys.BattleGameOver).value)
            return;

        var enemies = BattleRules.DeserializeEnemies(entity.TryGetData<string>(Match3Keys.BattleEnemiesJson).value);
        var kills = entity.TryGetData<int>(Match3Keys.BattleKills).value;
        var wave = Math.Max(1, entity.TryGetData<int>(Match3Keys.BattleWave).value);
        var nextId = Math.Max(1, entity.TryGetData<int>(Match3Keys.BattleNextEnemyId).value);
        var spawnTimer = entity.TryGetData<float>(Match3Keys.BattleSpawnTimer).value;

        // 1. Convert Match-3 score gains into hero attacks against the closest enemies.
        if (boardScore > lastScore)
        {
            var deltaScore = boardScore - lastScore;
            entity.SetData(Match3Keys.BattleLastBoardScore, boardScore);

            var damage = BattleRules.ScoreDeltaToDamage(deltaScore);
            if (damage > 0)
            {
                var newKills = BattleRules.ApplyDamage(enemies, damage, out var targetId);
                kills += newKills;
                wave = 1 + kills / 3;

                var totalDamage = entity.TryGetData<int>(Match3Keys.BattleTotalDamage).value + damage;
                var attackSeq = entity.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value + 1;

                entity.SetData(Match3Keys.BattleKills, kills);
                entity.SetData(Match3Keys.BattleWave, wave);
                entity.SetData(Match3Keys.BattleTotalDamage, totalDamage);
                entity.SetData(Match3Keys.BattleLastAttackDamage, damage);
                entity.SetData(Match3Keys.BattleLastAttackSeq, attackSeq);
                entity.SetData(Match3Keys.BattleLastAttackTargetId, targetId);
            }
        }

        // 2. Advance surviving enemies toward the hero; trigger Game Over on contact.
        var reachedHero = BattleRules.AdvanceEnemies(enemies, dt);
        if (reachedHero)
        {
            entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
            entity.SetData(Match3Keys.BattleGameOver, true);
            ctx.Logger.Log(LogLevel.Info, "Match3Battle",
                $"Game Over — enemy reached the hero (kills={kills}, wave={wave}).");
            return;
        }

        // 3. Spawn incoming enemies periodically (or sooner when corridor is cleared).
        spawnTimer -= dt;
        if (enemies.Count == 0 && spawnTimer > 0.75f)
            spawnTimer = 0.75f;

        if (spawnTimer <= 0f && enemies.Count < Match3Keys.BattleMaxConcurrentEnemies)
        {
            enemies.Add(BattleRules.CreateEnemy(nextId++, wave));
            spawnTimer = BattleRules.SpawnIntervalForWave(wave);
        }

        entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
        entity.SetData(Match3Keys.BattleNextEnemyId, nextId);
        entity.SetData(Match3Keys.BattleSpawnTimer, spawnTimer);
    }

    internal static void InitializeBattle(ISndEntity entity, int initialBoardScore = 0)
    {
        var initialEnemies = new List<BattleEnemyState>
        {
            BattleRules.CreateEnemy(id: 1, wave: 1, initialDistance: 8.2f)
        };

        entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(initialEnemies));
        entity.SetData(Match3Keys.BattleKills, 0);
        entity.SetData(Match3Keys.BattleWave, 1);
        entity.SetData(Match3Keys.BattleNextEnemyId, 2);
        entity.SetData(Match3Keys.BattleSpawnTimer, 3.2f);
        entity.SetData(Match3Keys.BattleLastBoardScore, initialBoardScore);
        entity.SetData(Match3Keys.BattleTotalDamage, 0);
        entity.SetData(Match3Keys.BattleLastAttackDamage, 0);
        entity.SetData(Match3Keys.BattleLastAttackSeq, 0);
        entity.SetData(Match3Keys.BattleLastAttackTargetId, -1);
        entity.SetData(Match3Keys.BattleGameOver, false);
    }
}

/// <summary>ActiveStrategy resetting the battle corridor to Wave 1.</summary>
[StrategyIndex(Match3Keys.BattleResetActive)]
public sealed class BattleResetActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var boardScore = board?.TryGetData<int>(Match3Keys.BoardScore).value ?? 0;
        BattleControllerStrategy.InitializeBattle(entity, boardScore);
        return ActiveStrategyResults.Ok();
    }
}
