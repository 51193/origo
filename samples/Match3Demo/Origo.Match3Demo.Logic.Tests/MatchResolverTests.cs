using System;
using System.Linq;
using Origo.Match3Demo.Logic;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

public sealed class MatchResolverTests
{
    [Fact]
    public void FourInRowHorizontal_SpawnsLineHAtSwapPosition()
    {
        var grid = EmptyGrid(6, 6);
        Set(grid, 1, 2, 0);
        Set(grid, 2, 2, 0);
        Set(grid, 3, 2, 0);
        Set(grid, 4, 2, 0);

        var res = MatchResolver.Resolve(grid, new CellPos(3, 1), new CellPos(3, 2));

        Assert.True(res.HasMatches);
        Assert.Equal(4, res.ClearedCells.Count);
        var spawn = Assert.Single(res.Spawns);
        Assert.Equal(new CellPos(3, 2), spawn.Position);
        Assert.Equal(SpecialKind.LineH, spawn.Kind);
        Assert.Equal(0, spawn.Color);
    }

    [Fact]
    public void FourInColVertical_SpawnsLineV()
    {
        var grid = EmptyGrid(6, 6);
        Set(grid, 2, 0, 1);
        Set(grid, 2, 1, 1);
        Set(grid, 2, 2, 1);
        Set(grid, 2, 3, 1);

        var res = MatchResolver.Resolve(grid, new CellPos(1, 2), new CellPos(2, 2));

        var spawn = Assert.Single(res.Spawns);
        Assert.Equal(SpecialKind.LineV, spawn.Kind);
        Assert.Equal(new CellPos(2, 2), spawn.Position);
    }

    [Fact]
    public void LShapeMatch_SpawnsBomb3x3()
    {
        var grid = EmptyGrid(6, 6);
        // Horizontal 3 + Vertical 3 sharing (2,2)
        Set(grid, 2, 2, 2);
        Set(grid, 3, 2, 2);
        Set(grid, 4, 2, 2);
        Set(grid, 2, 3, 2);
        Set(grid, 2, 4, 2);

        var res = MatchResolver.Resolve(grid);

        Assert.Equal(5, res.ClearedCells.Count);
        var spawn = Assert.Single(res.Spawns);
        Assert.Equal(SpecialKind.Bomb3x3, spawn.Kind);
        Assert.Equal(new CellPos(2, 2), spawn.Position);
        Assert.Equal(2, spawn.Color);
    }

    [Fact]
    public void FiveInRow_SpawnsColorBomb()
    {
        var grid = EmptyGrid(6, 6);
        for (var x = 0; x < 5; x++)
            Set(grid, x, 3, 4);

        var res = MatchResolver.Resolve(grid, new CellPos(2, 2), new CellPos(2, 3));

        var spawn = Assert.Single(res.Spawns);
        Assert.Equal(SpecialKind.ColorBomb, spawn.Kind);
        Assert.Equal(-1, spawn.Color);
        Assert.Equal(new CellPos(2, 3), spawn.Position);
    }

    [Fact]
    public void SpecialChainReaction_LineHitsBombWhichHitsLine()
    {
        var grid = FilledGrid(6, 6);
        // Row 2 has a 3-match at x=0,1,2 with a LineH at (1,2)
        Set(grid, 0, 2, 0);
        Set(grid, 1, 2, 0, SpecialKind.LineH);
        Set(grid, 2, 2, 0);
        // Bomb3x3 at (5,2) in the same row -> gets hit by LineH!
        Set(grid, 5, 2, 3, SpecialKind.Bomb3x3);
        // LineV at (4,3) inside Bomb3x3's 3x3 blast -> gets hit by Bomb3x3!
        Set(grid, 4, 3, 4, SpecialKind.LineV);

        var res = MatchResolver.Resolve(grid);

        // Entire row 2 cleared
        for (var x = 0; x < 6; x++)
            Assert.Contains(new CellPos(x, 2), res.ClearedCells);
        // Entire col 4 cleared because LineV at (4,3) chained!
        for (var y = 0; y < 6; y++)
            Assert.Contains(new CellPos(4, y), res.ClearedCells);
    }

    [Fact]
    public void DirectSpecialCombos_AllWork()
    {
        // ColorBomb + ColorBomb => full board clear
        var full = FilledGrid(5, 5);
        Set(full, 2, 2, -1, SpecialKind.ColorBomb);
        Set(full, 2, 3, -1, SpecialKind.ColorBomb);
        var cc = MatchResolver.Resolve(full, new CellPos(2, 2), new CellPos(2, 3));
        Assert.Equal(25, cc.ClearedCells.Count);

        // ColorBomb + Normal(color=2) => clears all color-2 tiles plus bomb
        var cnGrid = FilledGrid(5, 5);
        Set(cnGrid, 0, 0, -1, SpecialKind.ColorBomb);
        Set(cnGrid, 1, 0, 2, SpecialKind.None);
        var expectedColor2 = 0;
        for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
                if (cnGrid[x, y]!.Value.Color == 2)
                    expectedColor2++;
        var cn = MatchResolver.Resolve(cnGrid, new CellPos(0, 0), new CellPos(1, 0));
        Assert.Equal(expectedColor2 + 1, cn.ClearedCells.Count);

        // Line + Line => cross (row + col = 5 + 5 - 1 = 9)
        var llGrid = FilledGrid(5, 5);
        Set(llGrid, 2, 1, 0, SpecialKind.LineH);
        Set(llGrid, 2, 2, 1, SpecialKind.LineV);
        var ll = MatchResolver.Resolve(llGrid, new CellPos(2, 1), new CellPos(2, 2));
        Assert.Equal(9, ll.ClearedCells.Count);

        // Bomb3x3 + Bomb3x3 => 5x5 blast = all 25 cells on a 5x5 board
        var bbGrid = FilledGrid(5, 5);
        Set(bbGrid, 2, 1, 0, SpecialKind.Bomb3x3);
        Set(bbGrid, 2, 2, 1, SpecialKind.Bomb3x3);
        var bb = MatchResolver.Resolve(bbGrid, new CellPos(2, 1), new CellPos(2, 2));
        Assert.Equal(25, bb.ClearedCells.Count);
    }

