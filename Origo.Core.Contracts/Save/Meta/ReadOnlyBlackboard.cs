using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Save.Meta;

/// <summary>
///     Read-only <see cref="IReadOnlyBlackboard" /> projection used by
///     <see cref="SaveMetaBuildContext" />. Delegates read operations to the
///     wrapped blackboard without implementing <see cref="IBlackboard" />,
///     preventing contributors from mutating progress or session state even
///     via a runtime downcast.
/// </summary>
internal sealed class ReadOnlyBlackboard(IReadOnlyBlackboard inner) : IReadOnlyBlackboard
{
    private readonly IReadOnlyBlackboard _inner = inner ?? throw new ArgumentNullException(nameof(inner));

    /// <inheritdoc/>
    public bool TryGet<T>(string key, out T? value) => _inner.TryGet(key, out value);

    /// <inheritdoc/>
    public bool ContainsKey(string key) => _inner.ContainsKey(key);

    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetKeys() => _inner.GetKeys();

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, TypedData> SerializeAll() => _inner.SerializeAll();
}
