using System;
using System.Collections.Generic;
using System.Diagnostics;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Save.Meta;

namespace Origo.Core.Save.Storage;

/// <summary>
///     Save I/O orchestration layer: enumeration, read/write orchestration,
///     and snapshot copying. Pure orchestration logic delegates file parsing
///     to <see cref="SavePayloadReader" />, serialization to
///     <see cref="SavePayloadWriter" />, and atomic writes to
///     <see cref="SaveAtomicWriter" />.
/// </summary>
internal static class SaveStorageFacade
{
    public const string SaveDirectoryPrefix = "save_";

    /// <summary>Suffix of the staging directory used during snapshot writes.</summary>
    public const string SaveTempDirectorySuffix = ".tmp";

    /// <summary>Suffix of the backup directory kept while swapping a snapshot.</summary>
    public const string SaveBackupDirectorySuffix = ".bak";

    public static IReadOnlyList<string> EnumerateSaveIds(SaveFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);

        if (!handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
            return [];

        RecoverInterruptedSnapshots(handle);

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in handle.PathPolicy.EnumerateSaveIds(handle.MetaAccess, handle.SaveRootPath))
        {
            if (string.IsNullOrWhiteSpace(id))
                continue;

            // A stray directory can contain characters that are not legal in
            // a save id. Skip it instead of failing listing/metadata for every
            // valid slot; suffix-ending directories are atomic-write remnants
            // and are never user slots.
            try
            {
                SavePathLayout.ValidateSaveId(id, nameof(id));
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (!seen.Add(id))
                continue;

            var saveRel = handle.PathPolicy.GetSaveDirectory(id);
            if (handle.MetaAccess.DirectoryExists(handle.GetAbsolutePath(saveRel)))
                result.Add(id);
        }

        result.Sort(StringComparer.Ordinal);
        return result;
    }

    /// <summary>
    ///     Recover the crash window between the two renames in
    ///     <see cref="SaveAtomicWriter.SwapSnapshotDirectory" />: when the real
    ///     slot is missing but a complete <c>.bak</c> snapshot exists, restore
    ///     the backup as the real slot. Incomplete backups are left untouched
    ///     and are never enumerated as slots; a backup that is complete except
    ///     for a legacy level-directory name is reported as an actionable
    ///     migration failure by the snapshot read entry points.
    /// </summary>
    internal static void RecoverInterruptedSnapshots(SaveFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
            return;

        foreach (var (saveId, backupRel) in handle.PathPolicy.EnumerateInterruptedSnapshots(
                     handle.MetaAccess, handle.SaveRootPath))
            RecoverInterruptedSnapshot(handle, saveId, backupRel);
    }

