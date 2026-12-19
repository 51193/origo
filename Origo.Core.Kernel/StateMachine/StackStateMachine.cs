using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd.Strategy;

namespace Origo.Core.StateMachine;

/// <summary>
///     A string-stack state machine: runtime <see cref="Push" /> invokes the push strategy's <see cref="StateMachineStrategyBase.OnPushRuntime" />;
///     post-load flush invokes <see cref="StateMachineStrategyBase.OnPushAfterLoad" />;
///     runtime pop invokes the Pop strategy's <see cref="StateMachineStrategyBase.OnPopRuntime" />;
///     quit-time staged pop invokes <see cref="StateMachineStrategyBase.OnPopBeforeQuit" />.
/// </summary>
internal sealed class StackStateMachine : IStateMachine, IDisposable
{
    private readonly IStateMachineContext _ctx;
    private readonly SndStrategyPool _pool;
    private readonly StateMachineStrategyBase _popStrategy;
    private readonly StateMachineStrategyBase _pushStrategy;
    private readonly List<StackEntry> _stack = [];
    private readonly HashSet<StackEntry> _poppingEntries = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;

    internal StackStateMachine(
        string machineKey,
        string pushStrategyIndex,
        string popStrategyIndex,
        SndStrategyPool pool,
        IStateMachineContext ctx)
    {
        ArgumentNullException.ThrowIfNull(machineKey);
        ArgumentNullException.ThrowIfNull(pushStrategyIndex);
        ArgumentNullException.ThrowIfNull(popStrategyIndex);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(ctx);
        MachineKey = machineKey;
        PushStrategyIndex = pushStrategyIndex;
        PopStrategyIndex = popStrategyIndex;
        _pool = pool;
        _ctx = ctx;

        _pushStrategy = _pool.GetStrategy<StateMachineStrategyBase>(PushStrategyIndex);
        try
        {
            _popStrategy = _pool.GetStrategy<StateMachineStrategyBase>(PopStrategyIndex);
        }
        catch
        {
            _pool.ReleaseStrategy(PushStrategyIndex);
            throw;
        }
    }

    /// <summary>Releases the pool references for the Push and Pop strategies.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        // Release both references even if the first release throws
        // (reference-count mismatch), preserving both exceptions if both fail.
        Exception? pushEx = null;
        try
        {
            _pool.ReleaseStrategy(PushStrategyIndex);
        }
        catch (Exception ex)
        {
            pushEx = ex;
        }

        try
        {
            _pool.ReleaseStrategy(PopStrategyIndex);
        }
        catch (Exception popEx)
        {
            if (pushEx is not null)
                throw new AggregateException(
                    "Failed to release both Push and Pop state machine strategies.",
                    [pushEx, popEx]);
            throw;
        }

        if (pushEx is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(pushEx).Throw();
    }

    /// <summary>The logical key of this state machine in the container.</summary>
    public string MachineKey { get; }

    /// <summary>The index of the push strategy in the strategy pool.</summary>
    public string PushStrategyIndex { get; }

    /// <summary>The index of the pop strategy in the strategy pool.</summary>
    public string PopStrategyIndex { get; }

    /// <summary>
    ///     Runtime push: pushes the value to the top of the stack, then invokes
    ///     the push strategy's <see cref="StateMachineStrategyBase.OnPushRuntime" />.
    ///     When the hook throws, the pushed value is rolled back before the
    ///     exception propagates, so a failed push leaves the stack unchanged.
    /// </summary>
    public void Push(string value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("State machine stack value cannot be null/empty.", nameof(value));

        var beforeTop = PeekTopOrNull();
        var entry = new StackEntry(value);
        _stack.Add(entry);
        var afterTop = PeekTopOrNull();

        var context = new StateMachineStrategyContext(MachineKey, beforeTop, afterTop);
        try
        {
            _pushStrategy.OnPushRuntime(context, _ctx);
        }
        catch
        {
            _stack.Remove(entry);
            throw;
        }
    }

