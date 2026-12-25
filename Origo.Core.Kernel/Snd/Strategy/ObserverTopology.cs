using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Per-scene-host observer binding topology: centrally manages the "who observes whom"
///     directed graph via bidirectional indices (_incoming / _outgoing). Cross-entity wiring,
///     unwiring, serialization, and load-time recovery are all handled within this class in a
///     self-contained manner, so entities do not need to expose their internal observer state.
///     <para>
///         Data change signal sources are driven by the target entity's
///         <see cref="ISndEntityRawSubscription" />; the topology handles binding lifecycle
///         orchestration — mount/unmount hook dispatch, save/load recovery, teardown on death —
///         but does not hold or proxy the data subscriptions themselves.
///     </para>
/// </summary>
internal sealed class ObserverTopology
{
    private readonly Dictionary<string, HashSet<string>> _incoming = new(StringComparer.Ordinal);
    private readonly ILogger _logger;
    private readonly Dictionary<string, List<ObserverBindingEntry>> _outgoing = new(StringComparer.Ordinal);
    private readonly SndStrategyPool _pool;
    private IStrategyContext? _context;

    public ObserverTopology(SndStrategyPool pool, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(logger);
        _pool = pool;
        _logger = logger;
    }

    internal void BindContext(IStrategyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <summary>
    ///     True when a context has been bound via <see cref="BindContext" />.
    ///     Used by startup orchestration to fail early when the scene host
    ///     is not fully wired before <c>SndContext.Bootstrap</c> runs.
    /// </summary>
    internal bool IsContextBound => _context is not null;

    internal void Mount(ISndEntity observer, ISndEntity target, string observerIndex)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(observer.Name))
            throw new ArgumentException("Observer entity name cannot be null or whitespace.", nameof(observer));
        if (string.IsNullOrWhiteSpace(target.Name))
            throw new ArgumentException("Target entity name cannot be null or whitespace.", nameof(target));
        if (string.IsNullOrWhiteSpace(observerIndex))
            throw new ArgumentException("Observer strategy index cannot be null or whitespace.", nameof(observerIndex));
        var ctx = RequireContext();

        if (target is not ISndEntityRawSubscription rawTarget)
            throw new InvalidOperationException(
                $"Target entity '{target.Name}' does not support observer subscriptions ({nameof(ISndEntityRawSubscription)}).");

        // Check IsTornDown before IsPendingKill: engine wrappers such as
        // GodotSndEntity report IsTornDown=true after manager release while
        // IsPendingKill throws once the backing Core entity has been cleared.
        if (observer is IEntityLifecycle { IsTornDown: true })
            throw new InvalidOperationException(
                $"Observer entity '{observer.Name}' has been torn down and cannot mount observer strategies.");
        if (target is IEntityLifecycle { IsTornDown: true })
            throw new InvalidOperationException(
                $"Target entity '{target.Name}' has been torn down; observer strategies cannot be mounted on it.");
        if (observer.IsPendingKill)
            throw new InvalidOperationException(
                $"Observer entity '{observer.Name}' is pending kill and cannot mount observer strategies.");
        if (target.IsPendingKill)
            throw new InvalidOperationException(
                $"Target entity '{target.Name}' is pending kill; observer strategies cannot be mounted on it.");

        // Observer bindings are scoped to a single scene host (one session).
        // Cross-session mounts would leak subscriptions that teardown cannot
        // resolve; reject them up front. Entities that are not session-bound
        // yet (offline construction, unit tests) skip this check.
        var observerSession = TryGetOwningSession(observer);
        var targetSession = TryGetOwningSession(target);
        if (observerSession is not null && targetSession is not null
            && !ReferenceEquals(observerSession, targetSession))
            throw new InvalidOperationException(
                $"Observer '{observer.Name}' and target '{target.Name}' belong to different sessions; " +
                "observer bindings are scoped to a single scene host.");

        // Mounting the same (observer, target, index) twice would double the
        // data subscription, double-fire OnMounted/OnDataChanged, and double
        // the pool reference — reject it up front (fail-fast), consistent with
        // the passive/active strategy managers' duplicate-mount rejection.
        if (FindBinding(observer.Name, target.Name, observerIndex) is not null)
            throw new InvalidOperationException(
                $"Observer strategy '{observerIndex}' is already mounted from '{observer.Name}' to '{target.Name}'.");

