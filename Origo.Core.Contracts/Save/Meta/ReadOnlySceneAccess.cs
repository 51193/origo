using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Node;
using Origo.Core.Abstractions.Scene;

namespace Origo.Core.Save.Meta;

/// <summary>
///     Read-only decorator over an <see cref="ISndSceneReadAccess" /> used by
///     <see cref="SaveMetaBuildContext" />. Every returned entity is wrapped in
///     a read-only view so save-meta contributors can inspect entity data,
///     transients, mounted strategies, and node names without mutating entities,
///     nodes, or the owning session.
/// </summary>
internal sealed class ReadOnlySceneAccess : ISndSceneReadAccess
{
    private readonly ISndSceneReadAccess _inner;

    internal ReadOnlySceneAccess(ISndSceneReadAccess inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public IReadOnlyCollection<ISndEntity> GetEntities()
    {
        var entities = _inner.GetEntities();
        var wrapped = new List<ISndEntity>(entities.Count);
        foreach (var entity in entities)
            wrapped.Add(Wrap(entity));
        return wrapped;
    }

    public ISndEntity? FindByName(string name)
    {
        var entity = _inner.FindByName(name);
        return entity is null ? null : Wrap(entity);
    }

    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue)
    {
        var matches = _inner.FindByData(dataKey, expectedValue);
        var wrapped = new List<ISndEntity>(matches.Count);
        foreach (var entity in matches)
            wrapped.Add(Wrap(entity));
        return wrapped;
    }

    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex)
    {
        var matches = _inner.FindByStrategy(strategyIndex);
        var wrapped = new List<ISndEntity>(matches.Count);
        foreach (var entity in matches)
            wrapped.Add(Wrap(entity));
        return wrapped;
    }

    private static ISndEntity Wrap(ISndEntity entity) =>
        entity is ReadOnlySndEntity ? entity : new ReadOnlySndEntity(entity);

    private sealed class ReadOnlySndEntity(ISndEntity inner) : ISndEntity
    {
        private readonly ISndEntity _inner = inner;

        public string Name => _inner.Name;
        public bool IsPendingKill => _inner.IsPendingKill;
        public ISessionRun OwningSession => throw ReadOnlyException();

        public void SetData<T>(string name, T value) => throw ReadOnlyException();
        public (bool found, T? value) TryGetData<T>(string name) => _inner.TryGetData<T>(name);
        public T GetData<T>(string name) where T : notnull => _inner.GetData<T>(name);
        public bool RemoveData(string name) => throw ReadOnlyException();
        public bool ContainsData(string name) => _inner.ContainsData(name);
        public IReadOnlyCollection<string> GetDataKeys() => _inner.GetDataKeys();

        public void SetTransient<T>(string key, T value) where T : notnull => throw ReadOnlyException();
        public bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value) =>
            _inner.TryGetTransient(key, out value);
        public bool RemoveTransient(string key) => throw ReadOnlyException();

        public INodeHandle GetNode(string name) => new ReadOnlyNodeHandle(_inner.GetNode(name));
        public IReadOnlyCollection<string> GetNodeNames() => _inner.GetNodeNames();

        public void AddStrategy(string index) => throw ReadOnlyException();
        public void RemoveStrategy(string index) => throw ReadOnlyException();
        public bool HasStrategy(string index) => _inner.HasStrategy(index);

        public void AddActiveStrategy(string index) => throw ReadOnlyException();
        public void RemoveActiveStrategy(string index) => throw ReadOnlyException();
        public bool HasActiveStrategy(string index) => _inner.HasActiveStrategy(index);
        public object? InvokeStrategy(string strategyIndex, object? input = null) => throw ReadOnlyException();

        public void MountObserverStrategy(ISndEntity target, string observerIndex) => throw ReadOnlyException();
        public void UnmountObserverStrategy(ISndEntity target, string observerIndex) => throw ReadOnlyException();
        public bool HasObserverStrategy(ISndEntity target, string observerIndex)
        {
            ArgumentNullException.ThrowIfNull(target);
            var unwrappedTarget = target is ReadOnlySndEntity ro ? ro._inner : target;
            return _inner.HasObserverStrategy(unwrappedTarget, observerIndex);
        }

        public override bool Equals(object? obj) =>
            obj is ReadOnlySndEntity other && Equals(_inner, other._inner);

        public override int GetHashCode() => _inner.GetHashCode();

        private static InvalidOperationException ReadOnlyException() =>
            new("SaveMetaBuildContext entities are read-only. " +
                "ISaveMetaContributor must not mutate entities, nodes, or session state during metadata collection.");
    }

    private sealed class ReadOnlyNodeHandle(INodeHandle inner) : INodeHandle
    {
        private readonly INodeHandle _inner = inner;

        public string Name => _inner.Name;

        public void Free() =>
            throw new InvalidOperationException(
                "SaveMetaBuildContext node handles are read-only. " +
                "ISaveMetaContributor must not free engine nodes during metadata collection.");

        public void SetVisible(bool visible) =>
            throw new InvalidOperationException(
                "SaveMetaBuildContext node handles are read-only. " +
                "ISaveMetaContributor must not mutate engine nodes during metadata collection.");
    }
}
