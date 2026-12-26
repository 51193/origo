using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Origo.SourceGeneration;

/// <summary>
///     Suppresses CS1591 (missing XML documentation comment) strictly for
///     <c>GodotInternal</c> trampoline types and members emitted by Godot 4.8's
///     <c>Godot.SourceGenerators</c>, which lack both XML comments and an
///     <c>&lt;auto-generated/&gt;</c> header. Hand-written code keeps full CS1591 enforcement.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GodotGeneratedXmlDocSuppressor : DiagnosticSuppressor
{
    /// <summary>Suppression descriptor for undocumented Godot.SourceGenerators GodotInternal members.</summary>
    public static readonly SuppressionDescriptor GodotInternalXmlDocRule = new(
        id: "ORIGOSG901",
        suppressedDiagnosticId: "CS1591",
        justification: "Godot.SourceGenerators emits GodotInternal trampolines without XML documentation comments.");

    /// <inheritdoc />
    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions =>
        [GodotInternalXmlDocRule];

    /// <inheritdoc />
    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            if (IsGodotGeneratedInternalMember(diagnostic))
            {
                context.ReportSuppression(Suppression.Create(GodotInternalXmlDocRule, diagnostic));
            }
        }
    }

    private static bool IsGodotGeneratedInternalMember(Diagnostic diagnostic)
    {
        var location = diagnostic.Location;
        var tree = location.SourceTree;
        if (tree is null || !IsGodotSourceGeneratorPath(tree.FilePath))
        {
            return false;
        }

        var root = tree.GetRoot();
        var token = root.FindToken(location.SourceSpan.Start);
        for (var node = token.Parent; node is not null; node = node.Parent)
        {
            if (node is ClassDeclarationSyntax classDecl
                && string.Equals(classDecl.Identifier.ValueText, "GodotInternal", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsGodotSourceGeneratorPath(string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return false;
        }

        return filePath.IndexOf("Godot.SourceGenerators", StringComparison.Ordinal) >= 0
            && filePath.EndsWith(".generated.cs", StringComparison.Ordinal);
    }
}
