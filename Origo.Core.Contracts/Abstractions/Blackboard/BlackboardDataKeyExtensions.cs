using System;

namespace Origo.Core.Abstractions.Blackboard;

/// <summary>
///     Compile-time typed <see cref="DataKey{T}" /> accessors over
///     <see cref="IReadOnlyBlackboard" /> and <see cref="IBlackboard" />.
/// </summary>
public static class BlackboardDataKeyExtensions
{
    /// <summary>Sets a typed value on the blackboard using a <see cref="DataKey{T}" />.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="blackboard" /> is null, or when <paramref name="value" /> is null for an unregistered reference type.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static void SetValue<T>(this IBlackboard blackboard, DataKey<T> key, T value)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        blackboard.SetValue(key.Name, value);
    }

    /// <summary>
    ///     Tries to read a typed value from the blackboard using a <see cref="DataKey{T}" />.
    ///     Note that a stored <see langword="null" /> of a registered reference kind (such as
    ///     <see cref="string" />) is legal and returns <see langword="true" /> with a null <paramref name="value" />.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="blackboard" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static bool TryGet<T>(this IReadOnlyBlackboard blackboard, DataKey<T> key, out T? value)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        var (found, resolved) = blackboard.TryGet<T>(key.Name);
        value = resolved;
        return found;
    }

    /// <summary>Returns whether an entry exists for <paramref name="key" />.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="blackboard" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static bool ContainsKey<T>(this IReadOnlyBlackboard blackboard, DataKey<T> key)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        return blackboard.ContainsKey(key.Name);
    }

    /// <summary>Removes the entry identified by <paramref name="key" /> if present.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="blackboard" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static bool Remove<T>(this IBlackboard blackboard, DataKey<T> key)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        return blackboard.Remove(key.Name);
    }
}
