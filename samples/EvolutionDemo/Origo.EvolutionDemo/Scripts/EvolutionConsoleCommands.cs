using System;
using System.Collections.Generic;
using System.Globalization;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Runtime.Console;
using Origo.Core.Snd;
using Origo.EvolutionDemo.Logic;

namespace Origo.EvolutionDemo;

/// <summary>Registers custom Evolution Demo console commands on the Origo runtime.</summary>
internal static class EvolutionConsoleCommands
{
    public static void RegisterAll(
        IOrigoRuntime runtime,
        Func<EvolutionGameSession?> sessionAccessor)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(sessionAccessor);

        runtime.RegisterConsoleCommandHandler(new PondStatsCommandHandler(runtime, sessionAccessor));
        runtime.RegisterConsoleCommandHandler(new PondFeedCommandHandler(runtime));
        runtime.RegisterConsoleCommandHandler(new PondSpeedCommandHandler(runtime));
        runtime.RegisterConsoleCommandHandler(new PondEnrichmentCommandHandler(sessionAccessor));
    }

    private static ISndEntity? FindController(IOrigoRuntime runtime) =>
        runtime.SessionManager.ForegroundSession?.FindByName(DemoEntry.ControllerName);

    private sealed class PondStatsCommandHandler(
        IOrigoRuntime runtime,
        Func<EvolutionGameSession?> sessionAccessor) : ConsoleCommandHandlerBase
    {
        private readonly IOrigoRuntime _runtime = runtime;
        public override string Name => "pond_stats";
        public override string HelpText => "pond_stats — show population, food, generation, kills, and EP.";
        public override int MinPositionalArgs => 0;
        public override int MaxPositionalArgs => 0;

        protected override bool ExecuteCore(
            CommandInvocation invocation,
            IConsoleOutputChannel outputChannel,
            out string? errorMessage)
        {
            var session = _runtime.SessionManager.ForegroundSession;
            var controller = FindController(_runtime);
            if (session is null || controller is null)
            {
                errorMessage = "No active pond controller.";
                return false;
            }

            var creatures = 0;
            var food = 0;
            var lineages = new HashSet<int>();
            foreach (var entity in session.GetEntities())
            {
                if (entity.IsPendingKill)
                    continue;
                var (found, kind) = entity.TryGetData<string>(DemoKeys.Kind);
                if (!found)
                    continue;
                if (string.Equals(kind, DemoKeys.CreatureKind, StringComparison.Ordinal))
                {
                    creatures++;
                    if (entity.TryGetData<int>(DemoKeys.Lineage) is { found: true } lin)
                        lineages.Add(lin.value);
                }
                else if (string.Equals(kind, DemoKeys.FoodKind, StringComparison.Ordinal))
                {
                    food++;
                }
            }

            var time = controller.TryGetData<float>(DemoKeys.Time) is { found: true } t ? t.value : 0f;
            var gen = controller.TryGetData<int>(DemoKeys.MaxGeneration) is { found: true } g ? g.value : 0;
            var kills = controller.TryGetData<int>(DemoKeys.SpikeKills) is { found: true } k ? k.value : 0;
            var demoSession = sessionAccessor();
            var ep = demoSession?.Runtime.Progression.Points ?? 0;
            var mode = demoSession?.Runtime.Progression.Mode.ToString() ?? "Unknown";
            var enrichment = demoSession is not null && demoSession.EnrichmentSuppressed ? "suppressed" : "active";

            outputChannel.Publish(string.Create(CultureInfo.InvariantCulture,
                $"Pond [{mode}] sim={time:0.0}s pop={creatures}/{Tuning.PopulationCap} food={food} " +
                $"gen={gen} lineages={lineages.Count} kills={kills} EP={ep} enrichment={enrichment}"));
            errorMessage = null;
            return true;
        }
    }

    private sealed class PondFeedCommandHandler(IOrigoRuntime runtime) : ConsoleCommandHandlerBase
    {
        private readonly IOrigoRuntime _runtime = runtime;
        public override string Name => "pond_feed";
        public override string HelpText => "pond_feed [count] [soft|tough|toxic] — drop nutrients into the pond.";
        public override int MinPositionalArgs => 0;
        public override int MaxPositionalArgs => 2;

        protected override bool ExecuteCore(
            CommandInvocation invocation,
            IConsoleOutputChannel outputChannel,
            out string? errorMessage)
        {
            var controller = FindController(_runtime);
            if (controller is null)
            {
                errorMessage = "No active pond controller.";
                return false;
            }

            var count = Math.Max(1, Tuning.FeedFoodCount);
            if (invocation.PositionalArgs.Count >= 1)
            {
                if (!int.TryParse(invocation.PositionalArgs[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out count)
                    || count <= 0 || count > 500)
                {
                    errorMessage = "Count must be an integer between 1 and 500.";
                    return false;
                }
            }

            if (invocation.PositionalArgs.Count >= 2)
            {
                var foodType = invocation.PositionalArgs[1].Trim().ToLowerInvariant() switch
                {
                    "soft" => FoodType.Soft,
                    "tough" => FoodType.Tough,
                    "toxic" => FoodType.Toxic,
                    _ => (FoodType)(-1),
                };
                if ((int)foodType < 0)
                {
                    errorMessage = "Food type must be soft, tough, or toxic.";
                    return false;
                }

                controller.InvokeStrategy(
                    WorldControlStrategy.StrategyId,
                    new WorldControlCommand(
                        WorldControlStrategy.ActionDropFoodAt,
                        IntValue: (int)foodType,
                        FloatValue: 0f,
                        FloatValue2: 0f,
                        StringValue: count.ToString(CultureInfo.InvariantCulture)));
                outputChannel.Publish(string.Create(CultureInfo.InvariantCulture,
                    $"Dropped {count} {foodType} nutrients at pond center."));
                errorMessage = null;
                return true;
            }

            controller.InvokeStrategy(
                WorldControlStrategy.StrategyId,
                new WorldControlCommand(WorldControlStrategy.ActionFeed, IntValue: count));
            outputChannel.Publish(string.Create(CultureInfo.InvariantCulture, $"Queued {count} nutrients."));
            errorMessage = null;
            return true;
        }
    }

    private sealed class PondSpeedCommandHandler(IOrigoRuntime runtime) : ConsoleCommandHandlerBase
    {
        private readonly IOrigoRuntime _runtime = runtime;
        public override string Name => "pond_speed";
        public override string HelpText => "pond_speed <0|1..8> — set simulation speed (0 pauses).";
        public override int MinPositionalArgs => 1;
        public override int MaxPositionalArgs => 1;

        protected override bool ExecuteCore(
            CommandInvocation invocation,
            IConsoleOutputChannel outputChannel,
            out string? errorMessage)
        {
            var controller = FindController(_runtime);
            if (controller is null)
            {
                errorMessage = "No active pond controller.";
                return false;
            }

            if (!int.TryParse(invocation.PositionalArgs[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var speed)
                || speed < 0 || speed > 8)
            {
                errorMessage = "Speed must be 0 (pause) or 1..8.";
                return false;
            }

            if (speed == 0)
            {
                controller.InvokeStrategy(
                    WorldControlStrategy.StrategyId,
                    new WorldControlCommand(WorldControlStrategy.ActionSetPaused, BoolValue: true));
                outputChannel.Publish("Pond paused.");
            }
            else
            {
                controller.InvokeStrategy(
                    WorldControlStrategy.StrategyId,
                    new WorldControlCommand(WorldControlStrategy.ActionSetSpeed, IntValue: speed));
                outputChannel.Publish(string.Create(CultureInfo.InvariantCulture, $"Pond speed set to {speed}x."));
            }

            errorMessage = null;
            return true;
        }
    }

    private sealed class PondEnrichmentCommandHandler(
        Func<EvolutionGameSession?> sessionAccessor) : ConsoleCommandHandlerBase
    {
        public override string Name => "pond_enrichment";
        public override string HelpText => "pond_enrichment <on|off> — toggle enrichment founder injection.";
        public override int MinPositionalArgs => 1;
        public override int MaxPositionalArgs => 1;

        protected override bool ExecuteCore(
            CommandInvocation invocation,
            IConsoleOutputChannel outputChannel,
            out string? errorMessage)
        {
            var session = sessionAccessor();
            if (session is null)
            {
                errorMessage = "Demo session is not initialized.";
                return false;
            }

            var arg = invocation.PositionalArgs[0].Trim().ToLowerInvariant();
            if (arg is not ("on" or "off"))
            {
                errorMessage = "Usage: pond_enrichment <on|off>";
                return false;
            }

            session.EnrichmentSuppressed = arg == "off";
            outputChannel.Publish($"Enrichment founder injection {(session.EnrichmentSuppressed ? "OFF" : "ON")}.");
            errorMessage = null;
            return true;
        }
    }
}
