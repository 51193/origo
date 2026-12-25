using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public sealed class SndReentrancyAndPoolHardeningTests
{
    private static readonly AsyncLocal<int> s_unmountCount = new();
    private static readonly AsyncLocal<bool> s_secondStrategyRan = new();
    private static readonly AsyncLocal<int> s_beforeRemoveCount = new();

    [StrategyIndex("test.reentrant.unmount.primary")]
    private sealed class PrimaryReentrantUnmountObserver : ObserverStrategyBase
    {
        public override void OnUnmounted(ISndEntity self, IStrategyContext ctx, ISndEntity target)
        {
            self.UnmountObserverStrategy(target, "test.reentrant.unmount.secondary");
        }
    }

    [StrategyIndex("test.reentrant.unmount.secondary")]
    private sealed class SecondaryCountingObserver : ObserverStrategyBase
    {
        public override void OnUnmounted(ISndEntity self, IStrategyContext ctx, ISndEntity target)
        {
            s_unmountCount.Value++;
        }
    }

    [StrategyIndex("test.mount.self_unmount_throw")]
    private sealed class SelfUnmountThrowingObserver : ObserverStrategyBase
    {
        public override void OnMounted(ISndEntity self, IStrategyContext ctx, ISndEntity target)
        {
            self.UnmountObserverStrategy(target, "test.mount.self_unmount_throw");
            throw new InvalidProgramException("Expected OnMounted failure after self-unmount.");
        }
    }

    [StrategyIndex("test.remove_other.first")]
    private sealed class RemoveOtherFirstStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity self, double delta, IStrategyContext ctx)
        {
            self.RemoveStrategy("test.remove_other.second");
        }
    }

    [StrategyIndex("test.remove_other.second")]
    private sealed class RemoveOtherSecondStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity self, double delta, IStrategyContext ctx)
        {
            s_secondStrategyRan.Value = true;
        }
    }

    [StrategyIndex("test.remove_self.reentrant")]
    private sealed class SelfReentrantRemoveStrategy : LifecycleStrategyBase
    {
        public override void BeforeRemove(ISndEntity self, IStrategyContext ctx)
        {
            s_beforeRemoveCount.Value++;
            if (s_beforeRemoveCount.Value <= 2)
                self.RemoveStrategy("test.remove_self.reentrant");
        }
    }

    [StrategyIndex("test.invalid.readonly_list")]
    private sealed class ReadonlyListStrategy : LifecycleStrategyBase
    {
        private readonly List<int> _items = [];
        public int Count => _items.Count;
    }

    [StrategyIndex("test.invalid.readonly_array")]
    private sealed class ReadonlyArrayStrategy : LifecycleStrategyBase
    {
        private readonly int[] _buffer = [1, 2];
        public int Length => _buffer.Length;
    }

    private sealed class DummyDisposable : IDisposable
    {
        public void Dispose()
        {
        }
    }

    [StrategyIndex("test.invalid.readonly_disposable")]
    private sealed class ReadonlyDisposableStrategy : LifecycleStrategyBase, IDisposable
    {
        private readonly DummyDisposable _handle = new();
        public void Dispose() => _handle.Dispose();
    }

    [StrategyIndex("test.invalid.readonly_immutable_builder")]
    private sealed class ReadonlyImmutableBuilderStrategy : LifecycleStrategyBase
    {
        private readonly ImmutableArray<int>.Builder _builder = ImmutableArray.CreateBuilder<int>();
        public int Count => _builder.Count;
    }

    [StrategyIndex("test.valid.readonly_immutable")]
    private sealed class ReadonlyImmutableStrategy : LifecycleStrategyBase
    {
        private readonly string _tag = "ok";
        private readonly int _limit = 42;
        private readonly ImmutableArray<int> _weights = [1, 2, 3];
        public int Summary => _tag.Length + _limit + _weights.Length;
    }

    [StrategyIndex("test.non_strategy_type")]
    private sealed class NotAStrategy;

    [Fact]
    public void ObserverTopology_TeardownAllBindings_ReentrantUnmount_DoesNotDoubleReleaseOrDoubleNotify()
    {
        s_unmountCount.Value = 0;
        var world = TestFactory.CreateSndWorld();
        world.RegisterStrategy(() => new PrimaryReentrantUnmountObserver());
        world.RegisterStrategy(() => new SecondaryCountingObserver());

        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        host.BindWorld(world);
        var stubContext = new StrategyTestContext();
        host.BindContext(new StubSndContext(), new SndHookContexts(stubContext, stubContext, stubContext));

        var target = host.CreateEntity(new SndMetaFluentBuilder("Target").Build());
        var observerA = host.CreateEntity(new SndMetaFluentBuilder("ObserverA").Build());
        var observerB = host.CreateEntity(new SndMetaFluentBuilder("ObserverB").Build());

        observerA.MountObserverStrategy(target, "test.reentrant.unmount.primary");
        observerA.MountObserverStrategy(target, "test.reentrant.unmount.secondary");
        observerB.MountObserverStrategy(target, "test.reentrant.unmount.secondary");

        ((IEntityLifecycle)observerA).TeardownObserverBindings();

        Assert.Equal(1, s_unmountCount.Value);

        ((IEntityLifecycle)observerB).TeardownObserverBindings();
        Assert.Equal(2, s_unmountCount.Value);
    }

    [Fact]
    public void ObserverTopology_Mount_SelfUnmountThenThrow_PreservesOriginalExceptionAndPoolRefCount()
    {
        var world = TestFactory.CreateSndWorld();
        world.RegisterStrategy(() => new SelfUnmountThrowingObserver());

        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        host.BindWorld(world);
        var stubContext = new StrategyTestContext();
        host.BindContext(new StubSndContext(), new SndHookContexts(stubContext, stubContext, stubContext));

        var target = host.CreateEntity(new SndMetaFluentBuilder("Target").Build());
        var observer = host.CreateEntity(new SndMetaFluentBuilder("Observer").Build());

        var ex = Assert.Throws<InvalidProgramException>(
            () => observer.MountObserverStrategy(target, "test.mount.self_unmount_throw"));
        Assert.Contains("Expected OnMounted failure", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SndStrategyManager_Process_SkipsStrategyRemovedEarlierInSamePass()
    {
        s_secondStrategyRan.Value = false;
        var world = TestFactory.CreateSndWorld();
        world.RegisterStrategy(() => new RemoveOtherFirstStrategy());
        world.RegisterStrategy(() => new RemoveOtherSecondStrategy());

        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        host.BindWorld(world);
        var stubContext = new StrategyTestContext();
        host.BindContext(new StubSndContext(), new SndHookContexts(stubContext, stubContext, stubContext));

        var entity = host.CreateEntity(new SndMetaFluentBuilder("Actor")
            .AddLifecycleStrategy("test.remove_other.first")
            .AddLifecycleStrategy("test.remove_other.second")
            .Build());

        host.ProcessAll(0.016);

        Assert.False(s_secondStrategyRan.Value);
        Assert.False(entity.HasStrategy("test.remove_other.second"));
    }

    [Fact]
    public void SndStrategyManager_Remove_ReentrantSelfRemoveInBeforeRemove_ThrowsNotMounted()
    {
        s_beforeRemoveCount.Value = 0;
        var world = TestFactory.CreateSndWorld();
        world.RegisterStrategy(() => new SelfReentrantRemoveStrategy());

        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        host.BindWorld(world);
        var stubContext = new StrategyTestContext();
        host.BindContext(new StubSndContext(), new SndHookContexts(stubContext, stubContext, stubContext));

        var entity = host.CreateEntity(new SndMetaFluentBuilder("Actor")
            .AddLifecycleStrategy("test.remove_self.reentrant")
            .Build());

        var ex = Assert.Throws<InvalidOperationException>(
            () => entity.RemoveStrategy("test.remove_self.reentrant"));
        Assert.Contains("not mounted", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, s_beforeRemoveCount.Value);
    }

    [Fact]
    public void SndStrategyPool_ValidateStrategyType_RejectsReadonlyMutableFieldsAndAllowsImmutable()
    {
        Assert.False(SndStrategyPool.ValidateStrategyType(typeof(ReadonlyListStrategy), out var listMembers));
        Assert.Contains("_items", listMembers, StringComparison.Ordinal);

        Assert.False(SndStrategyPool.ValidateStrategyType(typeof(ReadonlyArrayStrategy), out var arrayMembers));
        Assert.Contains("_buffer", arrayMembers, StringComparison.Ordinal);

        Assert.False(SndStrategyPool.ValidateStrategyType(typeof(ReadonlyDisposableStrategy), out var dispMembers));
        Assert.Contains("_handle", dispMembers, StringComparison.Ordinal);

        Assert.False(SndStrategyPool.ValidateStrategyType(typeof(ReadonlyImmutableBuilderStrategy), out var builderMembers));
        Assert.Contains("_builder", builderMembers, StringComparison.Ordinal);

        Assert.False(SndStrategyPool.ValidateStrategyType(typeof(ReadonlyNativeIntStrategy), out var nintMembers));
        Assert.Contains("_ptr", nintMembers, StringComparison.Ordinal);
        Assert.Contains("_uptr", nintMembers, StringComparison.Ordinal);

        Assert.True(SndStrategyPool.ValidateStrategyType(typeof(ReadonlyImmutableStrategy), out var validMembers));
        Assert.Equal(string.Empty, validMembers);
    }

    [StrategyIndex("test.invalid.readonly_native_int")]
    private sealed class ReadonlyNativeIntStrategy : LifecycleStrategyBase
    {
        private readonly nint _ptr = IntPtr.Zero;
        private static readonly nuint _uptr = UIntPtr.Zero;
        public (nint, nuint) Touch() => (_ptr, _uptr);
    }

    [Fact]
    public void SndStrategyPool_Register_RejectsNonStrategyTypeAndMismatchedFactoryReturn()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        Assert.Throws<ArgumentException>(() =>
            pool.Register(typeof(NotAStrategy), () => new ReadonlyImmutableStrategy()));

        pool.Register(typeof(ReadonlyImmutableStrategy), () => new RemoveOtherFirstStrategy());
        Assert.Throws<InvalidOperationException>(() =>
            pool.GetStrategy<LifecycleStrategyBase>("test.valid.readonly_immutable"));
    }

    [Fact]
    public void SndEntity_UnmountObserverStrategy_WhitespaceIndex_ThrowsArgumentException()
    {
        var world = TestFactory.CreateSndWorld();
        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        host.BindWorld(world);
        var stubContext = new StrategyTestContext();
        host.BindContext(new StubSndContext(), new SndHookContexts(stubContext, stubContext, stubContext));

        var entity = host.CreateEntity(new SndMetaFluentBuilder("Actor").Build());
        Assert.Throws<ArgumentException>(() => entity.UnmountObserverStrategy(entity, "   "));
    }

    private sealed class StubSndContext : ISndContext
    {
        public ISndContextRuntime Runtime => throw new NotImplementedException();
        public ISndContextState State => throw new NotImplementedException();
        public ISndContextPersistence Persistence => throw new NotImplementedException();
        public ISndContextContent Content => throw new NotImplementedException();
        public void Bootstrap() => throw new NotImplementedException();
        public void Shutdown() => throw new NotImplementedException();
    }
}
