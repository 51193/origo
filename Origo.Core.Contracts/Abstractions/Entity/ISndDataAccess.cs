namespace Origo.Core.Abstractions.Entity;

/// <summary>Strongly-typed mutable data access on an SND entity.</summary>
public interface ISndDataAccess : IReadOnlySndDataAccess
{
    /// <summary>
    ///     Sets a typed data value by key. Entity data values are always non-null;
    ///     storing <c>null</c> is rejected instead of leaving an unreachable entry.
    /// </summary>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="name" /> is null or whitespace.
    /// </exception>
    /// <exception cref="System.ArgumentNullException">
    ///     Thrown when <paramref name="value" /> is null.
    /// </exception>
    void SetData<T>(string name, T value);

    /// <summary>
    ///     Removes the entry with the given key if present and notifies subscribed observers
    ///     with <c>(oldValue, TypedData.Null)</c>.
    /// </summary>
    /// <returns><c>true</c> if the key existed and was removed; otherwise <c>false</c>.</returns>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="name" /> is null or whitespace.
    /// </exception>
    bool RemoveData(string name);
}
