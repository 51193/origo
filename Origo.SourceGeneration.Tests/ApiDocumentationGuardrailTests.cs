using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Origo.SourceGeneration.Tests;

/// <summary>
///     CI-enforceable guard for the AGENTS.md comment rule: every
///     public/protected API
///     declaration in production source carries either a summary XML doc
///     comment or the standard C# <c>&lt;inheritdoc /&gt;</c> element.
/// </summary>
public class ApiDocumentationGuardrailTests
{
    private static readonly string[] _productionRoots =
    [
        "Origo.Core.Contracts",
        "Origo.Core.Kernel",
        "Origo.Core",
        "Origo.GodotAdapter",
        "Origo.ConsoleBridge",
        "Origo.Testing",
        "Origo.SourceGeneration",
        "Origo.TestSupport"
    ];

    [Fact]
    public async Task PublicApi_EveryDeclaration_HasSummaryOrInheritDoc()
    {
        var repoRoot = FindRepoRoot();
        var violations = new List<string>();
        var documentedTypes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var root in _productionRoots)
        {
            var sourceRoot = Path.Combine(repoRoot, root);
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
                if (relative.Contains("/obj/", StringComparison.Ordinal)
                    || relative.Contains("/bin/", StringComparison.Ordinal)
                    || relative.Contains("/.godot/", StringComparison.Ordinal))
                    continue;

                var text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
                var tree = CSharpSyntaxTree.ParseText(text, cancellationToken: TestContext.Current.CancellationToken);
                var rootNode = await tree.GetRootAsync(TestContext.Current.CancellationToken);
                foreach (var node in rootNode.DescendantNodes(descendIntoTrivia: false))
                {
                    if (node is BaseTypeDeclarationSyntax type
                        && IsDocumentedApiNode(type)
                        && HasSummaryOrInheritDoc(type))
                        documentedTypes.Add(GetTypeKey(type));
                }
            }
        }

        foreach (var root in _productionRoots)
        {
            var sourceRoot = Path.Combine(repoRoot, root);
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
                if (relative.Contains("/obj/", StringComparison.Ordinal)
                    || relative.Contains("/bin/", StringComparison.Ordinal)
                    || relative.Contains("/.godot/", StringComparison.Ordinal))
                    continue;

                var text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
                var tree = CSharpSyntaxTree.ParseText(text, cancellationToken: TestContext.Current.CancellationToken);
                var rootNode = await tree.GetRootAsync(TestContext.Current.CancellationToken);
                foreach (var node in rootNode.DescendantNodes(descendIntoTrivia: false))
                {
                    if (!IsDocumentedApiNode(node))
                        continue;

                    if (HasSummaryOrInheritDoc(node))
                    {
                        if (node is BaseTypeDeclarationSyntax type)
                            documentedTypes.Add(GetTypeKey(type));
                        continue;
                    }

                    if (node is BaseTypeDeclarationSyntax partialType
                        && partialType.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword))
                        && documentedTypes.Contains(GetTypeKey(partialType)))
                        continue;

                    var line = tree.GetText(TestContext.Current.CancellationToken).Lines.GetLinePosition(node.SpanStart).Line + 1;
                    violations.Add($"{relative}:{line}: {node.Kind()} {GetDeclarationName(node)}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            $"Public/protected API declarations without non-empty summary or <inheritdoc />:\n" +
            string.Join('\n', violations.OrderBy(v => v, StringComparer.Ordinal)));
    }

    [Fact]
    public void ProductionProjects_InternalsVisibleTo_MatchDocumentedAllowlist()
    {
        var repoRoot = FindRepoRoot();
        var expectedByProject = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Origo.Core.Contracts"] =
            [
                "Origo.Core.Kernel",
                "Origo.Core.Tests",
                "Origo.GodotAdapter",
                "Origo.GodotAdapter.Integration.Tests",
                "Origo.GodotAdapter.Tests",
                "Origo.SourceGeneration.Tests",
                "Origo.TestSupport"
            ],
            ["Origo.Core.Kernel"] =
            [
                "Origo.ConsoleBridge.Tests",
                "Origo.Core",
                "Origo.Core.Tests",
                "Origo.GodotAdapter",
                "Origo.GodotAdapter.Integration.Tests",
                "Origo.GodotAdapter.Tests",
                "Origo.TestSupport"
            ],
            ["Origo.Core"] = [],
            ["Origo.GodotAdapter"] =
            [
                "Origo.GodotAdapter.Integration.Tests",
                "Origo.GodotAdapter.Tests"
            ],
            ["Origo.ConsoleBridge"] = [],
            ["Origo.Testing"] = [],
            ["Origo.SourceGeneration"] = []
        };

        foreach (var (project, expected) in expectedByProject)
        {
            var csprojPath = Path.Combine(repoRoot, project, $"{project}.csproj");
            Assert.True(File.Exists(csprojPath), $"Expected production project file: {csprojPath}");

            var doc = XDocument.Load(csprojPath);
            var actual = doc.Descendants()
                .Where(e => e.Name.LocalName == "InternalsVisibleTo")
                .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
                .OrderBy(v => v, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(expected, actual);
        }
    }

    private static bool IsDocumentedApiNode(SyntaxNode node)
    {
        switch (node)
        {
            case BaseTypeDeclarationSyntax type:
                return IsPublicOrProtected(type.Modifiers)
                    && HasPublicOrProtectedContainingTypes(type);

            case MemberDeclarationSyntax member:
                {
                    var containingType = member.Parent as BaseTypeDeclarationSyntax
                        ?? member.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
                    if (containingType is null || !IsEffectivelyPublicApi(containingType))
                        return false;

                    // Interface members are implicitly public even without the
                    // modifier token.
                    return containingType is InterfaceDeclarationSyntax
                        || IsPublicOrProtected(member.Modifiers);
                }

            default:
                return false;
        }
    }

    private static bool HasPublicOrProtectedContainingTypes(BaseTypeDeclarationSyntax type)
    {
        var current = type;
        while (true)
        {
            if (!IsPublicOrProtected(current.Modifiers))
                return false;

            var parent = current.Parent as BaseTypeDeclarationSyntax
                ?? current.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
            if (parent is null)
                return true;

            current = parent;
        }
    }

    private static bool IsEffectivelyPublicApi(BaseTypeDeclarationSyntax type) =>
        HasPublicOrProtectedContainingTypes(type);

    private static bool IsPublicOrProtected(SyntaxTokenList modifiers) =>
        modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)
                           || m.IsKind(SyntaxKind.ProtectedKeyword));

    private static bool HasSummaryOrInheritDoc(SyntaxNode node)
    {
        var docComments = new List<DocumentationCommentTriviaSyntax>();
        foreach (var trivia in node.GetLeadingTrivia())
            CollectDocComments(trivia, docComments);

        if (node is MemberDeclarationSyntax member)
        {
            foreach (var attributeList in member.AttributeLists)
            {
                foreach (var trivia in attributeList.GetLeadingTrivia())
                    CollectDocComments(trivia, docComments);
            }
        }
        else if (node is BaseTypeDeclarationSyntax type)
        {
            foreach (var attributeList in type.AttributeLists)
            {
                foreach (var trivia in attributeList.GetLeadingTrivia())
                    CollectDocComments(trivia, docComments);
            }
        }

        return docComments.Any(HasValidSummaryOrInheritDoc);
    }

    private static bool HasValidSummaryOrInheritDoc(DocumentationCommentTriviaSyntax doc)
    {
        foreach (var node in doc.Content)
        {
            if (node is XmlEmptyElementSyntax empty
                && string.Equals(empty.Name.ToString(), "inheritdoc", StringComparison.Ordinal))
                return true;

            if (node is XmlElementSyntax element)
            {
                var name = element.StartTag.Name.ToString();
                if (string.Equals(name, "inheritdoc", StringComparison.Ordinal))
                    return true;
                if (string.Equals(name, "summary", StringComparison.Ordinal) && HasNonEmptySummary(element))
                    return true;
            }
        }

        return false;
    }

    private static bool HasNonEmptySummary(XmlElementSyntax summary)
    {
        foreach (var node in summary.DescendantNodes())
        {
            if (node is XmlEmptyElementSyntax)
                return true;

            if (node is XmlTextSyntax text)
            {
                foreach (var token in text.TextTokens)
                {
                    if (token.IsKind(SyntaxKind.XmlTextLiteralToken)
                        && !string.IsNullOrWhiteSpace(token.ValueText))
                        return true;
                }
            }
        }

        return false;
    }

    private static void CollectDocComments(
        SyntaxTrivia trivia,
        List<DocumentationCommentTriviaSyntax> results)
    {
        if (trivia.HasStructure && trivia.GetStructure() is DocumentationCommentTriviaSyntax doc)
            results.Add(doc);
    }

    private static string GetTypeKey(BaseTypeDeclarationSyntax type)
    {
        var containingTypes = type.Ancestors().OfType<BaseTypeDeclarationSyntax>()
            .Reverse()
            .Select(t => t.Identifier.ValueText);
        var ns = type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Select(n => n.Name.ToString())
            .LastOrDefault() ?? "";
        return $"{ns}.{string.Join("+", containingTypes)}.{type.Identifier.ValueText}";
    }

    private static string GetDeclarationName(SyntaxNode node)
    {
        return node switch
        {
            BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            EventDeclarationSyntax evt => evt.Identifier.ValueText,
            EventFieldDeclarationSyntax evtField => string.Join(", ", evtField.Declaration.Variables.Select(v => v.Identifier.ValueText)),
            FieldDeclarationSyntax field => string.Join(", ", field.Declaration.Variables.Select(v => v.Identifier.ValueText)),
            ConstructorDeclarationSyntax ctor => ctor.Identifier.ValueText,
            OperatorDeclarationSyntax op => op.OperatorToken.ValueText,
            ConversionOperatorDeclarationSyntax conversion => conversion.Type.ToString(),
            IndexerDeclarationSyntax indexer => "this[]",
            DelegateDeclarationSyntax del => del.Identifier.ValueText,
            _ => node.Kind().ToString()
        };
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))
                && Directory.Exists(Path.Combine(directory.FullName, "docs")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Cannot find the repository root.");
    }
}
