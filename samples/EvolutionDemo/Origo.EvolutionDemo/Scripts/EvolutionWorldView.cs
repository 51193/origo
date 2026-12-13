using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.V4;

namespace Origo.EvolutionDemo;

/// <summary>Ecological color filter applied by <see cref="EvolutionWorldView" />.</summary>
public enum EvolutionViewMode
{
    Normal = 0,
    Diet = 1,
    Combat = 2,
    Energy = 3,
}

/// <summary>
///     Draws the pond, creatures, and food directly from SND entity data. The
///     simulation owns positions; per-entity Godot scenes stay empty placeholders
///     so 100+ creatures do not require a second animation system.
/// </summary>
public partial class EvolutionWorldView : Node2D
{
    private const float DefaultZoomFactor = 3.6f;
    private readonly DemoEntry _entry;
    private Vector2 _viewportSize;

    /// <summary>Dynamic center of the active viewport in screen pixels.</summary>
    public Vector2 ViewportCenter => _viewportSize * 0.5f;

    /// <summary>Active ecological color filter.</summary>
    public EvolutionViewMode ViewMode { get; set; } = EvolutionViewMode.Normal;

    /// <summary>When true, the camera tracks the currently selected creature.</summary>
    public bool FollowSelected { get; set; }

    /// <summary>Pixels per world unit at which the whole pond exactly fits.</summary>
    public float FitViewScale { get; private set; } = 1f;

    /// <summary>Current camera scale in screen pixels per pond world unit.</summary>
    public float ViewScale { get; private set; } = 1f;

    /// <summary>World point displayed at the viewport center.</summary>
    public Vector2 Focus { get; private set; }

    private string? _selectedName;
    private ISessionRun? _cachedSession;
    private ISndEntity? _controller;
    private int _lastCreatureCount;
    private int _terrainSeed = int.MinValue;
    private ImageTexture? _terrainTexture;
    private readonly Dictionary<string, CreatureAppearance> _appearanceCache = new(StringComparer.Ordinal);

    /// <summary>Currently selected creature name; drawn with a highlight.</summary>
    public string? SelectedName
    {
        get => _selectedName;
        set
        {
            if (string.Equals(_selectedName, value, StringComparison.Ordinal))
                return;
            _selectedName = value;
            QueueRedraw();
        }
    }

    public EvolutionWorldView(DemoEntry entry)
    {
        _entry = entry;
    }

    public override void _Ready()
    {
        ZIndex = -10;
        UpdateViewportMetrics();
        GetViewport().SizeChanged += OnViewportSizeChanged;
        Focus = Vector2.Zero;
        ViewScale = Mathf.Min(FitViewScale * DefaultZoomFactor, MaxViewScale);
        ApplyTransform();
        SetProcess(true);
    }

    private void OnViewportSizeChanged()
    {
        var previousFit = FitViewScale;
        UpdateViewportMetrics();
        if (previousFit > 0f && Mathf.IsEqualApprox(ViewScale, previousFit))
            ViewScale = FitViewScale;
        else
            ViewScale = Mathf.Clamp(ViewScale, FitViewScale, MaxViewScale);
        ClampFocus();
        ApplyTransform();
    }

    /// <summary>Maps a viewport-space point to pond-local world coordinates.</summary>
    public Vector2 ScreenToWorld(Vector2 screen) =>
        Focus + ((screen - ViewportCenter) / ViewScale);

    /// <summary>Maps a pond-local world point to viewport coordinates.</summary>
    public Vector2 WorldToScreen(Vector2 world) =>
        ViewportCenter + ((world - Focus) * ViewScale);

    /// <summary>Resets the camera to the whole pond, centered.</summary>
    public void ResetView()
    {
        Focus = Vector2.Zero;
        ViewScale = FitViewScale;
        ApplyTransform();
    }

    /// <summary>Restores the default local view used when a pond starts.</summary>
    public void RestoreDefaultView()
    {
        Focus = Vector2.Zero;
        ViewScale = Mathf.Min(FitViewScale * DefaultZoomFactor, MaxViewScale);
        ApplyTransform();
    }

    /// <summary>Zooms around a viewport-space point.</summary>
    public void ZoomAt(Vector2 screenPoint, float factor)
    {
        var world = ScreenToWorld(screenPoint);
        var next = Mathf.Clamp(ViewScale * factor, FitViewScale, MaxViewScale);
        if (Mathf.Abs(next - ViewScale) <= 0.0001f)
            return;
        ViewScale = next;
        Focus = world - ((screenPoint - ViewportCenter) / ViewScale);
        ClampFocus();
        ApplyTransform();
    }

