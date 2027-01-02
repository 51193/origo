using Origo.Core.Abstractions.Lifecycle;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Node;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;

namespace Origo.GodotAdapter.Snd;

/// <summary>
///     Internal Godot engine adapter for <see cref="SndEntity" />. Wraps a Core
///     <see cref="SndEntity" /> inside a Godot <see cref="Node" /> so that
///     SND entities participate in the Godot scene tree.
///     <para>
///         Implements <see cref="ISndEntity" /> (delegating to the inner
///         SndEntity), <see cref="IEntityLifecycle" /> +
///         <see cref="ISndEntityRawSubscription" /> (explicit interface
///         implementations, also delegating to the inner entity), and the
///         adapter-internal <see cref="ISndEntityFacade" /> contract consumed
///         by <see cref="SndEntityCollection{T}" />.
///     </para>
/// </summary>
internal partial class GodotSndEntity : Node, ISndEntity, IEntityLifecycle, ISndEntityRawSubscription, ISndEntityFacade
{
    private readonly SndHookContexts _contexts;
    private readonly ILogger _logger;
    private readonly Func<GodotSndEntity, INodeFactory> _nodeFactoryCreator;
    private readonly ObserverTopology _observerTopology;
    private readonly SndWorld _world;
    private SndEntity? _entity;

    private SndEntity Entity
    {
        get
        {
            EnsureEntity();
            return _entity!;
        }
    }

    public ISessionRun OwningSession => _entity?.OwningSession ?? throw new InvalidOperationException("GodotSndEntity has no backing SndEntity.");
    private bool _releasedFromManager;
    private bool _predeleteCleanupStarted;

    /// <summary>
    ///     Creates the entity after validating every dependency, so a null
    ///     argument fails before a native Godot node is allocated.
    /// </summary>
    internal static GodotSndEntity Create(
        SndWorld world,
        SndHookContexts contexts,
        ILogger logger,
        ObserverTopology observerTopology,
        Func<GodotSndEntity, INodeFactory> nodeFactoryCreator)
    {
        ArgumentNullException.ThrowIfNull(world);
        contexts.Validate();
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(observerTopology);
        ArgumentNullException.ThrowIfNull(nodeFactoryCreator);
        return new GodotSndEntity(world, contexts, logger, observerTopology, nodeFactoryCreator);
    }

    private GodotSndEntity(
        SndWorld world,
        SndHookContexts contexts,
        ILogger logger,
        ObserverTopology observerTopology,
        Func<GodotSndEntity, INodeFactory> nodeFactoryCreator)
    {
        _world = world;
        _contexts = contexts;
        _logger = logger;
        _observerTopology = observerTopology;
        _nodeFactoryCreator = nodeFactoryCreator;
    }

    internal string StableName { get; private set; } = string.Empty;

    string IReadOnlySndEntity.Name => StableName;

    /// <inheritdoc/>
    public void SetData<T>(string name, T value) => Entity.SetData(name, value);

    /// <inheritdoc/>
    public T GetData<T>(string name) where T : notnull => Entity.GetData<T>(name);

    /// <inheritdoc/>
    public bool TryGetData<T>(string name, [NotNullWhen(true)] out T? value) =>
        Entity.TryGetData(name, out value);

    /// <inheritdoc/>
    public bool RemoveData(string name) => Entity.RemoveData(name);

    /// <inheritdoc/>
    public bool ContainsData(string name) => Entity.ContainsData(name);

    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetDataKeys() => Entity.GetDataKeys();

    /// <inheritdoc/>
    public void MountObserverStrategy(ISndEntity target, string observerIndex) => Entity.MountObserverStrategy(target, observerIndex);

    /// <inheritdoc/>
    public void UnmountObserverStrategy(ISndEntity target, string observerIndex) => Entity.UnmountObserverStrategy(target, observerIndex);

    /// <inheritdoc/>
    public bool HasObserverStrategy(IReadOnlySndEntity target, string observerIndex) => Entity.HasObserverStrategy(target, observerIndex);

