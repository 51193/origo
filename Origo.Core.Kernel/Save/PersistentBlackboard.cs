using System.Threading;
using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Save.Storage;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Save;

/// <summary>
///     Decorator blackboard: wraps an inner <see cref="IBlackboard" /> and
///     automatically serializes to a specified file path on every mutation.
///     All mutation operations are thread-safe via a lock.
/// </summary>
internal sealed class PersistentBlackboard : IBlackboard
{
    private readonly IDataSourceIoGateway _dataSourceIo;
    private readonly string _filePath;
    private readonly IFileMetaAccess _metaAccess;
    private readonly IPathResolver _pathResolver;
    private readonly IBlackboard _inner;
    private readonly Lock _lock = new();
    private readonly DataSourceConverterRegistry _registry;
    private readonly ILogger _logger;

    /// <summary>
    ///     Creates a persistent blackboard instance, wrapping the specified
    ///     inner blackboard and binding it to a disk file path.
    /// </summary>
    public PersistentBlackboard(
        IFileMetaAccess metaAccess,
        IPathResolver pathResolver,
        string filePath,
        IDataSourceIoGateway dataSourceIo,
        DataSourceConverterRegistry registry,
        IBlackboard inner,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(metaAccess);
        _metaAccess = metaAccess;
        ArgumentNullException.ThrowIfNull(pathResolver);
        _pathResolver = pathResolver;
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path cannot be null or whitespace.", nameof(filePath));
        _filePath = filePath;
        ArgumentNullException.ThrowIfNull(dataSourceIo);
        _dataSourceIo = dataSourceIo;
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    ///     Sets a key-value pair and atomically persists to disk. If disk
    ///     persistence throws, the in-memory blackboard is rolled back to its
    ///     pre-call snapshot so memory and disk never diverge.
    /// </summary>
    public void SetValue<T>(string key, T value)
    {
        lock (_lock)
        {
            MutateAndPersist(() => _inner.SetValue(key, value));
        }
    }

    /// <summary>
    ///     Attempts to get the value of the specified key; found is false
    ///     when not found.
    /// </summary>
    public (bool found, T? value) TryGet<T>(string key)
    {
        lock (_lock)
        {
            return _inner.TryGet<T>(key);
        }
    }

    /// <summary>
    ///     Clears all key-value pairs from the blackboard and persists
    ///     the empty state to disk, rolling back on persistence failure.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
        {
            MutateAndPersist(() => _inner.Clear());
        }
    }

    /// <summary>
    ///     Removes the entry with the given key if present and persists
    ///     the updated state to disk when an entry was removed, rolling back
    ///     on persistence failure.
    /// </summary>
    public bool Remove(string key)
    {
        lock (_lock)
        {
            if (!_inner.ContainsKey(key))
                return false;
            MutateAndPersist(() => _inner.Remove(key));
            return true;
        }
    }

    /// <summary>
    ///     Returns whether an entry exists for the given key.
    /// </summary>
    public bool ContainsKey(string key)
    {
        lock (_lock)
        {
            return _inner.ContainsKey(key);
        }
    }

    /// <summary>
    ///     Gets the set of all registered keys in the blackboard.
    /// </summary>
    public IReadOnlyCollection<string> GetKeys()
    {
        lock (_lock)
        {
            return _inner.GetKeys();
        }
    }

    /// <summary>
    ///     Serializes all key-value pairs in the blackboard to a typed-data
    ///     dictionary.
    /// </summary>
    public IReadOnlyDictionary<string, TypedData> SerializeAll()
    {
        lock (_lock)
        {
            return _inner.SerializeAll();
        }
    }

    /// <summary>
    ///     Restores all blackboard key-value pairs from a typed-data
    ///     dictionary and persists to disk, rolling back on persistence failure.
    /// </summary>
    public void DeserializeAll(IReadOnlyDictionary<string, TypedData> data)
    {
        lock (_lock)
        {
            MutateAndPersist(() => _inner.DeserializeAll(data));
        }
    }

