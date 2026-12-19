using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime.Console;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Runtime.StateMachine;
using Origo.Core.Save;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Xunit;

namespace Origo.Core.Tests;

public sealed class RuntimeLifecycleHardeningTests
{
    private static readonly AsyncLocal<List<string>?> _events = new();
    private static readonly AsyncLocal<IStateMachine?> _reentrantMachine = new();
    private static readonly AsyncLocal<IStateMachineContainer?> _reentrantContainer = new();
    private static readonly AsyncLocal<OrigoHost?> _activeHost = new();
    private static readonly AsyncLocal<bool> _armSelfDestroy = new();

    [StrategyIndex("test.r2.obs_throw_unmount")]
    [ObserveData("hp")]
    private sealed class ThrowOnUnmountObserver : ObserverStrategyBase
    {
        public override void OnDataChanged(ISndEntity self, IStrategyContext ctx, ISndEntity target, string dataKey, TypedData oldValue, TypedData newValue) { }
        public override void OnUnmounted(ISndEntity self, IStrategyContext ctx, ISndEntity target)
        {
            _events.Value?.Add($"unmount_throw:{self.Name}->{target.Name}");
            throw new InvalidOperationException("obs1 unmount boom");
        }
    }

    [StrategyIndex("test.r2.obs_clean_unmount")]
    [ObserveData("hp")]
    private sealed class CleanUnmountObserver : ObserverStrategyBase
    {
        public override void OnDataChanged(ISndEntity self, IStrategyContext ctx, ISndEntity target, string dataKey, TypedData oldValue, TypedData newValue) { }
        public override void OnUnmounted(ISndEntity self, IStrategyContext ctx, ISndEntity target)
        {
            _events.Value?.Add($"unmount_clean:{self.Name}->{target.Name}");
        }
    }

    [StrategyIndex("test.r2.sm_late_noop")]
    private sealed class LateNoopSmStrategy : StateMachineStrategyBase;

    [StrategyIndex("test.r2.sm_throw_after_load")]
    private sealed class ThrowAfterLoadSmStrategy : StateMachineStrategyBase
    {
        public override void OnPushAfterLoad(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            throw new InvalidOperationException("SM_AFTER_LOAD_BOOM");
    }

    private static readonly AsyncLocal<int> _lateSmCreatedCount = new();

    [StrategyIndex("test.r2.obs_create_sm_on_unmount")]
    [ObserveData("hp")]
    private sealed class CreateSmOnUnmountObserver : ObserverStrategyBase
    {
        public override void OnDataChanged(ISndEntity self, IStrategyContext ctx, ISndEntity target, string dataKey, TypedData oldValue, TypedData newValue) { }
        public override void OnUnmounted(ISndEntity self, IStrategyContext ctx, ISndEntity target)
        {
            self.OwningSession.SessionStateMachines.CreateOrGet("late_sm", "test.r2.sm_late_noop", "test.r2.sm_late_noop");
            _lateSmCreatedCount.Value++;
        }
    }

    [StrategyIndex("test.r2.sm_cascade_pop")]
    private sealed class CascadePopStrategy : StateMachineStrategyBase
    {
        public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _events.Value?.Add($"pop:{context.BeforeTop}->{context.AfterTop ?? "null"}");
            if (context.BeforeTop == "B")
                _reentrantMachine.Value!.TryPopRuntime(out _);
        }
    }

