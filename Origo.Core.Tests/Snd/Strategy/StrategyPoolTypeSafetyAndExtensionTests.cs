using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Origo.Core.Abstractions.Entity;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Xunit;

namespace Origo.Core.Tests;

public class StrategyPoolTypeSafetyAndExtensionTests
{
    [Fact]
    public void GetStrategy_WrongBranchGeneric_ThrowsInvalidOperation()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolEntityStrategy());
        pool.Register(() => new PoolStateMachineStrategy());

        Assert.Throws<InvalidOperationException>(() => pool.GetStrategy<StateMachineStrategyBase>("pool.entity"));
        Assert.Throws<InvalidOperationException>(() => pool.GetStrategy<LifecycleStrategyBase>("pool.sm"));
    }

    [Fact]
    public void GetStrategy_WrongBranchGeneric_DoesNotLeakReferenceCount()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolEntityStrategy());

        Assert.Throws<InvalidOperationException>(() => pool.GetStrategy<StateMachineStrategyBase>("pool.entity"));

        var first = pool.GetStrategy<LifecycleStrategyBase>("pool.entity");
        pool.ReleaseStrategy("pool.entity");
        var second = pool.GetStrategy<LifecycleStrategyBase>("pool.entity");

        Assert.NotSame(first, second);
    }

    [Fact]
    public void StackStateMachine_WhenSecondAcquireFails_ReleasesFirstAcquire()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolStateMachineStrategy());
        var runtime = TestFactory.CreateRuntime();
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var sndContext = new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "initial", "entry.json"));

        Assert.Throws<InvalidOperationException>(() =>
            new StackStateMachine("machine", "pool.sm", "missing.pop", pool, sndContext.StateMachineContext));

        var first = pool.GetStrategy<StateMachineStrategyBase>("pool.sm");
        pool.ReleaseStrategy("pool.sm");
        var second = pool.GetStrategy<StateMachineStrategyBase>("pool.sm");

        Assert.NotSame(first, second);
    }

    [Fact]
    public void RecoverStrategiesOnly_WithNonLifecycleStrategy_Throws()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolActiveStrategy());
        pool.Register(() => new PoolEntityStrategy());

        var mgr = new SndStrategyManager(pool, NullLogger.Instance);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            mgr.RecoverStrategiesOnly(["pool.active_for_entity"]));
        Assert.Contains("LifecycleStrategyBase", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RecoverStrategiesOnly_LogsSummaryAtDebugLevel()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolEntityStrategy());
        var logger = new TestLogger();
        var mgr = new SndStrategyManager(pool, logger);

        mgr.RecoverStrategiesOnly(["pool.entity"]);

        Assert.Empty(logger.Infos);
        Assert.Contains(logger.Debugs, entry => entry.Contains("Strategies recovered: 1.", StringComparison.Ordinal));
    }

    [Fact]
    public void RecoverStrategiesOnly_WithOnlyValidStrategies_Succeeds()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolEntityStrategy());

        var mgr = new SndStrategyManager(pool, NullLogger.Instance);

        var ex = Record.Exception(() =>
            mgr.RecoverStrategiesOnly(["pool.entity"]));
        Assert.Null(ex);
    }

    [Fact]
    public void RecoverStrategiesOnly_DuplicateIndex_ThrowsBeforeAcquiring()
    {
        var logger = new TestLogger();
        var pool = new SndStrategyPool(logger);
        pool.Register(() => new PoolEntityStrategy());
        var mgr = new SndStrategyManager(pool, logger);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            mgr.RecoverStrategiesOnly(["pool.entity", "pool.entity"]));
        Assert.Contains("more than once", ex.Message, StringComparison.Ordinal);
        Assert.Empty(mgr.GetStrategyIndices());
        pool.LogPoolLeaks();
        Assert.DoesNotContain(logger.Warnings, warning => warning.Contains("Strategy leak", StringComparison.Ordinal));
    }

    [Fact]
    public void Recover_DuplicateActiveIndex_ThrowsBeforeAcquiring()
    {
        var logger = new TestLogger();
        var pool = new SndStrategyPool(logger);
        pool.Register(() => new PoolActiveStrategy());
        var mgr = new ActiveStrategyManager(pool);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            mgr.Recover(["pool.active_for_entity", "pool.active_for_entity"]));
        Assert.Contains("more than once", ex.Message, StringComparison.Ordinal);
        pool.LogPoolLeaks();
        Assert.DoesNotContain(logger.Warnings, warning => warning.Contains("Strategy leak", StringComparison.Ordinal));
    }

    [Fact]
    public void Register_AbstractStrategyType_Throws()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);

        Assert.Throws<InvalidOperationException>(() =>
            pool.Register(typeof(AbstractPoolStrategy), () => new PoolEntityStrategy()));
    }

    [Fact]
    public void Register_DuplicateIndex_Throws()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new PoolEntityStrategy());

        var ex = Assert.Throws<InvalidOperationException>(() =>
            pool.Register(() => new PoolEntityStrategy()));
        Assert.Contains("already registered", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GetStrategy_FactoryReturnsNull_ThrowsInvalidOperation()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(typeof(PoolEntityStrategy), () => null!);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            pool.GetStrategy<LifecycleStrategyBase>("pool.entity"));
        Assert.Contains("returned null", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Register_StrategyWithMutableStaticField_Throws()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            pool.Register(() => new MutableStaticFieldStrategy()));
        Assert.Contains("invalid members", ex.Message, StringComparison.Ordinal);
        Assert.Contains("_count", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Register_StrategyWithMutableStaticReadonlyReferenceField_Throws()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            pool.Register(() => new MutableStaticReadonlyListStrategy()));
        Assert.Contains("invalid members", ex.Message, StringComparison.Ordinal);
        Assert.Contains("_items", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Register_StrategyWithWritableStaticProperty_Throws()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            pool.Register(() => new WritableStaticPropertyStrategy()));
        Assert.Contains("invalid members", ex.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(WritableStaticPropertyStrategy.Value), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Register_StrategyWithConstAndDeeplyImmutableStaticReadonlyFields_Succeeds()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);

        var ex = Record.Exception(() => pool.Register(() => new DeeplyImmutableStaticFieldsStrategy()));
        Assert.Null(ex);

        var strategy = pool.GetStrategy<LifecycleStrategyBase>(DeeplyImmutableStaticFieldsStrategy.IndexConst);
        Assert.NotNull(strategy);
        pool.ReleaseStrategy(DeeplyImmutableStaticFieldsStrategy.IndexConst);
    }

    [StrategyIndex("pool.entity")]
    private sealed class PoolEntityStrategy : LifecycleStrategyBase
    {
    }

    [StrategyIndex("pool.sm")]
    private sealed class PoolStateMachineStrategy : StateMachineStrategyBase
    {
    }

    [StrategyIndex("pool.active_for_entity")]
    private sealed class PoolActiveStrategy : ActiveStrategyBase
    {
        public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input) => null;
    }

    [StrategyIndex("pool.mutable_static_field")]
    private sealed class MutableStaticFieldStrategy : LifecycleStrategyBase
    {
        private static int _count;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            entity.SetData("count", ++_count);
    }

    [StrategyIndex("pool.mutable_static_readonly_list")]
    private sealed class MutableStaticReadonlyListStrategy : LifecycleStrategyBase
    {
        private static readonly List<int> _items = [];

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => _items.Add(1);
    }

    [StrategyIndex("pool.writable_static_property")]
    private sealed class WritableStaticPropertyStrategy : LifecycleStrategyBase
    {
        public static int Value { get; set; }

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => Value++;
    }

    [StrategyIndex(IndexConst)]
    private sealed class DeeplyImmutableStaticFieldsStrategy : LifecycleStrategyBase
    {
        public const string IndexConst = "pool.deeply_immutable_static";
        private static readonly string _label = "immutable";
        private static readonly DataKey<int> _hpKey = new("hp");
        private static readonly ImmutableArray<string> _tags = ["alpha", "beta"];

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            _ = _label;
            _ = _hpKey;
            _ = _tags;
        }
    }
}

[StrategyIndex("pool.abstract")]
public abstract class AbstractPoolStrategy : LifecycleStrategyBase
{
}
