using Origo.Core;

namespace Origo.Match3Demo.Logic;

/// <summary>Canonical entity names, strategy indices, state-machine states, and TypedData keys.</summary>
public static class Match3Keys
{
    public const string DefaultSeed = "match3-2026";
    public const int DefaultWidth = 8;
    public const int DefaultHeight = 8;
    public const int DefaultColorCount = 5;
    public const float DefaultCellSize = 1.15f;
    public const int BloodstoneColor = -2;
    public const int MaxAscensionLevel = 15;

    // Entity names
    public const string BoardEntityName = "board";
    public const string HudEntityName = "score_hud";
    public const string BattleEntityName = "battle";
    public const string TileTemplateKey = "tile_base";
    public const string TileNamePrefix = "tile_";

    // Strategy indices
    public const string BoardControllerStrategy = "match3.board.controller";
    public const string BoardTrySwapActive = "match3.board.try_swap";
    public const string BoardSpawnSpecialActive = "match3.board.spawn_special";
    public const string BoardResetActive = "match3.board.reset";
    public const string BoardDumpActive = "match3.board.dump";

    public const string BattleControllerStrategy = "match3.battle.controller";
    public const string BattleResetActive = "match3.battle.reset";
    public const string BattleStartActive = "match3.battle.start";
    public const string BattleReturnMenuActive = "match3.battle.return_menu";
    public const string BattleTogglePauseActive = "match3.battle.toggle_pause";
    public const string BattleToggleAutoCastActive = "match3.battle.toggle_auto_cast";
    public const string BattleEnterEndlessActive = "match3.battle.enter_endless";
    public const string AugmentPickActive = "match3.augment.pick";
    public const string AugmentRerollActive = "match3.augment.reroll";
    public const string AugmentCastSkillActive = "match3.augment.cast_skill";
    public const string ShopBuyActive = "match3.shop.buy";
    public const string ShopRerollActive = "match3.shop.reroll";
    public const string ShopToggleLockActive = "match3.shop.toggle_lock";
    public const string ShopEvolveActive = "match3.shop.evolve";
    public const string ShopCycleMercWingActive = "match3.shop.cycle_merc_wing";
    public const string ShopNextStageActive = "match3.shop.next_stage";
    public const string BoardApplySkillActive = "match3.board.apply_skill";
    public const string BoardApplyConfigActive = "match3.board.apply_config";

    public const string TileVisualSyncStrategy = "match3.tile.visual_sync";
    public const string SpecialLineHStrategy = "match3.tile.special_line_h";
    public const string SpecialLineVStrategy = "match3.tile.special_line_v";
    public const string SpecialBombStrategy = "match3.tile.special_bomb";
    public const string SpecialColorBombStrategy = "match3.tile.special_color_bomb";

    public const string HudScoreWatcherObserver = "match3.hud.score_watcher";
    public const string HudInitStrategy = "match3.hud.init";

    public const string FlowMachineKey = "match3.flow";
    public const string FlowPushStrategy = "match3.flow.push";
    public const string FlowPopStrategy = "match3.flow.pop";

    // Flow / phase states
    public const string PhaseReady = "ready";
    public const string PhaseSwapping = "swapping";
    public const string PhaseReverting = "reverting";
    public const string PhaseClearing = "clearing";
    public const string PhaseFalling = "falling";
    public const string PhaseShuffling = "shuffling";

    // Board entity data keys
    public const string BoardWidth = "board.width";
    public const string BoardHeight = "board.height";
    public const string BoardColorCount = "board.color_count";
    public const string BoardCellSize = "board.cell_size";
    public const string BoardSeed = "board.seed";
    public const string BoardInitialized = "board.initialized";
    public const string BoardPhase = "board.phase";
    public const string BoardPhaseTimer = "board.phase_timer";
    public const string BoardPhaseDuration = "board.phase_duration";
    public const string BoardScore = "board.score";
    public const string BoardMoves = "board.moves";
    public const string BoardCombo = "board.combo";
    public const string BoardBestCombo = "board.best_combo";
    public const string BoardNextTileId = "board.next_tile_id";
    public const string BoardShuffles = "board.shuffles";
    public const string BoardLastClearCount = "board.last_clear_count";
    public const string BoardLastClearedColors = "board.last_cleared_colors";
    public const string BoardLastClearNormX = "board.last_clear_norm_x";
    public const string BoardLastClearNormY = "board.last_clear_norm_y";
    public const string BoardPerpetualUsed = "board.perpetual_used";
    public const string BoardKillForgeUsed = "board.kill_forge_used";
    public const string BoardLastDispatchedWaveIndex = "board.last_dispatched_wave_index";

