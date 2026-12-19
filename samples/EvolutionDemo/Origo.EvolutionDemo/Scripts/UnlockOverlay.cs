using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>
///     Generic unlock shop driven entirely by unlock definitions from the
///     gameplay content registry. It is intentionally independent of the
///     concrete gene/mechanic list.
/// </summary>
public partial class UnlockOverlay : CanvasLayer
{
    private static readonly Color TextColor = new(0.9f, 0.95f, 0.97f);
    private static readonly Color MutedColor = new(0.58f, 0.68f, 0.72f);
    private static readonly Color AccentColor = new(0.36f, 0.9f, 0.76f);
    private static readonly Color PanelColor = new(0.035f, 0.07f, 0.1f, 0.98f);

    private readonly DemoEntry _entry;
    private Control _root = null!;
    private PanelContainer _panel = null!;
    private Button _openButton = null!;
    private Label _pointsLabel = null!;
    private VBoxContainer _rows = null!;
    private string _contentFingerprint = string.Empty;
    private readonly HashSet<string> _knownMilestones = new(StringComparer.Ordinal);

    public UnlockOverlay(DemoEntry entry)
    {
        _entry = entry;
        Layer = 12;
    }

    public override void _Ready()
    {
        _root = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_root);
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _openButton = new Button
        {
            Text = "Unlocks (U)",
            CustomMinimumSize = new Vector2(130f, 36f),
            FocusMode = Control.FocusModeEnum.None,
            Visible = false,
        };
        _openButton.AddThemeColorOverride("font_color", TextColor);
        _openButton.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _openButton.Position = new Vector2(18f, -58f);
        _openButton.AnchorTop = 1f;
        _openButton.AnchorBottom = 1f;
        _openButton.OffsetLeft = 18f;
        _openButton.OffsetTop = -58f;
        _openButton.OffsetRight = 148f;
        _openButton.OffsetBottom = -18f;
        _openButton.Pressed += Open;
        _root.AddChild(_openButton);

