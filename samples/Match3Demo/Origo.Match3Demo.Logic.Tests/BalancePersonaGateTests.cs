using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;
using Xunit;

namespace Origo.Match3Demo.Logic.Tests;

/// <summary>
///     Headless CI Balance Gates modeled after Holmgård et al. (2019) and Mugrai et al. (2019)
///     Procedural Personas. Drives the real <see cref="OrigoHost" /> board, battle, augment,
///     and shop strategies to guard against cascade supercriticality, difficulty cliffs,
///     Boss burst deletion, economy runaway, and weapon EPG imbalance.
/// </summary>
[Collection("Match3Host")]
public sealed class BalancePersonaGateTests
{
    private enum PersonaKind
    {
        Casual,
        Baseline,
        Synergized,
        StressExploit
    }

    private sealed record CampaignTelemetry(
        bool Victory,
        int FinalStage,
        int SanctumHpLeft,
        int TotalGoldEarned,
        int TotalMoves,
        double MeanCascadeDepth,
        double EffectiveBranchingMean,
        int DeepCascadesGe15,
        Dictionary<int, double> BossTtkSeconds);

    [Fact]
    public void GateG1_GaltonWatsonCascadeBranching_StaysSubcriticalUnderStressBuild()
    {
        // Even under extreme late-game stress augments (10x10, 4-color, 2x2, 5.5% natural specials,
        // cross lines, 5x5 bombs, perpetual cascade, kill-forged specials), I1 damping must keep
        // the Galton-Watson effective branching mean strictly subcritical (m_eff <= 0.85)!
        var stressAugments = new List<string>
        {
            "board_expand_9", "board_expand_10", "color_reduce_4",
            "bomb_mastery_1", "bomb_2x2", "bomb_mega_5x5",
            "natural_special_1", "dual_cross_line", "alchemy_color_bomb",
            "combo_mastery_1", "combo_perpetual", "overkill_detonate"
        };

        var depths = new List<int>(150);
        for (var seedIdx = 0; seedIdx < 3; seedIdx++)
        {
            using var host = BalanceRegressionTests.CreateBattleHost($"g1-stress-{seedIdx}");
            var session = host.Runtime.SessionManager.ForegroundSession!;
            var board = session.FindByName(Match3Keys.BoardEntityName)!;
            var battle = session.FindByName(Match3Keys.BattleEntityName)!;
            BalanceRegressionTests.StartBattleWithAugments(battle, stressAugments);
            battle.SetData(Match3Keys.BattleStageQuota, 9999);
            board.InvokeStrategy(Match3Keys.BoardApplyConfigActive, JsonSerializer.Serialize(new BoardConfigRequest(10, 4)));
            host.DriveFrame(0.05);

            var rng = new Random(100 + seedIdx * 31);
            for (var move = 0; move < 50; move++)
            {
                // Keep a fresh swarm enemy + distant anchor alive so overkill_detonate triggers without opening the post-stage shop.
                var mob = new BattleEnemyState { Id = 1000 + move * 2, Kind = BattleEnemyKind.Goblin, Hp = 20, MaxHp = 20, PosX = 5.5f, PosY = 0f, Speed = 0f };
                mob.SyncDistance();
                var anchor = new BattleEnemyState { Id = 1001 + move * 2, Kind = BattleEnemyKind.Golem, Hp = 99999, MaxHp = 99999, PosX = -6.0f, PosY = 0f, Speed = 0f };
                anchor.SyncDistance();
                battle.SetData(Match3Keys.BattleEnemiesJson, BattleRules.SerializeEnemies([mob, anchor]));
                battle.SetData(Match3Keys.BattleSanctumHp, 10);
                battle.SetData(Match3Keys.BattleSanctumMaxHp, 10);

                if (!TryExecutePersonaSwap(board, PersonaKind.StressExploit, rng))
                    break;

                var maxComboThisMove = DriveMoveToReady(host, board);
                depths.Add(Math.Max(1, maxComboThisMove));
            }
        }

        Assert.True(depths.Count >= 100, $"Expected >= 100 stress moves, ran {depths.Count}.");
        var meanDepth = depths.Average();
        var mEff = 1.0 - (1.0 / meanDepth);
        var deep15Rate = depths.Count(static d => d >= 15) / (double)depths.Count;

        Assert.True(mEff <= 0.85, $"Gate G1 failed: Stress board branching mean m_eff={mEff:F3} (E[D]={meanDepth:F2}) exceeded 0.85.");
        Assert.True(deep15Rate < 0.05, $"Gate G1 failed: P(D>=15)={deep15Rate:P1} exceeded 5% ceiling.");
    }

