using System;
using System.Collections.Generic;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Compatibility contract tests that drive the supported shell entry surface
///     (<see cref="OrigoHost" /> and the stable Contracts companions) and pin the
///     lifecycle, observer, fail-fast, and state-transition behavior the shell
///     promises to kernel-version changes.
/// </summary>
public class ShellCompatibilityContractTests
{
    private static OrigoHost CreateHost(MemoryFileSystem fileSystem)
    {
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Compatibility", "1.0.0", "compatibility"),
            FileSystem = fileSystem,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            AutoDiscoverStrategies = false,
        });
        fileSystem.WriteAllText("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""",
            overwrite: true);
        fileSystem.WriteAllText("res://levels/main_menu.json", "[]", overwrite: true);
        return host;
    }

    [Fact]
    public void ShellEntry_LifecycleOrdering_IsPreservedThroughSaveLoad()
    {
        var events = new List<string>();
        LifecycleProbeState.Events = events;
        try
        {
            var host = CreateHost(new MemoryFileSystem());
            host.Runtime.SndWorld.RegisterStrategy(static () => new LifecycleProbeStrategy());
            host.Bootstrap();
            host.DriveFrame(0.016);

            var session = host.Runtime.SessionManager.ForegroundSession;
            Assert.NotNull(session);
            session.Spawn(new SndMetaFluentBuilder("hero")
                .AddLifecycleStrategy(LifecycleProbeStrategy.Index)
                .SetInt("hp", 100)
                .Build());
            Assert.Contains($"after_spawn:hero", events);

            host.DriveFrame(0.016);
            Assert.Contains("process:hero", events);

            host.Context.Persistence.Save.RequestSaveGame("compat_lifecycle");
            host.DriveFrame(0.016);
            Assert.Contains("before_save:hero", events);

            host.Context.Persistence.Save.RequestLoadGame("compat_lifecycle");
            host.DriveFrame(0.016);

            var loadedSession = host.Runtime.SessionManager.ForegroundSession;
            Assert.NotNull(loadedSession);
            var loaded = loadedSession.FindByName("hero");
            Assert.NotNull(loaded);
            Assert.Contains("after_load:hero", events);

            loadedSession.RequestKillEntity("hero");
            host.DriveFrame(0.016);
            Assert.Contains("before_dead:hero", events);
            Assert.Null(loadedSession.FindByName("hero"));

            AssertOrder(
                events,
                "after_spawn:hero",
                "process:hero",
                "before_save:hero",
                "after_load:hero",
                "before_dead:hero");
        }
        finally
        {
            LifecycleProbeState.Events = null;
        }
    }

    [Fact]
    public void ShellEntry_ObserverRecovery_IsPreservedThroughSaveLoad()
    {
        var events = new List<string>();
        ObserverProbeState.Events = events;
        try
        {
            var host = CreateHost(new MemoryFileSystem());
            host.Runtime.SndWorld.RegisterStrategy(static () => new ObserverProbeStrategy());
            host.Bootstrap();
            host.DriveFrame(0.016);

            var session = host.Runtime.SessionManager.ForegroundSession;
            Assert.NotNull(session);
            var target = session.Spawn(new SndMetaFluentBuilder("target").SetInt("hp", 10).Build());
            var observer = session.Spawn(new SndMetaFluentBuilder("observer").Build());
            observer.MountObserverStrategy(target, ObserverProbeStrategy.Index);
            Assert.Contains("on_mounted:target", events);

            target.SetData("hp", 20);
            Assert.Contains("on_data_changed:target:hp", events);

            host.Context.Persistence.Save.RequestSaveGame("compat_observer");
            host.DriveFrame(0.016);

            // Recovery must re-mount the persisted observer binding after load.
            events.Clear();
            host.Context.Persistence.Save.RequestLoadGame("compat_observer");
            host.DriveFrame(0.016);

            var reloadedSession = host.Runtime.SessionManager.ForegroundSession;
            Assert.NotNull(reloadedSession);
            var reloadedTarget = reloadedSession.FindByName("target");
            var reloadedObserver = reloadedSession.FindByName("observer");
            Assert.NotNull(reloadedTarget);
            Assert.NotNull(reloadedObserver);
            Assert.Contains("on_mounted:target", events);

            reloadedTarget.SetData("hp", 30);
            Assert.Contains("on_data_changed:target:hp", events);
            Assert.Equal(30, reloadedTarget.GetData<int>("hp"));
        }
        finally
        {
            ObserverProbeState.Events = null;
        }
    }

    [Fact]
    public void ShellEntry_SystemBlackboardPersistence_IsPreservedAcrossHostRestart()
    {
        var fileSystem = new MemoryFileSystem();
        var host = CreateHost(fileSystem);
        host.Bootstrap();
        host.DriveFrame(0.016);
        host.Context.Persistence.Save.RequestSaveGame("continue_slot");
        host.DriveFrame(0.016);

        Assert.True(host.Context.Persistence.Lifecycle.HasContinueData(), "the first host must persist a continue target");
        Assert.True(fileSystem.FileExists("root/system.json"), "the system blackboard must be written under the save root");

        var restarted = CreateHost(fileSystem);
        restarted.Bootstrap();
        restarted.DriveFrame(0.016);

        Assert.True(restarted.Context.Persistence.Lifecycle.HasContinueData(),
            "the continue target must survive Core host recreation through the persisted system blackboard");
    }

    [Fact]
    public void ShellEntry_ShutdownFromQuitHook_IsNotUndoneByOuterWorkflow()
    {
        var host = CreateHost(new MemoryFileSystem());
        host.Runtime.SndWorld.RegisterStrategy(static () => new ShutdownOnQuitStrategy());
        host.Bootstrap();
        host.DriveFrame(0.016);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        session.Spawn(new SndMetaFluentBuilder("shutdown-probe")
            .AddLifecycleStrategy(ShutdownOnQuitStrategy.Index)
            .Build());

        ShutdownOnQuitProbeState.Context = host.Context;
        host.Context.Persistence.Lifecycle.RequestLoadMainMenuEntrySave();

        Assert.Throws<InvalidOperationException>(() => host.DriveFrame(0.016));

        Assert.Null(host.Context.State.ProgressBlackboard);
        Assert.Null(host.Runtime.SessionManager.ForegroundSession);
    }

    [Fact]
    public void ShellEntry_FailFastValidation_IsPreservedAfterBootstrap()
    {
        var host = CreateHost(new MemoryFileSystem());
        host.Runtime.SndWorld.RegisterStrategy(static () => new LifecycleProbeStrategy());
        host.Bootstrap();
        host.DriveFrame(0.016);

        // Strategy registration is sealed by Bootstrap; a late registration
        // must fail fast through the stable world contract.
        Assert.Throws<InvalidOperationException>(() =>
            host.Runtime.SndWorld.RegisterStrategy(static () => new LateProbeStrategy()));

        // Invalid save and entity operations surface their contract violations
        // on the shell facade instead of silently degrading.
        Assert.Throws<ArgumentException>(() => host.Context.Persistence.Save.RequestLoadGame("bad/id"));
        var session = host.Runtime.SessionManager.ForegroundSession;
        Assert.NotNull(session);
        Assert.Throws<ArgumentNullException>(() => session.Spawn(null!));
    }

    [Fact]
    public void ShellEntry_SessionStateTransitions_ArePreserved()
    {
        var events = new List<string>();
        LifecycleProbeState.Events = events;
        try
        {
            var host = CreateHost(new MemoryFileSystem());
            host.Runtime.SndWorld.RegisterStrategy(static () => new LifecycleProbeStrategy());
            host.Bootstrap();
            host.DriveFrame(0.016);

            var manager = host.Runtime.SessionManager;
            var background = manager.CreateBackgroundSession("background", "background_level", syncProcess: true);
            background.Spawn(new SndMetaFluentBuilder("worker")
                .AddLifecycleStrategy(LifecycleProbeStrategy.Index)
                .Build());
            Assert.Contains("after_spawn:worker", events);

            manager.DestroySession("background");
            Assert.Contains("before_quit:worker", events);
            Assert.DoesNotContain("background", manager.Keys);
        }
        finally
        {
            LifecycleProbeState.Events = null;
        }
    }

    private static void AssertOrder(List<string> events, params string[] expectedOrder)
    {
        var previous = -1;
        foreach (var expected in expectedOrder)
        {
            var index = events.IndexOf(expected);
            Assert.True(index >= 0, $"Missing lifecycle event '{expected}'. Events: {string.Join(", ", events)}");
            Assert.True(index > previous, $"Lifecycle event '{expected}' is out of order. Events: {string.Join(", ", events)}");
            previous = index;
        }
    }
}

