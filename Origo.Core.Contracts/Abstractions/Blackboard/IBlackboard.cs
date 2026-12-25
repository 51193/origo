using System.Collections.Generic;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Abstractions.Blackboard;

/// <summary>
///     Compile-time read-only view over a key-value blackboard.
///     Used by read-only contracts (such as <c>SaveMetaBuildContext</c>) so
///     callers cannot mutate state without needing a runtime-throwing proxy.
/// </summary>
public interface IReadOnlyBlackboard
{
    /// <summary>
    ///     Tries to get a typed value; returns <see langword="true" /> when the key exists
    ///     with a matching type. <paramref name="value" /> is nullable because a stored null
    ///     of a registered reference kind (for example <c>string</c>) is legal: the entry
    ///     exists, so this method returns <see langword="true" /> while
    ///     <paramref name="value" /> is null. Callers must handle the nullable result
    ///     instead of assuming a found value is non-null.
    /// </summary>
    /// <typeparam name="T">The expected value type.</typeparam>
    /// <param name="key">The key to read.</param>
    /// <param name="value">Receives the stored value when found; otherwise <c>default</c>.</param>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="key" /> is null or whitespace.
    /// </exception>
    bool TryGet<T>(string key, out T? value);

    /// <summary>Returns whether an entry exists for the given key.</summary>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="key" /> is null or whitespace.
    /// </exception>
    bool ContainsKey(string key);

    /// <summary>Returns a snapshot of all currently stored keys; later mutations do not change it.</summary>
    IReadOnlyCollection<string> GetKeys();

    /// <summary>
    ///     Export all entries with type information, for serialization
    ///     and persistence.
    /// </summary>
    IReadOnlyDictionary<string, TypedData> SerializeAll();
}

/// <summary>
///     General-purpose key-value blackboard interface for Core-layer
///     global/progress/session-level shared state. Uses
///     <see cref="TypedData" /> internally to preserve type information,
///     ensuring types survive serialization/deserialization.
/// </summary>
public interface IBlackboard : IReadOnlyBlackboard
{
    /// <summary>Sets a typed value under a key.</summary>
    /// <typeparam name="T">The value type; preserved across serialization.</typeparam>
    /// <param name="key">The key to store under.</param>
    /// <param name="value">The value to store.</param>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="key" /> is null or whitespace.
    /// </exception>
    /// <exception cref="System.ArgumentNullException">
    ///     Thrown when <paramref name="value" /> is null and <typeparamref name="T" />
    ///     has no registered TypedData kind, because the type cannot be recovered
    ///     from a null reference.
    /// </exception>
    void SetValue<T>(string key, T value);

    /// <summary>Removes all entries from the blackboard.</summary>
    void Clear();

    /// <summary>Removes the entry with the given key if present.</summary>
    /// <returns><c>true</c> if the key existed and was removed; otherwise <c>false</c>.</returns>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="key" /> is null or whitespace.
    /// </exception>
    bool Remove(string key);

    /// <summary>
    ///     Restore all entries from a type-annotated dictionary,
    ///     replacing current contents.
    /// </summary>
    void DeserializeAll(IReadOnlyDictionary<string, TypedData> data);
}
