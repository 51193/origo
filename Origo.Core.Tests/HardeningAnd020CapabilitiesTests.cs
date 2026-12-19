using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;
using Origo.Core.DataSource.Converters;
using Origo.Core.Logging;
using Origo.Core.Save;
using Origo.Core.Save.Meta;
using Origo.Core.Save.Storage;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Origo.TestSupport;
using Xunit;

namespace Origo.Core.Tests;

public sealed class HardeningAnd020CapabilitiesTests
{
    // ── Contracts hardening ─────────────────────────────────────────────

    [Fact]
    public void TypedData_NanAndSignedZero_CanonicalEqualityAndHashCode()
    {
        var quietNanA = BitConverter.Int32BitsToSingle(unchecked((int)0x7FC00001));
        var quietNanB = BitConverter.Int32BitsToSingle(unchecked((int)0x7FC00002));
        var tdFloatA = TypedData.From(quietNanA);
        var tdFloatB = TypedData.From(quietNanB);
        Assert.Equal(tdFloatA, tdFloatB);
        Assert.Equal(tdFloatA.GetHashCode(), tdFloatB.GetHashCode());

        var doubleNanA = BitConverter.Int64BitsToDouble(0x7FF8000000000001L);
        var doubleNanB = BitConverter.Int64BitsToDouble(0x7FF8000000000002L);
        var tdDoubleA = TypedData.From(doubleNanA);
        var tdDoubleB = TypedData.From(doubleNanB);
        Assert.Equal(tdDoubleA, tdDoubleB);
        Assert.Equal(tdDoubleA.GetHashCode(), tdDoubleB.GetHashCode());

        var negZeroF = TypedData.From(-0.0f);
        var posZeroF = TypedData.From(0.0f);
        Assert.Equal(negZeroF, posZeroF);
        Assert.Equal(negZeroF.GetHashCode(), posZeroF.GetHashCode());

        var negZeroD = TypedData.From(-0.0d);
        var posZeroD = TypedData.From(0.0d);
        Assert.Equal(negZeroD, posZeroD);
        Assert.Equal(negZeroD.GetHashCode(), posZeroD.GetHashCode());
    }

    [Fact]
    public void Blackboard_DeserializeAll_RejectsNullTypedDataAndPreservesExistingState()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("keep", 42);

        Assert.Throws<ArgumentException>(() => bb.DeserializeAll(new Dictionary<string, TypedData>
        {
            ["ok"] = TypedData.From(1),
            ["bad"] = TypedData.Null,
        }));

