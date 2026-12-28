using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>JSON payload for picking one Hextech augment from the current draft.</summary>
public sealed record AugmentPickRequest(string AugmentId);

/// <summary>JSON payload for casting an equipped active skill.</summary>
public sealed record CastSkillRequest(string SkillId, int TargetX = -1, int TargetY = -1);

/// <summary>
///     2D Blood-Moon Gothic Cathedral battle orchestration strategy. Drives the 3-chapter
///     9-stage campaign (+ Endless), Sanctum Shield HP, 6 Vampire-Survivors-style weapons
///     and super-weapon evolutions, 4 autonomous Gothic mercenaries, milestone Hextech
///     Augment drafts with per-slot independent rerolls, and post-stage Gold Shop economy.
/// </summary>
[StrategyIndex(Match3Keys.BattleControllerStrategy, Phase = 10)]
public sealed class BattleControllerStrategy : LifecycleStrategyBase
{
    /// <inheritdoc />
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        EnsureBattleServices(entity);

        if (!entity.ContainsData(Match3Keys.BattleEnemiesJson))
            ResetBattleState(entity, ctx, started: false);
        else
            EnsureV2Defaults(entity);
    }

    /// <inheritdoc />
    public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        EnsureBattleServices(entity);
        EnsureV2Defaults(entity);
    }

    /// <inheritdoc />
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!BattleDataReader.ReadBool(entity, Match3Keys.BattleStarted) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattlePaused))
            return;

        if (BattleDataReader.ReadBool(entity, Match3Keys.BattleGameOver) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattleVictory))
            return;

        // Pause battlefield while Hextech Augment draft or Black Market Shop is open.
        if (BoardStateHelper.IsDraftPending(entity))
            return;

        var dt = (float)Math.Clamp(delta, 0.0, 0.1);
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var owned = entity.TryGetData(Match3Keys.AugmentsOwnedKey, out var ownedList) && !ownedList.Items.IsDefault
            ? ownedList.Items
            : [];
        var skills = AugmentCatalog.DeserializeActiveSkills(BattleDataReader.ReadString(entity, Match3Keys.AugmentsActiveSkillsJson));
        var stats = AugmentCatalog.EvaluateStats(owned);
        var weapons = entity.TryGetData(Match3Keys.BattleWeaponsKey, out var weaponList) && !weaponList.Items.IsDefault
            ? weaponList.Items
            : [];
        var accessories = entity.TryGetData(Match3Keys.BattleAccessoriesKey, out var accessoryList) && !accessoryList.Items.IsDefault
            ? accessoryList.Items
            : [];
        var mercs = ArsenalCatalog.DeserializeMercenaries(BattleDataReader.ReadString(entity, Match3Keys.BattleMercenariesJson));

        // Tick active skill cooldowns & freeze timer.
        var skillsDirty = false;
        foreach (var slot in skills)
        {
            if (slot.CooldownRemaining > 0f)
            {
                slot.CooldownRemaining = Math.Max(0f, slot.CooldownRemaining - dt);
                skillsDirty = true;
            }
        }

        var freezeTimer = Math.Max(0f, BattleDataReader.ReadFloat(entity, Match3Keys.AugmentsFreezeTimer) - dt);
        entity.SetData(Match3Keys.AugmentsFreezeTimer, freezeTimer);
        if (freezeTimer <= 0f)
            entity.SetData(Match3Keys.AugmentsFreezeDamageMult, 1f);

        var ascension = Match3Balance.ClampAscension(BattleDataReader.ReadInt(entity, Match3Keys.BattleAscension));
        var ascProfile = Match3Balance.GetProfile(ascension);
        var stageForClock = Math.Max(1, BattleDataReader.ReadInt(entity, Match3Keys.BattleStage));
        var emitHeartbeat = Match3Telemetry.TickBattleClock(dt, stageForClock, ascension, out var stageElapsed);

        var enemies = BattleRules.DeserializeEnemies(BattleDataReader.ReadString(entity, Match3Keys.BattleEnemiesJson));
        BattleRules.TickBossDpsBuckets(enemies, dt);
        var kills = BattleDataReader.ReadInt(entity, Match3Keys.BattleKills);
        var stage = Math.Max(1, BattleDataReader.ReadInt(entity, Match3Keys.BattleStage));
        var stageKills = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageKills);
        var stageQuota = Math.Max(1, BattleDataReader.ReadInt(entity, Match3Keys.BattleStageQuota));
        var stageSpawned = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageSpawned);
        var bossSpawned = BattleDataReader.ReadBool(entity, Match3Keys.BattleStageBossSpawned);
        var nextId = Math.Max(1, BattleDataReader.ReadInt(entity, Match3Keys.BattleNextEnemyId));
        var spawnTimer = BattleDataReader.ReadFloat(entity, Match3Keys.BattleSpawnTimer);
        var lastBoardScore = BattleDataReader.ReadInt(entity, Match3Keys.BattleLastBoardScore);
        var vfxCues = new List<BattleVfxCue>();

        // Accessory passive modifiers
        var accDamageMult = accessories.Contains("silver_quiver") ? 1.20f : 1.0f;
        var accAoeMult = accessories.Contains("alchemy_tar") ? 1.22f : 1.0f;
        var accSpeedMult = accessories.Contains("clockwork_gear") ? 1.18f : 1.0f;
        var accCritBonus = accessories.Contains("lightning_crest") ? 0.14f : 0f;
        var accKnockbackMult = accessories.Contains("forged_anvil") ? 1.30f : 1.0f;

        // 1. Convert Match-3 score increments into multi-weapon 2D attacks!
        var boardScore = BattleDataReader.ReadInt(board, Match3Keys.BoardScore, lastBoardScore);
        if (boardScore < lastBoardScore)
        {
            lastBoardScore = boardScore;
            entity.SetData(Match3Keys.BattleLastBoardScore, lastBoardScore);
        }
        else if (boardScore > lastBoardScore)
        {
            var deltaScore = boardScore - lastBoardScore;
            entity.SetData(Match3Keys.BattleLastBoardScore, boardScore);

            var combo = Math.Max(1, BattleDataReader.ReadInt(board, Match3Keys.BoardCombo, 1));
            var clearCount = Math.Max(3, BattleDataReader.ReadInt(board, Match3Keys.BoardLastClearCount, 3));
            var matchNormX = BattleDataReader.ReadFloat(board, Match3Keys.BoardLastClearNormX, 0f);
            var matchNormY = BattleDataReader.ReadFloat(board, Match3Keys.BoardLastClearNormY, 0f);
            var colorCounts = ParseColorCounts(BattleDataReader.ReadString(board, Match3Keys.BoardLastClearedColors));
            var waveIndex = BattleDataReader.ReadInt(board, Match3Keys.BoardLastDispatchedWaveIndex, 0);
            var isFirstWaveInLayer = waveIndex <= 0;
            var layerWeight = Match3Balance.ComputeCascadeLayerWeight(combo);
            var boardColors = BattleDataReader.ReadInt(board, Match3Keys.BoardColorCount, Match3Keys.DefaultColorCount);
            var fourColorSynergy = boardColors <= 4 && (combo >= 3 || clearCount >= 4);

            if (isFirstWaveInLayer)
                entity.SetData(Match3Keys.BattleLayerMercMask, 0);

            var rawDamage = BattleRules.ScoreDeltaToDamage(deltaScore);
            var freezeDmgMult = BattleDataReader.ReadFloat(entity, Match3Keys.AugmentsFreezeDamageMult);
            var totalCritChance = stats.CritChance + accCritBonus;
            var isCrit = false;
            if (totalCritChance > 0f)
            {
                var roll = BoardRng.NextInt(entity.OwningSession.SessionBlackboard, 1000);
                isCrit = roll < (int)(totalCritChance * 1000f);
            }

            var mult = Match3Balance.ComputeThreeBucketDamageMultiplier(
                stats, accDamageMult, combo, clearCount, freezeTimer, freezeDmgMult,
                redMatched: colorCounts[0] > 0, isCrit);
            if (boardColors <= 4)
                mult *= Match3Balance.FourColorDamageMultiplier;

            if (stats.BlueCooldownReducePerGem > 0f && colorCounts[1] > 0 && skills.Count > 0)
            {
                var reduce = colorCounts[1] * stats.BlueCooldownReducePerGem;
                foreach (var slot in skills)
                    slot.CooldownRemaining = Math.Max(0f, slot.CooldownRemaining - reduce);
                skillsDirty = true;
            }

            var layerMask = BattleDataReader.ReadInt(entity, Match3Keys.BattleLayerMercMask);
            const int topazLayerBit = 1 << 30;
            if (stats.TopazGoldPerClear > 0 && colorCounts[3] > 0 && (layerMask & topazLayerBit) == 0)
            {
                layerMask |= topazLayerBit;
                var stageTopaz = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageTopazGoldEarned);
                var allowance = Math.Max(0, Match3Balance.TopazGoldStageCap - stageTopaz);
                var grant = Math.Min(allowance, stats.TopazGoldPerClear);
                if (grant > 0)
                {
                    entity.SetData(Match3Keys.BattleGold, BattleDataReader.ReadInt(entity, Match3Keys.BattleGold) + grant);
                    entity.SetData(Match3Keys.BattleStageTopazGoldEarned, stageTopaz + grant);
                }
            }

            if (isFirstWaveInLayer && stats.GreenDyeResonance && colorCounts[2] > 0 && board is not null)
                ApplyGreenDyeResonance(board);

            var damage = Math.Max(9, (int)MathF.Round(rawDamage * mult));
            var newKills = 0;
            var weaponsFiredCount = 0;
            var mercsFiredCount = 0;

            // Primary hero silver bolt attack (fires on every wave for crisp sequential impact sync!)
            var dominantColor = FindDominantClearedColor(colorCounts);
            newKills += BattleRules.ApplyDamage(
                enemies, damage, out var targetId, stats.OverflowMultiplier, matchNormX, matchNormY,
                attackColor: dominantColor);

            // I2: Fire owned Vampire-Survivors-style weapons once per cascade layer (attenuated by cascade depth).
            if (isFirstWaveInLayer)
            {
                foreach (var ownedW in weapons)
                {
                    var def = ArsenalCatalog.FindWeapon(ownedW.Id);
                    if (def is null || def.IsPrismaticExclusive || enemies.Count == 0)
                        continue;

                    var hasColorAffinity = (def.AffinityColor >= 0 && def.AffinityColor < colorCounts.Length && colorCounts[def.AffinityColor] > 0)
                        || (def.AffinityColor >= boardColors && fourColorSynergy);
                    var affinityBonus = hasColorAffinity ? 1.35f : 1.0f;
                    var wDmg = Math.Max(6, (int)MathF.Round((def.BaseDamage + (ownedW.Level - 1) * def.DamagePerLevel)
                        * (ownedW.Evolved ? 1.65f : 1.0f) * mult * affinityBonus * Match3Balance.WeaponBaseDamageFactor * layerWeight));
                    var radius = def.AoeRadius * accAoeMult * (ownedW.Evolved ? 1.45f : 1f);
                    var kb = def.Knockback * accKnockbackMult * (ownedW.Evolved ? 1.4f : 1f);

                    weaponsFiredCount++;
                    newKills += FireWeapon(
                        entity, board, enemies, def, ownedW.Evolved, wDmg, radius, kb, vfxCues,
                        ascension, evolvedExecute: ownedW.Evolved && ascProfile.EvolvedExecuteBonus);
                }
            }

            // I2: Gem-Color Mercenary Synergy + Amethyst / 4-Color Full-Squad Burst (at most once per mercenary per layer!).
            if (mercs.Count > 0 && enemies.Count > 0)
            {
                var amethystBurst = colorCounts[4] > 0 || fourColorSynergy;
                for (var mIdx = 0; mIdx < mercs.Count && mIdx < 28; mIdx++)
                {
                    var mercBit = 1 << mIdx;
                    if ((layerMask & mercBit) != 0)
                        continue;

                    var merc = mercs[mIdx];
                    var def = ArsenalCatalog.FindMercenary(merc.Id);
                    if (def is null || enemies.Count == 0)
                        continue;

                    var colorMatched = def.AffinityColor >= 0 && def.AffinityColor < colorCounts.Length && colorCounts[def.AffinityColor] > 0;
                    if (!amethystBurst && !colorMatched)
                        continue;

                    layerMask |= mercBit;
                    mercsFiredCount++;
                    var synergyMult = (amethystBurst ? 1.05f : 0.96f) * layerWeight;
                    var triggerColor = amethystBurst ? 4 : def.AffinityColor;
                    newKills += FireMercenaryAttack(
                        board, enemies, merc, def, mIdx, mercs.Count, stats, accAoeMult, accKnockbackMult,
                        vfxCues, powerMult: synergyMult, gemColor: triggerColor, ascension: ascension);
                }
            }

            entity.SetData(Match3Keys.BattleLayerMercMask, layerMask);

            // Prismatic God-Weapon: Spear of Longinus (counts once per cascade layer to avoid BFS wave spamming!)
            if (isFirstWaveInLayer && stats.HasLonginusSpear && enemies.Count > 0)
            {
                var longinusCnt = BattleDataReader.ReadInt(entity, Match3Keys.BattleLonginusCounter) + 1;
                if (longinusCnt >= 3)
                {
                    longinusCnt = 0;
                    var (cx, cy) = BattleRules.FindDensestCluster(enemies, 2.2f);
                    var spearDmg = Math.Max(24, (int)MathF.Round(102 * mult * layerWeight));
                    newKills += BattleRules.Apply2DPierceRay(
                        enemies, cx, cy, 1.35f, spearDmg, 1.1f * accKnockbackMult,
                        ascension: ascension, attackColor: dominantColor, evolvedExecute: ascProfile.EvolvedExecuteBonus);
                    var len = MathF.Max(0.01f, MathF.Sqrt(cx * cx + cy * cy));
                    vfxCues.Add(new BattleVfxCue
                    {
                        Kind = "longinus",
                        FromX = 0f,
                        FromY = 0f,
                        ToX = (cx / len) * BattleRules.ArenaHalfExtent,
                        ToY = (cy / len) * BattleRules.ArenaHalfExtent,
                        Radius = 1.35f,
                        Evolved = true
                    });
                }

                entity.SetData(Match3Keys.BattleLonginusCounter, longinusCnt);
            }

            // Astral Meteor augment
            if (stats.StarMeteorEnabled)
            {
                var meteorAcc = BattleDataReader.ReadInt(entity, Match3Keys.BattleMeteorCounter) + damage;
                while (meteorAcc >= 900)
                {
                    meteorAcc -= 900;
                    newKills += BattleRules.ApplyAoeDamage(enemies, 140);
                    entity.SetData(Match3Keys.BattleMeteorSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleMeteorSeq) + 1);
                }

                entity.SetData(Match3Keys.BattleMeteorCounter, meteorAcc);
            }

            // I1: Volatile Harvest has a 55% chance to forge at most 1 Line special per qualifying kill-move.
            if (newKills > 0 && stats.KillForgesSpecial && board is not null &&
                Match3Balance.AllowKillForgeForCombo(combo) &&
                !BattleDataReader.ReadBool(board, Match3Keys.BoardKillForgeUsed))
            {
                board.SetData(Match3Keys.BoardKillForgeUsed, true);
                if (BoardRng.NextInt(entity.OwningSession.SessionBlackboard, 100) < Match3Balance.KillForgeSpecialChancePct)
                    ForgeRandomSpecialsOnBoard(board, 1, allowBomb: false);
            }

            if (combo >= 4 && stats.Combo4ForgesSpecials && board is not null &&
                !BattleDataReader.ReadBool(board, Match3Keys.BoardPerpetualUsed))
            {
                board.SetData(Match3Keys.BoardPerpetualUsed, true);
                ForgeRandomSpecialsOnBoard(board, 1, allowBomb: true);
            }

            kills += newKills;
            stageKills += newKills;

            if (damage >= stats.HeavyKnockbackThreshold && stats.HeavyKnockbackDistance > 0f)
                BattleRules.KnockbackClosest(enemies, stats.HeavyKnockbackDistance * accKnockbackMult, ascension);

            if (combo >= 3 && stats.ComboFreezeSeconds > 0f)
            {
                freezeTimer = Math.Max(freezeTimer, stats.ComboFreezeSeconds);
                entity.SetData(Match3Keys.AugmentsFreezeTimer, freezeTimer);
            }

            var totalDamage = BattleDataReader.ReadInt(entity, Match3Keys.BattleTotalDamage) + damage;
            var attackSeq = BattleDataReader.ReadInt(entity, Match3Keys.BattleLastAttackSeq) + 1;
            entity.SetData(Match3Keys.BattleTotalDamage, totalDamage);
            entity.SetData(Match3Keys.BattleLastAttackDamage, damage);
            entity.SetData(Match3Keys.BattleLastAttackSeq, attackSeq);
            entity.SetData(Match3Keys.BattleLastAttackTargetId, targetId);

            if (Match3Telemetry.HasListeners)
            {
                var minDist = enemies.Count > 0 ? float.MaxValue : -1f;
                var totalHpLeft = 0;
                foreach (var e in enemies)
                {
                    if (e.Distance < minDist)
                        minDist = e.Distance;
                    totalHpLeft += e.Hp;
                }

                Match3Telemetry.Emit("battle_attack_volley", new Dictionary<string, object?>
                {
                    ["wave_idx"] = waveIndex,
                    ["combo"] = combo,
                    ["mult"] = Math.Round(mult, 3),
                    ["layer_weight"] = Math.Round(layerWeight, 3),
                    ["hero_dmg"] = damage,
                    ["weapons_fired"] = weaponsFiredCount,
                    ["mercs_fired"] = mercsFiredCount,
                    ["kills"] = newKills,
                    ["enemies_alive"] = enemies.Count,
                    ["min_enemy_dist"] = Math.Round(minDist, 2),
                    ["total_enemy_hp"] = totalHpLeft
                }, stage);
            }
        }

        // 2. Tick baseline autonomous patrol for Gothic Mercenaries on the Sanctum Bastion
        var mercsDirty = false;
        for (var mIdx = 0; mIdx < mercs.Count; mIdx++)
        {
            var merc = mercs[mIdx];
            var def = ArsenalCatalog.FindMercenary(merc.Id);
            if (def is null)
                continue;

            merc.AttackTimer -= dt * 0.78f * stats.MercSpeedMultiplier * accSpeedMult;
            if (merc.AttackTimer <= 0f && enemies.Count > 0)
            {
                merc.AttackTimer = def.AttackInterval;
                var mKills = FireMercenaryAttack(
                    board, enemies, merc, def, mIdx, mercs.Count, stats, accAoeMult, accKnockbackMult,
                    vfxCues, powerMult: 1.0f, gemColor: -1, ascension: ascension);
                kills += mKills;
                stageKills += mKills;
                mercsDirty = true;
            }
            else
            {
                mercsDirty = true;
            }
        }

        if (mercsDirty)
            entity.SetData(Match3Keys.BattleMercenariesJson, ArsenalCatalog.SerializeMercenaries(mercs));

        // 3. Prismatic God-Weapon: Eclipse Watch periodic freeze & shockwave!
        if (stats.HasEclipseWatch)
        {
            var eTimer = BattleDataReader.ReadFloat(entity, Match3Keys.BattleEclipseTimer) + dt;
            if (eTimer >= Match3Balance.EclipseWatchIntervalSeconds)
            {
                eTimer = 0f;
                freezeTimer = Math.Max(freezeTimer, Match3Balance.EclipseWatchFreezeSeconds);
                entity.SetData(Match3Keys.AugmentsFreezeTimer, freezeTimer);
                var eKills = BattleRules.ApplyAoeDamage(enemies, 70);
                kills += eKills;
                stageKills += eKills;
                vfxCues.Add(new BattleVfxCue { Kind = "eclipse_pulse", FromX = 0f, FromY = 0f, ToX = 0f, ToY = 0f, Radius = 5.2f, Evolved = true });
            }

            entity.SetData(Match3Keys.BattleEclipseTimer, eTimer);
        }

        // 4. Advance surviving enemies on 2D plane & resolve Sanctum Shield breaches!
        //    I3: Chrono Cascade applies a 75% time slow (0.25x), and Bosses retain partial freeze resilience.
        var boardPhase = BattleDataReader.ReadString(board, Match3Keys.BoardPhase, Match3Keys.PhaseReady);
        var timeDilated = stats.TimeDilation &&
            (boardPhase == Match3Keys.PhaseClearing || boardPhase == Match3Keys.PhaseFalling);
        var dilationMult = timeDilated ? Match3Balance.TimeDilationEnemySpeedFactor : 1f;
        var isStasisFreeze = freezeTimer > 0f && BattleDataReader.ReadFloat(entity, Match3Keys.AugmentsFreezeDamageMult) > 1.05f;
        var normalSpeedMult = freezeTimer > 0f ? 0f : stats.EnemySpeedMultiplier * dilationMult;
        var bossSpeedMult = freezeTimer > 0f
            ? (isStasisFreeze ? Match3Balance.BossStasisSpeedFactor : ascProfile.BossFreezeSpeedFactor) * stats.EnemySpeedMultiplier * dilationMult
            : stats.EnemySpeedMultiplier * dilationMult;

        if (normalSpeedMult > 0f || bossSpeedMult > 0f)
        {
            var breached = BattleRules.AdvanceEnemies(enemies, dt, normalSpeedMult, bossSpeedMult, scarletFrenzy: ascProfile.ScarletFrenzyNearSanctum);
            if (breached)
            {
                var sanctumHp = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumHp);
                var hpLoss = 0;
                var bossBreached = false;
                for (var i = enemies.Count - 1; i >= 0; i--)
                {
                    if (enemies[i].Distance > Match3Keys.BattleHeroContactDistance)
                        continue;

                    if (enemies[i].IsBoss)
                        bossBreached = true;
                    hpLoss += enemies[i].IsBoss ? 2 : 1;
                    if (enemies[i].IsBoss)
                    {
                        BattleRules.KnockbackAll([enemies[i]], 2.6f, minDistance: 3.4f, isSanctumWard: true);
                    }
                    else
                    {
                        enemies.RemoveAt(i);
                    }
                }

                sanctumHp = Math.Max(0, sanctumHp - hpLoss);
                entity.SetData(Match3Keys.BattleSanctumHp, sanctumHp);
                entity.SetData(Match3Keys.BattleStageTookHit, true);
                entity.SetData(Match3Keys.BattleSanctumHitSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumHitSeq) + 1);

                var lastStandTriggered = false;
                if (sanctumHp <= 0)
                {
                    if (stats.HasLastStand && !BattleDataReader.ReadBool(entity, Match3Keys.AugmentsLastStandUsed))
                    {
                        lastStandTriggered = true;
                        entity.SetData(Match3Keys.AugmentsLastStandUsed, true);
                        entity.SetData(Match3Keys.BattleSanctumHp, 2);
                        sanctumHp = 2;
                        BattleRules.KnockbackAll(enemies, 4.5f, minDistance: 5.0f, isSanctumWard: true);
                        entity.SetData(Match3Keys.AugmentsFreezeTimer, Math.Max(freezeTimer, 2.2f));
                        ctx.Logger.Log(LogLevel.Info, "Match3Battle", "Last Stand triggered! Sanctum restored to 2 HP.");
                    }
                    else
                    {
                        if (Match3Telemetry.HasListeners)
                        {
                            Match3Telemetry.Emit("battle_enemy_breach", new Dictionary<string, object?>
                            {
                                ["hp_loss"] = hpLoss,
                                ["sanctum_hp_after"] = 0,
                                ["boss_breach"] = bossBreached,
                                ["last_stand"] = false
                            }, stage);
                            Match3Telemetry.Emit("run_end", new Dictionary<string, object?>
                            {
                                ["outcome"] = "gameover",
                                ["score"] = boardScore,
                                ["kills"] = kills,
                                ["total_damage"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleTotalDamage),
                                ["sanctum_hp"] = 0,
                                ["gold"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleGold),
                                ["augments_count"] = owned.Length
                            }, stage);
                        }

                        entity.SetData(Match3Keys.BattleGameOver, true);
                        entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
                        ctx.Logger.Log(LogLevel.Info, "Match3Battle", $"Sanctum fell on Stage {stage} (kills={kills}).");
                        return;
                    }
                }
                else
                {
                    // Sanctum Ward Blast knocks remaining enemies back so player has room to recover!
                    BattleRules.KnockbackAll(enemies, 2.8f, minDistance: 3.5f, isSanctumWard: true);
                }

                if (Match3Telemetry.HasListeners)
                {
                    Match3Telemetry.Emit("battle_enemy_breach", new Dictionary<string, object?>
                    {
                        ["hp_loss"] = hpLoss,
                        ["sanctum_hp_after"] = sanctumHp,
                        ["boss_breach"] = bossBreached,
                        ["last_stand"] = lastStandTriggered
                    }, stage);
                }
            }

            // Tick Hex Banshee / Boss curse timers to lock random board gems (only while unfrozen).
            if (freezeTimer <= 0f && board is not null)
            {
                var boardSize = BattleDataReader.ReadInt(board, Match3Keys.BoardWidth);
                var maxLocked = Match3Balance.ComputeMaxLockedTiles(ascension, boardSize > 0 ? boardSize : Match3Keys.DefaultWidth);
                var curseCast = false;
                foreach (var enemy in enemies)
                {
                    if (enemy.CurseTimer <= 0f)
                        continue;
                    enemy.CurseTimer -= dt * dilationMult;
                    if (enemy.CurseTimer <= 0f)
                    {
                        enemy.CurseTimer = (enemy.IsBoss ? 6.6f : 7.6f) * ascProfile.CurseIntervalMultiplier;
                        if (ApplyCurseLockToRandomTile(board, maxLocked, ascProfile.CurseSealLayers))
                            curseCast = true;
                    }
                }

                if (curseCast)
                {
                    entity.SetData(Match3Keys.BattleCurseCastSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleCurseCastSeq) + 1);
                    if (Match3Telemetry.HasListeners)
                        Match3Telemetry.Emit("battle_curse_cast", new Dictionary<string, object?> { ["locked_tiles"] = CountLockedTiles(board) }, stage);
                }
            }
        }

        // 4b. A10: Mid-stage Bloodstone corruption (up to 2 spawns per stage at 25% & 60% kill progress; cap 3 alive).
        if (ascProfile.BloodstoneCorruption && board is not null && stageQuota > 0)
        {
            var bsSpawned = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageBloodstonesSpawned);
            var targetSpawns = (stageKills * 100 >= stageQuota * 60) ? 2 : (stageKills * 100 >= stageQuota * 25 ? 1 : 0);
            if (bsSpawned < targetSpawns && CountBloodstones(board) < 3)
            {
                if (SpawnBloodstoneOnRandomTile(board))
                {
                    entity.SetData(Match3Keys.BattleStageBloodstonesSpawned, bsSpawned + 1);
                    entity.SetData(Match3Keys.BattleCurseCastSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleCurseCastSeq) + 1);
                }
            }
        }

        // 4c. A14: Cataclysmic Chapter Boss Phase-2 signature abilities triggered once below 55% HP!
        if (ascProfile.BossPhase2Abilities)
        {
            var phase2Added = new List<BattleEnemyState>();
            foreach (var boss in enemies)
            {
                if (!boss.IsBoss || boss.Phase2Triggered || boss.Hp <= 0 || boss.Hp * 100 > boss.MaxHp * 55)
                    continue;

                boss.Phase2Triggered = true;
                entity.SetData(Match3Keys.BattleBossPhase2Seq, BattleDataReader.ReadInt(entity, Match3Keys.BattleBossPhase2Seq) + 1);
                vfxCues.Add(new BattleVfxCue { Kind = "boss_phase2", FromX = boss.PosX, FromY = boss.PosY, ToX = 0f, ToY = 0f, Radius = 2.6f, Evolved = true });

                switch (boss.BossVariant)
                {
                    case 1:
                        // Gargoyle King: drops 2 Bloodstones onto board + 4 Bat-Fiend escorts!
                        if (board is not null)
                        {
                            _ = SpawnBloodstoneOnRandomTile(board);
                            _ = SpawnBloodstoneOnRandomTile(board);
                        }
                        for (var k = 0; k < 4; k++)
                            phase2Added.Add(BattleRules.CreateEnemy(nextId++, stage, ascension: ascension, kindOverride: BattleEnemyKind.Goblin));
                        break;

                    case 2:
                        // Crimson Archbishop: summons 2 Hex Banshees + immediate double-sealed Curse Lock!
                        phase2Added.Add(BattleRules.CreateEnemy(nextId++, stage, ascension: ascension, kindOverride: BattleEnemyKind.Banshee));
                        phase2Added.Add(BattleRules.CreateEnemy(nextId++, stage, ascension: ascension, kindOverride: BattleEnemyKind.Banshee));
                        if (board is not null)
                        {
                            var bSize = Math.Max(Match3Keys.DefaultWidth, BattleDataReader.ReadInt(board, Match3Keys.BoardWidth));
                            if (ApplyCurseLockToRandomTile(board, Match3Balance.ComputeMaxLockedTiles(ascension, bSize), ascProfile.CurseSealLayers))
                                entity.SetData(Match3Keys.BattleCurseCastSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleCurseCastSeq) + 1);
                        }
                        break;

                    default:
                        // Lord Dracula: Shadow-Blink to opposite side of arena + Bat-Fiend swarm + instant Curse Lock!
                        boss.PosX = Math.Clamp(-boss.PosX, -BattleRules.BossMaxKnockbackRadius, BattleRules.BossMaxKnockbackRadius);
                        boss.PosY = Math.Clamp(-boss.PosY, -BattleRules.BossMaxKnockbackRadius, BattleRules.BossMaxKnockbackRadius);
                        boss.SyncDistance();
                        for (var k = 0; k < 5; k++)
                            phase2Added.Add(BattleRules.CreateEnemy(nextId++, stage, ascension: ascension, kindOverride: BattleEnemyKind.Goblin));
                        if (board is not null)
                        {
                            var bSize = Math.Max(Match3Keys.DefaultWidth, BattleDataReader.ReadInt(board, Match3Keys.BoardWidth));
                            if (ApplyCurseLockToRandomTile(board, Match3Balance.ComputeMaxLockedTiles(ascension, bSize), ascProfile.CurseSealLayers))
                                entity.SetData(Match3Keys.BattleCurseCastSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleCurseCastSeq) + 1);
                        }
                        break;
                }
            }

            if (phase2Added.Count > 0)
                enemies.AddRange(phase2Added);
        }

        // 5. Spawn 360-degree horde packs for the current stage (+ Chapter Boss & A15 Double-Lord Trial).
        spawnTimer += dt;
        var interval = BattleRules.SpawnIntervalForWave(stage, ascension);
        var minAliveFloor = stage <= 2 ? 2 : Math.Min(12, stage + 2);
        if (stageSpawned < stageQuota && enemies.Count < Match3Keys.BattleMaxConcurrentEnemies &&
            (spawnTimer >= interval || enemies.Count <= minAliveFloor))
        {
            spawnTimer = 0f;
            var packSize = BattleRules.PackSizeForStage(stage, ascension);
            for (var p = 0; p < packSize && stageSpawned < stageQuota && enemies.Count < Match3Keys.BattleMaxConcurrentEnemies; p++)
            {
                enemies.Add(BattleRules.CreateEnemy(nextId++, stage, ascension: ascension));
                stageSpawned++;
            }
        }
        else if (stageSpawned >= stageQuota && BattleRules.IsBossStage(stage) && !bossSpawned && enemies.Count <= 16)
        {
            bossSpawned = true;
            var boss = BattleRules.CreateBoss(nextId++, stage, ascension);
            enemies.Add(boss);
            Match3Telemetry.RecordBossSpawn(stage, boss.BossVariant, boss.MaxHp);
            ctx.Logger.Log(LogLevel.Info, "Match3Battle", $"Chapter Boss descended on Stage {stage} (A{ascension})!");
        }
        else if (ascProfile.FinalDoubleLordTrial &&
                 stage == Match3Keys.BattleCampaignMaxStage &&
                 !BattleDataReader.ReadBool(entity, Match3Keys.BattleEndless) &&
                 stageSpawned >= stageQuota &&
                 bossSpawned &&
                 !BattleDataReader.ReadBool(entity, Match3Keys.BattleStageEncoreSpawned) &&
                 !enemies.Exists(static e => e.IsBoss))
        {
            // A15 Final Blood Eclipse: Double-Lord Endgame Trial (Archbishop + Progenitor Dracula Encore)!
            entity.SetData(Match3Keys.BattleStageEncoreSpawned, true);
            var encoreArch = BattleRules.CreateBoss(nextId++, stage, ascension, variantOverride: 2, isEncore: true, overrideX: -BattleRules.SpawnRingRadius, overrideY: 0.4f);
            var encoreDrac = BattleRules.CreateBoss(nextId++, stage, ascension, variantOverride: 3, isEncore: true, overrideX: BattleRules.SpawnRingRadius, overrideY: -0.4f);
            enemies.Add(encoreArch);
            enemies.Add(encoreDrac);
            vfxCues.Add(new BattleVfxCue { Kind = "boss_phase2", FromX = 0f, FromY = 0f, ToX = 0f, ToY = 0f, Radius = 5.0f, Evolved = true });
            ctx.Logger.Log(LogLevel.Info, "Match3Battle", "A15 Final Blood Eclipse: Double-Lord Progenitor Encore descended!");
        }

        // Detect Boss death for exact TTK telemetry
        Match3Telemetry.CheckBossKilled(stage, enemies.Exists(static e => e.IsBoss));

        // Periodic 1.0s combat threat heartbeat for time-series pressure & min-distance analytics
        if (emitHeartbeat && Match3Telemetry.HasListeners)
        {
            var minDist = enemies.Count > 0 ? float.MaxValue : -1f;
            var totalHp = 0;
            var bossHp = 0;
            foreach (var e in enemies)
            {
                if (e.Distance < minDist)
                    minDist = e.Distance;
                totalHp += e.Hp;
                if (e.IsBoss)
                    bossHp = e.Hp;
            }

            Match3Telemetry.Emit("battle_heartbeat", new Dictionary<string, object?>
            {
                ["stage_elapsed_s"] = Math.Round(stageElapsed, 2),
                ["enemies_alive"] = enemies.Count,
                ["total_enemy_hp"] = totalHp,
                ["min_enemy_dist"] = Math.Round(minDist, 2),
                ["boss_hp"] = bossHp,
                ["freeze_timer"] = Math.Round(freezeTimer, 2),
                ["time_dilated"] = timeDilated,
                ["board_phase"] = boardPhase,
                ["sanctum_hp"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumHp),
                ["sanctum_max_hp"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumMaxHp),
                ["gold"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleGold),
                ["locked_tiles"] = board is not null ? CountLockedTiles(board) : 0
            }, stage);
        }

        // Persist updated combat state & VFX cues
        entity.SetData(Match3Keys.BattleKills, kills);
        entity.SetData(Match3Keys.BattleStageKills, stageKills);
        entity.SetData(Match3Keys.BattleStageSpawned, stageSpawned);
        entity.SetData(Match3Keys.BattleStageBossSpawned, bossSpawned);
        entity.SetData(Match3Keys.BattleNextEnemyId, nextId);
        entity.SetData(Match3Keys.BattleSpawnTimer, spawnTimer);
        entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
        if (skillsDirty)
            entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));
        if (vfxCues.Count > 0)
        {
            entity.SetData(Match3Keys.BattleVfxEventsJson, BattleRules.SerializeVfxCues(vfxCues));
            entity.SetData(Match3Keys.BattleVfxSeq, BattleDataReader.ReadInt(entity, Match3Keys.BattleVfxSeq) + 1);
        }

        // 5b. Mouse-Only Ergonomic Smart Auto-Cast for Active Skills (enabled by default, toggleable via HUD button!)
        var autoCastEnabled = !entity.ContainsData(Match3Keys.BattleAutoCastSkills) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattleAutoCastSkills);
        if (autoCastEnabled && skills.Count > 0 && enemies.Count > 0 &&
            string.Equals(boardPhase, Match3Keys.PhaseReady, StringComparison.Ordinal))
        {
            TryAutoCastReadySkill(entity, board, enemies, skills);
        }

        // 6. Check Stage Clear -> Wait for ALL Match-3 cascades, falling physics, and scoring to settle -> Open Black Market Shop!
        var encoreRequired = ascProfile.FinalDoubleLordTrial && stage == Match3Keys.BattleCampaignMaxStage && !BattleDataReader.ReadBool(entity, Match3Keys.BattleEndless);
        var encoreDone = !encoreRequired || BattleDataReader.ReadBool(entity, Match3Keys.BattleStageEncoreSpawned);
        var stageCleared = stageSpawned >= stageQuota
            && (!BattleRules.IsBossStage(stage) || bossSpawned)
            && encoreDone
            && enemies.Count == 0;
        if (stageCleared)
        {
            var boardBusy = !string.Equals(boardPhase, Match3Keys.PhaseReady, StringComparison.Ordinal)
                || (board is not null && board.TryGetTransient<bool>(Match3Keys.BoardVisualBusy, out var boardVisualBusy) && boardVisualBusy)
                || (board is not null && board.TryGetTransient<bool>(Match3Keys.BattleVisualBusy, out var battleVisualBusy) && battleVisualBusy);
            if (boardBusy)
            {
                entity.SetData(Match3Keys.BattleStageClearPending, true);
                return;
            }

            entity.SetData(Match3Keys.BattleStageClearPending, false);
            var movesNow = BattleDataReader.ReadInt(board, Match3Keys.BoardMoves, 0);
            var (stageDuration, movesInStage) = Match3Telemetry.ConsumeStageClearMetrics(movesNow);

            var endless = BattleDataReader.ReadBool(entity, Match3Keys.BattleEndless);
            if (stage >= Match3Keys.BattleCampaignMaxStage && !endless)
            {
                if (Match3Telemetry.HasListeners)
                {
                    Match3Telemetry.Emit("battle_stage_clear", new Dictionary<string, object?>
                    {
                        ["stage_duration_s"] = Math.Round(stageDuration, 2),
                        ["moves_in_stage"] = movesInStage,
                        ["kills_in_stage"] = stageKills,
                        ["took_hit"] = BattleDataReader.ReadBool(entity, Match3Keys.BattleStageTookHit),
                        ["topaz_gold"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageTopazGoldEarned),
                        ["total_gold"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleGold),
                        ["weapons"] = weapons.Select(static w => $"{w.Id}:L{w.Level}{(w.Evolved ? "E" : string.Empty)}").ToList(),
                        ["accessories"] = accessories,
                        ["mercs"] = mercs.ConvertAll(static m => $"{m.Id}:C{m.Copies}"),
                        ["augments"] = owned
                    }, stage);
                    Match3Telemetry.Emit("run_end", new Dictionary<string, object?>
                    {
                        ["outcome"] = "victory",
                        ["score"] = boardScore,
                        ["kills"] = kills,
                        ["total_damage"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleTotalDamage),
                        ["sanctum_hp"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumHp),
                        ["gold"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleGold),
                        ["augments_count"] = owned.Length
                    }, stage);
                }

                entity.SetData(Match3Keys.BattleVictory, true);
                var highestCleared = ctx.SystemBlackboard.TryGet<int>(Match3Keys.SystemHighestClearedAscensionKey, out var prevClear) ? Math.Max(prevClear, ascension) : ascension;
                ctx.SystemBlackboard.SetValue(Match3Keys.SystemHighestClearedAscensionKey, highestCleared);
                ctx.Logger.Log(LogLevel.Info, "Match3Battle", $"Campaign Victory! Cleared Stage {stage} on A{ascension} (kills={kills}).");
                return;
            }

            OpenPostStageShop(entity, stage, boardScore, stats, owned, skills, accessories, weapons, mercs, stageDuration, movesInStage, stageKills, ascProfile, ctx);
        }
    }

    private static int FireWeapon(
        ISndEntity battle,
        ISndEntity? board,
        List<BattleEnemyState> enemies,
        WeaponDefinition def,
        bool evolved,
        int damage,
        float radius,
        float knockback,
        List<BattleVfxCue> cues,
        int ascension,
        bool evolvedExecute)
    {
        if (enemies.Count == 0 || damage <= 0)
            return 0;

        enemies.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var primary = enemies[0];
        var kills = 0;
        var color = def.AffinityColor >= 0 ? (int?)def.AffinityColor : null;

        switch (def.Id)
        {
            case "silver_crossbow":
                // Nearest-threat defense: fires piercing volley toward closest approaching enemy!
                if (evolved)
                {
                    kills += BattleRules.Apply2DPierceRay(enemies, primary.PosX, primary.PosY, 1.15f, damage, knockback, ascension, color, evolvedExecute);
                    var len = MathF.Max(0.01f, primary.Distance);
                    cues.Add(new BattleVfxCue
                    {
                        Kind = "silver_crossbow",
                        FromX = 0f,
                        FromY = 0f,
                        ToX = (primary.PosX / len) * BattleRules.ArenaHalfExtent,
                        ToY = (primary.PosY / len) * BattleRules.ArenaHalfExtent,
                        Radius = 1.0f,
                        Evolved = true
                    });
                }
                else
                {
                    // I4: Twin silver bolts (closest enemy at 100% + second threat at 75%) so starter crossbow EPG matches AoE weapons!
                    kills += BattleRules.ApplyDamage(enemies, damage, out _, 1f, attackColor: color, evolvedExecute: evolvedExecute);
                    if (enemies.Count > 0)
                    {
                        var secondTarget = enemies.Count > 1 ? enemies[1] : enemies[0];
                        kills += BattleRules.Apply2DAoeDamage(enemies, secondTarget.PosX, secondTarget.PosY, 0.55f, Math.Max(6, (int)MathF.Round(damage * 0.75f)), ascension: ascension, attackColor: color, evolvedExecute: evolvedExecute);
                    }
                    if (knockback > 0f)
                        BattleRules.KnockbackClosest(enemies, knockback * 0.5f, ascension);
                }

                break;

            case "holy_water":
                // Horde-cluster hunter: hurls blessed flame at the densest 2D enemy pack!
                var (hx, hy) = BattleRules.FindDensestCluster(enemies, radius);
                kills += BattleRules.Apply2DAoeDamage(
                    enemies, hx, hy, radius, damage, knockback,
                    slowSeconds: evolved ? 3.0f : 1.8f,
                    burnDps: evolved ? damage * 0.25f : 0f,
                    burnSeconds: evolved ? 3.0f : 0f,
                    ascension: ascension, attackColor: color, evolvedExecute: evolvedExecute);
                cues.Add(new BattleVfxCue { Kind = "holy_water", FromX = 0f, FromY = 0f, ToX = hx, ToY = hy, Radius = radius, Evolved = evolved });
                break;

            case "whirl_blade":
                // 360-degree inner ring slash around the Sanctum (honors alchemy_tar AoE scaling!)
                kills += BattleRules.Apply2DAoeDamage(enemies, 0f, 0f, radius, damage, knockback, ascension: ascension, attackColor: color, evolvedExecute: evolvedExecute);
                cues.Add(new BattleVfxCue { Kind = "whirl_blade", FromX = 0f, FromY = 0f, ToX = 0f, ToY = 0f, Radius = radius, Evolved = evolved });
                break;

            case "storm_staff":
                // 2D cross-arena chain lightning jumping from Sanctum across enemies!
                kills += BattleRules.Apply2DChainLightning(enemies, evolved ? 6 : 3, damage, out var pts, attackColor: color, evolvedExecute: evolvedExecute);
                if (evolved && board is not null)
                    PurifyOneLockedTile(board);
                var prevX = 0f;
                var prevY = 0f;
                foreach (var pt in pts)
                {
                    cues.Add(new BattleVfxCue { Kind = "storm_staff", FromX = prevX, FromY = prevY, ToX = pt.X, ToY = pt.Y, Radius = 0.8f, Evolved = evolved });
                    prevX = pt.X;
                    prevY = pt.Y;
                }
                break;

            case "blood_scythe":
                // Elite/Boss assassin: locks onto the highest-HP threat on the 2D plaza!
                var heavy = BattleRules.FindHighestHpEnemy(enemies) ?? primary;
                kills += BattleRules.Apply2DAoeDamage(enemies, heavy.PosX, heavy.PosY, radius, damage, knockback, ascension: ascension, attackColor: color, evolvedExecute: evolvedExecute);
                if (evolved)
                {
                    var hp = BattleDataReader.ReadInt(battle, Match3Keys.BattleSanctumHp);
                    var maxHp = BattleDataReader.ReadInt(battle, Match3Keys.BattleSanctumMaxHp);
                    var stageHeals = BattleDataReader.ReadInt(battle, Match3Keys.BattleStageScytheHeals);
                    if (hp < maxHp && stageHeals < Match3Balance.MaxBloodScytheHealsPerStage)
                    {
                        battle.SetData(Match3Keys.BattleSanctumHp, Math.Min(maxHp, hp + 1));
                        battle.SetData(Match3Keys.BattleStageScytheHeals, stageHeals + 1);
                    }
                    else
                    {
                        kills += BattleRules.ApplyAoeDamage(enemies, Math.Max(6, damage / 4));
                    }
                }

                cues.Add(new BattleVfxCue { Kind = "blood_scythe", FromX = 0f, FromY = 0f, ToX = heavy.PosX, ToY = heavy.PosY, Radius = radius, Evolved = evolved });
                break;

            case "sanctum_hammer":
                // 360-degree radial earthshatter around the Sanctum (honors alchemy_tar AoE scaling!)
                kills += BattleRules.Apply2DAoeDamage(enemies, 0f, 0f, radius, damage, knockback, slowSeconds: evolved ? 1.5f : 0.6f, ascension: ascension, attackColor: color, evolvedExecute: evolvedExecute);
                cues.Add(new BattleVfxCue { Kind = "sanctum_hammer", FromX = 0f, FromY = 0f, ToX = 0f, ToY = 0f, Radius = radius, Evolved = evolved });
                break;
        }

        return kills;
    }

    /// <summary>
    ///     Executes one mercenary attack with unified Sanctum-center (0,0) defensive/knockback logic
    ///     while emitting per-unit weapon-origin VFX cues and gem-color synergy beams.
    /// </summary>
    private static int FireMercenaryAttack(
        ISndEntity? board,
        List<BattleEnemyState> enemies,
        OwnedMercenaryState merc,
        MercenaryDefinition def,
        int mercIndex,
        int mercCount,
        AugmentBuildStats stats,
        float accAoeMult,
        float accKnockbackMult,
        List<BattleVfxCue> cues,
        float powerMult,
        int gemColor,
        int ascension)
    {
        if (enemies.Count == 0)
            return 0;

        var starMult = ArsenalCatalog.DamageMultiplierForCopies(merc.Copies);
        var mDmg = Math.Max(8, (int)MathF.Round(def.BaseDamage * starMult * stats.MercDamageMultiplier * powerMult));
        var (mx, my) = BattleRules.GetMercenaryPosition(mercIndex, mercCount, merc.WingSlot);
        var radius = def.AoeRadius * accAoeMult * (gemColor >= 0 ? 1.15f : 1.0f);
        var kb = def.Knockback * accKnockbackMult;
        var evolvedFx = merc.Star >= 3 || gemColor == 4;
        var color = def.AffinityColor >= 0 ? (int?)def.AffinityColor : null;

        // Unified center-based targeting so squad defense is 100% consistent regardless of parapet angle.
        enemies.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var closest = enemies[0];
        var kills = 0;

        switch (def.Id)
        {
            case "merc_paladin":
                // Unified 360-degree radial shield-bash knockback centered on the Sanctum (0,0)!
                kills += BattleRules.Apply2DAoeDamage(enemies, 0f, 0f, radius, mDmg, kb, def.SlowSeconds * accAoeMult, ascension: ascension, attackColor: color);
                cues.Add(new BattleVfxCue
                {
                    Kind = def.Id,
                    FromX = 0f,
                    FromY = 0f,
                    ToX = closest.PosX,
                    ToY = closest.PosY,
                    Radius = radius,
                    Evolved = evolvedFx,
                    MercIndex = mercIndex,
                    GemColor = gemColor
                });
                break;

            case "merc_nun":
                // Smart cluster targeting for holy water + curse lock purification!
                var (nx, ny) = BattleRules.FindDensestCluster(enemies, radius);
                kills += BattleRules.Apply2DAoeDamage(enemies, nx, ny, radius, mDmg, kb, def.SlowSeconds * accAoeMult, ascension: ascension, attackColor: color);
                if (def.PurifiesCurse && board is not null)
                    PurifyOneLockedTile(board);
                cues.Add(new BattleVfxCue
                {
                    Kind = def.Id,
                    FromX = mx,
                    FromY = my,
                    ToX = nx,
                    ToY = ny,
                    Radius = radius,
                    Evolved = evolvedFx,
                    MercIndex = mercIndex,
                    GemColor = gemColor
                });
                break;

            case "merc_crossbow":
                // Rapid arbalest shot from crossbowman's hands (3-bolt salvo on Blue/Purple synergy!)
                var shots = gemColor >= 0 ? 3 : 1;
                for (var s = 0; s < shots && enemies.Count > 0; s++)
                {
                    var tgt = enemies[Math.Min(s, enemies.Count - 1)];
                    kills += BattleRules.Apply2DAoeDamage(enemies, tgt.PosX, tgt.PosY, 0.65f, mDmg, kb, ascension: ascension, attackColor: color);
                    cues.Add(new BattleVfxCue
                    {
                        Kind = def.Id,
                        FromX = mx,
                        FromY = my,
                        ToX = tgt.PosX,
                        ToY = tgt.PosY,
                        Radius = 0.65f,
                        Evolved = evolvedFx,
                        MercIndex = mercIndex,
                        GemColor = s == 0 ? gemColor : -1
                    });
                }
                break;

            default:
                // Zealot Whip Hunter: wide silver whip cleave from whip hand toward closest threat
                kills += BattleRules.Apply2DAoeDamage(enemies, closest.PosX, closest.PosY, radius, mDmg, kb, ascension: ascension, attackColor: color);
                cues.Add(new BattleVfxCue
                {
                    Kind = def.Id,
                    FromX = mx,
                    FromY = my,
                    ToX = closest.PosX,
                    ToY = closest.PosY,
                    Radius = radius,
                    Evolved = evolvedFx,
                    MercIndex = mercIndex,
                    GemColor = gemColor
                });
                break;
        }

        return kills;
    }

    private static void OpenPostStageShop(
        ISndEntity entity,
        int clearedStage,
        int boardScore,
        AugmentBuildStats stats,
        IReadOnlyList<string> owned,
        List<ActiveSkillSlotState> skills,
        IReadOnlyList<string> accessories,
        IReadOnlyList<OwnedWeaponState> weapons,
        List<OwnedMercenaryState> mercs,
        float stageDuration,
        int movesInStage,
        int stageKills,
        AscensionProfile ascProfile,
        IStrategyContext ctx)
    {
        var gold = BattleDataReader.ReadInt(entity, Match3Keys.BattleGold);
        var startScore = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageStartScore);
        var tookHit = BattleDataReader.ReadBool(entity, Match3Keys.BattleStageTookHit);

        var reward = new StageRewardSummary
        {
            ClearedStage = clearedStage,
            BaseBounty = 16 + clearedStage * 4,
            ScoreBonus = Match3Balance.ComputeScoreBonus(clearedStage, boardScore - startScore),
            NoHitBonus = tookHit ? 0 : (int)MathF.Round(10f * ascProfile.NoHitBonusMultiplier),
            InterestBonus = Math.Min(stats.InterestCap, gold / 10)
        };

        gold += reward.TotalEarned;
        entity.SetData(Match3Keys.BattleGold, gold);
        entity.SetData(Match3Keys.BattleLastRewardKey, reward);

        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("battle_stage_clear", new Dictionary<string, object?>
            {
                ["stage_duration_s"] = Math.Round(stageDuration, 2),
                ["moves_in_stage"] = movesInStage,
                ["kills_in_stage"] = stageKills,
                ["took_hit"] = tookHit,
                ["base_bounty"] = reward.BaseBounty,
                ["score_bonus"] = reward.ScoreBonus,
                ["no_hit_bonus"] = reward.NoHitBonus,
                ["interest_bonus"] = reward.InterestBonus,
                ["topaz_gold"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleStageTopazGoldEarned),
                ["total_gold"] = gold,
                ["weapons"] = weapons.Select(static w => $"{w.Id}:L{w.Level}{(w.Evolved ? "E" : string.Empty)}").ToList(),
                ["accessories"] = accessories,
                ["mercs"] = mercs.ConvertAll(static m => $"{m.Id}:C{m.Copies}"),
                ["augments"] = owned
            }, clearedStage);
        }

        // Crimson Sanctum Chalice restores +1 Shield on stage clear (disabled at A15 Final Blood Eclipse!).
        if (accessories.Contains("crimson_chalice") && !ascProfile.DisableStageAutoHeal)
        {
            var hp = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumHp);
            var maxHp = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumMaxHp);
            entity.SetData(Match3Keys.BattleSanctumHp, Math.Min(maxHp, hp + 1));
        }

        entity.SetData(Match3Keys.BattleShopOpen, true);
        entity.SetData(Match3Keys.BattleShopRerollCost, ascProfile.ShopBaseRerollCost);
        entity.SetData(Match3Keys.BattleShopFreeRerolls, stats.ShopFreeRerolls);
        entity.SetData(Match3Keys.BattleStageScrollBought, false);
        RollShopShelf(entity, preserveLocked: true);

        // Milestone Hextech Augment Draft after every Chapter Boss (Stages 3, 6, 9, 12...)!
        if (BattleRules.IsBossStage(clearedStage))
            OpenAugmentDraft(entity, owned, skills);

        ctx.Logger.Log(LogLevel.Info, "Match3Battle",
            $"Stage {clearedStage} cleared on A{ascProfile.Ascension}! Earned +{reward.TotalEarned}g (total={gold}g). Shop opened.");
    }

    internal static void RollShopShelf(ISndEntity battle, bool preserveLocked)
    {
        var prev = preserveLocked && battle.TryGetData(Match3Keys.BattleShopOffersKey, out var prevList) && !prevList.Items.IsDefault
            ? prevList.Items
            : [];
        var weapons = battle.TryGetData(Match3Keys.BattleWeaponsKey, out var weaponList) && !weaponList.Items.IsDefault
            ? weaponList.Items
            : [];
        var accessories = battle.TryGetData(Match3Keys.BattleAccessoriesKey, out var accessoryList) && !accessoryList.Items.IsDefault
            ? accessoryList.Items
            : [];
        var mercs = ArsenalCatalog.DeserializeMercenaries(BattleDataReader.ReadString(battle, Match3Keys.BattleMercenariesJson));
        var stats = BoardStateHelper.GetAugmentStats(battle);
        var ascProfile = Match3Balance.GetProfile(BattleDataReader.ReadInt(battle, Match3Keys.BattleAscension));
        var hp = BattleDataReader.ReadInt(battle, Match3Keys.BattleSanctumHp);
        var maxHp = Math.Max(ascProfile.StartingSanctumHp, BattleDataReader.ReadInt(battle, Match3Keys.BattleSanctumMaxHp));
        var bb = battle.OwningSession.SessionBlackboard;

        var scrollsBought = BattleDataReader.ReadInt(battle, Match3Keys.BattleScrollsBought);
        var stageScrollBought = BattleDataReader.ReadBool(battle, Match3Keys.BattleStageScrollBought);

        var rolled = ArsenalCatalog.RollShopOffers(
            prev, weapons, accessories, mercs, stats.MaxMercenaries, hp, maxHp,
            stats.ShopPriceMultiplier * ascProfile.ShopPriceMultiplier, max => BoardRng.NextInt(bb, max),
            scrollsBought, stageScrollBought,
            maxWeaponLevel: ArsenalCatalog.DefaultEvolveLevel + ascProfile.WeaponEvolveLevelBonus,
            sealOneBay: ascProfile.WaxSealedShopBay);
        battle.SetData(Match3Keys.BattleShopOffersKey, new ShopOfferList(rolled));
    }

    internal static void AdvanceToNextStage(ISndEntity battle, IStrategyContext ctx)
    {
        var nextStage = Math.Max(1, BattleDataReader.ReadInt(battle, Match3Keys.BattleStage)) + 1;
        var board = battle.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var boardScore = BattleDataReader.ReadInt(board, Match3Keys.BoardScore, 0);
        var nextId = Math.Max(1, BattleDataReader.ReadInt(battle, Match3Keys.BattleNextEnemyId));
        var ascension = Match3Balance.ClampAscension(BattleDataReader.ReadInt(battle, Match3Keys.BattleAscension));
        var ascProfile = Match3Balance.GetProfile(ascension);

        var initialEnemies = new List<BattleEnemyState>
        {
            BattleRules.CreateEnemy(nextId++, nextStage, ascension: ascension),
            BattleRules.CreateEnemy(nextId++, nextStage, ascension: ascension),
            BattleRules.CreateEnemy(nextId++, nextStage, ascension: ascension)
        };
        battle.SetData(Match3Keys.BattleStage, nextStage);
        battle.SetData(Match3Keys.BattleWave, nextStage);
        battle.SetData(Match3Keys.BattleStageKills, 0);
        battle.SetData(Match3Keys.BattleStageQuota, BattleRules.EnemyQuotaForStage(nextStage));
        battle.SetData(Match3Keys.BattleStageSpawned, initialEnemies.Count);
        battle.SetData(Match3Keys.BattleStageBossSpawned, false);
        battle.SetData(Match3Keys.BattleStageEncoreSpawned, false);
        battle.SetData(Match3Keys.BattleStageBloodstonesSpawned, 0);
        battle.SetData(Match3Keys.BattleStageClearPending, false);
        battle.SetData(Match3Keys.BattleStageStartScore, boardScore);
        battle.SetData(Match3Keys.BattleStageTookHit, false);
        battle.SetData(Match3Keys.BattleStageTopazGoldEarned, 0);
        battle.SetData(Match3Keys.BattleStageScytheHeals, 0);
        battle.SetData(Match3Keys.BattleStageScrollBought, false);
        battle.SetData(Match3Keys.BattleLayerMercMask, 0);
        battle.SetData(Match3Keys.BattleNextEnemyId, nextId);
        battle.SetData(Match3Keys.BattleSpawnTimer, 0f);
        battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(initialEnemies));
        battle.SetData(Match3Keys.BattleShopOpen, false);
        battle.SetData(Match3Keys.BattlePaused, false);
        Match3Telemetry.ResetBoardIdle();

        // A3 Spreading Curses: Stages 2+ open with pre-locked tiles on the board!
        if (ascProfile.OpeningLockedTilesPerStage > 0 && board is not null)
        {
            var boardSize = Math.Max(Match3Keys.DefaultWidth, BattleDataReader.ReadInt(board, Match3Keys.BoardWidth));
            var maxLocked = Match3Balance.ComputeMaxLockedTiles(ascension, boardSize);
            for (var k = 0; k < ascProfile.OpeningLockedTilesPerStage; k++)
                _ = ApplyCurseLockToRandomTile(board, maxLocked, ascProfile.CurseSealLayers);
        }

        ctx.Logger.Log(LogLevel.Info, "Match3Battle", $"Entered Stage {nextStage} on A{ascension} (quota={BattleRules.EnemyQuotaForStage(nextStage)}).");
    }

    internal static void OpenAugmentDraft(
        ISndEntity battle,
        IReadOnlyList<string> owned,
        List<ActiveSkillSlotState> skills)
    {
        var draftCount = BattleDataReader.ReadInt(battle, Match3Keys.AugmentsDraftCount);
        var seedCounter = BattleDataReader.ReadInt(battle, Match3Keys.AugmentsDraftSeedCounter) + 1;
        battle.SetData(Match3Keys.AugmentsDraftSeedCounter, seedCounter);

        var stats = AugmentCatalog.EvaluateStats(owned);
        var ascProfile = Match3Balance.GetProfile(BattleDataReader.ReadInt(battle, Match3Keys.BattleAscension));
        var bb = battle.OwningSession.SessionBlackboard;
        var choices = AugmentCatalog.GenerateDraftChoices(owned, skills, draftCount, max => BoardRng.NextInt(bb, max), stats.DraftChoiceCount);

        // A0..A6: independent per-slot rerolls; A7+ Eclipse Tithe: shared 1-reroll pool (scaled by reroll augments).
        var slotRerolls = new List<int>(choices.Count);
        var totalRerolls = ascProfile.SharedDraftReroll
            ? Math.Max(1, stats.SlotRerollsPerDraft)
            : stats.SlotRerollsPerDraft * choices.Count;
        for (var i = 0; i < choices.Count; i++)
            slotRerolls.Add(ascProfile.SharedDraftReroll ? totalRerolls : stats.SlotRerollsPerDraft);

        battle.SetData(Match3Keys.AugmentsPendingChoicesKey, new StringIdList([.. choices]));
        battle.SetData(Match3Keys.AugmentsSlotRerollsJson, AugmentCatalog.SerializeIntList(slotRerolls));
        battle.SetData(Match3Keys.AugmentsRerollsLeft, totalRerolls);

        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("draft_opened", new Dictionary<string, object?>
            {
                ["draft_num"] = draftCount,
                ["offered_ids"] = choices,
                ["rerolls_per_slot"] = stats.SlotRerollsPerDraft,
                ["shared_pool"] = ascProfile.SharedDraftReroll
            });
        }
    }

    internal static void ResetBattleState(ISndEntity entity, IStrategyContext ctx, bool started)
    {
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var boardScore = BattleDataReader.ReadInt(board, Match3Keys.BoardScore, 0);
        var ascension = ctx.SystemBlackboard.TryGet<int>(Match3Keys.SystemAscensionKey, out var savedAsc)
            ? Match3Balance.ClampAscension(savedAsc)
            : Match3Balance.ClampAscension(BattleDataReader.ReadInt(entity, Match3Keys.BattleAscension));
        var ascProfile = Match3Balance.GetProfile(ascension);

        var initialEnemies = new List<BattleEnemyState>
        {
            BattleRules.CreateEnemy(id: 1, stage: 1, ascension: ascension),
            BattleRules.CreateEnemy(id: 2, stage: 1, ascension: ascension),
            BattleRules.CreateEnemy(id: 3, stage: 1, ascension: ascension)
        };
        var starterWeapons = new OwnedWeaponList([new OwnedWeaponState { Id = "silver_crossbow", Level = 1, Evolved = false }]);

        entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(initialEnemies));
        entity.SetData(Match3Keys.BattleKills, 0);
        entity.SetData(Match3Keys.BattleWave, 1);
        entity.SetData(Match3Keys.BattleStage, 1);
        entity.SetData(Match3Keys.BattleStageKills, 0);
        entity.SetData(Match3Keys.BattleStageQuota, BattleRules.EnemyQuotaForStage(1));
        entity.SetData(Match3Keys.BattleStageSpawned, initialEnemies.Count);
        entity.SetData(Match3Keys.BattleStageBossSpawned, false);
        entity.SetData(Match3Keys.BattleStageEncoreSpawned, false);
        entity.SetData(Match3Keys.BattleStageBloodstonesSpawned, 0);
        entity.SetData(Match3Keys.BattleBossPhase2Seq, 0);
        entity.SetData(Match3Keys.BattleStageClearPending, false);
        entity.SetData(Match3Keys.BattleStageStartScore, boardScore);
        entity.SetData(Match3Keys.BattleStageTookHit, false);
        entity.SetData(Match3Keys.BattleNextEnemyId, 4);
        entity.SetData(Match3Keys.BattleSpawnTimer, 0f);
        entity.SetData(Match3Keys.BattleLastBoardScore, boardScore);
        entity.SetData(Match3Keys.BattleTotalDamage, 0);
        entity.SetData(Match3Keys.BattleLastAttackDamage, 0);
        entity.SetData(Match3Keys.BattleLastAttackSeq, 0);
        entity.SetData(Match3Keys.BattleLastAttackTargetId, -1);
        entity.SetData(Match3Keys.BattleGameOver, false);
        entity.SetData(Match3Keys.BattleVictory, false);
        entity.SetData(Match3Keys.BattleEndless, false);
        entity.SetData(Match3Keys.BattleLastBossWave, 0);
        entity.SetData(Match3Keys.BattleStarted, started);
        entity.SetData(Match3Keys.BattleMeteorCounter, 0);
        entity.SetData(Match3Keys.BattleMeteorSeq, 0);
        entity.SetData(Match3Keys.BattleCurseCastSeq, 0);
        entity.SetData(Match3Keys.BattleSanctumHp, ascProfile.StartingSanctumHp);
        entity.SetData(Match3Keys.BattleSanctumMaxHp, ascProfile.StartingSanctumHp);
        entity.SetData(Match3Keys.BattleSanctumHitSeq, 0);
        entity.SetData(Match3Keys.BattleGold, 15);
        entity.SetData(Match3Keys.BattleShopOpen, false);
        entity.SetData(Match3Keys.BattleShopOffersKey, ShopOfferList.Empty);
        entity.SetData(Match3Keys.BattleShopRerollCost, ascProfile.ShopBaseRerollCost);
        entity.SetData(Match3Keys.BattleShopFreeRerolls, 0);
        entity.RemoveData(Match3Keys.BattleLastRewardKey);
        entity.SetData(Match3Keys.BattleWeaponsKey, starterWeapons);
        entity.SetData(Match3Keys.BattleAccessoriesKey, StringIdList.Empty);
        entity.SetData(Match3Keys.BattleMercenariesJson, "[]");
        entity.SetData(Match3Keys.BattleVfxEventsJson, "[]");
        entity.SetData(Match3Keys.BattleVfxSeq, 0);
        entity.SetData(Match3Keys.BattleLonginusCounter, 0);
        entity.SetData(Match3Keys.BattleEclipseTimer, 0f);
        entity.SetData(Match3Keys.BattleAscension, ascension);
        entity.SetData(Match3Keys.BattleStageTopazGoldEarned, 0);
        entity.SetData(Match3Keys.BattleStageScytheHeals, 0);
        entity.SetData(Match3Keys.BattleScrollsBought, 0);
        entity.SetData(Match3Keys.BattleStageScrollBought, false);
        entity.SetData(Match3Keys.BattleLayerMercMask, 0);

        entity.SetData(Match3Keys.AugmentsOwnedKey, StringIdList.Empty);
        entity.SetData(Match3Keys.AugmentsPendingChoicesKey, StringIdList.Empty);
        entity.SetData(Match3Keys.AugmentsSlotRerollsJson, "[]");
        Match3Telemetry.ResetBoardIdle();
        entity.SetData(Match3Keys.AugmentsDraftCount, 0);
        entity.SetData(Match3Keys.AugmentsRerollsLeft, 0);
        entity.SetData(Match3Keys.AugmentsFreezeTimer, 0f);
        entity.SetData(Match3Keys.AugmentsFreezeDamageMult, 1f);
        entity.SetData(Match3Keys.AugmentsLastStandUsed, false);
        entity.SetData(Match3Keys.AugmentsActiveSkillsJson, "[]");
        entity.SetData(Match3Keys.AugmentsMovesSinceColorBomb, 0);
        entity.SetData(Match3Keys.AugmentsDraftSeedCounter, 0);
        entity.SetData(Match3Keys.AugmentsPendingAfterShop, false);
        entity.SetData(Match3Keys.BattlePaused, false);
        entity.SetData(Match3Keys.BattleAutoCastSkills, true);

        if (started)
        {
            var seed = BattleDataReader.ReadString(board, Match3Keys.BoardSeed, Match3Keys.DefaultSeed);
            Match3Telemetry.BeginRun(seed, ascension, stage: 1);
            if (Match3Telemetry.HasListeners)
            {
                Match3Telemetry.Emit("run_start", new Dictionary<string, object?>
                {
                    ["seed"] = seed,
                    ["ascension"] = ascension,
                    ["difficulty"] = $"A{ascension}",
                    ["sanctum_max_hp"] = ascProfile.StartingSanctumHp,
                    ["start_gold"] = 15
                }, stageOverride: 1);
            }
        }
    }

    private static int CountLockedTiles(ISndEntity board)
    {
        var count = 0;
        foreach (var e in board.OwningSession.GetEntities())
        {
            if (!e.IsPendingKill &&
                BattleDataReader.ReadString(e, Match3Keys.TileKind) == "tile" &&
                BattleDataReader.ReadBool(e, Match3Keys.TileLocked))
            {
                count++;
            }
        }

        return count;
    }

    private static void EnsureV2Defaults(ISndEntity entity)
    {
        if (!entity.ContainsData(Match3Keys.BattleSanctumHp))
            entity.SetData(Match3Keys.BattleSanctumHp, Match3Keys.BattleDefaultSanctumHp);
        if (!entity.ContainsData(Match3Keys.BattleSanctumMaxHp))
            entity.SetData(Match3Keys.BattleSanctumMaxHp, Match3Keys.BattleDefaultSanctumHp);
        if (!entity.ContainsData(Match3Keys.BattleStage))
            entity.SetData(Match3Keys.BattleStage, 1);
        if (!entity.ContainsData(Match3Keys.BattleStageQuota))
            entity.SetData(Match3Keys.BattleStageQuota, BattleRules.EnemyQuotaForStage(1));
        if (!entity.ContainsData(Match3Keys.BattleWeaponsKey))
            entity.SetData(Match3Keys.BattleWeaponsKey, new OwnedWeaponList([new OwnedWeaponState { Id = "silver_crossbow", Level = 1 }]));
        if (!entity.ContainsData(Match3Keys.BattleAccessoriesKey))
            entity.SetData(Match3Keys.BattleAccessoriesKey, StringIdList.Empty);
        if (!entity.ContainsData(Match3Keys.BattleMercenariesJson))
            entity.SetData(Match3Keys.BattleMercenariesJson, "[]");
        if (!entity.ContainsData(Match3Keys.BattleShopOffersKey))
            entity.SetData(Match3Keys.BattleShopOffersKey, ShopOfferList.Empty);
        if (!entity.ContainsData(Match3Keys.AugmentsSlotRerollsJson))
            entity.SetData(Match3Keys.AugmentsSlotRerollsJson, "[]");
        if (!entity.ContainsData(Match3Keys.BattleAutoCastSkills))
            entity.SetData(Match3Keys.BattleAutoCastSkills, true);
    }

    private static void TryAutoCastReadySkill(
        ISndEntity battle,
        ISndEntity? board,
        List<BattleEnemyState> enemies,
        List<ActiveSkillSlotState> skills)
    {
        var minDist = float.MaxValue;
        var hasBoss = false;
        foreach (var e in enemies)
        {
            if (e.Distance < minDist)
                minDist = e.Distance;
            if (e.IsBoss)
                hasBoss = true;
        }

        var lockedCount = board is not null ? CountLockedTiles(board) : 0;

        foreach (var slot in skills)
        {
            if (slot.CooldownRemaining > 0.05f)
                continue;

            var shouldCast = false;
            var tx = -1;
            var ty = -1;

            switch (slot.SkillId)
            {
                case "active_shockwave":
                    shouldCast = minDist <= 3.2f;
                    break;
                case "active_time_freeze":
                    shouldCast = minDist <= 3.5f || enemies.Count >= 6 || hasBoss;
                    break;
                case "active_chaos_shuffle":
                    shouldCast = lockedCount >= 2 || enemies.Count >= 4;
                    break;
                case "active_pinpoint_bomb":
                case "active_cross_laser":
                    if (board is not null && (lockedCount > 0 || enemies.Count >= 3 || hasBoss))
                    {
                        (tx, ty) = PickSmartBoardTarget(board, preferLockedCluster: true);
                        shouldCast = tx >= 0 && ty >= 0;
                    }
                    break;
                case "active_prism_forge":
                    if (board is not null && (enemies.Count >= 2 || hasBoss))
                    {
                        (tx, ty) = PickSmartBoardTarget(board, preferLockedCluster: false);
                        shouldCast = tx >= 0 && ty >= 0;
                    }
                    break;
            }

            if (!shouldCast)
                continue;

            battle.InvokeStrategy(
                Match3Keys.AugmentCastSkillActive,
                JsonSerializer.Serialize(new CastSkillRequest(slot.SkillId, tx, ty)));
            return;
        }
    }

    private static (int X, int Y) PickSmartBoardTarget(ISndEntity board, bool preferLockedCluster)
    {
        var w = Math.Max(1, board.GetData<int>(Match3Keys.BoardWidth));
        var h = Math.Max(1, board.GetData<int>(Match3Keys.BoardHeight));
        var cx = w / 2;
        var cy = h / 2;
        var bestX = cx;
        var bestY = cy;
        var bestScore = int.MinValue;

        foreach (var tile in board.OwningSession.GetEntities())
        {
            if (tile.IsPendingKill || BattleDataReader.ReadString(tile, Match3Keys.TileKind) != "tile")
                continue;

            var gx = tile.GetData<int>(Match3Keys.TileGridX);
            var gy = tile.GetData<int>(Match3Keys.TileGridY);
            var locked = BattleDataReader.ReadBool(tile, Match3Keys.TileLocked);
            var special = (SpecialKind)tile.GetData<int>(Match3Keys.TileSpecial);
            var distCenter = Math.Abs(gx - cx) + Math.Abs(gy - cy);

            int score;
            if (preferLockedCluster)
            {
                score = (locked ? 100 : 0) + (special != SpecialKind.None ? 25 : 0) - distCenter * 3;
            }
            else
            {
                if (locked || special != SpecialKind.None)
                    continue;
                score = 50 - distCenter * 4;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestX = gx;
                bestY = gy;
            }
        }

        return (bestX, bestY);
    }

    private static void EnsureBattleServices(ISndEntity entity)
    {
        if (!entity.HasActiveStrategy(Match3Keys.BattleResetActive))
            entity.AddActiveStrategy(Match3Keys.BattleResetActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleStartActive))
            entity.AddActiveStrategy(Match3Keys.BattleStartActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleReturnMenuActive))
            entity.AddActiveStrategy(Match3Keys.BattleReturnMenuActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleTogglePauseActive))
            entity.AddActiveStrategy(Match3Keys.BattleTogglePauseActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleToggleAutoCastActive))
            entity.AddActiveStrategy(Match3Keys.BattleToggleAutoCastActive);
        if (!entity.HasActiveStrategy(Match3Keys.BattleEnterEndlessActive))
            entity.AddActiveStrategy(Match3Keys.BattleEnterEndlessActive);
        if (!entity.HasActiveStrategy(Match3Keys.AugmentPickActive))
            entity.AddActiveStrategy(Match3Keys.AugmentPickActive);
        if (!entity.HasActiveStrategy(Match3Keys.AugmentRerollActive))
            entity.AddActiveStrategy(Match3Keys.AugmentRerollActive);
        if (!entity.HasActiveStrategy(Match3Keys.AugmentCastSkillActive))
            entity.AddActiveStrategy(Match3Keys.AugmentCastSkillActive);
        if (!entity.HasActiveStrategy(Match3Keys.ShopBuyActive))
            entity.AddActiveStrategy(Match3Keys.ShopBuyActive);
        if (!entity.HasActiveStrategy(Match3Keys.ShopRerollActive))
            entity.AddActiveStrategy(Match3Keys.ShopRerollActive);
        if (!entity.HasActiveStrategy(Match3Keys.ShopToggleLockActive))
            entity.AddActiveStrategy(Match3Keys.ShopToggleLockActive);
        if (!entity.HasActiveStrategy(Match3Keys.ShopEvolveActive))
            entity.AddActiveStrategy(Match3Keys.ShopEvolveActive);
        if (!entity.HasActiveStrategy(Match3Keys.ShopCycleMercWingActive))
            entity.AddActiveStrategy(Match3Keys.ShopCycleMercWingActive);
        if (!entity.HasActiveStrategy(Match3Keys.ShopNextStageActive))
            entity.AddActiveStrategy(Match3Keys.ShopNextStageActive);
    }

    private static int[] ParseColorCounts(string? csv)
    {
        var counts = new int[5];
        if (string.IsNullOrWhiteSpace(csv))
            return counts;

        var parts = csv.Split(',');
        for (var i = 0; i < parts.Length && i < counts.Length; i++)
        {
            if (int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var val))
                counts[i] = val;
        }

        return counts;
    }

    private static void ApplyGreenDyeResonance(ISndEntity board)
    {
        var session = board.OwningSession;
        var colorFreq = new int[5];
        var normalTiles = new List<ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || BattleDataReader.ReadString(e, Match3Keys.TileKind) != "tile")
                continue;
            if (BattleDataReader.ReadBool(e, Match3Keys.TileClearing))
                continue;
            var c = e.GetData<int>(Match3Keys.TileColor);
            if (c >= 0 && c < colorFreq.Length)
                colorFreq[c]++;
            if ((SpecialKind)e.GetData<int>(Match3Keys.TileSpecial) == SpecialKind.None)
                normalTiles.Add(e);
        }

        if (normalTiles.Count == 0)
            return;

        var dominant = 0;
        for (var i = 1; i < colorFreq.Length; i++)
            if (colorFreq[i] > colorFreq[dominant])
                dominant = i;

        var candidates = normalTiles.FindAll(t => t.GetData<int>(Match3Keys.TileColor) != dominant);
        if (candidates.Count == 0)
            return;

        var pick = candidates[BoardRng.NextInt(session.SessionBlackboard, candidates.Count)];
        pick.SetData(Match3Keys.TileColor, dominant);
        BoardStateHelper.EmitGemEvent(
            board,
            pick.GetData<int>(Match3Keys.TileGridX),
            pick.GetData<int>(Match3Keys.TileGridY),
            "dye_emerald",
            dominant);
    }

    private static void ForgeRandomSpecialsOnBoard(ISndEntity board, int count, bool allowBomb)
    {
        var session = board.OwningSession;
        var candidates = new List<ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || BattleDataReader.ReadString(e, Match3Keys.TileKind) != "tile")
                continue;
            if (BattleDataReader.ReadBool(e, Match3Keys.TileClearing))
                continue;
            if ((SpecialKind)e.GetData<int>(Match3Keys.TileSpecial) == SpecialKind.None)
                candidates.Add(e);
        }

        for (var i = 0; i < count && candidates.Count > 0; i++)
        {
            var idx = BoardRng.NextInt(session.SessionBlackboard, candidates.Count);
            var tile = candidates[idx];
            candidates.RemoveAt(idx);
            var roll = BoardRng.NextInt(session.SessionBlackboard, allowBomb ? 3 : 2);
            var kind = roll switch
            {
                0 => SpecialKind.LineH,
                1 => SpecialKind.LineV,
                _ => SpecialKind.Bomb3x3
            };
            tile.SetData(Match3Keys.TileSpecial, (int)kind);
            BoardStateHelper.SyncSpecialStrategy(tile, kind);
            BoardStateHelper.EmitGemEvent(
                board,
                tile.GetData<int>(Match3Keys.TileGridX),
                tile.GetData<int>(Match3Keys.TileGridY),
                "forge_augment",
                tile.GetData<int>(Match3Keys.TileColor));
        }
    }

    private static int? FindDominantClearedColor(int[] colorCounts)
    {
        var best = -1;
        var bestCount = 0;
        for (var i = 0; i < Math.Min(4, colorCounts.Length); i++)
        {
            if (colorCounts[i] > bestCount)
            {
                bestCount = colorCounts[i];
                best = i;
            }
        }

        return best >= 0 ? best : null;
    }

    private static int CountBloodstones(ISndEntity board)
    {
        var count = 0;
        foreach (var e in board.OwningSession.GetEntities())
        {
            if (!e.IsPendingKill &&
                BattleDataReader.ReadString(e, Match3Keys.TileKind) == "tile" &&
                BattleDataReader.ReadBool(e, Match3Keys.TileBloodstone))
            {
                count++;
            }
        }

        return count;
    }

    private static bool SpawnBloodstoneOnRandomTile(ISndEntity board)
    {
        var session = board.OwningSession;
        var candidates = new List<ISndEntity>();
        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || BattleDataReader.ReadString(e, Match3Keys.TileKind) != "tile")
                continue;
            if (BattleDataReader.ReadBool(e, Match3Keys.TileLocked) ||
                BattleDataReader.ReadBool(e, Match3Keys.TileBloodstone) ||
                BattleDataReader.ReadBool(e, Match3Keys.TileClearing))
                continue;
            if ((SpecialKind)e.GetData<int>(Match3Keys.TileSpecial) != SpecialKind.None)
                continue;
            candidates.Add(e);
        }

        if (candidates.Count == 0)
            return false;

        var victim = candidates[BoardRng.NextInt(session.SessionBlackboard, candidates.Count)];
        victim.SetData(Match3Keys.TileBloodstone, true);
        victim.SetData(Match3Keys.TileColor, Match3Keys.BloodstoneColor);
        victim.SetData(Match3Keys.TileSelected, false);
        BoardStateHelper.EmitGemEvent(
            board,
            victim.GetData<int>(Match3Keys.TileGridX),
            victim.GetData<int>(Match3Keys.TileGridY),
            "spawn_bloodstone",
            -1);
        return true;
    }

    private static bool ApplyCurseLockToRandomTile(ISndEntity board, int maxLockedTiles, int sealLayers = 1)
    {
        var session = board.OwningSession;
        var lockedCount = 0;
        var candidates = new List<ISndEntity>();

        foreach (var e in session.GetEntities())
        {
            if (e.IsPendingKill || BattleDataReader.ReadString(e, Match3Keys.TileKind) != "tile")
                continue;
            if (BattleDataReader.ReadBool(e, Match3Keys.TileLocked))
            {
                lockedCount++;
                continue;
            }

            if (BattleDataReader.ReadBool(e, Match3Keys.TileClearing) ||
                BattleDataReader.ReadBool(e, Match3Keys.TileBloodstone))
                continue;

            candidates.Add(e);
        }

        if (lockedCount >= maxLockedTiles || candidates.Count == 0)
            return false;

        var victim = candidates[BoardRng.NextInt(session.SessionBlackboard, candidates.Count)];
        victim.SetData(Match3Keys.TileLocked, true);
        victim.SetData(Match3Keys.TileLockLayers, Math.Max(1, sealLayers));
        victim.SetData(Match3Keys.TileSelected, false);
        BoardStateHelper.EmitGemEvent(
            board,
            victim.GetData<int>(Match3Keys.TileGridX),
            victim.GetData<int>(Match3Keys.TileGridY),
            "curse_lock",
            victim.GetData<int>(Match3Keys.TileColor));
        return true;
    }

    private static void PurifyOneLockedTile(ISndEntity board)
    {
        foreach (var e in board.OwningSession.GetEntities())
        {
            if (e.IsPendingKill || BattleDataReader.ReadString(e, Match3Keys.TileKind) != "tile")
                continue;
            if (BattleDataReader.ReadBool(e, Match3Keys.TileLocked))
            {
                var layers = Math.Max(1, BattleDataReader.ReadInt(e, Match3Keys.TileLockLayers));
                if (layers >= 2)
                {
                    e.SetData(Match3Keys.TileLockLayers, layers - 1);
                    BoardStateHelper.EmitGemEvent(
                        board,
                        e.GetData<int>(Match3Keys.TileGridX),
                        e.GetData<int>(Match3Keys.TileGridY),
                        "crack_lock",
                        e.GetData<int>(Match3Keys.TileColor));
                }
                else
                {
                    e.SetData(Match3Keys.TileLocked, false);
                    e.SetData(Match3Keys.TileLockLayers, 0);
                    BoardStateHelper.EmitGemEvent(
                        board,
                        e.GetData<int>(Match3Keys.TileGridX),
                        e.GetData<int>(Match3Keys.TileGridY),
                        "purify_lock",
                        e.GetData<int>(Match3Keys.TileColor));
                }
                return;
            }
        }
    }
}

