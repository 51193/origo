using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Origo.EvolutionDemo.Logic.Gameplay;

/// <summary>A save slot candidate for continue-target selection.</summary>
/// <param name="SaveId">The save slot identifier.</param>
/// <param name="SavedUtc">The exact save time in ISO 8601 form, or null for a legacy save.</param>
public readonly record struct ContinueTargetCandidate(string SaveId, string? SavedUtc);

/// <summary>
///     Selects the demo's continue target: the autosave when present; else the
///     non-checkpoint class, newest by exact save time; else the checkpoint
///     class, newest by exact save time. When no candidate in the selected
///     class carries an exact time, the highest numbered checkpoint wins for
///     legacy numeric checkpoint ids (<c>iterate_120</c> over
///     <c>iterate_60</c>), and the last entry in list order wins otherwise.
///     The non-checkpoint class is preferred over checkpoints even when a
///     checkpoint has a newer exact time.
/// </summary>
public static class ContinueTargetPolicy
{
    /// <summary>Picks the continue target, or null when no save exists.</summary>
    public static string? Pick(
        IReadOnlyList<ContinueTargetCandidate> saves,
        string autoSaveId,
        string checkpointPrefix)
    {
        ArgumentNullException.ThrowIfNull(saves);
        ArgumentException.ThrowIfNullOrEmpty(autoSaveId);
        ArgumentException.ThrowIfNullOrEmpty(checkpointPrefix);
        if (saves.Count == 0)
            return null;
        foreach (var candidate in saves)
        {
            if (string.Equals(candidate.SaveId, autoSaveId, StringComparison.Ordinal))
                return autoSaveId;
        }

        var pool = saves
            .Where(candidate => !candidate.SaveId.StartsWith(checkpointPrefix, StringComparison.Ordinal))
            .ToList();
        if (pool.Count == 0)
            pool = [.. saves];
        var timed = pool
            .Select(candidate => (candidate, time: Parse(candidate.SavedUtc)))
            .Where(static pair => pair.time is not null)
            .OrderByDescending(static pair => pair.time)
            .FirstOrDefault();
        if (timed.time is not null)
            return timed.candidate.SaveId;
        return HighestNumberedCheckpoint(pool, checkpointPrefix) ?? pool[^1].SaveId;
    }

    private static string? HighestNumberedCheckpoint(
        IReadOnlyList<ContinueTargetCandidate> pool,
        string checkpointPrefix)
    {
        string? bestId = null;
        long bestNumber = long.MinValue;
        foreach (var candidate in pool)
        {
            if (!candidate.SaveId.StartsWith(checkpointPrefix, StringComparison.Ordinal))
                continue;
            var suffix = candidate.SaveId[checkpointPrefix.Length..];
            if (!long.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                continue;
            if (number <= bestNumber)
                continue;
            bestNumber = number;
            bestId = candidate.SaveId;
        }

        return bestId;
    }

    private static DateTimeOffset? Parse(string? value) =>
        DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed
            : null;
}
