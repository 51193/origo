using Origo.Core.Abstractions.Lifecycle;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Node;
using Origo.Core.Logging;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;

namespace Origo.Core.Snd.Entity;

/// <summary>
///     Entity aggregate root in the SND model. Composes four internal managers
///     (data, node, passive strategy, active strategy) and holds a reference
///     to the per-scene-host <see cref="ObserverTopology" /> for observer
///     bindings.
///     <para>
///         Implements three interfaces at different visibility levels:
///         <see cref="ISndEntity" /> (business-facing),
///         <see cref="IEntityLifecycle" /> (framework-facing lifecycle hooks,
///         explicit implementation), and
///         <see cref="ISndEntityRawSubscription" /> (internal raw data
///         subscription channel for ObserverTopology, explicit implementation).
///     </para>
/// </summary>
internal sealed class SndEntity : ISndEntity, IEntityLifecycle, ISndEntityRawSubscription
{
    private const string _logTag = nameof(SndEntity);
    private readonly ActiveStrategyManager _activeStrategyManager;
    private readonly SndHookContexts _contexts;
    private readonly SndDataManager _dataManager;
    private readonly ILogger _logger;
    private readonly SndNodeManager _nodeHost;
    private readonly ObserverTopology _observerTopology;
    private readonly ISndEntity _self;
    private ISessionRun? _owningSession;
    private readonly SndStrategyManager _strategyManager;
    private Dictionary<string, object>? _transients;
    private bool _tornDown;

