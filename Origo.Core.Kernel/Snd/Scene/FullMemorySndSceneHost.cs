using System;
using System.Collections.Generic;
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
    private readonly List<SndEntity> _entities = [];
    private readonly Dictionary<string, SndEntity> _entitiesByName = new(StringComparer.Ordinal);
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
    public IReadOnlyCollection<ISndEntity> GetEntities() => [.. _entities];

    /// <inheritdoc/>
    public ISndEntity? FindByName(string name)
    {
        return _entitiesByName.TryGetValue(name, out var entity) ? entity : null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataKey);
        var result = new List<ISndEntity>();
        var comparer = EqualityComparer<T>.Default;
        foreach (var entity in _entities)
        {
            if (entity.TryGetData<T>(dataKey, out var actual) && comparer.Equals(actual, expectedValue))
                result.Add(entity);
        }

        return result;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(strategyIndex);
        var result = new List<ISndEntity>();
        foreach (var entity in _entities)
        {
            if (entity.HasStrategy(strategyIndex))
                result.Add(entity);
        }

        return result;
    }

    public IReadOnlyList<SndMetaData> BuildMetaList()
    {
        var list = new List<SndMetaData>(_entities.Count);
        foreach (var entity in _entities)
            list.Add(((IEntityLifecycle)entity).BuildMetaData());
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
                if (_entitiesByName.TryGetValue(entity.Name, out var removedEntity)
                    && ReferenceEquals(removedEntity, entity))
                {
                    _entitiesByName.Remove(entity.Name);
                    _entities.Remove(entity);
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
            _entities.Clear();
            _entitiesByName.Clear();
            _mutationVersion++;
        }
    }

    public void RemoveEntity(string name)
    {
        if (!_entitiesByName.Remove(name, out var entity))
            throw new InvalidOperationException($"No entity with name '{name}'.");

        _entities.Remove(entity);
        _mutationVersion++;
    }

    public void RequestKillEntity(string name)
    {
        if (!_entitiesByName.TryGetValue(name, out var entity))
            throw new InvalidOperationException($"No entity with name '{name}'.");

        if (entity.IsPendingKill)
            throw new InvalidOperationException($"Entity '{name}' is already pending kill.");

        entity.IsPendingKill = true;
    }

    public void ProcessAll(double delta)
    {
        // The container must not be modified while entities process (a
        // documented caller contract); a strategy that mutates the host
        // would otherwise silently skip entities. Detect the violation
        // instead of failing silently.
        var initialCount = _entities.Count;
        if (initialCount == 0)
            return;

        var mutationVersion = _mutationVersion;
        var phases = _world?.StrategyPool.GetLifecyclePhases();
        if (phases is null || phases.Count <= 1)
        {
            for (var i = 0; i < initialCount; i++)
            {
                ThrowIfMutatedDuringProcess(mutationVersion);
                _entities[i].Process(delta);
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
                    _entities[i].ProcessPhase(delta, phase);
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
        if (_entitiesByName.ContainsKey(metaData.Name))
            throw new InvalidOperationException(
                $"An entity named '{metaData.Name}' already exists in this scene host.");

        var entity = _world!.CreateEntity(_nodeFactory, _hookContexts!.Value, _logger, _observerTopology!);
        entity.Name = metaData.Name;
        _entitiesByName.Add(entity.Name, entity);
        _entities.Add(entity);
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
            _entities.Remove(entity);
            if (_entitiesByName.TryGetValue(entity.Name, out var current) && ReferenceEquals(current, entity))
                _entitiesByName.Remove(entity.Name);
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
}
