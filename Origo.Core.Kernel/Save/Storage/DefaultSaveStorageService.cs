using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Save.Meta;

namespace Origo.Core.Save.Storage;

/// <summary>
///     Default implementation of <see cref="ISaveStorageService" />.
///     Holds I/O dependencies through a single <see cref="SaveFileHandle" />
///     and delegates to <see cref="SavePayloadWriter" /> /
///     <see cref="SavePayloadReader" /> / <see cref="SaveStorageFacade" />,
///     freeing callers from repeating I/O parameter passing.
/// </summary>
internal sealed class DefaultSaveStorageService : ISaveStorageService
{
    internal const string ExtraSaveTxBackupDirName = ".extra_save_tx_bak";
    internal const string ExtraSaveTxRollbackMarkerName = ".extra_save_tx_rollback";

    private readonly SaveFileHandle _handle;

    internal SaveFileHandle Handle => _handle;

    internal static void RecoverPendingExtraRollback(SaveFileHandle handle) =>
        RecoverPendingExtraRollback(
            handle.IoGateway,
            handle.MetaAccess,
            handle.PathResolver,
            handle.SaveRootPath,
            handle.PathPolicy);

    internal static void RecoverPendingExtraRollback(
        IDataSourceIoGateway ioGateway,
        IFileMetaAccess metaAccess,
        IPathResolver pathResolver,
        string saveRootPath,
        ISavePathPolicy pathPolicy)
    {
        var rollbackMarkerAbs = pathResolver.CombinePath(saveRootPath, ExtraSaveTxRollbackMarkerName);
        if (!metaAccess.FileExists(rollbackMarkerAbs))
            return;

        string mode;
        using (var markerNode = ioGateway.ReadTree(rollbackMarkerAbs))
            mode = markerNode.AsString().Trim();

        var isRestore = string.Equals(mode, "restore", StringComparison.Ordinal);
        var isDelete = string.Equals(mode, "delete", StringComparison.Ordinal);
        if (!isRestore && !isDelete)
            throw new InvalidOperationException(
                $"Corrupt extra-directory rollback marker '{rollbackMarkerAbs}' with unexpected mode '{mode}'. " +
                "Preserving current/extra/ and backup directory for manual inspection.");

        var currentRel = pathPolicy.GetCurrentDirectory();
        var extraRel = pathPolicy.GetExtraDirectory(currentRel);
        var extraAbs = pathResolver.CombinePath(saveRootPath, extraRel);
        var backupAbs = pathResolver.CombinePath(saveRootPath, ExtraSaveTxBackupDirName);

        if (isRestore)
        {
            if (metaAccess.DirectoryExists(backupAbs))
            {
                if (metaAccess.DirectoryExists(extraAbs))
                    metaAccess.DeleteDirectory(extraAbs);

                var parent = pathResolver.GetParentDirectory(extraAbs);
                if (!string.IsNullOrEmpty(parent) && !metaAccess.DirectoryExists(parent))
                    metaAccess.CreateDirectory(parent);
                metaAccess.Rename(backupAbs, extraAbs);
            }
            else if (!metaAccess.DirectoryExists(extraAbs))
            {
                throw new InvalidOperationException(
                    $"Pending extra-directory rollback marker '{rollbackMarkerAbs}' requested restore, " +
                    $"but neither backup '{backupAbs}' nor '{extraAbs}' exists.");
            }
            // If backupAbs is already gone and extraAbs exists, the prior rename
            // succeeded before marker deletion failed; preserve extraAbs and
            // finish removing the marker below.
        }
        else
        {
            if (metaAccess.DirectoryExists(extraAbs))
                metaAccess.DeleteDirectory(extraAbs);
            if (metaAccess.DirectoryExists(backupAbs))
                metaAccess.DeleteDirectory(backupAbs);
        }

        if (metaAccess.FileExists(rollbackMarkerAbs))
            metaAccess.Delete(rollbackMarkerAbs);
    }

    internal bool HasCaseVariantSlot(string saveId) =>
        SaveStorageFacade.HasCaseVariantSlot(_handle, saveId);

    private void EnsureNoCaseVariantSlot(string saveId)
    {
        if (SaveStorageFacade.HasCaseVariantSlot(_handle, saveId))
            throw new ArgumentException(
                $"Save id '{saveId}' differs only by case from a legacy slot. " +
                "Rename the legacy slot to the lowercase id before using it; " +
                "mixed-case ids alias the same directory on case-insensitive file systems.",
                nameof(saveId));
    }