/// <summary>ActiveStrategy to reset the side battle arena & augments to a clean Stage 1 state.</summary>
[StrategyIndex(Match3Keys.BattleResetActive)]
public sealed class BattleResetActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        BattleControllerStrategy.ResetBattleState(entity, ctx, started: true);

        // Offer Opening Milestone Hextech Draft #1 right at the start of Stage 1!
        BattleControllerStrategy.OpenAugmentDraft(entity, [], []);
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to start or resume a battle run from the Main Menu.</summary>
[StrategyIndex(Match3Keys.BattleStartActive)]
public sealed class BattleStartActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.SetData(Match3Keys.BattleStarted, true);
        entity.SetData(Match3Keys.BattlePaused, false);
        Match3Telemetry.ResetBoardIdle();

        var owned = entity.TryGetData(Match3Keys.AugmentsOwnedKey, out var ownedList) && !ownedList.Items.IsDefault
            ? ownedList.Items
            : [];
        var pending = entity.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var pendingList) && !pendingList.Items.IsDefault
            ? pendingList.Items
            : [];
        var draftCount = BattleDataReader.ReadInt(entity, Match3Keys.AugmentsDraftCount);
        if (owned.Length == 0 && pending.Length == 0 && draftCount == 0)
        {
            var skills = AugmentCatalog.DeserializeActiveSkills(BattleDataReader.ReadString(entity, Match3Keys.AugmentsActiveSkillsJson));
            BattleControllerStrategy.OpenAugmentDraft(entity, owned, skills);
        }

        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to pause the run and display the Main Menu overlay.</summary>
