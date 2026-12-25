using System;

namespace Origo.Core;

/// <summary>
///     Compile-time typed key pairing a non-blank storage name with its
///     expected value type <typeparamref name="T" /> for entity data and
///     blackboard access.
/// </summary>
/// <typeparam name="T">The value type associated with this key.</typeparam>
public readonly record struct DataKey<T>
{
    /// <summary>Creates a typed data key with the given non-blank name.</summary>
    /// <param name="name">The non-blank key name.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name" /> is null or whitespace.
    /// </exception>
    public DataKey(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>The underlying storage key name.</summary>
    public string Name { get; }

    /// <summary>Returns the underlying key name.</summary>
    public override string ToString() => Name ?? string.Empty;
}
