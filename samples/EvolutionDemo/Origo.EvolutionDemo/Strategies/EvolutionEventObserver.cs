using System;
using System.Globalization;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;

namespace Origo.EvolutionDemo;

/// <summary>
///     Origo observer strategy mounted on <c>world_controller</c>. Reacts to
///     ecological state changes and pushes concise chronicle notices to the
///     active session without requiring UI polling.
/// </summary>
[StrategyIndex("evolution.observer.events")]
[ObserveData(DemoKeys.MaxGeneration)]
[ObserveData(DemoKeys.OvergrowthCount)]
[ObserveData(DemoKeys.SpikeKills)]
[ObserveData(DemoKeys.Phase)]
public sealed class EvolutionEventObserver : ObserverStrategyBase
{
    public const string StrategyId = "evolution.observer.events";

    /// <inheritdoc />
    public override void OnDataChanged(
        ISndEntity entity,
        IStrategyContext ctx,
        ISndEntity target,
        string dataKey,
        TypedData oldValue,
        TypedData newValue)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        if (!entity.OwningSession.IsFrontSession
            || !EvolutionGameSession.TryForSession(entity.OwningSession, out var session)
            || session is null)
            return;

        switch (dataKey)
        {
            case DemoKeys.MaxGeneration:
                if (newValue.TryGetInt32(out var nextGen)
                    && oldValue.TryGetInt32(out var prevGen)
                    && nextGen > prevGen
                    && IsGenerationMilestone(nextGen))
                {
                    session.PushEvent(string.Create(CultureInfo.InvariantCulture,
                        $"Evolution milestone: Generation {nextGen} reached!"));
                }

                break;

            case DemoKeys.OvergrowthCount:
                if (newValue.TryGetInt32(out var nextOg)
                    && oldValue.TryGetInt32(out var prevOg)
                    && nextOg > prevOg
                    && (nextOg == 1 || nextOg % 5 == 0))
                {
                    session.PushEvent(string.Create(CultureInfo.InvariantCulture,
                        $"Overgrowth bloom #{nextOg}: dense nutrients sparked a mutant!"));
                }

                break;

            case DemoKeys.SpikeKills:
                if (newValue.TryGetInt32(out var nextKills)
                    && oldValue.TryGetInt32(out var prevKills)
                    && nextKills > prevKills
                    && IsKillMilestone(prevKills, nextKills))
                {
                    session.PushEvent(string.Create(CultureInfo.InvariantCulture,
                        $"Predation surge: {nextKills} lethal spike kills recorded."));
                }

                break;

            case DemoKeys.Phase:
                if (newValue.TryGetString(out var nextPhase)
                    && string.Equals(nextPhase, DemoKeys.PhaseExtinct, StringComparison.Ordinal))
                {
                    session.PushEvent("Extinction event: no living lineages remain.");
                }

                break;
        }
    }

    private static bool IsGenerationMilestone(int generation) =>
        generation is 5 or 10 or 25 or 50 || (generation >= 100 && generation % 50 == 0);

    private static bool IsKillMilestone(int previous, int current)
    {
        int[] marks = [1, 10, 50, 100, 250, 500, 1000];
        foreach (var mark in marks)
        {
            if (previous < mark && current >= mark)
                return true;
        }

        return false;
    }
}