    private static bool MatchesSaveRemnantSuffix(string leaf, string saveRel, string suffix) =>
        leaf.Length == saveRel.Length + suffix.Length
        && leaf.StartsWith(saveRel, StringComparison.Ordinal)
        && leaf.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);

    private static List<string> FindMatchingBackupCandidates(
        SaveFileHandle handle,
        string saveId,
        string? policyDiscoveredRel)
    {
        var saveRel = handle.PathPolicy.GetSaveDirectory(saveId);
        var standardBackupRel = saveRel + SaveBackupDirectorySuffix;
        var candidates = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void AddIfNew(string rel)
        {
            if (seen.Add(rel))
                candidates.Add(rel);
        }

        // Prefer the canonical lowercase backup suffix first, then the policy-
        // discovered path, then any remaining case-variant '.bak' siblings
        // matching the exact slot directory name (never matching a differently
        // cased legacy save id) so an incomplete '.BAK' cannot shadow a complete
        // '.bak' on case-sensitive file systems.
        if (handle.MetaAccess.DirectoryExists(handle.GetAbsolutePath(standardBackupRel)))
            AddIfNew(standardBackupRel);

        if (!string.IsNullOrEmpty(policyDiscoveredRel))
            AddIfNew(policyDiscoveredRel);

        if (handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
        {
            var dirs = new List<string>(handle.MetaAccess.EnumerateDirectories(handle.SaveRootPath));
            dirs.Sort(StringComparer.Ordinal);
            foreach (var dir in dirs)
            {
                var leaf = SaveFileHandle.GetLeafDirectoryName(dir);
                if (MatchesSaveRemnantSuffix(leaf, saveRel, SaveBackupDirectorySuffix))
                    AddIfNew(leaf);
            }
        }

        return candidates;
    }

    /// <summary>
    ///     Read-entry recovery: promote a complete backup; report the legacy
    ///     level-directory migration failure when that naming is the only
    ///     reason the backup cannot be promoted; otherwise leave the
    ///     incomplete backup untouched so the strict read reports the missing
    ///     payload.
    /// </summary>
    private static void RecoverInterruptedSnapshot(SaveFileHandle handle, string saveId)
    {
        // A missing save root is the normal "no saves yet" state: direct
        // reads must return not-found instead of enumerating a directory that
        // the host has not created yet (Godot throws for a missing directory).
        if (!handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
            return;

        var realRel = handle.PathPolicy.GetSaveDirectory(saveId);
        var realAbs = handle.GetAbsolutePath(realRel);
        if (handle.MetaAccess.DirectoryExists(realAbs))
            return;

        handle.PathPolicy.EnumerateInterruptedSnapshots(
            handle.MetaAccess, handle.SaveRootPath).TryGetValue(saveId, out var policyBackupRel);

        var candidates = FindMatchingBackupCandidates(handle, saveId, policyBackupRel);
        (string BackupRel, SnapshotInspection Inspection)? legacyCandidate = null;

        foreach (var backupRel in candidates)
        {
            var backupAbs = handle.GetAbsolutePath(backupRel);
            if (!handle.MetaAccess.DirectoryExists(backupAbs))
                continue;

            var inspection = InspectSnapshot(handle, backupRel);
            if (inspection.Completeness == SnapshotCompleteness.Complete)
            {
                handle.MetaAccess.Rename(backupAbs, realAbs);
                return;
            }

            if (inspection.Completeness == SnapshotCompleteness.InvalidLevelDirectories && legacyCandidate is null)
                legacyCandidate = (backupRel, inspection);
        }

        if (legacyCandidate is { } legacy)
            throw SavePayloadReader.CreateLegacyLevelDirectoryException(
                $"the interrupted backup '{legacy.BackupRel}' of save '{saveId}'",
                legacy.Inspection.InvalidLevelDirectories);
    }

    /// <summary>
    ///     Enumeration recovery: promote only a complete backup. Discovery
    ///     must stay inert for every incomplete snapshot, including one whose
    ///     only defect is a legacy level-directory name.
    /// </summary>
    private static void RecoverInterruptedSnapshot(
        SaveFileHandle handle,
        string saveId,
        string backupRel)
    {
        var realRel = handle.PathPolicy.GetSaveDirectory(saveId);
        var realAbs = handle.GetAbsolutePath(realRel);
        if (handle.MetaAccess.DirectoryExists(realAbs))
            return;

        foreach (var candidateRel in FindMatchingBackupCandidates(handle, saveId, backupRel))
        {
            var backupAbs = handle.GetAbsolutePath(candidateRel);
            if (!handle.MetaAccess.DirectoryExists(backupAbs))
                continue;

            if (InspectSnapshot(handle, candidateRel).Completeness == SnapshotCompleteness.Complete)
            {
                handle.MetaAccess.Rename(backupAbs, realAbs);
                return;
            }
        }
    }

    private static bool HasSnapshotRootFiles(SaveFileHandle handle, string snapshotRel)
    {
        var progressRel = handle.PathPolicy.GetProgressFile(snapshotRel);
        var stateMachinesRel = handle.PathPolicy.GetProgressStateMachinesFile(snapshotRel);
        return handle.MetaAccess.FileExists(handle.GetAbsolutePath(progressRel))
               && handle.MetaAccess.FileExists(handle.GetAbsolutePath(stateMachinesRel));
    }

    /// <summary>
    ///     Classifies why a snapshot can or cannot be promoted. The read path
    ///     distinguishes a backup whose only defect is a legacy level-directory
    ///     name (actionable migration) from one that is genuinely incomplete
    ///     (generic missing-payload failure), so an incomplete backup is never
    ///     misreported as loadable after a rename.
    /// </summary>
    private static SnapshotInspection InspectSnapshot(SaveFileHandle handle, string snapshotRel)
    {
        if (!HasSnapshotRootFiles(handle, snapshotRel))
            return new SnapshotInspection(SnapshotCompleteness.Incomplete, []);

        var snapshotAbs = handle.GetAbsolutePath(snapshotRel);
        var invalidLevelDirectories = new List<string>();
        var hasCompleteLevel = false;
        var hasIncompleteLevel = false;
        foreach (var levelDir in handle.MetaAccess.EnumerateDirectories(snapshotAbs))
        {
            var levelId = handle.PathPolicy.TryGetLevelIdFromDirectory(levelDir);
            if (levelId is null)
                continue;

            // A legacy level directory is only the sole defect when its
            // payload files are present; renaming an empty or partial
            // directory would not make the backup loadable. Derive the path
            // from the snapshot root and the discovered leaf instead of
            // round-tripping through relative-path extraction: a dot-only or
            // trailing-dots legacy name is a valid POSIX directory and must
            // not trip the traversal guard.
            if (!SavePathLayout.IsValidLevelId(levelId))
            {
                var legacyLevelRel = SavePathLayout.Combine(
                    snapshotRel, SaveFileHandle.GetLeafDirectoryName(levelDir));
                if (HasLevelPayloadFiles(handle, legacyLevelRel))
                    invalidLevelDirectories.Add(SaveFileHandle.GetLeafDirectoryName(levelDir));
                else
                    hasIncompleteLevel = true;
                continue;
            }

            // Round-trip the discovered ID through the policy's canonical
            // level path so the completeness check uses exactly the path the
            // writer would use, not the raw directory leaf.
            var levelRel = handle.PathPolicy.GetLevelDirectory(snapshotRel, levelId);
            if (HasLevelPayloadFiles(handle, levelRel))
                hasCompleteLevel = true;
            else
                hasIncompleteLevel = true;
        }

        if (invalidLevelDirectories.Count > 0 && !hasIncompleteLevel)
            return new SnapshotInspection(
                SnapshotCompleteness.InvalidLevelDirectories, invalidLevelDirectories);
        if (hasCompleteLevel && !hasIncompleteLevel)
            return new SnapshotInspection(SnapshotCompleteness.Complete, []);

        return new SnapshotInspection(SnapshotCompleteness.Incomplete, []);
    }

    private static bool HasLevelPayloadFiles(SaveFileHandle handle, string levelDirectoryRel) =>
        handle.MetaAccess.FileExists(handle.GetAbsolutePath(
            handle.PathPolicy.GetLevelSndSceneFile(levelDirectoryRel)))
        && handle.MetaAccess.FileExists(handle.GetAbsolutePath(
            handle.PathPolicy.GetLevelSessionFile(levelDirectoryRel)))
        && handle.MetaAccess.FileExists(handle.GetAbsolutePath(
            handle.PathPolicy.GetLevelSessionStateMachinesFile(levelDirectoryRel)));

    private enum SnapshotCompleteness
    {
        Complete,
        Incomplete,
        InvalidLevelDirectories
    }

    private sealed record SnapshotInspection(
        SnapshotCompleteness Completeness,
        IReadOnlyList<string> InvalidLevelDirectories);

    /// <summary>
    ///     True when the policy sees a slot whose ID differs from
    ///     <paramref name="saveId" /> only by case. Such a slot was created
    ///     before the lowercase identity rule and would alias the target on a
    ///     case-insensitive file system; callers must ask the user to rename
    ///     the legacy slot instead of silently overwriting or deleting it.
    /// </summary>
    internal static bool HasCaseVariantSlot(SaveFileHandle handle, string saveId)
    {
        ArgumentNullException.ThrowIfNull(handle);
        SavePathLayout.ValidateSaveId(saveId, nameof(saveId));
        if (!handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
            return false;

        foreach (var existing in handle.PathPolicy.EnumerateSaveIds(handle.MetaAccess, handle.SaveRootPath))
        {
            // The policy also returns atomic-write remnants (save_<id>.tmp /
            // .bak). Strip the reserved suffix before the case check: a
            // legacy save_Foo.bak is data that belongs to save id Foo, not to
            // an unrelated id "Foo.bak", and an exact foo.tmp/foo.bak is this
            // target's own recoverable remnant, not a case-variant slot.
            var candidate = existing;
            if (candidate.EndsWith(SaveTempDirectorySuffix, StringComparison.OrdinalIgnoreCase)
                || candidate.EndsWith(SaveBackupDirectorySuffix, StringComparison.OrdinalIgnoreCase))
                candidate = candidate[..^4];

            if (string.Equals(candidate, saveId, StringComparison.Ordinal))
                continue;
            if (string.Equals(candidate, saveId, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static IReadOnlyList<SaveMetaDataEntry> EnumerateSavesWithMetaData(SaveFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);

        var ids = EnumerateSaveIds(handle);
        var list = new List<SaveMetaDataEntry>(ids.Count);
        foreach (var id in ids)
        {
            var saveRel = handle.PathPolicy.GetSaveDirectory(id);
            var metaRel = handle.PathPolicy.GetCustomMetaFile(saveRel);
            var metaAbs = handle.GetAbsolutePath(metaRel);
            var rawMeta = SavePayloadReader.ReadOptionalStringMap(handle, metaAbs) ??
                          new Dictionary<string, string>();

            // Framework-reserved keys (the origo. namespace, e.g. the format
            // version) are internal bookkeeping and are not display metadata.
            var displayMeta = SavePayloadReader.StripFrameworkMetaKeys(rawMeta)
                              ?? new Dictionary<string, string>(StringComparer.Ordinal);

            list.Add(new SaveMetaDataEntry { SaveId = id, MetaData = displayMeta });
        }

        return list;
    }

    public static void DeleteSave(SaveFileHandle handle, string saveId)
    {
        ArgumentNullException.ThrowIfNull(handle);
        SavePathLayout.ValidateSaveId(saveId, nameof(saveId));

        var saveRel = handle.PathPolicy.GetSaveDirectory(saveId);
        var realAbs = handle.GetAbsolutePath(saveRel);
        var standardTempRel = saveRel + SaveTempDirectorySuffix;

        // Clean every backup and temp remnant for this slot — including all
        // case-variant suffixes on POSIX — so no orphaned backup can survive
        // and resurrect the deleted slot on the next enumeration.
        string? discoveredBackupRel = null;
        if (handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
            handle.PathPolicy.EnumerateInterruptedSnapshots(
                handle.MetaAccess, handle.SaveRootPath).TryGetValue(saveId, out discoveredBackupRel);

        var backupAbsList = new List<string>();
        foreach (var candidateRel in FindMatchingBackupCandidates(handle, saveId, discoveredBackupRel))
        {
            var candidateAbs = handle.GetAbsolutePath(candidateRel);
            if (handle.MetaAccess.DirectoryExists(candidateAbs))
                backupAbsList.Add(candidateAbs);
        }

        var tempAbsList = new List<string>();
        var seenTemp = new HashSet<string>(StringComparer.Ordinal);
        var standardTempAbs = handle.GetAbsolutePath(standardTempRel);
        if (handle.MetaAccess.DirectoryExists(standardTempAbs) && seenTemp.Add(standardTempAbs))
            tempAbsList.Add(standardTempAbs);
        if (handle.MetaAccess.DirectoryExists(handle.SaveRootPath))
        {
            foreach (var dir in handle.MetaAccess.EnumerateDirectories(handle.SaveRootPath))
            {
                var leaf = SaveFileHandle.GetLeafDirectoryName(dir);
                if (!MatchesSaveRemnantSuffix(leaf, saveRel, SaveTempDirectorySuffix))
                    continue;
                var candidateAbs = handle.GetAbsolutePath(leaf);
                if (handle.MetaAccess.DirectoryExists(candidateAbs) && seenTemp.Add(candidateAbs))
                    tempAbsList.Add(candidateAbs);
            }
        }

        var hasReal = handle.MetaAccess.DirectoryExists(realAbs);
        if (!hasReal && tempAbsList.Count == 0 && backupAbsList.Count == 0)
            throw new InvalidOperationException($"Save slot '{saveId}' does not exist.");

        // Remove remnants before the visible slot. Recovery promotes a
        // complete .bak whenever the real slot is missing, so deleting the real
        // slot first would let a failed backup cleanup resurrect the save on
        // the next enumeration. With this order, a failed remnant cleanup
        // leaves the real slot intact (the delete fails visibly) and there is
        // no orphaned backup to recover.
        foreach (var backupAbs in backupAbsList)
            handle.MetaAccess.DeleteDirectory(backupAbs);
        foreach (var tempAbs in tempAbsList)
            handle.MetaAccess.DeleteDirectory(tempAbs);
        if (hasReal)
            handle.MetaAccess.DeleteDirectory(realAbs);
    }

    public static void WriteSavePayloadToCurrentThenSnapshot(
        SaveFileHandle handle,
        SaveGamePayload payload,
        string newSaveId,
        ILogger logger) =>
        WriteSavePayloadToCurrentThenSnapshot(handle, payload, newSaveId, logger, out _);

    internal static void ValidateWriteTargetAndPayload(SaveGamePayload payload, string newSaveId)
    {
        ArgumentNullException.ThrowIfNull(payload);
        // The payload carries the slot it was built for and the method takes
        // the slot to write; the target id must name a slot. A non-empty
        // payload identity that disagrees means the caller is about to persist
        // the payload somewhere it does not claim to belong; silently writing
        // to the other slot would hide that bug.
        if (!string.IsNullOrEmpty(payload.SaveId)
            && !string.Equals(payload.SaveId, newSaveId, StringComparison.Ordinal))
        {
            var targetDescription = string.IsNullOrEmpty(newSaveId) ? "<empty>" : $"'{newSaveId}'";
            throw new ArgumentException(
                $"SaveGamePayload.SaveId '{payload.SaveId}' does not match the target save id " +
                $"{targetDescription}. A non-empty payload SaveId must equal a non-empty target " +
                "save id; leave the payload SaveId empty so the target id names the slot.",
                nameof(payload));
        }

        // Validate target save id before touching current/ so direct internal
        // facade callers with an invalid target save id fail before planting
        // .write_in_progress.
        SavePathLayout.ValidateSaveId(newSaveId, nameof(newSaveId));

        // Validate payload integrity before recovering pending rollback state,
        // computing hashes, or checking idempotent skip, so a malformed payload
        // (e.g. missing ActiveLevelId, mismatched level key, or invalid LevelId)
        // always fails fast before touching disk.
        SavePayloadWriter.ValidatePayload(payload);
    }

    internal static void WriteSavePayloadToCurrentThenSnapshot(
        SaveFileHandle handle,
        SaveGamePayload payload,
        string newSaveId,
        ILogger logger,
        out bool wroteToCurrent,
        Action? onWriteStarted = null)
    {
        wroteToCurrent = false;
        ArgumentNullException.ThrowIfNull(logger);
        ValidateWriteTargetAndPayload(payload, newSaveId);

        var watch = Stopwatch.StartNew();

        var combinedHash = SaveAtomicWriter.ComputeCombinedHash(handle, payload);

        if (SaveAtomicWriter.TryIdempotentSkip(handle, newSaveId, combinedHash, logger, watch))
            return;

        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        var markerAbs = SaveAtomicWriter.WriteCurrentWithMarker(
            handle, payload, currentRel, combinedHash, out wroteToCurrent, onWriteStarted);

        try
        {
            SnapshotCurrentToSaveInternal(handle, newSaveId, allowWriteInProgressMarker: true, logger);
        }
        catch (Exception ex)
        {
            logger.Log(LogLevel.Error, nameof(SaveStorageFacade),
                new LogMessageBuilder()
                    .AddContext("saveRootPath", handle.SaveRootPath)
                    .AddContext("newSaveId", newSaveId)
                    .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                    .Build(
                        $"Snapshot failed after current/ was written; save index and disk may be inconsistent. {ex.Message}"));
            throw;
        }

        handle.MetaAccess.Delete(markerAbs);
        logger.Log(LogLevel.Info, nameof(SaveStorageFacade),
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Save payload written and snapshotted for '{newSaveId}'."));
    }

    public static void WriteLevelPayloadOnly(
        SaveFileHandle handle,
        string baseDirectoryRel,
        LevelPayload levelPayload,
        bool overwrite = true) => SavePayloadWriter.WriteLevelPayloadOnly(handle, baseDirectoryRel, levelPayload, overwrite);

    public static SaveGamePayload ReadSavePayloadFromCurrent(
        SaveFileHandle handle,
        string saveId,
        string activeLevelId,
        ILogger? logger = null) => SavePayloadReader.ReadFromCurrent(handle, saveId, activeLevelId, logger);

    public static SaveGamePayload ReadSavePayloadFromSnapshot(
        SaveFileHandle handle,
        string saveId,
        string activeLevelId)
    {
        RecoverInterruptedSnapshot(handle, saveId);
        return SavePayloadReader.ReadFromSnapshot(handle, saveId, activeLevelId);
    }

    public static SaveGamePayload ReadSavePayloadFromSnapshot(
        SaveFileHandle handle,
        string saveId,
        Func<DataSourceNode, string> resolveActiveLevelId)
    {
        RecoverInterruptedSnapshot(handle, saveId);
        return SavePayloadReader.ReadFromSnapshot(handle, saveId, resolveActiveLevelId);
    }

    public static DataSourceNode? ReadProgressNodeFromSnapshot(
        SaveFileHandle handle,
        string saveId)
    {
        RecoverInterruptedSnapshot(handle, saveId);
        return SavePayloadReader.ReadProgressNodeFromSnapshot(handle, saveId);
    }

    public static LevelPayload? TryReadLevelPayloadFromSnapshot(
        SaveFileHandle handle,
        string saveId,
        string levelId)
    {
        RecoverInterruptedSnapshot(handle, saveId);
        return SavePayloadReader.TryReadLevelPayloadFromSnapshot(handle, saveId, levelId);
    }

    public static void SnapshotCurrentToSave(
        SaveFileHandle handle,
        string newSaveId,
        ILogger? logger = null) =>
        SnapshotCurrentToSaveInternal(handle, newSaveId, allowWriteInProgressMarker: false, logger);

    private static void SnapshotCurrentToSaveInternal(
        SaveFileHandle handle,
        string newSaveId,
        bool allowWriteInProgressMarker,
        ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (string.IsNullOrWhiteSpace(newSaveId))
            throw new ArgumentException("New save id cannot be null or whitespace.", nameof(newSaveId));

        var watch = Stopwatch.StartNew();
        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        var currentAbs = handle.GetAbsolutePath(currentRel);
        if (!handle.MetaAccess.DirectoryExists(currentAbs))
            throw new InvalidOperationException("Missing required current/ directory.");

        if (!allowWriteInProgressMarker)
        {
            var markerRel = handle.PathPolicy.GetWriteInProgressMarker(currentRel);
            if (handle.MetaAccess.FileExists(handle.GetAbsolutePath(markerRel)))
                throw new InvalidOperationException(
                    $"Cannot snapshot current/ to save '{newSaveId}': detected write-in-progress marker at '{markerRel}'. " +
                    "The previous write was interrupted and current/ may be incomplete.");
        }

        var saveRel = handle.PathPolicy.GetSaveDirectory(newSaveId);
        var saveAbs = handle.GetAbsolutePath(saveRel);
        var tempAbs = SaveAtomicWriter.PrepareTempDirectory(handle, saveRel);
        var tempRel = $"{saveRel}.tmp";

        SaveAtomicWriter.CopyCurrentToTempDirectory(handle, currentRel, tempRel, logger);

        // A copy can complete successfully yet place files at the wrong
        // relative location (for example a path-contract mismatch in a custom
        // host). Never install a staged snapshot that the reader would reject;
        // delete the staged copy and keep the previous slot intact. The
        // progress pair is the minimum root contract; a direct
        // SnapshotCurrentToSave caller may intentionally stage a current/
        // without levels, so level presence is not required here.
        if (!HasSnapshotRootFiles(handle, tempRel))
        {
            try
            {
                handle.MetaAccess.DeleteDirectory(tempAbs);
            }
            catch (Exception cleanupEx)
            {
                logger?.Log(LogLevel.Warning, nameof(SaveStorageFacade),
                    new LogMessageBuilder()
                        .AddContext("tempPath", tempAbs)
                        .Build($"Incomplete snapshot temp cleanup failed: {cleanupEx.Message}"));
            }

            throw new InvalidOperationException(
                $"Snapshot staged for save '{newSaveId}' is incomplete (missing progress or " +
                "progress state-machine files); the existing snapshot was not replaced.");
        }

        SaveAtomicWriter.SwapSnapshotDirectory(handle, saveAbs, tempAbs, saveRel, logger);

        logger?.Log(LogLevel.Info, nameof(SaveStorageFacade),
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Snapshot completed from current/ to save '{newSaveId}'."));
    }

    /// <summary>
    ///     Copy a subdirectory from a save snapshot into the corresponding
    ///     location under current/. Silently returns if the source
    ///     directory does not exist.
    /// </summary>
    public static void CopyDirectoryFromSnapshot(
        SaveFileHandle handle,
        string saveId,
        string relativeDirName) =>
        CopyDirectoryFromSnapshot(handle, saveId, relativeDirName, handle);

    /// <summary>
    ///     Copy a subdirectory from a snapshot owned by
    ///     <paramref name="sourceHandle" /> into the current/ directory owned
    ///     by <paramref name="destinationHandle" />. The two handles may use
    ///     different roots and path policies; source-relative paths are
    ///     computed with the source handle and destination paths with the
    ///     destination handle. Silently returns when the source directory
    ///     does not exist.
    /// </summary>
    public static void CopyDirectoryFromSnapshot(
        SaveFileHandle sourceHandle,
        string saveId,
        string relativeDirName,
        SaveFileHandle destinationHandle) =>
        CopyDirectoryFromSnapshot(sourceHandle, saveId, relativeDirName, destinationHandle, relativeDirName);

    /// <summary>
    ///     Copy a source-relative subdirectory from a snapshot into a
    ///     destination-relative subdirectory under current/. The two names may
    ///     differ when source and destination use different path policies
    ///     (for example a custom extra/ directory name). Silently returns when
    ///     the source directory does not exist.
    /// </summary>
    public static void CopyDirectoryFromSnapshot(
        SaveFileHandle sourceHandle,
        string saveId,
        string sourceRelativeDirName,
        SaveFileHandle destinationHandle,
        string destinationRelativeDirName)
    {
        ArgumentNullException.ThrowIfNull(sourceHandle);
        ArgumentNullException.ThrowIfNull(destinationHandle);
        if (string.IsNullOrWhiteSpace(saveId))
            throw new ArgumentException("Save id cannot be null or whitespace.", nameof(saveId));
        if (string.IsNullOrWhiteSpace(sourceRelativeDirName))
            throw new ArgumentException("Source relative directory name cannot be null or whitespace.",
                nameof(sourceRelativeDirName));
        if (string.IsNullOrWhiteSpace(destinationRelativeDirName))
            throw new ArgumentException("Destination relative directory name cannot be null or whitespace.",
                nameof(destinationRelativeDirName));

        var saveRel = sourceHandle.PathPolicy.GetSaveDirectory(saveId);
        var srcRel = SavePathLayout.Combine(saveRel, sourceRelativeDirName);
        var srcAbs = sourceHandle.GetAbsolutePath(srcRel);

        var currentRel = destinationHandle.PathPolicy.GetCurrentDirectory();
        var destRel = SavePathLayout.Combine(currentRel, destinationRelativeDirName);
        var destAbs = destinationHandle.GetAbsolutePath(destRel);

        // Clear stale destination archive files before restoring so files from
        // a prior save cannot leak into the restored state (including when the
        // target snapshot has no extra/ directory).
        if (destinationHandle.MetaAccess.DirectoryExists(destAbs))
            destinationHandle.MetaAccess.DeleteDirectory(destAbs);

        if (!sourceHandle.MetaAccess.DirectoryExists(srcAbs))
            return;

        destinationHandle.MetaAccess.CreateDirectory(destAbs);

        foreach (var srcFileAbs in sourceHandle.MetaAccess.EnumerateFiles(srcAbs, "*", true))
        {
            if (SaveAtomicWriter.IsOsMetadataFile(srcFileAbs))
                continue;
            var relFromRoot = sourceHandle.GetRelativePath(srcFileAbs);
            var relFromSrc = SavePathLayout.StripPathPrefix(relFromRoot, srcRel);
            var destFileRel = SavePathLayout.Combine(destRel, relFromSrc);
            var destFileAbs = destinationHandle.GetAbsolutePath(destFileRel);
            destinationHandle.EnsureParentDirectory(destFileRel);
            destinationHandle.MetaAccess.Copy(srcFileAbs, destFileAbs, true);
        }
    }
}
