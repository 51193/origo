using System;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;

namespace Origo.Core.Snd;

/// <summary>
///     BeforeSave-only writable view over the save archive. Reads are always
///     available; writes and deletes require the context-wide BeforeSave hook
///     window, so a retained view cannot mutate the live <c>current/</c>
///     directory after the save snapshot has been installed.
/// </summary>
internal sealed class SndBeforeSaveArchiveAccess : IStrategyArchiveWriteAccess
{
    private readonly ISndArchiveFileAccess _inner;
    private readonly SndContext _owner;

    internal SndBeforeSaveArchiveAccess(ISndArchiveFileAccess inner, SndContext owner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(owner);
        _inner = inner;
        _owner = owner;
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
        if (_owner.IsBeforeSaveHookActive)
            return;

        throw new InvalidOperationException(
            "Save archive writes are only allowed while a BeforeSave hook is executing. " +
            "A retained IBeforeSaveContext cannot write after the save snapshot is installed.");
    }
}
