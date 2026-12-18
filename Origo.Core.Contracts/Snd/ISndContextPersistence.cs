using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Persistence capabilities of <see cref="ISndContext" />: save operations,
///     save-related lifecycle entry points, save-internal file access, and the
///     save root paths.
/// </summary>
public interface ISndContextPersistence
{
    /// <summary>Save read/write and level switching.</summary>
    ISndSaveOperations Save { get; }

    /// <summary>Save lifecycle entry points: continue game, initial save, main menu entry.</summary>
    ISndLifecycleOperations Lifecycle { get; }

    /// <summary>Save-internal file access (paths relative to the save's extra/ subdirectory).</summary>
    IStrategyArchiveWriteAccess ArchiveFileAccess { get; }

    /// <summary>Current save root path.</summary>
    string SaveRootPath { get; }

    /// <summary>Initial save root path.</summary>
    string InitialSaveRootPath { get; }
}
