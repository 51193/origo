using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Origo.SourceGeneration.Tests;

public sealed class GodotGeneratedXmlDocSuppressorTests
{
    private static readonly MetadataReference[] _runtimeReferences = LoadRuntimeReferences();

    private static MetadataReference[] LoadRuntimeReferences()
    {
        var tpa = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        return [.. tpa.Split(Path.PathSeparator)
            .Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                        && !Path.GetFileName(p).StartsWith("Origo.", StringComparison.OrdinalIgnoreCase))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))];
    }

    private static async Task<ImmutableArray<Diagnostic>> RunWithSuppressorAsync(string source, string filePath)
    {
        var parseOptions = new CSharpParseOptions(
            LanguageVersion.Latest,
            documentationMode: DocumentationMode.Diagnose);

        var tree = CSharpSyntaxTree.ParseText(source, parseOptions, path: filePath);
        var compilation = CSharpCompilation.Create(
            "SuppressorTestAssembly",
            [tree],
            _runtimeReferences,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                specificDiagnosticOptions: ImmutableDictionary<string, ReportDiagnostic>.Empty
                    .Add("CS1591", ReportDiagnostic.Warn)));

        var withAnalyzers = compilation.WithAnalyzers(
            [new GodotGeneratedXmlDocSuppressor()],
            new CompilationWithAnalyzersOptions(
                options: new AnalyzerOptions([]),
                onAnalyzerException: null,
                concurrentAnalysis: true,
                logAnalyzerExecutionTime: false,
                reportSuppressedDiagnostics: true));

        return await withAnalyzers.GetAllDiagnosticsAsync();
    }

    [Fact]
    public async Task SuppressesCs1591ForGodotSourceGeneratorsGodotInternal()
    {
        const string source = """
            namespace Sample;

            /// <summary>Host node.</summary>
            public partial class SampleHost
            {
                protected internal static partial class GodotInternal
                {
                    public static void GetGodotMethodTrampolines() { }
                }
            }
            """;

        var diagnostics = await RunWithSuppressorAsync(
            source,
            "Godot.SourceGenerators/Godot.SourceGenerators.ScriptMethodsGenerator/Sample.SampleHost_ScriptMethods.generated.cs");

        var cs1591 = diagnostics.Where(d => d.Id == "CS1591").ToArray();
        Assert.Equal(2, cs1591.Length);
        Assert.All(cs1591, d => Assert.True(d.IsSuppressed));
    }

    [Fact]
    public async Task DoesNotSuppressCs1591InHandWrittenFiles()
    {
        const string source = """
            namespace Sample;

            public partial class SampleHost
            {
                protected internal static partial class GodotInternal
                {
                    public static void GetGodotMethodTrampolines() { }
                }
            }
            """;

        var diagnostics = await RunWithSuppressorAsync(source, "Bootstrap/SampleHost.cs");

        var cs1591 = diagnostics.Where(d => d.Id == "CS1591").ToArray();
        Assert.NotEmpty(cs1591);
        Assert.All(cs1591, d => Assert.False(d.IsSuppressed));
    }

    [Fact]
    public async Task DoesNotSuppressCs1591ForNonGodotInternalMemberInGeneratedFile()
    {
        const string source = """
            namespace Sample;

            public partial class SampleHost
            {
                public static void UndocumentedHelper() { }
            }
            """;

        var diagnostics = await RunWithSuppressorAsync(
            source,
            "Godot.SourceGenerators/Godot.SourceGenerators.ScriptMethodsGenerator/Sample.SampleHost_ScriptMethods.generated.cs");

        var cs1591 = diagnostics.Where(d => d.Id == "CS1591").ToArray();
        Assert.NotEmpty(cs1591);
        Assert.All(cs1591, d => Assert.False(d.IsSuppressed));
    }

    [Fact]
    public async Task DoesNotSuppressCs1591WhenFilePathIsEmpty()
    {
        const string source = """
            namespace Sample;

            public partial class SampleHost
            {
                protected internal static partial class GodotInternal
                {
                    public static void GetGodotMethodTrampolines() { }
                }
            }
            """;

        var diagnostics = await RunWithSuppressorAsync(source, string.Empty);

        var cs1591 = diagnostics.Where(d => d.Id == "CS1591").ToArray();
        Assert.NotEmpty(cs1591);
        Assert.All(cs1591, d => Assert.False(d.IsSuppressed));
    }
}
