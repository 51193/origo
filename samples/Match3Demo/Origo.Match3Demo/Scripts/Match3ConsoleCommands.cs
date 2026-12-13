using System;
using System.Globalization;
using System.Text.Json;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Runtime.Console;
using Origo.GodotAdapter.Console;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>Console command <c>match3_swap ax ay bx by</c> to trigger an adjacent swap.</summary>
internal sealed class Match3SwapCommandHandler(IOrigoRuntime runtime) : CommandHandlerBase(runtime)
{
    public override string Name => "match3_swap";
    public override int MinPositionalArgs => 4;
    public override int MaxPositionalArgs => 4;
    public override string HelpText => "match3_swap <ax> <ay> <bx> <by> — swap two adjacent tiles.";

    protected override bool ExecuteCore(CommandInvocation invocation, IConsoleOutputChannel outputChannel, out string? errorMessage)
    {
        var board = Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
        {
            errorMessage = "Board entity not found.";
            return false;
        }

        if (!int.TryParse(invocation.PositionalArgs[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ax) ||
            !int.TryParse(invocation.PositionalArgs[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ay) ||
            !int.TryParse(invocation.PositionalArgs[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bx) ||
            !int.TryParse(invocation.PositionalArgs[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var by))
        {
            errorMessage = "Coordinates must be integers.";
            return false;
        }

        var result = board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(ax, ay, bx, by)));
        outputChannel.Publish($"match3_swap -> {result}");
        errorMessage = null;
        return true;
    }
}

/// <summary>Console command <c>match3_special x y kind</c> to turn a cell into a special tile.</summary>
internal sealed class Match3SpecialCommandHandler(IOrigoRuntime runtime) : CommandHandlerBase(runtime)
{
    public override string Name => "match3_special";
    public override int MinPositionalArgs => 3;
    public override int MaxPositionalArgs => 3;
    public override string HelpText => "match3_special <x> <y> <line_h|line_v|bomb_3x3|color_bomb|none>";

    protected override bool ExecuteCore(CommandInvocation invocation, IConsoleOutputChannel outputChannel, out string? errorMessage)
    {
        var board = Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
        {
            errorMessage = "Board entity not found.";
            return false;
        }

        if (!int.TryParse(invocation.PositionalArgs[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(invocation.PositionalArgs[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
        {
            errorMessage = "Coordinates must be integers.";
            return false;
        }

        var result = board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive,
            JsonSerializer.Serialize(new SpawnSpecialRequest(x, y, invocation.PositionalArgs[2])));
        outputChannel.Publish($"match3_special -> {result}");
        errorMessage = null;
        return true;
    }
}

/// <summary>Console command <c>match3_board</c> to print the current board ASCII state.</summary>
internal sealed class Match3BoardCommandHandler(IOrigoRuntime runtime) : CommandHandlerBase(runtime)
{
    public override string Name => "match3_board";
    public override int MinPositionalArgs => 0;
    public override int MaxPositionalArgs => 0;
    public override string HelpText => "match3_board — print ASCII dump of the current Match-3 board.";

    protected override bool ExecuteCore(CommandInvocation invocation, IConsoleOutputChannel outputChannel, out string? errorMessage)
    {
        var board = Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
        {
            errorMessage = "Board entity not found.";
            return false;
        }

        var dump = board.InvokeStrategy(Match3Keys.BoardDumpActive)?.ToString() ?? string.Empty;
        outputChannel.Publish(dump);
        errorMessage = null;
        return true;
    }
}
