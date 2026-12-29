using System;
using System.Collections.Generic;
using Godot;
using Origo.Core;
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

    /// <summary>Target Blood-Moon Ascension tier in [0, 15] driving progressive crimson atmosphere.</summary>
    public static int TargetAscension { get; set; }

    /// <summary>Optional deterministic scrub override in [0, 1] used exclusively by automated visual audits.</summary>
    public static float? AuditTransitionOverride { get; set; }

    /// <summary>Optional deterministic shroud hover override in [0, 1] used exclusively by automated visual audits.</summary>
    public static float? AuditShroudHoverOverride { get; set; }

    /// <summary>Optional deterministic proximity eyelid danger override in [0, 1] for visual audits.</summary>
    public static float? AuditDangerOverride { get; set; }

    /// <summary>Optional deterministic Sanctum hit-flash progress override in [0, 1] for visual audits.</summary>
    public static float? AuditHitFlashOverride { get; set; }

    /// <summary>Optional bitmask of dispenser chute columns forced to glow during visual audits.</summary>
    public static int? AuditDispenserColumnsMask { get; set; }

    /// <summary>Current live smooth Blood-Moon Eclipse intensity in [0, 1] across A0..A15.</summary>
    public static float EclipseIntensity { get; private set; }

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
    private CameraAttributesPractical? _cameraAttributes;
    private Transform3D _baseCameraTransform;
    private float _baseCameraFov = 42.5f;
    private float _shakeTrauma;
    private OmniLight3D? _boxInteriorLight;
    private readonly List<SpotLight3D> _shopGallerySpots = [];
    private readonly List<OmniLight3D> _shopLowerBounces = [];
    private OmniLight3D? _deskCandleLight;
    private Node3D? _deskFlameNode0;
    private Node3D? _deskFlameNode1;
    private StandardMaterial3D? _deskFlameCoreMat;
    private StandardMaterial3D? _deskFlameOuterMat;
    private StandardMaterial3D? _deskFlameHaloMat;
    private StandardMaterial3D? _deskCandlePoolMat;
    private StandardMaterial3D? _deskWaxMat;
    private readonly List<StandardMaterial3D> _dispenserColGlowMats = [];
    private float[] _dispenserColTargets = new float[10];
    private float[] _dispenserColSmooth = new float[10];
    private int _dispenserTrackedWidth = -1;
    private Node3D? _dispenserGearL;
    private Node3D? _dispenserGearR;
    private StandardMaterial3D? _dispenserPilotMat;
    private float _dispenserGearAngle;
    private WorldEnvironment? _worldEnvironment;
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
    private float _eclipseBlend;
    private float _lastProbeEclipse = -1f;
    private bool _isHeadlessSmoke;

    // Proximity Heavy-Eyelids Danger Cue & High-Visibility Sanctum Hit Flash overlay
    private CanvasLayer? _dangerOverlayLayer;
    private ColorRect? _dangerOverlayRect;
    private ShaderMaterial? _dangerOverlayShader;
    private float _dangerSmooth;
    private float _eyelidCycleTime;
    private float _eyelidDroopSmooth;
    private int _lastSanctumHitSeq;
    private float _sanctumHitFlashTimer;
    private const float _sanctumHitFlashDuration = 0.48f;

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

        BuildDangerAndHitOverlay();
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
        var waveSeq = EntityDataReader.ReadInt(board, Match3Keys.BoardClearWaveSeq);
        var gemEventSeq = EntityDataReader.ReadInt(board, Match3Keys.BoardGemEventSeq);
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
        var started = EntityDataReader.ReadBool(battle, Match3Keys.BattleStarted, true);
        if (started && battle is not null)
            TargetAscension = Match3Balance.ClampAscension(EntityDataReader.ReadInt(battle, Match3Keys.BattleAscension));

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
        UpdatePerColumnDispenserLights(session, board, stage, dt);
        UpdateDangerEyelidsAndHitFlash(battle, started, dt);
        UpdateCameraShake(dt);
        UpdateColorBombSequences(board, stage, dt);
        UpdateVfx(dt);
        UpdateCallout(dt);
        SyncAnimationBarrier(session, board);
    }

    private void SyncAnimationBarrier(ISessionRun session, ISndEntity board)
    {
        // Register transient presentation-layer Animation Barrier (never serialized to saves):
        // - BoardFallSettled waits for physical gem gravity + bounce settle
        // - BoardVisualBusy ONLY tracks board-side multi-stage VFX (ColorBomb), NEVER blocking on right-side battle particles!
        // - BattleVisualBusy tracks battle projectiles/death bursts solely for deferring the post-stage Shop!
        board.SetTransient(Match3Keys.BoardVisualBarrierEnabled, true);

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

        board.SetTransient(Match3Keys.BoardFallSettled, allSettled);
        board.SetTransient(Match3Keys.BoardVisualBusy, _colorBombs.Count > 0);
        board.SetTransient(Match3Keys.BattleVisualBusy, BattleArenaRenderer.HasActiveCombatProjectiles);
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

        if (_shopGallerySpots.Count == 0)
        {
            for (var li = 0; li < 3; li++)
            {
                var spot = stage.GetNodeOrNull<SpotLight3D>($"GameBoxInterior/ShopGalleryLamp_{li}/ShopGallerySpot_{li}");
                if (spot is not null && GodotObject.IsInstanceValid(spot))
                    _shopGallerySpots.Add(spot);
            }
        }

        if (_shopLowerBounces.Count == 0)
        {
            for (var bi = 0; bi < 2; bi++)
            {
                var bounce = stage.GetNodeOrNull<OmniLight3D>($"GameBoxInterior/ShopLowerBounce_{bi}");
                if (bounce is not null && GodotObject.IsInstanceValid(bounce))
                    _shopLowerBounces.Add(bounce);
            }
        }

        if (_deskCandleLight is null || !GodotObject.IsInstanceValid(_deskCandleLight))
        {
            var candleRoot = stage.GetNodeOrNull<Node3D>("GameBoxInterior/StudyTableProps/DeskCandlestick");
            if (candleRoot is not null && GodotObject.IsInstanceValid(candleRoot))
            {
                _deskCandleLight = candleRoot.GetNodeOrNull<OmniLight3D>("DeskCandleLight");
                _deskFlameNode0 = candleRoot.GetNodeOrNull<Node3D>("CandleFlameNode_0");
                _deskFlameNode1 = candleRoot.GetNodeOrNull<Node3D>("CandleFlameNode_1");
                _deskCandlePoolMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleDeskWarmPool")?.MaterialOverride as StandardMaterial3D;
                _deskWaxMat = candleRoot.GetNodeOrNull<MeshInstance3D>("DeskWaxPool")?.MaterialOverride as StandardMaterial3D;
                _deskFlameCoreMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleFlameNode_0/FlameCore")?.MaterialOverride as StandardMaterial3D;
                _deskFlameOuterMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleFlameNode_0/FlameOuter")?.MaterialOverride as StandardMaterial3D;
                _deskFlameHaloMat = candleRoot.GetNodeOrNull<MeshInstance3D>("CandleFlameNode_0/FlameHalo")?.MaterialOverride as StandardMaterial3D;
            }
        }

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

        if (_worldEnvironment is null || !GodotObject.IsInstanceValid(_worldEnvironment))
            _worldEnvironment = stage.GetNodeOrNull<WorldEnvironment>("WorldEnvironment");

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

        ApplyCompatibilityLightingProfile();
    }

    private void ApplyCompatibilityLightingProfile()
    {
        if (!string.Equals(RenderingServer.GetCurrentRenderingMethod(), "gl_compatibility", StringComparison.Ordinal))
            return;

        // Under WebGL 2 / gl_compatibility, reduce secondary shadow casters to keep
        // frame times smooth while preserving primary moonlight/hearth mood.
        if (_studyRig is not null)
        {
            foreach (var sconce in _studyRig.SconceLights)
            {
                if (GodotObject.IsInstanceValid(sconce))
                    sconce.ShadowEnabled = false;
            }
        }

        foreach (var spot in _shopGallerySpots)
        {
            if (GodotObject.IsInstanceValid(spot))
                spot.ShadowEnabled = false;
        }

        if (_deskCandleLight is not null && GodotObject.IsInstanceValid(_deskCandleLight))
            _deskCandleLight.ShadowEnabled = false;

        if (_worldEnvironment?.Environment is { } env && env.AmbientLightEnergy < 0.36f)
            env.AmbientLightEnergy = 0.36f;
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
                _shroudRig.ClothShader.SetShaderParameter("u_blood_moon", _eclipseBlend);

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
                    var liftShadowAlpha = peelEnv * 0.68f;
                    _shroudRig.LiftCastShadow.Visible = liftShadowAlpha > 0.02f;
                    _shroudRig.LiftCastShadow.Position = new Vector3(
                        11.6f - (ClothLiftAmount - 0.11f) * 14.0f,
                        -6.18f,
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

        // Keep BattleArenaRoot hidden ONLY while sealed flat under the resting velvet shroud (ClothLiftAmount <= 0.02)
        // so rising brazier fire embers & unshadowed brazier lights never poke upward through solid velvet in 01-03!
        var arena = stage.GetNodeOrNull<Node3D>("BattleArenaRoot");
        if (arena is not null && GodotObject.IsInstanceValid(arena))
            arena.Visible = ClothLiftAmount > 0.02f;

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
        // Smoothly interpolate continuous Blood-Moon Eclipse intensity [0..1] across Ascension A0..A15
        var targetEclipse = Match3Balance.ComputeEclipseIntensity(TargetAscension);
        _eclipseBlend = AuditTransitionOverride.HasValue
            ? targetEclipse
            : Mathf.Lerp(_eclipseBlend, targetEclipse, MathF.Min(1f, dt * 3.8f));
        EclipseIntensity = _eclipseBlend;

        // Occasional gentle night-breeze gusts sweeping the curtains every ~8-12s
        var gustEnvelope = MathF.Max(0f, MathF.Sin(_elapsed * 0.31f) * MathF.Sin(_elapsed * 0.17f + 0.9f));
        var gust = gustEnvelope * gustEnvelope;

        if (_keyLight is not null && GodotObject.IsInstanceValid(_keyLight))
        {
            // Motivated moonlight / Blood-Eclipse primary key from the cathedral window:
            // Cool crisp silver moonlight at A0 -> deep arterial crimson in Menu / readable ruby-silver in overhead gameplay!
            var menuCrimson = new Color(0.98f, 0.34f, 0.36f);
            var gameCrimson = new Color(0.92f, 0.68f, 0.72f);
            var silverMoon = new Color(0.76f, 0.86f, 1.0f);
            var bloodTarget = gameCrimson.Lerp(menuCrimson, MenuPoseAmount);
            _keyLight.LightColor = silverMoon.Lerp(bloodTarget, _eclipseBlend);
            var midArcGlareDip = 4f * MenuPoseAmount * (1f - MenuPoseAmount);
            _keyLight.LightEnergy = Mathf.Lerp(1.88f, 2.05f, MenuPoseAmount) - 0.14f * midArcGlareDip;
            _keyLight.LightVolumetricFogEnergy = Mathf.Lerp(0.18f, 0.55f, MenuPoseAmount) * (1f - GameBoxOpenAmount * 0.90f);
        }

        // Sync arena character & cobblestone catchlights continuously with A0..A15 eclipse state
        BattleVfxLibrary.UpdateEclipseIntensity(_eclipseBlend);

        // Drive restrained Forward+ Volumetric Fog, eclipse-synced Sky IBL reflection (eliminates cool blue desk clash at A15!) & subtle Macro Far DoF!
        if (_worldEnvironment is not null && GodotObject.IsInstanceValid(_worldEnvironment) && _worldEnvironment.Environment is not null)
        {
            var env = _worldEnvironment.Environment;
            var coolFog = new Color(0.64f, 0.76f, 0.98f);
            var bloodFog = new Color(0.92f, 0.18f, 0.22f);
            env.VolumetricFogAlbedo = coolFog.Lerp(bloodFog, _eclipseBlend);
            env.VolumetricFogDensity = Mathf.Lerp(0.0008f, 0.0028f, MenuPoseAmount) * (1f - GameBoxOpenAmount * 0.92f);
            env.AmbientLightColor = new Color(0.20f, 0.23f, 0.32f).Lerp(new Color(0.32f, 0.10f, 0.12f), _eclipseBlend);
            env.AmbientLightEnergy = Mathf.Lerp(0.34f, 0.28f, MenuPoseAmount);
            if (env.Sky?.SkyMaterial is ProceduralSkyMaterial skyMat)
            {
                skyMat.SkyTopColor = new Color(0.07f, 0.09f, 0.16f).Lerp(new Color(0.14f, 0.025f, 0.035f), _eclipseBlend);
                skyMat.SkyHorizonColor = new Color(0.14f, 0.16f, 0.24f).Lerp(new Color(0.24f, 0.055f, 0.065f), _eclipseBlend);
                skyMat.GroundHorizonColor = new Color(0.11f, 0.08f, 0.08f).Lerp(new Color(0.16f, 0.040f, 0.045f), _eclipseBlend);
            }
        }

        if (_trackedCamera is not null && GodotObject.IsInstanceValid(_trackedCamera))
        {
            if (_cameraAttributes is null || !GodotObject.IsInstanceValid(_cameraAttributes))
            {
                _cameraAttributes = new CameraAttributesPractical
                {
                    DofBlurFarDistance = 36.0f,
                    DofBlurFarTransition = 22.0f,
                    DofBlurNearEnabled = false
                };
                _trackedCamera.Attributes = _cameraAttributes;
            }

            var dofWeight = Mathf.Clamp((MenuPoseAmount - 0.22f) / 0.78f, 0f, 1f) * (1f - GameBoxOpenAmount);
            _cameraAttributes.DofBlurFarEnabled = dofWeight > 0.02f;
            _cameraAttributes.DofBlurAmount = 0.018f * dofWeight;
        }

        if (_studyRig is not null && GodotObject.IsInstanceValid(_studyRig.Root))
        {
            if (GodotObject.IsInstanceValid(_studyRig.IndoorReflectionProbe))
            {
                _studyRig.IndoorReflectionProbe.AmbientColor = new Color(0.12f, 0.14f, 0.20f).Lerp(new Color(0.22f, 0.045f, 0.055f), _eclipseBlend);
                // Re-bake the indoor ReflectionProbe cleanly whenever eclipse shifts across A0->A6->A15 so desk brass/slate NEVER retains stale A0 blue reflections!
                if (_lastProbeEclipse < 0f || MathF.Abs(_eclipseBlend - _lastProbeEclipse) > 0.14f)
                {
                    _lastProbeEclipse = _eclipseBlend;
                    _studyRig.IndoorReflectionProbe.UpdateMode = ReflectionProbe.UpdateModeEnum.Always;
                }
                else if (_studyRig.IndoorReflectionProbe.UpdateMode == ReflectionProbe.UpdateModeEnum.Always)
                {
                    _studyRig.IndoorReflectionProbe.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
                }
            }
            _studyRig.WindowVistaShader.SetShaderParameter("u_eclipse", _eclipseBlend);
            _studyRig.WindowVistaShader.SetShaderParameter("u_time", _elapsed);

            // Fade out the additive red moon halo once the A12..A15 Black-Core Total Eclipse forms so the dark obsidian core pops!
            var haloFade = 1.0f - Mathf.Clamp((_eclipseBlend - 0.62f) / 0.36f, 0f, 0.88f);
            var haloCol = new Color(0.72f, 0.86f, 1.0f, 0.36f * haloFade).Lerp(new Color(1.0f, 0.16f, 0.22f, 0.50f * haloFade), _eclipseBlend);
            _studyRig.WindowHaloMaterial.AlbedoColor = haloCol;

            // Animate 28 delicate window-shaft cathedral dust motes (silver-pearl at A0 -> glowing crimson cinders at A15!)
            if (GodotObject.IsInstanceValid(_studyRig.DustMoteMaterial))
            {
                var moteCol = new Color(0.84f, 0.92f, 1.0f).Lerp(new Color(1.0f, 0.36f, 0.22f), _eclipseBlend);
                var moteAlpha = Mathf.Lerp(0.06f, 0.14f, MenuPoseAmount) * (1f - GameBoxOpenAmount * 0.75f);
                _studyRig.DustMoteMaterial.AlbedoColor = new Color(moteCol.R, moteCol.G, moteCol.B, moteAlpha);
            }

            for (var i = 0; i < _studyRig.DustMotes.Count; i++)
            {
                var dm = _studyRig.DustMotes[i];
                if (!GodotObject.IsInstanceValid(dm.Node))
                    continue;
                var t = _elapsed * dm.Speed + dm.Phase;
                var riseZ = ((_elapsed * (0.22f + _eclipseBlend * 0.36f) + dm.Phase) % 6.0f) - 3.0f;
                dm.Node.Position = dm.BasePos + new Vector3(
                    MathF.Sin(t * 0.72f) * 0.85f + gust * 0.65f,
                    MathF.Cos(t * 0.54f) * 0.65f,
                    riseZ * 0.45f);
                var tw = dm.BaseScale * (0.68f + 0.38f * MathF.Sin(t * 2.1f));
                dm.Node.Scale = Vector3.One * tw;
            }

            // Drive dynamic moonlight / Blood-Moon Fresnel rim lighting on the midnight-indigo study curtains!
            _studyRig.CurtainShader.SetShaderParameter("u_blood_moon", _eclipseBlend);

            // Gentle breeze sway on the fluted interior study curtains + cast architectural shadows in Menu/Transitions (01-05)
            // while clearing KeyLight's path in pure overhead gameplay (06/06b/06c) so Row 1-8 gems stay 100% uniformly lit!
            var studyCastMode = MenuPoseAmount > 0.15f
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off;
            for (var i = 0; i < _studyRig.WindowCurtains.Count; i++)
            {
                var c = _studyRig.WindowCurtains[i];
                if (!GodotObject.IsInstanceValid(c))
                    continue;
                c.CastShadow = studyCastMode;
                var sway = MathF.Sin(_elapsed * 1.25f + i * 0.85f) * 1.4f + gust * 3.8f;
                c.RotationDegrees = new Vector3(90f, sway * (i < 4 ? 1f : -1f), 0f);
            }

            for (var i = 0; i < _studyRig.WindowShadowCasters.Count; i++)
            {
                var ws = _studyRig.WindowShadowCasters[i];
                if (GodotObject.IsInstanceValid(ws))
                    ws.CastShadow = studyCastMode;
            }

            // Flickering shadowed cathedral wall sconces & window-sill candles:
            // Shift smoothly from warm honey-amber (A0) to fiery incandescent blood-ember firelight (A15) — real flame warmth, never flat LED red!
            var sconceLightCol = new Color(1.0f, 0.64f, 0.28f).Lerp(new Color(1.0f, 0.30f, 0.14f), _eclipseBlend);
            for (var i = 0; i < _studyRig.SconceLights.Count; i++)
            {
                var l = _studyRig.SconceLights[i];
                if (!GodotObject.IsInstanceValid(l))
                    continue;
                var f = 0.88f + 0.12f * MathF.Sin(_elapsed * 8.1f + i * 2.1f) * MathF.Cos(_elapsed * 4.7f + i);
                l.LightColor = sconceLightCol;
                var isSill = i >= 2;
                var baseE = isSill ? Mathf.Lerp(2.15f, 2.55f, _eclipseBlend) : Mathf.Lerp(7.8f, 9.6f, _eclipseBlend);
                l.LightEnergy = (baseE * f) * (0.12f + 0.88f * MenuPoseAmount);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SconceFlameCoreMaterial))
            {
                _studyRig.SconceFlameCoreMaterial.AlbedoColor = new Color(1.0f, 0.90f, 0.56f).Lerp(new Color(1.0f, 0.72f, 0.30f), _eclipseBlend);
                _studyRig.SconceFlameCoreMaterial.Emission = new Color(1.0f, 0.70f, 0.24f).Lerp(new Color(1.0f, 0.42f, 0.14f), _eclipseBlend);
                _studyRig.SconceFlameCoreMaterial.EmissionEnergyMultiplier = Mathf.Lerp(2.35f, 2.65f, _eclipseBlend);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SconceFlameHaloMaterial))
            {
                _studyRig.SconceFlameHaloMaterial.AlbedoColor = new Color(1.0f, 0.54f, 0.14f, 0.40f)
                    .Lerp(new Color(0.98f, 0.24f, 0.10f, 0.44f), _eclipseBlend);
            }

            if (GodotObject.IsInstanceValid(_studyRig.SconceWaxMaterial))
            {
                _studyRig.SconceWaxMaterial.Emission = new Color(0.32f, 0.18f, 0.06f).Lerp(new Color(0.68f, 0.08f, 0.08f), _eclipseBlend);
                _studyRig.SconceWaxMaterial.EmissionEnergyMultiplier = Mathf.Lerp(0.10f, 0.34f, _eclipseBlend);
            }

            // Shadowed Cathedral Window SpotLight3D: carves genuine 3D volumetric moonbeams / blood-eclipse shafts through stone mullions & curtains!
            if (GodotObject.IsInstanceValid(_studyRig.WindowMoonSpotLight))
            {
                var winCool = new Color(0.76f, 0.88f, 1.0f);
                var winBlood = new Color(1.0f, 0.16f, 0.20f);
                _studyRig.WindowMoonSpotLight.LightColor = winCool.Lerp(winBlood, _eclipseBlend);
                var spotMenu = Mathf.Lerp(9.5f, 13.5f, _eclipseBlend);
                _studyRig.WindowMoonSpotLight.LightEnergy = (spotMenu * MenuPoseAmount) * (1f - GameBoxOpenAmount * 0.85f);
                _studyRig.WindowMoonSpotLight.LightVolumetricFogEnergy = Mathf.Lerp(0.35f, 2.2f, MenuPoseAmount) * (1f - GameBoxOpenAmount * 0.85f);
            }

            // Soft shadowed unseen hearth behind seated player (balances left candelabra & sculpts vertical velvet pleats, carved drawers in 04/05 & center signet!)
            if (GodotObject.IsInstanceValid(_studyRig.SeatedHearthLight))
            {
                var hearthCol = new Color(1.0f, 0.74f, 0.46f).Lerp(new Color(0.98f, 0.48f, 0.30f), _eclipseBlend * 0.52f);
                _studyRig.SeatedHearthLight.LightColor = hearthCol;
                var peelBoost = MathF.Sin(Mathf.Clamp(ClothLiftAmount * 1.15f, 0f, 1f) * MathF.PI) * 3.8f;
                var hearthFlicker = 0.95f + 0.05f * MathF.Sin(_elapsed * 5.2f + 1.1f);
                var menuWeight = Mathf.Clamp(MenuPoseAmount * 1.20f, 0f, 1f);
                _studyRig.SeatedHearthLight.LightEnergy = (7.8f + peelBoost) * hearthFlicker * menuWeight;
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

        if (GodotObject.IsInstanceValid(_moonRig.TorchBounceLight))
        {
            var closedFactor = 1f - GameBoxOpenAmount;
            var flicker = 0.88f + 0.12f * MathF.Sin(_elapsed * 7.3f) * MathF.Cos(_elapsed * 4.1f);
            _moonRig.TorchBounceLight.LightEnergy = 0.38f * flicker * closedFactor;
        }

        if (_deskCandleLight is not null && GodotObject.IsInstanceValid(_deskCandleLight))
        {
            var candleFlicker = 0.90f + 0.10f * MathF.Sin(_elapsed * 8.9f + 0.7f) * MathF.Cos(_elapsed * 5.3f);
            _deskCandleLight.LightColor = new Color(1.0f, 0.56f, 0.18f).Lerp(new Color(1.0f, 0.28f, 0.14f), _eclipseBlend);
            _deskCandleLight.LightEnergy = Mathf.Lerp(5.2f, 5.8f, _eclipseBlend) * candleFlicker * (1f - GameBoxOpenAmount * 0.75f);
        }

        // Compact candle flame cones gently when viewed directly overhead (06/06b) so they read as warm circular candle flames, never sideways white sticks!
        var flameHeightScale = Mathf.Lerp(0.32f, 1.0f, MenuPoseAmount);
        var flamePulse = 0.94f + 0.08f * MathF.Sin(_elapsed * 10.2f);
        if (_deskFlameNode0 is not null && GodotObject.IsInstanceValid(_deskFlameNode0))
            _deskFlameNode0.Scale = new Vector3(flamePulse, flamePulse, flameHeightScale * flamePulse);
        if (_deskFlameNode1 is not null && GodotObject.IsInstanceValid(_deskFlameNode1))
            _deskFlameNode1.Scale = new Vector3(flamePulse, flamePulse, flameHeightScale * flamePulse);

        if (_deskFlameCoreMat is not null && GodotObject.IsInstanceValid(_deskFlameCoreMat))
        {
            _deskFlameCoreMat.AlbedoColor = new Color(1.0f, 0.90f, 0.54f).Lerp(new Color(1.0f, 0.72f, 0.30f), _eclipseBlend);
            _deskFlameCoreMat.Emission = new Color(1.0f, 0.70f, 0.24f).Lerp(new Color(1.0f, 0.42f, 0.14f), _eclipseBlend);
            _deskFlameCoreMat.EmissionEnergyMultiplier = Mathf.Lerp(2.05f, 2.45f, _eclipseBlend);
        }

        if (_deskFlameOuterMat is not null && GodotObject.IsInstanceValid(_deskFlameOuterMat))
        {
            _deskFlameOuterMat.AlbedoColor = new Color(1.0f, 0.48f, 0.10f, 0.56f)
                .Lerp(new Color(0.96f, 0.20f, 0.10f, 0.62f), _eclipseBlend);
        }

        if (_deskFlameHaloMat is not null && GodotObject.IsInstanceValid(_deskFlameHaloMat))
        {
            _deskFlameHaloMat.AlbedoColor = new Color(1.0f, 0.52f, 0.12f, 0.34f)
                .Lerp(new Color(0.96f, 0.22f, 0.10f, 0.42f), _eclipseBlend);
        }

        if (_deskCandlePoolMat is not null && GodotObject.IsInstanceValid(_deskCandlePoolMat))
        {
            _deskCandlePoolMat.AlbedoColor = new Color(1.0f, 0.46f, 0.12f, 0.045f)
                .Lerp(new Color(0.94f, 0.12f, 0.08f, 0.065f), _eclipseBlend);
        }

        if (_deskWaxMat is not null && GodotObject.IsInstanceValid(_deskWaxMat))
        {
            _deskWaxMat.Emission = new Color(0.44f, 0.24f, 0.08f).Lerp(new Color(0.56f, 0.08f, 0.06f), _eclipseBlend);
            _deskWaxMat.EmissionEnergyMultiplier = Mathf.Lerp(0.18f, 0.30f, _eclipseBlend);
        }

        // Delicate wandering jewelry facet glint drifting organically across the Match-3 gem board
        // (warm champagne-gold / pale silver-gold pinpoint bevel catches — NEVER bleaches Ruby/Sapphire gem bodies!).
        var boardVisibleFactor = Mathf.Clamp((1f - MenuPoseAmount * 1.25f) * (1f - GameBoxOpenAmount * 1.25f), 0f, 1f);
        var wanderX = MathF.Sin(_elapsed * 0.62f) * 2.75f + MathF.Sin(_elapsed * 0.27f + 1.35f) * 1.15f;
        var wanderY = MathF.Cos(_elapsed * 0.47f + 0.40f) * 2.50f + MathF.Cos(_elapsed * 0.21f + 2.25f) * 1.05f;
        var wanderZ = 2.45f + 0.35f * MathF.Sin(_elapsed * 0.71f);
        var wanderPos = new Vector3(wanderX, wanderY, wanderZ);
        var wanderPulse = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.35f);
        var omniCol = new Color(0.94f, 0.95f, 1.0f).Lerp(new Color(1.0f, 0.90f, 0.76f), _eclipseBlend);
        var diffuseCol = new Color(0.96f, 0.96f, 1.0f).Lerp(new Color(1.0f, 0.92f, 0.80f), _eclipseBlend);
        var specCol = new Color(1.0f, 0.97f, 0.90f).Lerp(new Color(1.0f, 0.93f, 0.76f), _eclipseBlend);
        var omniEnergy = Mathf.Lerp(0.28f, 0.36f, _eclipseBlend);
        var shaderBoost = Mathf.Lerp(0.72f, 0.84f, _eclipseBlend);
        if (_boardSparkleLight is not null && GodotObject.IsInstanceValid(_boardSparkleLight))
        {
            _boardSparkleLight.Position = wanderPos;
            _boardSparkleLight.LightColor = omniCol;
            _boardSparkleLight.LightEnergy = omniEnergy * wanderPulse * boardVisibleFactor;
        }

        TileVfxLibrary.UpdateBoardWanderLight(wanderPos, boardVisibleFactor * wanderPulse * shaderBoost, diffuseCol, specCol);

        // Sync outer desk moonlight feather beams with A0..A15 eclipse color AND silence in Menu (where real Forward+ VolumetricFog runs — eliminates blue desk leak!)
        var deskBeamCol = new Color(0.64f, 0.80f, 1.0f).Lerp(new Color(0.88f, 0.16f, 0.18f), _eclipseBlend);
        for (var i = 0; i < _moonRig.BeamMaterials.Count; i++)
        {
            var mat = _moonRig.BeamMaterials[i];
            var alpha = (0.042f + 0.016f * MathF.Sin(_elapsed * 0.52f + i * 1.4f) + 0.018f * gust)
                * (1f - MenuPoseAmount)
                * (1f - GameBoxOpenAmount * 0.75f);
            mat.AlbedoColor = new Color(deskBeamCol.R, deskBeamCol.G, deskBeamCol.B, alpha);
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
            _boxInteriorLight.LightEnergy = eased * 4.4f;
        foreach (var spot in _shopGallerySpots)
        {
            if (GodotObject.IsInstanceValid(spot))
                spot.LightEnergy = eased * 15.2f;
        }

        foreach (var bounce in _shopLowerBounces)
        {
            if (GodotObject.IsInstanceValid(bounce))
                bounce.LightEnergy = eased * 2.15f;
        }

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

        var waves = board.TryGetData(Match3Keys.BoardClearWavesKey, out var waveList) && !waveList.Items.IsDefault
            ? waveList.Items
            : [];
        var waveIdx = EntityDataReader.ReadInt(board, Match3Keys.BoardClearWaveIndex);
        var activeWave = (waveIdx >= 0 && waveIdx < waves.Length) ? waves[waveIdx] : null;

        // Build lookup of currently clearing tiles for accurate gem colors
        var tileColorMap = new Dictionary<CellPos, Color>();
        foreach (var entity in session.GetEntities())
        {
            if (!entity.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                continue;
            if (!EntityDataReader.ReadBool(entity, Match3Keys.TileClearing))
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

        Match3AudioManager.PlayMatchCombo(combo, immediateCells.Count);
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

        var events = BoardStateHelper.DeserializeGemEvents(EntityDataReader.ReadString(board, Match3Keys.BoardGemEventsJson));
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

                case "crack_lock":
                    // A8 Double-Sealed Curse cracked 2 -> 1: sharp silver-violet fracture sparks!
                    SpawnShockwaveRing(vfxRoot, pos, new Color(0.88f, 0.56f, 1.0f), targetScale: 1.55f, duration: 0.28f);
                    SpawnShards(vfxRoot, pos, new Color(0.74f, 0.36f, 0.96f), 5, 2);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.1f), new Color(0.90f, 0.72f, 1.0f), 2.2f, 0.24f);
                    Match3AudioManager.Play(Match3Sfx.TileDrop, 1.35f);
                    break;

                case "spawn_bloodstone":
                    // A10 Bloodstone Corruption arrival: heavy obsidian-crimson impact slam!
                    SpawnBlastSphere(vfxRoot, pos, new Color(0.62f, 0.04f, 0.08f), targetScale: 1.45f, duration: 0.34f);
                    SpawnShockwaveRing(vfxRoot, pos, new Color(1.0f, 0.14f, 0.18f), targetScale: 1.95f, duration: 0.36f);
                    SpawnShards(vfxRoot, pos, new Color(0.75f, 0.08f, 0.12f), 8, 2);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.3f), new Color(1.0f, 0.16f, 0.20f), 3.0f, 0.34f);
                    _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.18f);
                    Match3AudioManager.Play(Match3Sfx.CurseLock, 0.82f);
                    break;

                case "shatter_bloodstone":
                    // A10 Bloodstone shattered (+3g & -1.5s active CD): volcanic obsidian + molten gold burst!
                    SpawnBlastSphere(vfxRoot, pos, new Color(1.0f, 0.52f, 0.18f), targetScale: 1.75f, duration: 0.34f);
                    SpawnShockwaveRing(vfxRoot, pos, new Color(1.0f, 0.84f, 0.30f), targetScale: 2.35f, duration: 0.38f);
                    SpawnShards(vfxRoot, pos, new Color(1.0f, 0.78f, 0.26f), 9, 3);
                    SpawnShards(vfxRoot, pos, new Color(0.32f, 0.06f, 0.09f), 5, 2);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.4f), new Color(1.0f, 0.82f, 0.34f), 3.2f, 0.32f);
                    Match3AudioManager.Play(Match3Sfx.PurifyLock, 1.10f);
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
        var beams = new List<ColorBombBeamLink>(trigger.TargetCells.Length);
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
        var waveSeq = EntityDataReader.ReadInt(board, Match3Keys.BoardClearWaveSeq);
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
        foreach (var shard in _shards)
        {
            if (GodotObject.IsInstanceValid(shard.Node))
                shard.Node.QueueFree();
        }
        _shards.Clear();
        foreach (var wave in _waves)
        {
            if (GodotObject.IsInstanceValid(wave.Node))
                wave.Node.QueueFree();
        }
        _waves.Clear();
        foreach (var flash in _flashes)
        {
            if (GodotObject.IsInstanceValid(flash.Light))
                flash.Light.QueueFree();
        }
        _flashes.Clear();
        if (clearStageRigs)
        {
            _moonRig = null;
            _centerLockRig = null;
            _studyRig = null;
            _shroudRig = null;
            _keyLight = null;
            _boxInteriorLight = null;
            _shopGallerySpots.Clear();
            _cameraAttributes = null;
            _deskCandleLight = null;
            _deskFlameNode0 = null;
            _deskFlameNode1 = null;
            _deskFlameCoreMat = null;
            _deskFlameOuterMat = null;
            _deskFlameHaloMat = null;
            _deskCandlePoolMat = null;
            _deskWaxMat = null;
            _dispenserColGlowMats.Clear();
            _dispenserTrackedWidth = -1;
            _dispenserGearL = null;
            _dispenserGearR = null;
            _dispenserPilotMat = null;
            _worldEnvironment = null;
            Array.Clear(_dispenserColSmooth);
            _boardSparkleLight = null;
        }
        _dangerSmooth = 0f;
        _sanctumHitFlashTimer = 0f;
        _lastSanctumHitSeq = 0;
        if (_calloutLabel is not null && GodotObject.IsInstanceValid(_calloutLabel))
            _calloutLabel.Visible = false;
    }

    private void UpdatePerColumnDispenserLights(ISessionRun session, ISndEntity board, Node3D stage, float dt)
    {
        var width = board.GetData<int>(Match3Keys.BoardWidth);
        if (_dispenserTrackedWidth != width || _dispenserColGlowMats.Count != width)
        {
            _dispenserColGlowMats.Clear();
            _dispenserTrackedWidth = width;
            if (_dispenserColTargets.Length < width)
            {
                _dispenserColTargets = new float[width];
                _dispenserColSmooth = new float[width];
            }

            var chuteRoot = stage.GetNodeOrNull<Node3D>("BoardDecor/GemDispenserChute");
            if (chuteRoot is not null && GodotObject.IsInstanceValid(chuteRoot))
            {
                for (var c = 0; c < width; c++)
                {
                    var mat = chuteRoot.GetNodeOrNull<MeshInstance3D>($"DispenserColGlow_{c}")?.MaterialOverride as StandardMaterial3D;
                    if (mat is not null)
                        _dispenserColGlowMats.Add(mat);
                }

                _dispenserGearL = chuteRoot.GetNodeOrNull<Node3D>("DispenserGearL");
                _dispenserGearR = chuteRoot.GetNodeOrNull<Node3D>("DispenserGearR");
                _dispenserPilotMat = chuteRoot.GetNodeOrNull<MeshInstance3D>("DispenserPilotGemL")?.MaterialOverride as StandardMaterial3D;
            }
        }

        if (_dispenserColGlowMats.Count != width)
            return;

        if (AuditDispenserColumnsMask.HasValue)
        {
            var mask = AuditDispenserColumnsMask.Value;
            for (var c = 0; c < width; c++)
                _dispenserColTargets[c] = (mask & (1 << c)) != 0 ? 1.0f : 0.0f;
        }
        else
        {
            TileVisualSyncStrategy.GetColumnEmergenceIntensities(session, board, _dispenserColTargets);
        }

        // Synchronize chute emergence light tint continuously with Blood-Moon Eclipse intensity:
        // A0 warm antique gold -> A7 glowing ember-vermilion -> A15 vivid arterial blood crimson!
        var goldCol = new Color(1.00f, 0.80f, 0.34f);
        var emberCol = new Color(1.00f, 0.36f, 0.14f);
        var crimsonCol = new Color(1.00f, 0.10f, 0.16f);
        var activeCol = _eclipseBlend < 0.5f
            ? goldCol.Lerp(emberCol, _eclipseBlend * 2f)
            : emberCol.Lerp(crimsonCol, (_eclipseBlend - 0.5f) * 2f);
        var boardVisible = Mathf.Clamp((1f - MenuPoseAmount * 1.2f) * (1f - GameBoxOpenAmount * 1.2f), 0f, 1f);

        var maxColActivity = 0f;
        for (var c = 0; c < width; c++)
        {
            var mat = _dispenserColGlowMats[c];
            if (!GodotObject.IsInstanceValid(mat))
                continue;

            var target = _dispenserColTargets[c] * boardVisible;
            if (AuditDispenserColumnsMask.HasValue)
            {
                _dispenserColSmooth[c] = target;
            }
            else
            {
                // Snappy attack when a gem slips out of the chute mouth, rapid clean fade as it falls clear!
                var rate = target > _dispenserColSmooth[c] ? 32f : 14f;
                _dispenserColSmooth[c] = Mathf.Lerp(_dispenserColSmooth[c], target, MathF.Min(1f, dt * rate));
            }

            var lvl = _dispenserColSmooth[c];
            if (lvl > maxColActivity)
                maxColActivity = lvl;
            mat.Emission = activeCol;
            mat.EmissionEnergyMultiplier = Mathf.Lerp(0.05f, 2.75f, lvl);
            mat.AlbedoColor = new Color(activeCol.R, activeCol.G, activeCol.B, Mathf.Lerp(0.04f, 0.86f, lvl));
        }

        // Drive counter-rotating horological escapement gears & eclipse-tinted pilot jewels on the dispenser hood!
        _dispenserGearAngle = (_dispenserGearAngle + dt * (12f + maxColActivity * 165f)) % 360f;
        if (_dispenserGearL is not null && GodotObject.IsInstanceValid(_dispenserGearL))
            _dispenserGearL.RotationDegrees = new Vector3(0f, 0f, _dispenserGearAngle);
        if (_dispenserGearR is not null && GodotObject.IsInstanceValid(_dispenserGearR))
            _dispenserGearR.RotationDegrees = new Vector3(0f, 0f, -_dispenserGearAngle);
        if (_dispenserPilotMat is not null && GodotObject.IsInstanceValid(_dispenserPilotMat))
        {
            var pilotPulse = 0.65f + 0.35f * MathF.Sin(_elapsed * 3.4f);
            _dispenserPilotMat.AlbedoColor = activeCol.Darkened(0.18f);
            _dispenserPilotMat.Emission = activeCol;
            _dispenserPilotMat.EmissionEnergyMultiplier = (0.55f + maxColActivity * 1.45f) * pilotPulse * boardVisible;
        }
    }

    private void BuildDangerAndHitOverlay()
    {
        // Layer 0 renders directly over the 3D world & tabletop while keeping Match3Hud (Layer 1) 100% crisp and readable!
        _dangerOverlayLayer = new CanvasLayer
        {
            Name = "ProximityEyelidsAndHitFlashLayer",
            Layer = 0
        };
        AddChild(_dangerOverlayLayer);

        var shader = new Shader
        {
            Code = """
            shader_type canvas_item;

            uniform sampler2D screen_tex : hint_screen_texture, filter_linear;
            uniform float u_danger : hint_range(0.0, 1.0) = 0.0;
            uniform float u_droop : hint_range(0.0, 1.0) = 0.0;
            uniform float u_hit_flash : hint_range(0.0, 1.0) = 0.0;
            uniform float u_eclipse : hint_range(0.0, 1.0) = 0.0;
            uniform float u_time = 0.0;

            float hash11(float p) {
                p = fract(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return fract(p);
            }

            float noise1(float x) {
                float i = floor(x);
                float f = fract(x);
                f = f * f * (3.0 - 2.0 * f);
                return mix(hash11(i), hash11(i + 1.0), f);
            }

            // Ultra-soft near-field out-of-focus eyelash bokeh veil (ZERO sharp hairs/strands!).
            // Physically, eyelashes sit ~1-2cm from the cornea (far inside near focus), so they cast
            // wide, heavily overlapping, velvety soft shadow waves that dissolve into smooth haze inward.
            float compute_defocused_lash_veil(float x, float d_lid, float reach, float seed, float sway_t) {
                if (d_lid < -0.05 || d_lid > reach * 1.45 || reach < 0.008) {
                    return 0.0;
                }
                float prog = clamp(max(0.0, d_lid) / max(0.008, reach), 0.0, 1.45);
                // Smooth inward optical falloff: silky near lid margin, softly feathering toward screen center
                float long_env = exp(-pow(max(0.0, d_lid) / max(0.012, reach * 0.62), 1.60))
                               * smoothstep(-0.045, 0.030, d_lid);

                // Subtle outward radial fan plus slow drowsy breathing drift
                float fan = (x - 0.46) * 0.32 * max(0.0, d_lid);
                float sx = x - fan;
                float drift = sin(sway_t) * 0.010;

                // Broad low-frequency blurred bokeh lobes (never fine individual needles)
                float lobe_a = 0.5 + 0.5 * sin((sx + drift) * 26.0 + seed + noise1(sx * 5.5 + seed) * 2.2);
                float lobe_b = 0.5 + 0.5 * sin((sx - drift * 0.7) * 44.0 + seed * 1.9 + noise1(sx * 9.5 + seed + 7.3) * 2.5);
                float lobe_c = noise1(sx * 7.5 + seed + 19.1);

                // As shadow reaches further toward center, optical defocus dissolves lobes into velvety haze
                float mod_a = mix(0.36, 0.10, smoothstep(0.0, 0.78, prog));
                float mod_b = mix(0.20, 0.03, smoothstep(0.0, 0.55, prog));
                float soft_wave = clamp(0.56 + (lobe_a - 0.5) * mod_a + (lobe_b - 0.5) * mod_b + (lobe_c - 0.5) * 0.16, 0.25, 1.0);

                return long_env * soft_wave;
            }

            // 17-tap aspect-corrected concentric optical bokeh blur (creamy defocus, zero ring-beading on bright embers)
            vec3 sample_bokeh_blur(vec2 suv, float radius, vec2 aspect_scale) {
                if (radius < 0.0004) {
                    return texture(screen_tex, suv).rgb;
                }
                vec3 acc = texture(screen_tex, suv).rgb * 0.14;
                float r_in = radius * 0.46;
                float r_out = radius * 0.92;

                // Inner ring (6 evenly spaced taps)
                vec2 i0 = vec2(1.0, 0.0) * r_in * aspect_scale;
                vec2 i1 = vec2(0.5, 0.8660) * r_in * aspect_scale;
                vec2 i2 = vec2(-0.5, 0.8660) * r_in * aspect_scale;
                acc += texture(screen_tex, clamp(suv + i0, vec2(0.001), vec2(0.999))).rgb * 0.07;
                acc += texture(screen_tex, clamp(suv - i0, vec2(0.001), vec2(0.999))).rgb * 0.07;
                acc += texture(screen_tex, clamp(suv + i1, vec2(0.001), vec2(0.999))).rgb * 0.07;
                acc += texture(screen_tex, clamp(suv - i1, vec2(0.001), vec2(0.999))).rgb * 0.07;
                acc += texture(screen_tex, clamp(suv + i2, vec2(0.001), vec2(0.999))).rgb * 0.07;
                acc += texture(screen_tex, clamp(suv - i2, vec2(0.001), vec2(0.999))).rgb * 0.07;

                // Outer ring (10 evenly spaced taps, phase-offset from inner ring for smooth circular bokeh)
                vec2 o0 = vec2(0.9511, 0.3090) * r_out * aspect_scale;
                vec2 o1 = vec2(0.5878, 0.8090) * r_out * aspect_scale;
                vec2 o2 = vec2(0.0, 1.0) * r_out * aspect_scale;
                vec2 o3 = vec2(-0.5878, 0.8090) * r_out * aspect_scale;
                vec2 o4 = vec2(-0.9511, 0.3090) * r_out * aspect_scale;
                acc += texture(screen_tex, clamp(suv + o0, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv - o0, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv + o1, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv - o1, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv + o2, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv - o2, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv + o3, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv - o3, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv + o4, vec2(0.001), vec2(0.999))).rgb * 0.044;
                acc += texture(screen_tex, clamp(suv - o4, vec2(0.001), vec2(0.999))).rgb * 0.044;

                return acc;
            }

            // Soft 5-tap pre-blurred sample for dreamy drowsy double-vision ghosting (zero sharp duplicated lines!)
            vec3 sample_soft_ghost(vec2 suv, float blur_r, vec2 aspect_scale) {
                vec2 d = vec2(blur_r) * aspect_scale;
                vec3 c = texture(screen_tex, clamp(suv, vec2(0.001), vec2(0.999))).rgb * 0.36;
                c += texture(screen_tex, clamp(suv + vec2(d.x, d.y * 0.55), vec2(0.001), vec2(0.999))).rgb * 0.16;
                c += texture(screen_tex, clamp(suv - vec2(d.x, d.y * 0.55), vec2(0.001), vec2(0.999))).rgb * 0.16;
                c += texture(screen_tex, clamp(suv + vec2(-d.x * 0.65, d.y), vec2(0.001), vec2(0.999))).rgb * 0.16;
                c += texture(screen_tex, clamp(suv - vec2(-d.x * 0.65, d.y), vec2(0.001), vec2(0.999))).rgb * 0.16;
                return c;
            }

            void fragment() {
                vec2 uv = UV;
                vec2 suv = SCREEN_UV;
                vec2 aspect_scale = vec2(SCREEN_PIXEL_SIZE.x / max(SCREEN_PIXEL_SIZE.y, 0.000001), 1.0);
                float hit_wince = smoothstep(0.40, 1.0, u_hit_flash) * 0.16;
                float eff_danger = clamp(u_danger + hit_wince, 0.0, 1.0);

                // =========================================================================
                // 1. ULTRA-BLURRED HEAVY EYELIDS + DEFOCUSED LASH VEIL GEOMETRY
                //    Computes wide Gaussian-feathered eyelid aperture & dual-ghosted
                //    defocused lash veil FIRST so the scene underneath can be optically
                //    blurred in proportion to eyelid & lash-fringe proximity!
                // =========================================================================
                float lid_soft = 0.0;
                float lid_core = 0.0;
                float lash_veil = 0.0;
                float lash_ghost_diff = 0.0;
                float side_tunnel = 0.0;
                float board_protect = smoothstep(0.09, 0.18, uv.x) * (1.0 - smoothstep(0.46, 0.56, uv.x));

                if (eff_danger > 0.004) {
                    float dx_eye = (uv.x - 0.42) / 0.66;
                    float arch = clamp(dx_eye * dx_eye, 0.0, 1.0);
                    float gentle_ramp = smoothstep(0.02, 1.0, eff_danger);

                    // Smooth, gradually deepening drowsy lid curve (clearly awakens early, deepens steadily)
                    float lid_prog = pow(gentle_ramp, 0.78);
                    float droop_push = u_droop * lid_prog * mix(0.062, 0.032, board_protect);
                    float upper_base = mix(0.008, mix(0.124, 0.066, board_protect), lid_prog) + droop_push;
                    float lower_base = mix(0.008, mix(0.098, 0.056, board_protect), lid_prog) + droop_push * 0.64;

                    float upper_edge = upper_base + arch * mix(0.028, mix(0.155, 0.074, board_protect), lid_prog);
                    float lower_edge = lower_base + arch * mix(0.022, 0.128, lid_prog);

                    // Very gentle organic waviness on the blurred lid margin
                    float rim_wave = (noise1(uv.x * 11.0 + u_time * 0.18) - 0.5) * 0.010 * lid_prog;

                    float d_top = uv.y - (upper_edge + rim_wave);
                    float d_bot = (1.0 - uv.y) - (lower_edge - rim_wave * 0.75);

                    // Wide, creamy Gaussian feather on the eyelids themselves (ZERO crisp dark rim!)
                    float feather_u = mix(0.095, mix(0.210, 0.140, board_protect), lid_prog);
                    float feather_l = mix(0.085, mix(0.190, 0.130, board_protect), lid_prog);

                    float soft_u = exp(-pow(max(0.0, d_top) / max(0.001, feather_u * 0.72), 1.80));
                    float soft_l = exp(-pow(max(0.0, d_bot) / max(0.001, feather_l * 0.72), 1.80));
                    lid_soft = clamp(max(soft_u, soft_l), 0.0, 1.0);

                    // Wide-transition deep core shadow (softly blurred 0.14-UV ramp, no sharp contour line!)
                    float core_u = 1.0 - smoothstep(-0.048, 0.096, d_top);
                    float core_l = 1.0 - smoothstep(-0.042, 0.088, d_bot);
                    lid_core = clamp(max(core_u, core_l), 0.0, 1.0);

                    // Ultra-blurred near-pupil eyelash bokeh veil + subtle optical double-shadow ghost
                    float lash_drive = smoothstep(0.04, 0.96, eff_danger) * (0.56 + 0.44 * u_droop);
                    float reach_u = mix(0.055, 0.39, lash_drive);
                    float reach_l = mix(0.040, 0.25, lash_drive);

                    float g_dx = (0.014 + 0.010 * u_droop) * (0.7 + 0.3 * cos(u_time * 1.1));
                    float g_dy = 0.024 * lash_drive;

                    float u_veil_main = compute_defocused_lash_veil(uv.x, d_top, reach_u, 11.3, u_time * 0.85);
                    float u_veil_ghost = compute_defocused_lash_veil(uv.x + g_dx, d_top - g_dy, reach_u * 1.08, 11.3, u_time * 0.85 - 0.35);
                    float l_veil_main = compute_defocused_lash_veil(uv.x, d_bot, reach_l, 41.7, u_time * 0.78 + 1.8);
                    float l_veil_ghost = compute_defocused_lash_veil(uv.x - g_dx * 0.85, d_bot - g_dy * 0.85, reach_l * 1.08, 41.7, u_time * 0.78 + 1.45);

                    float u_veil = clamp(u_veil_main * 0.72 + u_veil_ghost * 0.40, 0.0, 1.0);
                    float l_veil = clamp(l_veil_main * 0.66 + l_veil_ghost * 0.36, 0.0, 1.0);
                    lash_veil = max(u_veil, l_veil);
                    lash_ghost_diff = clamp(max(u_veil_ghost, l_veil_ghost) * 0.68, 0.0, 1.0);

                    // Soft lateral drowsiness vignette
                    float side_l = 1.0 - smoothstep(0.0, 0.11, uv.x);
                    float side_r = 1.0 - smoothstep(0.84, 1.0, uv.x);
                    side_tunnel = max(side_l * 0.42, side_r * 0.75) * smoothstep(0.08, 0.95, eff_danger);
                }

                // =========================================================================
                // 2. SPATIALLY COUPLED OPTICAL BOKEH BLUR + SUBTLE BLURRED DOUBLE-VISION
                //    Scene blurs organically under the descending eyelids & lash bokeh veil
                //    while adding gentle, dreamy blurred double-vision + trailing ghosting.
                // =========================================================================
                float blur_zone = clamp(lid_soft * 0.90 + lash_veil * 0.48 + side_tunnel * 0.28, 0.0, 1.0);
                float global_drowsy_blur = smoothstep(0.14, 0.98, eff_danger) * (0.28 + 0.72 * u_droop) * mix(0.22, 0.10, board_protect);
                float blur_radius = clamp(blur_zone * mix(0.0032, 0.0124, eff_danger) + global_drowsy_blur * 0.0052, 0.0, 0.0132);

                vec3 scene_col = sample_bokeh_blur(suv, blur_radius, aspect_scale);

                float dv_env = smoothstep(0.06, 0.96, eff_danger) * (0.40 + 0.60 * u_droop);
                if (dv_env > 0.004) {
                    // Subtle dreamy double-vision: stronger along blurred eyelid/lash fringe, gentler over Match-3 gems
                    float fringe_boost = 0.58 + 0.62 * clamp(lid_soft * 0.7 + lash_veil * 0.85, 0.0, 1.0);
                    float amp = mix(0.0076, 0.0044, board_protect) * dv_env * fringe_boost;
                    vec2 drift = vec2(
                        cos(u_time * 1.25) * 0.86 + sin(u_time * 0.58) * 0.22,
                        sin(u_time * 0.88) * 0.34 + u_droop * 0.24
                    ) * amp;

                    float ghost_blur = max(blur_radius * 0.95, 0.0030 * dv_env);
                    vec3 ghost_p1 = sample_soft_ghost(suv + drift, ghost_blur, aspect_scale);
                    vec3 ghost_p2 = sample_soft_ghost(suv + drift * 1.60, ghost_blur * 1.30, aspect_scale);
                    vec3 ghost_n1 = sample_soft_ghost(suv - drift * 0.65, ghost_blur * 1.08, aspect_scale);

                    vec3 tired_tint = mix(vec3(0.95, 0.97, 1.04), vec3(1.06, 0.88, 0.90), u_eclipse);
                    vec3 ghost_mix = ghost_p1 * 0.54 + ghost_p2 * tired_tint * 0.28 + ghost_n1 * 0.18;
                    float ghost_w = clamp(dv_env * mix(0.30, 0.20, board_protect) * (0.72 + 0.42 * fringe_boost), 0.0, 0.36);
                    scene_col = mix(scene_col, ghost_mix, ghost_w);
                }

                // =========================================================================
                // 3. COMPOSITE SILKY BLURRED EYELID & LASH SHADOW VEIL
                // =========================================================================
                vec4 out_col = vec4(0.0);
                if (eff_danger > 0.004) {
                    float gentle_ramp = smoothstep(0.02, 1.0, eff_danger);
                    float lid_prog = pow(gentle_ramp, 0.78);
                    float lash_drive = smoothstep(0.04, 0.96, eff_danger) * (0.56 + 0.44 * u_droop);

                    // Velvety translucent defocused lash shadow + subtle ghost fringe (never opaque black streaks!)
                    float lash_alpha = (lash_veil * mix(0.14, 0.38, lash_drive) + lash_ghost_diff * mix(0.05, 0.13, lash_drive))
                                     * (1.0 - lid_core * 0.78);

                    vec3 lid_shadow = mix(vec3(0.005, 0.004, 0.009), vec3(0.012, 0.002, 0.005), u_eclipse);
                    float penumbra = clamp(lid_soft - lid_core * 0.82, 0.0, 1.0);
                    float heartbeat = 0.76 + 0.24 * sin(u_time * mix(2.4, 5.2, eff_danger));
                    // Restrained atmospheric warmth on outer penumbra (smooth, zero shredded red curtains)
                    vec3 bloodshot_rim = vec3(0.30, 0.016, 0.032) * (0.80 + 0.32 * heartbeat);

                    float lid_alpha = clamp(
                        lid_core * mix(0.30, 0.90, lid_prog)
                        + penumbra * mix(0.15, 0.46, lid_prog)
                        + lash_alpha
                        + side_tunnel * 0.30,
                        0.0, 0.93);
                    vec3 lid_col = mix(lid_shadow, bloodshot_rim, penumbra * smoothstep(0.24, 0.95, eff_danger) * 0.36);
                    lid_col = mix(lid_col, lid_shadow * 0.88, clamp(lash_alpha * 1.6, 0.0, 0.75));
                    out_col = vec4(lid_col, lid_alpha);
                }

                // =========================================================================
                // 3. VISCERAL ARTERIAL-CRIMSON SANCTUM HIT FLASH (ZERO salmon/peach blowout!)
                // =========================================================================
                if (u_hit_flash > 0.004) {
                    vec2 centered = (uv - vec2(0.5)) * 2.0;
                    float edge_r = length(centered * vec2(0.94, 1.06));
                    float ang = atan(centered.y, centered.x);

                    float ray_n = noise1((ang + 3.14159) * 5.2 + 2.1) * 0.62
                                + noise1((ang + 3.14159) * 13.5 + 7.4) * 0.38;
                    float radial_body = smoothstep(0.66 - ray_n * 0.16, 1.26, edge_r);
                    float corner_deep = smoothstep(0.96 - ray_n * 0.10, 1.40, edge_r);

                    float surge_env = smoothstep(0.0, 0.82, u_hit_flash);
                    float spike = smoothstep(0.60, 0.98, u_hit_flash);
                    vec3 deep_blood = vec3(0.26, 0.004, 0.012);
                    vec3 arterial_crimson = vec3(0.68, 0.014, 0.026);
                    vec3 peak_ruby = vec3(0.86, 0.032, 0.042);

                    vec3 impact_col = mix(deep_blood, arterial_crimson, clamp(radial_body * 0.85 + ray_n * 0.25, 0.0, 1.0));
                    impact_col = mix(impact_col, peak_ruby, clamp(corner_deep * (0.45 + 0.55 * spike) * (0.65 + 0.35 * ray_n), 0.0, 1.0));

                    float impact_alpha = clamp(surge_env * (0.60 * radial_body + 0.26 * corner_deep), 0.0, 0.84);

                    out_col.rgb = mix(out_col.rgb, impact_col, impact_alpha);
                    out_col.a = clamp(out_col.a + impact_alpha * (1.0 - out_col.a), 0.0, 0.92);
                }

                // Composite eyelid/lash shadows & hit flash cleanly over the double-vision ghosted scene
                vec3 final_rgb = mix(scene_col, out_col.rgb, out_col.a);
                COLOR = vec4(final_rgb, 1.0);
            }
            """
        };

        _dangerOverlayShader = new ShaderMaterial { Shader = shader };
        _dangerOverlayRect = new ColorRect
        {
            Name = "ProximityEyelidsRect",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _dangerOverlayShader,
            Color = Colors.White,
            Visible = false
        };
        _dangerOverlayRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _dangerOverlayLayer.AddChild(_dangerOverlayRect);
    }

    private void UpdateDangerEyelidsAndHitFlash(ISndEntity? battle, bool started, float dt)
    {
        if (_dangerOverlayShader is null || _dangerOverlayRect is null || !GodotObject.IsInstanceValid(_dangerOverlayRect))
            return;

        // 1. Detect fresh Sanctum damage hits via BattleSanctumHitSeq
        if (battle is not null)
        {
            var hitSeq = EntityDataReader.ReadInt(battle, Match3Keys.BattleSanctumHitSeq);
            if (hitSeq > _lastSanctumHitSeq && _lastSanctumHitSeq >= 0)
            {
                if (started && MenuPoseAmount < 0.25f)
                {
                    _sanctumHitFlashTimer = _sanctumHitFlashDuration;
                    _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + 0.55f);
                }
            }

            _lastSanctumHitSeq = hitSeq;
        }

        if (_sanctumHitFlashTimer > 0f)
            _sanctumHitFlashTimer = MathF.Max(0f, _sanctumHitFlashTimer - dt);

        var hitFlashNorm = AuditHitFlashOverride.HasValue
            ? Mathf.Clamp(AuditHitFlashOverride.Value, 0f, 1f)
            : Mathf.Clamp(_sanctumHitFlashTimer / _sanctumHitFlashDuration, 0f, 1f);

        // 2. Evaluate closest enemy distance to Sanctum during active tabletop combat
        var targetDanger = 0f;
        if (AuditDangerOverride.HasValue)
        {
            targetDanger = Mathf.Clamp(AuditDangerOverride.Value, 0f, 1f);
            _dangerSmooth = targetDanger;
        }
        else if (started && battle is not null && MenuPoseAmount < 0.25f && GameBoxOpenAmount < 0.15f)
        {
            var shopOpen = EntityDataReader.ReadBool(battle, Match3Keys.BattleShopOpen);
            var gameOver = EntityDataReader.ReadBool(battle, Match3Keys.BattleGameOver);
            var victory = EntityDataReader.ReadBool(battle, Match3Keys.BattleVictory);
            var draftOpen = battle.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var pendingDraft)
                && !pendingDraft.Items.IsDefaultOrEmpty;

            if (!shopOpen && !gameOver && !victory && !draftOpen)
            {
                var enemies = BattleRules.DeserializeEnemies(EntityDataReader.ReadString(battle, Match3Keys.BattleEnemiesJson));
                var minDist = float.MaxValue;
                foreach (var e in enemies)
                {
                    if (e.Hp > 0 && e.Distance < minDist)
                        minDist = e.Distance;
                }

                // Safe outer ring (>= 5.35u): 0.
                // Early, gentle progressive warning from 5.35u down to 1.30u (Sanctum contact = 1.15u):
                // Sub-quadratic ramp (pow 1.35) opens a generous ~10-15s reaction window before impact.
                if (minDist < 5.35f)
                {
                    var norm = Mathf.Clamp((5.35f - minDist) / (5.35f - 1.30f), 0f, 1f);
                    targetDanger = MathF.Pow(norm, 1.35f);
                }
            }

            var rate = targetDanger > _dangerSmooth ? 2.3f : 1.7f;
            _dangerSmooth = Mathf.Lerp(_dangerSmooth, targetDanger, MathF.Min(1f, dt * rate));
        }
        else
        {
            _dangerSmooth = Mathf.Lerp(_dangerSmooth, 0f, MathF.Min(1f, dt * 4.5f));
        }

        // 3. Natural asymmetric drowsy heavy-eyelid rhythm: slowly sags heavy over 78% of cycle, then eases back open
        var cycleSpeed = Mathf.Lerp(0.42f, 0.88f, _dangerSmooth);
        _eyelidCycleTime += dt * cycleSpeed;
        var phase = _eyelidCycleTime - MathF.Floor(_eyelidCycleTime);
        float rawDroop;
        if (phase < 0.78f)
        {
            var s = phase / 0.78f;
            rawDroop = s * s * (3f - 2f * s);
        }
        else
        {
            // Quick startled snap back open
            var s = (phase - 0.78f) / 0.22f;
            rawDroop = 1f - s * s;
        }

        // Deterministic peak-droop showcase during visual audit so heavy eyelids read crisply in screenshots!
        var targetDroop = AuditDangerOverride.HasValue ? 0.82f : rawDroop;
        _eyelidDroopSmooth = AuditDangerOverride.HasValue
            ? targetDroop
            : Mathf.Lerp(_eyelidDroopSmooth, targetDroop, MathF.Min(1f, dt * 10f));

        var active = _dangerSmooth > 0.004f || hitFlashNorm > 0.004f;
        _dangerOverlayRect.Visible = active;
        if (active)
        {
            _dangerOverlayShader.SetShaderParameter("u_danger", _dangerSmooth);
            _dangerOverlayShader.SetShaderParameter("u_droop", _eyelidDroopSmooth);
            _dangerOverlayShader.SetShaderParameter("u_hit_flash", hitFlashNorm);
            _dangerOverlayShader.SetShaderParameter("u_eclipse", _eclipseBlend);
            _dangerOverlayShader.SetShaderParameter("u_time", _elapsed);
        }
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

file static class EntityDataReader
{
    public static bool ReadBool(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, bool fallback = false) =>
        entity is not null && entity.TryGetData<bool>(key, out var value) ? value : fallback;

    public static int ReadInt(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, int fallback = 0) =>
        entity is not null && entity.TryGetData<int>(key, out var value) ? value : fallback;

    public static string? ReadString(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, string? fallback = null) =>
        entity is not null && entity.TryGetData<string>(key, out var value) ? value : fallback;
}
