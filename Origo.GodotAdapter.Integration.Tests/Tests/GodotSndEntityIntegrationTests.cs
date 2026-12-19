using Origo.Core.Snd;
using System;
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
            var (found, _) = entity.TryGetData<int>("nonexistent");
            IntegrationTestRunner.Assert(!found, "TryGetData should return false for missing key.");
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
            var (found, _) = entity.TryGetData<int>("typed_key");
            IntegrationTestRunner.Assert(!found, "TryGetData should return false for type mismatch.");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "IsPendingKill throws after release from manager instead of silently returning false")]
    public void IsPendingKill_AfterDetachFromManager_Throws()
    {
        var (harness, entity) = CreateEntity();
        using (harness)
        {
            entity.Name = "test_entity";
            entity.DetachFromManager();
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => _ = entity.IsPendingKill,
                "IsPendingKill after release should throw (fail-fast), not silently return false.");
            entity.Free();
        }
    }

    [IntegrationTest(Description = "Strategy hook entity parameter is ReferenceEquals to the outer GodotSndEntity facade")]
    public void StrategyHook_ReceivesOuterGodotSndEntityFacadeIdentity()
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();

        Origo.Core.Abstractions.Entity.ISndEntity? observed = null;
        IdentityProbeStrategy.OnAfterSpawnCallback = e => observed = e;
        try
        {
            harness.SndWorld.RegisterStrategy(() => new IdentityProbeStrategy());
            var entity = GodotSndEntity.Create(
                harness.SndWorld,
                SndHookContextSource.Require(harness.SndManager.Context!),
                harness.Logger,
                harness.SndManager.GetObserverTopology(),
                _ => new StubNodeFactory());
            entity.RecoverForLifecycle(new Origo.Core.Snd.Metadata.SndMetaFluentBuilder("facade_id")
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
            IdentityProbeStrategy.OnAfterSpawnCallback = null;
        }
    }

    [StrategyIndex("integration.facade_identity_probe")]
    private sealed class IdentityProbeStrategy : LifecycleStrategyBase
    {
        public const string Index = "integration.facade_identity_probe";
        public static Action<Origo.Core.Abstractions.Entity.ISndEntity>? OnAfterSpawnCallback { get; set; }

        public override void AfterSpawn(Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx) =>
            OnAfterSpawnCallback?.Invoke(entity);
    }
}

internal static class GodotSndManagerExtensions
{
    internal static ObserverTopology GetObserverTopology(this GodotSndManager manager) => ((Origo.Core.Snd.Scene.IObserverTopologyHost)manager).ObserverTopology;
}
