using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>Shared board/tile state helpers for Match-3 SND strategies.</summary>
public static class BoardStateHelper
{
    /// <summary>Builds a snapshot grid of all live, non-pending-kill tiles in the session.</summary>
    public static TileCell?[,] BuildGrid(ISndEntity board, out Dictionary<CellPos, ISndEntity> entityMap)
    {
        ArgumentNullException.ThrowIfNull(board);
        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var grid = new TileCell?[width, height];
        entityMap = new Dictionary<CellPos, ISndEntity>(width * height);

        foreach (var entity in board.OwningSession.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            var (isTile, kind) = entity.TryGetData<string>(Match3Keys.TileKind);
            if (!isTile || !string.Equals(kind, "tile", StringComparison.Ordinal))
                continue;

            var x = entity.GetData<int>(Match3Keys.TileGridX);
            var y = entity.GetData<int>(Match3Keys.TileGridY);
            if (x < 0 || x >= width || y < 0 || y >= height)
                continue;

            var color = entity.GetData<int>(Match3Keys.TileColor);
            var special = (SpecialKind)entity.GetData<int>(Match3Keys.TileSpecial);
            var pos = new CellPos(x, y);
            grid[x, y] = new TileCell(entity.Name, color, special);
            entityMap[pos] = entity;
        }

        return grid;
    }

    /// <summary>Creates a tile's <see cref="SndMetaData" /> by cloning <c>tile_base</c> (or building fresh if absent).</summary>
    public static SndMetaData CreateTileMeta(
        ISndEntity board,
        IStrategyContext ctx,
        CellPos from,
        CellPos to,
        int color,
        SpecialKind special = SpecialKind.None)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(ctx);
        var serial = board.GetData<int>(Match3Keys.BoardNextTileId);
        board.SetData(Match3Keys.BoardNextTileId, serial + 1);
        var name = $"{Match3Keys.TileNamePrefix}{serial:D6}";

        SndMetaData baseMeta;
        try
        {
            baseMeta = ctx.Content.CloneTemplate(Match3Keys.TileTemplateKey, name);
        }
        catch (InvalidOperationException)
        {
            // Headless pure-Core tests without a template map fall back to a minimal builder.
            baseMeta = new SndMetaFluentBuilder(name).Build();
        }

        var builder = SndMetaFluentBuilder.From(baseMeta)
            .SetString(Match3Keys.TileKind, "tile")
            .SetInt(Match3Keys.TileGridX, to.X)
            .SetInt(Match3Keys.TileGridY, to.Y)
            .SetInt(Match3Keys.TileFromX, from.X)
            .SetInt(Match3Keys.TileFromY, from.Y)
            .SetInt(Match3Keys.TileColor, color)
            .SetInt(Match3Keys.TileSpecial, (int)special)
            .SetBool(Match3Keys.TileSelected, false)
            .SetBool(Match3Keys.TileClearing, false)
            .SetBool(Match3Keys.TileCleared, false)
            .SetBool(Match3Keys.TileLocked, false)
            .SetInt(Match3Keys.TileLockLayers, 0)
            .SetBool(Match3Keys.TileBloodstone, false);

        var specialStrategy = Match3Keys.SpecialStrategyFor(special);
        if (specialStrategy is not null)
            builder.AddLifecycleStrategy(specialStrategy);

