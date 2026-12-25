using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime.StateMachine;
using Origo.Core.Save;
using Origo.Core.Save.Serialization;
using Origo.Core.Save.Storage;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Runtime.Lifecycle;

/// <summary>
///     Level-session-level runtime implementation, holding the level session blackboard and SND scene access.
///     Receives <see cref="SessionManagerRuntime" /> and <see cref="SessionParameters" /> at construction.
///     <para>
///         Capability boundary: SessionRun has full control over its own internals (blackboard read/write,
///         scene operations, state machines), but lifecycle (creation / destruction / serialization) is
///         managed by <see cref="SessionManager" />. Resource reclamation follows the RAII principle:
///         SessionRun reclaims all its own resources in Dispose.
///     </para>
/// </summary>
internal sealed class SessionRun : ISessionRun, IDisposable
{
    private const string _logTag = nameof(SessionRun);
    private readonly ISessionManager _sessionManager;
    private readonly ILogger _logger;
    private readonly SaveContext _saveContext;
    private readonly ISndContext _sndContext;
    private SndPhaseCheckedStateMachineAccess? _sessionStateMachineView;
    private readonly ISndSceneHost _sceneHost;
    private readonly RunStateScope _sessionScope;
    private readonly ISaveStorageService _storageService;
    private readonly List<SndMetaData> _pendingSpawns = [];
    private readonly Dictionary<Type, object> _runtimeServices = [];
    private int _activeOperationDepth;
    private bool _disposing;
    private bool _disposed;

    internal SessionRun(SessionManagerRuntime managerRuntime, SessionParameters sessionParams,
        ISessionManager sessionManager)
    {
        var watch = Stopwatch.StartNew();
        ArgumentNullException.ThrowIfNull(managerRuntime);
        ArgumentNullException.ThrowIfNull(sessionManager);
        if (string.IsNullOrWhiteSpace(sessionParams.LevelId))
            throw new ArgumentException("Level id cannot be null or whitespace.");
        ArgumentNullException.ThrowIfNull(sessionParams.SceneHost);

        LevelId = sessionParams.LevelId;
        IsFrontSession = sessionParams.IsFrontSession;
        _sceneHost = sessionParams.SceneHost;
        _sessionManager = sessionManager;
        _storageService = managerRuntime.StorageService;
        _logger = managerRuntime.Logger;
        _sndContext = managerRuntime.SndContext;

        var progressBb = managerRuntime.ProgressBlackboard;
        _saveContext = new SaveContext(progressBb, sessionParams.SessionBlackboard, managerRuntime.SndWorld);

        var sessionSmCtx = new SessionStateMachineContext(
            managerRuntime.StateMachineContext,
            sessionParams.SessionBlackboard,
            ReadOnlySceneAccess);
        var sessionMachines = new StateMachineContainer(managerRuntime.SndWorld.StrategyPool, sessionSmCtx);
        _sessionScope = new RunStateScope(sessionParams.SessionBlackboard, sessionMachines);

        if (_sceneHost is ISndContextAttachableSceneHost contextAttachable)
            contextAttachable.BindContext(managerRuntime.SndContext);
        if (_sceneHost is IOwningSessionBindable bindable)
            bindable.SetOwningSession(this);
        _logger.Log(LogLevel.Info, _logTag,
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Created SessionRun for level '{sessionParams.LevelId}'."));
    }

    internal ISndSceneReadAccess ReadOnlySceneAccess =>
        _readOnlySceneAccess ??= new SessionSceneReadAccess(this);

    private SessionSceneReadAccess? _readOnlySceneAccess;

    internal string? MountKey { get; set; }

    internal event Action? Disposing;
    internal event Action? Disposed;

    /// <inheritdoc/>
    public IBlackboard SessionBlackboard
    {
        get
        {
            ThrowIfDisposed();
            return _sessionScope.Blackboard;
        }
    }

    /// <summary>
    ///     Internal scene host. For framework-level orchestration only
    ///     (<c>SaveContext</c> / <c>SessionManager</c> / <c>SndSceneSerializer</c>);
    ///     not visible to strategies.
    /// </summary>
    internal ISndSceneHost SceneHost => _sceneHost;

    /// <inheritdoc/>
    public string LevelId { get; }

    /// <inheritdoc/>
    public bool IsFrontSession { get; }

    /// <inheritdoc/>
    public ISessionManager SessionManager =>
        _sessionManager is SessionManager concrete ? concrete.PublicFacade : _sessionManager;

    /// <inheritdoc/>
    public ISndEntity? FindByName(string name)
    {
        ThrowIfDisposed();
        return _sceneHost.FindByName(name);
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<ISndEntity> GetEntities()
    {
        ThrowIfDisposed();
        return _sceneHost.GetEntities();
    }

    /// <inheritdoc/>
    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue)
    {
        ThrowIfDisposed();
        return _sceneHost.FindByData(dataKey, expectedValue);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex)
    {
        ThrowIfDisposed();
        return _sceneHost.FindByStrategy(strategyIndex);
    }

    /// <inheritdoc/>
    public void SetRuntimeService<TService>(TService service) where TService : class
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(service);
        _runtimeServices[typeof(TService)] = service;
    }

