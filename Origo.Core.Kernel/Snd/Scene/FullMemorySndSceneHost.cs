using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Logging;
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
    private readonly Dictionary<string, MemoryEntityEntry> _entriesByName = new(StringComparer.Ordinal);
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

    public void BindContext(ISndContext context, SndHookContexts hookContexts)
    {
        ArgumentNullException.ThrowIfNull(context);
        hookContexts.Validate();
        _hookContexts = hookContexts;
        _observerTopology?.BindContext(hookContexts.Strategy);
    }

    public void SetOwningSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _owningSession = session;
    }

    public void ClearOwningSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (ReferenceEquals(_owningSession, session))
            _owningSession = null;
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
        return _entriesByName.TryGetValue(name, out var entry) ? entry.Entity : null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataKey);
        var result = new List<ISndEntity>();
        var comparer = EqualityComparer<T>.Default;
        foreach (var entry in _entries)
        {
            var (found, actual) = entry.Entity.TryGetData<T>(dataKey);
            if (found && comparer.Equals(actual!, expectedValue))
                result.Add(entry.Entity);
        }

        return result;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(strategyIndex);
        var result = new List<ISndEntity>();
        foreach (var entry in _entries)
        {
            if (entry.Entity.HasStrategy(strategyIndex))
                result.Add(entry.Entity);
        }

        return result;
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
                if (_entriesByName.TryGetValue(entity.Name, out var removedEntry)
                    && ReferenceEquals(removedEntry.Entity, entity))
                {
                    _entriesByName.Remove(entity.Name);
                    _entries.Remove(removedEntry);
                    _mutationVersion++;
                }

                try
                {
                    ((IEntityLifecycle)entity).ReleaseStrategiesOnly();
                }
                catch
                {
                    // Isolate rollback cleanup per entity so earlier failure propagates.
                }

                try
                {
                    ((IEntityLifecycle)entity).TeardownOnly();
                }
                catch
                {
                    // Isolate rollback cleanup per entity so earlier failure propagates.
                }
            }

            throw;
        }
    }

    public void RemoveAllEntities()
    {
        try
        {
            _observerTopology?.ReleaseAllStrategies();
        }
        finally
        {
            _entries.Clear();
            _entriesByName.Clear();
            _mutationVersion++;
        }
    }

    public void RemoveEntity(string name)
    {
        if (!_entriesByName.Remove(name, out var entry))
            throw new InvalidOperationException($"No entity with name '{name}'.");

        _entries.Remove(entry);
        _mutationVersion++;
    }

    public void RequestKillEntity(string name)
    {
        if (!_entriesByName.TryGetValue(name, out var entry))
            throw new InvalidOperationException($"No entity with name '{name}'.");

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
        if (initialCount == 0)
            return;

        var mutationVersion = _mutationVersion;
        var phases = _world?.StrategyPool.GetLifecyclePhases();
        if (phases is null || phases.Count <= 1)
        {
            for (var i = 0; i < initialCount; i++)
            {
                ThrowIfMutatedDuringProcess(mutationVersion);
                _entries[i].Entity.Process(delta);
            }
        }
        else
        {
            for (var p = 0; p < phases.Count; p++)
            {
                var phase = phases[p];
                for (var i = 0; i < initialCount; i++)
                {
                    ThrowIfMutatedDuringProcess(mutationVersion);
                    _entries[i].Entity.ProcessPhase(delta, phase);
                }
            }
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
        ArgumentNullException.ThrowIfNull(metaData);
        if (string.IsNullOrWhiteSpace(metaData.Name))
            throw new ArgumentException("SndMetaData 'name' cannot be empty.", nameof(metaData));
        if (_entriesByName.ContainsKey(metaData.Name))
            throw new InvalidOperationException(
                $"An entity named '{metaData.Name}' already exists in this scene host.");

        var entity = _world!.CreateEntity(_nodeFactory, _hookContexts!.Value, _logger, _observerTopology!);
        entity.Name = metaData.Name;
        var entry = new MemoryEntityEntry(entity);
        _entriesByName.Add(entity.Name, entry);
        _entries.Add(entry);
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
            _entries.Remove(entry);
            if (_entriesByName.TryGetValue(entity.Name, out var current) && ReferenceEquals(current, entry))
                _entriesByName.Remove(entity.Name);
            _mutationVersion++;
            try
            {
                ((IEntityLifecycle)entity).ReleaseStrategiesOnly();
            }
            catch (Exception releaseEx)
            {
                _logger.Log(LogLevel.Warning, nameof(FullMemorySndSceneHost),
                    new LogMessageBuilder()
                        .AddContext("entityName", entity.Name)
                        .Build($"Failed to release strategies while rolling back entity recovery: {releaseEx.Message}"));
            }

            try
            {
                ((IEntityLifecycle)entity).TeardownOnly();
            }
            catch (Exception teardownEx)
            {
                _logger.Log(LogLevel.Warning, nameof(FullMemorySndSceneHost),
                    new LogMessageBuilder()
                        .AddContext("entityName", entity.Name)
                        .Build($"Failed to tear down entity while rolling back entity recovery: {teardownEx.Message}"));
            }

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