    /// <summary>Pans by a viewport-space delta.</summary>
    public void Pan(Vector2 screenDelta)
    {
        FollowSelected = false;
        Focus -= screenDelta / ViewScale;
        ClampFocus();
        ApplyTransform();
    }

    /// <summary>Centers the camera on a world coordinate and ensures a readable zoom.</summary>
    public void FocusOn(Vector2 worldPoint, float minZoomFactor = 4.5f)
    {
        Focus = worldPoint;
        var targetScale = Mathf.Clamp(FitViewScale * minZoomFactor, FitViewScale, MaxViewScale);
        if (ViewScale < targetScale)
            ViewScale = targetScale;
        ClampFocus();
        ApplyTransform();
    }

    /// <summary>Largest practical zoom: enough to inspect individual bodies and patterns.</summary>
    public float MaxViewScale => Mathf.Max(1.5f, FitViewScale * 30f);

    /// <summary>Re-reads world settings after a pond is created or loaded.</summary>
    public void RefreshWorldBounds()
    {
        UpdateViewportMetrics();
        RestoreDefaultView();
    }

    private void UpdateViewportMetrics()
    {
        _viewportSize = GetViewport().GetVisibleRect().Size;
        FitViewScale = Mathf.Max(0.02f, Mathf.Min(
            (_viewportSize.X - 180f) / (Tuning.PondRadius * 2f),
            (_viewportSize.Y - 160f) / (Tuning.PondRadius * 2f)));
    }

    private void ClampFocus()
    {
        var half = _viewportSize / (2f * ViewScale);
        var maxX = Mathf.Max(0f, Tuning.PondRadius - half.X);
        var maxY = Mathf.Max(0f, Tuning.PondRadius - half.Y);
        Focus = new Vector2(
            Mathf.Clamp(Focus.X, -maxX, maxX),
            Mathf.Clamp(Focus.Y, -maxY, maxY));
    }

    private void ApplyTransform()
    {
        Position = ViewportCenter - (Focus * ViewScale);
        Scale = new Vector2(ViewScale, ViewScale);
        QueueRedraw();
    }

    private static bool IsVisible(Vector2 worldPosition, float margin, Vector2 viewMin, Vector2 viewMax) =>
        worldPosition.X >= viewMin.X - margin
        && worldPosition.X <= viewMax.X + margin
        && worldPosition.Y >= viewMin.Y - margin
        && worldPosition.Y <= viewMax.Y + margin;

    public override void _Process(double delta)
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        if (session is null)
        {
            QueueRedraw();
            return;
        }

        var controller = ResolveController(session);
        if (controller is null)
            return;
        var phase = ReadString(controller, DemoKeys.Phase, DemoKeys.PhaseMenu);
        var animating = !ReadBool(controller, DemoKeys.Paused, false)
            && !ReadBool(controller, DemoKeys.FastForwardActive, false)
            && (string.Equals(phase, DemoKeys.PhaseRunning, StringComparison.Ordinal)
                || string.Equals(phase, DemoKeys.PhaseStarting, StringComparison.Ordinal));
        if (FollowSelected && _selectedName is not null)
        {
            var selected = session.FindByName(_selectedName);
            if (selected is not null && !selected.IsPendingKill)
            {
                var target = ReadPosition(selected);
                Focus = Focus.Lerp(target, Mathf.Clamp((float)delta * 10f, 0.15f, 1f));
                ClampFocus();
                ApplyTransform();
                return;
            }

            FollowSelected = false;
        }

