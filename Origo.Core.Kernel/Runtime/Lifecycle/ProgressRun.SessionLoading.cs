using Origo.Core.Runtime.StateMachine;
using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Save;
using Origo.Core.Save.Serialization;
using Origo.Core.Save.Storage;
using Origo.Core.Snd;
using Origo.Core.StateMachine;
using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Runtime.Lifecycle;

/// <summary>
///     Session loading partial for <see cref="ProgressRun" />: load from
///     payload, mount foreground sessions, and switch foreground levels.
///     Delegates to <see cref="SessionLifecycle" />.
/// </summary>
internal sealed partial class ProgressRun
{
    internal void LoadFromPayload(SaveGamePayload payload) => _sessionLifecycle.LoadFromPayload(payload);

    internal ISessionRun LoadAndMountForeground(string levelId) => _sessionLifecycle.LoadAndMountForeground(levelId);

    internal void SwitchForeground(string newLevelId) => _sessionLifecycle.SwitchForeground(newLevelId);

    internal void SwapForeground(string newLevelId) => _sessionLifecycle.SwapForeground(newLevelId);

    private sealed class SessionLifecycle
    {
        private readonly ProgressRun _owner;

        internal SessionLifecycle(ProgressRun owner)
        {
            _owner = owner;
        }

        internal void LoadFromPayload(SaveGamePayload payload)
        {
            ArgumentNullException.ThrowIfNull(payload);
            if (payload.Levels is null)
                throw new InvalidOperationException(
                    "Save payload is missing required level data (Levels is null). " +
                    "The save payload is malformed and cannot be loaded.");

            var saveContext = new SaveContext(
                _owner.ProgressBlackboard, new Blackboard.Blackboard(), _owner._progressRuntime.SndWorld);
            saveContext.DeserializeProgress(payload.ProgressNode);

            if (payload.ProgressStateMachinesNode.IsNull)
                throw new InvalidOperationException("Save payload missing required ProgressStateMachinesNode.");

            _owner.ProgressScope.StateMachines.DeserializeFromNode(
                payload.ProgressStateMachinesNode,
                _owner._progressRuntime.ConverterRegistry);

            var topology = ParseSessionTopologyFromProgress();
            if (topology.Count == 0)
                throw new InvalidOperationException(
                    $"Progress blackboard missing required '{WellKnownKeys.SessionTopology}' before load.");

            ValidatePayloadTopology(topology, payload);

            try
            {
                foreach (var descriptor in topology)
                    MountSessionFromDescriptor(payload, descriptor);
            }
            catch (Exception ex)
            {
                _owner._progressRuntime.Logger.Log(LogLevel.Warning, nameof(ProgressRun),
                    new LogMessageBuilder()
                        .AddContext("saveId", _owner.SaveId)
                        .Build($"Session mount failed during load, all sessions cleared: {ex.Message}"));
                try
                {
                    // Dispose runs user hooks (BeforeQuit) which can throw on
                    // their own; a cleanup failure must never mask the
                    // original mount failure, so it is logged and dropped.
                    _owner._sessionManager.Clear();
                }
                catch (Exception cleanupEx)
                {
                    _owner._progressRuntime.Logger.Log(LogLevel.Warning, nameof(ProgressRun),
                        new LogMessageBuilder()
                            .AddContext("saveId", _owner.SaveId)
                            .Build($"Session cleanup after failed load failed: {cleanupEx.Message}"));
                }

                throw;
            }

            _ = _owner._sessionManager.ForegroundSession
                     ?? throw new InvalidOperationException("No active foreground session after topology restore.");

            // Re-solidify the topology from the live session set. The
            // foreground mount is finalized before background sessions are
            // mounted, so the intermediate value would otherwise be
            // foreground-only; the blackboard must always hold the complete,
            // recoverable snapshot of the current runtime state.
            WriteForegroundTopology(_owner.RequireForegroundSession().LevelId);
            _owner.EnsureActiveLevelInvariant();

            // Replay progress-level stacks exactly once, after the payload has
            // been deserialized and the foreground scene exists. This is the
            // only place progress-level OnPushAfterLoad is fired; a level
            // switch must not replay live progress stacks.
            FlushStateMachinesAfterSceneReady();

            // Progress-level OnPushAfterLoad hooks can write progress blackboard
            // keys; SessionTopology is framework-owned, so reassert the live
            // topology after those hooks so a hook cannot poison the next save.
            WriteForegroundTopology(_owner.RequireForegroundSession().LevelId);
            _owner.EnsureActiveLevelInvariant();
        }

