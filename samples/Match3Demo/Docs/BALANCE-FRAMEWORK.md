# Match3Demo Balance Architecture & Headless Verification Gates

This document records the quantitative mathematical balance invariants enforced
by `Origo.Match3Demo.Logic` (`Match3Balance.cs`) and continuously verified by
`Origo.Match3Demo.Logic.Tests` (`BalanceRegressionTests.cs` and
`BalancePersonaGateTests.cs`).

## Five Core Invariants

1. **I1 — Subcritical Cascade Damping ($m_{\text{eff}} \le 0.85$)**:
   - Natural special-tile spawn chance decays exponentially with cascade depth
     (`Match3Balance.ComputeNaturalSpecialChance`), and incidental auto-cascades
     stop forging fresh special tiles at `combo >= 4` (`AllowCascadeSpecialForging`,
     `Allow2x2ForCombo`, `AllowKillForgeForCombo`).
   - `overkill_detonate` (Volatile Harvest) forges at most 1 Line special per
     player move, and `combo_perpetual` forges 1 special once per move at
     `combo >= 4`.
   - `GravityAndShuffle.ComputeGravity` enables anti-run top-refill damping once
     `combo >= 6` (`ShouldDampCascadeRefills`) so even 10x10 4-color boards
     settle crisply without runaway 20-step tails.
   - Combo score uses logarithmic scaling (`ComputeLogComboScore`:
     $1 + 0.65 \ln(c)$) instead of quadratic $D^2$ explosion, and
     `color_reduce_4` is tiered as **Prismatic**.

2. **I2 — Cascade-Layer Trigger Normalization**:
   - Sequential BFS clear waves still play one-by-one with synchronized Hero
     primary bolts, while owned weapons, `LonginusCounter`, and
     `ApplyGreenDyeResonance` fire once per cascade layer (`waveIndex == 0`),
     attenuated by `ComputeCascadeLayerWeight(combo)` $= 1 / (1 + 0.35(c-1))$.
   - Each mercenary triggers at most once per cascade layer via
     `BattleLayerMercMask`. On 4-color boards, `combo >= 3` or `clearCount >= 4`
     activates both full-squad synergy burst and `blood_scythe` affinity.
   - Evolved `blood_scythe` Sanctum Shield restoration is capped at 1 per stage.

3. **I3 — Three-Bucket Damage, Boss Leaky-Bucket DPS Cap & CC Resilience**:
   - `ComputeThreeBucketDamageMultiplier` groups bonuses into three clear
     multiplicative buckets (Base Offense × Board/Conditional × Critical).
   - `AugmentsFreezeDamageMult` resets to `1.0f` when `AugmentsFreezeTimer`
     expires.
   - `combo_time_dilation` slows enemies by 75% (`0.25x` speed) during clearing
     and falling instead of a 100% stall, and Bosses retain partial movement
     speed during freeze effects (`BossFreezeSpeedFactor` / `BossStasisSpeedFactor`).
   - `BattleRules.TickBossDpsBuckets` and `CompressBossBurstDamage` enforce a
     rolling leaky-bucket Boss DPS soft-cap (full throughput up to 14%/12% of
     Boss Max HP per second; square-root compression beyond).
   - `Match3Balance.ComputeEffectiveKnockback` enforces Boss (88%) and Elite
     (62%) knockback resistance, per-hit Boss stagger cap (`0.45`), progressive
     knockback adaptation (diminishing returns on repeated knockbacks for all
     tiers, including Boss poise immunity under spam), and strict in-arena
     knockback clamping (`BossMaxKnockbackRadius` / `MaxKnockbackRadius`).

4. **I4 — Smooth Threat Curves, Weapon/Mercenary Parity & Blood-Moon Ascension (A0–A15)**:
   - Cumulative 16-tier Blood-Moon Ascension (`AscensionProfile`, `A0`–`A15`,
     persisted via `SystemAscensionKey` with highest-conquered seal tracking in
     `SystemHighestClearedAscensionKey`) layers Slay-the-Spire-style mechanic
     modifiers on top of gentle numerical scaling (`A0` baseline → `A15` +48%
     enemy HP / +53% Boss HP):
     - `A1` Rising Horde (earlier/denser Elites), `A2` Dimmed Sanctum (Max HP
       5 → 4), `A3` Spreading Curses (Max Locks +2, 2 pre-locked tiles from
       Stage 2+), `A4` Greedy Black Market (+15% shop prices, 8g base reroll),
       `A5` Crimson Tide (faster/larger packs), `A6` Iron Poise (78% Elite KB
       resistance + 1.6s `-40%` post-knockback armor), `A7` Eclipse Tithe
       (halved No-Hit gold, 1 shared draft reroll pool), `A8` Double-Sealed
       Curses (2 seal layers requiring crack → purify), `A9` Blood-Pact
       Evolution (Lv.5 evolve / Lv.4 w/ Smith + 15% execute below 30% HP),
       `A10` Bloodstone Corruption (unswappable Bloodstone obstacles shattering
       for `+3g` & `-1.5s` active skill CD), `A11` Scarlet Frenzy (+45% inner
       ring sprint + `0.11` Boss DPS cap), `A12` Wax-Sealed Shelf (`+4g` bay
       unseal fee), `A13` Chromatic Ward Elites (4-color gem shields taking
       `2.0x` matching break damage + slow), `A14` Cataclysmic Lords (Boss
       Phase-2 mechanics below 55% HP), `A15` Final Blood Eclipse (Stage 9
       Double-Lord Encore Trial, no free stage-clear heal).
   - `Match3Balance.BattlefieldTempoScale` (`0.68f`) moderates enemy movement
     speed across all tiers (paired with wider wave spawn and curse intervals
     and calmer visual gait/projectile cadences) so Match-3 cascades leave
     generous tactical reaction space, while Hero (`ScoreDeltaToDamage`),
     weapon (`WeaponBaseDamageFactor = 0.46f`), and mercenary damage scale
     proportionally to preserve tactical difficulty across A0–A15.
   - Late-game waves ramp into Vampire-Survivors-style 360-degree monster tides
     (`BattleMaxConcurrentEnemies = 72`, Stage 7–9 quotas `108`–`132`, pack
     sizes up to `13+` / `18` in Endless) with crisp fragile Bat-Fiend swarmers
     contrasting against high-HP Elites and Chapter Bosses.
   - `god_eclipse_watch` applies `-18%` slow and a `1.45s` freeze every `14s`;
     4-color boards normalize per-wave damage by `0.76x`; `overkill_detonate`
     has a `55%` forge chance per qualifying kill-move.
   - Base weapons evolve at **Lv.4** (**Lv.3** with `master_smith`) and receive
     boosted upgrade/pair-relic shop weights so super-weapon evolutions are
     achievable without reroll spam.
   - Active skills support **mouse-only play**: Smart Auto-Cast (enabled by
     default, toggleable on the skill bar) plus direct Right-Click instant-cast
     on any board gem.

