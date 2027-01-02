using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Utility;

namespace Origo.TestSupport;

/// <summary>
///     A pure in-memory <see cref="IFileSystem" /> implementation, with no dependency on any physical
///     file system or engine API.
/// </summary>
public sealed class MemoryFileSystem : IFileSystem
{
    private readonly HashSet<string> _directories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    /// <summary>Number of times <see cref="ReadAllText" /> has been called.</summary>
    public int ReadAllTextCallCount { get; private set; }

    /// <summary>Optional hook invoked before a directory deletion to simulate I/O failures.</summary>
    public Action<string>? BeforeDeleteDirectory { get; set; }

    /// <summary>Writes a file, creating any missing parent directories.</summary>
    public void SeedFile(string path, string content) => WriteAllText(path, content, overwrite: true);

    /// <inheritdoc />
    public bool FileExists(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _files.ContainsKey(Normalize(path));
    }

    /// <inheritdoc />
    public bool DirectoryExists(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = NormalizeDirectory(path);
        var prefix = EnsureDirectoryPrefix(normalized);
        return _directories.Contains(normalized) ||
               _files.Keys.Any(f => IsUnderDirectory(f, normalized, prefix));
    }

    /// <inheritdoc />
    public string ReadAllText(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadAllTextCallCount++;
        var normalized = Normalize(path);
        if (!_files.TryGetValue(normalized, out var content))
            throw new FileNotFoundException($"File not found: {normalized}", normalized);
        return content;
    }

    /// <inheritdoc />
    public void WriteAllText(string path, string content, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = Normalize(path);
        if (!overwrite && _files.ContainsKey(normalized))
            throw new IOException($"File already exists: {normalized}");

        _files[normalized] = content;
        EnsureParents(normalized);
    }

    /// <inheritdoc />
    public void Copy(string sourcePath, string destinationPath, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(destinationPath);
        var source = Normalize(sourcePath);
        var destination = Normalize(destinationPath);
        if (!_files.TryGetValue(source, out var content))
            throw new FileNotFoundException("Source not found.", source);

        if (!overwrite && _files.ContainsKey(destination))
            throw new IOException($"File already exists: {destination}");

        _files[destination] = content;
        EnsureParents(destination);
    }

