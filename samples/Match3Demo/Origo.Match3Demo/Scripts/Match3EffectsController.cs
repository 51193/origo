using System;
using System.Collections.Generic;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;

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

    private readonly Match3Entry _entry;
    private readonly List<ActiveShard> _shards = [];
    private readonly List<ActiveWave> _waves = [];
    private readonly List<ActiveLightFlash> _flashes = [];
    private readonly Random _vfxRng = new(20261213);

    private ISessionRun? _trackedSession;
    private int _lastScore;
    private float _elapsed;

    // Camera shake state
    private Camera3D? _trackedCamera;
    private Transform3D _baseCameraTransform;
    private float _baseCameraFov = 46f;
    private float _shakeTrauma;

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

        EnsureBoardDeckBuilt(stage, board);
        UpdateAmbientLight(stage);
        TrackCamera(stage);

        var score = board.GetData<int>(Match3Keys.BoardScore);
        if (!ReferenceEquals(session, _trackedSession))
        {
            // Session changed (initial boot or Save/Load): sync baseline silently without false shake.
            _trackedSession = session;
            _lastScore = score;
            _shakeTrauma = 0f;
            ResetVfxState();
        }
        else if (score < _lastScore)
        {
            // Board reset (New Game): sync baseline silently.
            _lastScore = score;
            _shakeTrauma = 0f;
        }
        else if (score > _lastScore)
        {
            var deltaScore = score - _lastScore;
            _lastScore = score;
            var combo = Math.Max(1, board.GetData<int>(Match3Keys.BoardCombo));
            OnScoreBurst(session, board, stage, deltaScore, combo);
        }

        UpdateCameraShake(dt);
        UpdateVfx(dt);
        UpdateCallout(dt);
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
    }

    private void UpdateAmbientLight(Node3D stage)
    {
        var light = stage.GetNodeOrNull<OmniLight3D>("AmbientSparkleLight");
        if (light is null || !GodotObject.IsInstanceValid(light))
            return;

        light.Position = new Vector3(
            Mathf.Sin(_elapsed * 0.72f) * 3.1f,
            1.4f + Mathf.Cos(_elapsed * 0.51f) * 1.6f,
            5.2f);
        light.LightEnergy = 0.42f + 0.09f * Mathf.Sin(_elapsed * 1.4f);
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

    private void OnScoreBurst(ISessionRun session, ISndEntity board, Node3D stage, int deltaScore, int combo)
    {
        // Trauma scales smoothly with both points earned and combo multiplier.
        var scoreFactor = Mathf.Log(1f + deltaScore / 35f) * 0.28f;
        var comboFactor = (combo - 1) * 0.16f;
        var addedTrauma = Mathf.Clamp(0.16f + scoreFactor + comboFactor, 0.16f, 0.95f);
        _shakeTrauma = Mathf.Min(1.0f, _shakeTrauma + addedTrauma);

        TriggerCallout(deltaScore, combo);

        var vfxRoot = stage.GetNodeOrNull<Node3D>("VfxRoot");
        if (vfxRoot is null || !GodotObject.IsInstanceValid(vfxRoot))
            return;

        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);

        var clearingTiles = new List<(Vector3 Pos, Color Color, SpecialKind Special)>();
        foreach (var entity in session.GetEntities())
        {
            if (!entity.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                continue;
            if (!entity.TryGetData<bool>(Match3Keys.TileClearing).value)
                continue;

            var gx = entity.GetData<int>(Match3Keys.TileGridX);
            var gy = entity.GetData<int>(Match3Keys.TileGridY);
            var (wx, wy) = Match3Keys.GridToWorldXY(gx, gy, width, height, cellSize);
            var colorIdx = entity.GetData<int>(Match3Keys.TileColor);
            var special = (SpecialKind)entity.GetData<int>(Match3Keys.TileSpecial);
            var color = special == SpecialKind.ColorBomb
                ? new Color(1f, 0.72f, 1f)
                : GemMeshLibrary.GetGemColor(colorIdx);

            clearingTiles.Add((new Vector3(wx, wy, 0.18f), color, special));
        }

        if (clearingTiles.Count == 0)
            return;

        var centroid = Vector3.Zero;
        var colorSum = new Color(0f, 0f, 0f);
        var shardsPerTile = Math.Clamp(_maxShardsPerBurst / Math.Max(1, clearingTiles.Count), 2, 5);

        foreach (var (pos, color, special) in clearingTiles)
        {
            centroid += pos;
            colorSum += color;
            SpawnShards(vfxRoot, pos, color, shardsPerTile, combo);

            switch (special)
            {
                case SpecialKind.LineH:
                    SpawnLaserBeam(vfxRoot, pos, horizontal: true, color, width * cellSize + 0.6f);
                    break;
                case SpecialKind.LineV:
                    SpawnLaserBeam(vfxRoot, pos, horizontal: false, color, height * cellSize + 0.6f);
                    break;
                case SpecialKind.Bomb3x3:
                    SpawnBlastSphere(vfxRoot, pos, new Color(0.95f, 0.56f, 0.16f), targetScale: 2.35f, duration: 0.34f);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.4f), new Color(0.95f, 0.58f, 0.18f), 3.1f, 0.34f);
                    break;
                case SpecialKind.ColorBomb:
                    SpawnBlastSphere(vfxRoot, pos, new Color(0.80f, 0.52f, 0.95f), targetScale: 3.6f, duration: 0.42f);
                    SpawnFlashLight(vfxRoot, pos + new Vector3(0f, 0f, 1.8f), new Color(0.90f, 0.82f, 0.98f), 3.8f, 0.40f);
                    break;
            }
        }

        centroid /= clearingTiles.Count;
        var avgColor = new Color(
            Mathf.Clamp(colorSum.R / clearingTiles.Count, 0.25f, 1f),
            Mathf.Clamp(colorSum.G / clearingTiles.Count, 0.25f, 1f),
            Mathf.Clamp(colorSum.B / clearingTiles.Count, 0.25f, 1f));

        // High combos shift the burst glow toward radiant gold-white.
        var flashColor = combo >= 3 ? avgColor.Lerp(new Color(0.96f, 0.88f, 0.60f), 0.50f) : avgColor;
        var flashEnergy = Mathf.Clamp(1.1f + deltaScore / 180f + (combo - 1) * 0.45f, 1.1f, 3.8f);
        SpawnFlashLight(vfxRoot, centroid + new Vector3(0f, 0f, 1.6f), flashColor, flashEnergy, 0.32f);
        SpawnShockwaveRing(vfxRoot, centroid, flashColor, 1.55f + Math.Min(combo, 5) * 0.42f, 0.30f);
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

        if (_shakeTrauma <= 0.0001f)
        {
            _trackedCamera.Transform = _baseCameraTransform;
            _trackedCamera.Fov = _baseCameraFov;
            return;
        }

        var shake = _shakeTrauma * _shakeTrauma;
        // Multi-frequency trigonometric turbulence gives punchy, smooth 60fps impact shake.
        var offsetX = (Mathf.Sin(_elapsed * 53f) * 0.65f + Mathf.Cos(_elapsed * 89f) * 0.35f) * 0.48f * shake;
        var offsetY = (Mathf.Cos(_elapsed * 61f) * 0.65f + Mathf.Sin(_elapsed * 97f) * 0.35f) * 0.48f * shake;
        var rollRad = Mathf.DegToRad((Mathf.Sin(_elapsed * 47f) * 3.1f) * shake);

        var shaken = _baseCameraTransform;
        shaken.Origin += new Vector3(offsetX, offsetY, 0f);
        shaken.Basis = shaken.Basis.Rotated(Vector3.Forward, rollRad);

        _trackedCamera.Transform = shaken;
        _trackedCamera.Fov = _baseCameraFov + 2.4f * shake;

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

    private void ResetVfxState()
    {
        _shards.Clear();
        _waves.Clear();
        _flashes.Clear();
        if (_calloutLabel is not null && GodotObject.IsInstanceValid(_calloutLabel))
            _calloutLabel.Visible = false;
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
