using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeSave</c> hooks while the save workflow owns
///     the progress run. The save-scoped extra/ files are writable here so the
///     save is written as one consistent unit; a new save request and progress
///     state-machine mutation are not exposed.
/// </summary>
public interface IBeforeSaveContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>
    ///     Save-scoped extra/ file access. Reads stay available; writes are
    ///     accepted only while the BeforeSave hook is executing, so a retained
    ///     view cannot write after the snapshot is installed.
    /// </summary>
    IStrategyArchiveWriteAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
