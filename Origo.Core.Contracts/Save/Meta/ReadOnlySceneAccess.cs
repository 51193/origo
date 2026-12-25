using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Scene;

namespace Origo.Core.Save.Meta;

/// <summary>
///     Read-only decorator over an <see cref="ISndSceneReadAccess" /> used by
///     <see cref="SaveMetaBuildContext" /> and session state-machine contexts.
///     Every returned entity is wrapped in a compile-time read-only view so
///     callers cannot downcast back to <see cref="ISndEntity" /> to mutate
///     entities, nodes, or the owning session.
/// </summary>
internal sealed class ReadOnlySceneAccess : ISndSceneReadAccess
{
    private readonly ISndSceneReadAccess _inner;

    internal ReadOnlySceneAccess(ISndSceneReadAccess inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public IReadOnlyCollection<IReadOnlySndEntity> GetEntities()
    {
        var entities = _inner.GetEntities();
        var wrapped = new List<IReadOnlySndEntity>(entities.Count);
        foreach (var entity in entities)
            wrapped.Add(Wrap(entity));
        return wrapped;
    }

    public IReadOnlySndEntity? FindByName(string name)
    {
        var entity = _inner.FindByName(name);
        return entity is null ? null : Wrap(entity);
    }

    public IReadOnlyList<IReadOnlySndEntity> FindByData<T>(string dataKey, T expectedValue)
    {
        var matches = _inner.FindByData(dataKey, expectedValue);
        var wrapped = new List<IReadOnlySndEntity>(matches.Count);
        foreach (var entity in matches)
            wrapped.Add(Wrap(entity));
        return wrapped;
    }

    public IReadOnlyList<IReadOnlySndEntity> FindByStrategy(string strategyIndex)
    {
        var matches = _inner.FindByStrategy(strategyIndex);
        var wrapped = new List<IReadOnlySndEntity>(matches.Count);
        foreach (var entity in matches)
            wrapped.Add(Wrap(entity));
        return wrapped;
    }

    internal static IReadOnlySndEntity Wrap(IReadOnlySndEntity entity) =>
        entity is ReadOnlySndEntity ? entity : new ReadOnlySndEntity(entity);

    private sealed class ReadOnlySndEntity(IReadOnlySndEntity inner) : IReadOnlySndEntity
    {
        private readonly IReadOnlySndEntity _inner = inner;

        public string Name => _inner.Name;
        public bool IsPendingKill => _inner.IsPendingKill;

        public bool TryGetData<T>(string name, [NotNullWhen(true)] out T? value) =>
            _inner.TryGetData(name, out value);
        public T GetData<T>(string name) where T : notnull => _inner.GetData<T>(name);
        public bool ContainsData(string name) => _inner.ContainsData(name);
        public IReadOnlyCollection<string> GetDataKeys() => _inner.GetDataKeys();

        public bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value) =>
            _inner.TryGetTransient(key, out value);

        public IReadOnlyCollection<string> GetNodeNames() => _inner.GetNodeNames();
        public bool HasStrategy(string index) => _inner.HasStrategy(index);
        public bool HasActiveStrategy(string index) => _inner.HasActiveStrategy(index);

        public bool HasObserverStrategy(IReadOnlySndEntity target, string observerIndex)
        {
            ArgumentNullException.ThrowIfNull(target);
            var unwrappedTarget = target is ReadOnlySndEntity ro ? ro._inner : target;
            return _inner.HasObserverStrategy(unwrappedTarget, observerIndex);
        }

        public override bool Equals(object? obj) =>
            obj is ReadOnlySndEntity other && Equals(_inner, other._inner);

        public override int GetHashCode() => _inner.GetHashCode();
    }
}
