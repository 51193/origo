using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Godot;
using Origo.Core.Save.Meta;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Minimal English HUD overlay displaying live Match-3 metrics (fed by the
///     cross-entity <c>score_hud</c> observer and the session flow state machine)
///     plus full Origo Save/Load/Continue/Delete slot controls that work at any moment,
///     including mid-cascade.
/// </summary>
public partial class Match3Hud : CanvasLayer
{
    private static readonly string[] _manualSlots = ["slot_1", "slot_2", "slot_3"];

    private readonly Match3Entry _entry;
    private Label _statsLabel = null!;
    private Label _statusLabel = null!;
    private VBoxContainer _slotsBox = null!;
    private string _statusMessage = "Click or drag two adjacent 3D gems to swap.";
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

        BuildLeftPanel(root);
        BuildRightPanel(root);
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

    private void BuildLeftPanel(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        panel.OffsetLeft = 20;
        panel.OffsetTop = 20;
        panel.OffsetRight = 320;
        panel.OffsetBottom = 420;
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        margin.AddChild(box);

        var title = new Label { Text = "ORIGO 3D MATCH-3" };
        title.AddThemeFontSizeOverride("font_size", 22);
        box.AddChild(title);

        box.AddChild(new HSeparator());

        _statsLabel = new Label { Text = "Loading..." };
        box.AddChild(_statsLabel);

        box.AddChild(new HSeparator());

        var legend = new Label
        {
            Text =
                "Special Tiles:\n" +
                "- 4 Horizontal -> Line-H (Row Clear)\n" +
                "- 4 Vertical   -> Line-V (Col Clear)\n" +
                "- L / T Shape  -> Bomb (3x3 Blast)\n" +
                "- 5 In A Row   -> Color Bomb\n" +
                "Swap any 2 specials for combos!",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        box.AddChild(legend);

        box.AddChild(new HSeparator());

        _statusLabel = new Label
        {
            Text = _statusMessage,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        box.AddChild(_statusLabel);
    }

    private void BuildRightPanel(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        panel.OffsetLeft = -340;
        panel.OffsetTop = 20;
        panel.OffsetRight = -20;
        panel.OffsetBottom = 640;
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        margin.AddChild(box);

        var header = new Label { Text = "Game & Persistence" };
        header.AddThemeFontSizeOverride("font_size", 18);
        box.AddChild(header);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(actionRow);

        AddButton(actionRow, "New Game", OnNewGamePressed);
        AddButton(actionRow, "Auto Save", OnAutoSavePressed);
        AddButton(actionRow, "Continue", OnContinuePressed);

        box.AddChild(new HSeparator());

        var slotsTitle = new Label { Text = "Save Slots (Anytime / Mid-Cascade)" };
        box.AddChild(slotsTitle);

        _slotsBox = new VBoxContainer();
        _slotsBox.AddThemeConstantOverride("separation", 6);
        box.AddChild(_slotsBox);

        box.AddChild(new HSeparator());

        var testTitle = new Label { Text = "Spawn Special (Test Helper)" };
        box.AddChild(testTitle);

        var specialRow = new HBoxContainer();
        specialRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(specialRow);

        AddButton(specialRow, "Line-H", () => SpawnDemoSpecial(3, 3, "line_h"));
        AddButton(specialRow, "Bomb", () => SpawnDemoSpecial(4, 3, "bomb_3x3"));
        AddButton(specialRow, "Color", () => SpawnDemoSpecial(3, 4, "color_bomb"));

        RefreshSlotList();
    }

    private void UpdateStats()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var hud = session?.FindByName(Match3Keys.HudEntityName);
        if (session is null || board is null)
            return;

        var score = hud?.TryGetData<int>(Match3Keys.HudObservedScore).value ?? board.GetData<int>(Match3Keys.BoardScore);
        var moves = hud?.TryGetData<int>(Match3Keys.HudObservedMoves).value ?? board.GetData<int>(Match3Keys.BoardMoves);
        var combo = hud?.TryGetData<int>(Match3Keys.HudObservedCombo).value ?? board.GetData<int>(Match3Keys.BoardCombo);
        var bestCombo = hud?.TryGetData<int>(Match3Keys.HudBestCombo).value ?? board.GetData<int>(Match3Keys.BoardBestCombo);
        var lastDelta = hud?.TryGetData<int>(Match3Keys.HudLastScoreDelta).value ?? 0;
        var phase = board.GetData<string>(Match3Keys.BoardPhase);
        var seed = board.GetData<string>(Match3Keys.BoardSeed);
        var shuffles = board.GetData<int>(Match3Keys.BoardShuffles);

        var flowStack = "n/a";
        if (session.GetSessionStateMachines().TryGet(Match3Keys.FlowMachineKey, out var sm) && sm is not null)
            flowStack = string.Join(" > ", sm.Snapshot());

        _statsLabel.Text =
            $"Score: {score} (+{lastDelta})\n" +
            $"Moves: {moves}\n" +
            $"Combo: x{combo} (Best x{bestCombo})\n" +
            $"Shuffles: {shuffles}\n" +
            $"Phase: {phase}\n" +
            $"Flow Stack: [{flowStack}]\n" +
            $"Seed: {seed}";
        _statusLabel.Text = _statusMessage;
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
                ? $"{slot}: Score {GetMeta(meta, "match3.score")} | Moves {GetMeta(meta, "match3.moves")} | {GetMeta(meta, "match3.phase")}"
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
        _statusMessage = $"Started new board (seed={newSeed}).";
    }

    private void OnAutoSavePressed()
    {
        _entry.Context.Persistence.Save.RequestSaveGame(Match3Entry.AutoSaveId);
        _statusMessage = "Requested auto-save.";
        RefreshSlotList();
    }

    private void OnContinuePressed()
    {
        if (_entry.Context.Persistence.Lifecycle.RequestContinueGame())
            _statusMessage = "Loading latest continue save...";
        else
            _statusMessage = "No continue save available yet.";
    }

    private void RequestSave(string slotId)
    {
        _entry.Context.Persistence.Save.RequestSaveGame(slotId);
        _statusMessage = $"Saved to '{slotId}' (works even mid-cascade!).";
        RefreshSlotList();
    }

    private void RequestLoad(string slotId)
    {
        _entry.Context.Persistence.Save.RequestLoadGame(slotId);
        _statusMessage = $"Loading '{slotId}'...";
    }

    private void RequestDelete(string slotId)
    {
        try
        {
            _entry.Context.Persistence.Save.DeleteSave(slotId);
            _statusMessage = $"Deleted '{slotId}'.";
        }
        catch (InvalidOperationException ex)
        {
            _statusMessage = ex.Message;
        }

        RefreshSlotList();
    }

    private void SpawnDemoSpecial(int x, int y, string kind)
    {
        var board = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
            return;
        board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive,
            JsonSerializer.Serialize(new SpawnSpecialRequest(x, y, kind)));
        _statusMessage = $"Spawned '{kind}' at ({x},{y}) — swap it to detonate!";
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