        internal ISessionRun LoadAndMountForeground(string levelId)
        {
            ValidateLevelId(levelId, nameof(levelId), "Level id cannot be null or whitespace.");

            // Initial-save and main-menu runs use a synthetic working id. They
            // have no loaded runtime slot, so only current/ is authoritative;
            // falling back to save_000 would mount an unrelated older game.
            var levelPayload = _owner.IsSyntheticSave
                ? _owner._progressRuntime.StorageService.TryReadLevelPayloadFromCurrent(levelId)
                : _owner._progressRuntime.StorageService.ResolveLevelPayload(_owner.SaveId, levelId);
            if (levelPayload is not null)
            {
                try
                {
                    ValidateLevelPayload(levelId, levelPayload);
                    return MountForegroundFromPayload(levelId, levelPayload, writeTopology: true);
                }
                finally
                {
                    SavePayloadDisposal.Dispose(levelPayload);
                }
            }

            return MountEmptyForeground(levelId, writeTopology: true);
        }

        internal void SwitchForeground(string newLevelId)
        {
            ValidateLevelId(newLevelId, nameof(newLevelId), "New level id cannot be null or whitespace.");

            PersistForegroundLevelState();
            PersistAndDestroyBackgroundIfExists(newLevelId);

            var context = _owner._progressRuntime.SndContext as ISndHookPhaseGuard;
            context?.BeginSwitchTeardown();
            try
            {
                ResetForeground(true);
            }
            finally
            {
                context?.EndSwitchTeardown();
            }

            // Defense-in-depth only: the lifecycle-workflow guard rejects
            // SndContext.Shutdown while this switch is running, and the
            // switch-teardown guard rejects it from the old foreground's quit
            // hooks, so a switch cannot observe a terminal context here today.
            // Keep the check so a future guard gap can never mount a new
            // foreground (or recreate current/) after a successful shutdown.
            ThrowIfOwnerShutdown();

            try
            {
                LoadAndMountForeground(newLevelId);
            }
            catch
            {
                // The old foreground is already destroyed and persisted; a
                // failure while mounting the new one must not leave a
                // half-loaded foreground session mounted (it would be exposed
                // through ISessionManager.ForegroundSession with partial
                // state). Dispose it; cleanup failures are logged and never
                // mask the original mount exception.
                try
                {
                    _owner._sessionManager.DestroyForeground();
                }
                catch (Exception cleanupEx)
                {
                    _owner._progressRuntime.Logger.Log(LogLevel.Warning, nameof(ProgressRun),
                        new LogMessageBuilder()
                            .AddContext("saveId", _owner.SaveId)
                            .Build($"Foreground cleanup after failed switch failed: {cleanupEx.Message}"));
                }

                throw;
            }

            // Defense-in-depth: see the guard note before the mount.
            ThrowIfOwnerShutdown();
            _owner.PersistProgress();
        }

