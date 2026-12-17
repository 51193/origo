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

4. **I4 — Smooth Threat Curves, Weapon/Mercenary Parity & Difficulty Tiers**:
   - `BattleDifficulty` offers **Normal** (accessible casual Match-3 pacing) and
     **BloodMoon** (+45% enemy HP, +15% speed, +55% Boss HP, max 8 curse locks,
     higher Boss freeze resilience), persisted in `SystemBlackboard`.
   - Stage 2 keeps `PackSize = 2`, starter `silver_crossbow` fires twin silver
     bolts, `whirl_blade` and `sanctum_hammer` honor `alchemy_tar` AoE scaling,
     and Mercenary Copy #3 provides an immediate `2.15x` interim power boost.

5. **I5 — Bounded Economy Faucets & Weighted Slot Rerolls**:
   - `topaz_gold` grants `+2g` per yellow-gem cascade layer up to `20g` per stage.
   - Post-stage `ScoreBonus` is bounded by `22 + 3 * stage`.
   - `hextech_scroll` is limited to 1 purchase per shop visit with escalating
     base cost (`30 + 18 * scrollsBought`).
   - `AugmentCatalog.RollReplacementChoice` uses the exact same draft rarity and
     prerequisite-chain weights as `GenerateDraftChoices`.

## Automated Headless CI Gates (`BalancePersonaGateTests`)

Modeled after Holmgård et al. (2019) and Mugrai et al. (2019) Procedural
Personas, the test suite drives the real `OrigoHost` runtime without mocks:

- **G1**: Stress build (10x10, 4-color, 12 cascade augments) keeps
  $m_{\text{eff}} \le 0.85$ and $P(D \ge 15) < 5\%$.
- **G2**: Deadlock shuffle rate under 6 active curse locks stays `< 5%`.
- **G3 / G5 / G6**: Full-campaign simulations of `Casual` (Normal S1–S4+),
  `Baseline` (Normal 9-stage victory + bounded gold), `Synergized` (Blood Moon
  9-stage victory), and `StressExploit` (bounded gold `<= 1250g` + Dracula TTK
  `>= 2.0s`).
- **G7**: Lv1 weapon Expected Power per Gold (EPG) stays fair across all 6
  weapons ($\text{CV} \le 0.22$, every weapon $\ge 1.65$).
