using System;
using System.IO;
using System.Text.Json;
using Godot;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Env-gated deterministic 5-shot visual audit capture runner activated only when
///     <c>ORIGO_MATCH3_VISUAL_AUDIT_DIR</c> is set. Captures high-resolution live 3D
///     renders of the seated Normal Main Menu, Blood-Moon Menu with fanned save scrolls,
///     mid-cloth-lift camera transition, settled overhead gameplay, and opened 3D shop box.
/// </summary>
public partial class Match3VisualAuditRunner : Node
{
    private readonly Match3Entry _entry;
    private readonly string _outDir;
    private int _step;
    private int _waitFrames = 18;

    /// <summary>Creates the visual audit runner targeting <paramref name="outDir" />.</summary>
    public Match3VisualAuditRunner(Match3Entry entry, string outDir)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(outDir);
        _entry = entry;
        _outDir = outDir;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        Directory.CreateDirectory(_outDir);
        var win = GetWindow();
        if (win is not null)
            win.Size = new Vector2I(1600, 900);
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted ||
            !_entry.Context.Runtime.Deferred.IsPersistenceIdle)
            return;

        if (_waitFrames > 0)
        {
            _waitFrames--;
            return;
        }

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null || battle is null)
            return;

        switch (_step)
        {
            case 0:
                // Shot 1: Seated First-Person Main Menu (Normal Silver Moonlight)
                Match3EffectsController.AuditTransitionOverride = 0f;
                Match3EffectsController.BloodMoonMood = false;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                DiegeticMainMenuController.HasActiveRun = false;
                _step = 1;
                _waitFrames = 14;
                break;

            case 1:
                SaveShot("01_menu_normal.png");
                // Shot 2: Seated Main Menu in Blood Moon Eclipse + Fanned 3D Save Scrolls + Active Resume Silver Bolt
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.BloodMoon);
                Match3EffectsController.BloodMoonMood = true;
                DiegeticMainMenuController.AuditForceScrollsExpanded = true;
                DiegeticMainMenuController.HasActiveRun = true;
                _step = 2;
                _waitFrames = 14;
                break;

            case 2:
                SaveShot("02_menu_bloodmoon_scrolls.png");
                // Shot 3: Mid-transition (34%): billowing crimson velvet cloth peeling dramatically across the gleaming board!
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.Normal);
                Match3EffectsController.BloodMoonMood = false;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                battle.InvokeStrategy(Match3Keys.BattleStartActive);
                PickFirstPendingAugment(battle);
                Match3EffectsController.AuditTransitionOverride = 0.34f;
                _step = 3;
                _waitFrames = 14;
                break;

            case 3:
                SaveShot("03_transition_cloth_lift.png");
                // Shot 4: Settled Overhead Gameplay POV (Normal moonlight, crisp board & Sanctum arena)
                Match3EffectsController.AuditTransitionOverride = 1.0f;
                _step = 4;
                _waitFrames = 16;
                break;

            case 4:
                SaveShot("04_gameplay_overhead.png");
                // Shot 5: Opened 3D Collector's Box Black Market Shop
                battle.SetData(Match3Keys.BattleGold, 45);
                battle.SetData(Match3Keys.BattleShopOpen, true);
                battle.InvokeStrategy(Match3Keys.ShopRerollActive);
                Match3EffectsController.TargetBoxOpen = true;
                _step = 5;
                _waitFrames = 75;
                break;

            case 5:
                SaveShot("05_shop_open.png");
                Match3EffectsController.AuditTransitionOverride = null;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                GD.Print($"MATCH3_VISUAL_AUDIT_OK dir={_outDir}");
                GetTree().Quit(0);
                _step = 99;
                break;
        }
    }

    private static void PickFirstPendingAugment(Origo.Core.Abstractions.Entity.ISndEntity battle)
    {
        var pending = AugmentCatalog.DeserializeStringList(
            battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value);
        if (pending.Count > 0)
        {
            battle.InvokeStrategy(
                Match3Keys.AugmentPickActive,
                JsonSerializer.Serialize(new AugmentPickRequest(pending[0])));
        }
    }

    private void SaveShot(string fileName)
    {
        var tex = GetViewport()?.GetTexture();
        var img = tex?.GetImage();
        if (img is null)
        {
            GD.PushWarning($"[VisualAudit] Failed to grab viewport image for {fileName}");
            return;
        }

        var path = Path.Combine(_outDir, fileName);
        var err = img.SavePng(path);
        GD.Print($"[VisualAudit] Saved {path} ({img.GetWidth()}x{img.GetHeight()}, err={err})");
    }
}
