using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Origo.SourceGeneration.Tests;

public class SndDataModelGeneratorTests
{
    private const string _contractsScaffold = """
        #nullable enable
        using System;
        using System.Collections.Generic;
        using System.Collections.Immutable;

        namespace Origo.Core.DataSource
        {
            public enum DataSourceNodeKind { Null, Bool, Number, Text, Array, Map }
            public sealed class DataSourceNode : IDisposable
            {
                public DataSourceNodeKind Kind => DataSourceNodeKind.Map;
                public bool IsNull => false;
                public int Count => 0;
                public IEnumerable<string> Keys => Array.Empty<string>();
                public DataSourceNode this[string key] => this;
                public DataSourceNode this[int index] => this;
                public bool TryGetValue(string key, out DataSourceNode? value) { value = this; return true; }
                public string AsString() => string.Empty;
                public T As<T>() => default!;
                public void Add(string key, DataSourceNode value) { }
                public void Add(DataSourceNode value) { }
                public static DataSourceNode CreateObject() => new();
                public static DataSourceNode CreateArray() => new();
                public static DataSourceNode CreateNull() => new();
                public static DataSourceNode CreateString(string v) => new();
                public static DataSourceNode CreateBoolean(bool v) => new();
                public static DataSourceNode CreateNumber(int v) => new();
                public static DataSourceNode CreateNumber(long v) => new();
                public static DataSourceNode CreateNumber(float v) => new();
                public static DataSourceNode CreateNumber(double v) => new();
                public static DataSourceNode CreateNumber(string v) => new();
                public void Dispose() { }
            }

            public abstract class DataSourceConverterBase { }
            public abstract class DataSourceConverter<T> : DataSourceConverterBase
            {
                public abstract T Read(DataSourceNode node);
                public abstract DataSourceNode Write(T value);
            }

            public sealed class DataSourceConverterRegistry
            {
                public void Register<T>(DataSourceConverter<T> converter) { }
                public T Read<T>(DataSourceNode node) => default!;
                public DataSourceNode Write<T>(T value) => DataSourceNode.CreateObject();
            }
        }

        namespace Origo.Core.Serialization
        {
            public sealed class TypeStringMapping
            {
                public void RegisterType<T>(string typeName) { }
            }
        }

        namespace Origo.Core.Snd.Metadata
        {
            [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
            public sealed class SndDataModelAttribute : Attribute
            {
                public SndDataModelAttribute(string typeName) => TypeName = typeName;
                public string TypeName { get; }
            }

            public interface ISndDataModelRegistrar
            {
                void Register(Origo.Core.Serialization.TypeStringMapping typeMapping, Origo.Core.DataSource.DataSourceConverterRegistry converterRegistry);
            }

            [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
            public sealed class SndDataModelRegistrarAttribute : Attribute
            {
                public SndDataModelRegistrarAttribute(Type registrarType) => RegistrarType = registrarType;
                public Type RegistrarType { get; }
            }
        }
        """;

    private static GeneratorOutput RunModelGenerator(string userSource)
    {
        var compilation = GeneratorTestHarness.CreateCompilation(
            "TestConsumer",
            _contractsScaffold + "\n" + userSource);

        var driver = CSharpGeneratorDriver.Create(
            [new SndDataModelGenerator().AsSourceGenerator()],
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest));

