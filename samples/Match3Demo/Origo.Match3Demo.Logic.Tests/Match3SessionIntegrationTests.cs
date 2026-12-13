using System;
using System.Text.Json;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Logging;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;
using Origo.TestSupport;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

/// <summary>
///     Full <see cref="OrigoHost" /> integration tests verifying SND board orchestration,
///     invalid swap revert + <c>RemoveData</c> cleanup, special-tile strategy mounting
///     via <c>HasStrategy</c>, cross-entity observer recovery, state-machine stack recovery,
///     and mid-cascade Save/Load determinism.
/// </summary>
public sealed class Match3SessionIntegrationTests
{
    [Fact]
    public void InvalidSwap_RevertsAndCleansUpTransientKeys()
    {
        using var host = CreateMatch3Host();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        // Find a swap that produces NO match.
        var (a, b) = FindSwap(board, wantMatch: false);
        var result = board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(a.X, a.Y, b.X, b.Y)));
        Assert.Equal("\"ok\"", result);
        Assert.Equal(Match3Keys.PhaseSwapping, board.GetData<string>(Match3Keys.BoardPhase));

        DriveUntilReady(host);

        Assert.Equal(Match3Keys.PhaseReady, board.GetData<string>(Match3Keys.BoardPhase));
        Assert.Equal(0, board.GetData<int>(Match3Keys.BoardMoves));
        Assert.Equal(0, board.GetData<int>(Match3Keys.BoardScore));
        Assert.False(board.ContainsData(Match3Keys.SwapAx));
        Assert.False(board.ContainsData(Match3Keys.PendingClears));
    }

    [Fact]
    public void ValidSwap_ClearsDropsRefillsAndNotifiesHudObserver()
    {
        using var host = CreateMatch3Host();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var hud = session.FindByName(Match3Keys.HudEntityName)!;

        var (a, b) = FindSwap(board, wantMatch: true);
        var result = board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(a.X, a.Y, b.X, b.Y)));
        Assert.Equal("\"ok\"", result);

        DriveUntilReady(host);

        Assert.Equal(1, board.GetData<int>(Match3Keys.BoardMoves));
        Assert.True(board.GetData<int>(Match3Keys.BoardScore) > 0);
        Assert.Equal(64, CountLiveTiles(session));

        // Cross-entity ScoreWatcherObserverStrategy observed the board updates!
        Assert.Equal(board.GetData<int>(Match3Keys.BoardScore), hud.GetData<int>(Match3Keys.HudObservedScore));
        Assert.Equal(1, hud.GetData<int>(Match3Keys.HudObservedMoves));
        Assert.True(hud.GetData<int>(Match3Keys.HudUpdateCount) > 0);
    }

    [Fact]
    public void SpawnSpecial_MountsSpecialStrategyAndDetonatesOnSwap()
    {
        using var host = CreateMatch3Host();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive,
            JsonSerializer.Serialize(new SpawnSpecialRequest(3, 3, "color_bomb")));
        board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive,
            JsonSerializer.Serialize(new SpawnSpecialRequest(3, 4, "bomb_3x3")));

        _ = BoardStateHelper.BuildGrid(board, out var map);
        Assert.True(map[new CellPos(3, 3)].HasStrategy(Match3Keys.SpecialColorBombStrategy));
        Assert.True(map[new CellPos(3, 4)].HasStrategy(Match3Keys.SpecialBombStrategy));

        var swapRes = board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(3, 3, 3, 4)));
        Assert.Equal("\"ok\"", swapRes);

        DriveUntilReady(host);

        Assert.True(board.GetData<int>(Match3Keys.BoardScore) >= 300);
        Assert.Equal(64, CountLiveTiles(session));
    }

    [Fact]
    public void MidCascadeSaveAndLoad_ResumesExactPhaseAndFinishesIdentically()
    {
        using var host = CreateMatch3Host();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        var (a, b) = FindSwap(board, wantMatch: true);
        board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(a.X, a.Y, b.X, b.Y)));

        // Advance just past swap completion into the 'clearing' phase!
        while (!string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseClearing, StringComparison.Ordinal))
            host.DriveFrame(0.05);

        Assert.Equal(Match3Keys.PhaseClearing, board.GetData<string>(Match3Keys.BoardPhase));

        // Save right in the middle of the clearing animation!
        host.Context.Persistence.Save.RequestSaveGame("mid_clear");
        host.DriveFrame(0.01);
        Assert.True(host.Context.Runtime.Deferred.IsPersistenceIdle);

        // Finish the uninterrupted run to record expected final score.
        DriveUntilReady(host);
        var expectedScore = board.GetData<int>(Match3Keys.BoardScore);
        var expectedMoves = board.GetData<int>(Match3Keys.BoardMoves);

        // Now reload the mid-cascade save and finish from the breakpoint!
        host.Context.Persistence.Save.RequestLoadGame("mid_clear");
        host.DriveFrame(0.0);

        var loadedSession = host.Runtime.SessionManager.ForegroundSession!;
        var loadedBoard = loadedSession.FindByName(Match3Keys.BoardEntityName)!;
        var loadedHud = loadedSession.FindByName(Match3Keys.HudEntityName)!;

        Assert.Equal(Match3Keys.PhaseClearing, loadedBoard.GetData<string>(Match3Keys.BoardPhase));
        Assert.True(loadedSession.GetSessionStateMachines().TryGet(Match3Keys.FlowMachineKey, out var sm));
        Assert.Equal((true, Match3Keys.PhaseClearing), sm!.Peek());

        DriveUntilReady(host);

        Assert.Equal(Match3Keys.PhaseReady, loadedBoard.GetData<string>(Match3Keys.BoardPhase));
        Assert.Equal(expectedScore, loadedBoard.GetData<int>(Match3Keys.BoardScore));
        Assert.Equal(expectedMoves, loadedBoard.GetData<int>(Match3Keys.BoardMoves));
        Assert.Equal(64, CountLiveTiles(loadedSession));

        // Verify observer survived Save/Load and still receives subsequent updates.
        var (a2, b2) = FindSwap(loadedBoard, wantMatch: true);
        loadedBoard.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(a2.X, a2.Y, b2.X, b2.Y)));
        DriveUntilReady(host);
        Assert.Equal(loadedBoard.GetData<int>(Match3Keys.BoardScore), loadedHud.GetData<int>(Match3Keys.HudObservedScore));
    }

    private static OrigoHost CreateMatch3Host()
    {
        var fs = new TestMemoryFileSystem();
        fs.WriteAllText("/entry/entry.json",
            """
            {
              "levels": {
                "board": { "snd_scene": "/initial/levels/board/snd_scene.json", "type": "main_menu" }
              },
              "main_menu_level": "board"
            }
            """,
            overwrite: true);

        fs.WriteAllText("/initial/levels/board/snd_scene.json",
            """
            [
              {
                "name": "board",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": ["match3.board.controller"],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": {
                  "pairs": {
                    "board.seed": { "type": "String", "data": "test-seed-42" }
                  }
                }
              },
              {
                "name": "score_hud",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": ["match3.hud.init"],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": { "pairs": {} }
              }
            ]
            """,
            overwrite: true);

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Match3Test", "0.2.0", ":3"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            AutoDiscoverStrategies = false,
            EntryConfigPath = "/entry/entry.json",
            InitialSaveRootPath = "/initial",
            SaveRootPath = "/saves"
        });

        var world = host.Runtime.SndWorld;
        world.RegisterStrategy(() => new BoardControllerStrategy());
        world.RegisterStrategy(() => new BoardTrySwapActiveStrategy());
        world.RegisterStrategy(() => new BoardSpawnSpecialActiveStrategy());
        world.RegisterStrategy(() => new BoardResetActiveStrategy());
        world.RegisterStrategy(() => new BoardDumpActiveStrategy());
        world.RegisterStrategy(() => new BoardApplySkillActiveStrategy());
        world.RegisterStrategy(() => new BoardApplyConfigActiveStrategy());
        world.RegisterStrategy(() => new BattleControllerStrategy());
        world.RegisterStrategy(() => new BattleResetActiveStrategy());
        world.RegisterStrategy(() => new BattleStartActiveStrategy());
        world.RegisterStrategy(() => new BattleReturnMenuActiveStrategy());
        world.RegisterStrategy(() => new BattleEnterEndlessActiveStrategy());
        world.RegisterStrategy(() => new AugmentPickActiveStrategy());
        world.RegisterStrategy(() => new AugmentRerollActiveStrategy());
        world.RegisterStrategy(() => new AugmentCastSkillActiveStrategy());
        world.RegisterStrategy(() => new FlowPushStrategy());
        world.RegisterStrategy(() => new FlowPopStrategy());
        world.RegisterStrategy(() => new ScoreWatcherObserverStrategy());
        world.RegisterStrategy(() => new HudInitStrategy());
        world.RegisterStrategy(() => new SpecialLineHStrategy());
        world.RegisterStrategy(() => new SpecialLineVStrategy());
        world.RegisterStrategy(() => new SpecialBombStrategy());
        world.RegisterStrategy(() => new SpecialColorBombStrategy());

        host.Bootstrap();
        host.DriveFrame(0);
        return host;
    }

    private static void DriveUntilReady(OrigoHost host, int maxFrames = 400)
    {
        for (var i = 0; i < maxFrames; i++)
        {
            host.DriveFrame(0.05);
            var board = host.Runtime.SessionManager.ForegroundSession!.FindByName(Match3Keys.BoardEntityName)!;
            if (string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
                return;
        }

        throw new TimeoutException("Board did not return to ready phase within frame budget.");
    }

    private static int CountLiveTiles(Origo.Core.Abstractions.Lifecycle.ISessionRun session)
    {
        var count = 0;
        foreach (var e in session.GetEntities())
            if (!e.IsPendingKill && e.TryGetData<string>(Match3Keys.TileKind).value == "tile")
                count++;
        return count;
    }

    private static (CellPos A, CellPos B) FindSwap(ISndEntity board, bool wantMatch)
    {
        var grid = BoardStateHelper.BuildGrid(board, out _);
        var w = grid.GetLength(0);
        var h = grid.GetLength(1);
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                if (x + 1 < w)
                {
                    var a = new CellPos(x, y);
                    var b = new CellPos(x + 1, y);
                    if (CheckSwapMatches(grid, a, b) == wantMatch)
                        return (a, b);
                }

                if (y + 1 < h)
                {
                    var a = new CellPos(x, y);
                    var b = new CellPos(x, y + 1);
                    if (CheckSwapMatches(grid, a, b) == wantMatch)
                        return (a, b);
                }
            }
        }

        throw new InvalidOperationException($"No swap found with wantMatch={wantMatch}.");
    }

    private static bool CheckSwapMatches(TileCell?[,] grid, CellPos a, CellPos b)
    {
        var clone = (TileCell?[,])grid.Clone();
        (clone[a.X, a.Y], clone[b.X, b.Y]) = (clone[b.X, b.Y], clone[a.X, a.Y]);
        return MatchResolver.Resolve(clone, a, b).HasMatches;
    }
}
