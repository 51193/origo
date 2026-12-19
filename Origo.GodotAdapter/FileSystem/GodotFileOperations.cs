using System;
using System.Collections.Generic;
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
    private const int _maxSymlinkHops = 40;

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

        using var src = FileAccess.Open(sourcePath, FileAccess.ModeFlags.Read)
            ?? throw CreateOpenException(sourcePath, isWrite: false);

        if (IsSameFilePath(sourcePath, destinationPath))
            return;

        // Capture source length before opening destination for write so an
        // unresolvable alias (such as a hardlink) cannot truncate the file to
        // 0 bytes and silently succeed with an empty loop.
        var remaining = (long)src.GetLength();

        EnsureParentDirectory(destinationPath);
        using var dst = FileAccess.Open(destinationPath, FileAccess.ModeFlags.Write)
            ?? throw CreateOpenException(destinationPath, isWrite: true);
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

        var canonSrc = CanonicalizePath(globalSrc);
        var canonDst = CanonicalizePath(globalDst);
        if (string.Equals(canonSrc, canonDst, StringComparison.Ordinal))
            return true;

        if ((OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            && string.Equals(canonSrc, canonDst, StringComparison.OrdinalIgnoreCase))
            return AreSameCaseInsensitiveFile(canonSrc, canonDst);

        return false;
    }

    private static string CanonicalizePath(string path)
    {
        try
        {
            // Do NOT call Path.GetFullPath(path) before symlink resolution:
            // on Unix, Path.GetFullPath lexically collapses 'symlink/..' before
            // consulting the filesystem, whereas the OS resolves 'symlink' first
            // and applies '..' to its physical target directory.
            return ResolveSymlinkChain(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
        {
            return path.Replace('\\', '/');
        }
    }

    private static string ResolveSymlinkChain(string rawPath)
    {
        // Anchor relative or drive-relative paths without lexically collapsing
        // '..' segments inside rawPath.
        string rootedPath;
        if (Path.IsPathFullyQualified(rawPath))
        {
            rootedPath = rawPath;
        }
        else if (OperatingSystem.IsWindows() && rawPath.Length >= 2 && rawPath[1] == ':')
        {
            // Anchor Windows drive-relative paths (e.g. "C:foo\bar") against
            // that drive's current directory without collapsing '..' in rawPath[2..].
            var driveCwd = Path.GetFullPath(rawPath[..2]);
            rootedPath = Path.Combine(driveCwd, rawPath[2..]);
        }
        else if (Path.IsPathRooted(rawPath))
        {
            var cwdRoot = Path.GetPathRoot(Directory.GetCurrentDirectory()) ?? string.Empty;
            rootedPath = string.IsNullOrEmpty(cwdRoot)
                ? rawPath
                : cwdRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + rawPath;
        }
        else
        {
            rootedPath = Path.Combine(Directory.GetCurrentDirectory(), rawPath);
        }

        SplitRootAndSegments(rootedPath, out var currentRoot, out var initialSegments);
        if (string.IsNullOrEmpty(currentRoot))
            return Path.GetFullPath(rootedPath);

        var resolvedSegments = new List<string>(initialSegments.Length);
        var pending = new Stack<string>(initialSegments.Length);
        PushReversed(pending, initialSegments);

        var hops = 0;
        while (pending.Count > 0)
        {
            var segment = pending.Pop();
            if (segment == ".")
                continue;

            if (segment == "..")
            {
                // resolvedSegments holds strictly physical (symlink-free) segments,
                // so popping applies '..' to the real physical parent directory.
                if (resolvedSegments.Count > 0)
                    resolvedSegments.RemoveAt(resolvedSegments.Count - 1);
                continue;
            }

            var candidate = BuildPhysicalPath(currentRoot, resolvedSegments, segment);
            var rawTarget = hops < _maxSymlinkHops
                ? TryReadSingleLinkTarget(candidate, hasMoreSegments: pending.Count > 0)
                : null;
            if (rawTarget is null)
            {
                resolvedSegments.Add(segment);
                continue;
            }

            hops++;
            if (Path.IsPathFullyQualified(rawTarget))
            {
                SplitRootAndSegments(rawTarget, out var targetRoot, out var targetSegments);
                currentRoot = targetRoot;
                resolvedSegments.Clear();
                PushReversed(pending, targetSegments);
            }
            else if (Path.IsPathRooted(rawTarget))
            {
                SplitRootAndSegments(rawTarget, out _, out var targetSegments);
                resolvedSegments.Clear();
                PushReversed(pending, targetSegments);
            }
            else
            {
                var targetSegments = rawTarget.Split(
                    [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                    StringSplitOptions.RemoveEmptyEntries);
                PushReversed(pending, targetSegments);
            }
        }

        return BuildPhysicalPath(currentRoot, resolvedSegments);
    }

    private static string? TryReadSingleLinkTarget(string candidate, bool hasMoreSegments)
    {
        FileSystemInfo info = hasMoreSegments
            ? new DirectoryInfo(candidate)
            : (Directory.Exists(candidate) ? new DirectoryInfo(candidate) : new FileInfo(candidate));
        var rawTarget = info.LinkTarget;
        if (rawTarget is null)
            return null;

        // On Windows, junctions/mount points may return NT-prefixed targets
        // (\??\... or \\?\...); let .NET's ResolveLinkTarget normalize those.
        if (OperatingSystem.IsWindows()
            && (rawTarget.StartsWith(@"\??\", StringComparison.Ordinal)
                || rawTarget.StartsWith(@"\\?\", StringComparison.Ordinal)))
            return info.ResolveLinkTarget(returnFinalTarget: false)?.FullName;

        return rawTarget;
    }

    private static void SplitRootAndSegments(string path, out string normalizedRoot, out string[] segments)
    {
        var rawRoot = Path.GetPathRoot(path) ?? string.Empty;
        normalizedRoot = rawRoot.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        var remainder = rawRoot.Length <= path.Length ? path[rawRoot.Length..] : string.Empty;
        segments = remainder.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
    }

    private static void PushReversed(Stack<string> pending, string[] segments)
    {
        for (var i = segments.Length - 1; i >= 0; i--)
            pending.Push(segments[i]);
    }

    private static string BuildPhysicalPath(string root, List<string> segments, string? extraSegment = null)
    {
        if (segments.Count == 0 && extraSegment is null)
            return root;

        var sep = Path.DirectorySeparatorChar;
        var hasTrailingSep = root.Length > 0 && root[^1] == sep;
        var parts = extraSegment is null
            ? string.Join(sep, segments)
            : (segments.Count == 0 ? extraSegment : string.Join(sep, segments) + sep + extraSegment);
        return hasTrailingSep ? root + parts : root + sep + parts;
    }

    private static bool AreSameCaseInsensitiveFile(string canonSrc, string canonDst)
    {
        try
        {
            if (!File.Exists(canonSrc) || !File.Exists(canonDst))
                return false;

            var srcRoot = Path.GetPathRoot(canonSrc);
            var dstRoot = Path.GetPathRoot(canonDst);
            if (string.IsNullOrEmpty(srcRoot) || string.IsNullOrEmpty(dstRoot)
                || !string.Equals(srcRoot, dstRoot, StringComparison.OrdinalIgnoreCase))
                return false;

            var srcTrimmed = Path.TrimEndingDirectorySeparator(canonSrc);
            var dstTrimmed = Path.TrimEndingDirectorySeparator(canonDst);
            if (srcTrimmed.Length <= srcRoot.Length || dstTrimmed.Length <= dstRoot.Length)
                return false;

            var srcSegments = srcTrimmed[srcRoot.Length..].Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries);
            var dstSegments = dstTrimmed[dstRoot.Length..].Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries);
            if (srcSegments.Length == 0 || srcSegments.Length != dstSegments.Length)
                return false;

            // Roots (Windows drive letters C:\ vs c:\ and UNC \\server\share) are
            // always case-insensitive. Walk every subsequent segment from root and
            // require a unique OrdinalIgnoreCase directory entry wherever casing
            // differs, rejecting distinct siblings on case-sensitive volumes or
            // per-directory case-sensitive Windows folders.
            var currentDir = srcRoot;
            for (var i = 0; i < srcSegments.Length; i++)
            {
                if (string.Equals(srcSegments[i], dstSegments[i], StringComparison.Ordinal))
                {
                    currentDir = Path.Combine(currentDir, srcSegments[i]);
                    continue;
                }

                if (!string.Equals(srcSegments[i], dstSegments[i], StringComparison.OrdinalIgnoreCase))
                    return false;

                var matchCount = 0;
                string? matchedEntry = null;
                foreach (var entry in Directory.EnumerateFileSystemEntries(currentDir))
                {
                    var entryName = Path.GetFileName(entry);
                    if (string.Equals(entryName, srcSegments[i], StringComparison.OrdinalIgnoreCase))
                    {
                        matchCount++;
                        matchedEntry = entry;
                    }

                    if (matchCount > 1)
                        return false;
                }

                if (matchCount != 1 || matchedEntry is null)
                    return false;

                currentDir = matchedEntry;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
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
