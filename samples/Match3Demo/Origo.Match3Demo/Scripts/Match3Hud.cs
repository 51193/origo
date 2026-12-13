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
///     Bilingual (ZH/EN) gameplay HUD and 3D-backed Main Menu overlay.
///     Persists language preference in Origo's <c>SystemBlackboard</c>, drives
///     the Hextech 3-choose-1 augment draft modal, active skill bar (Q/W/E),
///     compact Save/Load controls, and Game Over screen.
/// </summary>
public partial class Match3Hud : CanvasLayer
{
    private static readonly string[] _manualSlots = ["slot_1", "slot_2", "slot_3"];
    private static readonly string[] _skillHotkeys = ["Q", "W", "E"];

    private readonly Match3Entry _entry;
    private readonly Match3InputController _input;

    private Control _hudRoot = null!;
    private Control _inGameGroup = null!;
    private RichTextLabel _topStatsLabel = null!;
    private PanelContainer _targetingPanel = null!;
    private Label _targetingBanner = null!;
    private Button _newRunBtn = null!;
    private Button _autoSaveBtn = null!;
    private Button _menuBtn = null!;
    private VBoxContainer _slotsBox = null!;
    private HBoxContainer _skillBarBox = null!;

    // Main Menu overlay
    private ColorRect _mainMenuOverlay = null!;
    private Label _menuTitleLabel = null!;
    private Label _menuSubLabel = null!;
    private Button _menuResumeBtn = null!;
    private Button _menuStartBtn = null!;
    private Button _menuContinueBtn = null!;
    private Button _menuLoadToggleBtn = null!;
    private VBoxContainer _menuLoadSlotsBox = null!;
    private Button _menuLangBtn = null!;
    private Button _menuQuitBtn = null!;
    private bool _menuLoadExpanded;

    // Augment Draft modal
    private ColorRect _draftOverlay = null!;
    private Label _draftHeaderLabel = null!;
    private HBoxContainer _draftCardsBox = null!;
    private Button _rerollButton = null!;

    // Game Over overlay
    private ColorRect _gameOverOverlay = null!;
    private Label _gameOverTitleLabel = null!;
    private Label _gameOverSubLabel = null!;
    private Label _gameOverSummaryLabel = null!;
    private Button _gameOverRetryBtn = null!;
    private Button _gameOverLoadBtn = null!;

    // Campaign Victory overlay (Wave 15 cleared)
    private ColorRect _victoryOverlay = null!;
    private Label _victoryTitleLabel = null!;
    private Label _victorySubLabel = null!;
    private Label _victorySummaryLabel = null!;
    private Button _victoryEndlessBtn = null!;
    private Button _victoryReplayBtn = null!;

    private double _refreshTimer;
    private string _lang = Match3Loc.LangZh;
    private string _renderedDraftKey = string.Empty;
    private string _renderedSkillsKey = string.Empty;
    private bool _hasActiveRun;

    /// <summary>Creates the HUD bound to <paramref name="entry" /> and <paramref name="input" />.</summary>
    public Match3Hud(Match3Entry entry, Match3InputController input)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(input);
        _entry = entry;
        _input = input;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        LoadLanguagePreference();

