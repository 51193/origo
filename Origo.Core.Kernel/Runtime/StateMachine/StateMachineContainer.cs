using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Linq;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;

namespace Origo.Core.Runtime.StateMachine;

/// <summary>
///     Manages multiple <see cref="StackStateMachine" /> instances by string key, with lifecycle aligned
///     to strategy pool reference counts. Depends on <see cref="IStateMachineContext" /> rather than a
///     concrete context type, ensuring frontend and backend can share the same state machine semantics.
/// </summary>
internal sealed class StateMachineContainer : IStateMachineContainer
{
    private readonly IStateMachineContext _ctx;
    private readonly List<string> _machineOrder = [];
    private readonly Dictionary<string, StackStateMachine> _machines = new(StringComparer.Ordinal);
    private readonly SndStrategyPool _pool;

    internal StateMachineContainer(SndStrategyPool pool, IStateMachineContext ctx)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(ctx);
        _pool = pool;
        _ctx = ctx;
    }

    /// <summary>Creates or retrieves a <see cref="StackStateMachine" /> by key. Throws if the key already exists with different strategy indices.</summary>
    public StackStateMachine CreateOrGet(string machineKey, string pushStrategyIndex, string popStrategyIndex)
    {
        if (string.IsNullOrWhiteSpace(machineKey))
            throw new ArgumentException("Machine key cannot be null or whitespace.", nameof(machineKey));
        if (string.IsNullOrWhiteSpace(pushStrategyIndex))
            throw new ArgumentException("Push strategy index cannot be null or whitespace.",
                nameof(pushStrategyIndex));
        if (string.IsNullOrWhiteSpace(popStrategyIndex))
            throw new ArgumentException("Pop strategy index cannot be null or whitespace.", nameof(popStrategyIndex));

        if (_machines.TryGetValue(machineKey, out var existing))
        {
            if (existing.PushStrategyIndex != pushStrategyIndex || existing.PopStrategyIndex != popStrategyIndex)
                throw new InvalidOperationException(
                    $"State machine '{machineKey}' already exists with different strategy indices.");

            return existing;
        }

        var sm = new StackStateMachine(machineKey, pushStrategyIndex, popStrategyIndex, _pool, _ctx);
        _machines[machineKey] = sm;
        _machineOrder.Add(machineKey);
        return sm;
    }

    /// <summary>Looks up an existing state machine instance by key.</summary>
    public bool TryGet(string machineKey, [NotNullWhen(true)] out StackStateMachine? machine) =>
        _machines.TryGetValue(machineKey, out machine);

    /// <summary>
    ///     Removes and disposes a state machine by key. Removing a machine
    ///     that is not present throws (fail-fast, consistent with the
    ///     strategy managers' remove contracts).
    /// </summary>
    public void Remove(string machineKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(machineKey);
        if (!_machines.TryGetValue(machineKey, out var sm))
            throw new InvalidOperationException(
                $"State machine '{machineKey}' does not exist in the container.");
        _machines.Remove(machineKey);
        _machineOrder.Remove(machineKey);
        sm.Dispose();
    }

    /// <summary>
    ///     Disposes all state machines and clears the container. Every machine
    ///     is disposed independently; a single failure propagates as-is and
    ///     multiple failures propagate as an <see cref="AggregateException" />
    ///     after all machines are released and the dictionaries are cleared.
    /// </summary>
    public void Clear()
    {
        List<Exception>? failures = null;
        foreach (var sm in _machines.Values)
        {
            try
            {
                sm.Dispose();
            }
            catch (Exception ex)
            {
                failures ??= [];
                failures.Add(ex);
            }
        }

        _machines.Clear();
        _machineOrder.Clear();

        ThrowDisposeFailures(failures);
    }

    /// <summary>Executes <see cref="StackStateMachine.FlushAfterLoad" /> for all state machines in insertion order after loading.</summary>
    public void FlushAllAfterLoad()
        => ForEachMachine(sm => sm.FlushAfterLoad());

    /// <summary>Pops all state machine stacks at runtime, one by one.</summary>
    public void PopAllRuntime()
        => ForEachMachine(static sm =>
        {
            var initialDepth = sm.Snapshot().Count;
            var maxPops = Math.Max(64, initialDepth * 4 + 16);
            var pops = 0;
            while (sm.TryPopRuntime(out _))
            {
                if (++pops > maxPops)
                    throw new InvalidOperationException(
                        $"State machine '{sm.MachineKey}' did not converge after {maxPops} runtime pops: " +
                        "an OnPopRuntime hook keeps pushing states without terminating.");
            }
        });

    /// <summary>
    ///     Pops all state machine stacks during the quit process, one by one.
    ///     Each stack level's quit hook is attempted even when an earlier level
    ///     (or an earlier machine) throws: a throwing hook leaves its level on
    ///     the stack, so the level is dropped without replaying hooks and the
    ///     lower levels still receive their quit hooks. The level to drop is
    ///     derived from a snapshot taken <b>before</b> the hook ran, so a hook
    ///     that mutates the stack (throws or returns after pushing) cannot
    ///     re-run a level, skip one, or keep the loop running forever. Failures
    ///     are aggregated so one broken hook cannot strand the rest.
    /// </summary>
    public void PopAllOnQuit()
    {
        var failures = new List<Exception>();
        foreach (var sm in EnumerateMachinesInInsertionOrder())
        {
            while (true)
            {
                // Snapshot before the hook: a throwing hook may have pushed or
                // popped levels, and force-removing the current top would then
                // re-run the same failing level forever or skip a hook. Guard
                // Snapshot() inside try/catch so a machine disposed mid-teardown
                // cannot abort remaining machines' quit hooks.
                IReadOnlyList<string> beforePop;
                try
                {
                    beforePop = sm.Snapshot();
                }
                catch (Exception snapshotEx)
                {
                    failures.Add(snapshotEx);
                    break;
                }

                bool popped;
                try
                {
                    popped = sm.TryPopOnQuit(out _);
                }
                catch (Exception ex)
                {
                    // The hook threw before the machine removed the top level.
                    // Record the failure and drop the level that the pre-call
                    // snapshot identified as the top, then continue with the
                    // remaining levels.
                    failures.Add(ex);
                    try
                    {
                        ForcePopOnQuit(sm, beforePop);
                    }
                    catch (Exception forceEx)
                    {
                        // The machine cannot be unwound without hooks; stop at
                        // this machine, but keep the remaining machines alive.
                        failures.Add(forceEx);
                        break;
                    }

                    continue;
                }

                if (!popped)
                    break;

                // A hook may push replacement levels and return normally, so
                // the stack never shrinks. Detect the no-progress iteration and
                // drop the level identified by the pre-hook snapshot instead, so
                // the loop always terminates.
                IReadOnlyList<string> afterPop;
                try
                {
                    afterPop = sm.Snapshot();
                }
                catch (Exception snapshotEx)
                {
                    failures.Add(snapshotEx);
                    break;
                }

                if (afterPop.Count < beforePop.Count)
                    continue;

                try
                {
                    ForcePopOnQuit(sm, beforePop);
                }
                catch (Exception forceEx)
                {
                    failures.Add(forceEx);
                    break;
                }
            }
        }

        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1)
            throw new AggregateException(
                "Multiple state machine quit hooks failed; the remaining machines were still released.",
                failures);
    }

    /// <summary>
    ///     Removes the top level of the pre-hook snapshot without invoking its
    ///     quit hook. Used after a throwing quit hook (and after a no-progress
    ///     pop where the hook pushed a level and returned) so the remaining
    ///     levels of the same machine still run their quit hooks during teardown.
    /// </summary>
    private static void ForcePopOnQuit(StackStateMachine machine, IReadOnlyList<string> beforePop)
    {
        if (beforePop.Count == 0)
            return;

        ((IStateMachine)machine).RestoreStackWithoutHooks([.. beforePop.Take(beforePop.Count - 1)]);
    }

    private void ForEachMachine(Action<StackStateMachine> action)
    {
        foreach (var sm in EnumerateMachinesInInsertionOrder())
            action(sm);
    }

    /// <summary>Serializes all state machines to a DataSource node.</summary>
    public DataSourceNode SerializeToNode(DataSourceConverterRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        var payload = new StateMachineContainerPayload();
        foreach (var key in _machineOrder)
        {
            if (!_machines.TryGetValue(key, out var sm))
                throw new InvalidOperationException($"StateMachineContainer order contains missing key '{key}'.");
            payload.Machines.Add(new StateMachineEntryPayload
            {
                Key = key,
                PushIndex = sm.PushStrategyIndex,
                PopIndex = sm.PopStrategyIndex,
                Stack = [.. sm.Snapshot()]
            });
        }

        return registry.Write(payload);
    }

    /// <summary>Restores all state machines from a DataSource node (without triggering hooks). Use together with <see cref="FlushAllAfterLoad" />.</summary>
    public void DeserializeFromNode(DataSourceNode serializedNode,
        DataSourceConverterRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(serializedNode);
        ArgumentNullException.ThrowIfNull(registry);
        var payload = registry.Read<StateMachineContainerPayload>(serializedNode);
        if (payload?.Machines is null)
            throw new InvalidOperationException("StateMachineContainer payload.machines is required.");

        var (newOrder, newMachines) = ValidateAndCreateMachines(payload);
        AtomicSwapAndDisposeOld(newOrder, newMachines);
    }

    private (List<string> order, Dictionary<string, StackStateMachine> machines)
        ValidateAndCreateMachines(StateMachineContainerPayload payload)
    {
        var newOrder = new List<string>(payload.Machines.Count);
        var newMachines = new Dictionary<string, StackStateMachine>(payload.Machines.Count, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            foreach (var entry in payload.Machines)
            {
                if (entry is null)
                    throw new InvalidOperationException("StateMachineEntry cannot be null.");
                if (string.IsNullOrWhiteSpace(entry.Key))
                    throw new InvalidOperationException("StateMachineEntry key is required.");
                if (!seen.Add(entry.Key))
                    throw new InvalidOperationException($"Duplicate state machine key '{entry.Key}' in payload.");
                if (string.IsNullOrWhiteSpace(entry.PushIndex))
                    throw new InvalidOperationException($"StateMachineEntry '{entry.Key}' missing push index.");
                if (string.IsNullOrWhiteSpace(entry.PopIndex))
                    throw new InvalidOperationException($"StateMachineEntry '{entry.Key}' missing pop index.");
                if (entry.Stack is null)
                    throw new InvalidOperationException($"StateMachineEntry '{entry.Key}' stack is required.");

                var sm = new StackStateMachine(entry.Key, entry.PushIndex, entry.PopIndex, _pool, _ctx);
                // Register before restoring: a corrupt stack must not leave the
                // newly created machine (and its two pool references) outside
                // the catch cleanup below.
                newMachines[entry.Key] = sm;
                newOrder.Add(entry.Key);
                ((IStateMachine)sm).RestoreStackWithoutHooks(entry.Stack);
            }
        }
        catch
        {
            foreach (var sm in newMachines.Values)
            {
                try
                {
                    sm.Dispose();
                }
                catch
                {
                    // Best-effort rollback: never mask the original validation/creation failure
                    // or skip releasing remaining newly created machines.
                }
            }

            throw;
        }

        return (newOrder, newMachines);
    }

    private void AtomicSwapAndDisposeOld(
        List<string> newOrder,
        Dictionary<string, StackStateMachine> newMachines)
    {
        var oldMachines = new Dictionary<string, StackStateMachine>(_machines, StringComparer.Ordinal);
        _machines.Clear();
        _machineOrder.Clear();

        foreach (var key in newOrder)
        {
            _machineOrder.Add(key);
            _machines[key] = newMachines[key];
        }

        List<Exception>? failures = null;
        foreach (var sm in oldMachines.Values)
        {
            try
            {
                sm.Dispose();
            }
            catch (Exception ex)
            {
                failures ??= [];
                failures.Add(ex);
            }
        }

        ThrowDisposeFailures(failures);
    }

    private static void ThrowDisposeFailures(List<Exception>? failures)
    {
        if (failures is null || failures.Count == 0)
            return;
        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        throw new AggregateException(
            $"Multiple state machines ({failures.Count}) failed to dispose.",
            failures);
    }

    private IEnumerable<StackStateMachine> EnumerateMachinesInInsertionOrder()
    {
        foreach (var key in _machineOrder.ToArray())
        {
            if (!_machines.TryGetValue(key, out var sm))
                continue;
            yield return sm;
        }
    }

    IStateMachine IStateMachineContainer.CreateOrGet(string machineKey, string pushStrategyIndex, string popStrategyIndex)
        => CreateOrGet(machineKey, pushStrategyIndex, popStrategyIndex);

    bool IStateMachineContainer.TryGet(string machineKey, [NotNullWhen(true)] out IStateMachine? machine)
    {
        var result = _machines.TryGetValue(machineKey, out var sm);
        machine = sm;
        return result;
    }
}
