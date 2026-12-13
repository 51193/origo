using System;
using System.Collections.Generic;
using System.Text.Json;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>JSON request payload for <see cref="AugmentPickActiveStrategy" />.</summary>
public sealed record AugmentPickRequest(string AugmentId);

/// <summary>JSON request payload for <see cref="AugmentCastSkillActiveStrategy" />.</summary>
public sealed record CastSkillRequest(string SkillId, int X = -1, int Y = -1);

/// <summary>
///     SND lifecycle strategy driving the side battle corridor, Hextech-style
///     3-choose-1 augment drafts, and cooldown-based active skills. Runs right
///     after <see cref="Match3Keys.BoardControllerStrategy" /> so Match-3 score
///     gains deal damage on the same frame and all state persists through Save/Load.
/// </summary>
[StrategyIndex(Match3Keys.BattleControllerStrategy, After = [Match3Keys.BoardControllerStrategy])]
public sealed class BattleControllerStrategy : LifecycleStrategyBase
{
    /// <inheritdoc />
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        EnsureActiveServices(entity);
        InitializeBattle(entity);
    }

    /// <inheritdoc />
    public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        EnsureActiveServices(entity);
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
            InitializeBattle(entity, boardScore, started: true);
            return;
        }

        if (!entity.TryGetData<bool>(Match3Keys.BattleStarted).value)
            return;

        if (entity.TryGetData<bool>(Match3Keys.BattleGameOver).value ||
            entity.TryGetData<bool>(Match3Keys.BattleVictory).value)
            return;

        // Pause combat progression while a 3-choose-1 augment modal is open.
        var pendingChoices = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value);
        if (pendingChoices.Count > 0)
            return;

        var owned = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value);
        var stats = AugmentCatalog.EvaluateStats(owned);

        var enemies = BattleRules.DeserializeEnemies(entity.TryGetData<string>(Match3Keys.BattleEnemiesJson).value);
        var kills = entity.TryGetData<int>(Match3Keys.BattleKills).value;
        var wave = Math.Max(1, entity.TryGetData<int>(Match3Keys.BattleWave).value);
        var nextId = Math.Max(1, entity.TryGetData<int>(Match3Keys.BattleNextEnemyId).value);
        var spawnTimer = entity.TryGetData<float>(Match3Keys.BattleSpawnTimer).value;
        var freezeTimer = Math.Max(0f, entity.TryGetData<float>(Match3Keys.AugmentsFreezeTimer).value - dt);
        var freezeDmgMult = freezeTimer > 0f
            ? Math.Max(1f, entity.TryGetData<float>(Match3Keys.AugmentsFreezeDamageMult).value)
            : 1f;
        entity.SetData(Match3Keys.AugmentsFreezeTimer, freezeTimer);
        if (freezeTimer <= 0f)
            entity.SetData(Match3Keys.AugmentsFreezeDamageMult, 1f);

        // Tick equipped active skill cooldowns.
        var skills = AugmentCatalog.DeserializeActiveSkills(
            entity.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson).value);
        if (skills.Count > 0)
        {
            var cdChanged = false;
            foreach (var slot in skills)
            {
                if (slot.CooldownRemaining > 0f)
                {
                    slot.CooldownRemaining = Math.Max(0f, slot.CooldownRemaining - dt);
                    cdChanged = true;
                }
            }

            if (cdChanged)
                entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));
        }

        // 1. Convert Match-3 score gains into augmented hero attacks.
        if (boardScore > lastScore)
        {
            var deltaScore = boardScore - lastScore;
            entity.SetData(Match3Keys.BattleLastBoardScore, boardScore);

            var combo = Math.Max(1, board?.TryGetData<int>(Match3Keys.BoardCombo).value ?? 1);
            var rawDamage = BattleRules.ScoreDeltaToDamage(deltaScore);
            var mult = stats.DamageMultiplier
                * (1f + Math.Max(0, combo - 1) * stats.ComboBonusPerStep)
                * freezeDmgMult;

            // Bonus multiplier on big special-tile clears.
            var clearCount = board?.TryGetData<int>(Match3Keys.BoardLastClearCount).value ?? 0;
            if (clearCount >= 6 && stats.SpecialDamageMultiplier > 1.001f)
                mult *= stats.SpecialDamageMultiplier;

            // Color-specific augment hooks (Red Fury / Blue Charge / Green Resonance).
            var clearedColors = ParseColorCounts(board?.TryGetData<string>(Match3Keys.BoardLastClearedColors).value);
            if (clearedColors[0] > 0 && stats.RedBonusDamage > 0f)
                mult *= 1f + stats.RedBonusDamage;
            if (clearedColors[1] > 0 && stats.BlueCooldownReducePerGem > 0f && skills.Count > 0)
            {
                var reduce = clearedColors[1] * stats.BlueCooldownReducePerGem;
                foreach (var slot in skills)
                    slot.CooldownRemaining = Math.Max(0f, slot.CooldownRemaining - reduce);
                entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));
            }

            if (clearedColors[2] > 0 && stats.GreenDyeResonance && board is not null)
                ApplyGreenDyeResonance(board);

            // Deterministic crit roll using session blackboard RNG.
            if (stats.CritChance > 0f)
            {
                var bb = entity.OwningSession.SessionBlackboard;
                if (BoardRng.NextInt(bb, 1000) < (int)(stats.CritChance * 1000f))
                    mult *= stats.CritMultiplier;
            }

            var hadBossAlive = enemies.Exists(static e => e.IsBoss);
            var damage = Math.Max(10, (int)MathF.Round(rawDamage * mult));
            var newKills = BattleRules.ApplyDamage(enemies, damage, out var targetId, stats.OverflowMultiplier);

            // Astral Meteor: every 900 total damage drops a massive AOE meteor on all enemies!
            if (stats.StarMeteorEnabled)
            {
                var meteorAcc = entity.TryGetData<int>(Match3Keys.BattleMeteorCounter).value + damage;
                while (meteorAcc >= 900)
                {
                    meteorAcc -= 900;
                    newKills += BattleRules.ApplyAoeDamage(enemies, 180);
                    entity.SetData(Match3Keys.BattleMeteorSeq, entity.TryGetData<int>(Match3Keys.BattleMeteorSeq).value + 1);
                }

                entity.SetData(Match3Keys.BattleMeteorCounter, meteorAcc);
            }

            if (newKills > 0 && stats.KillForgesSpecial && board is not null)
                ForgeRandomSpecialsOnBoard(board, Math.Min(newKills, 2), allowBomb: false);

            // Perpetual Cascade soft-cap: forge at most once per player turn to prevent infinite loops.
            if (combo >= 4 && stats.Combo4ForgesSpecials && board is not null &&
                !board.TryGetData<bool>(Match3Keys.BoardPerpetualUsed).value)
            {
                board.SetData(Match3Keys.BoardPerpetualUsed, true);
                ForgeRandomSpecialsOnBoard(board, 2, allowBomb: true);
            }

            kills += newKills;
            var bossStillAlive = enemies.Exists(static e => e.IsBoss);
            var bossSlain = hadBossAlive && !bossStillAlive;
            var endless = entity.TryGetData<bool>(Match3Keys.BattleEndless).value;

            if (bossSlain && wave >= Match3Keys.BattleCampaignMaxWave && !endless)
            {
                // Final Wave 15 Boss defeated -> Campaign Victory!
                entity.SetData(Match3Keys.BattleKills, kills);
                entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
                entity.SetData(Match3Keys.BattleVictory, true);
                ctx.Logger.Log(LogLevel.Info, "Match3Battle",
                    $"Campaign Victory! Defeated Final Boss at Wave {wave} (kills={kills}).");
                return;
            }

            var targetWave = 1 + kills / 3;
            if (!bossStillAlive)
                wave = endless ? Math.Max(wave, targetWave) : Math.Min(Match3Keys.BattleCampaignMaxWave, Math.Max(wave, targetWave));

            if (damage >= stats.HeavyKnockbackThreshold && stats.HeavyKnockbackDistance > 0f)
                BattleRules.KnockbackClosest(enemies, stats.HeavyKnockbackDistance);

            if (combo >= 3 && stats.ComboFreezeSeconds > 0f)
            {
                freezeTimer = Math.Max(freezeTimer, stats.ComboFreezeSeconds);
                entity.SetData(Match3Keys.AugmentsFreezeTimer, freezeTimer);
            }

            var totalDamage = entity.TryGetData<int>(Match3Keys.BattleTotalDamage).value + damage;
            var attackSeq = entity.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value + 1;

            entity.SetData(Match3Keys.BattleKills, kills);
            entity.SetData(Match3Keys.BattleWave, wave);
            entity.SetData(Match3Keys.BattleTotalDamage, totalDamage);
            entity.SetData(Match3Keys.BattleLastAttackDamage, damage);
            entity.SetData(Match3Keys.BattleLastAttackSeq, attackSeq);
            entity.SetData(Match3Keys.BattleLastAttackTargetId, targetId);

            // Check if player earned a new Hextech 3-choose-1 augment draft!
            var nextThreshold = entity.TryGetData<int>(Match3Keys.AugmentsNextKillThreshold).value;
            if (nextThreshold > 0 && kills >= nextThreshold)
            {
                entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
                OpenAugmentDraft(entity, owned, skills);
                return;
            }
        }

        // 2. Advance surviving enemies toward the hero (unless frozen or time-dilated).
        var boardPhase = board?.TryGetData<string>(Match3Keys.BoardPhase).value ?? Match3Keys.PhaseReady;
        var timeDilated = stats.TimeDilation &&
            (boardPhase == Match3Keys.PhaseClearing || boardPhase == Match3Keys.PhaseFalling);
        var enemiesFrozen = freezeTimer > 0f || timeDilated;

        if (!enemiesFrozen)
        {
            var reachedHero = BattleRules.AdvanceEnemies(enemies, dt, stats.EnemySpeedMultiplier);
            if (reachedHero)
            {
                var lastStandUsed = entity.TryGetData<bool>(Match3Keys.AugmentsLastStandUsed).value;
                if (stats.HasLastStand && !lastStandUsed)
                {
                    entity.SetData(Match3Keys.AugmentsLastStandUsed, true);
                    BattleRules.KnockbackAll(enemies, amount: 4.5f, minDistance: 5.2f);
                    entity.SetData(Match3Keys.AugmentsFreezeTimer, 1.5f);
                    ctx.Logger.Log(LogLevel.Info, "Match3Battle", "Aegis Rebound triggered! Enemies knocked back.");
                }
                else
                {
                    entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
                    entity.SetData(Match3Keys.BattleGameOver, true);
                    ctx.Logger.Log(LogLevel.Info, "Match3Battle",
                        $"Game Over — enemy reached the hero (kills={kills}, wave={wave}).");
                    return;
                }
            }

            // 3. Tick Curse Lock casters (Hex Banshee & Blood Moon Boss).
            if (board is not null)
            {
                foreach (var enemy in enemies)
                {
                    if (enemy.CurseTimer <= 0f)
                        continue;

                    enemy.CurseTimer -= dt;
                    if (enemy.CurseTimer <= 0f)
                    {
                        enemy.CurseTimer = enemy.IsBoss ? 4.6f : 5.4f;
                        if (TryApplyCurseLockToBoard(board))
                            entity.SetData(Match3Keys.BattleCurseCastSeq, entity.TryGetData<int>(Match3Keys.BattleCurseCastSeq).value + 1);
                    }
                }
            }

            // 4. Spawn Boss on milestone waves (5, 10, 15...) or regular wave enemies.
            var lastBossWave = entity.TryGetData<int>(Match3Keys.BattleLastBossWave).value;
            if (BattleRules.IsBossWave(wave) && wave > lastBossWave && !enemies.Exists(static e => e.IsBoss))
            {
                enemies.Add(BattleRules.CreateBoss(nextId++, wave));
                entity.SetData(Match3Keys.BattleLastBossWave, wave);
                spawnTimer = BattleRules.SpawnIntervalForWave(wave) + 1.5f;
                ctx.Logger.Log(LogLevel.Info, "Match3Battle", $"Blood Moon Boss spawned at Wave {wave}!");
            }
            else
            {
                spawnTimer -= dt;
                if (enemies.Count == 0 && spawnTimer > 0.75f)
                    spawnTimer = 0.75f;

                if (spawnTimer <= 0f && enemies.Count < Match3Keys.BattleMaxConcurrentEnemies)
                {
                    enemies.Add(BattleRules.CreateEnemy(nextId++, wave));
                    spawnTimer = BattleRules.SpawnIntervalForWave(wave);
                }
            }
        }

        entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
        entity.SetData(Match3Keys.BattleNextEnemyId, nextId);
        entity.SetData(Match3Keys.BattleSpawnTimer, spawnTimer);
    }

    internal static void OpenAugmentDraft(
        ISndEntity battle,
        List<string> owned,
        List<ActiveSkillSlotState> skills)
    {
        var draftCount = battle.TryGetData<int>(Match3Keys.AugmentsDraftCount).value;
        var bb = battle.OwningSession.SessionBlackboard;
        var choices = AugmentCatalog.GenerateDraftChoices(
            owned, skills, draftCount, max => BoardRng.NextInt(bb, max));
        if (choices.Count == 0)
            return;

        battle.SetData(Match3Keys.AugmentsPendingChoicesJson, AugmentCatalog.SerializeStringList(choices));
    }

    internal static void InitializeBattle(ISndEntity entity, int initialBoardScore = 0, bool started = false)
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
        entity.SetData(Match3Keys.BattleVictory, false);
        entity.SetData(Match3Keys.BattleEndless, false);
        entity.SetData(Match3Keys.BattleLastBossWave, 0);
        entity.SetData(Match3Keys.BattleStarted, started);
        entity.SetData(Match3Keys.BattleMeteorCounter, 0);
        entity.SetData(Match3Keys.BattleMeteorSeq, 0);
        entity.SetData(Match3Keys.BattleCurseCastSeq, 0);

        entity.SetData(Match3Keys.AugmentsOwnedJson, "[]");
        entity.SetData(Match3Keys.AugmentsPendingChoicesJson, "[]");
        entity.SetData(Match3Keys.AugmentsDraftCount, 0);
        entity.SetData(Match3Keys.AugmentsNextKillThreshold, AugmentCatalog.KillThresholdForDraft(0));
        entity.SetData(Match3Keys.AugmentsRerollsLeft, 2);
        entity.SetData(Match3Keys.AugmentsFreezeTimer, 0f);
        entity.SetData(Match3Keys.AugmentsFreezeDamageMult, 1f);
        entity.SetData(Match3Keys.AugmentsLastStandUsed, false);
        entity.SetData(Match3Keys.AugmentsActiveSkillsJson, "[]");
        entity.SetData(Match3Keys.AugmentsMovesSinceColorBomb, 0);
    }

    private static void EnsureActiveServices(ISndEntity entity)
    {
        if (!entity.HasActiveStrategy(Match3Keys.BattleResetActive))
            entity.AddActiveStrategy(Match3Keys.BattleResetActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleStartActive))
            entity.AddActiveStrategy(Match3Keys.BattleStartActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleReturnMenuActive))
            entity.AddActiveStrategy(Match3Keys.BattleReturnMenuActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleEnterEndlessActive))
            entity.AddActiveStrategy(Match3Keys.BattleEnterEndlessActive);
        if (!entity.HasActiveStrategy(Match3Keys.AugmentPickActive))
            entity.AddActiveStrategy(Match3Keys.AugmentPickActive);
        if (!entity.HasActiveStrategy(Match3Keys.AugmentRerollActive))
            entity.AddActiveStrategy(Match3Keys.AugmentRerollActive);
        if (!entity.HasActiveStrategy(Match3Keys.AugmentCastSkillActive))
            entity.AddActiveStrategy(Match3Keys.AugmentCastSkillActive);
    }

    private static int[] ParseColorCounts(string? text)
    {
        var counts = new int[5];
        if (string.IsNullOrWhiteSpace(text))
            return counts;

        var parts = text.Split(',');
        for (var i = 0; i < parts.Length && i < counts.Length; i++)
        {
            if (int.TryParse(parts[i], out var val))
                counts[i] = val;
        }

        return counts;
    }

    private static void ApplyGreenDyeResonance(ISndEntity board)
    {
        var session = board.OwningSession;
        var counts = new int[5];
        var normalTiles = new List<ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || e.TryGetData<string>(Match3Keys.TileKind).value != "tile")
                continue;
            if (e.TryGetData<bool>(Match3Keys.TileClearing).value)
                continue;
            var c = e.GetData<int>(Match3Keys.TileColor);
            if (c >= 0 && c < counts.Length)
                counts[c]++;
            if ((SpecialKind)e.GetData<int>(Match3Keys.TileSpecial) == SpecialKind.None)
                normalTiles.Add(e);
        }

        var dominant = 0;
        for (var i = 1; i < counts.Length; i++)
            if (counts[i] > counts[dominant])
                dominant = i;

        var candidates = normalTiles.FindAll(t => t.GetData<int>(Match3Keys.TileColor) != dominant);
        if (candidates.Count == 0)
            return;

        var pick = candidates[BoardRng.NextInt(session.SessionBlackboard, candidates.Count)];
        pick.SetData(Match3Keys.TileColor, dominant);
    }

    private static void ForgeRandomSpecialsOnBoard(ISndEntity board, int count, bool allowBomb)
    {
        var session = board.OwningSession;
        var candidates = new List<ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || e.TryGetData<string>(Match3Keys.TileKind).value != "tile")
                continue;
            if (e.TryGetData<bool>(Match3Keys.TileClearing).value)
                continue;
            if ((SpecialKind)e.GetData<int>(Match3Keys.TileSpecial) == SpecialKind.None)
                candidates.Add(e);
        }

        var bb = session.SessionBlackboard;
        for (var i = 0; i < count && candidates.Count > 0; i++)
        {
            var idx = BoardRng.NextInt(bb, candidates.Count);
            var tile = candidates[idx];
            candidates.RemoveAt(idx);
            var roll = BoardRng.NextInt(bb, allowBomb ? 3 : 2);
            var kind = roll switch
            {
                0 => SpecialKind.LineH,
                1 => SpecialKind.LineV,
                _ => SpecialKind.Bomb3x3
            };
            tile.SetData(Match3Keys.TileSpecial, (int)kind);
            BoardStateHelper.SyncSpecialStrategy(tile, kind);
        }
    }

    private static bool TryApplyCurseLockToBoard(ISndEntity board)
    {
        var session = board.OwningSession;
        var lockedCount = 0;
        var candidates = new List<ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || e.TryGetData<string>(Match3Keys.TileKind).value != "tile")
                continue;
            if (e.TryGetData<bool>(Match3Keys.TileClearing).value)
                continue;

            if (e.TryGetData<bool>(Match3Keys.TileLocked).value)
            {
                lockedCount++;
                continue;
            }

            candidates.Add(e);
        }

        if (lockedCount >= Match3Keys.BoardMaxLockedTiles || candidates.Count == 0)
            return false;

        var chosen = candidates[BoardRng.NextInt(session.SessionBlackboard, candidates.Count)];
        chosen.SetData(Match3Keys.TileLocked, true);
        chosen.SetData(Match3Keys.TileSelected, false);
        return true;
    }
}

