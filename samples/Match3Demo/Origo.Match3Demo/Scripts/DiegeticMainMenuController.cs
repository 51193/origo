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

    /// <summary>Tracks whether a live run has been started in this session (enables Resume silver bolt).</summary>
    public static bool HasActiveRun { get; set; }

    private readonly Match3Entry _entry;
    private readonly Match3InputController _input;

    private ISessionRun? _trackedSession;
    private GothicStudySceneBuilder.DiegeticDeskMenuRig? _rig;
    private Font? _cjkFont;

    // Minimal floating atmospheric title crest + subtle bottom hover whisper (zero opaque box!)
    private CanvasLayer _overlayLayer = null!;
    private Control _overlayRoot = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private PanelContainer _whisperPanel = null!;
    private Label _whisperLabel = null!;

    private string _lang = Match3Loc.LangZh;
    private BattleDifficulty _difficulty = BattleDifficulty.Normal;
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

        var started = battle?.TryGetData<bool>(Match3Keys.BattleStarted).value ?? true;
        var gameOver = battle?.TryGetData<bool>(Match3Keys.BattleGameOver).value ?? false;
        var victory = battle?.TryGetData<bool>(Match3Keys.BattleVictory).value ?? false;
        var menuPose = Match3EffectsController.MenuPoseAmount;
        if (started && menuPose < 0.25f)
            HasActiveRun = true;
        var interactive = !started && menuPose > 0.72f && _quitSnuffTimer < 0f;

        if (!started)
            Match3EffectsController.BloodMoonMood = _difficulty == BattleDifficulty.BloodMoon;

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
                _scrollsExpanded = false;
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
        var started = battle?.TryGetData<bool>(Match3Keys.BattleStarted).value ?? true;
        if (started || Match3EffectsController.MenuPoseAmount <= 0.72f)
            return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape && _scrollsExpanded)
        {
            _scrollsExpanded = false;
            Match3AudioManager.Play(Match3Sfx.PaperRustle, 0.90f);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is not InputEventMouseButton mb || !mb.Pressed)
            return;

        if (mb.ButtonIndex != MouseButton.Left && mb.ButtonIndex != MouseButton.Right)
            return;

        var gameOver = battle?.TryGetData<bool>(Match3Keys.BattleGameOver).value ?? false;
        var victory = battle?.TryGetData<bool>(Match3Keys.BattleVictory).value ?? false;
        UpdateHoverFromMouse(mb.Position, !gameOver && !victory);

        if (_hoveredScrollSlot is { } slotId)
        {
            HandleScrollClick(slotId, mb.ButtonIndex == MouseButton.Right);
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
        var sysBb = _entry.Context.State.Blackboard.SystemBlackboard;
        var (foundLang, savedLang) = sysBb.TryGet<string>(Match3Keys.SystemLangKey);
        var nextLang = foundLang && savedLang is not null &&
            (string.Equals(savedLang, Match3Loc.LangEn, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(savedLang, Match3Loc.LangZh, StringComparison.OrdinalIgnoreCase))
            ? savedLang.ToLowerInvariant()
            : Match3Loc.LangZh;

        var (foundDiff, savedDiff) = sysBb.TryGet<int>(Match3Keys.SystemDifficultyKey);
        var nextDiff = foundDiff ? Match3Balance.ParseDifficulty(savedDiff) : BattleDifficulty.Normal;

        if (!string.Equals(nextLang, _lang, StringComparison.Ordinal) || nextDiff != _difficulty)
        {
            _lang = nextLang;
            _difficulty = nextDiff;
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

        // Ornate Gothic wrought-brass & obsidian-damask heraldic crest banner — sleek compact height leaves full moon unobstructed!
        var titleCard = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            GrowHorizontal = Control.GrowDirection.Both
        };
        titleCard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        titleCard.OffsetLeft = -280;
        titleCard.OffsetRight = 280;
        titleCard.OffsetTop = 6;
        titleCard.OffsetBottom = 80;
        titleCard.AddThemeStyleboxOverride("panel", GothicUiTheme.CreateOrnateTarotCardStyle(
            "ui_menu_header_banner.png",
            new Color(0.032f, 0.022f, 0.042f, 0.88f),
            new Color(0.84f, 0.68f, 0.36f, 0.90f)));
        _overlayRoot.AddChild(titleCard);

        var titleMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        titleMargin.AddThemeConstantOverride("margin_left", 36);
        titleMargin.AddThemeConstantOverride("margin_right", 36);
        titleMargin.AddThemeConstantOverride("margin_top", 8);
        titleMargin.AddThemeConstantOverride("margin_bottom", 8);
        titleCard.AddChild(titleMargin);

        var titleBox = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleBox.AddThemeConstantOverride("separation", 2);
        titleMargin.AddChild(titleBox);

        _titleLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        GothicUiTheme.StyleGildedTitle(_titleLabel, 28, GothicUiTheme.BrightGold);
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

        // Sleek ornate Gothic wrought-brass bottom whisper banner proportioned cleanly to match the top title crest!
        _whisperPanel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _whisperPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _whisperPanel.OffsetLeft = -295;
        _whisperPanel.OffsetRight = 295;
        _whisperPanel.OffsetTop = -40;
        _whisperPanel.OffsetBottom = -6;
        _whisperPanel.AddThemeStyleboxOverride("panel", GothicUiTheme.CreateOrnateTarotCardStyle(
            "ui_menu_header_banner.png",
            new Color(0.035f, 0.024f, 0.046f, 0.86f),
            new Color(0.80f, 0.64f, 0.34f, 0.84f)));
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

        RefreshLocalizedLabels();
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
                ["difficulty"] = _difficulty.ToString(),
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
                _difficulty = _difficulty == BattleDifficulty.Normal
                    ? BattleDifficulty.BloodMoon
                    : BattleDifficulty.Normal;
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)_difficulty);
                Match3EffectsController.BloodMoonMood = _difficulty == BattleDifficulty.BloodMoon;
                _astrolabeSpinBoost = 1.0f;
                Match3AudioManager.Play(Match3Sfx.AstrolabeTurn, _difficulty == BattleDifficulty.BloodMoon ? 0.92f : 1.08f);
                RefreshLocalizedLabels();
                break;

            case "language":
                _lang = string.Equals(_lang, Match3Loc.LangZh, StringComparison.Ordinal)
                    ? Match3Loc.LangEn
                    : Match3Loc.LangZh;
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemLangKey, _lang);
                _quillDipTimer = 0.55f;
                Match3AudioManager.Play(Match3Sfx.PaperRustle, 1.15f);
                RefreshLocalizedLabels();
                break;

            case "quit":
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

        var bloodBlend = Match3EffectsController.BloodMoonBlend;
        if (GodotObject.IsInstanceValid(_rig.BloodMoonRimLight))
            _rig.BloodMoonRimLight.LightEnergy = bloodBlend * 3.40f * menuPose;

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
                art.LocalLight.LightEnergy = (0.36f + h * 0.85f) * appearEase;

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
        // Vanish title crest & whisper bar completely before t = 0.14 cloth lift so transitions are 100% pure cinema!
        var clothFade = Mathf.Clamp(1f - Match3EffectsController.ClothLiftAmount * 11.5f, 0f, 1f);
        var alpha = Mathf.Clamp((menuPose - 0.25f) / 0.65f, 0f, 1f) * clothFade;
        _overlayRoot.Visible = alpha > 0.01f;
        _overlayRoot.Modulate = new Color(1f, 1f, 1f, alpha);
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
                    "difficulty" => Match3Loc.Tr(
                        _lang,
                        _difficulty == BattleDifficulty.BloodMoon ? "menu.prop.diff.bloodmoon" : "menu.prop.diff.normal"),
                    "language" => Match3Loc.Tr(_lang, "menu.prop.lang"),
                    "quit" => Match3Loc.Tr(_lang, "menu.prop.quit"),
                    _ => art.ActionId
                };
            }
        }

        RefreshScrollLabels();
        UpdateWhisperText();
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
            "difficulty" => Match3Loc.Tr(
                _lang,
                _difficulty == BattleDifficulty.BloodMoon ? "menu.whisper.diff.bloodmoon" : "menu.whisper.diff.normal"),
            "language" => Match3Loc.Tr(_lang, "menu.whisper.lang"),
            "quit" => Match3Loc.Tr(_lang, "menu.whisper.quit"),
            _ => Match3Loc.Tr(_lang, "menu.whisper.idle")
        };
    }
}
