using System;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Frame-adjacent runtime capabilities of <see cref="ISndContext" />:
///     deferred actions, console command submission and output subscription,
///     and structured logging.
/// </summary>
public interface ISndContextRuntime : ISndDeferredActions
{
    /// <summary>Structured logger for runtime diagnostics.</summary>
    ILogger Logger { get; }

    /// <summary>Submit a console command line. Returns false if no input queue is injected.</summary>
    bool TrySubmitConsoleCommand(string commandLine);

    /// <summary>Subscribe to console output. Returns a subscription ID.</summary>
    long SubscribeConsoleOutput(Action<string> onLine);

    /// <summary>Unsubscribe from console output.</summary>
    void UnsubscribeConsoleOutput(long subscriptionId);
}