    /// <inheritdoc/>
    public bool TryGetRuntimeService<TService>([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TService? service)
        where TService : class
    {
        ThrowIfDisposed();
        if (_runtimeServices.TryGetValue(typeof(TService), out var found))
        {
            service = (TService)found;
            return true;
        }

        service = null;
        return false;
    }

    /// <inheritdoc/>
    public bool RemoveRuntimeService<TService>() where TService : class
    {
        ThrowIfDisposed();
        return _runtimeServices.Remove(typeof(TService));
    }

    /// <inheritdoc/>
    public ISndEntity Spawn(SndMetaData meta)
    {
        ThrowIfDisposed();
        EnterSessionOperation();
        try
        {
            return SndEntityFactory.Spawn(_sceneHost, meta);
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    /// <inheritdoc/>
    public void SpawnMany(params SndMetaData[] metaList)
    {
        ThrowIfDisposed();
        EnterSessionOperation();
        try
        {
            SndEntityFactory.SpawnMany(_sceneHost, metaList);
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    internal bool IsOperationInProgress => _activeOperationDepth > 0;

    internal void ProcessAll(double delta)
    {
        ThrowIfDisposed();
        EnterSessionOperation();
        try
        {
            _sceneHost.ProcessAll(delta);
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    private void EnterSessionOperation()
    {
        _activeOperationDepth++;
        if (_sessionManager is SessionManager manager)
            manager.EnterSessionOperation();
    }

    private void ExitSessionOperation()
    {
        if (_activeOperationDepth == 0)
            throw new InvalidOperationException("Session operation guard is not active.");
        _activeOperationDepth--;
        if (_sessionManager is SessionManager manager)
            manager.ExitSessionOperation();
    }

    /// <inheritdoc/>
    public void RequestSpawn(SndMetaData meta)
    {
        ThrowIfDisposed();
        ValidatePendingSpawnMeta(meta, nameof(meta));
        _pendingSpawns.Add(meta.DeepClone());
    }

    /// <inheritdoc/>
    public void RequestSpawnMany(params SndMetaData[] metaList)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(metaList);
        foreach (var meta in metaList)
            ValidatePendingSpawnMeta(meta, nameof(metaList));
        foreach (var meta in metaList)
            _pendingSpawns.Add(meta.DeepClone());
    }

    private static void ValidatePendingSpawnMeta(SndMetaData meta, string paramName)
    {
        ArgumentNullException.ThrowIfNull(meta, paramName);
        if (string.IsNullOrWhiteSpace(meta.Name))
            throw new ArgumentException("SndMetaData 'Name' cannot be null or whitespace.", paramName);
    }

    /// <summary>
    ///     Spawns all entities queued via <see cref="RequestSpawn" /> / <see cref="RequestSpawnMany" />
    ///     in a single snapshot batch. Entities queued by <c>AfterSpawn</c> hooks during this drain
    ///     remain queued for the next frame.
    /// </summary>
    internal void SpawnPending()
    {
        ThrowIfDisposed();
        if (_pendingSpawns.Count == 0)
            return;

        var batch = _pendingSpawns.ToArray();
        _pendingSpawns.Clear();
        SpawnMany(batch);
    }

    /// <inheritdoc/>
    public void RequestKillEntity(string entityName)
    {
        ThrowIfDisposed();
        _sceneHost.RequestKillEntity(entityName);
    }

    internal StateMachineContainer GetSessionStateMachines()
    {
        ThrowIfDisposed();
        return _sessionScope.StateMachines;
    }

    IStateMachineContainer ISessionRun.SessionStateMachines
    {
        get
        {
            ThrowIfDisposed();
            if (_sndContext is not ISndHookPhaseGuard phaseGuard)
                return GetSessionStateMachines();

            return _sessionStateMachineView ??= new SndPhaseCheckedStateMachineAccess(
                phaseGuard,
                () => GetSessionStateMachines(),
                "Session state machines are unavailable.",
                "Session");
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Dispose(fireQuitHooks: true);

    internal void Dispose(bool fireQuitHooks)
    {
        if (_disposed || _disposing) return;
        if (MountKey is not null && _sessionManager is SessionManager concreteManager)
            concreteManager.ValidateDirectDispose(this);
        _disposing = true;
        var watch = Stopwatch.StartNew();
        _logger.Log(LogLevel.Info, _logTag,
            $"Disposing SessionRun for level '{LevelId}' (mount key: {MountKey ?? "none"}).");

        Exception? firstFailure = null;
        void RecordFailure(Exception ex, string step)
        {
            if (firstFailure is not null)
            {
                _logger.Log(LogLevel.Warning, _logTag,
                    new LogMessageBuilder()
                        .AddContext("levelId", LevelId)
                        .AddContext("step", step)
                        .Build($"Additional failure during SessionRun dispose ({step}): {ex.Message}"));
                return;
            }

            firstFailure = ex;
        }

        try
        {
            Disposing?.Invoke();
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "Disposing");
        }

        // Cleared even when a Disposing subscriber throws: the session
        // manager's subscriber removes its own _sessions entry, so a
        // stale MountKey must not survive the dispose.
        MountKey = null;

        if (fireQuitHooks)
        {
            // State-machine quit hooks are quit-time code too; run them
            // under the BeforeQuit guard so a retained runtime view cannot
            // mutate progress/session state machines while the framework is
            // popping the stacks.
            try
            {
                if (_sndContext is ISndHookPhaseGuard quitGuard)
                    quitGuard.RunBeforeQuitHookPhase(_sessionScope.StateMachines.PopAllOnQuit);
                else
                    _sessionScope.StateMachines.PopAllOnQuit();
            }
            catch (Exception ex)
            {
                RecordFailure(ex, "StateMachines.PopAllOnQuit");
            }
        }

        try
        {
            _sessionScope.StateMachines.Clear();
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "StateMachines.Clear");
        }

        try
        {
            ReleaseAllEntitiesAndClear(fireQuitHooks);
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "ReleaseAllEntitiesAndClear");
        }

        try
        {
            _sceneHost.RemoveAllEntities();
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "SceneHost.RemoveAllEntities");
        }

        // Clear session state machines again after entity/observer teardown so
        // any machine created during OnUnmounted (for example when fireQuitHooks
        // is false or no phase guard is bound) releases its strategy-pool refs.
        try
        {
            _sessionScope.StateMachines.Clear();
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "StateMachines.ClearPostTeardown");
        }

        try
        {
            _pendingSpawns.Clear();
            _runtimeServices.Clear();
            _sessionScope.Blackboard.Clear();
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "ClearSessionState");
        }

        try
        {
            if (_sceneHost is IOwningSessionBindable bindable)
                bindable.ClearOwningSession(this);
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "SceneHost.ClearOwningSession");
        }

        _disposed = true;
        _disposing = false;
        _logger.Log(LogLevel.Info, _logTag,
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Disposed SessionRun for level '{LevelId}'."));

        var disposedHandlers = Disposed;
        Disposing = null;
        Disposed = null;
        try
        {
            disposedHandlers?.Invoke();
        }
        catch (Exception ex)
        {
            RecordFailure(ex, "Disposed");
        }

        if (firstFailure is not null)
            ExceptionDispatchInfo.Capture(firstFailure).Throw();
    }

    internal LevelPayload SerializeToPayload()
    {
        ThrowIfDisposed();
        return BuildLevelPayload();
    }

    internal void LoadFromPayload(LevelPayload payload)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(payload);
        var watch = Stopwatch.StartNew();
        _logger.Log(LogLevel.Info, _logTag, $"Loading payload for level '{LevelId}'.");

        EnterSessionOperation();
        try
        {
            // A null node is corrupted data (the writer always emits the full
            // three-file set; missing files fail earlier in the reader). The
            // strict read must reject it instead of silently loading an empty
            // scene — matching ValidateLevelPayload on the direct-load path.
            if (payload.SessionNode.IsNull)
                throw new InvalidOperationException(
                    $"Level payload for '{LevelId}' has a null session node: " +
                    "the save data is corrupted or was written by an incompatible version.");
            if (payload.SessionStateMachinesNode.IsNull)
                throw new InvalidOperationException(
                    $"Level payload for '{LevelId}' has a null session state machines node: " +
                    "the save data is corrupted or was written by an incompatible version.");
            if (payload.SndSceneNode.IsNull)
                throw new InvalidOperationException(
                    $"Level payload for '{LevelId}' has a null scene node: " +
                    "the save data is corrupted or was written by an incompatible version.");

            _saveContext.DeserializeSession(payload.SessionNode);
            _sessionScope.StateMachines.DeserializeFromNode(
                payload.SessionStateMachinesNode,
                _saveContext.SndWorld.ConverterRegistry);

            var recoveredSceneMeta = _saveContext.RecoverSndScene(_sceneHost, payload.SndSceneNode);

            // Snapshot the collection before firing hooks: AfterLoad hooks may
            // spawn new entities, and hosts expose a live entity view (the
            // Godot adapter returns the backing list).
            List<ISndEntity> loadedEntities = [.. _sceneHost.GetEntities()];
            foreach (var entity in loadedEntities)
                if (entity is IEntityLifecycle lifecycle)
                    lifecycle.FireAfterLoadHooks();

            var observerTopology = (_sceneHost as IObserverTopologyHost)?.ObserverTopology;
            if (observerTopology is not null && recoveredSceneMeta is not null)
                foreach (var meta in recoveredSceneMeta)
                {
                    var observerBindings = meta.StrategyMetaData?.ObserverIndices;
                    if (observerBindings is null || observerBindings.Count == 0)
                        continue;
                    var entity = _sceneHost.FindByName(meta.Name)
                        ?? throw new InvalidOperationException(
                            $"Observer binding recovery references entity '{meta.Name}', " +
                            "but no entity with that name exists in the recovered scene. " +
                            "The save topology is inconsistent and cannot be recovered.");
                    observerTopology.RecoverBindingsFor(entity, observerBindings,
                        targetName => _sceneHost.FindByName(targetName));
                }

            _sessionScope.StateMachines.FlushAllAfterLoad();

            _logger.Log(LogLevel.Info, _logTag,
                new LogMessageBuilder()
                    .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                    .Build($"Payload loaded for level '{LevelId}'."));
        }
        catch (Exception ex)
        {
            // Record the original load failure before cleanup: cleanup steps
            // (ResetAfterLoadFailure) can throw on their own and would
            // otherwise mask the exception that triggered them. Cleanup
            // failures are logged and never mask the original failure.
            _logger.Log(LogLevel.Error, _logTag,
                new LogMessageBuilder()
                    .AddContext("levelId", LevelId)
                    .Build($"Payload load failed: {ex.Message}"));
            try
            {
                ResetAfterLoadFailure();
            }
            catch (Exception cleanupEx)
            {
                _logger.Log(LogLevel.Warning, _logTag,
                    new LogMessageBuilder()
                        .AddContext("levelId", LevelId)
                        .Build($"Session cleanup after failed load failed: {cleanupEx.Message}"));
            }

            throw;
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    internal void PersistLevelState()
    {
        ThrowIfDisposed();
        var watch = Stopwatch.StartNew();
        _logger.Log(LogLevel.Info, _logTag, $"Persisting level state for '{LevelId}'.");

        var payload = BuildLevelPayload();
        try
        {
            _storageService.WriteLevelPayloadOnlyToCurrent(payload);
        }
        finally
        {
            SavePayloadDisposal.Dispose(payload);
        }

        _logger.Log(LogLevel.Info, _logTag,
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Level state persisted for '{LevelId}'."));
    }

    /// <summary>
    ///     Harvests entities in this session's scene that are marked as pending kill:
    ///     first tears down observer bindings bidirectionally, then fires <c>BeforeDead</c> hooks,
    ///     and finally removes them physically.
    ///     Called by <see cref="SessionManager.KillPendingAllSessions" /> at end of frame for each session.
    /// </summary>
    internal void KillPending()
    {
        ThrowIfDisposed();
        var entities = _sceneHost.GetEntities();
        var topology = (_sceneHost as IObserverTopologyHost)?.ObserverTopology;
        var pending = new List<ISndEntity>();
        foreach (var e in entities)
            if (e.IsPendingKill)
                pending.Add(e);

        if (pending.Count == 0)
            return;

        EnterSessionOperation();
        try
        {
            KillPendingCore(entities, pending, topology);
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    private void KillPendingCore(
        IReadOnlyCollection<ISndEntity> entities,
        List<ISndEntity> pending,
        ObserverTopology? topology)
    {
        Exception? firstFailure = null;

        if (topology is not null)
        {
            // Resolve entity names to instances once; the same dictionary
            // serves outgoing target resolution and incoming observer lookup.
            // Entity names are not mandated unique by the host contract; a
            // duplicate name collapses the lookup (last one wins), which is
            // observable via this warning instead of being fully silent.
            var entitiesByName = new Dictionary<string, ISndEntity>(entities.Count, StringComparer.Ordinal);
            foreach (var other in entities)
            {
                if (entitiesByName.ContainsKey(other.Name))
                    _logger.Log(LogLevel.Warning, _logTag,
                        new LogMessageBuilder()
                            .AddContext("entityName", other.Name)
                            .Build("Duplicate entity name detected while resolving kill-pending observers; the last entity wins."));
                entitiesByName[other.Name] = other;
            }

            // Outgoing teardown: every pending entity's own observer bindings
            // are unmounted (unsubscribe + OnUnmounted + pool release),
            // regardless of whether the entity is a bare SndEntity or an
            // adapter wrapper implementing ISndEntityRawSubscription.
            foreach (var e in pending)
                firstFailure = TryTeardownStep(e.Name, firstFailure, "observer teardown (outgoing)",
                    () => topology.TeardownAllBindingsFor(e));

            // Incoming teardown via the topology's O(1) incoming index: isolate
            // each observer individually so a throwing OnUnmounted on one
            // observer never aborts cleanup for the remaining observers
            // targeting the same dying entity.
            foreach (var e in pending)
                foreach (var observerName in topology.GetObserverNamesTargeting(e.Name))
                    if (entitiesByName.TryGetValue(observerName, out var observer))
                        firstFailure = TryTeardownStep(observer.Name, firstFailure, "observer teardown (incoming)",
                            () => topology.RemoveBindingsTargetingFor(observer, e.Name));
        }

        // Each phase runs independently per entity (matching the dispose
        // path): a throwing BeforeDead hook must not skip the strategy
        // release or the physical removal of any pending entity, otherwise
        // the entity stays pending forever and the sweep re-fails every
        // frame. The first failure is rethrown after the sweep completes.
        foreach (var e in pending)
            firstFailure = TryEntityStep(e, firstFailure, "before-dead hook",
                () => ((IEntityLifecycle)e).FireBeforeDeadHooks());

        foreach (var e in pending)
        {
            firstFailure = TryEntityStep(e, firstFailure, "strategy release",
                () => ((IEntityLifecycle)e).ReleaseStrategiesOnly());
            firstFailure = TryEntityStep(e, firstFailure, "entity teardown",
                () => ((IEntityLifecycle)e).TeardownOnly());
        }

        // Physical removal is a host operation independent of lifecycle
        // delegation: every pending entity must leave the host for the sweep
        // to converge. A removal failure propagates immediately.
        foreach (var e in pending)
            _sceneHost.RemoveEntity(e.Name);

        if (firstFailure is not null)
            ExceptionDispatchInfo.Capture(firstFailure).Throw();
    }

    /// <summary>
    ///     Fires BeforeSave hooks on all entities in this session's scene,
    ///     giving strategies a final chance to flush in-memory state into
    ///     entity Data before serialization.
    /// </summary>
    internal void FireBeforeSaveHooks()
    {
        ThrowIfDisposed();
        var phaseGuard = _sndContext as ISndHookPhaseGuard;
        SndBeforeSaveHookWindow? window = null;
        IBeforeSaveContext hookContext;
        if (phaseGuard is not null)
        {
            window = phaseGuard.BeginBeforeSaveHookWindow();
            hookContext = window.Value.Context;
        }
        else
        {
            hookContext = SndHookContextSource.Require(_sndContext).BeforeSave;
        }

        try
        {
            // Snapshot the collection: BeforeSave hooks may spawn new entities,
            // and hosts expose a live entity view (the Godot adapter returns the
            // backing list). Entities spawned inside a hook are serialized but do
            // not fire BeforeSave (they entered the scene mid-save).
            List<ISndEntity> saveEntities = [.. _sceneHost.GetEntities()];
            foreach (var entity in saveEntities)
                if (entity is IEntityLifecycle lifecycle)
                    lifecycle.FireBeforeSaveHooks(hookContext);
        }
        finally
        {
            if (window is { } activeWindow && phaseGuard is not null)
                phaseGuard.EndBeforeSaveHookWindow(activeWindow.Id);
        }
    }

    private LevelPayload BuildLevelPayload()
    {
        FireBeforeSaveHooks();

        DataSourceNode? sceneNode = null;
        DataSourceNode? sessionNode = null;
        DataSourceNode? stateMachinesNode = null;
        try
        {
            sceneNode = _saveContext.BuildSndScene(_sceneHost);
            sessionNode = _saveContext.SerializeSession();
            stateMachinesNode =
                _sessionScope.StateMachines.SerializeToNode(_saveContext.SndWorld.ConverterRegistry);

            return new LevelPayload
            {
                LevelId = LevelId,
                SndSceneNode = sceneNode,
                SessionNode = sessionNode,
                SessionStateMachinesNode = stateMachinesNode
            };
        }
        catch
        {
            // No LevelPayload reaches the caller on failure; release the nodes
            // built before the throwing step instead of leaking them.
            sceneNode?.Dispose();
            sessionNode?.Dispose();
            stateMachinesNode?.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Rolls the session back to a clean state after a failed load: every
    ///     cleanup step (state machines, entities, scene host, blackboard)
    ///     runs independently even when an earlier step throws, so a user hook
    ///     failure (e.g. <c>OnUnmounted</c>) cannot skip the remaining steps.
    ///     Step failures are logged and rethrown as an
    ///     <see cref="AggregateException" /> so the caller can surface them
    ///     without masking the original load failure.
    /// </summary>
    private void ResetAfterLoadFailure()
    {
        var failures = new List<Exception>();
        TryCleanupStep("state machines", () => _sessionScope.StateMachines.Clear(), failures);
        TryCleanupStep("entities", () => ReleaseAllEntitiesAndClear(false), failures);
        TryCleanupStep("scene host", () => _sceneHost.RemoveAllEntities(), failures);
        TryCleanupStep("state machines (post-teardown)", () => _sessionScope.StateMachines.Clear(), failures);
        TryCleanupStep("pending spawns", () => _pendingSpawns.Clear(), failures);
        TryCleanupStep("runtime services", () => _runtimeServices.Clear(), failures);
        TryCleanupStep("blackboard", () => _sessionScope.Blackboard.Clear(), failures);

        if (failures.Count > 0)
            throw new AggregateException(
                "Session cleanup after failed load did not fully complete; see inner exceptions.", failures);
    }

    private void TryCleanupStep(string step, Action action, List<Exception> failures)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.Log(LogLevel.Warning, _logTag,
                new LogMessageBuilder()
                    .AddContext("levelId", LevelId)
                    .AddContext("cleanupStep", step)
                    .Build($"Load-failure cleanup step failed: {ex.Message}"));
            failures.Add(ex);
        }
    }

    /// <summary>
    ///     Releases every entity in the session: fires quit hooks (when requested),
    ///     tears down observer bindings bidirectionally (so observers receive
    ///     <c>OnUnmounted</c> and stop listening to target data), then releases
    ///     strategies and engine resources. Each harvested pass works on a
    ///     snapshot (hooks may spawn new entities, and hosts expose a live
    ///     entity view); entities spawned inside a hook are harvested by the
    ///     next pass, and processed entities are removed from the host so the
    ///     loop converges. A pass cap guards against a quit hook that spawns
    ///     entities forever (business-code pathology): it fails loudly instead
    ///     of hanging disposal.
    ///     <para>
    ///     Hook failures (BeforeQuit, OnUnmounted) propagate fail-fast, but each
    ///     phase runs independently per entity: a throwing hook on one entity
    ///     must not skip the release of every other entity (strategy-pool
    ///     references and node handles would leak). The first hook failure is
    ///     rethrown after the release passes complete; further failures are
    ///     logged as warnings so they stay visible.
    ///     </para>
    /// </summary>
    private void ReleaseAllEntitiesAndClear(bool fireQuitHooks)
    {
        const int maxPasses = 4;
        Exception? firstHookFailure = null;
        var topology = (_sceneHost as IObserverTopologyHost)?.ObserverTopology;
        var pass = 0;
        while (true)
        {
            List<ISndEntity> entities = [.. _sceneHost.GetEntities()];
            if (entities.Count == 0)
                break;

            if (pass >= maxPasses)
            {
                // Run a hookless forced release over the remaining entities
                // before failing so strategy pool references and engine node
                // handles are never leaked when a pathological quit hook keeps
                // spawning entities across passes.
                ForceReleaseWithoutHooks(entities);
                throw new InvalidOperationException(
                    $"Entity teardown for session '{LevelId}' did not converge after {maxPasses} passes: " +
                    "a quit hook keeps spawning entities during disposal.");
            }

            // When quit hooks are requested, keep the quit phase active across
            // BeforeQuit and observer teardown: an OnUnmounted hook is quit-time
            // code and must not reach progress state-machine mutation through a
            // retained runtime view either. A load-failure rollback
            // (fireQuitHooks: false) has no quit phase and stays outside this
            // guard by design.
            var quitGuard = fireQuitHooks ? _sndContext as ISndHookPhaseGuard : null;
            quitGuard?.EnterBeforeQuitHookGuard();
            try
            {
                if (fireQuitHooks)
                    foreach (var entity in entities)
                        firstHookFailure = TryEntityStep(entity, firstHookFailure, "quit hook",
                            () => ((IEntityLifecycle)entity).FireBeforeQuitHooks());

                // Tear down outgoing bindings on every entity in this pass, and
                // also tear down incoming bindings from entities spawned mid-pass
                // (outside this snapshot) targeting entities in this pass so no
                // later-pass entity holds a subscription against a removed target.
                if (topology is not null)
                {
                    var passNames = new HashSet<string>(entities.Count, StringComparer.Ordinal);
                    foreach (var entity in entities)
                        passNames.Add(entity.Name);

                    Dictionary<string, ISndEntity>? externalByName = null;
                    foreach (var live in _sceneHost.GetEntities())
                    {
                        if (!passNames.Contains(live.Name))
                        {
                            externalByName ??= new Dictionary<string, ISndEntity>(StringComparer.Ordinal);
                            externalByName[live.Name] = live;
                        }
                    }

                    if (externalByName is not null)
                    {
                        foreach (var entity in entities)
                            foreach (var observerName in topology.GetObserverNamesTargeting(entity.Name))
                                if (externalByName.TryGetValue(observerName, out var observer))
                                    firstHookFailure = TryTeardownStep(observer.Name, firstHookFailure,
                                        "observer teardown (incoming)",
                                        () => topology.RemoveBindingsTargetingFor(observer, entity.Name));
                    }
                }

                foreach (var entity in entities)
                    firstHookFailure = TryEntityStep(entity, firstHookFailure, "observer teardown",
                        () => ((IEntityLifecycle)entity).TeardownObserverBindings());
            }
            finally
            {
                quitGuard?.ExitBeforeQuitHookGuard();
            }

            foreach (var entity in entities)
            {
                firstHookFailure = TryEntityStep(entity, firstHookFailure, "strategy release",
                    () => ((IEntityLifecycle)entity).ReleaseStrategiesOnly());
                firstHookFailure = TryEntityStep(entity, firstHookFailure, "entity teardown",
                    () => ((IEntityLifecycle)entity).TeardownOnly());
            }

            // Physical removal is a host operation independent of lifecycle
            // delegation: every harvested entity must leave the host for the
            // pass loop to converge. A removal failure propagates immediately
            // (a host that cannot remove entities cannot be cleaned).
            foreach (var entity in entities)
                _sceneHost.RemoveEntity(entity.Name);

            pass++;
        }

        if (firstHookFailure is not null)
            ExceptionDispatchInfo.Capture(firstHookFailure).Throw();
    }

    private void ForceReleaseWithoutHooks(List<ISndEntity> entities)
    {
        foreach (var entity in entities)
        {
            var releaseEx = TryEntityStep(entity, firstFailure: null, "forced strategy release",
                () => ((IEntityLifecycle)entity).ReleaseStrategiesOnly());
            if (releaseEx is not null)
                _logger.Log(LogLevel.Warning, _logTag,
                    new LogMessageBuilder()
                        .AddContext("entityName", entity.Name)
                        .AddContext("step", "forced strategy release")
                        .Build($"Entity teardown step failed during forced disposal: {releaseEx.Message}"));

            var teardownEx = TryEntityStep(entity, firstFailure: null, "forced entity teardown",
                () => ((IEntityLifecycle)entity).TeardownOnly());
            if (teardownEx is not null)
                _logger.Log(LogLevel.Warning, _logTag,
                    new LogMessageBuilder()
                        .AddContext("entityName", entity.Name)
                        .AddContext("step", "forced entity teardown")
                        .Build($"Entity teardown step failed during forced disposal: {teardownEx.Message}"));
        }

        foreach (var entity in entities)
        {
            var removeEx = TryTeardownStep(entity.Name, firstFailure: null, "forced entity removal",
                () => _sceneHost.RemoveEntity(entity.Name));
            if (removeEx is not null)
                _logger.Log(LogLevel.Warning, _logTag,
                    new LogMessageBuilder()
                        .AddContext("entityName", entity.Name)
                        .AddContext("step", "forced entity removal")
                        .Build($"Entity teardown step failed during forced disposal: {removeEx.Message}"));
        }
    }

    private Exception? TryEntityStep(ISndEntity entity, Exception? firstFailure, string step, Action action)
    {
        if (entity is not IEntityLifecycle)
            return firstFailure;

        return TryTeardownStep(entity.Name, firstFailure, step, action);
    }

    private Exception? TryTeardownStep(string entityName, Exception? firstFailure, string step, Action action)
    {
        try
        {
            action();
            return firstFailure;
        }
        catch (Exception ex)
        {
            if (firstFailure is null)
                return ex;
            _logger.Log(LogLevel.Warning, _logTag,
                new LogMessageBuilder()
                    .AddContext("entityName", entityName)
                    .AddContext("step", step)
                    .Build($"Entity teardown step failed during disposal: {ex.Message}"));
            return firstFailure;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <summary>
    ///     Narrow read-only scene projection bound to this session's lifetime
    ///     without exposing <see cref="ISessionRun" />, <see cref="IDisposable" />,
    ///     or mutable <see cref="ISndEntity" /> references.
    /// </summary>
    private sealed class SessionSceneReadAccess(SessionRun owner) : ISndSceneReadAccess
    {
        public IReadOnlySndEntity? FindByName(string name)
        {
            var entity = owner.FindByName(name);
            return entity is null ? null : Save.Meta.ReadOnlySceneAccess.Wrap(entity);
        }

        public IReadOnlyCollection<IReadOnlySndEntity> GetEntities()
        {
            var entities = owner.GetEntities();
            var wrapped = new List<IReadOnlySndEntity>(entities.Count);
            foreach (var entity in entities)
                wrapped.Add(Save.Meta.ReadOnlySceneAccess.Wrap(entity));
            return wrapped;
        }

        public IReadOnlyList<IReadOnlySndEntity> FindByData<T>(string dataKey, T expectedValue)
        {
            var matches = owner.FindByData(dataKey, expectedValue);
            var wrapped = new List<IReadOnlySndEntity>(matches.Count);
            foreach (var entity in matches)
                wrapped.Add(Save.Meta.ReadOnlySceneAccess.Wrap(entity));
            return wrapped;
        }

        public IReadOnlyList<IReadOnlySndEntity> FindByStrategy(string strategyIndex)
        {
            var matches = owner.FindByStrategy(strategyIndex);
            var wrapped = new List<IReadOnlySndEntity>(matches.Count);
            foreach (var entity in matches)
                wrapped.Add(Save.Meta.ReadOnlySceneAccess.Wrap(entity));
            return wrapped;
        }
    }
}