    void ISndEntityRawSubscription.SubscribeDataRaw(string name, Action<ISndEntity, TypedData, TypedData> callback,
        Func<ISndEntity, TypedData, TypedData, bool>? filter) => ((ISndEntityRawSubscription)Entity).SubscribeDataRaw(name, callback, filter);

    void ISndEntityRawSubscription.UnsubscribeDataRaw(string name, Action<ISndEntity, TypedData, TypedData> callback) => ((ISndEntityRawSubscription)Entity).UnsubscribeDataRaw(name, callback);

    /// <inheritdoc/>
    public INodeHandle GetNode(string name) => Entity.GetNode(name);

    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetNodeNames() => Entity.GetNodeNames();

    /// <inheritdoc/>
    public void AddStrategy(string index) => Entity.AddStrategy(index);

    /// <inheritdoc/>
    public void RemoveStrategy(string index) => Entity.RemoveStrategy(index);

    /// <inheritdoc/>
    public bool HasStrategy(string index) => Entity.HasStrategy(index);

    /// <inheritdoc/>
    public void AddActiveStrategy(string index) => Entity.AddActiveStrategy(index);

    /// <inheritdoc/>
    public void RemoveActiveStrategy(string index) => Entity.RemoveActiveStrategy(index);

    /// <inheritdoc/>
    public bool HasActiveStrategy(string index) => Entity.HasActiveStrategy(index);

    /// <inheritdoc/>
    public object? InvokeStrategy(string strategyIndex, object? input = null) => Entity.InvokeStrategy(strategyIndex, input);

    /// <inheritdoc/>
    public void SetTransient<T>(string key, T value) where T : notnull => Entity.SetTransient(key, value);

