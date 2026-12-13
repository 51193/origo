using System;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     3D presentation strategy for each Match-3 tile entity. Runs after
///     <see cref="Match3Keys.BoardControllerStrategy" /> in the same frame so
///     visual transforms always reflect the latest logical phase and timer.
/// </summary>
[StrategyIndex(Match3Keys.TileVisualSyncStrategy, After = [Match3Keys.BoardControllerStrategy])]
public sealed class TileVisualSyncStrategy : LifecycleStrategyBase
{
    private const string _visualPosKey = "tile.visual_pos";
    private const string _appliedColorMeta = "origo_color";
    private const string _appliedSpecialMeta = "origo_special";

    private static readonly Color[] _palette =
    [
        new(0.95f, 0.25f, 0.30f), // 0: Ruby Red
        new(0.20f, 0.62f, 0.98f), // 1: Sapphire Blue
        new(0.22f, 0.85f, 0.45f), // 2: Emerald Green
        new(0.98f, 0.78f, 0.18f), // 3: Topaz Gold
        new(0.76f, 0.32f, 0.95f)  // 4: Amethyst Purple
    ];

    /// <inheritdoc />
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SyncNode(entity, delta: 0.0, snap: true);
    }

    /// <inheritdoc />
    public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SyncNode(entity, delta: 0.0, snap: false);
    }

    /// <inheritdoc />
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SyncNode(entity, delta, snap: false);
    }

    private static void SyncNode(ISndEntity entity, double delta, bool snap)
    {
        var root = entity.GetNodeFromSnd<Node3D>("main");
        if (root is null || !GodotObject.IsInstanceValid(root))
            return;

        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
            return;

        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);
        var phase = board.GetData<string>(Match3Keys.BoardPhase);
        var timer = board.GetData<float>(Match3Keys.BoardPhaseTimer);
        var duration = board.GetData<float>(Match3Keys.BoardPhaseDuration);

        var gx = entity.GetData<int>(Match3Keys.TileGridX);
        var gy = entity.GetData<int>(Match3Keys.TileGridY);
        var fx = entity.GetData<int>(Match3Keys.TileFromX);
        var fy = entity.GetData<int>(Match3Keys.TileFromY);
        var color = entity.GetData<int>(Match3Keys.TileColor);
        var special = (SpecialKind)entity.GetData<int>(Match3Keys.TileSpecial);
        var selected = entity.TryGetData<bool>(Match3Keys.TileSelected).value;
        var clearing = entity.TryGetData<bool>(Match3Keys.TileClearing).value;

        // Bind entity name onto PickArea metadata so 3D raycasts resolve directly to the entity.
        var pickArea = root.GetNodeOrNull<Area3D>("PickArea");
        if (pickArea is not null && !pickArea.HasMeta("entity_name"))
            pickArea.SetMeta("entity_name", entity.Name);

        var (fromWx, fromWy) = Match3Keys.GridToWorldXY(fx, fy, width, height, cellSize);
        var (toWx, toWy) = Match3Keys.GridToWorldXY(gx, gy, width, height, cellSize);

        var t = 1f;
        if (!snap && duration > 0.0001f &&
            (phase == Match3Keys.PhaseSwapping || phase == Match3Keys.PhaseReverting || phase == Match3Keys.PhaseFalling))
        {
            t = Mathf.Clamp(timer / duration, 0f, 1f);
            // Smooth ease-out cubic for tactile 3D motion
            t = 1f - Mathf.Pow(1f - t, 3f);
        }

        var posX = Mathf.Lerp(fromWx, toWx, t);
        var posY = Mathf.Lerp(fromWy, toWy, t);
        var posZ = selected ? 0.35f : 0f;
        var visualPos = new Vector3(posX, posY, posZ);

        root.Position = visualPos;
        entity.SetData(_visualPosKey, visualPos);

        // Scale animation: shrink smoothly while clearing, slight pop when selected.
        var scale = 1f;
        if (clearing && duration > 0.0001f)
        {
            var ct = Mathf.Clamp(timer / duration, 0f, 1f);
            scale = Mathf.Max(0.05f, 1f - ct * 0.92f);
        }
        else if (selected)
        {
            scale = 1.14f;
        }
        else if (phase == Match3Keys.PhaseShuffling && duration > 0.0001f)
        {
            var st = Mathf.Clamp(timer / duration, 0f, 1f);
            scale = 1f - 0.25f * Mathf.Sin(st * Mathf.Pi);
        }

        root.Scale = new Vector3(scale, scale, scale);

        var gemMesh = root.GetNodeOrNull<MeshInstance3D>("GemMesh");
        var badgeMesh = root.GetNodeOrNull<MeshInstance3D>("SpecialBadge");

        // Rebuild procedural 3D mesh/material only when color or special changes.
        var appliedColor = root.HasMeta(_appliedColorMeta) ? (int)root.GetMeta(_appliedColorMeta) : int.MinValue;
        var appliedSpecial = root.HasMeta(_appliedSpecialMeta) ? (int)root.GetMeta(_appliedSpecialMeta) : int.MinValue;
        if (appliedColor != color || appliedSpecial != (int)special)
        {
            ApplyVisualAppearance(gemMesh, badgeMesh, color, special);
            root.SetMeta(_appliedColorMeta, color);
            root.SetMeta(_appliedSpecialMeta, (int)special);
        }

        // Gentle 3D rotation for selected tiles and special tiles.
        if (gemMesh is not null)
        {
            if (special == SpecialKind.ColorBomb)
            {
                gemMesh.RotateY((float)delta * 2.4f);
                gemMesh.RotateX((float)delta * 1.3f);
            }
            else if (selected || special != SpecialKind.None)
            {
                gemMesh.RotateY((float)delta * 1.8f);
            }
            else
            {
                gemMesh.Rotation = gemMesh.Rotation.Lerp(Vector3.Zero, Mathf.Min(1f, (float)delta * 10f));
            }
        }
    }

    private static void ApplyVisualAppearance(
        MeshInstance3D? gemMesh,
        MeshInstance3D? badgeMesh,
        int color,
        SpecialKind special)
    {
        if (gemMesh is null)
            return;

        if (special == SpecialKind.ColorBomb)
        {
            gemMesh.Mesh = new SphereMesh { Radius = 0.42f, Height = 0.84f, RadialSegments = 12, Rings = 6 };
            gemMesh.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.95f, 0.95f, 1f),
                EmissionEnabled = true,
                Emission = new Color(0.95f, 0.55f, 1f),
                EmissionEnergyMultiplier = 1.6f,
                Metallic = 0.7f,
                Roughness = 0.15f
            };
        }
        else
        {
            var baseColor = color >= 0 && color < _palette.Length ? _palette[color] : Colors.White;
            gemMesh.Mesh = CreateShapeMesh(color);
            gemMesh.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = baseColor,
                Metallic = 0.18f,
                Roughness = 0.25f,
                EmissionEnabled = special != SpecialKind.None,
                Emission = baseColor,
                EmissionEnergyMultiplier = special != SpecialKind.None ? 0.55f : 0f
            };
        }

        if (badgeMesh is null)
            return;

        switch (special)
        {
            case SpecialKind.LineH:
                badgeMesh.Visible = true;
                badgeMesh.Mesh = new BoxMesh { Size = new Vector3(0.96f, 0.16f, 0.96f) };
                badgeMesh.MaterialOverride = CreateBadgeMaterial(new Color(1f, 0.98f, 0.85f));
                break;
            case SpecialKind.LineV:
                badgeMesh.Visible = true;
                badgeMesh.Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.96f, 0.96f) };
                badgeMesh.MaterialOverride = CreateBadgeMaterial(new Color(1f, 0.98f, 0.85f));
                break;
            case SpecialKind.Bomb3x3:
                badgeMesh.Visible = true;
                badgeMesh.Mesh = new TorusMesh { InnerRadius = 0.36f, OuterRadius = 0.50f };
                badgeMesh.RotationDegrees = new Vector3(90f, 0f, 0f);
                badgeMesh.MaterialOverride = CreateBadgeMaterial(new Color(1f, 0.72f, 0.15f));
                break;
            case SpecialKind.ColorBomb:
                badgeMesh.Visible = true;
                badgeMesh.Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.52f };
                badgeMesh.RotationDegrees = new Vector3(45f, 45f, 0f);
                badgeMesh.MaterialOverride = CreateBadgeMaterial(new Color(0.4f, 0.95f, 1f));
                break;
            default:
                badgeMesh.Visible = false;
                break;
        }
    }

    private static Mesh CreateShapeMesh(int color) => (color % 5) switch
    {
        0 => new BoxMesh { Size = new Vector3(0.76f, 0.76f, 0.56f) },
        1 => new SphereMesh { Radius = 0.42f, Height = 0.84f, RadialSegments = 16, Rings = 8 },
        2 => new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.38f, Height = 0.72f, RadialSegments = 6 },
        3 => new PrismMesh { Size = new Vector3(0.80f, 0.80f, 0.56f) },
        _ => new CapsuleMesh { Radius = 0.32f, Height = 0.84f, RadialSegments = 12 }
    };

    private static StandardMaterial3D CreateBadgeMaterial(Color color) => new()
    {
        AlbedoColor = color,
        EmissionEnabled = true,
        Emission = color,
        EmissionEnergyMultiplier = 1.4f,
        Metallic = 0.5f,
        Roughness = 0.2f
    };
}
