using System;
using System.Collections.Generic;
using Origo.Core;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Blackboard;
using Origo.Core.DataSource;
using Origo.Core.Save;
using Origo.Core.Save.Meta;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Origo.TestSupport;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Behavior tests for entity data removal/inspection, strategy presence
///     queries, logger exposure on strategy/state-machine/runtime contexts,
///     generic <see cref="TypedData.From{T}" /> / <see cref="SndMetaFluentBuilder.SetData{T}" />,
///     and deferred <see cref="Origo.Core.Abstractions.Lifecycle.ISessionRun.RequestSpawn" /> /
///     <see cref="Origo.Core.Abstractions.Lifecycle.ISessionRun.RequestSpawnMany" />.
/// </summary>
public sealed class FrameworkCapabilityAdditionsTests
{
    // ── 1. ISndDataAccess: RemoveData / ContainsData / GetDataKeys ──

    [Fact]
    public void SndDataAccess_RemoveContainsAndGetKeys_WorkAndNotifyObservers()
    {
        var events = new List<(string Key, TypedData OldVal, TypedData NewVal)>();
        DataRemovalObserver.Sink = events;
        try
        {
            var logger = new CapturingLogger();
            using var host = CreateBootstrappedHost(logger, world =>
            {
                world.RegisterStrategy(() => new DataRemovalObserver());
            });

            var session = host.Runtime.SessionManager.ForegroundSession!;
            var entity = session.Spawn(new SndMetaFluentBuilder("item")
                .SetInt("hp", 50)
                .SetString("tag", "temp")
                .Build());

            entity.MountObserverStrategy(entity, "test.cap.removal_observer");

            Assert.True(entity.ContainsData("hp"));
            Assert.True(entity.ContainsData("tag"));
            Assert.False(entity.ContainsData("missing"));

            var snapshot = entity.GetDataKeys();
            Assert.Contains("hp", snapshot);
            Assert.Contains("tag", snapshot);

            Assert.True(entity.RemoveData("tag"));
            Assert.False(entity.ContainsData("tag"));
            Assert.False(entity.RemoveData("tag"));
            Assert.DoesNotContain("tag", entity.GetDataKeys());
            // Earlier snapshot is unaffected by later mutation.
            Assert.Contains("tag", snapshot);

            var (found, _) = entity.TryGetData<string>("tag");
            Assert.False(found);

            Assert.Single(events);
            Assert.Equal("tag", events[0].Key);
            Assert.True(events[0].OldVal.TryGetString(out var oldTag) && oldTag == "temp");
            Assert.True(events[0].NewVal.IsNull);

            Assert.Throws<ArgumentException>(() => entity.RemoveData(" "));
            Assert.Throws<ArgumentException>(() => entity.ContainsData(""));
        }
        finally
        {
            DataRemovalObserver.Sink = null;
        }
    }

    // ── 2. IBlackboard: Remove / ContainsKey across Blackboard, PersistentBlackboard, ReadOnlyBlackboard ──

    [Fact]
    public void Blackboard_RemoveAndContainsKey_WorkAndValidateKeys()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("k1", 42);
        Assert.True(bb.ContainsKey("k1"));
        Assert.False(bb.ContainsKey("k2"));

        Assert.True(bb.Remove("k1"));
        Assert.False(bb.ContainsKey("k1"));
        Assert.False(bb.Remove("k1"));

