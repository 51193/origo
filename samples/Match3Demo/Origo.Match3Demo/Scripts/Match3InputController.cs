using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     3D mouse raycast and keyboard input handler supporting click-then-click
///     and drag swapping, <c>Q/W/E</c> active skill casting, and board-cell
///     targeting mode for targeted active skills.
/// </summary>
public partial class Match3InputController : Node
{
    private const float _dragStartThresholdCellRatio = 0.08f;
    private const float _dragSwapThresholdCellRatio = 0.36f;

    private readonly Match3Entry _entry;
    private string? _selectedTileName;
    private string? _dragTileName;
    private Vector2 _dragStartWorld;
    private Vector2 _dragCurrentOffset;
    private bool _dragMoved;
    private bool _dragTriggered;
    private ulong _dragStartMsec;
    private string? _clankedNeighborName;

    /// <summary>The active skill currently awaiting a board-cell click, or null.</summary>
    public string? PendingTargetSkillId { get; private set; }

    /// <summary>Creates the input controller bound to <paramref name="entry" />.</summary>
    public Match3InputController(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <inheritdoc />
    public override void _Ready() =>
        _entry.Runtime.SessionManager.ForegroundSessionChanged += OnForegroundSessionChanged;

    /// <inheritdoc />
    public override void _ExitTree() =>
        _entry.Runtime.SessionManager.ForegroundSessionChanged -= OnForegroundSessionChanged;

    private void OnForegroundSessionChanged(ISessionRun? _)
    {
        _selectedTileName = null;
        _dragTileName = null;
        _dragStartWorld = Vector2.Zero;
        _dragCurrentOffset = Vector2.Zero;
        _dragMoved = false;
        _dragTriggered = false;
        _clankedNeighborName = null;
        PendingTargetSkillId = null;
    }

    /// <summary>Triggers an equipped active skill by slot index (0=Q, 1=W, 2=E).</summary>
    public void TriggerSkillSlot(int slotIndex)
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || battle is null)
            return;

        if (EntityDataReader.ReadBool(battle, Match3Keys.BattleGameOver) ||
            EntityDataReader.ReadBool(battle, Match3Keys.BattlePaused) ||
            BoardStateHelper.IsDraftPending(battle))
            return;

        var skills = AugmentCatalog.DeserializeActiveSkills(
            EntityDataReader.ReadString(battle, Match3Keys.AugmentsActiveSkillsJson));
        if (slotIndex < 0 || slotIndex >= skills.Count)
            return;

        var slot = skills[slotIndex];
        if (slot.CooldownRemaining > 0.05f)
            return;

        var def = AugmentCatalog.Find(slot.SkillId);
        if (def is null)
            return;

