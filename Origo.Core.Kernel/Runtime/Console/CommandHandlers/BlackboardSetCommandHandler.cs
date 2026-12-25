using System;
using Origo.Core.Abstractions.Console;
using Origo.Core.Save;
using Origo.Core.Utility;

namespace Origo.Core.Runtime.Console.CommandHandlers;

/// <summary>
///     <c>bb_set</c> command: writes a string value to the blackboard.
///     Usage: <c>bb_set &lt;layer&gt; &lt;key&gt; &lt;value&gt;</c>
///     layer: system | progress | session
///     The value type is automatically inferred: integer → Int32 (or Int64 beyond Int32 range), float → Single, "true"/"false" → Boolean, other → String.
/// </summary>
internal sealed class BlackboardSetCommandHandler : ConsoleCommandHandlerBase
{
    private readonly OrigoRuntime _runtime;

    public BlackboardSetCommandHandler(OrigoRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        _runtime = runtime;
    }

    public override string Name => "bb_set";
    public override string HelpText => "bb_set <layer> <key> <value> — write a value to the blackboard (type inferred automatically). layer: system | progress | session";
    public override int MinPositionalArgs => 3;
    public override int MaxPositionalArgs => 3;

    protected override bool ExecuteCore(
        CommandInvocation invocation,
        IConsoleOutputChannel outputChannel,
        out string? errorMessage)
    {
        var layer = invocation.PositionalArgs[0].Trim().ToLowerInvariant();
        var key = invocation.PositionalArgs[1].Trim();
        var raw = invocation.PositionalArgs[2].Trim();

        if (string.IsNullOrWhiteSpace(key))
        {
            errorMessage = "Blackboard key cannot be empty.";
            return false;
        }

        if (key.StartsWith(WellKnownKeys.FrameworkMetaKeyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = $"Cannot overwrite reserved framework key '{key}' via bb_set.";
            return false;
        }

        if (!ConsoleCommandHelper.TryResolveBlackboardLayer(_runtime, layer, out var bb, out errorMessage))
            return false;

        ValueInference.SetBlackboard(bb!, key, raw);

        outputChannel.Publish($"[{layer}] {key} = {raw}");
        errorMessage = null;
        return true;
    }
}