    /// <summary>Runtime pop: invokes the Pop strategy's <see cref="StateMachineStrategyBase.OnPopRuntime" />, then removes the top of the stack.</summary>
    public bool TryPopRuntime([NotNullWhen(true)] out string? popped)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return TryPopCore(out popped, (c) => _popStrategy.OnPopRuntime(c, _ctx));
    }

    /// <summary>Quit-time pop: invokes the Pop strategy's <see cref="StateMachineStrategyBase.OnPopBeforeQuit" />, then removes the top of the stack.</summary>
    internal bool TryPopOnQuit([NotNullWhen(true)] out string? popped)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return TryPopCore(out popped, (c) => _popStrategy.OnPopBeforeQuit(c, _ctx));
    }

    bool IStateMachine.TryPopOnQuit([NotNullWhen(true)] out string? popped) => TryPopOnQuit(out popped);

    private bool TryPopCore(
        [NotNullWhen(true)] out string? popped,
        Action<StateMachineStrategyContext> popAction)
    {
        popped = null;
        var targetIndex = _stack.Count - 1;
        while (targetIndex >= 0 && _poppingEntries.Contains(_stack[targetIndex]))
            targetIndex--;
        if (targetIndex < 0)
            return false;

        var willPopEntry = _stack[targetIndex];
        var beforeTop = willPopEntry.Value;
        var afterTopIndex = targetIndex - 1;
        while (afterTopIndex >= 0 && _poppingEntries.Contains(_stack[afterTopIndex]))
            afterTopIndex--;
        var afterTop = afterTopIndex >= 0 ? _stack[afterTopIndex].Value : null;

        var context = new StateMachineStrategyContext(MachineKey, beforeTop, afterTop);
        _poppingEntries.Add(willPopEntry);
        try
        {
            popAction(context);
        }
        finally
        {
            _poppingEntries.Remove(willPopEntry);
        }

        _stack.Remove(willPopEntry);
        popped = beforeTop;
        return true;
    }

    /// <summary>Peeks at the top element without popping. found is false when the stack is empty.</summary>
    public (bool found, string? top) Peek()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_stack.Count == 0) return (false, null);
        return (true, _stack[^1].Value);
    }

    /// <summary>Returns a read-only snapshot of the stack (from bottom to top).</summary>
    public IReadOnlyList<string> Snapshot()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var result = new string[_stack.Count];
        for (var i = 0; i < _stack.Count; i++)
            result[i] = _stack[i].Value;
        return result;
    }

    /// <summary>Restores stack contents from a snapshot without triggering any strategy hooks. Use together with <see cref="FlushAfterLoad" />.</summary>
    void IStateMachine.RestoreStackWithoutHooks(IReadOnlyList<string> stackBottomToTop)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(stackBottomToTop);

        // Validate every entry before mutating _stack so malformed snapshots
        // leave the existing stack untouched.
        var restored = new List<StackEntry>(stackBottomToTop.Count);
        foreach (var v in stackBottomToTop)
        {
            if (string.IsNullOrWhiteSpace(v))
                throw new InvalidOperationException("State machine snapshot contains null/empty value.");
            restored.Add(new StackEntry(v));
        }

        _stack.Clear();
        _stack.AddRange(restored);
    }

    /// <summary>After loading, invokes the push strategy's <see cref="StateMachineStrategyBase.OnPushAfterLoad" /> for each layer in bottom-to-top order.</summary>
    internal void FlushAfterLoad()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var snapshot = Snapshot();
        for (var i = 0; i < snapshot.Count; i++)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var beforeTop = i == 0 ? null : snapshot[i - 1];
            var afterTop = snapshot[i];
            var context = new StateMachineStrategyContext(MachineKey, beforeTop, afterTop);
            _pushStrategy.OnPushAfterLoad(context, _ctx);
        }
    }

    void IStateMachine.FlushAfterLoad() => FlushAfterLoad();

    private string? PeekTopOrNull() => _stack.Count == 0 ? null : _stack[^1].Value;

    private sealed class StackEntry(string value)
    {
        public string Value { get; } = value;
    }
}
