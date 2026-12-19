using System;
using System.Collections.Generic;

namespace Origo.Match3Demo.Logic;

/// <summary>Describes an existing tile falling from <paramref name="From" /> down to <paramref name="To" />.</summary>
public readonly record struct TileDrop(string EntityName, CellPos From, CellPos To);

/// <summary>Describes a brand-new tile entering from above the top row down to <paramref name="To" />.</summary>
public readonly record struct TileRefill(CellPos SpawnFrom, CellPos To, int Color);

/// <summary>Combined gravity drop and top-refill plan for one cascade step.</summary>
public sealed record GravityPlan(IReadOnlyList<TileDrop> Drops, IReadOnlyList<TileRefill> Refills);

/// <summary>
///     Pure board generation, gravity/refill calculation, valid-move detection,
///     and deadlock shuffling.
/// </summary>
public static class GravityAndShuffle
{
    /// <summary>
    ///     Generates an initial color matrix with no starting 3-in-a-row matches
    ///     and at least one valid move.
    /// </summary>
    public static int[,] GenerateInitialColors(int width, int height, int colorCount, Func<int, int> nextInt)
    {
        if (width < 3 || height < 3)
            throw new ArgumentOutOfRangeException(nameof(width), "Board must be at least 3x3.");
        if (colorCount < 3)
            throw new ArgumentOutOfRangeException(nameof(colorCount), "At least 3 colors are required.");
        ArgumentNullException.ThrowIfNull(nextInt);

        var colors = new int[width, height];
        for (var attempt = 0; attempt < 32; attempt++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var y = 0; y < height; y++)
                {
                    var forbiddenA = x >= 2 && colors[x - 1, y] == colors[x - 2, y] ? colors[x - 1, y] : -1;
                    var forbiddenB = y >= 2 && colors[x, y - 1] == colors[x, y - 2] ? colors[x, y - 1] : -1;

                    var c = nextInt(colorCount);
                    for (var tries = 0; tries < colorCount; tries++)
                    {
                        var candidate = (c + tries) % colorCount;
                        if (candidate != forbiddenA && candidate != forbiddenB)
                        {
                            colors[x, y] = candidate;
                            break;
                        }
                    }
                }
            }

