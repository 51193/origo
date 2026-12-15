using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Origo.Match3Demo.Logic;

/// <summary>A special tile to be spawned at <paramref name="Position" /> after a multi-match clears.</summary>
public readonly record struct SpecialSpawn(CellPos Position, int Color, SpecialKind Kind);

/// <summary>One special-tile detonation inside a synchronized clear wave.</summary>
public sealed class ClearWaveTrigger
{
    public int X { get; set; }
    public int Y { get; set; }
    public SpecialKind Kind { get; set; }
    public int TargetColor { get; set; } = -1;
    public List<CellPos> TargetCells { get; set; } = [];
}

/// <summary>One authoritative step in a sequential chain-reaction clear queue.</summary>
public sealed class ClearWave
{
    public List<CellPos> Cells { get; set; } = [];
    public List<ClearWaveTrigger> Triggers { get; set; } = [];
    public float Duration { get; set; } = Match3Keys.ClearDuration;
    public int Points { get; set; }
    public bool ScoreDispatched { get; set; }
}

/// <summary>Result of evaluating a board state or a player swap.</summary>
public sealed record MatchResolution(
    IReadOnlyList<CellPos> ClearedCells,
    IReadOnlyList<SpecialSpawn> Spawns,
    int BasePoints,
    IReadOnlyList<ClearWave>? Waves = null)
{
    /// <summary>Whether any clear or special combo occurred.</summary>
    public bool HasMatches => ClearedCells.Count > 0;

    /// <summary>Ordered sequential clear waves (BFS-layered special chain reactions).</summary>
    public IReadOnlyList<ClearWave> OrderedWaves => Waves ?? [];

    /// <summary>Empty resolution representing no matches.</summary>
    public static MatchResolution Empty { get; } = new([], [], 0, []);
}

/// <summary>
///     Pure Match-3 rule engine: detects 3/4/5/L/T matches, creates special tiles,
///     handles all special+special direct swap combinations, and resolves recursive
///     special-tile chain reactions.
/// </summary>
public static class MatchResolver
{
    public const float NormalWaveDuration = 0.30f;
    public const float SpecialWaveDuration = 0.44f;
    public const float ColorBombWaveDuration = 0.72f;

    private static readonly JsonSerializerOptions _waveJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Serializes sequential clear waves for Origo SND persistence.</summary>
    public static string SerializeWaves(IReadOnlyList<ClearWave> waves) =>
        JsonSerializer.Serialize(waves, _waveJsonOptions);