        ObserverStrategyBase? strategy = null;
        var acquired = false;
        ObserverBindingEntry? entry = null;
        var added = false;
        try
        {
            strategy = _pool.GetStrategy<ObserverStrategyBase>(observerIndex);
            acquired = true;

            var keys = ObserverStrategyMetadata.GetDataKeys(strategy.GetType());
            entry = new ObserverBindingEntry
            {
                ObserverName = observer.Name,
                TargetName = target.Name,
                ObserverIndex = observerIndex,
                Strategy = strategy,
                DataKeys = keys,
                TargetEntity = target
            };

            foreach (var key in keys)
            {
                var observerCapture = observer;
                var strategyCapture = strategy;
                var targetCapture = target;
                void wrappedCb(ISndEntity t, TypedData o, TypedData n) =>
                    strategyCapture.OnDataChanged(observerCapture, ctx, targetCapture, key, o, n);
                rawTarget.SubscribeDataRaw(key, wrappedCb, null);
                entry.DataWrappers[key] = wrappedCb;
            }

            AddBinding(entry);
            added = true;

            strategy.OnMounted(observer, ctx, target);

            _logger.Log(LogLevel.Debug, nameof(ObserverTopology),
                new LogMessageBuilder()
                    .AddContext("observerName", observer.Name)
                    .AddContext("targetName", target.Name)
                    .AddContext("observerIndex", observerIndex)
                    .Build("Observer strategy mounted."));
        }
        catch (Exception ex)
        {
            _logger.Log(LogLevel.Warning, nameof(ObserverTopology),
                new LogMessageBuilder()
                    .AddContext("observerName", observer.Name)
                    .AddContext("targetName", target.Name)
                    .AddContext("observerIndex", observerIndex)
                    .Build($"Observer mount failed, rolling back: {ex.Message}"));

            var removedFromTopology = !added;
            if (entry is not null)
            {
                foreach (var (key, wrapper) in entry.DataWrappers)
                {
                    try
                    {
                        rawTarget.UnsubscribeDataRaw(key, wrapper);
                    }
                    catch (Exception unsubEx)
                    {
                        _logger.Log(LogLevel.Warning, nameof(ObserverTopology),
                            new LogMessageBuilder()
                                .AddContext("observerName", observer.Name)
                                .AddContext("targetName", target.Name)
                                .AddContext("observerIndex", observerIndex)
                                .AddContext("dataKey", key)
                                .Build($"Rollback unsubscribe failed after mount failure: {unsubEx.Message}"));
                    }
                }

                if (added)
                    removedFromTopology = RemoveBinding(entry);
            }

            if (acquired && removedFromTopology)
                _pool.ReleaseStrategy(observerIndex);
            throw;
        }
    }

    internal void Unmount(ISndEntity observer, ISndEntity target, string observerIndex)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(observerIndex);
        var ctx = RequireContext();

        var binding = FindBinding(observer.Name, target.Name, observerIndex)
            ?? throw new InvalidOperationException(
                $"Observer strategy '{observerIndex}' is not mounted from '{observer.Name}' to '{target.Name}'.");

        RemoveBinding(binding);

        // Always unsubscribe and notify using the stored binding.TargetEntity
        // (the exact entity instance subscribed during Mount) rather than the
        // caller-supplied target parameter, which could be a stale or replaced
        // instance sharing the same name.
        binding.FullCleanup(observer, ctx, _pool);

        _logger.Log(LogLevel.Debug, nameof(ObserverTopology),
            new LogMessageBuilder()
                .AddContext("observerName", observer.Name)
                .AddContext("targetName", target.Name)
                .AddContext("observerIndex", observerIndex)
                .Build("Observer strategy unmounted."));
    }

    /// <summary>
    ///     Releases all observer strategy references held by a given observer,
    ///     best-effort unsubscribes any remaining data wrappers from their
    ///     stored target entities (without invoking OnUnmounted), and clears
    ///     its outgoing edges. Corresponds to the <c>ReleaseStrategiesOnly</c>
    ///     phase in the entity's overall destruction flow.
    /// </summary>
    internal void ReleaseStrategiesFor(ISndEntity observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!_outgoing.TryGetValue(observer.Name, out var list))
            return;

        var snapshot = list.ToArray();
        RemoveAllOutgoing(observer.Name);

        foreach (var binding in snapshot)
        {
            if (binding.TargetEntity is ISndEntityRawSubscription rawSub)
            {
                foreach (var (key, wrapper) in binding.DataWrappers)
                {
                    try
                    {
                        rawSub.UnsubscribeDataRaw(key, wrapper);
                    }
                    catch
                    {
                        // Best-effort unsubscribe during final release phase.
                    }
                }
            }

            _pool.ReleaseStrategy(binding.ObserverIndex);
        }
    }

    /// <summary>
    ///     Best-effort unsubscribes all remaining bindings across every observer
    ///     in this topology, releases their strategy-pool references, and clears
    ///     both outgoing and incoming indices. Used when a scene host clears all
    ///     entities directly outside per-entity teardown.
    /// </summary>
    internal void ReleaseAllStrategies()
    {
        if (_outgoing.Count == 0 && _incoming.Count == 0)
            return;

        var snapshot = _outgoing.Values.SelectMany(static list => list).ToArray();
        _outgoing.Clear();
        _incoming.Clear();

        List<Exception>? failures = null;
        foreach (var binding in snapshot)
        {
            if (binding.TargetEntity is ISndEntityRawSubscription rawSub)
            {
                foreach (var (key, wrapper) in binding.DataWrappers)
                {
                    try
                    {
                        rawSub.UnsubscribeDataRaw(key, wrapper);
                    }
                    catch
                    {
                        // Best-effort unsubscribe during full scene clear.
                    }
                }
            }

            try
            {
                _pool.ReleaseStrategy(binding.ObserverIndex);
            }
            catch (Exception ex)
            {
                failures ??= [];
                failures.Add(ex);
            }
        }

        if (failures is { Count: 1 })
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures is { Count: > 1 })
            throw new AggregateException(
                $"Multiple observer strategy releases ({failures.Count}) failed during scene clear.",
                failures);
    }

    internal void RecoverBindingsFor(ISndEntity observer,
        IReadOnlyList<StrategyMetaData.ObserverBinding> bindings,
        Func<string, ISndEntity?> resolveTarget)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(bindings);

        foreach (var b in bindings)
        {
            if (b is null || string.IsNullOrWhiteSpace(b.Target))
                throw new InvalidOperationException(
                    $"Observer binding for '{observer.Name}' has an empty target. " +
                    "The save topology is inconsistent and cannot be recovered.");
            if (b.ObserverIndices is null || b.ObserverIndices.Count == 0)
                throw new InvalidOperationException(
                    $"Observer binding for '{observer.Name}' -> '{b.Target}' has no observer indices. " +
                    "The save topology is inconsistent and cannot be recovered.");

            // A binding whose target cannot be resolved means the declared
            // topology references an entity that does not exist in the scene.
            // Fail fast instead of silently dropping the binding.
            var target = resolveTarget(b.Target)
                ?? throw new InvalidOperationException(
                    $"Observer binding for '{observer.Name}' targets '{b.Target}', " +
                    "but no entity with that name exists in the scene. " +
                    "The topology is inconsistent and cannot be mounted.");

            foreach (var index in b.ObserverIndices)
                Mount(observer, target, index);
        }
    }

    internal void TeardownAllBindingsFor(ISndEntity observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!_outgoing.TryGetValue(observer.Name, out var list))
            return;

        var ctx = RequireContext();
        var failures = new List<Exception>();
        foreach (var binding in list.ToArray())
        {
            if (!RemoveBinding(binding))
                continue;

            try
            {
                if (binding.TargetEntity is not null)
                    binding.FullCleanup(observer, ctx, _pool);
                else
                    throw new InvalidOperationException(
                        $"Observer binding '{binding.ObserverIndex}' -> '{binding.TargetName}' " +
                        "has no TargetEntity reference. This is a framework invariant violation — " +
                        "all live bindings must store a TargetEntity reference.");
            }
            catch (Exception ex)
            {
                failures.Add(ex);
            }
        }

        ThrowCollectedFailures(failures);
    }

    /// <summary>
    ///     Returns the names of all observers that currently hold a binding
    ///     targeting the given entity name. O(1) lookup through the incoming
    ///     index maintained by <see cref="AddBinding" /> and
    ///     <see cref="RemoveBinding" />. The returned snapshot is safe to
    ///     iterate while bindings are being removed.
    /// </summary>
    internal IReadOnlyList<string> GetObserverNamesTargeting(string targetName)
    {
        ArgumentNullException.ThrowIfNull(targetName);
        return _incoming.TryGetValue(targetName, out var observers) ? [.. observers] : [];
    }

    internal void RemoveBindingsTargetingFor(ISndEntity observer, string targetName)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!_outgoing.TryGetValue(observer.Name, out var list))
            return;

        var ctx = RequireContext();
        var failures = new List<Exception>();
        foreach (var binding in list.ToArray())
        {
            if (!string.Equals(binding.TargetName, targetName, StringComparison.Ordinal))
                continue;
            if (!RemoveBinding(binding))
                continue;

            try
            {
                if (binding.TargetEntity is not null)
                    binding.FullCleanup(observer, ctx, _pool);
                else
                    throw new InvalidOperationException(
                        $"Observer binding '{binding.ObserverIndex}' -> '{binding.TargetName}' " +
                        "has no TargetEntity reference for cleanup. " +
                        "Bindings recovered from serialization require a scene host to resolve the target.");
            }
            catch (Exception ex)
            {
                failures.Add(ex);
            }
        }

        ThrowCollectedFailures(failures);
    }

    internal IReadOnlyList<StrategyMetaData.ObserverBinding> BuildBindingsFor(string observerName)
    {
        if (!_outgoing.TryGetValue(observerName, out var list) || list.Count == 0)
            return [];

        return [.. list
            .GroupBy(b => b.TargetName, StringComparer.Ordinal)
            .Select(g => new StrategyMetaData.ObserverBinding
            {
                Target = g.Key,
                ObserverIndices = [.. g.Select(b => b.ObserverIndex)]
            })];
    }

    private static void ThrowCollectedFailures(List<Exception> failures)
    {
        if (failures.Count == 0)
            return;
        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        throw new AggregateException(
            $"Observer teardown completed with {failures.Count} failures; later bindings were still cleaned up.",
            failures);
    }

    private IStrategyContext RequireContext()
    {
        return _context
               ?? throw new InvalidOperationException(
                   "ObserverTopology context is not bound. The scene host must call BindContext before mounting observers.");
    }

    private static ISessionRun? TryGetOwningSession(ISndEntity entity)
    {
        try
        {
            return entity.OwningSession;
        }
        catch (InvalidOperationException)
        {
            // Entities created before session binding throw from
            // OwningSession; treat them as unbound.
            return null;
        }
    }

    internal bool HasBinding(ISndEntity observer, IReadOnlySndEntity target, string observerIndex)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(observerIndex);
        return FindBinding(observer.Name, target.Name, observerIndex) is not null;
    }

    private ObserverBindingEntry? FindBinding(string observerName, string targetName, string observerIndex)
    {
        if (!_outgoing.TryGetValue(observerName, out var list))
            return null;

        foreach (var b in list)
            if (string.Equals(b.TargetName, targetName, StringComparison.Ordinal)
                && string.Equals(b.ObserverIndex, observerIndex, StringComparison.Ordinal))
                return b;

        return null;
    }

    private void AddBinding(ObserverBindingEntry entry)
    {
        if (!_outgoing.TryGetValue(entry.ObserverName, out var list))
            _outgoing[entry.ObserverName] = list = [];
        list.Add(entry);

        if (!_incoming.TryGetValue(entry.TargetName, out var observers))
            _incoming[entry.TargetName] = observers = new HashSet<string>(StringComparer.Ordinal);
        observers.Add(entry.ObserverName);
    }

    private bool RemoveBinding(ObserverBindingEntry entry)
    {
        if (!_outgoing.TryGetValue(entry.ObserverName, out var list))
            return false;

        if (!list.Remove(entry))
            return false;
        if (list.Count == 0)
            _outgoing.Remove(entry.ObserverName);

        var stillTargets = list.Any(b => string.Equals(b.TargetName, entry.TargetName, StringComparison.Ordinal));
        if (!stillTargets && _incoming.TryGetValue(entry.TargetName, out var observers))
        {
            observers.Remove(entry.ObserverName);
            if (observers.Count == 0)
                _incoming.Remove(entry.TargetName);
        }

        return true;
    }

    private void RemoveAllOutgoing(string observerName)
    {
        if (!_outgoing.TryGetValue(observerName, out var list))
            return;

        var targets = list.Select(b => b.TargetName).Distinct(StringComparer.Ordinal).ToArray();
        _outgoing.Remove(observerName);

        foreach (var target in targets)
            if (_incoming.TryGetValue(target, out var observers))
            {
                observers.Remove(observerName);
                if (observers.Count == 0)
                    _incoming.Remove(target);
            }
    }
}
