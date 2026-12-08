using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime;
using Origo.Core.Runtime.Console.CommandHandlers;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Runtime.StateMachine;
using Origo.Core.Save;
using Origo.Core.Save.Meta;
using Origo.Core.Save.Storage;
using Origo.Core.Snd.Companions;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;

namespace Origo.Core.Snd;

/// <summary>
///     Host/UI SND runtime context: blackboard access, deferred actions,
///     template resolution, console I/O, state machines, file I/O, save/load
///     operations, and lifecycle orchestration. Strategy hooks receive the
///     capability-scoped <see cref="IStrategyContext" />,
///     <see cref="IBeforeSaveContext" />, or <see cref="IBeforeQuitContext" />
///     views instead of this full facade.
///     <para>
///         Owns the <see cref="SystemRun" /> for system-level state and
///         manages <see cref="ProgressRun" /> lifecycle transitions (create,
///         load, save, dispose). Exposes typed capability companions, each
///         implementing a dedicated <c>ISnd*</c> interface.
///     </para>
/// </summary>
internal sealed class SndContext : ISndContext, ISndHookContextSource
{
    internal readonly SystemRun _systemRun;
    internal readonly List<ISaveMetaContributor> _saveMetaContributors = [];
    private enum SndBootstrapPhase
    {
        Created,
        Bootstrapped,
        Completed,
    }

    private enum SndBlockingPhase
    {
        Workflow,
        BeforeSave,
        SwitchTeardown,
    }

    /// <summary>
    ///     Shutdown transition table: the first active phase in this order
    ///     rejects Shutdown with its message. Session processing is checked
    ///     after these blocking phases.
    /// </summary>
    private static readonly (SndBlockingPhase Phase, string Message)[] _shutdownBlockers =
    [
        (SndBlockingPhase.SwitchTeardown,
            "SndContext.Shutdown cannot run while a level switch is tearing down the foreground."),
        (SndBlockingPhase.BeforeSave,
            "SndContext.Shutdown cannot run while a BeforeSave hook is executing."),
        (SndBlockingPhase.Workflow,
            "SndContext.Shutdown cannot run while a lifecycle workflow (load/save/change-level) is in progress."),
    ];

    private readonly SndContextParameters _parameters;
    private readonly SndShutdownState _shutdownState = new();
    private readonly Lock _persistenceGate = new();
    internal int _pendingPersistenceRequests;
    internal ProgressRun? _progressRun;
    private readonly List<SndBlockingPhase> _blockingPhases = [];
    private SndBootstrapPhase _bootstrapPhase;

    /// <summary>
    ///     Constructs the SND context and initializes all companion objects,
    ///     the system runtime, and storage services.
    /// </summary>
    /// <param name="parameters">
    ///     Configuration parameters including runtime, data source I/O,
    ///     file metadata access, path resolver, save paths, storage services,
    ///     and optional bootstrap hooks.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown if <paramref name="parameters" /> is null.
    /// </exception>
    public SndContext(SndContextParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Runtime = parameters.Runtime;
        DataSourceIo = parameters.DataSourceIo;
        MetaAccess = parameters.MetaAccess;
        PathResolver = parameters.PathResolver;
        SaveRootPath = parameters.SaveRootPath;
        InitialSaveRootPath = parameters.InitialSaveRootPath;
        EntryConfigPath = parameters.EntryConfigPath;
        SavePathLayout.ValidateLevelId(
            parameters.InitialLevelId, nameof(parameters.InitialLevelId));

        SavePathPolicy = parameters.SavePathPolicy ?? new DefaultSavePathPolicy();
        StorageService =
            parameters.StorageService ?? new DefaultSaveStorageService(MetaAccess, DataSourceIo, PathResolver, SaveRootPath, SavePathPolicy);
        InitialStorageService =
            parameters.InitialStorageService ??
            new DefaultSaveStorageService(MetaAccess, DataSourceIo, PathResolver, InitialSaveRootPath, SavePathPolicy);

        var systemParams = new SystemParameters(
            Runtime.Logger, MetaAccess, PathResolver, SaveRootPath, StorageService, SavePathPolicy,
            Runtime.GetAdapterSceneHost());
        var systemRuntime = new SystemRuntime(Runtime, systemParams);
        _systemRun = new SystemRun(systemRuntime);
        _parameters = parameters;

        Runtime.SetSessionManagerProvider(() => _progressRun?.SessionManagerFrameDriver ?? EmptySessionManager.Instance);

        FileAccess = new SndContextFileAccess(DataSourceIo, MetaAccess, Runtime.SndWorld.ConverterRegistry);
        ArchiveFileAccess = new SndContextArchiveFileAccess(
            DataSourceIo, MetaAccess, Runtime.SndWorld.ConverterRegistry,
            PathResolver, SaveRootPath, SavePathPolicy);

        Blackboard = new SndContextBlackboardAccess(this);
        Deferred = new SndContextDeferredActions(this);
        Template = new SndContextTemplateAccess(this);
        ConsoleAccess = new SndContextConsoleAccess(this);
        StateMachines = new SndContextStateMachineAccess(this);
        Save = new SndContextSaveOperations(this);
        Lifecycle = new SndContextLifecycleOperations(this);
        StateMachineContext = new SndContextStateMachineContext(this);

        RegisterPersistenceCommandHandlers();
    }

