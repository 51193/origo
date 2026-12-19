using System;
using System.Linq;
using System.Threading;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Origo.GodotAdapter.Integration.Tests.Runner;
using Origo.GodotAdapter.Integration.Tests.TestSupport;
using Origo.GodotAdapter.Snd;

namespace Origo.GodotAdapter.Integration.Tests;

public class GodotSndManagerIntegrationTests
{
    [IntegrationTest(Description = "BindRuntimeDependencies called twice throws InvalidOperationException")]
    public void BindRuntimeDependencies_DoubleCall_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        IntegrationTestRunner.AssertThrows<InvalidOperationException>(
            () => harness.BindRuntimeDependencies(),
            "Double BindRuntimeDependencies should throw");
    }

    [IntegrationTest(Description = "BindContext before BindRuntimeDependencies throws InvalidOperationException")]
    public void BindContext_BeforeDeps_Throws()
    {
        using var harness = new IntegrationTestHarness();
        IntegrationTestRunner.AssertThrows<InvalidOperationException>(
            () => harness.BindContext(),
            "BindContext before BindRuntimeDependencies should throw");
    }

    [IntegrationTest(Description = "BindRuntimeDependencies with null world throws ArgumentNullException")]
    public void BindRuntimeDependencies_NullWorld_Throws()
    {
        using var harness = new IntegrationTestHarness();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => harness.SndManager.BindRuntimeDependencies(null!, harness.Logger),
            "null world should throw");
    }

    [IntegrationTest(Description = "BindRuntimeDependencies with null logger throws ArgumentNullException")]
    public void BindRuntimeDependencies_NullLogger_Throws()
    {
        using var harness = new IntegrationTestHarness();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => harness.SndManager.BindRuntimeDependencies(harness.SndWorld, null!),
            "null logger should throw");
    }

    [IntegrationTest(Description = "BindContext with null context throws ArgumentNullException")]
    public void BindContext_NullContext_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => ((ISndContextAttachableSceneHost)harness.SndManager).BindContext(null!),
            "null context should throw");
    }

    [IntegrationTest(Description = "BindContext with a null BeforeSave view throws ArgumentNullException")]
    public void BindContext_NullBeforeSaveView_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var context = harness.SndManager.Context!;
        var views = SndHookContextSource.Require(context);
        var incomplete = new SndHookContexts(views.Strategy, null!, views.BeforeQuit);
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => ((ISndContextAttachableSceneHost)harness.SndManager)
                .BindContext(context, incomplete),
            "null BeforeSave view should throw");
    }

    [IntegrationTest(Description = "BindContext with a null BeforeQuit view throws ArgumentNullException")]
    public void BindContext_NullBeforeQuitView_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var context = harness.SndManager.Context!;
        var views = SndHookContextSource.Require(context);
        var incomplete = new SndHookContexts(views.Strategy, views.BeforeSave, null!);
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => ((ISndContextAttachableSceneHost)harness.SndManager)
                .BindContext(context, incomplete),
            "null BeforeQuit view should throw");
    }

    [IntegrationTest(Description = "ProcessAll with empty entity list does not throw")]
    public void ProcessAll_EmptyList_DoesNotThrow()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        ((ISndSceneHost)harness.SndManager).ProcessAll(0.016);
        IntegrationTestRunner.Assert(true, "ProcessAll on empty list should not throw.");
    }

    [IntegrationTest(Description = "ProcessAll drives entity Process for spawned entities")]
    public void ProcessAll_DrivesEntityProcess()
    {
        using var harness = new IntegrationTestHarness();
        harness.SndWorld.RegisterStrategy(() => new ProcessRecordingStrategy());
        harness.BindRuntimeDependencies();
        harness.BindContext();

        var meta = new SndMetaData
        {
            Name = "proc_entity",
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData { LifecycleIndices = [ProcessRecordingStrategy.Index] }
        };
        ((ISndSceneHost)harness.SndManager).CreateEntity(meta);

        ProcessRecordingStrategy.Bind(0);
        ((ISndSceneHost)harness.SndManager).ProcessAll(0.016);

        IntegrationTestRunner.Assert(
            ProcessRecordingStrategy.ProcessCalls == 1,
            "ProcessAll should drive the entity's Process strategy once.");
    }

    [IntegrationTest(Description = "ProcessAll on an empty GodotSndManager does not seal StrategyPool registration")]
    public void ProcessAll_EmptyScene_DoesNotSealStrategyRegistration()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();

        ((ISndSceneHost)harness.SndManager).ProcessAll(0.016);

        // Must still allow strategy registration after driving an empty scene.
        harness.SndWorld.RegisterStrategy(() => new ProcessRecordingStrategy());
        IntegrationTestRunner.Assert(
            harness.SndWorld.IsStrategyRegistered(ProcessRecordingStrategy.Index),
            "Strategy registration should remain open after ProcessAll on an empty scene.");
    }

    [IntegrationTest(Description = "RemoveAllEntities clears GodotSndManager packed scene cache")]
    public void RemoveAllEntities_ClearsPackedSceneCache()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();

        var meta = new SndMetaData
        {
            Name = "cached_scene_entity",
            NodeMetaData = new NodeMetaData { Pairs = { ["main"] = "res://TestScenes/test_empty_node.tscn" } },
            StrategyMetaData = new StrategyMetaData()
        };
        ((ISndSceneHost)harness.SndManager).CreateEntity(meta);

        var cacheField = typeof(GodotSndManager).GetField(
            "_packedSceneCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var cache = (System.Collections.IDictionary)cacheField.GetValue(harness.SndManager)!;
        IntegrationTestRunner.Assert(cache.Count == 1, $"Expected 1 cached PackedScene before clear, got {cache.Count}.");

        ((ISndSceneHost)harness.SndManager).RemoveAllEntities();
        IntegrationTestRunner.Assert(cache.Count == 0, $"Expected 0 cached PackedScene after RemoveAllEntities, got {cache.Count}.");
    }

    private const string _processRecordingIndex = "test.process_recording";

    [StrategyIndex(_processRecordingIndex)]
    private sealed class ProcessRecordingStrategy : LifecycleStrategyBase
    {
        public const string Index = _processRecordingIndex;

        private static readonly AsyncLocal<int> _processCalls = new();

        public static int ProcessCalls => _processCalls.Value;

        public static void Bind(int seed) => _processCalls.Value = seed;

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => _processCalls.Value++;
    }
}
