using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Origo.Core.Abstractions.Entity;

/// <summary>
///     Compile-time read-only view of an SND entity exposed by
///     <see cref="Origo.Core.Abstractions.Scene.ISndSceneReadAccess" />.
///     Provides inspection of entity identity, data, transients, node names,
///     and mounted strategies without exposing mutation or session handles.
/// </summary>
public interface IReadOnlySndEntity : IReadOnlySndDataAccess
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
    ///     Retrieves a previously stored non-persisted runtime value under
    ///     <paramref name="key" /> if present and compatible with <typeparamref name="T" />.
    /// </summary>
    bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value);

    /// <summary>Gets the names of all nodes registered on the entity.</summary>
    IReadOnlyCollection<string> GetNodeNames();

    /// <summary>Returns whether the passive strategy with the given index is currently mounted on this entity.</summary>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="index" /> is null or whitespace.
    /// </exception>
    bool HasStrategy(string index);

    /// <summary>Returns whether the active strategy with the given index is currently attached to this entity.</summary>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="index" /> is null or whitespace.
    /// </exception>
    bool HasActiveStrategy(string index);

    /// <summary>
    ///     Returns whether this entity currently has the observer strategy
    ///     <paramref name="observerIndex" /> mounted on <paramref name="target" />.
    /// </summary>
    /// <exception cref="System.ArgumentNullException">
    ///     Thrown when <paramref name="target" /> is null.
    /// </exception>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="observerIndex" /> is null or whitespace.
    /// </exception>
    bool HasObserverStrategy(IReadOnlySndEntity target, string observerIndex);
}
