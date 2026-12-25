using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Kernel.Ports;
using Origo.Core.Logging;
using Origo.Core.Runtime.Console;
using Origo.Core.Save.Meta;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public sealed class ContractHardeningTests
{
    [Fact]
    public void Contracts_020Closure_InterfaceHierarchyAndSingleAccessPaths()
    {
        // ISndSceneReadAccess returns compile-time IReadOnlySndEntity views;
        // ISessionRun exposes mutable ISndEntity queries without inheriting ISndSceneReadAccess.
        Assert.False(typeof(ISndSceneReadAccess).IsAssignableFrom(typeof(ISessionRun)));
        Assert.Equal(
            typeof(IReadOnlySndEntity),
            typeof(ISndSceneReadAccess).GetMethod(nameof(ISndSceneReadAccess.FindByName))!.ReturnType);
        Assert.Equal(
            typeof(ISndEntity),
            typeof(ISessionRun).GetMethod(nameof(ISessionRun.FindByName))!.ReturnType);
        Assert.True(typeof(IReadOnlySndEntity).IsAssignableFrom(typeof(ISndEntity)));
        Assert.True(typeof(IReadOnlySndDataAccess).IsAssignableFrom(typeof(ISndDataAccess)));
        Assert.True(typeof(IPathResolver).IsAssignableFrom(typeof(IFileSystem)));

        // IStateMachine keeps load-flush and quit-pop framework-internal.
        Assert.Null(typeof(IStateMachine).GetMethod(
            "FlushAfterLoad", BindingFlags.Instance | BindingFlags.Public));
        Assert.Null(typeof(IStateMachine).GetMethod(
            "TryPopOnQuit", BindingFlags.Instance | BindingFlags.Public));

        // ISndWorldAccess has no duplicate template/clone entry points.
        Assert.Null(typeof(ISndWorldAccess).GetMethod("CloneMetaData"));
        Assert.Null(typeof(ISndWorldAccess).GetMethod("ResolveTemplate"));

        // ISndObserverStrategyAccess uses entity-target overloads only; HasObserverStrategy lives on IReadOnlySndEntity.
        Assert.Null(typeof(ISndObserverStrategyAccess).GetMethod(
            nameof(ISndObserverStrategyAccess.MountObserverStrategy), [typeof(string), typeof(string)]));
        Assert.Null(typeof(ISndObserverStrategyAccess).GetMethod(
            nameof(ISndObserverStrategyAccess.UnmountObserverStrategy), [typeof(string), typeof(string)]));
        Assert.NotNull(typeof(IReadOnlySndEntity).GetMethod(
            nameof(IReadOnlySndEntity.HasObserverStrategy), [typeof(IReadOnlySndEntity), typeof(string)]));

        // Host persistence exposes neutral ISndArchiveFileAccess, shared with IBeforeSaveContext.
        Assert.Equal(
            typeof(ISndArchiveFileAccess),
            typeof(ISndContextPersistence).GetProperty(nameof(ISndContextPersistence.ArchiveFileAccess))!.PropertyType);
        Assert.Equal(
            typeof(ISndArchiveFileAccess),
            typeof(IBeforeSaveContext).GetProperty(nameof(IBeforeSaveContext.ArchiveFiles))!.PropertyType);
        Assert.Equal(
            typeof(ISndArchiveReadAccess),
            typeof(IStrategyHookContext).GetProperty(nameof(IStrategyHookContext.ArchiveFiles))!.PropertyType);
    }

    [Fact]
    public void DataSourceNode_StrictShape_AsChar_DecimalExponent_AndNestedLazyExpansion()
    {
        using var arr = DataSourceNode.CreateArray();
        Assert.Throws<InvalidOperationException>(() => arr.TryGetValue("k", out _));
        Assert.Throws<InvalidOperationException>(() => arr.ContainsKey("k"));
        Assert.Throws<InvalidOperationException>(() => _ = arr["k"]);

        var text = DataSourceNode.CreateString("hello");
        Assert.Throws<InvalidOperationException>(() => _ = text["k"]);
        Assert.Throws<InvalidOperationException>(() => _ = text.Keys);
        Assert.Throws<InvalidOperationException>(() => _ = text[0]);
        Assert.Throws<InvalidOperationException>(() => _ = text.Count);
        Assert.Throws<InvalidOperationException>(() => _ = text.Elements);

        using var obj = DataSourceNode.CreateObject();
        Assert.Throws<InvalidOperationException>(() => _ = obj[0]);
        Assert.Throws<ArgumentNullException>(() => obj.Add(null!, DataSourceNode.CreateString("v")));
        Assert.Throws<ArgumentNullException>(() => obj.Add("k", null!));
        obj.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = obj.Keys);

        // AsChar requires single-char Text node.
        Assert.Throws<InvalidOperationException>(() => DataSourceNode.CreateString("hello").AsChar());
        Assert.Throws<InvalidOperationException>(() => DataSourceNode.CreateString("").AsChar());
        Assert.Throws<InvalidOperationException>(() => DataSourceNode.CreateBoolean(true).AsChar());
        Assert.Throws<InvalidOperationException>(() => DataSourceNode.CreateNumber(1).AsChar());
        Assert.Equal('z', DataSourceNode.CreateString("z").AsChar());

        // Decimal supports JSON scientific notation and rejects thousands commas/whitespace.
        Assert.Equal(0.00001m, DataSourceNode.CreateNumber("1e-5").As<decimal>());
        Assert.Equal(150m, DataSourceNode.CreateNumber("1.5e2").As<decimal>());
        Assert.Throws<FormatException>(() => DataSourceNode.CreateString("1,000").As<decimal>());
        Assert.Throws<FormatException>(() => DataSourceNode.CreateString("1,000").As<float>());
        Assert.Throws<FormatException>(() => DataSourceNode.CreateString(" 1.5 ").As<double>());

        // Nested lazy expander resolves cleanly.
        using var nestedLazy = DataSourceNode.CreateLazy(
            "inner",
            _ => DataSourceNode.CreateLazy("leaf", _ => DataSourceNode.CreateString("ok")));
        Assert.Equal("ok", nestedLazy.AsString());
    }

    private interface IAlpha;
    private interface IBeta;
    private sealed class AlphaBeta : IAlpha, IBeta;

    private sealed class NullReturningIntConverter : DataSourceConverter<int>
    {
        public override int Read(DataSourceNode node) => 0;
        public override DataSourceNode Write(int value) => DataSourceNode.CreateNumber(value);
    }

    private sealed class NullObjectConverter : DataSourceConverter<object>
    {
        public override object Read(DataSourceNode node) => null!;
        public override DataSourceNode Write(object value) => DataSourceNode.CreateNull();
    }

    private sealed class DummyAlphaConverter : DataSourceConverter<IAlpha>
    {
        public override IAlpha Read(DataSourceNode node) => new AlphaBeta();
        public override DataSourceNode Write(IAlpha value) => DataSourceNode.CreateObject();
    }

    private sealed class DummyBetaConverter : DataSourceConverter<IBeta>
    {
        public override IBeta Read(DataSourceNode node) => new AlphaBeta();
        public override DataSourceNode Write(IBeta value) => DataSourceNode.CreateObject();
    }

    [Fact]
    public void DataSourceConverterRegistry_RejectsNullForValueTypes_TypeMismatchOnWrite_AndAmbiguousInterfaces()
    {
        var registry = new DataSourceConverterRegistry();
        registry.Register(new NullObjectConverter());

        var intType = typeof(int);
        var nullableIntType = typeof(int?);
        var alphaBetaType = typeof(AlphaBeta);

        Assert.Throws<ArgumentNullException>(() => registry.Register<int>(null!));
        Assert.Throws<ArgumentNullException>(() => registry.Read<int>(null!));
        Assert.Throws<ArgumentNullException>(() => registry.Read(null!, DataSourceNode.CreateNull()));
        Assert.Throws<ArgumentNullException>(() => registry.Read(intType, null!));
        Assert.Throws<ArgumentNullException>(() => registry.Write(null!, "x"));

        // Base-class converter returning null for a non-nullable value type must fail fast.
        Assert.Throws<InvalidOperationException>(() => registry.Read(intType, DataSourceNode.CreateNull()));
        Assert.Null(registry.Read(nullableIntType, DataSourceNode.CreateNull()));

        // Write(Type, object?) validates assignability.
        registry.Register(new NullReturningIntConverter());
        Assert.Throws<ArgumentException>(() => registry.Write(intType, "not-an-int"));

        // Ambiguous interface match fails deterministically (separate registry without object fallback).
        var ifaceRegistry = new DataSourceConverterRegistry();
        ifaceRegistry.Register(new DummyAlphaConverter());
        ifaceRegistry.Register(new DummyBetaConverter());
        Assert.Throws<InvalidOperationException>(() => ifaceRegistry.Read(alphaBetaType, DataSourceNode.CreateObject()));
    }

    [Fact]
    public void TypedData_DistinctNaNPayloads_CompareEqualWithSameHashCode()
    {
        var f1 = TypedData.From(float.NaN);
        var f2 = TypedData.From(BitConverter.Int32BitsToSingle(0x7FC00001));
        Assert.Equal(f1, f2);
        Assert.Equal(f1.GetHashCode(), f2.GetHashCode());

        var d1 = TypedData.From(double.NaN);
        var d2 = TypedData.From(BitConverter.Int64BitsToDouble(0x7FF8000000000001L));
        Assert.Equal(d1, d2);
        Assert.Equal(d1.GetHashCode(), d2.GetHashCode());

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
    public void TypedDataObjectConverter_HomeStringKind_RejectsWrongTypeAndAllowsNull()
    {
        var (_, nullRef) = TypedDataObjectConverter.FromObject(TypedData.KindMap.String, null!);
        Assert.Null(nullRef);

        var (_, strRef) = TypedDataObjectConverter.FromObject(TypedData.KindMap.String, "ok");
        Assert.Equal("ok", strRef);

        Assert.Throws<InvalidCastException>(() =>
            TypedDataObjectConverter.FromObject(TypedData.KindMap.String, 123));
    }

    [Fact]
    public void LogMessageBuilder_FormatsContextWithInvariantCulture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var msg = new LogMessageBuilder()
                .SetElapsedMs(1.5d)
                .AddContext("delta", 1.5f)
                .AddContext("ratio", 2.25m)
                .Build("tick");
            Assert.Equal("[+1.50ms] tick | delta=1.5, ratio=2.25", msg);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Blackboard_DeserializeAll_RejectsNullOrUnregisteredNullEntries()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("keep", 42);
        Assert.Throws<ArgumentException>(() => bb.DeserializeAll(new Dictionary<string, TypedData>
        {
            ["ok"] = TypedData.From(1),
            ["k"] = TypedData.Null
        }));
        Assert.True(bb.TryGet<int>("keep", out var keep1));
        Assert.Equal(42, keep1);
        Assert.False(bb.ContainsKey("ok"));

        Assert.Throws<ArgumentException>(() => bb.DeserializeAll(new Dictionary<string, TypedData>
        {
            ["k"] = new TypedData(TypedData.UnregisteredKind, 0, null)
        }));
        Assert.True(bb.TryGet<int>("keep", out var keep2));
        Assert.Equal(42, keep2);
    }

    [Fact]
    public void SndMetaData_DeepClone_ClonesByteArrays_AndBuilderRejectsDuplicateStrategies()
    {
        var meta = new SndMetaFluentBuilder("e1")
            .AddLifecycleStrategy("s.a")
            .AddActiveStrategy("a.a")
            .SetBytes("blob", [1, 2, 3])
            .Build();
        var dict = new Dictionary<string, string>(StringComparer.Ordinal) { ["k"] = "v1" };
        meta.DataMetaData!.Pairs["dict"] = TypedData.From(dict);
        var jagged = new[] { new[] { 1, 2 } };
        meta.DataMetaData!.Pairs["jagged"] = TypedData.From(jagged);

        var clone = meta.DeepClone();
        var originalBytes = (byte[])meta.DataMetaData!.Pairs["blob"]._ref!;
        var clonedBytes = (byte[])clone.DataMetaData!.Pairs["blob"]._ref!;
        Assert.NotSame(originalBytes, clonedBytes);
        clonedBytes[0] = 99;
        Assert.Equal(1, originalBytes[0]);

        var clonedDict = (Dictionary<string, string>)clone.DataMetaData!.Pairs["dict"]._ref!;
        Assert.NotSame(dict, clonedDict);
        clonedDict["k"] = "mutated";
        Assert.Equal("v1", dict["k"]);

        var clonedJagged = (int[][])clone.DataMetaData!.Pairs["jagged"]._ref!;
        Assert.NotSame(jagged[0], clonedJagged[0]);
        clonedJagged[0][0] = 77;
        Assert.Equal(1, jagged[0][0]);

        // Boxed TypedData values nested inside object?[] / object[,] must also deep-clone mutable payloads.
        var boxedInnerArr = new[] { 10, 20 };
        var boxedInnerDict = new Dictionary<string, string>(StringComparer.Ordinal) { ["x"] = "orig" };
        var objArray = new object?[]
        {
            TypedData.From(boxedInnerArr),
            TypedData.From(boxedInnerDict),
            TypedData.From(42)
        };
        var matrixInnerArr = new[] { 5, 6 };
        var objMatrix = new object[,] { { TypedData.From(matrixInnerArr) } };
        meta.DataMetaData!.Pairs["boxed_arr"] = TypedData.From(objArray);
        meta.DataMetaData!.Pairs["boxed_mat"] = TypedData.From(objMatrix);

        var boxedClone = meta.DeepClone();
        var clonedObjArray = (object?[])boxedClone.DataMetaData!.Pairs["boxed_arr"]._ref!;
        var clonedInnerArr = (int[])((TypedData)clonedObjArray[0]!)._ref!;
        var clonedInnerDict = (Dictionary<string, string>)((TypedData)clonedObjArray[1]!)._ref!;
        Assert.NotSame(boxedInnerArr, clonedInnerArr);
        Assert.NotSame(boxedInnerDict, clonedInnerDict);
        clonedInnerArr[0] = 999;
        clonedInnerDict["x"] = "mutated";
        Assert.Equal(10, boxedInnerArr[0]);
        Assert.Equal("orig", boxedInnerDict["x"]);
        Assert.True(((TypedData)clonedObjArray[2]!).TryGetInt32(out var clonedScalar));
        Assert.Equal(42, clonedScalar);

        var clonedMatrix = (object[,])boxedClone.DataMetaData!.Pairs["boxed_mat"]._ref!;
        var clonedMatrixArr = (int[])((TypedData)clonedMatrix[0, 0])._ref!;
        Assert.NotSame(matrixInnerArr, clonedMatrixArr);
        clonedMatrixArr[0] = 888;
        Assert.Equal(5, matrixInnerArr[0]);

        var builder = new SndMetaFluentBuilder("e2")
            .AddLifecycleStrategy("s.a")
            .AddActiveStrategy("a.a");
        Assert.Throws<ArgumentException>(() => builder.AddLifecycleStrategy("s.a"));
        Assert.Throws<ArgumentException>(() => builder.AddActiveStrategy("a.a"));
    }

    [StrategyIndex("test.contract.object_json_active")]
    private sealed class ObjectJsonActiveStrategy : ActiveStrategyJsonBase<object>
    {
        protected override object? Execute(ISndEntity entity, IStrategyContext ctx, object input) =>
            input is JsonElement elem && elem.ValueKind == JsonValueKind.Object
                ? ActiveStrategyResult.Ok()
                : ActiveStrategyResult.Fail($"unexpected:{input?.GetType().Name ?? "null"}");
    }

    [StrategyIndex("test.contract.init_and_tuple_strategy")]
    private sealed class InitAndTupleImmutableStrategy : LifecycleStrategyBase
    {
        public string Label { get; init; } = "ok";
        private readonly (int X, string Y) _pair = (1, "a");
        public (int X, string Y) ReadPair() => _pair;
    }

    private struct MutableListStruct
    {
        public List<int> Items;
    }

    [StrategyIndex("test.contract.mutable_struct_strategy")]
    private sealed class MutableStructStrategy : LifecycleStrategyBase
    {
        private readonly MutableListStruct _bad = new() { Items = [] };
        public int Count => _bad.Items.Count;
    }

    [Fact]
    public void ActiveStrategyResult_AndObjectJsonBase_ValidateAndRoundTripJson()
    {
        // ActiveStrategyResult constructor and Err helper validate inputs.
        Assert.Throws<ArgumentException>(() => new ActiveStrategyResult(true, "unexpected"));
        Assert.Throws<ArgumentNullException>(() => new ActiveStrategyResult(false, null));
        Assert.Throws<ArgumentException>(() => new ActiveStrategyResult(false, "   "));
        Assert.Throws<ArgumentNullException>(() => ActiveStrategyResults.Err(null!));
        Assert.Throws<ArgumentException>(() => ActiveStrategyResults.Err(""));
        Assert.Throws<ArgumentException>(() => ActiveStrategyResults.Err("   "));

        // Direct JsonSerializer round-trip uses the wire form ("ok" / "err:<message>").
        var okJson = JsonSerializer.Serialize(ActiveStrategyResult.Ok());
        Assert.Equal("\"ok\"", okJson);
        Assert.True(ActiveStrategyResults.IsOk(okJson));
        Assert.Equal(ActiveStrategyResult.Ok(), JsonSerializer.Deserialize<ActiveStrategyResult>(okJson));

        var errJson = JsonSerializer.Serialize(ActiveStrategyResult.Fail("bad_state"));
        Assert.Equal("\"err:bad_state\"", errJson);
        Assert.True(ActiveStrategyResults.TryGetError(errJson, out var errMsg));
        Assert.Equal("bad_state", errMsg);
        Assert.Equal(ActiveStrategyResult.Fail("bad_state"), JsonSerializer.Deserialize<ActiveStrategyResult>(errJson));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ActiveStrategyResult>("\"bogus\""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ActiveStrategyResult>("123"));

        // ActiveStrategyResultJsonConverter is public (for STJ source-gen/AOT) and guards null writer.
        var converter = new ActiveStrategyResultJsonConverter();
        Assert.Throws<ArgumentNullException>(() =>
            converter.Write(null!, ActiveStrategyResult.Ok(), JsonSerializerOptions.Default));

        // Blank/whitespace "err:" wire strings are not valid errors.
        Assert.False(ActiveStrategyResults.TryGetError("err:", out _));
        Assert.False(ActiveStrategyResults.TryGetError("err:   ", out _));
        Assert.False(ActiveStrategyResults.TryGetError("\"err:   \"", out _));

        // ActiveStrategyJsonBase<object> still deserializes incoming JSON strings into JsonElement.
        var strategy = new ObjectJsonActiveStrategy();
        var host = new TestSndSceneHost();
        var entity = host.CreateEntity(new SndMetaFluentBuilder("e").Build());
        var result = strategy.Invoke(entity, new StrategyTestContext(), """{"x":1}""");
        Assert.True(ActiveStrategyResults.IsOk(result));
    }

    [Fact]
    public void ReadOnlySndEntity_EqualsIsSymmetric()
    {
        var host = new TestSndSceneHost();
        var raw = host.CreateEntity(new SndMetaFluentBuilder("sym").Build());
        var ctx = new SaveMetaBuildContext("s1", "lvl", new Blackboard.Blackboard(), new Blackboard.Blackboard(), host);
        var ro1 = ctx.SceneAccess.FindByName("sym")!;
        var ro2 = ctx.SceneAccess.FindByName("sym")!;

        Assert.True(ro1.Equals(ro2));
        Assert.True(ro2.Equals(ro1));
        Assert.False(ro1.Equals(raw));
        Assert.False(raw.Equals(ro1));
    }

    [Fact]
    public void StrategyPool_StatelessCheck_AllowsInitAndImmutableStructs_AndProcessBufferClears()
    {
        Assert.True(SndStrategyPool.ValidateStrategyType(typeof(InitAndTupleImmutableStrategy), out var validErr));
        Assert.Equal(string.Empty, validErr);

        Assert.False(SndStrategyPool.ValidateStrategyType(typeof(MutableStructStrategy), out var badErr));
        Assert.Contains("_bad", badErr, StringComparison.Ordinal);

        var pool = new SndStrategyPool(NullLogger.Instance);
        pool.Register(() => new InitAndTupleImmutableStrategy());
        var mgr = new SndStrategyManager(pool, NullLogger.Instance);
        var host = new TestSndSceneHost();
        var entity = host.CreateEntity(new SndMetaFluentBuilder("buf").Build());
        mgr.RecoverStrategiesOnly(["test.contract.init_and_tuple_strategy"]);
        mgr.Process(entity, 0.016, new StrategyTestContext());

        var bufferField = typeof(SndStrategyManager).GetField(
            "_processBuffer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var buffer = (System.Collections.ICollection)bufferField.GetValue(mgr)!;
        Assert.Empty(buffer);

        mgr.ReleaseStrategiesOnly();
        Assert.Empty(buffer);
    }

    [Fact]
    public void SndMetaData_DeepClone_ClonesMultiDimensionalArraysNestedDictionariesSortedAndConcurrentAndSurvivesCycles()
    {
        var md = new int[1, 1][];
        md[0, 0] = [1, 2];
        var dictArray = new[] { new Dictionary<string, string> { ["k"] = "v" } };
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["a"] = "1" };
        var concurrent = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        concurrent["b"] = "2";
        var cyclic = new object?[1];
        cyclic[0] = cyclic;

        var meta = new SndMetaFluentBuilder("complex_clone")
            .SetData("md", md)
            .SetData("dictArr", dictArray)
            .SetData("sorted", sorted)
            .SetData("concurrent", concurrent)
            .SetData("cyclic", cyclic)
            .Build();

        var clone = meta.DeepClone();
        var clonedMd = (int[,][])clone.DataMetaData!.Pairs["md"]._ref!;
        clonedMd[0, 0][0] = 99;
        Assert.Equal(1, md[0, 0][0]);

        var clonedDictArr = (Dictionary<string, string>[])clone.DataMetaData.Pairs["dictArr"]._ref!;
        clonedDictArr[0]["k"] = "changed";
        Assert.Equal("v", dictArray[0]["k"]);

        var clonedSorted = (SortedDictionary<string, string>)clone.DataMetaData.Pairs["sorted"]._ref!;
        clonedSorted["a"] = "9";
        Assert.Equal("1", sorted["a"]);

        var clonedConcurrent = (System.Collections.Concurrent.ConcurrentDictionary<string, string>)clone.DataMetaData.Pairs["concurrent"]._ref!;
        clonedConcurrent["b"] = "9";
        Assert.Equal("2", concurrent["b"]);

        var clonedCyclic = (object?[])clone.DataMetaData.Pairs["cyclic"]._ref!;
        Assert.NotSame(cyclic, clonedCyclic);
        Assert.Same(clonedCyclic, clonedCyclic[0]);

        // Dictionary subclasses must not crash with ArrayTypeMismatchException or lose their runtime type,
        // and TypedData[] elements wrapping arrays must also clone cleanly.
        var tagMap = new CustomTagMap { ["tag"] = "alpha" };
        var tagArr = new[] { tagMap };
        var tdArr = new[] { TypedData.From(new[] { 10, 20 }) };
        var subMeta = new SndMetaFluentBuilder("subclass_and_td_array")
            .SetData("tagMap", tagMap)
            .SetData("tagArr", tagArr)
            .SetData("tdArr", tdArr)
            .Build();
        var subClone = subMeta.DeepClone();
        Assert.IsType<CustomTagMap>(subClone.DataMetaData!.Pairs["tagMap"]._ref);
        Assert.IsType<CustomTagMap[]>(subClone.DataMetaData.Pairs["tagArr"]._ref);
        var clonedTdArr = (TypedData[])subClone.DataMetaData.Pairs["tdArr"]._ref!;
        ((int[])clonedTdArr[0]._ref!)[0] = 77;
        Assert.Equal(10, ((int[])tdArr[0]._ref!)[0]);
    }

    private sealed class CustomTagMap : Dictionary<string, string>;

    [Fact]
    public void MemoryFileSystem_Rename_FailsFastOnMissingSourceExistingDestinationOrSelfDescendant()
    {
        var fs = new MemoryFileSystem();
        Assert.Throws<FileNotFoundException>(() => fs.Rename("missing", "target"));

        fs.SeedFile("a/file.txt", "1");
        fs.SeedFile("b/file.txt", "2");
        Assert.Throws<IOException>(() => fs.Rename("a", "b"));
        Assert.Throws<IOException>(() => fs.Rename("a/file.txt", "b/file.txt"));
        Assert.Throws<IOException>(() => fs.Rename("a", "a/sub"));

        // Renaming a file must not falsely register the destination file as a directory.
        fs.Rename("a/file.txt", "a/renamed.txt");
        Assert.True(fs.FileExists("a/renamed.txt"));
        Assert.False(fs.DirectoryExists("a/renamed.txt"));
    }

    private sealed class BindableTestSceneHost : ISndSceneHost, ISndSceneHostRuntimeBinder
    {
        private readonly TestSndSceneHost _inner = new();
        public bool Bound { get; private set; }
        public void BindRuntimeDependencies(SndWorld world, Origo.Core.Abstractions.Logging.ILogger logger) => Bound = true;
        public ISndEntity CreateEntity(SndMetaData metaData) => _inner.CreateEntity(metaData);
        public void RemoveEntity(string name) => _inner.RemoveEntity(name);
        public void RemoveAllEntities() => _inner.RemoveAllEntities();
        public void RequestKillEntity(string name) => _inner.RequestKillEntity(name);
        public IReadOnlyCollection<ISndEntity> GetEntities() => _inner.GetEntities();
        public ISndEntity? FindByName(string name) => _inner.FindByName(name);
        public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue) => _inner.FindByData(dataKey, expectedValue);
        public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex) => _inner.FindByStrategy(strategyIndex);
        public IReadOnlyList<SndMetaData> BuildMetaList() => _inner.BuildMetaList();
        public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList) => _inner.RecoverFromMetaList(metaList);
        public void ProcessAll(double delta) => _inner.ProcessAll(delta);
    }

    [Fact]
    public void AdapterHostKernelPort_CreateRuntime_HonorsConfigureStartupRegistry_AndRejectsHalfConsole()
    {
        var fs = new MemoryFileSystem();
        var host = new BindableTestSceneHost();
        var startupInvoked = false;
        var adapterInvoked = false;

        var bundle = AdapterHostKernelPort.CreateRuntime(
            new OrigoHostOptions
            {
                Meta = new OrigoMeta("Test", "0.2.0", "Banner"),
                FileSystem = fs,
                Logger = NullLogger.Instance,
                ConfigureStartupRegistry = (_, _) => startupInvoked = true
            },
            host,
            "/saves/system.json",
            (_, _) => adapterInvoked = true);

        Assert.True(adapterInvoked);
        Assert.True(startupInvoked);
        Assert.True(host.Bound);
        Assert.NotNull(bundle.Runtime);

        // Passing only one console channel must fail fast like HostKernelPort.
        Assert.Throws<ArgumentException>(() => AdapterHostKernelPort.CreateRuntime(
            new OrigoHostOptions
            {
                Meta = new OrigoMeta("Test", "0.2.0", "Banner"),
                FileSystem = fs,
                Logger = NullLogger.Instance,
                ConsoleInput = new ConsoleInputBuffer()
            },
            new BindableTestSceneHost(),
            "/saves/system.json"));
    }
}
