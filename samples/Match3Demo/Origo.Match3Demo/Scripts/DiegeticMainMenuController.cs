using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Godot;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Save.Meta;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Drives the narrative first-person 3D diegetic Main Menu on the Gothic study desk:
///     ray-picks physical 3D heirlooms (embroidered crimson shroud, Chronicle Grimoire,
///     scroll cradle &amp; 3 fan-out wax-sealed save scrolls, mechanical Blood-Moon Astrolabe,
///     illuminated manuscript &amp; quill, silver resume bolt, brass candle snuffer), animates
///     tactile hover/click reactions, updates room lighting mood, and launches zero-black-screen
///     transitions directly into gameplay.
/// </summary>
public partial class DiegeticMainMenuController : Node
{
    private static readonly string[] _manualSlots = ["slot_1", "slot_2", "slot_3"];

    /// <summary>Optional hook for automated visual audits to force the 3D save scrolls unfurled.</summary>
    public static bool AuditForceScrollsExpanded { get; set; }

    /// <summary>Optional hook for automated visual audits to display the 15-tier Blood Pact Codex.</summary>
    public static bool AuditForceCodexOpen { get; set; }

    /// <summary>Tracks whether a live run has been started in this session (enables Resume silver bolt).</summary>
    public static bool HasActiveRun { get; set; }

    private readonly Match3Entry _entry;
    private readonly Match3InputController _input;

    private ISessionRun? _trackedSession;
    private GothicStudySceneBuilder.DiegeticDeskMenuRig? _rig;
    private Font? _cjkFont;

    // Minimal floating atmospheric title crest + subtle bottom hover whisper + compact Ascension Dock & 15-Tier Codex
    private CanvasLayer _overlayLayer = null!;
    private Control _overlayRoot = null!;
    private PanelContainer _titleCard = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private PanelContainer _whisperPanel = null!;
    private Label _whisperLabel = null!;
    private PanelContainer _ascDockPanel = null!;
    private Button _ascPrevBtn = null!;
    private Button _ascCodexBtn = null!;
    private Button _ascNextBtn = null!;
    private Control _codexBackdrop = null!;
    private Label _codexTitleLabel = null!;
    private Label _codexSubLabel = null!;
    private Label _codexHighestLabel = null!;
    private Label _codexLeftHeader = null!;
    private Label _codexRightHeader = null!;
    private VBoxContainer _codexLeftCol = null!;
    private VBoxContainer _codexRightCol = null!;
    private Button _codexPrevBtn = null!;
    private Button _codexCloseBtn = null!;
    private Button _codexNextBtn = null!;
    private bool _codexOpen;
    private string _renderedCodexKey = string.Empty;

    private string _lang = Match3Loc.DefaultLanguage;
    private int _ascension;
    private int _highestClearedAscension = -1;
    private bool _scrollsExpanded;
    private float _scrollsOpenBlend;
    private string? _hoveredActionId;
    private string? _hoveredScrollSlot;
    private bool _hasAnySave;
    private double _saveRefreshTimer;
    private float _elapsed;
    private float _astrolabeSpinBoost;
    private float _quillDipTimer;
    private float _quitSnuffTimer = -1f;
    private Dictionary<string, SaveMetaDataEntry> _cachedSaves = new(StringComparer.Ordinal);

    /// <summary>Creates the diegetic 3D main menu controller.</summary>
    public DiegeticMainMenuController(Match3Entry entry, Match3InputController input)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(input);
        _entry = entry;
        _input = input;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        var theme = GothicUiTheme.CreateTheme();
        _cjkFont = theme.DefaultFont;
        SyncPreferencesFromBlackboard();
        BuildAtmosphericOverlay(theme);
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        _rig = null;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        var dt = (float)Math.Clamp(delta, 0.0, 0.1);
        _elapsed += dt;

