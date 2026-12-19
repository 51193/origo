using System;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Save;

namespace Origo.Core.Snd.Companions;

/// <summary>Lifecycle entry points (continue game, initial save, main menu) for <see cref="SndContext" />.</summary>
internal sealed class SndContextLifecycleOperations(SndContext owner) : ISndLifecycleOperations
{
    /// <inheritdoc/>
    public bool IsBootstrapCompleted => owner.IsBootstrapCompleted;

    /// <inheritdoc/>
    public bool HasContinueData() => TryGetExistingContinueSaveId(out _);

    /// <inheritdoc/>
    public bool RequestContinueGame()
    {
        owner.ThrowIfShutdown();
        if (!TryGetExistingContinueSaveId(out var saveId))
            return false;

        owner.EnqueueTrackedSystemDeferred(
            () => owner.LoadOrContinueStrict(saveId),
            () => owner.NotifyLoadSucceeded(saveId));
        return true;
    }

    private bool TryGetExistingContinueSaveId(out string saveId)
    {
        var (found, candidate) = owner._systemRun.SystemBlackboard.TryGet<string>(WellKnownKeys.ActiveSaveId);
        if (!found || string.IsNullOrWhiteSpace(candidate))
        {
            saveId = string.Empty;
            return false;
        }

        foreach (var existingSaveId in owner.StorageService.EnumerateSaveIds())
        {
            // Active-save IDs persist in system.json, so a pre-lowercase value
            // ("Foo") must still find its renamed lowercase slot ("foo"), and
            // the returned ID must be the storage ID (returning "Foo" would be
            // rejected by the save-id validation during load).
            if (!string.Equals(existingSaveId, candidate, StringComparison.OrdinalIgnoreCase))
                continue;

            saveId = existingSaveId;
            return true;
        }

        saveId = string.Empty;
        return false;
    }

    /// <inheritdoc/>
    public void RequestLoadInitialSave()
    {
        owner.ThrowIfShutdown();
        owner.EnqueueTrackedSystemDeferred(
            owner.ExecuteLoadInitialSaveNow,
            () => owner.NotifyLoadSucceeded(SndDefaults.InitialSaveId));
    }

    /// <inheritdoc/>
    public void RequestLoadMainMenuEntrySave()
    {
        owner.ThrowIfShutdown();
        owner.EnqueueTrackedSystemDeferred(
            owner.ExecuteLoadMainMenuEntrySaveNow,
            () => owner.NotifyLoadSucceeded(string.Empty));
    }
}
