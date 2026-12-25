using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;

namespace Origo.Core.Tests;

public partial class StateMachineTests
{
    private static readonly AsyncLocal<List<string>?> _smPushEvents = new();
    private static readonly AsyncLocal<List<string>?> _smAfterLoadEvents = new();
    private static readonly AsyncLocal<List<string>?> _smPopRemoveEvents = new();
    private static readonly AsyncLocal<List<string>?> _smPopQuitEvents = new();
    private static readonly AsyncLocal<List<string>?> _smPopOrderProbeEvents = new();
    private static readonly AsyncLocal<List<string>?> _smThrowOnTopQuitEvents = new();
    private static readonly AsyncLocal<List<string>?> _smPushThenThrowEvents = new();
    private static readonly AsyncLocal<bool?> _smPushThenThrowPushed = new();
    private static readonly AsyncLocal<StackStateMachine?> _smPushThenThrowMachine = new();
    private static readonly AsyncLocal<List<string>?> _smPushThenReturnEvents = new();
    private static readonly AsyncLocal<bool?> _smPushThenReturnPushed = new();
    private static readonly AsyncLocal<StackStateMachine?> _smPushThenReturnMachine = new();

    private static void ResetStrategyHooks()
    {
        _smPushEvents.Value = null;
        _smAfterLoadEvents.Value = null;
        _smPopRemoveEvents.Value = null;
        _smPopQuitEvents.Value = null;
        _smPopOrderProbeEvents.Value = null;
        _smThrowOnTopQuitEvents.Value = null;
        _smPushThenThrowEvents.Value = null;
        SmPushThenThrowOnQuitStrategy.Reset();
        _smPushThenReturnEvents.Value = null;
        SmPushThenReturnOnQuitStrategy.Reset();
    }

    [StrategyIndex("sm.push.test")]
    private sealed class SmPushStrategy : StateMachineStrategyBase
    {
        public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            _smPushEvents.Value?.Add($"push:runtime:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");

        public override void OnPushAfterLoad(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            _smAfterLoadEvents.Value?.Add($"push:afterload:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");
    }

    [StrategyIndex("sm.pop.test")]
    private sealed class SmPopStrategy : StateMachineStrategyBase
    {
        public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            _smPopRemoveEvents.Value?.Add($"pop:runtime:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");

        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            _smPopQuitEvents.Value?.Add($"pop:beforeQuit:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");
    }

    [StrategyIndex("sm.pop.throw")]
    private sealed class SmThrowOnQuitStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            throw new InvalidOperationException("quit hook failure");
    }

    [StrategyIndex("sm.pop.orderprobe")]
    private sealed class SmPopOrderProbeStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            _smPopOrderProbeEvents.Value?.Add(context.MachineKey);
    }

    /// <summary>
    ///     Records each quit-time pop and throws only when the popped top is
    ///     "boom", so a test can prove that a throwing quit hook does not strand
    ///     the lower levels of the same machine.
    /// </summary>
    [StrategyIndex("sm.pop.throw_on_top")]
    private sealed class SmThrowOnTopQuitStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _smThrowOnTopQuitEvents.Value?.Add($"quit:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");
            if (context.BeforeTop == "boom")
                throw new InvalidOperationException("quit hook failure on top level");
        }
    }

    /// <summary>
    ///     Mutates the stack (pushes a level) and then throws on the first
    ///     quit-time pop of "boom". Proves that force-popping after a throwing
    ///     hook uses the pre-hook snapshot, so the machine terminates instead of
    ///     re-running the failing level forever, and the lower levels still run
    ///     their quit hooks.
    /// </summary>
    [StrategyIndex("sm.pop.push_then_throw")]
    private sealed class SmPushThenThrowOnQuitStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _smPushThenThrowEvents.Value?.Add($"quit:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");
            if (context.BeforeTop != "boom" || _smPushThenThrowPushed.Value == true)
                return;

            _smPushThenThrowPushed.Value = true;
            _smPushThenThrowMachine.Value!.Push("extra");
            throw new InvalidOperationException("quit hook pushed a level then threw");
        }

        public static void Reset()
        {
            _smPushThenThrowMachine.Value = null;
            _smPushThenThrowPushed.Value = false;
        }
    }

    /// <summary>
    ///     Mutates the stack (pushes a level) and then returns normally on the
    ///     first quit-time pop of "boom". Proves that a no-progress pop is
    ///     detected from the pre-hook snapshot, so quit terminates with bounded
    ///     hook invocations instead of repeatedly popping the pushed level, and
    ///     the lower levels still run their quit hooks.
    /// </summary>
    [StrategyIndex("sm.pop.push_then_return")]
    private sealed class SmPushThenReturnOnQuitStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _smPushThenReturnEvents.Value?.Add($"quit:{context.BeforeTop ?? "null"}->{context.AfterTop ?? "null"}");
            if (context.BeforeTop != "boom" || _smPushThenReturnPushed.Value == true)
                return;

            _smPushThenReturnPushed.Value = true;
            _smPushThenReturnMachine.Value!.Push("extra");
        }

        public static void Reset()
        {
            _smPushThenReturnMachine.Value = null;
            _smPushThenReturnPushed.Value = false;
        }
    }
}
