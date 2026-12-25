using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Logging;

namespace Origo.Core.Save.Storage;

/// <summary>
///     Atomic write helpers for the save storage layer. Extracted from
///     <see cref="SaveStorageFacade" /> to isolate idempotent dedup
///     (SHA-256 hash comparison), write-in-progress marker management,
///     temp directory preparation, and backup-replace snapshot swapping.
///     Called exclusively by <see cref="SaveStorageFacade" />; no external
///     caller should use this class directly.
/// </summary>
internal static class SaveAtomicWriter
{
    public static string ComputeCombinedHash(SaveFileHandle handle, SaveGamePayload payload)
    {
        var payloadHash = SavePayloadWriter.ComputePayloadHash(payload);
        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        var extraRel = handle.PathPolicy.GetExtraDirectory(currentRel);
        var sideHash = ComputeSideDirectoryHashByRelativeDir(handle, extraRel);
        return CombineHashes(payloadHash, sideHash);
    }

    public static bool TryIdempotentSkip(
        SaveFileHandle handle, string newSaveId, string combinedHash, ILogger logger, Stopwatch watch)
    {
        // A leftover write-in-progress marker in current/ means the previous
        // save's snapshot phase failed. Skipping this write would leave
        // current/ refusing reads until the next content change; only skip
        // when current/ is clean AND BOTH current/ and the target snapshot
        // already match the combined hash (so a stale/reloaded current/ or a
        // partial level checkpoint never tricks a save into skipping).
        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        var markerRel = handle.PathPolicy.GetWriteInProgressMarker(currentRel);
        if (handle.MetaAccess.FileExists(handle.GetAbsolutePath(markerRel)))
            return false;

        var currentAbs = handle.GetAbsolutePath(currentRel);
        if (!handle.MetaAccess.DirectoryExists(currentAbs))
            return false;

        var currentShaAbs = handle.GetAbsolutePath(handle.PathPolicy.GetPayloadShaFile(currentRel));
        if (!HasMatchingPayloadSha(handle, currentShaAbs, combinedHash))
            return false;

        var snapshotDirRel = handle.PathPolicy.GetSaveDirectory(newSaveId);
        var snapshotShaAbs = handle.GetAbsolutePath(handle.PathPolicy.GetPayloadShaFile(snapshotDirRel));
        if (!HasMatchingPayloadSha(handle, snapshotShaAbs, combinedHash))
            return false;

        logger.Log(LogLevel.Info, nameof(SaveStorageFacade),
            new LogMessageBuilder()
                .SetElapsedMs(watch.Elapsed.TotalMilliseconds)
                .Build($"Idempotent save skip: combined hash unchanged for save '{newSaveId}'."));
        return true;
    }

