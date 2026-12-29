using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using Origo.Core.Abstractions.Entity;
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
    private Button _pauseBtn = null!;
    private Button _muteBtn = null!;
    private Button _fullscreenBtn = null!;
    private Button _pauseBgmBtn = null!;
    private Button _menuBtn = null!;
    private PanelContainer _savePanel = null!;
    private Control _slotsDivider = null!;
    private VBoxContainer _slotsBox = null!;
    private bool _slotsExpanded;
    private PanelContainer _skillBarPanel = null!;
    private HBoxContainer _skillBarBox = null!;
    private RichTextLabel _synergyBarLabel = null!;

    // Augment Draft modal (with per-slot independent rerolls)
    private ColorRect _draftOverlay = null!;
    private Label _draftHeaderLabel = null!;
    private Label _draftSubtitleLabel = null!;
    private HBoxContainer _draftCardsBox = null!;

    // Blood-Moon Black Market Shop HUD strips (framing the open 3D wooden organizer box!)
    private Control _shopOverlay = null!;
    private PanelContainer _shopBottomPanel = null!;
    private Label _shopTitleLabel = null!;
    private Label _shopGoldLabel = null!;
    private Label _shopRewardLabel = null!;
    private HBoxContainer _shopEvolveBox = null!;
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
    private Button _gameOverCopyBtn = null!;

    // Campaign Victory overlay (Wave 15 cleared)
    private ColorRect _victoryOverlay = null!;
    private Label _victoryTitleLabel = null!;
    private Label _victorySubLabel = null!;
    private Label _victorySummaryLabel = null!;
    private Button _victoryEndlessBtn = null!;
    private Button _victoryReplayBtn = null!;
    private Button _victoryCopyBtn = null!;

    // Stage 1 non-intrusive onboarding banner
    private PanelContainer _onboardingPanel = null!;
    private Label _onboardingLabel = null!;
    private Button _onboardingDismissBtn = null!;
    private bool _onboardingDismissed;
    private string _lastRunReportText = string.Empty;
    private float _copyFeedbackTimer;

    // Mid-battle Pause overlay
    private ColorRect _pauseOverlay = null!;
    private Label _pauseTitleLabel = null!;
    private Label _pauseSubLabel = null!;
    private Button _pauseResumeBtn = null!;
    private Button _pauseMenuBtn = null!;
    private string _lang = Match3Loc.DefaultLanguage;
    private DraftRenderKey? _renderedDraftKey;
    private ShopRenderKey? _renderedShopKey;

    private sealed record DraftRenderKey(
        string Lang,
        StringIdList Pending,
        string SlotRerollsJson,
        int SharedRerollsLeft,
        bool IsSharedRerollMode);

    private sealed record ShopRenderKey(
        string Lang,
        int Gold,
        int SanctumHp,
        int SanctumMaxHp,
        ShopOfferList Offers,
        OwnedWeaponList Weapons,
        StringIdList Accessories,
        string MercsJson,
        int RerollCost,
        int FreeRerolls,
        StageRewardSummary? Reward);
    private string _renderedSkillsKey = string.Empty;
    private bool _closingShopBox;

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
        SyncLanguagePreference();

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
        BuildOnboardingBanner(_inGameGroup);
        BuildShopOverlay(_hudRoot);
        BuildDraftOverlay(_hudRoot);
        BuildGameOverOverlay(_hudRoot);
        BuildVictoryOverlay(_hudRoot);
        BuildPauseOverlay(_hudRoot);

        ApplyLocalizedStaticLabels();

        _entry.Context.Persistence.Save.SaveCompleted += OnPersistenceChanged;
        _entry.Context.Persistence.Save.LoadCompleted += OnPersistenceChanged;
        _entry.Runtime.SessionManager.ForegroundSessionChanged += OnForegroundSessionChanged;
        RefreshSlotList();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        _entry.Context.Persistence.Save.SaveCompleted -= OnPersistenceChanged;
        _entry.Context.Persistence.Save.LoadCompleted -= OnPersistenceChanged;
        _entry.Runtime.SessionManager.ForegroundSessionChanged -= OnForegroundSessionChanged;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        UpdateStatsAndModals();
    }

    private void OnPersistenceChanged(string _) => RefreshSlotList();

    private void OnForegroundSessionChanged(Origo.Core.Abstractions.Lifecycle.ISessionRun? _) => RefreshSlotList();

    private void SyncLanguagePreference()
    {
        var sysBb = _entry.Context.State.SystemBlackboard;
        var nextLang = sysBb.TryGet<string>(Match3Keys.SystemLangKey, out var savedLang) && savedLang is not null &&
            (string.Equals(savedLang, Match3Loc.LangEn, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(savedLang, Match3Loc.LangZh, StringComparison.OrdinalIgnoreCase))
            ? savedLang.ToLowerInvariant()
            : Match3Loc.DefaultLanguage;

        if (!string.Equals(nextLang, _lang, StringComparison.Ordinal))
        {
            _lang = nextLang;
            _renderedDraftKey = null;
            _renderedShopKey = null;
            _renderedSkillsKey = string.Empty;
            if (_newRunBtn is not null)
            {
                ApplyLocalizedStaticLabels();
                RefreshSlotList();
            }
        }
    }

    private void BuildTopBar(Control root)
    {
        var panel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            GrowHorizontal = Control.GrowDirection.End
        };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        panel.OffsetLeft = 18;
        panel.OffsetTop = 10;
        panel.OffsetRight = 18;
        panel.OffsetBottom = 50;
        panel.CustomMinimumSize = new Vector2(0, 40);
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.055f, 0.048f, 0.080f, 0.90f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 10));
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 8);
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
        _topStatsLabel.AddThemeFontSizeOverride("normal_font_size", 15);
        _topStatsLabel.AddThemeFontSizeOverride("bold_font_size", 15);
        _topStatsLabel.AddThemeColorOverride("default_color", GothicUiTheme.ParchmentIvory);
        margin.AddChild(_topStatsLabel);
    }

    private void BuildSavePanel(Control root)
    {
        _savePanel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            GrowHorizontal = Control.GrowDirection.Begin,
            GrowVertical = Control.GrowDirection.End
        };
        _savePanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _savePanel.OffsetLeft = -18;
        _savePanel.OffsetTop = 10;
        _savePanel.OffsetRight = -18;
        _savePanel.OffsetBottom = 50;
        _savePanel.CustomMinimumSize = new Vector2(0, 40);
        _savePanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.048f, 0.082f, 0.90f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 10));
        root.AddChild(_savePanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_top", 4);
        margin.AddThemeConstantOverride("margin_bottom", 4);
        _savePanel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 5);
        margin.AddChild(box);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 5);
        box.AddChild(actionRow);

        // Sleek 4-button commercial utility strip (Archives | Audio | Fullscreen | Pause) — New Run, Quick Save & Main Menu live safely inside the dropdown & Pause Menu!
        _slotsToggleBtn = AddToolbarButton(actionRow, string.Empty, OnToggleSlotsPressed);
        _muteBtn = AddToolbarButton(actionRow, string.Empty, OnToggleMutePressed);
        _fullscreenBtn = AddToolbarButton(actionRow, string.Empty, OnToggleFullscreenPressed);
        _pauseBtn = AddToolbarButton(actionRow, string.Empty, OnTogglePausePressed);

        _slotsDivider = new HSeparator { Visible = false };
        box.AddChild(_slotsDivider);

        _slotsBox = new VBoxContainer { Visible = false };
        _slotsBox.AddThemeConstantOverride("separation", 5);
        box.AddChild(_slotsBox);

        _autoSaveBtn = AddButton(_slotsBox, string.Empty, OnAutoSavePressed);
        _autoSaveBtn.Visible = false;
    }

    private void OnToggleSlotsPressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        _slotsExpanded = !_slotsExpanded;
        _slotsDivider.Visible = _slotsExpanded;
        _slotsBox.Visible = _slotsExpanded;
        _savePanel.OffsetBottom = _slotsExpanded ? 268 : 50;
        _slotsToggleBtn.Text = Match3Loc.FormatForPlatform($"{Match3Loc.Tr(_lang, "hud.slots")} {(_slotsExpanded ? "▴" : "▾")}");
    }

    private void OnToggleMutePressed()
    {
        Match3AudioManager.IsMuted = !Match3AudioManager.IsMuted;
        _muteBtn.Text = Match3Loc.Tr(_lang, Match3AudioManager.IsMuted ? "hud.sfx_off" : "hud.sfx_on");
        if (!Match3AudioManager.IsMuted)
            Match3AudioManager.Play(Match3Sfx.UiClick);
    }

    private void OnToggleFullscreenPressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        var isFull = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
        DisplayServer.WindowSetMode(isFull ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
        RefreshFullscreenButtonLabel();
    }

    private void OnToggleBgmPressed()
    {
        Match3AudioManager.IsBgmMuted = !Match3AudioManager.IsBgmMuted;
        _pauseBgmBtn.Text = Match3Loc.Tr(_lang, Match3AudioManager.IsBgmMuted ? "pause.bgm_off" : "pause.bgm_on");
        Match3AudioManager.Play(Match3Sfx.UiClick);
    }

    private void RefreshFullscreenButtonLabel()
    {
        var isFull = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
        _fullscreenBtn.Text = Match3Loc.Tr(_lang, isFull ? "hud.windowed" : "hud.fullscreen");
    }

    /// <inheritdoc />
    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 })
        {
            OnToggleFullscreenPressed();
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildActiveSkillBar(Control root)
    {
        _skillBarPanel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            GrowHorizontal = Control.GrowDirection.End,
            GrowVertical = Control.GrowDirection.Begin
        };
        _skillBarPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        _skillBarPanel.OffsetLeft = 18;
        _skillBarPanel.OffsetTop = -50;
        _skillBarPanel.OffsetRight = 18;
        _skillBarPanel.OffsetBottom = -10;
        _skillBarPanel.CustomMinimumSize = new Vector2(0, 40);
        _skillBarPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.048f, 0.082f, 0.88f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 10));
        root.AddChild(_skillBarPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 5);
        margin.AddThemeConstantOverride("margin_bottom", 5);
        _skillBarPanel.AddChild(margin);

        _skillBarBox = new HBoxContainer();
        _skillBarBox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(_skillBarBox);
    }

    private void BuildMercSynergyBar(Control root)
    {
        var panel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            GrowHorizontal = Control.GrowDirection.Begin
        };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        panel.OffsetLeft = -18;
        panel.OffsetTop = -50;
        panel.OffsetRight = -18;
        panel.OffsetBottom = -10;
        panel.CustomMinimumSize = new Vector2(0, 40);
        panel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.048f, 0.082f, 0.88f),
            GothicUiTheme.AntiqueBronze,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 10));
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 9);
        margin.AddThemeConstantOverride("margin_bottom", 9);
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

    private void BuildShopOverlay(Control root)
    {
        // Unobstructed pass-through container so the player interacts directly with the 3D beveled plaques inside the open box!
        _shopOverlay = new Control
        {
            Name = "BlackMarketShopOverlay",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _shopOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_shopOverlay);

        // 1. Ultra-Slim Top Header Ribbon clearing ALL 4 cabinet brass corner hinges cleanly!
        var topPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        topPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        topPanel.OffsetLeft = 110;
        topPanel.OffsetRight = -110;
        topPanel.OffsetTop = 6;
        topPanel.OffsetBottom = 48;
        topPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.052f, 0.032f, 0.054f, 0.90f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 10));
        _shopOverlay.AddChild(topPanel);

        var topMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        topMargin.AddThemeConstantOverride("margin_left", 18);
        topMargin.AddThemeConstantOverride("margin_right", 18);
        topMargin.AddThemeConstantOverride("margin_top", 4);
        topMargin.AddThemeConstantOverride("margin_bottom", 4);
        topPanel.AddChild(topMargin);

        var headerRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        headerRow.AddThemeConstantOverride("separation", 18);
        topMargin.AddChild(headerRow);

        _shopTitleLabel = new Label { VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        GothicUiTheme.StyleGildedTitle(_shopTitleLabel, 20, GothicUiTheme.BrightGold);
        headerRow.AddChild(_shopTitleLabel);

        _shopRewardLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _shopRewardLabel.AddThemeFontSizeOverride("font_size", 14);
        _shopRewardLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.84f, 0.72f));
        headerRow.AddChild(_shopRewardLabel);

        _shopGoldLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        GothicUiTheme.StyleGildedTitle(_shopGoldLabel, 20, new Color(1.0f, 0.84f, 0.30f));
        headerRow.AddChild(_shopGoldLabel);

        // 2. Sleek Compact Gothic Bottom Command Strip (42% slimmer, leaves open 3D cabinet drawers & door bases proudly visible!)
        _shopBottomPanel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            GrowVertical = Control.GrowDirection.Begin
        };
        _shopBottomPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _shopBottomPanel.OffsetLeft = 160;
        _shopBottomPanel.OffsetRight = -160;
        _shopBottomPanel.OffsetTop = -112;
        _shopBottomPanel.OffsetBottom = -10;
        _shopBottomPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.044f, 0.028f, 0.048f, 0.90f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 12));
        _shopOverlay.AddChild(_shopBottomPanel);

        var botMargin = new MarginContainer();
        botMargin.AddThemeConstantOverride("margin_left", 20);
        botMargin.AddThemeConstantOverride("margin_right", 20);
        botMargin.AddThemeConstantOverride("margin_top", 10);
        botMargin.AddThemeConstantOverride("margin_bottom", 10);
        _shopBottomPanel.AddChild(botMargin);

        var botBox = new VBoxContainer();
        botBox.AddThemeConstantOverride("separation", 10);
        botMargin.AddChild(botBox);

        var infoRow = new HBoxContainer();
        infoRow.AddThemeConstantOverride("separation", 16);
        botBox.AddChild(infoRow);

        _shopLoadoutLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        _shopLoadoutLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        _shopLoadoutLabel.AddThemeFontSizeOverride("bold_font_size", 14);
        infoRow.AddChild(_shopLoadoutLabel);

        _shopMercsBox = new HBoxContainer();
        _shopMercsBox.AddThemeConstantOverride("separation", 8);
        infoRow.AddChild(_shopMercsBox);

        // Unified Action Row: Reroll (left) — Centered Blood-Moon Forge CTA (fills center naturally!) — Next Stage (right)
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 16);
        botBox.AddChild(footer);

        _shopRerollBtn = new Button { CustomMinimumSize = new Vector2(205, 36) };
        _shopRerollBtn.AddThemeFontOverride("font", Match3Loc.GetDisplaySerifFont());
        GothicUiTheme.ApplyGhostSecondaryButton(_shopRerollBtn, GothicUiTheme.BurnishedGold);
        _shopRerollBtn.Pressed += OnShopRerollPressed;
        footer.AddChild(_shopRerollBtn);

        _shopEvolveBox = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _shopEvolveBox.AddThemeConstantOverride("separation", 10);
        footer.AddChild(_shopEvolveBox);

        _shopNextBtn = new Button { CustomMinimumSize = new Vector2(220, 36) };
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
        wrapper.AddThemeConstantOverride("separation", 48);
        center.AddChild(wrapper);

        var headerCenter = new CenterContainer();
        wrapper.AddChild(headerCenter);

        // Ornate Gothic wrought-brass & obsidian-damask cathedral escutcheon framing the Draft Header with clean bottom clearance above gold border!
        var headerBanner = new PanelContainer { CustomMinimumSize = new Vector2(584, 98) };
        headerBanner.AddThemeStyleboxOverride("panel", GothicUiTheme.CreateOrnateTarotCardStyle(
            "ui_menu_header_banner.png",
            new Color(0.032f, 0.022f, 0.044f, 0.92f),
            GothicUiTheme.BurnishedGold));
        headerCenter.AddChild(headerBanner);

        var headerMargin = new MarginContainer();
        headerMargin.AddThemeConstantOverride("margin_left", 42);
        headerMargin.AddThemeConstantOverride("margin_right", 42);
        headerMargin.AddThemeConstantOverride("margin_top", 10);
        headerMargin.AddThemeConstantOverride("margin_bottom", 20);
        headerBanner.AddChild(headerMargin);

        var headerBlock = new VBoxContainer();
        headerBlock.AddThemeConstantOverride("separation", 2);
        headerMargin.AddChild(headerBlock);

        _draftHeaderLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_draftHeaderLabel, 28, GothicUiTheme.BrightGold);
        headerBlock.AddChild(_draftHeaderLabel);

        _draftSubtitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _draftSubtitleLabel.AddThemeFontSizeOverride("font_size", 14);
        _draftSubtitleLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.86f, 0.74f));
        headerBlock.AddChild(_draftSubtitleLabel);

        _draftCardsBox = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _draftCardsBox.AddThemeConstantOverride("separation", 24);
        wrapper.AddChild(_draftCardsBox);
    }

    private void BuildGameOverOverlay(Control root)
    {
        _gameOverOverlay = new ColorRect
        {
            Name = "GameOverOverlay",
            Color = new Color(0.012f, 0.005f, 0.012f, 0.82f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _gameOverOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_gameOverOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameOverOverlay.AddChild(center);

        // Bespoke double-beveled Gothic cathedral reliquary defeat plaque (matches Augment Draft craft tier, ZERO neon-pink box glow!)
        var outerCard = new PanelContainer { CustomMinimumSize = new Vector2(540, 310) };
        outerCard.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.11f, 0.036f, 0.044f, 0.99f),
            new Color(0.84f, 0.64f, 0.34f, 0.95f),
            borderWidth: 2,
            cornerRadius: 8,
            shadowSize: 32,
            shadowColor: new Color(0.0f, 0.0f, 0.0f, 0.90f)));
        center.AddChild(outerCard);

        var outerPad = new MarginContainer();
        outerPad.AddThemeConstantOverride("margin_left", 8);
        outerPad.AddThemeConstantOverride("margin_right", 8);
        outerPad.AddThemeConstantOverride("margin_top", 8);
        outerPad.AddThemeConstantOverride("margin_bottom", 8);
        outerCard.AddChild(outerPad);

        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.056f, 0.022f, 0.032f, 0.98f),
            new Color(0.66f, 0.16f, 0.22f, 0.88f),
            borderWidth: 1,
            cornerRadius: 5));
        outerPad.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_top", 24);
        margin.AddThemeConstantOverride("margin_bottom", 24);
        card.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        margin.AddChild(box);

        var crestLbl = new Label { Text = Match3Loc.FormatForPlatform("❖  ✦  ❖"), HorizontalAlignment = HorizontalAlignment.Center };
        crestLbl.AddThemeFontSizeOverride("font_size", 15);
        crestLbl.AddThemeColorOverride("font_color", new Color(0.86f, 0.64f, 0.32f));
        box.AddChild(crestLbl);

        _gameOverTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_gameOverTitleLabel, 34, new Color(0.96f, 0.34f, 0.34f));
        box.AddChild(_gameOverTitleLabel);

        _gameOverSubLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _gameOverSubLabel.AddThemeFontSizeOverride("font_size", 15);
        _gameOverSubLabel.AddThemeColorOverride("font_color", GothicUiTheme.ParchmentIvory);
        box.AddChild(_gameOverSubLabel);

        box.AddChild(new ColorRect
        {
            CustomMinimumSize = new Vector2(0, 1),
            Color = new Color(0.82f, 0.62f, 0.32f, 0.45f)
        });

        _gameOverSummaryLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _gameOverSummaryLabel.AddThemeFontSizeOverride("font_size", 16);
        _gameOverSummaryLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.86f, 0.74f));
        box.AddChild(_gameOverSummaryLabel);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 14);
        box.AddChild(buttons);

        _gameOverRetryBtn = AddButton(buttons, string.Empty, OnNewGamePressed);
        GothicUiTheme.ApplyCrimsonPrimaryButton(_gameOverRetryBtn);
        _gameOverCopyBtn = AddButton(buttons, string.Empty, OnCopyBuildSummaryPressed);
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
        _victoryCopyBtn = AddButton(buttons, string.Empty, OnCopyBuildSummaryPressed);
        _victoryReplayBtn = AddButton(buttons, string.Empty, OnNewGamePressed);
    }

    private void BuildOnboardingBanner(Control root)
    {
        _onboardingPanel = new PanelContainer
        {
            Name = "OnboardingBanner",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _onboardingPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _onboardingPanel.OffsetLeft = -360;
        _onboardingPanel.OffsetRight = 360;
        _onboardingPanel.OffsetTop = 58;
        _onboardingPanel.OffsetBottom = 94;
        _onboardingPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.07f, 0.055f, 0.11f, 0.92f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 2,
            cornerRadius: 4,
            shadowSize: 10));
        root.AddChild(_onboardingPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_top", 5);
        margin.AddThemeConstantOverride("margin_bottom", 5);
        _onboardingPanel.AddChild(margin);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        margin.AddChild(row);

        _onboardingLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center
        };
        _onboardingLabel.AddThemeFontSizeOverride("font_size", 13);
        _onboardingLabel.AddThemeColorOverride("font_color", GothicUiTheme.BrightGold);
        row.AddChild(_onboardingLabel);

        _onboardingDismissBtn = AddToolbarButton(row, string.Empty, OnDismissOnboardingPressed);
    }

    private void OnDismissOnboardingPressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        _onboardingDismissed = true;
        _onboardingPanel.Visible = false;
        _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemOnboardingDismissedKey, true);
    }

    private void OnCopyBuildSummaryPressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        if (!string.IsNullOrEmpty(_lastRunReportText))
            DisplayServer.ClipboardSet(_lastRunReportText);
        _copyFeedbackTimer = 1.6f;
        var copied = Match3Loc.Tr(_lang, "summary.copied");
        _gameOverCopyBtn.Text = copied;
        _victoryCopyBtn.Text = copied;
    }

    private void BuildPauseOverlay(Control root)
    {
        _pauseOverlay = new ColorRect
        {
            Name = "PauseOverlay",
            Color = new Color(0.025f, 0.022f, 0.048f, 0.72f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _pauseOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_pauseOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _pauseOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(430, 210) };
        card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
            new Color(0.06f, 0.052f, 0.095f, 0.96f),
            GothicUiTheme.BurnishedGold,
            borderWidth: 3,
            cornerRadius: 4,
            shadowSize: 20,
            shadowColor: new Color(0.10f, 0.06f, 0.18f, 0.50f)));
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

        _pauseTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        GothicUiTheme.StyleGildedTitle(_pauseTitleLabel, 30, GothicUiTheme.BrightGold);
        box.AddChild(_pauseTitleLabel);

        _pauseSubLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _pauseSubLabel.AddThemeFontSizeOverride("font_size", 14);
        _pauseSubLabel.AddThemeColorOverride("font_color", GothicUiTheme.MutedParchment);
        box.AddChild(_pauseSubLabel);

        box.AddChild(new HSeparator());

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        box.AddChild(buttons);

        _pauseResumeBtn = AddButton(buttons, string.Empty, OnTogglePausePressed);
        GothicUiTheme.ApplyCrimsonPrimaryButton(_pauseResumeBtn);
        _pauseBgmBtn = AddButton(buttons, string.Empty, OnToggleBgmPressed);
        _newRunBtn = AddButton(buttons, string.Empty, OnNewGamePressed);
        _pauseMenuBtn = AddButton(buttons, string.Empty, OnReturnToMenuPressed);
        _menuBtn = _pauseMenuBtn;
    }

    private void ApplyLocalizedStaticLabels()
    {
        _newRunBtn.Text = Match3Loc.Tr(_lang, "hud.new_run");
        _autoSaveBtn.Text = Match3Loc.Tr(_lang, "hud.auto_save");
        _slotsToggleBtn.Text = Match3Loc.FormatForPlatform($"{Match3Loc.Tr(_lang, "hud.slots")} {(_slotsExpanded ? "▴" : "▾")}");
        _pauseBtn.Text = Match3Loc.Tr(_lang, "hud.pause");
        _muteBtn.Text = Match3Loc.Tr(_lang, Match3AudioManager.IsMuted ? "hud.sfx_off" : "hud.sfx_on");
        _pauseBgmBtn.Text = Match3Loc.Tr(_lang, Match3AudioManager.IsBgmMuted ? "pause.bgm_off" : "pause.bgm_on");
        RefreshFullscreenButtonLabel();
        _menuBtn.Text = Match3Loc.Tr(_lang, "hud.menu");

        _pauseTitleLabel.Text = Match3Loc.Tr(_lang, "pause.title");
        _pauseSubLabel.Text = Match3Loc.Tr(_lang, "pause.sub");
        _pauseResumeBtn.Text = Match3Loc.Tr(_lang, "pause.resume");
        _pauseMenuBtn.Text = Match3Loc.Tr(_lang, "pause.menu");

        _draftHeaderLabel.Text = Match3Loc.Tr(_lang, "draft.header");
        _draftSubtitleLabel.Text = Match3Loc.Tr(_lang, "draft.subtitle");
        _shopTitleLabel.Text = Match3Loc.Tr(_lang, "shop.title");
        _shopNextBtn.Text = Match3Loc.Tr(_lang, "shop.next_stage");
        _gameOverTitleLabel.Text = Match3Loc.Tr(_lang, "gameover.title");
        _gameOverSubLabel.Text = Match3Loc.Tr(_lang, "gameover.sub");
        _gameOverRetryBtn.Text = Match3Loc.Tr(_lang, "gameover.retry");
        _gameOverLoadBtn.Text = Match3Loc.Tr(_lang, "gameover.load");
        _gameOverCopyBtn.Text = Match3Loc.Tr(_lang, "summary.copy");
        _victoryCopyBtn.Text = Match3Loc.Tr(_lang, "summary.copy");
        _onboardingDismissBtn.Text = Match3Loc.Tr(_lang, "onboard.dismiss");
        _victoryTitleLabel.Text = Match3Loc.Tr(_lang, "victory.title");
        _victorySubLabel.Text = Match3Loc.Tr(_lang, "victory.sub");
        _victoryEndlessBtn.Text = Match3Loc.Tr(_lang, "victory.endless");
        _victoryReplayBtn.Text = Match3Loc.Tr(_lang, "victory.replay");
    }

    private void UpdateStatsAndModals()
    {
        SyncLanguagePreference();

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var hud = session?.FindByName(Match3Keys.HudEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null)
            return;

        var started = EntityDataReader.ReadBool(battle, Match3Keys.BattleStarted, true);
        var paused = EntityDataReader.ReadBool(battle, Match3Keys.BattlePaused, false);
        var gameOver = EntityDataReader.ReadBool(battle, Match3Keys.BattleGameOver, false);
        var victory = EntityDataReader.ReadBool(battle, Match3Keys.BattleVictory, false);
        var endless = EntityDataReader.ReadBool(battle, Match3Keys.BattleEndless, false);

        var menuPose = Match3EffectsController.MenuPoseAmount;
        var hudReveal = started ? Mathf.Clamp((1f - menuPose - 0.55f) / 0.45f, 0f, 1f) : 0f;
        _inGameGroup.Visible = hudReveal > 0.02f;
        _inGameGroup.Modulate = new Color(1f, 1f, 1f, hudReveal);

        if (!started)
        {
            _shopOverlay.Visible = false;
            _draftOverlay.Visible = false;
            _gameOverOverlay.Visible = false;
            _victoryOverlay.Visible = false;
            _pauseOverlay.Visible = false;
            return;
        }

        if (Match3EffectsController.MenuPoseAmount < 0.25f)
            DiegeticMainMenuController.HasActiveRun = true;

        var score = EntityDataReader.ReadInt(hud, Match3Keys.HudObservedScore, board.GetData<int>(Match3Keys.BoardScore));
        var combo = EntityDataReader.ReadInt(hud, Match3Keys.HudObservedCombo, board.GetData<int>(Match3Keys.BoardCombo));
        var bestCombo = EntityDataReader.ReadInt(hud, Match3Keys.HudBestCombo, board.GetData<int>(Match3Keys.BoardBestCombo));
        var stage = Math.Max(1, EntityDataReader.ReadInt(battle, Match3Keys.BattleStage, 1));
        var kills = EntityDataReader.ReadInt(battle, Match3Keys.BattleKills, 0);
        var stageKills = EntityDataReader.ReadInt(battle, Match3Keys.BattleStageKills, kills);
        var stageQuota = Math.Max(1, EntityDataReader.ReadInt(battle, Match3Keys.BattleStageQuota, BattleRules.EnemyQuotaForStage(stage)));
        var sanctumHp = EntityDataReader.ReadInt(battle, Match3Keys.BattleSanctumHp, Match3Keys.BattleDefaultSanctumHp);
        var sanctumMaxHp = Math.Max(1, EntityDataReader.ReadInt(battle, Match3Keys.BattleSanctumMaxHp, Match3Keys.BattleDefaultSanctumHp));
        var gold = EntityDataReader.ReadInt(battle, Match3Keys.BattleGold, 0);
        var ownedCount = battle is not null && battle.TryGetData(Match3Keys.AugmentsOwnedKey, out var ownedModel) && !ownedModel.Items.IsDefault
            ? ownedModel.Items.Length
            : 0;
        var enemies = battle is not null
            ? BattleRules.DeserializeEnemies(EntityDataReader.ReadString(battle, Match3Keys.BattleEnemiesJson))
            : [];
        var hasBoss = enemies.Exists(static e => e.IsBoss);

        var (chap, sub) = BattleRules.FormatStage(stage);
        var stageStr = endless
            ? $"{chap}-{sub} ({Match3Loc.Tr(_lang, "hud.endless")})"
            : $"{chap}-{sub}";
        var comboText = combo >= 2
            ? $"  [color=#6e5838]|[/color]  [color=#ffb84d][b]{Match3Loc.Tr(_lang, "hud.combo")} x{combo}[/b][/color]"
            : string.Empty;
        var runAscension = Match3Balance.ClampAscension(EntityDataReader.ReadInt(battle, Match3Keys.BattleAscension, 0));
        var diffTag = runAscension > 0
            ? $" [color=#e84a5f][b]{string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "hud.ascension"), runAscension)}[/b][/color]"
            : string.Empty;
        var bossTag = hasBoss ? $" [color=#ff4d5a][b]{Match3Loc.Tr(_lang, "hud.boss")}[/b][/color]" : string.Empty;
        var shieldColor = sanctumHp <= 2 ? "#ff4d5a" : "#f2d88c";
        var waveProgressText = string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
            ? $"Wave [color=#f2c97d]{stageKills}/{stageQuota}[/color]"
            : $"波次 [color=#f2c97d]{stageKills}/{stageQuota}[/color]";
        var shieldPips = Match3Loc.FormatForPlatform(new string('◆', Math.Clamp(sanctumHp, 0, sanctumMaxHp)) + new string('◇', Math.Max(0, sanctumMaxHp - sanctumHp)));
        _topStatsLabel.Text =
            $"[color=#b5a88e]{Match3Loc.Tr(_lang, "hud.stage")}[/color] [color=#faf0dc][b]{stageStr}[/b][/color]{diffTag}{bossTag}  [color=#6e5838]·[/color]  [color=#b5a88e]{waveProgressText}[/color]   [color=#6e5838]|[/color]   " +
            $"[color={shieldColor}][b][font_size=17]{Match3Loc.Tr(_lang, "hud.sanctum")} {shieldPips}  {sanctumHp}/{sanctumMaxHp}[/font_size][/b][/color]   [color=#6e5838]|[/color]   " +
            Match3Loc.FormatForPlatform($"[color=#ffe066][b]⚜ {gold}g[/b][/color]") + "   [color=#5c4a32]|[/color]   " +
            $"[color=#9b9284]{Match3Loc.Tr(_lang, "hud.score")} [color=#cfc6b4]{score}[/color]{comboText}[/color]";

        if (battle is not null)
        {
            var mercs = ArsenalCatalog.DeserializeMercenaries(EntityDataReader.ReadString(battle, Match3Keys.BattleMercenariesJson));
            if (mercs.Count == 0)
            {
                _synergyBarLabel.Text = string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
                    ? "[color=#c2b69e]Squad: Hunter (Any Gem)  •  Hire Gothic Mercenaries in the Shop![/color]"
                    : "[color=#c2b69e]圣坛守卫：猎魔人（任意消除驱动） •  通关后可在黑市雇佣宝石联动佣兵[/color]";
            }
            else
            {
                var parts = new List<string>(mercs.Count + 2);
                var hasRedMerc = false;
                foreach (var m in mercs)
                {
                    if (string.Equals(m.Id, "merc_whip", StringComparison.Ordinal))
                        hasRedMerc = true;
                    var mDef = ArsenalCatalog.FindMercenary(m.Id);
                    var (mName, _) = mDef is not null ? Match3Loc.TrArsenal(_lang, mDef.Id, mDef.Name, mDef.Description) : (m.Id, string.Empty);
                    var (colorHex, cutGlyph) = m.Id switch
                    {
                        "merc_whip" => ("#ff4a5c", "■"),
                        "merc_crossbow" => ("#5cc2ff", "●"),
                        "merc_nun" => ("#2ee888", "⬢"),
                        _ => ("#ff9632", "◆")
                    };
                    var starTag = m.Copies == 3 ? "★★+" : $"★{m.Star}";
                    parts.Add($"[color={colorHex}]{cutGlyph}[/color] [color=#f2e8d4]{mName}[/color] [color=#dfb864]{starTag}[/color]");
                }

                if (!hasRedMerc)
                {
                    parts.Add(string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
                        ? "[color=#ff4a5c]■[/color] [color=#f2e8d4]Ruby · Hunter[/color]"
                        : "[color=#ff4a5c]■[/color] [color=#f2e8d4]红宝 · 猎人主炮[/color]");
                }

                var boardColors = EntityDataReader.ReadInt(board, Match3Keys.BoardColorCount);
                var burstLabel = boardColors <= 4
                    ? (string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
                        ? "[color=#dc96ff]▲[/color] [color=#f2e8d4]Combo x3+ · All Burst[/color]"
                        : "[color=#dc96ff]▲[/color] [color=#f2e8d4]连击 · 全队爆发[/color]")
                    : (string.Equals(_lang, Match3Loc.LangEn, StringComparison.Ordinal)
                        ? "[color=#dc96ff]▲[/color] [color=#f2e8d4]Amethyst · All Burst[/color]"
                        : "[color=#dc96ff]▲[/color] [color=#f2e8d4]紫晶 · 全队爆发[/color]");
                parts.Add(burstLabel);
                _synergyBarLabel.Text = Match3Loc.FormatForPlatform(string.Join("  [color=#6a5534]|[/color]  ", parts));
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

        // Hextech Augment Draft (deferred until the zero-black-screen cloth-lift & camera-rise settles!)
        var pendingModel = battle is not null && battle.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var rawPending)
            ? rawPending
            : StringIdList.Empty;
        var slotRerollsJson = EntityDataReader.ReadString(battle, Match3Keys.AugmentsSlotRerollsJson) ?? "[]";
        var sharedRerollsLeft = EntityDataReader.ReadInt(battle, Match3Keys.AugmentsRerollsLeft, 0);
        var isSharedRerollMode = Match3Balance.GetProfile(runAscension).SharedDraftReroll;
        var pendingList = pendingModel.Items.IsDefault ? [] : pendingModel.Items;
        var slotRerolls = AugmentCatalog.DeserializeIntList(slotRerollsJson);
        _draftOverlay.Visible = !gameOver && !victory && pendingList.Length > 0 && menuPose < 0.08f;
        if (_draftOverlay.Visible)
        {
            var draftKey = new DraftRenderKey(_lang, pendingModel, slotRerollsJson, sharedRerollsLeft, isSharedRerollMode);
            if (!Equals(draftKey, _renderedDraftKey))
            {
                _renderedDraftKey = draftKey;
                RebuildDraftCards(pendingList, slotRerolls, isSharedRerollMode, sharedRerollsLeft);
            }
        }
        else
        {
            _renderedDraftKey = null;
        }

        // Blood-Moon Black Market Shop: physically opens the 3D tabletop game box along the center seam!
        var shopOpen = EntityDataReader.ReadBool(battle, Match3Keys.BattleShopOpen, false);
        var wantShopVisible = !gameOver && !victory && shopOpen && !_draftOverlay.Visible;
        if (!wantShopVisible)
            _closingShopBox = false;

        var targetOpen = wantShopVisible && !_closingShopBox;
        Match3EffectsController.TargetBoxOpen = targetOpen;
        var boxOpen = Match3EffectsController.GameBoxOpenAmount;

        if (_closingShopBox && boxOpen <= 0.005f && !Match3EffectsController.IsBoxAnimating)
        {
            _closingShopBox = false;
            battle?.InvokeStrategy(Match3Keys.ShopNextStageActive);
        }

        // Reveal shop UI smoothly inside the open 3D wooden box once the hinged lids pass 42% open!
        var shopAlpha = wantShopVisible && !_closingShopBox
            ? Mathf.Clamp((boxOpen - 0.42f) / 0.48f, 0f, 1f)
            : 0f;
        _shopOverlay.Visible = shopAlpha > 0.02f;
        _shopOverlay.Modulate = new Color(1f, 1f, 1f, shopAlpha);
        _inGameGroup.Visible = started && hudReveal > 0.02f && shopAlpha <= 0.35f && !_draftOverlay.Visible && !gameOver && !victory;
        if (wantShopVisible && battle is not null)
        {
            var offersModel = battle.TryGetData(Match3Keys.BattleShopOffersKey, out var rawOffers) ? rawOffers : ShopOfferList.Empty;
            var weaponsModel = battle.TryGetData(Match3Keys.BattleWeaponsKey, out var rawWeapons) ? rawWeapons : OwnedWeaponList.Empty;
            var accModel = battle.TryGetData(Match3Keys.BattleAccessoriesKey, out var rawAcc) ? rawAcc : StringIdList.Empty;
            var mercsJson = EntityDataReader.ReadString(battle, Match3Keys.BattleMercenariesJson) ?? "[]";
            battle.TryGetData(Match3Keys.BattleLastRewardKey, out var reward);
            var rerollCost = EntityDataReader.ReadInt(battle, Match3Keys.BattleShopRerollCost);
            var freeRerolls = EntityDataReader.ReadInt(battle, Match3Keys.BattleShopFreeRerolls);

            var shopKey = new ShopRenderKey(_lang, gold, sanctumHp, sanctumMaxHp, offersModel, weaponsModel, accModel, mercsJson, rerollCost, freeRerolls, reward);
            if (!Equals(shopKey, _renderedShopKey))
            {
                _renderedShopKey = shopKey;
                RebuildShopUi(battle, gold, weaponsModel, accModel, mercsJson, reward, rerollCost, freeRerolls);
            }
        }
        else
        {
            _renderedShopKey = null;
        }

        var skillsJson = EntityDataReader.ReadString(battle, Match3Keys.AugmentsActiveSkillsJson) ?? "[]";
        var skills = AugmentCatalog.DeserializeActiveSkills(skillsJson);
        var autoCast = battle is null
            || !battle.ContainsData(Match3Keys.BattleAutoCastSkills)
            || EntityDataReader.ReadBool(battle, Match3Keys.BattleAutoCastSkills);
        var skillRenderKey = $"{_lang}|{autoCast}|" + string.Join("|", skills.Select(s =>
            $"{s.SkillId}:{MathF.Round(s.CooldownRemaining, 1).ToString(CultureInfo.InvariantCulture)}")) + $"|{_input.PendingTargetSkillId}";
        if (!string.Equals(skillRenderKey, _renderedSkillsKey, StringComparison.Ordinal))
        {
            _renderedSkillsKey = skillRenderKey;
            RebuildActiveSkillBar(skills, autoCast);
        }

        if (_copyFeedbackTimer > 0f)
        {
            _copyFeedbackTimer = MathF.Max(0f, _copyFeedbackTimer - (float)GetProcessDeltaTime());
            if (_copyFeedbackTimer <= 0f)
            {
                var copyLabel = Match3Loc.Tr(_lang, "summary.copy");
                _gameOverCopyBtn.Text = copyLabel;
                _victoryCopyBtn.Text = copyLabel;
            }
        }

        if (!_onboardingDismissed
            && _entry.Context.State.SystemBlackboard.TryGet<bool>(Match3Keys.SystemOnboardingDismissedKey, out var dismissed)
            && dismissed)
        {
            _onboardingDismissed = true;
        }

        var moves = EntityDataReader.ReadInt(board, Match3Keys.BoardMoves);
        var showOnboarding = !_onboardingDismissed
            && stage == 1
            && moves < 5
            && !gameOver
            && !victory
            && !paused
            && !_draftOverlay.Visible
            && !shopOpen
            && menuPose < 0.08f;
        _onboardingPanel.Visible = showOnboarding;
        if (showOnboarding)
        {
            var tipKey = moves == 0 ? "onboard.step1" : moves < 3 ? "onboard.step2" : "onboard.step3";
            _onboardingLabel.Text = Match3Loc.Tr(_lang, tipKey);
        }

        _gameOverOverlay.Visible = gameOver;
        _victoryOverlay.Visible = !gameOver && victory;
        if (gameOver || victory)
        {
            var summary = BuildRunSummary(battle, score, kills, stage, ownedCount, bestCombo, victory && !gameOver);
            if (gameOver)
                _gameOverSummaryLabel.Text = summary;
            else
                _victorySummaryLabel.Text = summary;
        }

        var canPause = !gameOver && !victory && !_draftOverlay.Visible && !shopOpen && menuPose < 0.08f;
        _pauseBtn.Disabled = !canPause;
        _pauseBtn.Text = Match3Loc.Tr(_lang, paused ? "hud.resume" : "hud.pause");
        _pauseOverlay.Visible = paused && canPause;
    }

    private string BuildRunSummary(
        Origo.Core.Abstractions.Entity.ISndEntity? battle,
        int score,
        int kills,
        int stage,
        int ownedCount,
        int bestCombo,
        bool isVictory)
    {
        var baseSummary = string.Format(
            CultureInfo.InvariantCulture,
            Match3Loc.Tr(_lang, "gameover.summary"),
            score, kills, stage, ownedCount, bestCombo);

        var ascension = battle is not null ? EntityDataReader.ReadInt(battle, Match3Keys.BattleAscension) : 0;
        var weapons = battle is not null
            && battle.TryGetData(Match3Keys.BattleWeaponsKey, out var wList)
            && !wList.Items.IsDefault
            ? wList.Items
            : [];
        var weaponText = weapons.Length == 0
            ? Match3Loc.Tr(_lang, "summary.augments_none")
            : string.Join(", ", weapons.Select(w =>
            {
                var def = ArsenalCatalog.FindWeapon(w.Id);
                var name = def is not null
                    ? Match3Loc.TrArsenal(_lang, def.Id, w.Evolved ? def.EvolvedName : def.Name, def.Description, w.Evolved).Name
                    : w.Id;
                return w.Evolved ? $"*{name}*" : $"{name} Lv.{w.Level}";
            }));

        var fullSummary = Match3Loc.FormatForPlatform(
            $"{baseSummary}\nA{ascension} · {Match3Loc.Tr(_lang, "summary.weapons")}: {weaponText}");

        var outcome = isVictory ? "VICTORY" : "DEFEAT";
        _lastRunReportText =
            $"[Origo 3D Blood Moon Match-3 | {outcome} | A{ascension}]\n" +
            $"Stage {stage} | Score {score} | Kills {kills} | Best Combo x{bestCombo} | Augments {ownedCount}\n" +
            $"Weapons: {weaponText}";

        return fullSummary;
    }

    private void RebuildDraftCards(IReadOnlyList<string> choiceIds, List<int> slotRerolls, bool isSharedRerollMode, int sharedRerollsLeft)
    {
        foreach (var child in _draftCardsBox.GetChildren())
            child.QueueFree();

        var cardWidth = choiceIds.Count >= 4 ? 284 : 320;
        const int cardHeight = 450;

        for (var i = 0; i < choiceIds.Count; i++)
        {
            var id = choiceIds[i];
            var def = AugmentCatalog.Find(id);
            if (def is null)
                continue;

            var rerollsForSlot = isSharedRerollMode
                ? sharedRerollsLeft
                : (i < slotRerolls.Count ? slotRerolls[i] : 0);
            var (locName, locDesc, locBadge) = Match3Loc.TrAugment(_lang, def);
            var rarityText = Match3Loc.TrRarity(_lang, def.Rarity);
            var (borderColor, bgColor, _, accentHex, cardFrameFile) = def.Rarity switch
            {
                AugmentRarity.Prismatic => (
                    new Color(0.96f, 0.90f, 1.0f),
                    new Color(0.09f, 0.07f, 0.14f, 0.97f),
                    new Color(0.76f, 0.68f, 0.98f, 0.34f),
                    "#e8a8ff",
                    "ui_card_prismatic.png"),
                AugmentRarity.Gold => (
                    new Color(0.98f, 0.82f, 0.42f),
                    new Color(0.125f, 0.090f, 0.048f, 0.97f),
                    new Color(0.88f, 0.60f, 0.16f, 0.28f),
                    "#7ce8ff",
                    "ui_card_gold.png"),
                _ => (
                    new Color(0.86f, 0.92f, 0.98f),
                    new Color(0.068f, 0.084f, 0.132f, 0.97f),
                    new Color(0.46f, 0.58f, 0.78f, 0.24f),
                    "#8ad4ff",
                    "ui_card_silver.png")
            };
            var emblemFile = ResolveAugmentEmblemFile(def);

            // Deep obsidian shadow under Silver/Gold + contour-hugging chamfered iridescent aura texture ONLY behind mythic Prismatic (ZERO rectangular box-shadow!)
            var glowWrap = new PanelContainer { CustomMinimumSize = new Vector2(cardWidth, cardHeight) };
            glowWrap.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
                new Color(0.015f, 0.012f, 0.024f, 0.0f),
                new Color(borderColor.R, borderColor.G, borderColor.B, 0.0f),
                borderWidth: 0,
                cornerRadius: 8,
                shadowSize: def.Rarity == AugmentRarity.Prismatic ? 0 : 22,
                shadowColor: new Color(0.008f, 0.005f, 0.015f, 0.86f)));
            _draftCardsBox.AddChild(glowWrap);

            if (def.Rarity == AugmentRarity.Prismatic)
            {
                var auraTex = GothicCharacterFactory.LoadSpriteTexture("ui_card_prismatic_aura.png");
                if (auraTex is not null)
                {
                    var auraHost = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
                    var auraRect = new TextureRect
                    {
                        Texture = auraTex,
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.Scale,
                        Position = new Vector2(-34f, -34f),
                        Size = new Vector2(cardWidth + 68f, cardHeight + 68f),
                        Modulate = new Color(1.0f, 0.88f, 0.78f, 0.76f),
                        MouseFilter = Control.MouseFilterEnum.Ignore
                    };
                    auraHost.AddChild(auraRect);
                    glowWrap.AddChild(auraHost);
                }
            }

            var card = new PanelContainer { CustomMinimumSize = new Vector2(cardWidth, cardHeight) };
            card.AddThemeStyleboxOverride("panel", GothicUiTheme.CreateOrnateTarotCardStyle(
                cardFrameFile, bgColor, borderColor));
            glowWrap.AddChild(card);

            var margin = new MarginContainer();
            margin.AddThemeConstantOverride("margin_left", 28);
            margin.AddThemeConstantOverride("margin_right", 28);
            margin.AddThemeConstantOverride("margin_top", 20);
            margin.AddThemeConstantOverride("margin_bottom", 32);
            card.AddChild(margin);

            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 6);
            margin.AddChild(box);

            var tagText = locBadge is not null ? $"{rarityText} · {locBadge}" : rarityText;
            var rarityLabel = new Label
            {
                Text = tagText,
                HorizontalAlignment = HorizontalAlignment.Center,
                CustomMinimumSize = new Vector2(0, 22)
            };
            rarityLabel.AddThemeFontSizeOverride("font_size", 13);
            rarityLabel.AddThemeColorOverride("font_color", borderColor);
            rarityLabel.AddThemeConstantOverride("outline_size", 4);
            rarityLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.02f, 0.07f, 0.95f));
            box.AddChild(rarityLabel);

            // Museum-grade circular Gothic Tarot Relic Emblem centered on the radial spotlight.
            var emblemTex = GothicCharacterFactory.LoadSpriteTexture(emblemFile);
            if (emblemTex is not null)
            {
                var emblemCenter = new CenterContainer { CustomMinimumSize = new Vector2(0, 134) };
                var emblemRect = new TextureRect
                {
                    Texture = emblemTex,
                    CustomMinimumSize = new Vector2(128, 128),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                emblemCenter.AddChild(emblemRect);
                box.AddChild(emblemCenter);
            }

            var nameLabel = new Label
            {
                Text = locName,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            GothicUiTheme.StyleGildedTitle(nameLabel, 21, GothicUiTheme.ParchmentIvory);
            box.AddChild(nameLabel);

            // Stat-highlighted BBCode description tucked cleanly above the Tarot frame's lower diamond divider.
            var descWrap = new CenterContainer
            {
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 72)
            };
            var descRich = new RichTextLabel
            {
                BbcodeEnabled = true,
                FitContent = true,
                ScrollActive = false,
                CustomMinimumSize = new Vector2(cardWidth - 52, 0),
                Text = FormatAugmentDescBbcode(locDesc, accentHex),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            descRich.AddThemeFontSizeOverride("normal_font_size", 14);
            descRich.AddThemeFontSizeOverride("bold_font_size", 15);
            descRich.AddThemeColorOverride("default_color", new Color(0.80f, 0.80f, 0.82f));
            descWrap.AddChild(descRich);
            box.AddChild(descWrap);

            // Clear breathing space straddling the ornate diamond rule etched at y=306.
            var dividerGap = new Control { CustomMinimumSize = new Vector2(0, 14) };
            box.AddChild(dividerGap);

            var capturedId = def.Id;
            var pickBtn = new Button
            {
                Text = Match3Loc.Tr(_lang, "draft.select"),
                CustomMinimumSize = new Vector2(0, 40)
            };
            GothicUiTheme.ApplyTierPrimaryButton(pickBtn, def.Rarity);
            pickBtn.Pressed += () => OnAugmentSelected(capturedId);
            box.AddChild(pickBtn);

            // Sleek centered secondary ghost pill cleanly subordinated below the wide hammered-metal primary CTA!
            var capturedSlot = i;
            var slotRerollBtn = new Button
            {
                Text = rerollsForSlot > 0
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        Match3Loc.Tr(_lang, isSharedRerollMode ? "draft.shared_reroll" : "draft.slot_reroll"),
                        rerollsForSlot)
                    : Match3Loc.Tr(_lang, "draft.slot_used"),
                Disabled = rerollsForSlot <= 0,
                CustomMinimumSize = new Vector2(182, 32),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            slotRerollBtn.AddThemeFontSizeOverride("font_size", 14);
            slotRerollBtn.AddThemeConstantOverride("outline_size", 2);
            var rerollAccent = def.Rarity switch
            {
                AugmentRarity.Prismatic => new Color(0.76f, 0.90f, 1.0f),
                AugmentRarity.Gold => new Color(0.96f, 0.82f, 0.44f),
                _ => new Color(0.74f, 0.84f, 0.94f)
            };
            GothicUiTheme.ApplyGhostSecondaryButton(slotRerollBtn, rerollAccent);
            slotRerollBtn.Pressed += () => OnSlotRerollPressed(capturedSlot);
            box.AddChild(slotRerollBtn);
        }
    }

    private static string ResolveAugmentEmblemFile(AugmentDefinition def) => def.Id switch
    {
        "sharp_blade" or "lucky_crit" or "crit_overload" or "color_red_fury" or "greedy_overflow" or "overkill_detonate" or "last_stand" => "ui_augment_blade.png",
        "combo_frost_nova" or "frost_aura_1" or "active_time_freeze" or "heavy_knockback" or "active_shockwave" => "ui_augment_frost.png",
        "god_longinus" or "active_cross_laser" or "dual_cross_line" or "alchemy_color_bomb" or "active_prism_forge" or "color_bomb_factory" => "ui_augment_longinus.png",
        "swift_board" or "cd_haste" or "board_expand_9" or "board_expand_10" or "free_swap" or "combo_time_dilation" or "god_eclipse_watch" or "fate_dice" => "ui_augment_gear.png",
        "compound_chalice" or "blood_loan" or "topaz_gold" or "black_market_vip" or "four_choices" or "blood_prophet" => "ui_augment_chalice.png",
        "star_meteor" or "bomb_mastery_1" or "bomb_2x2" or "bomb_mega_5x5" or "active_pinpoint_bomb" or "active_chaos_shuffle" or "natural_special_1" or "combo_perpetual" => "ui_augment_storm.png",
        "merc_arsenal" or "merc_commander" or "master_smith" => "ui_augment_crossbow.png",
        _ => def.Rarity switch
        {
            AugmentRarity.Prismatic => "ui_augment_prismatic.png",
            AugmentRarity.Gold => "ui_augment_gold.png",
            _ => "ui_augment_silver.png"
        }
    };

    private static string FormatAugmentDescBbcode(string rawDesc, string accentHex)
    {
        var escaped = rawDesc
            .Replace("[", "〔", StringComparison.Ordinal)
            .Replace("]", "〕", StringComparison.Ordinal)
            .Replace("≥", "达 ", StringComparison.Ordinal);
        var highlighted = AugmentHighlightRegex().Replace(escaped, m =>
            m.Groups[1].Success
                ? $"[color={accentHex}][b]{m.Value}[/b][/color]"
                : $"[color=#ffbf38][b]{m.Value}[/b][/color]");
        return $"[center]{highlighted}[/center]";
    }

    [GeneratedRegex(@"(【[^】]+】|〔[^〕]+〕|弑神圣光矛|冻结全场敌人|基础伤害|棱彩独有神兵|特殊砖块|彩虹炸弹)|([+-]?\d+(?:\.\d+)?(?:\s*(?:%|秒|次|格|颗|倍|s|x|×))?|x\d+(?:\.\d+)?|Combo\s*[≥>]\s*\d+|连击\s*[≥>]\s*\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex AugmentHighlightRegex();

    private void RebuildShopUi(
        Origo.Core.Abstractions.Entity.ISndEntity battle,
        int gold,
        OwnedWeaponList weaponsModel,
        StringIdList accModel,
        string mercsJson,
        StageRewardSummary? reward,
        int rerollCost,
        int freeRerolls)
    {
        _shopGoldLabel.Text = Match3Loc.FormatForPlatform($"⚜ {gold}g");

        var controlsHint = Match3Loc.Tr(_lang, "shop.controls_hint");
        _shopRewardLabel.Text = reward is not null
            ? Match3Loc.FormatForPlatform($"{string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "shop.reward"), reward.ClearedStage, reward.BaseBounty, reward.ScoreBonus, reward.NoHitBonus, reward.InterestBonus, reward.TotalEarned)}   ◆   {controlsHint}")
            : controlsHint;

        var weapons = weaponsModel.Items.IsDefault ? [] : weaponsModel.Items;
        var accessories = accModel.Items.IsDefault ? [] : accModel.Items;
        var mercs = ArsenalCatalog.DeserializeMercenaries(mercsJson);
        var stats = BoardStateHelper.GetAugmentStats(battle);
        var ascProfile = Match3Balance.GetProfile(EntityDataReader.ReadInt(battle, Match3Keys.BattleAscension));
        var requiredEvolveLevel = stats.WeaponEvolveLevel + ascProfile.WeaponEvolveLevelBonus;

        // 1. Blood-Moon Forge Evolution Bar (highlights any weapon ready for Vampire-Survivors evolution!)
        foreach (var child in _shopEvolveBox.GetChildren())
            child.QueueFree();
        foreach (var w in weapons)
        {
            if (!ArsenalCatalog.CanEvolve(w, accessories, requiredEvolveLevel))
                continue;
            var wDef = ArsenalCatalog.FindWeapon(w.Id);
            if (wDef is null)
                continue;

            var (baseName, _) = Match3Loc.TrArsenal(_lang, wDef.Id, wDef.Name, wDef.Description, evolved: false);
            var (evoName, _) = Match3Loc.TrArsenal(_lang, wDef.Id, wDef.EvolvedName, wDef.EvolvedDescription, evolved: true);
            // Luminous high-contrast royal-gold-framed Blood-Moon Forge centerpiece CTA (crisp bright champagne-white sans text, >13:1 contrast!)
            var evoBtn = new Button
            {
                Text = string.Format(CultureInfo.InvariantCulture, Match3Loc.Tr(_lang, "shop.evolve"), baseName, evoName),
                CustomMinimumSize = new Vector2(474, 38),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            var evoNorm = GothicUiTheme.CreateSculptedButtonBox(
                new Color(0.42f, 0.11f, 0.14f, 0.99f),
                new Color(1.0f, 0.88f, 0.42f));
            evoNorm.BorderWidthLeft = 2;
            evoNorm.BorderWidthRight = 2;
            evoNorm.BorderWidthTop = 2;
            evoNorm.BorderWidthBottom = 2;
            evoNorm.ShadowSize = 6;
            evoNorm.ShadowColor = new Color(1.0f, 0.72f, 0.18f, 0.35f);
            evoNorm.ContentMarginLeft = 20;
            evoNorm.ContentMarginRight = 20;
            evoNorm.ContentMarginTop = 6;
            evoNorm.ContentMarginBottom = 6;
            var evoHov = (StyleBoxFlat)evoNorm.Duplicate();
            evoHov.BgColor = new Color(0.56f, 0.16f, 0.19f, 1.0f);
            evoHov.BorderColor = new Color(1.0f, 0.96f, 0.68f);
            var evoPress = (StyleBoxFlat)evoNorm.Duplicate();
            evoPress.BgColor = new Color(0.28f, 0.06f, 0.08f, 1.0f);
            evoBtn.AddThemeStyleboxOverride("normal", evoNorm);
            evoBtn.AddThemeStyleboxOverride("hover", evoHov);
            evoBtn.AddThemeStyleboxOverride("pressed", evoPress);
            evoBtn.AddThemeFontSizeOverride("font_size", 16);
            evoBtn.AddThemeColorOverride("font_color", new Color(1.0f, 0.98f, 0.88f));
            evoBtn.AddThemeColorOverride("font_hover_color", Colors.White);
            evoBtn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.02f, 0.02f, 0.90f));
            evoBtn.AddThemeConstantOverride("outline_size", 1);
            var capturedWId = w.Id;
            evoBtn.Pressed += () => OnShopEvolvePressed(capturedWId);
            _shopEvolveBox.AddChild(evoBtn);
        }

        // Keep _shopEvolveBox always visible as the flex spacer between Reroll and Next Stage; spacious 102px dock height!
        _shopEvolveBox.Visible = true;
        _shopBottomPanel.OffsetTop = -112;

        // 2. Shop items themselves are rendered & clicked directly as 3D beveled plaques inside
        //    the 4 velvet compartments by ShopBox3DRenderer (zero 2D shop cards blocking the 3D box!).

        // 3. Current Loadout summary + clickable Mercenary 2D wing formation buttons
        var weaponTags = weapons.Select(w =>
        {
            var d = ArsenalCatalog.FindWeapon(w.Id);
            if (d is null)
                return w.Id;
            var (n, _) = Match3Loc.TrArsenal(_lang, d.Id, w.Evolved ? d.EvolvedName : d.Name, d.Description, w.Evolved);
            return w.Evolved ? $"[color=#ffd55a][b]❖ {n}[/b][/color]" : $"[color=#ffe394]{n}[/color] [color=#b4aa98]Lv.{w.Level}[/color]";
        });
        var accTags = accessories.Select(aId =>
        {
            var d = ArsenalCatalog.FindAccessory(aId);
            return d is null ? aId : Match3Loc.TrArsenal(_lang, d.Id, d.Name, d.Description).Name;
        });
        _shopLoadoutLabel.Text = Match3Loc.FormatForPlatform(
            $"[color=#dccca6][b]{Match3Loc.Tr(_lang, "shop.roster")}：[/b][/color][color=#faf2e0]{string.Join("  |  ", weaponTags)}[/color]" +
            (accessories.Length > 0 ? $"   [color=#a08452]◆[/color]   [color=#d8ecff][b]{string.Join("、", accTags)}[/b][/color]" : string.Empty));

        foreach (var child in _shopMercsBox.GetChildren())
            child.QueueFree();
        if (mercs.Count > 0)
        {
            var hint = new Label { Text = Match3Loc.Tr(_lang, "shop.mercs_hint"), VerticalAlignment = VerticalAlignment.Center };
            hint.AddThemeFontSizeOverride("font_size", 13);
            hint.AddThemeColorOverride("font_color", new Color(0.86f, 0.80f, 0.68f));
            _shopMercsBox.AddChild(hint);

            for (var i = 0; i < mercs.Count; i++)
            {
                var mState = mercs[i];
                var mDef = ArsenalCatalog.FindMercenary(mState.Id);
                var mName = mDef is not null ? Match3Loc.TrArsenal(_lang, mDef.Id, mDef.Name, mDef.Description).Name : mState.Id;
                var wingKey = mState.WingSlot switch { > 0 => "wing.top", < 0 => "wing.bot", _ => "wing.mid" };
                var stars = Match3Loc.FormatForPlatform(new string('★', mState.Star));
                var (gemShape, mercAccent) = mState.Id switch
                {
                    "merc_crossbow" => (0, new Color(0.30f, 0.66f, 1.0f)),
                    "merc_nun" => (1, new Color(0.24f, 0.88f, 0.48f)),
                    "merc_paladin" => (2, new Color(1.0f, 0.68f, 0.20f)),
                    _ => (3, new Color(0.95f, 0.34f, 0.42f))
                };
                var mBtn = new Button
                {
                    Text = $"{mName} {stars} · {Match3Loc.Tr(_lang, wingKey)}",
                    Icon = CreateMercGemIcon(gemShape, mercAccent),
                    CustomMinimumSize = new Vector2(0, 32)
                };
                var pillBox = GothicUiTheme.CreatePanelBox(
                    new Color(0.085f, 0.056f, 0.074f, 0.94f),
                    new Color(mercAccent.R * 0.72f + 0.20f, mercAccent.G * 0.72f + 0.18f, mercAccent.B * 0.72f + 0.16f, 0.86f),
                    borderWidth: 1,
                    cornerRadius: 5,
                    shadowSize: 4);
                pillBox.ContentMarginLeft = 11;
                pillBox.ContentMarginRight = 12;
                pillBox.ContentMarginTop = 4;
                pillBox.ContentMarginBottom = 4;
                var pillHov = (StyleBoxFlat)pillBox.Duplicate();
                pillHov.BgColor = new Color(0.15f, 0.10f, 0.13f, 0.98f);
                pillHov.BorderColor = GothicUiTheme.BrightGold;
                mBtn.AddThemeStyleboxOverride("normal", pillBox);
                mBtn.AddThemeStyleboxOverride("hover", pillHov);
                mBtn.AddThemeStyleboxOverride("pressed", pillBox);
                mBtn.AddThemeColorOverride("font_color", GothicUiTheme.ParchmentIvory);
                mBtn.AddThemeColorOverride("font_hover_color", GothicUiTheme.BrightGold);
                mBtn.AddThemeConstantOverride("h_separation", 8);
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

    private void RebuildActiveSkillBar(List<ActiveSkillSlotState> skills, bool autoCast)
    {
        foreach (var child in _skillBarBox.GetChildren())
            child.QueueFree();

        if (skills.Count == 0)
        {
            _skillBarPanel.OffsetTop = -50;
            // Render 3 sculpted Gothic locked relic sockets rather than a raw text-only debug placeholder!
            for (var s = 0; s < 3; s++)
            {
                var socket = new PanelContainer { CustomMinimumSize = new Vector2(26, 26) };
                socket.AddThemeStyleboxOverride("panel", GothicUiTheme.CreatePanelBox(
                    new Color(0.035f, 0.032f, 0.056f, 0.95f),
                    new Color(0.42f, 0.34f, 0.22f, 0.85f),
                    borderWidth: 1,
                    cornerRadius: 3,
                    shadowSize: 0));
                var glyph = new Label
                {
                    Text = Match3Loc.FormatForPlatform("❖"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                glyph.AddThemeFontSizeOverride("font_size", 12);
                glyph.AddThemeColorOverride("font_color", new Color(0.46f, 0.38f, 0.24f, 0.85f));
                socket.AddChild(glyph);
                _skillBarBox.AddChild(socket);
            }

            var hintLbl = new Label
            {
                Text = Match3Loc.Tr(_lang, "hud.skills_hint"),
                VerticalAlignment = VerticalAlignment.Center,
                Modulate = new Color(0.84f, 0.78f, 0.64f)
            };
            hintLbl.AddThemeFontSizeOverride("font_size", 13);
            _skillBarBox.AddChild(hintLbl);
            return;
        }

        _skillBarPanel.OffsetTop = -76;

        // Mouse-only Auto-Cast toggle right on the skill bar (ON by default; Right-Click board also instant-casts!)
        var autoBtn = new Button
        {
            Text = Match3Loc.Tr(_lang, autoCast ? "hud.autocast_on" : "hud.autocast_off"),
            CustomMinimumSize = new Vector2(92, 54)
        };
        if (autoCast)
            GothicUiTheme.ApplyCrimsonPrimaryButton(autoBtn);
        autoBtn.Pressed += OnToggleAutoCastPressed;
        _skillBarBox.AddChild(autoBtn);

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

        _autoSaveBtn = AddButton(_slotsBox, Match3Loc.Tr(_lang, "hud.auto_save"), OnAutoSavePressed);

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
        }
    }

    private void OnEnterEndlessPressed()
    {
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleEnterEndlessActive);
    }

    private void OnToggleAutoCastPressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleToggleAutoCastActive);
    }

    private void OnTogglePausePressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        _input.CancelTargeting();
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.BattleTogglePauseActive);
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
        Match3AudioManager.Play(Match3Sfx.ShopBuy, 1.15f);
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(augmentId)));
    }

    private void OnSlotRerollPressed(int slotIndex)
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.AugmentRerollActive, JsonSerializer.Serialize(new AugmentRerollRequest(slotIndex)));
    }

    private void OnShopRerollPressed()
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopRerollActive);
    }

    private void OnShopEvolvePressed(string weaponId)
    {
        Match3AudioManager.Play(Match3Sfx.ShopEvolve);
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopEvolveActive, JsonSerializer.Serialize(new ShopEvolveRequest(weaponId)));
    }

    private void OnShopCycleMercWingPressed(int mercIndex)
    {
        Match3AudioManager.Play(Match3Sfx.UiClick);
        var battle = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BattleEntityName);
        battle?.InvokeStrategy(Match3Keys.ShopCycleMercWingActive, JsonSerializer.Serialize(new ShopMercWingRequest(mercIndex)));
    }

    private void OnShopNextStagePressed()
    {
        if (_closingShopBox)
            return;
        Match3AudioManager.Play(Match3Sfx.BoxClose);
        _closingShopBox = true;
        Match3EffectsController.TargetBoxOpen = false;
    }

    private void OnNewGamePressed()
    {
        _input.CancelTargeting();
        var board = _entry.Runtime.SessionManager.ForegroundSession?.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
            return;

        var newSeed = $"run-{Guid.NewGuid().ToString("N")[..10]}";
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

    private static Button AddToolbarButton(Container parent, string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 28)
        };
        btn.AddThemeFontSizeOverride("font_size", 13);
        btn.AddThemeStyleboxOverride("normal", GothicUiTheme.CreatePanelBox(
            new Color(0.095f, 0.105f, 0.165f, 0.96f),
            new Color(0.46f, 0.37f, 0.23f),
            borderWidth: 1,
            cornerRadius: 3,
            shadowSize: 0));
        var norm = (StyleBoxFlat)btn.GetThemeStylebox("normal");
        norm.ContentMarginLeft = 10;
        norm.ContentMarginRight = 11;
        norm.ContentMarginTop = 3;
        norm.ContentMarginBottom = 3;
        var hov = (StyleBoxFlat)norm.Duplicate();
        hov.BgColor = new Color(0.17f, 0.11f, 0.16f, 0.98f);
        hov.BorderColor = GothicUiTheme.BurnishedGold;
        btn.AddThemeStyleboxOverride("hover", hov);
        btn.Pressed += () =>
        {
            Match3AudioManager.Play(Match3Sfx.UiClick);
            onPressed();
        };
        parent.AddChild(btn);
        return btn;
    }

    private static Button AddButton(Container parent, string text, Action onPressed)
    {
        var btn = new Button { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        btn.Pressed += onPressed;
        parent.AddChild(btn);
        return btn;
    }

    private static readonly Dictionary<int, ImageTexture> _mercGemIcons = [];

    private static ImageTexture CreateMercGemIcon(int shape, Color color)
    {
        if (_mercGemIcons.TryGetValue(shape, out var cached))
            return cached;

        const int sz = 14;
        var img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgba8);
        const float mid = (sz - 1) * 0.5f;
        for (var y = 0; y < sz; y++)
        {
            var ny = (y - mid) / mid;
            for (var x = 0; x < sz; x++)
            {
                var nx = (x - mid) / mid;
                var d = shape switch
                {
                    0 => MathF.Sqrt(nx * nx + ny * ny),
                    1 => MathF.Max(MathF.Abs(nx) * 0.866f + MathF.Abs(ny) * 0.5f, MathF.Abs(ny)),
                    2 => MathF.Abs(nx) + MathF.Abs(ny),
                    _ => MathF.Max(MathF.Abs(nx), MathF.Abs(ny))
                };
                if (d <= 0.92f)
                {
                    var isRim = d > 0.72f;
                    var shine = Math.Clamp(1.0f - MathF.Sqrt((nx + 0.25f) * (nx + 0.25f) + (ny + 0.25f) * (ny + 0.25f)) * 0.50f, 0.75f, 1.18f);
                    var c = isRim
                        ? new Color(color.R * 0.35f, color.G * 0.35f, color.B * 0.35f, Math.Clamp((0.92f - d) / 0.18f, 0f, 1f))
                        : new Color(
                            Math.Clamp(color.R * shine, 0f, 1f),
                            Math.Clamp(color.G * shine, 0f, 1f),
                            Math.Clamp(color.B * shine, 0f, 1f),
                            1f);
                    img.SetPixel(x, y, c);
                }
            }
        }

        var tex = ImageTexture.CreateFromImage(img);
        _mercGemIcons[shape] = tex;
        return tex;
    }

    private static string GetMeta(SaveMetaDataEntry entry, string key) =>
        entry.MetaData.TryGetValue(key, out var val) ? val : "?";
}

file static class EntityDataReader
{
    public static bool ReadBool(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, bool fallback = false) =>
        entity is not null && entity.TryGetData<bool>(key, out var value) ? value : fallback;

    public static int ReadInt(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, int fallback = 0) =>
        entity is not null && entity.TryGetData<int>(key, out var value) ? value : fallback;

    public static string? ReadString(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, string? fallback = null) =>
        entity is not null && entity.TryGetData<string>(key, out var value) ? value : fallback;
}
