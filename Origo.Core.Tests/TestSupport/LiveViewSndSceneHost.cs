using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;

namespace Origo.Core.Tests;

/// <summary>
///     Shared in-memory scene host whose <see cref="GetEntities" /> returns the
///     live backing list, used by lifecycle rollback, hook-iteration, and stale
///     level cleanup tests.
/// </summary>
internal sealed class LiveViewSndSceneHost : ISndSceneHost, ISndContextAttachableSceneHost, IOwningSessionBindable, IObserverTopologyHost
{
    private readonly ILogger _logger;
    private readonly List<ISndEntity> _entities = [];
    private readonly HashSet<string> _pendingKill = [];
    private SndWorld? _world;
    private SndHookContexts? _hookContexts;
    private ISessionRun? _session;
    private ObserverTopology? _topology;

    internal LiveViewSndSceneHost(ILogger logger) => _logger = logger;

    ObserverTopology IObserverTopologyHost.ObserverTopology =>
        _topology ?? throw new InvalidOperationException("Observer topology not bound; BindWorld must run first.");

    internal void BindWorld(SndWorld world)
    {
        _world = world;
        _topology = new ObserverTopology(world.StrategyPool, _logger);
    }

    public void BindContext(ISndContext context, SndHookContexts hookContexts)
    {
        ArgumentNullException.ThrowIfNull(context);
        _hookContexts = hookContexts;
    }

    public void SetOwningSession(ISessionRun session) => _session = session;

    public void ClearOwningSession(ISessionRun session)
    {
        if (ReferenceEquals(_session, session))
            _session = null;
    }

    public ISndEntity CreateEntity(SndMetaData metaData)
    {
        var contexts = _hookContexts
                       ?? throw new InvalidOperationException("Strategy hook contexts are not bound.");
        _topology!.BindContext(contexts.Strategy);
        var entity = _world!.CreateEntity(new TestNodeFactory(), contexts, _logger, _topology);
        entity.Name = metaData.Name;
        _entities.Add(entity);
        ((IEntityLifecycle)entity).RecoverForLifecycle(metaData);
        if (_session is not null)
            entity.BindSession(_session);
        return entity;
    }

    public IReadOnlyCollection<ISndEntity> GetEntities() => _entities;

    public ISndEntity? FindByName(string name) =>
        _entities.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));

    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];

    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex) => [];

    public IReadOnlyList<SndMetaData> BuildMetaList() =>
        [.. _entities.Select(e => ((IEntityLifecycle)e).BuildMetaData())];

    public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList)
    {
        foreach (var meta in metaList)
            CreateEntity(meta);
    }

    public void RemoveAllEntities()
    {
        _entities.Clear();
        _pendingKill.Clear();
    }

    public void RemoveEntity(string name)
    {
        var entity = FindByName(name)
                     ?? throw new InvalidOperationException($"No entity with name '{name}'.");
        _entities.Remove(entity);
        _pendingKill.Remove(name);
    }

    public void RequestKillEntity(string name)
    {
        if (FindByName(name) is null)
            throw new InvalidOperationException($"No entity with name '{name}'.");
        if (!_pendingKill.Add(name))
            throw new InvalidOperationException($"Entity '{name}' is already pending kill.");
    }

    public void ProcessAll(double delta)
    {
    }
}