    // Transient per-turn board data keys (removed via RemoveData when settled!)
    public const string SwapAx = "board.swap_ax";
    public const string SwapAy = "board.swap_ay";
    public const string SwapBx = "board.swap_bx";
    public const string SwapBy = "board.swap_by";
    public const string SwapEntityA = "board.swap_entity_a";
    public const string SwapEntityB = "board.swap_entity_b";
    public const string PendingClears = "board.pending_clears";
    public const string PendingSpecials = "board.pending_specials";
    public static readonly DataKey<ClearWaveList> BoardClearWavesKey = new("board.clear_waves");
    public const string BoardClearWaveIndex = "board.clear_wave_index";
    public const string BoardClearWaveSeq = "board.clear_wave_seq";
    public const string BoardGemEventsJson = "board.gem_events_json";
    public const string BoardGemEventSeq = "board.gem_event_seq";
    public const string BoardVisualBarrierEnabled = "board.visual_barrier_enabled";
    public const string BoardVisualBusy = "board.visual_busy";
    public const string BattleVisualBusy = "battle.visual_busy";
    public const string BoardFallSettled = "board.fall_settled";

    // Tile entity data keys
    public const string TileKind = "tile.kind";
    public const string TileGridX = "tile.grid_x";
    public const string TileGridY = "tile.grid_y";
    public const string TileFromX = "tile.from_x";
    public const string TileFromY = "tile.from_y";
    public const string TileColor = "tile.color";
    public const string TileSpecial = "tile.special";
    public const string TileSelected = "tile.selected";
    public const string TileClearing = "tile.clearing";
    public const string TileCleared = "tile.cleared";
    public const string TileLocked = "tile.locked";
    public const string TileLockLayers = "tile.lock_layers";
    public const string TileBloodstone = "tile.bloodstone";

    // HUD observer entity data keys
    public const string HudObservedScore = "hud.score";
    public const string HudObservedMoves = "hud.moves";
    public const string HudObservedCombo = "hud.combo";
    public const string HudBestCombo = "hud.best_combo";
    public const string HudLastScoreDelta = "hud.last_delta";
    public const string HudUpdateCount = "hud.update_count";

    // Battle entity data keys (Peglin-style side arena)
    public const string BattleEnemiesJson = "battle.enemies_json";
    public const string BattleKills = "battle.kills";
    public const string BattleWave = "battle.wave";
    public const string BattleNextEnemyId = "battle.next_enemy_id";
    public const string BattleSpawnTimer = "battle.spawn_timer";
    public const string BattleLastBoardScore = "battle.last_board_score";
    public const string BattleTotalDamage = "battle.total_damage";
    public const string BattleLastAttackDamage = "battle.last_attack_damage";
    public const string BattleLastAttackSeq = "battle.last_attack_seq";
    public const string BattleLastAttackTargetId = "battle.last_attack_target_id";
    public const string BattleGameOver = "battle.game_over";
    public const string BattleVictory = "battle.victory";
    public const string BattleEndless = "battle.endless";
    public const string BattleLastBossWave = "battle.last_boss_wave";
    public const string BattleStarted = "battle.started";
    public const string BattlePaused = "battle.paused";
    public const string BattleAutoCastSkills = "battle.auto_cast_skills";
    public const string BattleMeteorCounter = "battle.meteor_counter";
    public const string BattleMeteorSeq = "battle.meteor_seq";
    public const string BattleCurseCastSeq = "battle.curse_cast_seq";
    public const string BattleSanctumHp = "battle.sanctum_hp";
    public const string BattleSanctumMaxHp = "battle.sanctum_max_hp";
    public const string BattleSanctumHitSeq = "battle.sanctum_hit_seq";
    public const string BattleStage = "battle.stage";
    public const string BattleStageKills = "battle.stage_kills";
    public const string BattleStageQuota = "battle.stage_quota";
    public const string BattleStageSpawned = "battle.stage_spawned";
    public const string BattleStageStartScore = "battle.stage_start_score";
    public const string BattleStageTookHit = "battle.stage_took_hit";
    public const string BattleStageBossSpawned = "battle.stage_boss_spawned";
    public const string BattleStageClearPending = "battle.stage_clear_pending";
    public const string BattleGold = "battle.gold";
    public const string BattleShopOpen = "battle.shop_open";
    public static readonly DataKey<ShopOfferList> BattleShopOffersKey = new("battle.shop_offers");
    public const string BattleShopRerollCost = "battle.shop_reroll_cost";
    public const string BattleShopFreeRerolls = "battle.shop_free_rerolls";
    public static readonly DataKey<StageRewardSummary> BattleLastRewardKey = new("battle.last_reward");
    public static readonly DataKey<OwnedWeaponList> BattleWeaponsKey = new("battle.weapons");
    public static readonly DataKey<StringIdList> BattleAccessoriesKey = new("battle.accessories");
    public const string BattleMercenariesJson = "battle.mercenaries_json";
    public const string BattleVfxEventsJson = "battle.vfx_events_json";
    public const string BattleVfxSeq = "battle.vfx_seq";
    public const string BattleLonginusCounter = "battle.longinus_counter";
    public const string BattleEclipseTimer = "battle.eclipse_timer";
    public const string BattleAscension = "battle.ascension";
    public const string BattleStageBloodstonesSpawned = "battle.stage_bloodstones_spawned";
    public const string BattleStageEncoreSpawned = "battle.stage_encore_spawned";
    public const string BattleBossPhase2Seq = "battle.boss_phase2_seq";
    public const string BattleStageTopazGoldEarned = "battle.stage_topaz_gold";
    public const string BattleStageScytheHeals = "battle.stage_scythe_heals";
    public const string BattleScrollsBought = "battle.scrolls_bought";
    public const string BattleStageScrollBought = "battle.stage_scroll_bought";
    public const string BattleLayerMercMask = "battle.layer_merc_mask";