        internal void SwapForeground(string newLevelId)
        {
            ValidateLevelId(newLevelId, nameof(newLevelId), "New level id cannot be null or whitespace.");
            var oldLevelId = _owner._sessionManager.ForegroundSession?.LevelId
                ?? throw new InvalidOperationException("No foreground session is mounted.");
            if (string.Equals(oldLevelId, newLevelId, StringComparison.Ordinal))
                throw new InvalidOperationException("A foreground cannot be swapped with itself.");
            var target = _owner._sessionManager.GetBackgroundSessions()
                .FirstOrDefault(pair => string.Equals(pair.Value.LevelId, newLevelId, StringComparison.Ordinal));
            if (target.Key is null)
                throw new InvalidOperationException(
                    $"Swap target level '{newLevelId}' is not a mounted background session.");

            PersistForegroundLevelState();
            PersistAndDestroyBackgroundIfExists(newLevelId);

            var context = _owner._progressRuntime.SndContext as ISndHookPhaseGuard;
            context?.BeginSwitchTeardown();
            try
            {
                ResetForeground(true);
            }
            finally
            {
                context?.EndSwitchTeardown();
            }

            ThrowIfOwnerShutdown();
            try
            {
                LoadAndMountForeground(newLevelId);
            }
            catch
            {
                try
                {
                    _owner._sessionManager.DestroyForeground();
                }
                catch (Exception cleanupEx)
                {
                    _owner._progressRuntime.Logger.Log(LogLevel.Warning, nameof(ProgressRun),
                        new LogMessageBuilder()
                            .AddContext("saveId", _owner.SaveId)
                            .Build($"Foreground cleanup after failed swap failed: {cleanupEx.Message}"));
                }

                throw;
            }

            var oldPayload = _owner._progressRuntime.StorageService.TryReadLevelPayloadFromCurrent(oldLevelId);
            try
            {
                var backgroundKey = NextBackgroundKey(oldLevelId);
                _owner._sessionManager.CreateBackgroundSession(backgroundKey, oldLevelId, syncProcess: true);
                try
                {
                    if (oldPayload is not null)
                        _owner._sessionManager.LoadSessionFromPayload(backgroundKey, oldPayload);
                    WriteForegroundTopology(newLevelId);
                }
                catch
                {
                    try
                    {
                        _owner._sessionManager.DestroySession(backgroundKey);
                    }
                    catch (Exception cleanupEx)
                    {
                        _owner._progressRuntime.Logger.Log(LogLevel.Warning, nameof(ProgressRun),
                            new LogMessageBuilder()
                                .AddContext("saveId", _owner.SaveId)
                                .AddContext("sessionKey", backgroundKey)
                                .Build($"Background cleanup after failed swap failed: {cleanupEx.Message}"));
                    }

                    throw;
                }
            }
            finally
            {
                if (oldPayload is not null)
                    SavePayloadDisposal.Dispose(oldPayload);
            }

            ThrowIfOwnerShutdown();
            _owner.PersistProgress();
        }

        private string NextBackgroundKey(string levelId)
        {
            var candidate = levelId;
            if (_owner._sessionManager.Contains(candidate))
                candidate = "box_" + levelId;
            var baseCandidate = candidate;
            var suffix = 2;
            while (_owner._sessionManager.Contains(candidate))
                candidate = baseCandidate + "_" + suffix++.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
            return candidate;
        }

        private void ThrowIfOwnerShutdown()
        {
            if (_owner._progressRuntime.SndContext is SndContext ctx)
                ctx.ThrowIfShutdown();
        }

        private void PersistForegroundLevelState()
        {
            var fg = _owner._sessionManager.ForegroundSession;
            if (fg is not null)
                _owner._sessionManager.PersistSession(ISessionManager.ForegroundKey);
        }

        private void PersistAndDestroyBackgroundIfExists(string levelId)
        {
            var bgSessions = _owner._sessionManager.GetBackgroundSessions();
            foreach (var kvp in bgSessions)
                if (string.Equals(kvp.Value.LevelId, levelId, StringComparison.Ordinal))
                {
                    _owner._sessionManager.PersistSession(kvp.Key);
                    _owner._sessionManager.DestroySession(kvp.Key);
                    return;
                }
        }

