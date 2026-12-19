using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Abstractions.Entity;

/// <summary>
///     Root interface for an SND entity, composing all per-entity role interfaces
///     (data, node, strategy, active strategy, observer strategy) plus
///     non-persisted ephemeral runtime state.
/// </summary>
public interface ISndEntity : ISndDataAccess, ISndNodeAccess, ISndStrategyAccess, ISndActiveStrategyAccess,
    ISndObserverStrategyAccess
{
    /// <summary>
    ///     Unique stable name of this entity within its session. Uniqueness is
    ///     enforced by spawn and load orchestration; lookup, observer
    ///     topology, and save recovery key on the name.
    /// </summary>
    string Name { get; }

    /// <summary>Whether this entity has been marked for removal at the end of the current frame.</summary>
    bool IsPendingKill { get; }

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

    /// <summary>
    ///     Retrieves a previously stored non-persisted runtime value under
    ///     <paramref name="key" /> if present and compatible with <typeparamref name="T" />.
    /// </summary>
    bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value);

    /// <summary>Removes a non-persisted runtime value if present.</summary>
    bool RemoveTransient(string key);
}