    [Fact]
    public void GateG2_DeadlockShuffleRate_StaysLowUnderMaxCurseLocks()
    {
        using var host = BalanceRegressionTests.CreateBattleHost("g2-deadlock-curse");
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;

        // Lock 6 scattered tiles (normal difficulty maximum curse pressure).
        var locked = 0;
        foreach (var e in session.GetEntities())
        {
            if (!e.TryGetData<string>(Match3Keys.TileKind, out var kind) || kind != "tile")
                continue;
            var gx = e.GetData<int>(Match3Keys.TileGridX);
            var gy = e.GetData<int>(Match3Keys.TileGridY);
            if ((gx + gy * 3) % 11 == 0 && locked < 6)
            {
                e.SetData(Match3Keys.TileLocked, true);
                locked++;
            }
        }

        var rng = new Random(77);
        const int totalMoves = 120;
        for (var i = 0; i < totalMoves; i++)
        {
            if (!TryExecutePersonaSwap(board, PersonaKind.Baseline, rng))
                break;
            _ = DriveMoveToReady(host, board);
        }

        var shuffles = board.GetData<int>(Match3Keys.BoardShuffles);
        var shuffleRate = shuffles / (double)totalMoves;
        Assert.True(shuffleRate < 0.05, $"Gate G2 failed: Deadlock shuffle rate {shuffleRate:P1} ({shuffles}/{totalMoves}) exceeded 5%.");
    }

    [Fact]
    public void GateG3_G5_G6_ProceduralPersonas_ValidateFlowCorridorBossTtkAndEconomy()
    {
        // 1. Casual Persona on A0: must clear Stage 1-3 cleanly (no S1->S2 cliff!) and stay viable.
        var casual = RunHeadlessCampaign(PersonaKind.Casual, ascension: 0, seed: 101, maxStages: 4);
        Assert.True(casual.FinalStage >= 4,
            $"Gate G3 failed: Casual persona stalled at Stage {casual.FinalStage} on A0 (expected >= 4, proving S1->S2 cliff is gone).");

        // 2. Baseline Persona on A0: must clear the full 9-stage campaign with healthy gold economy and Boss TTKs.
        var baseline = RunHeadlessCampaign(PersonaKind.Baseline, ascension: 0, seed: 202, maxStages: 9);
        Assert.True(baseline.Victory,
            $"Gate G3 failed: Baseline persona failed to clear A0 9-stage campaign (reached Stage {baseline.FinalStage}).");
        Assert.InRange(baseline.TotalGoldEarned, 420, 950);

        // 3. Synergized Persona on Blood Moon Ascension A10 (curses + bloodstones + 4-shield + iron poise + horde):
        //    tactical build must conquer high Blood Moon ascension!
        var bloodMoonSyn = RunHeadlessCampaign(PersonaKind.Synergized, ascension: 10, seed: 303, maxStages: 9);
        Assert.True(bloodMoonSyn.Victory,
            $"Gate G3 failed: Synergized persona failed to clear A10 Blood Moon 9-stage campaign (reached Stage {bloodMoonSyn.FinalStage}).");

        // 4. Stress-Exploit Persona on A0 (topaz_gold + 4-color + 2x2 + cross + overkill + time dilation):
        //    must win WITHOUT breaking the economy (<= 1,250g vs old 53,058g) and WITHOUT 0.1s Boss deletion!
        var stress = RunHeadlessCampaign(PersonaKind.StressExploit, ascension: 0, seed: 404, maxStages: 9);
        Assert.True(stress.Victory,
            $"Gate G3 failed: StressExploit persona failed to clear Normal campaign (reached Stage {stress.FinalStage}).");
        Assert.True(stress.TotalGoldEarned <= 1250,
            $"Gate G6 failed: StressExploit gold faucet exploded to {stress.TotalGoldEarned}g (cap <= 1250g).");

        if (stress.BossTtkSeconds.TryGetValue(9, out var draculaTtk))
        {
            Assert.True(draculaTtk >= 2.0,
                $"Gate G5 failed: StressExploit deleted Dracula (Stage 9 Boss) in {draculaTtk:F2}s (expected >= 2.0s via Boss DPS soft-cap).");
        }
    }