    [StrategyIndex("test.r2.sm_infinite_push_on_pop")]
    private sealed class InfinitePushOnPopStrategy : StateMachineStrategyBase
    {
        public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _reentrantMachine.Value!.Push("loop");
        }
    }

    [StrategyIndex("test.r2.sm_dispose_on_after_load")]
    private sealed class DisposeOnAfterLoadStrategy : StateMachineStrategyBase
    {
        public override void OnPushAfterLoad(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _events.Value?.Add($"after_load:{context.AfterTop}");
            if (context.AfterTop == "A")
                _reentrantContainer.Value!.Remove(context.MachineKey);
        }
    }

    [StrategyIndex("test.r2.sm_noop")]
    private sealed class NoopSmStrategy : StateMachineStrategyBase;

    [StrategyIndex("test.r2.destroy_self_on_process")]
    private sealed class DestroySelfOnProcessStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            if (!_armSelfDestroy.Value)
                return;
            _armSelfDestroy.Value = false;
            entity.OwningSession.SessionManager.DestroySession(ISessionManager.ForegroundKey);
        }
    }

    [StrategyIndex("test.r2.reenter_drive_frame")]
    private sealed class ReenterDriveFrameStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            if (!_armSelfDestroy.Value)
                return;
            _armSelfDestroy.Value = false;
            _activeHost.Value!.DriveFrame(delta);
        }
    }

    [StrategyIndex("test.r2.mutate_host_sm_in_before_save")]
    private sealed class MutateHostSmInBeforeSaveStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var hostSm = _activeHost.Value!.Context.State.ProgressStateMachines!;
            hostSm.CreateOrGet("illegal", "test.r2.sm_noop", "test.r2.sm_noop");
        }
    }

    [StrategyIndex("test.r2.record_quit_session_order")]
    private sealed class RecordQuitSessionOrderStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            var hasFg = entity.OwningSession.SessionManager.ForegroundSession is not null;
            _events.Value?.Add($"quit:{entity.OwningSession.LevelId}:fgAlive={hasFg}");
        }
    }

    [StrategyIndex("test.r2.throw_on_quit")]
    private sealed class ThrowOnQuitStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            throw new InvalidOperationException("quit_boom_event_test");
    }

    [StrategyIndex("test.r2.corrupt_topology_and_throw")]
    private sealed class CorruptTopologyAndThrowStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            ctx.ProgressBlackboard!.SetValue(WellKnownKeys.SessionTopology, "corrupted_topology");
            throw new InvalidOperationException("intentional before-save failure");
        }
    }

    private static OrigoHost CreateBootstrappedHost(
        MemoryFileSystem fs,
        Action<OrigoHost>? registerStrategies = null)
    {
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("R2", "0.2.0", "Test"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            AutoDiscoverStrategies = false,
            ConsoleInput = new ConsoleInputBuffer(),
            ConsoleOutputChannel = new ConsoleOutputChannel()
        });
        registerStrategies?.Invoke(host);
        host.Bootstrap();
        host.DriveFrame(0.016);
        return host;
    }

    [Fact]
    public void KillPending_IncomingObserverThrow_StillUnmountsSiblingObserversAndSavesCleanly()
    {
        var events = new List<string>();
        _events.Value = events;

        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
        {
            h.Runtime.SndWorld.RegisterStrategy(() => new ThrowOnUnmountObserver());
            h.Runtime.SndWorld.RegisterStrategy(() => new CleanUnmountObserver());
        });

        var fg = host.Runtime.SessionManager.ForegroundSession!;
        var target = fg.Spawn(new SndMetaFluentBuilder("target").SetInt("hp", 10).Build());
        var obs1 = fg.Spawn(new SndMetaFluentBuilder("obs1").Build());
        var obs2 = fg.Spawn(new SndMetaFluentBuilder("obs2").Build());
        obs1.MountObserverStrategy(target, "test.r2.obs_throw_unmount");
        obs2.MountObserverStrategy(target, "test.r2.obs_clean_unmount");

        fg.RequestKillEntity("target");
        var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("obs1 unmount boom", ex.Message, StringComparison.Ordinal);

        Assert.Null(fg.FindByName("target"));
        Assert.Contains("unmount_clean:obs2->target", events);
        Assert.False(obs2.HasObserverStrategy(target, "test.r2.obs_clean_unmount"));

        // Subsequent save + load must succeed without dangling target references.
        host.Context.Persistence.Save.RequestSaveGame("clean_after_kill");
        host.DriveFrame(0.016);
        host.Context.Persistence.Save.RequestLoadGame("clean_after_kill");
        host.DriveFrame(0.016);
        Assert.NotNull(host.Runtime.SessionManager.ForegroundSession!.FindByName("obs2"));
    }

    [Fact]
    public void SessionManager_AfterShutdownOrDispose_RejectsMutationsAndReportsCannotCreate()
    {
        var fs = new MemoryFileSystem();
        var host = CreateBootstrappedHost(fs);
        var runtimeProxy = host.Runtime.SessionManager;
        var sessionFacade = host.Runtime.SessionManager.ForegroundSession!.SessionManager;

        // SessionRun.SessionManager exposes the same runtime-lifetime facade as OrigoRuntime.SessionManager.
        Assert.Same(runtimeProxy, sessionFacade);
        Assert.True(runtimeProxy.CanCreateSessions);

        // Subscriptions attached via session.SessionManager survive a save load (ProgressRun replacement).
        var observedAfterReload = new List<string?>();
        sessionFacade.ForegroundSessionChanged += s => observedAfterReload.Add(s?.LevelId);
        host.Context.Persistence.Save.RequestSaveGame("identity_slot");
        host.DriveFrame(0.016);
        host.Context.Persistence.Save.RequestLoadGame("identity_slot");
        host.DriveFrame(0.016);
        Assert.Contains("main_menu", observedAfterReload);

        host.Dispose();

        // After shutdown, the unified runtime facade resets to EmptySessionManager and rejects session creation.
        Assert.False(runtimeProxy.CanCreateSessions);
        Assert.Throws<InvalidOperationException>(() => runtimeProxy.CreateBackgroundSession("ghost", "lvl_ghost"));

        // A directly disposed internal SessionManager also fails fast with ObjectDisposedException.
        var directFs = new MemoryFileSystem();
        var directHost = new FullMemorySndSceneHost(NullLogger.Instance);
        var directRuntime = TestFactory.CreateRuntime(
            NullLogger.Instance, directHost, new Origo.Core.Serialization.TypeStringMapping(),
            new Blackboard.Blackboard(), directFs);
        var directCtx = new SndContext(new SndContextParameters(
            directRuntime,
            TestFactory.CreateIoGateway(directFs),
            TestFactory.CreateFileMetaAccess(directFs),
            TestFactory.CreatePathResolver(directFs),
            "root",
            "initial",
            "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        var directManager = (SessionManager)directCtx.CreateProgressRun("000", isSyntheticSave: true).SessionManager;
        directManager.MarkDisposed();
        Assert.False(directManager.CanCreateSessions);
        Assert.Throws<ObjectDisposedException>(() => directManager.CreateBackgroundSession("ghost", "lvl_ghost"));
        Assert.Throws<ObjectDisposedException>(() => directManager.CreateForegroundSession("lvl_ghost"));
        Assert.Throws<ObjectDisposedException>(() => directManager.DestroySession("ghost"));
    }

    [Fact]
    public void SessionManager_DestroySession_FiresForegroundSessionChangedNullEvenWhenBeforeQuitThrows()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new ThrowOnQuitStrategy()));

        var fg = host.Runtime.SessionManager.ForegroundSession!;
        fg.Spawn(new SndMetaFluentBuilder("boom_on_quit")
            .AddLifecycleStrategy("test.r2.throw_on_quit")
            .Build());

        var observed = new List<ISessionRun?>();
        host.Runtime.SessionManager.ForegroundSessionChanged += observed.Add;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            host.Runtime.SessionManager.DestroySession(ISessionManager.ForegroundKey));
        Assert.Contains("quit_boom_event_test", ex.Message, StringComparison.Ordinal);
        Assert.Null(host.Runtime.SessionManager.ForegroundSession);
        Assert.Equal([null], observed);
    }

    [Fact]
    public void StackStateMachine_ReentrantPop_PopAllRuntimeCap_FlushAfterLoadDispose_AndAtomicRestore()
    {
        var events = new List<string>();
        _events.Value = events;

        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new NoopSmStrategy());
        pool.Register(() => new CascadePopStrategy());
        pool.Register(() => new InfinitePushOnPopStrategy());
        pool.Register(() => new DisposeOnAfterLoadStrategy());

        // 1. Reentrant cascading pop fires each layer exactly once without StackOverflow.
        var sm = new StackStateMachine("m1", "test.r2.sm_noop", "test.r2.sm_cascade_pop", pool, new DummyStateMachineContext());
        _reentrantMachine.Value = sm;
        sm.Push("A");
        sm.Push("B");
        Assert.True(sm.TryPopRuntime(out var popped));
        Assert.Equal("B", popped);
        Assert.Empty(sm.Snapshot());
        Assert.Equal(["pop:B->A", "pop:A->null"], events);
        sm.Dispose();

        // 2. PopAllRuntime terminates with InvalidOperationException if hook pushes forever.
        var container = new StateMachineContainer(pool, new DummyStateMachineContext());
        var inf = container.CreateOrGet("inf", "test.r2.sm_noop", "test.r2.sm_infinite_push_on_pop");
        _reentrantMachine.Value = inf;
        inf.Push("seed");
        Assert.Throws<InvalidOperationException>(() => container.PopAllRuntime());
        container.Clear();

        // 3. FlushAfterLoad detects disposal mid-flush.
        events.Clear();
        var container2 = new StateMachineContainer(pool, new DummyStateMachineContext());
        var sm2 = container2.CreateOrGet("m2", "test.r2.sm_dispose_on_after_load", "test.r2.sm_noop");
        _reentrantContainer.Value = container2;
        ((IStateMachine)sm2).RestoreStackWithoutHooks(["A", "B"]);
        Assert.Throws<ObjectDisposedException>(() => container2.FlushAllAfterLoad());
        Assert.Equal(["after_load:A"], events);
        container2.Clear();

        // 4. RestoreStackWithoutHooks leaves existing stack intact on invalid input.
        var sm3 = new StackStateMachine("m3", "test.r2.sm_noop", "test.r2.sm_noop", pool, new DummyStateMachineContext());
        sm3.Push("keep");
        Assert.Throws<InvalidOperationException>(() => ((IStateMachine)sm3).RestoreStackWithoutHooks(["ok", "  "]));
        Assert.Equal(["keep"], sm3.Snapshot());
        sm3.Dispose();
    }

    [Fact]
    public void SessionManager_DestroySession_RejectsDestroyingActiveProcessingSession_EvenAfterSave()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new DestroySelfOnProcessStrategy()));

        var fg = host.Runtime.SessionManager.ForegroundSession!;
        fg.Spawn(new SndMetaFluentBuilder("self_destroyer")
            .AddLifecycleStrategy("test.r2.destroy_self_on_process")
            .Build());

        // Save triggers BuildLevelPayload / SerializeToPayload; verify it never
        // corrupts the session's active operation depth counter.
        host.Context.Persistence.Save.RequestSaveGame("depth_check");
        host.DriveFrame(0.016);

        _armSelfDestroy.Value = true;
        var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("actively executing", ex.Message, StringComparison.Ordinal);
        Assert.NotNull(host.Runtime.SessionManager.ForegroundSession);
    }

    [Fact]
    public void DriveFrame_Reentry_IsRejected()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new ReenterDriveFrameStrategy()));

        _activeHost.Value = host;
        host.Runtime.SessionManager.ForegroundSession!.Spawn(new SndMetaFluentBuilder("reenter")
            .AddLifecycleStrategy("test.r2.reenter_drive_frame")
            .Build());

        _armSelfDestroy.Value = true;
        var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("re-entered", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HostProgressStateMachines_IsPhaseGuardedDuringBeforeSave()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
        {
            h.Runtime.SndWorld.RegisterStrategy(() => new NoopSmStrategy());
            h.Runtime.SndWorld.RegisterStrategy(() => new MutateHostSmInBeforeSaveStrategy());
        });

        _activeHost.Value = host;
        host.Runtime.SessionManager.ForegroundSession!.Spawn(new SndMetaFluentBuilder("guard_probe")
            .AddLifecycleStrategy("test.r2.mutate_host_sm_in_before_save")
            .Build());

        host.Context.Persistence.Save.RequestSaveGame("phase_guard_save");
        var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("BeforeSave", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SessionManager_Clear_DestroysBackgroundSessionsInOrdinalOrderBeforeForeground()
    {
        var events = new List<string>();
        _events.Value = events;

        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new RecordQuitSessionOrderStrategy()));

        var fg = host.Runtime.SessionManager.ForegroundSession!;
        fg.Spawn(new SndMetaFluentBuilder("fg_e").AddLifecycleStrategy("test.r2.record_quit_session_order").Build());

        var bgB = host.Runtime.SessionManager.CreateBackgroundSession("b_key", "lvl_b");
        bgB.Spawn(new SndMetaFluentBuilder("b_e").AddLifecycleStrategy("test.r2.record_quit_session_order").Build());

        var bgA = host.Runtime.SessionManager.CreateBackgroundSession("a_key", "lvl_a");
        bgA.Spawn(new SndMetaFluentBuilder("a_e").AddLifecycleStrategy("test.r2.record_quit_session_order").Build());

        host.Dispose();

        Assert.Equal(
            [
                "quit:lvl_a:fgAlive=True",
                "quit:lvl_b:fgAlive=True",
                "quit:main_menu:fgAlive=False"
            ],
            events);
    }

    [Fact]
    public void SwitchForeground_WhenBeforeSaveCorruptsTopologyAndThrows_RestoresTopology()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new CorruptTopologyAndThrowStrategy()));

        var (_, originalTopology) = host.Context.State.ProgressBlackboard!.TryGet<string>(WellKnownKeys.SessionTopology);
        Assert.NotNull(originalTopology);

        host.Runtime.SessionManager.ForegroundSession!.Spawn(new SndMetaFluentBuilder("bad")
            .AddLifecycleStrategy("test.r2.corrupt_topology_and_throw")
            .Build());

        host.Context.Persistence.Save.RequestSwitchForegroundLevel("next_level");
        Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));

        var (found, restoredTopology) = host.Context.State.ProgressBlackboard!.TryGet<string>(WellKnownKeys.SessionTopology);
        Assert.True(found);
        Assert.Equal(originalTopology, restoredTopology);
    }

    [Fact]
    public void FailedBootstrap_FollowedByManualEntryLoad_DoesNotMarkBootstrapCompleted()
    {
        var fs = new MemoryFileSystem();
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("R2", "0.2.0", "Test"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            SndTemplateMapPath = "res://missing_templates.map",
            AutoDiscoverStrategies = false
        });

        Assert.ThrowsAny<Exception>(() => host.Bootstrap());
        Assert.False(host.Context.Persistence.Lifecycle.IsBootstrapCompleted);

        host.Context.Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        host.DriveFrame(0.016);
        Assert.False(host.Context.Persistence.Lifecycle.IsBootstrapCompleted);
    }

    [Fact]
    public void Shutdown_RejectsPostShutdownBusinessDeferred_AndConsoleSubmission()
    {
        var fs = new MemoryFileSystem();
        var host = CreateBootstrappedHost(fs);
        host.Dispose();

        Assert.Throws<InvalidOperationException>(() => host.Context.Runtime.EnqueueBusinessDeferred(() => { }));
        Assert.False(host.Context.Runtime.TrySubmitConsoleCommand("help"));
    }

    [Fact]
    public void ConsoleParserAndBaseHandler_HandlesPositionalEquals_Quotes_NamedQuotedValues_AndRejectsBogusNamedArgs()
    {
        // Positional arg containing '=' no longer fails as named args.
        Assert.True(ConsoleCommandParser.TryParse("bb_set system query a=1", out var bbInv, out var err));
        Assert.Null(err);
        Assert.Equal(["system", "query", "a=1"], bbInv!.PositionalArgs);
        Assert.Empty(bbInv.NamedArgs);

        // Quoted strings preserve spaces, '=', and escaped quotes.
        Assert.True(ConsoleCommandParser.TryParse("""invoke_strategy Hero op "{\"k\":\"a=b\"}" """, out var jsonInv, out err));
        Assert.Null(err);
        Assert.Equal(["Hero", "op", """{"k":"a=b"}"""], jsonInv!.PositionalArgs);

        // Quoted value inside a key="value with spaces" named argument works cleanly.
        Assert.True(ConsoleCommandParser.TryParse("spawn name=\"hero 1\" template=orc", out var spawnInv, out err));
        Assert.Null(err);
        Assert.Empty(spawnInv!.PositionalArgs);
        Assert.Equal("hero 1", spawnInv.NamedArgs["name"]);
        Assert.Equal("orc", spawnInv.NamedArgs["template"]);

        // Stray trailing characters after a closing quote are rejected instead of concatenated.
        Assert.False(ConsoleCommandParser.TryParse("bb_set system k \"foo\"bar", out _, out err));
        Assert.Contains("closing quote", err!, StringComparison.OrdinalIgnoreCase);

        // Unterminated quote fails cleanly.
        Assert.False(ConsoleCommandParser.TryParse("bb_set system msg \"unterminated", out _, out err));
        Assert.Contains("Unterminated", err!, StringComparison.OrdinalIgnoreCase);

        // Zero-arg command must reject bogus named args instead of executing!
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs);
        var fg = host.Runtime.SessionManager.ForegroundSession!;
        fg.Spawn(new SndMetaFluentBuilder("survivor").Build());

        var outputLines = new List<string>();
        host.Context.Runtime.SubscribeConsoleOutput(outputLines.Add);
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("kill_all foo=bar"));
        host.DriveFrame(0.016);

        Assert.NotNull(fg.FindByName("survivor"));
        Assert.Contains(outputLines, l => l.Contains("Invalid", StringComparison.OrdinalIgnoreCase));

        // Unquoted positional JSON containing '="' (e.g. Base64 padding) must NOT trigger quote mode.
        Assert.True(ConsoleCommandParser.TryParse(
            """invoke_strategy hero auth {"token":"YWJj="}""", out var base64Inv, out err));
        Assert.Null(err);
        Assert.Equal(["hero", "auth", """{"token":"YWJj="}"""], base64Inv!.PositionalArgs);

        Assert.True(ConsoleCommandParser.TryParse(
            """invoke_strategy hero auth {"token":"a=","b":"c"}""", out var jsonMultiInv, out err));
        Assert.Null(err);
        Assert.Equal(["hero", "auth", """{"token":"a=","b":"c"}"""], jsonMultiInv!.PositionalArgs);

        // Later positional token with key="1" keeps quotes verbatim when command is positional.
        Assert.True(ConsoleCommandParser.TryParse("bb_set system expr x=\"1\"", out var exprInv, out err));
        Assert.Null(err);
        Assert.Equal(["system", "expr", "x=\"1\""], exprInv!.PositionalArgs);

        // Even as the very first argument, a JSON object containing '="' is positional, not named.
        Assert.True(ConsoleCommandParser.TryParse("""custom {"token":"YWJj="}""", out var firstJsonInv, out err));
        Assert.Null(err);
        Assert.Equal(["""{"token":"YWJj="}"""], firstJsonInv!.PositionalArgs);

        // Named-argument mode must reject mixed positional JSON or invalid named keys.
        Assert.False(ConsoleCommandParser.TryParse("""spawn name=hero {"k":"a=b"}""", out _, out err));
        Assert.Contains("Invalid named argument", err!, StringComparison.Ordinal);
        Assert.False(ConsoleCommandParser.TryParse("""custom a=1 bad$key="val" """, out _, out err));
        Assert.Contains("Invalid named argument", err!, StringComparison.Ordinal);
        Assert.False(ConsoleCommandParser.TryParse("""custom a=1 foo"bar=baz""", out _, out err));
        Assert.Contains("Invalid named argument", err!, StringComparison.Ordinal);
    }

    [StrategyIndex("test.r2.throw_after_load")]
    private sealed class ThrowAfterLoadStrategy : LifecycleStrategyBase
    {
        public override void AfterLoad(ISndEntity entity, IStrategyContext ctx) =>
            throw new InvalidOperationException("after_load_swap_boom");
    }

    [Fact]
    public void ForegroundSessionChanged_FiresAfterFullSetup_IsolatesSubscribers_BlocksTeardownMutation_AndAvoidsSpuriousNull()
    {
        // 1. Main-menu bootstrap fires ForegroundSessionChanged AFTER entities spawn and IsBootstrapCompleted is true.
        var fs = new MemoryFileSystem();
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json",
            """[{"name":"initial_hero","node":{"pairs":{}},"strategy":{"lifecycle_indices":[],"active_indices":[]},"data":{"pairs":{}}}]""");

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("R2", "0.2.0", "Test"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            AutoDiscoverStrategies = false,
            ConsoleInput = new ConsoleInputBuffer(),
            ConsoleOutputChannel = new ConsoleOutputChannel()
        });
        host.Runtime.SndWorld.RegisterStrategy(() => new ThrowAfterLoadStrategy());

        var bootstrapObservations = new List<(string? Level, int Entities, bool Bootstrapped, int Keys)>();
        host.Runtime.SessionManager.ForegroundSessionChanged += s =>
            bootstrapObservations.Add((
                s?.LevelId,
                s?.GetEntities().Count ?? -1,
                host.Context.Persistence.Lifecycle.IsBootstrapCompleted,
                host.Runtime.SessionManager.Keys.Count));

        host.Bootstrap();
        host.DriveFrame(0.016);

        var (level, entities, bootstrapped, _) = Assert.Single(bootstrapObservations);
        Assert.Equal("main_menu", level);
        Assert.Equal(1, entities);
        Assert.True(bootstrapped);

        // 2. Multi-session load fires ForegroundSessionChanged AFTER background sessions are mounted.
        var bg = host.Runtime.SessionManager.CreateBackgroundSession("bg_meadow", "meadow", syncProcess: true);
        bg.Spawn(new SndMetaFluentBuilder("meadow_seed").Build());
        host.Context.Persistence.Save.RequestSaveGame("multi_slot");
        host.DriveFrame(0.016);

        bootstrapObservations.Clear();
        host.Context.Persistence.Save.RequestLoadGame("multi_slot");
        host.DriveFrame(0.016);
        Assert.Equal(2, bootstrapObservations.Count);
        Assert.Null(bootstrapObservations[0].Level);
        Assert.Equal("main_menu", bootstrapObservations[1].Level);
        Assert.Equal(2, bootstrapObservations[1].Keys);

        // 3. SwapForeground fires ForegroundSessionChanged AFTER old foreground is restored as background.
        bootstrapObservations.Clear();
        host.Context.Persistence.Save.RequestSwapForegroundLevel("meadow");
        host.DriveFrame(0.016);
        Assert.Equal(2, bootstrapObservations.Count);
        Assert.Null(bootstrapObservations[0].Level);
        Assert.Equal("meadow", bootstrapObservations[1].Level);
        Assert.Equal(2, bootstrapObservations[1].Keys);
        Assert.NotNull(host.Runtime.SessionManager.TryGet("main_menu"));

        // 4. Failed SwapForeground background AfterLoad still keeps SessionTopology synchronized so saving works.
        host.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("bad_on_reload").AddLifecycleStrategy("test.r2.throw_after_load").Build());
        host.Context.Persistence.Save.RequestSwapForegroundLevel("main_menu");
        var swapEx = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("after_load_swap_boom", swapEx.Message, StringComparison.Ordinal);
        Assert.Equal("main_menu", host.Runtime.SessionManager.ForegroundSession!.LevelId);
        host.Context.Persistence.Save.RequestSaveGame("after_failed_swap");
        host.DriveFrame(0.016);
        Assert.Contains("after_failed_swap", host.Context.Persistence.Save.ListSaves());

        // 5. Subscriber #1 throwing does NOT block subscriber #2 from receiving ForegroundSessionChanged(null),
        //    and attempting CreateBackgroundSession during ForegroundSessionChanged(null) is rejected.
        var sub2SawNull = false;
        InvalidOperationException? mutationEx = null;
        void ThrowingSub(ISessionRun? s)
        {
            if (s is null)
                throw new InvalidOperationException("sub1_boom");
        }
        void SecondSub(ISessionRun? s)
        {
            if (s is null)
            {
                sub2SawNull = true;
                mutationEx = Assert.Throws<InvalidOperationException>(() =>
                    host.Runtime.SessionManager.CreateBackgroundSession("sneak", "sneak_lvl"));
            }
        }
        host.Runtime.SessionManager.ForegroundSessionChanged += ThrowingSub;
        host.Runtime.SessionManager.ForegroundSessionChanged += SecondSub;
        try
        {
            var destroyEx = Assert.Throws<InvalidOperationException>(() =>
                host.Runtime.SessionManager.DestroySession(ISessionManager.ForegroundKey));
            Assert.Contains("sub1_boom", destroyEx.Message, StringComparison.Ordinal);
            Assert.True(sub2SawNull);
            Assert.NotNull(mutationEx);
        }
        finally
        {
            host.Runtime.SessionManager.ForegroundSessionChanged -= ThrowingSub;
            host.Runtime.SessionManager.ForegroundSessionChanged -= SecondSub;
        }
    }

    [Fact]
    public void ForegroundSessionChanged_FailedPayloadLoad_DoesNotEmitSpuriousNull()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new ThrowAfterLoadStrategy()));

        host.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("fail_load").AddLifecycleStrategy("test.r2.throw_after_load").Build());
        host.Context.Persistence.Save.RequestSaveGame("bad_after_load");
        host.DriveFrame(0.016);

        var observed = new List<string?>();
        host.Runtime.SessionManager.ForegroundSessionChanged += s => observed.Add(s?.LevelId);

        host.Context.Persistence.Save.RequestLoadGame("bad_after_load");
        var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("after_load_swap_boom", ex.Message, StringComparison.Ordinal);

        // Only ONE null transition (from tearing down the previous live foreground),
        // NOT a second spurious null from rolling back the never-announced failed replacement.
        Assert.Equal([null], observed);
    }

    [StrategyIndex("test.r2.mount_conflict_bg_on_load")]
    private sealed class MountConflictBgOnLoadStrategy : LifecycleStrategyBase
    {
        public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
        {
            if (entity.OwningSession.IsFrontSession
                && entity.TryGetData<string>("conflict_level") is { found: true, value: { Length: > 0 } conflictLevel })
            {
                entity.OwningSession.SessionManager.CreateBackgroundSession("conflict_bg", conflictLevel);
            }
        }
    }

    [StrategyIndex("test.r2.record_quit_flag")]
    private sealed class RecordQuitFlagStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            ctx.SystemBlackboard.SetValue("quit_fired_for_" + entity.Name, true);
    }

    [Fact]
    public void SwitchForeground_WhenSubscriberThrows_PreservesMountedSessionAndPersistedProgress()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new RecordQuitFlagStrategy()));

        // Seed level_b in current/ via a background session, then clear the background
        // quit flag so any BeforeQuit during RequestSwitchForegroundLevel can only come
        // from erroneously tearing down the newly mounted foreground level_b.
        var bg = host.Runtime.SessionManager.CreateBackgroundSession("bg_b", "level_b");
        bg.Spawn(new SndMetaFluentBuilder("b_entity").AddLifecycleStrategy("test.r2.record_quit_flag").Build());
        host.Context.Persistence.Save.RequestSaveGame("before_switch");
        host.DriveFrame(0.016);
        host.Runtime.SessionManager.DestroySession("bg_b");
        host.Context.State.SystemBlackboard.Remove("quit_fired_for_b_entity");

        var seenBySub1 = new List<string?>();
        var seenBySub2 = new List<string?>();
        void Sub1(ISessionRun? s) => seenBySub1.Add(s?.LevelId);
        void Sub2(ISessionRun? s)
        {
            seenBySub2.Add(s?.LevelId);
            if (s?.LevelId == "level_b")
                throw new InvalidOperationException("switch_sub2_boom");
        }

        host.Runtime.SessionManager.ForegroundSessionChanged += Sub1;
        host.Runtime.SessionManager.ForegroundSessionChanged += Sub2;
        try
        {
            host.Context.Persistence.Save.RequestSwitchForegroundLevel("level_b");
            var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
            Assert.Contains("switch_sub2_boom", ex.Message, StringComparison.Ordinal);

            // Healthy foreground level_b must NOT have been destroyed by rollback catch,
            // BeforeQuit must NOT have fired on level_b, and current/progress.json must reflect level_b.
            Assert.NotNull(host.Runtime.SessionManager.ForegroundSession);
            Assert.Equal("level_b", host.Runtime.SessionManager.ForegroundSession!.LevelId);
            Assert.False(host.Context.State.SystemBlackboard.TryGet<bool>("quit_fired_for_b_entity").found);
            var progressPath = fs.CombinePath(host.Context.Persistence.SaveRootPath, "current/progress.json");
            Assert.Contains("__foreground__=level_b", fs.ReadAllText(progressPath), StringComparison.Ordinal);
            Assert.Equal([null, "level_b"], seenBySub1);
            Assert.Equal([null, "level_b"], seenBySub2);
        }
        finally
        {
            host.Runtime.SessionManager.ForegroundSessionChanged -= Sub1;
            host.Runtime.SessionManager.ForegroundSessionChanged -= Sub2;
        }
    }

    [Fact]
    public void SwapForeground_WhenCreateBackgroundThrows_ResyncsTopologyAndAnnouncesLiveForeground()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new MountConflictBgOnLoadStrategy()));

        // Mount level_b as background with an AfterLoad strategy that claims main_menu as a background,
        // causing SwapForeground's CreateBackgroundSession(oldLevelId="main_menu") to throw.
        var bg = host.Runtime.SessionManager.CreateBackgroundSession("bg_b", "level_b", syncProcess: true);
        bg.Spawn(new SndMetaFluentBuilder("conflict_mounter")
            .AddLifecycleStrategy("test.r2.mount_conflict_bg_on_load")
            .SetString("conflict_level", "main_menu")
            .Build());

        var observed = new List<string?>();
        host.Runtime.SessionManager.ForegroundSessionChanged += s => observed.Add(s?.LevelId);

        host.Context.Persistence.Save.RequestSwapForegroundLevel("level_b");
        var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("already manages this level", ex.Message, StringComparison.Ordinal);

        // Foreground level_b is live, announced, and topology is synchronized so subsequent saves succeed!
        Assert.Equal("level_b", host.Runtime.SessionManager.ForegroundSession!.LevelId);
        Assert.Equal([null, "level_b"], observed);

        host.Context.Persistence.Save.RequestSaveGame("after_swap_create_bg_fail");
        host.DriveFrame(0.016);
        Assert.Contains("after_swap_create_bg_fail", host.Context.Persistence.Save.ListSaves());
    }

    [Fact]
    public void OldSession_SessionManagerFacade_StaysUnifiedAcrossReloadAndShutdown_AndUnsubscribesCleanly()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs);
        host.Context.Persistence.Save.RequestSaveGame("reload_slot");
        host.DriveFrame(0.016);

        var oldFg = host.Runtime.SessionManager.ForegroundSession!;
        Assert.Same(host.Runtime.SessionManager, oldFg.SessionManager);

        var observed = new List<string?>();
        void Handler(ISessionRun? s) => observed.Add(s?.LevelId);
        oldFg.SessionManager.ForegroundSessionChanged += Handler;

        // Reload replaces ProgressRun; oldFg.SessionManager must STILL point at the runtime facade.
        host.Context.Persistence.Save.RequestLoadGame("reload_slot");
        host.DriveFrame(0.016);
        Assert.Same(host.Runtime.SessionManager, oldFg.SessionManager);
        Assert.Equal([null, "main_menu"], observed);

        // Unsubscribing via oldFg.SessionManager after reload must actually detach from the proxy!
        oldFg.SessionManager.ForegroundSessionChanged -= Handler;
        observed.Clear();

        host.Context.Persistence.Save.RequestLoadGame("reload_slot");
        host.DriveFrame(0.016);
        Assert.Empty(observed);

        // Even after Shutdown, oldFg.SessionManager stays the runtime facade (not disposed concrete).
        host.Context.Shutdown();
        Assert.Same(host.Runtime.SessionManager, oldFg.SessionManager);
        Assert.Throws<InvalidOperationException>(() => oldFg.SessionManager.CreateBackgroundSession("x", "lvl_x"));
    }

    [Fact]
    public void LoadGame_WhenForegroundSessionChangedThrows_StillFiresLoadCompleted_AndPreservesSingleAggregateException()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs);
        host.Context.Persistence.Save.RequestSaveGame("slot_events");
        host.DriveFrame(0.016);

        // 1. Throwing ForegroundSessionChanged subscriber must NOT starve LoadCompleted,
        //    and when both throw, both errors are aggregated.
        var loadCompletedSeen = new List<(string SaveId, bool Idle)>();
        var fgIdleObserved = false;
        void FgBoom(ISessionRun? s)
        {
            if (s is not null)
            {
                fgIdleObserved = host.Context.Runtime.IsPersistenceIdle;
                throw new InvalidOperationException("fg_boom");
            }
        }
        void LoadBoom(string id)
        {
            loadCompletedSeen.Add((id, host.Context.Runtime.IsPersistenceIdle));
            throw new InvalidOperationException("load_boom");
        }

        host.Runtime.SessionManager.ForegroundSessionChanged += FgBoom;
        host.Context.Persistence.Save.LoadCompleted += LoadBoom;
        try
        {
            host.Context.Persistence.Save.RequestLoadGame("slot_events");
            var agg = Assert.Throws<AggregateException>(() => host.DriveFrame(0.016));
            Assert.True(fgIdleObserved);
            var (seenId, seenIdle) = Assert.Single(loadCompletedSeen);
            Assert.Equal("slot_events", seenId);
            Assert.True(seenIdle);
            Assert.Equal(2, agg.InnerExceptions.Count);
            Assert.Contains(agg.InnerExceptions, e => e.Message.Contains("fg_boom", StringComparison.Ordinal));
            Assert.Contains(agg.InnerExceptions, e => e.Message.Contains("load_boom", StringComparison.Ordinal));
        }
        finally
        {
            host.Runtime.SessionManager.ForegroundSessionChanged -= FgBoom;
            host.Context.Persistence.Save.LoadCompleted -= LoadBoom;
        }

        // 2. A single subscriber throwing an empty AggregateException must NOT be unwrapped or rewritten.
        var emptyAgg = new AggregateException("custom_empty_agg");
        void EmptyAggSub(ISessionRun? s)
        {
            if (s is not null)
                throw emptyAgg;
        }

        host.Runtime.SessionManager.ForegroundSessionChanged += EmptyAggSub;
        try
        {
            host.Context.Persistence.Save.RequestLoadGame("slot_events");
            var thrown = Assert.Throws<AggregateException>(() => host.DriveFrame(0.016));
            Assert.Same(emptyAgg, thrown);
        }
        finally
        {
            host.Runtime.SessionManager.ForegroundSessionChanged -= EmptyAggSub;
        }
    }

    [Fact]
    public void ForegroundSessionChanged_ReentrantDestroyForeground_IsRejectedAndKeepsSessionLiveForOtherSubscribers()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs);
        host.Context.Persistence.Save.RequestSaveGame("reentrant_slot");
        host.DriveFrame(0.016);

        string? sub2LevelId = null;
        void ReentrantSub(ISessionRun? s)
        {
            if (s is not null)
                host.Runtime.SessionManager.DestroySession(ISessionManager.ForegroundKey);
        }
        void HealthySub(ISessionRun? s)
        {
            if (s is not null)
                sub2LevelId = s.LevelId;
        }

        host.Runtime.SessionManager.ForegroundSessionChanged += ReentrantSub;
        host.Runtime.SessionManager.ForegroundSessionChanged += HealthySub;
        try
        {
            host.Context.Persistence.Save.RequestLoadGame("reentrant_slot");
            var ex = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
            Assert.Contains("ForegroundSessionChanged is announcing", ex.Message, StringComparison.Ordinal);
            Assert.Equal("main_menu", sub2LevelId);
            Assert.NotNull(host.Runtime.SessionManager.ForegroundSession);
        }
        finally
        {
            host.Runtime.SessionManager.ForegroundSessionChanged -= ReentrantSub;
            host.Runtime.SessionManager.ForegroundSessionChanged -= HealthySub;
        }

        // Calling SndContext.Shutdown() or direct ((IDisposable)fg).Dispose() inside
        // ForegroundSessionChanged must also fail fast up front without corrupting the live session.
        var directSub2LevelId = string.Empty;
        void ShutdownSub(ISessionRun? s)
        {
            if (s is not null)
                host.Context.Shutdown();
        }
        void DirectDisposeSub(ISessionRun? s)
        {
            if (s is IDisposable disposable)
                disposable.Dispose();
        }
        void ObserveSub(ISessionRun? s)
        {
            if (s is not null)
                directSub2LevelId = s.LevelId;
        }

        host.Runtime.SessionManager.ForegroundSessionChanged += ShutdownSub;
        host.Runtime.SessionManager.ForegroundSessionChanged += DirectDisposeSub;
        host.Runtime.SessionManager.ForegroundSessionChanged += ObserveSub;
        try
        {
            host.Context.Persistence.Save.RequestLoadGame("reentrant_slot");
            var agg = Assert.Throws<AggregateException>(() => host.DriveFrame(0.016));
            Assert.Equal(2, agg.InnerExceptions.Count);
            Assert.Contains(agg.InnerExceptions, e => e.Message.Contains("announcing foreground changes", StringComparison.Ordinal));
            Assert.Contains(agg.InnerExceptions, e => e.Message.Contains("ForegroundSessionChanged is announcing", StringComparison.Ordinal));
            Assert.Equal("main_menu", directSub2LevelId);
            Assert.NotNull(host.Runtime.SessionManager.ForegroundSession);
            Assert.True(host.Context.Runtime.IsPersistenceIdle);
        }
        finally
        {
            host.Runtime.SessionManager.ForegroundSessionChanged -= ShutdownSub;
            host.Runtime.SessionManager.ForegroundSessionChanged -= DirectDisposeSub;
            host.Runtime.SessionManager.ForegroundSessionChanged -= ObserveSub;
        }
    }

    [Fact]
    public void SessionRun_DisposeWithoutQuitHooks_ClearsLateStateMachineWithoutPoolLeak_AndDetachesSceneHost()
    {
        var fs = new MemoryFileSystem();
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");

        var logger = new TestLogger();
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("R2", "0.2.0", "Test"),
            FileSystem = fs,
            Logger = logger,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            AutoDiscoverStrategies = false
        });
        host.Runtime.SndWorld.RegisterStrategy(() => new LateNoopSmStrategy());
        host.Runtime.SndWorld.RegisterStrategy(() => new ThrowAfterLoadSmStrategy());
        host.Runtime.SndWorld.RegisterStrategy(() => new CreateSmOnUnmountObserver());
        host.Bootstrap();
        host.DriveFrame(0.016);

        // Part 1: DestroySession detaches _owningSession from the scene host.
        var bgDetach = host.Runtime.SessionManager.CreateBackgroundSession("bg_detach", "lvl_detach");
        var bgHost = ((SessionRun)bgDetach).SceneHost;
        host.Runtime.SessionManager.DestroySession("bg_detach");
        Assert.Throws<InvalidOperationException>(() =>
            bgHost.CreateEntity(new SndMetaFluentBuilder("orphan").Build()).OwningSession);

        // Part 2: SessionRun.Dispose(fireQuitHooks: false) runs OnUnmounted outside BeforeQuit phase.
        // CreateSmOnUnmountObserver actually creates "late_sm", and post-teardown StateMachines.Clear()
        // must release its strategy-pool refcount.
        _lateSmCreatedCount.Value = 0;
        var bgNoQuit = host.Runtime.SessionManager.CreateBackgroundSession("bg_no_quit", "lvl_no_quit");
        var bgTarget = bgNoQuit.Spawn(new SndMetaFluentBuilder("t").SetInt("hp", 10).Build());
        var bgWatcher = bgNoQuit.Spawn(new SndMetaFluentBuilder("w").Build());
        bgWatcher.MountObserverStrategy(bgTarget, "test.r2.obs_create_sm_on_unmount");
        ((SessionRun)bgNoQuit).Dispose(fireQuitHooks: false);
        Assert.Equal(1, _lateSmCreatedCount.Value);

        // Part 3: SessionRun.ResetAfterLoadFailure() runs when FlushAllAfterLoad throws AFTER
        // RecoverBindingsFor mounted CreateSmOnUnmountObserver. Unmount watcher on the live foreground
        // after saving so old-foreground teardown succeeds cleanly and ResetAfterLoadFailure is reached.
        var fg = host.Runtime.SessionManager.ForegroundSession!;
        var target = fg.Spawn(new SndMetaFluentBuilder("t").SetInt("hp", 10).Build());
        var watcher = fg.Spawn(new SndMetaFluentBuilder("w").Build());
        watcher.MountObserverStrategy(target, "test.r2.obs_create_sm_on_unmount");
        var sm = fg.SessionStateMachines.CreateOrGet("fail_sm", "test.r2.sm_throw_after_load", "test.r2.sm_late_noop");
        sm.Push("state_a");
        host.Context.Persistence.Save.RequestSaveGame("late_sm_fail_load");
        host.DriveFrame(0.016);

        // Remove observer on live foreground before reload so old-foreground BeforeQuit teardown
        // does not invoke CreateSmOnUnmountObserver under the BeforeQuit guard.
        watcher.UnmountObserverStrategy(target, "test.r2.obs_create_sm_on_unmount");
        _lateSmCreatedCount.Value = 0;

        host.Context.Persistence.Save.RequestLoadGame("late_sm_fail_load");
        var loadEx = Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));
        Assert.Contains("SM_AFTER_LOAD_BOOM", loadEx.Message, StringComparison.Ordinal);
        Assert.Equal(1, _lateSmCreatedCount.Value);

        // Shut down host — SndStrategyPool.LogPoolLeaks() must NOT report any leaked strategy refcounts!
        host.Dispose();
        Assert.DoesNotContain(logger.Warnings, w => w.Contains("Strategy leak detected", StringComparison.Ordinal));
    }

    [Fact]
    public void ConsoleParserAndHandlers_RejectEmptyQuotedCommandAndBlankKeysWithoutCrashingDriveFrame()
    {
        Assert.False(ConsoleCommandParser.TryParse("\"\"", out _, out var emptyErr));
        Assert.Equal("Empty command.", emptyErr);
        Assert.False(ConsoleCommandParser.TryParse("\"   \"", out _, out var wsErr));
        Assert.Equal("Empty command.", wsErr);

        var fs = new MemoryFileSystem();
        using var host = CreateBootstrappedHost(fs);
        host.Runtime.SessionManager.ForegroundSession!.Spawn(new SndMetaFluentBuilder("hero").Build());

        var output = new List<string>();
        host.Context.Runtime.SubscribeConsoleOutput(output.Add);

        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_set system \"\" val"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("entity_set_data hero \"\" 1"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("entity_get_data hero \"\""));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("invoke_strategy hero \"\""));

        // DriveFrame must handle all 4 blank-key commands cleanly without throwing out of the frame loop.
        host.DriveFrame(0.016);

        Assert.Equal(4, output.Count);
        Assert.All(output, line => Assert.Contains("cannot be empty", line, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void StateMachineContext_EnqueueBusinessDeferred_ThrowsAfterShutdown()
    {
        var fs = new MemoryFileSystem();
        var host = CreateBootstrappedHost(fs);
        var smCtx = host.Context.State.StateMachineContext;
        host.Dispose();

        Assert.Throws<InvalidOperationException>(() => smCtx.EnqueueBusinessDeferred(() => { }));
    }

    private sealed class DummyStateMachineContext : IStateMachineContext
    {
        public Origo.Core.Abstractions.Logging.ILogger Logger => NullLogger.Instance;
        public Origo.Core.Abstractions.Blackboard.IBlackboard SystemBlackboard { get; } = new Blackboard.Blackboard();
        public Origo.Core.Abstractions.Blackboard.IBlackboard? ProgressBlackboard { get; } = new Blackboard.Blackboard();
        public Origo.Core.Abstractions.Blackboard.IBlackboard? SessionBlackboard { get; } = new Blackboard.Blackboard();
        public Origo.Core.Abstractions.Scene.ISndSceneReadAccess SceneAccess { get; } = new TestSndSceneHost();
        public void EnqueueBusinessDeferred(Action action) => action();
        public int GetPendingPersistenceRequestCount() => 0;
        public bool IsPersistenceIdle => true;
    }
}
