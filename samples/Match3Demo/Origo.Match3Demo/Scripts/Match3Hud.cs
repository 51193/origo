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
    private Button _slotsToggleBtn = null!;
    private Button _menuBtn = null!;
    private PanelContainer _savePanel = null!;
    private Control _slotsDivider = null!;
    private VBoxContainer _slotsBox = null!;
    private bool _slotsExpanded;
    private HBoxContainer _skillBarBox = null!;
    private RichTextLabel _synergyBarLabel = null!;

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

    // Augment Draft modal (with per-slot independent rerolls)
    private ColorRect _draftOverlay = null!;
    private Label _draftHeaderLabel = null!;
    private HBoxContainer _draftCardsBox = null!;

    // Blood-Moon Black Market Shop modal
    private ColorRect _shopOverlay = null!;
    private Label _shopTitleLabel = null!;
    private Label _shopGoldLabel = null!;
    private Label _shopRewardLabel = null!;
    private HBoxContainer _shopEvolveBox = null!;
    private HBoxContainer _shopOffersBox = null!;
    private RichTextLabel _shopLoadoutLabel = null!;
    private HBoxContainer _shopMercsBox = null!;
    private Button _shopRerollBtn = null!;
    private Button _shopNextBtn = null!;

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
    private string _renderedShopKey = string.Empty;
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
        BuildMercSynergyBar(_inGameGroup);
        BuildTargetingBanner(_inGameGroup);
        BuildShopOverlay(_hudRoot);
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
        _renderedShopKey = string.Empty;
        _renderedSkillsKey = string.Empty;
        ApplyLocalizedStaticLabels();
        RefreshSlotList();
    }

    private void BuildTopBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        panel.OffsetLeft = 18;
        panel.OffsetTop = 10;
        panel.OffsetRight = 760;
        panel.OffsetBottom = 50;
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.055f, 0.052f, 0.088f, 0.90f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10));
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 7);
        margin.AddThemeConstantOverride("margin_bottom", 7);
        panel.AddChild(margin);

        _topStatsLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _topStatsLabel.AddThemeFontSizeOverride("normal_font_size", 15);
        _topStatsLabel.AddThemeFontSizeOverride("bold_font_size", 15);
        _topStatsLabel.AddThemeColorOverride("default_color", GothicUiTheme.ParchmentIvory);
        margin.AddChild(_topStatsLabel);
    }

    private void BuildSavePanel(Control root)
    {
        _savePanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        _savePanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _savePanel.OffsetLeft = -392;
        _savePanel.OffsetTop = 10;
        _savePanel.OffsetRight = -16;
        _savePanel.OffsetBottom = 52;
        _savePanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.054f, 0.090f, 0.88f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10));
        root.AddChild(_savePanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 10);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        _savePanel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        margin.AddChild(box);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(actionRow);

        _newRunBtn = AddButton(actionRow, string.Empty, OnNewGamePressed);
        _autoSaveBtn = AddButton(actionRow, string.Empty, OnAutoSavePressed);
        _slotsToggleBtn = AddButton(actionRow, "▾", OnToggleSlotsPressed);
        _menuBtn = AddButton(actionRow, string.Empty, OnReturnToMenuPressed);

        _slotsDivider = new HSeparator { Visible = false };
        box.AddChild(_slotsDivider);

        _slotsBox = new VBoxContainer { Visible = false };
        _slotsBox.AddThemeConstantOverride("separation", 5);
        box.AddChild(_slotsBox);
    }

    private void OnToggleSlotsPressed()
    {
        _slotsExpanded = !_slotsExpanded;
        _slotsDivider.Visible = _slotsExpanded;
        _slotsBox.Visible = _slotsExpanded;
        _savePanel.OffsetBottom = _slotsExpanded ? 268 : 52;
        _slotsToggleBtn.Text = _slotsExpanded ? "▴" : "▾";
    }

    private void BuildActiveSkillBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        panel.OffsetLeft = 18;
        panel.OffsetTop = -74;
        panel.OffsetRight = 560;
        panel.OffsetBottom = -10;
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
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        panel.AddChild(margin);

        _skillBarBox = new HBoxContainer();
        _skillBarBox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(_skillBarBox);
    }

    private void BuildMercSynergyBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        panel.OffsetLeft = -620;
        panel.OffsetTop = -52;
        panel.OffsetRight = -16;
        panel.OffsetBottom = -10;
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.054f, 0.092f, 0.88f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 3,
            shadowSize: 10));
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        panel.AddChild(margin);

        _synergyBarLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _synergyBarLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        _synergyBarLabel.AddThemeFontSizeOverride("bold_font_size", 14);
        _synergyBarLabel.AddThemeColorOverride("default_color", GothicUiTheme.ParchmentIvory);
        margin.AddChild(_synergyBarLabel);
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

    private void BuildShopOverlay(Control root)
    {
        _shopOverlay = new ColorRect
        {
            Name = "BlackMarketShopOverlay",
            Color = new Color(0.02f, 0.018f, 0.042f, 0.88f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _shopOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_shopOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _shopOverlay.AddChild(center);

        var frame = new PanelContainer { CustomMinimumSize = new Vector2(1120, 0) };
        frame.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.055f, 0.050f, 0.088f, 0.97f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 3,
            cornerRadius: 4,
            shadowSize: 24,
            shadowColor: new Color(0.50f, 0.12f, 0.16f, 0.40f)));
        center.AddChild(frame);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_top", 20);
        margin.AddThemeConstantOverride("margin_bottom", 20);
        frame.AddChild(margin);

        var rootBox = new VBoxContainer();
        rootBox.AddThemeConstantOverride("separation", 12);
        margin.AddChild(rootBox);

        var headerRow = new HBoxContainer();
        rootBox.AddChild(headerRow);

        _shopTitleLabel = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        GothicUiTheme.StyleGildedTitle(_shopTitleLabel, 26, GothicUiTheme.BrightGold);
        headerRow.AddChild(_shopTitleLabel);

        _shopGoldLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        GothicUiTheme.StyleGildedTitle(_shopGoldLabel, 24, new Color(1.0f, 0.84f, 0.30f));
        headerRow.AddChild(_shopGoldLabel);

        _shopRewardLabel = new Label();
        _shopRewardLabel.AddThemeFontSizeOverride("font_size", 14);
        _shopRewardLabel.AddThemeColorOverride("font_color", new Color(0.86f, 0.82f, 0.70f));
        rootBox.AddChild(_shopRewardLabel);

        _shopEvolveBox = new HBoxContainer { Visible = false };
        _shopEvolveBox.AddThemeConstantOverride("separation", 10);
        rootBox.AddChild(_shopEvolveBox);

        rootBox.AddChild(new HSeparator());

        _shopOffersBox = new HBoxContainer();
        _shopOffersBox.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(_shopOffersBox);

        rootBox.AddChild(new HSeparator());

        _shopLoadoutLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false
        };
        _shopLoadoutLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        rootBox.AddChild(_shopLoadoutLabel);

        _shopMercsBox = new HBoxContainer();
        _shopMercsBox.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(_shopMercsBox);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 16);
        rootBox.AddChild(footer);

        _shopRerollBtn = new Button { CustomMinimumSize = new Vector2(220, 42) };
        _shopRerollBtn.Pressed += OnShopRerollPressed;
        footer.AddChild(_shopRerollBtn);

        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        footer.AddChild(spacer);

        _shopNextBtn = new Button { CustomMinimumSize = new Vector2(240, 44) };
        GothicUiTheme.ApplyCrimsonPrimaryButton(_shopNextBtn);
        _shopNextBtn.Pressed += OnShopNextStagePressed;
        footer.AddChild(_shopNextBtn);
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
        _draftCardsBox.AddThemeConstantOverride("separation", 18);
        wrapper.AddChild(_draftCardsBox);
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
        _shopTitleLabel.Text = Match3Loc.Tr(_lang, "shop.title");
        _shopNextBtn.Text = Match3Loc.Tr(_lang, "shop.next_stage");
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
            _shopOverlay.Visible = false;
            _draftOverlay.Visible = false;
            _gameOverOverlay.Visible = false;
            _victoryOverlay.Visible = false;
            return;
        }

        _hasActiveRun = true;

        var score = hud?.TryGetData<int>(Match3Keys.HudObservedScore).value ?? board.GetData<int>(Match3Keys.BoardScore);
        var combo = hud?.TryGetData<int>(Match3Keys.HudObservedCombo).value ?? board.GetData<int>(Match3Keys.BoardCombo);
        var bestCombo = hud?.TryGetData<int>(Match3Keys.HudBestCombo).value ?? board.GetData<int>(Match3Keys.BoardBestCombo);
        var stage = Math.Max(1, battle?.TryGetData<int>(Match3Keys.BattleStage).value ?? 1);
        var kills = battle?.TryGetData<int>(Match3Keys.BattleKills).value ?? 0;
        var sanctumHp = battle?.TryGetData<int>(Match3Keys.BattleSanctumHp).value ?? Match3Keys.BattleDefaultSanctumHp;
        var sanctumMaxHp = Math.Max(1, battle?.TryGetData<int>(Match3Keys.BattleSanctumMaxHp).value ?? Match3Keys.BattleDefaultSanctumHp);
        var gold = battle?.TryGetData<int>(Match3Keys.BattleGold).value ?? 0;
        var ownedCount = battle is not null
            ? AugmentCatalog.DeserializeStringList(battle.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value).Count
            : 0;
        var enemies = battle is not null
            ? BattleRules.DeserializeEnemies(battle.TryGetData<string>(Match3Keys.BattleEnemiesJson).value)
            : [];
        var hasBoss = enemies.Exists(static e => e.IsBoss);

        var (chap, sub) = BattleRules.FormatStage(stage);
        var stageStr = endless
            ? $"{chap}-{sub} ({Match3Loc.Tr(_lang, "hud.endless")})"
            : $"{chap}-{sub}";
        var comboText = combo >= 2
            ? $"  [color=#6e5838]◆[/color]  [color=#ffb84d][b]{Match3Loc.Tr(_lang, "hud.combo")} x{combo}[/b][/color]"
            : string.Empty;
        var bossTag = hasBoss ? $" [color=#ff4d5a][b]{Match3Loc.Tr(_lang, "hud.boss")}[/b][/color]" : string.Empty;
        var shieldColor = sanctumHp <= 2 ? "#ff4d5a" : "#7cd4ff";
        _topStatsLabel.Text =
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.stage")}[/color] [color=#f0e6d2][b]{stageStr}[/b][/color]{bossTag}  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.sanctum")}[/color] [color={shieldColor}][b]♥ {sanctumHp}/{sanctumMaxHp}[/b][/color]  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.gold")}[/color] [color=#f7d87c][b]{gold}g[/b][/color]  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.score")}[/color] [color=#f7d87c][b]{score}[/b][/color]{comboText}  [color=#6e5838]◆[/color]  " +
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.kills")}[/color] [color=#e86a76][b]{kills}[/b][/color]";

        if (battle is not null)
        {
            var mercs = ArsenalCatalog.DeserializeMercenaries(battle.TryGetData<string>(Match3Keys.BattleMercenariesJson).value);
            if (mercs.Count == 0)
            {
                _synergyBarLabel.Text = string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
                    ? "[color=#968a78]Squad: Hunter (Any Gem)  •  Hire Gothic Mercenaries in the Shop![/color]"
                    : "[color=#968a78]圣坛守卫：猎魔人（任意消除驱动） •  通关后可在黑市雇佣宝石联动佣兵[/color]";
            }
            else
            {
                var parts = new List<string>(mercs.Count + 1);
                foreach (var m in mercs)
                {
                    var mDef = ArsenalCatalog.FindMercenary(m.Id);
                    var (mName, _) = mDef is not null ? Match3Loc.TrArsenal(_lang, mDef.Id, mDef.Name, mDef.Description) : (m.Id, string.Empty);
                    var colorHex = m.Id switch
                    {
                        "merc_whip" => "#ff5c66",
                        "merc_crossbow" => "#5cb8ff",
                        "merc_nun" => "#4de68a",
                        _ => "#ffd24d"
                    };
                    parts.Add($"[color={colorHex}]●[/color] [color=#f0e6d2]{mName}[/color][color=#c9a255]★{m.Star}[/color]");
                }

                var burstLabel = string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
                    ? "[color=#c87dff]● Purple: All Burst![/color]"
                    : "[color=#c87dff]● 紫晶:全队爆发[/color]";
                parts.Add(burstLabel);
                _synergyBarLabel.Text = string.Join("  ", parts);
            }
        }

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

        // Hextech Augment Draft (renders ABOVE shop when both open on Boss clears)
        var pendingJson = battle?.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value ?? "[]";
        var slotRerollsJson = battle?.TryGetData<string>(Match3Keys.AugmentsSlotRerollsJson).value ?? "[]";
        var pendingList = AugmentCatalog.DeserializeStringList(pendingJson);
        var slotRerolls = AugmentCatalog.DeserializeIntList(slotRerollsJson);
        _draftOverlay.Visible = !gameOver && !victory && pendingList.Count > 0;
        if (_draftOverlay.Visible)
        {
            var draftKey = $"{_lang}|{pendingJson}|{slotRerollsJson}";
            if (!string.Equals(draftKey, _renderedDraftKey, StringComparison.Ordinal))
            {
                _renderedDraftKey = draftKey;
                RebuildDraftCards(pendingList, slotRerolls);
            }
        }
        else
        {
            _renderedDraftKey = string.Empty;
        }

        // Blood-Moon Black Market Shop (shown between stages once draft is resolved)
        var shopOpen = battle?.TryGetData<bool>(Match3Keys.BattleShopOpen).value ?? false;
        _shopOverlay.Visible = !gameOver && !victory && shopOpen && !_draftOverlay.Visible;
        if (_shopOverlay.Visible && battle is not null)
        {
            var offersJson = battle.TryGetData<string>(Match3Keys.BattleShopOffersJson).value ?? "[]";
            var weaponsJson = battle.TryGetData<string>(Match3Keys.BattleWeaponsJson).value ?? "[]";
            var accJson = battle.TryGetData<string>(Match3Keys.BattleAccessoriesJson).value ?? "[]";
            var mercsJson = battle.TryGetData<string>(Match3Keys.BattleMercenariesJson).value ?? "[]";
            var rewardJson = battle.TryGetData<string>(Match3Keys.BattleLastRewardJson).value ?? string.Empty;
            var rerollCost = battle.TryGetData<int>(Match3Keys.BattleShopRerollCost).value;
            var freeRerolls = battle.TryGetData<int>(Match3Keys.BattleShopFreeRerolls).value;

            var shopKey = $"{_lang}|{gold}|{sanctumHp}/{sanctumMaxHp}|{offersJson}|{weaponsJson}|{accJson}|{mercsJson}|{rerollCost}|{freeRerolls}|{rewardJson}";
            if (!string.Equals(shopKey, _renderedShopKey, StringComparison.Ordinal))
            {
                _renderedShopKey = shopKey;
                RebuildShopUi(battle, gold, sanctumHp, sanctumMaxHp, offersJson, weaponsJson, accJson, mercsJson, rewardJson, rerollCost, freeRerolls);
            }
        }
        else
        {
            _renderedShopKey = string.Empty;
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
                score, kills, stage, ownedCount, bestCombo);
        }

        _victoryOverlay.Visible = !gameOver && victory;
        if (victory)
        {
            _victorySummaryLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "gameover.summary"),
                score, kills, stage, ownedCount, bestCombo);
        }
    }

    private void RebuildDraftCards(List<string> choiceIds, List<int> slotRerolls)
    {
        foreach (var child in _draftCardsBox.GetChildren())
            child.QueueFree();

        var cardWidth = choiceIds.Count >= 4 ? 255 : 295;

        for (var i = 0; i < choiceIds.Count; i++)
        {
            var id = choiceIds[i];
            var def = AugmentCatalog.Find(id);
            if (def is null)
                continue;

            var rerollsForSlot = i < slotRerolls.Count ? slotRerolls[i] : 0;
            var (locName, locDesc, locBadge) = Match3Loc.TrAugment(_lang, def);
            var rarityText = Match3Loc.TrRarity(_lang, def.Rarity);
            var (borderColor, bgColor, glowColor) = def.Rarity switch
            {
                AugmentRarity.Prismatic => (new Color(0.84f, 0.42f, 1.0f), new Color(0.11f, 0.055f, 0.16f, 0.97f), new Color(0.68f, 0.22f, 0.95f, 0.38f)),
                AugmentRarity.Gold => (new Color(0.92f, 0.72f, 0.28f), new Color(0.13f, 0.10f, 0.055f, 0.97f), new Color(0.85f, 0.60f, 0.15f, 0.35f)),
                _ => (new Color(0.68f, 0.76f, 0.86f), new Color(0.075f, 0.09f, 0.14f, 0.97f), new Color(0.42f, 0.54f, 0.72f, 0.30f))
            };

            var card = new PanelContainer { CustomMinimumSize = new Vector2(cardWidth, 345) };
            card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
                bgColor, borderColor, borderWidth: 3, cornerRadius: 4, shadowSize: 16, shadowColor: glowColor));
            _draftCardsBox.AddChild(card);

            var margin = new MarginContainer();
            margin.AddThemeConstantOverride("margin_left", 16);
            margin.AddThemeConstantOverride("margin_right", 16);
            margin.AddThemeConstantOverride("margin_top", 14);
            margin.AddThemeConstantOverride("margin_bottom", 14);
            card.AddChild(margin);

            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 9);
            margin.AddChild(box);

            var tagText = locBadge is not null ? $"◆ {rarityText}  •  {locBadge} ◆" : $"◆ {rarityText} ◆";
            var rarityLabel = new Label { Text = tagText, HorizontalAlignment = HorizontalAlignment.Center };
            rarityLabel.AddThemeFontSizeOverride("font_size", 13);
            rarityLabel.AddThemeColorOverride("font_color", borderColor);
            box.AddChild(rarityLabel);

            var nameLabel = new Label
            {
                Text = locName,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            GothicUiTheme.StyleGildedTitle(nameLabel, 19, GothicUiTheme.ParchmentIvory);
            box.AddChild(nameLabel);

            box.AddChild(new HSeparator());

            var descLabel = new Label
            {
                Text = locDesc,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            descLabel.AddThemeFontSizeOverride("font_size", 14);
            descLabel.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
            box.AddChild(descLabel);

            var capturedId = def.Id;
            var pickBtn = new Button
            {
                Text = Match3Loc.Tr(_lang, "draft.select"),
                CustomMinimumSize = new Vector2(0, 38)
            };
            GothicUiTheme.ApplyCrimsonPrimaryButton(pickBtn);
            pickBtn.Pressed += () => OnAugmentSelected(capturedId);
            box.AddChild(pickBtn);

            // Per-slot independent reroll button (resets fresh every draft, greys out once used!)
            var capturedSlot = i;
            var slotRerollBtn = new Button
            {
                Text = rerollsForSlot > 0
                    ? string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "draft.slot_reroll"), rerollsForSlot)
                    : Match3Loc.Tr(_lang, "draft.slot_used"),
                Disabled = rerollsForSlot <= 0,
                CustomMinimumSize = new Vector2(0, 32)
            };
            slotRerollBtn.Pressed += () => OnSlotRerollPressed(capturedSlot);
            box.AddChild(slotRerollBtn);
        }
    }

    private void RebuildShopUi(
        Origo.Core.Abstractions.Entity.ISndEntity battle,
        int gold,
        int sanctumHp,
        int sanctumMaxHp,
        string offersJson,
        string weaponsJson,
        string accJson,
        string mercsJson,
        string rewardJson,
        int rerollCost,
        int freeRerolls)
    {
        _shopGoldLabel.Text = $"⚜ {gold}g";

        var reward = ArsenalCatalog.DeserializeReward(rewardJson);
        _shopRewardLabel.Text = reward is not null
            ? string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "shop.reward"),
                reward.ClearedStage, reward.BaseBounty, reward.ScoreBonus, reward.NoHitBonus, reward.InterestBonus, reward.TotalEarned)
            : string.Empty;

        var weapons = ArsenalCatalog.DeserializeWeapons(weaponsJson);
        var accessories = AugmentCatalog.DeserializeStringList(accJson);
        var mercs = ArsenalCatalog.DeserializeMercenaries(mercsJson);
        var offers = ArsenalCatalog.DeserializeShopOffers(offersJson);
        var stats = BoardStateHelper.GetAugmentStats(battle);

        // 1. Blood-Moon Forge Evolution Bar (highlights any weapon ready for Vampire-Survivors evolution!)
        foreach (var child in _shopEvolveBox.GetChildren())
            child.QueueFree();
        var anyEvolvable = false;
        foreach (var w in weapons)
        {
            if (!ArsenalCatalog.CanEvolve(w, accessories, stats.WeaponEvolveLevel))
                continue;
            var wDef = ArsenalCatalog.FindWeapon(w.Id);
            if (wDef is null)
                continue;

            anyEvolvable = true;
            var (baseName, _) = Match3Loc.TrArsenal(_lang, wDef.Id, wDef.Name, wDef.Description, evolved: false);
            var (evoName, _) = Match3Loc.TrArsenal(_lang, wDef.Id, wDef.EvolvedName, wDef.EvolvedDescription, evolved: true);
            var evoBtn = new Button
            {
                Text = string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "shop.evolve"), baseName, evoName),
                CustomMinimumSize = new Vector2(0, 40),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            GothicUiTheme.ApplyCrimsonPrimaryButton(evoBtn);
            var capturedWId = w.Id;
            evoBtn.Pressed += () => OnShopEvolvePressed(capturedWId);
            _shopEvolveBox.AddChild(evoBtn);
        }

        _shopEvolveBox.Visible = anyEvolvable;

        // 2. Categorized 4-section Black Market Shop shelf:
        //    [Weapons (2)] | [Relic Accessory (1)] | [Mercenary (1)] | [Supply & Scroll (1)]
        foreach (var child in _shopOffersBox.GetChildren())
            child.QueueFree();

        (string SectionKey, Color SectionColor, int StartIdx, int Count)[] sections =
        [
            ("shop.sec.weapons", new Color(0.92f, 0.72f, 0.30f), 0, 2),
            ("shop.sec.relic", new Color(0.55f, 0.80f, 1.0f), 2, 1),
            ("shop.sec.merc", new Color(0.88f, 0.42f, 0.56f), 3, 1),
            ("shop.sec.supply", new Color(0.76f, 0.56f, 1.0f), 4, 1)
        ];

        foreach (var (secKey, secColor, startIdx, count) in sections)
        {
            var secPanel = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = count
            };
            secPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
                new Color(0.042f, 0.044f, 0.072f, 0.88f),
                new Color(secColor.R, secColor.G, secColor.B, 0.45f),
                borderWidth: 1, cornerRadius: 4, shadowSize: 4));
            _shopOffersBox.AddChild(secPanel);

            var secMargin = new MarginContainer();
            secMargin.AddThemeConstantOverride("margin_left", 8);
            secMargin.AddThemeConstantOverride("margin_right", 8);
            secMargin.AddThemeConstantOverride("margin_top", 8);
            secMargin.AddThemeConstantOverride("margin_bottom", 8);
            secPanel.AddChild(secMargin);

            var secBox = new VBoxContainer();
            secBox.AddThemeConstantOverride("separation", 8);
            secMargin.AddChild(secBox);

            var secHeader = new Label { Text = Match3Loc.Tr(_lang, secKey), HorizontalAlignment = HorizontalAlignment.Center };
            secHeader.AddThemeFontSizeOverride("font_size", 14);
            secHeader.AddThemeColorOverride("font_color", secColor);
            secBox.AddChild(secHeader);

            var cardsRow = new HBoxContainer();
            cardsRow.AddThemeConstantOverride("separation", 8);
            secBox.AddChild(cardsRow);

            for (var i = startIdx; i < startIdx + count && i < offers.Count; i++)
            {
                var offer = offers[i];
                var (_, title, desc, borderColor, isPairHint) = DescribeOffer(offer, weapons, accessories, mercs);

                var card = new PanelContainer { CustomMinimumSize = new Vector2(188, 212), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
                    offer.Purchased ? new Color(0.04f, 0.04f, 0.06f, 0.72f) : new Color(0.085f, 0.082f, 0.132f, 0.96f),
                    offer.Purchased ? new Color(0.24f, 0.23f, 0.28f) : (isPairHint ? GothicUiTheme.BrightGold : borderColor),
                    borderWidth: 2, cornerRadius: 4, shadowSize: 6));
                cardsRow.AddChild(card);

                var m = new MarginContainer();
                m.AddThemeConstantOverride("margin_left", 10);
                m.AddThemeConstantOverride("margin_right", 10);
                m.AddThemeConstantOverride("margin_top", 10);
                m.AddThemeConstantOverride("margin_bottom", 10);
                card.AddChild(m);

                var box = new VBoxContainer();
                box.AddThemeConstantOverride("separation", 6);
                m.AddChild(box);

                if (isPairHint)
                {
                    var pLbl = new Label { Text = Match3Loc.Tr(_lang, "shop.pair_hint"), HorizontalAlignment = HorizontalAlignment.Center };
                    pLbl.AddThemeFontSizeOverride("font_size", 12);
                    pLbl.AddThemeColorOverride("font_color", GothicUiTheme.BrightGold);
                    box.AddChild(pLbl);
                }

                var tLbl = new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
                tLbl.AddThemeFontSizeOverride("font_size", 16);
                tLbl.AddThemeColorOverride("font_color", GothicUiTheme.ParchmentIvory);
                box.AddChild(tLbl);

                var dLbl = new Label
                {
                    Text = desc,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    SizeFlagsVertical = Control.SizeFlags.ExpandFill
                };
                dLbl.AddThemeFontSizeOverride("font_size", 13);
                dLbl.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
                box.AddChild(dLbl);

                var capturedIdx = i;
                var canBuy = !offer.Purchased && gold >= offer.Cost && (offer.Kind != ShopOfferKind.SanctumHeal || sanctumHp < sanctumMaxHp);
                var buyBtn = new Button
                {
                    Text = offer.Purchased
                        ? Match3Loc.Tr(_lang, "shop.sold")
                        : string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "shop.buy"), offer.Cost),
                    Disabled = !canBuy,
                    CustomMinimumSize = new Vector2(0, 34)
                };
                if (canBuy)
                    GothicUiTheme.ApplyCrimsonPrimaryButton(buyBtn);
                buyBtn.Pressed += () => OnShopBuyPressed(capturedIdx);
                box.AddChild(buyBtn);

                var lockBtn = new Button
                {
                    Text = offer.Locked ? $"🔒 {Match3Loc.Tr(_lang, "shop.locked")}" : Match3Loc.Tr(_lang, "shop.lock"),
                    Disabled = offer.Purchased,
                    CustomMinimumSize = new Vector2(0, 26)
                };
                lockBtn.Pressed += () => OnShopToggleLockPressed(capturedIdx);
                box.AddChild(lockBtn);
            }
        }

        // 3. Current Loadout summary + clickable Mercenary 2D wing formation buttons
        var weaponTags = weapons.Select(w =>
        {
            var d = ArsenalCatalog.FindWeapon(w.Id);
            if (d is null)
                return w.Id;
            var (n, _) = Match3Loc.TrArsenal(_lang, d.Id, w.Evolved ? d.EvolvedName : d.Name, d.Description, w.Evolved);
            return w.Evolved ? $"[color=#ffd55a]🌟{n}[/color]" : $"{n} Lv.{w.Level}";
        });
        var accTags = accessories.Select(aId =>
        {
            var d = ArsenalCatalog.FindAccessory(aId);
            return d is null ? aId : Match3Loc.TrArsenal(_lang, d.Id, d.Name, d.Description).Name;
        });
        _shopLoadoutLabel.Text =
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "shop.roster")}:[/color] {string.Join("  |  ", weaponTags)}" +
            (accessories.Count > 0 ? $"   [color=#6e5838]◆[/color]   [color=#9ec5ff]{string.Join(", ", accTags)}[/color]" : string.Empty);

        foreach (var child in _shopMercsBox.GetChildren())
            child.QueueFree();
        if (mercs.Count > 0)
        {
            var hint = new Label { Text = Match3Loc.Tr(_lang, "shop.mercs_hint"), VerticalAlignment = VerticalAlignment.Center };
            hint.AddThemeFontSizeOverride("font_size", 13);
            hint.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
            _shopMercsBox.AddChild(hint);

            for (var i = 0; i < mercs.Count; i++)
            {
                var mState = mercs[i];
                var mDef = ArsenalCatalog.FindMercenary(mState.Id);
                var mName = mDef is not null ? Match3Loc.TrArsenal(_lang, mDef.Id, mDef.Name, mDef.Description).Name : mState.Id;
                var wingKey = mState.WingSlot switch { > 0 => "wing.top", < 0 => "wing.bot", _ => "wing.mid" };
                var stars = new string('★', mState.Star);
                var mBtn = new Button { Text = $"{mName} {stars} [{Match3Loc.Tr(_lang, wingKey)}]", CustomMinimumSize = new Vector2(0, 32) };
                var capturedMercIdx = i;
                mBtn.Pressed += () => OnShopCycleMercWingPressed(capturedMercIdx);
                _shopMercsBox.AddChild(mBtn);
            }
        }

        // 4. Footer reroll button
        _shopRerollBtn.Text = freeRerolls > 0
            ? string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "shop.reroll_free"), freeRerolls)
            : string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "shop.reroll"), rerollCost);
        _shopRerollBtn.Disabled = freeRerolls <= 0 && gold < rerollCost;
    }

    private (string KindLabel, string Title, string Desc, Color Border, bool PairHint) DescribeOffer(
        ShopOfferState offer,
        List<OwnedWeaponState> weapons,
        List<string> accessories,
        List<OwnedMercenaryState> mercs)
    {
        switch (offer.Kind)
        {
            case ShopOfferKind.Weapon:
                var wDef = ArsenalCatalog.FindWeapon(offer.ItemId);
                if (wDef is null)
                    return ("WEAPON", offer.ItemId, string.Empty, GothicUiTheme.AntiqueBronze, false);
                var ownedW = weapons.Find(w => string.Equals(w.Id, wDef.Id, StringComparison.Ordinal));
                var (wName, wDesc) = Match3Loc.TrArsenal(_lang, wDef.Id, wDef.Name, wDef.Description);
                var titleW = ownedW is not null ? $"{wName} (Lv.{ownedW.Level}→{ownedW.Level + 1})" : wName;
                var pairW = accessories.Contains(wDef.PairAccessoryId);
                return (Match3Loc.Tr(_lang, "shop.kind.weapon"), titleW, wDesc, new Color(0.92f, 0.72f, 0.30f), pairW);

            case ShopOfferKind.Accessory:
                var aDef = ArsenalCatalog.FindAccessory(offer.ItemId);
                if (aDef is null)
                    return ("RELIC", offer.ItemId, string.Empty, GothicUiTheme.AntiqueBronze, false);
                var (aName, aDesc) = Match3Loc.TrArsenal(_lang, aDef.Id, aDef.Name, aDef.Description);
                var pairA = weapons.Exists(w => string.Equals(w.Id, aDef.PairWeaponId, StringComparison.Ordinal));
                return (Match3Loc.Tr(_lang, "shop.kind.accessory"), aName, aDesc, new Color(0.55f, 0.80f, 1.0f), pairA);

            case ShopOfferKind.Mercenary:
                var mDef = ArsenalCatalog.FindMercenary(offer.ItemId);
                if (mDef is null)
                    return ("MERC", offer.ItemId, string.Empty, GothicUiTheme.AntiqueBronze, false);
                var ownedM = mercs.Find(m => string.Equals(m.Id, mDef.Id, StringComparison.Ordinal));
                var (mName, mDesc) = Match3Loc.TrArsenal(_lang, mDef.Id, mDef.Name, mDef.Description);
                var titleM = ownedM is not null ? $"{mName} ({new string('★', ownedM.Star)}+1)" : mName;
                return (Match3Loc.Tr(_lang, "shop.kind.merc"), titleM, mDesc, new Color(0.88f, 0.42f, 0.56f), false);

            case ShopOfferKind.AugmentScroll:
                return (Match3Loc.Tr(_lang, "shop.kind.scroll"), Match3Loc.Tr(_lang, "shop.scroll.name"), Match3Loc.Tr(_lang, "shop.scroll.desc"), new Color(0.82f, 0.44f, 1.0f), false);

            default:
                return (Match3Loc.Tr(_lang, "shop.kind.heal"), Match3Loc.Tr(_lang, "shop.elixir.name"), Match3Loc.Tr(_lang, "shop.elixir.desc"), new Color(0.38f, 0.90f, 0.68f), false);
        }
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

    private void OnSlotRerollPressed(int slotIndex)
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.AugmentRerollActive, JsonSerializer.Serialize(new AugmentRerollRequest(slotIndex)));
    }

    private void OnShopBuyPressed(int offerIndex)
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopBuyActive, JsonSerializer.Serialize(new ShopBuyRequest(offerIndex)));
    }

    private void OnShopToggleLockPressed(int offerIndex)
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopToggleLockActive, JsonSerializer.Serialize(new ShopLockRequest(offerIndex)));
    }

    private void OnShopRerollPressed()
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopRerollActive);
    }

    private void OnShopEvolvePressed(string weaponId)
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopEvolveActive, JsonSerializer.Serialize(new ShopEvolveRequest(weaponId)));
    }

    private void OnShopCycleMercWingPressed(int mercIndex)
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopCycleMercWingActive, JsonSerializer.Serialize(new ShopMercWingRequest(mercIndex)));
    }

    private void OnShopNextStagePressed()
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopNextStageActive);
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
