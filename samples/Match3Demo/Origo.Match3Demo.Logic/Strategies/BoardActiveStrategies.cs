using System;
using System.Globalization;
using System.Text;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>JSON request payload for <see cref="BoardTrySwapActiveStrategy" />.</summary>
public sealed record SwapRequest(int Ax, int Ay, int Bx, int By);

/// <summary>JSON request payload for <see cref="BoardSpawnSpecialActiveStrategy" />.</summary>
public sealed record SpawnSpecialRequest(int X, int Y, string Kind);

/// <summary>JSON request payload for <see cref="BoardResetActiveStrategy" />.</summary>
public sealed record ResetRequest(string? Seed);

/// <summary>
///     Active service strategy on the board entity for initiating an adjacent tile swap.
///     Used uniformly by 3D mouse/drag input, console commands, and automated tests.
/// </summary>
[StrategyIndex(Match3Keys.BoardTrySwapActive)]
public sealed class BoardTrySwapActiveStrategy : ActiveStrategyJsonBase<SwapRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, SwapRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);
        var battle = entity.OwningSession.FindByName(Match3Keys.BattleEntityName);
        if (battle is not null && battle.TryGetData<bool>(Match3Keys.BattleGameOver).value)
            return ActiveStrategyResults.Err("Game is over. Start a new game or load a save.");

        var phase = entity.GetData<string>(Match3Keys.BoardPhase);
        if (!string.Equals(phase, Match3Keys.PhaseReady, StringComparison.Ordinal))
            return ActiveStrategyResults.Err($"Board is busy in phase '{phase}'.");

        var posA = new CellPos(input.Ax, input.Ay);
        var posB = new CellPos(input.Bx, input.By);
        if (!posA.IsAdjacentTo(posB))
            return ActiveStrategyResults.Err("Cells must be orthogonally adjacent.");

        _ = BoardStateHelper.BuildGrid(entity, out var entityMap);
        if (!entityMap.TryGetValue(posA, out var tileA) || !entityMap.TryGetValue(posB, out var tileB))
            return ActiveStrategyResults.Err("One or both cells are empty or out of bounds.");

        // Commit swapped grid coordinates and animate from old -> new positions.
        tileA.SetData(Match3Keys.TileFromX, posA.X);
        tileA.SetData(Match3Keys.TileFromY, posA.Y);
        tileA.SetData(Match3Keys.TileGridX, posB.X);
        tileA.SetData(Match3Keys.TileGridY, posB.Y);
        tileA.SetData(Match3Keys.TileSelected, false);

        tileB.SetData(Match3Keys.TileFromX, posB.X);
        tileB.SetData(Match3Keys.TileFromY, posB.Y);
        tileB.SetData(Match3Keys.TileGridX, posA.X);
        tileB.SetData(Match3Keys.TileGridY, posA.Y);
        tileB.SetData(Match3Keys.TileSelected, false);

        entity.SetData(Match3Keys.SwapAx, posA.X);
        entity.SetData(Match3Keys.SwapAy, posA.Y);
        entity.SetData(Match3Keys.SwapBx, posB.X);
        entity.SetData(Match3Keys.SwapBy, posB.Y);
        entity.SetData(Match3Keys.SwapEntityA, tileA.Name);
        entity.SetData(Match3Keys.SwapEntityB, tileB.Name);
        entity.SetData(Match3Keys.BoardPhase, Match3Keys.PhaseSwapping);
        entity.SetData(Match3Keys.BoardPhaseTimer, 0f);
        entity.SetData(Match3Keys.BoardPhaseDuration, Match3Keys.SwapDuration);
        BoardStateHelper.TransitionFlow(entity, Match3Keys.PhaseSwapping);

        ctx.Logger.Log(LogLevel.Debug, "Match3Swap",
            $"Swap started ({posA.X},{posA.Y}) <-> ({posB.X},{posB.Y}).");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>
///     Active service strategy to convert any board cell into a special tile
///     (for console commands, testing, and interactive demoing).
/// </summary>
[StrategyIndex(Match3Keys.BoardSpawnSpecialActive)]
public sealed class BoardSpawnSpecialActiveStrategy : ActiveStrategyJsonBase<SpawnSpecialRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, SpawnSpecialRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);
        var kind = input.Kind?.ToLowerInvariant() switch
        {
            "none" => SpecialKind.None,
            "line_h" => SpecialKind.LineH,
            "line_v" => SpecialKind.LineV,
            "bomb" or "bomb_3x3" => SpecialKind.Bomb3x3,
            "color" or "color_bomb" => SpecialKind.ColorBomb,
            _ => (SpecialKind?)null
        };
        if (kind is null)
            return ActiveStrategyResults.Err($"Unknown special kind '{input.Kind}'.");

        _ = BoardStateHelper.BuildGrid(entity, out var entityMap);
        var pos = new CellPos(input.X, input.Y);
        if (!entityMap.TryGetValue(pos, out var tile))
            return ActiveStrategyResults.Err($"No tile at ({input.X},{input.Y}).");

        tile.SetData(Match3Keys.TileSpecial, (int)kind.Value);
        if (kind.Value == SpecialKind.ColorBomb)
            tile.SetData(Match3Keys.TileColor, -1);
        else if (tile.GetData<int>(Match3Keys.TileColor) < 0)
            tile.SetData(Match3Keys.TileColor, 0);

        BoardStateHelper.SyncSpecialStrategy(tile, kind.Value);
        ctx.Logger.Log(LogLevel.Info, "Match3Special",
            $"Set ({input.X},{input.Y}) to special '{kind.Value}'.");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>Active service strategy that resets the board with a new seed.</summary>
