using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Frame-adjacent runtime capabilities of <see cref="ISndContext" />:
///     the deferred action queue, console submission, and structured logging.
/// </summary>
public interface ISndContextRuntime
{
    /// <summary>Deferred action queue.</summary>
    ISndDeferredActions Deferred { get; }

    /// <summary>Console command submission and output subscription.</summary>
    ISndConsoleAccess ConsoleAccess { get; }

    /// <summary>Structured logger for runtime diagnostics.</summary>
    ILogger Logger { get; }
}
