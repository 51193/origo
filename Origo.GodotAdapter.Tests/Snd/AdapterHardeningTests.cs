using System;
using Godot;
using Origo.Core.Snd.Metadata;
using Origo.GodotAdapter.Console;
using Origo.GodotAdapter.Snd;
using Xunit;

namespace Origo.GodotAdapter.Tests;

public sealed class AdapterHardeningTests
{
    [Fact]
    public void ProjectionHelper_ProjectWorldToScreen_NonFiniteCoordinates_ReturnsNull()
    {
        var cameraGlobal = Transform3D.Identity;
        var proj = Projection.CreatePerspective(75f, 16f / 9f, 0.1f, 100f, false);
        var viewport = new Vector2(1280f, 720f);

        Assert.Null(ProjectionHelper.ProjectWorldToScreen(cameraGlobal, proj, new Vector3(float.NaN, 0f, -5f), viewport));
        Assert.Null(ProjectionHelper.ProjectWorldToScreen(cameraGlobal, proj, new Vector3(0f, float.PositiveInfinity, -5f), viewport));
    }

    [Fact]
    public void ProjectionHelper_ProjectWorldToScreen_NonPositiveOrNonFiniteViewport_ReturnsNull()
    {
        var cameraGlobal = Transform3D.Identity;
        var proj = Projection.CreatePerspective(75f, 16f / 9f, 0.1f, 100f, false);
        var worldPos = new Vector3(0f, 0f, -5f);

        Assert.Null(ProjectionHelper.ProjectWorldToScreen(cameraGlobal, proj, worldPos, Vector2.Zero));
        Assert.Null(ProjectionHelper.ProjectWorldToScreen(cameraGlobal, proj, worldPos, new Vector2(-10f, 720f)));
        Assert.Null(ProjectionHelper.ProjectWorldToScreen(cameraGlobal, proj, worldPos, new Vector2(1280f, float.NaN)));
    }

    [Fact]
    public void GodotNodeHandle_NullNode_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new GodotNodeHandle(null!));
    }

    [Fact]
    public void SndEntityCollection_RemoveAllEntities_ClearsCollectionBeforeInvokingDetachCallback()
    {
        var countObservedInDetach = -1;
        SndEntityCollection<FakeManagedEntity>? collection = null;
        collection = new SndEntityCollection<FakeManagedEntity>(
            () => new FakeManagedEntity(),
            _ => countObservedInDetach = collection!.GetEntities().Count);

        collection.CreateEntity(new SndMetaFluentBuilder("A").Build());
        collection.CreateEntity(new SndMetaFluentBuilder("B").Build());

        collection.RemoveAllEntities();

        Assert.Equal(0, countObservedInDetach);
        Assert.Empty(collection.GetEntities());
        Assert.Null(collection.FindByName("A"));
    }

    [Fact]
    public void SndEntityCollection_NameIndexAndQueries_HandleDuplicatesBlankNamesAndQueries()
    {
        var collection = new SndEntityCollection<FakeManagedEntity>(() => new FakeManagedEntity());
        var a = (FakeManagedEntity)collection.CreateEntity(new SndMetaFluentBuilder("Hero").Build());
        a.Data["team"] = "blue";
        a.Strategies.Add("strat.move");

        var b = (FakeManagedEntity)collection.CreateEntity(new SndMetaFluentBuilder("Mob").Build());
        b.Data["team"] = "red";

        Assert.Throws<ArgumentException>(() => collection.CreateEntity(new SndMetaData { Name = "   " }));
        Assert.Throws<InvalidOperationException>(() => collection.CreateEntity(new SndMetaFluentBuilder("Hero").Build()));
        // Existing Hero entry must remain intact after failed duplicate creation.
        Assert.Same(a, collection.FindByName("Hero"));

        var blue = collection.FindByData("team", "blue");
        Assert.Same(a, Assert.Single(blue));

        var movers = collection.FindByStrategy("strat.move");
        Assert.Same(a, Assert.Single(movers));

        collection.RemoveEntity("Hero");
        Assert.Null(collection.FindByName("Hero"));
        Assert.Throws<InvalidOperationException>(() => collection.RemoveEntity("Hero"));
    }

    [Fact]
    public void SndEntityCollection_RejectsDuplicateNames_AndRunsPhasesCrossEntityAscending()
    {
        var log = new System.Collections.Generic.List<string>();
        var collection = new SndEntityCollection<FakeManagedEntity>(
            () => new FakeManagedEntity(log),
            static _ => { });

        collection.CreateEntity(new SndMetaFluentBuilder("A").Build());
        collection.CreateEntity(new SndMetaFluentBuilder("B").Build());

        Assert.Throws<InvalidOperationException>(() =>
            collection.CreateEntity(new SndMetaFluentBuilder("A").Build()));

        collection.ProcessAll(0.016, [0, 10, 100]);
        Assert.Equal(["A:0", "B:0", "A:10", "B:10", "A:100", "B:100"], log);
    }

    private sealed class FakeManagedEntity(System.Collections.Generic.List<string>? phaseLog = null) : ISndEntityFacade
    {
        public System.Collections.Generic.Dictionary<string, object?> Data { get; } = new(StringComparer.Ordinal);
        public System.Collections.Generic.HashSet<string> Strategies { get; } = new(StringComparer.Ordinal);
        public string Name { get; private set; } = string.Empty;
        public string StableName => Name;
        public bool IsPendingKill { get; set; }
        public Origo.Core.Abstractions.Lifecycle.ISessionRun OwningSession => throw new NotSupportedException();
        public void SetData<T>(string name, T value) => Data[name] = value;
        public (bool found, T? value) TryGetData<T>(string name) =>
            Data.TryGetValue(name, out var raw) && raw is T typed ? (true, typed) : (false, default);
        public T GetData<T>(string name) where T : notnull => throw new NotSupportedException();
        public bool RemoveData(string name) => Data.Remove(name);
        public bool ContainsData(string name) => Data.ContainsKey(name);
        public System.Collections.Generic.IReadOnlyCollection<string> GetDataKeys() => Data.Keys;
        public Origo.Core.Abstractions.Node.INodeHandle GetNode(string name) => throw new NotSupportedException();
        public System.Collections.Generic.IReadOnlyCollection<string> GetNodeNames() => [];
        public void AddStrategy(string index) => Strategies.Add(index);
        public void RemoveStrategy(string index) => Strategies.Remove(index);
        public bool HasStrategy(string index) => Strategies.Contains(index);
        public void AddActiveStrategy(string index) => throw new NotSupportedException();
        public void RemoveActiveStrategy(string index) => throw new NotSupportedException();
        public bool HasActiveStrategy(string index) => false;
        public object? InvokeStrategy(string strategyIndex, object? input = null) => throw new NotSupportedException();
        public void SetTransient<T>(string key, T value) where T : notnull => throw new NotSupportedException();
        public bool TryGetTransient<T>(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value) { value = default; return false; }
        public bool RemoveTransient(string key) => false;
        public void MountObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public void UnmountObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public bool HasObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) => false;
        public SndMetaData BuildSndMetaData() => new() { Name = Name };
        public void RecoverForLifecycle(SndMetaData meta) => Name = meta.Name;
        public void BindSession(Origo.Core.Abstractions.Lifecycle.ISessionRun session) { }
        public void ProcessSnd(double delta) { }
        public void ProcessSndPhase(double delta, int phase) => phaseLog?.Add($"{Name}:{phase}");
        public void DetachFromManager() { }
        public void RollbackAcquiredResources() { }
        public void MarkPendingKill() => IsPendingKill = true;
    }
}
