using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Linq;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Logging;
using Origo.Core.Runtime.StateMachine;
using Origo.Core.Save;
using Origo.Core.Save.Meta;
using Origo.Core.Snd;
using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Runtime.Lifecycle;

/// <summary>
///     Progress-level runtime implementation.
///     Receives <see cref="SystemRuntime" /> and <see cref="ProgressParameters" /> at construction,
///     internally builds <see cref="ProgressRuntime" /> based on SystemRuntime as the sole runtime container
///     for this layer.
///     <para>
///         SessionManager serves as an independent runtime construction layer, created and held by
///         ProgressRun. All session operations are delegated to <see cref="SessionManager" />.
///     </para>
/// </summary>
internal sealed partial class ProgressRun : IDisposable
{
    private readonly ProgressRuntime _progressRuntime;
    private readonly SaveCoordinator _saveCoordinator;
    private readonly SessionLifecycle _sessionLifecycle;
    private readonly SessionManager _sessionManager;
    private bool _disposed;
    private bool _disposing;

    internal ProgressRun(
        SystemRuntime systemRuntime,
        ProgressParameters progressParams,
        IStateMachineContext stateMachineContext,
        ISndContext sndContext,
        bool isSyntheticSave = false)
    {
        var watch = Stopwatch.StartNew();
        ArgumentNullException.ThrowIfNull(systemRuntime);
        ArgumentNullException.ThrowIfNull(stateMachineContext);
        ArgumentNullException.ThrowIfNull(sndContext);
        if (string.IsNullOrWhiteSpace(progressParams.SaveId))
            throw new ArgumentException("Save id cannot be null or whitespace.");

        _progressRuntime = new ProgressRuntime(systemRuntime, stateMachineContext, sndContext);

        var progressBlackboard = new Blackboard.Blackboard();
        var progressMachines = new StateMachineContainer(
            _progressRuntime.SndWorld.StrategyPool, stateMachineContext);
        ProgressScope = new RunStateScope(progressBlackboard, progressMachines);
        SaveId = progressParams.SaveId;
        IsSyntheticSave = isSyntheticSave;

        _sessionManager = new SessionManager(
            _progressRuntime,
            ProgressScope.Blackboard);
        _sessionLifecycle = new SessionLifecycle(this);
        _saveCoordinator = new SaveCoordinator(
            _sessionManager,
            ProgressScope.Blackboard,
            ProgressScope.StateMachines,
            _progressRuntime);

        _progressRuntime.Logger.Log(LogLevel.Info, nameof(ProgressRun),
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Created ProgressRun (saveId: '{progressParams.SaveId}')."));
    }

    internal RunStateScope ProgressScope { get; }

    public IBlackboard ProgressBlackboard => ProgressScope.Blackboard;

    public ISessionManager SessionManager => _sessionManager;

    /// <summary>Kernel-internal frame-step view of the session manager.</summary>
    internal ISessionManagerFrameDriver SessionManagerFrameDriver => _sessionManager;

    /// <summary>
    ///     True while this run's sessions are processing, spawning, killing,
    ///     tearing down, or announcing foreground changes. Shutdown must not
    ///     dispose the run mid-operation.
    /// </summary>
    internal bool IsSessionOperationInProgress =>
        _sessionManager.IsSessionOperationInProgress
        || _sessionManager.IsSessionTeardownInProgress
        || _sessionManager.IsAnnouncingForeground;

    public string SaveId { get; private set; }

    /// <summary>
    ///     True until the run saves to a real slot. Initial-save and main-menu
    ///     runs start with the internal <c>000</c> working id and no loaded
    ///     runtime save slot, so level mounting resolves from <c>current/</c>
    ///     only and must never fall back to a real <c>save_000/</c> snapshot.
    ///     Saving to a real id clears the flag and makes the run's backing slot
    ///     a real snapshot.
    /// </summary>
    internal bool IsSyntheticSave { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed || _disposing) return;
        _disposing = true;
        var watch = Stopwatch.StartNew();
        _progressRuntime.Logger.Log(LogLevel.Info, nameof(ProgressRun),
            $"Disposing ProgressRun (saveId: '{SaveId}').");

        Exception? firstFailure = null;
        void RecordFailure(Exception ex, string step)
        {
            if (firstFailure is not null)
            {
                _progressRuntime.Logger.Log(LogLevel.Warning, nameof(ProgressRun),
                    new LogMessageBuilder()
                        .AddContext("saveId", SaveId)
                        .AddContext("cleanupStep", step)
                        .Build($"ProgressRun dispose step failed after an earlier failure: {ex.Message}"));
                return;
            }

            firstFailure = ex;
        }

        try
        {
            // Progress-level quit hooks run while the foreground session still
            // exists, so SceneAccess remains available. Session, directory, and
            // progress-level teardown steps then run independently: a throwing
            // user hook must not skip later cleanup steps. The first failure is
            // rethrown after every step has run.
            try
            {
                // State-machine quit hooks are quit-time code too; run them
                // under the BeforeQuit guard so a retained runtime view cannot
                // mutate progress/session state machines while the framework is
                // popping the stacks.
                if (_progressRuntime.SndContext is ISndHookPhaseGuard quitGuard)
                    quitGuard.RunBeforeQuitHookPhase(ProgressScope.StateMachines.PopAllOnQuit);
                else
                    ProgressScope.StateMachines.PopAllOnQuit();
            }
            catch (Exception ex)
            {
                RecordFailure(ex, "progress state machine quit pop");
            }

            try
            {
                _sessionManager.Clear();
            }
            catch (Exception ex)
            {
                RecordFailure(ex, "session clear");
            }

            try
            {
                _progressRuntime.StorageService.DeleteCurrentDirectory();
            }
            catch (Exception ex)
            {
                RecordFailure(ex, "current directory delete");
            }
        }
        finally
        {
            try
            {
                ProgressScope.StateMachines.Clear();
            }
            catch (Exception ex)
            {
                RecordFailure(ex, "progress state machine clear");
            }
            finally
            {
                _sessionManager.MarkDisposed();
                ProgressBlackboard.Clear();
                _disposed = true;
                _disposing = false;
                _progressRuntime.Logger.Log(LogLevel.Info, nameof(ProgressRun),
                    new LogMessageBuilder()
                        .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                        .Build($"Disposed ProgressRun (saveId: '{SaveId}')."));
            }
        }

        if (firstFailure is not null)
            ExceptionDispatchInfo.Capture(firstFailure).Throw();
    }

