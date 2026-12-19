using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Node;
using Origo.Core.Logging;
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
