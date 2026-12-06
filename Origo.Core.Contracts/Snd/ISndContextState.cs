using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;

namespace Origo.Core.Snd;

/// <summary>
///     State capabilities of <see cref="ISndContext" />: blackboard access,
///     progress-level state machines, and the state-machine context view.
/// </summary>
public interface ISndContextState
{
    /// <summary>System-level and progress-level blackboard access.</summary>
    ISndBlackboardAccess Blackboard { get; }

    /// <summary>Progress-level state machine container access.</summary>
    ISndStateMachineAccess StateMachines { get; }

    /// <summary>
    ///     State machine context (blackboard access + deferred actions +
    ///     session/scene access); the state-machine-owned composite view.
    /// </summary>
    IStateMachineContext StateMachineContext { get; }
}
