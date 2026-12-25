using System;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;

namespace Origo.Match3Demo.Logic.Strategies;

/// <summary>Session state-machine Push strategy tracking the Match-3 interaction flow stack.</summary>
[StrategyIndex(Match3Keys.FlowPushStrategy)]
public sealed class FlowPushStrategy : StateMachineStrategyBase
{
    /// <inheritdoc />
    public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (context.AfterTop is not null)
        {
            ctx.SessionBlackboard?.SetValue(Match3Keys.FlowStateKey, context.AfterTop);
            ctx.Logger.Log(LogLevel.Debug, "Match3Flow",
                $"Push '{context.AfterTop}' (was '{context.BeforeTop ?? "<empty>"}').");
        }
    }

    /// <inheritdoc />
    public override void OnPushAfterLoad(StateMachineStrategyContext context, IStateMachineContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (context.AfterTop is not null)
        {
            ctx.SessionBlackboard?.SetValue(Match3Keys.FlowStateKey, context.AfterTop);
            ctx.Logger.Log(LogLevel.Info, "Match3Flow",
                $"Replayed state '{context.AfterTop}' after load.");
        }
    }
}

/// <summary>Session state-machine Pop strategy tracking the Match-3 interaction flow stack.</summary>
[StrategyIndex(Match3Keys.FlowPopStrategy)]
public sealed class FlowPopStrategy : StateMachineStrategyBase
{
    /// <inheritdoc />
    public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var next = context.AfterTop ?? Match3Keys.PhaseReady;
        ctx.SessionBlackboard?.SetValue(Match3Keys.FlowStateKey, next);
        ctx.Logger.Log(LogLevel.Debug, "Match3Flow",
            $"Pop '{context.BeforeTop}' -> '{next}'.");
    }

    /// <inheritdoc />
    public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ctx.Logger.Log(LogLevel.Debug, "Match3Flow",
            $"Quit pop '{context.BeforeTop}'.");
    }
}

/// <summary>
///     Cross-entity observer strategy mounted on <c>score_hud</c> watching <c>board</c>'s
///     score, combo, and moves. Bindings persist automatically via <c>observer_indices</c>
///     and restore on load without manual rewiring.
/// </summary>
[StrategyIndex(Match3Keys.HudScoreWatcherObserver)]
[ObserveData(Match3Keys.BoardScore)]
[ObserveData(Match3Keys.BoardCombo)]
[ObserveData(Match3Keys.BoardMoves)]
public sealed class ScoreWatcherObserverStrategy : ObserverStrategyBase
{
    /// <inheritdoc />
    public override void OnMounted(ISndEntity entity, IStrategyContext ctx, ISndEntity target)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(target);
        var score = target.TryGetData<int>(Match3Keys.BoardScore, out var s) ? s : 0;
        var moves = target.TryGetData<int>(Match3Keys.BoardMoves, out var m) ? m : 0;
        var combo = target.TryGetData<int>(Match3Keys.BoardCombo, out var c) ? c : 0;
        var best = target.TryGetData<int>(Match3Keys.BoardBestCombo, out var b) ? b : 0;
        entity.SetData(Match3Keys.HudObservedScore, score);
        entity.SetData(Match3Keys.HudObservedMoves, moves);
        entity.SetData(Match3Keys.HudObservedCombo, combo);
        if (!entity.ContainsData(Match3Keys.HudBestCombo) || best > entity.GetData<int>(Match3Keys.HudBestCombo))
            entity.SetData(Match3Keys.HudBestCombo, best);
        if (!entity.ContainsData(Match3Keys.HudLastScoreDelta))
            entity.SetData(Match3Keys.HudLastScoreDelta, 0);
        if (!entity.ContainsData(Match3Keys.HudUpdateCount))
            entity.SetData(Match3Keys.HudUpdateCount, 0);
    }

    /// <inheritdoc />
    public override void OnDataChanged(
        ISndEntity entity,
        IStrategyContext ctx,
        ISndEntity target,
        string dataKey,
        TypedData oldValue,
        TypedData newValue)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var updates = (entity.TryGetData<int>(Match3Keys.HudUpdateCount, out var prevUpdates) ? prevUpdates : 0) + 1;
        entity.SetData(Match3Keys.HudUpdateCount, updates);

        if (string.Equals(dataKey, Match3Keys.BoardScore, StringComparison.Ordinal) &&
            newValue.TryGetInt32(out var newScore))
        {
            var oldScore = oldValue.TryGetInt32(out var ov) ? ov : 0;
            entity.SetData(Match3Keys.HudObservedScore, newScore);
            entity.SetData(Match3Keys.HudLastScoreDelta, newScore - oldScore);
        }
        else if (string.Equals(dataKey, Match3Keys.BoardMoves, StringComparison.Ordinal) &&
                 newValue.TryGetInt32(out var newMoves))
        {
            entity.SetData(Match3Keys.HudObservedMoves, newMoves);
        }
        else if (string.Equals(dataKey, Match3Keys.BoardCombo, StringComparison.Ordinal) &&
                 newValue.TryGetInt32(out var newCombo))
        {
            entity.SetData(Match3Keys.HudObservedCombo, newCombo);
            var best = entity.TryGetData<int>(Match3Keys.HudBestCombo, out var b) ? b : 0;
            if (newCombo > best)
                entity.SetData(Match3Keys.HudBestCombo, newCombo);
        }
    }
}

/// <summary>
///     Self-destruct initializer on <c>score_hud</c> that mounts the cross-entity
///     <see cref="ScoreWatcherObserverStrategy" /> on <c>board</c> once during
///     <c>AfterSpawn</c>, then unmounts itself. On Save/Load, Origo persists and
///     restores the observer binding automatically.
/// </summary>
[StrategyIndex(Match3Keys.HudInitStrategy)]
public sealed class HudInitStrategy : LifecycleStrategyBase
{
    /// <inheritdoc />
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var board = entity.OwningSession.FindByName(Match3Keys.BoardEntityName);
        if (board is not null)
            entity.MountObserverStrategy(board, Match3Keys.HudScoreWatcherObserver);
        entity.RemoveStrategy(Match3Keys.HudInitStrategy);
    }
}

/// <summary>Marker lifecycle strategy mounted on horizontal line-clear special tiles.</summary>
[StrategyIndex(Match3Keys.SpecialLineHStrategy)]
public sealed class SpecialLineHStrategy : LifecycleStrategyBase
{
}

/// <summary>Marker lifecycle strategy mounted on vertical line-clear special tiles.</summary>
[StrategyIndex(Match3Keys.SpecialLineVStrategy)]
public sealed class SpecialLineVStrategy : LifecycleStrategyBase
{
}

/// <summary>Marker lifecycle strategy mounted on 3x3 bomb special tiles.</summary>
[StrategyIndex(Match3Keys.SpecialBombStrategy)]
public sealed class SpecialBombStrategy : LifecycleStrategyBase
{
}

/// <summary>Marker lifecycle strategy mounted on color-bomb special tiles.</summary>
[StrategyIndex(Match3Keys.SpecialColorBombStrategy)]
public sealed class SpecialColorBombStrategy : LifecycleStrategyBase
{
}
