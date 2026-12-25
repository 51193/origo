using System;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Phase guard coverage for the runtime strategy hook view: while a
///     BeforeSave/BeforeQuit phase is active, a retained or fresh runtime view
///     must not mutate progress or session state machines; reads remain
///     available. The guard is phase-wide, so runtime hooks invoked from a
///     save/quit hook and state-machine quit hooks are covered too.
/// </summary>
public class ProgressStateMachinePhaseGuardTests
{
    private const string _machineKey = "phase_guard.machine";
    private const string _pushIndex = "phase_guard.push";
    private const string _popIndex = "phase_guard.pop";
    private const string _containerMutationIndex = "phase_guard.container_mutation";
    private const string _machineMutationIndex = "phase_guard.machine_mutation";
    private const string _observerMutationIndex = "phase_guard.observer_mutation";
    private const string _sessionMutationIndex = "phase_guard.session_mutation";
    private const string _sessionReadIndex = "phase_guard.session_read";
    private const string _quitSessionMutationIndex = "phase_guard.quit_session_mutation";
    private const string _nestedSpawnIndex = "phase_guard.nested_spawn";
    private const string _nestedChildIndex = "phase_guard.nested_child";
    private const string _quitStateMachineSeedIndex = "phase_guard.quit_state_machine_seed";
    private const string _quitStateMachinePopIndex = "phase_guard.quit_state_machine_pop";
    private const string _quitSessionStateMachineSeedIndex = "phase_guard.quit_session_state_machine_seed";
    private const string _quitSessionStateMachinePopIndex = "phase_guard.quit_session_state_machine_pop";