internal static class LifecycleProbeState
{
    private static readonly System.Threading.AsyncLocal<List<string>?> _events = new();

    internal static List<string>? Events
    {
        get => _events.Value;
        set => _events.Value = value;
    }
}

[StrategyIndex(Index)]
internal sealed class LifecycleProbeStrategy : LifecycleStrategyBase
{
    internal const string Index = "compat.lifecycle.probe";

    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx) => Add("after_spawn", entity);
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => Add("process", entity);
    public override void AfterLoad(ISndEntity entity, IStrategyContext ctx) => Add("after_load", entity);
    public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) => Add("before_save", entity);
    public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) => Add("before_quit", entity);
    public override void BeforeDead(ISndEntity entity, IStrategyContext ctx) => Add("before_dead", entity);

    private static void Add(string phase, ISndEntity entity) =>
        LifecycleProbeState.Events?.Add($"{phase}:{entity.Name}");
}

internal static class ObserverProbeState
{
    private static readonly System.Threading.AsyncLocal<List<string>?> _events = new();

    internal static List<string>? Events
    {
        get => _events.Value;
        set => _events.Value = value;
    }
}

[StrategyIndex(Index)]
[ObserveData("hp")]
internal sealed class ObserverProbeStrategy : ObserverStrategyBase
{
    internal const string Index = "compat.observer.probe";

    public override void OnMounted(ISndEntity entity, IStrategyContext ctx, ISndEntity target) =>
        ObserverProbeState.Events?.Add($"on_mounted:{target.Name}");

    public override void OnDataChanged(ISndEntity entity, IStrategyContext ctx, ISndEntity target,
        string dataKey, TypedData oldValue, TypedData newValue) =>
        ObserverProbeState.Events?.Add($"on_data_changed:{target.Name}:{dataKey}");

    public override void OnUnmounted(ISndEntity entity, IStrategyContext ctx, ISndEntity target) =>
        ObserverProbeState.Events?.Add($"on_unmounted:{target.Name}");
}

[StrategyIndex(Index)]
internal sealed class LateProbeStrategy : LifecycleStrategyBase
{
    internal const string Index = "compat.lifecycle.late";
}

internal static class ShutdownOnQuitProbeState
{
    internal static ISndContext? Context { get; set; }
}

[StrategyIndex(Index)]
internal sealed class ShutdownOnQuitStrategy : LifecycleStrategyBase
{
    internal const string Index = "compat.shutdown.probe";

    public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) => ShutdownOnQuitProbeState.Context?.Shutdown();
}