        return builder.Build();
    }

    /// <summary>Synchronizes special-tile marker strategies on <paramref name="tile" /> using <c>HasStrategy</c>.</summary>
    public static void SyncSpecialStrategy(ISndEntity tile, SpecialKind targetKind)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var targetIndex = Match3Keys.SpecialStrategyFor(targetKind);
        ReadOnlySpan<string> allSpecials =
        [
            Match3Keys.SpecialLineHStrategy,
            Match3Keys.SpecialLineVStrategy,
            Match3Keys.SpecialBombStrategy,
            Match3Keys.SpecialColorBombStrategy
        ];

        foreach (var index in allSpecials)
        {
            var shouldHave = string.Equals(index, targetIndex, StringComparison.Ordinal);
            var currentlyHas = tile.HasStrategy(index);
            if (shouldHave && !currentlyHas)
                tile.AddStrategy(index);
            else if (!shouldHave && currentlyHas)
                tile.RemoveStrategy(index);
        }
    }

    /// <summary>Ensures the session-level flow state machine exists and transitions its top state cleanly.</summary>
    public static void TransitionFlow(ISndEntity board, string targetState)
    {
        ArgumentNullException.ThrowIfNull(board);
        var container = board.OwningSession.GetSessionStateMachines();
        var sm = container.CreateOrGet(
            Match3Keys.FlowMachineKey,
            Match3Keys.FlowPushStrategy,
            Match3Keys.FlowPopStrategy);

        var (found, top) = sm.Peek();
        if (!found)
        {
            sm.Push(Match3Keys.PhaseReady);
            top = Match3Keys.PhaseReady;
        }

        if (string.Equals(top, targetState, StringComparison.Ordinal))
            return;

        if (string.Equals(targetState, Match3Keys.PhaseReady, StringComparison.Ordinal))
        {
            while (sm.Peek() is (true, var current) && !string.Equals(current, Match3Keys.PhaseReady, StringComparison.Ordinal))
                sm.TryPopRuntime(out _);
            return;
        }

        // Replace any non-ready transient top state so the stack stays [ready, <active_phase>].
        if (!string.Equals(top, Match3Keys.PhaseReady, StringComparison.Ordinal))
            sm.TryPopRuntime(out _);
        sm.Push(targetState);
    }

    /// <summary>Removes transient per-turn data keys from the board entity.</summary>
    public static void CleanupTransientTurnKeys(ISndEntity board)
    {
        ArgumentNullException.ThrowIfNull(board);
        board.RemoveData(Match3Keys.SwapAx);
        board.RemoveData(Match3Keys.SwapAy);
        board.RemoveData(Match3Keys.SwapBx);
        board.RemoveData(Match3Keys.SwapBy);
        board.RemoveData(Match3Keys.SwapEntityA);
        board.RemoveData(Match3Keys.SwapEntityB);
        board.RemoveData(Match3Keys.PendingClears);
        board.RemoveData(Match3Keys.PendingSpecials);
        board.RemoveData(Match3Keys.BoardClearWavesJson);
        board.RemoveData(Match3Keys.BoardClearWaveIndex);
    }

    /// <summary>Serializes a list of cleared cells as a compact string for TypedData persistence.</summary>
    public static string SerializeCells(IReadOnlyList<CellPos> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count == 0)
            return string.Empty;
        var sb = new StringBuilder(cells.Count * 5);
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0) sb.Append(';');
            sb.Append(cells[i].X).Append(',').Append(cells[i].Y);
        }

        return sb.ToString();
    }

    /// <summary>Parses a serialized cleared-cell list from TypedData.</summary>
    public static List<CellPos> ParseCells(string text)
    {
        var result = new List<CellPos>();
        if (string.IsNullOrWhiteSpace(text))
            return result;

        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var coords = part.Split(',');
            if (coords.Length == 2 &&
                int.TryParse(coords[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) &&
                int.TryParse(coords[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
                result.Add(new CellPos(x, y));
        }

        return result;
    }

    /// <summary>Serializes pending special spawns as a compact string for TypedData persistence.</summary>
    public static string SerializeSpawns(IReadOnlyList<SpecialSpawn> spawns)
    {
        ArgumentNullException.ThrowIfNull(spawns);
        if (spawns.Count == 0)
            return string.Empty;
        var sb = new StringBuilder(spawns.Count * 10);
        for (var i = 0; i < spawns.Count; i++)
        {
            if (i > 0) sb.Append(';');
            sb.Append(spawns[i].Position.X).Append(',')
                .Append(spawns[i].Position.Y).Append(',')
                .Append(spawns[i].Color).Append(',')
                .Append((int)spawns[i].Kind);
        }

        return sb.ToString();
    }

    /// <summary>Parses serialized pending special spawns from TypedData.</summary>
    public static List<SpecialSpawn> ParseSpawns(string text)
    {
        var result = new List<SpecialSpawn>();
        if (string.IsNullOrWhiteSpace(text))
            return result;

        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = part.Split(',');
            if (parts.Length == 4 &&
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) &&
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) &&
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var color) &&
                int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kind))
                result.Add(new SpecialSpawn(new CellPos(x, y), color, (SpecialKind)kind));
        }

        return result;
    }

    /// <summary>Appends a typed gem visual/audio event to the board entity for the presentation layer.</summary>
    public static void EmitGemEvent(ISndEntity board, int x, int y, string kind, int color = -1)
    {
        ArgumentNullException.ThrowIfNull(board);
        var list = DeserializeGemEvents(board.TryGetData<string>(Match3Keys.BoardGemEventsJson).value);
        // Cap queue to latest 16 events so stale unconsumed events in headless runs never grow unbounded.
        if (list.Count >= 16)
            list.RemoveRange(0, list.Count - 15);
        list.Add(new BoardGemEvent { X = x, Y = y, Kind = kind, Color = color });
        board.SetData(Match3Keys.BoardGemEventsJson, System.Text.Json.JsonSerializer.Serialize(list));
        board.SetData(Match3Keys.BoardGemEventSeq, board.TryGetData<int>(Match3Keys.BoardGemEventSeq).value + 1);
    }

    /// <summary>Deserializes pending gem transform/forge/curse events from the board entity.</summary>
    public static List<BoardGemEvent> DeserializeGemEvents(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : (System.Text.Json.JsonSerializer.Deserialize<List<BoardGemEvent>>(json) ?? []);

    /// <summary>Evaluates the current <see cref="AugmentBuildStats" /> from the session's <c>battle</c> entity.</summary>
    public static AugmentBuildStats GetAugmentStats(ISndEntity anyEntity)
    {
        ArgumentNullException.ThrowIfNull(anyEntity);
        var battle = anyEntity.OwningSession.FindByName(Match3Keys.BattleEntityName);
        if (battle is null)
            return new AugmentBuildStats();

        var owned = AugmentCatalog.DeserializeStringList(battle.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value);
        return AugmentCatalog.EvaluateStats(owned);
    }

    /// <summary>Returns true when a Hextech augment draft modal or Black Market Shop is currently open.</summary>
    public static bool IsDraftPending(ISndEntity anyEntity)
    {
        ArgumentNullException.ThrowIfNull(anyEntity);
        var battle = anyEntity.OwningSession.FindByName(Match3Keys.BattleEntityName);
        if (battle is null)
            return false;

        if (battle.TryGetData<bool>(Match3Keys.BattleShopOpen).value)
            return true;

        var pending = AugmentCatalog.DeserializeStringList(battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value);
        return pending.Count > 0;
    }

    /// <summary>Returns true when the post-stage Black Market Shop overlay is currently open.</summary>
    public static bool IsShopOpen(ISndEntity anyEntity)
    {
        ArgumentNullException.ThrowIfNull(anyEntity);
        var battle = anyEntity.OwningSession.FindByName(Match3Keys.BattleEntityName);
        return battle is not null && battle.TryGetData<bool>(Match3Keys.BattleShopOpen).value;
    }

    /// <summary>Returns true when the player has explicitly paused the active battle.</summary>
    public static bool IsBattlePaused(ISndEntity anyEntity)
    {
        ArgumentNullException.ThrowIfNull(anyEntity);
        var battle = anyEntity.OwningSession.FindByName(Match3Keys.BattleEntityName);
        return battle is not null && battle.TryGetData<bool>(Match3Keys.BattlePaused).value;
    }

    /// <summary>
    ///     Returns true when the Match-3 board is actively playable (not in Main Menu,
    ///     Shop, Augment Draft, Pause, Game Over, or Victory).
    /// </summary>
    public static bool IsActiveCombatPlayable(ISndEntity anyEntity)
    {
        ArgumentNullException.ThrowIfNull(anyEntity);
        var battle = anyEntity.OwningSession.FindByName(Match3Keys.BattleEntityName);
        if (battle is null)
            return true;

        return battle.TryGetData<bool>(Match3Keys.BattleStarted).value
            && !battle.TryGetData<bool>(Match3Keys.BattlePaused).value
            && !battle.TryGetData<bool>(Match3Keys.BattleGameOver).value
            && !battle.TryGetData<bool>(Match3Keys.BattleVictory).value
            && !IsDraftPending(battle);
    }
}
