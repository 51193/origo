using System;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     HD-2D Style B Ornate Relic Medallion presentation strategy for each Match-3
///     tile entity. Runs after <see cref="Match3Keys.BoardControllerStrategy" /> in
///     the same frame so transforms, layered special frames, and cursed chain overlays
///     always reflect the latest logical phase and timer.
/// </summary>
[StrategyIndex(Match3Keys.TileVisualSyncStrategy, Phase = 100)]
public sealed class TileVisualSyncStrategy : LifecycleStrategyBase
{
    private const string _visualPosKey = "tile.visual_pos";
    private const string _appliedColorMeta = "origo_color";
    private const string _appliedSpecialMeta = "origo_special";
    private const string _appliedCellSizeMeta = "origo_cell_size";
    private const string _appliedVfxPresetMeta = "origo_vfx_preset";
    private const string _animPhaseMeta = "origo_anim_phase";
    private const string _tileSeedMeta = "origo_tile_seed";
    private const string _selectProgressMeta = "origo_select_progress";
    private const string _clankTimerMeta = "origo_clank_timer";
    private const string _transformTimerMeta = "origo_transform_timer";
    private const string _transformKindMeta = "origo_transform_kind";
    private const string _physPosMeta = "origo_phys_pos";
    private const string _physVelMeta = "origo_phys_vel";
    private const string _physSettledMeta = "origo_phys_settled";
    private const string _impactSquashMeta = "origo_impact_squash";
    private const string _lastFallFromYMeta = "origo_last_fall_from_y";
    private const string _microParticlesNodeName = "MicroParticles";
    private const string _gemPlinthNodeName = "GemPlinth3D";
    private const string _gemCrystalNodeName = "GemCrystalBody3D";

    /// <summary>Session-scoped shared GPU mesh/material cache (never persisted to save data).</summary>
    private sealed class TileVisualResourceCache
    {
        public QuadMesh? SharedGemShadowMesh { get; set; }
        public StandardMaterial3D? SharedGemShadowMat { get; set; }
        public System.Collections.Generic.Dictionary<string, StandardMaterial3D> CrystalBodyMatCache { get; } =
            new(StringComparer.Ordinal);
    }

    private static TileVisualResourceCache GetOrCreateResourceCache(ISessionRun? session)
    {
        if (session is null)
            return new TileVisualResourceCache();
        if (session.TryGetRuntimeService<TileVisualResourceCache>(out var cache))
            return cache;
        cache = new TileVisualResourceCache();
        session.SetRuntimeService(cache);
        return cache;
    }

    /// <summary>Session-scoped ephemeral drag preview state (never persisted to save data).</summary>
    private sealed class TileDragPreviewState
    {
        public string? ActiveDragTileName { get; set; }
        public Vector2 ActiveDragOffset { get; set; }
        public string? ActiveDragNeighborName { get; set; }
        public Vector2 ActiveDragNeighborOffset { get; set; }
    }

    private static TileDragPreviewState GetOrCreateDragState(ISessionRun session)
    {
        if (session.TryGetRuntimeService<TileDragPreviewState>(out var state))
            return state;
        state = new TileDragPreviewState();
        session.SetRuntimeService(state);
        return state;
    }

    /// <summary>Updates the live visual drag preview offset for the dragged tile and its yielded neighbor.</summary>
    public static void SetActiveDrag(
        ISessionRun? session,
        string? draggedTileName,
        Vector2 draggedWorldOffset,
        string? neighborTileName = null,
        Vector2 neighborWorldOffset = default)
    {
        if (session is null)
            return;
        var state = GetOrCreateDragState(session);
        state.ActiveDragTileName = draggedTileName;
        state.ActiveDragOffset = draggedWorldOffset;
        state.ActiveDragNeighborName = neighborTileName;
        state.ActiveDragNeighborOffset = neighborWorldOffset;
    }

    /// <summary>Clears any active visual drag preview so tiles smoothly spring to their target cells.</summary>
    public static void ClearActiveDrag(ISessionRun? session)
    {
        if (session is null || !session.TryGetRuntimeService<TileDragPreviewState>(out var state))
            return;
        state.ActiveDragTileName = null;
        state.ActiveDragOffset = Vector2.Zero;
        state.ActiveDragNeighborName = null;
        state.ActiveDragNeighborOffset = Vector2.Zero;
    }

    /// <summary>Returns true when <paramref name="entity" /> has physically settled at its grid slot.</summary>
    public static bool IsTilePhysicallySettled(ISndEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var root = entity.GetNodeFromSnd<Node3D>("main");
        if (root is null || !GodotObject.IsInstanceValid(root))
            return true;
        return !root.HasMeta(_physSettledMeta) || (bool)root.GetMeta(_physSettledMeta);
    }

    /// <summary>
    ///     Evaluates per-column gem-dispenser chute emergence intensity in [0, 1].
    ///     Only columns with a newly refilled tile (<c>TileFromY &gt;= height</c>) actively passing
    ///     downward through the top chute mouth light up — never during mid-board falling or bounce.
    /// </summary>
    public static void GetColumnEmergenceIntensities(
        Origo.Core.Abstractions.Lifecycle.ISessionRun session,
        ISndEntity board,
        float[] columnIntensities)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(columnIntensities);