    [Fact]
    public void GateG7_WeaponEpgDispersion_StaysFairAcrossAllSixWeapons()
    {
        // Expected average targets hit per cast at Lv1 in a 360-degree swarm wave:
        // silver_crossbow now fires twin bolts (~1.75x damage across 2 foes), aligning Lv1 EPG with AoE weapons!
        var lv1TargetFactors = new Dictionary<string, float>(StringComparer.Ordinal)
        {
            ["silver_crossbow"] = 1.75f,
            ["holy_water"] = 2.50f,
            ["whirl_blade"] = 2.30f,
            ["storm_staff"] = 2.65f,
            ["blood_scythe"] = 2.20f,
            ["sanctum_hammer"] = 2.40f
        };

        var epgs = new List<double>();
        foreach (var w in ArsenalCatalog.AllWeapons)
        {
            if (w.IsPrismaticExclusive)
                continue;
            var factor = lv1TargetFactors[w.Id];
            var epg = (w.BaseDamage * Match3Balance.WeaponBaseDamageFactor * factor) / w.BaseCost;
            epgs.Add(epg);
            Assert.True(epg >= 1.20, $"Gate G7 failed: Weapon '{w.Id}' Lv1 EPG={epg:F2} is too weak (< 1.20).");
        }

        var mean = epgs.Average();
        var stdDev = Math.Sqrt(epgs.Select(x => (x - mean) * (x - mean)).Average());
        var cv = stdDev / mean;
        Assert.True(cv <= 0.22, $"Gate G7 failed: Weapon Lv1 EPG CV={cv:F3} exceeded 0.22 (EPGs=[{string.Join(", ", epgs.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)))}]).");
    }