            if (HasAnyValidMove(ToCellGrid(colors)))
                return colors;
        }

        // Deterministic fallback guarantee: construct a valid swap without creating
        // an immediate 3-in-a-row, supporting any board >= 3x2.
        var alt = colorCount > 2 ? 2 : 1;
        colors[0, 0] = 0;
        colors[1, 0] = 1;
        colors[2, 0] = alt;
        if (height >= 2)
        {
            colors[0, 1] = alt;
            colors[1, 1] = 0;
            colors[2, 1] = 0;
        }
        else if (width >= 4)
        {
            colors[2, 0] = 0;
            colors[3, 0] = 0;
        }

        return colors;
    }

    /// <summary>
    ///     Computes downward gravity drops (toward Y = 0) and top refills for every
    ///     empty cell on <paramref name="grid" />.
    /// </summary>
    public static GravityPlan ComputeGravity(
        TileCell?[,] grid,
        int colorCount,
        Func<int, int> nextInt,
        bool dampCascadeRefills = false)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(nextInt);

        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        var drops = new List<TileDrop>();
        var refills = new List<TileRefill>();
        var finalColors = dampCascadeRefills ? new int[width, height] : null;
        if (finalColors is not null)
        {
            for (var ix = 0; ix < width; ix++)
                for (var iy = 0; iy < height; iy++)
                    finalColors[ix, iy] = -1;
        }

        for (var x = 0; x < width; x++)
        {
            var writeY = 0;
            for (var readY = 0; readY < height; readY++)
            {
                if (grid[x, readY] is not { } tile)
                    continue;

                if (writeY != readY)
                    drops.Add(new TileDrop(tile.EntityName, new CellPos(x, readY), new CellPos(x, writeY)));
                if (finalColors is not null)
                    finalColors[x, writeY] = tile.Color;
                writeY++;
            }

            var spawnOffset = 0;
            for (var fillY = writeY; fillY < height; fillY++)
            {
                var spawnY = height + spawnOffset;
                spawnOffset++;
                var color = nextInt(colorCount);
                if (finalColors is not null && colorCount >= 3)
                {
                    var forbV = fillY >= 2 && finalColors[x, fillY - 1] >= 0 && finalColors[x, fillY - 1] == finalColors[x, fillY - 2]
                        ? finalColors[x, fillY - 1]
                        : -1;
                    var forbH = x >= 2 && finalColors[x - 1, fillY] >= 0 && finalColors[x - 1, fillY] == finalColors[x - 2, fillY]
                        ? finalColors[x - 1, fillY]
                        : -1;
                    for (var tries = 0; tries < colorCount; tries++)
                    {
                        var cand = (color + tries) % colorCount;
                        if (cand != forbV && cand != forbH)
                        {
                            color = cand;
                            break;
                        }
                    }

                    finalColors[x, fillY] = color;
                }

                refills.Add(new TileRefill(new CellPos(x, spawnY), new CellPos(x, fillY), color));
            }
        }

        return new GravityPlan(drops, refills);
    }

    /// <summary>Returns true when at least one adjacent swap produces a match or special combo.</summary>
    public static bool HasAnyValidMove(TileCell?[,] grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var width = grid.GetLength(0);
        var height = grid.GetLength(1);

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (grid[x, y] is not { } a)
                    continue;

                if (x + 1 < width && grid[x + 1, y] is { } right && IsSwapValid(grid, new CellPos(x, y), a, new CellPos(x + 1, y), right))
                    return true;

                if (y + 1 < height && grid[x, y + 1] is { } up && IsSwapValid(grid, new CellPos(x, y), a, new CellPos(x, y + 1), up))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reassigns colors of non-ColorBomb tiles to break a deadlock while preserving
    ///     all special tile positions and guaranteeing no immediate 3-in-a-row and at
    ///     least one valid move.
    /// </summary>
    public static int[,] ComputeShuffleColors(TileCell?[,] grid, int colorCount, Func<int, int> nextInt)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(nextInt);

        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        var fresh = GenerateInitialColors(width, height, colorCount, nextInt);

        for (var x = 0; x < width; x++)
            for (var y = 0; y < height; y++)
                if (grid[x, y] is { Special: SpecialKind.ColorBomb })
                    fresh[x, y] = -1;
                else if (grid[x, y] is { Color: Match3Keys.BloodstoneColor })
                    fresh[x, y] = Match3Keys.BloodstoneColor;

        return fresh;
    }

    private static bool IsSwapValid(TileCell?[,] grid, CellPos posA, TileCell tileA, CellPos posB, TileCell tileB)
    {
        if (tileA.Color == Match3Keys.BloodstoneColor || tileB.Color == Match3Keys.BloodstoneColor)
            return false;
        if (tileA.Special == SpecialKind.ColorBomb || tileB.Special == SpecialKind.ColorBomb)
            return true;
        if (tileA.Special != SpecialKind.None && tileB.Special != SpecialKind.None)
            return true;
        if (tileA.Color == tileB.Color)
            return false;

        // Temporarily swap in-place and check runs through posA and posB.
        grid[posA.X, posA.Y] = tileB;
        grid[posB.X, posB.Y] = tileA;
        var valid = FormsLineAt(grid, posA) || FormsLineAt(grid, posB);
        grid[posA.X, posA.Y] = tileA;
        grid[posB.X, posB.Y] = tileB;
        return valid;
    }

    private static bool FormsLineAt(TileCell?[,] grid, CellPos pos)
    {
        if (grid[pos.X, pos.Y] is not { } center || center.Color < 0)
            return false;

        var width = grid.GetLength(0);
        var height = grid.GetLength(1);
        var color = center.Color;

        var h = 1;
        for (var x = pos.X - 1; x >= 0 && grid[x, pos.Y] is { } l && l.Color == color; x--) h++;
        for (var x = pos.X + 1; x < width && grid[x, pos.Y] is { } r && r.Color == color; x++) h++;
        if (h >= 3)
            return true;

        var v = 1;
        for (var y = pos.Y - 1; y >= 0 && grid[pos.X, y] is { } d && d.Color == color; y--) v++;
        for (var y = pos.Y + 1; y < height && grid[pos.X, y] is { } u && u.Color == color; y++) v++;
        return v >= 3;
    }

    private static TileCell?[,] ToCellGrid(int[,] colors)
    {
        var w = colors.GetLength(0);
        var h = colors.GetLength(1);
        var cells = new TileCell?[w, h];
        for (var x = 0; x < w; x++)
            for (var y = 0; y < h; y++)
                cells[x, y] = new TileCell($"t_{x}_{y}", colors[x, y], SpecialKind.None);
        return cells;
    }
}
