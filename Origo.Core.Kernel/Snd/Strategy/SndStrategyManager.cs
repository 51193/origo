using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Per-entity passive strategy manager. Stores strategies acquired from
///     the <see cref="SndStrategyPool" /> in relative execution order and
///     dispatches lifecycle hooks (AfterSpawn, AfterLoad, BeforeSave,
///     BeforeQuit, BeforeDead) via snapshot iteration.
///     <para>
///         Recovery is all-or-nothing: if any strategy fails validation
///         during <c>RecoverStrategiesOnly</c>, all previously recovered
///         strategies are released before the exception propagates.
///     </para>
/// </summary>
internal sealed class SndStrategyManager
{
    private const string _logTag = nameof(SndStrategyManager);
    private readonly ILogger _logger;
    private readonly SndStrategyPool _pool;
    private readonly List<StrategyEntry> _processBuffer = [];
    private readonly List<StrategyEntry> _strategies = [];

    public SndStrategyManager(SndStrategyPool pool, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(pool);
        _pool = pool;
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    internal void RecoverStrategiesOnly(IEnumerable<string> indices)
    {
        var registeredIndices = SndStrategyPool.RequireDistinctIndices(indices, "LifecycleIndices");
        if (registeredIndices.Length > 0)
            _pool.SealRegistration();
        ReleaseStrategiesOnly();
        try
        {
            foreach (var index in registeredIndices)
            {
                var strategy = _pool.GetStrategy<BaseStrategy>(index);
                if (strategy is LifecycleStrategyBase lifecycleStrategy)
                {
                    var order = _pool.GetLifecycleOrder(index);
                    var phase = _pool.GetLifecyclePhase(index);
                    InsertSorted(new StrategyEntry
                    { Index = index, Strategy = lifecycleStrategy, Order = order, Phase = phase });
                }
                else
                {
                    _pool.ReleaseStrategy(index);
                    throw new InvalidOperationException(
                        $"Strategy '{index}' (type '{strategy.GetType().FullName}') is not a LifecycleStrategyBase " +
                        "and cannot be recovered as an entity strategy. " +
                        "Entity strategies must inherit from LifecycleStrategyBase.");
                }
            }
        }
        catch
        {
            ReleaseStrategiesOnly();
            throw;
        }

        // Per-entity recovery detail: keep it out of the Info stream.
        _logger.Log(LogLevel.Debug, _logTag,
            new LogMessageBuilder().Build($"Strategies recovered: {_strategies.Count}."));
    }

    internal void ReleaseStrategiesOnly()
    {
        foreach (var entry in _strategies)
        {
            entry.Removed = true;
            _pool.ReleaseStrategy(entry.Index);
        }

        _strategies.Clear();
        _processBuffer.Clear();
    }

    internal void TriggerAfterSpawn(ISndEntity entity, IStrategyContext ctx)
        => TriggerAll((s, e, c) => s.AfterSpawn(e, c), entity, ctx);

    internal void TriggerAfterLoad(ISndEntity entity, IStrategyContext ctx)
        => TriggerAll((s, e, c) => s.AfterLoad(e, c), entity, ctx);

    internal void TriggerBeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        => TriggerAll((s, e, c) => s.BeforeSave(e, c), entity, ctx);

    internal void TriggerBeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        => TriggerAll((s, e, c) => s.BeforeQuit(e, c), entity, ctx);

    internal void TriggerBeforeDead(ISndEntity entity, IStrategyContext ctx)
        => TriggerAll((s, e, c) => s.BeforeDead(e, c), entity, ctx);

    private void TriggerAll<TCtx>(
        Action<LifecycleStrategyBase, ISndEntity, TCtx> hook,
        ISndEntity entity,
        TCtx ctx)
    {
        foreach (var s in _strategies.ToArray())
        {
            if (s.Removed) continue;
            hook(s.Strategy, entity, ctx);
        }
    }

    internal IReadOnlyCollection<string> GetStrategyIndices() => [.. _strategies.Select(s => s.Index)];

    internal bool HasMounted(string index)
    {
        for (var i = 0; i < _strategies.Count; i++)
            if (string.Equals(_strategies[i].Index, index, StringComparison.Ordinal))
                return true;
        return false;
    }

    public void Add(ISndEntity entity, string index, IStrategyContext ctx)
    {
        if (HasMounted(index))
            throw new InvalidOperationException(
                $"Strategy '{index}' is already mounted on entity '{entity.Name}'. " +
                "Remove the existing strategy before adding it again.");

        var order = _pool.GetLifecycleOrder(index);
        var phase = _pool.GetLifecyclePhase(index);
        var strategy = _pool.GetStrategy<LifecycleStrategyBase>(index);
        var entry = new StrategyEntry { Index = index, Strategy = strategy, Order = order, Phase = phase };

        InsertSorted(entry);
        try
        {
            strategy.AfterAdd(entity, ctx);
        }
        catch
        {
            // The strategy may have removed itself through the public API
            // inside AfterAdd, which already released the pool reference.
            // Only release when the entry is still present; a second release
            // would throw and mask the original AfterAdd failure.
            if (_strategies.Remove(entry))
                _pool.ReleaseStrategy(index);

            throw;
        }

        _logger.Log(LogLevel.Debug, _logTag, new LogMessageBuilder()
            .AddContext("entityName", entity.Name)
            .AddContext("strategyIndex", index)
            .Build("Strategy added."));
    }

    /// <summary>
    ///     Dynamically removes a mounted strategy, firing its <c>BeforeRemove</c> hook.
    ///     Removing a strategy that is not mounted throws.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="index" /> is not mounted on the entity.</exception>
    public void Remove(ISndEntity entity, string index, IStrategyContext ctx)
    {
        var i = -1;
        for (var idx = _strategies.Count - 1; idx >= 0; idx--)
        {
            if (string.Equals(_strategies[idx].Index, index, StringComparison.Ordinal))
            {
                i = idx;
                break;
            }
        }

        if (i < 0)
            throw new InvalidOperationException(
                $"Strategy '{index}' is not mounted on entity '{entity.Name}'.");

        var entry = _strategies[i];
        entry.Removed = true;
        _strategies.RemoveAt(i);
        try
        {
            entry.Strategy.BeforeRemove(entity, ctx);
        }
        finally
        {
            _pool.ReleaseStrategy(index);
        }

        _logger.Log(LogLevel.Debug, _logTag, new LogMessageBuilder()
            .AddContext("entityName", entity.Name)
            .AddContext("strategyIndex", index)
            .Build("Strategy removed."));
    }

    public void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        _processBuffer.Clear();
        _processBuffer.AddRange(_strategies);
        try
        {
            foreach (var entry in _processBuffer)
            {
                if (entry.Removed) continue;
                entry.Strategy.Process(entity, delta, ctx);
            }
        }
        finally
        {
            _processBuffer.Clear();
        }
    }

