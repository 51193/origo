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
///     visual transforms, faceted gem meshes, and special ornaments always reflect
///     the latest logical phase and timer.
/// </summary>
[StrategyIndex(Match3Keys.TileVisualSyncStrategy, After = [Match3Keys.BoardControllerStrategy])]
public sealed class TileVisualSyncStrategy : LifecycleStrategyBase
{
    private const string _visualPosKey = "tile.visual_pos";
    private const string _appliedColorMeta = "origo_color";
    private const string _appliedSpecialMeta = "origo_special";
    private const string _animPhaseMeta = "origo_anim_phase";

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
        var locked = entity.TryGetData<bool>(Match3Keys.TileLocked).value;

        var animPhase = root.HasMeta(_animPhaseMeta)
            ? (float)root.GetMeta(_animPhaseMeta)
            : (gx * 0.55f + gy * 0.85f);
        animPhase += (float)delta;
        root.SetMeta(_animPhaseMeta, animPhase);

        // Bind entity name onto PickArea metadata so 3D raycasts resolve directly to the entity.
        var pickArea = root.GetNodeOrNull<Area3D>("PickArea");
        if (pickArea is not null && !pickArea.HasMeta("entity_name"))
            pickArea.SetMeta("entity_name", entity.Name);

        var (fromWx, fromWy) = Match3Keys.GridToWorldXY(fx, fy, width, height, cellSize);
        var (toWx, toWy) = Match3Keys.GridToWorldXY(gx, gy, width, height, cellSize);

        var t = 1f;
        var rawT = 1f;
        if (!snap && duration > 0.0001f &&
            (phase == Match3Keys.PhaseSwapping || phase == Match3Keys.PhaseReverting || phase == Match3Keys.PhaseFalling))
        {
            rawT = Mathf.Clamp(timer / duration, 0f, 1f);
            // Smooth ease-out cubic for tactile 3D motion, with subtle overshoot settle on falling.
            t = phase == Match3Keys.PhaseFalling
                ? EaseOutBack(rawT, 0.7f)
                : 1f - Mathf.Pow(1f - rawT, 3f);
        }

        var posX = Mathf.Lerp(fromWx, toWx, t);
        var posY = Mathf.Lerp(fromWy, toWy, t);
        var posZ = selected ? 0.40f + 0.04f * Mathf.Sin(animPhase * 6f) : 0f;
        if (phase == Match3Keys.PhaseSwapping && (fx != gx || fy != gy))
            posZ += 0.22f * Mathf.Sin(rawT * Mathf.Pi);

        var visualPos = new Vector3(posX, posY, posZ);
        root.Position = visualPos;
        entity.SetData(_visualPosKey, visualPos);

        // Scale animation: flash pop then shrink while clearing, breathing pulse on bomb/selected.
        var scale = Vector3.One;
        if (clearing && duration > 0.0001f)
        {
            var ct = Mathf.Clamp(timer / duration, 0f, 1f);
            var s = ct < 0.22f
                ? Mathf.Lerp(1f, 1.24f, ct / 0.22f)
                : Mathf.Max(0.04f, Mathf.Lerp(1.24f, 0.04f, (ct - 0.22f) / 0.78f));
            scale = new Vector3(s, s, s);
        }
        else if (selected)
        {
            var s = 1.15f + 0.04f * Mathf.Sin(animPhase * 7.5f);
            scale = new Vector3(s, s, s);
        }
        else if (phase == Match3Keys.PhaseShuffling && duration > 0.0001f)
        {
            var st = Mathf.Clamp(timer / duration, 0f, 1f);
            var s = 1f - 0.28f * Mathf.Sin(st * Mathf.Pi);
            scale = new Vector3(s, s, s);
        }
        else if (special == SpecialKind.Bomb3x3)
        {
            var s = 1.0f + 0.055f * Mathf.Sin(animPhase * 5.2f);
            scale = new Vector3(s, s, s);
        }
        else if (phase == Match3Keys.PhaseFalling && fy != gy && rawT < 1f)
        {
            // Subtle vertical stretch while dropping.
            var stretch = 0.08f * Mathf.Sin(rawT * Mathf.Pi);
            scale = new Vector3(1f - stretch * 0.5f, 1f + stretch, 1f);
        }

        root.Scale = scale;

