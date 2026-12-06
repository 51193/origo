using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to runtime strategy hooks (process, spawn, load, add,
///     remove, dead, observer, and active invocation). It exposes game state,
///     deferred scheduling, progress state machines, read-only content and
///     archive access, and a save request. Host orchestration (bootstrap,
///     shutdown, load/continue/delete, console submission, static resource
///     writes) is deliberately absent.
/// </summary>
public interface IStrategyContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>Progress-level string-stack state machine container; null when no progress run is active.</summary>
    IStateMachineContainer? ProgressStateMachines { get; }

    /// <summary>Read-only access to the active save's extra/ files.</summary>
    IStrategyArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }

    /// <summary>Request a full save write. The save workflow owns the write and snapshot.</summary>
    void RequestSaveGame(string newSaveId);
}
