using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Runtime;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public class AutoInitializerGuardTests
{
    [Fact]
    public void SndWorld_RegisterStrategy_WithStatefulInstanceField_Throws()
    {
        var world = TestFactory.CreateSndWorld();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            world.RegisterStrategy(() => new StatefulFieldAutoInitStrategy()));
        Assert.Contains("invalid members", ex.Message, StringComparison.Ordinal);
        // The guard must reject this strategy for its instance field, not for any other shape violation.
        Assert.Contains("_counter", ex.Message, StringComparison.Ordinal);

        // The rejected type really carries mutable per-instance state: the counter
        // advanced by the lifecycle hook is what makes the pooled strategy stateful.
        var strategy = new StatefulFieldAutoInitStrategy();
        strategy.Process(new StubSndEntity("e"), 0.016, NullSndContext.Instance);
        Assert.Equal(1, strategy.Counter);
    }

    [Fact]
    public void SndWorld_RegisterStrategy_WithWritableInstanceProperty_Throws()
    {
        var world = TestFactory.CreateSndWorld();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            world.RegisterStrategy(() => new PropertyStatefulAutoInitStrategy()));
        Assert.Contains("invalid members", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SndWorld_RegisterStrategy_WithOnlyStaticFields_Succeeds()
    {
        var world = TestFactory.CreateSndWorld();

        world.RegisterStrategy(() => new StatelessAutoInitStrategy());

        var strategy = world.StrategyPool.GetStrategy<LifecycleStrategyBase>("auto.init.stateless.local");
        Assert.NotNull(strategy);
    }

    [Fact]
    public void DiscoverAndRegisterStrategies_WithBroadSkipPrefixes_ReturnsZero()
    {
        var logger = new TestLogger();
        var world = TestFactory.CreateSndWorld(logger: logger);

        var registered = OrigoAutoInitializer.DiscoverAndRegisterStrategies(
            world, logger, ["Origo"]);

        Assert.Equal(0, registered);
    }

    [StrategyIndex(IndexConst)]
    private sealed class AnnotatedStrategy : LifecycleStrategyBase
    {
        public const string IndexConst = "annotated.strategy";
    }

    [StrategyIndex(IndexConst)]
    private sealed class StatefulFieldAutoInitStrategy : LifecycleStrategyBase
    {
        public const string IndexConst = "auto.init.stateful.local";
        private int _counter;

        public int Counter => _counter;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => _counter++;
    }

    [StrategyIndex(IndexConst)]
    private sealed class StatelessAutoInitStrategy : LifecycleStrategyBase
    {
        public const string IndexConst = "auto.init.stateless.local";
        private static readonly string _tag = "stateless";

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => _ = _tag;
    }

    [StrategyIndex(IndexConst)]
    private sealed class PropertyStatefulAutoInitStrategy : LifecycleStrategyBase
    {
        public const string IndexConst = "auto.init.stateful.property.local";
        public int Counter { get; set; }
    }

    [Fact]
    public void SndWorld_RegisterStrategy_WithReadonlyInstanceField_Succeeds()
    {
        var world = TestFactory.CreateSndWorld();

        world.RegisterStrategy(() => new ReadonlyFieldStrategy());

        var strategy = world.StrategyPool.GetStrategy<LifecycleStrategyBase>("auto.init.readonly.local");
        Assert.NotNull(strategy);
    }

    [Fact]
    public void DiscoverAndRegisterStrategies_SkippingTestAssembly_DoesNotRegisterFromSkippedAssembly()
    {
        var logger = new TestLogger();
        var world = TestFactory.CreateSndWorld(logger: logger);
        var n = OrigoAutoInitializer.DiscoverAndRegisterStrategies(world, logger, ["Origo.Core.Tests"]);
        Assert.Equal(0, n);
    }

    [Fact]
    public void DiscoverAndRegisterStrategies_AdditionalAssemblies_ScansDeduplicatesOverridesSkipAndFailsFastOnNull()
    {
        // Prefix with "System." so _defaultSkipPrefixes automatically skips this dynamic
        // assembly in all other tests (zero AppDomain cross-test pollution).
        var assemblyName = $"System.OrigoDynDisc_{Guid.NewGuid():N}";
        var strategyIndex = $"dyn.strategy.{Guid.NewGuid():N}";
        var dynAssembly = EmitStatelessStrategyAssembly(assemblyName, strategyIndex);

        // 1. Default skip prefixes skip the dynamic assembly when additionalAssemblies is omitted.
        var logger = new TestLogger();
        var worldSkipped = TestFactory.CreateSndWorld(logger: logger);
        var skippedCount = OrigoAutoInitializer.DiscoverAndRegisterStrategies(
            worldSkipped, logger, ["Origo.Core.Tests"]);
        Assert.Equal(0, skippedCount);
        Assert.False(worldSkipped.StrategyPool.IsRegistered(strategyIndex));

        // 2. Null element in additionalAssemblies fails fast BEFORE mutating StrategyPool.
        var worldNull = TestFactory.CreateSndWorld(logger: logger);
        Assert.Throws<ArgumentException>(() =>
            OrigoAutoInitializer.DiscoverAndRegisterStrategies(
                worldNull, logger, ["Origo.Core.Tests"], [dynAssembly, null!]));
        Assert.False(worldNull.StrategyPool.IsRegistered(strategyIndex));

        // 3. Passing [dynAssembly, dynAssembly] overrides skipPrefixes and deduplicates cleanly.
        var worldAdditional = TestFactory.CreateSndWorld(logger: logger);
        var additionalCount = OrigoAutoInitializer.DiscoverAndRegisterStrategies(
            worldAdditional, logger, ["Origo.Core.Tests"], [dynAssembly, dynAssembly]);
        Assert.Equal(1, additionalCount);
        Assert.True(worldAdditional.StrategyPool.IsRegistered(strategyIndex));

        // 4. Passing an already-loaded non-skipped assembly alongside dynAssembly does not double-register.
        var worldNoDouble = TestFactory.CreateSndWorld(logger: logger);
        var noDoubleCount = OrigoAutoInitializer.DiscoverAndRegisterStrategies(
            worldNoDouble, logger, ["Origo.Core.Tests"], [typeof(Origo.Core.OrigoHost).Assembly, dynAssembly]);
        Assert.Equal(1, noDoubleCount);
        Assert.True(worldNoDouble.StrategyPool.IsRegistered(strategyIndex));

        // 5. End-to-end OrigoHostOptions.AdditionalDiscoveryAssemblies -> Bootstrap() wiring.
        var fs = new MemoryFileSystem();
        fs.WriteAllText("entry.json",
            "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }",
            overwrite: true);
        fs.WriteAllText("main_menu.json", "[]", overwrite: true);
        using var host = Origo.Core.OrigoHost.Create(new Origo.Core.OrigoHostOptions
        {
            Meta = new Origo.Core.OrigoMeta("Test", "0.1.0", "banner"),
            FileSystem = fs,
            AutoDiscoverStrategies = true,
            DiscoverySkipPrefixes = ["Origo.Core.Tests"],
            AdditionalDiscoveryAssemblies = [dynAssembly],
        });
        host.Bootstrap();
        host.DriveFrame(0.016);
        var entity = host.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("DynHostProbe").AddLifecycleStrategy(strategyIndex).Build());
        Assert.NotNull(entity);
    }

    private static Assembly EmitStatelessStrategyAssembly(string assemblyName, string strategyIndex)
    {
        var asmBuilder = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName(assemblyName), AssemblyBuilderAccess.Run);
        var modBuilder = asmBuilder.DefineDynamicModule("MainModule");
        var typeBuilder = modBuilder.DefineType(
            $"{assemblyName}.DynamicTestStrategy",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            typeof(LifecycleStrategyBase));
        var attrCtor = typeof(StrategyIndexAttribute).GetConstructor([typeof(string)])!;
        typeBuilder.SetCustomAttribute(new CustomAttributeBuilder(attrCtor, [strategyIndex]));
        typeBuilder.CreateType();
        return asmBuilder;
    }

    [Fact]
    public void SndWorld_RegisterTypeMappings_NullCallback_Throws()
    {
        var world = TestFactory.CreateSndWorld();
        Assert.Throws<ArgumentNullException>(() => world.RegisterTypeMappings(null!));
    }

    [Fact]
    public void SndWorld_WriteMetaListNode_NonListEnumerable_UsesToListPath()
    {
        var world = TestFactory.CreateSndWorld();
        var lazy = MetaYield();
        using var node = world.WriteMetaListNode(lazy);
        var json = TestFactory.JsonFromNode(node);
        Assert.Contains("E1", json, StringComparison.Ordinal);

        static IEnumerable<SndMetaData> MetaYield()
        {
            yield return new SndMetaData
            {
                Name = "E1",
                NodeMetaData = new NodeMetaData(),
                StrategyMetaData = new StrategyMetaData(),
                DataMetaData = new DataMetaData()
            };
        }
    }

    [StrategyIndex(IndexConst)]
    private sealed class ReadonlyFieldStrategy : LifecycleStrategyBase
    {
        public const string IndexConst = "auto.init.readonly.local";
        private readonly int _readonlyValue = 42;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => _ = _readonlyValue;
    }
}
