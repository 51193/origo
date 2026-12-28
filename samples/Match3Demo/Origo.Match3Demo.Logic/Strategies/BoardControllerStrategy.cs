using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>
///     Core board orchestration strategy. Drives swaps, reverts, match resolution,
///     special-tile creation/chain reactions, gravity/refill via <c>RequestSpawnMany</c>,
///     and deadlock shuffles. Every phase and timer is stored in entity <c>TypedData</c>
///     so saving and loading at any frame resumes seamlessly.
/// </summary>
[StrategyIndex(Match3Keys.BoardControllerStrategy)]
public sealed class BoardControllerStrategy : LifecycleStrategyBase
{
    private const string _logTag = "Match3Board";

    /// <inheritdoc />
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        EnsureBoardDefaults(entity);
        EnsureActiveServices(entity);

        if (!entity.TryGetData<bool>(Match3Keys.BoardInitialized, out var initialized) || !initialized)
        {
            var seed = entity.GetData<string>(Match3Keys.BoardSeed);
            InitializeBoardTiles(entity, ctx, seed);
            entity.SetData(Match3Keys.BoardInitialized, true);
        }

        BoardStateHelper.TransitionFlow(entity, entity.GetData<string>(Match3Keys.BoardPhase));
        ctx.Logger.Log(LogLevel.Info, _logTag,
            $"Board spawned ({entity.GetData<int>(Match3Keys.BoardWidth)}x{entity.GetData<int>(Match3Keys.BoardHeight)}, seed={entity.GetData<string>(Match3Keys.BoardSeed)}).");
    }

    /// <inheritdoc />
    public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        EnsureBoardDefaults(entity);
        EnsureActiveServices(entity);
        ctx.Logger.Log(LogLevel.Info, _logTag,
            $"Board loaded at phase='{entity.GetData<string>(Match3Keys.BoardPhase)}' score={entity.GetData<int>(Match3Keys.BoardScore)} combo={entity.GetData<int>(Match3Keys.BoardCombo)}.");
    }

    /// <inheritdoc />
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        if (BoardStateHelper.IsBattlePaused(entity))
            return;

        var phase = entity.GetData<string>(Match3Keys.BoardPhase);
        if (string.Equals(phase, Match3Keys.PhaseReady, StringComparison.Ordinal))
        {
            if (BoardStateHelper.IsActiveCombatPlayable(entity))
                Match3Telemetry.TickBoardIdle((float)Math.Clamp(delta, 0.0, 0.1));
            else
                Match3Telemetry.ResetBoardIdle();
            return;
        }

        Match3Telemetry.TickBoardAnimating((float)Math.Clamp(delta, 0.0, 0.1));

        var augments = BoardStateHelper.GetAugmentStats(entity);
        var combo = entity.GetData<int>(Match3Keys.BoardCombo);
        // Keep sequential clear waves readable and deliberate; allow faster gravity on high combos.
        var cascadeSpeed = string.Equals(phase, Match3Keys.PhaseClearing, StringComparison.Ordinal)
            ? (combo >= 5 ? 1.18f : 1.0f)
            : (combo >= 4 ? MathF.Min(1.85f, 1f + (combo - 3) * 0.22f) : 1f);
        var timer = entity.GetData<float>(Match3Keys.BoardPhaseTimer)
            + (float)delta * augments.AnimSpeedMultiplier * cascadeSpeed;
        var duration = entity.GetData<float>(Match3Keys.BoardPhaseDuration);
        entity.SetData(Match3Keys.BoardPhaseTimer, timer);

        // Dispatch per-wave score & battle attack at the exact gem-shatter threshold (0.68 for ColorBomb, 0.25 for normal/special).
        if (string.Equals(phase, Match3Keys.PhaseClearing, StringComparison.Ordinal))
            TryDispatchActiveWaveScore(entity, timer, duration, force: false);

        if (timer < duration)
            return;

        // Animation Barrier: when Godot presentation layer registers the transient barrier,
        // wait for physics bounce / VFX to finish (with a hard safety cap so a barrier can never deadlock).
        var barrierEnabled = entity.TryGetTransient<bool>(Match3Keys.BoardVisualBarrierEnabled, out var enabled) && enabled;
        if (barrierEnabled)
        {
            if (string.Equals(phase, Match3Keys.PhaseFalling, StringComparison.Ordinal))
            {
                var settled = entity.TryGetTransient<bool>(Match3Keys.BoardFallSettled, out var fallSettled) && fallSettled;
                if (!settled && timer < duration + 0.55f)
                    return;
            }
            else if (string.Equals(phase, Match3Keys.PhaseClearing, StringComparison.Ordinal))
            {
                var busy = entity.TryGetTransient<bool>(Match3Keys.BoardVisualBusy, out var visualBusy) && visualBusy;
                if (busy && timer < duration + 0.45f)
                    return;
            }
        }

        switch (phase)
        {
            case Match3Keys.PhaseSwapping:
                CompleteSwapPhase(entity, ctx);
                break;
            case Match3Keys.PhaseReverting:
                CompleteRevertPhase(entity, ctx);
                break;
            case Match3Keys.PhaseClearing:
                TryDispatchActiveWaveScore(entity, timer, duration, force: true);
                AdvanceOrCompleteClearPhase(entity, ctx);
                break;
            case Match3Keys.PhaseFalling:
                CompleteFallPhase(entity, ctx);
                break;
            case Match3Keys.PhaseShuffling:
                CompleteShufflePhase(entity, ctx);
                break;
        }
    }

    internal static void InitializeBoardTiles(ISndEntity board, IStrategyContext ctx, string seed)
    {
        var session = board.OwningSession;
        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var colorCount = board.GetData<int>(Match3Keys.BoardColorCount);

        BoardRng.InitSeed(session.SessionBlackboard, seed);
        var colors = GravityAndShuffle.GenerateInitialColors(
            width, height, colorCount, max => BoardRng.NextInt(session.SessionBlackboard, max));

        var metas = new SndMetaData[width * height];
        var idx = 0;
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var pos = new CellPos(x, y);
                metas[idx++] = BoardStateHelper.CreateTileMeta(board, ctx, pos, pos, colors[x, y]);
            }
        }

        session.SpawnMany(metas);
        board.SetData(Match3Keys.BoardPhase, Match3Keys.PhaseReady);
        board.SetData(Match3Keys.BoardPhaseTimer, 0f);
        board.SetData(Match3Keys.BoardPhaseDuration, 0f);
        board.SetData(Match3Keys.BoardScore, 0);
        board.SetData(Match3Keys.BoardMoves, 0);
        board.SetData(Match3Keys.BoardCombo, 0);
        board.SetData(Match3Keys.BoardBestCombo, 0);
        board.SetData(Match3Keys.BoardShuffles, 0);
        board.SetData(Match3Keys.BoardLastClearCount, 0);
        board.SetData(Match3Keys.BoardPerpetualUsed, false);
        board.SetData(Match3Keys.BoardKillForgeUsed, false);
        board.SetData(Match3Keys.BoardLastDispatchedWaveIndex, 0);
        BoardStateHelper.CleanupTransientTurnKeys(board);
    }

    private static void CompleteSwapPhase(ISndEntity board, IStrategyContext ctx)
    {
        var ax = board.GetData<int>(Match3Keys.SwapAx);
        var ay = board.GetData<int>(Match3Keys.SwapAy);
        var bx = board.GetData<int>(Match3Keys.SwapBx);
        var by = board.GetData<int>(Match3Keys.SwapBy);
        var posA = new CellPos(ax, ay);
        var posB = new CellPos(bx, by);

        var grid = BoardStateHelper.BuildGrid(board, out var entityMap);
        var bb = board.OwningSession.SessionBlackboard;
        var augments = BoardStateHelper.GetAugmentStats(board);
        var resolution = MatchResolver.Resolve(grid, posA, posB, max => BoardRng.NextInt(bb, max), augments);

        if (!resolution.HasMatches)
        {
            var idleMs = Match3Telemetry.ConsumeThinkTimeAndBeginMove(validMove: false);
            if (Match3Telemetry.HasListeners)
            {
                Match3Telemetry.Emit("board_swap_resolved", new Dictionary<string, object?>
                {
                    ["move_idx"] = board.GetData<int>(Match3Keys.BoardMoves),
                    ["from"] = $"{posA.X},{posA.Y}",
                    ["to"] = $"{posB.X},{posB.Y}",
                    ["valid"] = false,
                    ["free_swap"] = augments.FreeSwap,
                    ["think_time_ms"] = idleMs
                });
            }

            if (augments.FreeSwap)
            {
                // Unbound Hands augment: keep swapped positions without revert penalty!
                SnapAllTilesToGrid(board);
                BoardStateHelper.CleanupTransientTurnKeys(board);
                EnterPhase(board, Match3Keys.PhaseReady, 0f);
                return;
            }

            // Invalid swap: swap tiles back and animate revert.
            if (entityMap.TryGetValue(posA, out var tileAtA) && entityMap.TryGetValue(posB, out var tileAtB))
            {
                SetTileMove(tileAtA, posA, posB);
                SetTileMove(tileAtB, posB, posA);
            }

            EnterPhase(board, Match3Keys.PhaseReverting, Match3Keys.RevertDuration);
            return;
        }

        // Valid swap: count move, start combo = 1, enter clearing phase.
        var nextMove = board.GetData<int>(Match3Keys.BoardMoves) + 1;
        board.SetData(Match3Keys.BoardMoves, nextMove);
        var thinkMs = Match3Telemetry.ConsumeThinkTimeAndBeginMove(validMove: true);
        if (Match3Telemetry.HasListeners)
        {
            var forged = new List<string>(resolution.Spawns.Count);
            foreach (var sp in resolution.Spawns)
                forged.Add(sp.Kind.ToString());
            Match3Telemetry.Emit("board_swap_resolved", new Dictionary<string, object?>
            {
                ["move_idx"] = nextMove,
                ["from"] = $"{posA.X},{posA.Y}",
                ["to"] = $"{posB.X},{posB.Y}",
                ["valid"] = true,
                ["free_swap"] = false,
                ["think_time_ms"] = thinkMs,
                ["initial_cleared"] = resolution.ClearedCells.Count,
                ["initial_waves"] = resolution.OrderedWaves.Count,
                ["specials_forged"] = forged
            });
        }

        TryTriggerColorBombFactory(board, entityMap, resolution, augments);
        BeginClearPhase(board, entityMap, resolution, combo: 1, ctx);
    }

    private static void CompleteRevertPhase(ISndEntity board, IStrategyContext ctx)
    {
        SnapAllTilesToGrid(board);
        BoardStateHelper.CleanupTransientTurnKeys(board);
        EnterPhase(board, Match3Keys.PhaseReady, 0f);
        ctx.Logger.Log(LogLevel.Debug, _logTag, "Invalid swap reverted.");
    }

    private static void AdvanceOrCompleteClearPhase(ISndEntity board, IStrategyContext ctx)
    {
        var waves = board.TryGetData(Match3Keys.BoardClearWavesKey, out var waveList) && !waveList.Items.IsDefault
            ? waveList.Items
            : [];
        var waveIdx = board.TryGetData<int>(Match3Keys.BoardClearWaveIndex, out var wIdx) ? wIdx : 0;
        if (waves.Length > 0 && waveIdx + 1 < waves.Length)
        {
            _ = BoardStateHelper.BuildGrid(board, out var entityMap);
            // Hide the tiles from the just-completed wave while preserving subsequent waves' tiles!
            if (waveIdx >= 0 && waveIdx < waves.Length)
            {
                foreach (var pos in waves[waveIdx].Cells)
                {
                    if (entityMap.TryGetValue(pos, out var tile))
                    {
                        tile.SetData(Match3Keys.TileClearing, false);
                        tile.SetData(Match3Keys.TileCleared, true);
                    }
                }
            }

            ActivateClearWave(board, entityMap, waves, waveIdx + 1);
            return;
        }

        CompleteClearPhase(board, ctx);
    }

    private static void CompleteClearPhase(ISndEntity board, IStrategyContext ctx)
    {
        var session = board.OwningSession;
        var clearCells = BoardStateHelper.ParseCells(board.TryGetData<string>(Match3Keys.PendingClears, out var pendingClears) ? pendingClears : string.Empty);
        var spawns = BoardStateHelper.ParseSpawns(board.TryGetData<string>(Match3Keys.PendingSpecials, out var pendingSpecials) ? pendingSpecials : string.Empty);

        var spawnMap = new Dictionary<CellPos, SpecialSpawn>(spawns.Count);
        foreach (var sp in spawns)
            spawnMap[sp.Position] = sp;

        var grid = BoardStateHelper.BuildGrid(board, out var entityMap);
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        var clearSet = new HashSet<CellPos>(clearCells);
        var shatteredBloodstones = 0;

        foreach (var pos in clearCells)
        {
            if (!entityMap.TryGetValue(pos, out var tile))
                continue;

            if (tile.TryGetData<bool>(Match3Keys.TileBloodstone, out var isBloodstone) && isBloodstone)
            {
                shatteredBloodstones++;
                BoardStateHelper.EmitGemEvent(board, pos.X, pos.Y, "shatter_bloodstone", -1);
                session.RequestKillEntity(tile.Name);
                grid[pos.X, pos.Y] = null;
                continue;
            }

            if (tile.TryGetData<bool>(Match3Keys.TileLocked, out var isLocked) && isLocked)
            {
                var layers = Math.Max(1, tile.TryGetData<int>(Match3Keys.TileLockLayers, out var rawLayers) ? rawLayers : 0);
                if (layers >= 2 && !spawnMap.ContainsKey(pos))
                {
                    // A8: Outer curse seal cracks first (2 -> 1); tile stays locked until struck/adjacent-matched again!
                    tile.SetData(Match3Keys.TileLockLayers, layers - 1);
                    tile.SetData(Match3Keys.TileClearing, false);
                    tile.SetData(Match3Keys.TileCleared, false);
                    BoardStateHelper.EmitGemEvent(board, pos.X, pos.Y, "crack_lock", tile.GetData<int>(Match3Keys.TileColor));
                    continue;
                }
            }

            if (spawnMap.TryGetValue(pos, out var specialSpawn))
            {
                // Upgrade the tile at the spawn cell into the newly forged special tile!
                tile.SetData(Match3Keys.TileColor, specialSpawn.Color);
                tile.SetData(Match3Keys.TileSpecial, (int)specialSpawn.Kind);
                tile.SetData(Match3Keys.TileClearing, false);
                tile.SetData(Match3Keys.TileCleared, false);
                tile.SetData(Match3Keys.TileLocked, false);
                tile.SetData(Match3Keys.TileLockLayers, 0);
                tile.SetData(Match3Keys.TileBloodstone, false);
                tile.SetData(Match3Keys.TileFromX, pos.X);
                tile.SetData(Match3Keys.TileFromY, pos.Y);
                BoardStateHelper.SyncSpecialStrategy(tile, specialSpawn.Kind);
                BoardStateHelper.EmitGemEvent(board, pos.X, pos.Y, "forge_special", specialSpawn.Color);
                grid[pos.X, pos.Y] = new TileCell(tile.Name, specialSpawn.Color, specialSpawn.Kind);
            }
            else
            {
                session.RequestKillEntity(tile.Name);
                grid[pos.X, pos.Y] = null;
            }
        }

        // Adjacent-match splash cracks/purifies neighboring Cursed Locks (A8) and shatters neighboring Bloodstones (A10)!
        var touchedNeighbors = new HashSet<CellPos>();
        (int Dx, int Dy)[] dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        foreach (var pos in clearCells)
        {
            foreach (var (dx, dy) in dirs)
            {
                var nPos = new CellPos(pos.X + dx, pos.Y + dy);
                if (nPos.X < 0 || nPos.X >= width || nPos.Y < 0 || nPos.Y >= height)
                    continue;
                if (clearSet.Contains(nPos) || !touchedNeighbors.Add(nPos))
                    continue;
                if (!entityMap.TryGetValue(nPos, out var neighbor) || neighbor.IsPendingKill)
                    continue;

                if (neighbor.TryGetData<bool>(Match3Keys.TileBloodstone, out var neighborBloodstone) && neighborBloodstone)
                {
                    shatteredBloodstones++;
                    BoardStateHelper.EmitGemEvent(board, nPos.X, nPos.Y, "shatter_bloodstone", -1);
                    session.RequestKillEntity(neighbor.Name);
                    grid[nPos.X, nPos.Y] = null;
                }
                else if (neighbor.TryGetData<bool>(Match3Keys.TileLocked, out var neighborLocked) && neighborLocked)
                {
                    var layers = Math.Max(1, neighbor.TryGetData<int>(Match3Keys.TileLockLayers, out var rawLayers) ? rawLayers : 0);
                    if (layers >= 2)
                    {
                        neighbor.SetData(Match3Keys.TileLockLayers, layers - 1);
                        BoardStateHelper.EmitGemEvent(board, nPos.X, nPos.Y, "crack_lock", neighbor.GetData<int>(Match3Keys.TileColor));
                    }
                    else
                    {
                        neighbor.SetData(Match3Keys.TileLocked, false);
                        neighbor.SetData(Match3Keys.TileLockLayers, 0);
                        BoardStateHelper.EmitGemEvent(board, nPos.X, nPos.Y, "purify_lock", neighbor.GetData<int>(Match3Keys.TileColor));
                    }
                }
            }
        }

        if (shatteredBloodstones > 0)
        {
            var battle = session.FindByName(Match3Keys.BattleEntityName);
            if (battle is not null)
            {
                battle.SetData(Match3Keys.BattleGold,
                    (battle.TryGetData<int>(Match3Keys.BattleGold, out var curGold) ? curGold : 0) + shatteredBloodstones * Match3Balance.BloodstoneShatterGold);
                var skills = AugmentCatalog.DeserializeActiveSkills(
                    battle.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson, out var skillsJson) ? skillsJson : null);
                if (skills.Count > 0)
                {
                    var cdReduce = shatteredBloodstones * Match3Balance.BloodstoneShatterCooldownReduce;
                    foreach (var s in skills)
                        s.CooldownRemaining = Math.Max(0f, s.CooldownRemaining - cdReduce);
                    battle.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));
                }
            }
        }

        board.RemoveData(Match3Keys.PendingClears);
        board.RemoveData(Match3Keys.PendingSpecials);
        board.RemoveData(Match3Keys.BoardClearWavesKey);
        board.RemoveData(Match3Keys.BoardClearWaveIndex);

        // Ensure all stationary tiles have From == Grid before applying gravity drops.
        SnapAllTilesToGrid(board);

        // Compute downward gravity and top refills on the post-clear grid (with deep-cascade anti-run damping).
        var colorCount = board.GetData<int>(Match3Keys.BoardColorCount);
        var clearCombo = board.GetData<int>(Match3Keys.BoardCombo);
        var gravity = GravityAndShuffle.ComputeGravity(
            grid,
            colorCount,
            max => BoardRng.NextInt(session.SessionBlackboard, max),
            Match3Balance.ShouldDampCascadeRefills(clearCombo));

        foreach (var drop in gravity.Drops)
        {
            var tile = session.FindByName(drop.EntityName);
            if (tile is null || tile.IsPendingKill)
                continue;
            SetTileMove(tile, drop.From, drop.To);
        }

        if (gravity.Refills.Count > 0)
        {
            var augments = BoardStateHelper.GetAugmentStats(board);
            var currentCombo = board.GetData<int>(Match3Keys.BoardCombo);
            var bb = session.SessionBlackboard;
            // I1 subcritical cascade damping: smoothly decay natural special spawns during deep cascades.
            var dampedChance = Match3Balance.ComputeNaturalSpecialChance(augments.NaturalSpecialChance, currentCombo);
            var specialChanceThousandths = (int)MathF.Round(dampedChance * 1000f);
            var newMetas = new SndMetaData[gravity.Refills.Count];
            for (var i = 0; i < gravity.Refills.Count; i++)
            {
                var refill = gravity.Refills[i];
                var special = SpecialKind.None;
                if (specialChanceThousandths > 0 && BoardRng.NextInt(bb, 1000) < specialChanceThousandths)
                {
                    special = BoardRng.NextInt(bb, 3) switch
                    {
                        0 => SpecialKind.LineH,
                        1 => SpecialKind.LineV,
                        _ => SpecialKind.Bomb3x3
                    };
                }

                newMetas[i] = BoardStateHelper.CreateTileMeta(
                    board, ctx, refill.SpawnFrom, refill.To, refill.Color, special);
            }

            // Deferred spawn via ISessionRun.RequestSpawnMany: drains after KillPendingAllSessions!
            session.RequestSpawnMany(newMetas);
        }

        EnterPhase(board, Match3Keys.PhaseFalling, Match3Keys.FallDuration);
    }

    private static void CompleteFallPhase(ISndEntity board, IStrategyContext ctx)
    {
        SnapAllTilesToGrid(board);
        var grid = BoardStateHelper.BuildGrid(board, out var entityMap);
        var bb = board.OwningSession.SessionBlackboard;
        var augments = BoardStateHelper.GetAugmentStats(board);
        var currentCombo = board.GetData<int>(Match3Keys.BoardCombo);
        // I1 subcritical cascade damping: suppress 2x2 auto-bombs once combo reaches fatigue threshold.
        if (!Match3Balance.Allow2x2ForCombo(currentCombo) && augments.Enable2x2Bomb)
            augments.Enable2x2Bomb = false;

        var cascade = MatchResolver.Resolve(grid, nextInt: max => BoardRng.NextInt(bb, max), augments: augments);

        if (cascade.HasMatches)
        {
            var nextCombo = board.GetData<int>(Match3Keys.BoardCombo) + 1;
            // I1: During deep auto-cascades (combo >= 4), matches still clear and detonate existing specials,
            // but stop minting fresh special tiles from random refills so the branching mean stays subcritical.
            var regulated = Match3Balance.AllowCascadeSpecialForging(nextCombo) || cascade.Spawns.Count == 0
                ? cascade
                : cascade with { Spawns = [] };
            BeginClearPhase(board, entityMap, regulated, nextCombo, ctx);
            return;
        }

        // Board settled: check for deadlock.
        if (!GravityAndShuffle.HasAnyValidMove(grid))
        {
            var colorCount = board.GetData<int>(Match3Keys.BoardColorCount);
            var shuffled = GravityAndShuffle.ComputeShuffleColors(
                grid, colorCount, max => BoardRng.NextInt(bb, max));
            var width = board.GetData<int>(Match3Keys.BoardWidth);
            var height = board.GetData<int>(Match3Keys.BoardHeight);

            for (var x = 0; x < width; x++)
                for (var y = 0; y < height; y++)
                    if (entityMap.TryGetValue(new CellPos(x, y), out var tile) &&
                        (!tile.TryGetData<bool>(Match3Keys.TileBloodstone, out var isBloodstone) || !isBloodstone))
                        tile.SetData(Match3Keys.TileColor, shuffled[x, y]);

            board.SetData(Match3Keys.BoardShuffles, board.GetData<int>(Match3Keys.BoardShuffles) + 1);
            Match3Telemetry.MarkMoveDeadlockShuffled();
            ctx.Logger.Log(LogLevel.Info, _logTag, "Deadlock detected; board shuffled.");
            EnterPhase(board, Match3Keys.PhaseShuffling, Match3Keys.ShuffleDuration);
            return;
        }

        EmitMoveSettledTelemetry(board, entityMap);
        board.SetData(Match3Keys.BoardCombo, 0);
        board.SetData(Match3Keys.BoardPerpetualUsed, false);
        board.SetData(Match3Keys.BoardKillForgeUsed, false);
        BoardStateHelper.CleanupTransientTurnKeys(board);
        EnterPhase(board, Match3Keys.PhaseReady, 0f);
    }

    private static void CompleteShufflePhase(ISndEntity board, IStrategyContext ctx)
    {
        _ = BoardStateHelper.BuildGrid(board, out var entityMap);
        EmitMoveSettledTelemetry(board, entityMap);
        board.SetData(Match3Keys.BoardCombo, 0);
        board.SetData(Match3Keys.BoardPerpetualUsed, false);
        board.SetData(Match3Keys.BoardKillForgeUsed, false);
        BoardStateHelper.CleanupTransientTurnKeys(board);
        EnterPhase(board, Match3Keys.PhaseReady, 0f);
        ctx.Logger.Log(LogLevel.Debug, _logTag, "Shuffle animation complete.");
    }

    private static void EmitMoveSettledTelemetry(ISndEntity board, Dictionary<CellPos, ISndEntity> entityMap)
    {
        var locked = 0;
        foreach (var tile in entityMap.Values)
            if (tile.TryGetData<bool>(Match3Keys.TileLocked, out var isLocked) && isLocked)
                locked++;

        Match3Telemetry.FlushMoveSettled(
            board.GetData<int>(Match3Keys.BoardMoves),
            board.GetData<int>(Match3Keys.BoardWidth),
            board.GetData<int>(Match3Keys.BoardColorCount),
            locked);
    }

    internal static void BeginClearPhase(
        ISndEntity board,
        Dictionary<CellPos, ISndEntity> entityMap,
        MatchResolution resolution,
        int combo,
        IStrategyContext ctx)
    {
        SnapAllTilesToGrid(board);
        board.SetData(Match3Keys.BoardCombo, combo);
        var best = board.GetData<int>(Match3Keys.BoardBestCombo);
        if (combo > best)
            board.SetData(Match3Keys.BoardBestCombo, combo);

        board.SetData(Match3Keys.PendingClears, BoardStateHelper.SerializeCells(resolution.ClearedCells));
        board.SetData(Match3Keys.PendingSpecials, BoardStateHelper.SerializeSpawns(resolution.Spawns));

        ImmutableArray<ClearWave> waves = resolution.OrderedWaves.Count > 0
            ? [.. resolution.OrderedWaves]
            : [new ClearWave { Cells = [.. resolution.ClearedCells], Triggers = [], Duration = Match3Keys.ClearDuration, Points = resolution.BasePoints }];
        board.SetData(Match3Keys.BoardClearWavesKey, new ClearWaveList(waves));

        ctx.Logger.Log(LogLevel.Debug, _logTag,
            $"Clearing {resolution.ClearedCells.Count} tiles in {waves.Length} wave(s) (combo x{combo}, base={resolution.BasePoints} pts, specials={resolution.Spawns.Count}).");
        EnterPhase(board, Match3Keys.PhaseClearing, waves[0].Duration);
        ActivateClearWave(board, entityMap, waves, waveIndex: 0);
    }

    private static void TryDispatchActiveWaveScore(ISndEntity board, float timer, float duration, bool force)
    {
        var waves = board.TryGetData(Match3Keys.BoardClearWavesKey, out var waveList) && !waveList.Items.IsDefault
            ? waveList.Items
            : [];
        var waveIdx = board.TryGetData<int>(Match3Keys.BoardClearWaveIndex, out var wIdx) ? wIdx : 0;
        if (waveIdx < 0 || waveIdx >= waves.Length)
            return;

        var wave = waves[waveIdx];
        if (wave.ScoreDispatched)
            return;

        var threshold = duration >= 0.65f ? duration * 0.68f : duration * 0.25f;
        if (!force && timer < threshold)
            return;

        board.SetData(Match3Keys.BoardClearWavesKey, new ClearWaveList(waves.SetItem(waveIdx, wave with { ScoreDispatched = true })));

        var combo = Math.Max(1, board.GetData<int>(Match3Keys.BoardCombo));
        var waveScore = Match3Balance.ComputeLogComboScore(wave.Points, combo);
        _ = BoardStateHelper.BuildGrid(board, out var entityMap);

        var colorCounts = new int[5];
        var sumX = 0f;
        var sumY = 0f;
        var counted = 0;
        var width = Math.Max(1, board.GetData<int>(Match3Keys.BoardWidth));
        var height = Math.Max(1, board.GetData<int>(Match3Keys.BoardHeight));
        foreach (var pos in wave.Cells)
        {
            if (entityMap.TryGetValue(pos, out var tile))
            {
                var c = tile.GetData<int>(Match3Keys.TileColor);
                if (c >= 0 && c < colorCounts.Length)
                    colorCounts[c]++;
                sumX += pos.X;
                sumY += pos.Y;
                counted++;
            }
        }

        var avgNormX = counted > 0 ? ((sumX / counted) / Math.Max(1f, width - 1f)) * 2f - 1f : 0f;
        var avgNormY = counted > 0 ? ((sumY / counted) / Math.Max(1f, height - 1f)) * 2f - 1f : 0f;
        board.SetData(Match3Keys.BoardLastClearCount, Math.Max(1, wave.Cells.Length));
        board.SetData(Match3Keys.BoardLastClearNormX, avgNormX);
        board.SetData(Match3Keys.BoardLastClearNormY, avgNormY);
        board.SetData(Match3Keys.BoardLastClearedColors, string.Join(',', colorCounts));
        board.SetData(Match3Keys.BoardLastDispatchedWaveIndex, waveIdx);
        board.SetData(Match3Keys.BoardScore, board.GetData<int>(Match3Keys.BoardScore) + waveScore);

        Match3Telemetry.RecordMoveWave(wave.Cells.Length, waveScore, combo);
        if (Match3Telemetry.HasListeners)
        {
            var triggers = new List<string>(wave.Triggers.Length);
            foreach (var tr in wave.Triggers)
                triggers.Add(tr.Kind.ToString());
            Match3Telemetry.Emit("board_cascade_wave", new Dictionary<string, object?>
            {
                ["move_idx"] = board.GetData<int>(Match3Keys.BoardMoves),
                ["combo"] = combo,
                ["wave_idx"] = waveIdx,
                ["wave_cells"] = wave.Cells.Length,
                ["wave_points"] = wave.Points,
                ["score_delta"] = waveScore,
                ["color_counts"] = colorCounts,
                ["triggers"] = triggers
            });
        }
    }

    private static void ActivateClearWave(
        ISndEntity board,
        Dictionary<CellPos, ISndEntity> entityMap,
        ImmutableArray<ClearWave> waves,
        int waveIndex)
    {
        var wave = waves[waveIndex];
        foreach (var pos in wave.Cells)
        {
            if (entityMap.TryGetValue(pos, out var tile))
            {
                tile.SetData(Match3Keys.TileCleared, false);
                tile.SetData(Match3Keys.TileClearing, true);
            }
        }

        board.SetData(Match3Keys.BoardClearWaveIndex, waveIndex);
        board.SetData(Match3Keys.BoardPhaseTimer, 0f);
        board.SetData(Match3Keys.BoardPhaseDuration, wave.Duration);
        board.SetData(Match3Keys.BoardClearWaveSeq, (board.TryGetData<int>(Match3Keys.BoardClearWaveSeq, out var seq) ? seq : 0) + 1);
    }

    private static void SetTileMove(ISndEntity tile, CellPos from, CellPos to)
    {
        tile.SetData(Match3Keys.TileFromX, from.X);
        tile.SetData(Match3Keys.TileFromY, from.Y);
        tile.SetData(Match3Keys.TileGridX, to.X);
        tile.SetData(Match3Keys.TileGridY, to.Y);
        tile.SetData(Match3Keys.TileSelected, false);
    }

    private static void SnapAllTilesToGrid(ISndEntity board)
    {
        foreach (var entity in board.OwningSession.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            if (!entity.TryGetData<string>(Match3Keys.TileKind, out var kind)
                || !string.Equals(kind, "tile", StringComparison.Ordinal))
                continue;

            entity.SetData(Match3Keys.TileFromX, entity.GetData<int>(Match3Keys.TileGridX));
            entity.SetData(Match3Keys.TileFromY, entity.GetData<int>(Match3Keys.TileGridY));
        }
    }

    private static void EnterPhase(ISndEntity board, string phase, float duration)
    {
        board.SetData(Match3Keys.BoardPhase, phase);
        board.SetData(Match3Keys.BoardPhaseTimer, 0f);
        board.SetData(Match3Keys.BoardPhaseDuration, duration);
        BoardStateHelper.TransitionFlow(board, phase);
    }

    private static void EnsureBoardDefaults(ISndEntity entity)
    {
        if (!entity.ContainsData(Match3Keys.BoardWidth)) entity.SetData(Match3Keys.BoardWidth, Match3Keys.DefaultWidth);
        if (!entity.ContainsData(Match3Keys.BoardHeight)) entity.SetData(Match3Keys.BoardHeight, Match3Keys.DefaultHeight);
        if (!entity.ContainsData(Match3Keys.BoardColorCount)) entity.SetData(Match3Keys.BoardColorCount, Match3Keys.DefaultColorCount);
        if (!entity.ContainsData(Match3Keys.BoardCellSize)) entity.SetData(Match3Keys.BoardCellSize, Match3Keys.DefaultCellSize);
        if (!entity.ContainsData(Match3Keys.BoardSeed)) entity.SetData(Match3Keys.BoardSeed, Match3Keys.DefaultSeed);
        if (!entity.ContainsData(Match3Keys.BoardInitialized)) entity.SetData(Match3Keys.BoardInitialized, false);
        if (!entity.ContainsData(Match3Keys.BoardPhase)) entity.SetData(Match3Keys.BoardPhase, Match3Keys.PhaseReady);
        if (!entity.ContainsData(Match3Keys.BoardPhaseTimer)) entity.SetData(Match3Keys.BoardPhaseTimer, 0f);
        if (!entity.ContainsData(Match3Keys.BoardPhaseDuration)) entity.SetData(Match3Keys.BoardPhaseDuration, 0f);
        if (!entity.ContainsData(Match3Keys.BoardScore)) entity.SetData(Match3Keys.BoardScore, 0);
        if (!entity.ContainsData(Match3Keys.BoardMoves)) entity.SetData(Match3Keys.BoardMoves, 0);
        if (!entity.ContainsData(Match3Keys.BoardCombo)) entity.SetData(Match3Keys.BoardCombo, 0);
        if (!entity.ContainsData(Match3Keys.BoardBestCombo)) entity.SetData(Match3Keys.BoardBestCombo, 0);
        if (!entity.ContainsData(Match3Keys.BoardNextTileId)) entity.SetData(Match3Keys.BoardNextTileId, 1);
        if (!entity.ContainsData(Match3Keys.BoardShuffles)) entity.SetData(Match3Keys.BoardShuffles, 0);
        if (!entity.ContainsData(Match3Keys.BoardLastClearCount)) entity.SetData(Match3Keys.BoardLastClearCount, 0);
    }

    private static void EnsureActiveServices(ISndEntity entity)
    {
        if (!entity.HasActiveStrategy(Match3Keys.BoardTrySwapActive))
            entity.AddActiveStrategy(Match3Keys.BoardTrySwapActive);
        if (!entity.HasActiveStrategy(Match3Keys.BoardSpawnSpecialActive))
            entity.AddActiveStrategy(Match3Keys.BoardSpawnSpecialActive);
        if (!entity.HasActiveStrategy(Match3Keys.BoardResetActive))
            entity.AddActiveStrategy(Match3Keys.BoardResetActive);
        if (!entity.HasActiveStrategy(Match3Keys.BoardDumpActive))
            entity.AddActiveStrategy(Match3Keys.BoardDumpActive);
        if (!entity.HasActiveStrategy(Match3Keys.BoardApplySkillActive))
            entity.AddActiveStrategy(Match3Keys.BoardApplySkillActive);
        if (!entity.HasActiveStrategy(Match3Keys.BoardApplyConfigActive))
            entity.AddActiveStrategy(Match3Keys.BoardApplyConfigActive);
    }

    private static void TryTriggerColorBombFactory(
        ISndEntity board,
        Dictionary<CellPos, ISndEntity> entityMap,
        MatchResolution resolution,
        AugmentBuildStats augments)
    {
        if (augments.ColorBombEveryNMoves <= 0)
            return;

        var battle = board.OwningSession.FindByName(Match3Keys.BattleEntityName);
        if (battle is null)
            return;

        var counter = (battle.TryGetData<int>(Match3Keys.AugmentsMovesSinceColorBomb, out var prevCounter) ? prevCounter : 0) + 1;
        if (counter < augments.ColorBombEveryNMoves)
        {
            battle.SetData(Match3Keys.AugmentsMovesSinceColorBomb, counter);
            return;
        }

        battle.SetData(Match3Keys.AugmentsMovesSinceColorBomb, 0);
        var cleared = new HashSet<CellPos>(resolution.ClearedCells);
        foreach (var (pos, tile) in entityMap)
        {
            if (cleared.Contains(pos))
                continue;
            if ((SpecialKind)tile.GetData<int>(Match3Keys.TileSpecial) != SpecialKind.None)
                continue;

            tile.SetData(Match3Keys.TileColor, -1);
            tile.SetData(Match3Keys.TileSpecial, (int)SpecialKind.ColorBomb);
            BoardStateHelper.SyncSpecialStrategy(tile, SpecialKind.ColorBomb);
            BoardStateHelper.EmitGemEvent(board, pos.X, pos.Y, "forge_augment", -1);
            break;
        }
    }
}