        // Handle dramatic candle-snuff beat before exiting cleanly
        if (_quitSnuffTimer >= 0f)
        {
            _quitSnuffTimer += dt;
            if (_quitSnuffTimer >= 0.42f)
            {
                _quitSnuffTimer = -1f;
                GetTree().Quit(0);
            }
        }

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null)
            return;

        var stage = board.GetNodeFromSnd<Node3D>("main");
        if (stage is null || !GodotObject.IsInstanceValid(stage))
            return;

        if (!ReferenceEquals(session, _trackedSession))
        {
            _trackedSession = session;
            _rig = null;
            _scrollsExpanded = false;
            _scrollsOpenBlend = 0f;
            _hoveredActionId = null;
            _hoveredScrollSlot = null;
            RefreshSavesCache();
        }

        EnsureMenuPropsBuilt(stage);
        SyncPreferencesFromBlackboard();

        var started = battle is null || (battle.TryGetData<bool>(Match3Keys.BattleStarted, out var isStarted) && isStarted);
        var gameOver = battle is not null && battle.TryGetData<bool>(Match3Keys.BattleGameOver, out var isGameOver) && isGameOver;
        var victory = battle is not null && battle.TryGetData<bool>(Match3Keys.BattleVictory, out var isVictory) && isVictory;
        var menuPose = Match3EffectsController.MenuPoseAmount;
        if (started && menuPose < 0.25f)
            HasActiveRun = true;
        var interactive = !started && menuPose > 0.72f && _quitSnuffTimer < 0f && !_codexOpen && !AuditForceCodexOpen;

        if (!started)
            Match3EffectsController.TargetAscension = _ascension;

        _saveRefreshTimer += dt;
        if (_saveRefreshTimer >= 0.65 && menuPose > 0.10f)
        {
            _saveRefreshTimer = 0;
            RefreshSavesCache();
        }

        if (interactive)
        {
            if (Match3EffectsController.AuditShroudHoverOverride is { } auditHover)
            {
                var forcedAction = auditHover > 0.5f ? "start" : null;
                if (!string.Equals(_hoveredActionId, forcedAction, StringComparison.Ordinal) || _hoveredScrollSlot is not null)
                {
                    _hoveredActionId = forcedAction;
                    _hoveredScrollSlot = null;
                    UpdateWhisperText();
                }

                Match3EffectsController.ShroudHoverTarget = auditHover;
            }
            else
            {
                var mousePos = GetViewport().GetMousePosition();
                UpdateHoverFromMouse(mousePos, !gameOver && !victory);
            }
        }
        else
        {
            if (_hoveredActionId is not null || _hoveredScrollSlot is not null)
                Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
            _hoveredActionId = null;
            _hoveredScrollSlot = null;
            Match3EffectsController.ShroudHoverTarget = 0f;
            if (started)
            {
                _scrollsExpanded = false;
                _codexOpen = false;
            }
        }

        Update3DMenuArtifacts(menuPose, !gameOver && !victory, dt);
        UpdateAtmosphericOverlay(menuPose);
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted || _quitSnuffTimer >= 0f)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        var started = battle is null || (battle.TryGetData<bool>(Match3Keys.BattleStarted, out var isStarted) && isStarted);
        if (started || Match3EffectsController.MenuPoseAmount <= 0.72f)
            return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            if (_codexOpen)
            {
                _codexOpen = false;
                Match3AudioManager.Play(Match3Sfx.PaperRustle, 0.90f);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (_scrollsExpanded)
            {
                _scrollsExpanded = false;
                Match3AudioManager.Play(Match3Sfx.PaperRustle, 0.90f);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (_codexOpen || AuditForceCodexOpen)
            return;

        if (@event is not InputEventMouseButton mb || !mb.Pressed)
            return;

        var gameOver = battle is not null && battle.TryGetData<bool>(Match3Keys.BattleGameOver, out var isGameOver) && isGameOver;
        var victory = battle is not null && battle.TryGetData<bool>(Match3Keys.BattleVictory, out var isVictory) && isVictory;
        UpdateHoverFromMouse(mb.Position, !gameOver && !victory);

        // Mouse wheel over the 3D Eclipse Orrery dial smoothly increments / decrements Ascension A0..A15!
        if ((mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown) &&
            string.Equals(_hoveredActionId, "difficulty", StringComparison.Ordinal))
        {
            StepAscension(mb.ButtonIndex == MouseButton.WheelUp ? 1 : -1, wrap: false);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (mb.ButtonIndex != MouseButton.Left && mb.ButtonIndex != MouseButton.Right)
            return;

        if (_hoveredScrollSlot is { } slotId)
        {
            HandleScrollClick(slotId, mb.ButtonIndex == MouseButton.Right);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (mb.ButtonIndex == MouseButton.Right && string.Equals(_hoveredActionId, "difficulty", StringComparison.Ordinal))
        {
            StepAscension(-1, wrap: true);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (mb.ButtonIndex == MouseButton.Left && _hoveredActionId is { } actionId)
        {
            HandleArtifactClick(actionId);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (mb.ButtonIndex == MouseButton.Left && _scrollsExpanded)
        {
            _scrollsExpanded = false;
            Match3AudioManager.Play(Match3Sfx.PaperRustle, 0.90f);
            GetViewport().SetInputAsHandled();
        }
    }

    private void EnsureMenuPropsBuilt(Node3D stage)
    {
        if (_rig is not null && GodotObject.IsInstanceValid(_rig.Root))
            return;

        var old = stage.GetNodeOrNull<Node3D>("DiegeticMenuProps");
        if (old is not null && GodotObject.IsInstanceValid(old))
        {
            stage.RemoveChild(old);
            old.QueueFree();
        }

        _rig = GothicStudySceneBuilder.BuildDiegeticMenuProps(stage, _cjkFont);
        RefreshSavesCache();
        RefreshLocalizedLabels();
    }

    private void SyncPreferencesFromBlackboard()
    {
        var sysBb = _entry.Context.State.SystemBlackboard;
        var nextLang = sysBb.TryGet<string>(Match3Keys.SystemLangKey, out var savedLang) && savedLang is not null &&
            (string.Equals(savedLang, Match3Loc.LangEn, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(savedLang, Match3Loc.LangZh, StringComparison.OrdinalIgnoreCase))
            ? savedLang.ToLowerInvariant()
            : Match3Loc.DefaultLanguage;

        var nextAsc = sysBb.TryGet<int>(Match3Keys.SystemAscensionKey, out var savedAsc)
            ? Match3Balance.ClampAscension(savedAsc)
            : 0;

        var nextCleared = sysBb.TryGet<int>(Match3Keys.SystemHighestClearedAscensionKey, out var savedCleared)
            ? Match3Balance.ClampAscension(savedCleared)
            : -1;

        if (!string.Equals(nextLang, _lang, StringComparison.Ordinal) || nextAsc != _ascension || nextCleared != _highestClearedAscension)
        {
            _lang = nextLang;
            _ascension = nextAsc;
            _highestClearedAscension = nextCleared;
            RefreshLocalizedLabels();
        }
    }

    private void BuildAtmosphericOverlay(Theme theme)
    {
        _overlayLayer = new CanvasLayer { Name = "DiegeticMenuOverlayLayer", Layer = 8 };
        AddChild(_overlayLayer);

        _overlayRoot = new Control
        {
            Name = "DiegeticMenuOverlayRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = theme
        };
        _overlayRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlayLayer.AddChild(_overlayRoot);

        // Soft feathered dark-smoke atmospheric gradient strictly behind the top title crest (NO hard box!)
        var titleVignette = new TextureRect
        {
            Texture = CreateTopVignetteTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleVignette.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        titleVignette.OffsetTop = 0;
        titleVignette.OffsetBottom = 148;
        _overlayRoot.AddChild(titleVignette);

        // Ornate Gothic wrought-brass & obsidian-damask heraldic crest banner — generous bottom inset keeps subtitle 100% clear of the inner gold border!
        _titleCard = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            GrowHorizontal = Control.GrowDirection.Both
        };
        _titleCard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _titleCard.OffsetLeft = -280;
        _titleCard.OffsetRight = 280;
        _titleCard.OffsetTop = 4;
        _titleCard.OffsetBottom = 86;
        _titleCard.AddThemeStyleboxOverride("panel", GothicUiTheme.CreateOrnateTarotCardStyle(
            "ui_menu_header_banner.png",
            new Color(0.032f, 0.022f, 0.042f, 0.88f),
            new Color(0.84f, 0.68f, 0.36f, 0.90f)));
        _overlayRoot.AddChild(_titleCard);

        var titleMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        titleMargin.AddThemeConstantOverride("margin_left", 40);
        titleMargin.AddThemeConstantOverride("margin_right", 40);
        titleMargin.AddThemeConstantOverride("margin_top", 8);
        titleMargin.AddThemeConstantOverride("margin_bottom", 18);
        _titleCard.AddChild(titleMargin);

        var titleBox = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleBox.AddThemeConstantOverride("separation", 1);
        titleMargin.AddChild(titleBox);

        _titleLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        GothicUiTheme.StyleGildedTitle(_titleLabel, 26, GothicUiTheme.BrightGold);
        _titleLabel.AddThemeConstantOverride("outline_size", 6);
        _titleLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.05f, 0.96f));
        titleBox.AddChild(_titleLabel);

        _subtitleLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _subtitleLabel.AddThemeFontSizeOverride("font_size", 13);
        _subtitleLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.90f, 0.78f, 0.98f));
        _subtitleLabel.AddThemeConstantOverride("outline_size", 4);
        _subtitleLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.05f, 0.95f));
        titleBox.AddChild(_subtitleLabel);

        // Sleek seamless dark-obsidian & antique-gold bottom whisper bar (clean StyleBoxFlat — ZERO 9-slice center seam behind text!)
        _whisperPanel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _whisperPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _whisperPanel.OffsetLeft = -315;
        _whisperPanel.OffsetRight = 315;
        _whisperPanel.OffsetTop = -42;
        _whisperPanel.OffsetBottom = -6;
        _whisperPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.040f, 0.024f, 0.046f, 0.92f),
            new Color(0.82f, 0.65f, 0.35f, 0.88f),
            borderWidth: 1,
            cornerRadius: 6,
            shadowSize: 12,
            shadowColor: new Color(0.0f, 0.0f, 0.0f, 0.72f)));
        _overlayRoot.AddChild(_whisperPanel);

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 5);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        _whisperPanel.AddChild(margin);

        _whisperLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _whisperLabel.AddThemeFontSizeOverride("font_size", 14);
        _whisperLabel.AddThemeColorOverride("font_color", GothicUiTheme.ParchmentIvory);
        margin.AddChild(_whisperLabel);

        // Compact Gothic Eclipse Ascension Quick-Control Dock tucked cleanly in the bottom-right dark floor corner!
        _ascDockPanel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _ascDockPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        _ascDockPanel.OffsetLeft = -348;
        _ascDockPanel.OffsetRight = -16;
        _ascDockPanel.OffsetTop = -44;
        _ascDockPanel.OffsetBottom = -6;
        _ascDockPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.042f, 0.022f, 0.046f, 0.94f),
            new Color(0.84f, 0.64f, 0.34f, 0.90f),
            borderWidth: 1,
            cornerRadius: 6,
            shadowSize: 10,
            shadowColor: new Color(0.0f, 0.0f, 0.0f, 0.65f)));
        _overlayRoot.AddChild(_ascDockPanel);

        var dockMargin = new MarginContainer();
        dockMargin.AddThemeConstantOverride("margin_left", 6);
        dockMargin.AddThemeConstantOverride("margin_right", 6);
        dockMargin.AddThemeConstantOverride("margin_top", 4);
        dockMargin.AddThemeConstantOverride("margin_bottom", 4);
        _ascDockPanel.AddChild(dockMargin);

        var dockRow = new HBoxContainer();
        dockRow.AddThemeConstantOverride("separation", 6);
        dockMargin.AddChild(dockRow);

        _ascPrevBtn = new Button { Text = Match3Loc.FormatForPlatform("◀"), CustomMinimumSize = new Vector2(32, 26) };
        GothicUiTheme.ApplyGhostSecondaryButton(_ascPrevBtn, new Color(0.92f, 0.78f, 0.46f));
        _ascPrevBtn.Pressed += () => StepAscension(-1, wrap: true);
        dockRow.AddChild(_ascPrevBtn);

        _ascCodexBtn = new Button
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        GothicUiTheme.ApplyGhostSecondaryButton(_ascCodexBtn, new Color(1.0f, 0.56f, 0.58f));
        _ascCodexBtn.Pressed += () =>
        {
            _scrollsExpanded = false;
            _codexOpen = !_codexOpen;
            Match3AudioManager.Play(Match3Sfx.PaperRustle, _codexOpen ? 1.06f : 0.90f);
            RebuildCodexRows();
        };
        dockRow.AddChild(_ascCodexBtn);

        _ascNextBtn = new Button { Text = Match3Loc.FormatForPlatform("▶"), CustomMinimumSize = new Vector2(32, 26) };
        GothicUiTheme.ApplyGhostSecondaryButton(_ascNextBtn, new Color(0.92f, 0.78f, 0.46f));
        _ascNextBtn.Pressed += () => StepAscension(1, wrap: true);
        dockRow.AddChild(_ascNextBtn);

        BuildBloodPactCodexOverlay();
        RefreshLocalizedLabels();
    }

    private void BuildBloodPactCodexOverlay()
    {
        _codexBackdrop = new ColorRect
        {
            Name = "BloodPactCodexBackdrop",
            Color = new Color(0.012f, 0.006f, 0.016f, 0.86f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            Visible = false
        };
        _codexBackdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlayRoot.AddChild(_codexBackdrop);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _codexBackdrop.AddChild(center);

        // Two-page open Gothic Blood-Pact Grimoire spread displaying ALL 16 tiers (A00..A07 left, A08..A15 right) with ZERO scroll clipping!
        var outerFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(1248, 756)
        };
        outerFrame.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.095f, 0.042f, 0.038f, 0.99f),
            new Color(0.90f, 0.70f, 0.36f, 0.98f),
            borderWidth: 2,
            cornerRadius: 8,
            shadowSize: 36,
            shadowColor: new Color(0.0f, 0.0f, 0.0f, 0.92f)));
        center.AddChild(outerFrame);

        var outerMargin = new MarginContainer();
        outerMargin.AddThemeConstantOverride("margin_left", 8);
        outerMargin.AddThemeConstantOverride("margin_right", 8);
        outerMargin.AddThemeConstantOverride("margin_top", 8);
        outerMargin.AddThemeConstantOverride("margin_bottom", 8);
        outerFrame.AddChild(outerMargin);

        var bookPanel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        bookPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.026f, 0.036f, 0.98f),
            new Color(0.68f, 0.50f, 0.26f, 0.86f),
            borderWidth: 1,
            cornerRadius: 5));
        outerMargin.AddChild(bookPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        bookPanel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(vbox);

        // Ornate top grimoire header crest with gilded corner flourishes
        var headerBox = new VBoxContainer();
        headerBox.AddThemeConstantOverride("separation", 2);
        vbox.AddChild(headerBox);

        var titleBand = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        titleBand.AddThemeConstantOverride("separation", 14);
        headerBox.AddChild(titleBand);

        var leftFlourish = new Label { Text = Match3Loc.FormatForPlatform("❖ ───") };
        leftFlourish.AddThemeFontSizeOverride("font_size", 14);
        leftFlourish.AddThemeColorOverride("font_color", new Color(0.84f, 0.66f, 0.34f, 0.86f));
        titleBand.AddChild(leftFlourish);

        _codexTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_codexTitleLabel, 25, GothicUiTheme.BrightGold);
        titleBand.AddChild(_codexTitleLabel);

        var rightFlourish = new Label { Text = Match3Loc.FormatForPlatform("─── ❖") };
        rightFlourish.AddThemeFontSizeOverride("font_size", 14);
        rightFlourish.AddThemeColorOverride("font_color", new Color(0.84f, 0.66f, 0.34f, 0.86f));
        titleBand.AddChild(rightFlourish);

        var subRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        subRow.AddThemeConstantOverride("separation", 18);
        headerBox.AddChild(subRow);

        _codexSubLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _codexSubLabel.AddThemeFontSizeOverride("font_size", 13);
        _codexSubLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.82f, 0.70f));
        subRow.AddChild(_codexSubLabel);

        _codexHighestLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _codexHighestLabel.AddThemeFontSizeOverride("font_size", 13);
        _codexHighestLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.78f, 0.36f));
        subRow.AddChild(_codexHighestLabel);

        var topRule = new ColorRect
        {
            CustomMinimumSize = new Vector2(0, 1),
            Color = new Color(0.76f, 0.58f, 0.28f, 0.52f)
        };
        vbox.AddChild(topRule);

        // Two-page spread: Left Folio (A00..A07) | Sculpted Book-Binding Spine Gutter | Right Folio (A08..A15)
        var spread = new HBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        spread.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(spread);

        var leftPage = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        leftPage.AddThemeConstantOverride("separation", 5);
        spread.AddChild(leftPage);

        _codexLeftHeader = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _codexLeftHeader.AddThemeFontSizeOverride("font_size", 12);
        _codexLeftHeader.AddThemeColorOverride("font_color", new Color(0.88f, 0.72f, 0.42f, 0.92f));
        leftPage.AddChild(_codexLeftHeader);

        _codexLeftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _codexLeftCol.AddThemeConstantOverride("separation", 5);
        leftPage.AddChild(_codexLeftCol);

        // Tactile leather book-spine binding gutter with twin gilded spine fillets & central blood-gold clasp diamond
        var spineContainer = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(20, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        spineContainer.AddThemeConstantOverride("separation", 3);
        spread.AddChild(spineContainer);

        spineContainer.AddChild(new ColorRect
        {
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Color = new Color(0.72f, 0.54f, 0.26f, 0.50f)
        });

        var spineCenterVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(10, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        spineCenterVBox.AddThemeConstantOverride("separation", 14);
        spineContainer.AddChild(spineCenterVBox);

        spineCenterVBox.AddChild(new ColorRect
        {
            CustomMinimumSize = new Vector2(4, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Color = new Color(0.020f, 0.008f, 0.014f, 0.90f)
        });
        var spineClasp = new Label { Text = Match3Loc.FormatForPlatform("❖"), HorizontalAlignment = HorizontalAlignment.Center };
        spineClasp.AddThemeFontSizeOverride("font_size", 14);
        spineClasp.AddThemeColorOverride("font_color", new Color(0.96f, 0.76f, 0.36f, 0.92f));
        spineCenterVBox.AddChild(spineClasp);
        spineCenterVBox.AddChild(new ColorRect
        {
            CustomMinimumSize = new Vector2(4, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Color = new Color(0.020f, 0.008f, 0.014f, 0.90f)
        });

        spineContainer.AddChild(new ColorRect
        {
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Color = new Color(0.72f, 0.54f, 0.26f, 0.50f)
        });

        var rightPage = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        rightPage.AddThemeConstantOverride("separation", 5);
        spread.AddChild(rightPage);

        _codexRightHeader = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _codexRightHeader.AddThemeFontSizeOverride("font_size", 12);
        _codexRightHeader.AddThemeColorOverride("font_color", new Color(0.98f, 0.48f, 0.42f, 0.94f));
        rightPage.AddChild(_codexRightHeader);

        _codexRightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _codexRightCol.AddThemeConstantOverride("separation", 5);
        rightPage.AddChild(_codexRightCol);

        var botRule = new ColorRect
        {
            CustomMinimumSize = new Vector2(0, 1),
            Color = new Color(0.76f, 0.58f, 0.28f, 0.45f)
        };
        vbox.AddChild(botRule);

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 18);
        vbox.AddChild(footer);

        var stepperNorm = GothicUiTheme.CreatePanelBox(
            new Color(0.090f, 0.052f, 0.070f, 0.94f),
            new Color(0.78f, 0.62f, 0.34f, 0.92f),
            borderWidth: 1,
            cornerRadius: 5,
            shadowSize: 6);
        stepperNorm.ContentMarginLeft = 14;
        stepperNorm.ContentMarginRight = 14;
        stepperNorm.ContentMarginTop = 5;
        stepperNorm.ContentMarginBottom = 5;
        var stepperHov = (StyleBoxFlat)stepperNorm.Duplicate();
        stepperHov.BgColor = new Color(0.16f, 0.088f, 0.105f, 0.98f);
        stepperHov.BorderColor = new Color(1.0f, 0.86f, 0.44f);

        _codexPrevBtn = new Button { CustomMinimumSize = new Vector2(148, 36) };
        _codexPrevBtn.AddThemeStyleboxOverride("normal", stepperNorm);
        _codexPrevBtn.AddThemeStyleboxOverride("hover", stepperHov);
        _codexPrevBtn.AddThemeStyleboxOverride("pressed", stepperNorm);
        _codexPrevBtn.AddThemeColorOverride("font_color", GothicUiTheme.ParchmentIvory);
        _codexPrevBtn.AddThemeColorOverride("font_hover_color", GothicUiTheme.BrightGold);
        _codexPrevBtn.Pressed += () => StepAscension(-1, wrap: true);
        footer.AddChild(_codexPrevBtn);

        _codexCloseBtn = new Button { CustomMinimumSize = new Vector2(230, 38) };
        GothicUiTheme.ApplyTierPrimaryButton(_codexCloseBtn, AugmentRarity.Gold);
        _codexCloseBtn.Pressed += () =>
        {
            _codexOpen = false;
            Match3AudioManager.Play(Match3Sfx.PaperRustle, 0.90f);
        };
        footer.AddChild(_codexCloseBtn);

        _codexNextBtn = new Button { CustomMinimumSize = new Vector2(148, 36) };
        _codexNextBtn.AddThemeStyleboxOverride("normal", stepperNorm);
        _codexNextBtn.AddThemeStyleboxOverride("hover", stepperHov);
        _codexNextBtn.AddThemeStyleboxOverride("pressed", stepperNorm);
        _codexNextBtn.AddThemeColorOverride("font_color", GothicUiTheme.ParchmentIvory);
        _codexNextBtn.AddThemeColorOverride("font_hover_color", GothicUiTheme.BrightGold);
        _codexNextBtn.Pressed += () => StepAscension(1, wrap: true);
        footer.AddChild(_codexNextBtn);
    }

    private void RebuildCodexRows()
    {
        if (_codexLeftCol is null || !GodotObject.IsInstanceValid(_codexLeftCol) ||
            _codexRightCol is null || !GodotObject.IsInstanceValid(_codexRightCol))
            return;

        var key = $"{_lang}|{_ascension}|{_highestClearedAscension}";
        if (string.Equals(key, _renderedCodexKey, StringComparison.Ordinal))
            return;
        _renderedCodexKey = key;

        var isEn = string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal);
        _codexTitleLabel.Text = Match3Loc.Tr(_lang, "menu.codex.title");
        _codexSubLabel.Text = Match3Loc.Tr(_lang, "menu.codex.sub");
        _codexHighestLabel.Text = _highestClearedAscension >= 0
            ? Match3Loc.FormatForPlatform($"✦ {string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "menu.codex.highest"), _highestClearedAscension)}")
            : Match3Loc.Tr(_lang, "menu.codex.none_cleared");
        _codexLeftHeader.Text = Match3Loc.FormatForPlatform(isEn ? "✦ FOLIO I · RISING ECLIPSE (A00 – A07) ✦" : "✦ 卷一 · 初蚀之誓 (A00 – A07) ✦");
        _codexRightHeader.Text = Match3Loc.FormatForPlatform(isEn ? "✦ FOLIO II · BLOOD MOON APEX (A08 – A15) ✦" : "✦ 卷二 · 血月终章 (A08 – A15) ✦");
        _codexPrevBtn.Text = Match3Loc.FormatForPlatform(isEn ? "◀ Lower Tier" : "◀ 降低蚀度");
        _codexPrevBtn.Modulate = _ascension <= 0 ? new Color(0.58f, 0.56f, 0.60f, 0.82f) : Colors.White;
        _codexCloseBtn.Text = Match3Loc.Tr(_lang, "menu.codex.close");
        _codexNextBtn.Text = Match3Loc.FormatForPlatform(isEn ? "Raise Tier ▶" : "提升蚀度 ▶");
        _codexNextBtn.Modulate = _ascension >= Match3Keys.MaxAscensionLevel ? new Color(0.58f, 0.56f, 0.60f, 0.82f) : Colors.White;

        foreach (var child in _codexLeftCol.GetChildren())
            child.QueueFree();
        foreach (var child in _codexRightCol.GetChildren())
            child.QueueFree();

        for (var level = 0; level <= Match3Keys.MaxAscensionLevel; level++)
        {
            var capturedLevel = level;
            var (tierName, tierDesc) = Match3Loc.TrAscension(_lang, level);
            var isSelected = level == _ascension;
            var isCumulativeActive = level > 0 && level <= _ascension;
            var isConquered = _highestClearedAscension >= 0 && level <= _highestClearedAscension;

            var rowBtn = new Button
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 58),
                Text = string.Empty
            };

            // Distinct Gothic visual hierarchy: Selected (royal blood & bright gold) vs Conquered (warm bronze-gold) vs Active-Unconquered (crimson) vs Dormant (obsidian)
            var bgCol = isSelected
                ? new Color(0.32f, 0.088f, 0.118f, 0.96f)
                : isConquered
                    ? new Color(0.132f, 0.094f, 0.058f, 0.92f)
                    : isCumulativeActive
                        ? new Color(0.145f, 0.048f, 0.068f, 0.92f)
                        : new Color(0.065f, 0.050f, 0.072f, 0.84f);
            var borderCol = isSelected
                ? new Color(1.0f, 0.84f, 0.36f, 1.0f)
                : isConquered
                    ? new Color(0.74f, 0.58f, 0.30f, 0.82f)
                    : isCumulativeActive
                        ? new Color(0.76f, 0.24f, 0.30f, 0.88f)
                        : new Color(0.36f, 0.30f, 0.24f, 0.60f);
            var normBox = GothicUiTheme.CreatePanelBox(bgCol, borderCol, borderWidth: isSelected ? 2 : 1, cornerRadius: 5);
            var hovBox = (StyleBoxFlat)normBox.Duplicate();
            hovBox.BgColor = bgCol.Lightened(0.12f);
            hovBox.BorderColor = new Color(1.0f, 0.88f, 0.48f);
            rowBtn.AddThemeStyleboxOverride("normal", normBox);
            rowBtn.AddThemeStyleboxOverride("hover", hovBox);
            rowBtn.AddThemeStyleboxOverride("pressed", normBox);
            rowBtn.Pressed += () => SelectAscension(capturedLevel);

            var rowMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            rowMargin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            rowMargin.AddThemeConstantOverride("margin_left", 12);
            rowMargin.AddThemeConstantOverride("margin_right", 12);
            rowMargin.AddThemeConstantOverride("margin_top", 5);
            rowMargin.AddThemeConstantOverride("margin_bottom", 5);
            rowBtn.AddChild(rowMargin);

            var rowVBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            rowVBox.AddThemeConstantOverride("separation", 2);
            rowMargin.AddChild(rowVBox);

            var topLine = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            topLine.AddThemeConstantOverride("separation", 8);
            rowVBox.AddChild(topLine);

            var tierBadge = new Label
            {
                Text = $"A{level:00} · {tierName}",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            tierBadge.AddThemeFontSizeOverride("font_size", 14);
            tierBadge.AddThemeColorOverride("font_color", isSelected
                ? new Color(1.0f, 0.90f, 0.44f)
                : isCumulativeActive
                    ? new Color(0.98f, 0.84f, 0.62f)
                    : new Color(0.76f, 0.72f, 0.66f));
            topLine.AddChild(tierBadge);

            if (isConquered)
            {
                var clearedLbl = new Label
                {
                    Text = Match3Loc.Tr(_lang, "menu.codex.cleared"),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                clearedLbl.AddThemeFontSizeOverride("font_size", 11);
                clearedLbl.AddThemeColorOverride("font_color", new Color(0.96f, 0.80f, 0.36f));
                topLine.AddChild(clearedLbl);
            }

            if (isSelected || isCumulativeActive)
            {
                var stateLbl = new Label
                {
                    Text = isSelected ? Match3Loc.Tr(_lang, "menu.codex.selected") : Match3Loc.Tr(_lang, "menu.codex.active"),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                stateLbl.AddThemeFontSizeOverride("font_size", 11);
                stateLbl.AddThemeColorOverride("font_color", isSelected ? new Color(1.0f, 0.94f, 0.56f) : new Color(1.0f, 0.48f, 0.52f));
                topLine.AddChild(stateLbl);
            }

            var descLbl = new Label
            {
                Text = tierDesc,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            descLbl.AddThemeFontSizeOverride("font_size", 12);
            descLbl.AddThemeColorOverride("font_color", isSelected
                ? new Color(0.98f, 0.94f, 0.86f)
                : isCumulativeActive
                    ? new Color(0.88f, 0.82f, 0.76f)
                    : new Color(0.64f, 0.60f, 0.58f));
            rowVBox.AddChild(descLbl);

            var targetCol = level < 8 ? _codexLeftCol : _codexRightCol;
            targetCol.AddChild(rowBtn);
        }
    }

    private void StepAscension(int delta, bool wrap)
    {
        var next = _ascension + delta;
        if (wrap)
        {
            if (next > Match3Keys.MaxAscensionLevel)
                next = 0;
            else if (next < 0)
                next = Match3Keys.MaxAscensionLevel;
        }
        else
        {
            next = Match3Balance.ClampAscension(next);
        }

        if (next != _ascension)
            SelectAscension(next);
    }

    private void SelectAscension(int level)
    {
        _ascension = Match3Balance.ClampAscension(level);
        _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, _ascension);
        Match3EffectsController.TargetAscension = _ascension;
        _astrolabeSpinBoost = 1.0f;
        var pitch = 0.84f + 0.30f * (_ascension / (float)Match3Keys.MaxAscensionLevel);
        Match3AudioManager.Play(Match3Sfx.AstrolabeTurn, pitch);
        RefreshLocalizedLabels();
        RebuildCodexRows();
    }

    private void UpdateHoverFromMouse(Vector2 mousePos, bool canResume)
    {
        if (_rig is null)
            return;

        var camera = GetViewport()?.GetCamera3D();
        if (camera is null)
            return;

        var rayOrigin = camera.ProjectRayOrigin(mousePos);
        var rayDir = camera.ProjectRayNormal(mousePos);

        string? nextScroll = null;
        string? nextAction = null;

        // Priority 1: Check unfurled physical wax-sealed save scrolls when Load is expanded
        if ((_scrollsExpanded || AuditForceScrollsExpanded) && _scrollsOpenBlend > 0.45f)
        {
            var bestDist = float.MaxValue;
            foreach (var scroll in _rig.SaveScrolls)
            {
                if (!scroll.Root.Visible)
                    continue;
                var d = RayPointDistance(rayOrigin, rayDir, scroll.Root.GlobalPosition, out var along);
                if (along > 0f && d < 1.55f && along < bestDist)
                {
                    bestDist = along;
                    nextScroll = scroll.SlotId;
                }
            }
        }

        // Priority 2: Check discrete foreground desk heirlooms BEFORE the broad velvet shroud cover
        if (nextScroll is null)
        {
            var bestAlong = float.MaxValue;
            foreach (var art in _rig.Artifacts)
            {
                if (string.Equals(art.ActionId, "start", StringComparison.Ordinal))
                    continue;
                if (string.Equals(art.ActionId, "resume", StringComparison.Ordinal) && (!HasActiveRun || !canResume))
                    continue;
                if (!art.Root.Visible)
                    continue;

                var dist = RayPointDistance(rayOrigin, rayDir, art.HitCenter, out var along);
                if (along > 0f && dist <= art.HitRadius && along < bestAlong)
                {
                    bestAlong = along;
                    nextAction = art.ActionId;
                }
            }

            // Priority 3: Check the draped embroidered velvet shroud (box top plane Z = 0.64 OR front face Y = -6.0)
            if (nextAction is null && HitVelvetShroud(rayOrigin, rayDir))
                nextAction = "start";
        }

        if (!string.Equals(nextAction, _hoveredActionId, StringComparison.Ordinal) ||
            !string.Equals(nextScroll, _hoveredScrollSlot, StringComparison.Ordinal))
        {
            _hoveredActionId = nextAction;
            _hoveredScrollSlot = nextScroll;
            var anyHover = _hoveredActionId is not null || _hoveredScrollSlot is not null;
            Input.SetDefaultCursorShape(anyHover ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
            UpdateWhisperText();
        }

        Match3EffectsController.ShroudHoverTarget = string.Equals(_hoveredActionId, "start", StringComparison.Ordinal) ? 1f : 0f;
    }

    private static bool HitVelvetShroud(Vector3 rayOrigin, Vector3 rayDir)
    {
        // Hit box top surface covered by the shroud: X in [-5.8, +16.9], Y in [-5.7, +5.7], Z = 0.64
        if (MathF.Abs(rayDir.Z) > 0.001f)
        {
            var tTop = (0.64f - rayOrigin.Z) / rayDir.Z;
            if (tTop > 0f)
            {
                var p = rayOrigin + rayDir * tTop;
                if (p.X >= -5.8f && p.X <= 16.9f && p.Y >= -5.8f && p.Y <= 5.8f)
                    return true;
            }
        }

        // Hit front draped skirt of the shroud: X in [-6.0, +17.1], Z in [-4.8, +0.64], Y = -5.85
        if (MathF.Abs(rayDir.Y) > 0.001f)
        {
            var tFront = (-5.85f - rayOrigin.Y) / rayDir.Y;
            if (tFront > 0f)
            {
                var p = rayOrigin + rayDir * tFront;
                if (p.X >= -6.0f && p.X <= 17.1f && p.Z >= -4.8f && p.Z <= 0.8f)
                    return true;
            }
        }

        return false;
    }

    private static float RayPointDistance(Vector3 origin, Vector3 dir, Vector3 point, out float along)
    {
        var diff = point - origin;
        along = diff.Dot(dir);
        if (along <= 0f)
            return float.MaxValue;
        var closest = origin + dir * along;
        return closest.DistanceTo(point);
    }

    private void HandleArtifactClick(string actionId)
    {
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("menu_object_clicked", new Dictionary<string, object?>
            {
                ["action"] = actionId,
                ["ascension"] = _ascension,
                ["lang"] = _lang
            });
        }

        switch (actionId)
        {
            case "start":
                _scrollsExpanded = false;
                StartNewRunSeamlessly();
                break;

            case "resume":
                _scrollsExpanded = false;
                ResumeActiveRunSeamlessly();
                break;

            case "continue":
                if (!_hasAnySave)
                {
                    Match3AudioManager.Play(Match3Sfx.TileRevert, 0.90f);
                    return;
                }
                _scrollsExpanded = false;
                Match3AudioManager.Play(Match3Sfx.PaperRustle, 1.0f);
                _input.CancelTargeting();
                _ = _entry.Context.Persistence.Lifecycle.RequestContinueGame();
                break;

            case "load_toggle":
                _scrollsExpanded = !_scrollsExpanded;
                Match3AudioManager.Play(Match3Sfx.PaperRustle, _scrollsExpanded ? 1.05f : 0.88f);
                RefreshSavesCache();
                break;

            case "difficulty":
                StepAscension(1, wrap: true);
                break;

            case "language":
                if (OS.HasFeature("web"))
                    break;
                _lang = string.Equals(_lang, Match3Loc.LangZh, StringComparison.Ordinal)
                    ? Match3Loc.LangEn
                    : Match3Loc.LangZh;
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemLangKey, _lang);
                _quillDipTimer = 0.55f;
                Match3AudioManager.Play(Match3Sfx.PaperRustle, 1.15f);
                RefreshLocalizedLabels();
                break;

            case "quit":
                if (OS.HasFeature("web"))
                    break;
                _scrollsExpanded = false;
                Match3AudioManager.Play(Match3Sfx.CandleSnuff, 1.0f);
                _quitSnuffTimer = 0f;
                break;
        }
    }

    private void HandleScrollClick(string slotId, bool isRightClick)
    {
        var hasSave = _cachedSaves.ContainsKey(slotId);
        if (!hasSave)
        {
            Match3AudioManager.Play(Match3Sfx.TileRevert, 0.90f);
            return;
        }

        if (isRightClick)
        {
            try
            {
                _entry.Context.Persistence.Save.DeleteSave(slotId);
                Match3AudioManager.Play(Match3Sfx.PaperRustle, 0.80f);
            }
            catch (InvalidOperationException)
            {
                // Ignore race if already removed.
            }

            RefreshSavesCache();
            return;
        }

        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("menu_object_clicked", new Dictionary<string, object?>
            {
                ["action"] = "load_slot",
                ["slot"] = slotId
            });
        }

        _scrollsExpanded = false;
        Match3AudioManager.Play(Match3Sfx.PaperRustle, 1.08f);
        _input.CancelTargeting();
        _entry.Context.Persistence.Save.RequestLoadGame(slotId);
    }

    private void StartNewRunSeamlessly()
    {
        _input.CancelTargeting();
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (board is null || battle is null)
            return;

        var newSeed = $"run-{Guid.NewGuid().ToString("N")[..10]}";
        board.InvokeStrategy(Match3Keys.BoardResetActive, JsonSerializer.Serialize(new ResetRequest(newSeed)));
        battle.InvokeStrategy(Match3Keys.BattleStartActive);
    }

    private void ResumeActiveRunSeamlessly()
    {
        _input.CancelTargeting();
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleStartActive);
    }

    private void Update3DMenuArtifacts(float menuPose, bool canResume, float dt)
    {
        if (_rig is null || !GodotObject.IsInstanceValid(_rig.Root))
            return;

        var showProps = menuPose > 0.10f;
        _rig.Root.Visible = showProps;
        if (!showProps)
            return;

        _astrolabeSpinBoost = MathF.Max(0f, _astrolabeSpinBoost - dt * 1.45f);
        _quillDipTimer = MathF.Max(0f, _quillDipTimer - dt);

        var bloodBlend = Match3EffectsController.EclipseIntensity;
        if (GodotObject.IsInstanceValid(_rig.BloodMoonRimLight))
            _rig.BloodMoonRimLight.LightEnergy = 0f;

        // Flickering right-desk brass vigil stub candle (physically lights Chronicle Grimoire & right desk props with fiery amber/blood-ember glow!)
        var vigilFade = Mathf.Clamp((menuPose - 0.35f) / 0.65f, 0f, 1f);
        var vigilFlicker = 0.90f + 0.10f * MathF.Sin(_elapsed * 9.4f + 1.9f) * MathF.Cos(_elapsed * 5.7f);
        if (GodotObject.IsInstanceValid(_rig.RightVigilLight))
        {
            _rig.RightVigilLight.LightColor = new Color(1.0f, 0.66f, 0.30f).Lerp(new Color(1.0f, 0.42f, 0.22f), bloodBlend);
            _rig.RightVigilLight.LightEnergy = Mathf.Lerp(5.6f, 6.8f, bloodBlend) * vigilFlicker * vigilFade;
        }

        if (GodotObject.IsInstanceValid(_rig.RightVigilFlame))
        {
            var fs = 0.92f + 0.10f * MathF.Sin(_elapsed * 11.2f + 0.6f);
            _rig.RightVigilFlame.Scale = new Vector3(fs, fs, 0.92f + 0.14f * MathF.Cos(_elapsed * 8.6f));
        }

        if (GodotObject.IsInstanceValid(_rig.RightVigilFlameCoreMat))
        {
            _rig.RightVigilFlameCoreMat.AlbedoColor = new Color(1.0f, 0.90f, 0.54f).Lerp(new Color(1.0f, 0.72f, 0.32f), bloodBlend);
            _rig.RightVigilFlameCoreMat.Emission = new Color(1.0f, 0.72f, 0.24f).Lerp(new Color(1.0f, 0.42f, 0.14f), bloodBlend);
        }

        if (GodotObject.IsInstanceValid(_rig.RightVigilFlameHaloMat))
        {
            _rig.RightVigilFlameHaloMat.AlbedoColor = new Color(1.0f, 0.56f, 0.18f, 0.36f)
                .Lerp(new Color(0.98f, 0.24f, 0.12f, 0.44f), bloodBlend);
        }

        // Drive all 15 perimeter jewel notch pips + central Black-Core Eclipse Orb on the 3D Orrery Dial!
        for (var p = 0; p < _rig.OrreryPipMaterials.Count; p++)
        {
            var pipMat = _rig.OrreryPipMaterials[p];
            if (!GodotObject.IsInstanceValid(pipMat))
                continue;
            var lit = p < _ascension;
            if (!lit)
            {
                pipMat.AlbedoColor = new Color(0.14f, 0.14f, 0.20f);
                pipMat.Emission = new Color(0.14f, 0.16f, 0.24f);
                pipMat.EmissionEnergyMultiplier = 0.04f;
            }
            else
            {
                // Sequential tier chroma: Pips 1-4 pale silver-gold -> Pips 5-9 ember vermilion -> Pips 10-15 blood crimson!
                Color pipCol;
                if (p < 4)
                    pipCol = new Color(0.84f, 0.90f, 1.0f).Lerp(new Color(1.0f, 0.78f, 0.36f), p / 4f);
                else if (p < 9)
                    pipCol = new Color(1.0f, 0.72f, 0.28f).Lerp(new Color(1.0f, 0.28f, 0.16f), (p - 4) / 5f);
                else
                    pipCol = new Color(1.0f, 0.22f, 0.18f).Lerp(new Color(1.0f, 0.06f, 0.14f), (p - 9) / 6f);
                var pulse = 0.86f + 0.14f * MathF.Sin(_elapsed * 3.4f - p * 0.45f);
                pipMat.AlbedoColor = pipCol;
                pipMat.Emission = pipCol;
                pipMat.EmissionEnergyMultiplier = (p == _ascension - 1 ? 2.45f : 1.55f) * pulse;
            }
        }

        if (GodotObject.IsInstanceValid(_rig.OrreryMoonShader))
        {
            _rig.OrreryMoonShader.SetShaderParameter("u_eclipse", bloodBlend);
            _rig.OrreryMoonShader.SetShaderParameter("u_time", _elapsed);
        }

        if (GodotObject.IsInstanceValid(_rig.OrreryEclipseCore))
        {
            _rig.OrreryEclipseCore.Visible = false;
        }

        if (GodotObject.IsInstanceValid(_rig.OrreryCoronaRingMat))
        {
            var coronaT = Mathf.Clamp((bloodBlend - 0.45f) / 0.55f, 0f, 1f);
            var pulse = 0.85f + 0.15f * MathF.Sin(_elapsed * 4.2f);
            _rig.OrreryCoronaRingMat.AlbedoColor = new Color(1.0f, 0.16f, 0.18f, coronaT * 0.85f);
            _rig.OrreryCoronaRingMat.Emission = new Color(1.0f, 0.12f, 0.18f);
            _rig.OrreryCoronaRingMat.EmissionEnergyMultiplier = coronaT * 3.1f * pulse;
        }

        // Smoothly sweep the cast-brass Celestial Pointer Needle straight onto the active Ascension pip (A1..A15)!
        if (GodotObject.IsInstanceValid(_rig.OrreryPointerNeedle))
        {
            var targetDeg = _ascension <= 0 ? 0f : -(_ascension - 1) * (360f / 15f);
            var curZ = _rig.OrreryPointerNeedle.RotationDegrees.Z;
            var nextZ = Mathf.LerpAngle(Mathf.DegToRad(curZ), Mathf.DegToRad(targetDeg), MathF.Min(1f, dt * 8.5f));
            _rig.OrreryPointerNeedle.RotationDegrees = new Vector3(0f, 0f, Mathf.RadToDeg(nextZ));
        }

        // Physically grounded unified desk: ALL 5 foreground relics stay 100% stationary at Y=-8.74 across 01->04->05
        // (ZERO teleportation, ZERO fake sliding, ZERO mid-transition vanishing — the forward-leaning camera naturally clears them!).
        var lift = Match3EffectsController.ClothLiftAmount;
        var bannerFade = Mathf.Clamp(1f - lift * 12.0f, 0f, 1f);
        var appearEase = Mathf.Clamp((menuPose - 0.14f) / 0.45f, 0f, 1f);
        var labelAlpha = bannerFade * Mathf.Clamp((menuPose - 0.25f) / 0.65f, 0f, 1f);

        // Decorative center Hunter's Guild signet press remains physically anchored at Y=-8.74 (never slides or vanishes in view!)
        if (GodotObject.IsInstanceValid(_rig.CenterSignetDecor))
        {
            var showSignet = !(HasActiveRun && canResume) && appearEase > 0.02f;
            _rig.CenterSignetDecor.Visible = showSignet;
            if (showSignet)
            {
                _rig.CenterSignetDecor.Position = new Vector3(5.55f, -8.74f, -5.01f);
                _rig.CenterSignetDecor.Scale = Vector3.One;
            }
        }

        foreach (var art in _rig.Artifacts)
        {
            if (!GodotObject.IsInstanceValid(art.Root))
                continue;

            var isStart = string.Equals(art.ActionId, "start", StringComparison.Ordinal);
            var isQuit = string.Equals(art.ActionId, "quit", StringComparison.Ordinal);
            if (string.Equals(art.ActionId, "resume", StringComparison.Ordinal))
            {
                art.Root.Visible = HasActiveRun && canResume && appearEase > 0.04f;
            }
            else if (isStart)
            {
                // Cleanly yield the velvet tabletop CTA plaque while the 3 save scrolls rest on the tabletop lectern!
                art.Root.Visible = bannerFade > 0.06f && _scrollsOpenBlend < 0.25f;
            }
            else if (isQuit)
            {
                // Keep candle snuffer physically seated through early cloth-lift (04), tucking away cleanly once camera leans forward (05)!
                art.Root.Visible = appearEase > 0.04f && menuPose > 0.72f;
            }
            else
            {
                art.Root.Visible = appearEase > 0.04f;
            }

            if (!art.Root.Visible)
                continue;

            var auditStartHover = isStart && (Match3EffectsController.AuditShroudHoverOverride ?? 0f) > 0.5f;
            var isHovered = string.Equals(_hoveredActionId, art.ActionId, StringComparison.Ordinal) || auditStartHover;
            var isDisabled = string.Equals(art.ActionId, "continue", StringComparison.Ordinal) && !_hasAnySave;
            art.HoverAmount = auditStartHover
                ? 1f
                : Mathf.Lerp(art.HoverAmount, isHovered ? 1f : 0f, MathF.Min(1f, dt * 10f));
            var h = art.HoverAmount;

            // Every physical desk artifact stays truthfully seated at BasePos (ZERO teleporting or sliding across the tabletop!)
            var liftZ = h * (isStart ? 0.24f : 0.22f);
            art.Root.Position = art.BasePos + new Vector3(0f, 0f, liftZ);

            var menuPopScale = Mathf.Clamp((menuPose - 0.14f) / 0.45f, 0f, 1f);
            var appearScale = (isStart || isQuit) ? 1f : (0.85f + 0.15f * menuPopScale);
            art.Root.Scale = Vector3.One * (appearScale * (1f + h * 0.065f));

            // Clean AAA diegetic focus:
            // - At rest (01), display ONLY the hero shroud CTA ("掀开天鹅绒 · 开启新局") so zero floating tag boxes clutter the gold velvet hem;
            //   peripheral desk relics reveal their floating plaques dynamically on mouse hover!
            // - When save scrolls are unfurled (03), keep only the scroll cradle & resume crossbow plaques visible for crisp modal guidance.
            var shroudHoverFocus = (Match3EffectsController.AuditShroudHoverOverride ?? 0f) > 0.5f
                || string.Equals(_hoveredActionId, "start", StringComparison.Ordinal);
            var scrollsFocus = _scrollsExpanded || AuditForceScrollsExpanded || _scrollsOpenBlend > 0.5f;
            // In scroll-archive view (03), keep ONLY the actionable Resume crossbow plaque visible (removes redundant floating tray tag over the crimson hem!)
            var keepInScrollFocus = string.Equals(art.ActionId, "resume", StringComparison.Ordinal);
            var lblA = isStart
                ? bannerFade
                : (shroudHoverFocus
                    ? 0f
                    : (scrollsFocus
                        ? (keepInScrollFocus ? labelAlpha : 0f)
                        : (isHovered ? labelAlpha : 0f)));
            if (art.Nameplate.GetParent() is Node3D plaquePivot)
                plaquePivot.Visible = lblA > 0.06f;

            var baseLblCol = isDisabled
                ? new Color(0.76f, 0.70f, 0.62f, lblA * 0.88f)
                : new Color(0.96f, 0.91f, 0.78f, lblA * 0.96f).Lerp(new Color(1.0f, 0.92f, 0.44f, lblA), h);
            art.Nameplate.Modulate = baseLblCol;
            var outCol = art.Nameplate.OutlineModulate;
            outCol.A = lblA * 0.96f;
            art.Nameplate.OutlineModulate = outCol;
            art.Nameplate.Scale = Vector3.One * (1f + h * 0.09f);

            art.AccentMaterial.EmissionEnergyMultiplier = art.BaseEmission + h * 0.95f;
            if (art.LocalLight is not null && GodotObject.IsInstanceValid(art.LocalLight))
                art.LocalLight.LightEnergy = h * 0.85f * appearEase;

            // Artifact-specific physical animation
            switch (art.ActionId)
            {
                case "start":
                    if (art.AnimPartA is not null && GodotObject.IsInstanceValid(art.AnimPartA))
                    {
                        var pulse = 1f + 0.04f * MathF.Sin(_elapsed * 3.0f) + h * 0.08f;
                        art.AnimPartA.Scale = Vector3.One * pulse;
                    }
                    break;

                case "continue":
                    if (art.AnimPartA is not null && GodotObject.IsInstanceValid(art.AnimPartA))
                    {
                        var openDeg = isDisabled ? 0f : -22f * h;
                        art.AnimPartA.RotationDegrees = new Vector3(0f, openDeg, 0f);
                    }
                    break;

                case "load_toggle":
                    if (art.AnimPartA is not null && GodotObject.IsInstanceValid(art.AnimPartA))
                    {
                        // Physically empty the rolled scroll cradle when the 3 scrolls are unfurled onto the tabletop lectern!
                        art.AnimPartA.Visible = _scrollsOpenBlend < 0.22f;
                    }
                    break;

                case "difficulty":
                    {
                        var silverCol = new Color(0.66f, 0.86f, 1.0f);
                        var bloodCol = new Color(1.0f, 0.22f, 0.28f);
                        var moodCol = silverCol.Lerp(bloodCol, bloodBlend);
                        art.AccentMaterial.AlbedoColor = moodCol;
                        art.AccentMaterial.Emission = moodCol;
                        if (art.LocalLight is not null && GodotObject.IsInstanceValid(art.LocalLight))
                            art.LocalLight.LightColor = moodCol;

                        var spinSpeed = 14f + h * 58f + _astrolabeSpinBoost * 240f;
                        if (art.AnimPartA is not null && GodotObject.IsInstanceValid(art.AnimPartA))
                            art.AnimPartA.RotateZ(Mathf.DegToRad(spinSpeed * dt));
                        if (art.AnimPartB is not null && GodotObject.IsInstanceValid(art.AnimPartB))
                            art.AnimPartB.RotateZ(Mathf.DegToRad(-spinSpeed * 1.45f * dt));
                        break;
                    }

                case "language":
                    if (art.AnimPartA is not null && GodotObject.IsInstanceValid(art.AnimPartA))
                    {
                        var sway = MathF.Sin(_elapsed * 3.2f) * (2.5f + h * 6.5f);
                        var dip = _quillDipTimer > 0f ? MathF.Sin((_quillDipTimer / 0.55f) * MathF.PI) * 26f : 0f;
                        art.AnimPartA.RotationDegrees = new Vector3(dip, sway, 0f);
                    }
                    break;

                case "quit":
                    if (art.AnimPartA is not null && GodotObject.IsInstanceValid(art.AnimPartA))
                    {
                        var snuffT = _quitSnuffTimer >= 0f ? Math.Clamp(_quitSnuffTimer / 0.30f, 0f, 1f) : h * 0.72f;
                        art.AnimPartA.Position = new Vector3(
                            Mathf.Lerp(0f, -0.25f, snuffT),
                            Mathf.Lerp(0f, 0.35f, snuffT),
                            Mathf.Lerp(0f, 0.55f - (_quitSnuffTimer >= 0f ? 0.22f * snuffT : 0f), snuffT));
                        art.AnimPartA.RotationDegrees = new Vector3(0f, 0f, Mathf.Lerp(0f, -18f, snuffT));
                    }
                    break;
            }
        }

        // Update 3 physical wax-sealed save scrolls + their antique-brass gallery hanger rail
        var wantScrolls = (_scrollsExpanded || AuditForceScrollsExpanded) && menuPose > 0.72f;
        var scrollGoal = wantScrolls ? 1f : 0f;
        var prevScrollsOpen = _scrollsOpenBlend > 0.5f;
        _scrollsOpenBlend = AuditForceScrollsExpanded
            ? 1f
            : Mathf.Lerp(_scrollsOpenBlend, scrollGoal, MathF.Min(1f, dt * 8.5f));
        if ((_scrollsOpenBlend > 0.5f) != prevScrollsOpen)
            UpdateWhisperText();
        if (GodotObject.IsInstanceValid(_rig.SaveScrollRail))
        {
            _rig.SaveScrollRail.Visible = _scrollsOpenBlend > 0.08f;
            var railEase = _scrollsOpenBlend * _scrollsOpenBlend * (3f - 2f * _scrollsOpenBlend);
            _rig.SaveScrollRail.Scale = new Vector3(0.35f + 0.65f * railEase, 1f, 1f);
        }

        for (var i = 0; i < _rig.SaveScrolls.Count; i++)
        {
            var scroll = _rig.SaveScrolls[i];
            if (!GodotObject.IsInstanceValid(scroll.Root))
                continue;

            var visible = _scrollsOpenBlend > 0.04f;
            scroll.Root.Visible = visible;
            if (!visible)
                continue;

            var isHovered = string.Equals(_hoveredScrollSlot, scroll.SlotId, StringComparison.Ordinal);
            scroll.HoverAmount = Mathf.Lerp(scroll.HoverAmount, isHovered ? 1f : 0f, MathF.Min(1f, dt * 11f));

            var ease = _scrollsOpenBlend * _scrollsOpenBlend * (3f - 2f * _scrollsOpenBlend);
            var pos = scroll.RestPos.Lerp(scroll.OpenPos, ease);
            pos.Z += scroll.HoverAmount * 0.28f;
            scroll.Root.Position = pos;
            scroll.Root.Scale = Vector3.One * (0.28f + 0.72f * ease + scroll.HoverAmount * 0.08f);
            scroll.SealMaterial.EmissionEnergyMultiplier = (scroll.HasSave ? 0.45f : 0.22f) + scroll.HoverAmount * 0.85f;
        }
    }

    private void UpdateAtmosphericOverlay(float menuPose)
    {
        // Vanish title crest, whisper bar & codex cleanly before t = 0.14 cloth lift so transitions are 100% pure cinema!
        var clothFade = Mathf.Clamp(1f - Match3EffectsController.ClothLiftAmount * 11.5f, 0f, 1f);
        var alpha = Mathf.Clamp((menuPose - 0.25f) / 0.65f, 0f, 1f) * clothFade;
        _overlayRoot.Visible = alpha > 0.01f;
        _overlayRoot.Modulate = new Color(1f, 1f, 1f, alpha);

        if (_codexBackdrop is not null && GodotObject.IsInstanceValid(_codexBackdrop))
        {
            var wantCodex = (_codexOpen || AuditForceCodexOpen) && alpha > 0.5f;
            _codexBackdrop.Visible = wantCodex;
            // Cleanly hide background header & footer banners while the 2-page Blood Pact Grimoire is open!
            if (_titleCard is not null && GodotObject.IsInstanceValid(_titleCard))
                _titleCard.Visible = !wantCodex;
            if (_whisperPanel is not null && GodotObject.IsInstanceValid(_whisperPanel))
                _whisperPanel.Visible = !wantCodex;
            if (_ascDockPanel is not null && GodotObject.IsInstanceValid(_ascDockPanel))
                _ascDockPanel.Visible = !wantCodex;
            if (wantCodex)
                RebuildCodexRows();
        }
    }

    private static ImageTexture CreateTopVignetteTexture()
    {
        const int w = 4;
        const int h = 64;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (var y = 0; y < h; y++)
        {
            var v = y / (float)(h - 1);
            var a = MathF.Pow(1f - v, 1.85f) * 0.72f;
            var col = new Color(0.02f, 0.015f, 0.038f, Math.Clamp(a, 0f, 1f));
            for (var x = 0; x < w; x++)
                img.SetPixel(x, y, col);
        }

        return ImageTexture.CreateFromImage(img);
    }

    private void RefreshSavesCache()
    {
        try
        {
            _cachedSaves = _entry.Context.Persistence.Save.ListSavesWithMetaData()
                .ToDictionary(e => e.SaveId, StringComparer.Ordinal);
        }
        catch (InvalidOperationException)
        {
            _cachedSaves = new Dictionary<string, SaveMetaDataEntry>(StringComparer.Ordinal);
        }

        _hasAnySave = _cachedSaves.Count > 0;
        RefreshScrollLabels();
    }

    private void RefreshLocalizedLabels()
    {
        if (_titleLabel is not null && GodotObject.IsInstanceValid(_titleLabel))
            _titleLabel.Text = Match3Loc.Tr(_lang, "title");
        if (_subtitleLabel is not null && GodotObject.IsInstanceValid(_subtitleLabel))
            _subtitleLabel.Text = Match3Loc.Tr(_lang, "subtitle");

        if (_ascCodexBtn is not null && GodotObject.IsInstanceValid(_ascCodexBtn))
        {
            _ascCodexBtn.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "menu.codex.btn"),
                _ascension);
        }

        if (_rig is not null)
        {
            foreach (var art in _rig.Artifacts)
            {
                if (!GodotObject.IsInstanceValid(art.Nameplate))
                    continue;
                art.Nameplate.Text = art.ActionId switch
                {
                    "start" => Match3Loc.Tr(_lang, "menu.prop.start"),
                    "resume" => Match3Loc.Tr(_lang, "menu.prop.resume"),
                    "continue" => Match3Loc.Tr(_lang, "menu.prop.continue"),
                    "load_toggle" => Match3Loc.Tr(_lang, "menu.prop.load"),
                    "difficulty" => _ascension == 0
                        ? Match3Loc.Tr(_lang, "menu.prop.asc_silver")
                        : string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "menu.prop.asc_blood"), _ascension),
                    "language" => Match3Loc.Tr(_lang, "menu.prop.lang"),
                    "quit" => Match3Loc.Tr(_lang, "menu.prop.quit"),
                    _ => art.ActionId
                };
            }
        }

        RefreshScrollLabels();
        UpdateWhisperText();
        if (_codexOpen || AuditForceCodexOpen)
            RebuildCodexRows();
    }

    private void RefreshScrollLabels()
    {
        if (_rig is null)
            return;

        for (var i = 0; i < _rig.SaveScrolls.Count && i < _manualSlots.Length; i++)
        {
            var scroll = _rig.SaveScrolls[i];
            if (!GodotObject.IsInstanceValid(scroll.Label))
                continue;

            var scrollTitle = Match3Loc.Tr(_lang, $"menu.scroll.{i + 1}");
            var hasSave = _cachedSaves.TryGetValue(scroll.SlotId, out var meta);
            scroll.HasSave = hasSave;
            scroll.Label.Text = scrollTitle;
            if (hasSave && meta is not null)
            {
                var score = meta.MetaData.TryGetValue("match3.score", out var s) ? s : "0";
                var savedAt = meta.MetaData.TryGetValue("match3.saved", out var t) ? t : string.Empty;
                scroll.SubLabel.Text = $"{Match3Loc.Tr(_lang, "hud.score")} {score}" +
                    (string.IsNullOrEmpty(savedAt) ? string.Empty : $"\n{savedAt}");
                scroll.SubLabel.Modulate = new Color(0.20f, 0.075f, 0.025f, 0.96f);
                // Rich sculpted oxblood sealing wax (subtle specular sheen, NEVER flat neon red!)
                scroll.SealMaterial.AlbedoColor = new Color(0.46f, 0.036f, 0.048f);
                scroll.SealMaterial.EmissionEnabled = false;
            }
            else
            {
                scroll.SubLabel.Text = Match3Loc.Tr(_lang, "menu.scroll.unsealed");
                scroll.SubLabel.Modulate = new Color(0.20f, 0.080f, 0.030f, 0.96f);
                scroll.SealMaterial.AlbedoColor = new Color(0.38f, 0.030f, 0.042f);
                scroll.SealMaterial.EmissionEnabled = false;
            }
        }
    }

    private void UpdateWhisperText()
    {
        if (_whisperLabel is null || !GodotObject.IsInstanceValid(_whisperLabel))
            return;

        if (_hoveredScrollSlot is { } slotId)
        {
            var hasSave = _cachedSaves.ContainsKey(slotId);
            _whisperLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, hasSave ? "menu.whisper.scroll_load" : "menu.whisper.scroll_empty"),
                slotId.ToUpperInvariant());
            return;
        }

        if (_hoveredActionId is null && (_scrollsExpanded || AuditForceScrollsExpanded || _scrollsOpenBlend > 0.5f))
        {
            _whisperLabel.Text = Match3Loc.Tr(_lang, "menu.whisper.scrolls_open");
            return;
        }

        _whisperLabel.Text = _hoveredActionId switch
        {
            "start" => Match3Loc.Tr(_lang, "menu.whisper.start"),
            "resume" => Match3Loc.Tr(_lang, "menu.whisper.resume"),
            "continue" => Match3Loc.Tr(_lang, _hasAnySave ? "menu.whisper.continue" : "menu.whisper.continue_empty"),
            "load_toggle" => Match3Loc.Tr(_lang, "menu.whisper.load"),
            "difficulty" => FormatAscensionWhisper(),
            "language" => Match3Loc.Tr(_lang, "menu.whisper.lang"),
            "quit" => Match3Loc.Tr(_lang, "menu.whisper.quit"),
            _ => Match3Loc.Tr(_lang, "menu.whisper.idle")
        };
    }

    private string FormatAscensionWhisper()
    {
        var (name, summary) = Match3Loc.TrAscension(_lang, _ascension);
        return string.Format(
            CultureInfo.InvariantCulture,
            Match3Loc.Tr(_lang, "menu.whisper.asc"),
            _ascension,
            name,
            summary);
    }
}