        _hudRoot = new Control
        {
            Name = "HudRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = GothicUiTheme.CreateTheme()
        };
        _hudRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_hudRoot);

        _inGameGroup = new Control
        {
            Name = "InGameHud",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _inGameGroup.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _hudRoot.AddChild(_inGameGroup);

        BuildTopBar(_inGameGroup);
        BuildSavePanel(_inGameGroup);
        BuildActiveSkillBar(_inGameGroup);
        BuildTargetingBanner(_inGameGroup);
        BuildDraftOverlay(_hudRoot);
        BuildGameOverOverlay(_hudRoot);
        BuildVictoryOverlay(_hudRoot);
        BuildMainMenuOverlay(_hudRoot);

        ApplyLocalizedStaticLabels();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        UpdateStatsAndModals();

        _refreshTimer += delta;
        if (_refreshTimer >= 0.4)
        {
            _refreshTimer = 0;
            RefreshSlotList();
        }
    }

    private void LoadLanguagePreference()
    {
        var sysBb = _entry.Context.State.Blackboard.SystemBlackboard;
        var (found, savedLang) = sysBb.TryGet<string>(Match3Keys.SystemLangKey);
        if (found && savedLang is not null &&
            (string.Equals(savedLang, Match3Loc.LangEn, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(savedLang, Match3Loc.LangZh, StringComparison.OrdinalIgnoreCase)))
        {
            _lang = savedLang.ToLowerInvariant();
        }
        else
        {
            _lang = Match3Loc.LangZh;
        }
    }

    private void ToggleLanguage()
    {
        _lang = string.Equals(_lang, Match3Loc.LangZh, StringComparison.Ordinal)
            ? Match3Loc.LangEn
            : Match3Loc.LangZh;

        _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemLangKey, _lang);
        _renderedDraftKey = string.Empty;
        _renderedSkillsKey = string.Empty;
        ApplyLocalizedStaticLabels();
        RefreshSlotList();
    }

    private void BuildTopBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        panel.OffsetLeft = 20;
        panel.OffsetTop = 14;
        panel.OffsetRight = 860;
        panel.OffsetBottom = 58;
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.055f, 0.052f, 0.088f, 0.90f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10));
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 9);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        panel.AddChild(margin);

        _topStatsLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _topStatsLabel.AddThemeFontSizeOverride("normal_font_size", 16);
        _topStatsLabel.AddThemeFontSizeOverride("bold_font_size", 16);
        _topStatsLabel.AddThemeColorOverride("default_color", GothicUiTheme.ParchmentIvory);
        margin.AddChild(_topStatsLabel);
    }

    private void BuildSavePanel(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        panel.OffsetLeft = -336;
        panel.OffsetTop = 14;
        panel.OffsetRight = -16;
        panel.OffsetBottom = 286;
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.054f, 0.090f, 0.88f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10));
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

        _newRunBtn = AddButton(actionRow, string.Empty, OnNewGamePressed);
        _autoSaveBtn = AddButton(actionRow, string.Empty, OnAutoSavePressed);
        _menuBtn = AddButton(actionRow, string.Empty, OnReturnToMenuPressed);

        box.AddChild(new HSeparator());

        _slotsBox = new VBoxContainer();
        _slotsBox.AddThemeConstantOverride("separation", 5);
        box.AddChild(_slotsBox);
    }

    private void BuildActiveSkillBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        panel.OffsetLeft = -588;
        panel.OffsetTop = -86;
        panel.OffsetRight = -16;
        panel.OffsetBottom = -14;
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.054f, 0.092f, 0.90f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10));
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 10);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        panel.AddChild(margin);

        _skillBarBox = new HBoxContainer();
        _skillBarBox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(_skillBarBox);
    }

    private void BuildTargetingBanner(Control root)
    {
        _targetingPanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _targetingPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        _targetingPanel.OffsetLeft = 20;
        _targetingPanel.OffsetRight = 680;
        _targetingPanel.OffsetTop = -62;
        _targetingPanel.OffsetBottom = -14;
        _targetingPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.05f, 0.14f, 0.22f, 0.94f),
            new Color(0.42f, 0.92f, 1.0f),
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10,
            shadowColor: new Color(0.20f, 0.65f, 0.95f, 0.35f)));
        root.AddChild(_targetingPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        _targetingPanel.AddChild(margin);

        _targetingBanner = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _targetingBanner.AddThemeFontSizeOverride("font_size", 17);
        _targetingBanner.AddThemeColorOverride("font_color", new Color(0.75f, 0.97f, 1.0f));
        margin.AddChild(_targetingBanner);
    }

    private void BuildMainMenuOverlay(Control root)
    {
        _mainMenuOverlay = new ColorRect
        {
            Name = "MainMenuOverlay",
            Color = new Color(0.025f, 0.020f, 0.045f, 0.78f),
            Visible = true,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _mainMenuOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_mainMenuOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _mainMenuOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(480, 0) };
        card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.055f, 0.052f, 0.092f, 0.96f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 3,
            cornerRadius: 4,
            shadowSize: 22,
            shadowColor: new Color(0.45f, 0.06f, 0.12f, 0.42f)));
        center.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        margin.AddThemeConstantOverride("margin_top", 30);
        margin.AddThemeConstantOverride("margin_bottom", 30);
        card.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        margin.AddChild(box);

        _menuTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_menuTitleLabel, 30, GothicUiTheme.BrightGold);
        box.AddChild(_menuTitleLabel);

        _menuSubLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _menuSubLabel.AddThemeFontSizeOverride("font_size", 14);
        _menuSubLabel.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
        box.AddChild(_menuSubLabel);

        box.AddChild(new HSeparator());

        _menuResumeBtn = AddMenuButton(box, OnResumeRunPressed);
        GothicUiTheme.ApplyCrimsonPrimaryButton(_menuResumeBtn);
        _menuResumeBtn.Visible = false;

        _menuStartBtn = AddMenuButton(box, OnStartNewRunFromMenuPressed);
        GothicUiTheme.ApplyCrimsonPrimaryButton(_menuStartBtn);
        _menuContinueBtn = AddMenuButton(box, OnContinuePressed);
        _menuLoadToggleBtn = AddMenuButton(box, () =>
        {
            _menuLoadExpanded = !_menuLoadExpanded;
            _menuLoadSlotsBox.Visible = _menuLoadExpanded;
            RefreshSlotList();
        });

        _menuLoadSlotsBox = new VBoxContainer { Visible = false };
        _menuLoadSlotsBox.AddThemeConstantOverride("separation", 6);
        box.AddChild(_menuLoadSlotsBox);

        _menuLangBtn = AddMenuButton(box, ToggleLanguage);
        _menuQuitBtn = AddMenuButton(box, () => GetTree().Quit(0));
    }

    private void BuildDraftOverlay(Control root)
    {
        _draftOverlay = new ColorRect
        {
            Name = "AugmentDraftOverlay",
            Color = new Color(0.025f, 0.020f, 0.050f, 0.86f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _draftOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_draftOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _draftOverlay.AddChild(center);

        var wrapper = new VBoxContainer();
        wrapper.AddThemeConstantOverride("separation", 20);
        center.AddChild(wrapper);

        _draftHeaderLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_draftHeaderLabel, 32, GothicUiTheme.BrightGold);
        wrapper.AddChild(_draftHeaderLabel);

        _draftCardsBox = new HBoxContainer();
        _draftCardsBox.AddThemeConstantOverride("separation", 22);
        wrapper.AddChild(_draftCardsBox);

        var footer = new CenterContainer();
        wrapper.AddChild(footer);

        _rerollButton = new Button { CustomMinimumSize = new Vector2(270, 42) };
        _rerollButton.Pressed += OnRerollPressed;
        footer.AddChild(_rerollButton);
    }

    private void BuildGameOverOverlay(Control root)
    {
        _gameOverOverlay = new ColorRect
        {
            Name = "GameOverOverlay",
            Color = new Color(0.04f, 0.01f, 0.02f, 0.84f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _gameOverOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_gameOverOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameOverOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(470, 260) };
        card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.08f, 0.035f, 0.055f, 0.96f),
            GothicUiTheme.BloodCrimson,
            borderWidth: 3,
            cornerRadius: 4,
            shadowSize: 22,
            shadowColor: new Color(0.65f, 0.08f, 0.14f, 0.45f)));
        center.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 30);
        margin.AddThemeConstantOverride("margin_right", 30);
        margin.AddThemeConstantOverride("margin_top", 26);
        margin.AddThemeConstantOverride("margin_bottom", 26);
        card.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        margin.AddChild(box);

        _gameOverTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_gameOverTitleLabel, 34, new Color(0.96f, 0.28f, 0.32f));
        box.AddChild(_gameOverTitleLabel);

        _gameOverSubLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _gameOverSubLabel.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
        box.AddChild(_gameOverSubLabel);

        box.AddChild(new HSeparator());

        _gameOverSummaryLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _gameOverSummaryLabel.AddThemeFontSizeOverride("font_size", 17);
        box.AddChild(_gameOverSummaryLabel);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);

        _gameOverRetryBtn = AddButton(buttons, string.Empty, OnNewGamePressed);
        GothicUiTheme.ApplyCrimsonPrimaryButton(_gameOverRetryBtn);
        _gameOverLoadBtn = AddButton(buttons, string.Empty, OnContinuePressed);
    }

    private void BuildVictoryOverlay(Control root)
    {
        _victoryOverlay = new ColorRect
        {
            Name = "VictoryOverlay",
            Color = new Color(0.03f, 0.025f, 0.055f, 0.84f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _victoryOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_victoryOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _victoryOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(500, 275) };
        card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.085f, 0.068f, 0.12f, 0.96f),
            GothicUiTheme.BrightGold,
            borderWidth: 3,
            cornerRadius: 4,
            shadowSize: 22,
            shadowColor: new Color(0.85f, 0.62f, 0.18f, 0.40f)));
        center.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 30);
        margin.AddThemeConstantOverride("margin_right", 30);
        margin.AddThemeConstantOverride("margin_top", 26);
        margin.AddThemeConstantOverride("margin_bottom", 26);
        card.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        margin.AddChild(box);

        _victoryTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_victoryTitleLabel, 32, GothicUiTheme.BrightGold);
        box.AddChild(_victoryTitleLabel);

        _victorySubLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _victorySubLabel.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
        box.AddChild(_victorySubLabel);

        box.AddChild(new HSeparator());

        _victorySummaryLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _victorySummaryLabel.AddThemeFontSizeOverride("font_size", 17);
        box.AddChild(_victorySummaryLabel);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);

        _victoryEndlessBtn = AddButton(buttons, string.Empty, OnEnterEndlessPressed);
        GothicUiTheme.ApplyCrimsonPrimaryButton(_victoryEndlessBtn);
        _victoryReplayBtn = AddButton(buttons, string.Empty, OnNewGamePressed);
    }

    private void ApplyLocalizedStaticLabels()
    {
        _menuTitleLabel.Text = Match3Loc.Tr(_lang, "title");
        _menuSubLabel.Text = Match3Loc.Tr(_lang, "subtitle");
        _menuResumeBtn.Text = Match3Loc.Tr(_lang, "menu.resume");
        _menuStartBtn.Text = Match3Loc.Tr(_lang, "menu.start");
        _menuContinueBtn.Text = Match3Loc.Tr(_lang, "menu.continue");
        _menuLoadToggleBtn.Text = Match3Loc.Tr(_lang, "menu.load");
        _menuLangBtn.Text = Match3Loc.Tr(_lang, "menu.lang");
        _menuQuitBtn.Text = Match3Loc.Tr(_lang, "menu.quit");

        _newRunBtn.Text = Match3Loc.Tr(_lang, "hud.new_run");
        _autoSaveBtn.Text = Match3Loc.Tr(_lang, "hud.auto_save");
        _menuBtn.Text = Match3Loc.Tr(_lang, "hud.menu");

        _draftHeaderLabel.Text = Match3Loc.Tr(_lang, "draft.header");
        _gameOverTitleLabel.Text = Match3Loc.Tr(_lang, "gameover.title");
        _gameOverSubLabel.Text = Match3Loc.Tr(_lang, "gameover.sub");
        _gameOverRetryBtn.Text = Match3Loc.Tr(_lang, "gameover.retry");
        _gameOverLoadBtn.Text = Match3Loc.Tr(_lang, "gameover.load");
        _victoryTitleLabel.Text = Match3Loc.Tr(_lang, "victory.title");
        _victorySubLabel.Text = Match3Loc.Tr(_lang, "victory.sub");
        _victoryEndlessBtn.Text = Match3Loc.Tr(_lang, "victory.endless");
        _victoryReplayBtn.Text = Match3Loc.Tr(_lang, "victory.replay");
    }

    private void UpdateStatsAndModals()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var hud = session?.FindByName(Match3Keys.HudEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null)
            return;

        var started = battle?.TryGetData<bool>(Match3Keys.BattleStarted).value ?? true;
        var gameOver = battle?.TryGetData<bool>(Match3Keys.BattleGameOver).value ?? false;
        var victory = battle?.TryGetData<bool>(Match3Keys.BattleVictory).value ?? false;
        var endless = battle?.TryGetData<bool>(Match3Keys.BattleEndless).value ?? false;

        _mainMenuOverlay.Visible = !started;
        _inGameGroup.Visible = started;
        _menuResumeBtn.Visible = !started && _hasActiveRun && !gameOver && !victory;

        if (!started)
        {
            _draftOverlay.Visible = false;
            _gameOverOverlay.Visible = false;
            _victoryOverlay.Visible = false;
            return;
        }

        _hasActiveRun = true;

        var score = hud?.TryGetData<int>(Match3Keys.HudObservedScore).value ?? board.GetData<int>(Match3Keys.BoardScore);
        var combo = hud?.TryGetData<int>(Match3Keys.HudObservedCombo).value ?? board.GetData<int>(Match3Keys.BoardCombo);
        var bestCombo = hud?.TryGetData<int>(Match3Keys.HudBestCombo).value ?? board.GetData<int>(Match3Keys.BoardBestCombo);
        var wave = Math.Max(1, battle?.TryGetData<int>(Match3Keys.BattleWave).value ?? 1);
        var kills = battle?.TryGetData<int>(Match3Keys.BattleKills).value ?? 0;
        var nextAugmentKills = battle?.TryGetData<int>(Match3Keys.AugmentsNextKillThreshold).value ?? 2;
        var ownedCount = battle is not null
            ? AugmentCatalog.DeserializeStringList(battle.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value).Count
            : 0;
        var enemies = battle is not null
            ? BattleRules.DeserializeEnemies(battle.TryGetData<string>(Match3Keys.BattleEnemiesJson).value)
            : [];
        var hasBoss = enemies.Exists(static e => e.IsBoss);

        var comboText = combo >= 2
            ? $"  [color=#6e5838]◆[/color]  [color=#ffb84d][b]{Match3Loc.Tr(_lang, "hud.combo")} x{combo}[/b][/color]"
            : string.Empty;
        var waveStr = endless
            ? $"{wave} ({Match3Loc.Tr(_lang, "hud.endless")})"
            : $"{wave}/{Match3Keys.BattleCampaignMaxWave}";
        var bossTag = hasBoss ? $" [color=#ff4d5a][b]{Match3Loc.Tr(_lang, "hud.boss")}[/b][/color]" : string.Empty;
        _topStatsLabel.Text =
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.score")}[/color] [color=#f7d87c][b]{score}[/b][/color]{comboText}  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.wave")}[/color] [color=#f0e6d2][b]{waveStr}[/b][/color]{bossTag}  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.kills")}[/color] [color=#e86a76][b]{kills}[/b][/color]  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.augments")}[/color] [color=#a8d8ff][b]{ownedCount}[/b][/color] [color=#8e8896]({Match3Loc.Tr(_lang, "hud.next")}: {kills}/{nextAugmentKills})[/color]";

        if (_input.PendingTargetSkillId is { } targetingId && AugmentCatalog.Find(targetingId) is { } targetDef)
        {
            var (locName, _, _) = Match3Loc.TrAugment(_lang, targetDef);
            _targetingPanel.Visible = true;
            _targetingBanner.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "hud.aim_banner"),
                locName);
        }
        else
        {
            _targetingPanel.Visible = false;
        }

        var pendingJson = battle?.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value ?? "[]";
        var rerollsLeft = battle?.TryGetData<int>(Match3Keys.AugmentsRerollsLeft).value ?? 0;
        var pendingList = AugmentCatalog.DeserializeStringList(pendingJson);
        _draftOverlay.Visible = !gameOver && pendingList.Count > 0;
        if (_draftOverlay.Visible)
        {
            var draftKey = $"{_lang}|{pendingJson}|{rerollsLeft}";
            if (!string.Equals(draftKey, _renderedDraftKey, StringComparison.Ordinal))
            {
                _renderedDraftKey = draftKey;
                RebuildDraftCards(pendingList, rerollsLeft);
            }
        }
        else
        {
            _renderedDraftKey = string.Empty;
        }

        var skillsJson = battle?.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson).value ?? "[]";
        var skills = AugmentCatalog.DeserializeActiveSkills(skillsJson);
        var skillRenderKey = $"{_lang}|" + string.Join("|", skills.Select(s =>
            $"{s.SkillId}:{MathF.Round(s.CooldownRemaining, 1).ToString(CultureInfo.InvariantCulture)}")) + $"|{_input.PendingTargetSkillId}";
        if (!string.Equals(skillRenderKey, _renderedSkillsKey, StringComparison.Ordinal))
        {
            _renderedSkillsKey = skillRenderKey;
            RebuildActiveSkillBar(skills);
        }

        _gameOverOverlay.Visible = gameOver;
        if (gameOver)
        {
            _gameOverSummaryLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "gameover.summary"),
                score, kills, wave, ownedCount, bestCombo);
        }

        _victoryOverlay.Visible = !gameOver && victory;
        if (victory)
        {
            _victorySummaryLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "gameover.summary"),
                score, kills, wave, ownedCount, bestCombo);
        }
    }

    private void RebuildDraftCards(List<string> choiceIds, int rerollsLeft)
    {
        foreach (var child in _draftCardsBox.GetChildren())
            child.QueueFree();

        foreach (var id in choiceIds)
        {
            var def = AugmentCatalog.Find(id);
            if (def is null)
                continue;

            var (locName, locDesc, locBadge) = Match3Loc.TrAugment(_lang, def);
            var rarityText = Match3Loc.TrRarity(_lang, def.Rarity);
            var (borderColor, bgColor, glowColor) = def.Rarity switch
            {
                AugmentRarity.Prismatic => (new Color(0.84f, 0.42f, 1.0f), new Color(0.11f, 0.055f, 0.16f, 0.97f), new Color(0.68f, 0.22f, 0.95f, 0.38f)),
                AugmentRarity.Gold => (new Color(0.92f, 0.72f, 0.28f), new Color(0.13f, 0.10f, 0.055f, 0.97f), new Color(0.85f, 0.60f, 0.15f, 0.35f)),
                _ => (new Color(0.68f, 0.76f, 0.86f), new Color(0.075f, 0.09f, 0.14f, 0.97f), new Color(0.42f, 0.54f, 0.72f, 0.30f))
            };

            var card = new PanelContainer { CustomMinimumSize = new Vector2(300, 320) };
            card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
                bgColor, borderColor, borderWidth: 3, cornerRadius: 4, shadowSize: 16, shadowColor: glowColor));
            _draftCardsBox.AddChild(card);

            var margin = new MarginContainer();
            margin.AddThemeConstantOverride("margin_left", 18);
            margin.AddThemeConstantOverride("margin_right", 18);
            margin.AddThemeConstantOverride("margin_top", 16);
            margin.AddThemeConstantOverride("margin_bottom", 16);
            card.AddChild(margin);

            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 10);
            margin.AddChild(box);

            var tagText = locBadge is not null ? $"◆ {rarityText}  •  {locBadge} ◆" : $"◆ {rarityText} ◆";
            var rarityLabel = new Label
            {
                Text = tagText,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            rarityLabel.AddThemeFontSizeOverride("font_size", 13);
            rarityLabel.AddThemeColorOverride("font_color", borderColor);
            box.AddChild(rarityLabel);

            var nameLabel = new Label
            {
                Text = locName,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            GothicUiTheme.StyleGildedTitle(nameLabel, 20, GothicUiTheme.ParchmentIvory);
            box.AddChild(nameLabel);

            box.AddChild(new HSeparator());

            var descLabel = new Label
            {
                Text = locDesc,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            descLabel.AddThemeFontSizeOverride("font_size", 15);
            descLabel.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
            box.AddChild(descLabel);

            var capturedId = def.Id;
            var pickBtn = new Button
            {
                Text = Match3Loc.Tr(_lang, "draft.select"),
                CustomMinimumSize = new Vector2(0, 40)
            };
            GothicUiTheme.ApplyCrimsonPrimaryButton(pickBtn);
            pickBtn.Pressed += () => OnAugmentSelected(capturedId);
            box.AddChild(pickBtn);
        }

        _rerollButton.Text = string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "draft.reroll"), rerollsLeft);
        _rerollButton.Disabled = rerollsLeft <= 0;
    }

    private void RebuildActiveSkillBar(List<ActiveSkillSlotState> skills)
    {
        foreach (var child in _skillBarBox.GetChildren())
            child.QueueFree();

        if (skills.Count == 0)
        {
            _skillBarBox.AddChild(new Label
            {
                Text = Match3Loc.Tr(_lang, "hud.skills_hint"),
                VerticalAlignment = VerticalAlignment.Center,
                Modulate = new Color(0.68f, 0.72f, 0.82f)
            });
            return;
        }

        for (var i = 0; i < skills.Count && i < _skillHotkeys.Length; i++)
        {
            var slot = skills[i];
            var def = AugmentCatalog.Find(slot.SkillId);
            var rawName = def is not null ? Match3Loc.TrAugment(_lang, def).Name : slot.SkillId;
            var shortName = rawName
                .Replace("[ACTIVE] ", string.Empty, StringComparison.Ordinal)
                .Replace("【主动】", string.Empty, StringComparison.Ordinal);

            var ready = slot.CooldownRemaining <= 0.05f;
            var aiming = string.Equals(_input.PendingTargetSkillId, slot.SkillId, StringComparison.Ordinal);

            var text = aiming
                ? $"[{_skillHotkeys[i]}] {Match3Loc.Tr(_lang, "hud.aiming")}"
                : (ready
                    ? $"[{_skillHotkeys[i]}] {shortName}\n{Match3Loc.Tr(_lang, "hud.ready")}"
                    : $"[{_skillHotkeys[i]}] {shortName}\n{slot.CooldownRemaining:F1}s");

            var btn = new Button
            {
                Text = text,
                Disabled = !ready,
                CustomMinimumSize = new Vector2(176, 54),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            GothicUiTheme.ApplySkillSlotButton(btn, ready, aiming);

            var capturedIdx = i;
            btn.Pressed += () => _input.TriggerSkillSlot(capturedIdx);
            _skillBarBox.AddChild(btn);
        }
    }

    private void RefreshSlotList()
    {
        foreach (var child in _slotsBox.GetChildren())
            child.QueueFree();
        foreach (var child in _menuLoadSlotsBox.GetChildren())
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

        _menuContinueBtn.Disabled = existing.Count == 0;

        foreach (var slot in _manualSlots)
        {
            var hasSave = existing.TryGetValue(slot, out var meta);
            var summary = hasSave && meta is not null
                ? $"{slot}: {Match3Loc.Tr(_lang, "hud.score")} {GetMeta(meta, "match3.score")}"
                : $"{slot}: {Match3Loc.Tr(_lang, "hud.empty")}";

            // In-game compact slot card
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            _slotsBox.AddChild(card);
            card.AddChild(new Label { Text = summary });

            var buttons = new HBoxContainer();
            buttons.AddThemeConstantOverride("separation", 4);
            card.AddChild(buttons);

            var capturedSlot = slot;
            AddButton(buttons, Match3Loc.Tr(_lang, "hud.save"), () => RequestSave(capturedSlot));
            var loadBtn = AddButton(buttons, Match3Loc.Tr(_lang, "hud.load"), () => RequestLoad(capturedSlot));
            loadBtn.Disabled = !hasSave;
            var delBtn = AddButton(buttons, Match3Loc.Tr(_lang, "hud.del"), () => RequestDelete(capturedSlot));
            delBtn.Disabled = !hasSave;

            // Main Menu load slot row
            var menuLoadBtn = new Button
            {
                Text = $"{Match3Loc.Tr(_lang, "hud.load")} {summary}",
                Disabled = !hasSave,
                CustomMinimumSize = new Vector2(0, 34)
            };
            menuLoadBtn.Pressed += () => RequestLoad(capturedSlot);
            _menuLoadSlotsBox.AddChild(menuLoadBtn);
        }
    }

    private void OnStartNewRunFromMenuPressed()
    {
        _menuLoadExpanded = false;
        _menuLoadSlotsBox.Visible = false;
        if (!_hasActiveRun)
        {
            var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
            battle?.InvokeStrategy(Match3Keys.BattleStartActive);
            return;
        }

        OnNewGamePressed();
    }

    private void OnResumeRunPressed()
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleStartActive);
    }

    private void OnEnterEndlessPressed()
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleEnterEndlessActive);
    }

    private void OnReturnToMenuPressed()
    {
        _input.CancelTargeting();
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleReturnMenuActive);
        RefreshSlotList();
    }

    private void OnAugmentSelected(string augmentId)
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(augmentId)));
    }

    private void OnRerollPressed()
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.AugmentRerollActive);
    }

    private void OnNewGamePressed()
    {
        _input.CancelTargeting();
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
        _input.CancelTargeting();
        _ = _entry.Context.Persistence.Lifecycle.RequestContinueGame();
    }

    private void RequestSave(string slotId)
    {
        _entry.Context.Persistence.Save.RequestSaveGame(slotId);
        RefreshSlotList();
    }

    private void RequestLoad(string slotId)
    {
        _input.CancelTargeting();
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

    private static Button AddMenuButton(Container parent, Action onPressed)
    {
        var btn = new Button { CustomMinimumSize = new Vector2(0, 42) };
        btn.Pressed += onPressed;
        parent.AddChild(btn);
        return btn;
    }

    private static string GetMeta(SaveMetaDataEntry entry, string key) =>
        entry.MetaData.TryGetValue(key, out var val) ? val : "?";
}