    private static CampaignTelemetry RunHeadlessCampaign(
        PersonaKind persona,
        int ascension,
        int seed,
        int maxStages)
    {
        using var host = BalanceRegressionTests.CreateBattleHost($"persona-{persona}-a{ascension}-{seed}");
        host.Context.State.SystemBlackboard.SetValue(Match3Keys.SystemAscensionKey, ascension);
        var session = host.Runtime.SessionManager.ForegroundSession!;
        var board = session.FindByName(Match3Keys.BoardEntityName)!;
        var battle = session.FindByName(Match3Keys.BattleEntityName)!;

        battle.InvokeStrategy(Match3Keys.BattleResetActive);
        if (persona == PersonaKind.StressExploit)
        {
            // Seed high-roll exploit kit right from Stage 1 to stress-test economy & Boss DPS caps!
            BalanceRegressionTests.StartBattleWithAugments(battle,
                ["topaz_gold", "bomb_mastery_1", "bomb_2x2", "natural_special_1", "dual_cross_line", "overkill_detonate", "combo_mastery_1", "combo_frost_nova", "combo_time_dilation"]);
        }

        var rng = new Random(seed);
        var thinkSeconds = persona switch
        {
            PersonaKind.Casual => 2.1,
            PersonaKind.Baseline => 1.4,
            PersonaKind.Synergized => 1.0,
            _ => 0.85
        };

        var totalGoldEarned = 15;
        var prevGold = battle.GetData<int>(Match3Keys.BattleGold);
        var thinkTimer = 0.0;
        var totalMoves = 0;
        var depths = new List<int>();
        var currentMovePeakCombo = 0;
        var moveInFlight = false;
        var bossSpawnTime = new Dictionary<int, double>();
        var bossTtk = new Dictionary<int, double>();
        var simTime = 0.0;
        const double dt = 0.1;

        for (var step = 0; step < 12000; step++)
        {
            if (battle.GetData<bool>(Match3Keys.BattleGameOver) || battle.GetData<bool>(Match3Keys.BattleVictory))
                break;

            var stage = battle.GetData<int>(Match3Keys.BattleStage);
            if (stage > maxStages)
                break;

            // Track gold inflow whenever gold rises
            var curGold = battle.GetData<int>(Match3Keys.BattleGold);
            if (curGold > prevGold)
                totalGoldEarned += curGold - prevGold;
            prevGold = curGold;

            // 1. Handle Augment Draft immediately according to Persona priorities
            var pendingDraft = AugmentCatalog.DeserializeStringList(
                battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson, out var pendingDraftJson) ? pendingDraftJson : null);
            if (pendingDraft.Count > 0)
            {
                var pick = ChoosePersonaAugment(persona, pendingDraft);
                battle.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(pick)));
                continue;
            }

            // 2. Handle Black Market Shop according to Persona buying strategy
            if (battle.GetData<bool>(Match3Keys.BattleShopOpen))
            {
                if (stage >= maxStages)
                    return new CampaignTelemetry(
                        Victory: true,
                        FinalStage: stage + 1,
                        SanctumHpLeft: battle.GetData<int>(Match3Keys.BattleSanctumHp),
                        TotalGoldEarned: totalGoldEarned,
                        TotalMoves: totalMoves,
                        MeanCascadeDepth: depths.Count > 0 ? depths.Average() : 1.0,
                        EffectiveBranchingMean: depths.Count > 0 ? 1.0 - 1.0 / depths.Average() : 0.0,
                        DeepCascadesGe15: depths.Count(static d => d >= 15),
                        BossTtkSeconds: bossTtk);

                RunPersonaShopping(battle, persona);
                prevGold = battle.GetData<int>(Match3Keys.BattleGold);
                battle.InvokeStrategy(Match3Keys.ShopNextStageActive);
                continue;
            }

            // 3. Track Boss TTK
            var enemies = BattleRules.DeserializeEnemies(battle.GetData<string>(Match3Keys.BattleEnemiesJson));
            var bossAlive = enemies.Exists(static e => e.IsBoss);
            if (bossAlive && !bossSpawnTime.ContainsKey(stage))
                bossSpawnTime[stage] = simTime;
            else if (!bossAlive && bossSpawnTime.TryGetValue(stage, out var spawnT) && !bossTtk.ContainsKey(stage))
                bossTtk[stage] = Math.Max(0.1, simTime - spawnT);

            // 4. Drive board & battle frame
            var phase = board.GetData<string>(Match3Keys.BoardPhase);
            if (string.Equals(phase, Match3Keys.PhaseReady, StringComparison.Ordinal))
            {
                if (moveInFlight)
                {
                    depths.Add(Math.Max(1, currentMovePeakCombo));
                    moveInFlight = false;
                    currentMovePeakCombo = 0;
                }

                thinkTimer += dt;
                if (thinkTimer >= thinkSeconds)
                {
                    thinkTimer = 0.0;
                    if (TryExecutePersonaSwap(board, persona, rng))
                    {
                        totalMoves++;
                        moveInFlight = true;
                        currentMovePeakCombo = 1;
                    }
                }
            }
            else if (moveInFlight)
            {
                currentMovePeakCombo = Math.Max(currentMovePeakCombo, board.GetData<int>(Match3Keys.BoardCombo));
            }

            host.DriveFrame(dt);
            simTime += dt;
        }

        var finalStage = battle.GetData<int>(Match3Keys.BattleStage);
        var victory = battle.GetData<bool>(Match3Keys.BattleVictory) || finalStage > maxStages;
        var meanD = depths.Count > 0 ? depths.Average() : 1.0;
        return new CampaignTelemetry(
            Victory: victory,
            FinalStage: finalStage,
            SanctumHpLeft: battle.GetData<int>(Match3Keys.BattleSanctumHp),
            TotalGoldEarned: totalGoldEarned,
            TotalMoves: totalMoves,
            MeanCascadeDepth: meanD,
            EffectiveBranchingMean: 1.0 - 1.0 / meanD,
            DeepCascadesGe15: depths.Count(static d => d >= 15),
            BossTtkSeconds: bossTtk);
    }

    private static string ChoosePersonaAugment(PersonaKind persona, List<string> choices)
    {
        if (persona == PersonaKind.Casual)
            return choices[0];

        string[] preferred = persona == PersonaKind.StressExploit
            ? ["color_reduce_4", "board_expand_9", "board_expand_10", "topaz_gold", "overkill_detonate", "bomb_mega_5x5", "combo_perpetual", "god_longinus", "god_eclipse_watch", "sharp_blade"]
            : ["sharp_blade", "combo_mastery_1", "bomb_mastery_1", "lucky_crit", "crit_overload", "bomb_2x2", "natural_special_1", "merc_arsenal", "frost_aura_1", "blood_loan", "god_longinus", "god_eclipse_watch"];

        foreach (var p in preferred)
        {
            if (choices.Contains(p))
                return p;
        }

        return choices[0];
    }

    private static void RunPersonaShopping(ISndEntity battle, PersonaKind persona)
    {
        // Evolve any ready weapons first for non-casual personas.
        if (persona != PersonaKind.Casual)
            TryEvolveAllReadyWeapons(battle);

        var maxRerolls = persona switch
        {
            PersonaKind.Casual => 0,
            PersonaKind.Baseline => 1,
            _ => 2
        };

        for (var round = 0; round <= maxRerolls; round++)
        {
            var boughtAny = true;
            while (boughtAny)
            {
                boughtAny = false;
                var offers = ArsenalCatalog.DeserializeShopOffers(battle.GetData<string>(Match3Keys.BattleShopOffersJson));
                var gold = battle.GetData<int>(Match3Keys.BattleGold);
                var hp = battle.GetData<int>(Match3Keys.BattleSanctumHp);
                var maxHp = battle.GetData<int>(Match3Keys.BattleSanctumMaxHp);

                var bestIdx = -1;
                var bestScore = -1;
                for (var i = 0; i < offers.Count; i++)
                {
                    var o = offers[i];
                    var effectiveCost = o.Cost + (o.WaxSealed ? Match3Balance.WaxSealBreakFee : 0);
                    if (o.Purchased || effectiveCost > gold)
                        continue;

                    var priority = ScoreShopOffer(persona, o, hp, maxHp);
                    if (priority > bestScore)
                    {
                        bestScore = priority;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0 && bestScore > 0)
                {
                    var res = battle.InvokeStrategy(Match3Keys.ShopBuyActive, JsonSerializer.Serialize(new ShopBuyRequest(bestIdx)));
                    if (string.Equals(res?.ToString(), "\"ok\"", StringComparison.Ordinal))
                    {
                        boughtAny = true;
                        // Resolve any augment draft opened by a scroll right away!
                        var draft = AugmentCatalog.DeserializeStringList(
                            battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson, out var draftJson) ? draftJson : null);
                        if (draft.Count > 0)
                            battle.InvokeStrategy(Match3Keys.AugmentPickActive, JsonSerializer.Serialize(new AugmentPickRequest(ChoosePersonaAugment(persona, draft))));
                        if (persona != PersonaKind.Casual)
                            TryEvolveAllReadyWeapons(battle);
                    }
                }
            }

            if (round < maxRerolls)
                battle.InvokeStrategy(Match3Keys.ShopRerollActive);
        }
    }

    private static int ScoreShopOffer(PersonaKind persona, ShopOfferState offer, int hp, int maxHp)
    {
        if (offer.Kind == ShopOfferKind.SanctumHeal)
        {
            if (hp < maxHp - 1 || (maxHp <= 4 && hp < maxHp))
                return 100;
            return persona == PersonaKind.Casual && hp < maxHp ? 70 : 0;
        }

        if (persona == PersonaKind.Casual)
        {
            return offer.Kind switch
            {
                ShopOfferKind.Weapon => 60,
                ShopOfferKind.Accessory => 45,
                ShopOfferKind.Mercenary => 35,
                _ => 0
            };
        }

        if (persona == PersonaKind.Synergized && offer.Kind == ShopOfferKind.Mercenary && offer.ItemId == "merc_nun")
            return 90;

        return offer.Kind switch
        {
            ShopOfferKind.Weapon => 85,
            ShopOfferKind.Accessory => 75,
            ShopOfferKind.Mercenary => 70,
            ShopOfferKind.AugmentScroll => persona == PersonaKind.StressExploit ? 95 : 55,
            _ => 0
        };
    }

    private static void TryEvolveAllReadyWeapons(ISndEntity battle)
    {
        var weapons = ArsenalCatalog.DeserializeWeapons(battle.GetData<string>(Match3Keys.BattleWeaponsJson));
        var accessories = AugmentCatalog.DeserializeStringList(battle.GetData<string>(Match3Keys.BattleAccessoriesJson));
        var stats = BoardStateHelper.GetAugmentStats(battle);
        var ascProfile = Match3Balance.GetProfile(battle.TryGetData<int>(Match3Keys.BattleAscension, out var asc) ? asc : 0);
        var reqEvolve = stats.WeaponEvolveLevel + ascProfile.WeaponEvolveLevelBonus;
        foreach (var w in weapons)
        {
            if (ArsenalCatalog.CanEvolve(w, accessories, reqEvolve))
                battle.InvokeStrategy(Match3Keys.ShopEvolveActive, JsonSerializer.Serialize(new ShopEvolveRequest(w.Id)));
        }
    }

    private static bool TryExecutePersonaSwap(ISndEntity board, PersonaKind persona, Random rng)
    {
        var grid = BoardStateHelper.BuildGrid(board, out var entityMap);
        var w = grid.GetLength(0);
        var h = grid.GetLength(1);
        var augments = BoardStateHelper.GetAugmentStats(board);

        var candidates = new List<(CellPos A, CellPos B, int Priority)>();
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                var posA = new CellPos(x, y);
                if (!entityMap.TryGetValue(posA, out var entA) ||
                    (entA.TryGetData<bool>(Match3Keys.TileLocked, out var lockedA) && lockedA) ||
                    (entA.TryGetData<bool>(Match3Keys.TileBloodstone, out var bloodA) && bloodA))
                    continue;
                if (grid[x, y] is not { } tileA)
                    continue;

                if (x + 1 < w)
                    EvaluateSwapCandidate(grid, entityMap, posA, tileA, new CellPos(x + 1, y), augments, persona, candidates);
                if (y + 1 < h)
                    EvaluateSwapCandidate(grid, entityMap, posA, tileA, new CellPos(x, y + 1), augments, persona, candidates);
            }
        }

        if (candidates.Count == 0)
            return false;

        var chosen = persona == PersonaKind.Casual
            ? candidates[rng.Next(candidates.Count)]
            : PickBestCandidate(candidates, rng);

        var res = board.InvokeStrategy(
            Match3Keys.BoardTrySwapActive,
            JsonSerializer.Serialize(new SwapRequest(chosen.A.X, chosen.A.Y, chosen.B.X, chosen.B.Y)));
        return string.Equals(res?.ToString(), "\"ok\"", StringComparison.Ordinal);
    }

    private static void EvaluateSwapCandidate(
        TileCell?[,] grid,
        Dictionary<CellPos, ISndEntity> entityMap,
        CellPos posA,
        TileCell tileA,
        CellPos posB,
        AugmentBuildStats augments,
        PersonaKind persona,
        List<(CellPos A, CellPos B, int Priority)> candidates)
    {
        if (!entityMap.TryGetValue(posB, out var entB) ||
            (entB.TryGetData<bool>(Match3Keys.TileLocked, out var lockedB) && lockedB) ||
            (entB.TryGetData<bool>(Match3Keys.TileBloodstone, out var bloodB) && bloodB))
            return;
        if (grid[posB.X, posB.Y] is not { } tileB)
            return;

        grid[posA.X, posA.Y] = tileB;
        grid[posB.X, posB.Y] = tileA;
        var res = MatchResolver.Resolve(grid, posA, posB, augments: augments);
        grid[posA.X, posA.Y] = tileA;
        grid[posB.X, posB.Y] = tileB;

        if (!res.HasMatches)
            return;

        var prio = 1;
        if (persona != PersonaKind.Casual)
        {
            if (tileA.Special != SpecialKind.None && tileB.Special != SpecialKind.None)
                prio = 5;
            else if (tileA.Special == SpecialKind.ColorBomb || tileB.Special == SpecialKind.ColorBomb)
                prio = 4;
            else if (res.Spawns.Count > 0)
                prio = 3;
            else if (res.ClearedCells.Count >= 5)
                prio = 2;
        }

        candidates.Add((posA, posB, prio));
    }

    private static (CellPos A, CellPos B, int Priority) PickBestCandidate(
        List<(CellPos A, CellPos B, int Priority)> candidates,
        Random rng)
    {
        var maxP = candidates.Max(static c => c.Priority);
        var best = candidates.Where(c => c.Priority == maxP).ToList();
        return best[rng.Next(best.Count)];
    }

    private static int DriveMoveToReady(OrigoHost host, ISndEntity board, int maxFrames = 600)
    {
        var peakCombo = 1;
        for (var i = 0; i < maxFrames; i++)
        {
            host.DriveFrame(0.05);
            peakCombo = Math.Max(peakCombo, board.GetData<int>(Match3Keys.BoardCombo));
            if (string.Equals(board.GetData<string>(Match3Keys.BoardPhase), Match3Keys.PhaseReady, StringComparison.Ordinal))
                return peakCombo;
        }

        return peakCombo;
    }
}
