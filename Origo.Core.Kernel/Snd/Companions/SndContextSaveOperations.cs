using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;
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
        CollectCompletionHandlers(SaveCompleted, nameof(SaveCompleted), saveId, ref failures);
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
            ExtraDirectoryTransaction extraTx = default;
            var wroteToCurrent = false;
            var committed = false;
            try
            {
                var progressRun = owner.EnsureProgressRun();
                extraTx = ExtraDirectoryTransaction.Begin(owner.StorageService, owner.Runtime.Logger);
                payload = progressRun.BuildSavePayload(newSaveId, owner._saveMetaContributors);
                if (owner.StorageService is DefaultSaveStorageService defaultStorage)
                {
                    defaultStorage.WriteSavePayloadToCurrentThenSnapshot(
                        payload, newSaveId, owner.Runtime.Logger, out wroteToCurrent);
                }
                else
                {
                    owner.StorageService.WriteSavePayloadToCurrentThenSnapshot(
                        payload, newSaveId, owner.Runtime.Logger);
                }

                // Mark committed immediately once the snapshot and current/
                // write succeeded: any later failure in backup cleanup or
                // SetActiveSaveSlot must never roll back committed current/extra/.
                committed = true;
                extraTx.Commit(owner.Runtime.Logger);

                progressRun.SetSaveId(newSaveId);
                owner._systemRun.SetActiveSaveSlot(newSaveId);
            }
            finally
            {
                if (!committed)
                    extraTx.Rollback(wroteToCurrent, owner.Runtime.Logger);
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
    ///     Snapshots <c>current/extra/</c> before <c>BeforeSave</c> hooks execute
    ///     so a throwing hook, invalid display-metadata contributor, or pre-write
    ///     validation error cannot leave partially mutated archive files behind.
    /// </summary>
    private readonly struct ExtraDirectoryTransaction
    {
        private const string _backupDirName = ".extra_save_tx_bak";
        private readonly SaveFileHandle? _handle;
        private readonly string? _extraAbs;
        private readonly string? _backupAbs;
        private readonly bool _hadExtraDirectory;

        private ExtraDirectoryTransaction(
            SaveFileHandle handle,
            string extraAbs,
            string backupAbs,
            bool hadExtraDirectory)
        {
            _handle = handle;
            _extraAbs = extraAbs;
            _backupAbs = backupAbs;
            _hadExtraDirectory = hadExtraDirectory;
        }

        public static ExtraDirectoryTransaction Begin(ISaveStorageService storageService, ILogger logger)
        {
            if (storageService is not DefaultSaveStorageService defaultStorage)
                return default;

            var handle = defaultStorage.Handle;
            var currentRel = handle.PathPolicy.GetCurrentDirectory();
            var extraRel = handle.PathPolicy.GetExtraDirectory(currentRel);
            var extraAbs = handle.GetAbsolutePath(extraRel);
            var backupAbs = handle.GetAbsolutePath(_backupDirName);

            var hadExtra = handle.MetaAccess.DirectoryExists(extraAbs);
            if (handle.MetaAccess.DirectoryExists(backupAbs))
            {
                if (!hadExtra)
                {
                    // A prior failed rollback preserved backupAbs as the sole
                    // intact pre-save copy of current/extra/; restore it before
                    // starting a fresh save transaction instead of wiping it.
                    handle.EnsureParentDirectory(extraRel);
                    handle.MetaAccess.Rename(backupAbs, extraAbs);
                    hadExtra = true;
                }
                else
                {
                    handle.MetaAccess.DeleteDirectory(backupAbs);
                }
            }

            if (hadExtra)
            {
                try
                {
                    handle.MetaAccess.CreateDirectory(backupAbs);
                    foreach (var srcFileAbs in handle.MetaAccess.EnumerateFiles(extraAbs, "*", true))
                    {
                        var relFromRoot = handle.GetRelativePath(srcFileAbs);
                        var relFromExtra = SavePathLayout.StripPathPrefix(relFromRoot, extraRel);
                        var dstRel = SavePathLayout.Combine(_backupDirName, relFromExtra);
                        var dstAbs = handle.GetAbsolutePath(dstRel);
                        handle.EnsureParentDirectory(dstRel);
                        handle.MetaAccess.Copy(srcFileAbs, dstAbs, true);
                    }
                }
                catch
                {
                    try
                    {
                        if (handle.MetaAccess.DirectoryExists(backupAbs))
                            handle.MetaAccess.DeleteDirectory(backupAbs);
                    }
                    catch (Exception cleanupEx)
                    {
                        logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                            new LogMessageBuilder()
                                .AddContext("backupPath", backupAbs)
                                .Build($"Failed to clean up partial extra-directory backup: {cleanupEx.Message}"));
                    }

                    throw;
                }
            }

            return new ExtraDirectoryTransaction(handle, extraAbs, backupAbs, hadExtra);
        }

        public void Commit(ILogger logger)
        {
            if (_handle is null || _backupAbs is null)
                return;
            TryDeleteBackup(logger);
        }

        public void Rollback(bool wroteToCurrent, ILogger logger)
        {
            if (_handle is null || _extraAbs is null || _backupAbs is null)
                return;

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
                    TryDeleteBackup(logger);
                    return;
                }
            }

            try
            {
                if (_handle.MetaAccess.DirectoryExists(_extraAbs))
                    _handle.MetaAccess.DeleteDirectory(_extraAbs);

                if (_hadExtraDirectory && _handle.MetaAccess.DirectoryExists(_backupAbs))
                    _handle.MetaAccess.Rename(_backupAbs, _extraAbs);
            }
            catch (Exception ex)
            {
                // Preserve _backupAbs when rollback fails: it is the only
                // intact pre-save copy of current/extra/ (matching
                // SaveAtomicWriter.SwapSnapshotDirectory).
                logger.Log(LogLevel.Warning, nameof(SndContextSaveOperations),
                    new LogMessageBuilder()
                        .AddContext("extraPath", _extraAbs)
                        .AddContext("backupPath", _backupAbs)
                        .Build($"Failed to roll back current/extra/ after failed save; backup preserved: {ex.Message}"));
            }
        }

        private void TryDeleteBackup(ILogger logger)
        {
            try
            {
                if (_handle!.MetaAccess.DirectoryExists(_backupAbs!))
                    _handle.MetaAccess.DeleteDirectory(_backupAbs!);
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