        var gemMesh = root.GetNodeOrNull<MeshInstance3D>("GemMesh");
        var badgePrimary = root.GetNodeOrNull<MeshInstance3D>("SpecialBadge");
        var badgeSecondary = root.GetNodeOrNull<MeshInstance3D>("SpecialBadgeSecondary");
        var selectionRing = root.GetNodeOrNull<MeshInstance3D>("SelectionRing");
        var curseCage = root.GetNodeOrNull<MeshInstance3D>("CurseCage");

        if (curseCage is not null)
        {
            if (curseCage.Mesh is null)
            {
                curseCage.Mesh = GemMeshLibrary.GetCurseCageMesh();
                curseCage.MaterialOverride = GemMeshLibrary.CreateOrnamentMaterial(new Color(0.74f, 0.22f, 0.96f), 0.95f);
            }

            curseCage.Visible = locked && !clearing;
            if (curseCage.Visible && curseCage.MaterialOverride is StandardMaterial3D cageMat)
                cageMat.EmissionEnergyMultiplier = 0.72f + 0.35f * Mathf.Sin(animPhase * 6.5f);
        }

        // Rebuild procedural 3D mesh/material only when color or special changes.
        var appliedColor = root.HasMeta(_appliedColorMeta) ? (int)root.GetMeta(_appliedColorMeta) : int.MinValue;
        var appliedSpecial = root.HasMeta(_appliedSpecialMeta) ? (int)root.GetMeta(_appliedSpecialMeta) : int.MinValue;
        if (appliedColor != color || appliedSpecial != (int)special)
        {
            ApplyVisualAppearance(gemMesh, badgePrimary, badgeSecondary, selectionRing, color, special);
            root.SetMeta(_appliedColorMeta, color);
            root.SetMeta(_appliedSpecialMeta, (int)special);
        }