    // Hextech-style 3-choose-1 (or 4-choose-1) augment & active skill keys (persisted on 'battle')
    public static readonly DataKey<StringIdList> AugmentsOwnedKey = new("augment.owned");
    public static readonly DataKey<StringIdList> AugmentsPendingChoicesKey = new("augment.pending_choices");
    public const string AugmentsSlotRerollsJson = "augment.slot_rerolls_json";
    public const string AugmentsDraftCount = "augment.draft_count";
    public const string AugmentsRerollsLeft = "augment.rerolls_left";
    public const string AugmentsFreezeTimer = "augment.freeze_timer";
    public const string AugmentsFreezeDamageMult = "augment.freeze_damage_mult";
    public const string AugmentsLastStandUsed = "augment.last_stand_used";
    public const string AugmentsActiveSkillsJson = "augment.active_skills_json";
    public const string AugmentsMovesSinceColorBomb = "augment.moves_since_color_bomb";
    public const string AugmentsDraftSeedCounter = "augment.draft_seed_counter";
    public const string AugmentsPendingAfterShop = "augment.pending_after_shop";

    // Battle tuning constants (2D plane + 3-Chapter 9-Stage campaign)
    public const float BattleHeroContactDistance = 1.15f;
    public const int BattleMaxConcurrentEnemies = 72;
    public const int BattleCampaignMaxStage = 9;
    public const int BattleDefaultSanctumHp = 5;

    // Session blackboard keys
    public const string RngState0 = "match3.rng.s0";
    public const string RngState1 = "match3.rng.s1";
    public const string FlowStateKey = "match3.flow.state";

    // System blackboard keys (persisted across all saves)
    public const string SystemLangKey = "match3.lang";
    public const string SystemAscensionKey = "match3.ascension";
    public const string SystemOnboardingDismissedKey = "match3.onboarding_dismissed";
    public const string SystemHighestClearedAscensionKey = "match3.highest_cleared_ascension";

    // Animation durations (seconds)
    public const float SwapDuration = 0.16f;
    public const float RevertDuration = 0.16f;
    public const float ClearDuration = 0.30f;
    public const float FallDuration = 0.24f;
    public const float ShuffleDuration = 0.28f;

    /// <summary>Returns the special-tile marker strategy index for a <see cref="SpecialKind" />, or null for normal tiles.</summary>
    public static string? SpecialStrategyFor(SpecialKind kind) => kind switch
    {
        SpecialKind.LineH => SpecialLineHStrategy,
        SpecialKind.LineV => SpecialLineVStrategy,
        SpecialKind.Bomb3x3 => SpecialBombStrategy,
        SpecialKind.ColorBomb => SpecialColorBombStrategy,
        _ => null
    };

    /// <summary>Converts grid coordinates to centered 3D XY world coordinates (Y up).</summary>
    public static (float WorldX, float WorldY) GridToWorldXY(int gridX, int gridY, int width, int height, float cellSize)
    {
        var worldX = (gridX - (width - 1) * 0.5f) * cellSize;
        var worldY = (gridY - (height - 1) * 0.5f) * cellSize;
        return (worldX, worldY);
    }
}