    /// <summary>Deserializes sequential clear waves from Origo SND data.</summary>
    public static List<ClearWave> DeserializeWaves(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : (JsonSerializer.Deserialize<List<ClearWave>>(json, _waveJsonOptions) ?? []);

    /// <summary>
    ///     Evaluates the board for matches or direct special-tile swap combos.
    ///     When <paramref name="swapA" /> and <paramref name="swapB" /> are supplied,
    ///     the grid must already reflect their swapped positions.
    /// </summary>
    public static MatchResolution Resolve(
        TileCell?[,] grid,
        CellPos? swapA = null,
        CellPos? swapB = null,
        Func<int, int>? nextInt = null,
        AugmentBuildStats? augments = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);

        var clearSet = new HashSet<CellPos>();
        var spawns = new List<SpecialSpawn>();
        var spawnPositions = new HashSet<CellPos>();
        var bonusPoints = 0;

        // 1. Check direct special-tile swap combinations first.
        if (swapA is { } a && swapB is { } b &&
            InBounds(a, width, height) && InBounds(b, width, height) &&
            grid[a.X, a.Y] is { } tileA && grid[b.X, b.Y] is { } tileB)
        {
            var preTriggered = new HashSet<CellPos>();
            var initialTriggers = new List<ClearWaveTrigger>();
            if (TryResolveDirectSpecialSwap(grid, a, tileA, b, tileB, clearSet, preTriggered, initialTriggers, augments, out var comboBonus))
            {
                bonusPoints += comboBonus;
                var waves = BuildSequentialWaves(grid, clearSet, preTriggered, initialTriggers, nextInt, augments);
                var cleared = SortedCells(clearSet);
                var totalPoints = cleared.Count * 15 + bonusPoints;
                DistributeWavePoints(waves, totalPoints);
                return new MatchResolution(cleared, spawns, totalPoints, waves);
            }
        }

        // 2. Find all horizontal and vertical runs of length >= 3.
        var runs = FindRuns(grid);
        var groups = runs.Count > 0 ? MergeRuns(runs) : [];

        foreach (var group in groups)
        {
            foreach (var cell in group.Cells)
                clearSet.Add(cell);

            var special = ClassifyGroup(group);
            if (special != SpecialKind.None)
            {
                var spawnPos = ChooseSpawnPosition(group, swapA, swapB);
                var spawnColor = special == SpecialKind.ColorBomb ? -1 : group.Color;
                spawns.Add(new SpecialSpawn(spawnPos, spawnColor, special));
                spawnPositions.Add(spawnPos);
                bonusPoints += special switch
                {
                    SpecialKind.LineH or SpecialKind.LineV => 40,
                    SpecialKind.Bomb3x3 => 60,
                    SpecialKind.ColorBomb => 100,
                    _ => 0
                };
            }
        }

        // 2b. Optional augment: 2x2 same-color squares also forge a 3x3 Bomb!
        if (augments?.Enable2x2Bomb == true)
            Find2x2Squares(grid, clearSet, spawns, spawnPositions, swapA, swapB, ref bonusPoints);

        if (clearSet.Count == 0)
            return MatchResolution.Empty;

        // 4. Build sequential BFS waves: special tiles clear IMMEDIATELY in the wave that hits them,
        //    and their chain effects detonate from their coordinates on the very next wave!
        var matchWaves = BuildSequentialWaves(grid, clearSet, [], [], nextInt, augments);

        var finalCleared = SortedCells(clearSet);
        var finalPoints = finalCleared.Count * 10 + bonusPoints;
        DistributeWavePoints(matchWaves, finalPoints);
        return new MatchResolution(finalCleared, spawns, finalPoints, matchWaves);
    }

    /// <summary>
    ///     Resolves a board-targeted active skill (e.g. Pinpoint Blast or Orbital Cross)
    ///     at <paramref name="target" />, triggering any special-tile chain reactions caught inside.
    /// </summary>
    public static MatchResolution ResolveTargetedSkill(
        TileCell?[,] grid,
        CellPos target,
        string skillId,
        AugmentBuildStats? augments = null,
        Func<int, int>? nextInt = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        if (!InBounds(target, width, height))
            return MatchResolution.Empty;

        var clearSet = new HashSet<CellPos>();
        var initialTriggers = new List<ClearWaveTrigger>();
        var bonus = 0;
        switch (skillId)
        {
            case "active_pinpoint_bomb":
                AddArea(grid, target, radius: augments?.BombRadius ?? 1, clearSet);
                initialTriggers.Add(new ClearWaveTrigger { X = target.X, Y = target.Y, Kind = SpecialKind.Bomb3x3 });
                bonus = 120;
                break;
            case "active_cross_laser":
                AddRow(grid, target.Y, clearSet);
                AddCol(grid, target.X, clearSet);
                initialTriggers.Add(new ClearWaveTrigger { X = target.X, Y = target.Y, Kind = SpecialKind.LineH });
                initialTriggers.Add(new ClearWaveTrigger { X = target.X, Y = target.Y, Kind = SpecialKind.LineV });
                bonus = 180;
                break;
            default:
                return MatchResolution.Empty;
        }

        if (clearSet.Count == 0)
            return MatchResolution.Empty;

        var waves = BuildSequentialWaves(grid, clearSet, [], initialTriggers, nextInt, augments);
        var finalCleared = SortedCells(clearSet);
        var skillPoints = finalCleared.Count * 14 + bonus;
        DistributeWavePoints(waves, skillPoints);
        return new MatchResolution(finalCleared, [], skillPoints, waves);
    }

