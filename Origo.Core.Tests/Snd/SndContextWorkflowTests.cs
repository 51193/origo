using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Serialization;
using Origo.Core.Runtime.Console;
using Origo.Core.Save;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// 1. SndContext save / load / continue workflows
// ─────────────────────────────────────────────────────────────────────────────

public class SndContextWorkflowTests
{
    /// <summary>Helper: seed a complete save snapshot under root/save_{saveId}/.</summary>
    private static void SeedSaveSnapshot(
        MemoryFileSystem fs,
        string root,
        string saveId,
        string activeLevelId,
        string progressJson = """{"origo.session_topology":{"type":"String","data":"__foreground__=default=false"}}""")
    {
        var saveDir = $"{root}/save_{saveId}";
        var levelDir = $"{saveDir}/level_{activeLevelId}";
        fs.SeedFile($"{saveDir}/progress.json", progressJson);
        fs.SeedFile($"{saveDir}/progress_state_machines.json", """{"machines":[]}""");
        fs.SeedFile($"{levelDir}/snd_scene.json", "[]");
        fs.SeedFile($"{levelDir}/session.json", "{}");
        fs.SeedFile($"{levelDir}/session_state_machines.json", """{"machines":[]}""");
    }

    private static void SeedInitialSave(MemoryFileSystem fs, string initialRoot, string levelId = "default")
    {
        var saveDir = $"{initialRoot}/save_000";
        var levelDir = $"{saveDir}/level_{levelId}";
        fs.SeedFile($"{saveDir}/progress.json",
            $$$"""{"origo.session_topology":{"type":"String","data":"__foreground__={{{levelId}}}=false"}}""");
        fs.SeedFile($"{saveDir}/progress_state_machines.json", """{"machines":[]}""");
        fs.SeedFile($"{levelDir}/snd_scene.json", "[]");
        fs.SeedFile($"{levelDir}/session.json", "{}");
        fs.SeedFile($"{levelDir}/session_state_machines.json", """{"machines":[]}""");
    }

    // ── ListSaves ──

    [Fact]
    public void ListSaves_ReturnsEmptyWhenNoSaves()
    {
        var ctx = CreateContext(out _, out _);
        var saves = ctx.Save.ListSaves();
        Assert.Empty(saves);
    }

