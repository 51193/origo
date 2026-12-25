using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Node;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd.Metadata;
using Origo.GodotAdapter.Snd;
using Xunit;

namespace Origo.GodotAdapter.Tests;

internal sealed class FakeSndEntity(List<string>? phaseLog = null) : ISndEntityFacade
{
    private readonly List<SndMetaData> _recovered = [];

    public Dictionary<string, object?> Data { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Strategies { get; } = new(StringComparer.Ordinal);
    public string Name { get; private set; } = "";
    public string StableName { get; private set; } = "";
    public bool IsPendingKill { get; private set; }
    public ISessionRun OwningSession { get; private set; } = null!;
    public int ProcessCount { get; private set; }
    public int DetachCount { get; private set; }
    public bool FailRecover { get; set; }
    public bool FailRollback { get; set; }
    public int RollbackAcquiredResourcesCount { get; private set; }

    public Action? OnProcess { get; set; }

    public IReadOnlyList<SndMetaData> Recovered => _recovered;

    public void RecoverForLifecycle(SndMetaData meta)
    {
        if (FailRecover)
            throw new InvalidOperationException("recover failed");
        _recovered.Add(meta);
        Name = meta.Name;
        StableName = meta.Name;
    }

    public void BindSession(ISessionRun session) => OwningSession = session;

    public void ProcessSnd(double delta)
    {
        ProcessCount++;
        OnProcess?.Invoke();
    }

    public void ProcessSndPhase(double delta, int phase)
    {
        phaseLog?.Add($"{Name}:{phase}");
        ProcessSnd(delta);
    }

    public void DetachFromManager() => DetachCount++;

    public void RollbackAcquiredResources()
    {
        RollbackAcquiredResourcesCount++;
        if (FailRollback)
            throw new InvalidOperationException("rollback failed");
    }

    public void MarkPendingKill() => IsPendingKill = true;

    public SndMetaData BuildSndMetaData() => new() { Name = StableName };

    public void SetData<T>(string name, T value) => Data[name] = value;
    public T GetData<T>(string name) where T : notnull => throw new NotSupportedException();
    public bool TryGetData<T>(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value)
    {
        if (Data.TryGetValue(name, out var raw) && raw is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }
    public bool RemoveData(string name) => Data.Remove(name);
    public bool ContainsData(string name) => Data.ContainsKey(name);
    public IReadOnlyCollection<string> GetDataKeys() => Data.Keys;
    public void MountObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
    public void UnmountObserverStrategy(ISndEntity target, string observerIndex) => throw new NotSupportedException();
    public bool HasObserverStrategy(IReadOnlySndEntity target, string observerIndex) => false;
    public INodeHandle GetNode(string name) => throw new NotSupportedException();
    public IReadOnlyCollection<string> GetNodeNames() => [];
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
}

public class SndEntityCollectionTests
{
    private static SndEntityCollection<FakeSndEntity> CreateCollection(out List<string> detached)
    {
        var detachLog = new List<string>();
        detached = detachLog;
        var collection = new SndEntityCollection<FakeSndEntity>(
            () => new FakeSndEntity(),
            entity => detachLog.Add(entity.StableName));
        return collection;
    }

    private static SndMetaData Meta(string name) => new() { Name = name };

    [Fact]
    public void CreateEntity_AddsAndRecovers()
    {
        var collection = CreateCollection(out _);
        var entity = collection.CreateEntity(Meta("e1"));

        var fake = Assert.IsType<FakeSndEntity>(entity);
        Assert.Equal("e1", fake.StableName);
        Assert.Single(collection.GetEntities());
        Assert.Single(fake.Recovered);
    }

    [Fact]
    public void CreateEntity_NullMeta_Throws()
    {
        var collection = CreateCollection(out _);
        Assert.Throws<ArgumentNullException>(() => collection.CreateEntity(null!));
    }

    [Fact]
    public void CreateEntity_RecoverFailure_RollsBackAndPropagates()
    {
        var failing = new FakeSndEntity { FailRecover = true };
        var collection2 = new SndEntityCollection<FakeSndEntity>(() => failing);

        var ex = Assert.Throws<InvalidOperationException>(() => collection2.CreateEntity(Meta("boom")));
        Assert.Contains("recover failed", ex.Message);
        Assert.Empty(collection2.GetEntities());
        Assert.Equal(1, failing.DetachCount);
    }

    [Fact]
    public void CreateEntity_OwningSession_BindsEntity()
    {
        var collection = CreateCollection(out _);
        var session = new FakeSession();
        collection.OwningSession = session;

        var entity = collection.CreateEntity(Meta("e1"));

        Assert.Same(session, Assert.IsType<FakeSndEntity>(entity).OwningSession);
    }

    [Fact]
    public void RecoverFromMetaList_RecoversAll()
    {
        var collection = CreateCollection(out _);

        collection.RecoverFromMetaList([Meta("a"), Meta("b"), Meta("c")]);

        Assert.Equal(3, collection.GetEntities().Count);
        Assert.NotNull(collection.FindByName("a"));
        Assert.NotNull(collection.FindByName("c"));
    }

    [Fact]
    public void RecoverFromMetaList_Failure_RollsBackStaged()
    {
        var collection = CreateCollection(out _);
        var failing = new FakeSndEntity { FailRecover = true };

        var collection2 = new SndEntityCollection<FakeSndEntity>(() => failing);

        Assert.Throws<InvalidOperationException>(() =>
            collection2.RecoverFromMetaList([Meta("a"), Meta("b"), Meta("boom")]));
        Assert.Empty(collection2.GetEntities());
        Assert.Equal(1, failing.DetachCount);
    }

    [Fact]
    public void RecoverFromMetaList_Failure_ReleasesResourcesForPreviouslyRecoveredEntities()
    {
        var first = new FakeSndEntity();
        var second = new FakeSndEntity();
        var failing = new FakeSndEntity { FailRecover = true };
        var factories = new Queue<FakeSndEntity>([first, second, failing]);
        var collection2 = new SndEntityCollection<FakeSndEntity>(() => factories.Dequeue());

        Assert.Throws<InvalidOperationException>(() =>
            collection2.RecoverFromMetaList([Meta("a"), Meta("b"), Meta("boom")]));

        // Every staged entity, including the earlier successfully recovered
        // ones, must release its acquired Core resources before being detached.
        Assert.Equal(1, first.RollbackAcquiredResourcesCount);
        Assert.Equal(1, second.RollbackAcquiredResourcesCount);
        Assert.Equal(1, failing.RollbackAcquiredResourcesCount);
        Assert.Equal(1, first.DetachCount);
        Assert.Equal(1, second.DetachCount);
        Assert.Equal(1, failing.DetachCount);
    }

    [Fact]
    public void RecoverFromMetaList_Failure_RollbackCleanupFailure_AggregatesBothFailures()
    {
        var rollbackFailure = new FakeSndEntity { FailRollback = true };
        var failing = new FakeSndEntity { FailRecover = true };
        var factories = new Queue<FakeSndEntity>([rollbackFailure, failing]);
        var collection2 = new SndEntityCollection<FakeSndEntity>(() => factories.Dequeue());

        var ex = Assert.Throws<AggregateException>(() =>
            collection2.RecoverFromMetaList([Meta("a"), Meta("boom")]));

        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.Contains(ex.InnerExceptions, e => e.Message == "recover failed");
        Assert.Contains(ex.InnerExceptions, e => e.Message == "rollback failed");
        Assert.Empty(collection2.GetEntities());
    }

    [Fact]
    public void RecoverFromMetaList_Failure_CleanupStepsRunIndependentlyAndAllFailuresAggregate()
    {
        var recovered = new FakeSndEntity();
        var failing = new FakeSndEntity { FailRecover = true };
        var factories = new Queue<FakeSndEntity>([recovered, failing]);
        var collection2 = new SndEntityCollection<FakeSndEntity>(
            () => factories.Dequeue(),
            _ => throw new InvalidOperationException("engine detach failed"));

        var ex = Assert.Throws<AggregateException>(() =>
            collection2.RecoverFromMetaList(
                [Meta("a"), Meta("boom")],
                (_, _) => throw new InvalidOperationException("callback failed")));

        Assert.Equal(4, ex.InnerExceptions.Count);
        Assert.Contains(ex.InnerExceptions, e => e.Message == "recover failed");
        Assert.Contains(ex.InnerExceptions, e => e.Message == "engine detach failed");
        Assert.Contains(ex.InnerExceptions, e => e.Message == "callback failed");
        Assert.Empty(collection2.GetEntities());
        Assert.Equal(1, recovered.RollbackAcquiredResourcesCount);
        Assert.Equal(1, recovered.DetachCount);
        Assert.Equal(1, failing.DetachCount);
    }

    [Fact]
    public void RecoverFromMetaList_Failure_ReportsFailingMeta()
    {
        var collection = CreateCollection(out _);
        var failing = new FakeSndEntity { FailRecover = true };
        var factories = new Queue<FakeSndEntity>([new FakeSndEntity(), failing]);
        var collection2 = new SndEntityCollection<FakeSndEntity>(() => factories.Dequeue());
        SndMetaData? reported = null;
        Exception? reportedException = null;

        Assert.Throws<InvalidOperationException>(() =>
            collection2.RecoverFromMetaList([Meta("a"), Meta("boom")],
                (meta, ex) =>
                {
                    reported = meta;
                    reportedException = ex;
                }));

        Assert.Equal("boom", reported?.Name);
        Assert.NotNull(reportedException);
        Assert.Contains("recover failed", reportedException!.Message);
    }

    [Fact]
    public void RecoverFromMetaList_Null_Throws()
    {
        var collection = CreateCollection(out _);
        Assert.Throws<ArgumentNullException>(() => collection.RecoverFromMetaList(null!));
    }

    [Fact]
    public void FindByName_ReturnsEntity()
    {
        var collection = CreateCollection(out _);
        collection.CreateEntity(Meta("e1"));
        collection.CreateEntity(Meta("e2"));

        Assert.Equal("e1", collection.FindByName("e1")!.Name);
        Assert.Null(collection.FindByName("missing"));
    }

    [Fact]
    public void RemoveEntity_DetachesAndRemoves()
    {
        var collection = CreateCollection(out var detached);
        collection.CreateEntity(Meta("e1"));

        collection.RemoveEntity("e1");

        Assert.Empty(collection.GetEntities());
        Assert.Equal(["e1"], detached);
    }

    [Fact]
    public void RemoveEntity_Unknown_Throws()
    {
        var collection = CreateCollection(out _);
        Assert.Throws<InvalidOperationException>(() => collection.RemoveEntity("nope"));
    }

    [Fact]
    public void RequestKillEntity_MarksPending()
    {
        var collection = CreateCollection(out _);
        var entity = (FakeSndEntity)collection.CreateEntity(Meta("e1"));

        collection.RequestKillEntity("e1");

        Assert.True(entity.IsPendingKill);
    }

    [Fact]
    public void RequestKillEntity_AlreadyPending_Throws()
    {
        var collection = CreateCollection(out _);
        collection.CreateEntity(Meta("e1"));
        collection.RequestKillEntity("e1");

        Assert.Throws<InvalidOperationException>(() => collection.RequestKillEntity("e1"));
    }

    [Fact]
    public void RequestKillEntity_Unknown_Throws()
    {
        var collection = CreateCollection(out _);
        Assert.Throws<InvalidOperationException>(() => collection.RequestKillEntity("nope"));
    }

    [Fact]
    public void ProcessAll_ProcessesEveryEntity()
    {
        var collection = CreateCollection(out _);
        var a = (FakeSndEntity)collection.CreateEntity(Meta("a"));
        var b = (FakeSndEntity)collection.CreateEntity(Meta("b"));

        collection.ProcessAll(0.5);

        Assert.Equal(1, a.ProcessCount);
        Assert.Equal(1, b.ProcessCount);
    }

    [Fact]
    public void ProcessAll_ContainerModifiedDuringProcess_Throws()
    {
        // Matches FullMemorySndSceneHost: mutating the host while entities
        // process must fail loudly instead of silently skipping/adding frames.
        var collection = CreateCollection(out _);
        var a = (FakeSndEntity)collection.CreateEntity(Meta("a"));
        a.OnProcess = () => collection.CreateEntity(Meta("spawned_during_process"));

        var ex = Assert.Throws<InvalidOperationException>(() => collection.ProcessAll(0.5));
        Assert.Contains("modified during ProcessAll", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ProcessAll_NestedSpawn_ThrowsBeforeProcessingSpawnedEntity()
    {
        // A spawn inside Process must fail the frame, and the spawned entity
        // must not be processed by the same ProcessAll call. The child stops
        // after one generation: on the pre-fix host it is processed in the
        // same frame, which is the regression. A fully recursive spawner
        // would keep the old live-count loop alive forever.
        var collection = CreateCollection(out _);
        var parent = (FakeSndEntity)collection.CreateEntity(Meta("parent"));
        var childProcessed = false;
        parent.OnProcess = () =>
        {
            if (parent.ProcessCount != 1)
                return;

            var child = (FakeSndEntity)collection.CreateEntity(Meta("child"));
            child.OnProcess = () => childProcessed = true;
        };

        var ex = Assert.Throws<InvalidOperationException>(() => collection.ProcessAll(0.5));

        Assert.Contains("modified during ProcessAll", ex.Message, StringComparison.Ordinal);
        Assert.False(childProcessed,
            "an entity spawned during ProcessAll must not be processed in the same frame");
    }

    [Fact]
    public void ProcessAll_AddAndRemoveBalanced_Throws()
    {
        // A count-only guard misses a mutation that keeps the entity count
        // unchanged: one removal plus one spawn must still fail the frame.
        var collection = CreateCollection(out _);
        var a = (FakeSndEntity)collection.CreateEntity(Meta("a"));
        collection.CreateEntity(Meta("b"));
        var cProcessed = false;
        a.OnProcess = () =>
        {
            collection.RemoveEntity("b");
            var c = (FakeSndEntity)collection.CreateEntity(Meta("c"));
            c.OnProcess = () => cProcessed = true;
        };

        var ex = Assert.Throws<InvalidOperationException>(() => collection.ProcessAll(0.5));

        Assert.Contains("modified during ProcessAll", ex.Message, StringComparison.Ordinal);
        Assert.False(cProcessed,
            "the mutation must be detected before a later or spawned entity is processed");
    }

    [Fact]
    public void ProcessAll_RemoveOnly_Throws()
    {
        // With only a post-loop count/version check, removing an entity shifts
        // the list and the next index would read out of range. The per-iteration
        // guard must throw InvalidOperationException before indexing.
        var collection = CreateCollection(out _);
        var a = (FakeSndEntity)collection.CreateEntity(Meta("a"));
        collection.CreateEntity(Meta("b"));
        a.OnProcess = () => collection.RemoveEntity("b");

        var ex = Assert.Throws<InvalidOperationException>(() => collection.ProcessAll(0.5));

        Assert.Contains("modified during ProcessAll", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RemoveAllEntities_ClearsCollection()
    {
        var collection = CreateCollection(out var detached);
        collection.CreateEntity(Meta("a"));
        collection.CreateEntity(Meta("b"));

        collection.RemoveAllEntities();

        Assert.Empty(collection.GetEntities());
        Assert.Equal(["b", "a"], detached);
    }

    [Fact]
    public void BuildMetaList_ReturnsAllMetadata()
    {
        var collection = CreateCollection(out _);
        collection.CreateEntity(Meta("a"));
        collection.CreateEntity(Meta("b"));

        var metas = collection.BuildMetaList();

        Assert.Equal(2, metas.Count);
        Assert.Equal("a", metas[0].Name);
        Assert.Equal("b", metas[1].Name);
    }

    [Fact]
    public void GetEntities_ReturnsAllAndIsEnumerable()
    {
        var collection = CreateCollection(out _);
        collection.CreateEntity(Meta("a"));
        collection.CreateEntity(Meta("b"));

        var entities = collection.GetEntities();
        Assert.Equal(2, entities.Count);

        var names = new List<string>();
        foreach (var entity in collection.GetEntities())
            names.Add(entity.Name);
        Assert.Equal(["a", "b"], names);
    }

    [Fact]
    public void GetEntities_ReturnsSnapshot_NotTheMutableBackingList()
    {
        var collection = CreateCollection(out _);
        collection.CreateEntity(Meta("a"));

        var snapshot = collection.GetEntities();

        // The snapshot is a copy: mutating the collection afterwards does not
        // change an already-obtained view, and the view cannot be downcast to
        // the mutable backing list (which would bypass collection management).
        Assert.NotSame(collection, snapshot);
        Assert.False(snapshot is List<FakeSndEntity>);

        var before = snapshot.ToList();
        collection.CreateEntity(Meta("b"));
        Assert.Single(before);
        Assert.Equal(2, collection.GetEntities().Count);
    }
}

internal sealed class FakeSession : ISessionRun
{
    public IBlackboard SessionBlackboard => throw new NotSupportedException();
    public string LevelId => "fake_level";
    public bool IsFrontSession => true;
    public ISessionManager SessionManager => throw new NotSupportedException();
    public IStateMachineContainer SessionStateMachines => throw new NotSupportedException();
    public ISndEntity? FindByName(string name) => null;
    public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];
    public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByStrategy(string strategyIndex) => [];
    public void SetRuntimeService<TService>(TService service) where TService : class => throw new System.NotSupportedException();
    public bool TryGetRuntimeService<TService>([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TService? service) where TService : class { service = null; return false; }
    public bool RemoveRuntimeService<TService>() where TService : class => false;
    public IReadOnlyCollection<ISndEntity> GetEntities() => [];
    public void RequestSpawn(SndMetaData meta) => throw new NotSupportedException();
    public void RequestSpawnMany(params SndMetaData[] metaList) => throw new NotSupportedException();
    public ISndEntity Spawn(SndMetaData meta) => throw new NotSupportedException();
    public void SpawnMany(params SndMetaData[] metaList) => throw new NotSupportedException();
    public void RequestKillEntity(string entityName) => throw new NotSupportedException();
    public void Dispose() => throw new NotSupportedException();
}