    private static bool HasMatchingPayloadSha(SaveFileHandle handle, string shaAbs, string expectedHash)
    {
        if (!handle.MetaAccess.FileExists(shaAbs))
            return false;

        using var existingHashNode = handle.IoGateway.ReadTree(shaAbs);
        var existingHash = existingHashNode.AsString().Trim();
        return existingHash.Length > 0
               && string.Equals(existingHash, expectedHash, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Writes the payload to current/ and places the write-in-progress
    ///     marker. The payload.sha is written with the combined hash
    ///     (payload + extra/ files). The marker is refreshed after writing
    ///     completes: if the subsequent snapshot phase fails, the marker is
    ///     intentionally left on disk so that later ReadFromCurrent can
    ///     reject an updated-but-unsnapshotted current/.
    /// </summary>
    public static string WriteCurrentWithMarker(
        SaveFileHandle handle,
        SaveGamePayload payload,
        string currentRel,
        string combinedHash,
        out bool wroteToCurrent,
        Action? onWriteStarted = null)
    {
        // Delegate marker creation to WriteToCurrent so pre-write checks such as
        // EnsureNoCaseVariantLevelDirectories fail before planting .write_in_progress
        // or setting wroteToCurrent = true.
        var markerAbs = SavePayloadWriter.WriteToCurrent(
            handle, payload, keepTransactionMarker: true, out wroteToCurrent, onWriteStarted);
        WritePayloadSha(handle, currentRel, combinedHash);
        return markerAbs;
    }

    public static string PrepareTempDirectory(SaveFileHandle handle, string saveRel)
    {
        var tempRel = $"{saveRel}.tmp";
        var tempAbs = handle.GetAbsolutePath(tempRel);

        if (handle.MetaAccess.DirectoryExists(tempAbs))
            handle.MetaAccess.DeleteDirectory(tempAbs);

        handle.MetaAccess.CreateDirectory(tempAbs);
        return tempAbs;
    }

    /// <summary>
    ///     Replaces the existing snapshot through backup-then-rename to ensure
    ///     the old data is never deleted before the new data is in place:
    ///     first move the old directory aside → rename the newly built temp
    ///     into place → then delete the backup.
    /// </summary>
    public static void SwapSnapshotDirectory(
        SaveFileHandle handle, string saveAbs, string tempAbs, string saveRel, ILogger? logger = null)
    {
        var bakRel = $"{saveRel}.bak";
        var bakAbs = handle.GetAbsolutePath(bakRel);
        var hadExisting = handle.MetaAccess.DirectoryExists(saveAbs);

        // A stale backup is only safe to remove when the real snapshot still
        // exists (the real slot is authoritative). When a previous swap failed
        // after renaming the old snapshot to .bak, the backup is the only
        // known-good copy and must survive until the new snapshot is in place.
        if (hadExisting && handle.MetaAccess.DirectoryExists(bakAbs))
            handle.MetaAccess.DeleteDirectory(bakAbs);

        if (hadExisting)
            handle.MetaAccess.Rename(saveAbs, bakAbs);

        try
        {
            handle.MetaAccess.Rename(tempAbs, saveAbs);
        }
        catch (Exception ex)
        {
            // Restore the previous snapshot to its original path when the new
            // one could not be installed. If even the rollback rename fails,
            // surface both failures; the previous generation is still present
            // in .bak and a later retry can recover it.
            try
            {
                if (hadExisting
                    && !handle.MetaAccess.DirectoryExists(saveAbs)
                    && handle.MetaAccess.DirectoryExists(bakAbs))
                    handle.MetaAccess.Rename(bakAbs, saveAbs);
            }
            catch (Exception rollbackEx)
            {
                throw new InvalidOperationException(
                    "Snapshot swap failed and the previous snapshot could not be restored from its backup. " +
                    "The backup copy is preserved on disk.",
                    new AggregateException(ex, rollbackEx));
            }

            throw;
        }

        // The new snapshot is already committed at saveAbs. Deleting the
        // superseded .bak generation is best-effort so a transient lock never
        // leaves current/.write_in_progress stuck or skips live slot metadata
        // updates; the next overwrite save or DeleteSave cleans up the stale .bak.
        if (handle.MetaAccess.DirectoryExists(bakAbs))
        {
            try
            {
                handle.MetaAccess.DeleteDirectory(bakAbs);
            }
            catch (Exception cleanupEx)
            {
                logger?.Log(LogLevel.Warning, nameof(SaveAtomicWriter),
                    new LogMessageBuilder()
                        .AddContext("backupPath", bakAbs)
                        .Build($"Failed to delete superseded snapshot backup after commit: {cleanupEx.Message}"));
            }
        }
    }

    public static void CopyCurrentToTempDirectory(
        SaveFileHandle handle, string currentRel, string tempRel,
        ILogger? logger = null)
    {
        try
        {
            var currentAbs = handle.GetAbsolutePath(currentRel);
            var markerRel = SavePathLayout.StripPathPrefix(
                handle.PathPolicy.GetWriteInProgressMarker(currentRel), currentRel);
            foreach (var srcAbs in handle.MetaAccess.EnumerateFiles(currentAbs, "*", true))
            {
                var relFromRoot = handle.GetRelativePath(srcAbs);
                var relFromCurrent = SavePathLayout.StripPathPrefix(relFromRoot, currentRel);

                // The write-in-progress marker is a transient synchronization
                // file that only exists at the root of current/ while a write is
                // in flight; it must not be copied into snapshots, where it would
                // falsely mark the completed snapshot as an interrupted write.
                // A same-named file below extra/ is archive data and must survive.
                if (string.Equals(relFromCurrent, markerRel, StringComparison.Ordinal))
                    continue;

                // Skip OS folder metadata junk (such as .DS_Store / Thumbs.db)
                // so explorer/Finder files never poison snapshots.
                if (IsOsMetadataFile(relFromCurrent))
                    continue;

                // Preserve unmigrated legacy level directories in current/
                // without copying them into brand-new snapshots (where strict
                // read would reject the new snapshot).
                if (IsUnderLegacyLevelDirectory(handle, relFromCurrent))
                    continue;

                var destRel = $"{tempRel}/{relFromCurrent}";
                var destAbs = handle.GetAbsolutePath(destRel);
                handle.EnsureParentDirectory(destRel);
                handle.MetaAccess.Copy(srcAbs, destAbs, true);
            }
        }
        catch (Exception ex)
        {
            logger?.Log(LogLevel.Warning, nameof(SaveAtomicWriter),
                new LogMessageBuilder()
                    .AddContext("currentRel", currentRel)
                    .AddContext("tempRel", tempRel)
                    .Build($"Snapshot copy phase failed: {ex.Message}"));

            var tempAbs = handle.GetAbsolutePath(tempRel);
            try
            {
                handle.MetaAccess.DeleteDirectory(tempAbs);
            }
            catch (Exception cleanupEx)
            {
                logger?.Log(LogLevel.Warning, nameof(SaveAtomicWriter),
                    new LogMessageBuilder()
                        .AddContext("tempPath", tempAbs)
                        .Build(
                            $"Snapshot temp directory cleanup failed: {cleanupEx.Message}"));
            }

            throw new InvalidOperationException(
                "Snapshot from current/ to temp directory failed during copy phase.", ex);
        }
    }

    public static string CombineHashes(string payloadHash, string sideHash)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(Encoding.UTF8.GetBytes("P:" + payloadHash));
        sha.AppendData(Encoding.UTF8.GetBytes("|S:" + sideHash));
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private static string ComputeSideDirectoryHashByRelativeDir(
        SaveFileHandle handle, string dirRel)
    {
        var dirAbs = handle.GetAbsolutePath(dirRel);

        if (!handle.MetaAccess.DirectoryExists(dirAbs))
            return string.Empty;

        var files = handle.MetaAccess.EnumerateFiles(dirAbs, "*", true)
            .Where(f => !IsOsMetadataFile(f))
            .Select(fileAbs =>
            {
                var relFromRoot = handle.GetRelativePath(fileAbs);
                var relFromDir = SavePathLayout.StripPathPrefix(relFromRoot, dirRel);
                return (RelFromDir: relFromDir, FileAbs: fileAbs);
            })
            .ToList();
        if (files.Count == 0)
            return string.Empty;

        files.Sort((left, right) => StringComparer.Ordinal.Compare(left.RelFromDir, right.RelFromDir));

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // Frame the side-directory digest so distinct file sets cannot share a
        // hash by moving bytes across a name/content boundary. The format tag
        // separates this feed from the payload feed, the file count fixes the
        // record count, and every variable-length name and content hash is
        // length-prefixed. Appending raw bytes (name + hash + name + hash)
        // made {a.json=X, b.json=Y} collide with one file named
        // "a.json" + H(X) + "b.json" holding Y.
        sha.AppendData(Encoding.UTF8.GetBytes("extra-v2"));
        Span<byte> fileCountBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(fileCountBytes, files.Count);
        sha.AppendData(fileCountBytes);

        foreach (var (relFromDir, fileAbs) in files)
        {
            AppendLengthPrefixed(sha, Encoding.UTF8.GetBytes(relFromDir));
            try
            {
                using var node = handle.IoGateway.ReadTree(fileAbs);
                AppendLengthPrefixed(sha, Encoding.UTF8.GetBytes(node.ComputeSha256Hash()));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Failed to hash extra file '{relFromDir}': {ex.Message}", ex);
            }
        }

        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private static void AppendLengthPrefixed(IncrementalHash sha, ReadOnlySpan<byte> value)
    {
        Span<byte> lengthBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(lengthBytes, value.Length);
        sha.AppendData(lengthBytes);
        sha.AppendData(value);
    }

    internal static bool IsOsMetadataFile(string path)
    {
        var leaf = SaveFileHandle.GetLeafDirectoryName(path);
        return string.Equals(leaf, ".DS_Store", StringComparison.OrdinalIgnoreCase)
               || string.Equals(leaf, "Thumbs.db", StringComparison.OrdinalIgnoreCase)
               || string.Equals(leaf, "desktop.ini", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUnderLegacyLevelDirectory(SaveFileHandle handle, string relFromCurrent)
    {
        var slashIndex = relFromCurrent.IndexOf('/');
        if (slashIndex <= 0)
            return false;

        var topDir = relFromCurrent[..slashIndex];
        var levelId = handle.PathPolicy.TryGetLevelIdFromDirectory(topDir);
        return levelId is not null && !SavePathLayout.IsValidLevelId(levelId);
    }

    internal static void WritePayloadSha(SaveFileHandle handle, string currentRel, string hash)
    {
        var shaRel = handle.PathPolicy.GetPayloadShaFile(currentRel);
        var shaAbs = handle.GetAbsolutePath(shaRel);
        handle.EnsureParentDirectory(shaRel);
        using var hashNode = DataSourceNode.CreateString(hash);
        handle.IoGateway.WriteTree(shaAbs, hashNode, true);
    }
}
