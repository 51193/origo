using Origo.Core.Snd;
using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Origo.Core.Snd.Strategy;
using Origo.GodotAdapter.Integration.Tests.Runner;
using Origo.GodotAdapter.Integration.Tests.TestSupport;
using Origo.GodotAdapter.Snd;

namespace Origo.GodotAdapter.Integration.Tests;

public class GodotSndEntityIntegrationTests
{
    private static (IntegrationTestHarness harness, GodotSndEntity entity) CreateEntity()
    {
        var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld,
            SndHookContextSource.Require(harness.SndManager.Context!),
            harness.Logger,
            harness.SndManager.GetObserverTopology(),
            _ => new StubNodeFactory());
        return (harness, entity);
    }

    [IntegrationTest(Description = "Constructor with null world throws ArgumentNullException")]
    public void Constructor_NullWorld_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => GodotSndEntity.Create(
                null!, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
                harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory()),
            "null world should throw");
    }

    [IntegrationTest(Description = "Constructor with null context throws ArgumentNullException")]
    public void Constructor_NullContext_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => GodotSndEntity.Create(
                harness.SndWorld, default, harness.Logger,
                harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory()),
            "null context should throw");
    }

    [IntegrationTest(Description = "Constructor with null BeforeSave context throws ArgumentNullException")]
    public void Constructor_NullBeforeSaveContext_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var contexts = SndHookContextSource.Require(harness.SndManager.Context!);
        var incomplete = new SndHookContexts(contexts.Strategy, null!, contexts.BeforeQuit);
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => GodotSndEntity.Create(
                harness.SndWorld, incomplete, harness.Logger,
                harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory()),
            "null BeforeSave context should throw");
    }

    [IntegrationTest(Description = "Constructor with null BeforeQuit context throws ArgumentNullException")]
    public void Constructor_NullBeforeQuitContext_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var contexts = SndHookContextSource.Require(harness.SndManager.Context!);
        var incomplete = new SndHookContexts(contexts.Strategy, contexts.BeforeSave, null!);
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => GodotSndEntity.Create(
                harness.SndWorld, incomplete, harness.Logger,
                harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory()),
            "null BeforeQuit context should throw");
    }

    [IntegrationTest(Description = "Constructor with null logger throws ArgumentNullException")]
    public void Constructor_NullLogger_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => GodotSndEntity.Create(
                harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), null!,
                harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory()),
            "null logger should throw");
    }

    [IntegrationTest(Description = "Constructor with null topology throws ArgumentNullException")]
    public void Constructor_NullTopology_Throws()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        IntegrationTestRunner.AssertThrows<ArgumentNullException>(
            () => GodotSndEntity.Create(
                harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
                null!, _ => new StubNodeFactory()),
            "null observer topology should throw");
    }

    [IntegrationTest(Description = "Constructor with valid args creates instance")]
    public void Constructor_ValidArgs_CreatesInstance()
    {
        var (harness, entity) = CreateEntity();
        using (harness)
        {
            entity.Name = "test_entity";
            IntegrationTestRunner.Assert(!string.IsNullOrEmpty(entity.Name), "Entity should have a name.");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "SetData and GetData round-trip preserves int value")]
    public void SetData_GetData_RoundTrip()
    {
        var (harness, entity) = CreateEntity();
        using (harness)
        {
            entity.SetData("test_key", 42);
            var result = entity.GetData<int>("test_key");
            IntegrationTestRunner.AssertEqual(42, result, "GetData<int>");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "TryGetData returns false for missing key")]
    public void TryGetData_MissingKey_ReturnsFalse()
    {
        var (harness, entity) = CreateEntity();
        using (harness)
        {
            IntegrationTestRunner.Assert(!entity.TryGetData<int>("nonexistent", out _), "TryGetData should return false for missing key.");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "TryGetData returns false for type mismatch")]
    public void TryGetData_WrongType_ReturnsFalse()
    {
        var (harness, entity) = CreateEntity();
        using (harness)
        {
            entity.SetData("typed_key", "hello");
            IntegrationTestRunner.Assert(!entity.TryGetData<int>("typed_key", out _), "TryGetData should return false for type mismatch.");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "IsPendingKill returns false before recovery and throws after release")]
    public void IsPendingKill_BeforeRecoveryAndAfterDetach()
    {
        var (harness, entity) = CreateEntity();
        using (harness)
        {
            IntegrationTestRunner.Assert(
                !entity.IsPendingKill,
                "IsPendingKill before recovery should return false rather than throwing a released error.");
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => ((ISndEntityFacade)entity).ProcessSnd(0.016),
                "ProcessSnd before recovery should throw InvalidOperationException rather than NRE.");

            entity.Name = "test_entity";
            ((ISndEntityFacade)entity).DetachFromManager();
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => _ = entity.IsPendingKill,
                "IsPendingKill after release should throw (fail-fast), not silently return false.");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "External Free() triggers predelete cleanup and releases acquired strategy references")]
    public void ExternalFree_ReleasesStrategyPoolReferences()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();

        harness.SndWorld.RegisterStrategy(() => new IdentityProbeStrategy());
        var entity = GodotSndEntity.Create(
            harness.SndWorld,
            SndHookContextSource.Require(harness.SndManager.Context!),
            harness.Logger,
            harness.SndManager.GetObserverTopology(),
            _ => new StubNodeFactory());
        ((ISndEntityFacade)entity).RecoverForLifecycle(new Origo.Core.Snd.Metadata.SndMetaFluentBuilder("ext_free")
            .AddLifecycleStrategy(IdentityProbeStrategy.Index)
            .Build());

        IntegrationTestRunner.AssertEqual(
            1,
            GetStrategyRefCount(harness.SndWorld.StrategyPool, IdentityProbeStrategy.Index),
            "strategy refcount before external Free");

        entity.Free();

        IntegrationTestRunner.AssertEqual(
            0,
            GetStrategyRefCount(harness.SndWorld.StrategyPool, IdentityProbeStrategy.Index),
            "strategy refcount must drop to 0 after external Free");
    }

    private static int GetStrategyRefCount(SndStrategyPool pool, string index)
    {
        var field = typeof(SndStrategyPool).GetField("_refCounts", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dict = (Dictionary<string, int>)field.GetValue(pool)!;
        return dict.TryGetValue(index, out var count) ? count : 0;
    }

    [IntegrationTest(Description = "Strategy hook entity parameter is ReferenceEquals to the outer GodotSndEntity facade")]
    public void StrategyHook_ReceivesOuterGodotSndEntityFacadeIdentity()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();

        Origo.Core.Abstractions.Entity.ISndEntity? observed = null;
        _identityProbeAfterSpawnCallback = e => observed = e;
        try
        {
            harness.SndWorld.RegisterStrategy(() => new IdentityProbeStrategy());
            var entity = GodotSndEntity.Create(
                harness.SndWorld,
                SndHookContextSource.Require(harness.SndManager.Context!),
                harness.Logger,
                harness.SndManager.GetObserverTopology(),
                _ => new StubNodeFactory());
            ((ISndEntityFacade)entity).RecoverForLifecycle(new Origo.Core.Snd.Metadata.SndMetaFluentBuilder("facade_id")
                .AddLifecycleStrategy(IdentityProbeStrategy.Index)
                .Build());
            ((Origo.Core.Abstractions.Entity.IEntityLifecycle)entity).FireAfterSpawnHooks();

            IntegrationTestRunner.Assert(
                ReferenceEquals(entity, observed),
                "Strategy hooks must receive the outer GodotSndEntity facade, not a distinct inner SndEntity.");
            entity.Free();
        }
        finally
        {
            _identityProbeAfterSpawnCallback = null;
        }
    }

    private static Action<Origo.Core.Abstractions.Entity.ISndEntity>? _identityProbeAfterSpawnCallback;

    [StrategyIndex("integration.facade_identity_probe")]
    private sealed class IdentityProbeStrategy : LifecycleStrategyBase
    {
        public const string Index = "integration.facade_identity_probe";

        public override void AfterSpawn(Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx) =>
            _identityProbeAfterSpawnCallback?.Invoke(entity);
    }
}

internal static class GodotSndManagerExtensions
{
    internal static ObserverTopology GetObserverTopology(this GodotSndManager manager) => ((Origo.Core.Snd.Scene.IObserverTopologyHost)manager).ObserverTopology;
}
