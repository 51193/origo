using System;
using System.Collections.Generic;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Pure presentation-layer visual effects controller for the 3D Match-3 demo.
///     Drives score- and combo-scaled camera shake, dynamic burst lighting,
///     3D gem shatter shards, special laser/bomb shockwaves, ambient shimmer lighting,
///     procedural board deck construction, and floating combo callouts.
/// </summary>
public partial class Match3EffectsController : Node
{
    private const int _maxShardsPerBurst = 48;

    /// <summary>Desired open/closed state of the 3D tabletop game box (driven by shop transitions).</summary>
    public static bool TargetBoxOpen { get; set; }

    /// <summary>Current normalized 3D tabletop game-box openness in [0, 1].</summary>
    public static float GameBoxOpenAmount { get; private set; }

    /// <summary>True while either the center brass lock knob or hinged box lids are still non-zero.</summary>
    public static bool IsBoxAnimating { get; private set; }

    /// <summary>Hinged 3D transform applied to the left lid (Match-3 board + all gems) when the box opens.</summary>
    public static Transform3D LeftLidTransform { get; private set; } = Transform3D.Identity;

    /// <summary>
    ///     Current seated-menu camera pose blend in [0, 1] (<c>1.0</c> = first-person seated Main Menu POV,
    ///     <c>0.0</c> = settled overhead tabletop gameplay POV).
    /// </summary>
    public static float MenuPoseAmount { get; private set; } = 1f;

    /// <summary>Current velvet shroud peel progress in [0, 1] (<c>0.0</c> = draped over box, <c>1.0</c> = pulled clear).</summary>
    public static float ClothLiftAmount { get; private set; }

    /// <summary>True while the seamless cloth-lift &amp; camera-arc transition is actively moving.</summary>
    public static bool IsMenuTransitioning { get; private set; }

    /// <summary>Target hover highlight intensity in [0, 1] for the embroidered velvet shroud.</summary>
    public static float ShroudHoverTarget { get; set; }

    /// <summary>True when Blood Moon difficulty atmosphere is active (menu preview or active run).</summary>
    public static bool BloodMoonMood { get; set; }

    /// <summary>Optional deterministic scrub override in [0, 1] used exclusively by automated visual audits.</summary>
    public static float? AuditTransitionOverride { get; set; }

    /// <summary>Optional deterministic shroud hover override in [0, 1] used exclusively by automated visual audits.</summary>
    public static float? AuditShroudHoverOverride { get; set; }

    /// <summary>Current live smooth Blood-Moon atmosphere blend in [0, 1].</summary>
    public static float BloodMoonBlend { get; private set; }

    /// <summary>Seated first-person hunter camera eye position facing the shrouded box &amp; arched window.</summary>
    public static readonly Vector3 SeatedCameraOrigin = new(5.55f, -23.0f, 7.1f);

    /// <summary>Seated camera X-pitch in degrees (looking smoothly across the desk toward the window).</summary>
    public const float SeatedCameraPitchDeg = 69.5f;

    /// <summary>Seated camera vertical FOV in degrees.</summary>
    public const float SeatedCameraFov = 54.5f;

    private readonly Match3Entry _entry;
    private readonly List<ActiveShard> _shards = [];
    private readonly List<ActiveWave> _waves = [];
    private readonly List<ActiveLightFlash> _flashes = [];
    private readonly List<ActiveColorBombSequence> _colorBombs = [];
    private readonly Random _vfxRng = new(20261213);

    private ISessionRun? _trackedSession;
    private int _lastScore;
    private int _lastWaveSeq;
    private int _lastGemEventSeq;
    private string _lastBoardPhase = string.Empty;
    private float _elapsed;

    // Camera shake, Seated-to-Overhead Transition & 3D Game-Box state
    private Camera3D? _trackedCamera;
    private Transform3D _baseCameraTransform;
    private float _baseCameraFov = 42.5f;
    private float _shakeTrauma;
    private OmniLight3D? _boxInteriorLight;
    private OmniLight3D? _boxLeftWingLight;
    private OmniLight3D? _boxRightWingLight;
    private OmniLight3D? _deskCandleLight;
    private StandardMaterial3D? _deskFlameCoreMat;
    private StandardMaterial3D? _deskFlameOuterMat;
    private StandardMaterial3D? _deskFlameHaloMat;
    private StandardMaterial3D? _deskCandlePoolMat;
    private StandardMaterial3D? _deskWaxMat;
    private StandardMaterial3D? _dispenserSlotGlowMat;
    private OmniLight3D? _boardSparkleLight;
    private DirectionalLight3D? _keyLight;
    private GothicCharacterFactory.MoonlightAtmosphereRig? _moonRig;
    private GothicCharacterFactory.CenterLockRig? _centerLockRig;
    private GothicStudySceneBuilder.StudyChamberRig? _studyRig;
    private GothicStudySceneBuilder.VelvetShroudRig? _shroudRig;
    private Transform3D _baseBoardFrameTransform;
    private bool _capturedBoardFrameBase;
    private float _boxProgress;
    private bool _playedLatchForOpen;
    private bool _playedCreakForOpen;
    private float _menuTransitionProgress;
    private bool _playedClothLiftSfx;
    private float _shroudHoverSmooth;
    private float _bloodMoonBlend;
    private bool _isHeadlessSmoke;

    // Floating combo callout UI
    private CanvasLayer? _calloutLayer;
    private Label? _calloutLabel;
    private float _calloutTimer;
    private float _calloutDuration = 0.85f;

    /// <summary>Creates the visual effects controller bound to <paramref name="entry" />.</summary>
    public Match3EffectsController(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        _isHeadlessSmoke = string.Equals(OS.GetEnvironment("ORIGO_MATCH3_SMOKE"), "1", StringComparison.Ordinal);
        _calloutLayer = new CanvasLayer { Name = "ComboCalloutLayer", Layer = 10 };
        AddChild(_calloutLayer);

        var root = new Control
        {
            Name = "CalloutRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _calloutLayer.AddChild(root);

        _calloutLabel = new Label
        {
            Name = "ComboCalloutLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _calloutLabel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _calloutLabel.OffsetLeft = -280;
        _calloutLabel.OffsetRight = 280;
        _calloutLabel.OffsetTop = 58;
        _calloutLabel.OffsetBottom = 138;
        _calloutLabel.AddThemeFontSizeOverride("font_size", 40);
        _calloutLabel.AddThemeConstantOverride("outline_size", 8);
        _calloutLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.05f, 0.12f, 0.92f));
        root.AddChild(_calloutLabel);
    }

    /// <inheritdoc />
    public override void _ExitTree() => ResetVfxState(clearStageRigs: true);

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        var dt = (float)Math.Clamp(delta, 0.0, 0.1);
        _elapsed += dt;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        if (session is null || board is null)
            return;

        var stage = board.GetNodeFromSnd<Node3D>("main");
        if (stage is null || !GodotObject.IsInstanceValid(stage))
            return;

        var score = board.GetData<int>(Match3Keys.BoardScore);
        var waveSeq = board.TryGetData<int>(Match3Keys.BoardClearWaveSeq).value;
        var gemEventSeq = board.TryGetData<int>(Match3Keys.BoardGemEventSeq).value;
        var curPhase = board.GetData<string>(Match3Keys.BoardPhase);
        if (!ReferenceEquals(session, _trackedSession))
        {
            // Session changed (initial boot or Save/Load): sync baseline silently without false shake.
            _trackedSession = session;
            _lastScore = score;
            _lastWaveSeq = waveSeq;
            _lastGemEventSeq = gemEventSeq;
            _lastBoardPhase = curPhase;
            _shakeTrauma = 0f;
            ResetVfxState(clearStageRigs: true);
        }
        else if (score < _lastScore)
        {
            // Board reset (New Game) on the SAME stage: reset transient VFX but keep persistent box/lock rigs!
            _lastScore = score;
            _lastWaveSeq = waveSeq;
            _lastGemEventSeq = gemEventSeq;
            _lastBoardPhase = curPhase;
            _shakeTrauma = 0f;
            ResetVfxState(clearStageRigs: false);
        }

        EnsureBoardDeckBuilt(stage, board);
        EnsureTabletopGameBoxBuilt(stage);
        TrackCamera(stage);

        var battle = session.FindByName(Match3Keys.BattleEntityName);
        var started = battle?.TryGetData<bool>(Match3Keys.BattleStarted).value ?? true;
        if (started && battle is not null)
        {
            var runDiff = Match3Balance.ParseDifficulty(battle.TryGetData<int>(Match3Keys.BattleDifficulty).value);
            BloodMoonMood = runDiff == BattleDifficulty.BloodMoon;
        }

        UpdateMenuTransitionAndShroud(stage, started, dt);

        if (score >= _lastScore && ReferenceEquals(session, _trackedSession))
        {
            if (!string.Equals(curPhase, _lastBoardPhase, StringComparison.Ordinal))
            {
                if (string.Equals(curPhase, Match3Keys.PhaseSwapping, StringComparison.Ordinal))
                    Match3AudioManager.Play(Match3Sfx.TileSwap);
                else if (string.Equals(curPhase, Match3Keys.PhaseReverting, StringComparison.Ordinal))
                    Match3AudioManager.Play(Match3Sfx.TileRevert);
                _lastBoardPhase = curPhase;
            }

            if (score > _lastScore)
            {
                var deltaScore = score - _lastScore;
                _lastScore = score;
                var combo = Math.Max(1, board.GetData<int>(Match3Keys.BoardCombo));
                var scoreFactor = Mathf.Log(1f + deltaScore / 35f) * 0.24f;
                var comboFactor = (combo - 1) * 0.14f;
                _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + Mathf.Clamp(0.14f + scoreFactor + comboFactor, 0.14f, 0.72f));
                TriggerCallout(deltaScore, combo);
            }

            if (waveSeq > _lastWaveSeq)
            {
                _lastWaveSeq = waveSeq;
                var combo = Math.Max(1, board.GetData<int>(Match3Keys.BoardCombo));
                OnClearWaveActivated(session, board, stage, combo, waveSeq);
            }
            else if (waveSeq < _lastWaveSeq)
            {
                _lastWaveSeq = waveSeq;
            }

