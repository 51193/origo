using System;
using Origo.Core.Abstractions.Console;

namespace Origo.Core.Runtime.Console;

/// <summary>
///     Base class for console command handlers. Derived classes only need to declare
///     Name, HelpText, MinPositionalArgs, and MaxPositionalArgs, and implement the ExecuteCore method.
///     The base class automatically handles argument count validation and invalid input messaging.
/// </summary>
public abstract class ConsoleCommandHandlerBase : IConsoleCommandHandler
{
    /// <summary>The command name used to dispatch invocations.</summary>
    public abstract string Name { get; }

    /// <summary>Help text describing the command's usage.</summary>
    public abstract string HelpText { get; }

    /// <summary>Minimum number of positional arguments required.</summary>
    public abstract int MinPositionalArgs { get; }

    /// <summary>Maximum number of positional arguments allowed; negative means unlimited.</summary>
    public abstract int MaxPositionalArgs { get; }

    /// <summary>
    ///     Whether this handler accepts named (<c>key=value</c>) arguments.
    ///     Defaults to <c>false</c>; commands that do not opt in reject any
    ///     unexpected named arguments instead of ignoring them.
    /// </summary>
    protected virtual bool AllowNamedArgs => false;

    /// <summary>
    ///     Validates the positional argument count and named-argument allowance
    ///     against the declared bounds, then delegates to <see cref="ExecuteCore" />.
    /// </summary>
    public bool TryExecute(CommandInvocation invocation, IConsoleOutputChannel outputChannel, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentNullException.ThrowIfNull(outputChannel);

        if (!AllowNamedArgs && invocation.NamedArgs.Count > 0)
        {
            errorMessage = $"{ConsoleMessages.InvalidArgumentCount} {HelpText}";
            return false;
        }

        var count = invocation.PositionalArgs.Count;

        if (count < MinPositionalArgs || (MaxPositionalArgs >= 0 && count > MaxPositionalArgs))
        {
            errorMessage = $"{ConsoleMessages.InvalidArgumentCount} {HelpText}";
            return false;
        }

        return ExecuteCore(invocation, outputChannel, out errorMessage);
    }

    /// <summary>
    ///     Implemented by subclasses for command-specific logic; argument counts have already been validated
    ///     by this point.
    /// </summary>
    protected abstract bool ExecuteCore(CommandInvocation invocation, IConsoleOutputChannel outputChannel,
        out string? errorMessage);
}
