using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeSave</c> hooks while the save workflow owns
///     the progress run. The save-scoped extra/ files are writable here so the
///     save is written as one consistent unit. Save requests and other
///     persistence/lifecycle orchestration stay host/UI-only; progress
///     state machines are owned by the runtime hook view and are not available
///     to this hook. The state-machine mutation ban is phase-wide: runtime hooks
///     invoked from this save phase (for example a spawned entity's
///     <c>AfterSpawn</c>) are also rejected.
/// </summary>
public interface IBeforeSaveContext : ISndBlackboardAccess, ISndDeferredActions
{
    /// <summary>Structured logger for save-hook diagnostics.</summary>
    ILogger Logger { get; }

    /// <summary>
    ///     Save-scoped extra/ file access. Reads stay available; writes are
    ///     accepted only during the save window that created this context.
    ///     A view retained from an earlier save is rejected, so it cannot
    ///     mutate <c>current/</c> after its snapshot is installed or during a
    ///     later save.
    /// </summary>
    IStrategyArchiveWriteAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