    public IStateMachineContainer GetProgressStateMachines() => ProgressScope.StateMachines;

    internal void SetSaveId(string saveId)
    {
        if (string.IsNullOrWhiteSpace(saveId))
            throw new ArgumentException("Save id cannot be null or whitespace.", nameof(saveId));
        SaveId = saveId;
        IsSyntheticSave = false;
    }

    internal ISessionRun RequireForegroundSession() => _sessionManager.ForegroundSession ??
        throw new InvalidOperationException("No active foreground session.");

    internal List<string> BuildSessionTopology() =>
        _saveCoordinator.BuildSessionTopology(RequireForegroundSession());

    internal void EnsureActiveLevelInvariant()
    {
        TopologyInvariant.EnsureActiveLevel(ProgressBlackboard,
            RequireForegroundSession().LevelId, $"save id: '{SaveId}'");
    }

    internal SaveMetaBuildContext BuildSaveMetaContext(string saveId) =>
        _saveCoordinator.BuildSaveMetaContext(saveId);

    internal SaveGamePayload BuildSavePayload(
        string newSaveId,
        IReadOnlyDictionary<string, string>? mergedMeta = null) =>
        _saveCoordinator.BuildSavePayload(newSaveId, mergedMeta);

    internal SaveGamePayload BuildSavePayload(
        string newSaveId,
        IReadOnlyList<ISaveMetaContributor> contributors) =>
        _saveCoordinator.BuildSavePayload(newSaveId, contributors);

    internal void PersistProgress() => _saveCoordinator.PersistProgress();
}