        AnimateGemAndOrnaments(gemMesh, badgePrimary, badgeSecondary, selectionRing, special, selected, clearing, animPhase, (float)delta);
    }

    private static void ApplyVisualAppearance(
        MeshInstance3D? gemMesh,
        MeshInstance3D? badgePrimary,
        MeshInstance3D? badgeSecondary,
        MeshInstance3D? selectionRing,
        int color,
        SpecialKind special)
    {
        if (gemMesh is null)
            return;

        gemMesh.Mesh = special == SpecialKind.ColorBomb
            ? GemMeshLibrary.GetColorBombCoreMesh()
            : GemMeshLibrary.GetGemMesh(color);
        gemMesh.MaterialOverride = GemMeshLibrary.CreateGemMaterial(color, special);

        if (selectionRing is not null)
        {
            selectionRing.Mesh = GemMeshLibrary.GetSelectionRingMesh();
            selectionRing.RotationDegrees = new Vector3(90f, 0f, 0f);
            selectionRing.Position = new Vector3(0f, 0f, -0.06f);
            selectionRing.MaterialOverride = GemMeshLibrary.CreateOrnamentMaterial(new Color(0.9f, 0.95f, 1f), 1.05f);
        }

        var (primaryMesh, secondaryMesh) = GemMeshLibrary.GetSpecialOrnamentMeshes(special);
        if (badgePrimary is not null)
        {
            badgePrimary.Visible = primaryMesh is not null;
            badgePrimary.Mesh = primaryMesh;
            badgePrimary.RotationDegrees = special switch
            {
                SpecialKind.Bomb3x3 => new Vector3(90f, 0f, 0f),
                SpecialKind.ColorBomb => new Vector3(55f, 35f, 0f),
                _ => Vector3.Zero
            };
            badgePrimary.MaterialOverride = special switch
            {
                SpecialKind.LineH or SpecialKind.LineV => GemMeshLibrary.CreateOrnamentMaterial(new Color(0.98f, 0.94f, 0.74f), 0.95f),
                SpecialKind.Bomb3x3 => GemMeshLibrary.CreateOrnamentMaterial(new Color(0.96f, 0.58f, 0.16f), 0.95f),
                SpecialKind.ColorBomb => GemMeshLibrary.CreateOrnamentMaterial(new Color(0.35f, 0.88f, 0.95f), 1.05f),
                _ => null
            };
        }

        if (badgeSecondary is not null)
        {
            badgeSecondary.Visible = secondaryMesh is not null;
            badgeSecondary.Mesh = secondaryMesh;
            badgeSecondary.RotationDegrees = special switch
            {
                SpecialKind.ColorBomb => new Vector3(-55f, 20f, 45f),
                _ => Vector3.Zero
            };
            badgeSecondary.MaterialOverride = special switch
            {
                SpecialKind.LineH or SpecialKind.LineV => GemMeshLibrary.CreateOrnamentMaterial(new Color(0.82f, 0.88f, 0.96f), 0.65f),
                SpecialKind.Bomb3x3 => GemMeshLibrary.CreateOrnamentMaterial(new Color(0.95f, 0.30f, 0.14f), 1.1f),
                SpecialKind.ColorBomb => GemMeshLibrary.CreateOrnamentMaterial(new Color(0.92f, 0.42f, 0.86f), 1.05f),
                _ => null
            };
        }
    }

    private static void AnimateGemAndOrnaments(
        MeshInstance3D? gemMesh,
        MeshInstance3D? badgePrimary,
        MeshInstance3D? badgeSecondary,
        MeshInstance3D? selectionRing,
        SpecialKind special,
        bool selected,
        bool clearing,
        float animPhase,
        float dt)
    {
        if (selectionRing is not null)
        {
            selectionRing.Visible = selected && !clearing;
            if (selectionRing.Visible)
                selectionRing.RotateZ(dt * 2.2f);
        }

        if (gemMesh is not null)
        {
            if (clearing)
            {
                gemMesh.RotateZ(dt * 9.5f);
                gemMesh.RotateY(dt * 6.0f);
                if (gemMesh.MaterialOverride is StandardMaterial3D mat)
                    mat.EmissionEnergyMultiplier = 1.45f;
            }
            else if (special == SpecialKind.ColorBomb)
            {
                gemMesh.RotateY(dt * 2.4f);
                gemMesh.RotateX(dt * 1.4f);
                if (gemMesh.MaterialOverride is StandardMaterial3D mat)
                {
                    var hue = (animPhase * 0.35f) % 1f;
                    var rainbow = Color.FromHsv(hue, 0.80f, 0.92f);
                    mat.Emission = rainbow;
                    mat.EmissionEnergyMultiplier = 0.95f + 0.22f * Mathf.Sin(animPhase * 6f);
                }
            }
            else if (selected)
            {
                gemMesh.RotateY(dt * 2.1f);
            }
            else if (special != SpecialKind.None)
            {
                gemMesh.Rotation = new Vector3(
                    0.14f * Mathf.Sin(animPhase * 2.3f),
                    0.22f * Mathf.Cos(animPhase * 1.9f),
                    0f);
            }
            else
            {
                // Subtle crystalline breathing tilt so faceted faces catch the key/rim light.
                var targetRot = new Vector3(
                    0.07f * Mathf.Sin(animPhase * 1.35f),
                    0.09f * Mathf.Cos(animPhase * 1.1f),
                    0f);
                gemMesh.Rotation = gemMesh.Rotation.Lerp(targetRot, Mathf.Min(1f, dt * 8f));
            }
        }

        if (badgePrimary is not null && badgePrimary.Visible)
        {
            if (special == SpecialKind.ColorBomb)
            {
                badgePrimary.RotateY(dt * 3.1f);
                badgePrimary.RotateX(dt * 1.6f);
            }
            else if (special == SpecialKind.Bomb3x3)
            {
                badgePrimary.RotateZ(dt * 1.8f);
            }
            else if (special is SpecialKind.LineH or SpecialKind.LineV &&
                     badgePrimary.MaterialOverride is StandardMaterial3D arrowMat)
            {
                arrowMat.EmissionEnergyMultiplier = 0.85f + 0.30f * Mathf.Sin(animPhase * 7.0f);
            }
        }

        if (badgeSecondary is not null && badgeSecondary.Visible)
        {
            if (special == SpecialKind.ColorBomb)
            {
                badgeSecondary.RotateY(-dt * 2.6f);
                badgeSecondary.RotateZ(dt * 2.1f);
            }
            else if (special == SpecialKind.Bomb3x3)
            {
                badgeSecondary.RotateZ(-dt * 2.2f);
            }
        }
    }

    private static float EaseOutBack(float t, float overshoot)
    {
        var inv = t - 1f;
        return 1f + (overshoot + 1f) * inv * inv * inv + overshoot * inv * inv;
    }
}