    private void RegisterPersistenceCommandHandlers()
    {
        if (Runtime.Console is null)
            return;

        Runtime.Console.RegisterHandler(new ListSavesCommandHandler(Save));
        Runtime.Console.RegisterHandler(new SaveGameCommandHandler(Save));
        Runtime.Console.RegisterHandler(new LoadGameCommandHandler(Save));
        Runtime.Console.RegisterHandler(new DeleteSaveCommandHandler(Save));
        Runtime.Console.RegisterHandler(new SwitchLevelCommandHandler(Save));
    }

    /// <summary>
    ///     Bootstrap the SND subsystem: register custom converters, auto-discover
    ///     strategies, load scene alias and template mappings, then invoke the
    ///     main menu entry workflow.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when Bootstrap is called more than once, or when the adapter
    ///     scene host is not fully wired (its observer topology context is not
    ///     bound) before the entry workflow is enqueued. The single-use guard
    ///     is committed before bootstrap work starts, so a failed first attempt
    ///     also prevents a retry on the same context instance.
    /// </exception>
    public void Bootstrap()
    {
        ThrowIfShutdown();
        if (_bootstrapPhase != SndBootstrapPhase.Created)
            throw new InvalidOperationException(
                "SndContext.Bootstrap has already been executed. Bootstrap must be called exactly once.");

        _bootstrapPhase = SndBootstrapPhase.Bootstrapped;
        EnsureSceneHostReady();

        _parameters.ConfigureConverters?.Invoke(Runtime.SndWorld.ConverterRegistry);

        if (_parameters.AutoDiscoverStrategies)
            OrigoAutoInitializer.DiscoverAndRegisterStrategies(
                Runtime.SndWorld, Runtime.Logger, _parameters.DiscoverySkipPrefixes);

        Runtime.SndWorld.StrategyPool.SealRegistration();

        if (_parameters.SceneAliasMapPath is not null)
            Runtime.SndWorld.LoadSceneAliases(_parameters.SceneAliasMapPath, Runtime.Logger);

        if (_parameters.SndTemplateMapPath is not null)
            Runtime.SndWorld.LoadTemplates(_parameters.SndTemplateMapPath, Runtime.Logger);

        Lifecycle.RequestLoadMainMenuEntrySave();
    }