/// <summary>ActiveStrategy resetting the battle corridor and augments to Wave 1 and starting gameplay.</summary>
[StrategyIndex(Match3Keys.BattleResetActive)]
public sealed class BattleResetActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var boardScore = board?.TryGetData<int>(Match3Keys.BoardScore).value ?? 0;
        BattleControllerStrategy.InitializeBattle(entity, boardScore, started: true);
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy transitioning the session from the Main Menu into active gameplay.</summary>
[StrategyIndex(Match3Keys.BattleStartActive)]
public sealed class BattleStartActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.SetData(Match3Keys.BattleStarted, true);
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy pausing active gameplay and showing the Main Menu overlay.</summary>
[StrategyIndex(Match3Keys.BattleReturnMenuActive)]
public sealed class BattleReturnMenuActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.SetData(Match3Keys.BattleStarted, false);
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy transitioning from Wave 15 Campaign Victory into Endless Blood Moon mode.</summary>
[StrategyIndex(Match3Keys.BattleEnterEndlessActive)]
public sealed class BattleEnterEndlessActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.SetData(Match3Keys.BattleEndless, true);
        entity.SetData(Match3Keys.BattleVictory, false);
        entity.SetData(Match3Keys.BattleWave, Match3Keys.BattleCampaignMaxWave + 1);
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy for selecting one of the 3 pending Hextech augment cards.</summary>
[StrategyIndex(Match3Keys.AugmentPickActive)]
public sealed class AugmentPickActiveStrategy : ActiveStrategyJsonBase<AugmentPickRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, AugmentPickRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);

        var pending = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value);
        if (!pending.Contains(input.AugmentId))
            return ActiveStrategyResults.Err($"Augment '{input.AugmentId}' is not in the current draft.");

        var def = AugmentCatalog.Find(input.AugmentId);
        if (def is null)
            return ActiveStrategyResults.Err($"Unknown augment '{input.AugmentId}'.");

        var owned = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value);
        owned.Add(def.Id);
        entity.SetData(Match3Keys.AugmentsOwnedJson, AugmentCatalog.SerializeStringList(owned));

        var stats = AugmentCatalog.EvaluateStats(owned);

        var skills = AugmentCatalog.DeserializeActiveSkills(
            entity.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson).value);
        if (def.IsActiveSkill && skills.Count < AugmentCatalog.MaxActiveSkillSlots)
        {
            skills.Add(new ActiveSkillSlotState
            {
                SkillId = def.Id,
                CooldownRemaining = 0f,
                MaxCooldown = Math.Max(2f, def.ActiveCooldown * stats.CooldownMultiplier)
            });
        }
        else
        {
            // Refresh existing skill max cooldowns if cd_haste was picked.
            foreach (var slot in skills)
            {
                var skillDef = AugmentCatalog.Find(slot.SkillId);
                if (skillDef is not null)
                    slot.MaxCooldown = Math.Max(2f, skillDef.ActiveCooldown * stats.CooldownMultiplier);
            }
        }

        entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));

        // Apply structural board upgrades (board expansion / color reduction) immediately!
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        if (board is not null && board.HasActiveStrategy(Match3Keys.BoardApplyConfigActive))
        {
            var curW = board.GetData<int>(Match3Keys.BoardWidth);
            var curColors = board.GetData<int>(Match3Keys.BoardColorCount);
            if (stats.TargetBoardSize > curW || stats.TargetColorCount < curColors)
            {
                board.InvokeStrategy(
                    Match3Keys.BoardApplyConfigActive,
                    JsonSerializer.Serialize(new BoardConfigRequest(stats.TargetBoardSize, stats.TargetColorCount)));
            }
        }

        var nextDraftCount = entity.TryGetData<int>(Match3Keys.AugmentsDraftCount).value + 1;
        entity.SetData(Match3Keys.AugmentsDraftCount, nextDraftCount);
        entity.SetData(Match3Keys.AugmentsNextKillThreshold, AugmentCatalog.KillThresholdForDraft(nextDraftCount));
        entity.SetData(Match3Keys.AugmentsPendingChoicesJson, "[]");

        // Grant +1 reroll every 3 drafts.
        if (nextDraftCount % 3 == 0)
            entity.SetData(Match3Keys.AugmentsRerollsLeft, entity.TryGetData<int>(Match3Keys.AugmentsRerollsLeft).value + 1);

        ctx.Logger.Log(LogLevel.Info, "Match3Augment", $"Picked augment '{def.Name}' ({def.Rarity}).");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy that spends 1 reroll to refresh the current 3 augment choices.</summary>