        var ran = driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var outputCompilation, out var genDiags);

        var runResult = ran.GetRunResult();
        var sources = runResult.Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => s.SourceText.ToString())
            .ToImmutableArray();
        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return new GeneratorOutput(sources, genDiags, compileErrors);
    }

    [Fact]
    public void ValidPositionalRecord_WithPrimitivesEnumsNestedAndCollections_GeneratesCleanly()
    {
        var source = """
            namespace Demo
            {
                using System;
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;

                public enum Rarity { Common, Rare }

                [SndDataModel("demo.item")]
                public sealed partial record ItemModel(
                    string Id,
                    int Count,
                    Rarity Rarity,
                    Guid Token,
                    DateTime CreatedUtc,
                    DateTimeOffset UpdatedAt,
                    TimeSpan Duration,
                    char Grade,
                    decimal Price,
                    int? OptionalBonus,
                    string? Note)
                {
                    public int ComputedDouble => Count * 2;
                }

                [SndDataModel("demo.inventory")]
                public sealed partial record InventoryModel(
                    ImmutableArray<ItemModel> Items,
                    ImmutableDictionary<string, int> Tags,
                    ImmutableArray<ImmutableArray<int>> Grid,
                    ItemModel? Equipped);
            }
            """;

        var result = RunModelGenerator(source);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompileErrors);
        Assert.Contains("OrigoAssemblySndDataModelRegistrar", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("typeMapping.RegisterType<global::Demo.ItemModel>(\"demo.item\")", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("typeMapping.RegisterType<global::Demo.InventoryModel>(\"demo.inventory\")", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("__OrigoSeqEq", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("__OrigoDictEq", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.DoesNotContain("computedDouble", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadonlyRecordStruct_AndInitOnlyModel_AndNestedInPartialClass_GenerateCleanly()
    {
        var source = """
            namespace Demo
            {
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;

                [SndDataModel("demo.coord")]
                public readonly partial record struct CoordModel(int X, int Y);

                [SndDataModel("demo.init_only")]
                public sealed partial record InitOnlyModel
                {
                    public string Name { get; init; } = string.Empty;
                    public ImmutableArray<CoordModel> Path { get; init; } = ImmutableArray<CoordModel>.Empty;
                }

                public partial class Outer
                {
                    [SndDataModel("demo.nested")]
                    public sealed partial record NestedModel(string Key, int Value);
                }
            }
            """;

        var result = RunModelGenerator(source);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompileErrors);
        Assert.Contains("demo.coord", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("demo.init_only", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("demo.nested", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void UserDeclaredEquals_SkipsGeneratedEqualityOverride()
    {
        var source = """
            namespace Demo
            {
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;

                [SndDataModel("demo.custom_eq")]
                public sealed partial record CustomEqModel(ImmutableArray<int> Values)
                {
                    public bool Equals(CustomEqModel? other) => other is not null && Values.Length == other.Values.Length;
                    public override int GetHashCode() => Values.Length;
                }
            }
            """;

        var result = RunModelGenerator(source);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompileErrors);
        Assert.DoesNotContain("__OrigoSeqEq", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed class BadModel { public int X { get; init; } }")]
    [InlineData("public partial record BadModel(int X);")]
    [InlineData("public sealed record BadModel(int X);")]
    [InlineData("public partial record struct BadModel(int X);")]
    public void InvalidTypeDeclaration_ReportsORIGOSG010(string declaration)
    {
        var source = $$"""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.bad")]
                {{declaration}}
            }
            """;

        var result = RunModelGenerator(source);

        Assert.True(result.HasGeneratorDiagnostic("ORIGOSG010"));
    }

    [Fact]
    public void EmptyOrDuplicateTypeName_ReportsORIGOSG011()
    {
        var emptyResult = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("   ")]
                public sealed partial record EmptyNameModel(int X);
            }
            """);
        Assert.True(emptyResult.HasGeneratorDiagnostic("ORIGOSG011"));

        var dupResult = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.dup")]
                public sealed partial record DupA(int X);
                [SndDataModel("demo.dup")]
                public sealed partial record DupB(int Y);
            }
            """);
        Assert.Equal(2, dupResult.GeneratorDiagnostics.Count(d => d.Id == "ORIGOSG011"));
        Assert.Empty(dupResult.GeneratedSources);
    }

    [Fact]
    public void GenericOrNonPartialOuter_ReportsORIGOSG012()
    {
        var genericResult = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.gen")]
                public sealed partial record GenericModel<T>(T Value);
            }
            """);
        Assert.True(genericResult.HasGeneratorDiagnostic("ORIGOSG012"));

        var nestedResult = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                public class NonPartialOuter
                {
                    [SndDataModel("demo.nested_bad")]
                    public sealed partial record InnerModel(int X);
                }
            }
            """);
        Assert.True(nestedResult.HasGeneratorDiagnostic("ORIGOSG012"));
    }

    [Theory]
    [InlineData("public int MutableProp { get; set; }")]
    [InlineData("private readonly int _field = 1;")]
    [InlineData("public System.Collections.Generic.List<int> ListProp { get; init; } = new();")]
    [InlineData("public int[] ArrayProp { get; init; } = System.Array.Empty<int>();")]
    [InlineData("public System.Collections.Immutable.ImmutableDictionary<int, string> IntKeyDict { get; init; } = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty;")]
    public void MutableOrUnsupportedMember_ReportsORIGOSG013(string memberDeclaration)
    {
        var source = $$"""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.mutable")]
                public sealed partial record BadMemberModel
                {
                    {{memberDeclaration}}
                }
            }
            """;

        var result = RunModelGenerator(source);

        Assert.True(result.HasGeneratorDiagnostic("ORIGOSG013"));
    }

    [Fact]
    public void NoAccessibleConstructor_ReportsORIGOSG014()
    {
        var source = """
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.no_ctor")]
                public sealed partial record PrivateCtorModel
                {
                    private PrivateCtorModel(int x) => X = x;
                    public int X { get; }
                }
            }
            """;

        var result = RunModelGenerator(source);

        Assert.True(result.HasGeneratorDiagnostic("ORIGOSG014"));
    }

    [Fact]
    public void DuplicateCamelCaseFieldName_ReportsORIGOSG015()
    {
        var source = """
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.dup_field")]
                public sealed partial record DupFieldModel(int Value, int value);
            }
            """;

        var result = RunModelGenerator(source);

        Assert.True(result.HasGeneratorDiagnostic("ORIGOSG015"));
    }

    [Fact]
    public void IncrementalPipeline_UnrelatedEdit_CachesGeneratedOutput()
    {
        var baseSource = _contractsScaffold + """
            namespace Demo
            {
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;

                [SndDataModel("demo.cached")]
                public sealed partial record CachedModel(string Id, ImmutableArray<int> Scores);

                public static class Helper { public static int Compute() => 1; }
            }
            """;

        var editedSource = baseSource.Replace("Compute() => 1;", "Compute() => 2;", StringComparison.Ordinal);

        var comp1 = GeneratorTestHarness.CreateCompilation("IncrementalDemo", baseSource);
        var comp2 = GeneratorTestHarness.CreateCompilation("IncrementalDemo", editedSource);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new SndDataModelGenerator().AsSourceGenerator()],
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            driverOptions: new GeneratorDriverOptions(
                disabledOutputs: IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(comp1, TestContext.Current.CancellationToken);
        driver = driver.RunGenerators(comp2, TestContext.Current.CancellationToken);

        var result = driver.GetRunResult().Results.Single();
        Assert.NotEmpty(result.TrackedOutputSteps);
        var reasons = result.TrackedOutputSteps
            .SelectMany(kv => kv.Value)
            .SelectMany(step => step.Outputs)
            .Select(o => o.Reason)
            .ToList();
        Assert.All(reasons, r => Assert.Equal(IncrementalStepRunReason.Cached, r));
    }

    [Fact]
    public void DerivedRecord_ReportsORIGOSG010()
    {
        var result = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                public record BaseRecord(int BaseVal);
                [SndDataModel("demo.derived")]
                public sealed partial record DerivedRecord(int X) : BaseRecord(X);
            }
            """);

        Assert.True(result.HasGeneratorDiagnostic("ORIGOSG010"));
    }

    [Fact]
    public void ThreeLevelNestedCollections_CompileWithoutLambdaShadowing()
    {
        var result = RunModelGenerator("""
            namespace Demo
            {
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;

                [SndDataModel("demo.deep")]
                public sealed partial record DeepModel(
                    ImmutableDictionary<string, ImmutableArray<ImmutableArray<int>>> Cube);
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompileErrors);
    }

    [Fact]
    public void NullableImmutableArray_AndFlagsEnum_ReportORIGOSG013()
    {
        var nullableArr = RunModelGenerator("""
            namespace Demo
            {
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.null_arr")]
                public sealed partial record NullArrModel(ImmutableArray<int>? Values);
            }
            """);
        Assert.True(nullableArr.HasGeneratorDiagnostic("ORIGOSG013"));

        var flagsEnum = RunModelGenerator("""
            namespace Demo
            {
                using System;
                using Origo.Core.Snd.Metadata;
                [Flags]
                public enum Perm { None = 0, Read = 1, Write = 2 }
                [SndDataModel("demo.flags")]
                public sealed partial record FlagsModel(Perm Permissions);
            }
            """);
        Assert.True(flagsEnum.HasGeneratorDiagnostic("ORIGOSG013"));
    }

    [Fact]
    public void PrivateNestedAndInterfaceOuter_ReportORIGOSG012()
    {
        var privNested = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                public partial class Host
                {
                    [SndDataModel("demo.priv")]
                    private sealed partial record SecretModel(int X);
                }
            }
            """);
        Assert.True(privNested.HasGeneratorDiagnostic("ORIGOSG012"));

        var ifaceOuter = RunModelGenerator("""
            namespace Demo
            {
                using Origo.Core.Snd.Metadata;
                public partial interface IHost
                {
                    [SndDataModel("demo.iface")]
                    public sealed partial record IfaceInnerModel(int X);
                }
            }
            """);
        Assert.True(ifaceOuter.HasGeneratorDiagnostic("ORIGOSG012"));
    }

    [Fact]
    public void UserDeclaredGetHashCodeOnly_DoesNotEmitDuplicateGetHashCode()
    {
        var result = RunModelGenerator("""
            namespace Demo
            {
                using System.Collections.Immutable;
                using Origo.Core.Snd.Metadata;
                [SndDataModel("demo.hash_only")]
                public sealed partial record HashOnlyModel(ImmutableArray<int> Values)
                {
                    public override int GetHashCode() => Values.Length;
                }
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompileErrors);
    }
}
