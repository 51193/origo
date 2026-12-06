using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Save.Meta;
using Origo.Core.Snd;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;
using Origo.EvolutionDemo.Logic.V4;

namespace Origo.EvolutionDemo;

public partial class DemoUi
{
    private void LoadSave(string saveId)
    {
        if (_busy)
            return;
        SetGamePaused(true);
        _pending = PendingWork.LoadAfterRequest;
        _busy = true;
        HideAllPanels();
        _shade.Visible = true;
        ShowToast($"Loading {saveId}...");
        try
        {
            _entry.Context.Persistence.Save.RequestLoadGame(saveId);
        }
        catch (Exception ex)
        {
            _busy = false;
            _pending = PendingWork.None;
            ShowToast($"Load failed: {ex.Message}", true);
            ShowMainMenu();
        }
    }

    private void PersistRealSeconds()
    {
        var controller = FindController();
        if (controller is not null)
            controller.SetData(DemoKeys.RealSeconds, (float)_wallSeconds);
    }

    private void SaveTo(string saveId)
    {
        if (_busy)
            return;
        SetGamePaused(true);
        PersistRealSeconds();
        PersistGameplayProgression();
        _pendingSaveSlot = saveId;
        _pending = PendingWork.SaveAfterRequest;
        _busy = true;
        try
        {
            _entry.Context.Persistence.Save.RequestSaveGame(saveId);
            ShowToast($"Saving {saveId}...");
        }
        catch (Exception ex)
        {
            _busy = false;
            _pending = PendingWork.None;
            ShowToast($"Save failed: {ex.Message}", true);
        }
    }

    private void ContinueGame()
    {
        if (_busy)
            return;
        IReadOnlyList<SaveMetaDataEntry> saves;
        try
        {
            saves = _entry.Context.Persistence.Save.ListSavesWithMetaData();
        }
        catch (Exception ex)
        {
            ShowToast($"Could not read saves: {ex.Message}", true);
            return;
        }

        var candidates = saves
            .Select(entry => new ContinueTargetCandidate(
                entry.SaveId,
                entry.MetaData.TryGetValue(DemoEntry.SavedUtcKey, out var savedUtc) ? savedUtc : null))
            .ToList();
        var id = ContinueTargetPolicy.Pick(
            candidates, DemoEntry.AutoSaveId, DemoEntry.IterateCheckpointSlotPrefix);
        if (id is null)
            return;
        SetGamePaused(true);
        _pending = PendingWork.LoadAfterRequest;
        _busy = true;
        HideAllPanels();
        _shade.Visible = true;
        ShowToast($"Loading {id}...");
        try
        {
            _entry.Context.Persistence.Save.SetContinueTarget(id);
            if (!_entry.Context.Persistence.Lifecycle.RequestContinueGame())
            {
                _busy = false;
                _pending = PendingWork.None;
                ShowToast("Continue failed: no loadable target.", true);
                ShowMainMenu();
            }
        }
        catch (Exception ex)
        {
            _busy = false;
            _pending = PendingWork.None;
            ShowToast($"Continue failed: {ex.Message}", true);
            ShowMainMenu();
        }
    }

    private void DeleteSave(string saveId)
    {
        if (_busy)
            return;
        try
        {
            _entry.Context.Persistence.Save.DeleteSave(saveId);
            RebuildSlots(false);
            RebuildSlots(true);
            ShowToast($"Deleted {saveId}");
        }
        catch (Exception ex)
        {
            ShowToast($"Delete failed: {ex.Message}", true);
        }
    }

}