[StrategyIndex(Match3Keys.BattleReturnMenuActive)]
public sealed class BattleReturnMenuActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.SetData(Match3Keys.BattleStarted, false);
        entity.SetData(Match3Keys.BattlePaused, false);
        Match3Telemetry.ResetBoardIdle();
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to toggle mid-battle pause state while preserving exact board &amp; battlefield timers.</summary>
[StrategyIndex(Match3Keys.BattleTogglePauseActive)]
public sealed class BattleTogglePauseActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!BattleDataReader.ReadBool(entity, Match3Keys.BattleStarted) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattleGameOver) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattleVictory) ||
            BoardStateHelper.IsDraftPending(entity))
        {
            return ActiveStrategyResults.Err("cannot_pause_now");
        }

        var nextPaused = !BattleDataReader.ReadBool(entity, Match3Keys.BattlePaused);
        entity.SetData(Match3Keys.BattlePaused, nextPaused);
        Match3Telemetry.ResetBoardIdle();
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("battle_pause_toggled", new Dictionary<string, object?>
            {
                ["paused"] = nextPaused
            });
        }

        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy toggling mouse-only smart auto-cast for equipped active skills.</summary>
[StrategyIndex(Match3Keys.BattleToggleAutoCastActive)]
public sealed class BattleToggleAutoCastActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var current = !entity.ContainsData(Match3Keys.BattleAutoCastSkills) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattleAutoCastSkills);
        var next = !current;
        entity.SetData(Match3Keys.BattleAutoCastSkills, next);
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("battle_autocast_toggled", new Dictionary<string, object?>
            {
                ["auto_cast"] = next
            });
        }

        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy to continue into Endless Blood Moon mode after clearing Stage 9.</summary>