        private ISessionRun MountForegroundFromPayload(string levelId, LevelPayload levelPayload, bool writeTopology)
        {
            // CreateForegroundFromPayload validates the target level against
            // every other session before destroying the current foreground, so
            // a conflict leaves the existing foreground untouched. When no
            // foreground exists, clear adapter-scene remnants explicitly (the
            // same rule as the empty mount path): the shared adapter host can
            // still hold entities after a failed session cleanup or from
            // adapter-created content, and a payload mount would otherwise
            // absorb them into the new session and persist them as phantom
            // entities on the next save. A payload load always runs with no
            // foreground session, so this is the normal path for it.
            if (_owner._sessionManager.ForegroundSession is null)
                _owner._sessionManager.ClearAdapterScene();

            var session = _owner._sessionManager.CreateForegroundFromPayload(levelId, levelPayload);
            return FinalizeForegroundMount(levelId, session, writeTopology);
        }

        private ISessionRun MountEmptyForeground(string levelId, bool writeTopology)
        {
            // CreateForegroundSession performs validation before teardown. When
            // no foreground exists, clear any adapter-scene remnants explicitly;
            // when one exists, its Dispose already clears the shared scene host.
            if (_owner._sessionManager.ForegroundSession is null)
                _owner._sessionManager.ClearAdapterScene();

            var session =
                _owner._sessionManager.CreateForegroundSession(levelId);
            return FinalizeForegroundMount(levelId, session, writeTopology);
        }

        private ISessionRun FinalizeForegroundMount(string levelId, ISessionRun session, bool writeTopology)
        {
            if (writeTopology)
                WriteForegroundTopology(levelId);
            return session;
        }

        private void WriteForegroundTopology(string levelId)
        {
            ValidateLevelId(levelId, nameof(levelId), "Level id cannot be null or whitespace.");

            _owner.ProgressBlackboard.SetValue(WellKnownKeys.SessionTopology,
                SessionTopologyCodec.Join(_owner.BuildSessionTopology()));
        }

        private void FlushStateMachinesAfterSceneReady() =>
            // Only the progress-level container is flushed here. The
            // foreground session's container is flushed exactly once inside
            // SessionRun.LoadFromPayload (payload-restored stacks); freshly
            // mounted sessions have no restored stacks to flush. Flushing it
            // again would re-fire OnPushAfterLoad on every payload load.
            _owner.ProgressScope.StateMachines.FlushAllAfterLoad();

        private void ResetForeground(bool clearScene)
        {
            // Destroy first: SessionRun.Dispose is the single orchestrated
            // teardown path for the old foreground (BeforeQuit hooks, observer
            // binding teardown, strategy pool release, node teardown), and it
            // relies on the host's entity collection still being populated.
            // Clearing the host first would make ReleaseAllEntitiesAndClear a
            // no-op, silently skipping hooks and leaking strategy references
            // and stale observer bindings. Dispose's finally clears the scene
            // host regardless; ClearAdapterScene below covers the case where
            // no foreground session existed at all.
            _owner._sessionManager.DestroyForeground();
            if (clearScene)
                _owner._sessionManager.ClearAdapterScene();
        }

        private static void ValidateLevelId(string levelId, string paramName, string message)
        {
            if (string.IsNullOrWhiteSpace(levelId))
                throw new ArgumentException(message, paramName);
            SavePathLayout.ValidateLevelId(levelId, paramName);
        }

        private void ValidateLevelPayload(string levelId, LevelPayload payload)
        {
            EnsureNodeValid(payload.SndSceneNode, levelId, "snd_scene.json");
            EnsureNodeValid(payload.SessionNode, levelId, "session.json");
            EnsureNodeValid(payload.SessionStateMachinesNode, levelId, "session_state_machines.json");

            _ = _owner._progressRuntime.ConverterRegistry.Read<StateMachineContainerPayload>(
                    payload.SessionStateMachinesNode)
                ?? throw new InvalidOperationException(
                    $"Target level '{levelId}' has invalid session state machines json (null payload).");
        }

