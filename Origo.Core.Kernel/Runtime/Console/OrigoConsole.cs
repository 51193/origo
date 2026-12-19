using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;
using Origo.Core.Runtime.Console.CommandHandlers;

namespace Origo.Core.Runtime.Console;

/// <summary>
///     Console facade: pulls lines from the input queue, parses them, routes to registered commands,
///     and publishes results through the output channel.
/// </summary>
internal sealed class OrigoConsole
{
    private readonly IConsoleInputSource _input;
    private readonly ILogger _logger;
    private readonly IConsoleOutputChannel _output;
    private readonly ConsoleCommandRouter _router = new();

    internal static IReadOnlyList<IConsoleCommandHandler> CreateHandlers(OrigoRuntime runtime, ConsoleCommandRouter router)
    {
        return
        [
            new SpawnTemplateCommandHandler(runtime),
            new SndCountCommandHandler(runtime),
            new FindEntityCommandHandler(runtime),
            new KillAllCommandHandler(runtime),
            new BlackboardGetCommandHandler(runtime),
            new BlackboardSetCommandHandler(runtime),
            new BlackboardKeysCommandHandler(runtime),
            new GetEntityDataCommandHandler(runtime),
            new SetEntityDataCommandHandler(runtime),
            new InvokeStrategyCommandHandler(runtime),
            new HelpCommandHandler(router)
        ];
    }

    /// <summary>
    ///     Creates the console with the built-in command handlers registered.
    /// </summary>
    public OrigoConsole(IConsoleInputSource input, IConsoleOutputChannel output, OrigoRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(runtime);
        _input = input;
        _output = output;
        _logger = runtime.Logger;

        var handlers = CreateHandlers(runtime, _router);
        foreach (var h in handlers)
            _router.Register(h);
    }

    /// <summary>
    ///     Registers additional console command handlers (for use by lazily-created components such as
    ///     <see cref="Snd.SndContext" />).
    /// </summary>
    public void RegisterHandler(IConsoleCommandHandler handler) => _router.Register(handler);

    /// <summary>
    ///     Processes all pending commands currently in the queue. Internal:
    ///     command processing is owned by <see cref="OrigoRuntime" />'s frame
    ///     driver so commands always execute in the fixed frame order.
    /// </summary>
    private const int _maxCommandsPerFrame = 256;
    private long _lastDroppedCommandCount;

    internal void ProcessPending()
    {
        if (_input is ConsoleInputBuffer buffer)
        {
            var dropped = buffer.DroppedCommandCount;
            if (dropped > _lastDroppedCommandCount)
            {
                _logger.Log(LogLevel.Warning, nameof(OrigoConsole),
                    new LogMessageBuilder().Build(
                        $"Console input queue dropped {dropped - _lastDroppedCommandCount} command(s) at its pending bound."));
                _lastDroppedCommandCount = dropped;
            }
        }

        var processed = 0;
        while (processed < _maxCommandsPerFrame && _input.TryDequeueCommand(out var line))
        {
            processed++;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var cmdWatch = Stopwatch.StartNew();

            _logger.Log(LogLevel.Debug, nameof(OrigoConsole), $"Received command: \"{line}\"");

            if (!ConsoleCommandParser.TryParse(line!, out var invocation, out var parseError))
            {
                _logger.Log(LogLevel.Debug, nameof(OrigoConsole),
                    $"Parse error: {parseError ?? "Unknown parse error."}");
                _output.Publish(parseError ?? "Parse error.");
                continue;
            }

            var inv = invocation!;

            var posArgs = string.Join(", ", inv.PositionalArgs);
            var namedArgs = string.Join(", ",
                inv.NamedArgs.Select(kv => $"{kv.Key}={kv.Value}"));
            _logger.Log(LogLevel.Debug, nameof(OrigoConsole),
                $"Executing command: \"{inv.Command}\" (positional: [{posArgs}]; named: {{{namedArgs}}})");

            if (_router.TryExecute(inv, _output, out var execError))
            {
                _logger.Log(LogLevel.Debug, nameof(OrigoConsole),
                    new LogMessageBuilder()
                        .SetElapsedMs(cmdWatch.Elapsed.TotalMilliseconds)
                        .Build($"Command \"{inv.Command}\" executed successfully."));
            }
            else
            {
                _logger.Log(LogLevel.Debug, nameof(OrigoConsole),
                    new LogMessageBuilder()
                        .SetElapsedMs(cmdWatch.Elapsed.TotalMilliseconds)
                        .Build($"Command \"{inv.Command}\" failed: {execError}"));
                if (!string.IsNullOrEmpty(execError))
                    _output.Publish(execError);
            }
        }
    }
}
