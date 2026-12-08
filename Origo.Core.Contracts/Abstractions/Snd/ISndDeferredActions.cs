using System;

namespace Origo.Core.Abstractions.Snd;

/// <summary>
///     Deferred action queue access. Consumed by
///     <see cref="Origo.Core.Snd.ISndContext" />,
///     <see cref="Origo.Core.Abstractions.StateMachine.IStateMachineContext" />,
///     and the capability-scoped strategy hook views.
/// </summary>
public interface ISndDeferredActions
{
    /// <summary>Enqueue a business-logic deferred action for execution at the end of the current frame.
    /// This is the recommended way to schedule side-effects from strategy hooks.</summary>
    void EnqueueBusinessDeferred(Action action);

    /// <summary>Get the current count of pending persistence requests, useful for awaiting async save completion.</summary>
    int GetPendingPersistenceRequestCount();

    /// <summary>
    ///     True when no persistence request (save, load, level switch, or
    ///     bootstrap entry load) is pending or executing. The frame thread owns
    ///     all transitions; an off-thread read is a snapshot.
    /// </summary>
    bool IsPersistenceIdle { get; }
}
