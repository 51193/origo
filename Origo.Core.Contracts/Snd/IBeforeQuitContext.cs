using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeQuit</c> hooks during entity teardown. It is
///     read-only for save-scoped files and does not expose a save request or
///     progress state-machine mutation; the save workflow is the only writer.
/// </summary>
public interface IBeforeQuitContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>Read-only access to the active save's extra/ files.</summary>
    IStrategyArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
