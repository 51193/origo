using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeSave</c> hooks while the save workflow owns
///     the progress run. The save-scoped extra/ files are writable here so the
///     save is written as one consistent unit; save requests, progress
///     state-machine mutation, and other persistence/lifecycle orchestration
///     stay host/UI-only.
/// </summary>
public interface IBeforeSaveContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>
    ///     Save-scoped extra/ file access. Reads stay available; writes are
    ///     accepted only while a BeforeSave hook is executing (the window is
    ///     context-wide), so a retained view cannot write after the snapshot is
    ///     installed.
    /// </summary>
    IStrategyArchiveWriteAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
