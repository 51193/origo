using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Node;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Logging;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public sealed class SndHardeningTests
{
    private static readonly AsyncLocal<List<string>?> _events = new();

    [StrategyIndex("test.r3.watch_hp")]
    [ObserveData("hp")]
    private sealed class WatchHpObserver : ObserverStrategyBase
    {
        public override void OnMounted(ISndEntity self, IStrategyContext ctx, ISndEntity target) =>
            _events.Value?.Add($"mounted:{self.Name}->{target.Name}");

        public override void OnDataChanged(
            ISndEntity self, IStrategyContext ctx, ISndEntity target,
            string dataKey, TypedData oldValue, TypedData newValue) =>
            _events.Value?.Add($"changed:{self.Name}->{target.Name}:{dataKey}={newValue}");

        public override void OnUnmounted(ISndEntity self, IStrategyContext ctx, ISndEntity target) =>
            _events.Value?.Add($"unmounted:{self.Name}->{target.Name}");
    }

    [StrategyIndex("test.r3.after_spawn_probe")]
    private sealed class AfterSpawnProbeStrategy : LifecycleStrategyBase
    {
        public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx) =>
            _events.Value?.Add($"after_spawn:{entity.Name}");
    }

    [StrategyIndex("test.r3.open_generic")]
    private sealed class OpenGenericStrategy<T> : LifecycleStrategyBase;

    [StrategyIndex("test.r3.zero_key_observer")]
    private sealed class ZeroKeyObserver : ObserverStrategyBase
    {
        public override void OnDataChanged(
            ISndEntity self, IStrategyContext ctx, ISndEntity target,
            string dataKey, TypedData oldValue, TypedData newValue)
        {
        }
    }

    private static OrigoHost CreateHost(MemoryFileSystem fs, Action<OrigoHost>? register = null)
    {
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("R3", "0.2.0", "Test"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            AutoDiscoverStrategies = false
        });
        register?.Invoke(host);
        host.Bootstrap();
        host.DriveFrame(0.016);
        return host;
    }

    [Fact]
    public void Spawn_MountsDeclaredObserverIndices_AndFailsFastWithRollbackOnMissingTarget()
    {
        var events = new List<string>();
        _events.Value = events;

        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs, h =>
        {
            h.Runtime.SndWorld.RegisterStrategy(() => new WatchHpObserver());
            h.Runtime.SndWorld.RegisterStrategy(() => new AfterSpawnProbeStrategy());
        });

        var fg = host.Runtime.SessionManager.ForegroundSession!;
        var hero = fg.Spawn(new SndMetaFluentBuilder("Hero").SetInt("hp", 100).Build());

        // Valid declared observer binding mounts on Spawn and reacts to data changes.
        var watcher = fg.Spawn(new SndMetaFluentBuilder("Watcher")
            .AddLifecycleStrategy("test.r3.after_spawn_probe")
            .AddObserverBinding("Hero", "test.r3.watch_hp")
            .Build());

        Assert.True(watcher.HasObserverStrategy(hero, "test.r3.watch_hp"));
        Assert.Equal(["mounted:Watcher->Hero", "after_spawn:Watcher"], events);

        hero.SetData("hp", 80);
        Assert.Contains("changed:Watcher->Hero:hp=(Int32)80", events);

        // Missing target must fail fast BEFORE AfterSpawn and roll back the entity cleanly.
        events.Clear();
        var ex = Assert.Throws<InvalidOperationException>(() => fg.Spawn(
            new SndMetaFluentBuilder("BrokenWatcher")
                .AddLifecycleStrategy("test.r3.after_spawn_probe")
                .AddObserverBinding("NoSuchTarget", "test.r3.watch_hp")
                .Build()));
        Assert.Contains("NoSuchTarget", ex.Message, StringComparison.Ordinal);
        Assert.Null(fg.FindByName("BrokenWatcher"));
        Assert.Empty(events);
    }

    [Fact]
    public void SpawnMany_MountsCrossBatchObservers_AndRollsBackEntireBatchWhenAnyTargetMissing()
    {
        var events = new List<string>();
        _events.Value = events;

        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs, h =>
        {
            h.Runtime.SndWorld.RegisterStrategy(() => new WatchHpObserver());
            h.Runtime.SndWorld.RegisterStrategy(() => new AfterSpawnProbeStrategy());
        });

        var fg = host.Runtime.SessionManager.ForegroundSession!;

        // Watcher listed BEFORE Hero in batch — staging all entities first lets it resolve Hero.
        fg.SpawnMany(
            new SndMetaFluentBuilder("Watcher")
                .AddLifecycleStrategy("test.r3.after_spawn_probe")
                .AddObserverBinding("Hero", "test.r3.watch_hp")
                .Build(),
            new SndMetaFluentBuilder("Hero")
                .AddLifecycleStrategy("test.r3.after_spawn_probe")
                .SetInt("hp", 50)
                .Build());

        var watcher = fg.FindByName("Watcher")!;
        var hero = fg.FindByName("Hero")!;
        Assert.True(watcher.HasObserverStrategy(hero, "test.r3.watch_hp"));
        Assert.Equal(["mounted:Watcher->Hero", "after_spawn:Watcher", "after_spawn:Hero"], events);

        // Missing target in batch rolls back ALL staged entities in the batch without firing AfterSpawn.
        events.Clear();
        Assert.Throws<InvalidOperationException>(() => fg.SpawnMany(
            new SndMetaFluentBuilder("GoodOne")
                .AddLifecycleStrategy("test.r3.after_spawn_probe")
                .Build(),
            new SndMetaFluentBuilder("BadOne")
                .AddLifecycleStrategy("test.r3.after_spawn_probe")
                .AddObserverBinding("MissingTarget", "test.r3.watch_hp")
                .Build()));

        Assert.Null(fg.FindByName("GoodOne"));
        Assert.Null(fg.FindByName("BadOne"));
        Assert.Empty(events);
    }

    [Fact]
    public void SndEntity_AfterTeardown_RejectsMutationsAndZombieObservers()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs, h =>
        {
            h.Runtime.SndWorld.RegisterStrategy(() => new WatchHpObserver());
            h.Runtime.SndWorld.RegisterStrategy(() => new AfterSpawnProbeStrategy());
        });

        var fg = host.Runtime.SessionManager.ForegroundSession!;
        var live = fg.Spawn(new SndMetaFluentBuilder("Live").SetInt("hp", 10).Build());
        var bg = host.Runtime.SessionManager.CreateBackgroundSession("bg", "lvl_bg");
        var doomed = bg.Spawn(new SndMetaFluentBuilder("Doomed").SetInt("hp", 1).Build());

        // Destroy background session (IsPendingKill stays false, entity is torn down).
        host.Runtime.SessionManager.DestroySession("bg");

        Assert.False(doomed.IsPendingKill);
        Assert.Throws<InvalidOperationException>(() => doomed.SetData("hp", 2));
        Assert.Throws<InvalidOperationException>(() => doomed.RemoveData("hp"));
        Assert.Throws<InvalidOperationException>(() => doomed.SetTransient("tmp", 1));
        Assert.Throws<InvalidOperationException>(() => doomed.RemoveTransient("tmp"));
        Assert.Throws<InvalidOperationException>(() => doomed.AddStrategy("test.r3.after_spawn_probe"));
        Assert.Throws<InvalidOperationException>(() => doomed.MountObserverStrategy(live, "test.r3.watch_hp"));
    }

    [Fact]
    public void ObserverTopology_UnmountUsesStoredTargetEntity_AndReleaseStrategiesForUnsubscribesWrappers()
    {
        var events = new List<string>();
        _events.Value = events;

        var logger = NullLogger.Instance;
        var fs = new MemoryFileSystem();
        var runtime = TestFactory.CreateRuntime(logger, new TestSndSceneHost(), new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        runtime.SndWorld.RegisterStrategy(() => new WatchHpObserver());
        runtime.SndWorld.StrategyPool.SealRegistration();

        var topology = new ObserverTopology(runtime.SndWorld.StrategyPool, logger);
        topology.BindContext(NullSndContext.Instance);
        var contexts = ((ISndHookContextSource)NullSndContext.Instance).HookContexts;

        var target1 = runtime.SndWorld.CreateEntity(new NullNodeFactory(), contexts, logger, topology);
        target1.Name = "Hero";
        var target2SameName = runtime.SndWorld.CreateEntity(new NullNodeFactory(), contexts, logger, topology);
        target2SameName.Name = "Hero";
        var observer = runtime.SndWorld.CreateEntity(new NullNodeFactory(), contexts, logger, topology);
        observer.Name = "Watcher";

        // Mount onto target1, then unmount passing target2SameName: must still unsubscribe target1!
        observer.MountObserverStrategy(target1, "test.r3.watch_hp");
        observer.UnmountObserverStrategy(target2SameName, "test.r3.watch_hp");

        events.Clear();
        target1.SetData("hp", 99);
        Assert.Empty(events);

        // Mount again, then call ReleaseStrategiesFor directly without TeardownObserverBindings:
        // target1 must still be unsubscribed so no zombie callback fires.
        observer.MountObserverStrategy(target1, "test.r3.watch_hp");
        topology.ReleaseStrategiesFor(observer);
        events.Clear();
        target1.SetData("hp", 77);
        Assert.Empty(events);
    }

    [Fact]
    public void FullMemorySndSceneHost_RejectsBlankAndDuplicateNamesWithoutCorruptingExistingEntity()
    {
        var logger = NullLogger.Instance;
        var fs = new MemoryFileSystem();
        var host = new FullMemorySndSceneHost(logger);
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        host.BindWorld(runtime.SndWorld);
        host.BindContext(NullSndContext.Instance);

        var hero = host.CreateEntity(new SndMetaFluentBuilder("Hero").Build());
        Assert.Throws<ArgumentException>(() => host.CreateEntity(new SndMetaData { Name = "  " }));
        Assert.Throws<InvalidOperationException>(() => host.CreateEntity(new SndMetaFluentBuilder("Hero").Build()));

        Assert.Single(host.GetEntities());
        Assert.Same(hero, host.FindByName("Hero"));
    }

    [Fact]
    public void SndDataManager_Recover_RejectsBlankKeysAndNullValues()
    {
        var dm = new SndDataManager(new DummySndEntity("e"), NullLogger.Instance);
        Assert.Throws<InvalidOperationException>(() => dm.Recover(new DataMetaData
        {
            Pairs = new Dictionary<string, TypedData> { ["  "] = TypedData.From(1) }
        }));
        Assert.Throws<InvalidOperationException>(() => dm.Recover(new DataMetaData
        {
            Pairs = new Dictionary<string, TypedData> { ["k"] = TypedData.Null }
        }));
        Assert.Throws<InvalidOperationException>(() => dm.Recover(new DataMetaData
        {
            Pairs = new Dictionary<string, TypedData> { ["s"] = new TypedData(TypedData.KindMap.String, 0, null) }
        }));
    }

    [Fact]
    public void SndStrategyPool_Register_RejectsOpenGenericStrategyType()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            pool.Register(typeof(OpenGenericStrategy<>), () => throw new NotSupportedException()));
        Assert.Contains("open generic", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class TrackingNodeHandle(string name, List<string> freed) : INodeHandle
    {
        public string Name { get; } = name;
        public void Free() => freed.Add(Name);
        public void SetVisible(bool visible) { }
    }

    private sealed class TrackingNodeFactory(List<string> freed) : INodeFactory
    {
        public INodeHandle Create(string logicalName, string resourceId) => new TrackingNodeHandle(logicalName, freed);
    }

    [Fact]
    public void SndNodeManager_Recover_WhenSecondAliasLookupThrows_ReleasesFirstCreatedNode()
    {
        var freed = new List<string>();
        var manager = new SndNodeManager(new TrackingNodeFactory(freed), NullLogger.Instance);
        manager.SetSceneAliasResolver(alias => alias == "ok" ? "res://ok.tscn" : throw new KeyNotFoundException(alias));

        var meta = new NodeMetaData
        {
            Pairs = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["body"] = "ok",
                ["weapon"] = "missing_alias"
            }
        };

        Assert.Throws<KeyNotFoundException>(() => manager.Recover(meta));
        Assert.Equal(["body"], freed);
        Assert.Empty(manager.GetNodeNames());
    }

    [Fact]
    public void ObserverTopology_MountZeroKeyObserverOnTornDownEntity_RejectsSameSessionCoreAndWrapperEntities()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs, h => h.Runtime.SndWorld.RegisterStrategy(() => new ZeroKeyObserver()));

        // 1. Same-session torn-down SndEntity target (IsPendingKill == false, OwningSession matches live):
        //    must hit ObserverTopology.Mount's torn-down guard, not cross-session mismatch.
        var fg = host.Runtime.SessionManager.ForegroundSession!;
        var live = fg.Spawn(new SndMetaFluentBuilder("Live").Build());
        var tornSameSession = fg.Spawn(new SndMetaFluentBuilder("TornSameSession").Build());
        ((IEntityLifecycle)tornSameSession).TeardownOnly();

        Assert.False(tornSameSession.IsPendingKill);
        var targetEx = Assert.Throws<InvalidOperationException>(() =>
            live.MountObserverStrategy(tornSameSession, "test.r3.zero_key_observer"));
        Assert.Contains("torn down", targetEx.Message, StringComparison.OrdinalIgnoreCase);

        // 2. Direct ObserverTopology.Mount with torn-down observer or adapter-style DelegatingSndEntity wrapper
        //    (mimicking GodotSndEntity wrapping SndEntity) must also reject via IEntityLifecycle.IsTornDown.
        var logger = NullLogger.Instance;
        var rt = TestFactory.CreateRuntime(logger, new TestSndSceneHost(), new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        rt.SndWorld.RegisterStrategy(() => new ZeroKeyObserver());
        rt.SndWorld.StrategyPool.SealRegistration();

        var topology = new ObserverTopology(rt.SndWorld.StrategyPool, logger);
        topology.BindContext(NullSndContext.Instance);
        var contexts = ((ISndHookContextSource)NullSndContext.Instance).HookContexts;

        var rawLive = rt.SndWorld.CreateEntity(new NullNodeFactory(), contexts, logger, topology);
        rawLive.Name = "RawLive";
        var rawTorn = rt.SndWorld.CreateEntity(new NullNodeFactory(), contexts, logger, topology);
        rawTorn.Name = "RawTorn";
        var liveWrapper = new DelegatingSndEntity(rawLive);
        var tornWrapper = new DelegatingSndEntity(rawTorn);
        ((IEntityLifecycle)tornWrapper).TeardownOnly();

        Assert.False(tornWrapper.IsPendingKill);
        var wrapperTargetEx = Assert.Throws<InvalidOperationException>(() =>
            topology.Mount(liveWrapper, tornWrapper, "test.r3.zero_key_observer"));
        Assert.Contains("torn down", wrapperTargetEx.Message, StringComparison.OrdinalIgnoreCase);

        var wrapperObserverEx = Assert.Throws<InvalidOperationException>(() =>
            topology.Mount(tornWrapper, liveWrapper, "test.r3.zero_key_observer"));
        Assert.Contains("torn down", wrapperObserverEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ObserverTopology_MountZeroKeyObserverOnNonSubscribableTarget_RejectsWithoutPoolLeak()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs, h => h.Runtime.SndWorld.RegisterStrategy(() => new ZeroKeyObserver()));
        var fg = host.Runtime.SessionManager.ForegroundSession!;
        var live = fg.Spawn(new SndMetaFluentBuilder("Live").Build());
        var target = fg.Spawn(new SndMetaFluentBuilder("Target").Build());

        var pool = ((SndWorld)host.Runtime.SndWorld).StrategyPool;

        // 1. ReadOnlySndEntity (wrapped by ReadOnlySceneAccess) implements only ISndEntity, not ISndEntityRawSubscription.
        var readOnlyScene = new Origo.Core.Save.Meta.ReadOnlySceneAccess(fg);
        var readOnlyTarget = readOnlyScene.FindByName("Target")!;
        var readOnlyEx = Assert.Throws<InvalidOperationException>(() =>
            live.MountObserverStrategy(readOnlyTarget, "test.r3.zero_key_observer"));
        Assert.Contains("ISndEntityRawSubscription", readOnlyEx.Message, StringComparison.Ordinal);

        // 2. Plain DummySndEntity (also non-ISndEntityRawSubscription) must fail fast without leaking pool refcount.
        var dummyTarget = new DummySndEntity("DummyTarget");
        var dummyEx = Assert.Throws<InvalidOperationException>(() =>
            live.MountObserverStrategy(dummyTarget, "test.r3.zero_key_observer"));
        Assert.Contains("ISndEntityRawSubscription", dummyEx.Message, StringComparison.Ordinal);

        // Pool refcount must remain 0 (ReleaseStrategy throws when not acquired).
        Assert.Throws<InvalidOperationException>(() => pool.ReleaseStrategy("test.r3.zero_key_observer"));

        // Verify valid target still mounts and unmounts cleanly with refcount returning to 0.
        live.MountObserverStrategy(target, "test.r3.zero_key_observer");
        live.UnmountObserverStrategy(target, "test.r3.zero_key_observer");
        Assert.Throws<InvalidOperationException>(() => pool.ReleaseStrategy("test.r3.zero_key_observer"));
    }

    [Fact]
    public void ObserverTopology_MountOnTornDownEntityWhoseIsPendingKillThrows_ReportsTornDown()
    {
        var fs = new MemoryFileSystem();
        var logger = NullLogger.Instance;
        var rt = TestFactory.CreateRuntime(logger, new TestSndSceneHost(), new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        rt.SndWorld.RegisterStrategy(() => new ZeroKeyObserver());
        rt.SndWorld.StrategyPool.SealRegistration();

        var topology = new ObserverTopology(rt.SndWorld.StrategyPool, logger);
        topology.BindContext(NullSndContext.Instance);
        var contexts = ((ISndHookContextSource)NullSndContext.Instance).HookContexts;

        var live = rt.SndWorld.CreateEntity(new NullNodeFactory(), contexts, logger, topology);
        live.Name = "Live";
        var released = new ReleasedLikeEntity("ReleasedGodotLike");

        var targetEx = Assert.Throws<InvalidOperationException>(() =>
            topology.Mount(live, released, "test.r3.zero_key_observer"));
        Assert.Contains("torn down", targetEx.Message, StringComparison.OrdinalIgnoreCase);

        var observerEx = Assert.Throws<InvalidOperationException>(() =>
            topology.Mount(released, live, "test.r3.zero_key_observer"));
        Assert.Contains("torn down", observerEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EntityTransientState_InMemoryOnly_ExcludedFromMeta_ClearedOnTeardown()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs);

        var session = host.Runtime.SessionManager.ForegroundSession!;
        var entity = session.Spawn(new SndMetaFluentBuilder("transient_probe").Build());
        var marker = new object();

        entity.SetTransient("cache", marker);
        Assert.True(entity.TryGetTransient<object>("cache", out var fetched));
        Assert.Same(marker, fetched);
        Assert.False(entity.TryGetTransient<string>("cache", out _));

        var meta = ((IEntityLifecycle)entity).BuildMetaData();
        Assert.False(meta.DataMetaData!.Pairs.ContainsKey("cache"));

        Assert.True(entity.RemoveTransient("cache"));
        Assert.False(entity.TryGetTransient<object>("cache", out _));

        entity.SetTransient("teardown_key", "alive");
        session.RequestKillEntity("transient_probe");
        host.DriveFrame(0.016);
        Assert.False(entity.TryGetTransient<string>("teardown_key", out _));
    }

    [Fact]
    public void ActiveStrategyResult_AndDirectTypedInput_WorkEndToEnd()
    {
        var fs = new MemoryFileSystem();
        using var host = CreateHost(fs, h =>
            h.Runtime.SndWorld.RegisterStrategy(() => new DirectInputActiveStrategy()));

        var entity = host.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("active_probe")
                .AddActiveStrategy(DirectInputActiveStrategy.Index)
                .Build());

        var okResult = entity.InvokeStrategy(DirectInputActiveStrategy.Index, new DirectPayload(5));
        Assert.True(ActiveStrategyResults.IsOk(okResult));
        Assert.False(ActiveStrategyResults.TryGetError(okResult, out _));

        var failResult = entity.InvokeStrategy(DirectInputActiveStrategy.Index, new DirectPayload(-1));
        Assert.False(ActiveStrategyResults.IsOk(failResult));
        Assert.True(ActiveStrategyResults.TryGetError(failResult, out var err));
        Assert.Equal("value must be non-negative", err);

        var jsonOk = entity.InvokeStrategy(DirectInputActiveStrategy.Index, """{"Value":3}""");
        Assert.True(ActiveStrategyResults.IsOk(jsonOk));

        Assert.True(ActiveStrategyResults.IsOk(ActiveStrategyResults.Ok()));
        Assert.True(ActiveStrategyResults.TryGetError(ActiveStrategyResults.Err("oops"), out var wireErr));
        Assert.Equal("oops", wireErr);
    }

    [Fact]
    public void StrategyPhase_RunsCrossEntityAscendingOrder_AndRejectsInvalidPhaseConfig()
    {
        var events = new List<string>();
        _events.Value = events;
        try
        {
            var fs = new MemoryFileSystem();
            using var host = CreateHost(fs, h =>
            {
                h.Runtime.SndWorld.RegisterStrategy(() => new PhaseZeroStrategy());
                h.Runtime.SndWorld.RegisterStrategy(() => new PhaseTenStrategy());
                h.Runtime.SndWorld.RegisterStrategy(() => new PhaseHundredStrategy());
            });

            var session = host.Runtime.SessionManager.ForegroundSession!;
            session.Spawn(new SndMetaFluentBuilder("e1")
                .AddLifecycleStrategy(PhaseHundredStrategy.Index)
                .AddLifecycleStrategy(PhaseZeroStrategy.Index)
                .Build());
            session.Spawn(new SndMetaFluentBuilder("e2")
                .AddLifecycleStrategy(PhaseTenStrategy.Index)
                .AddLifecycleStrategy(PhaseZeroStrategy.Index)
                .AddLifecycleStrategy(PhaseHundredStrategy.Index)
                .Build());

            host.DriveFrame(0.016);

            Assert.Equal(["e1:0", "e2:0", "e2:10", "e1:100", "e2:100"], events);
        }
        finally
        {
            _events.Value = null;
        }

        var poolCross = new SndStrategyPool(NullLogger.Instance);
        poolCross.Register(() => new PhaseZeroStrategy());
        poolCross.Register(() => new InvalidCrossPhaseAfterStrategy());
        Assert.Throws<InvalidOperationException>(() => poolCross.SealRegistration());

        var poolActive = new SndStrategyPool(NullLogger.Instance);
        Assert.Throws<InvalidOperationException>(() => poolActive.Register(() => new InvalidActiveNonZeroPhaseStrategy()));
    }

    [Fact]
    public void SessionRun_ReleaseAllEntitiesAndClear_WhenReleaseStrategiesThrows_StillRunsTeardownOnly()
    {
        var fs = new MemoryFileSystem();
        var logger = new TestLogger();
        var probeEntity = new ReleaseThrowsTeardownProbeEntity("probe");
        var sceneHost = new SingleEntityProbeSceneHost(probeEntity);
        var runtime = TestFactory.CreateRuntime(
            logger,
            sceneHost,
            new Origo.Core.Serialization.TypeStringMapping(),
            new Blackboard.Blackboard(),
            fs);
        var io = TestFactory.CreateIoGateway(fs);
        var meta = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, io, meta, pathResolver, "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        var progress = ctx.CreateProgressRun("000", isSyntheticSave: true);
        var manager = (SessionManager)progress.SessionManager;
        manager.CreateForegroundSession("lvl_probe");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            manager.DestroySession(ISessionManager.ForegroundKey));
        Assert.Contains("release_strategies_boom", ex.Message, StringComparison.Ordinal);
        Assert.True(probeEntity.TeardownCalled);
        Assert.Empty(sceneHost.GetEntities());

        // Same isolation contract for SessionRun.KillPendingCore.
        var pendingProbe = new ReleaseThrowsTeardownProbeEntity("pending_probe") { IsPendingKill = true };
        var pendingHost = new SingleEntityProbeSceneHost(pendingProbe);
        var pendingRuntime = TestFactory.CreateRuntime(
            logger,
            pendingHost,
            new Origo.Core.Serialization.TypeStringMapping(),
            new Blackboard.Blackboard(),
            fs);
        var pendingCtx = new SndContext(new SndContextParameters(
            pendingRuntime, io, meta, pathResolver, "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        var pendingProgress = pendingCtx.CreateProgressRun("001", isSyntheticSave: true);
        var pendingManager = (SessionManager)pendingProgress.SessionManager;
        pendingManager.CreateForegroundSession("lvl_pending");

        var killEx = Assert.Throws<InvalidOperationException>(() =>
            ((ISessionManagerFrameDriver)pendingManager).KillPendingAllSessions());
        Assert.Contains("release_strategies_boom", killEx.Message, StringComparison.Ordinal);
        Assert.True(pendingProbe.TeardownCalled);
        Assert.Empty(pendingHost.GetEntities());
    }

    private sealed record DirectPayload(int Value);

    [StrategyIndex("test.r3.direct_active")]
    private sealed class DirectInputActiveStrategy : ActiveStrategyJsonBase<DirectPayload>
    {
        public const string Index = "test.r3.direct_active";

        protected override object? Execute(ISndEntity entity, IStrategyContext ctx, DirectPayload input) =>
            input.Value < 0
                ? ActiveStrategyResult.Fail("value must be non-negative")
                : ActiveStrategyResult.Ok();
    }

    [StrategyIndex("test.r3.phase0", Phase = 0)]
    private sealed class PhaseZeroStrategy : LifecycleStrategyBase
    {
        public const string Index = "test.r3.phase0";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            _events.Value?.Add($"{entity.Name}:0");
    }

    [StrategyIndex("test.r3.phase10", Phase = 10)]
    private sealed class PhaseTenStrategy : LifecycleStrategyBase
    {
        public const string Index = "test.r3.phase10";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            _events.Value?.Add($"{entity.Name}:10");
    }

    [StrategyIndex("test.r3.phase100", Phase = 100)]
    private sealed class PhaseHundredStrategy : LifecycleStrategyBase
    {
        public const string Index = "test.r3.phase100";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            _events.Value?.Add($"{entity.Name}:100");
    }

    [StrategyIndex("test.r3.cross_phase_bad", Phase = 10, After = ["test.r3.phase0"])]
    private sealed class InvalidCrossPhaseAfterStrategy : LifecycleStrategyBase;

    [StrategyIndex("test.r3.active_bad_phase", Phase = 5)]
    private sealed class InvalidActiveNonZeroPhaseStrategy : ActiveStrategyBase
    {
        public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input) => null;
    }

    private sealed class SingleEntityProbeSceneHost(ISndEntity entity) : ISndSceneHost
    {
        private readonly List<ISndEntity> _entities = [entity];

        public ISndEntity CreateEntity(SndMetaData metaData) => throw new NotSupportedException();
        public void RemoveEntity(string name) => _entities.RemoveAll(e => e.Name == name);
        public void RemoveAllEntities() => _entities.Clear();
        public void RequestKillEntity(string name) => throw new NotSupportedException();
        public IReadOnlyCollection<ISndEntity> GetEntities() => [.. _entities];
        public ISndEntity? FindByName(string name) => _entities.Find(e => e.Name == name);
        public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];
        public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex) => [];
        public IReadOnlyList<SndMetaData> BuildMetaList() => [];
        public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList) { }
        public void ProcessAll(double delta) { }
    }

    private sealed class ReleaseThrowsTeardownProbeEntity(string name) : ISndEntity, IEntityLifecycle
    {
        public bool TeardownCalled { get; private set; }
        public string Name => name;
        public bool IsPendingKill { get; set; }
        public ISessionRun OwningSession => throw new NotSupportedException();
        bool IEntityLifecycle.IsTornDown => TeardownCalled;

        public void SetData<T>(string key, T value) => throw new NotSupportedException();
        public T GetData<T>(string key) where T : notnull => throw new NotSupportedException();
        public (bool found, T? value) TryGetData<T>(string key) => (false, default);
        public bool RemoveData(string key) => false;
        public bool ContainsData(string key) => false;
        public IReadOnlyCollection<string> GetDataKeys() => [];
        public INodeHandle GetNode(string key) => throw new NotSupportedException();
        public IReadOnlyCollection<string> GetNodeNames() => [];
        public void AddStrategy(string index) => throw new NotSupportedException();
        public void RemoveStrategy(string index) => throw new NotSupportedException();
        public bool HasStrategy(string index) => false;
        public void AddActiveStrategy(string index) => throw new NotSupportedException();
        public void RemoveActiveStrategy(string index) => throw new NotSupportedException();
        public bool HasActiveStrategy(string index) => false;
        public object? InvokeStrategy(string strategyIndex, object? input = null) => throw new NotSupportedException();
        public void SetTransient<T>(string key, T value) where T : notnull => throw new NotSupportedException();
        public bool TryGetTransient<T>(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value) { value = default; return false; }
        public bool RemoveTransient(string key) => false;
        public void MountObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public void UnmountObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public bool HasObserverStrategy(ISndEntity target, string observerIndex) => false;
        void IEntityLifecycle.RecoverForLifecycle(SndMetaData metaData) { }
        void IEntityLifecycle.FireAfterSpawnHooks() { }
        void IEntityLifecycle.FireAfterLoadHooks() { }
        void IEntityLifecycle.FireBeforeSaveHooks(IBeforeSaveContext context) { }
        void IEntityLifecycle.FireBeforeQuitHooks() { }
        void IEntityLifecycle.FireBeforeDeadHooks() { }
        void IEntityLifecycle.ReleaseStrategiesOnly() => throw new InvalidOperationException("release_strategies_boom");
        void IEntityLifecycle.TeardownOnly() => TeardownCalled = true;
        void IEntityLifecycle.TeardownObserverBindings() { }
        SndMetaData IEntityLifecycle.BuildMetaData() => new() { Name = name };
    }

    /// <summary>
    ///     Mimics a released <c>GodotSndEntity</c>: <see cref="IEntityLifecycle.IsTornDown"/>
    ///     returns <c>true</c> while <see cref="ISndEntity.IsPendingKill"/> throws because the
    ///     backing Core entity was cleared on detach.
    /// </summary>
    private sealed class ReleasedLikeEntity(string name) : ISndEntity, IEntityLifecycle, ISndEntityRawSubscription
    {
        public string Name => name;
        public bool IsPendingKill => throw new InvalidOperationException("Entity has been released from manager.");
        public ISessionRun OwningSession => throw new InvalidOperationException("No backing entity.");
        bool IEntityLifecycle.IsTornDown => true;

        public void SetData<T>(string key, T value) => throw new NotSupportedException();
        public T GetData<T>(string key) where T : notnull => throw new NotSupportedException();
        public (bool found, T? value) TryGetData<T>(string key) => throw new NotSupportedException();
        public bool RemoveData(string key) => throw new NotSupportedException();
        public bool ContainsData(string key) => throw new NotSupportedException();
        public IReadOnlyCollection<string> GetDataKeys() => throw new NotSupportedException();
        public INodeHandle GetNode(string key) => throw new NotSupportedException();
        public IReadOnlyCollection<string> GetNodeNames() => throw new NotSupportedException();
        public void AddStrategy(string index) => throw new NotSupportedException();
        public void RemoveStrategy(string index) => throw new NotSupportedException();
        public bool HasStrategy(string index) => throw new NotSupportedException();
        public void AddActiveStrategy(string index) => throw new NotSupportedException();
        public void RemoveActiveStrategy(string index) => throw new NotSupportedException();
        public bool HasActiveStrategy(string index) => throw new NotSupportedException();
        public object? InvokeStrategy(string strategyIndex, object? input = null) => throw new NotSupportedException();
        public void SetTransient<T>(string key, T value) where T : notnull => throw new NotSupportedException();
        public bool TryGetTransient<T>(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value) => throw new NotSupportedException();
        public bool RemoveTransient(string key) => throw new NotSupportedException();
        public void MountObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public void UnmountObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public bool HasObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
        void ISndEntityRawSubscription.SubscribeDataRaw(string key, Action<ISndEntity, TypedData, TypedData> callback, Func<ISndEntity, TypedData, TypedData, bool>? filter) => throw new NotSupportedException();
        void ISndEntityRawSubscription.UnsubscribeDataRaw(string key, Action<ISndEntity, TypedData, TypedData> callback) => throw new NotSupportedException();
        void IEntityLifecycle.RecoverForLifecycle(SndMetaData metaData) => throw new NotSupportedException();
        void IEntityLifecycle.FireAfterSpawnHooks() => throw new NotSupportedException();
        void IEntityLifecycle.FireAfterLoadHooks() => throw new NotSupportedException();
        void IEntityLifecycle.FireBeforeSaveHooks(IBeforeSaveContext context) => throw new NotSupportedException();
        void IEntityLifecycle.FireBeforeQuitHooks() => throw new NotSupportedException();
        void IEntityLifecycle.FireBeforeDeadHooks() => throw new NotSupportedException();
        void IEntityLifecycle.ReleaseStrategiesOnly() => throw new NotSupportedException();
        void IEntityLifecycle.TeardownOnly() => throw new NotSupportedException();
        void IEntityLifecycle.TeardownObserverBindings() => throw new NotSupportedException();
        SndMetaData IEntityLifecycle.BuildMetaData() => throw new NotSupportedException();
    }
}