        if (animating)
            QueueRedraw();
    }

    /// <summary>
    ///     Resolves and caches the pond controller so the per-frame draw does not
    ///     linearly scan the session for it. The cache is dropped when the
    ///     foreground session changes or the cached entity is gone.
    /// </summary>
    private ISndEntity? ResolveController(ISessionRun session)
    {
        if (!ReferenceEquals(session, _cachedSession))
        {
            _cachedSession = session;
            _controller = null;
        }

        if (_controller is null || _controller.IsPendingKill)
            _controller = session.FindByName(DemoEntry.ControllerName);
        return _controller;
    }

    public override void _Draw()
    {
        DrawCircle(Vector2.Zero, Tuning.PondRadius + 12f, new Color(0.02f, 0.055f, 0.09f, 1f));
        DrawCircle(Vector2.Zero, Tuning.PondRadius, new Color(0.035f, 0.09f, 0.125f, 1f));

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var controller = session is null ? null : ResolveController(session);
        if (controller is not null)
        {
            var seed = ReadInt(controller, DemoKeys.Seed, 1);
            EnsureTerrainTexture(seed);
            if (_terrainTexture is not null)
            {
                var diameter = Tuning.PondRadius * 2f;
                DrawTextureRect(
                    _terrainTexture,
                    new Rect2(-Tuning.PondRadius, -Tuning.PondRadius, diameter, diameter),
                    false);
            }
        }

        DrawArc(Vector2.Zero, Tuning.PondRadius, 0f, Mathf.Tau, 96, new Color(0.16f, 0.5f, 0.55f, 0.8f), 3f, true);
        DrawArc(Vector2.Zero, Tuning.PondRadius * 0.66f, 0f, Mathf.Tau, 80, new Color(0.1f, 0.25f, 0.3f, 0.4f), 1f, true);

        if (session is null)
            return;

        var pondTime = controller is null ? 0f : ReadFloat(controller, DemoKeys.Time, 0f);
        var interpolation = 1f;
        if (controller is not null
            && string.Equals(
                ReadString(controller, DemoKeys.Phase, DemoKeys.PhaseMenu),
                DemoKeys.PhaseRunning,
                StringComparison.Ordinal))
        {
            interpolation = Mathf.Clamp(
                ReadFloat(controller, DemoKeys.Accumulator, 0f) / Tuning.SimulationTickSeconds,
                0f, 1f);
        }

        var halfView = _viewportSize / (2f * ViewScale);
        var viewMin = Focus - halfView;
        var viewMax = Focus + halfView;
        var highDensity = _lastCreatureCount > 900;
        var creatureCount = 0;
        foreach (var entity in session.GetEntities())
        {
            var (isKind, kind) = entity.TryGetData<string>(DemoKeys.Kind);
            if (!isKind)
                continue;

            if (string.Equals(kind, DemoKeys.FoodSourceKind, StringComparison.Ordinal))
            {
                var position = ReadPosition(entity);
                if (IsVisible(position, Tuning.FoodPatchRadius, viewMin, viewMax))
                {
                    // No center icon: it reads as a creature at normal viewing
                    // scales. The source is represented only by a faint wash
                    // over its production radius, skipped when zoomed so far in
                    // that the wash would tint the whole viewport.
                    var washRadiusOnScreen = Tuning.FoodPatchRadius * ViewScale;
                    if (washRadiusOnScreen <= _viewportSize.Y * 0.75f)
                        DrawCircle(position, Tuning.FoodPatchRadius,
                            new Color(0.24f, 0.86f, 0.58f, 0.035f));
                }

                continue;
            }

            if (string.Equals(kind, DemoKeys.FoodKind, StringComparison.Ordinal))
            {
                var position = ReadPosition(entity);
                if (IsVisible(position, 8f, viewMin, viewMax))
                {
                    var foodType = ReadInt(entity, DemoKeys.FoodType, 0);
                    DrawFood(position, foodType);
                }

                continue;
            }

            if (string.Equals(kind, DemoKeys.CorpseKind, StringComparison.Ordinal))
            {
                var position = ReadPosition(entity);
                if (IsVisible(position, 14f, viewMin, viewMax))
                {
                    var remaining = ReadInt(entity, DemoKeys.CorpseFoodRemaining, 1);
                    var total = Math.Max(1, ReadInt(entity, DemoKeys.CorpseFoodTotal, 1));
                    var fade = Mathf.Clamp(remaining / (float)total, 0f, 1f);
                    DrawCircle(position, 5f, new Color(0.32f, 0.12f, 0.09f, 0.55f + (0.3f * fade)));
                    DrawArc(position, 6.5f + (2f * fade), 0f, Mathf.Tau, 14,
                        new Color(0.78f, 0.28f, 0.18f, 0.55f), 1.2f / ViewScale, true);
                }

                continue;
            }

            if (!string.Equals(kind, DemoKeys.CreatureKind, StringComparison.Ordinal))
                continue;

            var currentPosition = ReadPosition(entity);
            var bodyRadius = ReadFloat(entity, DemoKeys.BodyRadius, Tuning.BodyRadius);
            if (!IsVisible(currentPosition, bodyRadius + 32f, viewMin, viewMax))
                continue;
            creatureCount++;
            var currentHeading = ReadFloat(entity, DemoKeys.Heading, 0f);
            var previousPosition = new Vector2(
                ReadFloat(entity, DemoKeys.PrevX, currentPosition.X),
                ReadFloat(entity, DemoKeys.PrevY, currentPosition.Y));
            var previousHeading = ReadFloat(entity, DemoKeys.PrevHeading, currentHeading);
            var creaturePosition = previousPosition.Lerp(currentPosition, interpolation);
            var heading = LerpAngle(previousHeading, currentHeading, interpolation);
            var bodyGenome = ReadString(entity, DemoKeys.BodyGenome, string.Empty);
            if (!_appearanceCache.TryGetValue(bodyGenome, out var look))
            {
                if (_appearanceCache.Count >= CacheEviction.DefaultLimit)
                    CacheEviction.TrimOldestHalf(_appearanceCache);
                look = GenomeAppearance.DeriveStored(bodyGenome);
                _appearanceCache[bodyGenome] = look;
            }
            var body = ToColor(look.Body);
            var accent = ToColor(look.Accent);
            var kills = ReadInt(entity, DemoKeys.Kills, 0);
            var scavenged = ReadInt(entity, DemoKeys.CreatureCorpseMeals, 0);
            var growth = GrowthScaling.SizeMultiplier(kills, scavenged);
            var tint = GrowthScaling.TintStrength(kills, scavenged);
            var drawRadius = bodyRadius * growth;
            if (tint > 0f)
            {
                var veteranGold = new Color(1f, 0.82f, 0.32f, 1f);
                body = body.Lerp(veteranGold, tint);
                accent = accent.Lerp(veteranGold, tint * 0.6f);
            }

            var energy = ReadFloat(entity, DemoKeys.Energy, 0f);
            var maxEnergy = MathF.Max(1f, ReadFloat(entity, DemoKeys.MaxEnergy, 200f));
            var energyRatio = Mathf.Clamp(energy / maxEnergy, 0f, 1f);
            var organMask = (DemoOrganMaskV4)ReadInt(entity, DemoKeys.OrganMask, 0);
            if (ViewMode != EvolutionViewMode.Normal)
                (body, accent) = ApplyViewModeColor(ViewMode, organMask, energyRatio, kills, scavenged);

            var screenPosition = creaturePosition;
            var forward = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));

            var isSelected = SelectedName is not null
                && string.Equals(SelectedName, entity.Name, StringComparison.Ordinal);
            var detailed = (ViewScale * drawRadius) >= 4f;

            if (detailed && (!highDensity || isSelected))
            {
                var sprintDrive = ReadFloat(entity, DemoKeys.SprintDrive, 0f);
                if (organMask.HasFlag(DemoOrganMaskV4.Sprint) && sprintDrive > 0.2f)
                    DrawSprintWake(screenPosition, forward, drawRadius, sprintDrive);
            }

            DrawCircle(screenPosition, drawRadius, new Color(body, 0.95f));
            if (detailed && (!highDensity || isSelected))
            {
                DrawPattern(screenPosition, look, accent, heading, drawRadius);
                DrawOrgans(screenPosition, forward, drawRadius, organMask, ReadInt(entity, DemoKeys.SpikeCount, 1));
            }

            // Judgment-radius rim. A screen-constant white line keeps the body
            // legible against food, source washes, and similarly colored bodies;
            // at extreme zoom-out only this minimum-width ring is inflated by
            // sub-pixel amounts, never the filled body itself.
            var rimRadius = MathF.Max(drawRadius, 1.4f / ViewScale);
            DrawArc(screenPosition, rimRadius, 0f, Mathf.Tau, 20,
                new Color(1f, 1f, 1f, 0.66f), 1.15f / ViewScale, true);

            var spikeFlash = ReadFloat(entity, DemoKeys.SpikeFlash, -1f);
            if (spikeFlash >= 0f && pondTime - spikeFlash < 0.55f)
            {
                var pulse = Mathf.Clamp(1f - ((pondTime - spikeFlash) / 0.55f), 0f, 1f);
                var spikeColor = new Color(1f, 0.32f, 0.22f, 0.35f + (0.55f * pulse));
                var fan = ReadString(entity, DemoKeys.SpikeFan, string.Empty);
                if (fan.Length > 0)
                {
                    foreach (var part in fan.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var pair = part.Split(',', StringSplitOptions.RemoveEmptyEntries);
                        if (pair.Length != 2
                            || !float.TryParse(pair[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var endX)
                            || !float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var endY))
                            continue;
                        var end = new Vector2(endX, endY);
                        DrawLine(screenPosition, end, spikeColor, (1.2f + (1.2f * pulse)) / ViewScale);
                        DrawCircle(end, 2.5f + (2.5f * pulse), spikeColor);
                    }
                }
                else
                {
                    var end = new Vector2(
                        ReadFloat(entity, DemoKeys.SpikeEndX, currentPosition.X),
                        ReadFloat(entity, DemoKeys.SpikeEndY, currentPosition.Y));
                    DrawLine(screenPosition, end, spikeColor, (1.5f + (1.5f * pulse)) / ViewScale);
                    DrawCircle(end, 3f + (3f * pulse), spikeColor);
                }
            }
            if (!highDensity || isSelected)
            {
                DrawLine(screenPosition, screenPosition + (forward * (drawRadius * 2.2f)),
                    new Color(0.95f, 0.98f, 1f, 0.78f), 1.6f / ViewScale);
                DrawArc(screenPosition, drawRadius + 4f, -Mathf.Pi / 2f,
                    -Mathf.Pi / 2f + (Mathf.Tau * energyRatio), 24, accent, 2f, true);
            }

            if (isSelected)
            {
                DrawSelectedOverlay(screenPosition, heading, drawRadius,
                    ReadFloat(entity, DemoKeys.SenseRange, 0f),
                    organMask.HasFlag(DemoOrganMaskV4.Spike) ? ReadFloat(entity, DemoKeys.SpikeRadius, 0f) : 0f);
            }
        }

        _lastCreatureCount = creatureCount;
    }

    private void EnsureTerrainTexture(int seed)
    {
        if (_terrainSeed == seed && _terrainTexture is not null)
            return;

        _terrainSeed = seed;
        const int size = 64;
        var simplex = new FastNoiseLite
        {
            Seed = seed,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.045f,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 3,
        };
        var worley = new FastNoiseLite
        {
            Seed = unchecked(seed * 397),
            NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular,
            Frequency = 0.063f,
        };
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var half = (size - 1) * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var nx = (x - half) / half;
                var ny = (y - half) / half;
                var dist = MathF.Sqrt((nx * nx) + (ny * ny));
                if (dist > 0.99f)
                {
                    image.SetPixel(x, y, new Color(0f, 0f, 0f, 0f));
                    continue;
                }

                var sVal = (simplex.GetNoise2D(x, y) + 1f) * 0.5f;
                var wVal = (worley.GetNoise2D(x, y) + 1f) * 0.5f;
                var sample = Mathf.Clamp((sVal * 0.7f) + (wVal * 0.3f), 0f, 1f);
                var edgeFade = Mathf.Clamp((1f - dist) * 4.5f, 0f, 1f);
                var deep = new Color(0.02f, 0.06f, 0.095f, 0.38f * edgeFade);
                var shelf = new Color(0.08f, 0.22f, 0.25f, 0.34f * edgeFade);
                var ridge = new Color(0.14f, 0.34f, 0.32f, 0.28f * edgeFade);
                var tint = sample < 0.55f
                    ? deep.Lerp(shelf, sample / 0.55f)
                    : shelf.Lerp(ridge, (sample - 0.55f) / 0.45f);
                image.SetPixel(x, y, tint);
            }
        }

        _terrainTexture = ImageTexture.CreateFromImage(image);
    }

    private static Color ToColor(AppearanceColor color) => new(color.R, color.G, color.B);

    private void DrawFood(Vector2 position, int foodType)
    {
        if (foodType == 1)
        {
            // Tough food: faceted diamond shell.
            const float r = 4.6f;
            DrawColoredPolygon(
                [
                    position + new Vector2(0f, -r),
                    position + new Vector2(r, 0f),
                    position + new Vector2(0f, r),
                    position + new Vector2(-r, 0f),
                ],
                new Color(0.76f, 0.48f, 0.22f, 0.98f));
            return;
        }

        if (foodType == 2)
        {
            // Toxic food: bio-green warning triangle.
            const float r = 4.8f;
            DrawColoredPolygon(
                [
                    position + new Vector2(0f, -r),
                    position + new Vector2(r * 0.9f, r * 0.78f),
                    position + new Vector2(-r * 0.9f, r * 0.78f),
                ],
                new Color(0.46f, 0.94f, 0.36f, 0.98f));
            return;
        }

        DrawCircle(position, 3.5f, new Color(0.98f, 0.78f, 0.3f, 0.95f));
    }

    private void DrawSprintWake(Vector2 center, Vector2 forward, float radius, float sprintDrive)
    {
        var right = new Vector2(-forward.Y, forward.X);
        var tail = center - (forward * (radius * (1.5f + (sprintDrive * 1.1f))));
        var leftTip = center - (forward * (radius * 0.4f)) + (right * (radius * 0.75f));
        var rightTip = center - (forward * (radius * 0.4f)) - (right * (radius * 0.75f));
        var wakeColor = new Color(0.42f, 0.94f, 1f, 0.25f + (0.35f * Mathf.Clamp(sprintDrive, 0f, 1f)));
        DrawLine(leftTip, tail, wakeColor, 1.5f / ViewScale, true);
        DrawLine(rightTip, tail, wakeColor, 1.5f / ViewScale, true);
    }

    private void DrawOrgans(
        Vector2 center,
        Vector2 forward,
        float radius,
        DemoOrganMaskV4 mask,
        int spikeCount)
    {
        var right = new Vector2(-forward.Y, forward.X);

        if (mask.HasFlag(DemoOrganMaskV4.Armor))
        {
            var plateColor = new Color(0.74f, 0.86f, 0.96f, 0.88f);
            var plateRadius = radius * 1.16f;
            var heading = MathF.Atan2(forward.Y, forward.X);
            for (var i = 0; i < 6; i++)
            {
                var start = heading + (i * Mathf.Tau / 6f) + 0.09f;
                DrawArc(center, plateRadius, start, start + (Mathf.Tau / 6f) - 0.18f, 4,
                    plateColor, 2.2f / ViewScale, true);
            }
        }

        if (mask.HasFlag(DemoOrganMaskV4.Spike))
        {
            var spearColor = new Color(1f, 0.36f, 0.28f, 0.96f);
            var prongs = mask.HasFlag(DemoOrganMaskV4.SpikeBattery) ? Math.Clamp(spikeCount, 2, 3) : 1;
            for (var p = 0; p < prongs; p++)
            {
                var offset = prongs == 1 ? 0f : ((p / (float)(prongs - 1)) - 0.5f) * 0.7f;
                var dir = (forward + (right * offset)).Normalized();
                var side = new Vector2(-dir.Y, dir.X);
                var baseCenter = center + (dir * (radius * 0.88f));
                var tip = center + (dir * (radius * 1.72f));
                DrawColoredPolygon(
                    [
                        tip,
                        baseCenter + (side * (radius * 0.22f)),
                        baseCenter - (side * (radius * 0.22f)),
                    ],
                    spearColor);
            }
        }

        if (mask.HasFlag(DemoOrganMaskV4.HardDigest))
        {
            var r = radius * 0.3f;
            DrawColoredPolygon(
                [
                    center + (forward * r),
                    center + (right * r),
                    center - (forward * r),
                    center - (right * r),
                ],
                new Color(0.95f, 0.68f, 0.3f, 0.92f));
        }
        else if (mask.HasFlag(DemoOrganMaskV4.ToxinResistance))
        {
            DrawArc(center, radius * 0.32f, 0f, Mathf.Tau, 12,
                new Color(0.42f, 0.98f, 0.45f, 0.92f), 1.6f / ViewScale, true);
        }

        if (mask.HasFlag(DemoOrganMaskV4.Vision) || mask.HasFlag(DemoOrganMaskV4.FoodTypeVision))
        {
            var eyeColor = mask.HasFlag(DemoOrganMaskV4.FoodTypeVision)
                ? new Color(0.55f, 0.98f, 1f, 0.98f)
                : new Color(0.95f, 0.98f, 1f, 0.92f);
            var eyeRadius = radius * (mask.HasFlag(DemoOrganMaskV4.FoodTypeVision) ? 0.19f : 0.14f);
            var leftEye = center + (forward * (radius * 0.58f)) + (right * (radius * 0.34f));
            var rightEye = center + (forward * (radius * 0.58f)) - (right * (radius * 0.34f));
            DrawCircle(leftEye, eyeRadius, eyeColor);
            DrawCircle(rightEye, eyeRadius, eyeColor);
        }
    }

    private void DrawSelectedOverlay(
        Vector2 center,
        float heading,
        float drawRadius,
        float senseRange,
        float spikeRange)
    {
        DrawArc(center, drawRadius + 9f, 0f, Mathf.Tau, 32,
            new Color(1f, 1f, 1f, 0.95f), 2.5f / ViewScale, true);
        if (senseRange > 1f)
        {
            DrawArc(center, senseRange, 0f, Mathf.Tau, 48,
                new Color(0.36f, 0.9f, 0.76f, 0.32f), 1.4f / ViewScale, true);
        }

        if (spikeRange > 1f)
        {
            var halfAngle = Tuning.SpikeAimHalfAngleRadians;
            var left = new Vector2(Mathf.Cos(heading - halfAngle), Mathf.Sin(heading - halfAngle));
            var right = new Vector2(Mathf.Cos(heading + halfAngle), Mathf.Sin(heading + halfAngle));
            var coneColor = new Color(1f, 0.36f, 0.28f, 0.42f);
            DrawLine(center, center + (left * spikeRange), coneColor, 1.4f / ViewScale, true);
            DrawLine(center, center + (right * spikeRange), coneColor, 1.4f / ViewScale, true);
            DrawArc(center, spikeRange, heading - halfAngle, heading + halfAngle, 20,
                coneColor, 1.4f / ViewScale, true);
        }
    }

    private static (Color Body, Color Accent) ApplyViewModeColor(
        EvolutionViewMode mode,
        DemoOrganMaskV4 mask,
        float energyRatio,
        int kills,
        int scavenged)
    {
        return mode switch
        {
            EvolutionViewMode.Diet => mask.HasFlag(DemoOrganMaskV4.HardDigest)
                ? (new Color(0.84f, 0.52f, 0.22f), new Color(1f, 0.82f, 0.46f))
                : mask.HasFlag(DemoOrganMaskV4.ToxinResistance)
                    ? (new Color(0.32f, 0.88f, 0.42f), new Color(0.76f, 1f, 0.56f))
                    : scavenged > 0 || mask.HasFlag(DemoOrganMaskV4.CarrionSense)
                        ? (new Color(0.82f, 0.32f, 0.24f), new Color(1f, 0.66f, 0.48f))
                        : (new Color(0.95f, 0.78f, 0.32f), new Color(1f, 0.94f, 0.65f)),

            EvolutionViewMode.Combat => mask.HasFlag(DemoOrganMaskV4.Spike) && mask.HasFlag(DemoOrganMaskV4.Armor)
                ? (new Color(0.88f, 0.32f, 0.76f), new Color(1f, 0.78f, 0.42f))
                : mask.HasFlag(DemoOrganMaskV4.Spike) || kills > 0
                    ? (new Color(0.96f, 0.28f, 0.24f), new Color(1f, 0.68f, 0.42f))
                    : mask.HasFlag(DemoOrganMaskV4.Armor)
                        ? (new Color(0.36f, 0.66f, 0.96f), new Color(0.8f, 0.92f, 1f))
                        : (new Color(0.24f, 0.48f, 0.54f), new Color(0.56f, 0.78f, 0.82f)),

            EvolutionViewMode.Energy => (
                new Color(0.95f, 0.22f, 0.2f).Lerp(new Color(0.32f, 0.96f, 0.86f), energyRatio),
                Colors.White),

            _ => (Colors.White, Colors.White),
        };
    }

    private void DrawPattern(
        Vector2 center,
        CreatureAppearance look,
        Color accent,
        float heading,
        float radius)
    {
        var angle = look.PatternAngle + heading;
        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        var perpendicular = new Vector2(-direction.Y, direction.X);
        var color = new Color(accent, 0.82f);

        switch (look.Pattern)
        {
            case CreaturePattern.Ring:
                DrawArc(center, radius * 0.52f, 0f, Mathf.Tau, 18, color, 1.3f, true);
                break;
            case CreaturePattern.DoubleRing:
                DrawArc(center, radius * 0.34f, 0f, Mathf.Tau, 16, color, 1.1f, true);
                DrawArc(center, radius * 0.64f, 0f, Mathf.Tau, 20, color, 1.1f, true);
                break;
            case CreaturePattern.Stripes:
                for (var i = -2; i <= 2; i++)
                {
                    var offset = i * radius * 0.3f;
                    var half = MathF.Sqrt(MathF.Max(0f, (radius * radius) - (offset * offset)));
                    var start = center + (perpendicular * offset) - (direction * half);
                    var end = center + (perpendicular * offset) + (direction * half);
                    DrawLine(start, end, color, 1.2f);
                }

                break;
            case CreaturePattern.Spots:
                for (var i = 0; i < look.PatternFrequency; i++)
                {
                    var spotAngle = angle + (i * Mathf.Tau / look.PatternFrequency);
                    var spot = center + (new Vector2(Mathf.Cos(spotAngle), Mathf.Sin(spotAngle)) * radius * 0.44f);
                    DrawCircle(spot, radius * 0.13f, color);
                }

                break;
            case CreaturePattern.Rays:
                for (var i = 0; i < look.PatternFrequency; i++)
                {
                    var rayAngle = angle + (i * Mathf.Tau / look.PatternFrequency);
                    var ray = new Vector2(Mathf.Cos(rayAngle), Mathf.Sin(rayAngle));
                    DrawLine(center + (ray * radius * 0.18f), center + (ray * radius * 0.78f), color, 1.1f);
                }

                break;
            case CreaturePattern.Spiral:
                var points = new Vector2[16];
                for (var i = 0; i < points.Length; i++)
                {
                    var t = i / (float)(points.Length - 1);
                    var spiralAngle = angle + (t * Mathf.Tau * 1.6f);
                    points[i] = center + (new Vector2(Mathf.Cos(spiralAngle), Mathf.Sin(spiralAngle))
                        * radius * (0.16f + (t * 0.54f)));
                }

                DrawPolyline(points, color, 1.1f, true);
                break;
            case CreaturePattern.Chevron:
                var tip = center + (direction * radius * 0.55f);
                DrawPolyline(
                    [
                        tip,
                        center - (perpendicular * radius * 0.38f) - (direction * radius * 0.22f),
                        tip - (direction * radius * 0.16f),
                        center + (perpendicular * radius * 0.38f) - (direction * radius * 0.22f),
                        tip,
                    ],
                    color,
                    1.2f,
                    true);
                break;
            case CreaturePattern.Segments:
                for (var i = 0; i < 4; i++)
                {
                    var startAngle = angle + (i * Mathf.Tau / 4f);
                    DrawArc(center, radius * 0.68f, startAngle, startAngle + 0.72f, 8, color, 1.8f, true);
                }

                break;
            case CreaturePattern.Cross:
                DrawLine(center - (direction * radius * 0.58f), center + (direction * radius * 0.58f), color, 1.2f);
                DrawLine(center - (perpendicular * radius * 0.58f), center + (perpendicular * radius * 0.58f), color, 1.2f);
                break;
            case CreaturePattern.Halo:
                DrawArc(center, radius * 0.82f, 0f, Mathf.Tau, 20, color, 1.5f, true);
                break;
            case CreaturePattern.TriDots:
                for (var i = 0; i < 3; i++)
                {
                    var dotAngle = angle + (i * Mathf.Tau / 3f);
                    var dot = center + (new Vector2(Mathf.Cos(dotAngle), Mathf.Sin(dotAngle)) * radius * 0.42f);
                    DrawCircle(dot, radius * 0.15f, color);
                }

                break;
            case CreaturePattern.Plain:
            default:
                DrawCircle(center, radius * 0.24f, new Color(accent, 0.45f));
                break;
        }
    }

    private static Vector2 ReadPosition(ISndEntity entity) => new(
        ReadFloat(entity, DemoKeys.X, 0f),
        ReadFloat(entity, DemoKeys.Y, 0f));

    private static float LerpAngle(float from, float to, float weight)
    {
        var delta = Mathf.Wrap(to - from, -Mathf.Pi, Mathf.Pi);
        return from + (delta * weight);
    }

    private static string ReadString(ISndEntity entity, string key, string fallback)
    {
        var (found, value) = entity.TryGetData<string>(key);
        return found && value is not null ? value : fallback;
    }

    private static int ReadInt(ISndEntity entity, string key, int fallback)
    {
        var (found, value) = entity.TryGetData<int>(key);
        return found ? value : fallback;
    }

    private static float ReadFloat(ISndEntity entity, string key, float fallback)
    {
        var (found, value) = entity.TryGetData<float>(key);
        return found ? value : fallback;
    }

    private static bool ReadBool(ISndEntity entity, string key, bool fallback)
    {
        var (found, value) = entity.TryGetData<bool>(key);
        return found ? value : fallback;
    }
}