    [Fact]
    public void BeforeSave_CreateOrGetThroughRetainedRuntimeView_Throws()
    {
        RetainedRuntimeStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("retained", [RetainedRuntimeStrategy.Index]);
        harness.DriveFrame();

        harness.Context.Save.RequestSaveGame("phase_guard_save");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("Progress state machines cannot be mutated", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BeforeSave_TryGetThroughRetainedRuntimeView_IsAllowed()
    {
        ReadingRuntimeStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("reader", [ReadingRuntimeStrategy.Index]);
        harness.DriveFrame();

        harness.Context.Save.RequestSaveGame("phase_guard_read_save");
        harness.Context.FlushFrame();

        Assert.Equal("found", harness.GetEntityData<string>("reader", "read_result"));
    }

    [Fact]
    public void BeforeSave_CachedMachinePush_Throws()
    {
        CachingRuntimeStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("cacher", [CachingRuntimeStrategy.Index]);
        harness.DriveFrame();

        harness.Context.Save.RequestSaveGame("phase_guard_machine_save");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("Progress state machines cannot be mutated", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BeforeQuit_ObserverOnUnmountedProgressMutation_Throws()
    {
        ObserverMutationStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("observer_target", []);
        harness.SpawnEntity("observer_probe", []);
        harness.MountObserver("observer_probe", "observer_target", _observerMutationIndex);

        harness.Context.Shutdown();

        Assert.Equal("blocked", ObserverMutationStrategy.Result);
    }

    [Fact]
    public void BeforeSave_SessionStateMachineMutation_Throws()
    {
        SessionMutationStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("session_mutation", [_sessionMutationIndex]);

        harness.Context.Save.RequestSaveGame("session_guard_save");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("Session state machines cannot be mutated", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BeforeSave_SessionStateMachineTryGet_IsAllowed()
    {
        SessionReadStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("session_read", [_sessionReadIndex]);
        harness.DriveFrame();

        harness.Context.Save.RequestSaveGame("session_read_save");
        harness.Context.FlushFrame();

        Assert.Equal("found", harness.GetEntityData<string>("session_read", "session_read_result"));
    }

    [Fact]
    public void BeforeQuit_SessionStateMachineMutation_Throws()
    {
        QuitSessionMutationStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("quit_session", [_quitSessionMutationIndex]);
        harness.DriveFrame();

        harness.Context.Shutdown();

        Assert.Equal("blocked", QuitSessionMutationStrategy.Result);
    }

    [Fact]
    public void BeforeQuit_CreateOrGetThroughRetainedRuntimeView_Throws()
    {
        QuitMutationStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("quit_probe", [QuitMutationStrategy.Index]);
        harness.DriveFrame();

        harness.Context.Shutdown();

        Assert.Equal("blocked", QuitMutationStrategy.Result);
    }

    [Fact]
    public void BeforeSave_SpawnedEntityAfterSpawnMutation_Throws()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new NestedSpawnStrategy())
            .WithStrategy(() => new NestedChildStrategy())
            .WithStrategy(() => new ProbePushStrategy())
            .WithStrategy(() => new ProbePopStrategy())
            .Build();
        harness.SpawnEntity("nested_spawner", [_nestedSpawnIndex]);

        harness.Context.Save.RequestSaveGame("phase_guard_nested_save");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("while a BeforeSave or BeforeQuit hook phase is active", ex.Message, StringComparison.Ordinal);
        Assert.Null(harness.FindEntity("nested_child"));
        Assert.False(harness.FileSystem.DirectoryExists("root/save_phase_guard_nested_save"));

        harness.Context.Shutdown();
    }

    [Fact]
    public void BeforeQuit_ProgressStateMachineOnPopMutation_Throws()
    {
        QuitStateMachinePopStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("quit_state_machine", [_quitStateMachineSeedIndex]);
        harness.DriveFrame();

        harness.Context.Shutdown();

        Assert.Equal("blocked", QuitStateMachinePopStrategy.Result);
    }

    [Fact]
    public void BeforeQuit_SessionStateMachineOnPopMutation_Throws()
    {
        QuitSessionStateMachinePopStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("quit_session_state_machine", [_quitSessionStateMachineSeedIndex]);
        harness.DriveFrame();

        harness.Context.Shutdown();

        Assert.Equal("blocked", QuitSessionStateMachinePopStrategy.Result);
    }

    [Fact]
    public void BeforeSave_ContainerRemoveAndClearThroughRetainedRuntimeView_Throw()
    {
        ContainerMutationStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("container_mutation", [_containerMutationIndex]);
        harness.DriveFrame();

        harness.Context.Save.RequestSaveGame("phase_guard_container_save");
        harness.Context.FlushFrame();

        Assert.Equal(2, harness.GetEntityData<int>("container_mutation", "guarded_mutations"));
    }

    [Fact]
    public void BeforeSave_CachedMachinePopAndFlush_Throw()
    {
        MachineMutationStrategy.Reset();
        var harness = CreateHarness();
        harness.SpawnEntity("machine_mutation", [_machineMutationIndex]);
        harness.DriveFrame();

        harness.Context.Save.RequestSaveGame("phase_guard_machine_mutations_save");
        harness.Context.FlushFrame();

        Assert.Equal(3, harness.GetEntityData<int>("machine_mutation", "guarded_mutations"));
        Assert.Equal("level", harness.GetEntityData<string>("machine_mutation", "machine_top"));
    }

    private static GameplaySimulationHarness CreateHarness() =>
        GameplaySimulationHarness.Create()
            .WithStrategy(() => new ProbePushStrategy())
            .WithStrategy(() => new ProbePopStrategy())
            .WithStrategy(() => new RetainedRuntimeStrategy())
            .WithStrategy(() => new ReadingRuntimeStrategy())
            .WithStrategy(() => new CachingRuntimeStrategy())
            .WithStrategy(() => new QuitMutationStrategy())
            .WithStrategy(() => new ContainerMutationStrategy())
            .WithStrategy(() => new MachineMutationStrategy())
            .WithStrategy(() => new ObserverMutationStrategy())
            .WithStrategy(() => new SessionMutationStrategy())
            .WithStrategy(() => new SessionReadStrategy())
            .WithStrategy(() => new QuitSessionMutationStrategy())
            .WithStrategy(() => new QuitStateMachineSeedStrategy())
            .WithStrategy(() => new QuitStateMachinePopStrategy())
            .WithStrategy(() => new QuitSessionStateMachineSeedStrategy())
            .WithStrategy(() => new QuitSessionStateMachinePopStrategy())
            .Build();

    private static void CreateProbeMachine(IStrategyContext ctx) =>
        ctx.ProgressStateMachines!.CreateOrGet(_machineKey, _pushIndex, _popIndex);

    [StrategyIndex(_pushIndex)]
    private sealed class ProbePushStrategy : StateMachineStrategyBase
    {
    }

    [StrategyIndex(_popIndex)]
    private sealed class ProbePopStrategy : StateMachineStrategyBase
    {
    }

    private static readonly AsyncLocal<IStrategyContext?> _retainedRuntime = new();
    private static readonly AsyncLocal<IStrategyContext?> _readingRuntime = new();
    private static readonly AsyncLocal<IStrategyContext?> _cachingRuntime = new();
    private static readonly AsyncLocal<IStateMachine?> _cachingMachine = new();
    private static readonly AsyncLocal<IStrategyContext?> _quitMutationRuntime = new();
    private static readonly AsyncLocal<string?> _quitMutationResult = new();
    private static readonly AsyncLocal<IStrategyContext?> _containerMutationRuntime = new();
    private static readonly AsyncLocal<IStrategyContext?> _machineMutationRuntime = new();
    private static readonly AsyncLocal<IStateMachine?> _machineMutationMachine = new();
    private static readonly AsyncLocal<string?> _observerMutationResult = new();
    private static readonly AsyncLocal<string?> _quitSessionMutationResult = new();
    private static readonly AsyncLocal<IStrategyContext?> _quitStateMachineSeedRuntime = new();
    private static readonly AsyncLocal<string?> _quitStateMachinePopResult = new();
    private static readonly AsyncLocal<ISessionRun?> _quitSessionStateMachineSeedSession = new();
    private static readonly AsyncLocal<string?> _quitSessionStateMachinePopResult = new();

    [StrategyIndex("phase_guard.retained")]
    private sealed class RetainedRuntimeStrategy : LifecycleStrategyBase
    {
        public const string Index = "phase_guard.retained";

        public static void Reset() => _retainedRuntime.Value = null;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            _retainedRuntime.Value = ctx;

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            _retainedRuntime.Value!.ProgressStateMachines!.CreateOrGet(_machineKey, _pushIndex, _popIndex);
    }

    [StrategyIndex("phase_guard.reader")]
    private sealed class ReadingRuntimeStrategy : LifecycleStrategyBase
    {
        public const string Index = "phase_guard.reader";

        public static void Reset() => _readingRuntime.Value = null;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _readingRuntime.Value = ctx;
            CreateProbeMachine(ctx);
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var found = _readingRuntime.Value!.ProgressStateMachines!.TryGet(_machineKey, out var machine);
            entity.SetData("read_result", found && machine is not null ? "found" : "missing");
        }
    }

    [StrategyIndex("phase_guard.cacher")]
    private sealed class CachingRuntimeStrategy : LifecycleStrategyBase
    {
        public const string Index = "phase_guard.cacher";

        public static void Reset()
        {
            _cachingRuntime.Value = null;
            _cachingMachine.Value = null;
        }

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _cachingRuntime.Value = ctx;
            CreateProbeMachine(ctx);
            if (ctx.ProgressStateMachines!.TryGet(_machineKey, out var machine))
                _cachingMachine.Value = machine;
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            _cachingMachine.Value!.Push("blocked");
    }

    [StrategyIndex("phase_guard.quit")]
    private sealed class QuitMutationStrategy : LifecycleStrategyBase
    {
        public const string Index = "phase_guard.quit";

        public static void Reset()
        {
            _quitMutationRuntime.Value = null;
            _quitMutationResult.Value = null;
        }

        public static string? Result => _quitMutationResult.Value;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            _quitMutationRuntime.Value = ctx;

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            try
            {
                _quitMutationRuntime.Value!.ProgressStateMachines!.CreateOrGet(_machineKey, _pushIndex, _popIndex);
                _quitMutationResult.Value = "allowed";
            }
            catch (InvalidOperationException ex)
            {
                _quitMutationResult.Value = ex.Message.Contains("Progress state machines cannot be mutated", StringComparison.Ordinal)
                    ? "blocked"
                    : ex.Message;
            }
        }
    }

    [StrategyIndex(_containerMutationIndex)]
    private sealed class ContainerMutationStrategy : LifecycleStrategyBase
    {
        public static void Reset() => _containerMutationRuntime.Value = null;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _containerMutationRuntime.Value = ctx;
            CreateProbeMachine(ctx);
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var guarded = 0;
            try { _containerMutationRuntime.Value!.ProgressStateMachines!.Remove(_machineKey); }
            catch (InvalidOperationException) { guarded++; }
            try { _containerMutationRuntime.Value!.ProgressStateMachines!.Clear(); }
            catch (InvalidOperationException) { guarded++; }

            entity.SetData("guarded_mutations", guarded);
        }
    }

    [StrategyIndex(_machineMutationIndex)]
    private sealed class MachineMutationStrategy : LifecycleStrategyBase
    {
        public static void Reset()
        {
            _machineMutationRuntime.Value = null;
            _machineMutationMachine.Value = null;
        }

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _machineMutationRuntime.Value = ctx;
            CreateProbeMachine(ctx);
            if (ctx.ProgressStateMachines!.TryGet(_machineKey, out var machine))
            {
                _machineMutationMachine.Value = machine;
                if (machine!.Snapshot().Count == 0)
                    machine.Push("level");
            }
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var machine = _machineMutationMachine.Value!;
            var guarded = 0;
            try { machine.TryPopRuntime(out _); }
            catch (InvalidOperationException) { guarded++; }
            try { machine.TryPopOnQuit(out _); }
            catch (InvalidOperationException) { guarded++; }
            try { machine.FlushAfterLoad(); }
            catch (InvalidOperationException) { guarded++; }

            var (_, top) = machine.Peek();
            entity.SetData("guarded_mutations", guarded);
            entity.SetData("machine_top", top);
        }
    }

