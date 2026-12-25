using System;
using System.Text.Json;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Deterministic headless acceptance smoke runner activated when
///     <c>ORIGO_MATCH3_SMOKE=1</c>. Verifies 3D tile spawning, special-tile combo
///     swapping, mid-cascade Save/Load recovery, observer continuity, and exits
///     cleanly with <c>MATCH3_SMOKE_OK</c>.
/// </summary>
public partial class Match3SmokeRunner : Node
{
    private readonly Match3Entry _entry;
    private int _stage;
    private int _frames;

    /// <summary>Creates the smoke runner bound to <paramref name="entry" />.</summary>
    public Match3SmokeRunner(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        _frames++;
        if (_frames > 600)
            Fail("Timed out waiting for smoke test to finish.");

        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted ||
            !_entry.Context.Runtime.IsPersistenceIdle)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        if (session is null || board is null)
            return;

        switch (_stage)
        {
            case 0:
                {
                    // Verify 64 3D tile entities spawned with real Node3D handles.
                    var tileCount = CountLive3DTiles(session);
                    if (tileCount != 64)
                        Fail($"Expected 64 live 3D tiles after bootstrap, found {tileCount}.");

                    // Leave Main Menu and start active gameplay (picking opening Hextech augment).
                    var battle = session.FindByName(Match3Keys.BattleEntityName);
                    battle?.InvokeStrategy(Match3Keys.BattleStartActive);
                    if (battle is not null)
                    {
                        var pending = AugmentCatalog.DeserializeStringList(
                            battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson, out var pendingJson) ? pendingJson : null);
                        if (pending.Count > 0)
                        {
                            battle.InvokeStrategy(Match3Keys.AugmentPickActive,
                                JsonSerializer.Serialize(new AugmentPickRequest(pending[0])));
                        }
                    }

                    // Spawn ColorBomb + Bomb3x3 adjacent and swap them!
                    board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive,
                        JsonSerializer.Serialize(new SpawnSpecialRequest(3, 3, "color_bomb")));
                    board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive,
                        JsonSerializer.Serialize(new SpawnSpecialRequest(3, 4, "bomb_3x3")));
                    var swapRes = board.InvokeStrategy(Match3Keys.BoardTrySwapActive,
                        JsonSerializer.Serialize(new SwapRequest(3, 3, 3, 4)));
                    if (!string.Equals(swapRes?.ToString(), "\"ok\"", StringComparison.Ordinal))
                        Fail($"Swap failed: {swapRes}");
                    _stage = 1;
                    break;
                }
            case 1:
                {
                    // Wait until mid-cascade ('clearing' phase) and save right then!
                    if (string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseClearing, StringComparison.Ordinal))
                    {
                        _entry.Context.Persistence.Save.RequestSaveGame("smoke_mid");
                        _stage = 2;
                    }

                    break;
                }
            case 2:
                {
                    // Wait until mid-cascade save finished, then immediately load it back!
                    _entry.Context.Persistence.Save.RequestLoadGame("smoke_mid");
                    _stage = 3;
                    break;
                }
            case 3:
                {
                    // Loaded back mid-clearing; wait until board settles back to ready!
                    if (string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
                    {
                        var score = board.GetData<int>(Match3Keys.BoardScore);
                        var tiles = CountLive3DTiles(session);
                        var hud = session.FindByName(Match3Keys.HudEntityName);
                        var hudScore = hud is not null && hud.TryGetData<int>(Match3Keys.HudObservedScore, out var obsScore)
                            ? obsScore
                            : -1;

                        if (score <= 0)
                            Fail($"Expected positive score after combo, got {score}.");
                        if (tiles != 64)
                            Fail($"Expected 64 live 3D tiles after refill, got {tiles}.");
                        if (hudScore != score)
                            Fail($"Observer HUD score mismatch: hud={hudScore}, board={score}.");

                        GD.Print($"MATCH3_SMOKE_OK tiles={tiles} score={score} hud_score={hudScore} frames={_frames}");
                        GetTree().Quit(0);
                        _stage = 99;
                    }

                    break;
                }
        }
    }

    private static int CountLive3DTiles(Origo.Core.Abstractions.Lifecycle.ISessionRun session)
    {
        var count = 0;
        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            if (!entity.TryGetData<string>(Match3Keys.TileKind, out var kind) || kind != "tile")
                continue;
            if (entity.GetNodeFromSnd<Node3D>("main") is null)
                continue;
            count++;
        }

        return count;
    }

    private void Fail(string reason)
    {
        GD.PushError($"MATCH3_SMOKE_FAIL: {reason}");
        GetTree().Quit(1);
        _stage = 99;
    }
}
