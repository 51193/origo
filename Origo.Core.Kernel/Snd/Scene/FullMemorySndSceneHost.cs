using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;

namespace Origo.Core.Snd.Scene;

/// <summary>
///     Pure in-memory <see cref="ISndSceneHost" /> implementation for
///     background sessions and tests. Uses a <see cref="NullNodeFactory" />
///     (no real engine nodes), manages entities in a flat list, and exposes
///     an <see cref="ObserverTopology" /> shared across all entities in
///     the scene.
/// </summary>
internal sealed class FullMemorySndSceneHost
    : ISndSceneHost, ISndContextAttachableSceneHost, IObserverTopologyHost, IOwningSessionBindable
{
    private readonly List<MemoryEntityEntry> _entries = [];
    private readonly ILogger _logger;
    private readonly NullNodeFactory _nodeFactory = new();
    private int _mutationVersion;
    private SndHookContexts? _hookContexts;
    private ObserverTopology? _observerTopology;
    private ISessionRun? _owningSession;
    private SndWorld? _world;

    public FullMemorySndSceneHost(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public ObserverTopology ObserverTopology =>
        _observerTopology ?? throw new InvalidOperationException(
            "ObserverTopology is not available. Call BindWorld before accessing the observer topology.");

    public void BindContext(ISndContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not ISndHookContextSource source)
            throw new InvalidOperationException(
                "The bound context does not expose strategy hook contexts; bind the Origo SndContext.");
        _hookContexts = source.HookContexts;
        _observerTopology?.BindContext(source.HookContexts.Strategy);
    }

    public void SetOwningSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _owningSession = session;
    }

    public ISndEntity CreateEntity(SndMetaData metaData)
    {
        ArgumentNullException.ThrowIfNull(metaData);
        EnsureReady();
        return CreateAndRecover(metaData);
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<ISndEntity> GetEntities() => [.. _entries.Select(e => (ISndEntity)e.Entity)];

    /// <inheritdoc/>
    public ISndEntity? FindByName(string name)
    {
        return _entries.FirstOrDefault(e =>
            string.Equals(e.Entity.Name, name, StringComparison.Ordinal))?.Entity;
    }

    public IReadOnlyList<SndMetaData> BuildMetaList()
    {
        var list = new List<SndMetaData>(_entries.Count);
        foreach (var entry in _entries)
            list.Add(((IEntityLifecycle)entry.Entity).BuildMetaData());
        return list;
    }

    public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList)
    {
        ArgumentNullException.ThrowIfNull(metaList);
        EnsureReady();

        // All-or-nothing: roll back every entity created before a failure so a
        // partial load never leaves half-initialized entities behind (matching
        // the Godot adapter's SndEntityCollection staging).
        var staged = new List<SndEntity>();
        try
        {
            foreach (var meta in metaList)
                staged.Add(CreateAndRecover(meta));
        }
        catch
        {
            foreach (var entity in staged)
            {
                _entries.RemoveAll(e => ReferenceEquals(e.Entity, entity));
                _mutationVersion++;
                ((IEntityLifecycle)entity).ReleaseStrategiesOnly();
                ((IEntityLifecycle)entity).TeardownOnly();
            }

            throw;
        }
    }

    public void RemoveAllEntities()
    {
        _entries.Clear();
        _mutationVersion++;
    }

    public void RemoveEntity(string name)
    {
        var index = _entries.FindIndex(e =>
            string.Equals(e.Entity.Name, name, StringComparison.Ordinal));
        if (index < 0)
            throw new InvalidOperationException($"No entity with name '{name}'.");

        _entries.RemoveAt(index);
        _mutationVersion++;
    }

    public void RequestKillEntity(string name)
    {
        var index = _entries.FindIndex(e =>
            string.Equals(e.Entity.Name, name, StringComparison.Ordinal));
        if (index < 0)
            throw new InvalidOperationException($"No entity with name '{name}'.");

        var entry = _entries[index];
        if (entry.Entity.IsPendingKill)
            throw new InvalidOperationException($"Entity '{name}' is already pending kill.");

        entry.Entity.IsPendingKill = true;
    }

    public void ProcessAll(double delta)
    {
        // The container must not be modified while entities process (a
        // documented caller contract); a strategy that mutates the host
        // would otherwise silently skip entities. Detect the violation
        // instead of failing silently.
        var initialCount = _entries.Count;
        var mutationVersion = _mutationVersion;
        for (var i = 0; i < initialCount; i++)
        {
            ThrowIfMutatedDuringProcess(mutationVersion);
            _entries[i].Entity.Process(delta);
        }

        ThrowIfMutatedDuringProcess(mutationVersion);
    }

    private void ThrowIfMutatedDuringProcess(int mutationVersion)
    {
        if (_mutationVersion == mutationVersion)
            return;

        throw new InvalidOperationException(
            "Scene container modified during ProcessAll: an entity was added or removed while entities process. " +
            "The host must not be mutated while entities process.");
    }

    internal void BindWorld(SndWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
        _observerTopology = new ObserverTopology(world.StrategyPool, _logger);
        if (_hookContexts is { } contexts)
            _observerTopology.BindContext(contexts.Strategy);
    }

    private SndEntity CreateAndRecover(SndMetaData metaData)
    {
        var entity = _world!.CreateEntity(_nodeFactory, _hookContexts!.Value, _logger, _observerTopology!);
        entity.Name = metaData.Name;
        _entries.Add(new MemoryEntityEntry(entity));
        _mutationVersion++;
        try
        {
            ((IEntityLifecycle)entity).RecoverForLifecycle(metaData);
        }
        catch
        {
            // Fail-fast is not enough: a failed recovery must not leave a
            // half-initialized entity behind (FindByName would surface it and
            // its strategy references would leak). Roll back before rethrowing.
            _entries.RemoveAt(_entries.Count - 1);
            _mutationVersion++;
            ((IEntityLifecycle)entity).ReleaseStrategiesOnly();
            ((IEntityLifecycle)entity).TeardownOnly();
            throw;
        }

        if (_owningSession is not null)
            entity.BindSession(_owningSession);
        return entity;
    }

    private void EnsureReady()
    {
        if (_world is null)
            throw new InvalidOperationException(
                "SndWorld is not bound. Call BindWorld before spawning or loading entities.");
        if (_hookContexts is null)
            throw new InvalidOperationException(
                "Strategy hook contexts are not bound. Call BindContext before spawning or loading entities.");
    }

    private sealed class MemoryEntityEntry(SndEntity entity)
    {
        public SndEntity Entity { get; } = entity;
    }
}