    /// <inheritdoc />
    public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive)
    {
        ArgumentNullException.ThrowIfNull(directoryPath);
        ArgumentNullException.ThrowIfNull(searchPattern);
        var normalized = NormalizeDirectory(directoryPath);
        var prefix = EnsureDirectoryPrefix(normalized);
        foreach (var file in _files.Keys.ToArray())
        {
            if (!IsUnderDirectory(file, normalized, prefix))
                continue;

            if (!recursive)
            {
                var rest = file[prefix.Length..];
                if (rest.Contains('/'))
                    continue;
            }

            var fileName = file[(file.LastIndexOf('/') + 1)..];
            if (searchPattern is "*" or "*.*" ||
                FileSystemName.MatchesSimpleExpression(searchPattern, fileName, ignoreCase: false))
                yield return file;
        }
    }

    /// <inheritdoc />
    public void CreateDirectory(string directoryPath)
    {
        ArgumentNullException.ThrowIfNull(directoryPath);
        var normalized = NormalizeDirectory(directoryPath);
        if (normalized.Length == 0)
            return;

        _directories.Add(normalized);
        EnsureParents(normalized);
    }

    /// <inheritdoc />
    public void Delete(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = Normalize(path);
        _files.Remove(normalized);
    }

    /// <inheritdoc />
    public string CombinePath(string basePath, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(basePath);
        var normalizedBase = NormalizeDirectory(basePath);
        var normalizedRelative = relativePath is null ? string.Empty : Normalize(relativePath);
        var combined = PathUtility.Combine(normalizedBase, normalizedRelative);
        return normalizedBase.Length == 0 ? combined.TrimStart('/') : combined;
    }

    /// <inheritdoc />
    public string GetParentDirectory(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PathUtility.GetParentDirectory(Normalize(path));
    }

    /// <inheritdoc />
    public IEnumerable<string> EnumerateDirectories(string directoryPath)
    {
        ArgumentNullException.ThrowIfNull(directoryPath);
        var normalized = NormalizeDirectory(directoryPath);
        var prefix = EnsureDirectoryPrefix(normalized);
        var children = new HashSet<string>(StringComparer.Ordinal);

        foreach (var dir in _directories.ToArray())
        {
            if (!IsUnderDirectory(dir, normalized, prefix))
                continue;
            var rest = dir[prefix.Length..];
            var slash = rest.IndexOf('/');
            if (slash >= 0)
                rest = rest[..slash];
            if (rest.Length > 0)
                children.Add(prefix + rest);
        }

        foreach (var file in _files.Keys.ToArray())
        {
            if (!IsUnderDirectory(file, normalized, prefix))
                continue;
            var rest = file[prefix.Length..];
            var slash = rest.IndexOf('/');
            if (slash > 0)
                children.Add(string.Concat(prefix, rest.AsSpan(0, slash)));
        }

        return children;
    }

    /// <inheritdoc />
    public void Rename(string sourcePath, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(destinationPath);
        var src = NormalizeDirectory(sourcePath);
        var dst = NormalizeDirectory(destinationPath);

        var srcIsFile = _files.ContainsKey(src);
        var srcIsDir = DirectoryExists(src);
        if (!srcIsFile && !srcIsDir)
            throw new FileNotFoundException($"Source path not found: {src}", src);

        if (string.Equals(src, dst, StringComparison.Ordinal))
            return;

        if (_files.ContainsKey(dst) || DirectoryExists(dst))
            throw new IOException($"Destination path already exists: {dst}");

        var srcPrefix = EnsureDirectoryPrefix(src);
        var dstPrefix = EnsureDirectoryPrefix(dst);
        if (srcIsDir && IsUnderDirectory(dst, src, srcPrefix))
            throw new IOException($"Cannot rename directory '{src}' into a descendant of itself ('{dst}').");

        var filesToMove = _files.Keys
            .Where(f => f == src || IsUnderDirectory(f, src, srcPrefix))
            .ToList();
        foreach (var file in filesToMove)
        {
            var newPath = file == src ? dst : string.Concat(dstPrefix, file.AsSpan(srcPrefix.Length));
            _files[newPath] = _files[file];
            _files.Remove(file);
            EnsureParents(newPath);
        }

        var dirsToMove = _directories
            .Where(d => d == src || IsUnderDirectory(d, src, srcPrefix))
            .ToList();
        foreach (var dir in dirsToMove)
        {
            var newDir = dir == src ? dst : string.Concat(dstPrefix, dir.AsSpan(srcPrefix.Length));
            _directories.Remove(dir);
            _directories.Add(newDir);
        }

        if (srcIsDir)
            _directories.Add(dst);
        EnsureParents(dst);
    }

    /// <inheritdoc />
    public void DeleteDirectory(string directoryPath)
    {
        ArgumentNullException.ThrowIfNull(directoryPath);
        BeforeDeleteDirectory?.Invoke(directoryPath);
        var normalized = NormalizeDirectory(directoryPath);
        var prefix = EnsureDirectoryPrefix(normalized);

        var filesToRemove = _files.Keys
            .Where(f => IsUnderDirectory(f, normalized, prefix))
            .ToList();
        foreach (var file in filesToRemove)
            _files.Remove(file);

        var dirsToRemove = _directories
            .Where(d => d == normalized || IsUnderDirectory(d, normalized, prefix))
            .ToList();
        foreach (var dir in dirsToRemove)
            _directories.Remove(dir);
    }

    private static string Normalize(string path) => path.Replace('\\', '/').Trim();

    private static string NormalizeDirectory(string path) =>
        PathUtility.NormalizeDirectoryPath(Normalize(path));

    private static string EnsureDirectoryPrefix(string normalizedDirectory) =>
        normalizedDirectory.EndsWith('/') ? normalizedDirectory : normalizedDirectory + "/";

    private static bool IsUnderDirectory(string path, string normalizedDirectory, string prefix) =>
        !string.IsNullOrEmpty(normalizedDirectory)
        && path.StartsWith(prefix, StringComparison.Ordinal)
        && (normalizedDirectory.EndsWith('/') || (path.Length > prefix.Length && path[prefix.Length] != '/'));

    private void EnsureParents(string filePath)
    {
        var current = Normalize(filePath);
        while (!string.IsNullOrEmpty(current) && !IsRoot(current))
        {
            string parent;
            try
            {
                parent = PathUtility.GetParentDirectory(current);
            }
            catch (InvalidOperationException)
            {
                break;
            }

            if (string.IsNullOrEmpty(parent))
                break;

            _directories.Add(parent);
            if (IsRoot(parent))
                break;

            current = parent;
        }
    }

    private static bool IsRoot(string normalizedPath) =>
        normalizedPath == "/"
        || normalizedPath.EndsWith("://", StringComparison.Ordinal)
        || (normalizedPath.Length is 2 or 3
            && char.IsAsciiLetter(normalizedPath[0])
            && normalizedPath[1] == ':'
            && (normalizedPath.Length == 2 || normalizedPath[2] == '/'));
}