    /// <inheritdoc />
    public void Shutdown()
    {
        if (_shutdownState.IsTerminal)
            return;

        // A nested Shutdown from a quit hook runs while the outer call still
        // owns ProgressRun disposal. It must not commit the terminal flag or
        // clear the progress reference: the outer call continues and, on a
        // cleanup failure, keeps the retry record.
        if (_shutdownState.IsAttemptInProgress)
        {
            // A quit hook may request shutdown while RunWorkflow or an outer
            // Shutdown owns progress teardown. Do not commit terminal state
            // from here; the outer owner decides after its cleanup attempt.
            _shutdownState.RequestNestedShutdown();
            return;
        }

        // The blocking-phase table owns the rejection precedence. A level
        // switch teardown outranks a nested BeforeSave, which outranks the
        // workflow body; session processing is checked after the workflow.
        if (FirstBlockingPhase() is { } blockingPhase)
            throw new InvalidOperationException(ShutdownBlockerMessage(blockingPhase));

        if (_progressRun is { IsSessionOperationInProgress: true })
            throw new InvalidOperationException(
                "SndContext.Shutdown cannot run while session entities are being " +
                "processed, spawned, killed, or torn down.");

        _shutdownState.BeginAttempt();
        try
        {
            // Cancel every queued persistence/business request first: they were
            // scheduled against the runtime being torn down and must not run on a
            // later frame (nor keep IsPersistenceIdle false). Cancel runs each
            // action's discard callback, so tracked request accounting is
            // released. The console state reset keeps its position as the next
            // teardown step.
            Exception? deferredCancelFailure = null;
            CancelPendingDeferredRequests(ref deferredCancelFailure);

            if (_progressRun is null && _shutdownState.IsCleanupPending)
            {
                // A previous attempt ran the quit hooks and released the progress
                // run but failed on a cleanup dependency (typically the current/
                // delete). Retry only the idempotent cleanup steps; never replay
                // hooks or session teardown.
                Exception? retryFailure = deferredCancelFailure;
                try
                {
                    Runtime.ResetConsoleState();
                }
                catch (Exception ex)
                {
                    retryFailure ??= ex;
                }

                if (_shutdownState.RetryCurrentDelete)
                {
                    try
                    {
                        StorageService.DeleteCurrentDirectory();
                    }
                    catch (Exception ex)
                    {
                        retryFailure ??= ex;
                    }
                }

                // A retried console reset (or a consumer input source's Clear
                // implementation) can enqueue fresh deferred work; cancel it
                // before committing the terminal flag. The gate makes the
                // final cancel and the terminal commit atomic with respect to
                // EnqueueTrackedSystemDeferred: a request that passed its
                // pre-check on another thread either lands before the cancel
                // (and is discarded) or sees the terminal state and fails.
                lock (_persistenceGate)
                {
                    CancelPendingDeferredRequests(ref retryFailure);

                    if (retryFailure is not null)
                    {
                        _shutdownState.ClearNestedRequest();
                        ExceptionDispatchInfo.Capture(retryFailure).Throw();
                    }

                    _shutdownState.CommitTerminalState();
                }

                return;
            }

            // Both teardown steps are attempted even if the first fails. The
            // terminal flag is committed only after the whole attempt succeeds,
            // so a throwing consumer console source cannot make Shutdown a
            // permanent no-op with the progress run/current directory still live.
            Exception? firstFailure = deferredCancelFailure;
            var hadProgressRun = _progressRun is not null;
            try
            {
                Runtime.ResetConsoleState();
            }
            catch (Exception ex)
            {
                firstFailure ??= ex;
            }

            try
            {
                // ProgressRun.Dispose runs the session/progress quit hooks and
                // deletes current/. A host that never started a progress run has
                // nothing to clean and no file-system access requirement here.
                ShutdownCurrentProgressAndScene();
            }
            catch (Exception ex)
            {
                firstFailure ??= ex;
            }
            finally
            {
                _progressRun = null;
            }

            // Quit hooks run during progress teardown and may enqueue new
            // deferred work (persistence requests are only rejected once the
            // terminal flag is committed). Drop that work too, so no queued
            // action can run on a frame after shutdown. The gate makes this
            // final cancel and the terminal commit atomic with respect to
            // EnqueueTrackedSystemDeferred, so a request cannot slip in after
            // the queue is cleared and before shutdown becomes terminal.
            lock (_persistenceGate)
            {
                CancelPendingDeferredRequests(ref firstFailure);
                ApplyShutdownTeardownOutcome(firstFailure, hadProgressRun);
            }

            if (firstFailure is not null)
            {
                // The nested request belonged to this failed attempt; keep the
                // retryable cleanup but do not let a later workflow consume it.
                ExceptionDispatchInfo.Capture(firstFailure).Throw();
            }
        }
        finally
        {
            _shutdownState.EndAttempt();
        }
    }

    /// <summary>
    ///     Fails early when the adapter scene host is not ready for entity
    ///     creation. The main-menu entry workflow is enqueued as a deferred
    ///     operation, so without this check a misordered startup would surface
    ///     as a confusing failure at flush time instead of at Bootstrap time.
    /// </summary>
    private void EnsureSceneHostReady()
    {
        if (Runtime.GetAdapterSceneHost() is IObserverTopologyHost host
            && !host.ObserverTopology.IsContextBound)
            throw new InvalidOperationException(
                "The adapter scene host's observer topology is not bound to a context. " +
                "Bind the context to the scene host before calling SndContext.Bootstrap.");
    }

    // ── Infrastructure (internal) ──

    internal OrigoRuntime Runtime { get; }
    internal IDataSourceIoGateway DataSourceIo { get; }
    internal IFileMetaAccess MetaAccess { get; }
    internal IPathResolver PathResolver { get; }
    /// <summary>Root directory for runtime saves.</summary>
    internal string SaveRootPath { get; }

    /// <summary>Root directory for the initial (res://) saves.</summary>
    internal string InitialSaveRootPath { get; }

    /// <summary>Path to the entry config file (<c>entry.json</c>).</summary>
    internal string EntryConfigPath { get; }
    internal ISaveStorageService StorageService { get; }
    internal ISaveStorageService InitialStorageService { get; }
    internal ISavePathPolicy SavePathPolicy { get; }

    // ── Capability companions (some public via the contracts, some internal; each delegates to a companion object) ──

    /// <summary>System and progress-level blackboard access.</summary>
    internal ISndBlackboardAccess Blackboard { get; }
    /// <summary>Deferred action scheduling (business queue, frame flush, persistence tracking).</summary>
    internal ISndDeferredActions Deferred { get; }

    private SndContextRuntime? _runtimeFacet;
    private SndContextState? _stateFacet;
    private SndContextPersistence? _persistenceFacet;
    private SndContextContent? _contentFacet;

    /// <inheritdoc />
    ISndContextRuntime ISndContext.Runtime => _runtimeFacet ??= new SndContextRuntime(this);

    /// <inheritdoc />
    ISndContextState ISndContext.State => _stateFacet ??= new SndContextState(this);