        Assert.Equal((true, 42), bb.TryGet<int>("keep"));
        Assert.False(bb.ContainsKey("ok"));
    }

    [Fact]
    public void ReadOnlyBlackboard_ImplementsOnlyIReadOnlyBlackboard()
    {
        var inner = new Blackboard.Blackboard();
        inner.SetValue("score", 7);

        IReadOnlyBlackboard ro = new ReadOnlyBlackboard(inner);
        Assert.Equal((true, 7), ro.TryGet<int>("score"));
        Assert.False(ro is IBlackboard);
    }

    [Fact]
    public void DataSourceNode_StrictShapeGuardsAndDecimalScientificNotation()
    {
        var text = DataSourceNode.CreateString("hello");
        Assert.Throws<InvalidOperationException>(() => _ = text["k"]);
        Assert.Throws<InvalidOperationException>(() => _ = text.Keys);
        Assert.Throws<InvalidOperationException>(() => _ = text[0]);
        Assert.Throws<InvalidOperationException>(() => _ = text.Count);
        Assert.Throws<InvalidOperationException>(() => _ = text.Elements);

        var sci = DataSourceNode.CreateNumber("1e-5");
        Assert.Equal(0.00001m, sci.As<decimal>());

        var nestedLazy = DataSourceNode.CreateLazy(
            "outer",
            static _ => DataSourceNode.CreateLazy("inner", static _ => DataSourceNode.CreateString("expanded")));
        Assert.Equal(DataSourceNodeKind.Text, nestedLazy.Kind);
        Assert.Equal("expanded", nestedLazy.AsString());

        var obj = DataSourceNode.CreateObject();
        Assert.Throws<ArgumentNullException>(() => obj.Add("k", null!));
        obj.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = obj.Keys);
    }

    [Fact]
    public void DataSourceConverterRegistry_NullGuardsAndTypeValidation()
    {
        var registry = new DataSourceConverterRegistry();
        Assert.Throws<ArgumentNullException>(() => registry.Register<string>(null!));
        Assert.Throws<ArgumentNullException>(() => registry.Read<string>(null!));
        Assert.Throws<ArgumentNullException>(() => registry.Read(null!, DataSourceNode.CreateString("x")));
        Assert.Throws<ArgumentNullException>(() => registry.Read(typeof(string), null!));
        Assert.Throws<ArgumentNullException>(() => registry.Write(null!, "x"));

        registry.Register(new StubStringConverter());
        Assert.Throws<ArgumentException>(() => registry.Write(typeof(string), 123));
        Assert.Equal("ok", registry.Read<string>(DataSourceNode.CreateString("ok")));
    }

    [Fact]
    public void LogMessageBuilder_UsesInvariantCulture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var msg = new LogMessageBuilder()
                .SetElapsedMs(1.5d)
                .AddContext("f", 2.25f)
                .AddContext("m", 3.75m)
                .Build("done");
            Assert.Equal("[+1.50ms] done | f=2.25, m=3.75", msg);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Fact]
    public void TypedDataConverter_CreateNullData_RejectsValueTypeAndUnregisteredRefType()
    {
        var mapping = new TypeStringMapping();
        var converter = new TypedDataConverter(mapping, new DataSourceConverterRegistry());

        var intNull = DataSourceNode.CreateObject()
            .Add("type", DataSourceNode.CreateString("Int32"))
            .Add("data", DataSourceNode.CreateNull());
        Assert.Throws<InvalidOperationException>(() => converter.Read(intNull));

        mapping.RegisterType<UnregisteredRefMarker>("UnregisteredRefMarker");
        var refNull = DataSourceNode.CreateObject()
            .Add("type", DataSourceNode.CreateString("UnregisteredRefMarker"))
            .Add("data", DataSourceNode.CreateNull());
        Assert.Throws<InvalidOperationException>(() => converter.Read(refNull));
    }

    [Fact]
    public void SndMetaFluentBuilder_RejectsDuplicateIndicesAndSupportsSetBytes()
    {
        Assert.Throws<ArgumentException>(() =>
            new SndMetaFluentBuilder("dup")
                .AddLifecycleStrategy("a")
                .AddLifecycleStrategy("a"));

        Assert.Throws<ArgumentException>(() =>
            new SndMetaFluentBuilder("dup2")
                .AddActiveStrategy("b")
                .AddActiveStrategy("b"));

        var meta = new SndMetaFluentBuilder("bytes_entity")
            .SetBytes("raw", [1, 2, 3])
            .Build();
        Assert.True(TypedDataFactory<byte[]>.TryExtract(meta.DataMetaData!.Pairs["raw"], out var bytes));
        Assert.Equal([1, 2, 3], bytes);
    }

    // ── 0.2.0 Capabilities ──────────────────────────────────────────────

    [Fact]
    public void EntityTransientState_InMemoryOnly_ExcludedFromMeta_ClearedOnTeardown()
    {
        var (ctx, _) = CreateEntryContext();
        using var cleanup = new ContextCleanup(ctx);
        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var session = ctx.Runtime.SessionManager.ForegroundSession!;
        var entity = session.Spawn(new SndMetaFluentBuilder("transient_probe").Build());
        var marker = new object();

        entity.SetTransient("cache", marker);
        Assert.True(entity.TryGetTransient<object>("cache", out var fetched));
        Assert.Same(marker, fetched);
        Assert.False(entity.TryGetTransient<string>("cache", out _));

        var meta = ((IEntityLifecycle)entity).BuildMetaData();
        Assert.False(meta.DataMetaData!.Pairs.ContainsKey("cache"));

        Assert.True(entity.RemoveTransient("cache"));
        Assert.False(entity.TryGetTransient<object>("cache", out _));

        entity.SetTransient("teardown_key", "alive");
        session.RequestKillEntity("transient_probe");
        ctx.FlushFrame();
        Assert.False(entity.TryGetTransient<string>("teardown_key", out _));
    }

    [Fact]
    public void ActiveStrategyResult_AndDirectTypedInput_WorkEndToEnd()
    {
        var (ctx, _) = CreateEntryContext();
        using var cleanup = new ContextCleanup(ctx);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new DirectInputActiveStrategy());
        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var entity = ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("active_probe")
                .AddActiveStrategy(DirectInputActiveStrategy.Index)
                .Build());

        var okResult = entity.InvokeStrategy(DirectInputActiveStrategy.Index, new DirectPayload(5));
        Assert.True(ActiveStrategyResults.IsOk(okResult));
        Assert.False(ActiveStrategyResults.TryGetError(okResult, out _));

        var failResult = entity.InvokeStrategy(DirectInputActiveStrategy.Index, new DirectPayload(-1));
        Assert.False(ActiveStrategyResults.IsOk(failResult));
        Assert.True(ActiveStrategyResults.TryGetError(failResult, out var err));
        Assert.Equal("value must be non-negative", err);

        var jsonOk = entity.InvokeStrategy(DirectInputActiveStrategy.Index, """{"Value":3}""");
        Assert.True(ActiveStrategyResults.IsOk(jsonOk));

        Assert.True(ActiveStrategyResults.IsOk(ActiveStrategyResults.Ok()));
        Assert.True(ActiveStrategyResults.TryGetError(ActiveStrategyResults.Err("oops"), out var wireErr));
        Assert.Equal("oops", wireErr);
    }

    [Fact]
    public void PersistenceAndForegroundEvents_FireAfterWorkflowCompletes()
    {
        var (ctx, _) = CreateEntryContext();
        using var cleanup = new ContextCleanup(ctx);
        var shell = (ISndContext)ctx;

        var savedIds = new List<string>();
        var loadedIds = new List<string>();
        var foregroundTransitions = new List<(string? LevelId, int EntityCount)>();

        shell.Persistence.Save.SaveCompleted += id => savedIds.Add(id);
        shell.Persistence.Save.LoadCompleted += id => loadedIds.Add(id);
        ctx.Runtime.SessionManager.ForegroundSessionChanged += session =>
        {
            foregroundTransitions.Add((session?.LevelId, session?.GetEntities().Count ?? -1));
        };

        shell.Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();
        Assert.Contains(foregroundTransitions, t => t.LevelId == "main_menu");
        Assert.Single(loadedIds);

        ctx.Runtime.SessionManager.ForegroundSession!.Spawn(new SndMetaFluentBuilder("hero").Build());
        shell.Persistence.Save.RequestSaveGame("slot_ev");
        ctx.FlushFrame();
        Assert.Equal(["slot_ev"], savedIds);

        foregroundTransitions.Clear();
        loadedIds.Clear();
        shell.Persistence.Save.RequestLoadGame("slot_ev");
        ctx.FlushFrame();
        Assert.Equal(["slot_ev"], loadedIds);
        Assert.Contains(foregroundTransitions, t => t.LevelId == "main_menu" && t.EntityCount == 1);
    }

    [Fact]
    public void StrategyPhase_RunsCrossEntityAscendingOrder_AndRejectsInvalidPhaseConfig()
    {
        var log = new List<string>();
        PhaseProbeTracker.Log = log;
        try
        {
            var (ctx, _) = CreateEntryContext();
            using var cleanup = new ContextCleanup(ctx);
            ctx.Runtime.SndWorld.RegisterStrategy(() => new PhaseZeroStrategy());
            ctx.Runtime.SndWorld.RegisterStrategy(() => new PhaseTenStrategy());
            ctx.Runtime.SndWorld.RegisterStrategy(() => new PhaseHundredStrategy());
            ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
            ctx.FlushFrame();

            var session = ctx.Runtime.SessionManager.ForegroundSession!;
            session.Spawn(new SndMetaFluentBuilder("e1")
                .AddLifecycleStrategy(PhaseHundredStrategy.Index)
                .AddLifecycleStrategy(PhaseZeroStrategy.Index)
                .Build());
            session.Spawn(new SndMetaFluentBuilder("e2")
                .AddLifecycleStrategy(PhaseTenStrategy.Index)
                .AddLifecycleStrategy(PhaseZeroStrategy.Index)
                .AddLifecycleStrategy(PhaseHundredStrategy.Index)
                .Build());

            ((IOrigoFrameDriver)ctx.Runtime).DriveFrame(0.016);

            Assert.Equal(["e1:0", "e2:0", "e2:10", "e1:100", "e2:100"], log);
        }
        finally
        {
            PhaseProbeTracker.Log = null;
        }

        var poolCross = new SndStrategyPool(new TestLogger());
        poolCross.Register(() => new PhaseZeroStrategy());
        poolCross.Register(() => new InvalidCrossPhaseAfterStrategy());
        Assert.Throws<InvalidOperationException>(() => poolCross.SealRegistration());

        var poolActive = new SndStrategyPool(new TestLogger());
        Assert.Throws<InvalidOperationException>(() => poolActive.Register(() => new InvalidActiveNonZeroPhaseStrategy()));
    }

    // ── Core Kernel Hardening Regressions ───────────────────────────────

    [Fact]
    public void KillPending_MultipleIncomingObservers_FirstThrows_SecondStillUnmountsAndTargetRemoved()
    {
        var unmounted = new List<string>();
        ObserverTeardownProbe.Unmounted = unmounted;
        try
        {
            var (ctx, _) = CreateEntryContext();
            using var cleanup = new ContextCleanup(ctx);
            ctx.Runtime.SndWorld.RegisterStrategy(() => new ThrowingIncomingObserverStrategy());
            ctx.Runtime.SndWorld.RegisterStrategy(() => new RecordingIncomingObserverStrategy());
            ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
            ctx.FlushFrame();

            var session = ctx.Runtime.SessionManager.ForegroundSession!;
            var target = session.Spawn(new SndMetaFluentBuilder("target").Build());
            var obs1 = session.Spawn(new SndMetaFluentBuilder("obs1").Build());
            var obs2 = session.Spawn(new SndMetaFluentBuilder("obs2").Build());
            obs1.MountObserverStrategy(target, ThrowingIncomingObserverStrategy.Index);
            obs2.MountObserverStrategy(target, RecordingIncomingObserverStrategy.Index);

            session.RequestKillEntity("target");
            var ex = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
            Assert.Contains("boom-observer", ex.Message, StringComparison.Ordinal);

            Assert.Contains("obs2", unmounted);
            Assert.Null(session.FindByName("target"));
        }
        finally
        {
            ObserverTeardownProbe.Unmounted = null;
        }
    }

    [Fact]
    public void DestroySession_DuringOwnProcessAll_Throws()
    {
        var (ctx, _) = CreateEntryContext();
        using var cleanup = new ContextCleanup(ctx);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new DestroySelfSessionInProcessStrategy());
        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var session = ctx.Runtime.SessionManager.ForegroundSession!;
        session.Spawn(new SndMetaFluentBuilder("self_destroy")
            .AddLifecycleStrategy(DestroySelfSessionInProcessStrategy.Index)
            .Build());

        var ex = Assert.Throws<InvalidOperationException>(() => ((IOrigoFrameDriver)ctx.Runtime).DriveFrame(0.016));
        Assert.Contains("actively executing an operation", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BeforeSave_ProgressStateMachines_ThroughContextState_IsPhaseGuarded()
    {
        var (ctx, _) = CreateEntryContext();
        using var cleanup = new ContextCleanup(ctx);
        ContextRefHolder.Context = ctx;
        try
        {
            ctx.Runtime.SndWorld.RegisterStrategy(() => new MutateStateMachinesInBeforeSaveStrategy());
            ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
            ctx.FlushFrame();

            ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
                new SndMetaFluentBuilder("sm_guard_probe")
                    .AddLifecycleStrategy(MutateStateMachinesInBeforeSaveStrategy.Index)
                    .Build());

            ((ISndContext)ctx).Persistence.Save.RequestSaveGame("guarded");
            var ex = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
            Assert.Contains("BeforeSave", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            ContextRefHolder.Context = null;
        }
    }

    [Fact]
    public void SaveFileHandle_SegmentExactDotDotCheck_AllowsDoubleDotInsideFilename_RejectsParentSegment()
    {
        var fs = new MemoryFileSystem();
        var handle = new SaveFileHandle(
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            new DefaultSavePathPolicy());

        Assert.Equal("a..b.json", handle.GetRelativePath("root/a..b.json"));
        Assert.Throws<ArgumentException>(() => handle.GetRelativePath("root/../escape.json"));
        Assert.Throws<ArgumentException>(() => handle.GetRelativePath("root/sub/../escape.json"));
        Assert.Throws<ArgumentException>(() => handle.GetRelativePath("root/.."));
    }

    [Fact]
    public void PersistentBlackboard_PersistFailure_RollsBackInMemoryState()
    {
        var innerFs = new MemoryFileSystem();
        var fs = new ToggleFailWriteFileSystem(innerFs);
        var io = TestFactory.CreateIoGateway(fs);
        var meta = TestFactory.CreateFileMetaAccess(fs);
        var resolver = TestFactory.CreatePathResolver(fs);
        var mapping = new TypeStringMapping();
        var registry = DataSourceFactory.CreateDefaultRegistry(mapping);
        var bb = new PersistentBlackboard(meta, resolver, "root", io, registry, new Blackboard.Blackboard());
        bb.SetValue("initial", 10);

        fs.FailWrites = true;

        Assert.Throws<IOException>(() => bb.SetValue("initial", 99));
        Assert.Equal((true, 10), bb.TryGet<int>("initial"));

        Assert.Throws<IOException>(() => bb.Remove("initial"));
        Assert.Equal((true, 10), bb.TryGet<int>("initial"));

        Assert.Throws<IOException>(() => bb.Clear());
        Assert.Equal((true, 10), bb.TryGet<int>("initial"));

        Assert.Throws<IOException>(() => bb.DeserializeAll(new Dictionary<string, TypedData>
        {
            ["other"] = TypedData.From(5),
        }));
        Assert.Equal((true, 10), bb.TryGet<int>("initial"));
        Assert.False(bb.ContainsKey("other"));
    }

    [Fact]
    public void FullMemorySndSceneHost_RejectsBlankAndDuplicateNames()
    {
        var fs = new MemoryFileSystem();
        var logger = new TestLogger();
        var host = new FullMemorySndSceneHost(logger);
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        host.BindWorld(runtime.SndWorld);
        var ctx = new SndContext(new SndContextParameters(
            runtime,
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            "initial",
            "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        using var cleanup = new ContextCleanup(ctx);
        host.BindContext(ctx);

        Assert.Throws<ArgumentException>(() => host.CreateEntity(new SndMetaData { Name = "  " }));
        host.CreateEntity(new SndMetaFluentBuilder("unique").Build());
        Assert.Throws<InvalidOperationException>(() => host.CreateEntity(new SndMetaFluentBuilder("unique").Build()));
        Assert.Single(host.GetEntities());
    }

    [Fact]
    public void SaveIdempotency_InvalidatedByPartialCheckpoint_AndValidatesPayloadBeforeSkip()
    {
        var fs = new MemoryFileSystem();
        var storage = new DefaultSaveStorageService(
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            new DefaultSavePathPolicy());
        var logger = new TestLogger();

        var payload = new SaveGamePayload
        {
            SaveId = "001",
            ActiveLevelId = "default",
            ProgressNode = TestFactory.NodeFromJson("""{"k":{"type":"Int32","data":1}}"""),
            ProgressStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}"""),
            Levels = new Dictionary<string, LevelPayload>
            {
                ["default"] = new()
                {
                    LevelId = "default",
                    SndSceneNode = TestFactory.NodeFromJson("[]"),
                    SessionNode = TestFactory.NodeFromJson("""{"s":{"type":"String","data":"ok"}}"""),
                    SessionStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}"""),
                }
            }
        };

        storage.WriteSavePayloadToCurrentThenSnapshot(payload, "001", logger);
        Assert.True(fs.Exists("root/current/.payload.sha"));

        // Partial checkpoint invalidates current/.payload.sha so subsequent saves cannot skip.
        storage.WriteProgressOnlyToCurrent(
            TestFactory.NodeFromJson("""{"k":{"type":"Int32","data":2}}"""),
            TestFactory.NodeFromJson("""{"machines":[]}"""));
        Assert.False(fs.Exists("root/current/.payload.sha"));

        // Invalid payload fails validation before idempotency check.
        var badPayload = new SaveGamePayload { SaveId = "001", ActiveLevelId = "" };
        Assert.Throws<InvalidOperationException>(() =>
            storage.WriteSavePayloadToCurrentThenSnapshot(badPayload, "001", logger));
    }

    // ── Helpers & test strategies ───────────────────────────────────────

    private static (SndContext Context, MemoryFileSystem Fs) CreateEntryContext()
    {
        var fs = new MemoryFileSystem();
        var logger = new TestLogger();
        var host = new FullMemorySndSceneHost(logger);
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        host.BindWorld(runtime.SndWorld);
        var ctx = new SndContext(new SndContextParameters(
            runtime,
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            "initial",
            "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        host.BindContext(ctx);
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");
        return (ctx, fs);
    }

    private sealed class ContextCleanup(SndContext ctx) : IDisposable
    {
        public void Dispose()
        {
            try { ctx.Shutdown(); } catch { /* best-effort teardown for test assertions */ }
        }
    }

    private sealed class ToggleFailWriteFileSystem(MemoryFileSystem inner) : IFileSystem
    {
        public bool FailWrites { get; set; }

        public bool Exists(string path) => inner.Exists(path);
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);
        public string ReadAllText(string path) => inner.ReadAllText(path);

        public void WriteAllText(string path, string content, bool overwrite)
        {
            if (FailWrites)
                throw new IOException("disk full");
            inner.WriteAllText(path, content, overwrite);
        }

        public void Copy(string sourcePath, string destinationPath, bool overwrite) =>
            inner.Copy(sourcePath, destinationPath, overwrite);

        public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
            inner.EnumerateFiles(directoryPath, searchPattern, recursive);

        public void CreateDirectory(string directoryPath) => inner.CreateDirectory(directoryPath);
        public void Delete(string path) => inner.Delete(path);
        public string CombinePath(string basePath, string relativePath) => inner.CombinePath(basePath, relativePath);
        public string GetParentDirectory(string path) => inner.GetParentDirectory(path);
        public IEnumerable<string> EnumerateDirectories(string directoryPath) => inner.EnumerateDirectories(directoryPath);
        public void Rename(string sourcePath, string destinationPath) => inner.Rename(sourcePath, destinationPath);
        public void DeleteDirectory(string directoryPath) => inner.DeleteDirectory(directoryPath);
    }

    private sealed class UnregisteredRefMarker;

    private sealed class StubStringConverter : DataSourceConverter<string>
    {
        public override DataSourceNode Write(string value) => DataSourceNode.CreateString(value);
        public override string Read(DataSourceNode node) => node.AsString();
    }

    private sealed record DirectPayload(int Value);

    [StrategyIndex("hardening.direct_active")]
    private sealed class DirectInputActiveStrategy : ActiveStrategyJsonBase<DirectPayload>
    {
        public const string Index = "hardening.direct_active";

        protected override object? Execute(ISndEntity entity, IStrategyContext ctx, DirectPayload input) =>
            input.Value < 0
                ? ActiveStrategyResult.Fail("value must be non-negative")
                : ActiveStrategyResult.Ok();
    }

    private static class PhaseProbeTracker
    {
        private static readonly AsyncLocal<List<string>?> _log = new();
        public static List<string>? Log { get => _log.Value; set => _log.Value = value; }
    }

    [StrategyIndex("hardening.phase0", Phase = 0)]
    private sealed class PhaseZeroStrategy : LifecycleStrategyBase
    {
        public const string Index = "hardening.phase0";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            PhaseProbeTracker.Log?.Add($"{entity.Name}:0");
    }

    [StrategyIndex("hardening.phase10", Phase = 10)]
    private sealed class PhaseTenStrategy : LifecycleStrategyBase
    {
        public const string Index = "hardening.phase10";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            PhaseProbeTracker.Log?.Add($"{entity.Name}:10");
    }

    [StrategyIndex("hardening.phase100", Phase = 100)]
    private sealed class PhaseHundredStrategy : LifecycleStrategyBase
    {
        public const string Index = "hardening.phase100";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            PhaseProbeTracker.Log?.Add($"{entity.Name}:100");
    }

    [StrategyIndex("hardening.cross_phase_bad", Phase = 10, After = ["hardening.phase0"])]
    private sealed class InvalidCrossPhaseAfterStrategy : LifecycleStrategyBase;

    [StrategyIndex("hardening.active_bad_phase", Phase = 5)]
    private sealed class InvalidActiveNonZeroPhaseStrategy : ActiveStrategyBase
    {
        public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input) => null;
    }

    private static class ObserverTeardownProbe
    {
        private static readonly AsyncLocal<List<string>?> _unmounted = new();
        public static List<string>? Unmounted { get => _unmounted.Value; set => _unmounted.Value = value; }
    }

    [StrategyIndex("hardening.obs_throw")]
    [ObserveData("hp")]
    private sealed class ThrowingIncomingObserverStrategy : ObserverStrategyBase
    {
        public const string Index = "hardening.obs_throw";
        public override void OnUnmounted(ISndEntity entity, IStrategyContext ctx, ISndEntity target) =>
            throw new InvalidOperationException("boom-observer");
    }

    [StrategyIndex("hardening.obs_record")]
    [ObserveData("hp")]
    private sealed class RecordingIncomingObserverStrategy : ObserverStrategyBase
    {
        public const string Index = "hardening.obs_record";
        public override void OnUnmounted(ISndEntity entity, IStrategyContext ctx, ISndEntity target) =>
            ObserverTeardownProbe.Unmounted?.Add(entity.Name);
    }

    [StrategyIndex("hardening.destroy_self_session")]
    private sealed class DestroySelfSessionInProcessStrategy : LifecycleStrategyBase
    {
        public const string Index = "hardening.destroy_self_session";
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            entity.OwningSession.SessionManager.DestroySession(ISessionManager.ForegroundKey);
    }

    private static class ContextRefHolder
    {
        private static readonly AsyncLocal<ISndContext?> _ctx = new();
        public static ISndContext? Context { get => _ctx.Value; set => _ctx.Value = value; }
    }

    [StrategyIndex("hardening.mutate_sm_in_before_save")]
    private sealed class MutateStateMachinesInBeforeSaveStrategy : LifecycleStrategyBase
    {
        public const string Index = "hardening.mutate_sm_in_before_save";
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var hostCtx = ContextRefHolder.Context!;
            _ = hostCtx.State.ProgressStateMachines!.TryGet("missing", out _);
            hostCtx.State.ProgressStateMachines!.Clear();
        }
    }
}
