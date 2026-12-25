using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Origo.Core.DataSource;

namespace Origo.Core.Save.Storage;

/// <summary>
///     Writes save game payloads to the <c>current/</c> directory with a
///     write-in-progress marker for atomicity. Also provides payload content
///     hashing for idempotent write detection.
/// </summary>
internal static class SavePayloadWriter
{
    // CustomMeta is arbitrary contributor text. Reject unpaired UTF-16
    // surrogates instead of letting the replacement encoder collapse them
    // into U+FFFD, which would make distinct metadata hash-equal.
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static void WriteProgressOnlyToCurrent(
        SaveFileHandle handle,
        DataSourceNode progressNode,
        DataSourceNode progressStateMachinesNode,
        bool overwrite = true)
    {
        ArgumentNullException.ThrowIfNull(handle);
        SaveFileHandle.ValidateRootPath(handle.SaveRootPath, nameof(handle.SaveRootPath),
            "Save root path cannot be null or whitespace.");
        ValidateStrictProgressPayload(progressNode, progressStateMachinesNode);

        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        var currentAbs = handle.GetAbsolutePath(currentRel);
        handle.MetaAccess.CreateDirectory(currentAbs);
        ThrowIfInterruptedWriteMarkerExists(handle, currentRel);

        var markerAbs = WriteCheckpointMarker(handle, currentRel);
        // If the write throws, the marker is intentionally left on disk so
        // that readers reject the partially written checkpoint.
        InvalidateCurrentPayloadSha(handle, currentRel);
        WriteProgressFilesToCurrent(handle, progressNode, progressStateMachinesNode, overwrite);
        handle.MetaAccess.Delete(markerAbs);
    }

    internal static void InvalidateCurrentPayloadSha(SaveFileHandle handle, string currentRel)
    {
        var shaAbs = handle.GetAbsolutePath(handle.PathPolicy.GetPayloadShaFile(currentRel));
        if (handle.MetaAccess.FileExists(shaAbs))
            handle.MetaAccess.Delete(shaAbs);
    }