[StrategyIndex(Match3Keys.AugmentRerollActive)]
public sealed class AugmentRerollActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var pending = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value);
        if (pending.Count == 0)
            return ActiveStrategyResults.Err("No active augment draft to reroll.");

        var rerolls = entity.TryGetData<int>(Match3Keys.AugmentsRerollsLeft).value;
        if (rerolls <= 0)
            return ActiveStrategyResults.Err("No rerolls remaining.");

        var owned = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value);
        var skills = AugmentCatalog.DeserializeActiveSkills(
            entity.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson).value);

        entity.SetData(Match3Keys.AugmentsRerollsLeft, rerolls - 1);
        BattleControllerStrategy.OpenAugmentDraft(entity, owned, skills);
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy for casting an equipped cooldown-based active skill.</summary>
[StrategyIndex(Match3Keys.AugmentCastSkillActive)]
public sealed class AugmentCastSkillActiveStrategy : ActiveStrategyJsonBase<CastSkillRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, CastSkillRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);

        if (entity.TryGetData<bool>(Match3Keys.BattleGameOver).value)
            return ActiveStrategyResults.Err("Game is over.");
        if (BoardStateHelper.IsDraftPending(entity))
            return ActiveStrategyResults.Err("Choose an augment first.");

        var skills = AugmentCatalog.DeserializeActiveSkills(
            entity.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson).value);
        var slot = skills.Find(s => string.Equals(s.SkillId, input.SkillId, StringComparison.Ordinal));
        if (slot is null)
            return ActiveStrategyResults.Err($"Skill '{input.SkillId}' is not equipped.");
        if (slot.CooldownRemaining > 0.05f)
            return ActiveStrategyResults.Err($"Skill '{input.SkillId}' is on cooldown.");

        var def = AugmentCatalog.Find(slot.SkillId);
        if (def is null)
            return ActiveStrategyResults.Err($"Unknown skill '{slot.SkillId}'.");

        if (def.NeedsBoardTarget || string.Equals(def.Id, "active_chaos_shuffle", StringComparison.Ordinal))
        {
            var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
            if (board is null || !board.HasActiveStrategy(Match3Keys.BoardApplySkillActive))
                return ActiveStrategyResults.Err("Board is not ready.");

            var result = board.InvokeStrategy(
                Match3Keys.BoardApplySkillActive,
                JsonSerializer.Serialize(new BoardSkillRequest(def.Id, input.X, input.Y)));
            if (!string.Equals(result?.ToString(), "\"ok\"", StringComparison.Ordinal))
                return result;
        }
        else if (string.Equals(def.Id, "active_shockwave", StringComparison.Ordinal))
        {
            var enemies = BattleRules.DeserializeEnemies(entity.TryGetData<string>(Match3Keys.BattleEnemiesJson).value);
            BattleRules.KnockbackAll(enemies, amount: 3.5f);
            entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
            entity.SetData(Match3Keys.AugmentsFreezeTimer, Math.Max(1.2f, entity.TryGetData<float>(Match3Keys.AugmentsFreezeTimer).value));
        }
        else if (string.Equals(def.Id, "active_time_freeze", StringComparison.Ordinal))
        {
            entity.SetData(Match3Keys.AugmentsFreezeTimer, Math.Max(5.5f, entity.TryGetData<float>(Match3Keys.AugmentsFreezeTimer).value));
            entity.SetData(Match3Keys.AugmentsFreezeDamageMult, 1.40f);
        }

        var owned = AugmentCatalog.DeserializeStringList(
            entity.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value);
        var stats = AugmentCatalog.EvaluateStats(owned);
        slot.MaxCooldown = Math.Max(2f, def.ActiveCooldown * stats.CooldownMultiplier);
        slot.CooldownRemaining = slot.MaxCooldown;
        entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));

        ctx.Logger.Log(LogLevel.Info, "Match3Skill", $"Cast active skill '{def.Name}'.");
        return ActiveStrategyResults.Ok();
    }
}