5. **I5 — Bounded Economy Faucets & Weighted Slot Rerolls**:
   - `topaz_gold` grants `+2g` per yellow-gem cascade layer up to `20g` per stage.
   - Post-stage `ScoreBonus` is bounded by `22 + 3 * stage`.
   - `hextech_scroll` is limited to 1 purchase per shop visit with escalating
     base cost (`34 + 22 * scrollsBought`).
   - `AugmentCatalog.RollReplacementChoice` uses the exact same draft rarity and
     prerequisite-chain weights as `GenerateDraftChoices`.

## Automated Headless CI Gates (`BalancePersonaGateTests`)

Modeled after Holmgård et al. (2019) and Mugrai et al. (2019) Procedural
Personas, the test suite drives the real `OrigoHost` runtime without mocks:

- **G1**: Stress build (10x10, 4-color, 12 cascade augments) keeps
  $m_{\text{eff}} \le 0.85$ and $P(D \ge 15) < 5\%$.
- **G2**: Deadlock shuffle rate under 6 active curse locks stays `< 5%`.
- **G3 / G5 / G6**: Full-campaign simulations of `Casual` (A0 S1–S4+),
  `Baseline` (A0 9-stage victory + bounded gold), `Synergized` (Blood Moon A10
  9-stage victory), and `StressExploit` (bounded gold `<= 1250g` + Dracula TTK
  `>= 2.0s`).
- **G7**: Lv1 weapon Expected Power per Gold (EPG) stays fair across all 6
  weapons ($\text{CV} \le 0.22$, every weapon $\ge 1.20$).

## Behavioral Telemetry & Funnel Analytics

Real player sessions are instrumented end-to-end without violating Origo's
stateless pooled strategy contract:

- **Event Bus & Observational Accumulators (`Match3Telemetry.cs`)**: Pure C#
  bus invoked by `BoardControllerStrategy`, `BattleControllerStrategy`,
  `ShopActiveStrategies`, `Match3InputController`, `ShopBox3DRenderer`, and
  `DiegeticMainMenuController`. Records inputs (`input_tile_select`,
  `input_drag_cancelled`, `input_swap_submitted`, `menu_object_clicked`),
  board pacing (`board_swap_resolved`, `board_cascade_wave`,
  `board_move_settled` with idle think time), combat & threat (`run_start`,
  `battle_attack_volley`, `battle_enemy_breach`, `battle_boss_spawn`,
  `battle_boss_killed`, `battle_curse_cast`, `battle_heartbeat` every 1.0s,
  `battle_stage_clear`, `run_end`), and progression choices (`draft_opened`,
  `draft_reroll`, `draft_pick`, `skill_cast`, `shop_buy`, `shop_reroll`,
  `shop_lock`, `shop_evolve`, `shop_exit_next_stage`).
- **JSONL Recorder (`Match3TelemetryRecorder.cs`)**: Automatically streams
  flushed newline-delimited JSON logs to `user://match3_demo_telemetry/` and
  mirrors them into `samples/Match3Demo/.telemetry/` during local play
  (skipped in headless smoke unless `ORIGO_MATCH3_TELEMETRY=1`).
- **Funnel & Balance Analyzer (`samples/Match3Demo/tools/analyze_telemetry.py`)**:
  Zero-dependency Python 3 report generator that auto-discovers recorded logs
  and produces Markdown, JSON, and a dark-gothic interactive HTML dashboard
  with stage survival funnels, pressure/breach rates, Boss TTK, think-time
  histograms, augment/weapon pick rates, economy flow, and automated
  difficulty calibration diagnostics:

```bash
python3 samples/Match3Demo/tools/analyze_telemetry.py
```