    internal static void ValidatePayload(SaveGamePayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ValidateStrictProgressPayload(payload.ProgressNode, payload.ProgressStateMachinesNode);
        if (payload.Levels is null
            || string.IsNullOrWhiteSpace(payload.ActiveLevelId)
            || !payload.Levels.TryGetValue(payload.ActiveLevelId, out _))
            throw new InvalidOperationException(
                $"Active level '{payload.ActiveLevelId}' not found in SaveGamePayload.");

        foreach (var level in payload.Levels)
        {
            if (level.Value is null)
                throw new InvalidOperationException($"Level payload '{level.Key}' cannot be null.");
            if (!string.Equals(level.Key, level.Value.LevelId, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"Level payload dictionary key '{level.Key}' does not match LevelId '{level.Value.LevelId}'.");
            SavePathLayout.ValidateLevelId(level.Key, nameof(payload));
            ValidateLevelPayloadNodes(level.Value);
        }

        ValidateCustomMeta(payload.CustomMeta);
    }

    private static void ValidateCustomMeta(IReadOnlyDictionary<string, string>? customMeta)
    {
        if (customMeta is null)
            return;

        foreach (var pair in customMeta)
        {
            if (pair.Key is null)
                throw new InvalidOperationException("Save custom metadata key cannot be null.");
            if (pair.Key.StartsWith(WellKnownKeys.FrameworkMetaKeyPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Save custom metadata key '{pair.Key}' uses reserved framework prefix " +
                    $"'{WellKnownKeys.FrameworkMetaKeyPrefix}'.");
            if (MapTextFormat.FindKeyError(pair.Key) is { } keyError)
                throw new InvalidOperationException(
                    $"Invalid save custom metadata key '{pair.Key}': {keyError}.");
            if (pair.Value is null)
                throw new InvalidOperationException(
                    $"Save custom metadata value for key '{pair.Key}' cannot be null.");
            if (MapTextFormat.FindValueError(pair.Value) is { } valueError)
                throw new InvalidOperationException(
                    $"Invalid save custom metadata value for key '{pair.Key}': {valueError}.");
        }
    }

    private static void WriteProgressFilesToCurrent(
        SaveFileHandle handle,
        DataSourceNode progressNode,
        DataSourceNode progressStateMachinesNode,
        bool overwrite)
    {
        var currentRel = handle.PathPolicy.GetCurrentDirectory();

        var progressRel = handle.PathPolicy.GetProgressFile(currentRel);
        var progressAbs = handle.GetAbsolutePath(progressRel);
        handle.EnsureParentDirectory(progressRel);
        handle.IoGateway.WriteTree(progressAbs, progressNode, overwrite);

        var progressSmRel = handle.PathPolicy.GetProgressStateMachinesFile(currentRel);
        var progressSmAbs = handle.GetAbsolutePath(progressSmRel);
        handle.EnsureParentDirectory(progressSmRel);
        handle.IoGateway.WriteTree(progressSmAbs, progressStateMachinesNode, overwrite);
    }

    internal static string WriteCheckpointMarker(SaveFileHandle handle, string currentRel)
    {
        var markerRel = handle.PathPolicy.GetWriteInProgressMarker(currentRel);
        var markerAbs = handle.GetAbsolutePath(markerRel);
        handle.MetaAccess.CreateDirectory(handle.GetAbsolutePath(currentRel));
        using var markerNode = DataSourceNode.CreateString("");
        handle.IoGateway.WriteTree(markerAbs, markerNode);
        return markerAbs;
    }

    /// <summary>
    ///     Rejects a partial checkpoint while an interrupted write's marker
    ///     still protects current/. The marker is the transaction boundary for
    ///     the whole directory; a successful checkpoint of one level must not
    ///     erase another component's failed-write evidence. Only a full payload
    ///     write (which rewrites every component) may clear that state.
    /// </summary>
    internal static void ThrowIfInterruptedWriteMarkerExists(
        SaveFileHandle handle, string currentRel)
    {
        var markerAbs = handle.GetAbsolutePath(
            handle.PathPolicy.GetWriteInProgressMarker(currentRel));
        if (handle.MetaAccess.FileExists(markerAbs))
            throw new InvalidOperationException(
                "Cannot write a partial checkpoint while current/ has a write-in-progress marker from an " +
                "interrupted write. Complete a full save or recover current/ before writing a partial checkpoint.");
    }

    public static void WriteToCurrent(
        SaveFileHandle handle,
        SaveGamePayload payload,
        bool keepTransactionMarker = false) =>
        WriteToCurrent(handle, payload, keepTransactionMarker, out _);

    internal static string WriteToCurrent(
        SaveFileHandle handle,
        SaveGamePayload payload,
        bool keepTransactionMarker,
        out bool wroteMarker,
        Action? onWriteStarted = null)
    {
        wroteMarker = false;
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(payload);

        SaveFileHandle.ValidateRootPath(handle.SaveRootPath, nameof(handle.SaveRootPath),
            "Save root path cannot be null or whitespace.");
        ValidatePayload(payload);

        var currentRel = handle.PathPolicy.GetCurrentDirectory();
        var currentAbs = handle.GetAbsolutePath(currentRel);
        handle.MetaAccess.CreateDirectory(currentAbs);
        EnsureNoCaseVariantLevelDirectories(handle, currentRel, payload.Levels.Keys);

        var markerAbs = WriteCheckpointMarker(handle, currentRel);
        wroteMarker = true;
        onWriteStarted?.Invoke();
        InvalidateCurrentPayloadSha(handle, currentRel);

        WriteProgressFilesToCurrent(
            handle,
            payload.ProgressNode,
            payload.ProgressStateMachinesNode,
            overwrite: true);

        WriteCustomMetaToCurrent(handle, currentRel, payload.CustomMeta);

        foreach (var level in payload.Levels)
            WriteLevelPayload(handle, currentRel, level.Value, true);

        // Prune level directories whose sessions no longer exist (e.g. a
        // background session was destroyed): stale data must not accumulate in
        // current/ and leak into every subsequent snapshot. The payload is
        // authoritative for which levels are live. The write-in-progress
        // marker still protects readers, so a failure here leaves current/ in
        // the rejected state.
        PruneStaleLevelDirectories(handle, currentRel, payload.Levels);

        if (!keepTransactionMarker)
            handle.MetaAccess.Delete(markerAbs);

        return markerAbs;
    }

    internal static void EnsureNoCaseVariantLevelDirectory(
        SaveFileHandle handle,
        string currentRel,
        string levelId)
    {
        var currentAbs = handle.GetAbsolutePath(currentRel);
        if (!handle.MetaAccess.DirectoryExists(currentAbs))
            return;

        foreach (var dirAbs in handle.MetaAccess.EnumerateDirectories(currentAbs))
        {
            var existing = handle.PathPolicy.TryGetLevelIdFromDirectory(dirAbs);
            if (existing is null
                || string.Equals(existing, levelId, StringComparison.Ordinal)
                || !string.Equals(existing, levelId, StringComparison.OrdinalIgnoreCase))
                continue;

            throw new InvalidOperationException(
                $"Legacy level directory '{existing}' differs only by case from '{levelId}'. " +
                "Rename the legacy level directory to lowercase before saving; " +
                "mixed-case level ids alias the same directory on case-insensitive file systems.");
        }
    }

    private static void EnsureNoCaseVariantLevelDirectories(
        SaveFileHandle handle,
        string currentRel,
        IEnumerable<string> liveLevelIds)
    {
        var currentAbs = handle.GetAbsolutePath(currentRel);
        if (!handle.MetaAccess.DirectoryExists(currentAbs))
            return;

        List<string>? existingLevels = null;
        foreach (var dirAbs in handle.MetaAccess.EnumerateDirectories(currentAbs))
        {
            if (handle.PathPolicy.TryGetLevelIdFromDirectory(dirAbs) is { } existing)
                (existingLevels ??= []).Add(existing);
        }

        if (existingLevels is null)
            return;

        foreach (var levelId in liveLevelIds)
        {
            foreach (var existing in existingLevels)
            {
                if (string.Equals(existing, levelId, StringComparison.Ordinal)
                    || !string.Equals(existing, levelId, StringComparison.OrdinalIgnoreCase))
                    continue;

                throw new InvalidOperationException(
                    $"Legacy level directory '{existing}' differs only by case from '{levelId}'. " +
                    "Rename the legacy level directory to lowercase before saving; " +
                    "mixed-case level ids alias the same directory on case-insensitive file systems.");
            }
        }
    }

    private static void PruneStaleLevelDirectories(
        SaveFileHandle handle,
        string currentRel,
        Dictionary<string, LevelPayload> liveLevels)
    {
        var currentAbs = handle.GetAbsolutePath(currentRel);
        if (!handle.MetaAccess.DirectoryExists(currentAbs))
            return;

        foreach (var dirAbs in handle.MetaAccess.EnumerateDirectories(currentAbs))
        {
            var levelId = handle.PathPolicy.TryGetLevelIdFromDirectory(dirAbs);
            if (levelId is null || liveLevels.ContainsKey(levelId))
                continue;

            try
            {
                SavePathLayout.ValidateLevelId(levelId, nameof(levelId));
            }
            catch (ArgumentException)
            {
                // A legacy mixed-case/trailing-dot level directory is not a
                // stale level of the new identity set; leave it for an
                // explicit migration instead of deleting its data.
                continue;
            }

            handle.MetaAccess.DeleteDirectory(dirAbs);
        }
    }

    public static void WriteLevelPayloadOnly(
        SaveFileHandle handle,
        string baseDirectoryRel,
        LevelPayload level,
        bool overwrite = true) => WriteLevelPayload(handle, baseDirectoryRel, level, overwrite);

    internal static void ValidateLevelPayloadNodes(LevelPayload level)
    {
        if (level.SndSceneNode is null || level.SndSceneNode.IsNull)
            throw new InvalidOperationException(
                $"Level payload '{level.LevelId}' missing required SndSceneNode (strict mode).");
        if (level.SessionNode is null || level.SessionNode.IsNull)
            throw new InvalidOperationException(
                $"Level payload '{level.LevelId}' missing required SessionNode (strict mode).");
        if (level.SessionStateMachinesNode is null || level.SessionStateMachinesNode.IsNull)
            throw new InvalidOperationException(
                $"Level payload '{level.LevelId}' missing required SessionStateMachinesNode (strict mode).");
    }

    private static void WriteLevelPayload(
        SaveFileHandle handle,
        string baseDirectoryRel,
        LevelPayload level,
        bool overwrite)
    {
        // All required nodes are validated before anything is written: a
        // partial three-file write without the marker protection would leave
        // a half level behind (ISaveStorageService exposes a bare write path).
        ValidateLevelPayloadNodes(level);

        var levelDirRel = handle.PathPolicy.GetLevelDirectory(baseDirectoryRel, level.LevelId);
        var levelDirAbs = handle.GetAbsolutePath(levelDirRel);
        handle.MetaAccess.CreateDirectory(levelDirAbs);

        var sndSceneRel = handle.PathPolicy.GetLevelSndSceneFile(levelDirRel);
        var sessionRel = handle.PathPolicy.GetLevelSessionFile(levelDirRel);

        var sndSceneAbs = handle.GetAbsolutePath(sndSceneRel);
        var sessionAbs = handle.GetAbsolutePath(sessionRel);

        handle.IoGateway.WriteTree(sndSceneAbs, level.SndSceneNode, overwrite);
        handle.IoGateway.WriteTree(sessionAbs, level.SessionNode, overwrite);

        var sessionSmRel = handle.PathPolicy.GetLevelSessionStateMachinesFile(levelDirRel);
        var sessionSmAbs = handle.GetAbsolutePath(sessionSmRel);
        handle.EnsureParentDirectory(sessionSmRel);
        handle.IoGateway.WriteTree(sessionSmAbs, level.SessionStateMachinesNode, overwrite);
    }

    private static void ValidateStrictProgressPayload(DataSourceNode progressNode,
        DataSourceNode progressStateMachinesNode)
    {
        ArgumentNullException.ThrowIfNull(progressNode);
        ArgumentNullException.ThrowIfNull(progressStateMachinesNode);
        if (progressNode.IsNull)
            throw new InvalidOperationException("Missing required ProgressNode (strict mode).");
        if (progressStateMachinesNode.IsNull)
            throw new InvalidOperationException("Missing required ProgressStateMachinesNode (strict mode).");
    }

    private static void WriteCustomMetaToCurrent(
        SaveFileHandle handle,
        string currentRel,
        IReadOnlyDictionary<string, string>? customMeta)
    {
        var customMetaRel = handle.PathPolicy.GetCustomMetaFile(currentRel);
        var customMetaAbs = handle.GetAbsolutePath(customMetaRel);

        // A missing version key means format version 1. While the current
        // format is still 1, a no-metadata save may omit meta.map (the initial
        // no-metadata shape); once the format advances, every save must carry the marker so
        // a new-format save without display metadata cannot be mistaken for v1.
        var mustWriteMeta = SaveGamePayload.CurrentFormatVersion > 1
                            || (customMeta is not null && customMeta.Count > 0);
        if (!mustWriteMeta)
        {
            if (handle.MetaAccess.FileExists(customMetaAbs))
                handle.MetaAccess.Delete(customMetaAbs);
            return;
        }

        using var mapNode = BuildStringMapNode(customMeta);
        mapNode.Add(SaveGamePayload.FormatVersionMetaKey,
            DataSourceNode.CreateString(SaveGamePayload.CurrentFormatVersion.ToString(
                System.Globalization.CultureInfo.InvariantCulture)));

        handle.EnsureParentDirectory(customMetaRel);
        handle.IoGateway.WriteTree(customMetaAbs, mapNode);
    }

    private static DataSourceNode BuildStringMapNode(IReadOnlyDictionary<string, string>? map)
    {
        var root = DataSourceNode.CreateObject();
        if (map is not null)
            foreach (var pair in map)
                root.Add(pair.Key, DataSourceNode.CreateString(pair.Value));
        return root;
    }

    /// <summary>
    ///     Compute a SHA-256 content digest (lowercase hex) for a
    ///     <see cref="SaveGamePayload" />. Combines node tree hashes,
    ///     CustomMeta key-value pairs, and ordered level payloads.
    ///     Used for write idempotency deduplication.
    /// </summary>
    internal static string ComputePayloadHash(SaveGamePayload payload)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        void Feed(DataSourceNode node)
        {
            sha.AppendData(Encoding.UTF8.GetBytes(node.ComputeSha256Hash()));
        }

        void FeedString(string s)
        {
            // Length-prefix every variable-length segment. Concatenating raw
            // "M:{key}={value}" bytes makes distinct maps share a hash (for
            // example {"a=b":"c"} and {"a":"b=c"}); a length prefix keeps the
            // feed injective without constraining metadata values.
            var bytes = _strictUtf8.GetBytes(s);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            sha.AppendData(length);
            sha.AppendData(bytes);
        }

        FeedString("V");
        FeedString(SaveGamePayload.CurrentFormatVersion.ToString(CultureInfo.InvariantCulture));
        FeedString("A");
        FeedString(payload.ActiveLevelId ?? string.Empty);

        Feed(payload.ProgressNode);
        Feed(payload.ProgressStateMachinesNode);

        if (payload.CustomMeta is not null)
            foreach (var kv in payload.CustomMeta.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                FeedString("M");
                FeedString(kv.Key);
                FeedString(kv.Value);
            }

        foreach (var kv in payload.Levels.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            FeedString("L");
            FeedString(kv.Key);
            FeedString(kv.Value.LevelId ?? string.Empty);
            Feed(kv.Value.SndSceneNode);
            Feed(kv.Value.SessionNode);
            Feed(kv.Value.SessionStateMachinesNode);
        }

        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }
}