    [StrategyIndex(_observerMutationIndex)]
    private sealed class ObserverMutationStrategy : ObserverStrategyBase
    {
        public static void Reset() => _observerMutationResult.Value = null;

        public static string? Result => _observerMutationResult.Value;

        public override void OnUnmounted(ISndEntity entity, IStrategyContext ctx, ISndEntity target)
        {
            try
            {
                ctx.ProgressStateMachines!.CreateOrGet(_machineKey, _pushIndex, _popIndex);
                _observerMutationResult.Value = "allowed";
            }
            catch (InvalidOperationException ex)
            {
                _observerMutationResult.Value = ex.Message.Contains("Progress state machines cannot be mutated", StringComparison.Ordinal)
                    ? "blocked"
                    : ex.Message;
            }
        }
    }

    [StrategyIndex(_sessionMutationIndex)]
    private sealed class SessionMutationStrategy : LifecycleStrategyBase
    {
        public static void Reset()
        {
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            entity.OwningSession.SessionStateMachines.CreateOrGet(_machineKey, _pushIndex, _popIndex);
    }

    [StrategyIndex(_sessionReadIndex)]
    private sealed class SessionReadStrategy : LifecycleStrategyBase
    {
        public static void Reset()
        {
        }

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            entity.OwningSession.SessionStateMachines.CreateOrGet(_machineKey, _pushIndex, _popIndex);

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var found = entity.OwningSession.SessionStateMachines.TryGet(_machineKey, out var machine);
            entity.SetData("session_read_result", found && machine is not null ? "found" : "missing");
        }
    }