            if (gemEventSeq > _lastGemEventSeq)
            {
                var newCount = Math.Min(16, gemEventSeq - _lastGemEventSeq);
                _lastGemEventSeq = gemEventSeq;
                OnGemEventsEmitted(session, board, stage, newCount);
            }
            else if (gemEventSeq < _lastGemEventSeq)
            {
                _lastGemEventSeq = gemEventSeq;
            }
        }

        UpdateTabletopGameBox(stage, dt);
        UpdateMoonlightAtmosphere(dt);
        UpdateCameraShake(dt);
        UpdateColorBombSequences(board, stage, dt);
        UpdateVfx(dt);
        UpdateCallout(dt);
        SyncAnimationBarrier(session, board);
    }

    private void SyncAnimationBarrier(ISessionRun session, ISndEntity board)
    {
        // Register presentation-layer Animation Barrier:
        // - BoardFallSettled waits for physical gem gravity + bounce settle
        // - BoardVisualBusy ONLY tracks board-side multi-stage VFX (ColorBomb), NEVER blocking on right-side battle particles!
        // - BattleVisualBusy tracks battle projectiles/death bursts solely for deferring the post-stage Shop!
        board.SetData(Match3Keys.BoardVisualBarrierEnabled, true);

        var allSettled = true;
        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill || !entity.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                continue;
            if (!TileVisualSyncStrategy.IsTilePhysicallySettled(entity))
            {
                allSettled = false;
                break;
            }
        }

        board.SetData(Match3Keys.BoardFallSettled, allSettled);
        board.SetData(Match3Keys.BoardVisualBusy, _colorBombs.Count > 0);
        board.SetData(Match3Keys.BattleVisualBusy, BattleArenaRenderer.HasActiveCombatProjectiles);
    }

    private void EnsureTabletopGameBoxBuilt(Node3D stage)
    {
        var existingBox = stage.GetNodeOrNull<Node3D>("GameBoxInterior");
        if (existingBox is null)
        {
            _boxInteriorLight = GothicCharacterFactory.BuildTabletopGameBox(stage);
            var frame = stage.GetNodeOrNull<Node3D>("BoardFrame");
            if (frame is not null)
            {
                _baseBoardFrameTransform = frame.Transform;
                _capturedBoardFrameBase = true;
            }
        }
        else if (_boxInteriorLight is null || !GodotObject.IsInstanceValid(_boxInteriorLight))
        {
            _boxInteriorLight = existingBox.GetNodeOrNull<OmniLight3D>("BoxInteriorLight");
        }

        if (_boxLeftWingLight is null || !GodotObject.IsInstanceValid(_boxLeftWingLight))
            _boxLeftWingLight = stage.GetNodeOrNull<OmniLight3D>("GameBoxInterior/BoxLeftWingLight");
        if (_boxRightWingLight is null || !GodotObject.IsInstanceValid(_boxRightWingLight))
            _boxRightWingLight = stage.GetNodeOrNull<OmniLight3D>("GameBoxInterior/BoxRightWingLight");

        if (_deskCandleLight is null || !GodotObject.IsInstanceValid(_deskCandleLight))
        {
            var candleRoot = stage.GetNodeOrNull<Node3D>("GameBoxInterior/StudyTableProps/DeskCandlestick");
            if (candleRoot is not null && GodotObject.IsInstanceValid(candleRoot))
            {
                _deskCandleLight = candleRoot.GetNodeOrNull<OmniLight3D>("DeskCandleLight");
                _deskCandlePoolMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleDeskWarmPool")?.MaterialOverride as StandardMaterial3D;
                _deskWaxMat = candleRoot.GetNodeOrNull<MeshInstance3D>("DeskWaxPool")?.MaterialOverride as StandardMaterial3D;
                _deskFlameCoreMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleFlameNode_0/FlameCore")?.MaterialOverride as StandardMaterial3D;
                _deskFlameOuterMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleFlameNode_0/FlameOuter")?.MaterialOverride as StandardMaterial3D;
                _deskFlameHaloMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleFlameNode_0/FlameHalo")?.MaterialOverride as StandardMaterial3D;
            }
        }

        if (_dispenserSlotGlowMat is null || !GodotObject.IsInstanceValid(_dispenserSlotGlowMat))
            _dispenserSlotGlowMat = stage.GetNodeOrNull<MeshInstance3D>("BoardDecor/GemDispenserChute/DispenserSlotGlow")?.MaterialOverride as StandardMaterial3D;

        if (_moonRig is null || !GodotObject.IsInstanceValid(_moonRig.WindowCaster))
        {
            var oldMoon = stage.GetNodeOrNull<Node3D>("MoonlightAtmosphereRig");
            if (oldMoon is not null && GodotObject.IsInstanceValid(oldMoon))
            {
                stage.RemoveChild(oldMoon);
                oldMoon.QueueFree();
            }
            _moonRig = GothicCharacterFactory.BuildMoonlightAtmosphere(stage);
        }

        if (_centerLockRig is null || !GodotObject.IsInstanceValid(_centerLockRig.LidRoot))
        {
            var oldLock = stage.GetNodeOrNull<Node3D>("CenterLockAssembly");
            if (oldLock is not null && GodotObject.IsInstanceValid(oldLock))
            {
                stage.RemoveChild(oldLock);
                oldLock.QueueFree();
            }
            _centerLockRig = GothicCharacterFactory.BuildCenterLockAssembly(stage);
        }

        if (_studyRig is null || !GodotObject.IsInstanceValid(_studyRig.Root))
        {
            var oldStudy = stage.GetNodeOrNull<Node3D>("GothicStudyChamber");
            if (oldStudy is not null && GodotObject.IsInstanceValid(oldStudy))
            {
                stage.RemoveChild(oldStudy);
                oldStudy.QueueFree();
            }
            _studyRig = GothicStudySceneBuilder.BuildGothicStudyChamber(stage);
        }

        if (_shroudRig is null || !GodotObject.IsInstanceValid(_shroudRig.Root))
        {
            var oldShroud = stage.GetNodeOrNull<Node3D>("VelvetTableShroud");
            if (oldShroud is not null && GodotObject.IsInstanceValid(oldShroud))
            {
                stage.RemoveChild(oldShroud);
                oldShroud.QueueFree();
            }
            _shroudRig = GothicStudySceneBuilder.BuildTableShroud(stage);
        }

        if (_keyLight is null || !GodotObject.IsInstanceValid(_keyLight))
            _keyLight = stage.GetNodeOrNull<DirectionalLight3D>("KeyLight");

        if (_boardSparkleLight is null || !GodotObject.IsInstanceValid(_boardSparkleLight))
        {
            _boardSparkleLight = stage.GetNodeOrNull<OmniLight3D>("BoardSparkleLight");
            if (_boardSparkleLight is null)
            {
                _boardSparkleLight = new OmniLight3D
                {
                    Name = "BoardSparkleLight",
                    Position = new Vector3(0f, 0f, 2.5f),
                    LightColor = new Color(0.90f, 0.94f, 1.0f),
                    LightEnergy = 0f,
                    OmniRange = 5.6f,
                    OmniAttenuation = 1.75f
                };
                stage.AddChild(_boardSparkleLight);
            }
        }
    }

    private void UpdateMenuTransitionAndShroud(Node3D stage, bool started, float dt)
    {
        if (AuditTransitionOverride.HasValue)
        {
            _menuTransitionProgress = Mathf.Clamp(AuditTransitionOverride.Value, 0f, 1f);
        }
        else if (_isHeadlessSmoke)
        {
            _menuTransitionProgress = started ? 1f : 0f;
        }
        else
        {
            var target = started ? 1f : 0f;
            var speed = started ? (1f / 1.48f) : (1f / 1.15f);
            if (_menuTransitionProgress < target)
            {
                if (!_playedClothLiftSfx && _menuTransitionProgress < 0.08f)
                {
                    _playedClothLiftSfx = true;
                    Match3AudioManager.Play(Match3Sfx.ClothLift, 1.0f);
                }
                _menuTransitionProgress = MathF.Min(target, _menuTransitionProgress + dt * speed);
            }
            else if (_menuTransitionProgress > target)
            {
                if (_playedClothLiftSfx && _menuTransitionProgress > 0.92f)
                {
                    _playedClothLiftSfx = false;
                    Match3AudioManager.Play(Match3Sfx.ClothLift, 0.85f);
                }
                _menuTransitionProgress = MathF.Max(target, _menuTransitionProgress - dt * speed);
            }
        }

        // Phase A [0.00 .. 0.86]: Embroidered velvet cloth waves up & glides backward off the collector's box
        var liftT = Mathf.Clamp(_menuTransitionProgress / 0.86f, 0f, 1f);
        ClothLiftAmount = liftT * liftT * (3f - 2f * liftT);

        // Phase B [0.15 .. 1.00]: Camera rises smoothly along a forward-leaning Bezier arc from seated hunter POV into overhead gameplay POV
        var camT = Mathf.Clamp((_menuTransitionProgress - 0.15f) / 0.85f, 0f, 1f);
        var camEase = camT * camT * (3f - 2f * camT);
        MenuPoseAmount = 1f - camEase;
        IsMenuTransitioning = _menuTransitionProgress > 0.005f && _menuTransitionProgress < 0.995f;

        // Smooth hover ripple on the shroud while in Main Menu
        var hoverGoal = AuditShroudHoverOverride ?? (MenuPoseAmount > 0.75f ? ShroudHoverTarget : 0f);
        _shroudHoverSmooth = AuditShroudHoverOverride.HasValue
            ? hoverGoal
            : Mathf.Lerp(_shroudHoverSmooth, hoverGoal, MathF.Min(1f, dt * 8.5f));

        if (_shroudRig is not null && GodotObject.IsInstanceValid(_shroudRig.Root))
        {
            var visible = ClothLiftAmount < 0.88f;
            _shroudRig.Root.Visible = visible;
            if (visible)
            {
                _shroudRig.ClothShader.SetShaderParameter("u_lift", ClothLiftAmount);
                _shroudRig.ClothShader.SetShaderParameter("u_hover", _shroudHoverSmooth);
                _shroudRig.ClothShader.SetShaderParameter("u_time", _elapsed);
                _shroudRig.ClothShader.SetShaderParameter("u_blood_moon", _bloodMoonBlend);

                var showTassels = ClothLiftAmount < 0.05f;
                for (var i = 0; i < _shroudRig.CornerTassels.Count; i++)
                {
                    var tNode = _shroudRig.CornerTassels[i];
                    if (!GodotObject.IsInstanceValid(tNode))
                        continue;
                    tNode.Visible = showTassels;
                    if (showTassels)
                    {
                        // Corner tassels stay tucked gently beneath the waterfall pleats (ZERO sharp bottom-left gold poke!)
                        var baseY = i < 2 ? -6.24f : 6.24f;
                        var pos = tNode.Position;
                        tNode.Position = new Vector3(pos.X, baseY, -4.90f);
                    }
                }

                if (GodotObject.IsInstanceValid(_shroudRig.HoverLight))
                {
                    var crestFade = 1f - ClothLiftAmount;
                    _shroudRig.HoverLight.LightEnergy = (0.36f + 1.15f * _shroudHoverSmooth) * crestFade;
                }

                if (GodotObject.IsInstanceValid(_shroudRig.HoverPeekLight))
                {
                    // Warm golden treasure glint revealing the antique-brass ring-pull beneath the deep upper arch shadow pocket!
                    var peekFade = 1f - MathF.Min(1f, ClothLiftAmount * 8f);
                    _shroudRig.HoverPeekLight.LightEnergy = 2.65f * _shroudHoverSmooth * peekFade;
                }

                if (GodotObject.IsInstanceValid(_shroudRig.HoverCastShadow))
                {
                    var shadowAlpha = _shroudHoverSmooth * (1f - MathF.Min(1f, ClothLiftAmount * 8f)) * 0.96f;
                    _shroudRig.HoverCastShadow.Visible = shadowAlpha > 0.02f;
                    _shroudRig.HoverCastShadowMat.AlbedoColor = new Color(0.002f, 0.001f, 0.004f, shadowAlpha);
                }

                // Grounded velvet-to-box cast shadow hugging the diagonal rising hem across the exposed walnut chest face during early peel (04)!
                if (GodotObject.IsInstanceValid(_shroudRig.LiftCastShadow))
                {
                    var peelEnv = Mathf.Clamp(ClothLiftAmount / 0.11f, 0f, 1f) * (1f - Mathf.Clamp((ClothLiftAmount - 0.24f) / 0.28f, 0f, 1f));
                    var liftShadowAlpha = peelEnv * 0.98f;
                    _shroudRig.LiftCastShadow.Visible = liftShadowAlpha > 0.02f;
                    _shroudRig.LiftCastShadow.Position = new Vector3(
                        11.6f - (ClothLiftAmount - 0.11f) * 14.0f,
                        -6.08f,
                        -2.25f + (ClothLiftAmount - 0.11f) * 5.0f);
                    _shroudRig.LiftCastShadow.RotationDegrees = new Vector3(90f, 0f, 22f);
                    _shroudRig.LiftCastShadowMat.AlbedoColor = new Color(0.002f, 0.001f, 0.004f, liftShadowAlpha);
                    var deskShadow = _shroudRig.Root.GetNodeOrNull<MeshInstance3D>("AirborneClothDeskShadow");
                    if (deskShadow is not null && GodotObject.IsInstanceValid(deskShadow))
                    {
                        deskShadow.Visible = liftShadowAlpha > 0.02f;
                        deskShadow.Position = new Vector3(20.6f - (ClothLiftAmount - 0.11f) * 8.0f, -1.6f + (ClothLiftAmount - 0.11f) * 6.0f, -5.042f);
                    }
                    var dustMotes = _shroudRig.Root.GetNodeOrNull<CpuParticles3D>("ClothLiftDustMotes");
                    if (dustMotes is not null && GodotObject.IsInstanceValid(dustMotes))
                    {
                        var showMotes = ClothLiftAmount > 0.05f && ClothLiftAmount < 0.42f;
                        dustMotes.Visible = showMotes;
                        dustMotes.Emitting = showMotes;
                    }
                }
            }
        }

        // Keep the right lid (BattleArenaRoot) continuously visible now that the velvet shroud is hardware Z-buffered opaque!
        var arena = stage.GetNodeOrNull<Node3D>("BattleArenaRoot");
        if (arena is not null && GodotObject.IsInstanceValid(arena))
            arena.Visible = true;

        // Unified physical study tabletop: ALL flanking props (Candle+Bolts, Bestiary Chart+Silver Dagger, Midnight-Navy Field Ledger,
        // Smoked-Garnet Phial, Brass Compass) stay 100% permanently seated at their real world coordinates across 01->06
        // (ZERO prop teleportation, ZERO pop-in, ZERO box-wall clipping — back-flank props naturally emerge from behind the tall box as the camera rises!).
        var propsRoot = stage.GetNodeOrNull<Node3D>("GameBoxInterior/StudyTableProps");
        if (propsRoot is not null && GodotObject.IsInstanceValid(propsRoot))
        {
            var showDeskProps = GameBoxOpenAmount < 0.30f;
            propsRoot.Visible = showDeskProps;
            if (showDeskProps)
            {
                string[] staticDeskProps = ["DeskBloodVial", "DeskAstrolabeCompass", "DeskParchments", "DeskGrimoire"];
                foreach (var propName in staticDeskProps)
                {
                    var prop = propsRoot.GetNodeOrNull<Node3D>(propName);
                    if (prop is not null && GodotObject.IsInstanceValid(prop))
                    {
                        prop.Visible = true;
                        prop.Scale = Vector3.One;
                    }
                }
            }
        }
    }

    private void UpdateMoonlightAtmosphere(float dt)
    {
        // Smoothly interpolate Blood Moon eclipse lighting atmosphere across study & desk
        var targetMood = BloodMoonMood ? 1f : 0f;
        _bloodMoonBlend = AuditTransitionOverride.HasValue
            ? targetMood
            : Mathf.Lerp(_bloodMoonBlend, targetMood, MathF.Min(1f, dt * 3.4f));
        BloodMoonBlend = _bloodMoonBlend;

        // Occasional gentle night-breeze gusts sweeping the curtains every ~8-12s
        var gustEnvelope = MathF.Max(0f, MathF.Sin(_elapsed * 0.31f) * MathF.Sin(_elapsed * 0.17f + 0.9f));
        var gust = gustEnvelope * gustEnvelope;

        if (_keyLight is not null && GodotObject.IsInstanceValid(_keyLight))
        {
            // Clean neutral-silver moonlight in Normal mode; restrained rose-crimson rim tint in Blood Moon (NO muddy red wash!)
            var menuCrimson = new Color(0.96f, 0.66f, 0.70f);
            var gameCrimson = new Color(0.86f, 0.76f, 0.82f);
            var silverMoon = new Color(0.84f, 0.89f, 0.98f);
            var bloodTarget = gameCrimson.Lerp(menuCrimson, MenuPoseAmount);
            _keyLight.LightColor = silverMoon.Lerp(bloodTarget, _bloodMoonBlend);
            var midArcGlareDip = 4f * MenuPoseAmount * (1f - MenuPoseAmount);
            _keyLight.LightEnergy = Mathf.Lerp(1.24f, 1.32f, MenuPoseAmount) - 0.18f * midArcGlareDip;
        }

        if (_studyRig is not null && GodotObject.IsInstanceValid(_studyRig.Root))
        {
            var silverSky = new Color(0.76f, 0.88f, 1.05f);
            var crimsonSky = new Color(1.00f, 0.24f, 0.28f);
            _studyRig.WindowSkyMaterial.Emission = silverSky.Lerp(crimsonSky, _bloodMoonBlend);
            _studyRig.WindowSkyMaterial.AlbedoColor = new Color(0.95f, 0.98f, 1.04f).Lerp(new Color(1.0f, 0.44f, 0.44f), _bloodMoonBlend);
            _studyRig.WindowSkyMaterial.EmissionEnergyMultiplier = Mathf.Lerp(0.88f, 1.24f, _bloodMoonBlend);

            var haloCol = new Color(0.72f, 0.86f, 1.0f, 0.42f).Lerp(new Color(1.0f, 0.20f, 0.24f, 0.58f), _bloodMoonBlend);
            _studyRig.WindowHaloMaterial.AlbedoColor = haloCol;

            var shaftBaseCol = new Color(0.68f, 0.84f, 1.0f).Lerp(new Color(0.98f, 0.28f, 0.34f), _bloodMoonBlend);
            for (var i = 0; i < _studyRig.VolumetricBeamMaterials.Count; i++)
            {
                var mat = _studyRig.VolumetricBeamMaterials[i];
                var a = (0.072f + 0.022f * MathF.Sin(_elapsed * 0.55f + i * 1.3f) + 0.022f * gust) * MenuPoseAmount;
                mat.AlbedoColor = new Color(shaftBaseCol.R, shaftBaseCol.G, shaftBaseCol.B, a);
            }

            // Drive dynamic moonlight / Blood-Moon Fresnel rim lighting on the midnight-indigo study curtains!
            _studyRig.CurtainShader.SetShaderParameter("u_blood_moon", _bloodMoonBlend);

            // Gentle breeze sway on the fluted interior study curtains
            for (var i = 0; i < _studyRig.WindowCurtains.Count; i++)
            {
                var c = _studyRig.WindowCurtains[i];
                if (!GodotObject.IsInstanceValid(c))
                    continue;
                var sway = MathF.Sin(_elapsed * 1.25f + i * 0.85f) * 1.4f + gust * 3.8f;
                c.RotationDegrees = new Vector3(90f, sway * (i < 4 ? 1f : -1f), 0f);
            }

            // Flickering cathedral wall sconces: warm golden fire in Normal -> eerie crimson ritual flames under Blood Moon!
            var sconceLightCol = new Color(1.0f, 0.68f, 0.34f).Lerp(new Color(1.0f, 0.12f, 0.16f), _bloodMoonBlend);
            var sconceBaseEnergy = Mathf.Lerp(4.15f, 5.10f, _bloodMoonBlend);
            for (var i = 0; i < _studyRig.SconceLights.Count; i++)
            {
                var l = _studyRig.SconceLights[i];
                if (!GodotObject.IsInstanceValid(l))
                    continue;
                var f = 0.88f + 0.12f * MathF.Sin(_elapsed * 8.1f + i * 2.1f) * MathF.Cos(_elapsed * 4.7f + i);
                l.LightColor = sconceLightCol;
                l.LightEnergy = (sconceBaseEnergy * f) * (0.28f + 0.72f * MenuPoseAmount);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SconceFlameCoreMaterial))
            {
                _studyRig.SconceFlameCoreMaterial.AlbedoColor = new Color(1.0f, 0.95f, 0.72f).Lerp(new Color(1.0f, 0.36f, 0.32f), _bloodMoonBlend);
                _studyRig.SconceFlameCoreMaterial.Emission = new Color(1.0f, 0.82f, 0.36f).Lerp(new Color(1.0f, 0.06f, 0.10f), _bloodMoonBlend);
                _studyRig.SconceFlameCoreMaterial.EmissionEnergyMultiplier = Mathf.Lerp(3.8f, 4.75f, _bloodMoonBlend);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SconceFlameHaloMaterial))
            {
                _studyRig.SconceFlameHaloMaterial.AlbedoColor = new Color(1.0f, 0.56f, 0.16f, 0.48f)
                    .Lerp(new Color(1.0f, 0.08f, 0.12f, 0.70f), _bloodMoonBlend);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SconceWaxMaterial))
            {
                _studyRig.SconceWaxMaterial.Emission = new Color(0.32f, 0.18f, 0.06f).Lerp(new Color(0.72f, 0.06f, 0.10f), _bloodMoonBlend);
                _studyRig.SconceWaxMaterial.EmissionEnergyMultiplier = Mathf.Lerp(0.10f, 0.40f, _bloodMoonBlend);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SeatedFillLight))
            {
                // Preserve rich warm-gold candlelight pools in Blood Moon so gold trim stays truly GOLD against crimson moonlight!
                var fillWarm = new Color(1.0f, 0.82f, 0.56f).Lerp(new Color(1.0f, 0.68f, 0.48f), _bloodMoonBlend * 0.45f);
                _studyRig.SeatedFillLight.LightColor = fillWarm;
                var fillFactor = Mathf.Clamp(MenuPoseAmount * 1.05f + (1f - MenuPoseAmount) * 0.35f, 0f, 1.12f);
                _studyRig.SeatedFillLight.LightEnergy = 3.05f * fillFactor;
            }

            if (GodotObject.IsInstanceValid(_studyRig.ChamberBounceLight))
            {
                // Preserve crisp cool midnight-indigo architectural shadows even during Blood Moon (prevents red-on-red flattening in 03!)
                var coolBounce = new Color(0.76f, 0.80f, 0.92f);
                var bloodBounce = new Color(0.42f, 0.48f, 0.84f);
                _studyRig.ChamberBounceLight.LightColor = coolBounce.Lerp(bloodBounce, _bloodMoonBlend * 0.88f);
                _studyRig.ChamberBounceLight.LightEnergy = Mathf.Lerp(2.95f, 3.15f, _bloodMoonBlend) * (0.35f + 0.65f * MenuPoseAmount);
            }

            if (GodotObject.IsInstanceValid(_studyRig.LeftWallWarmFill))
            {
                // Symmetric architectural cool-indigo fill separating dark curtains & bookshelves cleanly in Blood Moon!
                var coolWall = new Color(0.76f, 0.82f, 0.96f);
                var bloodWall = new Color(0.56f, 0.50f, 0.82f);
                _studyRig.LeftWallWarmFill.LightColor = coolWall.Lerp(bloodWall, _bloodMoonBlend * 0.82f);
                _studyRig.LeftWallWarmFill.LightEnergy = Mathf.Lerp(3.25f, 3.85f, _bloodMoonBlend) * (0.35f + 0.65f * MenuPoseAmount);
            }

            foreach (var bLight in _studyRig.BookshelfLights)
            {
                if (!GodotObject.IsInstanceValid(bLight))
                    continue;
                var warmBook = new Color(1.0f, 0.78f, 0.48f);
                var crimsonBook = new Color(1.0f, 0.30f, 0.28f);
                bLight.LightColor = warmBook.Lerp(crimsonBook, _bloodMoonBlend * 0.78f);
                bLight.LightEnergy = Mathf.Lerp(4.05f, 4.75f, _bloodMoonBlend) * (0.30f + 0.70f * MenuPoseAmount);
            }

            if (GodotObject.IsInstanceValid(_studyRig.BoxFrontShowcaseLight))
            {
                // Warm showcase fill illuminating carved walnut front drawer panels & brass diamond pull clearly during early peel (04/05)!
                var frontCol = new Color(1.0f, 0.80f, 0.52f).Lerp(new Color(1.0f, 0.66f, 0.46f), _bloodMoonBlend * 0.40f);
                _studyRig.BoxFrontShowcaseLight.LightColor = frontCol;
                var peelLift = MathF.Sin(Mathf.Clamp(ClothLiftAmount * 2.2f, 0f, 1f) * MathF.PI) * 1.15f;
                var showFactor = Mathf.Clamp(MenuPoseAmount * 1.15f + (1f - MenuPoseAmount) * 0.25f, 0f, 1.25f);
                _studyRig.BoxFrontShowcaseLight.LightEnergy = (3.25f + peelLift) * showFactor;
            }

            for (var i = 0; i < _studyRig.SconceFlames.Count; i++)
            {
                var fl = _studyRig.SconceFlames[i];
                if (!GodotObject.IsInstanceValid(fl))
                    continue;
                var s = 0.92f + 0.12f * MathF.Sin(_elapsed * 11.4f + i * 1.7f);
                fl.Scale = new Vector3(s, s, 0.90f + 0.18f * MathF.Cos(_elapsed * 9.2f + i));
            }
        }

        if (_moonRig is null)
            return;

        for (var i = 0; i < _moonRig.LeftCurtains.Count; i++)
        {
            var strip = _moonRig.LeftCurtains[i];
            if (!GodotObject.IsInstanceValid(strip))
                continue;
            // Lower strips billow further inward with natural phase lag
            var weight = 0.25f + i * 0.30f;
            var phase = _elapsed * 1.45f - i * 0.65f;
            var idleSway = MathF.Sin(phase) * 0.22f * weight;
            var gustPush = (1.85f + 0.90f * MathF.Sin(phase * 1.35f)) * gust * weight;
            strip.Position = new Vector3(-14.2f + idleSway + gustPush, 6.8f - i * 4.5f, -0.25f);
            strip.RotationDegrees = new Vector3(0f, 0f, -2.5f * idleSway - 6.5f * gust * weight);
        }

        for (var i = 0; i < _moonRig.RightCurtains.Count; i++)
        {
            var strip = _moonRig.RightCurtains[i];
            if (!GodotObject.IsInstanceValid(strip))
                continue;
            var weight = 0.25f + i * 0.28f;
            var phase = _elapsed * 1.32f - i * 0.72f + 1.4f;
            var idleSway = MathF.Sin(phase) * 0.20f * weight;
            var gustPush = (1.65f + 0.80f * MathF.Sin(phase * 1.25f)) * gust * weight;
            strip.Position = new Vector3(14.4f - idleSway - gustPush, 6.8f - i * 4.5f, -0.25f);
            strip.RotationDegrees = new Vector3(0f, 0f, 2.2f * idleSway + 5.8f * gust * weight);
        }

        // Animate warm indirect Sanctum brazier firelight bounce (dims smoothly as the shop box opens)
        if (GodotObject.IsInstanceValid(_moonRig.TorchBounceLight))
        {
            var closedFactor = 1f - GameBoxOpenAmount;
            var flicker = 0.88f + 0.12f * MathF.Sin(_elapsed * 7.3f) * MathF.Cos(_elapsed * 4.1f);
            _moonRig.TorchBounceLight.LightEnergy = 0.38f * flicker * closedFactor;
        }

        if (_deskCandleLight is not null && GodotObject.IsInstanceValid(_deskCandleLight))
        {
            var candleFlicker = 0.90f + 0.10f * MathF.Sin(_elapsed * 8.9f + 0.7f) * MathF.Cos(_elapsed * 5.3f);
            _deskCandleLight.LightColor = new Color(1.0f, 0.58f, 0.20f).Lerp(new Color(1.0f, 0.12f, 0.16f), _bloodMoonBlend);
            _deskCandleLight.LightEnergy = Mathf.Lerp(4.65f, 5.45f, _bloodMoonBlend) * candleFlicker;
        }

        if (_deskFlameCoreMat is not null && GodotObject.IsInstanceValid(_deskFlameCoreMat))
        {
            _deskFlameCoreMat.AlbedoColor = new Color(1.0f, 0.94f, 0.64f).Lerp(new Color(1.0f, 0.32f, 0.28f), _bloodMoonBlend);
            _deskFlameCoreMat.Emission = new Color(1.0f, 0.84f, 0.36f).Lerp(new Color(1.0f, 0.05f, 0.09f), _bloodMoonBlend);
            _deskFlameCoreMat.EmissionEnergyMultiplier = Mathf.Lerp(2.65f, 3.60f, _bloodMoonBlend);
        }

        if (_deskFlameOuterMat is not null && GodotObject.IsInstanceValid(_deskFlameOuterMat))
        {
            _deskFlameOuterMat.AlbedoColor = new Color(1.0f, 0.50f, 0.10f, 0.62f)
                .Lerp(new Color(1.0f, 0.08f, 0.14f, 0.78f), _bloodMoonBlend);
        }

        if (_deskFlameHaloMat is not null && GodotObject.IsInstanceValid(_deskFlameHaloMat))
        {
            _deskFlameHaloMat.AlbedoColor = new Color(1.0f, 0.56f, 0.14f, 0.36f)
                .Lerp(new Color(1.0f, 0.08f, 0.14f, 0.60f), _bloodMoonBlend);
        }

        if (_deskCandlePoolMat is not null && GodotObject.IsInstanceValid(_deskCandlePoolMat))
        {
            _deskCandlePoolMat.AlbedoColor = new Color(1.0f, 0.46f, 0.12f, 0.18f)
                .Lerp(new Color(1.0f, 0.08f, 0.12f, 0.34f), _bloodMoonBlend);
        }

        if (_deskWaxMat is not null && GodotObject.IsInstanceValid(_deskWaxMat))
        {
            _deskWaxMat.Emission = new Color(0.52f, 0.30f, 0.10f).Lerp(new Color(0.70f, 0.06f, 0.10f), _bloodMoonBlend);
            _deskWaxMat.EmissionEnergyMultiplier = Mathf.Lerp(0.22f, 0.44f, _bloodMoonBlend);
        }

        if (_dispenserSlotGlowMat is not null && GodotObject.IsInstanceValid(_dispenserSlotGlowMat))
        {
            var isFalling = string.Equals(_lastBoardPhase, Match3Keys.PhaseFalling, StringComparison.Ordinal);
            var dispenseBoost = isFalling ? 1.85f : 1.0f;
            var slitCol = new Color(0.92f, 0.74f, 0.36f).Lerp(new Color(0.72f, 0.92f, 1.0f), _bloodMoonBlend * 0.55f);
            _dispenserSlotGlowMat.Emission = slitCol;
            _dispenserSlotGlowMat.EmissionEnergyMultiplier = 0.34f * dispenseBoost;
            _dispenserSlotGlowMat.AlbedoColor = new Color(slitCol.R, slitCol.G, slitCol.B, isFalling ? 0.42f : 0.20f);
        }

        // Organic wandering moonlight glint drifting across the Match-3 gem board.
        // Color-contrast calibrated via side-by-side Blood Moon visual study:
        // - Normal (cool moonlight): warm-pearl silver contrast keeps gems jewel-bright without glare.
        // - Blood Moon (crimson wash): cold lunar silver-cyan contrast cuts cleanly through the red mood (~2.3x photopic luminance vs monochrome red).
        var boardVisibleFactor = Mathf.Clamp((1f - MenuPoseAmount * 1.25f) * (1f - GameBoxOpenAmount * 1.25f), 0f, 1f);
        var wanderX = MathF.Sin(_elapsed * 0.62f) * 2.75f + MathF.Sin(_elapsed * 0.27f + 1.35f) * 1.15f;
        var wanderY = MathF.Cos(_elapsed * 0.47f + 0.40f) * 2.50f + MathF.Cos(_elapsed * 0.21f + 2.25f) * 1.05f;
        var wanderZ = 2.45f + 0.35f * MathF.Sin(_elapsed * 0.71f);
        var wanderPos = new Vector3(wanderX, wanderY, wanderZ);
        var wanderPulse = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.35f);
        var omniCol = new Color(0.92f, 0.95f, 1.0f).Lerp(new Color(0.70f, 0.93f, 1.0f), _bloodMoonBlend);
        var diffuseCol = new Color(0.92f, 0.95f, 1.0f).Lerp(new Color(0.74f, 0.95f, 1.0f), _bloodMoonBlend);
        var specCol = new Color(1.0f, 0.97f, 0.90f).Lerp(new Color(0.90f, 0.98f, 1.0f), _bloodMoonBlend);
        var omniEnergy = Mathf.Lerp(0.96f, 1.38f, _bloodMoonBlend);
        var shaderBoost = Mathf.Lerp(1.05f, 1.34f, _bloodMoonBlend);
        if (_boardSparkleLight is not null && GodotObject.IsInstanceValid(_boardSparkleLight))
        {
            _boardSparkleLight.Position = wanderPos;
            _boardSparkleLight.LightColor = omniCol;
            _boardSparkleLight.LightEnergy = omniEnergy * wanderPulse * boardVisibleFactor;
        }

        TileVfxLibrary.UpdateBoardWanderLight(wanderPos, boardVisibleFactor * wanderPulse * shaderBoost, diffuseCol, specCol);

        for (var i = 0; i < _moonRig.BeamMaterials.Count; i++)
        {
            var mat = _moonRig.BeamMaterials[i];
            var col = mat.AlbedoColor;
            col.A = (0.055f + 0.022f * MathF.Sin(_elapsed * 0.52f + i * 1.4f) + 0.024f * gust) * (1f - GameBoxOpenAmount * 0.65f);
            mat.AlbedoColor = col;
        }

        foreach (var mote in _moonRig.Motes)
        {
            if (!GodotObject.IsInstanceValid(mote.Node))
                continue;
            var t = _elapsed * mote.Speed + mote.Phase;
            var dx = MathF.Sin(t * 0.85f) * 0.55f + gust * 0.45f;
            var dy = MathF.Cos(t * 0.62f) * 0.42f;
            var dz = MathF.Sin(t * 0.48f) * 0.25f;
            mote.Node.Position = mote.BasePos + new Vector3(dx, dy, dz);
            var s = 0.75f + 0.35f * MathF.Sin(t * 1.9f);
            mote.Node.Scale = Vector3.One * s;
        }
    }

    private void UpdateTabletopGameBox(Node3D stage, float dt)
    {
        const float latchPhaseEnd = 0.30f;

        var target = TargetBoxOpen ? 1f : 0f;
        var step = dt * (TargetBoxOpen ? 1.18f : 1.50f);
        var prevProgress = _boxProgress;
        _boxProgress = _boxProgress < target
            ? MathF.Min(target, _boxProgress + step)
            : MathF.Max(target, _boxProgress - step);

        // Two-stage tactile sequence:
        // Stage 1 [0.00 .. 0.30]: Rotate center brass lock knob 90° clockwise with mechanical latch click!
        // Stage 2 [0.30 .. 1.00]: Swing open the two hinged wooden lids along the center seam!
        if (TargetBoxOpen)
        {
            if (!_playedLatchForOpen && _boxProgress > 0.01f)
            {
                _playedLatchForOpen = true;
                Match3AudioManager.Play(Match3Sfx.BoxLatchTurn, 1.0f);
            }

            if (!_playedCreakForOpen && _boxProgress >= latchPhaseEnd)
            {
                _playedCreakForOpen = true;
                Match3AudioManager.Play(Match3Sfx.BoxOpen, 1.0f);
            }
        }
        else
        {
            if (_playedCreakForOpen && prevProgress >= latchPhaseEnd && _boxProgress < latchPhaseEnd)
            {
                _playedCreakForOpen = false;
                Match3AudioManager.Play(Match3Sfx.BoxLatchTurn, 0.86f);
            }

            if (_boxProgress <= 0.005f)
                _playedLatchForOpen = false;
        }

        var knobT = Mathf.Clamp(_boxProgress / latchPhaseEnd, 0f, 1f);
        var knobEase = knobT * knobT * (3f - 2f * knobT);
        var lidT = Mathf.Clamp((_boxProgress - latchPhaseEnd) / (1f - latchPhaseEnd), 0f, 1f);
        var eased = lidT * lidT * (3f - 2f * lidT);
        GameBoxOpenAmount = eased;
        IsBoxAnimating = _boxProgress > 0.005f;

        if (_centerLockRig is not null && GodotObject.IsInstanceValid(_centerLockRig.KnobPivot))
        {
            // Rotate 90° clockwise around Z + subtle tactile inward press while turning!
            _centerLockRig.KnobPivot.RotationDegrees = new Vector3(0f, 0f, -90f * knobEase);
            var pressIn = -0.055f * MathF.Sin(knobT * MathF.PI);
            _centerLockRig.KnobPivot.Position = _centerLockRig.KnobBasePos + new Vector3(0f, 0f, pressIn);
            _centerLockRig.RubyMaterial.EmissionEnergyMultiplier = 1.05f + 1.85f * knobEase;
            _centerLockRig.TrimMaterial.EmissionEnergyMultiplier = 0.22f + 0.58f * knobEase;
            if (GodotObject.IsInstanceValid(_centerLockRig.AccentLight))
                _centerLockRig.AccentLight.LightEnergy = 0.65f * (1f - eased);
        }

        if (_boxInteriorLight is not null && GodotObject.IsInstanceValid(_boxInteriorLight))
            _boxInteriorLight.LightEnergy = eased * 1.95f;
        if (_boxLeftWingLight is not null && GodotObject.IsInstanceValid(_boxLeftWingLight))
            _boxLeftWingLight.LightEnergy = eased * 4.95f;
        if (_boxRightWingLight is not null && GodotObject.IsInstanceValid(_boxRightWingLight))
            _boxRightWingLight.LightEnergy = eased * 2.55f;

        if (eased <= 0.0005f)
        {
            LeftLidTransform = Transform3D.Identity;
            ApplyBoxLidTransforms(stage, Transform3D.Identity, Transform3D.Identity);
            return;
        }

        // Left lid (Match-3 board + left seam + lock knob) pivots flush around left hinge barrel (-5.80, 0, -0.56)
        var leftPivot = new Vector3(-5.80f, 0f, -0.56f);
        var leftRot = Basis.Identity.Rotated(Vector3.Up, -eased * Mathf.DegToRad(102f));
        var leftXform = new Transform3D(Basis.Identity, leftPivot)
            * new Transform3D(leftRot, Vector3.Zero)
            * new Transform3D(Basis.Identity, -leftPivot);

        // Right lid (2D Sanctum Plaza + right seam lip) pivots flush around right hinge barrel (+16.85, 0, -0.56)
        var rightPivot = new Vector3(16.85f, 0f, -0.56f);
        var rightRot = Basis.Identity.Rotated(Vector3.Up, eased * Mathf.DegToRad(102f));
        var rightXform = new Transform3D(Basis.Identity, rightPivot)
            * new Transform3D(rightRot, Vector3.Zero)
            * new Transform3D(Basis.Identity, -rightPivot);

        LeftLidTransform = leftXform;
        ApplyBoxLidTransforms(stage, leftXform, rightXform);
    }

    private void ApplyBoxLidTransforms(Node3D stage, Transform3D leftXform, Transform3D rightXform)
    {
        var frame = stage.GetNodeOrNull<Node3D>("BoardFrame");
        if (frame is not null && GodotObject.IsInstanceValid(frame))
        {
            var baseFrame = _capturedBoardFrameBase ? _baseBoardFrameTransform : new Transform3D(Basis.Identity, new Vector3(0f, 0f, -0.62f));
            frame.Transform = leftXform * baseFrame;
        }

        var decor = stage.GetNodeOrNull<Node3D>("BoardDecor");
        if (decor is not null && GodotObject.IsInstanceValid(decor))
            decor.Transform = leftXform;

        var vfx = stage.GetNodeOrNull<Node3D>("VfxRoot");
        if (vfx is not null && GodotObject.IsInstanceValid(vfx))
            vfx.Transform = leftXform;

        if (_centerLockRig is not null && GodotObject.IsInstanceValid(_centerLockRig.LidRoot))
            _centerLockRig.LidRoot.Transform = leftXform;

        var arena = stage.GetNodeOrNull<Node3D>("BattleArenaRoot");
        if (arena is not null && GodotObject.IsInstanceValid(arena))
            arena.Transform = rightXform;
    }

    private static void EnsureBoardDeckBuilt(Node3D stage, ISndEntity board)
    {
        var decor = stage.GetNodeOrNull<Node3D>("BoardDecor");
        if (decor is null)
            return;

        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);
        var builtSize = decor.HasMeta("origo_board_size") ? (int)decor.GetMeta("origo_board_size") : -1;
        if (decor.GetChildCount() > 0 && builtSize == width)
            return;

        foreach (var child in decor.GetChildren())
        {
            decor.RemoveChild(child);
            child.QueueFree();
        }

        GemMeshLibrary.BuildBoardDeck(decor, width, height, cellSize);
        decor.SetMeta("origo_board_size", width);
        TileVfxLibrary.UpdateBoardClipTop(height * cellSize * 0.5f + 0.20f);
    }

    private void TrackCamera(Node3D stage)
    {
        var cam = stage.GetNodeOrNull<Camera3D>("Camera3D");
        if (cam is null || !GodotObject.IsInstanceValid(cam))
            return;

        if (!ReferenceEquals(cam, _trackedCamera))
        {
            _trackedCamera = cam;
            _baseCameraTransform = cam.Transform;
            _baseCameraFov = cam.Fov;
        }
    }

    private void OnClearWaveActivated(ISessionRun session, ISndEntity board, Node3D stage, int combo, int waveSeq)
    {
        var vfxRoot = stage.GetNodeOrNull<Node3D>("VfxRoot");
        if (vfxRoot is null || !GodotObject.IsInstanceValid(vfxRoot))
            return;

        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);

        var waves = MatchResolver.DeserializeWaves(board.TryGetData<string>(Match3Keys.BoardClearWavesJson).value);
        var waveIdx = board.TryGetData<int>(Match3Keys.BoardClearWaveIndex).value;
        var activeWave = (waveIdx >= 0 && waveIdx < waves.Count) ? waves[waveIdx] : null;

        // Build lookup of currently clearing tiles for accurate gem colors
        var tileColorMap = new Dictionary<CellPos, Color>();
        foreach (var entity in session.GetEntities())
        {
            if (!entity.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                continue;
            if (!entity.TryGetData<bool>(Match3Keys.TileClearing).value)
                continue;

            var gx = entity.GetData<int>(Match3Keys.TileGridX);
            var gy = entity.GetData<int>(Match3Keys.TileGridY);
            var colorIdx = entity.GetData<int>(Match3Keys.TileColor);
            var special = (SpecialKind)entity.GetData<int>(Match3Keys.TileSpecial);
            tileColorMap[new CellPos(gx, gy)] = special == SpecialKind.ColorBomb
                ? new Color(1f, 0.84f, 0.45f)
                : GemMeshLibrary.GetGemColor(colorIdx);
        }

        var hasColorBomb = false;
        var colorBombTargets = new HashSet<CellPos>();
        if (activeWave is not null)
        {
            foreach (var trigger in activeWave.Triggers)
            {
                var (tx, ty) = Match3Keys.GridToWorldXY(trigger.X, trigger.Y, width, height, cellSize);
                var origin = new Vector3(tx, ty, 0.24f);
                var tColor = tileColorMap.TryGetValue(new CellPos(trigger.X, trigger.Y), out var tc)
                    ? tc
                    : new Color(0.95f, 0.80f, 0.42f);

                switch (trigger.Kind)
                {
                    case SpecialKind.LineH:
                        SpawnLaserBeam(vfxRoot, origin, horizontal: true, tColor, width * cellSize + 0.6f);
                        Match3AudioManager.Play(Match3Sfx.LaserBlast);
                        _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.22f);
                        break;
                    case SpecialKind.LineV:
                        SpawnLaserBeam(vfxRoot, origin, horizontal: false, tColor, height * cellSize + 0.6f);
                        Match3AudioManager.Play(Match3Sfx.LaserBlast, 1.08f);
                        _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.22f);
                        break;
                    case SpecialKind.Bomb3x3:
                        SpawnBlastSphere(vfxRoot, origin, new Color(0.95f, 0.56f, 0.16f), targetScale: 2.55f, duration: 0.40f);
                        SpawnShockwaveRing(vfxRoot, origin, new Color(1.0f, 0.72f, 0.25f), targetScale: 3.1f, duration: 0.36f);
                        SpawnFlashLight(vfxRoot, origin + new Vector3(0f, 0f, 1.4f), new Color(0.95f, 0.58f, 0.18f), 3.4f, 0.38f);
                        Match3AudioManager.Play(Match3Sfx.BombBlast);
                        _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.32f);
                        break;
                    case SpecialKind.ColorBomb:
                        hasColorBomb = true;
                        foreach (var c in trigger.TargetCells)
                            colorBombTargets.Add(c);
                        StartColorBombSequence(vfxRoot, origin, trigger, width, height, cellSize, combo, waveSeq);
                        Match3AudioManager.Play(Match3Sfx.ColorBombCharge);
                        break;
                }
            }
        }

        // Spawn immediate crystal shards for non-ColorBomb cells (ColorBomb target gems shatter at Phase 3 t=0.68!)
        var immediateCells = new List<(Vector3 Pos, Color Color)>();
        var cellsToProcess = activeWave is not null ? activeWave.Cells : [.. tileColorMap.Keys];
        foreach (var cell in cellsToProcess)
        {
            if (hasColorBomb && colorBombTargets.Contains(cell))
                continue;
            var (wx, wy) = Match3Keys.GridToWorldXY(cell.X, cell.Y, width, height, cellSize);
            var col = tileColorMap.TryGetValue(cell, out var c) ? c : new Color(0.95f, 0.85f, 0.55f);
            immediateCells.Add((new Vector3(wx, wy, 0.18f), col));
        }

        if (immediateCells.Count == 0)
            return;

        Match3AudioManager.PlayMatchCombo(combo);
        var centroid = Vector3.Zero;
        var colorSum = new Color(0f, 0f, 0f);
        var shardsPerTile = Math.Clamp(_maxShardsPerBurst / Math.Max(1, immediateCells.Count), 2, 5);
        foreach (var (pos, color) in immediateCells)
        {
            centroid += pos;
            colorSum += color;
            SpawnShards(vfxRoot, pos, color, shardsPerTile, combo);
        }

        centroid /= immediateCells.Count;
        var avgColor = new Color(
            Mathf.Clamp(colorSum.R / immediateCells.Count, 0.25f, 1f),
            Mathf.Clamp(colorSum.G / immediateCells.Count, 0.25f, 1f),
            Mathf.Clamp(colorSum.B / immediateCells.Count, 0.25f, 1f));
        var flashColor = combo >= 3 ? avgColor.Lerp(new Color(0.96f, 0.88f, 0.60f), 0.50f) : avgColor;
        SpawnFlashLight(vfxRoot, centroid + new Vector3(0f, 0f, 1.5f), flashColor, Mathf.Clamp(1.1f + (combo - 1) * 0.42f, 1.1f, 3.2f), 0.30f);
        SpawnShockwaveRing(vfxRoot, centroid, flashColor, 1.45f + Math.Min(combo, 5) * 0.35f, 0.28f);
    }

    /// <summary>
    ///     Renders distinct, bespoke visual &amp; audio feedback for every gem transformation,
    ///     special forge, curse-lock arrival, and purification event emitted by logic.
    /// </summary>
    private void OnGemEventsEmitted(ISessionRun session, ISndEntity board, Node3D stage, int newCount)
    {
        var vfxRoot = stage.GetNodeOrNull<Node3D>("VfxRoot");
        if (vfxRoot is null || !GodotObject.IsInstanceValid(vfxRoot))
            return;

        var events = BoardStateHelper.DeserializeGemEvents(board.TryGetData<string>(Match3Keys.BoardGemEventsJson).value);
        if (events.Count == 0)
            return;

        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);
        var startIdx = Math.Max(0, events.Count - newCount);

        for (var i = startIdx; i < events.Count; i++)
        {
            var ev = events[i];
            var (wx, wy) = Match3Keys.GridToWorldXY(ev.X, ev.Y, width, height, cellSize);
            var pos = new Vector3(wx, wy, 0.26f);
            var gemCol = ev.Color >= 0 ? GemMeshLibrary.GetGemColor(ev.Color) : new Color(1.0f, 0.86f, 0.46f);

            // Trigger matching physical tile flip/spin/rattle animation on the target tile entity
            foreach (var entity in session.GetEntities())
            {
                if (entity.IsPendingKill || !entity.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                    continue;
                if (entity.GetData<int>(Match3Keys.TileGridX) == ev.X && entity.GetData<int>(Match3Keys.TileGridY) == ev.Y)
                {
                    TileVisualSyncStrategy.TriggerGemTransformAnim(entity, ev.Kind);
                    break;
                }
            }

            switch (ev.Kind)
            {
                case "forge_special":
                    // Converging golden-gem anvil forge ring + spark burst!
                    SpawnShockwaveRing(vfxRoot, pos, new Color(1.0f, 0.86f, 0.42f), targetScale: 1.85f, duration: 0.34f);
                    SpawnShockwaveRing(vfxRoot, pos, gemCol, targetScale: 1.25f, duration: 0.26f);
                    SpawnShards(vfxRoot, pos, new Color(1.0f, 0.88f, 0.48f), 6, 2);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.3f), new Color(1.0f, 0.86f, 0.45f), 2.8f, 0.30f);
                    Match3AudioManager.Play(Match3Sfx.SpecialForge);
                    break;

                case "forge_augment":
                    // Crimson-gold furnace forging burst for Overkill Harvest / Perpetual Cascade / ColorBomb Factory
                    SpawnBlastSphere(vfxRoot, pos, new Color(1.0f, 0.52f, 0.20f), targetScale: 1.45f, duration: 0.34f);
                    SpawnShockwaveRing(vfxRoot, pos, new Color(1.0f, 0.76f, 0.28f), targetScale: 2.15f, duration: 0.38f);
                    SpawnShards(vfxRoot, pos, new Color(1.0f, 0.68f, 0.25f), 7, 3);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.4f), new Color(1.0f, 0.62f, 0.22f), 3.1f, 0.34f);
                    Match3AudioManager.Play(Match3Sfx.SpecialForge, 1.12f);
                    break;

                case "dye_emerald":
                    // Luminous emerald vortex ring + jade sparkles for Emerald Resonance gem conversion
                    SpawnShockwaveRing(vfxRoot, pos, new Color(0.24f, 0.96f, 0.56f), targetScale: 1.95f, duration: 0.38f);
                    SpawnShockwaveRing(vfxRoot, pos, gemCol, targetScale: 1.30f, duration: 0.30f);
                    SpawnShards(vfxRoot, pos, new Color(0.32f, 0.98f, 0.62f), 6, 2);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.2f), new Color(0.28f, 0.95f, 0.58f), 2.5f, 0.32f);
                    Match3AudioManager.Play(Match3Sfx.GemDyeEmerald);
                    break;

                case "prism_alchemy":
                    // Radiant prismatic descent pillar + dual astrolabe rings for Active Prism Forge
                    SpawnLaserBeam(vfxRoot, pos, horizontal: false, new Color(1.0f, 0.88f, 0.52f), 6.5f);
                    SpawnShockwaveRing(vfxRoot, pos, new Color(1.0f, 0.85f, 0.42f), targetScale: 2.6f, duration: 0.44f);
                    SpawnShockwaveRing(vfxRoot, pos, new Color(0.84f, 0.46f, 1.0f), targetScale: 1.9f, duration: 0.36f);
                    SpawnShards(vfxRoot, pos, new Color(1.0f, 0.90f, 0.58f), 10, 4);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.6f), new Color(1.0f, 0.90f, 0.62f), 3.8f, 0.40f);
                    Match3AudioManager.Play(Match3Sfx.ColorBombCharge, 1.15f);
                    break;

                case "chaos_recast":
                    // Deep arcane violet-gold recast burst for Chaos Shuffle
                    SpawnShockwaveRing(vfxRoot, pos, new Color(0.76f, 0.34f, 1.0f), targetScale: 2.1f, duration: 0.36f);
                    SpawnShards(vfxRoot, pos, new Color(0.88f, 0.55f, 1.0f), 6, 3);
                    Match3AudioManager.Play(Match3Sfx.SpecialForge, 0.92f);
                    break;

                case "curse_lock":
                    // High-presence Cursed Lock arrival: contracting dark-violet iron ring + cross-lock flash + heavy clank!
                    SpawnCurseLockArrivalVfx(vfxRoot, pos);
                    _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.16f);
                    Match3AudioManager.Play(Match3Sfx.CurseLock);
                    break;

                case "purify_lock":
                    // Radiant sanctuary purification ring + silver sparkles
                    SpawnShockwaveRing(vfxRoot, pos, new Color(0.55f, 0.98f, 0.82f), targetScale: 2.1f, duration: 0.36f);
                    SpawnShards(vfxRoot, pos, Colors.White, 7, 2);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.2f), new Color(0.65f, 1.0f, 0.88f), 2.6f, 0.30f);
                    Match3AudioManager.Play(Match3Sfx.PurifyLock);
                    break;
            }
        }
    }

    private void SpawnCurseLockArrivalVfx(Node3D vfxRoot, Vector3 pos)
    {
        var violet = new Color(0.72f, 0.18f, 0.96f);
        // Contracting outer thorn ring (starts huge 2.4x -> slams inward to 0.75x onto the locked gem!)
        var clampMat = new StandardMaterial3D
        {
            AlbedoColor = violet,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = violet,
            EmissionEnergyMultiplier = 1.85f
        };
        var clampRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.44f, OuterRadius = 0.56f, Rings = 24, RingSegments = 8 },
            MaterialOverride = clampMat,
            Position = pos + new Vector3(0f, 0f, 0.16f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Scale = Vector3.One * 2.4f
        };
        vfxRoot.AddChild(clampRing);
        _waves.Add(new ActiveWave
        {
            Node = clampRing,
            Material = clampMat,
            StartScale = Vector3.One * 2.4f,
            EndScale = Vector3.One * 0.65f,
            Age = 0f,
            Lifetime = 0.34f
        });

        SpawnBlastSphere(vfxRoot, pos, new Color(0.46f, 0.08f, 0.68f), targetScale: 1.55f, duration: 0.34f);
        SpawnShards(vfxRoot, pos, violet, 8, 2);
        SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.4f), violet, 3.2f, 0.36f);
    }

    private void StartColorBombSequence(
        Node3D vfxRoot,
        Vector3 bombOrigin,
        ClearWaveTrigger trigger,
        int width,
        int height,
        float cellSize,
        int combo,
        int waveSeq)
    {
        var gemColor = trigger.TargetColor >= 0
            ? GemMeshLibrary.GetGemColor(trigger.TargetColor)
            : new Color(0.95f, 0.82f, 1.0f);
        var goldColor = new Color(1.0f, 0.86f, 0.42f);

        var seqRoot = new Node3D { Name = $"ColorBombSeq_{waveSeq}" };
        vfxRoot.AddChild(seqRoot);

        // Dual counter-rotating Gothic Astrolabe rune rings around the ColorBomb
        var outerRingMat = new StandardMaterial3D
        {
            AlbedoColor = goldColor,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = goldColor,
            EmissionEnergyMultiplier = 1.6f
        };
        var outerRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.52f, OuterRadius = 0.60f, Rings = 32, RingSegments = 10 },
            MaterialOverride = outerRingMat,
            Position = bombOrigin + new Vector3(0f, 0f, 0.34f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Scale = Vector3.One * 0.2f
        };
        seqRoot.AddChild(outerRing);

        var innerRingMat = new StandardMaterial3D
        {
            AlbedoColor = gemColor,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = gemColor,
            EmissionEnergyMultiplier = 1.8f
        };
        var innerRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.32f, OuterRadius = 0.39f, Rings = 28, RingSegments = 8 },
            MaterialOverride = innerRingMat,
            Position = bombOrigin + new Vector3(0f, 0f, 0.36f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Scale = Vector3.One * 0.15f
        };
        seqRoot.AddChild(innerRing);

        var chargeLight = new OmniLight3D
        {
            Position = bombOrigin + new Vector3(0f, 0f, 1.5f),
            LightColor = gemColor.Lerp(goldColor, 0.45f),
            LightEnergy = 0.5f,
            OmniRange = 10.5f,
            OmniAttenuation = 1.3f
        };
        seqRoot.AddChild(chargeLight);

        // Pre-build flowing arcane conduit beams + target-lock reticle rings for EVERY targeted same-color gem!
        var beams = new List<ColorBombBeamLink>(trigger.TargetCells.Count);
        var beamMat = BattleVfxLibrary.CreateEnergyBoltMaterial(Colors.White, gemColor);
        var reticleMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(gemColor.R, gemColor.G, gemColor.B, 0.92f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = gemColor,
            EmissionEnergyMultiplier = 1.55f
        };

        foreach (var cell in trigger.TargetCells)
        {
            var (tx, ty) = Match3Keys.GridToWorldXY(cell.X, cell.Y, width, height, cellSize);
            var targetPos = new Vector3(tx, ty, 0.30f);
            var diff = targetPos - (bombOrigin + new Vector3(0f, 0f, 0.34f));
            var fullLen = MathF.Max(0.15f, diff.Length());
            var angle = MathF.Atan2(diff.Y, diff.X);

            var beamNode = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(fullLen, 0.16f) },
                MaterialOverride = beamMat,
                Position = bombOrigin + new Vector3(0f, 0f, 0.34f),
                Rotation = new Vector3(0f, 0f, angle),
                Scale = new Vector3(0.001f, 1f, 1f),
                Visible = false
            };
            seqRoot.AddChild(beamNode);

            var reticle = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.34f, OuterRadius = 0.42f, Rings = 20, RingSegments = 8 },
                MaterialOverride = reticleMat,
                Position = targetPos + new Vector3(0f, 0f, 0.04f),
                RotationDegrees = new Vector3(90f, 0f, 0f),
                Scale = Vector3.One * 0.2f,
                Visible = false
            };
            seqRoot.AddChild(reticle);

            beams.Add(new ColorBombBeamLink
            {
                TargetPos = targetPos,
                BeamNode = beamNode,
                ReticleNode = reticle
            });
        }

        _colorBombs.Add(new ActiveColorBombSequence
        {
            WaveSeq = waveSeq,
            Root = seqRoot,
            Origin = bombOrigin + new Vector3(0f, 0f, 0.34f),
            OuterRing = outerRing,
            InnerRing = innerRing,
            OuterRingMat = outerRingMat,
            InnerRingMat = innerRingMat,
            ChargeLight = chargeLight,
            GemColor = gemColor,
            GoldColor = goldColor,
            Combo = combo,
            Links = beams
        });
    }

    private void UpdateColorBombSequences(ISndEntity board, Node3D stage, float dt)
    {
        if (_colorBombs.Count == 0)
            return;

        var vfxRoot = stage.GetNodeOrNull<Node3D>("VfxRoot");
        var phase = board.GetData<string>(Match3Keys.BoardPhase);
        var waveSeq = board.TryGetData<int>(Match3Keys.BoardClearWaveSeq).value;
        var timer = board.GetData<float>(Match3Keys.BoardPhaseTimer);
        var duration = MathF.Max(0.001f, board.GetData<float>(Match3Keys.BoardPhaseDuration));

        for (var i = _colorBombs.Count - 1; i >= 0; i--)
        {
            var seq = _colorBombs[i];
            // Read authoritative normalized progress directly from the board so visual & logic NEVER drift!
            var isCurrentWave = string.Equals(phase, Match3Keys.PhaseClearing, StringComparison.Ordinal) && waveSeq == seq.WaveSeq;
            var t = isCurrentWave ? Mathf.Clamp(timer / duration, 0f, 1f) : 1.0f;

            // Phase 1 (0.00 -> 0.25): Astrolabe rings expand & spin up
            var chargeT = Mathf.Clamp(t / 0.25f, 0f, 1f);
            var ringScale = Mathf.Lerp(0.25f, 1.55f, 1f - MathF.Pow(1f - chargeT, 2f));
            seq.OuterRing.Scale = Vector3.One * ringScale;
            seq.OuterRing.RotateZ(dt * 4.5f);
            seq.InnerRing.Scale = Vector3.One * (ringScale * 0.78f);
            seq.InnerRing.RotateZ(-dt * 7.2f);
            seq.ChargeLight.LightEnergy = t < 0.68f ? Mathf.Lerp(0.8f, 4.2f, t / 0.68f) : Mathf.Lerp(4.2f, 0f, (t - 0.68f) / 0.32f);

            // Phase 2 (0.20 -> 0.68): Arcane beams shoot out & lock onto every targeted same-color gem!
            if (t >= 0.18f)
            {
                var beamGrow = Mathf.Clamp((t - 0.18f) / 0.22f, 0f, 1f);
                var beamFade = t > 0.68f ? Mathf.Clamp(1f - (t - 0.68f) / 0.28f, 0f, 1f) : 1f;
                var pulseWidth = (0.85f + 0.35f * MathF.Sin(_elapsed * 42f)) * beamFade;

                foreach (var link in seq.Links)
                {
                    link.BeamNode.Visible = beamFade > 0.02f;
                    var endNow = seq.Origin.Lerp(link.TargetPos, beamGrow);
                    link.BeamNode.Position = (seq.Origin + endNow) * 0.5f;
                    link.BeamNode.Scale = new Vector3(MathF.Max(0.01f, beamGrow), MathF.Max(0.05f, pulseWidth), 1f);

                    var reticleVisible = beamGrow >= 0.85f && t < 0.72f;
                    link.ReticleNode.Visible = reticleVisible;
                    if (reticleVisible)
                    {
                        var rScale = 0.85f + 0.22f * MathF.Sin(_elapsed * 26f);
                        link.ReticleNode.Scale = Vector3.One * rScale;
                        link.ReticleNode.RotateZ(dt * 6.5f);
                    }
                }
            }

            // Phase 3 (t >= 0.68): Simultaneous Shatter Explosion across all locked same-color gems!
            if (!seq.ShatterTriggered && t >= 0.68f)
            {
                seq.ShatterTriggered = true;
                Match3AudioManager.Play(Match3Sfx.ColorBombShatter);
                _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.45f);
                if (vfxRoot is not null && GodotObject.IsInstanceValid(vfxRoot))
                {
                    SpawnShockwaveRing(vfxRoot, seq.Origin, seq.GoldColor, targetScale: 4.8f, duration: 0.38f);
                    SpawnShockwaveRing(vfxRoot, seq.Origin, seq.GemColor, targetScale: 3.6f, duration: 0.32f);
                    SpawnBlastSphere(vfxRoot, seq.Origin, seq.GemColor, targetScale: 2.8f, duration: 0.30f);
                    SpawnFlashLight(vfxRoot, seq.Origin + new Vector3(0f, 0f, 1.8f), seq.GemColor.Lerp(Colors.White, 0.45f), 4.2f, 0.34f);

                    var shardsEach = Math.Clamp(64 / Math.Max(1, seq.Links.Count), 3, 6);
                    foreach (var link in seq.Links)
                    {
                        SpawnShards(vfxRoot, link.TargetPos, seq.GemColor, shardsEach, seq.Combo + 1);
                        SpawnShockwaveRing(vfxRoot, link.TargetPos, seq.GemColor, targetScale: 1.35f, duration: 0.24f);
                    }
                }
            }

            // Fade rings out cleanly during Phase 3 and free when wave finishes
            if (t >= 0.68f)
            {
                var fade = Mathf.Clamp(1f - (t - 0.68f) / 0.32f, 0f, 1f);
                var oc = seq.OuterRingMat.AlbedoColor;
                oc.A = fade;
                seq.OuterRingMat.AlbedoColor = oc;
                var ic = seq.InnerRingMat.AlbedoColor;
                ic.A = fade;
                seq.InnerRingMat.AlbedoColor = ic;
            }

            if (!isCurrentWave || t >= 0.995f)
            {
                if (GodotObject.IsInstanceValid(seq.Root))
                    seq.Root.QueueFree();
                _colorBombs.RemoveAt(i);
            }
        }
    }

    private void SpawnShards(Node3D vfxRoot, Vector3 origin, Color color, int count, int combo)
    {
        var shardMat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Metallic = 0.35f,
            Roughness = 0.12f,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 0.95f + Math.Min(combo, 5) * 0.14f
        };

        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_vfxRng.NextDouble() * Math.Tau);
            var speed = 2.4f + (float)_vfxRng.NextDouble() * 3.6f + Math.Min(combo, 5) * 0.35f;
            var vz = 1.6f + (float)_vfxRng.NextDouble() * 2.8f;
            var vel = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + 1.4f, vz);
            var spin = new Vector3(
                (float)(_vfxRng.NextDouble() * 12.0 - 6.0),
                (float)(_vfxRng.NextDouble() * 12.0 - 6.0),
                (float)(_vfxRng.NextDouble() * 12.0 - 6.0));

            var node = new MeshInstance3D
            {
                Mesh = GemMeshLibrary.GetShardMesh(),
                MaterialOverride = shardMat,
                Position = origin,
                Scale = Vector3.One * (0.75f + (float)_vfxRng.NextDouble() * 0.55f)
            };
            vfxRoot.AddChild(node);

            _shards.Add(new ActiveShard
            {
                Node = node,
                Velocity = vel,
                AngularVelocity = spin,
                Age = 0f,
                Lifetime = 0.34f + (float)_vfxRng.NextDouble() * 0.18f
            });
        }
    }

    private void SpawnShockwaveRing(Node3D vfxRoot, Vector3 origin, Color color, float targetScale, float duration)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 1.15f
        };

        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.52f, Rings = 28, RingSegments = 10 },
            MaterialOverride = mat,
            Position = origin + new Vector3(0f, 0f, 0.12f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Scale = Vector3.One * 0.35f
        };
        vfxRoot.AddChild(ring);

        _waves.Add(new ActiveWave
        {
            Node = ring,
            Material = mat,
            StartScale = Vector3.One * 0.35f,
            EndScale = Vector3.One * targetScale,
            Age = 0f,
            Lifetime = duration
        });
    }

    private void SpawnLaserBeam(Node3D vfxRoot, Vector3 origin, bool horizontal, Color color, float length)
    {
        var beamColor = color.Lerp(new Color(1f, 0.98f, 0.85f), 0.6f);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = beamColor,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = beamColor,
            EmissionEnergyMultiplier = 1.45f
        };

        var beam = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = length, RadialSegments = 12 },
            MaterialOverride = mat,
            Position = horizontal
                ? new Vector3(0f, origin.Y, 0.35f)
                : new Vector3(origin.X, 0f, 0.35f),
            RotationDegrees = horizontal ? new Vector3(0f, 0f, 90f) : Vector3.Zero
        };
        vfxRoot.AddChild(beam);

        _waves.Add(new ActiveWave
        {
            Node = beam,
            Material = mat,
            StartScale = new Vector3(1.5f, 1.0f, 1.5f),
            EndScale = new Vector3(0.05f, 1.0f, 0.05f),
            Age = 0f,
            Lifetime = 0.28f
        });
    }

    private void SpawnBlastSphere(Node3D vfxRoot, Vector3 origin, Color color, float targetScale, float duration)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(color.R, color.G, color.B, 0.72f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 1.25f
        };

        var sphere = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 18, Rings = 10 },
            MaterialOverride = mat,
            Position = origin + new Vector3(0f, 0f, 0.15f),
            Scale = Vector3.One * 0.3f
        };
        vfxRoot.AddChild(sphere);

        _waves.Add(new ActiveWave
        {
            Node = sphere,
            Material = mat,
            StartScale = Vector3.One * 0.3f,
            EndScale = Vector3.One * targetScale,
            Age = 0f,
            Lifetime = duration
        });
    }

    private void SpawnFlashLight(Node3D vfxRoot, Vector3 pos, Color color, float peakEnergy, float duration)
    {
        var light = new OmniLight3D
        {
            Position = pos,
            LightColor = color,
            LightEnergy = peakEnergy,
            OmniRange = 11.5f,
            OmniAttenuation = 1.35f
        };
        vfxRoot.AddChild(light);

        _flashes.Add(new ActiveLightFlash
        {
            Light = light,
            PeakEnergy = peakEnergy,
            Age = 0f,
            Lifetime = duration
        });
    }

    private void UpdateCameraShake(float dt)
    {
        if (_trackedCamera is null || !GodotObject.IsInstanceValid(_trackedCamera))
            return;

        // 1. Seated-Hunter First-Person POV -> Curved Bezier Arc -> Overhead Gameplay POV!
        var menuPose = MenuPoseAmount;
        Transform3D camBase;
        float baseFov;
        if (menuPose > 0.0005f)
        {
            // Subtle organic seated breathing sway when settled at the desk
            var breathY = MathF.Sin(_elapsed * 0.65f) * 0.06f * menuPose;
            var breathZ = MathF.Cos(_elapsed * 0.85f) * 0.05f * menuPose;
            var breathX = MathF.Sin(_elapsed * 0.42f) * 0.08f * menuPose;
            var seatedOrigin = SeatedCameraOrigin + new Vector3(breathX, breathY, breathZ);
            var seatedBasis = Basis.Identity.Rotated(Vector3.Right, Mathf.DegToRad(SeatedCameraPitchDeg));
            var overheadOrigin = _baseCameraTransform.Origin;
            var overheadBasis = _baseCameraTransform.Basis;

            // Quadratic Bezier arc through an elevated forward-leaning control point so the hunter stands & leans over the box cleanly!
            var arcT = 1f - menuPose;
            var ctrlOrigin = new Vector3(5.55f, -4.70f, 16.65f);
            var inv = 1f - arcT;
            var pos = (inv * inv) * seatedOrigin
                + (2f * inv * arcT) * ctrlOrigin
                + (arcT * arcT) * overheadOrigin;
            var qSeated = seatedBasis.GetRotationQuaternion();
            var qOverhead = overheadBasis.GetRotationQuaternion();
            var rot = new Basis(qSeated.Slerp(qOverhead, arcT));
            camBase = new Transform3D(rot, pos);
            baseFov = Mathf.Lerp(SeatedCameraFov, _baseCameraFov, arcT);
        }
        else
        {
            camBase = _baseCameraTransform;
            baseFov = _baseCameraFov;
        }

        // 2. Pull back slightly when the 3D wooden collector's box opens so ALL 4 top/bottom brass corner hinges & cornice
        //    sit cleanly framed between the top HUD header and bottom control dock (ZERO top-bracket HUD cropping in 08!).
        var peek = GameBoxOpenAmount;
        if (peek > 0.0005f)
        {
            camBase.Origin += new Vector3(0f, -0.52f * peek, 0.95f * peek);
        }

        if (_shakeTrauma <= 0.0001f || menuPose > 0.5f)
        {
            _trackedCamera.Transform = camBase;
            _trackedCamera.Fov = baseFov + 1.5f * peek;
            if (menuPose > 0.5f)
                _shakeTrauma = 0f;
            return;
        }

        var shake = _shakeTrauma * _shakeTrauma;
        // Multi-frequency trigonometric turbulence gives punchy, smooth 60fps impact shake.
        var offsetX = (Mathf.Sin(_elapsed * 53f) * 0.65f + Mathf.Cos(_elapsed * 89f) * 0.35f) * 0.48f * shake;
        var offsetY = (Mathf.Cos(_elapsed * 61f) * 0.65f + Mathf.Sin(_elapsed * 97f) * 0.35f) * 0.48f * shake;
        var rollRad = Mathf.DegToRad((Mathf.Sin(_elapsed * 47f) * 3.1f) * shake);

        var shaken = camBase;
        shaken.Origin += new Vector3(offsetX, offsetY, 0f);
        shaken.Basis = shaken.Basis.Rotated(Vector3.Forward, rollRad);

        _trackedCamera.Transform = shaken;
        _trackedCamera.Fov = baseFov + 1.5f * peek + 2.4f * shake;

        _shakeTrauma = Mathf.Max(0f, _shakeTrauma - dt * 1.95f);
    }

    private void UpdateVfx(float dt)
    {
        for (var i = _shards.Count - 1; i >= 0; i--)
        {
            var shard = _shards[i];
            shard.Age += dt;
            if (!GodotObject.IsInstanceValid(shard.Node) || shard.Age >= shard.Lifetime)
            {
                if (GodotObject.IsInstanceValid(shard.Node))
                    shard.Node.QueueFree();
                _shards.RemoveAt(i);
                continue;
            }

            shard.Velocity += new Vector3(0f, -14.5f * dt, 0f);
            shard.Node.Position += shard.Velocity * dt;
            shard.Node.Rotation += shard.AngularVelocity * dt;
            var t = shard.Age / shard.Lifetime;
            var s = Mathf.Max(0.02f, 1f - t * t);
            shard.Node.Scale = new Vector3(s, s, s);
        }

        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var wave = _waves[i];
            wave.Age += dt;
            if (!GodotObject.IsInstanceValid(wave.Node) || wave.Age >= wave.Lifetime)
            {
                if (GodotObject.IsInstanceValid(wave.Node))
                    wave.Node.QueueFree();
                _waves.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(wave.Age / wave.Lifetime, 0f, 1f);
            var ease = 1f - Mathf.Pow(1f - t, 3f);
            wave.Node.Scale = wave.StartScale.Lerp(wave.EndScale, ease);
            var col = wave.Material.AlbedoColor;
            col.A = (1f - t) * 0.82f;
            wave.Material.AlbedoColor = col;
        }

        for (var i = _flashes.Count - 1; i >= 0; i--)
        {
            var flash = _flashes[i];
            flash.Age += dt;
            if (!GodotObject.IsInstanceValid(flash.Light) || flash.Age >= flash.Lifetime)
            {
                if (GodotObject.IsInstanceValid(flash.Light))
                    flash.Light.QueueFree();
                _flashes.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(flash.Age / flash.Lifetime, 0f, 1f);
            flash.Light.LightEnergy = flash.PeakEnergy * (1f - t) * (1f - t);
        }
    }

    private void TriggerCallout(int deltaScore, int combo)
    {
        if (_calloutLabel is null || !GodotObject.IsInstanceValid(_calloutLabel))
            return;

        _calloutTimer = 0f;
        _calloutDuration = combo >= 2 ? 0.95f : 0.72f;
        _calloutLabel.Visible = true;
        _calloutLabel.Text = combo >= 2
            ? $"COMBO x{combo}!  +{deltaScore}"
            : $"+{deltaScore}";

        var fontSize = Math.Clamp(34 + combo * 6 + deltaScore / 180, 34, 62);
        _calloutLabel.AddThemeFontSizeOverride("font_size", fontSize);

        var tint = combo switch
        {
            >= 5 => new Color(1f, 0.35f, 0.95f),
            4 => new Color(1f, 0.48f, 0.18f),
            3 => new Color(1f, 0.78f, 0.18f),
            2 => new Color(0.45f, 0.95f, 1f),
            _ => new Color(0.95f, 0.98f, 1f)
        };
        _calloutLabel.Modulate = tint;
        _calloutLabel.Scale = Vector2.One * 1.35f;
    }

    private void UpdateCallout(float dt)
    {
        if (_calloutLabel is null || !GodotObject.IsInstanceValid(_calloutLabel) || !_calloutLabel.Visible)
            return;

        _calloutTimer += dt;
        var t = Mathf.Clamp(_calloutTimer / _calloutDuration, 0f, 1f);
        if (t >= 1f)
        {
            _calloutLabel.Visible = false;
            return;
        }

        _calloutLabel.OffsetTop = Mathf.Lerp(64f, 24f, t);
        _calloutLabel.OffsetBottom = _calloutLabel.OffsetTop + 80f;
        var s = t < 0.2f ? Mathf.Lerp(1.38f, 1.0f, t / 0.2f) : 1.0f;
        _calloutLabel.Scale = new Vector2(s, s);
        var mod = _calloutLabel.Modulate;
        mod.A = t > 0.55f ? Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f) : 1f;
        _calloutLabel.Modulate = mod;
    }

    private void ResetVfxState(bool clearStageRigs)
    {
        TargetBoxOpen = false;
        GameBoxOpenAmount = 0f;
        IsBoxAnimating = false;
        LeftLidTransform = Transform3D.Identity;
        _boxProgress = 0f;
        _playedLatchForOpen = false;
        _playedCreakForOpen = false;
        foreach (var seq in _colorBombs)
        {
            if (GodotObject.IsInstanceValid(seq.Root))
                seq.Root.QueueFree();
        }
        _colorBombs.Clear();
        _shards.Clear();
        _waves.Clear();
        _flashes.Clear();
        if (clearStageRigs)
        {
            _moonRig = null;
            _centerLockRig = null;
            _studyRig = null;
            _shroudRig = null;
            _keyLight = null;
            _boxInteriorLight = null;
            _deskCandleLight = null;
            _deskFlameCoreMat = null;
            _deskFlameOuterMat = null;
            _deskFlameHaloMat = null;
            _deskCandlePoolMat = null;
            _deskWaxMat = null;
            _dispenserSlotGlowMat = null;
            _boardSparkleLight = null;
        }
        if (_calloutLabel is not null && GodotObject.IsInstanceValid(_calloutLabel))
            _calloutLabel.Visible = false;
    }

    private sealed class ColorBombBeamLink
    {
        public Vector3 TargetPos { get; init; }
        public required MeshInstance3D BeamNode { get; init; }
        public required MeshInstance3D ReticleNode { get; init; }
    }

    private sealed class ActiveColorBombSequence
    {
        public int WaveSeq { get; init; }
        public required Node3D Root { get; init; }
        public Vector3 Origin { get; init; }
        public required MeshInstance3D OuterRing { get; init; }
        public required MeshInstance3D InnerRing { get; init; }
        public required StandardMaterial3D OuterRingMat { get; init; }
        public required StandardMaterial3D InnerRingMat { get; init; }
        public required OmniLight3D ChargeLight { get; init; }
        public Color GemColor { get; init; }
        public Color GoldColor { get; init; }
        public int Combo { get; init; }
        public bool ShatterTriggered { get; set; }
        public required List<ColorBombBeamLink> Links { get; init; }
    }

    private sealed class ActiveShard
    {
        public required MeshInstance3D Node { get; init; }
        public Vector3 Velocity { get; set; }
        public Vector3 AngularVelocity { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class ActiveWave
    {
        public required MeshInstance3D Node { get; init; }
        public required StandardMaterial3D Material { get; init; }
        public Vector3 StartScale { get; init; }
        public Vector3 EndScale { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class ActiveLightFlash
    {
        public required OmniLight3D Light { get; init; }
        public float PeakEnergy { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }
}