    private static void Find2x2Squares(
        TileCell?[,] grid,
        HashSet<CellPos> clearSet,
        List<SpecialSpawn> spawns,
        HashSet<CellPos> spawnPositions,
        CellPos? swapA,
        CellPos? swapB,
        ref int bonusPoints)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        for (var x = 0; x < width - 1; x++)
        {
            for (var y = 0; y < height - 1; y++)
            {
                if (grid[x, y] is not { } c00 || c00.Color < 0)
                    continue;
                if (grid[x + 1, y] is not { } c10 || c10.Color != c00.Color)
                    continue;
                if (grid[x, y + 1] is not { } c01 || c01.Color != c00.Color)
                    continue;
                if (grid[x + 1, y + 1] is not { } c11 || c11.Color != c00.Color)
                    continue;

                CellPos[] square = [new(x, y), new(x + 1, y), new(x, y + 1), new(x + 1, y + 1)];
                var alreadyClaimed = false;
                foreach (var p in square)
                {
                    clearSet.Add(p);
                    if (spawnPositions.Contains(p))
                        alreadyClaimed = true;
                }

                if (!alreadyClaimed)
                {
                    var spawnPos = square[0];
                    if (swapB is { } sb && Array.IndexOf(square, sb) >= 0)
                        spawnPos = sb;
                    else if (swapA is { } sa && Array.IndexOf(square, sa) >= 0)
                        spawnPos = sa;

                    spawns.Add(new SpecialSpawn(spawnPos, c00.Color, SpecialKind.Bomb3x3));
                    spawnPositions.Add(spawnPos);
                    bonusPoints += 60;
                }
            }
        }
    }

    private static bool TryResolveDirectSpecialSwap(
        TileCell?[,] grid,
        CellPos posA,
        TileCell tileA,
        CellPos posB,
        TileCell tileB,
        HashSet<CellPos> clearSet,
        HashSet<CellPos> preTriggered,
        List<ClearWaveTrigger> initialTriggers,
        AugmentBuildStats? augments,
        out int bonusPoints)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        bonusPoints = 0;

        var aSpec = tileA.Special;
        var bSpec = tileB.Special;

        // ColorBomb + ColorBomb => full board clear!
        if (aSpec == SpecialKind.ColorBomb && bSpec == SpecialKind.ColorBomb)
        {
            preTriggered.Add(posA);
            preTriggered.Add(posB);
            var allTargets = new List<CellPos>();
            for (var x = 0; x < width; x++)
                for (var y = 0; y < height; y++)
                    if (grid[x, y] is not null)
                    {
                        var p = new CellPos(x, y);
                        clearSet.Add(p);
                        if (p != posA && p != posB)
                            allTargets.Add(p);
                    }
            initialTriggers.Add(new ClearWaveTrigger { X = posA.X, Y = posA.Y, Kind = SpecialKind.ColorBomb, TargetColor = -1, TargetCells = allTargets });
            bonusPoints = 500;
            return true;
        }

        // ColorBomb + Normal or ColorBomb + Special
        if (aSpec == SpecialKind.ColorBomb || bSpec == SpecialKind.ColorBomb)
        {
            var bombPos = aSpec == SpecialKind.ColorBomb ? posA : posB;
            var partnerPos = aSpec == SpecialKind.ColorBomb ? posB : posA;
            var partner = aSpec == SpecialKind.ColorBomb ? tileB : tileA;

            preTriggered.Add(bombPos);
            preTriggered.Add(partnerPos);
            clearSet.Add(bombPos);
            clearSet.Add(partnerPos);

            var targetColor = partner.Color;
            var matchingCells = new List<CellPos>();
            for (var x = 0; x < width; x++)
                for (var y = 0; y < height; y++)
                    if (grid[x, y] is { } cell && cell.Color == targetColor)
                        matchingCells.Add(new CellPos(x, y));

            foreach (var cell in matchingCells)
            {
                clearSet.Add(cell);
                if (partner.Special is SpecialKind.LineH or SpecialKind.LineV or SpecialKind.Bomb3x3)
                    ApplySpecialEffect(grid, cell, partner.Special, clearSet, augments);
                else if (augments?.AlchemyColorBomb == true)
                    AddArea(grid, cell, radius: 1, clearSet);
            }

            initialTriggers.Add(new ClearWaveTrigger
            {
                X = bombPos.X,
                Y = bombPos.Y,
                Kind = SpecialKind.ColorBomb,
                TargetColor = targetColor,
                TargetCells = matchingCells
            });
            bonusPoints = partner.Special == SpecialKind.None ? 150 : 300;
            return true;
        }

        // Neither is a ColorBomb: direct combo only if BOTH are specials.
        if (aSpec == SpecialKind.None || bSpec == SpecialKind.None)
            return false;

        preTriggered.Add(posA);
        preTriggered.Add(posB);
        clearSet.Add(posA);
        clearSet.Add(posB);

        var aLine = aSpec is SpecialKind.LineH or SpecialKind.LineV;
        var bLine = bSpec is SpecialKind.LineH or SpecialKind.LineV;

        if (aLine && bLine)
        {
            // Cross clear (full row + full column at posB)
            AddRow(grid, posB.Y, clearSet);
            AddCol(grid, posB.X, clearSet);
            initialTriggers.Add(new ClearWaveTrigger { X = posB.X, Y = posB.Y, Kind = SpecialKind.LineH });
            initialTriggers.Add(new ClearWaveTrigger { X = posB.X, Y = posB.Y, Kind = SpecialKind.LineV });
            bonusPoints = 180;
            return true;
        }

        if ((aLine && bSpec == SpecialKind.Bomb3x3) || (bLine && aSpec == SpecialKind.Bomb3x3))
        {
            // Giant 3-row + 3-col cross at posB
            for (var d = -1; d <= 1; d++)
            {
                AddRow(grid, posB.Y + d, clearSet);
                AddCol(grid, posB.X + d, clearSet);
            }

            initialTriggers.Add(new ClearWaveTrigger { X = posB.X, Y = posB.Y, Kind = SpecialKind.Bomb3x3 });
            initialTriggers.Add(new ClearWaveTrigger { X = posB.X, Y = posB.Y, Kind = SpecialKind.LineH });
            initialTriggers.Add(new ClearWaveTrigger { X = posB.X, Y = posB.Y, Kind = SpecialKind.LineV });
            bonusPoints = 250;
            return true;
        }

        if (aSpec == SpecialKind.Bomb3x3 && bSpec == SpecialKind.Bomb3x3)
        {
            // 5x5 mega blast around posB
            AddArea(grid, posB, radius: 2, clearSet);
            initialTriggers.Add(new ClearWaveTrigger { X = posB.X, Y = posB.Y, Kind = SpecialKind.Bomb3x3 });
            bonusPoints = 240;
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Expands special-tile chain reactions in strict BFS depth layers:
    ///     Every cell hit in Wave k (INCLUDING special tiles themselves!) clears IMMEDIATELY in Wave k,
    ///     while any hit special tiles fire their own chain-reaction effects from their coordinates in Wave k+1!
    /// </summary>
    private static List<ClearWave> BuildSequentialWaves(
        TileCell?[,] grid,
        HashSet<CellPos> clearSet,
        HashSet<CellPos> preTriggered,
        List<ClearWaveTrigger> initialTriggers,
        Func<int, int>? nextInt,
        AugmentBuildStats? augments)
    {
        var waves = new List<ClearWave>();
        var triggered = new HashSet<CellPos>(preTriggered);
        var assignedToWave = new HashSet<CellPos>();

        // Wave 0 clears ALL initially matched cells immediately (including any special tiles in the match!),
        // and queues any un-triggered special tiles inside those cells to fire their effects in Wave 1.
        var wave0Cells = SortedCells(clearSet);
        var frontier = new List<CellPos>();
        foreach (var pos in wave0Cells)
        {
            assignedToWave.Add(pos);
            if (!triggered.Contains(pos) && grid[pos.X, pos.Y] is { } tile && tile.Special != SpecialKind.None)
                frontier.Add(pos);
        }

        if (wave0Cells.Count > 0 || initialTriggers.Count > 0)
        {
            waves.Add(new ClearWave
            {
                Cells = [.. wave0Cells],
                Triggers = initialTriggers,
                Duration = ComputeWaveDuration(initialTriggers)
            });
        }

        // BFS layer by layer: all specials in `frontier` detonate SIMULTANEOUSLY at their coordinates,
        // clearing every newly hit cell immediately (including newly hit specials, which fire in the NEXT wave!).
        while (frontier.Count > 0)
        {
            var waveTriggers = new List<ClearWaveTrigger>();
            var waveNewCells = new HashSet<CellPos>();
            var nextFrontier = new List<CellPos>();

            foreach (var pos in frontier)
            {
                if (!triggered.Add(pos))
                    continue;
                if (grid[pos.X, pos.Y] is not { } tile || tile.Special == SpecialKind.None)
                    continue;

                var added = new HashSet<CellPos>();
                if (tile.Special == SpecialKind.ColorBomb)
                {
                    var targetColor = PickMostFrequentColor(grid, nextInt);
                    var targetCells = new List<CellPos>();
                    if (targetColor >= 0)
                    {
                        AddAllOfColor(grid, targetColor, added);
                        targetCells.AddRange(SortedCells(added));
                        if (augments?.AlchemyColorBomb == true)
                        {
                            var snapshot = new List<CellPos>(added);
                            foreach (var c in snapshot)
                                AddArea(grid, c, radius: 1, added);
                        }
                    }

                    waveTriggers.Add(new ClearWaveTrigger
                    {
                        X = pos.X,
                        Y = pos.Y,
                        Kind = SpecialKind.ColorBomb,
                        TargetColor = targetColor,
                        TargetCells = targetCells
                    });
                }
                else
                {
                    ApplySpecialEffect(grid, pos, tile.Special, added, augments);
                    waveTriggers.Add(new ClearWaveTrigger
                    {
                        X = pos.X,
                        Y = pos.Y,
                        Kind = tile.Special
                    });
                }

                foreach (var cell in added)
                {
                    clearSet.Add(cell);
                    if (assignedToWave.Contains(cell))
                        continue;

                    // Clear the hit cell IMMEDIATELY in this wave, and if it's an un-triggered special,
                    // queue its blast effect for the NEXT wave!
                    waveNewCells.Add(cell);
                    if (!triggered.Contains(cell) &&
                        !frontier.Contains(cell) &&
                        grid[cell.X, cell.Y] is { } hitTile &&
                        hitTile.Special != SpecialKind.None &&
                        !nextFrontier.Contains(cell))
                    {
                        nextFrontier.Add(cell);
                    }
                }
            }

            var finalizedCells = new List<CellPos>();
            foreach (var c in SortedCells(waveNewCells))
            {
                if (assignedToWave.Add(c))
                    finalizedCells.Add(c);
            }

            if (finalizedCells.Count > 0 || waveTriggers.Count > 0)
            {
                waves.Add(new ClearWave
                {
                    Cells = finalizedCells,
                    Triggers = waveTriggers,
                    Duration = ComputeWaveDuration(waveTriggers)
                });
            }

            frontier = nextFrontier;
        }

        return waves;
    }

    private static void DistributeWavePoints(List<ClearWave> waves, int totalPoints)
    {
        if (waves.Count == 0 || totalPoints <= 0)
            return;

        var totalWeight = 0;
        foreach (var w in waves)
            totalWeight += Math.Max(1, w.Cells.Count + w.Triggers.Count * 2);

        var remaining = totalPoints;
        for (var i = 0; i < waves.Count; i++)
        {
            if (i == waves.Count - 1)
            {
                waves[i].Points = Math.Max(1, remaining);
            }
            else
            {
                var weight = Math.Max(1, waves[i].Cells.Count + waves[i].Triggers.Count * 2);
                var share = Math.Max(1, (int)MathF.Round(totalPoints * ((float)weight / totalWeight)));
                share = Math.Min(share, Math.Max(1, remaining - (waves.Count - 1 - i)));
                waves[i].Points = share;
                remaining -= share;
            }
        }
    }

    private static float ComputeWaveDuration(List<ClearWaveTrigger> triggers)
    {
        var dur = NormalWaveDuration;
        foreach (var t in triggers)
        {
            if (t.Kind == SpecialKind.ColorBomb)
                return ColorBombWaveDuration;
            if (t.Kind != SpecialKind.None)
                dur = MathF.Max(dur, SpecialWaveDuration);
        }

        return dur;
    }

    private static void ApplySpecialEffect(
        TileCell?[,] grid,
        CellPos origin,
        SpecialKind kind,
        HashSet<CellPos> target,
        AugmentBuildStats? augments)
    {
        var crossLines = augments?.CrossLineSpecial == true;
        switch (kind)
        {
            case SpecialKind.LineH:
                AddRow(grid, origin.Y, target);
                if (crossLines)
                    AddCol(grid, origin.X, target);
                break;
            case SpecialKind.LineV:
                AddCol(grid, origin.X, target);
                if (crossLines)
                    AddRow(grid, origin.Y, target);
                break;
            case SpecialKind.Bomb3x3:
                AddArea(grid, origin, radius: augments?.BombRadius ?? 1, target);
                break;
        }
    }

    private static void AddRow(TileCell?[,] grid, int y, HashSet<CellPos> target)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        if (y < 0 || y >= height)
            return;
        for (var x = 0; x < width; x++)
            if (grid[x, y] is not null)
                target.Add(new CellPos(x, y));
    }

    private static void AddCol(TileCell?[,] grid, int x, HashSet<CellPos> target)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        if (x < 0 || x >= width)
            return;
        for (var y = 0; y < height; y++)
            if (grid[x, y] is not null)
                target.Add(new CellPos(x, y));
    }

    private static void AddArea(TileCell?[,] grid, CellPos center, int radius, HashSet<CellPos> target)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        for (var dx = -radius; dx <= radius; dx++)
            for (var dy = -radius; dy <= radius; dy++)
            {
                var x = center.X + dx;
                var y = center.Y + dy;
                if (x >= 0 && x < width && y >= 0 && y < height && grid[x, y] is not null)
                    target.Add(new CellPos(x, y));
            }
    }

    private static void AddAllOfColor(TileCell?[,] grid, int color, HashSet<CellPos> target)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        for (var x = 0; x < width; x++)
            for (var y = 0; y < height; y++)
                if (grid[x, y] is { } tile && tile.Color == color)
                    target.Add(new CellPos(x, y));
    }

    private static int PickMostFrequentColor(TileCell?[,] grid, Func<int, int>? nextInt)
    {
        var counts = new Dictionary<int, int>();
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        for (var x = 0; x < width; x++)
            for (var y = 0; y < height; y++)
                if (grid[x, y] is { } tile && tile.Color >= 0)
                    counts[tile.Color] = counts.TryGetValue(tile.Color, out var c) ? c + 1 : 1;

        if (counts.Count == 0)
            return -1;

        var bestCount = 0;
        var tied = new List<int>();
        foreach (var (color, count) in counts)
        {
            if (count > bestCount)
            {
                bestCount = count;
                tied.Clear();
                tied.Add(color);
            }
            else if (count == bestCount)
            {
                tied.Add(color);
            }
        }

        tied.Sort();
        if (tied.Count == 1 || nextInt is null)
            return tied[0];
        return tied[nextInt(tied.Count)];
    }

    private static List<Run> FindRuns(TileCell?[,] grid)
    {
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        var runs = new List<Run>();

        // Horizontal runs
        for (var y = 0; y < height; y++)
        {
            var x = 0;
            while (x < width)
            {
                if (grid[x, y] is not { } start || start.Color < 0)
                {
                    x++;
                    continue;
                }

                var end = x + 1;
                while (end < width && grid[end, y] is { } next && next.Color == start.Color)
                    end++;

                if (end - x >= 3)
                {
                    var cells = new List<CellPos>(end - x);
                    for (var cx = x; cx < end; cx++)
                        cells.Add(new CellPos(cx, y));
                    runs.Add(new Run(start.Color, IsHorizontal: true, cells));
                }

                x = end;
            }
        }

        // Vertical runs
        for (var x = 0; x < width; x++)
        {
            var y = 0;
            while (y < height)
            {
                if (grid[x, y] is not { } start || start.Color < 0)
                {
                    y++;
                    continue;
                }

                var end = y + 1;
                while (end < height && grid[x, end] is { } next && next.Color == start.Color)
                    end++;

                if (end - y >= 3)
                {
                    var cells = new List<CellPos>(end - y);
                    for (var cy = y; cy < end; cy++)
                        cells.Add(new CellPos(x, cy));
                    runs.Add(new Run(start.Color, IsHorizontal: false, cells));
                }

                y = end;
            }
        }

        return runs;
    }

    private static List<MatchGroup> MergeRuns(List<Run> runs)
    {
        var visited = new bool[runs.Count];
        var groups = new List<MatchGroup>();

        for (var i = 0; i < runs.Count; i++)
        {
            if (visited[i])
                continue;

            var groupRuns = new List<Run> { runs[i] };
            var groupCells = new HashSet<CellPos>(runs[i].Cells);
            visited[i] = true;

            var expanded = true;
            while (expanded)
            {
                expanded = false;
                for (var j = 0; j < runs.Count; j++)
                {
                    if (visited[j] || runs[j].Color != runs[i].Color)
                        continue;

                    var intersects = false;
                    foreach (var cell in runs[j].Cells)
                    {
                        if (groupCells.Contains(cell))
                        {
                            intersects = true;
                            break;
                        }
                    }

                    if (!intersects)
                        continue;

                    visited[j] = true;
                    groupRuns.Add(runs[j]);
                    foreach (var cell in runs[j].Cells)
                        groupCells.Add(cell);
                    expanded = true;
                }
            }

            groups.Add(new MatchGroup(runs[i].Color, groupRuns, groupCells));
        }

        return groups;
    }

    private static SpecialKind ClassifyGroup(MatchGroup group)
    {
        var maxH = 0;
        var maxV = 0;
        foreach (var run in group.Runs)
        {
            if (run.IsHorizontal)
                maxH = Math.Max(maxH, run.Cells.Count);
            else
                maxV = Math.Max(maxV, run.Cells.Count);
        }

        if (maxH >= 5 || maxV >= 5)
            return SpecialKind.ColorBomb;
        if (maxH >= 3 && maxV >= 3)
            return SpecialKind.Bomb3x3;
        if (maxH == 4)
            return SpecialKind.LineH;
        if (maxV == 4)
            return SpecialKind.LineV;
        return SpecialKind.None;
    }

    private static CellPos ChooseSpawnPosition(MatchGroup group, CellPos? swapA, CellPos? swapB)
    {
        if (swapB is { } b && group.Cells.Contains(b))
            return b;
        if (swapA is { } a && group.Cells.Contains(a))
            return a;

        // For L/T intersections, prefer the intersecting cell.
        if (group.Runs.Count > 1)
        {
            var counts = new Dictionary<CellPos, int>();
            foreach (var run in group.Runs)
                foreach (var cell in run.Cells)
                    counts[cell] = counts.TryGetValue(cell, out var c) ? c + 1 : 1;

            foreach (var (cell, count) in counts)
                if (count > 1)
                    return cell;
        }

        // Otherwise pick the middle of the longest run.
        var longest = group.Runs[0];
        foreach (var run in group.Runs)
            if (run.Cells.Count > longest.Cells.Count)
                longest = run;
        return longest.Cells[longest.Cells.Count / 2];
    }

    private static bool InBounds(CellPos pos, int width, int height) =>
        pos.X >= 0 && pos.X < width && pos.Y >= 0 && pos.Y < height;

    private static List<CellPos> SortedCells(HashSet<CellPos> cells)
    {
        var list = new List<CellPos>(cells);
        list.Sort((a, b) =>
        {
            var cmpY = a.Y.CompareTo(b.Y);
            return cmpY != 0 ? cmpY : a.X.CompareTo(b.X);
        });
        return list;
    }

    private sealed record Run(int Color, bool IsHorizontal, List<CellPos> Cells);

    private sealed record MatchGroup(int Color, List<Run> Runs, HashSet<CellPos> Cells);
}
