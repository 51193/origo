using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Abstractions.Entity;

/// <summary>
///     Root interface for an SND entity, composing all per-entity role interfaces
///     (read-only identity/inspection, data, node, strategy, active strategy,
///     observer strategy) plus non-persisted ephemeral runtime state.
/// </summary>
public interface ISndEntity : IReadOnlySndEntity, ISndDataAccess, ISndNodeAccess, ISndStrategyAccess,
    ISndActiveStrategyAccess, ISndObserverStrategyAccess
{
    /// <summary>
    ///     The session this entity belongs to. Injected by the session host at creation
    ///     and never null during runtime. Strategies use this to access peer entities
    ///     and session-level capabilities.
    /// </summary>
    ISessionRun OwningSession { get; }

    /// <summary>
    ///     Stores a non-persisted ephemeral runtime value under <paramref name="key" />.
    ///     Excluded from save snapshots and cleared automatically on entity teardown.
    /// </summary>
    void SetTransient<T>(string key, T value) where T : notnull;

    /// <summary>Removes a non-persisted runtime value if present.</summary>
    bool RemoveTransient(string key);
}
