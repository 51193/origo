using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Save;
using Origo.Core.Save.Meta;
using Origo.Core.Save.Storage;

namespace Origo.Core.Snd.Companions;

/// <summary>
///     Save game operations (list, load, save, auto-save, continue target,
///     level switch) for <see cref="SndContext" />. All save/load operations
///     are dispatched via deferred actions.
/// </summary>
internal sealed class SndContextSaveOperations(SndContext owner) : ISndSaveOperations
{
    private long _lastAutoSaveId;

    /// <inheritdoc/>
    public event Action<string>? SaveCompleted;

    /// <inheritdoc/>
    public event Action<string>? LoadCompleted;

    internal void NotifySaveCompleted(string saveId)
    {
        List<Exception>? failures = null;
        owner.BeginCompletionNotification();
        try
        {
            CollectCompletionHandlers(SaveCompleted, nameof(SaveCompleted), saveId, ref failures);
        }
        finally
        {
            owner.EndCompletionNotification();
        }
        ThrowCollectedFailures(nameof(SaveCompleted), failures);
    }

    internal void CollectLoadCompleted(string saveId, ref List<Exception>? failures) =>
        CollectCompletionHandlers(LoadCompleted, nameof(LoadCompleted), saveId, ref failures);

    private void CollectCompletionHandlers(
        Action<string>? handlers, string eventName, string saveId, ref List<Exception>? failures)
    {
        if (handlers is null)
            return;

        foreach (var entry in handlers.GetInvocationList())
        {
            try
            {
                ((Action<string>)entry)(saveId);
            }
            catch (Exception ex)
            {
                failures ??= [];
                failures.Add(ex);
                owner.Runtime.Logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                    new LogMessageBuilder()
                        .AddContext("event", eventName)
                        .AddContext("saveId", saveId)
                        .Build($"{eventName} subscriber failed: {ex.Message}"));
            }
        }
    }

    private static void ThrowCollectedFailures(string eventName, List<Exception>? failures)
    {
        if (failures is null || failures.Count == 0)
            return;
        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        throw new AggregateException(
            $"Multiple subscribers ({failures.Count}) threw exceptions during {eventName}.",
            failures);
    }

    private void EnsureNoCaseVariantSlot(string saveId)
    {
        if (owner.StorageService is DefaultSaveStorageService defaultStorage
            && defaultStorage.HasCaseVariantSlot(saveId))
            throw new ArgumentException(
                $"Save id '{saveId}' differs only by case from a legacy slot. " +
                "Rename the legacy slot to the lowercase id before using it; " +
                "mixed-case ids alias the same directory on case-insensitive file systems.",
                nameof(saveId));
    }

    /// <inheritdoc/>
    public void RegisterSaveMetaContributor(ISaveMetaContributor contributor)
    {
        ArgumentNullException.ThrowIfNull(contributor);
        owner._saveMetaContributors.Add(contributor);
    }

    /// <inheritdoc/>
    public void RegisterSaveMetaContributor(
        Func<SaveMetaBuildContext, IReadOnlyDictionary<string, string>> contribute)
    {
        ArgumentNullException.ThrowIfNull(contribute);
        owner._saveMetaContributors.Add(new DelegateSaveMetaContributor(contribute));
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListSaves() => owner.StorageService.EnumerateSaveIds();

    /// <inheritdoc/>
    public IReadOnlyList<SaveMetaDataEntry> ListSavesWithMetaData() =>
        owner.StorageService.EnumerateSavesWithMetaData();

    /// <inheritdoc/>
    public void DeleteSave(string saveId)
    {
        owner.ThrowIfShutdown();
        SavePathLayout.ValidateSaveId(saveId, nameof(saveId));
        EnsureNoCaseVariantSlot(saveId);

        if (owner.IsWorkflowInProgress || Volatile.Read(ref owner._pendingPersistenceRequests) != 0)
            throw new InvalidOperationException(
                $"Cannot delete save '{saveId}' while a persistence workflow is running or pending.");

        var (found, activeSaveId) = owner._systemRun.SystemBlackboard.TryGet<string>(WellKnownKeys.ActiveSaveId);
        if (found && string.Equals(activeSaveId, saveId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Cannot delete active save '{saveId}'.");

        if (owner._progressRun is { IsSyntheticSave: false } progressRun
            && string.Equals(progressRun.SaveId, saveId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Cannot delete save '{saveId}' while it is backing the current progress run.");

        owner.StorageService.DeleteSave(saveId);
    }

    /// <inheritdoc/>
    public void RequestLoadGame(string saveId)
    {
        owner.ThrowIfShutdown();
        SavePathLayout.ValidateSaveId(saveId, nameof(saveId));
        EnsureNoCaseVariantSlot(saveId);

        owner.EnqueueTrackedSystemDeferred(
            () => owner.LoadOrContinueStrict(saveId),
            () => owner.NotifyLoadSucceeded(saveId));
    }

    /// <inheritdoc/>
    public void RequestSaveGame(string newSaveId)
    {
        owner.ThrowIfShutdown();
        SavePathLayout.ValidateSaveId(newSaveId, nameof(newSaveId));
        EnsureNoCaseVariantSlot(newSaveId);

        owner.EnqueueTrackedSystemDeferred(() =>
        {
            owner.BeginWorkflow();
            SaveGamePayload? payload = null;
            ExtraDirectoryTransaction? extraTx = null;
            var wroteToCurrent = false;
            var committed = false;
            try
            {
                var progressRun = owner.EnsureProgressRun();
                extraTx = ExtraDirectoryTransaction.Begin(
                    owner.StorageService, owner.ArchiveFileAccess, owner.Runtime.Logger);
                payload = progressRun.BuildSavePayload(newSaveId, owner._saveMetaContributors);
                if (owner.StorageService is DefaultSaveStorageService defaultStorage)
                {
                    defaultStorage.WriteSavePayloadToCurrentThenSnapshot(
                        payload,
                        newSaveId,
                        owner.Runtime.Logger,
                        out wroteToCurrent,
                        skipPendingExtraRecovery: extraTx is not null,
                        onWriteStarted: extraTx is not null ? extraTx.DisarmRollbackMarker : null);
                }
                else
                {
                    owner.StorageService.WriteSavePayloadToCurrentThenSnapshot(
                        payload, newSaveId, owner.Runtime.Logger);
                }

                // Disarm the extra-directory rollback marker BEFORE marking the
                // save committed. On non-skip saves WriteToCurrent already
                // disarmed it; on idempotent-skip saves WriteToCurrent never ran,
                // so a delete failure here must fail fast rather than firing
                // SaveCompleted while an armed rollback marker remains on disk.
                extraTx?.DisarmRollbackMarker();

                // Mark committed immediately once the snapshot/skip succeeded
                // and the rollback marker is gone: any later failure in backup
                // cleanup or SetActiveSaveSlot must never roll back current/extra/.
                committed = true;
                extraTx?.Commit(owner.Runtime.Logger);

                progressRun.SetSaveId(newSaveId);
                owner._systemRun.SetActiveSaveSlot(newSaveId);
            }
            finally
            {
                if (!committed)
                    extraTx?.Rollback(wroteToCurrent, owner.Runtime.Logger);
                extraTx?.EndScope();
                if (payload is not null)
                    SavePayloadDisposal.Dispose(payload);
                owner.EndWorkflow();
            }
        }, () => NotifySaveCompleted(newSaveId));
    }

    /// <inheritdoc/>
    public string RequestSaveGameAuto(string? newSaveId = null)
    {
        var effectiveNewSaveId = string.IsNullOrWhiteSpace(newSaveId)
            ? NextAutoSaveId()
            : newSaveId;
        RequestSaveGame(effectiveNewSaveId);
        return effectiveNewSaveId;
    }

    private string NextAutoSaveId()
    {
        // Auto-save ids are unique per operations instance even when save
        // requests are enqueued from different threads (deferred-action
        // enqueueing is documented as thread-safe). A plain read/compare/write
        // could hand two concurrent callers the same millisecond id; the CAS
        // loop keeps the shared counter monotonic.
        var candidate = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        while (true)
        {
            var observed = Interlocked.Read(ref _lastAutoSaveId);
            var next = candidate > observed ? candidate : observed + 1;
            if (Interlocked.CompareExchange(ref _lastAutoSaveId, next, observed) == observed)
                return next.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <inheritdoc/>
    public void SetContinueTarget(string saveId)
    {
        owner.ThrowIfShutdown();
        SavePathLayout.ValidateSaveId(saveId, nameof(saveId));
        EnsureNoCaseVariantSlot(saveId);
        owner._systemRun.SetActiveSaveSlot(saveId);
    }

    /// <inheritdoc/>
    public void RequestSwitchForegroundLevel(string newLevelId) =>
        RequestForegroundChange(newLevelId, swap: false);

    /// <inheritdoc/>
    public void RequestSwapForegroundLevel(string newLevelId) =>
        RequestForegroundChange(newLevelId, swap: true);

    private void RequestForegroundChange(string newLevelId, bool swap)
    {
        owner.ThrowIfShutdown();
        if (string.IsNullOrWhiteSpace(newLevelId))
            throw new ArgumentException(
                "New level id cannot be null or whitespace.", nameof(newLevelId));
        SavePathLayout.ValidateLevelId(newLevelId, nameof(newLevelId));

        // A level switch persists the foreground state and progress to disk,
        // so it is tracked as a pending persistence request like save/load.
        // It also runs under the lifecycle-workflow guard: the switch tears
        // down and mounts the foreground session, and a hook firing inside it
        // (persist/quit/AfterLoad) must not tear that workflow down through
        // SndContext.Shutdown.
        owner.EnqueueTrackedSystemDeferred(() =>
        {
            owner.BeginWorkflow();
            try
            {
                var progress = owner.EnsureProgressRun();
                if (swap)
                    progress.SwapForeground(newLevelId);
                else
                    progress.SwitchForeground(newLevelId);
            }
            finally
            {
                owner.EndWorkflow();
            }
        }, owner.NotifyForegroundTransitionCompleted);
    }

    /// <summary>
    ///     Snapshots <c>current/extra/</c> and journals rollback intent before
    ///     <c>BeforeSave</c> hooks mutate archive files, so a throwing hook,
    ///     invalid display-metadata contributor, pre-write validation error,
    ///     disk-full error during rollback, or process crash cannot leave
    ///     partially mutated archive files exposed.
    /// </summary>
    private sealed class ExtraDirectoryTransaction
    {
        private readonly SaveFileHandle _handle;
        private readonly SndContextArchiveFileAccess _archiveAccess;
        private readonly ILogger _logger;
        private readonly string _extraRel;
        private readonly string _extraAbs;
        private readonly string _backupAbs;
        private readonly string _rollbackMarkerAbs;
        private readonly bool _hadExtraDirectory;
        private bool _backupCreated;
        private bool _markerWritten;
        private bool _scopeActive;

        private ExtraDirectoryTransaction(
            SaveFileHandle handle,
            SndContextArchiveFileAccess archiveAccess,
            ILogger logger,
            string extraRel,
            string extraAbs,
            string backupAbs,
            string rollbackMarkerAbs,
            bool hadExtraDirectory)
        {
            _handle = handle;
            _archiveAccess = archiveAccess;
            _logger = logger;
            _extraRel = extraRel;
            _extraAbs = extraAbs;
            _backupAbs = backupAbs;
            _rollbackMarkerAbs = rollbackMarkerAbs;
            _hadExtraDirectory = hadExtraDirectory;
            _scopeActive = true;
            _archiveAccess.EnterExtraTransaction(
                hadExtraDirectory ? EnsureBackupAndRestoreMarkerWritten : EnsureDeleteMarkerWritten);
        }

        public static ExtraDirectoryTransaction? Begin(
            ISaveStorageService storageService,
            SndContextArchiveFileAccess archiveAccess,
            ILogger logger)
        {
            if (storageService is not DefaultSaveStorageService defaultStorage)
                return null;

            var handle = defaultStorage.Handle;
            var currentRel = handle.PathPolicy.GetCurrentDirectory();
            var extraRel = handle.PathPolicy.GetExtraDirectory(currentRel);
            var extraAbs = handle.GetAbsolutePath(extraRel);
            var backupAbs = handle.GetAbsolutePath(DefaultSaveStorageService.ExtraSaveTxBackupDirName);
            var rollbackMarkerAbs = handle.GetAbsolutePath(DefaultSaveStorageService.ExtraSaveTxRollbackMarkerName);

            // First finish any rollback interrupted during an earlier failed save
            // so torn current/extra/ mutations are replaced by the preserved
            // pre-save copy before starting a fresh transaction.
            DefaultSaveStorageService.RecoverPendingExtraRollback(handle);

            // Any backup remaining without a rollback marker is a leftover from
            // a committed save's cleanup failure or an aborted lazy backup and
            // must be discarded unconditionally rather than injected into extra/.
            if (handle.MetaAccess.DirectoryExists(backupAbs))
                handle.MetaAccess.DeleteDirectory(backupAbs);

            var hadExtra = handle.MetaAccess.DirectoryExists(extraAbs);
            return new ExtraDirectoryTransaction(
                handle, archiveAccess, logger, extraRel, extraAbs, backupAbs, rollbackMarkerAbs, hadExtra);
        }

        private void EnsureBackupAndRestoreMarkerWritten()
        {
            if (_markerWritten)
                return;

            try
            {
                _handle.MetaAccess.CreateDirectory(_backupAbs);
                foreach (var srcFileAbs in _handle.MetaAccess.EnumerateFiles(_extraAbs, "*", true))
                {
                    var relFromRoot = _handle.GetRelativePath(srcFileAbs);
                    var relFromExtra = SavePathLayout.StripPathPrefix(relFromRoot, _extraRel);
                    var dstRel = SavePathLayout.Combine(
                        DefaultSaveStorageService.ExtraSaveTxBackupDirName, relFromExtra);
                    var dstAbs = _handle.GetAbsolutePath(dstRel);
                    _handle.EnsureParentDirectory(dstRel);
                    _handle.MetaAccess.Copy(srcFileAbs, dstAbs, true);
                }

                // Journal rollback intent BEFORE the first BeforeSave archive mutation
                // so a crash or disk-full error during Rollback() still leaves the
                // recovery marker durably paired with the intact backup.
                _handle.EnsureParentDirectory(DefaultSaveStorageService.ExtraSaveTxRollbackMarkerName);
                using var restoreMarker = DataSourceNode.CreateString("restore");
                _handle.IoGateway.WriteTree(
                    _rollbackMarkerAbs,
                    restoreMarker,
                    overwrite: true);
                _backupCreated = true;
                _markerWritten = true;
            }
            catch
            {
                // current/extra/ has not been modified yet; delete marker first
                // (if written), then delete partial backup only when marker is gone.
                try
                {
                    if (_handle.MetaAccess.FileExists(_rollbackMarkerAbs))
                        _handle.MetaAccess.Delete(_rollbackMarkerAbs);
                }
                catch (Exception cleanupEx)
                {
                    _logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                        new LogMessageBuilder()
                            .AddContext("markerPath", _rollbackMarkerAbs)
                            .Build($"Failed to clean up extra-directory rollback marker: {cleanupEx.Message}"));
                }

                try
                {
                    if (!_handle.MetaAccess.FileExists(_rollbackMarkerAbs)
                        && _handle.MetaAccess.DirectoryExists(_backupAbs))
                        _handle.MetaAccess.DeleteDirectory(_backupAbs);
                }
                catch (Exception cleanupEx)
                {
                    _logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                        new LogMessageBuilder()
                            .AddContext("backupPath", _backupAbs)
                            .Build($"Failed to clean up partial extra-directory backup: {cleanupEx.Message}"));
                }

                throw;
            }
        }

        private void EnsureDeleteMarkerWritten()
        {
            if (_markerWritten)
                return;

            try
            {
                _handle.EnsureParentDirectory(DefaultSaveStorageService.ExtraSaveTxRollbackMarkerName);
                using var deleteMarker = DataSourceNode.CreateString("delete");
                _handle.IoGateway.WriteTree(
                    _rollbackMarkerAbs,
                    deleteMarker,
                    overwrite: true);
                _markerWritten = true;
            }
            catch
            {
                // current/extra/ has not been created yet; remove any truncated
                // 0-byte marker left by a failed write/flush so subsequent reads
                // do not trip on a corrupt empty rollback marker.
                try
                {
                    if (_handle.MetaAccess.FileExists(_rollbackMarkerAbs))
                        _handle.MetaAccess.Delete(_rollbackMarkerAbs);
                }
                catch (Exception cleanupEx)
                {
                    _logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                        new LogMessageBuilder()
                            .AddContext("markerPath", _rollbackMarkerAbs)
                            .Build($"Failed to clean up partial extra-directory rollback marker: {cleanupEx.Message}"));
                }

                throw;
            }
        }

        public void DisarmRollbackMarker()
        {
            if (!_markerWritten)
                return;

            if (_handle.MetaAccess.FileExists(_rollbackMarkerAbs))
                _handle.MetaAccess.Delete(_rollbackMarkerAbs);
            _markerWritten = false;
        }

        public void Commit(ILogger logger)
        {
            TryDeleteRollbackMarkerThenBackup(logger);
            EndScope();
        }

        public void Rollback(bool wroteToCurrent, ILogger logger)
        {
            try
            {
                // Only skip rollback when THIS save actually wrote into current/
                // and left an active write-in-progress marker there; a stale marker
                // from an earlier interrupted save must never block rolling back
                // BeforeSave archive mutations when pre-write validation or hashing failed.
                if (wroteToCurrent)
                {
                    var currentRel = _handle.PathPolicy.GetCurrentDirectory();
                    var markerAbs = _handle.GetAbsolutePath(_handle.PathPolicy.GetWriteInProgressMarker(currentRel));
                    if (_handle.MetaAccess.FileExists(markerAbs))
                    {
                        TryDeleteRollbackMarkerThenBackup(logger);
                        return;
                    }
                }

                if (!_markerWritten && !_backupCreated)
                {
                    // BeforeSave never mutated current/extra/ through ArchiveFileAccess
                    // (or lazy backup failed before touching current/extra/).
                    if (_hadExtraDirectory
                        || (!_handle.MetaAccess.DirectoryExists(_extraAbs)
                            && !_handle.MetaAccess.DirectoryExists(_backupAbs)))
                        return;
                }

                try
                {
                    // Marker is normally written before BeforeSave touches current/extra/;
                    // ensure it exists as defense-in-depth if extra/ was created out-of-band.
                    if (!_handle.MetaAccess.FileExists(_rollbackMarkerAbs))
                    {
                        _handle.EnsureParentDirectory(DefaultSaveStorageService.ExtraSaveTxRollbackMarkerName);
                        using var fallbackMarker = DataSourceNode.CreateString(_hadExtraDirectory ? "restore" : "delete");
                        _handle.IoGateway.WriteTree(
                            _rollbackMarkerAbs,
                            fallbackMarker,
                            overwrite: true);
                    }

                    DefaultSaveStorageService.RecoverPendingExtraRollback(_handle);
                    _markerWritten = false;
                }
                catch (Exception ex)
                {
                    // Preserve _backupAbs and _rollbackMarkerAbs when rollback fails:
                    // they are the authoritative pre-save recovery record until the
                    // next ArchiveFileAccess call, save, or DeleteCurrentDirectory.
                    logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                        new LogMessageBuilder()
                            .AddContext("extraPath", _extraAbs)
                            .AddContext("backupPath", _backupAbs)
                            .Build($"Failed to roll back current/extra/ after failed save; backup preserved: {ex.Message}"));
                }
            }
            finally
            {
                EndScope();
            }
        }

        public void EndScope()
        {
            if (!_scopeActive)
                return;
            _scopeActive = false;
            _archiveAccess.ExitExtraTransaction();
        }

        private void TryDeleteRollbackMarkerThenBackup(ILogger logger)
        {
            // Always delete the rollback marker BEFORE deleting the backup
            // directory so a transient delete failure never leaves a "restore"
            // marker pointing at a deleted backup.
            try
            {
                if (_handle.MetaAccess.FileExists(_rollbackMarkerAbs))
                    _handle.MetaAccess.Delete(_rollbackMarkerAbs);
                _markerWritten = false;
            }
            catch (Exception ex)
            {
                logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                    new LogMessageBuilder()
                        .AddContext("markerPath", _rollbackMarkerAbs)
                        .Build($"Failed to clean up extra-directory rollback marker: {ex.Message}"));
                return;
            }

            try
            {
                if (_handle.MetaAccess.DirectoryExists(_backupAbs))
                    _handle.MetaAccess.DeleteDirectory(_backupAbs);
            }
            catch (Exception ex)
            {
                logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                    new LogMessageBuilder()
                        .AddContext("backupPath", _backupAbs)
                        .Build($"Failed to clean up extra-directory backup: {ex.Message}"));
            }
        }
    }
}