[StrategyIndex(Match3Keys.BattleEnterEndlessActive)]
public sealed class BattleEnterEndlessActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        entity.SetData(Match3Keys.BattleVictory, false);
        entity.SetData(Match3Keys.BattleEndless, true);
        entity.SetData(Match3Keys.BattleShopOpen, true);
        BattleControllerStrategy.RollShopShelf(entity, preserveLocked: true);

        var owned = entity.TryGetData(Match3Keys.AugmentsOwnedKey, out var ownedList) && !ownedList.Items.IsDefault
            ? ownedList.Items
            : [];
        var skills = AugmentCatalog.DeserializeActiveSkills(BattleDataReader.ReadString(entity, Match3Keys.AugmentsActiveSkillsJson));
        BattleControllerStrategy.OpenAugmentDraft(entity, owned, skills);

        ctx.Logger.Log(LogLevel.Info, "Match3Battle", "Entered Endless Blood Moon Mode!");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy that applies the player's selected Hextech augment from the draft.</summary>
[StrategyIndex(Match3Keys.AugmentPickActive)]
public sealed class AugmentPickActiveStrategy : ActiveStrategyJsonBase<AugmentPickRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, AugmentPickRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);

        var pending = entity.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var pendingList) && !pendingList.Items.IsDefault
            ? pendingList.Items
            : [];
        if (!pending.Contains(input.AugmentId))
            return ActiveStrategyResults.Err("invalid_augment_choice");

        var def = AugmentCatalog.Find(input.AugmentId);
        if (def is null)
            return ActiveStrategyResults.Err("unknown_augment");

        var owned = entity.TryGetData(Match3Keys.AugmentsOwnedKey, out var ownedList) && !ownedList.Items.IsDefault
            ? ownedList.Items
            : [];
        owned = owned.Add(def.Id);
        entity.SetData(Match3Keys.AugmentsOwnedKey, new StringIdList(owned));

        var stats = AugmentCatalog.EvaluateStats(owned);

        // Immediate one-time windfall for Blood-Moon Windfall augment!
        if (string.Equals(def.Id, "blood_loan", StringComparison.Ordinal))
            entity.SetData(Match3Keys.BattleGold, BattleDataReader.ReadInt(entity, Match3Keys.BattleGold) + 45);

        // Prismatic exclusive god-weapons also register in the weapon roster for HUD display!
        if (string.Equals(def.Id, "god_longinus", StringComparison.Ordinal) ||
            string.Equals(def.Id, "god_eclipse_watch", StringComparison.Ordinal))
        {
            var weapons = entity.TryGetData(Match3Keys.BattleWeaponsKey, out var weaponList) && !weaponList.Items.IsDefault
                ? weaponList.Items
                : [];
            var wId = string.Equals(def.Id, "god_longinus", StringComparison.Ordinal) ? "longinus_spear" : "eclipse_watch";
            if (!weapons.Any(w => string.Equals(w.Id, wId, StringComparison.Ordinal)))
            {
                entity.SetData(Match3Keys.BattleWeaponsKey, new OwnedWeaponList(weapons.Add(new OwnedWeaponState { Id = wId, Level = 5, Evolved = true })));
            }
        }

        // Equip active skill if applicable.
        var skills = AugmentCatalog.DeserializeActiveSkills(
            BattleDataReader.ReadString(entity, Match3Keys.AugmentsActiveSkillsJson));
        if (def.IsActiveSkill && skills.Count < AugmentCatalog.MaxActiveSkillSlots &&
            !skills.Exists(s => string.Equals(s.SkillId, def.Id, StringComparison.Ordinal)))
        {
            skills.Add(new ActiveSkillSlotState
            {
                SkillId = def.Id,
                CooldownRemaining = 0f,
                MaxCooldown = Math.Max(2f, def.ActiveCooldown * stats.CooldownMultiplier)
            });
        }
        else
        {
            foreach (var slot in skills)
            {
                var skillDef = AugmentCatalog.Find(slot.SkillId);
                if (skillDef is not null)
                    slot.MaxCooldown = Math.Max(2f, skillDef.ActiveCooldown * stats.CooldownMultiplier);
            }
        }

        entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));

        // Apply structural board upgrades (board expansion / color reduction) immediately!
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        if (board is not null && board.HasActiveStrategy(Match3Keys.BoardApplyConfigActive))
        {
            var curW = board.GetData<int>(Match3Keys.BoardWidth);
            var curColors = board.GetData<int>(Match3Keys.BoardColorCount);
            if (stats.TargetBoardSize > curW || stats.TargetColorCount < curColors)
            {
                board.InvokeStrategy(
                    Match3Keys.BoardApplyConfigActive,
                    JsonSerializer.Serialize(new BoardConfigRequest(stats.TargetBoardSize, stats.TargetColorCount)));
            }
        }

        var nextDraftCount = BattleDataReader.ReadInt(entity, Match3Keys.AugmentsDraftCount) + 1;
        entity.SetData(Match3Keys.AugmentsDraftCount, nextDraftCount);
        entity.SetData(Match3Keys.AugmentsPendingChoicesKey, StringIdList.Empty);
        entity.SetData(Match3Keys.AugmentsSlotRerollsJson, "[]");
        Match3Telemetry.ResetBoardIdle();

        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("draft_pick", new Dictionary<string, object?>
            {
                ["draft_num"] = nextDraftCount - 1,
                ["picked_id"] = def.Id,
                ["rarity"] = def.Rarity.ToString(),
                ["offered_ids"] = pending,
                ["owned_count"] = owned.Length
            });
        }

        ctx.Logger.Log(LogLevel.Info, "Match3Augment", $"Picked augment '{def.Name}' ({def.Rarity}).");
        return ActiveStrategyResults.Ok();
    }
}