    [Fact]
    public void GravityAndInitialGeneration_ProduceValidBoardsAndDrops()
    {
        var rng = new Random(42);
        var colors = GravityAndShuffle.GenerateInitialColors(8, 8, 5, max => rng.Next(max));

        var grid = new TileCell?[8, 8];
        for (var x = 0; x < 8; x++)
            for (var y = 0; y < 8; y++)
                grid[x, y] = new TileCell($"t_{x}_{y}", colors[x, y], SpecialKind.None);

        Assert.False(MatchResolver.Resolve(grid).HasMatches);
        Assert.True(GravityAndShuffle.HasAnyValidMove(grid));

        // Clear bottom 3 cells in column 0 and check gravity
        grid[0, 0] = null;
        grid[0, 1] = null;
        grid[0, 2] = null;
        var gravity = GravityAndShuffle.ComputeGravity(grid, 5, max => rng.Next(max));
        Assert.Equal(5, gravity.Drops.Count);
        Assert.Equal(3, gravity.Refills.Count);
        Assert.Contains(gravity.Drops, d => d.From == new CellPos(0, 3) && d.To == new CellPos(0, 0));
        Assert.Contains(gravity.Refills, r => r.To == new CellPos(0, 5) && r.SpawnFrom == new CellPos(0, 8));
    }

    [Fact]
    public void SequentialWaves_LineHTriggersTwoLineVsInNextWaveAndColorBombRecordsTargets()
    {
        // Row 2 has a 3-match at (0,2),(1,2),(2,2) where (1,2) is LineH,
        // and (3,2) + (4,2) are LineV bombs in the same row.
        var grid = FilledGrid(6, 6);
        Set(grid, 0, 2, 0, SpecialKind.None);
        Set(grid, 1, 2, 0, SpecialKind.LineH);
        Set(grid, 2, 2, 0, SpecialKind.None);
        Set(grid, 3, 2, 4, SpecialKind.LineV);
        Set(grid, 4, 2, 3, SpecialKind.LineV);

        var res = MatchResolver.Resolve(grid);
        Assert.True(res.OrderedWaves.Count >= 3); // Wave 0: normal 3-match (including LineH tile!), Wave 1: LineH blast (including both LineV tiles!), Wave 2: BOTH LineV blasts simultaneously!
        Assert.Contains(new CellPos(1, 2), res.OrderedWaves[0].Cells); // Special tile clears IMMEDIATELY in the 3-match!

        var lineHWave = res.OrderedWaves[1];
        Assert.Single(lineHWave.Triggers);
        Assert.Equal(SpecialKind.LineH, lineHWave.Triggers[0].Kind);
        Assert.Contains(new CellPos(3, 2), lineHWave.Cells); // Hit LineV tiles clear IMMEDIATELY in the LineH wave!
        Assert.Contains(new CellPos(4, 2), lineHWave.Cells);

        var lineVWave = res.OrderedWaves[2];
        Assert.Equal(2, lineVWave.Triggers.Length);
        Assert.All(lineVWave.Triggers, static t => Assert.Equal(SpecialKind.LineV, t.Kind));

        // ColorBomb + normal gem => Wave 0 carries ColorBombWaveDuration & explicit TargetCells
        var cbGrid = FilledGrid(5, 5);
        Set(cbGrid, 2, 2, -1, SpecialKind.ColorBomb);
        Set(cbGrid, 3, 2, 1, SpecialKind.None);
        var cbRes = MatchResolver.Resolve(cbGrid, new CellPos(2, 2), new CellPos(3, 2));
        Assert.Single(cbRes.OrderedWaves);
        Assert.Equal(MatchResolver.ColorBombWaveDuration, cbRes.OrderedWaves[0].Duration);
        var cbTrigger = Assert.Single(cbRes.OrderedWaves[0].Triggers);
        Assert.Equal(SpecialKind.ColorBomb, cbTrigger.Kind);
        Assert.Equal(1, cbTrigger.TargetColor);
        Assert.NotEmpty(cbTrigger.TargetCells);
    }

    private static TileCell?[,] EmptyGrid(int w, int h) => new TileCell?[w, h];

    private static TileCell?[,] FilledGrid(int w, int h)
    {
        var grid = new TileCell?[w, h];
        for (var x = 0; x < w; x++)
            for (var y = 0; y < h; y++)
                grid[x, y] = new TileCell($"t_{x}_{y}", (x * 2 + y) % 5, SpecialKind.None);
        return grid;
    }

    private static void Set(TileCell?[,] grid, int x, int y, int color, SpecialKind special = SpecialKind.None) =>
        grid[x, y] = new TileCell($"t_{x}_{y}", color, special);
}