    /// <inheritdoc />
    ISndContextPersistence ISndContext.Persistence => _persistenceFacet ??= new SndContextPersistence(this);

    /// <inheritdoc />
    ISndContextContent ISndContext.Content => _contentFacet ??= new SndContextContent(this);
    private SndHookContexts? _hookContexts;

    /// <summary>Entity-facing capability views; each hook phase receives only its view.</summary>
    internal SndHookContexts HookContexts => _hookContexts ??= new SndHookContexts(
        new SndStrategyContext(this),
        new SndBeforeSaveContext(this),
        new SndBeforeQuitContext(this));

    /// <inheritdoc />
    SndHookContexts ISndHookContextSource.HookContexts => HookContexts;
    /// <summary>Template cloning and metadata resolution.</summary>
    internal ISndTemplateAccess Template { get; }
    /// <summary>Console command submission and output subscription.</summary>
    internal ISndConsoleAccess ConsoleAccess { get; }
    /// <summary>Progress-level state machine container access.</summary>
    internal ISndStateMachineAccess StateMachines { get; }
    /// <summary>Save game operations (list, load, save, auto-save, continue target).</summary>
    internal ISndSaveOperations Save { get; }
    /// <summary>Lifecycle entry points (continue, initial save, main menu).</summary>
    internal ISndLifecycleOperations Lifecycle { get; }
    /// <summary>File access for reading/writing DataSourceNode trees and typed objects.</summary>
    internal ISndFileAccess FileAccess { get; }
    /// <summary>Save-archive-scoped file access with path traversal protection.</summary>
    internal ISndArchiveFileAccess ArchiveFileAccess { get; }
    /// <summary>State machine context that composes system, progress, and session blackboards.</summary>
    internal IStateMachineContext StateMachineContext { get; }

    /// <summary>
    ///     Returns the active <see cref="ProgressRun" />, throwing if none is active.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when no ProgressRun is active (call
    ///     <see cref="ISndLifecycleOperations.RequestLoadMainMenuEntrySave" /> first).
    /// </exception>
    internal ProgressRun EnsureProgressRun()
    {
        ThrowIfShutdown();
        return _progressRun ?? throw new InvalidOperationException(
            "No active ProgressRun. Call RequestLoadMainMenuEntrySave first.");
    }

    /// <summary>Swap the active ProgressRun (used during lifecycle transitions).</summary>
    internal void SetProgressRun(ProgressRun? progressRun)
    {
        if (progressRun is not null)
            ThrowIfShutdown();
        _progressRun = progressRun;
    }

    /// <summary>True while a lifecycle workflow (load/save/change-level) is executing.</summary>
    internal bool IsWorkflowInProgress => HasBlockingPhase(SndBlockingPhase.Workflow);

    /// <summary>True after the bootstrap entry-load workflow has mounted successfully.</summary>
    internal bool IsBootstrapCompleted => _bootstrapPhase == SndBootstrapPhase.Completed;

    /// <summary>
    ///     Enter a lifecycle workflow guard. Ensures only one workflow
    ///     (load/save/change-level) executes at a time.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown if a workflow is already in progress.
    /// </exception>
    internal void BeginWorkflow()
    {
        if (HasBlockingPhase(SndBlockingPhase.Workflow))
            throw new InvalidOperationException(
                "A lifecycle workflow (load/save/change-level) is already in progress. " +
                "Concurrent workflow operations are not supported.");
        PushBlockingPhase(SndBlockingPhase.Workflow);
    }

    /// <summary>Exit the lifecycle workflow guard.</summary>
    internal void EndWorkflow() => PopBlockingPhase(SndBlockingPhase.Workflow);

    /// <summary>True while a BeforeSave hook is executing.</summary>
    internal bool IsBeforeSaveHookActive => HasBlockingPhase(SndBlockingPhase.BeforeSave);

    /// <summary>
    ///     True while BeforeSave hooks are executing. Session-set mutation
    ///     (create/destroy session) is forbidden during that window because
    ///     SaveCoordinator already snapshotted the topology and session list
    ///     that will be serialized.
    /// </summary>
    internal bool IsSessionSetMutationForbidden => IsBeforeSaveHookActive;

    internal void EnterBeforeSaveSessionMutationGuard() => PushBlockingPhase(SndBlockingPhase.BeforeSave);

    internal void ExitBeforeSaveSessionMutationGuard() => PopBlockingPhase(SndBlockingPhase.BeforeSave);

    private bool HasBlockingPhase(SndBlockingPhase phase) => _blockingPhases.Contains(phase);

    private void PushBlockingPhase(SndBlockingPhase phase) => _blockingPhases.Add(phase);

    private void PopBlockingPhase(SndBlockingPhase phase)
    {
        if (_blockingPhases.Count == 0 || _blockingPhases[^1] != phase)
            throw new InvalidOperationException(
                $"Lifecycle phase '{phase}' is not the active blocking phase.");
        _blockingPhases.RemoveAt(_blockingPhases.Count - 1);
    }

