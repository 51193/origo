using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeQuit</c> hooks during entity teardown. It is
///     read-only for save-scoped files and exposes no persistence/lifecycle
///     orchestration or progress state-machine mutation. Persistence/lifecycle
///     orchestration stays host/UI-only; progress state machines are owned by
///     the runtime hook view and are not available to this hook. The
///     state-machine mutation ban is phase-wide: runtime hooks invoked from this
///     quit phase are also rejected.
/// </summary>
public interface IBeforeQuitContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>Structured logger for quit-hook diagnostics.</summary>
    ILogger Logger { get; }

    /// <summary>Read-only access to the active save's extra/ files.</summary>
    IStrategyArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
