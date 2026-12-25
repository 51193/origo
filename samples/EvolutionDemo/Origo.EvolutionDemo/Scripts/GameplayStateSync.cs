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

        var hasMode = controller.TryGetData<int>(DemoKeys.GameplayMode, out var modeValue);
        var hasPoints = controller.TryGetData<string>(DemoKeys.GameplayPoints, out var pointsValue);
        var hasUnlocked = controller.TryGetData<string>(DemoKeys.GameplayUnlocked, out var unlockedValue);
        var hasMilestones = controller.TryGetData<string>(DemoKeys.GameplayMilestones, out var milestonesValue);
        var hasLifetime = controller.TryGetData<float>(DemoKeys.GameplayLifetimeSeconds, out var lifetimeValue);

        if (!hasMode && !hasPoints && !hasUnlocked && !hasMilestones && !hasLifetime)
            return false;

        if (hasMode && Enum.IsDefined(typeof(GameplayMode), modeValue))
            runtime.Progression.Mode = (GameplayMode)modeValue;

        if (hasPoints
            && long.TryParse(pointsValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var points))
            runtime.Progression.Points = Math.Max(0L, points);

        if (hasLifetime && float.IsFinite(lifetimeValue))
            runtime.Progression.LifetimeSeconds = Math.Max(0d, lifetimeValue);

        if (hasUnlocked)
        {
            runtime.Progression.UnlockedIds.Clear();
            foreach (var id in SplitSemi(unlockedValue))
                if (runtime.Content.Unlocks.ContainsKey(id))
                    runtime.Progression.UnlockedIds.Add(id);
            runtime.Progression.UnlockedIds.Add("unlock.core");
        }

        if (hasMilestones)
        {
            runtime.Progression.CompletedMilestones.Clear();
            foreach (var id in SplitSemi(milestonesValue))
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
