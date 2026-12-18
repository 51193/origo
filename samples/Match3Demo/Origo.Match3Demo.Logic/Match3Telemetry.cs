using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Origo.Match3Demo.Logic;

/// <summary>
///     Structured behavioral telemetry event emitted across input, Match-3 board resolution,
///     2D combat pressure, Black Market Shop decisions, and Hextech draft funnels.
/// </summary>
public sealed class Match3TelemetryEvent
{
    public int Schema { get; set; } = 1;
    public long Seq { get; set; }
    public string Utc { get; set; } = string.Empty;
    public string RunId { get; set; } = string.Empty;
    public double ElapsedSeconds { get; set; }
    public int Stage { get; set; }
    public string Difficulty { get; set; } = "Normal";
    public string Event { get; set; } = string.Empty;
    public Dictionary<string, object?> Data { get; set; } = [];
}

/// <summary>
///     Single-threaded pure-C# telemetry bus and stateless-strategy accumulator store for Match3Demo.
///     Shared pooled Origo SND strategies remain strictly stateless while delegating observational
///     timers and per-move/per-stage funnel counters here.
/// </summary>
public static class Match3Telemetry
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false
    };

    private static long _seq;
    private static string _runId = "run-init";
    private static double _elapsedSeconds;
    private static int _currentStage = 1;
    private static BattleDifficulty _currentDifficulty = BattleDifficulty.Normal;

    // Observational board-move accumulators (never affect deterministic SND gameplay)
    private static float _readyIdleSeconds;
    private static float _moveAnimSeconds;
    private static int _moveTotalWaves;
    private static int _moveTotalCleared;
    private static int _moveTotalScore;
    private static int _movePeakCombo;
    private static bool _moveDeadlockShuffled;

    // Observational battle-stage accumulators
    private static float _heartbeatAccum;
    private static float _stageElapsed;
    private static int _stageStartMoves;
    private static float _bossSpawnElapsed = -1f;
    private static int _trackedBossVariant;
    private static int _trackedBossMaxHp;

    /// <summary>Raised synchronously whenever a telemetry event is emitted.</summary>
    public static event Action<Match3TelemetryEvent>? EventEmitted;

    /// <summary>True when at least one listener is attached (avoids per-event allocations otherwise).</summary>
    public static bool HasListeners => EventEmitted is not null;

    /// <summary>Current run identifier stamped onto emitted telemetry events.</summary>
    public static string CurrentRunId => _runId;

    /// <summary>Current run elapsed combat/session seconds tracked by the telemetry clock.</summary>
    public static double ElapsedSeconds => _elapsedSeconds;

    /// <summary>Begins a fresh telemetry run context, resetting all sequence and observational counters.</summary>
    public static void BeginRun(string? runId, BattleDifficulty difficulty, int stage = 1, int startMoves = 0)
    {
        _seq = 0;
        _runId = string.IsNullOrWhiteSpace(runId)
            ? $"run-{Guid.NewGuid().ToString("N")[..8]}"
            : runId;
        _elapsedSeconds = 0.0;
        _currentStage = Math.Max(1, stage);
        _currentDifficulty = difficulty;

        _readyIdleSeconds = 0f;
        _moveAnimSeconds = 0f;
        _moveTotalWaves = 0;
        _moveTotalCleared = 0;
        _moveTotalScore = 0;
        _movePeakCombo = 0;
        _moveDeadlockShuffled = false;

        _heartbeatAccum = 0f;
        _stageElapsed = 0f;
        _stageStartMoves = startMoves;
        _bossSpawnElapsed = -1f;
        _trackedBossVariant = 0;
        _trackedBossMaxHp = 0;
    }

    /// <summary>Advances the active run clock and returns true when a 1.0s combat heartbeat should be emitted.</summary>
    public static bool TickBattleClock(float dt, int stage, BattleDifficulty difficulty, out float stageElapsed)
    {
        if (dt > 0f)
        {
            _elapsedSeconds += dt;
            _stageElapsed += dt;
            _heartbeatAccum += dt;
        }

        _currentStage = Math.Max(1, stage);
        _currentDifficulty = difficulty;
        stageElapsed = _stageElapsed;
        if (_heartbeatAccum >= 1.0f)
        {
            _heartbeatAccum -= 1.0f;
            return true;
        }

        return false;
    }

    /// <summary>Accumulates idle think time while the board is in <c>ready</c> phase during active play.</summary>
    public static void TickBoardIdle(float dt)
    {
        if (dt > 0f)
            _readyIdleSeconds += dt;
    }

    /// <summary>Resets idle think-time accumulation (called while paused, in shop/draft, or in menus).</summary>
    public static void ResetBoardIdle() => _readyIdleSeconds = 0f;

    /// <summary>Accumulates board animation time while resolving a move.</summary>
    public static void TickBoardAnimating(float dt)
    {
        if (dt > 0f)
            _moveAnimSeconds += dt;
    }

    /// <summary>Consumes accumulated idle think time in milliseconds and resets per-move counters.</summary>
    public static int ConsumeThinkTimeAndBeginMove(bool validMove)
    {
        var idleMs = (int)MathF.Round(_readyIdleSeconds * 1000f);
        _readyIdleSeconds = 0f;
        if (validMove)
        {
            _moveAnimSeconds = 0f;
            _moveTotalWaves = 0;
            _moveTotalCleared = 0;
            _moveTotalScore = 0;
            _movePeakCombo = 1;
            _moveDeadlockShuffled = false;
        }

        return idleMs;
    }

    /// <summary>Records one cleared BFS wave inside the active move.</summary>
    public static void RecordMoveWave(int waveCells, int waveScore, int combo)
    {
        _moveTotalWaves++;
        _moveTotalCleared += waveCells;
        _moveTotalScore += waveScore;
        _movePeakCombo = Math.Max(_movePeakCombo, combo);
    }

    /// <summary>Marks that the active move triggered a deadlock shuffle before settling.</summary>
    public static void MarkMoveDeadlockShuffled() => _moveDeadlockShuffled = true;

    /// <summary>Emits <c>board_move_settled</c> if any waves cleared during the active move, then resets accumulators.</summary>
    public static void FlushMoveSettled(int moveIdx, int boardSize, int colorCount, int lockedTiles)
    {
        if (_moveTotalWaves <= 0)
            return;

        if (HasListeners)
        {
            Emit("board_move_settled", new Dictionary<string, object?>
            {
                ["move_idx"] = moveIdx,
                ["peak_combo"] = Math.Max(1, _movePeakCombo),
                ["total_waves"] = _moveTotalWaves,
                ["total_cleared"] = _moveTotalCleared,
                ["total_score_delta"] = _moveTotalScore,
                ["anim_duration_s"] = Math.Round(_moveAnimSeconds, 3),
                ["board_size"] = boardSize,
                ["color_count"] = colorCount,
                ["locked_tiles"] = lockedTiles,
                ["deadlock_shuffled"] = _moveDeadlockShuffled
            });
        }

        _moveTotalWaves = 0;
    }

    /// <summary>Records Boss spawn timestamp and emits <c>battle_boss_spawn</c>.</summary>
    public static void RecordBossSpawn(int stage, int variant, int maxHp)
    {
        _bossSpawnElapsed = _stageElapsed;
        _trackedBossVariant = variant;
        _trackedBossMaxHp = maxHp;
        if (HasListeners)
        {
            Emit("battle_boss_spawn", new Dictionary<string, object?>
            {
                ["boss_variant"] = variant,
                ["boss_hp"] = maxHp
            }, stage);
        }
    }

    /// <summary>Checks whether a tracked Boss has been slain and emits <c>battle_boss_killed</c> with exact TTK.</summary>
    public static void CheckBossKilled(int stage, bool bossStillAlive)
    {
        if (_bossSpawnElapsed < 0f || bossStillAlive)
            return;

        var ttk = Math.Max(0.05f, _stageElapsed - _bossSpawnElapsed);
        _bossSpawnElapsed = -1f;
        if (HasListeners)
        {
            Emit("battle_boss_killed", new Dictionary<string, object?>
            {
                ["boss_variant"] = _trackedBossVariant,
                ["boss_max_hp"] = _trackedBossMaxHp,
                ["ttk_s"] = Math.Round(ttk, 2)
            }, stage);
        }
    }

    /// <summary>Consumes elapsed stage duration and move count when a stage clears, resetting stage timers.</summary>
    public static (float StageDuration, int MovesInStage) ConsumeStageClearMetrics(int currentBoardMoves)
    {
        var dur = _stageElapsed;
        var moves = Math.Max(0, currentBoardMoves - _stageStartMoves);
        _stageElapsed = 0f;
        _stageStartMoves = currentBoardMoves;
        _heartbeatAccum = 0f;
        return (dur, moves);
    }

    /// <summary>Emits a structured telemetry event with arbitrary key-value payload fields.</summary>
    public static void Emit(string eventName, Dictionary<string, object?>? data = null, int? stageOverride = null)
    {
        var handler = EventEmitted;
        if (handler is null || string.IsNullOrWhiteSpace(eventName))
            return;

        _seq++;
        var ev = new Match3TelemetryEvent
        {
            Schema = 1,
            Seq = _seq,
            Utc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            RunId = _runId,
            ElapsedSeconds = Math.Round(_elapsedSeconds, 3),
            Stage = stageOverride ?? _currentStage,
            Difficulty = _currentDifficulty == BattleDifficulty.BloodMoon ? "BloodMoon" : "Normal",
            Event = eventName,
            Data = data ?? []
        };
        handler(ev);
    }

    /// <summary>Serializes a single telemetry event to one compact JSONL line.</summary>
    public static string SerializeLine(Match3TelemetryEvent ev)
    {
        ArgumentNullException.ThrowIfNull(ev);
        return JsonSerializer.Serialize(ev, _jsonOptions);
    }
}
