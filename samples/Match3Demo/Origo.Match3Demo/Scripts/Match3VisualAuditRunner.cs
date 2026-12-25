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
            !_entry.Context.Runtime.IsPersistenceIdle)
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
                // Shot 1: Seated Main Menu at A0 Silver Moon Vigil (0 Orrery pips, silver moon, golden candles)
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 0);
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemHighestClearedAscensionKey, 8);
                battle.SetData(Match3Keys.BattleAscension, 0);
                Match3EffectsController.AuditTransitionOverride = 0f;
                Match3EffectsController.AuditShroudHoverOverride = 0f;
                Match3EffectsController.AuditDangerOverride = null;
                Match3EffectsController.AuditHitFlashOverride = null;
                Match3EffectsController.AuditDispenserColumnsMask = null;
                Match3EffectsController.TargetAscension = 0;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                DiegeticMainMenuController.AuditForceCodexOpen = false;
                DiegeticMainMenuController.HasActiveRun = false;
                _step = 1;
                _waitFrames = 16;
                break;

            case 1:
                SaveShot("01_menu_a0.png");
                // Shot 2: Seated Main Menu at A6 Iron Poise (partial eclipse shadow + bats + 6 lit Orrery pips + amber-crimson candles)
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 6);
                Match3EffectsController.TargetAscension = 6;
                _step = 2;
                _waitFrames = 16;
                break;

            case 2:
                SaveShot("02_menu_a6_eclipse.png");
                // Shot 3: Seated Main Menu at A15 Final Blood Eclipse (Black-Core Eclipse Corona + lightning + red candles + all 15 lit Orrery pips)
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 15);
                Match3EffectsController.TargetAscension = 15;
                _step = 3;
                _waitFrames = 16;
                break;

            case 3:
                SaveShot("03_menu_a15_blood_eclipse.png");
                // Shot 3b: Open 15-Tier Blood Pact Codex over A15 study
                DiegeticMainMenuController.AuditForceCodexOpen = true;
                _step = 31;
                _waitFrames = 10;
                break;

            case 31:
                SaveShot("03b_menu_a15_codex.png");
                DiegeticMainMenuController.AuditForceCodexOpen = false;
                // Restore A0 for seamless cloth-lift transitions & overhead gameplay action
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 0);
                battle.SetData(Match3Keys.BattleAscension, 0);
                Match3EffectsController.TargetAscension = 0;
                DiegeticMainMenuController.HasActiveRun = false;
                battle.InvokeStrategy(Match3Keys.BattleStartActive);
                PickFirstPendingAugment(battle);
                session.FindByName(Match3Keys.HudEntityName)?.SetData(Match3Keys.HudObservedScore, 1280);
                SeedLiveActionBoardAndArena(board, battle);
                // Shot 4: Early velvet shroud peel revealing the sculpted box chest & brass escutcheon
                Match3EffectsController.AuditTransitionOverride = 0.18f;
                _step = 4;
                _waitFrames = 14;
                break;

            case 4:
                SaveShot("04_transition_early_018.png");
                // Shot 5: Mid-arc Bezier camera rise showcasing carved front chest panels, bail pulls & clockwork chute!
                Match3EffectsController.AuditTransitionOverride = 0.40f;
                _step = 5;
                _waitFrames = 14;
                break;

            case 5:
                SaveShot("05_transition_mid_040.png");
                // Shot 6: Settled overhead A0 tabletop gameplay + per-column gold dispenser emergence light (cols 1 & 5)
                Match3EffectsController.AuditTransitionOverride = 1.0f;
                Match3EffectsController.AuditDispenserColumnsMask = (1 << 1) | (1 << 5);
                _step = 6;
                _waitFrames = 18;
                break;

            case 6:
                TriggerLiveCombatVolley(battle);
                _step = 61;
                _waitFrames = 2;
                break;

            case 61:
                SaveShot("06_gameplay_action.png");
                // Shot 6b: A15 Blood Moon Late-Game Horde + Bloodstones + A8 2-Layer Locks + A13 Chromatic Ward Elites
                //          + Per-column crimson chute glow (cols 2 & 6) + Proximity Heavy Eyelids Danger Cue!
                _entry.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, 15);
                battle.SetData(Match3Keys.BattleAscension, 15);
                battle.SetData(Match3Keys.BattleStage, 8);
                battle.SetData(Match3Keys.BattleStageQuota, BattleRules.EnemyQuotaForStage(8));
                battle.SetData(Match3Keys.BattleStageKills, 54);
                battle.SetData(Match3Keys.BattleSanctumMaxHp, 4);
                battle.SetData(Match3Keys.BattleSanctumHp, 3);
                Match3EffectsController.TargetAscension = 15;
                Match3EffectsController.AuditDispenserColumnsMask = (1 << 2) | (1 << 6);
                Match3EffectsController.AuditDangerOverride = 0.36f;
                Match3EffectsController.AuditHitFlashOverride = 0f;
                SeedA15BoardObstacles(session);
                SeedLateGameBloodMoonHorde(battle);
                _step = 615;
                _waitFrames = 14;
                break;

            case 615:
                SaveShot("06a_gameplay_a15_early_eyelids.png");
                Match3EffectsController.AuditDangerOverride = 0.88f;
                Match3EffectsController.AuditHitFlashOverride = 0f;
                _step = 62;
                _waitFrames = 5;
                break;

            case 62:
                SaveShot("06b_gameplay_a15_danger_eyelids.png");
                // Shot 6c: A15 Blood Moon Dual-Contrast Sanctum Hit Flash in live combat (preserve Sanctum HP so Game Over does not intercept!)
                battle.SetData(Match3Keys.BattleGameOver, false);
                battle.SetData(Match3Keys.BattleSanctumHp, 3);
                Match3EffectsController.AuditDangerOverride = 0.55f;
                Match3EffectsController.AuditHitFlashOverride = 0.88f;
                _step = 63;
                _waitFrames = 5;
                break;

            case 63:
                SaveShot("06c_gameplay_a15_damage_flash.png");
                // Shot 7: A15 Augment Draft (shows A7 shared reroll pool label!)
                Match3EffectsController.AuditDangerOverride = null;
                Match3EffectsController.AuditHitFlashOverride = null;
                Match3EffectsController.AuditDispenserColumnsMask = null;
                battle.SetData(Match3Keys.BattleGameOver, false);
                battle.SetData(Match3Keys.BattleSanctumHp, 4);
                battle.SetData(Match3Keys.BattleEnemiesJson, "[]");
                battle.SetData(Match3Keys.AugmentsPendingChoicesJson, AugmentCatalog.SerializeStringList(["sharp_blade", "combo_frost_nova", "god_longinus"]));
                battle.SetData(Match3Keys.AugmentsSlotRerollsJson, AugmentCatalog.SerializeIntList([1, 1, 1]));
                battle.SetData(Match3Keys.AugmentsRerollsLeft, 1);
                _step = 7;
                _waitFrames = 14;
                break;

            case 7:
                SaveShot("07_augment_draft.png");
                PickFirstPendingAugment(battle);
                // Shot 8: Opened 3D Collector's Box Black Market Shop at A15 (showcases A12 Blood-Wax Sealed bay + Lv.5 Forge!)
                battle.SetData(Match3Keys.BattleGold, 85);
                battle.SetData(Match3Keys.BattleWeaponsJson, ArsenalCatalog.SerializeWeapons([
                    new OwnedWeaponState { Id = "silver_crossbow", Level = 5, Evolved = false },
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
                Match3EffectsController.AuditDangerOverride = null;
                Match3EffectsController.AuditHitFlashOverride = null;
                Match3EffectsController.AuditDispenserColumnsMask = null;
                DiegeticMainMenuController.AuditForceScrollsExpanded = false;
                DiegeticMainMenuController.AuditForceCodexOpen = false;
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

    private static void SeedA15BoardObstacles(Origo.Core.Abstractions.Lifecycle.ISessionRun session)
    {
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || !e.Name.StartsWith(Match3Keys.TileNamePrefix, StringComparison.Ordinal))
                continue;
            var gx = e.GetData<int>(Match3Keys.TileGridX);
            var gy = e.GetData<int>(Match3Keys.TileGridY);
            if ((gx == 1 && gy == 6) || (gx == 6 && gy == 2))
            {
                e.SetData(Match3Keys.TileColor, Match3Keys.BloodstoneColor);
                e.SetData(Match3Keys.TileSpecial, (int)SpecialKind.None);
                e.SetData(Match3Keys.TileBloodstone, true);
                e.SetData(Match3Keys.TileLocked, false);
                e.SetData(Match3Keys.TileLockLayers, 0);
            }
            else if (gx == 4 && gy == 6)
            {
                e.SetData(Match3Keys.TileLocked, true);
                e.SetData(Match3Keys.TileLockLayers, 2);
            }
        }
    }

    private static void SeedLateGameBloodMoonHorde(Origo.Core.Abstractions.Entity.ISndEntity battle)
    {
        var horde = new System.Collections.Generic.List<BattleEnemyState>(38);
        var boss = BattleRules.CreateBoss(500, 9, ascension: 15);
        boss.PosX = 4.6f;
        boss.PosY = 0.25f;
        boss.Hp = (int)(boss.MaxHp * 0.72f);
        boss.SyncDistance();
        horde.Add(boss);

        for (var i = 0; i < 36; i++)
        {
            var angle = i * 2.3999632f;
            var ring = 3.15f + (i % 5) * 0.68f;
            var x = MathF.Cos(angle) * ring;
            var y = MathF.Sin(angle) * ring;
            var e = BattleRules.CreateEnemy(600 + i, 8, overrideX: x, overrideY: y, ascension: 15);
            if (i % 4 == 0)
                e.Hp = Math.Max(1, (int)(e.MaxHp * 0.58f));
            horde.Add(e);
        }

        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(horde));
    }

    private static void TriggerLiveCombatVolley(Origo.Core.Abstractions.Entity.ISndEntity battle)
    {
        var atkSeq = (battle.TryGetData<int>(Match3Keys.BattleLastAttackSeq, out var prevAtkSeq) ? prevAtkSeq : 0) + 1;
        battle.SetData(Match3Keys.BattleLastAttackTargetId, 101);
        battle.SetData(Match3Keys.BattleLastAttackDamage, 138);
        battle.SetData(Match3Keys.BattleLastAttackSeq, atkSeq);

        var vfxSeq = (battle.TryGetData<int>(Match3Keys.BattleVfxSeq, out var prevVfxSeq) ? prevVfxSeq : 0) + 1;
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
            battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson, out var pendingJson) ? pendingJson : null);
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