        private static void EnsureNodeValid(DataSourceNode node, string levelId, string fileName)
        {
            try
            {
                if (node.IsNull)
                    throw new InvalidOperationException(
                        $"Target level '{levelId}' has invalid {fileName} (empty).");
            }
            catch (Exception ex)
            {
                // IsNull forces lazy expansion of a DataSourceNode; expansion
                // failures must surface as an invalid-payload error carrying
                // the original parsing exception, not as an unrelated one.
                if (ex is InvalidOperationException)
                    throw;
                throw new InvalidOperationException(
                    $"Target level '{levelId}' has invalid {fileName} (empty).", ex);
            }
        }

        private void MountSessionFromDescriptor(
            SaveGamePayload payload,
            SessionTopologyCodec.SessionDescriptor descriptor)
        {
            if (string.Equals(descriptor.Key, ISessionManager.ForegroundKey, StringComparison.Ordinal))
            {
                // The topology was deserialized from the progress payload and is
                // already complete; the foreground mount must not overwrite it
                // before background sessions have mounted. The full topology is
                // re-solidified once after the mount loop in LoadFromPayload.
                if (payload.Levels.TryGetValue(descriptor.LevelId, out var fgPayload))
                {
                    MountForegroundFromPayload(descriptor.LevelId, fgPayload, writeTopology: false);
                }
                else
                {
                    // A topology that references a foreground level with no
                    // payload is inconsistent save data, matching the background
                    // path: silently mounting an empty foreground would lose the
                    // level's state on the next save.
                    throw new InvalidOperationException(
                        $"Missing level '{descriptor.LevelId}' for the foreground session. " +
                        "The save topology is inconsistent and cannot be recovered.");
                }

                return;
            }

            _owner._sessionManager.CreateBackgroundSession(
                descriptor.Key, descriptor.LevelId, descriptor.SyncProcess);
            if (payload.Levels.TryGetValue(descriptor.LevelId, out var bgPayload))
            {
                _owner._sessionManager.LoadSessionFromPayload(descriptor.Key, bgPayload);
            }
            else
            {
                // A topology that references a background level with no
                // payload is inconsistent save data (the foreground path fails
                // the same way at the disk layer). Mounting an empty session
                // would silently lose the level's state on the next save.
                throw new InvalidOperationException(
                    $"Missing level '{descriptor.LevelId}' for background session '{descriptor.Key}'. " +
                    "The save topology is inconsistent and cannot be recovered.");
            }
        }

        /// <summary>
        ///     Strict-read validation: the persisted topology and the persisted
        ///     level payload set must describe exactly the same sessions. A
        ///     missing referenced level already fails during mount; this also
        ///     rejects an unreferenced level, which would otherwise be read and
        ///     then silently ignored (losing its state on the next save).
        /// </summary>
        private static void ValidatePayloadTopology(
            IReadOnlyList<SessionTopologyCodec.SessionDescriptor> topology,
            SaveGamePayload payload)
        {
            var referencedLevels = new HashSet<string>(StringComparer.Ordinal);
            foreach (var descriptor in topology)
            {
                if (!referencedLevels.Add(descriptor.LevelId))
                    throw new InvalidOperationException(
                        $"Session topology references level '{descriptor.LevelId}' more than once. " +
                        "The save topology is inconsistent and cannot be recovered.");

                if (!payload.Levels.ContainsKey(descriptor.LevelId))
                    throw new InvalidOperationException(
                        $"Missing level '{descriptor.LevelId}' for session '{descriptor.Key}'. " +
                        "The save topology is inconsistent and cannot be recovered.");
            }

            foreach (var levelId in payload.Levels.Keys)
                if (!referencedLevels.Contains(levelId))
                    throw new InvalidOperationException(
                        $"Save payload contains level '{levelId}', but the session topology does not reference it. " +
                        "The save topology is inconsistent and cannot be recovered.");
        }

        private List<SessionTopologyCodec.SessionDescriptor> ParseSessionTopologyFromProgress()
        {
            var (found, raw) = _owner.ProgressBlackboard.TryGet<string>(WellKnownKeys.SessionTopology);
            if (!found || string.IsNullOrWhiteSpace(raw))
                return [];

            return SessionTopologyCodec.Parse(raw);
        }
    }
}
