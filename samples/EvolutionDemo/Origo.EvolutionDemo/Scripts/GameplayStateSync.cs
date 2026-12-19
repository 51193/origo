using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>Persists idle progression on the SND world controller.</summary>
internal static class GameplayStateSync
{
    public static void Save(ISndEntity controller, GameplayRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(runtime);
        controller.SetData(DemoKeys.GameplayPoints,
            runtime.Progression.Points.ToString(CultureInfo.InvariantCulture));
        controller.SetData(DemoKeys.GameplayUnlocked,
            string.Join(';', runtime.Progression.UnlockedIds.OrderBy(static id => id, StringComparer.Ordinal)));
        controller.SetData(DemoKeys.GameplayMilestones,
            string.Join(';', runtime.Progression.CompletedMilestones.OrderBy(static id => id, StringComparer.Ordinal)));
        controller.SetData(DemoKeys.GameplayLifetimeSeconds, (float)runtime.Progression.LifetimeSeconds);
        controller.SetData(DemoKeys.GameplayMode, (int)runtime.Progression.Mode);
    }

    public static bool Load(ISndEntity controller, GameplayRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(runtime);

        var modeResult = controller.TryGetData<int>(DemoKeys.GameplayMode);
        var pointsResult = controller.TryGetData<string>(DemoKeys.GameplayPoints);
        var unlockedResult = controller.TryGetData<string>(DemoKeys.GameplayUnlocked);
        var milestonesResult = controller.TryGetData<string>(DemoKeys.GameplayMilestones);
        var lifetimeResult = controller.TryGetData<float>(DemoKeys.GameplayLifetimeSeconds);

        if (!modeResult.found && !pointsResult.found && !unlockedResult.found
            && !milestonesResult.found && !lifetimeResult.found)
            return false;

        if (modeResult.found && Enum.IsDefined(typeof(GameplayMode), modeResult.value))
            runtime.Progression.Mode = (GameplayMode)modeResult.value;

        if (pointsResult.found
            && long.TryParse(pointsResult.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var points))
            runtime.Progression.Points = Math.Max(0L, points);

        if (lifetimeResult.found && float.IsFinite(lifetimeResult.value))
            runtime.Progression.LifetimeSeconds = Math.Max(0d, lifetimeResult.value);

        if (unlockedResult.found)
        {
            runtime.Progression.UnlockedIds.Clear();
            foreach (var id in SplitSemi(unlockedResult.value))
                if (runtime.Content.Unlocks.ContainsKey(id))
                    runtime.Progression.UnlockedIds.Add(id);
            runtime.Progression.UnlockedIds.Add("unlock.core");
        }

        if (milestonesResult.found)
        {
            runtime.Progression.CompletedMilestones.Clear();
            foreach (var id in SplitSemi(milestonesResult.value))
                runtime.Progression.CompletedMilestones.Add(id);
        }

        runtime.Progression.PassivePointProgress = 0d;
        runtime.Progression.PendingInnovationUnlocks.Clear();
        runtime.RefreshContentGates();
        return true;
    }

    private static string[] SplitSemi(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];
        return value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
