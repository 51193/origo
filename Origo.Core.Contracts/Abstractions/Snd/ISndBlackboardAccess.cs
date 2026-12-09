using Origo.Core.Abstractions.Blackboard;

namespace Origo.Core.Abstractions.Snd;

/// <summary>
///     Access to the system-level and progress-level blackboards. The
///     returned <see cref="IBlackboard" /> instances are mutable; "access"
///     here refers to the capability facet, not a read-only view.
///     Consumed by <see cref="Origo.Core.Snd.ISndContext" />,
///     <see cref="Origo.Core.Abstractions.StateMachine.IStateMachineContext" />,
///     and the capability-scoped strategy hook views.
/// </summary>
public interface ISndBlackboardAccess
{
    /// <summary>System-level blackboard, whose lifetime matches the process.</summary>
    IBlackboard SystemBlackboard { get; }

    /// <summary>Current progress-level blackboard (save-slot scope); null when no progress run is active.</summary>
    IBlackboard? ProgressBlackboard { get; }
}
