using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Common capability base shared by all strategy hook contexts
///     (<see cref="IStrategyContext" />, <see cref="IBeforeSaveContext" />, and
///     <see cref="IBeforeQuitContext" />). Exposes blackboards, structured
///     logging, and read-only archive/content access without phase-specific
///     write, scheduling, or state-machine capabilities.
/// </summary>
public interface IStrategyHookContext : ISndBlackboardAccess
{
    /// <summary>Structured logger for strategy diagnostics.</summary>
    ILogger Logger { get; }

    /// <summary>Read-only access to the active save's <c>extra/</c> files.</summary>
    ISndArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
