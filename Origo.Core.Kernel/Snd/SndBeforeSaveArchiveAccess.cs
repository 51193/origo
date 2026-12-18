using System;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;

namespace Origo.Core.Snd;

/// <summary>
///     BeforeSave-only writable view over the save archive. Reads are always
///     available; writes and deletes require the save-scoped BeforeSave hook
///     window that created this view, so a view retained from an earlier save
///     cannot mutate the live <c>current/</c> directory.
/// </summary>
internal sealed class SndBeforeSaveArchiveAccess : IStrategyArchiveWriteAccess
{
    private readonly IStrategyArchiveWriteAccess _inner;
    private readonly SndContext _owner;
    private readonly long _windowId;

    internal SndBeforeSaveArchiveAccess(IStrategyArchiveWriteAccess inner, SndContext owner, long windowId)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(owner);
        _inner = inner;
        _owner = owner;
        _windowId = windowId;
    }

    /// <inheritdoc />
    public DataSourceNode ReadFile(string relativePath) => _inner.ReadFile(relativePath);

    /// <inheritdoc />
    public void WriteFile(string relativePath, DataSourceNode node, bool overwrite = true)
    {
        ThrowIfWriteWindowClosed();
        _inner.WriteFile(relativePath, node, overwrite);
    }

    /// <inheritdoc />
    public bool FileExists(string relativePath) => _inner.FileExists(relativePath);

    /// <inheritdoc />
    public T ReadObject<T>(string relativePath) => _inner.ReadObject<T>(relativePath);

    /// <inheritdoc />
    public void WriteObject<T>(string relativePath, T value, bool overwrite = true)
    {
        ThrowIfWriteWindowClosed();
        _inner.WriteObject(relativePath, value, overwrite);
    }

    /// <inheritdoc />
    public void DeleteFile(string relativePath)
    {
        ThrowIfWriteWindowClosed();
        _inner.DeleteFile(relativePath);
    }

    private void ThrowIfWriteWindowClosed()
    {
        if (_owner.IsBeforeSaveWindowActive(_windowId))
            return;

        throw new InvalidOperationException(
            "Save archive writes are only allowed during the BeforeSave hook window that " +
            "received this context. A retained IBeforeSaveContext cannot write after its " +
            "save snapshot is installed or into a later save.");
    }
}
