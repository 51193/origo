using System;
using System.Diagnostics.CodeAnalysis;

namespace Origo.Core.Abstractions.Entity;

/// <summary>
///     Compile-time typed <see cref="DataKey{T}" /> accessors over
///     <see cref="ISndDataAccess" />.
/// </summary>
public static class SndDataKeyExtensions
{
    /// <summary>Sets a typed data value on the entity using a <see cref="DataKey{T}" />.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data" /> or <paramref name="value" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static void SetData<T>(this ISndDataAccess data, DataKey<T> key, T value)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        data.SetData(key.Name, value);
    }

    /// <summary>
    ///     Tries to read a typed data value using a <see cref="DataKey{T}" />.
    ///     Returns <see langword="true" /> with a non-null <paramref name="value" /> when present with matching type.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static bool TryGetData<T>(
        this IReadOnlySndDataAccess data,
        DataKey<T> key,
        [NotNullWhen(true)] out T? value)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        var (found, resolved) = data.TryGetData<T>(key.Name);
        if (found && resolved is not null)
        {
            value = resolved;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Gets a required typed data value using a <see cref="DataKey{T}" />.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the key is missing or has a different type.</exception>
    public static T GetData<T>(this IReadOnlySndDataAccess data, DataKey<T> key) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        return data.GetData<T>(key.Name);
    }

    /// <summary>Removes the data entry identified by <paramref name="key" /> if present.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static bool RemoveData<T>(this ISndDataAccess data, DataKey<T> key)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        return data.RemoveData(key.Name);
    }

    /// <summary>Returns whether a data entry exists for <paramref name="key" />.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> has a null or whitespace name.</exception>
    public static bool ContainsData<T>(this IReadOnlySndDataAccess data, DataKey<T> key)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Name, nameof(key));
        return data.ContainsData(key.Name);
    }
}