    [Fact]
    public void ListSaves_ReturnsSaveIds()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "abc", "default");
        var saves = ctx.Save.ListSaves();
        Assert.Contains("abc", saves);
    }

    [Fact]
    public void ListSavesWithMetaData_ReturnsEmptyWhenNoSaves()
    {
        var ctx = CreateContext(out _, out _);
        var saves = ctx.Save.ListSavesWithMetaData();
        Assert.Empty(saves);
    }

    // ── DeleteSave ──

    [Fact]
    public void DeleteSave_RemovesInactiveSlot()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "slot_a", "default");
        SeedSaveSnapshot(fs, "root", "slot_b", "default");
        Assert.Contains("slot_a", ctx.Save.ListSaves());

        ctx.Save.DeleteSave("slot_a");

        Assert.DoesNotContain("slot_a", ctx.Save.ListSaves());
        Assert.Contains("slot_b", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_MainMenuProgressRun_DoesNotBlockMatchingRealSlot()
    {
        // The main-menu ProgressRun uses SndDefaults.InitialSaveId as its
        // working id, but it has not loaded or created a real save slot. A
        // real snapshot with the same id must therefore be deletable; only the
        // active SaveId, a real run's backing save, and running or pending
        // persistence requests protect.
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);
        SeedSaveSnapshot(fs, "root", "000", "default");
        Assert.Contains("000", ctx.Save.ListSaves());

        var ex = Record.Exception(() => ctx.Save.DeleteSave("000"));

        Assert.Null(ex);
        Assert.DoesNotContain("000", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_MissingSlot_Throws()
    {
        var ctx = CreateContext(out _, out _);

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("missing"));

        Assert.Contains("missing", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DeleteSave_ActiveSave_Throws()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "active_slot", "default");
        ctx.StateFacet.SystemBlackboard.SetValue(WellKnownKeys.ActiveSaveId, "active_slot");

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("active_slot"));

        Assert.Contains("active", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("active_slot", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_ActiveSaveMixedCase_Throws()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "active_slot", "default");
        ctx.StateFacet.SystemBlackboard.SetValue(WellKnownKeys.ActiveSaveId, "Active_Slot");

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("active_slot"));

        Assert.Contains("active", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("active_slot", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_LoadedSaveAfterContinueTargetChange_Throws()
    {
        // Changing the continue target must not make the save backing the
        // running progress run deletable.
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "slot_a", "default");
        SeedSaveSnapshot(fs, "root", "slot_b", "default");
        ctx.Save.RequestLoadGame("slot_a");
        ctx.FlushFrame();
        ctx.Save.SetContinueTarget("slot_b");

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("slot_a"));

        Assert.Contains("progress run", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("slot_a", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_SyntheticRunSavedSlotAfterContinueTargetChange_Throws()
    {
        // A synthetic initial/main-menu run that saves to a real slot now has
        // a real backing snapshot; changing the continue target must not make
        // that slot deletable.
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);
        ctx.Save.RequestSaveGame("created");
        ctx.FlushFrame();
        ctx.Save.SetContinueTarget("other");

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("created"));

        Assert.Contains("progress run", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("created", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_InactiveSlotAfterLoad_Removes()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "slot_a", "default");
        SeedSaveSnapshot(fs, "root", "slot_c", "default");
        ctx.Save.RequestLoadGame("slot_a");
        ctx.FlushFrame();

        ctx.Save.DeleteSave("slot_c");

        Assert.DoesNotContain("slot_c", ctx.Save.ListSaves());
        Assert.Contains("slot_a", ctx.Save.ListSaves());
    }

    [Fact]
    public void DeleteSave_LegacyCaseVariantSlot_ThrowsMigrationError()
    {
        var ctx = CreateContext(out var fs, out _);
        fs.CreateDirectory("root/save_Legacy");

        var ex = Assert.Throws<ArgumentException>(() => ctx.Save.DeleteSave("legacy"));

        Assert.Contains("case", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(fs.DirectoryExists("root/save_Legacy"));
    }

    [Fact]
    public void RequestLoadAndContinue_LegacyCaseVariantSlot_ThrowMigrationError()
    {
        var ctx = CreateContext(out var fs, out _);
        fs.CreateDirectory("root/save_Legacy");

        Assert.Throws<ArgumentException>(() => ctx.Save.RequestLoadGame("legacy"));
        Assert.Throws<ArgumentException>(() => ctx.Save.SetContinueTarget("legacy"));
        Assert.Throws<ArgumentException>(() => ctx.Save.RequestSaveGame("legacy"));
    }

    [Fact]
    public void DeleteSave_PendingPersistenceRequest_Throws()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);
        SeedSaveSnapshot(fs, "root", "other_slot", "default");
        Assert.Contains("other_slot", ctx.Save.ListSaves());
        ctx.Save.RequestSaveGame("pending_slot");

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("other_slot"));

        Assert.Contains("pending", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("other_slot", ctx.Save.ListSaves());

        ctx.FlushFrame();
    }

    // ── RequestSaveGame ──

    [Fact]
    public void Shutdown_ClearsProgressAndCurrent_IsIdempotentAndRejectsBootstrap()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);
        fs.SeedFile("root/current/shutdown_probe.txt", "probe");
        Assert.NotNull(ctx.StateFacet.ProgressBlackboard);
        Assert.True(fs.DirectoryExists("root/current"));

        ctx.Shutdown();

        Assert.Null(ctx.StateFacet.ProgressBlackboard);
        Assert.False(fs.DirectoryExists("root/current"));
        ctx.Shutdown();
        Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
        Assert.Throws<InvalidOperationException>(() => ctx.Save.RequestSaveGame("after_shutdown"));
        Assert.Throws<InvalidOperationException>(() => ctx.Save.DeleteSave("after_shutdown"));
        Assert.Throws<InvalidOperationException>(() => ctx.Save.SetContinueTarget("after_shutdown"));
        Assert.Throws<InvalidOperationException>(() => ctx.Save.RequestSwitchForegroundLevel("after_shutdown"));
        Assert.Throws<InvalidOperationException>(() => ctx.Lifecycle.RequestLoadMainMenuEntrySave());
        Assert.Throws<InvalidOperationException>(() => ctx.Lifecycle.RequestLoadInitialSave());
        Assert.Throws<InvalidOperationException>(() => ctx.Lifecycle.RequestContinueGame());
    }

    [Fact]
    public void Shutdown_ConsoleClearFailure_RemainsRetryable()
    {
        var input = new ThrowingConsoleInput();
        var logger = new TestLogger();
        var runtime = TestFactory.CreateRuntime(
            logger,
            new TestSndSceneHost(),
            new TypeStringMapping(),
            new Origo.Core.Blackboard.Blackboard(),
            input,
            new ConsoleOutputChannel());
        var fs = new MemoryFileSystem();
        var ctx = new SndContext(new SndContextParameters(
            runtime,
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            "res://initial",
            "entry.json"));

        var first = Assert.Throws<InvalidOperationException>(() => ctx.Shutdown());
        Assert.Contains("console clear failed", first.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(ctx.IsBootstrapCompleted);

        input.ThrowOnClear = false;
        ctx.Shutdown();
        Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
    }

    [Fact]
    public void Shutdown_Retry_ConsoleClearQueuesRequest_CancelsItBeforeCommittingTerminalState()
    {
        var input = new QueueingConsoleInput();
        var logger = new TestLogger();
        var runtime = TestFactory.CreateRuntime(
            logger,
            new TestSndSceneHost(),
            new TypeStringMapping(),
            new Origo.Core.Blackboard.Blackboard(),
            input,
            new ConsoleOutputChannel());
        var fs = new MemoryFileSystem();
        var ctx = new SndContext(new SndContextParameters(
            runtime,
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            "res://initial",
            "entry.json"));
        input.Context = ctx;

        // First attempt fails on the console clear and leaves the cleanup
        // retryable.
        var first = Assert.Throws<InvalidOperationException>(() => ctx.Shutdown());
        Assert.Contains("console clear failed", first.Message, StringComparison.OrdinalIgnoreCase);

        // The retry's console clear verifies public persistence requests fail fast
        // while cleanup is pending, and enqueues tracked deferred work that the
        // retry must cancel before committing terminal state.
        input.ThrowOnClear = false;
        input.QueueSaveOnClear = true;
        ctx.Shutdown();

        Assert.True(input.PublicSaveRejectedWhileCleanupPending);
        Assert.False(input.QueuedDeferredActionRan);
        Assert.Equal(0, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());
        Assert.True(ctx.RuntimeFacet.IsPersistenceIdle);
        Assert.False(fs.DirectoryExists("root/save_queued_by_console_clear"));
        Assert.Null(Record.Exception(() => ctx.FlushFrame()));
        Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
    }

    private sealed class ThrowingConsoleInput : IConsoleInputSource
    {
        public bool ThrowOnClear { get; set; } = true;

        public bool TryDequeueCommand([NotNullWhen(true)] out string? line)
        {
            line = null;
            return false;
        }

        public void Enqueue(string line)
        {
        }

        public void Clear()
        {
            if (ThrowOnClear)
                throw new InvalidOperationException("console clear failed");
        }
    }

    private sealed class QueueingConsoleInput : IConsoleInputSource
    {
        public bool ThrowOnClear { get; set; } = true;
        public bool QueueSaveOnClear { get; set; }
        public bool PublicSaveRejectedWhileCleanupPending { get; private set; }
        public bool QueuedDeferredActionRan { get; private set; }
        public SndContext? Context { get; set; }

        public bool TryDequeueCommand([NotNullWhen(true)] out string? line)
        {
            line = null;
            return false;
        }

        public void Enqueue(string line)
        {
        }

        public void Clear()
        {
            if (ThrowOnClear)
                throw new InvalidOperationException("console clear failed");
            if (QueueSaveOnClear)
            {
                try
                {
                    Context!.Save.RequestSaveGame("queued_by_console_clear");
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("cleanup is pending", StringComparison.Ordinal))
                {
                    PublicSaveRejectedWhileCleanupPending = true;
                }

                Context!.Runtime.EnqueueSystemDeferred(() => QueuedDeferredActionRan = true);
            }
        }
    }

    [Fact]
    public void RequestSaveGame_ThrowsOnEmptyId()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Throws<ArgumentException>(() => ctx.Save.RequestSaveGame(""));
    }

    [Fact]
    public void RequestSaveGame_ThrowsOnNullId()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Throws<ArgumentException>(() => ctx.Save.RequestSaveGame(null!));
    }

    [Fact]
    public void RequestSaveGame_PersistsAndSetsActiveSaveSlot()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        ctx.Save.RequestSaveGame("slot_01");
        ctx.FlushFrame();

        Assert.True(fs.FileExists("root/save_slot_01/progress.json"));
        var (found, saveId) = ctx.StateFacet.SystemBlackboard.TryGet<string>(WellKnownKeys.ActiveSaveId);
        Assert.True(found);
        Assert.Equal("slot_01", saveId);
    }

    [Fact]
    public void RequestSaveGame_IncrementsThenDecrementsPendingCount()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        ctx.Save.RequestSaveGame("slot_02");
        // Before flush, count should be > 0
        Assert.True(ctx.RuntimeFacet.GetPendingPersistenceRequestCount() > 0);
        ctx.FlushFrame();
        Assert.Equal(0, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());
    }

    // ── RequestSaveGameAuto ──

    [Fact]
    public void RequestSaveGameAuto_WithExplicitId_UsesIt()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        var effectiveId = ctx.Save.RequestSaveGameAuto("my_auto");
        Assert.Equal("my_auto", effectiveId);
        ctx.FlushFrame();
        Assert.True(fs.FileExists("root/save_my_auto/progress.json"));
    }

    [Fact]
    public void RequestSaveGameAuto_WithNullId_GeneratesTimestamp()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        var effectiveId = ctx.Save.RequestSaveGameAuto();
        Assert.False(string.IsNullOrWhiteSpace(effectiveId));
        // Should be parseable as a long (unix timestamp ms)
        Assert.True(long.TryParse(effectiveId, out _));
        ctx.FlushFrame();
    }

    // ── RequestLoadGame ──

    [Fact]
    public void RequestLoadGame_ThrowsOnEmptyId()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Throws<ArgumentException>(() => ctx.Save.RequestLoadGame(""));
    }

    [Fact]
    public void RequestLoadGame_ThrowsOnNullId()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Throws<ArgumentException>(() => ctx.Save.RequestLoadGame(null!));
    }

    [Fact]
    public void RequestLoadGame_LoadsSaveAndRestoresProgress()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "save1", "default");

        ctx.Save.RequestLoadGame("save1");
        ctx.FlushFrame();

        Assert.NotNull(ctx.StateFacet.ProgressBlackboard);
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession);
        var (found, saveId) = ctx.StateFacet.SystemBlackboard.TryGet<string>(WellKnownKeys.ActiveSaveId);
        Assert.True(found);
        Assert.Equal("save1", saveId);
    }

    [Fact]
    public void RequestLoadGame_IncrementsThenDecrementsPendingCount()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "save2", "default");

        ctx.Save.RequestLoadGame("save2");
        Assert.True(ctx.RuntimeFacet.GetPendingPersistenceRequestCount() > 0);
        ctx.FlushFrame();
        Assert.Equal(0, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());
    }

    // ── HasContinueData / SetContinueTarget / RequestContinueGame ──

    [Fact]
    public void HasContinueData_FalseWhenNoTargetSet()
    {
        var ctx = CreateContext(out _, out _);
        Assert.False(ctx.Lifecycle.HasContinueData());
    }

    [Fact]
    public void SetContinueTarget_MakesHasContinueDataTrue()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "slot_x", "default");
        ctx.Save.SetContinueTarget("slot_x");
        Assert.True(ctx.Lifecycle.HasContinueData());
    }

    [Fact]
    public void HasContinueData_FalseWhenTargetSaveDoesNotExist()
    {
        var ctx = CreateContext(out _, out _);
        ctx.Save.SetContinueTarget("ghost_slot");

        Assert.False(ctx.Lifecycle.HasContinueData());
    }

    [Fact]
    public void RequestContinueGame_ReturnsFalseWhenTargetSaveDoesNotExist()
    {
        var ctx = CreateContext(out _, out _);
        ctx.Save.SetContinueTarget("ghost_slot");

        Assert.False(ctx.Lifecycle.RequestContinueGame());
    }

    [Fact]
    public void RequestContinueGame_ReturnsFalseWhenNoContinue()
    {
        var ctx = CreateContext(out _, out _);
        Assert.False(ctx.Lifecycle.RequestContinueGame());
    }

    [Fact]
    public void RequestContinueGame_ReturnsTrueAndLoadsWhenContinueSet()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "cont", "default");
        ctx.Save.SetContinueTarget("cont");

        Assert.True(ctx.Lifecycle.RequestContinueGame());
        ctx.FlushFrame();

        Assert.NotNull(ctx.StateFacet.ProgressBlackboard);
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession);
    }

    [Fact]
    public void ContinueLookup_LegacyMixedCaseActiveId_FindsRenamedLowercaseSlot()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedSaveSnapshot(fs, "root", "slot", "default");
        ctx.StateFacet.SystemBlackboard.SetValue(WellKnownKeys.ActiveSaveId, "Slot");

        Assert.True(ctx.Lifecycle.HasContinueData());
        Assert.True(ctx.Lifecycle.RequestContinueGame());
        ctx.FlushFrame();

        Assert.NotNull(ctx.StateFacet.ProgressBlackboard);
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession);
    }

    // ── RequestLoadInitialSave ──

    [Fact]
    public void RequestLoadInitialSave_LoadsFromInitialRoot()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedInitialSave(fs, "res://initial");

        ctx.Lifecycle.RequestLoadInitialSave();
        ctx.FlushFrame();

        Assert.NotNull(ctx.StateFacet.ProgressBlackboard);
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession);
        // After initial load, active save id should be cleared
        var (found, saveId) = ctx.StateFacet.SystemBlackboard.TryGet<string>(WellKnownKeys.ActiveSaveId);
        Assert.True(found);
        Assert.Equal(string.Empty, saveId);
    }

    [Fact]
    public void RequestLoadInitialSave_PayloadMount_ClearsForeignAdapterEntities()
    {
        // The shared adapter host can still hold entities before a payload load
        // (a previous session cleanup failed at RemoveAllEntities, or adapter
        // code created them). A payload mount must clear them like the empty
        // mount path does; otherwise they join the new session and are persisted
        // as phantom entities on the next save.
        var logger = new TestLogger();
        var fs = new MemoryFileSystem();
        var host = new FullMemorySndSceneHost(logger);
        var runtime = TestFactory.CreateRuntime(
            logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        host.BindWorld(runtime.SndWorld);
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(
            runtime, io, metaAccess, pathResolver, "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        host.BindContext(ctx);
        SeedInitialSave(fs, "initial");

        host.CreateEntity(new SndMetaData
        {
            Name = "foreign_remnant",
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData(),
            DataMetaData = new DataMetaData()
        });
        Assert.NotNull(host.FindByName("foreign_remnant"));

        ctx.Lifecycle.RequestLoadInitialSave();
        ctx.FlushFrame();

        var foreground = ctx.Runtime.SessionManager.ForegroundSession
            ?? throw new InvalidOperationException("Test setup failed: no foreground session after initial load.");
        Assert.Null(foreground.FindByName("foreign_remnant"));
        Assert.Empty(foreground.GetEntities());
        Assert.Null(host.FindByName("foreign_remnant"));

        // The remnant must not resurface in the next snapshot's scene payload.
        ctx.Save.RequestSaveGame("after_initial_load");
        ctx.FlushFrame();
        Assert.Contains("after_initial_load", ctx.Save.ListSaves());
        var sceneJson = fs.ReadAllText("root/save_after_initial_load/level_default/snd_scene.json");
        Assert.DoesNotContain("foreign_remnant", sceneJson, StringComparison.Ordinal);
    }

    [Fact]
    public void RequestLoadInitialSave_WithCustomInitialLevelId_UsesConfiguredLevel()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver,
            "root", "res://initial", "entry.json")
        { InitialLevelId = "my_level" });

        SeedInitialSave(fs, "res://initial", "my_level");

        ctx.Lifecycle.RequestLoadInitialSave();
        ctx.FlushFrame();

        var fg = ctx.Runtime.SessionManager.ForegroundSession;
        Assert.NotNull(fg);
        Assert.Equal("my_level", fg.LevelId);
    }

    [Fact]
    public void RequestLoadInitialSave_RestoresExtraFilesFromInitialRoot()
    {
        var ctx = CreateContext(out var fs, out _);
        SeedInitialSave(fs, "res://initial");
        fs.SeedFile("res://initial/save_000/extra/seed.json", """{"value":1}""");

        ctx.Lifecycle.RequestLoadInitialSave();
        ctx.FlushFrame();

        Assert.True(fs.FileExists("root/current/extra/seed.json"),
            "Initial-save extra/ files must be restored into current/extra/ by the initial-load workflow.");
    }

    // ── RequestSwitchForegroundLevel ──

    [Fact]
    public void RequestSwitchForegroundLevel_ThrowsOnEmptyId()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Throws<ArgumentException>(() => ctx.Save.RequestSwitchForegroundLevel(""));
    }

    [Fact]
    public void RequestSwitchForegroundLevel_SwitchesLevel()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        // Seed target level
        fs.SeedFile("root/current/level_b/snd_scene.json", "[]");
        fs.SeedFile("root/current/level_b/session.json", "{}");
        fs.SeedFile("root/current/level_b/session_state_machines.json", """{"machines":[]}""");

        ctx.Save.RequestSwitchForegroundLevel("b");
        ctx.FlushFrame();

        Assert.Equal("b", ctx.Runtime.SessionManager.ForegroundSession?.LevelId);
    }

    [Fact]
    public void RequestSwitchForegroundLevel_MainMenuSyntheticSave_IgnoresRuntimeSave000Snapshot()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        // A real save slot 000 may exist (the console permits "save 000").
        // Main-menu/initial runs use 000 as an internal working id; a level
        // switch must not read that unrelated snapshot. Corrupting its level
        // payload makes an accidental fallback fail visibly.
        SeedSaveSnapshot(fs, "root", "000", "town");
        fs.SeedFile("root/save_000/level_town/snd_scene.json", "{corrupted");

        ctx.Save.RequestSwitchForegroundLevel("town");
        var ex = Record.Exception(() => ctx.FlushFrame());

        Assert.Null(ex);
        Assert.Equal("town", ctx.Runtime.SessionManager.ForegroundSession?.LevelId);
    }

    // ── CloneTemplate ──

    [Fact]
    public void CloneTemplate_ClonesAndOverridesName()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var fs = new MemoryFileSystem();
        SeedTemplate(fs, "tmpl_a", "OriginalName");
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(),
            new Blackboard.Blackboard(), fs);
        runtime.SndWorld.LoadTemplates("maps/templates.map", logger);

        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json"));
        var cloned = ctx.Template.CloneTemplate("tmpl_a", "NewName");

        Assert.Equal("NewName", cloned.Name);
    }

    [Fact]
    public void CloneTemplate_WithoutOverrideName_KeepsOriginal()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var fs = new MemoryFileSystem();
        SeedTemplate(fs, "tmpl_b", "KeepMe");
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(),
            new Blackboard.Blackboard(), fs);
        runtime.SndWorld.LoadTemplates("maps/templates.map", logger);

        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json"));
        var cloned = ctx.Template.CloneTemplate("tmpl_b");
        Assert.Equal("KeepMe", cloned.Name);
    }

    private static void SeedTemplate(MemoryFileSystem fs, string alias, string name)
    {
        fs.SeedFile("maps/templates.map", $"{alias}: templates/{alias}.json");
        fs.SeedFile($"templates/{alias}.json",
            $$"""
              {
                "name": "{{name}}",
                "node": { "pairs": {} },
                "strategy": { "lifecycle_indices": [] },
                "data": { "pairs": {} }
              }
              """);
    }

    // ── Console API ──

    [Fact]
    public void TrySubmitConsoleCommand_ReturnsFalseForEmptyCommand()
    {
        var ctx = CreateContext(out _, out _);
        Assert.False(ctx.RuntimeFacet.TrySubmitConsoleCommand(""));
        Assert.False(ctx.RuntimeFacet.TrySubmitConsoleCommand("   "));
    }

    [Fact]
    public void TrySubmitConsoleCommand_ReturnsTrueWhenConsoleInputExists()
    {
        var ctx = CreateContextWithConsole(out _, out _, out _);
        Assert.True(ctx.RuntimeFacet.TrySubmitConsoleCommand("snd_count"));
    }

    [Fact]
    public void TrySubmitConsoleCommand_ReturnsFalseWhenNoConsoleInput()
    {
        var ctx = CreateContext(out _, out _);
        Assert.False(ctx.RuntimeFacet.TrySubmitConsoleCommand("snd_count"));
    }

    [Fact]
    public void DriveFrame_ProcessesQueuedConsoleCommands()
    {
        var ctx = CreateContextWithConsole(out _, out _, out var output);
        var received = new List<string>();
        output.Subscribe(line => received.Add(line));

        ctx.RuntimeFacet.TrySubmitConsoleCommand("snd_count");
        ((IOrigoFrameDriver)ctx.Runtime).DriveFrame(0);

        Assert.Contains(received, s => s.Contains("Snd count:"));
    }

    [Fact]
    public void SubscribeConsoleOutput_ReturnsPositiveId()
    {
        var ctx = CreateContextWithConsole(out _, out _, out _);
        var id = ctx.RuntimeFacet.SubscribeConsoleOutput(_ => { });
        Assert.True(id > 0);
    }

    [Fact]
    public void SubscribeConsoleOutput_ThrowsWhenNoChannel()
    {
        var ctx = CreateContext(out _, out _);
        var ex = Assert.Throws<InvalidOperationException>(() => ctx.RuntimeFacet.SubscribeConsoleOutput(_ => { }));
        Assert.Contains("Console", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnsubscribeConsoleOutput_RemovesSubscription()
    {
        var ctx = CreateContextWithConsole(out _, out _, out var output);
        var received = new List<string>();
        var subId = ctx.RuntimeFacet.SubscribeConsoleOutput(line => received.Add(line));
        ctx.RuntimeFacet.UnsubscribeConsoleOutput(subId);

        output.Publish("test");
        Assert.Empty(received);
    }

    [Fact]
    public void UnsubscribeConsoleOutput_ZeroId_DoesNotThrow()
    {
        var ctx = CreateContextWithConsole(out _, out _, out _);

        var ex = Record.Exception(() => ctx.RuntimeFacet.UnsubscribeConsoleOutput(0));
        Assert.Null(ex);
    }

    [Fact]
    public void UnsubscribeConsoleOutput_NegativeId_DoesNotThrow()
    {
        var ctx = CreateContextWithConsole(out _, out _, out _);

        var ex = Record.Exception(() => ctx.RuntimeFacet.UnsubscribeConsoleOutput(-1));
        Assert.Null(ex);
    }

    // ── GetPendingPersistenceRequestCount / EnqueueBusinessDeferred ──

    [Fact]
    public void GetPendingPersistenceRequestCount_InitiallyZero()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Equal(0, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());
    }

    [Fact]
    public void EnqueueBusinessDeferred_ExecutesOnFlush()
    {
        var ctx = CreateContext(out _, out _);
        var executed = false;
        ctx.RuntimeFacet.EnqueueBusinessDeferred(() => executed = true);
        Assert.False(executed);
        ctx.FlushFrame();
        Assert.True(executed);
    }

    // ── GetProgressStateMachines ──

    [Fact]
    public void GetProgressStateMachines_NullWhenNoProgress()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Null(ctx.StateFacet.ProgressStateMachines);
    }

    [Fact]
    public void GetProgressStateMachines_NotNullAfterProgressRunCreated()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);
        Assert.NotNull(ctx.StateFacet.ProgressStateMachines);
    }

    // ── SndContext constructor validation ──

    [Fact]
    public void Constructor_ThrowsOnNullRuntime()
    {
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        Assert.Throws<ArgumentNullException>(() =>
            new SndContext(new SndContextParameters(null!, io, metaAccess, pathResolver, "root", "init", "e.json")));
    }

    [Fact]
    public void Constructor_ThrowsOnNullDataSourceIo()
    {
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        Assert.Throws<ArgumentNullException>(() =>
            new SndContext(new SndContextParameters(runtime, null!, metaAccess, pathResolver, "root", "init", "e.json")));
    }

    [Fact]
    public void Constructor_ThrowsOnEmptySaveRootPath()
    {
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        Assert.Throws<ArgumentException>(() =>
            new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "", "init", "e.json")));
    }

    [Fact]
    public void Constructor_ThrowsOnEmptyInitialSaveRootPath()
    {
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        Assert.Throws<ArgumentException>(() =>
            new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "", "e.json")));
    }

    [Fact]
    public void Constructor_ThrowsOnEmptyEntryConfigPath()
    {
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        Assert.Throws<ArgumentException>(() =>
            new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "init", "")));
    }

    [Fact]
    public void Constructor_ThrowsOnBlankInitialLevelId()
    {
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var parameters = new SndContextParameters(
            runtime, io, metaAccess, pathResolver, "root", "init", "e.json")
        { InitialLevelId = "" };

        Assert.Throws<ArgumentException>(() => new SndContext(parameters));
    }

    [Fact]
    public void Constructor_ThrowsOnInvalidInitialLevelId()
    {
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var parameters = new SndContextParameters(
            runtime, io, metaAccess, pathResolver, "root", "init", "e.json")
        { InitialLevelId = "bad/level" };

        Assert.Throws<ArgumentException>(() => new SndContext(parameters));
    }

    // ── SndContext initial state ──

    [Fact]
    public void InitialState_NoProgressBlackboard_NoForegroundSession()
    {
        var ctx = CreateContext(out _, out _);
        Assert.Null(ctx.StateFacet.ProgressBlackboard);
        Assert.Null(ctx.Runtime.SessionManager.ForegroundSession);
        Assert.NotNull(ctx.StateFacet.SystemBlackboard);
        Assert.NotNull(ctx.Runtime.SessionManager);
        Assert.NotNull(ctx.Runtime.SessionManager);
    }

    // ── BeginWorkflow concurrent guard ──

    [Fact]
    public void RequestSaveGame_ConcurrentWorkflow_AllowsSequentialSavesInSingleFlush()
    {
        var ctx = CreateContext(out var fs, out _);
        SetupProgressRun(ctx, fs);

        // Request save twice - second enqueued action should throw
        ctx.Save.RequestSaveGame("slot_a");
        ctx.Save.RequestSaveGame("slot_b");
        // The second call will try BeginWorkflow while first is in progress within same flush
        // Both are enqueued as system deferred; first completes, second runs after
        // Actually both run in same flush, sequentially, so this should succeed
        var ex = Record.Exception(() => ctx.FlushFrame());
        // The first save succeeds and EndWorkflow is called, so the second should also succeed
        Assert.Null(ex);
    }

    // ── Helpers ──

    private static SndContext CreateContext(out MemoryFileSystem fs, out TestLogger logger)
    {
        logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        return new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json"));
    }

    private static SndContext CreateContextWithConsole(
        out MemoryFileSystem fs,
        out TestLogger logger,
        out ConsoleOutputChannel output)
    {
        logger = new TestLogger();
        var host = new TestSndSceneHost();
        var input = new ConsoleInputBuffer();
        output = new ConsoleOutputChannel();
        var bb = new Blackboard.Blackboard();
        var tm = new TypeStringMapping();
        var runtime = TestFactory.CreateRuntime(logger, host, tm, bb, input, output);
        fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        return new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json"));
    }

    private static void SetupProgressRun(SndContext ctx, MemoryFileSystem fs)
    {
        // Load main menu entry to establish a ProgressRun
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// 2. NullSndContext — cover all no-op methods
// ─────────────────────────────────────────────────────────────────────────────