        if (def.NeedsBoardTarget)
        {
            PendingTargetSkillId = string.Equals(PendingTargetSkillId, def.Id, StringComparison.Ordinal)
                ? null
                : def.Id;
            ClearSelection(session);
        }
        else
        {
            PendingTargetSkillId = null;
            battle.InvokeStrategy(
                Match3Keys.AugmentCastSkillActive,
                JsonSerializer.Serialize(new CastSkillRequest(def.Id)));
        }
    }

    /// <summary>Cancels any active board-cell targeting mode.</summary>
    public void CancelTargeting() => PendingTargetSkillId = null;

    private void TryRightClickCastSkill(Vector2 screenPos)
    {
        if (Match3EffectsController.GameBoxOpenAmount > 0.10f || Match3EffectsController.MenuPoseAmount > 0.08f)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null || battle is null)
            return;

        if (!EntityDataReader.ReadBool(battle, Match3Keys.BattleStarted) ||
            EntityDataReader.ReadBool(battle, Match3Keys.BattlePaused) ||
            EntityDataReader.ReadBool(battle, Match3Keys.BattleGameOver) ||
            EntityDataReader.ReadBool(battle, Match3Keys.BattleShopOpen) ||
            BoardStateHelper.IsDraftPending(battle))
            return;

        var skills = AugmentCatalog.DeserializeActiveSkills(
            EntityDataReader.ReadString(battle, Match3Keys.AugmentsActiveSkillsJson));
        if (skills.Count == 0)
            return;

        // Find the first ready active skill; if board-targeted, cast directly on the gem under the cursor!
        var hitName = RaycastTileEntityName(screenPos);
        var hitEntity = hitName is not null ? session.FindByName(hitName) : null;

        foreach (var slot in skills)
        {
            if (slot.CooldownRemaining > 0.05f)
                continue;

            var def = AugmentCatalog.Find(slot.SkillId);
            if (def is null)
                continue;

            if (def.NeedsBoardTarget)
            {
                if (hitEntity is null || hitEntity.IsPendingKill)
                    continue;
                var gx = hitEntity.GetData<int>(Match3Keys.TileGridX);
                var gy = hitEntity.GetData<int>(Match3Keys.TileGridY);
                ClearSelection(session);
                battle.InvokeStrategy(
                    Match3Keys.AugmentCastSkillActive,
                    JsonSerializer.Serialize(new CastSkillRequest(def.Id, gx, gy)));
                return;
            }

            ClearSelection(session);
            battle.InvokeStrategy(
                Match3Keys.AugmentCastSkillActive,
                JsonSerializer.Serialize(new CastSkillRequest(def.Id)));
            return;
        }
    }

    private void TryTogglePause()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (battle is null || !battle.HasActiveStrategy(Match3Keys.BattleTogglePauseActive))
            return;
        if (!EntityDataReader.ReadBool(battle, Match3Keys.BattleStarted) ||
            EntityDataReader.ReadBool(battle, Match3Keys.BattleGameOver) ||
            EntityDataReader.ReadBool(battle, Match3Keys.BattleVictory) ||
            BoardStateHelper.IsDraftPending(battle))
            return;

        CancelTargeting();
        Match3AudioManager.Play(Match3Sfx.UiClick);
        battle.InvokeStrategy(Match3Keys.BattleTogglePauseActive);
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (Match3EffectsController.MenuPoseAmount > 0.08f)
            return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Q:
                    TriggerSkillSlot(0);
                    return;
                case Key.W:
                    TriggerSkillSlot(1);
                    return;
                case Key.E:
                    TriggerSkillSlot(2);
                    return;
                case Key.P:
                    TryTogglePause();
                    return;
                case Key.Escape:
                    if (PendingTargetSkillId is not null)
                        CancelTargeting();
                    else
                        TryTogglePause();
                    return;
            }
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
            {
                if (PendingTargetSkillId is not null)
                    CancelTargeting();
                else
                    TryRightClickCastSkill(mb.Position);
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                    HandleLeftPress(mb.Position);
                else
                    HandleLeftRelease();
            }
        }
        else if (@event is InputEventMouseMotion mm && _dragTileName is not null && !_dragTriggered)
        {
            HandleDrag(mm.Position);
        }
    }

    private void HandleLeftPress(Vector2 screenPos)
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null)
            return;

        if (battle is not null &&
            (EntityDataReader.ReadBool(battle, Match3Keys.BattleGameOver) ||
             EntityDataReader.ReadBool(battle, Match3Keys.BattlePaused) ||
             EntityDataReader.ReadBool(battle, Match3Keys.BattleShopOpen) ||
             BoardStateHelper.IsDraftPending(battle)))
        {
            PendingTargetSkillId = null;
            return;
        }

        if (Match3EffectsController.GameBoxOpenAmount > 0.10f || Match3EffectsController.MenuPoseAmount > 0.08f)
            return;

        if (!string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
            return;

        var hitName = RaycastTileEntityName(screenPos);
        if (hitName is null)
        {
            ClearSelection(session);
            return;
        }

        var hitEntity = session.FindByName(hitName);
        if (hitEntity is null || hitEntity.IsPendingKill)
            return;

        // If a board-targeted active skill is armed, cast it on the clicked gem!
        if (PendingTargetSkillId is not null && battle is not null)
        {
            var gx = hitEntity.GetData<int>(Match3Keys.TileGridX);
            var gy = hitEntity.GetData<int>(Match3Keys.TileGridY);
            var skillId = PendingTargetSkillId;
            PendingTargetSkillId = null;
            ClearSelection(session);
            battle.InvokeStrategy(
                Match3Keys.AugmentCastSkillActive,
                JsonSerializer.Serialize(new CastSkillRequest(skillId, gx, gy)));
            return;
        }

        // Clicking a cursed-locked tile or A10 Bloodstone obstacle triggers tactile clank feedback instead of selecting it.
        if (EntityDataReader.ReadBool(hitEntity, Match3Keys.TileLocked) ||
            EntityDataReader.ReadBool(hitEntity, Match3Keys.TileBloodstone))
        {
            TileVisualSyncStrategy.TriggerLockClank(hitEntity);
            Match3AudioManager.Play(Match3Sfx.CurseLock, 1.35f);
            if (Match3Telemetry.HasListeners)
            {
                Match3Telemetry.Emit("input_tile_select", new Dictionary<string, object?>
                {
                    ["cell"] = $"{hitEntity.GetData<int>(Match3Keys.TileGridX)},{hitEntity.GetData<int>(Match3Keys.TileGridY)}",
                    ["locked"] = true
                });
            }

            ClearSelection(session);
            return;
        }

        Match3AudioManager.Play(Match3Sfx.TileSelect);

        _dragTileName = hitName;
        _dragStartWorld = ProjectScreenToBoardPlane(screenPos) ?? Vector2.Zero;
        _dragCurrentOffset = Vector2.Zero;
        _dragMoved = false;
        _dragTriggered = false;
        _dragStartMsec = Time.GetTicksMsec();
        _clankedNeighborName = null;

        if (_selectedTileName is not null)
        {
            if (string.Equals(_selectedTileName, hitName, StringComparison.Ordinal))
            {
                ClearSelection(session);
                return;
            }

            var prev = session.FindByName(_selectedTileName);
            if (prev is not null && !prev.IsPendingKill)
            {
                var posA = new CellPos(prev.GetData<int>(Match3Keys.TileGridX), prev.GetData<int>(Match3Keys.TileGridY));
                var posB = new CellPos(hitEntity.GetData<int>(Match3Keys.TileGridX), hitEntity.GetData<int>(Match3Keys.TileGridY));
                if (posA.IsAdjacentTo(posB))
                {
                    ClearSelection(session);
                    _dragTriggered = true;
                    TileVisualSyncStrategy.ClearActiveDrag(session);
                    if (Match3Telemetry.HasListeners)
                    {
                        Match3Telemetry.Emit("input_swap_submitted", new Dictionary<string, object?>
                        {
                            ["method"] = "click",
                            ["from"] = $"{posA.X},{posA.Y}",
                            ["to"] = $"{posB.X},{posB.Y}",
                            ["drag_ms"] = 0
                        });
                    }
                    TrySwap(board, posA, posB);
                    return;
                }
            }
        }

        ClearSelection(session);
        _selectedTileName = hitName;
        hitEntity.SetData(Match3Keys.TileSelected, true);
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("input_tile_select", new Dictionary<string, object?>
            {
                ["cell"] = $"{hitEntity.GetData<int>(Match3Keys.TileGridX)},{hitEntity.GetData<int>(Match3Keys.TileGridY)}",
                ["color"] = hitEntity.GetData<int>(Match3Keys.TileColor),
                ["special"] = ((SpecialKind)hitEntity.GetData<int>(Match3Keys.TileSpecial)).ToString(),
                ["locked"] = false
            });
        }
    }

    private void HandleDrag(Vector2 currentPos)
    {
        if (PendingTargetSkillId is not null)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var dragEntity = _dragTileName is not null ? session?.FindByName(_dragTileName) : null;
        if (session is null || board is null || dragEntity is null || dragEntity.IsPendingKill)
        {
            TileVisualSyncStrategy.ClearActiveDrag(session);
            return;
        }

        if (!string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
        {
            TileVisualSyncStrategy.ClearActiveDrag(session);
            return;
        }

        var worldNow = ProjectScreenToBoardPlane(currentPos);
        if (worldNow is null)
            return;

        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);
        var width = board.GetData<int>(Match3Keys.BoardWidth);
        var height = board.GetData<int>(Match3Keys.BoardHeight);
        var from = new CellPos(dragEntity.GetData<int>(Match3Keys.TileGridX), dragEntity.GetData<int>(Match3Keys.TileGridY));

        var rawDelta = worldNow.Value - _dragStartWorld;
        if (!_dragMoved && rawDelta.Length() < cellSize * _dragStartThresholdCellRatio)
            return;

        _dragMoved = true;

        // Soft axis-guided follow: strong motion along dominant axis + subtle organic off-axis freedom.
        var horizontal = Mathf.Abs(rawDelta.X) >= Mathf.Abs(rawDelta.Y);
        var dirX = horizontal ? (rawDelta.X >= 0f ? 1 : -1) : 0;
        var dirY = horizontal ? 0 : (rawDelta.Y >= 0f ? 1 : -1);
        var to = new CellPos(from.X + dirX, from.Y + dirY);
        var inBounds = to.X >= 0 && to.X < width && to.Y >= 0 && to.Y < height;

        ISndEntity? neighbor = null;
        var neighborLocked = false;
        if (inBounds)
        {
            BoardStateHelper.BuildGrid(board, out var entityMap);
            if (entityMap.TryGetValue(to, out neighbor))
                neighborLocked = EntityDataReader.ReadBool(neighbor, Match3Keys.TileLocked)
                    || EntityDataReader.ReadBool(neighbor, Match3Keys.TileBloodstone);
        }

        // Clamp drag range: full 1-cell slide toward an unlocked neighbor; stiff resistance against edge/locked tile.
        var maxPrimary = (!inBounds || neighborLocked) ? cellSize * 0.24f : cellSize * 0.98f;
        var primaryVal = Mathf.Clamp(horizontal ? rawDelta.X : rawDelta.Y, -maxPrimary, maxPrimary);
        var offAxisVal = Mathf.Clamp(horizontal ? rawDelta.Y : rawDelta.X, -cellSize * 0.16f, cellSize * 0.16f) * 0.35f;
        var clampedOffset = horizontal
            ? new Vector2(primaryVal, offAxisVal)
            : new Vector2(offAxisVal, primaryVal);

        _dragCurrentOffset = clampedOffset;

        // Trigger a single tactile clank when pushing firmly against a cursed-locked neighbor.
        if (neighborLocked && neighbor is not null && Mathf.Abs(horizontal ? rawDelta.X : rawDelta.Y) >= cellSize * 0.28f)
        {
            if (!string.Equals(_clankedNeighborName, neighbor.Name, StringComparison.Ordinal))
            {
                TileVisualSyncStrategy.TriggerLockClank(neighbor);
                _clankedNeighborName = neighbor.Name;
            }
        }
        else if (!neighborLocked)
        {
            _clankedNeighborName = null;
        }

        // Live neighbor anticipation: unlocked neighbor yields smoothly in the opposite direction.
        string? neighborName = null;
        var neighborOffset = Vector2.Zero;
        if (neighbor is not null && !neighborLocked)
        {
            neighborName = neighbor.Name;
            var ratio = Mathf.Clamp(Mathf.Abs(primaryVal) / cellSize, 0f, 1f);
            var yieldDist = -Mathf.Sign(primaryVal) * cellSize * (ratio * 0.42f);
            neighborOffset = horizontal ? new Vector2(yieldDist, 0f) : new Vector2(0f, yieldDist);
        }

        TileVisualSyncStrategy.SetActiveDrag(session, dragEntity.Name, clampedOffset, neighborName, neighborOffset);
    }

    private void HandleLeftRelease()
    {
        var draggedName = _dragTileName;
        var moved = _dragMoved;
        var triggered = _dragTriggered;
        var offset = _dragCurrentOffset;

        _dragTileName = null;
        _dragMoved = false;
        _dragTriggered = false;
        _dragCurrentOffset = Vector2.Zero;
        _clankedNeighborName = null;
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        TileVisualSyncStrategy.ClearActiveDrag(session);

        if (!moved || triggered || draggedName is null)
            return;

        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var dragEntity = session?.FindByName(draggedName);
        if (session is null || board is null || dragEntity is null || dragEntity.IsPendingKill)
            return;

        if (!string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
            return;

        var dragMs = (int)Math.Min(60000UL, Time.GetTicksMsec() - _dragStartMsec);
        var cellSize = board.GetData<float>(Match3Keys.BoardCellSize);
        var horizontal = Mathf.Abs(offset.X) >= Mathf.Abs(offset.Y);
        var primary = horizontal ? offset.X : offset.Y;
        if (Mathf.Abs(primary) < cellSize * _dragSwapThresholdCellRatio)
        {
            if (Match3Telemetry.HasListeners)
            {
                Match3Telemetry.Emit("input_drag_cancelled", new Dictionary<string, object?>
                {
                    ["reason"] = "below_threshold",
                    ["drag_ms"] = dragMs
                });
            }

            // Released before swap threshold: gem springs back smoothly to its home cell.
            ClearSelection(session);
            return;
        }

        var dx = horizontal ? (primary > 0f ? 1 : -1) : 0;
        var dy = horizontal ? 0 : (primary > 0f ? 1 : -1);
        var from = new CellPos(dragEntity.GetData<int>(Match3Keys.TileGridX), dragEntity.GetData<int>(Match3Keys.TileGridY));
        var to = new CellPos(from.X + dx, from.Y + dy);

        BoardStateHelper.BuildGrid(board, out var entityMap);
        if (!entityMap.TryGetValue(to, out var target))
        {
            ClearSelection(session);
            return;
        }

        if (EntityDataReader.ReadBool(target, Match3Keys.TileLocked))
        {
            if (Match3Telemetry.HasListeners)
            {
                Match3Telemetry.Emit("input_drag_cancelled", new Dictionary<string, object?>
                {
                    ["reason"] = "target_locked",
                    ["from"] = $"{from.X},{from.Y}",
                    ["to"] = $"{to.X},{to.Y}",
                    ["drag_ms"] = dragMs
                });
            }

            TileVisualSyncStrategy.TriggerLockClank(target);
            ClearSelection(session);
            return;
        }

        ClearSelection(session);
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("input_swap_submitted", new Dictionary<string, object?>
            {
                ["method"] = "drag",
                ["from"] = $"{from.X},{from.Y}",
                ["to"] = $"{to.X},{to.Y}",
                ["drag_ms"] = dragMs
            });
        }

        TrySwap(board, from, to);
    }

    private Vector2? ProjectScreenToBoardPlane(Vector2 screenPos)
    {
        var camera = GetViewport()?.GetCamera3D();
        if (camera is null)
            return null;

        var origin = camera.ProjectRayOrigin(screenPos);
        var dir = camera.ProjectRayNormal(screenPos);
        if (Mathf.Abs(dir.Z) < 0.0001f)
            return null;

        var t = (-0.23f - origin.Z) / dir.Z;
        if (t < 0f)
            return null;

        var hit = origin + dir * t;
        return new Vector2(hit.X, hit.Y);
    }

    private static void TrySwap(ISndEntity board, CellPos a, CellPos b)
    {
        board.InvokeStrategy(
            Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(a.X, a.Y, b.X, b.Y)));
    }

    private void ClearSelection(Origo.Core.Abstractions.Lifecycle.ISessionRun session)
    {
        if (_selectedTileName is null)
            return;
        var prev = session.FindByName(_selectedTileName);
        if (prev is not null && !prev.IsPendingKill)
            prev.SetData(Match3Keys.TileSelected, false);
        _selectedTileName = null;
    }

    private string? RaycastTileEntityName(Vector2 screenPos)
    {
        var viewport = GetViewport();
        var camera = viewport?.GetCamera3D();
        if (camera is null)
            return null;

        var world = camera.GetWorld3D();
        if (world is null)
            return null;

        var origin = camera.ProjectRayOrigin(screenPos);
        var dir = camera.ProjectRayNormal(screenPos);
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + dir * 85f);
        query.CollideWithAreas = true;
        query.CollideWithBodies = false;

        var hit = world.DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0 || !hit.TryGetValue("collider", out var colliderVariant))
            return null;

        if (colliderVariant.AsGodotObject() is Node colliderNode && colliderNode.HasMeta("entity_name"))
            return (string)colliderNode.GetMeta("entity_name");

        return null;
    }
}

file static class EntityDataReader
{
    public static bool ReadBool(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, bool fallback = false) =>
        entity is not null && entity.TryGetData<bool>(key, out var value) ? value : fallback;

    public static string? ReadString(Origo.Core.Abstractions.Entity.ISndEntity? entity, string key, string? fallback = null) =>
        entity is not null && entity.TryGetData<string>(key, out var value) ? value : fallback;
}