        Array.Clear(columnIntensities);
        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);
        var phase = board.GetData<string>(Match3Keys.BoardPhase);
        if (!string.Equals(phase, Match3Keys.PhaseFalling, StringComparison.Ordinal))
            return;

        var chuteMouthY = height * cellSize * 0.5f + 0.20f;
        var mouthCenterY = chuteMouthY - 0.10f * cellSize;
        var halfWindow = 0.56f * cellSize;

        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill || !entity.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                continue;

            var fy = entity.GetData<int>(Match3Keys.TileFromY);
            if (fy < height)
                continue;

            var gx = entity.GetData<int>(Match3Keys.TileGridX);
            if (gx < 0 || gx >= width || gx >= columnIntensities.Length)
                continue;

            var root = entity.GetNodeFromSnd<Node3D>("main");
            if (root is null || !GodotObject.IsInstanceValid(root) || !root.HasMeta(_physPosMeta))
                continue;

            var physPos = (Vector3)root.GetMeta(_physPosMeta);
            var physVel = root.HasMeta(_physVelMeta) ? (Vector3)root.GetMeta(_physVelMeta) : Vector3.Zero;
            if (physVel.Y >= -0.05f)
                continue;

            var dist = MathF.Abs(physPos.Y - mouthCenterY);
            if (dist >= halfWindow)
                continue;

            var t = 1f - dist / halfWindow;
            var intensity = t * t * (3f - 2f * t);
            if (intensity > columnIntensities[gx])
                columnIntensities[gx] = intensity;
        }
    }

    /// <summary>
    ///     Triggers a crisp damped metallic chain-clank rattle and violet keyhole flare
    ///     on a cursed-locked tile when the player attempts to select or drag it.
    /// </summary>
    public static void TriggerLockClank(ISndEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var root = entity.GetNodeFromSnd<Node3D>("main");
        if (root is not null && GodotObject.IsInstanceValid(root))
            root.SetMeta(_clankTimerMeta, 0.36f);
    }

    /// <summary>Triggers a distinct physical gem transformation animation (flip, forge spin, or curse slam).</summary>
    public static void TriggerGemTransformAnim(ISndEntity entity, string kind)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var root = entity.GetNodeFromSnd<Node3D>("main");
        if (root is null || !GodotObject.IsInstanceValid(root))
            return;

        if (string.Equals(kind, "curse_lock", StringComparison.Ordinal))
        {
            root.SetMeta(_clankTimerMeta, 0.44f);
            return;
        }

        root.SetMeta(_transformTimerMeta, 0.42f);
        root.SetMeta(_transformKindMeta, kind);
    }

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
        var selected = entity.TryGetData<bool>(Match3Keys.TileSelected, out var isSelected) && isSelected;
        var clearing = entity.TryGetData<bool>(Match3Keys.TileClearing, out var isClearing) && isClearing;
        var cleared = entity.TryGetData<bool>(Match3Keys.TileCleared, out var isCleared) && isCleared;
        var locked = entity.TryGetData<bool>(Match3Keys.TileLocked, out var isLocked) && isLocked;
        var lockLayers = entity.TryGetData<int>(Match3Keys.TileLockLayers, out var rawLockLayers) ? rawLockLayers : 0;
        var bloodstone = (entity.TryGetData<bool>(Match3Keys.TileBloodstone, out var isBloodstone) && isBloodstone) || color == Match3Keys.BloodstoneColor;

        // Tiles already shattered in an earlier wave of a sequential chain stay hidden until killed.
        if (cleared)
        {
            root.Visible = false;
            return;
        }

        root.Visible = true;

        var tileSeed = root.HasMeta(_tileSeedMeta)
            ? (float)root.GetMeta(_tileSeedMeta)
            : (float)((gx * 13 + gy * 29) % 37) / 37f;
        if (!root.HasMeta(_tileSeedMeta))
            root.SetMeta(_tileSeedMeta, tileSeed);

        var animPhase = root.HasMeta(_animPhaseMeta)
            ? (float)root.GetMeta(_animPhaseMeta)
            : (gx * 0.55f + gy * 0.85f);
        animPhase += (float)delta;
        root.SetMeta(_animPhaseMeta, animPhase);

        var selectProgress = root.HasMeta(_selectProgressMeta) ? (float)root.GetMeta(_selectProgressMeta) : 0f;
        selectProgress = selected && !clearing
            ? Mathf.Min(1f, selectProgress + (float)delta * 8.5f)
            : Mathf.Max(0f, selectProgress - (float)delta * 10.0f);
        root.SetMeta(_selectProgressMeta, selectProgress);

        var clankTimer = root.HasMeta(_clankTimerMeta) ? (float)root.GetMeta(_clankTimerMeta) : 0f;
        if (clankTimer > 0f)
        {
            clankTimer = Mathf.Max(0f, clankTimer - (float)delta);
            root.SetMeta(_clankTimerMeta, clankTimer);
        }

        var transformTimer = root.HasMeta(_transformTimerMeta) ? (float)root.GetMeta(_transformTimerMeta) : 0f;
        var transformKind = root.HasMeta(_transformKindMeta) ? (string)root.GetMeta(_transformKindMeta) : string.Empty;
        if (transformTimer > 0f)
        {
            transformTimer = Mathf.Max(0f, transformTimer - (float)delta);
            root.SetMeta(_transformTimerMeta, transformTimer);
        }

        var pickArea = root.GetNodeOrNull<Area3D>("PickArea");
        if (pickArea is not null)
        {
            if (!pickArea.HasMeta("entity_name"))
                pickArea.SetMeta("entity_name", entity.Name);
            var pickScale = cellSize / Match3Keys.DefaultCellSize;
            pickArea.Scale = new Vector3(pickScale, pickScale, 1f);
        }

        var (fromWx, fromWy) = Match3Keys.GridToWorldXY(fx, fy, width, height, cellSize);
        var (toWx, toWy) = Match3Keys.GridToWorldXY(gx, gy, width, height, cellSize);

        var dt = Mathf.Clamp((float)delta, 0f, 0.05f);
        entity.OwningSession.TryGetRuntimeService<TileDragPreviewState>(out var dragState);
        var isDragged = dragState is not null &&
                        string.Equals(dragState.ActiveDragTileName, entity.Name, StringComparison.Ordinal) &&
                        string.Equals(phase, Match3Keys.PhaseReady, StringComparison.Ordinal) &&
                        !clearing && !locked;
        var isDragNeighbor = dragState is not null &&
                             string.Equals(dragState.ActiveDragNeighborName, entity.Name, StringComparison.Ordinal) &&
                             string.Equals(phase, Match3Keys.PhaseReady, StringComparison.Ordinal) &&
                             !clearing && !locked;

        var selectEased = selectProgress > 0.001f ? EaseOutBack(selectProgress, 1.15f) : 0f;
        var targetX = toWx + (isDragged ? dragState!.ActiveDragOffset.X : isDragNeighbor ? dragState!.ActiveDragNeighborOffset.X : 0f);
        var targetY = toWy + (isDragged ? dragState!.ActiveDragOffset.Y : isDragNeighbor ? dragState!.ActiveDragNeighborOffset.Y : 0f);
        // Recess settled gems cleanly INSIDE the golden tray bezel while revealing volumetric 3D crystal pavilion sidewalls in angled 05!
        var chuteMouthY = height * cellSize * 0.5f + 0.20f;
        var baseZ = isDragged
            ? 0.08f
            : -0.27f + 0.20f * Mathf.Clamp(selectEased, 0f, 1.15f);

        // Initialize or retrieve physical position & velocity.
        Vector3 physPos;
        Vector3 physVel;
        var impactSquash = root.HasMeta(_impactSquashMeta) ? (float)root.GetMeta(_impactSquashMeta) : 0f;
        if (snap || !root.HasMeta(_physPosMeta))
        {
            // Newly spawned refill tiles enter above the board with initial downward velocity.
            var startX = (phase == Match3Keys.PhaseFalling && fy > gy) ? fromWx : toWx;
            var startY = (phase == Match3Keys.PhaseFalling && fy > gy) ? fromWy : toWy;
            physPos = new Vector3(startX, startY, baseZ);
            physVel = (phase == Match3Keys.PhaseFalling && fy > gy)
                ? new Vector3(0f, -2.6f * cellSize, 0f)
                : Vector3.Zero;
            root.SetMeta(_lastFallFromYMeta, fy);
        }
        else
        {
            physPos = (Vector3)root.GetMeta(_physPosMeta);
            physVel = (Vector3)root.GetMeta(_physVelMeta);

            // Detect fresh top-refill or drop initiation so gravity accelerates naturally from rest.
            var lastFallFrom = root.HasMeta(_lastFallFromYMeta) ? (int)root.GetMeta(_lastFallFromYMeta) : fy;
            if (phase == Match3Keys.PhaseFalling && fy > gy && lastFallFrom != fy && physPos.Y < toWy + 0.05f)
            {
                physPos = new Vector3(fromWx, fromWy, baseZ);
                physVel = new Vector3(0f, -1.2f * cellSize, 0f);
            }

            root.SetMeta(_lastFallFromYMeta, fy);
        }

        // Integrate genuine second-order physics (Newtonian gravity for drops, damped springs for drag/swap/settle).
        if (dt > 0.0001f)
        {
            var isFallingDown = phase == Match3Keys.PhaseFalling && physPos.Y > targetY + 0.004f;
            if (isFallingDown)
            {
                // Gravity accelerates drops proportionally to distance; snappy X-spring keeps column alignment.
                var combo = board.GetData<int>(Match3Keys.BoardCombo);
                var speedBoost = combo >= 4 ? Mathf.Min(1.85f, 1f + (combo - 3) * 0.22f) : 1f;
                var gravity = 46f * cellSize * speedBoost * speedBoost;
                physVel.Y -= gravity * dt;
                physPos.Y += physVel.Y * dt;

                // Crisp impact bounce + velocity-driven squash when hitting target slot.
                if (physPos.Y <= targetY)
                {
                    physPos.Y = targetY;
                    var impactSpeed = Mathf.Abs(physVel.Y);
                    if (impactSpeed > 1.6f * cellSize)
                    {
                        physVel.Y = impactSpeed * 0.22f;
                        impactSquash = Mathf.Max(impactSquash, Mathf.Clamp(impactSpeed * 0.015f, 0.03f, 0.14f));
                        Match3AudioManager.Play(Match3Sfx.TileDrop, 0.92f + tileSeed * 0.18f);
                    }
                    else
                    {
                        physVel.Y = 0f;
                    }
                }

                // Spring X and Z cleanly.
                var ax = (targetX - physPos.X) * 420f - physVel.X * 32f;
                physVel.X += ax * dt;
                physPos.X += physVel.X * dt;

                var az = (baseZ - physPos.Z) * 320f - physVel.Z * 26f;
                physVel.Z += az * dt;
                physPos.Z += physVel.Z * dt;
            }
            else
            {
                // Second-order spring-damper for direct mouse drag, swap arcs, revert, and release snap-back.
                var stiffness = isDragged ? 680f : (phase == Match3Keys.PhaseSwapping || phase == Match3Keys.PhaseReverting) ? 440f : 360f;
                var damping = isDragged ? 46f : (phase == Match3Keys.PhaseSwapping || phase == Match3Keys.PhaseReverting) ? 29f : 26f;

                var forceX = (targetX - physPos.X) * stiffness - physVel.X * damping;
                var forceY = (targetY - physPos.Y) * stiffness - physVel.Y * damping;
                physVel.X += forceX * dt;
                physVel.Y += forceY * dt;
                physPos.X += physVel.X * dt;
                physPos.Y += physVel.Y * dt;

                // Arc subtly forward in Z proportional to planar speed so swapping gems glide cleanly past each other.
                var planarSpeed = new Vector2(physVel.X, physVel.Y).Length();
                var arcZ = isDragged ? baseZ : baseZ + Mathf.Min(0.22f, planarSpeed * 0.028f);
                var forceZ = (arcZ - physPos.Z) * 380f - physVel.Z * 30f;
                physVel.Z += forceZ * dt;
                physPos.Z += physVel.Z * dt;

                // Snap microscopic spring jitter to exact rest.
                if (!isDragged && !isDragNeighbor &&
                    Mathf.Abs(targetX - physPos.X) < 0.0015f &&
                    Mathf.Abs(targetY - physPos.Y) < 0.0015f &&
                    planarSpeed < 0.02f)
                {
                    physPos.X = targetX;
                    physPos.Y = targetY;
                    physVel.X = 0f;
                    physVel.Y = 0f;
                }
            }

            impactSquash *= Mathf.Exp(-16f * dt);
            if (impactSquash < 0.001f)
                impactSquash = 0f;
        }

        var settled = Mathf.Abs(targetX - physPos.X) < 0.02f
            && Mathf.Abs(targetY - physPos.Y) < 0.02f
            && Mathf.Abs(physVel.Y) < 0.25f
            && impactSquash < 0.025f;
        root.SetMeta(_physPosMeta, physPos);
        root.SetMeta(_physVelMeta, physVel);
        root.SetMeta(_physSettledMeta, settled);
        root.SetMeta(_impactSquashMeta, impactSquash);

        root.Position = physPos;
        entity.SetData(_visualPosKey, physPos);

        // Tactile scale animation locked to authoritative board phase timer (ZERO sync drift!):
        // - During ColorBomb waves (duration >= 0.65s): ColorBomb rises & charges while target gems
        //   resonate in anticipation until t = 0.68, then all targeted gems shatter simultaneously!
        // - During normal / Line / Bomb waves: crisp pop-shrink synchronized to t = timer / duration.
        var scale = Vector3.One;
        if (clearing && duration > 0.0001f)
        {
            var ct = Mathf.Clamp(timer / duration, 0f, 1f);
            if (ct >= 0.94f)
            {
                // Hide cleanly once shatter finishes so ZERO tiny pixel speck remains!
                root.Visible = false;
                return;
            }

            if (duration >= 0.65f)
            {
                if (special == SpecialKind.ColorBomb)
                {
                    var s = ct < 0.70f
                        ? 1.0f + 0.30f * Mathf.Sin(ct / 0.70f * Mathf.Pi * 0.5f)
                        : Mathf.Max(0.01f, Mathf.Lerp(1.30f, 0.01f, (ct - 0.70f) / 0.24f));
                    scale = new Vector3(s, s, s);
                    root.Position = physPos + new Vector3(0f, 0f, ct < 0.72f ? 0.36f * (ct / 0.72f) : 0.36f);
                }
                else if (ct < 0.68f)
                {
                    // Resonant anticipation tremor while ColorBomb arcane beams lock onto this gem!
                    var lockT = Mathf.Clamp((ct - 0.16f) / 0.52f, 0f, 1f);
                    var vib = lockT * 0.045f;
                    var jx = Mathf.Sin(animPhase * 48f + tileSeed * 19f) * vib;
                    var jy = Mathf.Cos(animPhase * 54f + tileSeed * 23f) * vib;
                    root.Position = physPos + new Vector3(jx, jy, lockT * 0.16f);
                    var s = 1.0f + lockT * 0.16f;
                    scale = new Vector3(s, s, s);
                }
                else
                {
                    var shatterT = Mathf.Clamp((ct - 0.68f) / 0.26f, 0f, 1f);
                    var s = Mathf.Max(0.01f, Mathf.Lerp(1.18f, 0.01f, shatterT));
                    scale = new Vector3(s, s, s);
                }
            }
            else
            {
                var s = ct < 0.24f
                    ? Mathf.Lerp(1f, 1.24f, ct / 0.24f)
                    : Mathf.Max(0.01f, Mathf.Lerp(1.24f, 0.01f, (ct - 0.24f) / 0.70f));
                scale = new Vector3(s, s, s);
            }
        }
        else if (isDragged)
        {
            scale = new Vector3(1.09f, 1.09f, 1.09f);
        }
        else if (selectProgress > 0.001f)
        {
            var s = 1.0f + 0.075f * selectEased;
            scale = new Vector3(s, s, s);
        }
        else if (phase == Match3Keys.PhaseShuffling && duration > 0.0001f)
        {
            var st = Mathf.Clamp(timer / duration, 0f, 1f);
            var s = 1f - 0.28f * Mathf.Sin(st * Mathf.Pi);
            scale = new Vector3(s, s, s);
        }
        else if (impactSquash > 0.001f)
        {
            scale = new Vector3(1f + impactSquash * 0.75f, 1f - impactSquash, 1f);
        }
        else if (Mathf.Abs(physVel.Y) > 2.2f * cellSize)
        {
            var stretch = Mathf.Clamp(Mathf.Abs(physVel.Y) * 0.008f, 0f, 0.08f);
            scale = new Vector3(1f - stretch * 0.45f, 1f + stretch, 1f);
        }

        var tileBasis = Basis.Identity.Scaled(scale);
        var tilePos = root.Position;
        // Ease newly refilled gems gently out from inside the recessed top dispenser chute (Z tucked under the bronze lip!)
        var chuteEmergeT = Mathf.Clamp((chuteMouthY + cellSize * 0.35f - physPos.Y) / (cellSize * 0.72f), 0f, 1f);
        if (chuteEmergeT < 0.999f)
            tilePos.Z -= (1f - chuteEmergeT) * 0.14f;
        if (transformTimer > 0.001f && !clearing)
        {
            var u = 1f - Mathf.Clamp(transformTimer / 0.42f, 0f, 1f);
            var hop = Mathf.Sin(u * Mathf.Pi);
            tilePos += new Vector3(0f, 0f, 0.36f * hop);
            if (string.Equals(transformKind, "dye_emerald", StringComparison.Ordinal))
            {
                // Crisp 180-degree Y-axis flip during Emerald Resonance color transformation
                tileBasis = Basis.Identity.Rotated(Vector3.Up, u * Mathf.Pi * 2f).Scaled(scale * (1f + 0.18f * hop));
            }
            else
            {
                // Energetic 360-degree Z-axis forge spin + pop for special gem forging & prism alchemy
                tileBasis = Basis.Identity.Rotated(Vector3.Forward, -u * Mathf.Tau).Scaled(scale * (1f + 0.28f * hop));
            }
        }

        if (Match3EffectsController.GameBoxOpenAmount > 0.001f)
        {
            var local = new Transform3D(tileBasis, tilePos);
            root.Transform = Match3EffectsController.LeftLidTransform * local;
        }
        else
        {
            root.Transform = new Transform3D(tileBasis, tilePos);
        }

        var gemSprite = root.GetNodeOrNull<Sprite3D>("GemSprite");
        var specialSprite = root.GetNodeOrNull<Sprite3D>("SpecialSprite");
        var statusSprite = root.GetNodeOrNull<Sprite3D>("StatusSprite");
        var selectionRing = root.GetNodeOrNull<MeshInstance3D>("SelectionRing");

        // Rebuild sprite textures, shared shaders & pixel sizes only when color, special, or board cellSize changes.
        var appliedColor = root.HasMeta(_appliedColorMeta) ? (int)root.GetMeta(_appliedColorMeta) : int.MinValue;
        var appliedSpecial = root.HasMeta(_appliedSpecialMeta) ? (int)root.GetMeta(_appliedSpecialMeta) : int.MinValue;
        var appliedCell = root.HasMeta(_appliedCellSizeMeta) ? (float)root.GetMeta(_appliedCellSizeMeta) : -1f;
        if (appliedColor != color || appliedSpecial != (int)special || Mathf.Abs(appliedCell - cellSize) > 0.001f)
        {
            EnsureGemPlinth3D(root, GetOrCreateResourceCache(entity.OwningSession), color, special, cellSize);
            ApplyMedallionSprites(gemSprite, specialSprite, statusSprite, selectionRing, color, special, cellSize, tileSeed);
            root.SetMeta(_appliedColorMeta, color);
            root.SetMeta(_appliedSpecialMeta, (int)special);
            root.SetMeta(_appliedCellSizeMeta, cellSize);
        }

        SyncMicroParticles(root, special, locked, bloodstone, clearing, cellSize);
        var shadowNode = root.GetNodeOrNull<MeshInstance3D>(_gemPlinthNodeName);
        if (shadowNode is not null)
            shadowNode.Visible = physPos.Y <= chuteMouthY - cellSize * 0.08f;
        var crystalNode = root.GetNodeOrNull<MeshInstance3D>(_gemCrystalNodeName);
        if (crystalNode is not null)
        {
            var crystalVisible = physPos.Y <= chuteMouthY + cellSize * 0.08f;
            crystalNode.Visible = crystalVisible;
            if (crystalVisible)
            {
                var s = cellSize / Match3Keys.DefaultCellSize;
                var yVis = chuteEmergeT < 0.999f ? Mathf.Clamp(chuteEmergeT, 0.08f, 1f) : 1f;
                crystalNode.Scale = special == SpecialKind.ColorBomb
                    ? new Vector3(s * 0.90f, s * 0.90f * yVis, s * 0.56f)
                    : new Vector3(s * 0.95f, s * 0.95f * yVis, s * 0.64f);
            }
        }
        AnimateMedallion(
            gemSprite, specialSprite, statusSprite, selectionRing,
            special, selected || isDragged, clearing, locked, Math.Max(1, lockLayers), bloodstone,
            isDragged ? 1f : selectProgress, clankTimer, physVel, animPhase, dt);
    }

    private static void EnsureGemPlinth3D(Node3D root, TileVisualResourceCache resourceCache, int color, SpecialKind special, float cellSize)
    {
        // Grounded directional obsidian contact drop-shadow on the recessed board cell floor (visible in BOTH oblique 05 & overhead 06!).
        resourceCache.SharedGemShadowMesh ??= new QuadMesh { Size = new Vector2(1.04f, 1.04f) };
        if (resourceCache.SharedGemShadowMat is null)
        {
            const int sz = 64;
            var img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgba8);
            for (var y = 0; y < sz; y++)
            {
                var ny = (y / (float)(sz - 1)) * 2f - 1f;
                for (var x = 0; x < sz; x++)
                {
                    var nx = (x / (float)(sz - 1)) * 2f - 1f;
                    var r = MathF.Sqrt(nx * nx + ny * ny);
                    var a = MathF.Exp(-2.6f * r * r) * Math.Clamp(1f - r, 0f, 1f) * 0.88f;
                    img.SetPixel(x, y, new Color(0.008f, 0.006f, 0.014f, a));
                }
            }

            resourceCache.SharedGemShadowMat = new StandardMaterial3D
            {
                AlbedoTexture = ImageTexture.CreateFromImage(img),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
            };
        }

        var shadow = root.GetNodeOrNull<MeshInstance3D>(_gemPlinthNodeName);
        if (shadow is null)
        {
            shadow = new MeshInstance3D
            {
                Name = _gemPlinthNodeName,
                Mesh = resourceCache.SharedGemShadowMesh,
                MaterialOverride = resourceCache.SharedGemShadowMat,
                Position = new Vector3(0.065f, -0.085f, -0.112f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(shadow);
        }

        var s = cellSize / Match3Keys.DefaultCellSize;
        shadow.Scale = new Vector3(s, s, 1f);

        // True extruded 3D faceted crystal prism seated strictly BENEATH the Style-B painted medallion face (top peak Z <= 0.132 < GemSprite Z=0.142!)
        // giving crisp volumetric crystal sidewalls in oblique 05 while keeping 100% razor-sharp Style-B relic artwork on top in BOTH 05 & 06!
        var crystal = root.GetNodeOrNull<MeshInstance3D>(_gemCrystalNodeName);
        if (crystal is null)
        {
            crystal = new MeshInstance3D
            {
                Name = _gemCrystalNodeName,
                Position = new Vector3(0f, 0f, 0.010f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(crystal);
        }

        crystal.Mesh = special == SpecialKind.ColorBomb
            ? GemMeshLibrary.GetColorBombCoreMesh()
            : GemMeshLibrary.GetGemMesh(color == Match3Keys.BloodstoneColor ? 0 : color);
        // Volumetric 3D crystal prism strictly BELOW GemSprite (top peak Z <= 0.175 < GemSprite Z=0.205 -> 3D sidewalls in 05 + 100% crisp Style-B medallions in 05 & 06!)
        crystal.Position = new Vector3(0f, 0f, -0.025f);
        crystal.MaterialOverride = GetCrystalSideMaterial(resourceCache, color, special);
        crystal.Scale = special == SpecialKind.ColorBomb
            ? new Vector3(s * 0.90f, s * 0.90f, s * 0.56f)
            : new Vector3(s * 0.95f, s * 0.95f, s * 0.64f);
    }

    private static StandardMaterial3D GetCrystalSideMaterial(TileVisualResourceCache resourceCache, int colorIndex, SpecialKind special)
    {
        var key = special == SpecialKind.ColorBomb ? "cb" : $"c{colorIndex}_{(special != SpecialKind.None ? 1 : 0)}";
        if (resourceCache.CrystalBodyMatCache.TryGetValue(key, out var cached))
            return cached;

        StandardMaterial3D mat;
        if (colorIndex == Match3Keys.BloodstoneColor)
        {
            mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.10f, 0.05f, 0.07f),
                Metallic = 0.28f,
                Roughness = 0.58f,
                EmissionEnabled = true,
                Emission = new Color(0.58f, 0.04f, 0.08f),
                EmissionEnergyMultiplier = 0.34f
            };
        }
        else if (special == SpecialKind.ColorBomb)
        {
            mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.52f, 0.40f, 0.20f),
                Metallic = 0.80f,
                Roughness = 0.28f,
                ClearcoatEnabled = true,
                Clearcoat = 0.65f,
                ClearcoatRoughness = 0.16f,
                RimEnabled = true,
                Rim = 0.28f,
                RimTint = 0.45f,
                EmissionEnabled = true,
                Emission = new Color(0.30f, 0.20f, 0.08f),
                EmissionEnergyMultiplier = 0.14f
            };
        }
        else
        {
            var baseCol = GemMeshLibrary.GetGemColor(colorIndex);
            var deepFacet = new Color(baseCol.R * 0.60f, baseCol.G * 0.60f, baseCol.B * 0.60f);
            mat = new StandardMaterial3D
            {
                AlbedoColor = deepFacet,
                Metallic = 0.38f,
                Roughness = 0.22f,
                ClearcoatEnabled = true,
                Clearcoat = 0.86f,
                ClearcoatRoughness = 0.10f,
                RimEnabled = true,
                Rim = 0.44f,
                RimTint = 0.45f,
                EmissionEnabled = true,
                Emission = deepFacet,
                EmissionEnergyMultiplier = special != SpecialKind.None ? 0.24f : 0.12f
            };
        }

        resourceCache.CrystalBodyMatCache[key] = mat;
        return mat;
    }

    private static void ApplyMedallionSprites(
        Sprite3D? gemSprite,
        Sprite3D? specialSprite,
        Sprite3D? statusSprite,
        MeshInstance3D? selectionRing,
        int color,
        SpecialKind special,
        float cellSize,
        float tileSeed)
    {
        var pixelSize = (cellSize * 0.94f) / 160f;

        if (gemSprite is not null)
        {
            var isBloodstone = color == Match3Keys.BloodstoneColor;
            var gemTex = GemMeshLibrary.GetRelicGemTexture(isBloodstone ? 0 : color, isBloodstone ? SpecialKind.None : special);
            gemSprite.Texture = gemTex;
            gemSprite.PixelSize = pixelSize;
            gemSprite.Position = new Vector3(0f, 0f, 0.210f);
            gemSprite.RenderPriority = 0;
            gemSprite.MaterialOverride = isBloodstone
                ? TileVfxLibrary.GetBloodstoneShaderMaterial(gemTex)
                : TileVfxLibrary.GetGemShaderMaterial(color, special, gemTex);
            gemSprite.SetInstanceShaderParameter("tile_seed", tileSeed);
        }

        if (specialSprite is not null)
        {
            var overlayTex = GemMeshLibrary.GetSpecialOverlayTexture(special);
            specialSprite.Texture = overlayTex;
            specialSprite.PixelSize = special is SpecialKind.LineH or SpecialKind.LineV ? pixelSize * 1.14f : pixelSize * 1.06f;
            specialSprite.Position = new Vector3(0f, 0f, 0.228f);
            specialSprite.Visible = overlayTex is not null;
            specialSprite.RenderPriority = 1;
            specialSprite.MaterialOverride = TileVfxLibrary.GetSpecialShaderMaterial(special, overlayTex);
            if (overlayTex is not null)
                specialSprite.SetInstanceShaderParameter("tile_seed", tileSeed);
        }

        if (statusSprite is not null)
        {
            statusSprite.Position = new Vector3(0f, 0f, 0.244f);
            var curseTex = statusSprite.Texture ?? GemMeshLibrary.LoadGemTexture("overlay_curse.png");
            statusSprite.Texture = curseTex;
            statusSprite.PixelSize = pixelSize * 1.02f;
            statusSprite.RenderPriority = 2;
            statusSprite.MaterialOverride = TileVfxLibrary.GetCursedLockShaderMaterial(curseTex);
            statusSprite.SetInstanceShaderParameter("tile_seed", tileSeed);
        }

        if (selectionRing is not null)
        {
            if (selectionRing.Mesh is null)
            {
                selectionRing.Mesh = GemMeshLibrary.GetSelectionRingMesh();
                selectionRing.RotationDegrees = new Vector3(90f, 0f, 0f);
                selectionRing.Position = new Vector3(0f, 0f, -0.05f);
                selectionRing.MaterialOverride = GemMeshLibrary.CreateOrnamentMaterial(new Color(0.98f, 0.90f, 0.62f), 0.75f);
            }

            var ringScale = cellSize / Match3Keys.DefaultCellSize;
            selectionRing.Scale = new Vector3(ringScale, ringScale, ringScale);
        }
    }

    private static void SyncMicroParticles(
        Node3D root,
        SpecialKind special,
        bool locked,
        bool bloodstone,
        bool clearing,
        float cellSize)
    {
        var preset = clearing
            ? "none"
            : bloodstone
                ? "bloodstone"
                : locked
                    ? "cursed_lock"
                    : special switch
                    {
                        SpecialKind.LineH => "line_h",
                        SpecialKind.LineV => "line_v",
                        SpecialKind.Bomb3x3 => "bomb",
                        SpecialKind.ColorBomb => "color_bomb",
                        _ => "none"
                    };

        var applied = root.HasMeta(_appliedVfxPresetMeta) ? (string)root.GetMeta(_appliedVfxPresetMeta) : "none";
        if (string.Equals(applied, preset, StringComparison.Ordinal))
            return;

        var particles = root.GetNodeOrNull<CpuParticles3D>(_microParticlesNodeName);
        if (string.Equals(preset, "none", StringComparison.Ordinal))
        {
            if (particles is not null)
                TileVfxLibrary.ConfigureMicroParticles(particles, "none", cellSize);
            root.SetMeta(_appliedVfxPresetMeta, preset);
            return;
        }

        if (particles is null)
        {
            particles = new CpuParticles3D { Name = _microParticlesNodeName };
            root.AddChild(particles);
        }

        particles.Position = string.Equals(preset, "cursed_lock", StringComparison.Ordinal)
            ? new Vector3(0f, -0.18f * cellSize, 0.14f)
            : new Vector3(0f, 0f, 0.14f);

        TileVfxLibrary.ConfigureMicroParticles(particles, preset, cellSize);
        root.SetMeta(_appliedVfxPresetMeta, preset);
    }

    private static void AnimateMedallion(
        Sprite3D? gemSprite,
        Sprite3D? specialSprite,
        Sprite3D? statusSprite,
        MeshInstance3D? selectionRing,
        SpecialKind special,
        bool selected,
        bool clearing,
        bool locked,
        int lockLayers,
        bool bloodstone,
        float selectProgress,
        float clankTimer,
        Vector3 physVel,
        float animPhase,
        float dt)
    {
        if (selectionRing is not null)
        {
            selectionRing.Visible = selected && !clearing && !bloodstone;
            if (selectionRing.Visible)
                selectionRing.RotateZ(dt * 1.4f);
        }

        var clearFlash = clearing ? 1.0f : 0.0f;

        if (gemSprite is not null)
        {
            gemSprite.SetInstanceShaderParameter("select_boost", selectProgress);
            gemSprite.SetInstanceShaderParameter("clear_flash", clearFlash);
            if (special != SpecialKind.ColorBomb)
                gemSprite.SetInstanceShaderParameter("lock_darken", locked ? 1.0f : 0.0f);

            if (clearing)
            {
                gemSprite.RotateZ(dt * 7.5f);
            }
            else if (special == SpecialKind.ColorBomb)
            {
                // Counter-rotation is handled inside ColorBombAstrolabeShader; keep node upright.
                gemSprite.Rotation = Vector3.Zero;
            }
            else if (locked || bloodstone)
            {
                gemSprite.Rotation = gemSprite.Rotation.Lerp(Vector3.Zero, Mathf.Min(1f, dt * 10f));
                var gemShake = clankTimer > 0f ? Mathf.Sin(clankTimer * 56f) * clankTimer * 0.10f : 0f;
                gemSprite.Position = new Vector3(gemShake, 0f, 0.160f);
            }
            else
            {
                // Keep Style-B medallion seated cleanly ATOP the extruded 3D faceted crystal crown (Z=0.160 > crystal peak 0.150)
                // so oblique 05 shows bold volumetric crystal sidewalls AND both 05/06 keep razor-sharp painted jewel crowns!
                gemSprite.Position = new Vector3(0f, 0f, 0.160f);
                var tiltX = Mathf.Clamp(-physVel.Y * 0.032f, -0.22f, 0.22f) + 0.015f * Mathf.Sin(animPhase * 1.1f);
                var tiltY = Mathf.Clamp(physVel.X * 0.032f, -0.22f, 0.22f) + 0.018f * Mathf.Cos(animPhase * 0.9f);
                gemSprite.Rotation = gemSprite.Rotation.Lerp(new Vector3(tiltX, tiltY, 0f), Mathf.Min(1f, dt * 14f));
            }
        }

        if (specialSprite is not null && specialSprite.Visible)
        {
            // Keep all ornate metal frames rigid (no rubber stretching or spinning);
            // localized energy flow is driven by LineArcaneShader / BombMoltenShader.
            specialSprite.Rotation = Vector3.Zero;
            specialSprite.Scale = Vector3.One;
            specialSprite.SetInstanceShaderParameter("clear_flash", clearFlash);
        }

        if (statusSprite is not null)
        {
            statusSprite.Visible = locked && !clearing;
            if (statusSprite.Visible)
            {
                statusSprite.Scale = Vector3.One;
                var clankNorm = Mathf.Clamp(clankTimer / 0.28f, 0f, 1f);
                var rattleX = clankTimer > 0f ? Mathf.Sin(clankTimer * 62f) * clankNorm * 0.075f : 0f;
                var rattleRot = clankTimer > 0f ? Mathf.Sin(clankTimer * 54f) * clankNorm * 0.09f : 0f;
                statusSprite.Position = new Vector3(rattleX, 0f, 0.194f);
                statusSprite.Rotation = new Vector3(0f, 0f, rattleRot);
                statusSprite.SetInstanceShaderParameter("clank_glow", clankNorm);
                statusSprite.SetInstanceShaderParameter("seal_layers", (float)lockLayers);
            }
        }
    }

    private static float EaseOutBack(float t, float overshoot)
    {
        var inv = t - 1f;
        return 1f + (overshoot + 1f) * inv * inv * inv + overshoot * inv * inv;
    }
}
