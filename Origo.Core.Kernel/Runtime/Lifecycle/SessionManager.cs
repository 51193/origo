using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Linq;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Logging;
using Origo.Core.Save;
using Origo.Core.Save.Storage;
using Origo.Core.Snd;
using Origo.Core.Snd.Scene;
using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Runtime.Lifecycle;

/// <summary>
///     Default implementation of <see cref="ISessionManager" />.
///     Receives <see cref="ProgressRuntime" /> and <see cref="IBlackboard" /> at construction,
///     internally builds <see cref="SessionManagerRuntime" /> as the sole runtime container for this layer.
///     Fully manages the lifecycle of all <see cref="ISessionRun" /> instances: creation, holding,
///     serialization/deserialization, and destruction.
/// </summary>
internal sealed class SessionManager : ISessionManagerFrameDriver
{
    private const string _logTag = nameof(SessionManager);
    private readonly ISndSceneHost _adapterSceneHost;
    private readonly SessionManagerRuntime _managerRuntime;
    private readonly Dictionary<string, MountedSession> _sessions = new(StringComparer.Ordinal);
    private bool _clearingSessions;
    private int _tearingDownSessions;
    private int _sessionOperationDepth;
    private SessionRun? _announcingForeground;
    private bool _foregroundAnnounced;
    private bool _useRuntimeFacade;
    private bool _disposed;

    // NOTE: MountedSession stores SessionRun (concrete) rather than ISessionRun (interface)
    // because SessionManager is internal and always creates SessionRun instances.
    // This avoids repeated casts from ISessionRun to SessionRun for internal operations
    // (serialize, load, persist), while public-facing members still return ISessionRun.

    internal SessionManager(ProgressRuntime progressRuntime, IBlackboard progressBlackboard)
    {
        ArgumentNullException.ThrowIfNull(progressRuntime);
        ArgumentNullException.ThrowIfNull(progressBlackboard);
        _managerRuntime = new SessionManagerRuntime(progressRuntime, progressBlackboard);
        _adapterSceneHost = _managerRuntime.AdapterSceneHost;
    }

    /// <inheritdoc />
    public event Action<ISessionRun?>? ForegroundSessionChanged;

    /// <inheritdoc />
    public bool CanCreateSessions => !_disposed;

    /// <inheritdoc />
    public ISessionRun? ForegroundSession =>
        _sessions.TryGetValue(ISessionManager.ForegroundKey, out var mounted) ? mounted.Session : null;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Keys => [.. _sessions.Keys];

    /// <inheritdoc />
    public ISessionRun? TryGet(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;
        return TryGetMountedSession(key)?.Session;
    }

    /// <inheritdoc />
    public bool Contains(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;
        return TryGetMountedSession(key) is not null;
    }

    /// <inheritdoc />
    public ISessionRun CreateBackgroundSession(string key, string levelId, bool syncProcess = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSessionSetMutationForbidden();
        if (_clearingSessions || _tearingDownSessions > 0)
            throw new InvalidOperationException(
                "Sessions cannot be created while a session is being disposed or " +
                "SessionManager.Clear is running. A BeforeQuit hook must not extend " +
                "the session set during teardown.");
        ValidateKey(key);
        ValidateLevelIdUnique(levelId, key);
        var session = CreateBackgroundSessionCore(levelId);
        MountInternal(key, session, syncProcess);
        return session;
    }

    /// <summary>
    ///     Latches this manager to expose the runtime-lifetime
    ///     <see cref="ISessionManager" /> facade permanently (even after a later
    ///     progress-run swap or shutdown so event unsubscription via
    ///     <c>oldSession.SessionManager.ForegroundSessionChanged -= ...</c> still
    ///     targets the same facade).
    /// </summary>
    internal void BindRuntimeFacade() => _useRuntimeFacade = true;

    /// <summary>
    ///     Returns the runtime-lifetime <see cref="ISessionManager" /> facade when
    ///     this manager was bound into <see cref="OrigoRuntime" />, falling back to
    ///     <c>this</c> in standalone unit tests without a host context.
    /// </summary>
    internal ISessionManager PublicFacade =>
        _useRuntimeFacade ? _managerRuntime.RuntimeSessionManager : this;