    [StrategyIndex(_quitSessionMutationIndex)]
    private sealed class QuitSessionMutationStrategy : LifecycleStrategyBase
    {
        public static void Reset() => _quitSessionMutationResult.Value = null;

        public static string? Result => _quitSessionMutationResult.Value;

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            try
            {
                entity.OwningSession.SessionStateMachines.CreateOrGet(_machineKey, _pushIndex, _popIndex);
                _quitSessionMutationResult.Value = "allowed";
            }
            catch (InvalidOperationException ex)
            {
                _quitSessionMutationResult.Value = ex.Message.Contains("Session state machines cannot be mutated", StringComparison.Ordinal)
                    ? "blocked"
                    : ex.Message;
            }
        }
    }

    [StrategyIndex(_nestedSpawnIndex)]
    private sealed class NestedSpawnStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var meta = new SndMetaData
            {
                Name = "nested_child",
                NodeMetaData = new NodeMetaData(),
                StrategyMetaData = new StrategyMetaData
                {
                    LifecycleIndices = [NestedChildStrategy.Index]
                },
                DataMetaData = new DataMetaData()
            };
            entity.OwningSession.Spawn(meta);
        }
    }

    [StrategyIndex(_nestedChildIndex)]
    private sealed class NestedChildStrategy : LifecycleStrategyBase
    {
        public const string Index = _nestedChildIndex;

        public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx) =>
            ctx.ProgressStateMachines!.CreateOrGet("phase_guard.nested_child", _pushIndex, _popIndex);
    }

    [StrategyIndex(_quitStateMachineSeedIndex)]
    private sealed class QuitStateMachineSeedStrategy : LifecycleStrategyBase
    {
        public static IStrategyContext? Runtime => _quitStateMachineSeedRuntime.Value;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _quitStateMachineSeedRuntime.Value = ctx;
            var machine = ctx.ProgressStateMachines!.CreateOrGet(
                "phase_guard.quit_state_machine", _pushIndex, _quitStateMachinePopIndex);
            if (machine.Snapshot().Count == 0)
                machine.Push("top");
        }
    }

    [StrategyIndex(_quitStateMachinePopIndex)]
    private sealed class QuitStateMachinePopStrategy : StateMachineStrategyBase
    {
        public static void Reset() => _quitStateMachinePopResult.Value = null;

        public static string? Result => _quitStateMachinePopResult.Value;

        public override void OnPopBeforeQuit(
            StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            try
            {
                QuitStateMachineSeedStrategy.Runtime!.ProgressStateMachines!.CreateOrGet(
                    "phase_guard.quit_state_machine.second", _pushIndex, _quitStateMachinePopIndex);
                _quitStateMachinePopResult.Value = "allowed";
            }
            catch (InvalidOperationException ex)
            {
                _quitStateMachinePopResult.Value = ex.Message.Contains(
                    "while a BeforeSave or BeforeQuit hook phase is active", StringComparison.Ordinal)
                    ? "blocked"
                    : ex.Message;
            }
        }
    }

    [StrategyIndex(_quitSessionStateMachineSeedIndex)]
    private sealed class QuitSessionStateMachineSeedStrategy : LifecycleStrategyBase
    {
        public static ISessionRun? Session => _quitSessionStateMachineSeedSession.Value;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _quitSessionStateMachineSeedSession.Value = entity.OwningSession;
            var machine = entity.OwningSession.SessionStateMachines.CreateOrGet(
                "phase_guard.quit_session_state_machine", _pushIndex, _quitSessionStateMachinePopIndex);
            if (machine.Snapshot().Count == 0)
                machine.Push("top");
        }
    }

    [StrategyIndex(_quitSessionStateMachinePopIndex)]
    private sealed class QuitSessionStateMachinePopStrategy : StateMachineStrategyBase
    {
        public static void Reset() => _quitSessionStateMachinePopResult.Value = null;

        public static string? Result => _quitSessionStateMachinePopResult.Value;

        public override void OnPopBeforeQuit(
            StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            try
            {
                QuitSessionStateMachineSeedStrategy.Session!.SessionStateMachines.CreateOrGet(
                    "phase_guard.quit_session_state_machine.second",
                    _pushIndex, _quitSessionStateMachinePopIndex);
                _quitSessionStateMachinePopResult.Value = "allowed";
            }
            catch (InvalidOperationException ex)
            {
                _quitSessionStateMachinePopResult.Value = ex.Message.Contains(
                    "while a BeforeSave or BeforeQuit hook phase is active", StringComparison.Ordinal)
                    ? "blocked"
                    : ex.Message;
            }
        }
    }
}
