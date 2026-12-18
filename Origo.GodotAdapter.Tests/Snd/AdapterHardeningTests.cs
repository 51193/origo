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
    }

    private sealed class FakeManagedEntity : ISndEntityFacade
    {
        public string Name { get; private set; } = string.Empty;
        public string StableName => Name;
        public bool IsPendingKill { get; set; }
        public Origo.Core.Abstractions.Lifecycle.ISessionRun OwningSession => throw new NotSupportedException();
        public void SetData<T>(string name, T value) => throw new NotSupportedException();
        public (bool found, T? value) TryGetData<T>(string name) => (false, default);
        public bool TryGetData<T>(string name, out T? value) { value = default; return false; }
        public T GetData<T>(string name) where T : notnull => throw new NotSupportedException();
        public bool RemoveData(string name) => false;
        public bool ContainsData(string name) => false;
        public System.Collections.Generic.IReadOnlyCollection<string> GetDataKeys() => [];
        public Origo.Core.Abstractions.Node.INodeHandle GetNode(string name) => throw new NotSupportedException();
        public System.Collections.Generic.IReadOnlyCollection<string> GetNodeNames() => [];
        public void AddStrategy(string index) => throw new NotSupportedException();
        public void RemoveStrategy(string index) => throw new NotSupportedException();
        public bool HasStrategy(string index) => false;
        public void AddActiveStrategy(string index) => throw new NotSupportedException();
        public void RemoveActiveStrategy(string index) => throw new NotSupportedException();
        public bool HasActiveStrategy(string index) => false;
        public object? InvokeStrategy(string strategyIndex, object? input = null) => throw new NotSupportedException();
        public void MountObserverStrategy(string targetName, string observerIndex) => throw new NotSupportedException();
        public void MountObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public void UnmountObserverStrategy(string targetName, string observerIndex) => throw new NotSupportedException();
        public void UnmountObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) => throw new NotSupportedException();
        public SndMetaData BuildSndMetaData() => new() { Name = Name };
        public void RecoverForLifecycle(SndMetaData meta) => Name = meta.Name;
        public void BindSession(Origo.Core.Abstractions.Lifecycle.ISessionRun session) { }
        public void ProcessSnd(double delta) { }
        public void DetachFromManager() { }
        public void RollbackAcquiredResources() { }
        public void MarkPendingKill() => IsPendingKill = true;
    }
}