    private void MutateAndPersist(Action mutate)
    {
        var snapshot = _inner.SerializeAll();
        mutate();
        try
        {
            Persist();
        }
        catch
        {
            _inner.DeserializeAll(snapshot);
            throw;
        }
    }

    private const string _tempSuffix = ".tmp.json";
    private const string _backupSuffix = ".bak.json";

    /// <summary>
    ///     Restores state from disk at startup. If the file does not exist,
    ///     this is a no-op. Stale temporary files from an interrupted atomic
    ///     write are cleaned up automatically; a leftover backup file is
    ///     restored when the primary file is missing and deleted when the
    ///     primary file is already present.
    /// </summary>
    public void LoadFromDisk()
    {
        lock (_lock)
        {
            var tempPath = _filePath + _tempSuffix;
            if (_metaAccess.FileExists(tempPath))
                _metaAccess.Delete(tempPath);

            var backupPath = _filePath + _backupSuffix;
            if (!_metaAccess.FileExists(_filePath) && _metaAccess.FileExists(backupPath))
                _metaAccess.Rename(backupPath, _filePath);
            else if (_metaAccess.FileExists(_filePath) && _metaAccess.FileExists(backupPath))
                _metaAccess.Delete(backupPath);

            if (!_metaAccess.FileExists(_filePath))
                return;

            try
            {
                using var node = _dataSourceIo.ReadTree(_filePath);
                _inner.DeserializeAll(_registry.Read<IReadOnlyDictionary<string, TypedData>>(node));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"Failed to load the persistent system blackboard '{_filePath}'. " +
                    "If it contains a custom type, register that type's name mapping and converter " +
                    "through OrigoHostOptions.ConfigureStartupRegistry (Core) or the adapter entry's " +
                    "ConfigureStartupRegistry hook before constructing the host; otherwise remove the file.",
                    ex);
            }
        }
    }

    private void Persist()
    {
        var data = _inner.SerializeAll();
        using var node = _registry.Write<IReadOnlyDictionary<string, TypedData>>(data);

        var parentDir = _pathResolver.GetParentDirectory(_filePath);
        if (!string.IsNullOrEmpty(parentDir) && !_metaAccess.DirectoryExists(parentDir))
            _metaAccess.CreateDirectory(parentDir);

        var tempPath = _filePath + _tempSuffix;
        var backupPath = _filePath + _backupSuffix;
        _dataSourceIo.WriteTree(tempPath, node);

        var hadExisting = _metaAccess.FileExists(_filePath);
        if (hadExisting)
        {
            if (_metaAccess.FileExists(backupPath))
                _metaAccess.Delete(backupPath);
            _metaAccess.Rename(_filePath, backupPath);
        }

        try
        {
            _metaAccess.Rename(tempPath, _filePath);
        }
        catch
        {
            if (hadExisting && _metaAccess.FileExists(backupPath) && !_metaAccess.FileExists(_filePath))
            {
                try
                {
                    _metaAccess.Rename(backupPath, _filePath);
                }
                catch
                {
                    // Best-effort rollback; LoadFromDisk still recovers .bak.json on next startup.
                }
            }

            if (_metaAccess.FileExists(tempPath))
            {
                try
                {
                    _metaAccess.Delete(tempPath);
                }
                catch
                {
                    // Best-effort temp cleanup; never mask the original rename failure.
                }
            }

            throw;
        }

        // The atomic rename above has already committed the new state to disk.
        // Removing the stale backup is best-effort (matching SaveAtomicWriter):
        // a transient lock must not fail a committed mutation, and the next
        // Persist() or LoadFromDisk() cleans up any leftover .bak.json.
        try
        {
            if (_metaAccess.FileExists(backupPath))
                _metaAccess.Delete(backupPath);
        }
        catch (Exception ex)
        {
            _logger.Log(LogLevel.Warning, nameof(PersistentBlackboard),
                new LogMessageBuilder()
                    .AddContext("backupPath", backupPath)
                    .Build($"Failed to delete post-commit backup file after atomic rename: {ex.Message}"));
        }
    }
}
