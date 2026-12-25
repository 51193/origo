using System;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;
using Origo.Core.Save;
using Origo.Core.Save.Storage;

namespace Origo.Core.Snd;

/// <summary>
///     Save-archive-scoped file access companion for <see cref="SndContext" />.
///     Resolves relative paths into the current save's <c>extra/</c> subdirectory
///     and rejects path traversal attempts.
/// </summary>
internal sealed class SndContextArchiveFileAccess(
    IDataSourceIoGateway dataSourceIo,
    IFileMetaAccess metaAccess,
    DataSourceConverterRegistry converterRegistry,
    IPathResolver pathResolver,
    string saveRootPath,
    ISavePathPolicy savePathPolicy) : ISndArchiveFileAccess
{
    private bool _extraTxActive;
    private Action? _beforeExtraWrite;

    internal void EnterExtraTransaction(Action? beforeExtraWrite)
    {
        if (_extraTxActive)
            throw new InvalidOperationException("Cannot nest extra-directory save transactions.");
        _extraTxActive = true;
        _beforeExtraWrite = beforeExtraWrite;
    }

    internal void ExitExtraTransaction()
    {
        _extraTxActive = false;
        _beforeExtraWrite = null;
    }

    /// <inheritdoc/>
    public DataSourceNode ReadFile(string relativePath)
    {
        var normalized = RejectPathTraversal(relativePath);
        return dataSourceIo.ReadTree(ResolveExtraPath(normalized));
    }

    /// <inheritdoc/>
    public void WriteFile(string relativePath, DataSourceNode node, bool overwrite = true)
    {
        var normalized = RejectPathTraversal(relativePath);
        ArgumentNullException.ThrowIfNull(node);
        var absPath = ResolveExtraPath(normalized);
        _beforeExtraWrite?.Invoke();
        EnsureParentDirectory(absPath);
        dataSourceIo.WriteTree(absPath, node, overwrite);
    }

    /// <inheritdoc/>
    public bool FileExists(string relativePath)
    {
        var normalized = RejectPathTraversal(relativePath);
        return metaAccess.FileExists(ResolveExtraPath(normalized));
    }

    /// <inheritdoc/>
    public T ReadObject<T>(string relativePath)
    {
        var normalized = RejectPathTraversal(relativePath);
        using var node = dataSourceIo.ReadTree(ResolveExtraPath(normalized));
        return converterRegistry.Read<T>(node);
    }

    /// <inheritdoc/>
    public void WriteObject<T>(string relativePath, T value, bool overwrite = true)
    {
        var normalized = RejectPathTraversal(relativePath);
        using var node = converterRegistry.Write(value);
        var absPath = ResolveExtraPath(normalized);
        _beforeExtraWrite?.Invoke();
        EnsureParentDirectory(absPath);
        dataSourceIo.WriteTree(absPath, node, overwrite);
    }

    /// <inheritdoc/>
    public void DeleteFile(string relativePath)
    {
        var normalized = RejectPathTraversal(relativePath);
        var absPath = ResolveExtraPath(normalized);
        if (!metaAccess.FileExists(absPath))
            throw new InvalidOperationException($"File not found in archive: '{relativePath}'.");
        _beforeExtraWrite?.Invoke();
        metaAccess.Delete(absPath);
    }

    private void EnsureParentDirectory(string absPath)
    {
        var parentDir = pathResolver.GetParentDirectory(absPath);
        if (!string.IsNullOrEmpty(parentDir) && !metaAccess.DirectoryExists(parentDir))
            metaAccess.CreateDirectory(parentDir);
    }

    private static string RejectPathTraversal(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.Contains('\0', StringComparison.Ordinal))
            throw new ArgumentException("Archive path must not contain null characters.", nameof(path));

        // Segment-level check (consistent with PathUtility.Combine): only a
        // "." or ".." segment escapes or aliases the archive — a literal
        // substring like "v1..2.map" is allowed. Also reject rooted paths,
        // URI schemes, Windows drive prefixes, and empty path segments.
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith('/')
            || normalized.Contains("://", StringComparison.Ordinal)
            || (normalized.Length >= 2 && char.IsAsciiLetter(normalized[0]) && normalized[1] == ':'))
            throw new ArgumentException(
                $"Archive path must be relative to the save extra/ directory: '{path}'.", nameof(path));

        foreach (var segment in normalized.Split('/'))
        {
            if (segment.Length == 0)
                throw new ArgumentException(
                    $"Archive path must not contain empty segments or trailing separators: '{path}'.", nameof(path));
            if (segment is "." or "..")
                throw new ArgumentException("Path traversal '.' or '..' is not allowed.", nameof(path));
        }

        return normalized;
    }

    private string ResolveExtraPath(string normalizedRelativePath)
    {
        if (!_extraTxActive)
            DefaultSaveStorageService.RecoverPendingExtraRollback(
                dataSourceIo, metaAccess, pathResolver, saveRootPath, savePathPolicy);
        var currentRel = savePathPolicy.GetCurrentDirectory();
        var extraRel = savePathPolicy.GetExtraDirectory(currentRel);
        var fileRel = SavePathLayout.Combine(extraRel, normalizedRelativePath);
        return pathResolver.CombinePath(saveRootPath, fileRel);
    }
}