[StrategyIndex(Match3Keys.BoardResetActive)]
public sealed class BoardResetActiveStrategy : ActiveStrategyJsonBase<ResetRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, ResetRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);
        var session = entity.OwningSession;
        foreach (var existing in session.GetEntities())
        {
            if (existing.IsPendingKill)
                continue;
            var (isTile, kind) = existing.TryGetData<string>(Match3Keys.TileKind);
            if (isTile && string.Equals(kind, "tile", StringComparison.Ordinal))
                session.RequestKillEntity(existing.Name);
        }

        var seed = string.IsNullOrWhiteSpace(input.Seed)
            ? $"match3-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : input.Seed.Trim();
        entity.SetData(Match3Keys.BoardSeed, seed);

        var width = entity.GetData<int>(Match3Keys.BoardWidth);
        var height = entity.GetData<int>(Match3Keys.BoardHeight);
        var colorCount = entity.GetData<int>(Match3Keys.BoardColorCount);

        BoardRng.InitSeed(session.SessionBlackboard, seed);
        var colors = GravityAndShuffle.GenerateInitialColors(
            width, height, colorCount, max => BoardRng.NextInt(session.SessionBlackboard, max));

        var metas = new Origo.Core.Snd.Metadata.SndMetaData[width * height];
        var idx = 0;
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var pos = new CellPos(x, y);
                metas[idx++] = BoardStateHelper.CreateTileMeta(entity, ctx, pos, pos, colors[x, y]);
            }
        }

        session.RequestSpawnMany(metas);
        entity.SetData(Match3Keys.BoardPhase, Match3Keys.PhaseReady);
        entity.SetData(Match3Keys.BoardPhaseTimer, 0f);
        entity.SetData(Match3Keys.BoardPhaseDuration, 0f);
        entity.SetData(Match3Keys.BoardScore, 0);
        entity.SetData(Match3Keys.BoardMoves, 0);
        entity.SetData(Match3Keys.BoardCombo, 0);
        entity.SetData(Match3Keys.BoardBestCombo, 0);
        entity.SetData(Match3Keys.BoardShuffles, 0);
        entity.SetData(Match3Keys.BoardLastClearCount, 0);
        BoardStateHelper.CleanupTransientTurnKeys(entity);
        BoardStateHelper.TransitionFlow(entity, Match3Keys.PhaseReady);

        var battle = session.FindByName(Match3Keys.BattleEntityName);
        if (battle is not null && battle.HasActiveStrategy(Match3Keys.BattleResetActive))
            battle.InvokeStrategy(Match3Keys.BattleResetActive);

        ctx.Logger.Log(LogLevel.Info, "Match3Reset", $"Board reset with seed '{seed}'.");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>Active service strategy that formats an ASCII dump of the current board for console inspection.</summary>
[StrategyIndex(Match3Keys.BoardDumpActive)]
public sealed class BoardDumpActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var grid = BoardStateHelper.BuildGrid(entity, out _);
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Phase={entity.GetData<string>(Match3Keys.BoardPhase)} Score={entity.GetData<int>(Match3Keys.BoardScore)} Moves={entity.GetData<int>(Match3Keys.BoardMoves)} Combo={entity.GetData<int>(Match3Keys.BoardCombo)}");
        for (var y = height - 1; y >= 0; y--)
        {
            sb.Append(CultureInfo.InvariantCulture, $"y={y} | ");
            for (var x = 0; x < width; x++)
            {
                if (grid[x, y] is not { } tile)
                {
                    sb.Append(".. ");
                    continue;
                }

                var colorChar = tile.Color < 0 ? '*' : (char)('0' + tile.Color);
                var specChar = tile.Special switch
                {
                    SpecialKind.LineH => 'H',
                    SpecialKind.LineV => 'V',
                    SpecialKind.Bomb3x3 => 'B',
                    SpecialKind.ColorBomb => 'C',
                    _ => '.'
                };
                sb.Append(colorChar).Append(specChar).Append(' ');
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }
}
