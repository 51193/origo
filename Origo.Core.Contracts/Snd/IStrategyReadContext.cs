using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Common read-only capability base shared by all strategy hook contexts
///     (<see cref="IStrategyContext" />, <see cref="IBeforeSaveContext" />, and
///     <see cref="IBeforeQuitContext" />). Allows shared strategy helper methods
///     to accept any hook context without depending on phase-specific write or
///     scheduling capabilities.
/// </summary>
public interface IStrategyReadContext : ISndBlackboardAccess
{
    /// <summary>Structured logger for strategy diagnostics.</summary>
    ILogger Logger { get; }

    /// <summary>Read-only access to the active save's extra/ files.</summary>
    IStrategyArchiveReadAccess ArchiveFiles { get; }

    /// <summary>Read-only static content access and template cloning.</summary>
    IStrategyContentReadAccess Content { get; }
}
