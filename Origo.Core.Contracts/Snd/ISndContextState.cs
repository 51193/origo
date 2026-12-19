using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;

namespace Origo.Core.Snd;

/// <summary>
///     State capabilities of <see cref="ISndContext" />: system/progress
///     blackboards, progress-level state machines, and the state-machine
///     context view.
/// </summary>
public interface ISndContextState : ISndBlackboardAccess
{
    /// <summary>Progress-level string-stack state machine container; null when no progress run is active.</summary>
    IStateMachineContainer? ProgressStateMachines { get; }

    /// <summary>
    ///     State machine context (blackboard access + deferred actions +
    ///     session/scene access); the state-machine-owned composite view.
    /// </summary>
    IStateMachineContext StateMachineContext { get; }
}