        Assert.Throws<ArgumentException>(() => bb.Remove(" "));
        Assert.Throws<ArgumentException>(() => bb.ContainsKey(""));
    }

    [Fact]
    public void PersistentBlackboard_RemoveAndContainsKey_PersistAcrossReload()
    {
        var fs = new TestMemoryFileSystem();
        var meta = DataSourceFactory.CreateFileMetaAccess(fs);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var registry = DataSourceFactory.CreateDefaultRegistry(new TypeStringMapping());
        const string path = "/sys/bb.json";

        var pbb = new PersistentBlackboard(meta, pathResolver, path, io, registry, new Blackboard.Blackboard());
        pbb.SetValue("a", 1);
        pbb.SetValue("b", 2);
        Assert.True(pbb.ContainsKey("a"));
        Assert.True(pbb.Remove("a"));
        Assert.False(pbb.ContainsKey("a"));
        Assert.False(pbb.Remove("a"));

        var reloaded = new PersistentBlackboard(meta, pathResolver, path, io, registry, new Blackboard.Blackboard());
        reloaded.LoadFromDisk();
        Assert.False(reloaded.ContainsKey("a"));
        Assert.True(reloaded.ContainsKey("b"));
    }

    [Fact]
    public void ReadOnlyBlackboard_ContainsKeyReadsAndRemoveThrows()
    {
        var inner = new Blackboard.Blackboard();
        inner.SetValue("x", 10);
        var ro = new ReadOnlyBlackboard(inner);

        Assert.True(ro.ContainsKey("x"));
        Assert.False(ro.ContainsKey("y"));
        Assert.Throws<InvalidOperationException>(() => ro.Remove("x"));
    }

    // ── 3. ISndStrategyAccess.HasStrategy & ISndActiveStrategyAccess.HasActiveStrategy ──

    [Fact]
    public void StrategyPresenceQueries_TrackMountAndUnmount()
    {
        var logger = new CapturingLogger();
        using var host = CreateBootstrappedHost(logger, world =>
        {
            world.RegisterStrategy(() => new NoOpLifecycleStrategy());
            world.RegisterStrategy(() => new EchoActiveStrategy());
        });

        var session = host.Runtime.SessionManager.ForegroundSession!;
        var entity = session.Spawn(new SndMetaFluentBuilder("actor").Build());

        Assert.False(entity.HasStrategy("test.cap.noop"));
        Assert.False(entity.HasActiveStrategy("test.cap.echo"));

        entity.AddStrategy("test.cap.noop");
        entity.AddActiveStrategy("test.cap.echo");

        Assert.True(entity.HasStrategy("test.cap.noop"));
        Assert.True(entity.HasActiveStrategy("test.cap.echo"));

        entity.RemoveStrategy("test.cap.noop");
        entity.RemoveActiveStrategy("test.cap.echo");

        Assert.False(entity.HasStrategy("test.cap.noop"));
        Assert.False(entity.HasActiveStrategy("test.cap.echo"));

        Assert.Throws<ArgumentException>(() => entity.HasStrategy(" "));
        Assert.Throws<ArgumentException>(() => entity.HasActiveStrategy(""));
    }

    // ── 4. ILogger on Runtime, Strategy, BeforeSave, BeforeQuit, and StateMachine contexts ──

    [Fact]
    public void Logger_IsExposedOnAllContextsAndRoutesToHostLogger()
    {
        var logger = new CapturingLogger();
        using var host = CreateBootstrappedHost(logger, world =>
        {
            world.RegisterStrategy(() => new LoggingLifecycleStrategy());
            world.RegisterStrategy(() => new LoggingActiveStrategy());
            world.RegisterStrategy(() => new LoggingSmPushStrategy());
            world.RegisterStrategy(() => new LoggingSmPopStrategy());
        });

        Assert.Same(logger, host.Context.Runtime.Logger);

        var session = host.Runtime.SessionManager.ForegroundSession!;
        var entity = session.Spawn(new SndMetaFluentBuilder("logger_actor")
            .AddLifecycleStrategy("test.cap.log_lifecycle")
            .AddActiveStrategy("test.cap.log_active")
            .Build());

        entity.InvokeStrategy("test.cap.log_active", "ping");

        var sm = session.GetSessionStateMachines().CreateOrGet(
            "flow", "test.cap.sm_push", "test.cap.sm_pop");
        sm.Push("active");
        sm.TryPopRuntime(out _);

        host.Context.Persistence.Save.RequestSaveGame("slot_log");
        host.DriveFrame(0.016);

        host.Context.Shutdown();

        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "AfterSpawn");
        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "Active:ping");
        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "SmPush:active");
        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "SmPop:active");
        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "Process");
        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "BeforeSave");
        Assert.Contains(logger.Entries, e => e.Tag == "CapTest" && e.Message == "BeforeQuit");
    }

    // ── 5. TypedData.From<T> and SndMetaFluentBuilder.SetData<T> ──

    [Fact]
    public void TypedDataFrom_AndFluentSetData_SupportPrimitivesAndCustomTypes()
    {
        var intTd = TypedData.From(123);
        Assert.True(intTd.TryGetInt32(out var iv) && iv == 123);

        var strTd = TypedData.From("hello");
        Assert.True(strTd.TryGetString(out var sv) && sv == "hello");

        var custom = new CustomPayload(7, "gem");
        var customTd = TypedData.From(custom);
        Assert.Equal(typeof(CustomPayload), customTd.DataType);

        Assert.Throws<ArgumentNullException>(() => TypedData.From<string>(null!));

        var meta = new SndMetaFluentBuilder("tile")
            .SetData("count", 4)
            .SetData("label", "ruby")
            .SetData("payload", custom)
            .Build();

        Assert.Throws<ArgumentNullException>(() => new SndMetaFluentBuilder("x").SetData<string>("k", null!));
        Assert.Throws<ArgumentException>(() => new SndMetaFluentBuilder("x").SetData(" ", 1));

        var logger = new CapturingLogger();
        using var host = CreateBootstrappedHost(logger, _ => { });
        var entity = host.Runtime.SessionManager.ForegroundSession!.Spawn(meta);

        Assert.Equal(4, entity.GetData<int>("count"));
        Assert.Equal("ruby", entity.GetData<string>("label"));
        Assert.Equal(custom, entity.GetData<CustomPayload>("payload"));
    }

    // ── 6. ISessionRun.RequestSpawn / RequestSpawnMany ──

    [Fact]
    public void RequestSpawn_DuringProcess_RunsAfterKillPendingAndBeforeSave()
    {
        var logger = new CapturingLogger();
        using var host = CreateBootstrappedHost(logger, world =>
        {
            world.RegisterStrategy(() => new ReplaceInProcessStrategy());
        });

        var session = host.Runtime.SessionManager.ForegroundSession!;
        session.Spawn(new SndMetaFluentBuilder("slot_a")
            .AddLifecycleStrategy("test.cap.replace_in_process")
            .SetInt("gen", 1)
            .Build());

        // Request a save in the same frame; the replacement spawned via RequestSpawn
        // must replace the killed entity without a name collision AND be captured in the save.
        host.Context.Persistence.Save.RequestSaveGame("after_replace");
        host.DriveFrame(0.016);

        var live = session.FindByName("slot_a");
        Assert.NotNull(live);
        Assert.Equal(2, live!.GetData<int>("gen"));

        var extra = session.FindByName("slot_b");
        Assert.NotNull(extra);
        Assert.Equal(99, extra!.GetData<int>("gen"));

        // Verify the saved snapshot captured the spawned replacements.
        host.Context.Persistence.Save.RequestLoadGame("after_replace");
        host.DriveFrame(0.016);

        var loadedSession = host.Runtime.SessionManager.ForegroundSession!;
        Assert.Equal(2, loadedSession.FindByName("slot_a")!.GetData<int>("gen"));
        Assert.Equal(99, loadedSession.FindByName("slot_b")!.GetData<int>("gen"));
    }

    [Fact]
    public void RequestSpawn_ValidatesInputAtomicallyAndDefersRecursiveSpawnsToNextFrame()
    {
        var logger = new CapturingLogger();
        using var host = CreateBootstrappedHost(logger, world =>
        {
            world.RegisterStrategy(() => new ChainSpawnOnAfterSpawnStrategy());
        });

        var session = host.Runtime.SessionManager.ForegroundSession!;
        Assert.Throws<ArgumentNullException>(() => session.RequestSpawn(null!));
        Assert.Throws<ArgumentException>(() => session.RequestSpawn(new SndMetaData { Name = " " }));
        Assert.Throws<ArgumentNullException>(() => session.RequestSpawnMany(null!));

        // Atomic validation: second entry is invalid so first must NOT be enqueued.
        Assert.Throws<ArgumentException>(() => session.RequestSpawnMany(
            new SndMetaFluentBuilder("valid_first").Build(),
            new SndMetaData { Name = "" }));

        host.DriveFrame(0.016);
        Assert.Null(session.FindByName("valid_first"));

        // Single-snapshot drain: parent spawns child in AfterSpawn; child appears on the NEXT frame.
        session.RequestSpawn(new SndMetaFluentBuilder("chain_parent")
            .AddLifecycleStrategy("test.cap.chain_spawn")
            .Build());

        host.DriveFrame(0.016);
        Assert.NotNull(session.FindByName("chain_parent"));
        Assert.Null(session.FindByName("chain_child"));

        host.DriveFrame(0.016);
        Assert.NotNull(session.FindByName("chain_child"));
    }

    // ── Helpers & Test Strategies ──

    private static OrigoHost CreateBootstrappedHost(
        ILogger logger,
        Action<Origo.Core.Abstractions.Runtime.ISndWorldAccess> registerStrategies)
    {
        var fs = new TestMemoryFileSystem();
        fs.WriteAllText("/entry/entry.json",
            """
            {
              "levels": {
                "main": { "snd_scene": "/initial/levels/main/snd_scene.json", "type": "main_menu" }
              },
              "main_menu_level": "main"
            }
            """,
            overwrite: true);
        fs.WriteAllText("/initial/levels/main/snd_scene.json", "[]", overwrite: true);

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Test", "0.2.0", ":3"),
            FileSystem = fs,
            Logger = logger,
            AutoDiscoverStrategies = false,
            EntryConfigPath = "/entry/entry.json",
            InitialSaveRootPath = "/initial",
            SaveRootPath = "/saves"
        });
        registerStrategies(host.Runtime.SndWorld);
        host.Bootstrap();
        host.DriveFrame(0);
        return host;
    }

    private sealed record CustomPayload(int Id, string Name);

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, string Tag, string Message)> Entries { get; } = [];

        public void Log(LogLevel level, string tag, string message) =>
            Entries.Add((level, tag, message));
    }

    [StrategyIndex("test.cap.removal_observer")]
    [ObserveData("tag")]
    private sealed class DataRemovalObserver : ObserverStrategyBase
    {
        [ThreadStatic]
        internal static List<(string Key, TypedData OldVal, TypedData NewVal)>? Sink;

        public override void OnDataChanged(ISndEntity entity, IStrategyContext ctx, ISndEntity target,
            string dataKey, TypedData oldValue, TypedData newValue)
            => Sink?.Add((dataKey, oldValue, newValue));
    }

    [StrategyIndex("test.cap.noop")]
    private sealed class NoOpLifecycleStrategy : LifecycleStrategyBase
    {
    }

    [StrategyIndex("test.cap.echo")]
    private sealed class EchoActiveStrategy : ActiveStrategyBase
    {
        public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input) => input;
    }

    [StrategyIndex("test.cap.log_lifecycle")]
    private sealed class LoggingLifecycleStrategy : LifecycleStrategyBase
    {
        public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
            => ctx.Logger.Log(LogLevel.Info, "CapTest", "AfterSpawn");

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
            => ctx.Logger.Log(LogLevel.Info, "CapTest", "Process");

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
            => ctx.Logger.Log(LogLevel.Info, "CapTest", "BeforeSave");

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
            => ctx.Logger.Log(LogLevel.Info, "CapTest", "BeforeQuit");
    }

    [StrategyIndex("test.cap.log_active")]
    private sealed class LoggingActiveStrategy : ActiveStrategyBase
    {
        public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input)
        {
            ctx.Logger.Log(LogLevel.Info, "CapTest", $"Active:{input}");
            return input;
        }
    }

    [StrategyIndex("test.cap.sm_push")]
    private sealed class LoggingSmPushStrategy : StateMachineStrategyBase
    {
        public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
            => ctx.Logger.Log(LogLevel.Info, "CapTest", $"SmPush:{context.AfterTop}");
    }

    [StrategyIndex("test.cap.sm_pop")]
    private sealed class LoggingSmPopStrategy : StateMachineStrategyBase
    {
        public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
            => ctx.Logger.Log(LogLevel.Info, "CapTest", $"SmPop:{context.BeforeTop}");
    }

    [StrategyIndex("test.cap.replace_in_process")]
    private sealed class ReplaceInProcessStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            if (entity.GetData<int>("gen") != 1)
                return;

            entity.OwningSession.RequestKillEntity(entity.Name);
            entity.OwningSession.RequestSpawnMany(
                new SndMetaFluentBuilder("slot_a").SetInt("gen", 2).Build(),
                new SndMetaFluentBuilder("slot_b").SetInt("gen", 99).Build());
        }
    }

    [StrategyIndex("test.cap.chain_spawn")]
    private sealed class ChainSpawnOnAfterSpawnStrategy : LifecycleStrategyBase
    {
        public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
        {
            if (entity.Name == "chain_parent")
                entity.OwningSession.RequestSpawn(new SndMetaFluentBuilder("chain_child").Build());
        }
    }
}
