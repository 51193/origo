using System;
using System.Collections.Immutable;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>Persists idle progression on the SND world controller.</summary>
internal static class GameplayStateSync
{
    public static void Save(ISndEntity controller, GameplayRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(runtime);
        var snapshot = new GameplayProgressionSnapshot
        {
            Points = runtime.Progression.Points,
            UnlockedIds = [.. runtime.Progression.UnlockedIds.OrderBy(static id => id, StringComparer.Ordinal)],
            CompletedMilestones = [.. runtime.Progression.CompletedMilestones.OrderBy(static id => id, StringComparer.Ordinal)],
            LifetimeSeconds = runtime.Progression.LifetimeSeconds,
            Mode = runtime.Progression.Mode
        };
        controller.SetData(DemoKeys.GameplayProgressionKey, snapshot);
    }

    public static bool Load(ISndEntity controller, GameplayRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(runtime);

        if (!controller.TryGetData(DemoKeys.GameplayProgressionKey, out var snapshot))
            return false;

        if (Enum.IsDefined(snapshot.Mode))
            runtime.Progression.Mode = snapshot.Mode;

        runtime.Progression.Points = Math.Max(0L, snapshot.Points);

        if (double.IsFinite(snapshot.LifetimeSeconds))
            runtime.Progression.LifetimeSeconds = Math.Max(0d, snapshot.LifetimeSeconds);

        runtime.Progression.UnlockedIds.Clear();
        if (!snapshot.UnlockedIds.IsDefault)
        {
            foreach (var id in snapshot.UnlockedIds)
            {
                if (runtime.Content.Unlocks.ContainsKey(id))
                    runtime.Progression.UnlockedIds.Add(id);
            }
        }
        runtime.Progression.UnlockedIds.Add("unlock.core");

        runtime.Progression.CompletedMilestones.Clear();
        if (!snapshot.CompletedMilestones.IsDefault)
        {
            foreach (var id in snapshot.CompletedMilestones)
                runtime.Progression.CompletedMilestones.Add(id);
        }

        runtime.Progression.PassivePointProgress = 0d;
        runtime.Progression.PendingInnovationUnlocks.Clear();
        runtime.RefreshContentGates();
        return true;
    }
}
