using System;
using System.IO;
using System.Text.Json;
using Godot;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Env-gated deterministic 8-shot full-scene visual audit capture runner activated only when
///     <c>ORIGO_MATCH3_VISUAL_AUDIT_DIR</c> is set. Captures high-resolution live 3D renders
///     covering every menu state (resting, hover, Blood Moon + scrolls), early &amp; mid cloth-lift
///     transitions, live combat gameplay, Hextech Augment Draft, and the opened 3D Black Market Shop.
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
                // Shot 1: Seated First-Person Main Menu (Normal Silver Moonlight, resting flat shroud — ZERO false hover!)
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.Normal);
                battle.SetData(Match3Keys.BattleDifficulty, (int)BattleDifficulty.Normal);
                Match3EffectsController.AuditTransitionOverride = 0f;
                Match3EffectsController.AuditShroudHoverOverride = 0f;
                Match3EffectsController.BloodMoonMood = false;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                DiegeticMainMenuController.HasActiveRun = false;
                _step = 1;
                _waitFrames = 16;
                break;

            case 1:
                SaveShot("01_menu_normal.png");
                // Shot 2: Seated Main Menu with active shroud hover (front-center arch peel + golden banner glow!)
                Match3EffectsController.AuditShroudHoverOverride = 1.0f;
                _step = 2;
                _waitFrames = 16;
                break;

            case 2:
                SaveShot("02_menu_shroud_hover.png");
                // Shot 3: Seated Main Menu in Blood Moon Eclipse + Hanging 3D Save Scrolls + Museum Crossbow Case (flat resting shroud!)
                Match3EffectsController.AuditShroudHoverOverride = 0f;
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.BloodMoon);
                Match3EffectsController.BloodMoonMood = true;
                DiegeticMainMenuController.AuditForceScrollsExpanded = true;
                DiegeticMainMenuController.HasActiveRun = true;
                _step = 3;
                _waitFrames = 16;
                break;

            case 3:
                SaveShot("03_menu_bloodmoon_scrolls.png");
                // Shot 4: Early Cloth-Lift Transition (t = 0.18) — verifies clean corner clearance, lit wood drawers & smooth prop slide!
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.Normal);
                battle.SetData(Match3Keys.BattleDifficulty, (int)BattleDifficulty.Normal);
                Match3EffectsController.BloodMoonMood = false;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                DiegeticMainMenuController.HasActiveRun = false;
                battle.InvokeStrategy(Match3Keys.BattleStartActive);
                PickFirstPendingAugment(battle);
                Match3EffectsController.AuditTransitionOverride = 0.18f;
                _step = 4;
                _waitFrames = 14;
                break;

            case 4:
                SaveShot("04_transition_early_018.png");
                // Shot 5: Mid Cloth-Lift Transition (t = 0.40) — cloth gliding backward unveiling glittering 3D gems & clean plaza!
                var midEnemies = new System.Collections.Generic.List<BattleEnemyState>
                {
                    BattleRules.CreateEnemy(91, 2, overrideX: 3.1f, overrideY: 1.9f),
                    BattleRules.CreateEnemy(92, 2, overrideX: -2.8f, overrideY: 2.1f),
                    BattleRules.CreateEnemy(93, 2, overrideX: 1.8f, overrideY: -3.2f)
                };
                battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(midEnemies));
                Match3EffectsController.AuditTransitionOverride = 0.40f;
                _step = 5;
                _waitFrames = 14;
                break;

            case 5:
                SaveShot("05_transition_mid_040.png");
                // Shot 6: Settled Overhead Gameplay POV with live enemies, mercenaries, special gems & active combat volley!
                Match3EffectsController.AuditTransitionOverride = 1.0f;
                session.FindByName(Match3Keys.HudEntityName)?.SetData(Match3Keys.HudObservedScore, 1280);
                SeedLiveActionBoardAndArena(board, battle);
                _step = 6;
                _waitFrames = 20;
                break;

            case 6:
                // Fire a genuine live combat volley (Hunter Silver Bolt + Merc Crossbow + Holy Water) 2 frames before capture so bolts are mid-flight!
                TriggerLiveCombatVolley(battle);
                _step = 61;
                _waitFrames = 2;
                break;

            case 61:
                SaveShot("06_gameplay_action.png");
                // Shot 6b: Blood Moon Late-Game Monster Sea + Cold-Silver Contrast Glint + 3D Gem Dispenser Chute
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.BloodMoon);
                battle.SetData(Match3Keys.BattleDifficulty, (int)BattleDifficulty.BloodMoon);
                battle.SetData(Match3Keys.BattleStage, 8);
                battle.SetData(Match3Keys.BattleStageQuota, BattleRules.EnemyQuotaForStage(8));
                battle.SetData(Match3Keys.BattleStageKills, 54);
                Match3EffectsController.BloodMoonMood = true;
                SeedLateGameBloodMoonHorde(battle);
                _step = 62;
                _waitFrames = 14;
                break;

            case 62:
                SaveShot("06b_gameplay_bloodmoon_horde.png");
                // Restore Normal mode for Augment Draft & Shop showcase
                _entry.Context.State.Blackboard.SystemBlackboard.SetValue(Match3Keys.SystemDifficultyKey, (int)BattleDifficulty.Normal);
                battle.SetData(Match3Keys.BattleDifficulty, (int)BattleDifficulty.Normal);
                battle.SetData(Match3Keys.BattleStage, 1);
                Match3EffectsController.BloodMoonMood = false;
                // Shot 7: Hextech Augment 3-Choose-1 Draft overlay over live 3D board (Silver + Gold + Prismatic showcase)
                battle.SetData(Match3Keys.AugmentsPendingChoicesJson, AugmentCatalog.SerializeStringList(["sharp_blade", "combo_frost_nova", "god_longinus"]));
                battle.SetData(Match3Keys.AugmentsSlotRerollsJson, AugmentCatalog.SerializeIntList([1, 1, 1]));
                _step = 7;
                _waitFrames = 14;
                break;

            case 7:
                SaveShot("07_augment_draft.png");
                PickFirstPendingAugment(battle);
                // Shot 8: Fully Opened 3D Collector's Box Black Market Shop (with stocked plaques & ready evolution)
                battle.SetData(Match3Keys.BattleGold, 85);
                battle.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons([
                    new OwnedWeaponState { Id = "silver_crossbow", Level = 4, Evolved = false },
                    new OwnedWeaponState { Id = "blood_scythe", Level = 2, Evolved = false }
                ]));
                battle.SetData(Match3Keys.BattleAccessoriesJson, AugmentCatalog.SerializeStringList(["silver_quiver"]));
                battle.SetData(Match3Keys.BattleShopOpen, true);
                battle.InvokeStrategy(Match3Keys.ShopRerollActive);
                Match3EffectsController.TargetBoxOpen = true;
                _step = 8;
                _waitFrames = 78;
                break;

            case 8:
                SaveShot("08_shop_open.png");
                Match3EffectsController.AuditTransitionOverride = null;
                Match3EffectsController.AuditShroudHoverOverride = null;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                GD.Print($"MATCH3_VISUAL_AUDIT_OK dir={_outDir}");
                GetTree().Quit(0);
                _step = 99;
                break;
        }
    }

    private static void SeedLiveActionBoardAndArena(
        Origo.Core.Abstractions.Entity.ISndEntity board,
        Origo.Core.Abstractions.Entity.ISndEntity battle)
    {
        board.SetData(Match3Keys.BoardScore, 1280);
        board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive, JsonSerializer.Serialize(new SpawnSpecialRequest(2, 5, "line_h")));
        board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive, JsonSerializer.Serialize(new SpawnSpecialRequest(5, 4, "bomb_3x3")));
        board.InvokeStrategy(Match3Keys.BoardSpawnSpecialActive, JsonSerializer.Serialize(new SpawnSpecialRequest(3, 2, "color_bomb")));

        battle.SetData(Match3Keys.BattleMercenariesJson, ArsenalCatalog.SerializeMercenaries([
            new OwnedMercenaryState { Id = "merc_crossbow", Copies = 2, Star = 2, WingSlot = 1 },
            new OwnedMercenaryState { Id = "merc_nun", Copies = 2, Star = 2, WingSlot = -1 },
            new OwnedMercenaryState { Id = "merc_paladin", Copies = 1, Star = 1, WingSlot = 0 }
        ]));

        var demoEnemies = new System.Collections.Generic.List<BattleEnemyState>
        {
            CreateDemoEnemy(101, BattleEnemyKind.Orc, 3.9f, 2.2f, 240, false),
            CreateDemoEnemy(102, BattleEnemyKind.Banshee, -3.7f, 3.0f, 320, true),
            CreateDemoEnemy(103, BattleEnemyKind.Goblin, 3.6f, -3.2f, 160, false),
            CreateDemoEnemy(104, BattleEnemyKind.Golem, -3.6f, -1.6f, 420, true),
            CreateDemoEnemy(105, BattleEnemyKind.Goblin, 0.4f, 4.1f, 160, false),
            CreateDemoEnemy(106, BattleEnemyKind.Orc, 0.4f, -4.4f, 240, false)
        };
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(demoEnemies));
    }

    private static BattleEnemyState CreateDemoEnemy(int id, BattleEnemyKind kind, float x, float y, int maxHp, bool isElite)
    {
        var e = BattleRules.CreateEnemy(id, 4, overrideX: x, overrideY: y);
        e.Kind = kind;
        e.MaxHp = maxHp;
        e.Hp = (int)(maxHp * (id % 2 == 0 ? 0.85f : 0.68f));
        e.IsElite = isElite;
        return e;
    }

    private static void SeedLateGameBloodMoonHorde(Origo.Core.Abstractions.Entity.ISndEntity battle)
    {
        var horde = new System.Collections.Generic.List<BattleEnemyState>(38);
        var boss = BattleRules.CreateBoss(500, 9, BattleDifficulty.BloodMoon);
        boss.PosX = 4.6f;
        boss.PosY = 0.25f;
        boss.Hp = (int)(boss.MaxHp * 0.72f);
        boss.SyncDistance();
        horde.Add(boss);

        for (var i = 0; i < 36; i++)
        {
            var angle = i * 2.3999632f;
            var ring = 2.45f + (i % 5) * 0.72f;
            var x = MathF.Cos(angle) * ring;
            var y = MathF.Sin(angle) * ring;
            var e = BattleRules.CreateEnemy(600 + i, 8, overrideX: x, overrideY: y, difficulty: BattleDifficulty.BloodMoon);
            if (i % 4 == 0)
                e.Hp = Math.Max(1, (int)(e.MaxHp * 0.58f));
            horde.Add(e);
        }

        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(horde));
    }

    private static void TriggerLiveCombatVolley(Origo.Core.Abstractions.Entity.ISndEntity battle)
    {
        var atkSeq = battle.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value + 1;
        battle.SetData(Match3Keys.BattleLastAttackTargetId, 101);
        battle.SetData(Match3Keys.BattleLastAttackDamage, 138);
        battle.SetData(Match3Keys.BattleLastAttackSeq, atkSeq);

        var vfxSeq = battle.TryGetData<int>(Match3Keys.BattleVfxSeq).value + 1;
        var cues = new System.Collections.Generic.List<BattleVfxCue>
        {
            new() { Kind = "silver_crossbow", FromX = 0f, FromY = 0f, ToX = -3.6f, ToY = 2.8f, MercIndex = 0, GemColor = 1 },
            new() { Kind = "holy_water", FromX = 0f, FromY = 0f, ToX = 3.4f, ToY = -3.0f, MercIndex = 1, GemColor = 2 },
            new() { Kind = "sanctum_hammer", FromX = 0f, FromY = 0f, ToX = -3.2f, ToY = -1.6f, MercIndex = 2, GemColor = 3, Evolved = true },
            new() { Kind = "storm_staff", FromX = 0f, FromY = 0f, ToX = 3.8f, ToY = 2.1f, MercIndex = -1, GemColor = 4, Evolved = true }
        };
        battle.SetData(Match3Keys.BattleVfxEventsJson, BattleRules.SerializeVfxCues(cues));
        battle.SetData(Match3Keys.BattleVfxSeq, vfxSeq);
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
