using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Origo.Core.Save.Meta;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Clean gameplay HUD displaying top-bar score/wave/kills metrics, compact
///     top-right Save/Load controls, and a centered Game Over overlay when an
///     approaching enemy reaches the hero.
/// </summary>
public partial class Match3Hud : CanvasLayer
{
    private static readonly string[] _manualSlots = ["slot_1", "slot_2", "slot_3"];

    private readonly Match3Entry _entry;
    private Label _topStatsLabel = null!;
    private VBoxContainer _slotsBox = null!;
    private ColorRect _gameOverOverlay = null!;
    private Label _gameOverSummaryLabel = null!;
    private double _refreshTimer;

    /// <summary>Creates the HUD bound to <paramref name="entry" />.</summary>
    public Match3Hud(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        var root = new Control
        {
            Name = "HudRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        BuildTopBar(root);
        BuildSavePanel(root);
        BuildGameOverOverlay(root);
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        UpdateStats();

        _refreshTimer += delta;
        if (_refreshTimer >= 0.4)
        {
            _refreshTimer = 0;
            RefreshSlotList();
        }
    }

    private void BuildTopBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        panel.OffsetLeft = 20;
        panel.OffsetTop = 14;
        panel.OffsetRight = 640;
        panel.OffsetBottom = 60;
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        panel.AddChild(margin);

        _topStatsLabel = new Label
        {
            Text = "SCORE 0   |   WAVE 1   |   KILLS 0",
            VerticalAlignment = VerticalAlignment.Center
        };
        _topStatsLabel.AddThemeFontSizeOverride("font_size", 18);
        margin.AddChild(_topStatsLabel);
    }

    private void BuildSavePanel(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        panel.OffsetLeft = -320;
        panel.OffsetTop = 14;
        panel.OffsetRight = -16;
        panel.OffsetBottom = 278;
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        margin.AddChild(box);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(actionRow);

        AddButton(actionRow, "New Run", OnNewGamePressed);
        AddButton(actionRow, "Auto Save", OnAutoSavePressed);
        AddButton(actionRow, "Continue", OnContinuePressed);

        box.AddChild(new HSeparator());

        _slotsBox = new VBoxContainer();
        _slotsBox.AddThemeConstantOverride("separation", 4);
        box.AddChild(_slotsBox);

        RefreshSlotList();
    }

    private void BuildGameOverOverlay(Control root)
    {
        _gameOverOverlay = new ColorRect
        {
            Name = "GameOverOverlay",
            Color = new Color(0.02f, 0.02f, 0.05f, 0.78f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _gameOverOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_gameOverOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameOverOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(420, 240) };
        center.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 24);
        margin.AddThemeConstantOverride("margin_bottom", 24);
        card.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        margin.AddChild(box);

        var title = new Label
        {
            Text = "GAME OVER",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 36);
        title.Modulate = new Color(0.96f, 0.30f, 0.32f);
        box.AddChild(title);

        var subtitle = new Label
        {
            Text = "An enemy broke through your defenses!",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        box.AddChild(subtitle);

        _gameOverSummaryLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _gameOverSummaryLabel.AddThemeFontSizeOverride("font_size", 18);
        box.AddChild(_gameOverSummaryLabel);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);

        AddButton(buttons, "Try Again", OnNewGamePressed);
        AddButton(buttons, "Load Last Save", OnContinuePressed);
    }

    private void UpdateStats()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var hud = session?.FindByName(Match3Keys.HudEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null)
            return;

        var score = hud?.TryGetData<int>(Match3Keys.HudObservedScore).value ?? board.GetData<int>(Match3Keys.BoardScore);
        var combo = hud?.TryGetData<int>(Match3Keys.HudObservedCombo).value ?? board.GetData<int>(Match3Keys.BoardCombo);
        var bestCombo = hud?.TryGetData<int>(Match3Keys.HudBestCombo).value ?? board.GetData<int>(Match3Keys.BoardBestCombo);
        var wave = battle?.TryGetData<int>(Match3Keys.BattleWave).value ?? 1;
        var kills = battle?.TryGetData<int>(Match3Keys.BattleKills).value ?? 0;
        var gameOver = battle?.TryGetData<bool>(Match3Keys.BattleGameOver).value ?? false;

        var comboText = combo >= 2 ? $"   |   COMBO x{combo}" : string.Empty;
        _topStatsLabel.Text = $"SCORE {score}{comboText}   |   WAVE {Math.Max(1, wave)}   |   KILLS {kills}";

        _gameOverOverlay.Visible = gameOver;
        if (gameOver)
        {
            _gameOverSummaryLabel.Text =
                $"Score: {score}   •   Kills: {kills}\n" +
                $"Wave Reached: {Math.Max(1, wave)}   •   Best Combo: x{bestCombo}";
        }
    }

    private void RefreshSlotList()
    {
        foreach (var child in _slotsBox.GetChildren())
            child.QueueFree();

        Dictionary<string, SaveMetaDataEntry> existing;
        try
        {
            existing = _entry.Context.Persistence.Save.ListSavesWithMetaData()
                .ToDictionary(e => e.SaveId, StringComparer.Ordinal);
        }
        catch (InvalidOperationException)
        {
            existing = [];
        }

        foreach (var slot in _manualSlots)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            _slotsBox.AddChild(card);

            var hasSave = existing.TryGetValue(slot, out var meta);
            var summary = hasSave && meta is not null
                ? $"{slot}: Score {GetMeta(meta, "match3.score")}"
                : $"{slot}: (empty)";
            card.AddChild(new Label { Text = summary });

            var buttons = new HBoxContainer();
            buttons.AddThemeConstantOverride("separation", 4);
            card.AddChild(buttons);

            var capturedSlot = slot;
            AddButton(buttons, "Save", () => RequestSave(capturedSlot));
            var loadBtn = AddButton(buttons, "Load", () => RequestLoad(capturedSlot));
            loadBtn.Disabled = !hasSave;
            var delBtn = AddButton(buttons, "Del", () => RequestDelete(capturedSlot));
            delBtn.Disabled = !hasSave;
        }
    }

    private void OnNewGamePressed()
    {
        var board = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
            return;

        var newSeed = $"match3-{DateTime.UtcNow:HHmmss}";
        board.InvokeStrategy(Match3Keys.BoardResetActive, JsonSerializer.Serialize(new ResetRequest(newSeed)));
    }

    private void OnAutoSavePressed()
    {
        _entry.Context.Persistence.Save.RequestSaveGame(Match3Entry.AutoSaveId);
        RefreshSlotList();
    }

    private void OnContinuePressed()
    {
        _ = _entry.Context.Persistence.Lifecycle.RequestContinueGame();
    }

    private void RequestSave(string slotId)
    {
        _entry.Context.Persistence.Save.RequestSaveGame(slotId);
        RefreshSlotList();
    }

    private void RequestLoad(string slotId)
    {
        _entry.Context.Persistence.Save.RequestLoadGame(slotId);
    }

    private void RequestDelete(string slotId)
    {
        try
        {
            _entry.Context.Persistence.Save.DeleteSave(slotId);
        }
        catch (InvalidOperationException)
        {
            // Ignore missing slot race.
        }

        RefreshSlotList();
    }

    private static Button AddButton(Container parent, string text, Action onPressed)
    {
        var btn = new Button { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        btn.Pressed += onPressed;
        parent.AddChild(btn);
        return btn;
    }

    private static string GetMeta(SaveMetaDataEntry entry, string key) =>
        entry.MetaData.TryGetValue(key, out var val) ? val : "?";
}
