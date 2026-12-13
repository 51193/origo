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
    private Label _topStatsLabel = null!;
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
            Theme = Match3Loc.CreateLocalizedTheme()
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
        panel.OffsetRight = 840;
        panel.OffsetBottom = 58;
        root.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        panel.AddChild(margin);

        _topStatsLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        _topStatsLabel.AddThemeFontSizeOverride("font_size", 17);
        margin.AddChild(_topStatsLabel);
    }

    private void BuildSavePanel(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        panel.OffsetLeft = -330;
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

        _newRunBtn = AddButton(actionRow, string.Empty, OnNewGamePressed);
        _autoSaveBtn = AddButton(actionRow, string.Empty, OnAutoSavePressed);
        _menuBtn = AddButton(actionRow, string.Empty, OnReturnToMenuPressed);

        box.AddChild(new HSeparator());

        _slotsBox = new VBoxContainer();
        _slotsBox.AddThemeConstantOverride("separation", 4);
        box.AddChild(_slotsBox);
    }

    private void BuildActiveSkillBar(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        panel.OffsetLeft = -580;
        panel.OffsetTop = -84;
        panel.OffsetRight = -16;
        panel.OffsetBottom = -14;
        panel.SelfModulate = new Color(1f, 1f, 1f, 0.88f);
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
        _targetingBanner = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _targetingBanner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        _targetingBanner.OffsetLeft = 20;
        _targetingBanner.OffsetRight = 680;
        _targetingBanner.OffsetTop = -56;
        _targetingBanner.OffsetBottom = -16;
        _targetingBanner.AddThemeFontSizeOverride("font_size", 19);
        _targetingBanner.AddThemeConstantOverride("outline_size", 6);
        _targetingBanner.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.03f, 0.08f));
        _targetingBanner.Modulate = new Color(0.42f, 0.95f, 1f);
        root.AddChild(_targetingBanner);
    }

    private void BuildMainMenuOverlay(Control root)
    {
        _mainMenuOverlay = new ColorRect
        {
            Name = "MainMenuOverlay",
            Color = new Color(0.015f, 0.022f, 0.055f, 0.72f),
            Visible = true,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _mainMenuOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_mainMenuOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _mainMenuOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(460, 0) };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.14f, 0.94f),
            BorderColor = new Color(0.62f, 0.52f, 0.32f),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12
        };
        card.AddThemeStyleboxOverride("panel", style);
        center.AddChild(card);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        card.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        margin.AddChild(box);

        _menuTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _menuTitleLabel.AddThemeFontSizeOverride("font_size", 32);
        _menuTitleLabel.Modulate = new Color(0.96f, 0.88f, 0.62f);
        box.AddChild(_menuTitleLabel);

        _menuSubLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.72f, 0.80f, 0.94f)
        };
        _menuSubLabel.AddThemeFontSizeOverride("font_size", 15);
        box.AddChild(_menuSubLabel);

        box.AddChild(new HSeparator());

        _menuResumeBtn = AddMenuButton(box, OnResumeRunPressed);
        _menuResumeBtn.Visible = false;

        _menuStartBtn = AddMenuButton(box, OnStartNewRunFromMenuPressed);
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
            Color = new Color(0.02f, 0.025f, 0.06f, 0.84f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _draftOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_draftOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _draftOverlay.AddChild(center);

        var wrapper = new VBoxContainer();
        wrapper.AddThemeConstantOverride("separation", 18);
        center.AddChild(wrapper);

        _draftHeaderLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _draftHeaderLabel.AddThemeFontSizeOverride("font_size", 32);
        _draftHeaderLabel.Modulate = new Color(0.95f, 0.88f, 0.65f);
        wrapper.AddChild(_draftHeaderLabel);

        _draftCardsBox = new HBoxContainer();
        _draftCardsBox.AddThemeConstantOverride("separation", 20);
        wrapper.AddChild(_draftCardsBox);

        var footer = new CenterContainer();
        wrapper.AddChild(footer);

        _rerollButton = new Button { CustomMinimumSize = new Vector2(260, 40) };
        _rerollButton.Pressed += OnRerollPressed;
        footer.AddChild(_rerollButton);
    }

    private void BuildGameOverOverlay(Control root)
    {
        _gameOverOverlay = new ColorRect
        {
            Name = "GameOverOverlay",
            Color = new Color(0.02f, 0.02f, 0.05f, 0.80f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _gameOverOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_gameOverOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameOverOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(460, 260) };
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

        _gameOverTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _gameOverTitleLabel.AddThemeFontSizeOverride("font_size", 36);
        _gameOverTitleLabel.Modulate = new Color(0.96f, 0.30f, 0.32f);
        box.AddChild(_gameOverTitleLabel);

        _gameOverSubLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_gameOverSubLabel);

        _gameOverSummaryLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _gameOverSummaryLabel.AddThemeFontSizeOverride("font_size", 18);
        box.AddChild(_gameOverSummaryLabel);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);

        _gameOverRetryBtn = AddButton(buttons, string.Empty, OnNewGamePressed);
        _gameOverLoadBtn = AddButton(buttons, string.Empty, OnContinuePressed);
    }

    private void BuildVictoryOverlay(Control root)
    {
        _victoryOverlay = new ColorRect
        {
            Name = "VictoryOverlay",
            Color = new Color(0.03f, 0.025f, 0.06f, 0.82f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _victoryOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_victoryOverlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _victoryOverlay.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(490, 270) };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.09f, 0.16f, 0.96f),
            BorderColor = new Color(0.96f, 0.78f, 0.24f),
            BorderWidthLeft = 3,
            BorderWidthRight = 3,
            BorderWidthTop = 3,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12
        };
        card.AddThemeStyleboxOverride("panel", style);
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

        _victoryTitleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _victoryTitleLabel.AddThemeFontSizeOverride("font_size", 32);
        _victoryTitleLabel.Modulate = new Color(1f, 0.86f, 0.32f);
        box.AddChild(_victoryTitleLabel);

        _victorySubLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        box.AddChild(_victorySubLabel);

        _victorySummaryLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _victorySummaryLabel.AddThemeFontSizeOverride("font_size", 18);
        box.AddChild(_victorySummaryLabel);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);

        _victoryEndlessBtn = AddButton(buttons, string.Empty, OnEnterEndlessPressed);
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

        var comboText = combo >= 2 ? $"   |   {Match3Loc.Tr(_lang, "hud.combo")} x{combo}" : string.Empty;
        var waveStr = endless
            ? $"{wave} ({Match3Loc.Tr(_lang, "hud.endless")})"
            : $"{wave}/{Match3Keys.BattleCampaignMaxWave}";
        var bossTag = hasBoss ? $" {Match3Loc.Tr(_lang, "hud.boss")}" : string.Empty;
        _topStatsLabel.Text =
            $"{Match3Loc.Tr(_lang, "hud.score")} {score}{comboText}   |   " +
            $"{Match3Loc.Tr(_lang, "hud.wave")} {waveStr}{bossTag}   |   " +
            $"{Match3Loc.Tr(_lang, "hud.kills")} {kills}   |   " +
            $"{Match3Loc.Tr(_lang, "hud.augments")} {ownedCount} ({Match3Loc.Tr(_lang, "hud.next")}: {kills}/{nextAugmentKills})";

        if (_input.PendingTargetSkillId is { } targetingId && AugmentCatalog.Find(targetingId) is { } targetDef)
        {
            var (locName, _, _) = Match3Loc.TrAugment(_lang, targetDef);
            _targetingBanner.Visible = true;
            _targetingBanner.Text = string.Format(
                CultureInfo.InvariantCulture,
                Match3Loc.Tr(_lang, "hud.aim_banner"),
                locName);
        }
        else
        {
            _targetingBanner.Visible = false;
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
            var (borderColor, bgColor) = def.Rarity switch
            {
                AugmentRarity.Prismatic => (new Color(0.84f, 0.36f, 0.98f), new Color(0.14f, 0.07f, 0.22f)),
                AugmentRarity.Gold => (new Color(0.96f, 0.74f, 0.20f), new Color(0.18f, 0.14f, 0.06f)),
                _ => (new Color(0.66f, 0.76f, 0.88f), new Color(0.09f, 0.12f, 0.18f))
            };

            var card = new PanelContainer { CustomMinimumSize = new Vector2(290, 300) };
            var style = new StyleBoxFlat
            {
                BgColor = bgColor,
                BorderColor = borderColor,
                BorderWidthLeft = 3,
                BorderWidthRight = 3,
                BorderWidthTop = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 10,
                CornerRadiusTopRight = 10,
                CornerRadiusBottomLeft = 10,
                CornerRadiusBottomRight = 10
            };
            card.AddThemeStyleboxOverride("panel", style);
            _draftCardsBox.AddChild(card);

            var margin = new MarginContainer();
            margin.AddThemeConstantOverride("margin_left", 16);
            margin.AddThemeConstantOverride("margin_right", 16);
            margin.AddThemeConstantOverride("margin_top", 14);
            margin.AddThemeConstantOverride("margin_bottom", 14);
            card.AddChild(margin);

            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 10);
            margin.AddChild(box);

            var tagText = locBadge is not null ? $"{rarityText}  •  {locBadge}" : rarityText;
            var rarityLabel = new Label
            {
                Text = tagText,
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = borderColor
            };
            rarityLabel.AddThemeFontSizeOverride("font_size", 13);
            box.AddChild(rarityLabel);

            var nameLabel = new Label
            {
                Text = locName,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            nameLabel.AddThemeFontSizeOverride("font_size", 20);
            box.AddChild(nameLabel);

            box.AddChild(new HSeparator());

            var descLabel = new Label
            {
                Text = locDesc,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            descLabel.AddThemeFontSizeOverride("font_size", 15);
            box.AddChild(descLabel);

            var capturedId = def.Id;
            var pickBtn = new Button
            {
                Text = Match3Loc.Tr(_lang, "draft.select"),
                CustomMinimumSize = new Vector2(0, 38)
            };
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
                CustomMinimumSize = new Vector2(174, 52),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            if (aiming)
                btn.Modulate = new Color(0.45f, 0.95f, 1f);
            else if (ready)
                btn.Modulate = new Color(0.95f, 0.92f, 0.72f);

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