    /// <inheritdoc/>
    public bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value) => Entity.TryGetTransient(key, out value);

    /// <inheritdoc/>
    public bool RemoveTransient(string key) => Entity.RemoveTransient(key);

    /// <inheritdoc/>
    public bool IsPendingKill
    {
        get
        {
            ThrowIfReleasedFromManager();
            return _entity?.IsPendingKill ?? false;
        }
    }

    void IEntityLifecycle.RecoverForLifecycle(SndMetaData metaData)
    {
        ThrowIfReleasedFromManager();
        ArgumentNullException.ThrowIfNull(metaData);
        StableName = metaData.Name;
        Name = metaData.Name;
        ((IEntityLifecycle)Entity).RecoverForLifecycle(metaData);
        StableName = Entity.Name;
        Name = Entity.Name;
    }

    void IEntityLifecycle.FireAfterSpawnHooks() => ((IEntityLifecycle)Entity).FireAfterSpawnHooks();

    void IEntityLifecycle.FireAfterLoadHooks() => ((IEntityLifecycle)Entity).FireAfterLoadHooks();

    void IEntityLifecycle.FireBeforeSaveHooks(IBeforeSaveContext context) =>
        ((IEntityLifecycle)Entity).FireBeforeSaveHooks(context);

    void IEntityLifecycle.FireBeforeQuitHooks() => ((IEntityLifecycle)Entity).FireBeforeQuitHooks();

    bool IEntityLifecycle.IsTornDown => _releasedFromManager || (_entity?.IsTornDown ?? false);

    void IEntityLifecycle.FireBeforeDeadHooks() => ((IEntityLifecycle)Entity).FireBeforeDeadHooks();

    void IEntityLifecycle.ReleaseStrategiesOnly() => ((IEntityLifecycle)Entity).ReleaseStrategiesOnly();

    void IEntityLifecycle.TeardownOnly() => ((IEntityLifecycle)Entity).TeardownOnly();

    void IEntityLifecycle.TeardownObserverBindings() =>
        ((IEntityLifecycle)Entity).TeardownObserverBindings();

    SndMetaData IEntityLifecycle.BuildMetaData() => ((IEntityLifecycle)Entity).BuildMetaData();

    string ISndEntityFacade.StableName => StableName;

    SndMetaData ISndEntityFacade.BuildSndMetaData() => ((IEntityLifecycle)Entity).BuildMetaData();

    void ISndEntityFacade.RecoverForLifecycle(SndMetaData meta) => ((IEntityLifecycle)this).RecoverForLifecycle(meta);

    void ISndEntityFacade.BindSession(ISessionRun session)
    {
        ThrowIfReleasedFromManager();
        Entity.BindSession(session);
    }

    void ISndEntityFacade.ProcessSnd(double delta)
    {
        ThrowIfReleasedFromManager();
        RequireInitializedEntity().Process(delta);
    }

    void ISndEntityFacade.ProcessSndPhase(double delta, int phase)
    {
        ThrowIfReleasedFromManager();
        RequireInitializedEntity().ProcessPhase(delta, phase);
    }

    /// <summary>
    ///     Detects out-of-contract native deletion (<c>Free</c>/<c>QueueFree</c>
    ///     called directly on the node without going through
    ///     <see cref="GodotSndManager" />) and performs best-effort cleanup of
    ///     acquired observer bindings and strategy-pool references.
    /// </summary>
    public override void _Notification(int what)
    {
        if (what == NotificationPredelete && !_releasedFromManager && !_predeleteCleanupStarted)
        {
            _predeleteCleanupStarted = true;
            var entity = _entity;
            try
            {
                if (entity is IEntityLifecycle lifecycle)
                {
                    RunPredeleteCleanupStep("observer teardown", lifecycle.TeardownObserverBindings);
                    RunPredeleteCleanupStep("strategy release", lifecycle.ReleaseStrategiesOnly);
                    RunPredeleteCleanupStep("entity teardown", lifecycle.TeardownOnly);
                }
            }
            finally
            {
                _releasedFromManager = true;
                _entity = null;
            }
        }

        base._Notification(what);
    }

    /// <summary>
    ///     Detaches this entity from its manager: marks it released and drops
    ///     the backing Core entity. Engine-level teardown (RemoveChild/Free)
    ///     is the responsibility of the manager's detach callback, which
    ///     always runs right after this method.
    /// </summary>
    void ISndEntityFacade.DetachFromManager()
    {
        if (_releasedFromManager) return;
        _releasedFromManager = true;
        _entity = null;
    }

    void ISndEntityFacade.RollbackAcquiredResources()
    {
        if (_entity is null)
            return;

        Exception? releaseFailure = null;
        try
        {
            ((IEntityLifecycle)_entity).ReleaseStrategiesOnly();
        }
        catch (Exception ex)
        {
            releaseFailure = ex;
        }

        try
        {
            ((IEntityLifecycle)_entity).TeardownOnly();
        }
        catch (Exception teardownEx)
        {
            if (releaseFailure is not null)
                throw new AggregateException(releaseFailure, teardownEx);
            throw;
        }

        if (releaseFailure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(releaseFailure).Throw();
    }

    void ISndEntityFacade.MarkPendingKill() => Entity.IsPendingKill = true;

    private void EnsureEntity()
    {
        ThrowIfReleasedFromManager();
        if (_entity is not null) return;
        var nodeFactory = _nodeFactoryCreator(this);
        _entity = _world.CreateEntity(nodeFactory, _contexts, _logger, _observerTopology, selfFacade: this);
    }

    private SndEntity RequireInitializedEntity() =>
        _entity ?? throw new InvalidOperationException(
            "GodotSndEntity has not been recovered for lifecycle yet.");

    private void RunPredeleteCleanupStep(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.Log(LogLevel.Warning, nameof(GodotSndEntity),
                new Origo.Core.Logging.LogMessageBuilder()
                    .AddContext("entityName", StableName)
                    .AddContext("cleanupStep", step)
                    .Build($"Entity predelete cleanup failed: {ex.Message}"));
        }
    }

    private void ThrowIfReleasedFromManager()
    {
        if (_releasedFromManager)
            throw new InvalidOperationException(
                "GodotSndEntity has been released from GodotSndManager and cannot be used.");
    }
}
