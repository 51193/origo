using System;
using System.IO;
using Godot;
using Origo.Core.Utility;
using FileAccess = Godot.FileAccess;

namespace Origo.GodotAdapter.FileSystem;

/// <summary>
///     Static helper wrapping Godot <c>FileAccess</c> for file
///     existence checks, read, write, copy, delete, and rename.
/// </summary>
internal static class GodotFileOperations
{
    private const long _copyChunkSize = 65536;

    public static bool Exists(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return FileAccess.FileExists(path);
    }

    public static string ReadAllText(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
            ?? throw CreateOpenException(path, isWrite: false);
        var text = file.GetAsText();
        var err = file.GetError();
        if (err != Error.Ok && err != Error.FileEof)
            throw new IOException($"Failed to read file '{path}': {err}");
        return text;
    }

    public static void WriteAllText(string path, string content, bool overwrite)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        if (!overwrite && FileAccess.FileExists(path))
            throw new IOException($"File already exists and overwrite is disabled: {path}");

        EnsureParentDirectory(path);
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write)
            ?? throw CreateOpenException(path, isWrite: true);
        if (!file.StoreString(content))
            throw new IOException($"Failed to write file '{path}': {file.GetError()}");
        file.Flush();
        var err = file.GetError();
        if (err != Error.Ok)
            throw new IOException($"Failed to flush file '{path}': {err}");
    }

    private static void EnsureParentDirectory(string path)
    {
        var parentDir = PathUtility.GetParentDirectory(path);
        if (string.IsNullOrEmpty(parentDir) || parentDir.EndsWith("://", StringComparison.Ordinal))
            return;
        if (!DirAccess.DirExistsAbsolute(parentDir))
            GodotDirectoryOperations.Create(parentDir);
    }

    /// <summary>
    ///     Binary-safe chunked file copy through Godot <see cref="FileAccess" />.
    ///     Avoids UTF-8 text round-tripping so binary assets or files containing
    ///     NUL bytes are preserved verbatim.
    /// </summary>
    public static void Copy(string sourcePath, string destinationPath, bool overwrite)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        if (!overwrite && FileAccess.FileExists(destinationPath))
            throw new IOException($"File already exists and overwrite is disabled: {destinationPath}");

        // Stage through a sibling temp file and atomically replace destination
        // after closing the source handle so an unresolvable alias (such as a
        // POSIX hardlink) cannot truncate the shared inode to 0 bytes before
        // copy completion, and a mid-copy failure leaves destination intact.
        string? tempPath = null;
        try
        {
            using (var src = FileAccess.Open(sourcePath, FileAccess.ModeFlags.Read)
                ?? throw CreateOpenException(sourcePath, isWrite: false))
            {
                if (IsSameFilePath(sourcePath, destinationPath))
                    return;

                var remaining = (long)src.GetLength();
                EnsureParentDirectory(destinationPath);
                tempPath = $"{destinationPath}.origo_copy_{Guid.NewGuid():N}.tmp";

                using var dst = FileAccess.Open(tempPath, FileAccess.ModeFlags.Write)
                    ?? throw CreateOpenException(tempPath, isWrite: true);
                while (remaining > 0)
                {
                    var toRead = Math.Min(_copyChunkSize, remaining);
                    var buffer = src.GetBuffer(toRead);
                    var readErr = src.GetError();
                    if (readErr != Error.Ok && readErr != Error.FileEof)
                        throw new IOException($"Failed to read file '{sourcePath}': {readErr}");
                    if (buffer.Length == 0)
                        throw new IOException($"Unexpected end of file while copying '{sourcePath}'.");
                    if (!dst.StoreBuffer(buffer))
                        throw new IOException($"Failed to write copied bytes to '{destinationPath}': {dst.GetError()}");
                    var writeErr = dst.GetError();
                    if (writeErr != Error.Ok)
                        throw new IOException($"Failed to write copied bytes to '{destinationPath}': {writeErr}");
                    remaining -= buffer.Length;
                }

                dst.Flush();
                var flushErr = dst.GetError();
                if (flushErr != Error.Ok)
                    throw new IOException($"Failed to flush file '{destinationPath}': {flushErr}");
            }

            if (!overwrite && FileAccess.FileExists(destinationPath))
                throw new IOException($"File already exists and overwrite is disabled: {destinationPath}");

            ReplaceFile(tempPath, destinationPath, overwrite);
        }
        catch
        {
            if (tempPath is not null && FileAccess.FileExists(tempPath))
                DirAccess.RemoveAbsolute(tempPath);
            throw;
        }
    }

    private static void ReplaceFile(string tempPath, string destinationPath, bool overwrite)
    {
        var globalTemp = ProjectSettings.GlobalizePath(tempPath);
        var globalDest = ProjectSettings.GlobalizePath(destinationPath);
        if (!string.IsNullOrEmpty(globalTemp) && !string.IsNullOrEmpty(globalDest) && File.Exists(globalTemp))
        {
            File.Move(globalTemp, globalDest, overwrite);
            return;
        }

        if (FileAccess.FileExists(destinationPath))
        {
            if (!overwrite)
                throw new IOException($"File already exists and overwrite is disabled: {destinationPath}");
            Delete(destinationPath);
        }

        GodotDirectoryOperations.Rename(tempPath, destinationPath);
    }

    public static void Delete(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!FileAccess.FileExists(path))
            return;

        var err = DirAccess.RemoveAbsolute(path);
        if (err != Error.Ok)
            throw new IOException($"Failed to delete file '{path}': {err}");
    }

    private static bool IsSameFilePath(string sourcePath, string destinationPath)
    {
        if (string.Equals(sourcePath, destinationPath, StringComparison.Ordinal))
            return true;

        // If the destination does not exist yet, it cannot alias the existing
        // source file (critical on case-sensitive macOS APFS / Windows NTFS).
        if (!FileAccess.FileExists(destinationPath))
            return false;

        var globalSrc = ProjectSettings.GlobalizePath(sourcePath);
        var globalDst = ProjectSettings.GlobalizePath(destinationPath);
        if (string.IsNullOrEmpty(globalSrc) || string.IsNullOrEmpty(globalDst))
            return false;

        var canonSrc = GodotPathCanonicalizer.CanonicalizePath(globalSrc);
        var canonDst = GodotPathCanonicalizer.CanonicalizePath(globalDst);
        if (string.Equals(canonSrc, canonDst, StringComparison.Ordinal))
            return true;

        if ((OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            && string.Equals(canonSrc, canonDst, StringComparison.OrdinalIgnoreCase))
            return GodotPathCanonicalizer.AreSameCaseInsensitiveFile(canonSrc, canonDst);

        return false;
    }

    private static IOException CreateOpenException(string path, bool isWrite)
    {
        var openErr = FileAccess.GetOpenError();
        if (!isWrite && (openErr is Error.FileNotFound or Error.DoesNotExist or Error.FileBadPath || !FileAccess.FileExists(path)))
            return new FileNotFoundException($"Cannot open file '{path}': {openErr}", path);
        var mode = isWrite ? "writing" : "reading";
        return new IOException($"Cannot open file '{path}' for {mode}: {openErr}");
    }
}
