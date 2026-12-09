using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeQuit</c> hooks during entity teardown. It is
///     read-only for save-scoped files and exposes no persistence/lifecycle
///     orchestration or progress state-machine mutation; host/UI code owns
///     those operations.
/// </summary>
public interface IBeforeQuitContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>Read-only access to the active save's extra/ files.</summary>
    IStrategyArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