    public void ProcessPhase(ISndEntity entity, double delta, IStrategyContext ctx, int phase)
    {
        var hasPhase = false;
        for (var i = 0; i < _strategies.Count; i++)
        {
            if (_strategies[i].Phase == phase)
            {
                hasPhase = true;
                break;
            }
        }

        if (!hasPhase)
            return;

        _processBuffer.Clear();
        for (var i = 0; i < _strategies.Count; i++)
        {
            var entry = _strategies[i];
            if (entry.Phase == phase)
                _processBuffer.Add(entry);
        }

        try
        {
            foreach (var entry in _processBuffer)
            {
                if (entry.Removed) continue;
                entry.Strategy.Process(entity, delta, ctx);
            }
        }
        finally
        {
            _processBuffer.Clear();
        }
    }

    private void InsertSorted(StrategyEntry entry)
    {
        var order = entry.Order;
        var insertIndex = _strategies.Count;
        for (var i = 0; i < _strategies.Count; i++)
            if (_strategies[i].Order > order)
            {
                insertIndex = i;
                break;
            }

        _strategies.Insert(insertIndex, entry);
    }

    private sealed class StrategyEntry
    {
        public required string Index { get; init; }
        public required LifecycleStrategyBase Strategy { get; init; }
        public required int Order { get; init; }
        public required int Phase { get; init; }
        public bool Removed { get; set; }
    }
}
