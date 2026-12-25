using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;

namespace Origo.TestSupport;

/// <summary>Initializes an entity <c>count</c> value and increments it per frame.</summary>
public abstract class SharedFrameCounterStrategy : LifecycleStrategyBase
{
    /// <inheritdoc/>
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx) =>
        entity.SetData("count", 0);

    /// <inheritdoc/>
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        var count = entity.GetData<int>("count");
        entity.SetData("count", count + 1);
    }
}

/// <summary>Active strategy that doubles integer inputs and echoes other inputs.</summary>
public abstract class SharedEchoActiveStrategy : ActiveStrategyBase
{
    /// <inheritdoc/>
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input) =>
        input is int i ? i * 2 : input;
}

/// <summary>Lifecycle strategy whose hooks intentionally do nothing.</summary>
public abstract class SharedNoopLifecycleStrategy : LifecycleStrategyBase
{
}

/// <summary>State machine strategy whose hooks intentionally do nothing.</summary>
public abstract class SharedNoopStateMachineStrategy : StateMachineStrategyBase
{
}
