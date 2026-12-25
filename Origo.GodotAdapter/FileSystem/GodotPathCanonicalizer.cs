using System;
using System.Collections.Generic;
using System.IO;

namespace Origo.GodotAdapter.FileSystem;

/// <summary>
///     Engine-independent filesystem path canonicalization and case-insensitive
///     alias detection helpers used by <see cref="GodotFileOperations" />.
///     Extracted from the Godot-bound file operations class so symlink-chain
///     resolution and case-insensitive path comparison are unit-tested directly
///     under pure .NET without requiring a live Godot engine runtime.
/// </summary>
internal static class GodotPathCanonicalizer
{
    private const int _maxSymlinkHops = 40;

    internal static string CanonicalizePath(string path)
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

    internal static string ResolveSymlinkChain(string rawPath)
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

    internal static void SplitRootAndSegments(string path, out string normalizedRoot, out string[] segments)
    {
        var rawRoot = Path.GetPathRoot(path) ?? string.Empty;
        normalizedRoot = rawRoot.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        var remainder = rawRoot.Length <= path.Length ? path[rawRoot.Length..] : string.Empty;
        segments = remainder.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
    }

    internal static string BuildPhysicalPath(string root, List<string> segments, string? extraSegment = null)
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

    internal static bool AreSameCaseInsensitiveFile(string canonSrc, string canonDst)
    {
        try
        {
            if (!File.Exists(canonSrc) || !File.Exists(canonDst))
                return false;

            SplitRootAndSegments(canonSrc, out var srcRoot, out var srcSegments);
            SplitRootAndSegments(canonDst, out var dstRoot, out var dstSegments);
            if (string.IsNullOrEmpty(srcRoot) || string.IsNullOrEmpty(dstRoot)
                || !string.Equals(srcRoot, dstRoot, StringComparison.OrdinalIgnoreCase)
                || srcSegments.Length == 0 || srcSegments.Length != dstSegments.Length)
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

    private static void PushReversed(Stack<string> pending, string[] segments)
    {
        for (var i = segments.Length - 1; i >= 0; i--)
            pending.Push(segments[i]);
    }
}