/// <summary>
///     ActiveStrategy that independently rerolls ONE specific Hextech Augment card slot
///     using that slot's dedicated per-draft reroll charge (never shared across slots!).
/// </summary>
[StrategyIndex(Match3Keys.AugmentRerollActive)]
public sealed class AugmentRerollActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var pending = entity.TryGetData(Match3Keys.AugmentsPendingChoicesKey, out var pendingList) && !pendingList.Items.IsDefault
            ? pendingList.Items
            : [];
        if (pending.Length == 0)
            return ActiveStrategyResults.Err("no_active_draft");

        var slotIndex = 0;
        if (input is string json && !string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var req = JsonSerializer.Deserialize<AugmentRerollRequest>(json);
                if (req is not null)
                    slotIndex = req.SlotIndex;
            }
            catch (JsonException)
            {
                slotIndex = 0;
            }
        }

        var slotRerolls = AugmentCatalog.DeserializeIntList(
            BattleDataReader.ReadString(entity, Match3Keys.AugmentsSlotRerollsJson));
        if (slotIndex < 0 || slotIndex >= pending.Length || slotIndex >= slotRerolls.Count)
            return ActiveStrategyResults.Err("invalid_slot_index");

        if (slotRerolls[slotIndex] <= 0)
            return ActiveStrategyResults.Err("slot_reroll_exhausted");

        var owned = entity.TryGetData(Match3Keys.AugmentsOwnedKey, out var ownedList) && !ownedList.Items.IsDefault
            ? ownedList.Items
            : [];
        var skills = AugmentCatalog.DeserializeActiveSkills(
            BattleDataReader.ReadString(entity, Match3Keys.AugmentsActiveSkillsJson));
        var stats = AugmentCatalog.EvaluateStats(owned);
        var draftCount = BattleDataReader.ReadInt(entity, Match3Keys.AugmentsDraftCount);

        var oldDef = AugmentCatalog.Find(pending[slotIndex]);
        AugmentRarity? minRarity = stats.PreserveRarityOnReroll && oldDef is not null ? oldDef.Rarity : null;

        var seedCounter = BattleDataReader.ReadInt(entity, Match3Keys.AugmentsDraftSeedCounter) + 1;
        entity.SetData(Match3Keys.AugmentsDraftSeedCounter, seedCounter);
        var bb = entity.OwningSession.SessionBlackboard;

        var replacement = AugmentCatalog.RollReplacementChoice(owned, skills, pending, draftCount, minRarity, max => BoardRng.NextInt(bb, max));
        if (replacement is null)
            return ActiveStrategyResults.Err("no_replacement_available");

        var ascProfile = Match3Balance.GetProfile(BattleDataReader.ReadInt(entity, Match3Keys.BattleAscension));
        var oldId = pending[slotIndex];
        var updatedPending = pending.SetItem(slotIndex, replacement);
        int totalLeft;
        if (ascProfile.SharedDraftReroll)
        {
            totalLeft = Math.Max(0, BattleDataReader.ReadInt(entity, Match3Keys.AugmentsRerollsLeft) - 1);
            for (var i = 0; i < slotRerolls.Count; i++)
                slotRerolls[i] = totalLeft;
        }
        else
        {
            slotRerolls[slotIndex]--;
            totalLeft = 0;
            foreach (var r in slotRerolls)
                totalLeft += r;
        }

        entity.SetData(Match3Keys.AugmentsPendingChoicesKey, new StringIdList(updatedPending));
        entity.SetData(Match3Keys.AugmentsSlotRerollsJson, AugmentCatalog.SerializeIntList(slotRerolls));
        entity.SetData(Match3Keys.AugmentsRerollsLeft, totalLeft);
        if (Match3Telemetry.HasListeners)
        {
            Match3Telemetry.Emit("draft_reroll", new Dictionary<string, object?>
            {
                ["draft_num"] = draftCount,
                ["slot_idx"] = slotIndex,
                ["old_id"] = oldId,
                ["new_id"] = replacement
            });
        }

        return ActiveStrategyResults.Ok();
    }
}