    private SndBlockingPhase? FirstBlockingPhase()
    {
        foreach (var (phase, _) in _shutdownBlockers)
            if (HasBlockingPhase(phase))
                return phase;
        return null;
    }

    private static string ShutdownBlockerMessage(SndBlockingPhase phase)
    {
        foreach (var (candidate, message) in _shutdownBlockers)
            if (candidate == phase)
                return message;
        throw new InvalidOperationException($"No shutdown blocker message for '{phase}'.");
    }

    private void CancelPendingDeferredRequests(ref Exception? failure)
    {
        try
        {
            Runtime.CancelPendingDeferredRequests();
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
    }

    private void ApplyShutdownTeardownOutcome(Exception? failure, bool retryCurrentDelete)
    {
        if (failure is null)
            _shutdownState.CommitTerminalState();
        else
            _shutdownState.ScheduleCleanupRetry(retryCurrentDelete);
    }

    /// <summary>
    ///     Dispose the current ProgressRun and clear the reference.
    ///     Called at the start of every lifecycle workflow.
    /// </summary>
    internal void ShutdownCurrentProgressAndScene()
    {
        try
        {
            _progressRun?.Dispose();
        }
        finally
        {
            // The reference is cleared even when Dispose throws: a failed
            // workflow must not leave a disposed ProgressRun reachable as the
            // "active" one for the next save/load request.
            _progressRun = null;

            // Strategy-pool diagnostics are part of workflow teardown, not a
            // test-only helper: a workflow that leaks strategy references must
            // leave an observable warning even when it runs in production.
            Runtime.SndWorld.StrategyPool.LogPoolLeaks();
        }
    }

    /// <summary>
    ///     Enqueue a system deferred action with a tracked persistence request
    ///     counter. The counter is incremented before execution and decremented
    ///     after (on both success and failure paths).
    /// </summary>
    internal void EnqueueTrackedSystemDeferred(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        // Keep the terminal check, the pending counter, and the queue insert
        // in one critical section with Shutdown's final cancel/commit. A
        // caller that passed ThrowIfShutdown before shutdown started must not
        // be able to enqueue after the queue was cleared and leave a pending
        // request on a terminal context.
        lock (_persistenceGate)
        {
            ThrowIfShutdown();
            Interlocked.Increment(ref _pendingPersistenceRequests);
            Runtime.EnqueueSystemDeferred(() =>
            {
                try
                {
                    action();
                }
                finally
                {
                    Interlocked.Decrement(ref _pendingPersistenceRequests);
                }
            }, onDiscard: () => Interlocked.Decrement(ref _pendingPersistenceRequests));
        }
    }

    /// <summary>
    ///     Load a save game from a snapshot or continue an existing save.
    ///     Reads the session topology to determine the foreground level,
    ///     restores the payload into the current directory, creates a
    ///     ProgressRun, and marks the active save slot.
    /// </summary>
    /// <returns>The recovered <see cref="ProgressRun" />.</returns>
    internal ProgressRun LoadOrContinueStrict(string saveId)
    {
        return RunWorkflow(() =>
        {
            using var progressNode = StorageService.ReadProgressNodeFromSnapshot(saveId) ?? throw new InvalidOperationException($"Missing required progress.json in save '{saveId}'.");
            var progressDict = Runtime.SndWorld.ReadTypedDataMap(progressNode);

            if (!progressDict.TryGetValue(WellKnownKeys.SessionTopology, out var topologyData)
                || !topologyData.TryGetString(out var rawTopology)
                || string.IsNullOrWhiteSpace(rawTopology))
                throw new InvalidOperationException(
                    $"Cannot determine foreground level from '{WellKnownKeys.SessionTopology}' in progress for save '{saveId}'.");

            var activeLevelId = SessionTopologyCodec.ExtractForegroundLevelId(rawTopology);

            var payload = StorageService.ReadSavePayloadFromSnapshot(saveId, activeLevelId);
            try
            {
                StorageService.DeleteCurrentDirectory();
                StorageService.WriteSavePayloadToCurrent(payload);
                StorageService.RestoreExtraFilesFromSnapshot(saveId);

                var progressRun = CreateProgressRun(saveId);
                SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () => progressRun.LoadFromPayload(payload));
                _systemRun.SetActiveSaveSlot(saveId);
                return progressRun;
            }
            finally
            {
                SavePayloadDisposal.Dispose(payload);
            }
        });
    }