    public DefaultSaveStorageService(
        IFileMetaAccess metaAccess,
        IDataSourceIoGateway ioGateway,
        IPathResolver pathResolver,
        string saveRootPath,
        ISavePathPolicy? pathPolicy = null)
    {
        SaveFileHandle.ValidateRootPath(saveRootPath, nameof(saveRootPath),
            "Save root path cannot be null or whitespace.");
        _handle = new SaveFileHandle(metaAccess, ioGateway, pathResolver, saveRootPath, pathPolicy);
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> EnumerateSaveIds() =>
        SaveStorageFacade.EnumerateSaveIds(_handle);

    /// <inheritdoc/>
    public IReadOnlyList<SaveMetaDataEntry> EnumerateSavesWithMetaData() =>
        SaveStorageFacade.EnumerateSavesWithMetaData(_handle);

    /// <inheritdoc/>
    public void DeleteSave(string saveId)
    {
        EnsureNoCaseVariantSlot(saveId);
        SaveStorageFacade.DeleteSave(_handle, saveId);
    }

    /// <summary>
    ///     Writes a payload to current/ without touching .payload.sha: this
    ///     is the load-recovery path, where the snapshot that follows is
    ///     deduplicated via the idempotent-skip hash written by
    ///     <see cref="WriteSavePayloadToCurrentThenSnapshot" />. A recovery
    ///     write has no idempotency contract of its own.
    /// </summary>
    public void WriteSavePayloadToCurrent(SaveGamePayload payload) =>
        SavePayloadWriter.WriteToCurrent(_handle, payload);

    /// <inheritdoc/>
    public void WriteSavePayloadToCurrentThenSnapshot(
        SaveGamePayload payload,
        string newSaveId,
        ILogger logger) =>
        WriteSavePayloadToCurrentThenSnapshot(payload, newSaveId, logger, out _);

    internal void WriteSavePayloadToCurrentThenSnapshot(
        SaveGamePayload payload,
        string newSaveId,
        ILogger logger,
        out bool wroteToCurrent,
        bool skipPendingExtraRecovery = false,
        Action? onWriteStarted = null)
    {
        wroteToCurrent = false;
        ArgumentNullException.ThrowIfNull(logger);
        EnsureNoCaseVariantSlot(newSaveId);
        SaveStorageFacade.ValidateWriteTargetAndPayload(payload, newSaveId);
        if (!skipPendingExtraRecovery)
            RecoverPendingExtraRollback(_handle);
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(
            _handle, payload, newSaveId, logger, out wroteToCurrent, onWriteStarted);
    }

    /// <inheritdoc/>
    public void WriteLevelPayloadOnlyToCurrent(LevelPayload levelPayload)
    {
        ArgumentNullException.ThrowIfNull(levelPayload);
        SavePathLayout.ValidateLevelId(levelPayload.LevelId, nameof(levelPayload));
        SavePayloadWriter.ValidateLevelPayloadNodes(levelPayload);

        var currentRel = _handle.PathPolicy.GetCurrentDirectory();
        SavePayloadWriter.EnsureNoCaseVariantLevelDirectory(_handle, currentRel, levelPayload.LevelId);
        SavePayloadWriter.ThrowIfInterruptedWriteMarkerExists(_handle, currentRel);
        var markerAbs = SavePayloadWriter.WriteCheckpointMarker(_handle, currentRel);

        // If the write throws, the marker is intentionally left on disk so
        // that readers reject the partially written level checkpoint.
        SavePayloadWriter.InvalidateCurrentPayloadSha(_handle, currentRel);
        SavePayloadWriter.WriteLevelPayloadOnly(_handle, currentRel, levelPayload, overwrite: true);

        _handle.MetaAccess.Delete(markerAbs);
    }

    /// <inheritdoc/>
    public void WriteProgressOnlyToCurrent(
        DataSourceNode progressNode,
        DataSourceNode progressStateMachinesNode) => SavePayloadWriter.WriteProgressOnlyToCurrent(_handle, progressNode, progressStateMachinesNode, overwrite: true);

    /// <inheritdoc/>
    public SaveGamePayload ReadSavePayloadFromSnapshot(
        string saveId,
        string activeLevelId)
    {
        EnsureNoCaseVariantSlot(saveId);
        return SaveStorageFacade.ReadSavePayloadFromSnapshot(_handle, saveId, activeLevelId);
    }

    internal SaveGamePayload ReadSavePayloadFromSnapshot(
        string saveId,
        Func<DataSourceNode, string> resolveActiveLevelId)
    {
        EnsureNoCaseVariantSlot(saveId);
        return SaveStorageFacade.ReadSavePayloadFromSnapshot(_handle, saveId, resolveActiveLevelId);
    }

    /// <summary>
    ///     Writes the payload to <c>current/</c> and restores <c>extra/</c>
    ///     under a single continuous <c>.write_in_progress</c> marker so an
    ///     interrupted extra-file copy leaves <c>current/</c> visibly marked
    ///     as incomplete.
    /// </summary>
    internal void WriteSavePayloadAndRestoreExtraToCurrent(
        SaveGamePayload payload,
        ISaveStorageService sourceStorage,
        string sourceSaveId)
    {
        var currentRel = _handle.PathPolicy.GetCurrentDirectory();
        var markerAbs = _handle.GetAbsolutePath(_handle.PathPolicy.GetWriteInProgressMarker(currentRel));

        SavePayloadWriter.WriteToCurrent(_handle, payload, keepTransactionMarker: true);
        if (ReferenceEquals(sourceStorage, this))
            RestoreExtraFilesFromSnapshot(sourceSaveId);
        else
            RestoreExtraFilesFromSnapshot(sourceStorage, sourceSaveId);

        if (_handle.MetaAccess.FileExists(markerAbs))
            _handle.MetaAccess.Delete(markerAbs);
    }

    /// <inheritdoc/>
    public DataSourceNode? ReadProgressNodeFromSnapshot(string saveId)
    {
        EnsureNoCaseVariantSlot(saveId);
        return SaveStorageFacade.ReadProgressNodeFromSnapshot(_handle, saveId);
    }

    /// <inheritdoc/>
    public LevelPayload? TryReadLevelPayloadFromCurrent(string levelId) => SavePayloadReader.TryReadLevelPayloadFromCurrent(_handle, levelId);

    /// <inheritdoc/>
    public LevelPayload? TryReadLevelPayloadFromSnapshot(string saveId, string levelId)
    {
        EnsureNoCaseVariantSlot(saveId);
        return SaveStorageFacade.TryReadLevelPayloadFromSnapshot(_handle, saveId, levelId);
    }

    /// <inheritdoc/>
    public LevelPayload? ResolveLevelPayload(string saveId, string levelId)
    {
        var fromCurrent = TryReadLevelPayloadFromCurrent(levelId);
        if (fromCurrent is not null)
            return fromCurrent;
        return TryReadLevelPayloadFromSnapshot(saveId, levelId);
    }

    /// <inheritdoc/>
    public void SnapshotCurrentToSave(string newSaveId)
    {
        EnsureNoCaseVariantSlot(newSaveId);
        RecoverPendingExtraRollback(_handle);
        SaveStorageFacade.SnapshotCurrentToSave(_handle, newSaveId);
    }

    /// <inheritdoc/>
    public void DeleteCurrentDirectory()
    {
        var currentRel = _handle.PathPolicy.GetCurrentDirectory();
        var currentAbs = _handle.GetAbsolutePath(currentRel);
        if (_handle.MetaAccess.DirectoryExists(currentAbs))
            _handle.MetaAccess.DeleteDirectory(currentAbs);

        ClearExtraTransactionArtifacts();
    }

    /// <inheritdoc/>
    public void RestoreExtraFilesFromSnapshot(string saveId)
    {
        EnsureNoCaseVariantSlot(saveId);
        ClearExtraTransactionArtifacts();
        var extraDirectoryName = GetExtraDirectoryName(_handle);
        SaveStorageFacade.CopyDirectoryFromSnapshot(
            _handle, saveId, extraDirectoryName, _handle, extraDirectoryName);
    }

    /// <inheritdoc/>
    public void RestoreExtraFilesFromSnapshot(
        ISaveStorageService sourceStorage,
        string saveId)
    {
        ArgumentNullException.ThrowIfNull(sourceStorage);
        if (sourceStorage is not DefaultSaveStorageService source)
            throw new InvalidOperationException(
                "DefaultSaveStorageService can only restore extra files from another " +
                "DefaultSaveStorageService. Custom storage services must be paired with a " +
                "custom destination implementation that understands their snapshot layout.");

        EnsureNoCaseVariantSlot(saveId);
        source.EnsureNoCaseVariantSlot(saveId);
        ClearExtraTransactionArtifacts();
        SaveStorageFacade.CopyDirectoryFromSnapshot(
            source.Handle,
            saveId,
            GetExtraDirectoryName(source.Handle),
            _handle,
            GetExtraDirectoryName(_handle));
    }

    private void ClearExtraTransactionArtifacts()
    {
        // Delete the rollback marker first so a failure while deleting the
        // backup directory cannot leave an active marker pointing at a missing backup.
        var rollbackMarkerAbs = _handle.GetAbsolutePath(ExtraSaveTxRollbackMarkerName);
        if (_handle.MetaAccess.FileExists(rollbackMarkerAbs))
            _handle.MetaAccess.Delete(rollbackMarkerAbs);

        var extraBackupAbs = _handle.GetAbsolutePath(ExtraSaveTxBackupDirName);
        if (_handle.MetaAccess.DirectoryExists(extraBackupAbs))
            _handle.MetaAccess.DeleteDirectory(extraBackupAbs);
    }

    private static string GetExtraDirectoryName(SaveFileHandle handle)
    {
        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        return SavePathLayout.StripPathPrefix(
            handle.PathPolicy.GetExtraDirectory(currentRel), currentRel);
    }
}