    /// <summary>Bind the owning session after entity creation.</summary>
    internal void BindSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _owningSession = session;
    }

    /// <summary>
    ///     Constructs the entity and creates all four internal managers.
    ///     The <paramref name="observerTopology" /> is injected by the scene
    ///     host and shared across entities within the same scene. When hosted
    ///     behind an engine adapter facade (such as <c>GodotSndEntity</c>),
    ///     <paramref name="selfFacade" /> ensures every hook, data callback,
    ///     and observer binding sees the single facade identity.
    /// </summary>
    internal SndEntity(
        INodeFactory nodeFactory,
        SndStrategyPool strategyPool,
        Func<string, string> sceneAliasResolver,
        SndHookContexts contexts,
        ILogger logger,
        ObserverTopology observerTopology,
        ISndEntity? selfFacade = null)
    {
        ArgumentNullException.ThrowIfNull(nodeFactory);
        ArgumentNullException.ThrowIfNull(strategyPool);
        ArgumentNullException.ThrowIfNull(sceneAliasResolver);
        contexts.Validate();
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(observerTopology);
        _contexts = contexts;
        _logger = logger;
        _observerTopology = observerTopology;
        _self = selfFacade ?? this;

        _dataManager = new SndDataManager(_self, logger);
        var nodeHost = new SndNodeManager(nodeFactory, logger);
        nodeHost.SetSceneAliasResolver(sceneAliasResolver);
        _nodeHost = nodeHost;
        _strategyManager = new SndStrategyManager(strategyPool, logger);
        _activeStrategyManager = new ActiveStrategyManager(strategyPool);
    }

    /// <summary>Unique stable name of this entity within its session.</summary>
    public string Name { get; internal set; } = string.Empty;

    /// <inheritdoc cref="ISndDataAccess.SetData{T}"/>
    public void SetData<T>(string name, T value)
    {
        ThrowIfTornDown();
        _dataManager.SetData(name, value);
    }

    /// <inheritdoc cref="ISndDataAccess.GetData{T}"/>
    public T GetData<T>(string name) where T : notnull => _dataManager.GetData<T>(name);

    /// <inheritdoc cref="ISndDataAccess.TryGetData{T}"/>
    public bool TryGetData<T>(string name, [NotNullWhen(true)] out T? value) =>
        _dataManager.TryGetData(name, out value);

    /// <inheritdoc cref="ISndDataAccess.RemoveData"/>
    public bool RemoveData(string name)
    {
        ThrowIfTornDown();
        return _dataManager.RemoveData(name);
    }

    /// <inheritdoc cref="ISndDataAccess.ContainsData"/>
    public bool ContainsData(string name) => _dataManager.ContainsData(name);

    /// <inheritdoc cref="ISndDataAccess.GetDataKeys"/>
    public IReadOnlyCollection<string> GetDataKeys() => _dataManager.GetDataKeys();

    /// <inheritdoc cref="ISndObserverStrategyAccess.MountObserverStrategy(ISndEntity, string)"/>
    public void MountObserverStrategy(ISndEntity target, string observerIndex)
    {
        ThrowIfTornDown();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(observerIndex);
        _observerTopology.Mount(_self, target, observerIndex);
    }

    /// <inheritdoc cref="ISndObserverStrategyAccess.UnmountObserverStrategy(ISndEntity, string)"/>
    public void UnmountObserverStrategy(ISndEntity target, string observerIndex)
    {
        ThrowIfTornDown();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(observerIndex);
        _observerTopology.Unmount(_self, target, observerIndex);
    }

    /// <inheritdoc cref="IReadOnlySndEntity.HasObserverStrategy(IReadOnlySndEntity, string)"/>
    public bool HasObserverStrategy(IReadOnlySndEntity target, string observerIndex)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(observerIndex);
        return _observerTopology.HasBinding(_self, target, observerIndex);
    }

    /// <inheritdoc cref="ISndNodeAccess.GetNode"/>
    public INodeHandle GetNode(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _nodeHost.GetNode(name);
    }

    /// <inheritdoc cref="IReadOnlySndEntity.GetNodeNames"/>
    public IReadOnlyCollection<string> GetNodeNames() => _nodeHost.GetNodeNames();

    /// <inheritdoc cref="ISndStrategyAccess.AddStrategy"/>
    public void AddStrategy(string index)
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        _strategyManager.Add(_self, index, _contexts.Strategy);
    }

    /// <inheritdoc cref="ISndStrategyAccess.RemoveStrategy"/>
    public void RemoveStrategy(string index)
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        _strategyManager.Remove(_self, index, _contexts.Strategy);
    }

    /// <inheritdoc cref="ISndStrategyAccess.HasStrategy"/>
    public bool HasStrategy(string index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        return _strategyManager.HasMounted(index);
    }

    /// <inheritdoc cref="ISndActiveStrategyAccess.AddActiveStrategy"/>
    public void AddActiveStrategy(string index)
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        _activeStrategyManager.Add(index);
    }

    /// <inheritdoc cref="ISndActiveStrategyAccess.RemoveActiveStrategy"/>
    public void RemoveActiveStrategy(string index)
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        _activeStrategyManager.Remove(index);
    }

    /// <inheritdoc cref="ISndActiveStrategyAccess.HasActiveStrategy"/>
    public bool HasActiveStrategy(string index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        return _activeStrategyManager.HasAttached(index);
    }

    /// <inheritdoc cref="ISndActiveStrategyAccess.InvokeStrategy"/>
    public object? InvokeStrategy(string strategyIndex, object? input = null)
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(strategyIndex);
        return _activeStrategyManager.Invoke(_self, _contexts.Strategy, strategyIndex, input);
    }

    /// <inheritdoc/>
    public void SetTransient<T>(string key, T value) where T : notnull
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        (_transients ??= new Dictionary<string, object>(StringComparer.Ordinal))[key] = value;
    }

    /// <inheritdoc/>
    public bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (_transients is not null && _transients.TryGetValue(key, out var stored) && stored is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    /// <inheritdoc/>
    public bool RemoveTransient(string key)
    {
        ThrowIfTornDown();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return _transients is not null && _transients.Remove(key);
    }

    /// <summary>
    ///     Whether this entity has been marked for removal at the end of
    ///     the current frame.
    /// </summary>
    public bool IsPendingKill { get; internal set; }
    /// <summary>
    ///     The session this entity belongs to. Throws if accessed before
    ///     <see cref="BindSession" /> has been called.
    /// </summary>
    public ISessionRun OwningSession => _owningSession ?? throw new InvalidOperationException("Entity is not bound to a session. OwningSession must be set before the entity is used.");

    internal void Process(double delta) => _strategyManager.Process(_self, delta, _contexts.Strategy);

    internal void ProcessPhase(double delta, int phase) => _strategyManager.ProcessPhase(_self, delta, _contexts.Strategy, phase);

    void ISndEntityRawSubscription.SubscribeDataRaw(string name, Action<ISndEntity, TypedData, TypedData> callback,
        Func<ISndEntity, TypedData, TypedData, bool>? filter)
    {
        ThrowIfTornDown();
        _dataManager.Subscribe(name, callback, filter);
    }

    void ISndEntityRawSubscription.UnsubscribeDataRaw(string name, Action<ISndEntity, TypedData, TypedData> callback) => _dataManager.Unsubscribe(name, callback);

    void IEntityLifecycle.RecoverForLifecycle(SndMetaData metaData)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(metaData);
            if (string.IsNullOrWhiteSpace(metaData.Name))
                throw new ArgumentException("SndMetaData 'name' cannot be empty.", nameof(metaData));
            Name = metaData.Name;
            _dataManager.Recover(metaData.DataMetaData ??
                                 throw new InvalidOperationException("DataMetaData is required."));
            _nodeHost.Recover(metaData.NodeMetaData ??
                              throw new InvalidOperationException("NodeMetaData is required."));
            if (metaData.StrategyMetaData is null)
                throw new InvalidOperationException("StrategyMetaData is required during entity recovery.");
            _strategyManager.RecoverStrategiesOnly(metaData.StrategyMetaData.LifecycleIndices);
            _activeStrategyManager.Recover(metaData.StrategyMetaData.ActiveIndices);
        }
        catch
        {
            // Each sub-manager rolls back its own partial state, but a failure
            // in a later phase (e.g. active strategy recovery) leaves the
            // acquisitions of earlier phases (passive strategies, nodes, data) in
            // place. Release everything before rethrowing so no global pool
            // reference or node handle leaks, regardless of which scene host
            // invoked this method. All releases are idempotent; rollback cleanup
            // failures must not mask the original recovery error.
            _activeStrategyManager.ReleaseAll();
            _strategyManager.ReleaseStrategiesOnly();
            try
            {
                _nodeHost.Release();
            }
            catch (Exception cleanupEx)
            {
                _logger.Log(LogLevel.Warning, _logTag,
                    new LogMessageBuilder()
                        .AddContext("entityName", Name)
                        .Build($"Node rollback release after recovery failure failed: {cleanupEx.Message}"));
            }

            _dataManager.Release();
            _transients?.Clear();
            throw;
        }
    }

    void IEntityLifecycle.FireAfterSpawnHooks()
    {
        _strategyManager.TriggerAfterSpawn(_self, _contexts.Strategy);
        _logger.Log(LogLevel.Debug, _logTag,
            new LogMessageBuilder().AddContext("entityName", Name).Build("Entity spawned (hooks)."));
    }

    void IEntityLifecycle.FireAfterLoadHooks()
    {
        _strategyManager.TriggerAfterLoad(_self, _contexts.Strategy);
        _logger.Log(LogLevel.Debug, _logTag,
            new LogMessageBuilder().AddContext("entityName", Name).Build("Entity loaded (hooks)."));
    }

    void IEntityLifecycle.FireBeforeSaveHooks(IBeforeSaveContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _strategyManager.TriggerBeforeSave(_self, context);
    }

    void IEntityLifecycle.FireBeforeQuitHooks() => _strategyManager.TriggerBeforeQuit(_self, _contexts.BeforeQuit);

    void IEntityLifecycle.FireBeforeDeadHooks() => _strategyManager.TriggerBeforeDead(_self, _contexts.Strategy);

    void IEntityLifecycle.ReleaseStrategiesOnly()
    {
        _activeStrategyManager.ReleaseAll();
        _strategyManager.ReleaseStrategiesOnly();
        _observerTopology.ReleaseStrategiesFor(_self);
    }

    void IEntityLifecycle.TeardownOnly()
    {
        try
        {
            _nodeHost.Release();
        }
        finally
        {
            _tornDown = true;
            _dataManager.Release();
            _transients?.Clear();
        }
    }

    /// <inheritdoc/>
    public bool IsTornDown => _tornDown;

    private void ThrowIfTornDown()
    {
        if (_tornDown)
            throw new InvalidOperationException(
                $"Entity '{Name}' has been torn down and can no longer be mutated.");
    }

    void IEntityLifecycle.TeardownObserverBindings() =>
        _observerTopology.TeardownAllBindingsFor(_self);

    SndMetaData IEntityLifecycle.BuildMetaData()
    {
        var lifecycleIndices = _strategyManager.GetStrategyIndices();
        var activeIndices = _activeStrategyManager.SerializeIndices();

        return new SndMetaData
        {
            Name = Name,
            NodeMetaData = _nodeHost.SerializeMetaData(),
            StrategyMetaData = new StrategyMetaData
            {
                LifecycleIndices = [.. lifecycleIndices],
                ActiveIndices = [.. activeIndices],
                ObserverIndices = [.. _observerTopology.BuildBindingsFor(Name)]
            },
            DataMetaData = _dataManager.SerializeMeta()
        };
    }
}