        _panel = new PanelContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(620f, 480f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        var style = new StyleBoxFlat
        {
            BgColor = PanelColor,
            ContentMarginLeft = 20f,
            ContentMarginRight = 20f,
            ContentMarginTop = 16f,
            ContentMarginBottom = 16f,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
        };
        _panel.AddThemeStyleboxOverride("panel", style);
        _panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        _panel.Position = new Vector2(-310f, -240f);
        _root.AddChild(_panel);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        _panel.AddChild(column);

        var title = new Label
        {
            Text = "EVOLUTION UNLOCKS",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", AccentColor);
        column.AddChild(title);

        _pointsLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _pointsLabel.AddThemeColorOverride("font_color", MutedColor);
        column.AddChild(_pointsLabel);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 350f),
        };
        column.AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_rows);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        var resetCampaign = new Button { Text = "Reset Campaign", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        resetCampaign.Pressed += () =>
        {
            if (!_entry.Session.TryGetRuntime(out var runtime))
                return;
            runtime.ResetCampaignProgression();
            _entry.Session.EnrichmentSuppressed = false;
            _entry.Ui.RefreshCampaignWorld();
            _entry.Ui.PersistGameplayProgression();
            _contentFingerprint = string.Empty;
            Refresh();
            _entry.Ui.ShowToast("Campaign progression reset to primordial start.");
        };
        footer.AddChild(resetCampaign);
        var close = new Button { Text = "Close (Esc)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        close.Pressed += Close;
        footer.AddChild(close);
        column.AddChild(footer);
        if (_entry.Session.TryGetRuntime(out var initialRuntime))
        {
            foreach (var milestone in initialRuntime.Progression.CompletedMilestones)
                _knownMilestones.Add(milestone);
        }
    }

    public override void _Process(double delta)
    {
        if (!_entry.Session.TryGetRuntime(out var runtime))
        {
            if (_panel.Visible)
                Close();
            _openButton.Visible = false;
            return;
        }

        var canShowButton = _entry.Ui.IsGameInteractive;
        if (_panel.Visible && !_entry.Ui.IsGameVisible)
            Close();
        _openButton.Visible = canShowButton && !_panel.Visible;

        if (!_panel.Visible && _openButton.Visible)
            _openButton.Text = $"Unlocks (U) · {runtime.Progression.Points:N0} EP";
        var completed = runtime.Progression.CompletedMilestones;
        foreach (var milestone in completed)
        {
            if (_knownMilestones.Add(milestone))
                _entry.Ui.ShowToast($"Milestone {MilestoneName(milestone)} complete");
        }

        if (_panel.Visible)
            Refresh();
    }

    private static string MilestoneName(string id) =>
        id.StartsWith("milestone.", StringComparison.Ordinal)
            ? id["milestone.".Length..].Replace('_', ' ')
            : id;

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;
        if (key.Keycode == Key.U)
        {
            if (_panel.Visible)
            {
                Close();
                GetViewport().SetInputAsHandled();
            }
            else if (_entry.Ui.IsGameInteractive)
            {
                Open();
                GetViewport().SetInputAsHandled();
            }
        }
        else if (key.Keycode == Key.Escape && _panel.Visible)
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Open()
    {
        if (!_entry.Session.TryGetRuntime(out _))
            return;
        _panel.Visible = true;
        _openButton.Visible = false;
        _root.MouseFilter = Control.MouseFilterEnum.Stop;
        Refresh();
    }

    private void Close()
    {
        _panel.Visible = false;
        _openButton.Visible = _entry.Ui.IsGameInteractive && _entry.Session.TryGetRuntime(out _);
        _root.MouseFilter = Control.MouseFilterEnum.Ignore;
    }

    private void Refresh()
    {
        if (!_entry.Session.TryGetRuntime(out var runtime))
            return;
        var next = runtime.Content.Milestones.Values
            .FirstOrDefault(milestone => !runtime.Progression.CompletedMilestones.Contains(milestone.Id));
        _pointsLabel.Text = next is null
            ? string.Create(CultureInfo.InvariantCulture,
                $"Evolution points: {runtime.Progression.Points:N0}")
            : string.Create(CultureInfo.InvariantCulture,
                $"Evolution points: {runtime.Progression.Points:N0} · next: {MilestoneName(next.Id)} ({FormatMilestoneGoal(next)})");
        var fingerprint = UnlockShopState.Fingerprint(runtime.Content, runtime.Progression);
        if (string.Equals(fingerprint, _contentFingerprint, StringComparison.Ordinal)
            && _rows.GetChildCount() > 0)
        {
            return;
        }

        _contentFingerprint = fingerprint;
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var unlock in runtime.Content.Unlocks.Values
                     .Where(unlock => runtime.Unlocks.IsUnlocked(unlock.Id)
                         || unlock.Prerequisites.All(runtime.Unlocks.IsUnlocked))
                     .OrderBy(static unlock => unlock.Category, StringComparer.Ordinal)
                     .ThenBy(static unlock => unlock.Title, StringComparer.Ordinal))
            _rows.AddChild(BuildRow(runtime, unlock));
    }

    private static string FormatMilestoneGoal(MilestoneDefinition milestone) =>
        string.Create(CultureInfo.InvariantCulture, $"{milestone.EventKey} ≥ {milestone.Threshold:0.#} (+{milestone.RewardPoints:N0} EP)");

    private static string FormatPrerequisites(GameplayRuntime runtime, UnlockDefinition unlock)
    {
        if (unlock.Prerequisites.Count == 0)
            return string.Empty;
        var names = unlock.Prerequisites.Select(id =>
            runtime.Content.Unlocks.TryGetValue(id, out var prerequisite) ? prerequisite.Title : id);
        return $" · after {string.Join(", ", names)}";
    }

    private static string FormatLockReason(GameplayRuntime runtime, UnlockDefinition unlock)
    {
        if (runtime.Progression.Mode == GameplayMode.Sandbox)
            return "Sandbox";
        var missingMilestones = unlock.RequiredMilestones
            .Where(id => !runtime.Progression.CompletedMilestones.Contains(id))
            .Select(MilestoneName)
            .ToArray();
        if (missingMilestones.Length > 0)
            return $"Requires milestone: {string.Join(", ", missingMilestones)}";
        var deficit = unlock.Cost - runtime.Progression.Points;
        return deficit > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Need {deficit:N0} more EP")
            : string.Empty;
    }

    private HBoxContainer BuildRow(GameplayRuntime runtime, UnlockDefinition unlock)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var unlocked = runtime.Unlocks.IsUnlocked(unlock.Id);
        var canUnlock = !unlocked && runtime.Unlocks.CanUnlock(unlock.Id);
        var lockReason = unlocked || canUnlock ? string.Empty : FormatLockReason(runtime, unlock);
        var subtitle = $"{unlock.Category} · {unlock.Cost:N0} EP{FormatPrerequisites(runtime, unlock)}";
        if (lockReason.Length > 0)
            subtitle += $" · {lockReason}";
        var text = new Label
        {
            Text = $"{unlock.Title}\n{subtitle}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        text.AddThemeColorOverride("font_color", unlocked || canUnlock ? TextColor : MutedColor);
        row.AddChild(text);

        if (unlocked && string.Equals(unlock.Id, "unlock.spawn.enrichment", StringComparison.Ordinal))
        {
            var toggle = new Button
            {
                Text = _entry.Session.EnrichmentSuppressed ? "Paused" : "Active",
                CustomMinimumSize = new Vector2(100f, 36f),
            };
            toggle.Pressed += () =>
            {
                _entry.Session.EnrichmentSuppressed = !_entry.Session.EnrichmentSuppressed;
                _contentFingerprint = string.Empty;
                Refresh();
                _entry.Ui.ShowToast(_entry.Session.EnrichmentSuppressed
                    ? "Enrichment founder injection paused."
                    : "Enrichment founder injection active.");
            };
            row.AddChild(toggle);
            return row;
        }

        var button = new Button
        {
            Text = unlocked ? "Unlocked" : canUnlock ? "Unlock" : "Locked",
            Disabled = unlocked || !canUnlock,
            CustomMinimumSize = new Vector2(100f, 36f),
        };
        button.Pressed += () =>
        {
            if (!runtime.TryUnlock(unlock.Id))
            {
                _entry.Ui.ShowToast("Unlock requirements are no longer met.", true);
                return;
            }
            _entry.Ui.RefreshCampaignWorld();
            _entry.Ui.PersistGameplayProgression();
            var seeded = CampaignProgressionRules.InnovationOrganMask(unlock.Id) is not null;
            _contentFingerprint = string.Empty;
            Refresh();
            _entry.Ui.ShowToast(seeded
                ? $"Unlocked {unlock.Title}; innovators seeded"
                : $"Unlocked {unlock.Title}");
        };
        row.AddChild(button);
        return row;
    }
}