/// <summary>ActiveStrategy that casts an equipped active skill (Q / W / E).</summary>
[StrategyIndex(Match3Keys.AugmentCastSkillActive)]
public sealed class AugmentCastSkillActiveStrategy : ActiveStrategyJsonBase<CastSkillRequest>
{
    /// <inheritdoc />
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, CastSkillRequest input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(input);

        if (BattleDataReader.ReadBool(entity, Match3Keys.BattleGameOver) ||
            BattleDataReader.ReadBool(entity, Match3Keys.BattlePaused) ||
            BoardStateHelper.IsDraftPending(entity))
            return ActiveStrategyResults.Err("paused");

        var skills = AugmentCatalog.DeserializeActiveSkills(
            BattleDataReader.ReadString(entity, Match3Keys.AugmentsActiveSkillsJson));
        var slot = skills.Find(s => string.Equals(s.SkillId, input.SkillId, StringComparison.Ordinal));
        if (slot is null || slot.CooldownRemaining > 0.05f)
            return ActiveStrategyResults.Err("skill_not_ready");

        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        var stats = BoardStateHelper.GetAugmentStats(entity);
        var def = AugmentCatalog.Find(slot.SkillId);
        if (def is null)
            return ActiveStrategyResults.Err("unknown_skill");

        switch (slot.SkillId)
        {
            case "active_shockwave":
                var enemies = BattleRules.DeserializeEnemies(BattleDataReader.ReadString(entity, Match3Keys.BattleEnemiesJson));
                var shockAsc = Match3Balance.ClampAscension(BattleDataReader.ReadInt(entity, Match3Keys.BattleAscension));
                BattleRules.KnockbackAll(enemies, 3.5f, ascension: shockAsc);
                entity.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies(enemies));
                entity.SetData(Match3Keys.AugmentsFreezeTimer, Math.Max(BattleDataReader.ReadFloat(entity, Match3Keys.AugmentsFreezeTimer), 1.5f));
                break;