    /// <summary>
    ///     Execute the initial-save workflow: load the initial level payload
    ///     from initial storage, create a ProgressRun, and clear the
    ///     active save slot.
    /// </summary>
    internal void ExecuteLoadInitialSaveNow()
    {
        RunWorkflow(() =>
        {
            var payload = InitialStorageService.ReadSavePayloadFromSnapshot(
                SndDefaults.InitialSaveId,
                _parameters.InitialLevelId);
            try
            {
                payload.SaveId = SndDefaults.InitialSaveId;

                StorageService.DeleteCurrentDirectory();
                StorageService.WriteSavePayloadToCurrent(payload);
                StorageService.RestoreExtraFilesFromSnapshot(
                    InitialStorageService, SndDefaults.InitialSaveId);

                var progressRun = CreateProgressRun(SndDefaults.InitialSaveId, isSyntheticSave: true);
                SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () => progressRun.LoadFromPayload(payload));
                _systemRun.SystemBlackboard.SetValue(WellKnownKeys.ActiveSaveId, string.Empty);
            }
            finally
            {
                SavePayloadDisposal.Dispose(payload);
            }
        });
    }

    /// <summary>
    ///     Execute the main-menu entry workflow: load the entry config JSON
    ///     (levels structure: <c>{ "levels": { "&lt;id&gt;": { "snd_scene":
    ///     "..." } }, "main_menu_level": "&lt;id&gt;" }</c>), resolve the
    ///     main-menu level's snd_scene file, and auto-initialize entities
    ///     from it into a fresh foreground session at the main menu level.
    /// </summary>
    internal void ExecuteLoadMainMenuEntrySaveNow()
    {
        RunWorkflow(() =>
        {
            StorageService.DeleteCurrentDirectory();

            var progressRun = CreateProgressRun(SndDefaults.InitialSaveId, isSyntheticSave: true);
            SetProgressRun(progressRun);
            MountNewProgressRun(progressRun, () =>
            {
                var sndScenePath = ResolveMainMenuSndScenePath(out var mainMenuLevelId);
                progressRun.LoadAndMountForeground(mainMenuLevelId);
                OrigoAutoInitializer.LoadAndSpawnFromFile(
                    sndScenePath,
                    Runtime.SndWorld,
                    progressRun.SessionManager.ForegroundSession!,
                    DataSourceIo,
                    Runtime.Logger);
            });

            if (_bootstrapPhase != SndBootstrapPhase.Created)
                _bootstrapPhase = SndBootstrapPhase.Completed;
        });
    }

    /// <summary>
    ///     Mounts a freshly created progress run and, on failure, disposes it
    ///     and clears the context reference so no half-initialized progress
    ///     state remains reachable: reads of the progress blackboard and state
    ///     machines fail fast with "no active progress run" instead of exposing
    ///     partially deserialized data. Cleanup failures are logged and never
    ///     mask the original load exception.
    /// </summary>
    private void MountNewProgressRun(ProgressRun progressRun, Action mount)
    {
        ArgumentNullException.ThrowIfNull(progressRun);
        ArgumentNullException.ThrowIfNull(mount);

        try
        {
            mount();
        }
        catch
        {
            try
            {
                progressRun.Dispose();
            }
            catch (Exception disposeEx)
            {
                Runtime.Logger.Log(LogLevel.Warning, nameof(SndContext),
                    new LogMessageBuilder()
                        .AddContext("saveId", progressRun.SaveId)
                        .Build($"Progress run cleanup after failed mount failed: {disposeEx.Message}"));
            }
            finally
            {
                SetProgressRun(null);
            }

            throw;
        }
    }

    /// <summary>
    ///     Resolves the main-menu level's snd_scene file path from the
    ///     entry config. The config must use the levels structure; a bare
    ///     entity array is rejected with a clear error.
    /// </summary>
    private string ResolveMainMenuSndScenePath(out string mainMenuLevelId)
    {
        using var entry = DataSourceIo.ReadTree(EntryConfigPath);
        if (entry.Kind != DataSourceNodeKind.Map)
            throw new InvalidOperationException(
                $"Entry config '{EntryConfigPath}' must be a levels map " +
                $"({{ \"levels\": {{ \"<id>\": {{ \"snd_scene\": \"...\" }} }}, \"main_menu_level\": \"<id>\" }}), " +
                $"but found {entry.Kind}.");

        if (!entry.ContainsKey("main_menu_level"))
            throw new InvalidOperationException(
                $"Entry config '{EntryConfigPath}' is missing the 'main_menu_level' key.");

        mainMenuLevelId = entry["main_menu_level"].AsString();
        if (string.IsNullOrWhiteSpace(mainMenuLevelId))
            throw new InvalidOperationException(
                $"Entry config '{EntryConfigPath}' has an empty 'main_menu_level'.");

        if (!entry.ContainsKey("levels") || !entry["levels"].ContainsKey(mainMenuLevelId))
            throw new InvalidOperationException(
                $"Entry config '{EntryConfigPath}' does not define level '{mainMenuLevelId}' under 'levels'.");

        var sndScenePath = entry["levels"][mainMenuLevelId]["snd_scene"].AsString();
        if (string.IsNullOrWhiteSpace(sndScenePath))
            throw new InvalidOperationException(
                $"Entry config '{EntryConfigPath}' level '{mainMenuLevelId}' has an empty 'snd_scene' path.");

        return sndScenePath;
    }

    private ProgressRun CreateProgressRun(string saveId, bool isSyntheticSave = false)
    {
        return new ProgressRun(
            _systemRun.Runtime,
            new ProgressParameters(saveId),
            StateMachineContext,
            this,
            isSyntheticSave);
    }

    private void RunWorkflow(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        RunWorkflow(() =>
        {
            body();
            return 0;
        });
    }

    private T RunWorkflow<T>(Func<T> body)
    {
        ThrowIfShutdown();
        if (_shutdownState.IsCleanupPending)
            throw new InvalidOperationException(
                "SndContext cannot start a lifecycle workflow while a previous " +
                "shutdown cleanup is pending. Retry Shutdown to finish it.");
        Runtime.SndWorld.StrategyPool.SealRegistration();
        BeginWorkflow();
        try
        {
            Runtime.ResetConsoleState();

            Exception? progressTeardownFailure = null;
            _shutdownState.BeginAttempt();
            try
            {
                ShutdownCurrentProgressAndScene();
            }
            catch (Exception ex)
            {
                progressTeardownFailure = ex;
            }
            finally
            {
                _shutdownState.EndAttempt();
            }

            if (_shutdownState.ConsumeNestedRequest())
            {
                // A quit hook that requested shutdown may also have queued
                // deferred work before the terminal flag exists. Cancel it
                // before committing shutdown, otherwise it would run on a later
                // frame against the terminal context and keep the persistence
                // counter non-zero. Cancellation failures join the teardown
                // failure and keep the cleanup retryable. The gate makes this
                // final cancel and the terminal commit atomic with respect to
                // EnqueueTrackedSystemDeferred, matching Shutdown's own paths.
                lock (_persistenceGate)
                {
                    CancelPendingDeferredRequests(ref progressTeardownFailure);

                    // Success commits terminal state; failure keeps the
                    // cleanup retry record because the progress run is gone.
                    ApplyShutdownTeardownOutcome(progressTeardownFailure, retryCurrentDelete: true);
                }
            }

            if (progressTeardownFailure is not null)
                ExceptionDispatchInfo.Capture(progressTeardownFailure).Throw();

            ThrowIfShutdown();

            var result = body();
            ThrowIfShutdown();
            return result;
        }
        finally
        {
            EndWorkflow();
        }
    }

    internal void BeginSwitchTeardown() => PushBlockingPhase(SndBlockingPhase.SwitchTeardown);

    internal void EndSwitchTeardown() => PopBlockingPhase(SndBlockingPhase.SwitchTeardown);

    internal void ThrowIfShutdown()
    {
        if (_shutdownState.IsTerminal)
            throw new InvalidOperationException(
                "SndContext has been shut down; bootstrap and persistence mutations (save, load, delete, continue, level-switch) are no longer accepted.");
    }

    /// <summary>
    ///     Runtime facet over <see cref="SndContext" />'s deferred and console
    ///     companions; exposed through <see cref="ISndContext.Runtime" />.
    /// </summary>
    private sealed class SndContextRuntime(SndContext owner) : ISndContextRuntime
    {
        public ISndDeferredActions Deferred => owner.Deferred;

        public ISndConsoleAccess ConsoleAccess => owner.ConsoleAccess;
    }

    /// <summary>
    ///     State facet over <see cref="SndContext" />'s blackboard and state-machine
    ///     companions; exposed through <see cref="ISndContext.State" />.
    /// </summary>
    private sealed class SndContextState(SndContext owner) : ISndContextState
    {
        public ISndBlackboardAccess Blackboard => owner.Blackboard;

        public ISndStateMachineAccess StateMachines => owner.StateMachines;

        public IStateMachineContext StateMachineContext => owner.StateMachineContext;
    }

    /// <summary>
    ///     Persistence facet over <see cref="SndContext" />'s save, lifecycle,
    ///     archive-file, and save-path members; exposed through
    ///     <see cref="ISndContext.Persistence" />.
    /// </summary>
    private sealed class SndContextPersistence(SndContext owner) : ISndContextPersistence
    {
        public ISndSaveOperations Save => owner.Save;

        public ISndLifecycleOperations Lifecycle => owner.Lifecycle;

        public ISndArchiveFileAccess ArchiveFileAccess => owner.ArchiveFileAccess;

        public string SaveRootPath => owner.SaveRootPath;

        public string InitialSaveRootPath => owner.InitialSaveRootPath;
    }

    /// <summary>
    ///     Content facet over <see cref="SndContext" />'s template, file-access,
    ///     and entry-path members; exposed through <see cref="ISndContext.Content" />.
    /// </summary>
    private sealed class SndContextContent(SndContext owner) : ISndContextContent
    {
        public ISndTemplateAccess Template => owner.Template;

        public ISndFileAccess FileAccess => owner.FileAccess;

        public string EntryConfigPath => owner.EntryConfigPath;
    }

    /// <summary>Runtime hook view: game state, deferred work, progress state machines, reads, and a save request.</summary>
    private sealed class SndStrategyContext(SndContext owner) : IStrategyContext
    {
        private SndArchiveReadAccess? _archive;
        private SndContentReadContext? _content;

        public IBlackboard SystemBlackboard => owner.Blackboard.SystemBlackboard;

        public IBlackboard? ProgressBlackboard => owner.Blackboard.ProgressBlackboard;

        public void EnqueueBusinessDeferred(Action action) => owner.Deferred.EnqueueBusinessDeferred(action);

        public int GetPendingPersistenceRequestCount() => owner.Deferred.GetPendingPersistenceRequestCount();

        public bool IsPersistenceIdle => owner.Deferred.IsPersistenceIdle;

        public IStateMachineContainer? ProgressStateMachines => owner.StateMachines.GetProgressStateMachines();

        public IStrategyArchiveReadAccess ArchiveFiles =>
            _archive ??= new SndArchiveReadAccess(owner.ArchiveFileAccess);

        public IStrategyContentReadAccess Content =>
            _content ??= new SndContentReadContext(owner.FileAccess, owner.Template);

        public void RequestSaveGame(string newSaveId) => owner.Save.RequestSaveGame(newSaveId);

        public string RequestSaveGameAuto(string? newSaveId = null) =>
            owner.Save.RequestSaveGameAuto(newSaveId);
    }

    /// <summary>
    ///     BeforeSave hook view: the save workflow owns the write; extra files
    ///     are writable only while the hook is executing.
    /// </summary>
    private sealed class SndBeforeSaveContext(SndContext owner) : IBeforeSaveContext
    {
        private SndBeforeSaveArchiveAccess? _archive;
        private SndContentReadContext? _content;

        public IBlackboard SystemBlackboard => owner.Blackboard.SystemBlackboard;

        public IBlackboard? ProgressBlackboard => owner.Blackboard.ProgressBlackboard;

        public void EnqueueBusinessDeferred(Action action) => owner.Deferred.EnqueueBusinessDeferred(action);

        public int GetPendingPersistenceRequestCount() => owner.Deferred.GetPendingPersistenceRequestCount();

        public bool IsPersistenceIdle => owner.Deferred.IsPersistenceIdle;

        public ISndArchiveFileAccess ArchiveFiles =>
            _archive ??= new SndBeforeSaveArchiveAccess(owner.ArchiveFileAccess, owner);

        public IStrategyContentReadAccess Content =>
            _content ??= new SndContentReadContext(owner.FileAccess, owner.Template);
    }

    /// <summary>BeforeQuit hook view: teardown is read-only for save files and cannot request a save.</summary>
    private sealed class SndBeforeQuitContext(SndContext owner) : IBeforeQuitContext
    {
        private SndArchiveReadAccess? _archive;
        private SndContentReadContext? _content;

        public IBlackboard SystemBlackboard => owner.Blackboard.SystemBlackboard;

        public IBlackboard? ProgressBlackboard => owner.Blackboard.ProgressBlackboard;

        public void EnqueueBusinessDeferred(Action action) => owner.Deferred.EnqueueBusinessDeferred(action);

        public int GetPendingPersistenceRequestCount() => owner.Deferred.GetPendingPersistenceRequestCount();

        public bool IsPersistenceIdle => owner.Deferred.IsPersistenceIdle;

        public IStrategyArchiveReadAccess ArchiveFiles =>
            _archive ??= new SndArchiveReadAccess(owner.ArchiveFileAccess);

        public IStrategyContentReadAccess Content =>
            _content ??= new SndContentReadContext(owner.FileAccess, owner.Template);
    }

    private sealed class SndArchiveReadAccess(ISndArchiveFileAccess archive) : IStrategyArchiveReadAccess
    {
        public DataSourceNode ReadFile(string relativePath) => archive.ReadFile(relativePath);

        public bool FileExists(string relativePath) => archive.FileExists(relativePath);

        public T ReadObject<T>(string relativePath) => archive.ReadObject<T>(relativePath);
    }

    private sealed class SndContentReadContext(ISndFileAccess files, ISndTemplateAccess templates)
        : IStrategyContentReadAccess
    {
        public DataSourceNode ReadFile(string path) => files.ReadFile(path);

        public bool FileExists(string path) => files.FileExists(path);

        public T ReadObject<T>(string path) => files.ReadObject<T>(path);

        public SndMetaData CloneTemplate(string templateKey, string? overrideName = null) =>
            templates.CloneTemplate(templateKey, overrideName);

        public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
            templates.ResolveMetaListFromJsonArray(root);

        public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
            templates.LoadMetaListFromFile(filePath);
    }
}
