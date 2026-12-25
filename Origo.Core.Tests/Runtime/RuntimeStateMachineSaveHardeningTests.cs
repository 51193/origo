using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Save;
using Origo.Core.Save.Meta;
using Origo.Core.Save.Storage;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Xunit;

namespace Origo.Core.Tests;

public sealed class RuntimeStateMachineSaveHardeningTests
{
    private static readonly AsyncLocal<IStateMachine?> _activeMachine = new();
    private static readonly AsyncLocal<IStateMachineContainer?> _activeContainer = new();
    private static readonly AsyncLocal<List<string>?> _events = new();

    [StrategyIndex("test.sm.reentrant_push_pop_throw")]
    private sealed class ReentrantPopThrowPushStrategy : StateMachineStrategyBase
    {
        public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            if (context.AfterTop == "A")
            {
                _activeMachine.Value!.TryPopRuntime(out _);
                throw new InvalidProgramException("Original OnPushRuntime failure.");
            }
        }
    }

    [StrategyIndex("test.sm.reentrant_pop_push")]
    private sealed class ReentrantPushOnPopStrategy : StateMachineStrategyBase
    {
        public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            if (context.BeforeTop == "A")
                _activeMachine.Value!.Push("B");
        }
    }

    [StrategyIndex("test.sm.after_load_push")]
    private sealed class AfterLoadPushStrategy : StateMachineStrategyBase
    {
        public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _events.Value?.Add($"OnPushRuntime:{context.AfterTop}");
        }

        public override void OnPushAfterLoad(StateMachineStrategyContext context, IStateMachineContext ctx)
        {
            _events.Value?.Add($"OnPushAfterLoad:{context.AfterTop}");
            if (context.AfterTop == "A")
            {
                _activeMachine.Value?.Push("B");
                _activeContainer.Value?.CreateOrGet("m2", "test.sm.noop", "test.sm.noop");
            }
        }
    }

    [StrategyIndex("test.sm.noop")]
    private sealed class NoopStateMachineStrategy : StateMachineStrategyBase;

    [Fact]
    public void StackStateMachine_Push_ReentrantPopThenThrow_PreservesOriginalException()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new ReentrantPopThrowPushStrategy());
        pool.Register(() => new NoopStateMachineStrategy());

        var sm = new StackStateMachine(
            "m1", "test.sm.reentrant_push_pop_throw", "test.sm.noop",
            pool, new DummyStateMachineContext());
        _activeMachine.Value = sm;

        var ex = Assert.Throws<InvalidProgramException>(() => sm.Push("A"));
        Assert.Contains("Original OnPushRuntime failure", ex.Message, StringComparison.Ordinal);
        Assert.Empty(sm.Snapshot());
        sm.Dispose();
    }

    [Fact]
    public void StackStateMachine_TryPopRuntime_ReentrantPush_RemovesPoppedItemAndKeepsPushedItem()
    {
        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new NoopStateMachineStrategy());
        pool.Register(() => new ReentrantPushOnPopStrategy());

        var sm = new StackStateMachine(
            "m1", "test.sm.noop", "test.sm.reentrant_pop_push",
            pool, new DummyStateMachineContext());
        _activeMachine.Value = sm;

        sm.Push("A");
        var poppedOk = sm.TryPopRuntime(out var popped);

        Assert.True(poppedOk);
        Assert.Equal("A", popped);
        Assert.Equal(["B"], sm.Snapshot());
        sm.Dispose();
    }

    [Fact]
    public void StateMachineContainer_FlushAllAfterLoad_ReentrantPushAndCreate_DoesNotDoubleFireOrThrow()
    {
        var events = new List<string>();
        _events.Value = events;

        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new AfterLoadPushStrategy());
        pool.Register(() => new NoopStateMachineStrategy());

        var container = new Origo.Core.Runtime.StateMachine.StateMachineContainer(pool, new DummyStateMachineContext());
        var sm = container.CreateOrGet("m1", "test.sm.after_load_push", "test.sm.noop");
        ((IStateMachine)sm).RestoreStackWithoutHooks(["A"]);
        _activeMachine.Value = sm;
        _activeContainer.Value = container;

        container.FlushAllAfterLoad();

        Assert.Equal(["OnPushAfterLoad:A", "OnPushRuntime:B"], events);
        Assert.True(container.TryGet("m2", out _));
        container.Clear();
    }

    [Fact]
    public void SaveMetaMerger_RejectsReservedOrigoPrefixKeys()
    {
        var bb = new Origo.Core.Blackboard.Blackboard();
        var ctx = new SaveMetaBuildContext("save1", "level1", bb, bb, new TestSndSceneHost());
        var contributor = new DelegateSaveMetaContributor(_ => new Dictionary<string, string>
        {
            ["origo.format_version"] = "999"
        });

        Assert.Throws<ArgumentException>(() => SaveMetaMerger.Merge([contributor], in ctx));

        var upperContributor = new DelegateSaveMetaContributor(_ => new Dictionary<string, string>
        {
            ["ORIGO.custom"] = "bad"
        });

        Assert.Throws<ArgumentException>(() => SaveMetaMerger.Merge([upperContributor], in ctx));
    }

    [Fact]
    public void PersistentBlackboard_Persist_RenameFailure_RollsBackBackup()
    {
        var fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var innerMeta = TestFactory.CreateFileMetaAccess(fs);
        var meta = new FailRenameMetaAccess(innerMeta);
        var path = TestFactory.CreatePathResolver(fs);
        var registry = TestFactory.CreateRegistry();

        var bb = new PersistentBlackboard(meta, path, "/saves/system.json", io, registry, new Origo.Core.Blackboard.Blackboard());
        bb.SetValue("k", 1);
        Assert.True(fs.FileExists("/saves/system.json"));

        meta.FailNextRenameTarget = "/saves/system.json";
        Assert.Throws<InvalidOperationException>(() => bb.SetValue("k", 2));

        // Original file must be restored from backup rather than left missing on disk.
        Assert.True(fs.FileExists("/saves/system.json"));
        Assert.False(fs.FileExists("/saves/system.json.bak.json"));
    }

    private sealed class FailRenameMetaAccess(IFileMetaAccess inner) : IFileMetaAccess
    {
        public string? FailNextRenameTarget { get; set; }

        public bool FileExists(string path) => inner.FileExists(path);
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);
        public void CreateDirectory(string path) => inner.CreateDirectory(path);
        public void Delete(string path) => inner.Delete(path);
        public void DeleteDirectory(string path) => inner.DeleteDirectory(path);
        public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern = "*", bool recursive = false) =>
            inner.EnumerateFiles(directoryPath, searchPattern, recursive);
        public IEnumerable<string> EnumerateDirectories(string directoryPath) => inner.EnumerateDirectories(directoryPath);
        public void Copy(string sourcePath, string destinationPath, bool overwrite = true) =>
            inner.Copy(sourcePath, destinationPath, overwrite);

        public void Rename(string sourcePath, string destinationPath)
        {
            if (FailNextRenameTarget is not null && destinationPath == FailNextRenameTarget)
            {
                FailNextRenameTarget = null;
                throw new InvalidOperationException("Simulated primary rename failure.");
            }

            inner.Rename(sourcePath, destinationPath);
        }
    }

    private sealed class DummyStateMachineContext : IStateMachineContext
    {
        public Origo.Core.Abstractions.Blackboard.IBlackboard SystemBlackboard => throw new NotSupportedException();
        public Origo.Core.Abstractions.Blackboard.IBlackboard ProgressBlackboard => throw new NotSupportedException();
        public Origo.Core.Abstractions.Blackboard.IBlackboard? SessionBlackboard => null;
        public Origo.Core.Abstractions.Scene.ISndSceneReadAccess SceneAccess => throw new NotSupportedException();
        public Origo.Core.Abstractions.Logging.ILogger Logger => NullLogger.Instance;
        public bool IsPersistenceIdle => true;
        public void EnqueueBusinessDeferred(Action action) => throw new NotSupportedException();
        public int GetPendingPersistenceRequestCount() => 0;
    }
}