            case "active_time_freeze":
                entity.SetData(Match3Keys.AugmentsFreezeTimer, Math.Max(BattleDataReader.ReadFloat(entity, Match3Keys.AugmentsFreezeTimer), 5.5f));
                entity.SetData(Match3Keys.AugmentsFreezeDamageMult, 1.40f);
                break;

            case "active_pinpoint_bomb":
            case "active_cross_laser":
            case "active_prism_forge":
            case "active_chaos_shuffle":
                if (board is null || !board.HasActiveStrategy(Match3Keys.BoardApplySkillActive))
                    return ActiveStrategyResults.Err("no_board");
                var boardResult = board.InvokeStrategy(
                    Match3Keys.BoardApplySkillActive,
                    new BoardSkillRequest(slot.SkillId, input.TargetX, input.TargetY));
                if (ActiveStrategyResults.TryGetError(boardResult, out var error))
                    return ActiveStrategyResults.Err(error);
                break;

            default:
                return ActiveStrategyResults.Err("unhandled_skill");
        }

        slot.MaxCooldown = Math.Max(2f, def.ActiveCooldown * stats.CooldownMultiplier);
        slot.CooldownRemaining = slot.MaxCooldown;
        entity.SetData(Match3Keys.AugmentsActiveSkillsJson, AugmentCatalog.SerializeActiveSkills(skills));
        if (Match3Telemetry.HasListeners)
        {
            var curEnemies = BattleRules.DeserializeEnemies(BattleDataReader.ReadString(entity, Match3Keys.BattleEnemiesJson));
            var minDist = curEnemies.Count > 0 ? float.MaxValue : -1f;
            foreach (var e in curEnemies)
                if (e.Distance < minDist)
                    minDist = e.Distance;
            Match3Telemetry.Emit("skill_cast", new Dictionary<string, object?>
            {
                ["skill_id"] = def.Id,
                ["target_x"] = input.TargetX,
                ["target_y"] = input.TargetY,
                ["cooldown_s"] = Math.Round(slot.MaxCooldown, 2),
                ["enemies_alive"] = curEnemies.Count,
                ["min_enemy_dist"] = Math.Round(minDist, 2),
                ["sanctum_hp"] = BattleDataReader.ReadInt(entity, Match3Keys.BattleSanctumHp)
            });
        }

        ctx.Logger.Log(LogLevel.Info, "Match3Skill", $"Cast active skill '{def.Name}'.");
        return ActiveStrategyResults.Ok();
    }
}

file static class BattleDataReader
{
    public static bool ReadBool(ISndEntity? entity, string key, bool fallback = false) =>
        entity is not null && entity.TryGetData<bool>(key, out var value) ? value : fallback;

    public static int ReadInt(ISndEntity? entity, string key, int fallback = 0) =>
        entity is not null && entity.TryGetData<int>(key, out var value) ? value : fallback;

    public static float ReadFloat(ISndEntity? entity, string key, float fallback = 0f) =>
        entity is not null && entity.TryGetData<float>(key, out var value) ? value : fallback;

    public static string? ReadString(ISndEntity? entity, string key, string? fallback = null) =>
        entity is not null && entity.TryGetData<string>(key, out var value) ? value : fallback;
}