    /// <inheritdoc />
    public void DestroySession(string key) => DestroySession(key, fireQuitHooks: true);

    internal void DestroySession(string key, bool fireQuitHooks)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSessionSetMutationForbidden();
        if (string.IsNullOrWhiteSpace(key))
            return;

        if (!_sessions.TryGetValue(key, out var mounted))
            return;

        if (ReferenceEquals(mounted.Session, _announcingForeground))
            throw new InvalidOperationException(
                $"Cannot destroy session '{key}' while ForegroundSessionChanged is announcing it. " +
                "Defer session destruction via EnqueueBusinessDeferred.");

        if (mounted.Session.IsOperationInProgress)
            throw new InvalidOperationException(
                $"Cannot destroy session '{key}' while it is actively executing an operation " +
                "(ProcessAll, Spawn, KillPending, or LoadFromPayload). " +
                "Defer session destruction via EnqueueBusinessDeferred.");

        _sessions.Remove(key);
        var isForeground = string.Equals(key, ISessionManager.ForegroundKey, StringComparison.Ordinal);
        var shouldNotifyForegroundNull = isForeground && _foregroundAnnounced;
        if (isForeground)
            _foregroundAnnounced = false;

        // Keep _tearingDownSessions active across BOTH Dispose (BeforeQuit hooks)
        // and ForegroundSessionChanged(null) so neither quit hooks nor foreground-
        // teardown listeners can create new sessions mid-teardown (bypassing
        // ValidateLevelIdUnique or leaving orphans outside Clear).
        _tearingDownSessions++;
        Exception? disposeFailure = null;
        try
        {
            try
            {
                DisposeMountedSession(key, mounted, fireQuitHooks);
            }
            catch (Exception ex)
            {
                disposeFailure = ex;
            }
            finally
            {
                if (shouldNotifyForegroundNull)
                {
                    try
                    {
                        RaiseForegroundSessionChanged(null);
                    }
                    catch (Exception eventEx)
                    {
                        if (disposeFailure is null)
                            disposeFailure = eventEx;
                        else
                            _managerRuntime.Logger.Log(LogLevel.Warning, _logTag,
                                $"ForegroundSessionChanged(null) handler failed after session dispose failure: {eventEx.Message}");
                    }
                }
            }
        }
        finally
        {
            _tearingDownSessions--;
        }

