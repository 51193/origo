using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Logging;
using Origo.Core.Snd.Strategy;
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
[Collection("Match3Host")]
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
        Assert.True(host.Context.Runtime.IsPersistenceIdle);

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
        Assert.True(loadedSession.SessionStateMachines.TryGet(Match3Keys.FlowMachineKey, out var sm));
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

    [Fact]
    public void ValidSwap_EnteringFallingPhase_StationaryTilesHaveFromEqualToGrid()
    {
        using var host = CreateMatch3Host();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        // Set up a deterministic horizontal swap (1,3) <-> (2,3) that forms a vertical 3-match
        // in column 1 at y=2,3,4 while leaving the swapped-out tile at (2,3) untouched!
        BoardStateHelper.BuildGrid(board, out var map);
        map[new CellPos(1, 2)].SetData(Match3Keys.TileColor, 0);
        map[new CellPos(1, 4)].SetData(Match3Keys.TileColor, 0);
        map[new CellPos(1, 3)].SetData(Match3Keys.TileColor, 1);
        map[new CellPos(2, 3)].SetData(Match3Keys.TileColor, 0);
        // Ensure (2,2), (2,4), (3,3) do not accidentally match color 1 so (2,3) stays untouched.
        map[new CellPos(2, 2)].SetData(Match3Keys.TileColor, 2);
        map[new CellPos(2, 4)].SetData(Match3Keys.TileColor, 3);
        map[new CellPos(3, 3)].SetData(Match3Keys.TileColor, 4);

        board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(1, 3, 2, 3)));

        // Advance frame by frame until the board enters PhaseFalling.
        var enteredFalling = false;
        for (var i = 0; i < 120; i++)
        {
            host.DriveFrame(0.05);
            var phase = board.GetData<string>(Match3Keys.BoardPhase);
            if (string.Equals(phase, Match3Keys.PhaseFalling, StringComparison.Ordinal))
            {
                enteredFalling = true;
                break;
            }
        }

        Assert.True(enteredFalling, "Board should enter falling phase after a valid swap clears tiles.");

        // During PhaseFalling, tiles may only fall vertically (FromX == GridX, FromY >= GridY).
        // A stale horizontal FromX != GridX from the prior swap causes an untouched neighbor to jump!
        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            if (!entity.TryGetData<string>(Match3Keys.TileKind, out var kind)
                || !string.Equals(kind, "tile", StringComparison.Ordinal))
                continue;

            var gx = entity.GetData<int>(Match3Keys.TileGridX);
            var gy = entity.GetData<int>(Match3Keys.TileGridY);
            var fx = entity.GetData<int>(Match3Keys.TileFromX);
            var fy = entity.GetData<int>(Match3Keys.TileFromY);

            Assert.Equal(gx, fx);
            Assert.True(fy >= gy, $"Tile at ({gx},{gy}) had stale FromY={fy} < GridY={gy} when entering PhaseFalling.");
        }
    }

    [Fact]
    public void BoardExpandDuringClearingPhase_DoesNotSpawnDuplicateGhostTiles()
    {
        using var host = CreateMatch3Host();
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        var (a, b) = FindSwap(board, wantMatch: true);
        board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(a.X, a.Y, b.X, b.Y)));

        // Advance right up to the end of PhaseClearing (the exact window when an Augment Draft
        // pauses the game on kill and the player picks Board Expand 9x9).
        while (!string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseClearing, StringComparison.Ordinal))
            host.DriveFrame(0.05);

        // Fast-forward near the end of clearing so the very next DriveFrame triggers CompleteClearPhase.
        board.SetData(Match3Keys.BoardPhaseTimer, Match3Keys.ClearDuration);

        // Expand board from 8x8 -> 9x9 between frames (just like a UI AugmentPick click).
        board.InvokeStrategy(Match3Keys.BoardApplyConfigActive,
            JsonSerializer.Serialize(new BoardConfigRequest(9, Match3Keys.DefaultColorCount)));

        DriveUntilReady(host);

        Assert.Equal(9, board.GetData<int>(Match3Keys.BoardWidth));
        Assert.Equal(9, board.GetData<int>(Match3Keys.BoardHeight));
        Assert.Equal(81, CountLiveTiles(session));

        var seen = new System.Collections.Generic.HashSet<CellPos>();
        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            if (!entity.TryGetData<string>(Match3Keys.TileKind, out var kind)
                || !string.Equals(kind, "tile", StringComparison.Ordinal))
                continue;

            var pos = new CellPos(entity.GetData<int>(Match3Keys.TileGridX), entity.GetData<int>(Match3Keys.TileGridY));
            Assert.True(seen.Add(pos), $"Duplicate ghost tile detected at ({pos.X},{pos.Y}) after board expansion!");
        }
    }

    [Fact]
    public void PerSlotIndependentReroll_OnlyConsumesTargetSlotAndResetsNextDraft()
    {
        using var host = CreateMatch3Host(includeBattle: true);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;

        battle.InvokeStrategy(Match3Keys.BattleStartActive);

        var initialChoices = battle.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var initChoicesList) && !initChoicesList.Items.IsDefault
            ? initChoicesList.Items
            : [];
        var initialRerolls = AugmentCatalog.DeserializeIntList(
            battle.TryGetData<string>(Match3Keys.AugmentsSlotRerollsJson, out var initRerollsJson) ? initRerollsJson : null);

        Assert.Equal(3, initialChoices.Length);
        Assert.Equal([1, 1, 1], initialRerolls);

        // Reroll slot 1 independently: slot 0 and slot 2 must stay untouched with 1 reroll remaining!
        battle.InvokeStrategy(Match3Keys.AugmentRerollActive, JsonSerializer.Serialize(new AugmentRerollRequest(1)));

        var afterChoices = battle.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var afterChoicesList) && !afterChoicesList.Items.IsDefault
            ? afterChoicesList.Items
            : [];
        var afterRerolls = AugmentCatalog.DeserializeIntList(
            battle.TryGetData<string>(Match3Keys.AugmentsSlotRerollsJson, out var afterRerollsJson) ? afterRerollsJson : null);

        Assert.Equal(initialChoices[0], afterChoices[0]);
        Assert.NotEqual(initialChoices[1], afterChoices[1]);
        Assert.Equal(initialChoices[2], afterChoices[2]);
        Assert.Equal([1, 0, 1], afterRerolls);

        // Attempting to reroll exhausted slot 1 again must fail and leave choices unchanged.
        var secondRes = battle.InvokeStrategy(Match3Keys.AugmentRerollActive, JsonSerializer.Serialize(new AugmentRerollRequest(1)));
        Assert.Contains("err:", secondRes?.ToString() ?? string.Empty);
    }

    [Fact]
    public void BlackMarketShop_BuyLockEvolveAndAdvanceStageWorkEndToEnd()
    {
        using var host = CreateMatch3Host(includeBattle: true);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;

        // Pick opening augment so battle runs cleanly.
        battle.InvokeStrategy(Match3Keys.BattleStartActive);
        var choices = battle.GetData(Match3Keys.AugmentsPendingChoicesKey).Items;
        battle.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(choices[0])));

        // Simulate clearing Stage 1 -> triggers post-stage gold reward & opens Black Market Shop!
        battle.SetData(Match3Keys.BattleStageSpawned, battle.GetData<int>(Match3Keys.BattleStageQuota));
        battle.SetData(Match3Keys.BattleEnemiesJson, "[]");
        host.DriveFrame(0.05);

        Assert.True(battle.GetData<bool>(Match3Keys.BattleShopOpen));
        Assert.True(battle.GetData<int>(Match3Keys.BattleGold) > 15);

        // Toggle lock on first stocked offer and verify it persists in its exact fixed shelf bay across reroll.
        battle.SetData(Match3Keys.BattleGold, 100);
        var offersBefore = battle.GetData(Match3Keys.BattleShopOffersKey).Items;
        Assert.InRange(offersBefore.Length, 4, ArsenalCatalog.ShopShelfTotalSlots);
        Assert.All(offersBefore, o => Assert.InRange(o.SlotIndex, 0, ArsenalCatalog.ShopShelfTotalSlots - 1));
        var lockedItemId = offersBefore[0].ItemId;
        var lockedSlotIndex = offersBefore[0].SlotIndex;
        battle.InvokeStrategy(Match3Keys.ShopToggleLockActive, JsonSerializer.Serialize(new ShopLockRequest(0)));
        battle.InvokeStrategy(Match3Keys.ShopRerollActive);
        var offersAfter = battle.GetData(Match3Keys.BattleShopOffersKey).Items;
        var persisted = offersAfter.FirstOrDefault(o => o.SlotIndex == lockedSlotIndex);
        Assert.NotNull(persisted);
        Assert.Equal(lockedItemId, persisted.ItemId);
        Assert.True(persisted.Locked);

        // Evolve Lv.5 weapon paired with silver_quiver via Blood-Moon Forge!
        battle.SetData(Match3Keys.BattleWeaponsKey, new OwnedWeaponList([new OwnedWeaponState { Id = "silver_crossbow", Level = 5 }]));
        battle.SetData(Match3Keys.BattleAccessoriesKey, new StringIdList(["silver_quiver"]));
        battle.InvokeStrategy(Match3Keys.ShopEvolveActive, JsonSerializer.Serialize(new ShopEvolveRequest("silver_crossbow")));
        var weapons = battle.GetData(Match3Keys.BattleWeaponsKey).Items;
        Assert.True(weapons[0].Evolved);

        // Proceed to Stage 2 cleanly.
        battle.InvokeStrategy(Match3Keys.ShopNextStageActive);
        Assert.False(battle.GetData<bool>(Match3Keys.BattleShopOpen));
        Assert.Equal(2, battle.GetData<int>(Match3Keys.BattleStage));
    }

    [Fact]
    public void RollShopOffers_UsesFixed12BayGridWithVariableStockCounts()
    {
        var counts = new HashSet<int>();
        for (var seed = 1; seed <= 25; seed++)
        {
            var rng = new Random(seed * 97);
            var offers = ArsenalCatalog.RollShopOffers(
                [], [new OwnedWeaponState { Id = "silver_crossbow", Level = 1 }], [], [],
                ArsenalCatalog.DefaultMaxMercenaries, 3, 5, 1f, max => rng.Next(max));

            Assert.InRange(offers.Length, 4, ArsenalCatalog.ShopShelfTotalSlots);
            Assert.Equal(offers.Length, offers.Select(static o => o.SlotIndex).Distinct().Count());
            Assert.All(offers, o => Assert.InRange(o.SlotIndex, 0, ArsenalCatalog.ShopShelfTotalSlots - 1));
            counts.Add(offers.Length);
        }

        // Across 25 rolls, stock count must vary naturally (more or fewer items per visit).
        Assert.True(counts.Count >= 3, $"Expected variable stock counts across rolls, got [{string.Join(",", counts)}].");
    }

    [Fact]
    public void ShopBuy_SanctumElixirAtFullHpReinforcesMaxHp()
    {
        using var host = CreateMatch3Host(includeBattle: true);
        var battle = host.Runtime.SessionManager.ForegroundSession!.FindByName(Match3Keys.BattleEntityName)!;
        battle.SetData(Match3Keys.BattleShopOpen, true);
        battle.SetData(Match3Keys.BattleGold, 50);
        battle.SetData(Match3Keys.BattleSanctumHp, 5);
        battle.SetData(Match3Keys.BattleSanctumMaxHp, 5);
        battle.SetData(Match3Keys.BattleShopOffersKey, new ShopOfferList(
        [
            new ShopOfferState { SlotIndex = 9, Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = 12 }
        ]));

        var res = battle.InvokeStrategy(Match3Keys.ShopBuyActive, JsonSerializer.Serialize(new ShopBuyRequest(0)));
        Assert.Equal("\"ok\"", res?.ToString());
        Assert.Equal(38, battle.GetData<int>(Match3Keys.BattleGold));
        Assert.Equal(6, battle.GetData<int>(Match3Keys.BattleSanctumHp));
        Assert.Equal(6, battle.GetData<int>(Match3Keys.BattleSanctumMaxHp));
    }

    [Fact]
    public void AugmentCastSkill_WhenBoardRejectsOutOfBoundsTarget_DoesNotConsumeCooldown_AndVisualBarrierNotSerialized()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateMatch3Host(includeBattle: true, fs: fs);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        // Start battle, equip pinpoint bomb with 0 cooldown, and target an out-of-bounds cell.
        battle.InvokeStrategy(Match3Keys.BattleStartActive, "{}");
        var skills = new List<ActiveSkillSlotState>
        {
            new() { SkillId = "active_pinpoint_bomb", CooldownRemaining = 0f, MaxCooldown = 12f }
        };
        battle.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));

        var castResult = battle.InvokeStrategy(
            Match3Keys.AugmentCastSkillActive,
            new CastSkillRequest("active_pinpoint_bomb", -1, -1));
        Assert.True(ActiveStrategyResults.TryGetError(castResult, out _));

        var afterSkills = AugmentCatalog.DeserializeActiveSkills(
            battle.GetData<string>(Match3Keys.AugmentsActiveSkillsJson));
        Assert.Equal(0f, afterSkills[0].CooldownRemaining);

        // Transient visual barrier must stay in memory and never leak into persisted snd_scene.json.
        board.SetTransient(Match3Keys.BoardVisualBarrierEnabled, true);
        board.SetTransient(Match3Keys.BoardVisualBusy, true);
        host.Context.Persistence.Save.RequestSaveGame("transient_check");
        host.DriveFrame(0.016);

        var sceneJson = fs.ReadAllText("/saves/save_transient_check/level_board/snd_scene.json");
        Assert.DoesNotContain(Match3Keys.BoardVisualBarrierEnabled, sceneJson, StringComparison.Ordinal);
        Assert.DoesNotContain(Match3Keys.BoardVisualBusy, sceneJson, StringComparison.Ordinal);
    }

    private static OrigoHost CreateMatch3Host(bool includeBattle = false, MemoryFileSystem? fs = null)
    {
        fs ??= new MemoryFileSystem();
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

        var battleJson = includeBattle
            ? """
              ,
              {
                "name": "battle",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": ["match3.battle.controller"],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": { "pairs": {} }
              }
            """
            : string.Empty;

        fs.WriteAllText("/initial/levels/board/snd_scene.json",
            $$"""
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
              }{{battleJson}}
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
            SaveRootPath = "/saves",
            ConfigureStartupRegistry = (mapping, converters) =>
                Origo.Core.Snd.Metadata.SndDataModelRegistration.RegisterFromAssembly(
                    typeof(StageRewardSummary).Assembly, mapping, converters)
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
        world.RegisterStrategy(() => new BattleTogglePauseActiveStrategy());
        world.RegisterStrategy(() => new BattleToggleAutoCastActiveStrategy());
        world.RegisterStrategy(() => new BattleEnterEndlessActiveStrategy());
        world.RegisterStrategy(() => new AugmentPickActiveStrategy());
        world.RegisterStrategy(() => new AugmentRerollActiveStrategy());
        world.RegisterStrategy(() => new AugmentCastSkillActiveStrategy());
        world.RegisterStrategy(() => new ShopBuyActiveStrategy());
        world.RegisterStrategy(() => new ShopRerollActiveStrategy());
        world.RegisterStrategy(() => new ShopToggleLockActiveStrategy());
        world.RegisterStrategy(() => new ShopEvolveActiveStrategy());
        world.RegisterStrategy(() => new ShopCycleMercWingActiveStrategy());
        world.RegisterStrategy(() => new ShopNextStageActiveStrategy());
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
            if (!e.IsPendingKill && e.TryGetData<string>(Match3Keys.TileKind, out var kind) && kind == "tile")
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

    [Fact]
    public void StageRewardSummary_PersistsAcrossSaveAndLoadViaSndDataModel()
    {
        var fs = new MemoryFileSystem();
        var expected = new StageRewardSummary
        {
            ClearedStage = 3,
            BaseBounty = 28,
            ScoreBonus = 14,
            NoHitBonus = 10,
            InterestBonus = 5
        };

        using (var host = CreateMatch3Host(includeBattle: true, fs: fs))
        {
            var battle = host.Runtime.SessionManager.ForegroundSession!.FindByName(Match3Keys.BattleEntityName)!;
            battle.SetData(Match3Keys.BattleLastRewardKey, expected);

            host.Context.Persistence.Save.RequestSaveGame("reward_slot");
            host.DriveFrame(0.016);
        }

        using (var reloaded = CreateMatch3Host(includeBattle: true, fs: fs))
        {
            reloaded.Context.Persistence.Save.RequestLoadGame("reward_slot");
            reloaded.DriveFrame(0.016);

            var battle = reloaded.Runtime.SessionManager.ForegroundSession!.FindByName(Match3Keys.BattleEntityName)!;
            Assert.True(battle.TryGetData(Match3Keys.BattleLastRewardKey, out var actual));
            Assert.Equal(expected, actual);
            Assert.Equal(57, actual!.TotalEarned);
        }
    }

    [Fact]
    public void ColdCollections_PersistAcrossSaveAndLoadViaSndDataModel()
    {
        var fs = new MemoryFileSystem();
        var expectedOffers = new ShopOfferList(
        [
            new ShopOfferState { SlotIndex = 0, Kind = ShopOfferKind.Weapon, ItemId = "holy_water", Cost = 15, Locked = true },
            new ShopOfferState { SlotIndex = 9, Kind = ShopOfferKind.SanctumHeal, ItemId = "sanctum_elixir", Cost = 12, WaxSealed = true }
        ]);
        var expectedWeapons = new OwnedWeaponList(
        [
            new OwnedWeaponState { Id = "silver_crossbow", Level = 4, Evolved = true }
        ]);
        var expectedAccessories = new StringIdList(["silver_quiver", "alchemy_tar"]);
        var expectedOwnedAugs = new StringIdList(["sharp_blade", "topaz_gold"]);
        var expectedPendingAugs = new StringIdList(["combo_mastery_1", "lucky_crit"]);
        var expectedWaves = new ClearWaveList(
        [
            new ClearWave
            {
                Cells = [new CellPos(1, 2), new CellPos(2, 2)],
                Triggers =
                [
                    new ClearWaveTrigger
                    {
                        X = 1,
                        Y = 2,
                        Kind = SpecialKind.ColorBomb,
                        TargetColor = 3,
                        TargetCells = [new CellPos(4, 5)]
                    }
                ],
                Duration = 0.72f,
                Points = 180,
                ScoreDispatched = true
            }
        ]);

        using (var host = CreateMatch3Host(includeBattle: true, fs: fs))
        {
            var session = host.Runtime.SessionManager.ForegroundSession!;
            var board = session.FindByName(Match3Keys.BoardEntityName)!;
            var battle = session.FindByName(Match3Keys.BattleEntityName)!;
            battle.SetData(Match3Keys.BattleShopOffersKey, expectedOffers);
            battle.SetData(Match3Keys.BattleWeaponsKey, expectedWeapons);
            battle.SetData(Match3Keys.BattleAccessoriesKey, expectedAccessories);
            battle.SetData(Match3Keys.AugmentsOwnedKey, expectedOwnedAugs);
            battle.SetData(Match3Keys.AugmentsPendingChoicesKey, expectedPendingAugs);
            board.SetData(Match3Keys.BoardClearWavesKey, expectedWaves);

            host.Context.Persistence.Save.RequestSaveGame("cold_models_slot");
            host.DriveFrame(0.016);
        }

        using (var reloaded = CreateMatch3Host(includeBattle: true, fs: fs))
        {
            reloaded.Context.Persistence.Save.RequestLoadGame("cold_models_slot");
            reloaded.DriveFrame(0.016);

            var session = reloaded.Runtime.SessionManager.ForegroundSession!;
            var board = session.FindByName(Match3Keys.BoardEntityName)!;
            var battle = session.FindByName(Match3Keys.BattleEntityName)!;
            Assert.Equal(expectedOffers, battle.GetData(Match3Keys.BattleShopOffersKey));
            Assert.Equal(expectedWeapons, battle.GetData(Match3Keys.BattleWeaponsKey));
            Assert.Equal(expectedAccessories, battle.GetData(Match3Keys.BattleAccessoriesKey));
            Assert.Equal(expectedOwnedAugs, battle.GetData(Match3Keys.AugmentsOwnedKey));
            Assert.Equal(expectedPendingAugs, battle.GetData(Match3Keys.AugmentsPendingChoicesKey));
            Assert.Equal(expectedWaves, board.GetData(Match3Keys.BoardClearWavesKey));
            Assert.True(BoardStateHelper.IsDraftPending(battle));
            Assert.True(BoardStateHelper.GetAugmentStats(battle).TopazGoldPerClear > 0);
        }
    }
}
