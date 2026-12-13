using System;
using System.Collections.Generic;
using Origo.Match3Demo.Logic;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

public sealed class AugmentSystemTests
{
    [Fact]
    public void DraftGenerator_EnforcesPrerequisiteChains()
    {
        var rng = new Random(42);
        var seenWithoutPrereq = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 60; i++)
        {
            var choices = AugmentCatalog.GenerateDraftChoices([], [], draftNumber: 2, max => rng.Next(max));
            Assert.Equal(3, choices.Count);
            foreach (var c in choices)
                seenWithoutPrereq.Add(c);
        }

        // Tier II / Tier III chain augments must NEVER appear before their prerequisite is owned.
        Assert.DoesNotContain("bomb_2x2", seenWithoutPrereq);
        Assert.DoesNotContain("bomb_mega_5x5", seenWithoutPrereq);
        Assert.DoesNotContain("board_expand_10", seenWithoutPrereq);
        Assert.DoesNotContain("alchemy_color_bomb", seenWithoutPrereq);

        // Once bomb_mastery_1 is owned, bomb_2x2 becomes eligible (while bomb_mega_5x5 still waits).
        var seenAfterTier1 = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 60; i++)
        {
            var choices = AugmentCatalog.GenerateDraftChoices(["bomb_mastery_1"], [], draftNumber: 1, max => rng.Next(max));
            foreach (var c in choices)
                seenAfterTier1.Add(c);
        }

        Assert.Contains("bomb_2x2", seenAfterTier1);
        Assert.DoesNotContain("bomb_mega_5x5", seenAfterTier1);
    }

    [Fact]
    public void MatchResolver_2x2SquareAugmentForgesBomb()
    {
        var grid = new TileCell?[4, 4];
        for (var x = 0; x < 4; x++)
            for (var y = 0; y < 4; y++)
                grid[x, y] = new TileCell($"t_{x}_{y}", (x + y * 2) % 5, SpecialKind.None);

        // Place a 2x2 square of color 0 at (1,1)..(2,2) with no 3-in-a-row.
        grid[1, 1] = new TileCell("a", 0, SpecialKind.None);
        grid[2, 1] = new TileCell("b", 0, SpecialKind.None);
        grid[1, 2] = new TileCell("c", 0, SpecialKind.None);
        grid[2, 2] = new TileCell("d", 0, SpecialKind.None);
        grid[0, 1] = new TileCell("e", 1, SpecialKind.None);
        grid[3, 1] = new TileCell("f", 2, SpecialKind.None);
        grid[0, 2] = new TileCell("g", 3, SpecialKind.None);
        grid[3, 2] = new TileCell("h", 4, SpecialKind.None);
        grid[1, 0] = new TileCell("i", 2, SpecialKind.None);
        grid[2, 0] = new TileCell("j", 3, SpecialKind.None);
        grid[1, 3] = new TileCell("k", 4, SpecialKind.None);
        grid[2, 3] = new TileCell("l", 1, SpecialKind.None);

        Assert.False(MatchResolver.Resolve(grid).HasMatches);

        var stats = AugmentCatalog.EvaluateStats(["bomb_mastery_1", "bomb_2x2"]);
        var res = MatchResolver.Resolve(grid, augments: stats);

        Assert.True(res.HasMatches);
        Assert.Equal(4, res.ClearedCells.Count);
        var spawn = Assert.Single(res.Spawns);
        Assert.Equal(SpecialKind.Bomb3x3, spawn.Kind);
    }

    [Fact]
    public void TargetedSkills_PinpointBombAndCrossLaserClearExpectedCells()
    {
        var grid = new TileCell?[6, 6];
        for (var x = 0; x < 6; x++)
            for (var y = 0; y < 6; y++)
                grid[x, y] = new TileCell($"t_{x}_{y}", (x + y) % 5, SpecialKind.None);

        var bombRes = MatchResolver.ResolveTargetedSkill(grid, new CellPos(2, 2), "active_pinpoint_bomb");
        Assert.Equal(9, bombRes.ClearedCells.Count);

        var megaStats = AugmentCatalog.EvaluateStats(["bomb_mastery_1", "bomb_2x2", "bomb_mega_5x5"]);
        var megaBombRes = MatchResolver.ResolveTargetedSkill(grid, new CellPos(2, 2), "active_pinpoint_bomb", megaStats);
        Assert.Equal(25, megaBombRes.ClearedCells.Count);

        var crossRes = MatchResolver.ResolveTargetedSkill(grid, new CellPos(2, 2), "active_cross_laser");
        Assert.Equal(11, crossRes.ClearedCells.Count); // 6 row + 6 col - 1 intersection
    }

    [Fact]
    public void AllCatalogPrerequisitesExistAndAoeMeteorDamagesAllEnemies()
    {
        foreach (var def in AugmentCatalog.All)
        {
            if (def.PrerequisiteId is not null)
                Assert.NotNull(AugmentCatalog.Find(def.PrerequisiteId));
        }

        var enemies = new List<BattleEnemyState>
        {
            new() { Id = 1, Kind = BattleEnemyKind.Goblin, Hp = 50, MaxHp = 55, Distance = 3f, Speed = 0.7f },
            new() { Id = 2, Kind = BattleEnemyKind.Golem, Hp = 220, MaxHp = 220, Distance = 7f, Speed = 0.3f }
        };

        var kills = BattleRules.ApplyAoeDamage(enemies, 180);
        Assert.Equal(1, kills);
        var survivor = Assert.Single(enemies);
        Assert.Equal(40, survivor.Hp);
    }
}
