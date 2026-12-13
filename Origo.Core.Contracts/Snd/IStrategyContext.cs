using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to runtime strategy hooks (process, spawn, load, add,
///     remove, dead, observer, and active invocation). It exposes game state,
///     deferred scheduling, progress state machines, read-only content and
///     archive access, structured logging, and template/entity-list resolution.
///     Persistence and lifecycle orchestration (save/load/switch/delete/continue,
///     bootstrap, shutdown, console submission, and static resource writes) is
///     deliberately host/UI-only and absent here.
/// </summary>
public interface IStrategyContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>Structured logger for strategy diagnostics.</summary>
    ILogger Logger { get; }

    /// <summary>
    ///     Progress-level string-stack state machine container; null when no
    ///     progress run is active. Container and machine mutations are rejected
    ///     while a BeforeSave or BeforeQuit hook phase is active, including
    ///     runtime hooks invoked from that phase; reads remain available.
    /// </summary>
    IStateMachineContainer? ProgressStateMachines { get; }

    /// <summary>Read-only access to the active save's extra/ files.</summary>
    IStrategyArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
