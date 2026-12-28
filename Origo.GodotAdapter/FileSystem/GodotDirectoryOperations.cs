using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using Godot;
using Origo.Core.Utility;

namespace Origo.GodotAdapter.FileSystem;

/// <summary>
///     Static helper wrapping Godot <c>DirAccess</c> for directory
///     existence checks, creation, enumeration, and deletion.
/// </summary>
internal static class GodotDirectoryOperations
{
    public static bool Exists(string path) => DirAccess.DirExistsAbsolute(path);

    public static void Create(string directoryPath)
    {
        var err = DirAccess.MakeDirRecursiveAbsolute(directoryPath);
        if (err != Error.Ok)
            throw new IOException($"Failed to create directory '{directoryPath}': {err}");
    }

    public static IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive)
    {
        using var dir = DirAccess.Open(directoryPath) ?? throw new DirectoryNotFoundException($"Cannot open directory: {directoryPath}");
        dir.IncludeHidden = true;
        var normalizedDir = PathUtility.NormalizeDirectoryPath(directoryPath);
        IEnumerable<string> fileNames = dir.GetFiles();

        if (!string.IsNullOrEmpty(searchPattern) && searchPattern != "*")
            fileNames = fileNames.Where(f =>
                FileSystemName.MatchesSimpleExpression(searchPattern, f, ignoreCase: true));

        var result = fileNames.Select(f => CombineChildName(normalizedDir, f)).ToList();

        if (recursive)
            foreach (var subdir in dir.GetDirectories())
            {
                var subPath = CombineChildName(normalizedDir, subdir);
                // Do not traverse symlinked directories: a cycle would recurse
                // infinitely and a link outside the save root would leak files.
                if (IsSymbolicLink(subPath))
                    continue;
                result.AddRange(EnumerateFiles(subPath, searchPattern, true));
            }

        return result;
    }

    public static IEnumerable<string> EnumerateDirectories(string directoryPath)
    {
        using var dir = DirAccess.Open(directoryPath) ?? throw new DirectoryNotFoundException($"Cannot open directory: {directoryPath}");
        dir.IncludeHidden = true;
        var normalizedDir = PathUtility.NormalizeDirectoryPath(directoryPath);
        return [.. dir.GetDirectories().Select(d => CombineChildName(normalizedDir, d))];
    }

    /// <summary>
    ///     Joins a filesystem-enumerated single-segment child name onto a
    ///     normalized directory path, preserving scheme (<c>user://</c>,
    ///     <c>res://</c>) and filesystem/drive roots while rejecting path
    ///     separators in <paramref name="childName" />.
    /// </summary>
    internal static string CombineChildName(string normalizedDirectory, string childName)
    {
        ArgumentNullException.ThrowIfNull(normalizedDirectory);
        ArgumentException.ThrowIfNullOrEmpty(childName);
        if (childName.IndexOfAny(['/', '\\']) >= 0)
            throw new ArgumentException(
                $"Enumerated child name must be a single path segment without separators: '{childName}'",
                nameof(childName));

        if (normalizedDirectory.Length == 0)
            return childName;

        return normalizedDirectory[^1] is '/' or '\\'
            ? $"{normalizedDirectory}{childName}"
            : $"{normalizedDirectory}/{childName}";
    }

    public static void Rename(string sourcePath, string destinationPath)
    {
        using var dir = DirAccess.Open(PathUtility.GetParentDirectory(sourcePath)) ?? throw new DirectoryNotFoundException(
                $"Cannot open parent directory for rename: {sourcePath}");
        var err = dir.Rename(sourcePath, destinationPath);
        if (err != Error.Ok)
            throw new IOException(
                $"Failed to rename '{sourcePath}' to '{destinationPath}': {err}");
    }

    /// <summary>
    ///     Recursively deletes all files and subdirectory contents under the
    ///     given directory, including hidden (dot-prefixed) files such as the
    ///     save write-in-progress marker. Symlinked subdirectories are unlinked
    ///     without recursing into their targets. Afterwards it removes the
    ///     directory container itself through its parent handle.
    /// </summary>
    public static void DeleteRecursive(string directoryPath)
    {
        if (!DirAccess.DirExistsAbsolute(directoryPath))
            return;

        var normalizedDir = PathUtility.NormalizeDirectoryPath(directoryPath);

        if (!IsSymbolicLink(normalizedDir))
        {
            using var dir = DirAccess.Open(directoryPath) ?? throw new IOException(
                $"Failed to open directory for deletion '{directoryPath}': {DirAccess.GetOpenError()}");
            dir.IncludeHidden = true;

            foreach (var file in dir.GetFiles())
            {
                var fileErr = dir.Remove(file);
                if (fileErr != Error.Ok)
                    throw new IOException($"Failed to delete file '{file}' in '{directoryPath}': {fileErr}");
            }

            foreach (var subdir in dir.GetDirectories())
            {
                var subPath = CombineChildName(normalizedDir, subdir);
                if (IsSymbolicLink(subPath))
                {
                    var linkErr = dir.Remove(subdir);
                    if (linkErr != Error.Ok)
                        throw new IOException($"Failed to delete symlink directory '{subPath}': {linkErr}");
                }
                else
                {
                    DeleteRecursive(subPath);
                }
            }
        }

        // Remove the empty directory container through its parent handle first
        // (reliable for user:// paths), falling back to DirAccess.RemoveAbsolute
        // and System.IO.Directory.Delete so stale empty containers (such as a
        // previous .bak slot on Windows) do not block subsequent renames.
        var slashPath = normalizedDir.Replace('\\', '/');
        var slash = slashPath.LastIndexOf('/');
        var leaf = slash < 0 ? slashPath : slashPath[(slash + 1)..];
        if (string.IsNullOrEmpty(leaf))
            return;
        var parentPath = slash < 0 ? "." : slashPath[..^leaf.Length];
        using var parentDir = DirAccess.Open(parentPath);
        var removeErr = parentDir?.Remove(leaf) ?? Error.CantOpen;
        if (removeErr != Error.Ok && DirAccess.DirExistsAbsolute(normalizedDir))
        {
            var removeAbsErr = DirAccess.RemoveAbsolute(normalizedDir);
            if (DirAccess.DirExistsAbsolute(normalizedDir))
            {
                var osPath = ProjectSettings.GlobalizePath(normalizedDir);
                if (!string.IsNullOrEmpty(osPath) && Directory.Exists(osPath))
                    Directory.Delete(osPath, recursive: false);

                if (DirAccess.DirExistsAbsolute(normalizedDir))
                    throw new IOException(
                        $"Failed to remove empty directory container '{normalizedDir}': parent={removeErr}, absolute={removeAbsErr}");
            }
        }
    }

    private static bool IsSymbolicLink(string path)
    {
        var osPath = ProjectSettings.GlobalizePath(path);
        if (string.IsNullOrEmpty(osPath))
            return false;

        try
        {
            return new DirectoryInfo(osPath).LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }
}
