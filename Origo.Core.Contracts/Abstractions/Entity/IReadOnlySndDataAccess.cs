using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Origo.Core.Abstractions.Entity;

/// <summary>Read-only strongly-typed data access on an SND entity.</summary>
public interface IReadOnlySndDataAccess
{
    /// <summary>
    ///     Tries to get a typed data value by key. Returns <see langword="true" /> with a
    ///     non-null <paramref name="value" /> when present with a matching type; otherwise
    ///     <see langword="false" />.
    /// </summary>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="name" /> is null or whitespace.
    /// </exception>
    bool TryGetData<T>(string name, [NotNullWhen(true)] out T? value);

    /// <summary>
    ///     Gets a strongly-typed data value by key.
    ///     Throws <see cref="System.InvalidOperationException" /> if the key is not found
    ///     or the value is not of type <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">Must be a non-nullable type.</typeparam>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="name" /> is null or whitespace.
    /// </exception>
    /// <exception cref="System.InvalidOperationException">The key is not found or the value is not of the expected type.</exception>
    T GetData<T>(string name) where T : notnull;

    /// <summary>Returns whether a data entry exists for the given key.</summary>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="name" /> is null or whitespace.
    /// </exception>
    bool ContainsData(string name);

    /// <summary>Returns a snapshot of all currently stored data keys on this entity.</summary>
    IReadOnlyCollection<string> GetDataKeys();
}
