using System;
using System.Text.Json;
using Godot;
using Origo.Core.Abstractions.Entity;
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
    private const float _dragThresholdPx = 26f;

    private readonly Match3Entry _entry;
    private string? _selectedTileName;
    private string? _dragTileName;
    private Vector2 _dragStartPos;
    private bool _dragTriggered;

    /// <summary>The active skill currently awaiting a board-cell click, or null.</summary>
    public string? PendingTargetSkillId { get; private set; }

    /// <summary>Creates the input controller bound to <paramref name="entry" />.</summary>
    public Match3InputController(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <summary>Triggers an equipped active skill by slot index (0=Q, 1=W, 2=E).</summary>
    public void TriggerSkillSlot(int slotIndex)
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || battle is null)
            return;

        if (battle.TryGetData<bool>(Match3Keys.BattleGameOver).value || BoardStateHelper.IsDraftPending(battle))
            return;

        var skills = AugmentCatalog.DeserializeActiveSkills(
            battle.TryGetData<string>(Match3Keys.AugmentsActiveSkillsJson).value);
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

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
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
                case Key.Escape:
                    CancelTargeting();
                    return;
            }
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && mb.Pressed && PendingTargetSkillId is not null)
            {
                CancelTargeting();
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
            (battle.TryGetData<bool>(Match3Keys.BattleGameOver).value || BoardStateHelper.IsDraftPending(battle)))
        {
            PendingTargetSkillId = null;
            return;
        }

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

        _dragTileName = hitName;
        _dragStartPos = screenPos;
        _dragTriggered = false;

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
                    TrySwap(board, posA, posB);
                    return;
                }
            }
        }

        ClearSelection(session);
        _selectedTileName = hitName;
        hitEntity.SetData(Match3Keys.TileSelected, true);
    }

    private void HandleDrag(Vector2 currentPos)
    {
        if (PendingTargetSkillId is not null)
            return;

        var delta = currentPos - _dragStartPos;
        if (delta.Length() < _dragThresholdPx)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var dragEntity = _dragTileName is not null ? session?.FindByName(_dragTileName) : null;
        if (session is null || board is null || dragEntity is null || dragEntity.IsPendingKill)
            return;

        var dx = 0;
        var dy = 0;
        if (Mathf.Abs(delta.X) >= Mathf.Abs(delta.Y))
            dx = delta.X > 0 ? 1 : -1;
        else
            dy = delta.Y < 0 ? 1 : -1;

        var from = new CellPos(dragEntity.GetData<int>(Match3Keys.TileGridX), dragEntity.GetData<int>(Match3Keys.TileGridY));
        var to = new CellPos(from.X + dx, from.Y + dy);

        _dragTriggered = true;
        ClearSelection(session);
        TrySwap(board, from, to);
    }

    private void HandleLeftRelease()
    {
        _dragTileName = null;
        _dragTriggered = false;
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
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + dir * 60f);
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