        if (disposeFailure is not null)
            ExceptionDispatchInfo.Capture(disposeFailure).Throw();
    }

    internal void MarkDisposed()
    {
        _disposed = true;
        _foregroundAnnounced = false;
        ForegroundSessionChanged = null;
    }

    /// <summary>True while strategies/scene hosts are being processed, spawned, or killed.</summary>
    internal bool IsSessionOperationInProgress => _sessionOperationDepth > 0;

    /// <summary>True while a session is being disposed or the session set is clearing.</summary>
    internal bool IsSessionTeardownInProgress => _clearingSessions || _tearingDownSessions > 0;

    /// <summary>True while <see cref="ForegroundSessionChanged" /> is announcing a foreground session.</summary>
    internal bool IsAnnouncingForeground => _announcingForeground is not null;

    internal void ValidateDirectDispose(SessionRun session)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSessionSetMutationForbidden();
        if (ReferenceEquals(session, _announcingForeground))
            throw new InvalidOperationException(
                $"Cannot destroy session '{session.MountKey}' while ForegroundSessionChanged is announcing it. " +
                "Defer session destruction via EnqueueBusinessDeferred.");
        if (session.IsOperationInProgress)
            throw new InvalidOperationException(
                $"Cannot destroy session '{session.MountKey}' while it is actively executing an operation " +
                "(ProcessAll, Spawn, KillPending, or LoadFromPayload). " +
                "Defer session destruction via EnqueueBusinessDeferred.");
    }

    /// <summary>Enter a session operation that must not be interrupted by shutdown.</summary>
    internal void EnterSessionOperation() => _sessionOperationDepth++;

    /// <summary>Exit a session operation entered by <see cref="EnterSessionOperation" />.</summary>
    internal void ExitSessionOperation()
    {
        if (_sessionOperationDepth == 0)
            throw new InvalidOperationException("Session operation guard is not active.");
        _sessionOperationDepth--;
    }

    /// <inheritdoc />
    public void ProcessAllSessions(double delta, bool includeForeground = false)
    {
        EnterSessionOperation();
        try
        {
            // Snapshot keys in deterministic order (foreground first, then
            // background keys sorted ordinally) to allow modifications to
            // sibling sessions during iteration.
            var keys = EnumerateDeterministicKeys(includeForeground, foregroundFirst: true);
            foreach (var key in keys)
            {
                if (!_sessions.TryGetValue(key, out var mounted) || !mounted.SyncProcess)
                    continue;

                mounted.Session.ProcessAll(delta);
            }
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    /// <inheritdoc />
    public void KillPendingAllSessions()
    {
        EnterSessionOperation();
        try
        {
            var keys = EnumerateDeterministicKeys(includeForeground: true, foregroundFirst: true);
            foreach (var key in keys)
            {
                if (!_sessions.TryGetValue(key, out var mounted))
                    continue;

                mounted.Session.KillPending();
            }
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    /// <inheritdoc />
    public void SpawnPendingAllSessions()
    {
        EnterSessionOperation();
        try
        {
            var keys = EnumerateDeterministicKeys(includeForeground: true, foregroundFirst: true);
            foreach (var key in keys)
            {
                if (!_sessions.TryGetValue(key, out var mounted))
                    continue;

                mounted.Session.SpawnPending();
            }
        }
        finally
        {
            ExitSessionOperation();
        }
    }

    // ── Internal methods for ProgressRun ──────────────────────────────

    /// <summary>
    ///     Creates a foreground session and mounts it automatically. If a
    ///     foreground session already exists, validates level conflicts
    ///     against every other session first, then destroys the old
    ///     foreground before constructing and mounting the replacement.
    /// </summary>
    internal ISessionRun CreateForegroundSession(string levelId, bool announce = true)
    {
        var session = CreateForegroundSessionCore(levelId);
        if (announce)
            NotifyForegroundReady();
        return session;
    }

    /// <summary>
    ///     Creates a foreground session, restores state from the payload, and mounts it automatically.
    ///     If a foreground session already exists, destroys the old one first.
    ///     <see cref="ForegroundSessionChanged" /> is raised only after payload restoration completes
    ///     (or deferred until <see cref="NotifyForegroundReady" /> when <paramref name="announce" /> is false).
    /// </summary>
    internal ISessionRun CreateForegroundFromPayload(string levelId, LevelPayload payload, bool announce = true)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var session = CreateForegroundSessionCore(levelId);
        session.LoadFromPayload(payload);
        if (announce)
            NotifyForegroundReady();
        return session;
    }

    /// <summary>
    ///     Announces the currently mounted foreground session once multi-step
    ///     startup, multi-session load, or swap orchestration has finished.
    /// </summary>
    internal void NotifyForegroundReady()
    {
        List<Exception>? failures = null;
        CollectForegroundReady(ref failures);
        ThrowCollectedForegroundFailures(failures);
    }

    internal void CollectForegroundReady(ref List<Exception>? failures)
    {
        var foreground = ForegroundSession;
        if (foreground is null || _foregroundAnnounced)
            return;

        _foregroundAnnounced = true;
        CollectForegroundSessionChanged(foreground, ref failures);
    }

    private SessionRun CreateForegroundSessionCore(string levelId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSessionSetMutationForbidden();
        if (string.IsNullOrWhiteSpace(levelId))
            throw new ArgumentException("Level id cannot be null or whitespace.", nameof(levelId));

        ValidateLevelIdUnique(levelId, ISessionManager.ForegroundKey);

        // Destroy the old foreground before constructing the replacement:
        // the SessionRun constructor rebinds the adapter scene host to its
        // owning session, so old-session teardown hooks must still see the
        // old owner while they run. Validation above already rejected
        // conflicts with background sessions without touching the current
        // foreground.
        if (TryGetMountedSession(ISessionManager.ForegroundKey) is not null)
            DestroyForeground();

        var sessionParams = new SessionParameters(levelId, new Blackboard.Blackboard(), _adapterSceneHost, true);
        var session = new SessionRun(_managerRuntime, sessionParams, this);
        MountInternal(ISessionManager.ForegroundKey, session, true);
        return session;
    }

    /// <summary>
    ///     Destroys the current foreground session (if any).
    /// </summary>
    internal void DestroyForeground(bool fireQuitHooks = true) =>
        DestroySession(ISessionManager.ForegroundKey, fireQuitHooks);

    /// <summary>
    ///     Clears all entities on the adapter scene host (used before mounting the first foreground session,
    ///     or for cleanup when no foreground session exists).
    /// </summary>
    internal void ClearAdapterScene() => _adapterSceneHost.RemoveAllEntities();

    /// <summary>
    ///     Persists the session state for the specified key to the <c>current/</c> directory.
    /// </summary>
    internal void PersistSession(string key)
    {
        var session = RequireMountedSession(key).Session;
        session.PersistLevelState();
    }

    /// <summary>
    ///     Restores the session state for the specified key from a <see cref="LevelPayload" />.
    /// </summary>
    internal void LoadSessionFromPayload(string key, LevelPayload payload)
    {
        var session = RequireMountedSession(key).Session;
        session.LoadFromPayload(payload);
    }

    /// <summary>
    ///     Clears all sessions (disposes and removes them). Every session is
    ///     disposed independently: the first user-hook failure is rethrown
    ///     after all sessions have been removed, and later failures are
    ///     logged so they stay observable. Background session creation is
    ///     rejected while a session is being disposed or while Clear is
    ///     running, so a BeforeQuit hook cannot leave an orphaned session
    ///     outside the cleanup snapshot.
    /// </summary>
    internal void Clear()
    {
        if (_clearingSessions)
            throw new InvalidOperationException(
                "SessionManager.Clear is already running; teardown must not re-enter session clearing.");

        _clearingSessions = true;
        Exception? firstFailure = null;
        try
        {
            // Destroy background sessions in deterministic ordinal order first,
            // then the foreground session last so ForegroundSession remains
            // observable while background teardown hooks run.
            var keys = EnumerateDeterministicKeys(includeForeground: true, foregroundFirst: false);
            foreach (var key in keys)
            {
                try
                {
                    DestroySession(key);
                }
                catch (Exception ex)
                {
                    if (firstFailure is null)
                    {
                        firstFailure = ex;
                        continue;
                    }

                    _managerRuntime.Logger.Log(LogLevel.Warning, _logTag,
                        new LogMessageBuilder()
                            .AddContext("sessionKey", key)
                            .Build($"Session dispose failed while clearing remaining sessions: {ex.Message}"));
                }
            }
        }
        finally
        {
            _clearingSessions = false;
        }

        if (firstFailure is not null)
            ExceptionDispatchInfo.Capture(firstFailure).Throw();
    }

    /// <summary>
    ///     Returns whether the session with the specified key participates in <c>Process</c> frame updates.
    ///     Returns <c>false</c> if the key does not exist.
    /// </summary>
    internal bool GetSyncProcess(string key) => !string.IsNullOrWhiteSpace(key) &&
                                                _sessions.TryGetValue(key, out var mounted) && mounted.SyncProcess;

    /// <summary>
    ///     Gets all mounted background sessions (excluding the foreground session).
    /// </summary>
    internal IReadOnlyList<KeyValuePair<string, ISessionRun>> GetBackgroundSessions()
    {
        return [.. _sessions
            .Where(kvp => !string.Equals(kvp.Key, ISessionManager.ForegroundKey, StringComparison.Ordinal))
            .Select(kvp => new KeyValuePair<string, ISessionRun>(kvp.Key, kvp.Value.Session))];
    }

    /// <summary>
    ///     Serializes all background sessions into a dictionary of key → <see cref="LevelPayload" />.
    /// </summary>
    internal IReadOnlyDictionary<string, LevelPayload> SerializeBackgroundSessions()
    {
        var result = new Dictionary<string, LevelPayload>(StringComparer.Ordinal);
        try
        {
            foreach (var key in EnumerateDeterministicKeys(includeForeground: false, foregroundFirst: false))
            {
                if (!_sessions.TryGetValue(key, out var mounted))
                    continue;
                result[key] = mounted.Session.SerializeToPayload();
            }

            return result;
        }
        catch
        {
            // A later background session can fail after earlier payloads were
            // built (for example a throwing BeforeSave hook). Those payloads
            // are not returned to the caller, so release their node trees here.
            foreach (var payload in result.Values)
                SavePayloadDisposal.Dispose(payload);
            throw;
        }
    }

    // ── Private helpers ──────────────────────────────────────────────

    private SessionRun CreateBackgroundSessionCore(string levelId)
    {
        if (string.IsNullOrWhiteSpace(levelId))
            throw new ArgumentException("Level id cannot be null or whitespace.");

        var sceneHost = new FullMemorySndSceneHost(_managerRuntime.Logger);
        sceneHost.BindWorld(_managerRuntime.SndWorld);
        sceneHost.BindContext(_managerRuntime.SndContext);

        var sessionParams = new SessionParameters(levelId, new Blackboard.Blackboard(), sceneHost);
        return new SessionRun(_managerRuntime, sessionParams, this);
    }

    private void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Session key cannot be null or whitespace.", nameof(key));
        if (string.Equals(key, ISessionManager.ForegroundKey, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Session key '{key}' is reserved for the framework's foreground session; " +
                "background sessions must use a different key.");
        ValidateTopologyToken(key, nameof(key));
        if (TryGetMountedSession(key) is not null)
            throw new InvalidOperationException($"A session with key '{key}' is already mounted.");
    }

    private void ValidateLevelIdUnique(string levelId, string newSessionKey)
    {
        SavePathLayout.ValidateLevelId(levelId, nameof(levelId));
        foreach (var (existingKey, mounted) in _sessions)
        {
            // Replacing the same mount slot is not a duplicate session:
            // CreateForegroundSession destroys the old foreground after this
            // validation and before the replacement is constructed. Background
            // creation never reaches this branch for the same key because
            // ValidateKey rejects duplicate keys first.
            if (string.Equals(existingKey, newSessionKey, StringComparison.Ordinal))
                continue;

            if (string.Equals(mounted.Session.LevelId, levelId, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"Cannot create session '{newSessionKey}' with levelId '{levelId}': " +
                    $"session '{existingKey}' already manages this level. " +
                    "Destroy the existing session before reusing its levelId.");
        }
    }

    private static void ValidateTopologyToken(string value, string paramName) =>
        SavePathLayout.ValidateToken(value, paramName, "session topology token");

    private void MountInternal(string key, SessionRun session, bool syncProcess)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Session key cannot be null or whitespace.", nameof(key));

        var watch = Stopwatch.StartNew();

        // Mounting is append-only: foreground replacement is performed by
        // CreateForegroundSession before this method is called, and background
        // creation rejects duplicate keys in ValidateKey. An existing key here
        // is therefore a framework invariant violation.
        if (TryGetMountedSession(key) is not null)
            throw new InvalidOperationException($"A session with key '{key}' is already mounted.");

        _sessions[key] = new MountedSession(session, syncProcess);
        _managerRuntime.Logger.Log(LogLevel.Info, _logTag,
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Mounted session '{key}' (level: {session.LevelId}, syncProcess: {syncProcess})."));

        session.MountKey = key;
        var directForegroundNeedsNotify = false;
        var directTeardownEntered = false;
        session.Disposing += () =>
        {
            if (session.MountKey is not null)
            {
                var wasForeground = string.Equals(session.MountKey, ISessionManager.ForegroundKey, StringComparison.Ordinal);
                _sessions.Remove(session.MountKey);
                _tearingDownSessions++;
                directTeardownEntered = true;
                if (wasForeground && _foregroundAnnounced)
                {
                    _foregroundAnnounced = false;
                    directForegroundNeedsNotify = true;
                }
            }
        };
        session.Disposed += () =>
        {
            if (!directTeardownEntered)
                return;

            directTeardownEntered = false;
            try
            {
                if (!directForegroundNeedsNotify)
                    return;

                directForegroundNeedsNotify = false;
                RaiseForegroundSessionChanged(null);
            }
            finally
            {
                _tearingDownSessions--;
            }
        };
    }

    private void RaiseForegroundSessionChanged(ISessionRun? foreground)
    {
        List<Exception>? failures = null;
        CollectForegroundSessionChanged(foreground, ref failures);
        ThrowCollectedForegroundFailures(failures);
    }

    private void CollectForegroundSessionChanged(ISessionRun? foreground, ref List<Exception>? failures)
    {
        var previousAnnouncing = _announcingForeground;
        _announcingForeground = foreground as SessionRun;
        try
        {
            var directHandlers = ForegroundSessionChanged;
            if (directHandlers is not null)
            {
                foreach (var entry in directHandlers.GetInvocationList())
                {
                    if (foreground is not null && !ReferenceEquals(ForegroundSession, foreground))
                        break;

                    try
                    {
                        ((Action<ISessionRun?>)entry)(foreground);
                    }
                    catch (Exception ex)
                    {
                        failures ??= [];
                        failures.Add(ex);
                        _managerRuntime.Logger.Log(LogLevel.Warning, _logTag,
                            new LogMessageBuilder()
                                .AddContext("levelId", foreground?.LevelId ?? "none")
                                .Build($"ForegroundSessionChanged subscriber failed: {ex.Message}"));
                    }
                }
            }

            if (_useRuntimeFacade && (foreground is null || ReferenceEquals(ForegroundSession, foreground)))
                _managerRuntime.NotifyForegroundSessionChanged(foreground, ref failures);
        }
        finally
        {
            _announcingForeground = previousAnnouncing;
        }
    }

    private static void ThrowCollectedForegroundFailures(List<Exception>? failures)
    {
        if (failures is null || failures.Count == 0)
            return;
        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        throw new AggregateException(
            $"Multiple subscribers ({failures.Count}) threw exceptions during ForegroundSessionChanged.",
            failures);
    }

    private void ThrowIfSessionSetMutationForbidden()
    {
        if (_managerRuntime.SndContext is ISndHookPhaseGuard phaseGuard
            && phaseGuard.IsSessionSetMutationForbidden)
            throw new InvalidOperationException(
                "Sessions cannot be created or destroyed while BeforeSave hooks are running. " +
                "SaveCoordinator snapshots the session set before hooks execute; mutating it would " +
                "serialize an incomplete or inconsistent save.");
    }

    private MountedSession? TryGetMountedSession(string key) =>
        _sessions.TryGetValue(key, out var mounted) ? mounted : null;

    private MountedSession RequireMountedSession(string key)
    {
        return TryGetMountedSession(key) ??
               throw new InvalidOperationException($"No session with key '{key}' is mounted.");
    }

    private string[] EnumerateDeterministicKeys(bool includeForeground, bool foregroundFirst)
    {
        var backgroundKeys = new List<string>(_sessions.Count);
        var hasForeground = false;
        foreach (var key in _sessions.Keys)
        {
            if (string.Equals(key, ISessionManager.ForegroundKey, StringComparison.Ordinal))
                hasForeground = true;
            else
                backgroundKeys.Add(key);
        }

        backgroundKeys.Sort(StringComparer.Ordinal);
        if (!includeForeground || !hasForeground)
            return [.. backgroundKeys];

        var ordered = new string[backgroundKeys.Count + 1];
        if (foregroundFirst)
        {
            ordered[0] = ISessionManager.ForegroundKey;
            backgroundKeys.CopyTo(ordered, 1);
        }
        else
        {
            backgroundKeys.CopyTo(ordered, 0);
            ordered[backgroundKeys.Count] = ISessionManager.ForegroundKey;
        }

        return ordered;
    }

    private void DisposeMountedSession(string key, MountedSession mounted, bool fireQuitHooks)
    {
        var watch = Stopwatch.StartNew();
        _managerRuntime.Logger.Log(LogLevel.Info, _logTag,
            $"Destroying session '{key}' (level: {mounted.Session.LevelId}).");

        mounted.Session.MountKey = null;
        mounted.Session.Dispose(fireQuitHooks);
        _managerRuntime.Logger.Log(LogLevel.Info, _logTag,
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Destroyed session '{key}'."));
    }

    private sealed record MountedSession(SessionRun Session, bool SyncProcess);
}
