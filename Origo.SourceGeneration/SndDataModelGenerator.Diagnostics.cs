using Microsoft.CodeAnalysis;

namespace Origo.SourceGeneration;

public sealed partial class SndDataModelGenerator
{
    private static readonly DiagnosticDescriptor _invalidModelDeclaration = new(
        id: "ORIGOSG010",
        title: "Invalid SndDataModel type declaration",
        messageFormat:
        "Type '{0}' marked with [SndDataModel] must be declared as a 'sealed partial record' "
        + "or 'readonly partial record struct'",
        category: "Origo.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _invalidOrDuplicateTypeName = new(
        id: "ORIGOSG011",
        title: "Invalid or duplicate SndDataModel type name",
        messageFormat:
        "SndDataModel '{0}' has an invalid or duplicate type name '{1}'. "
        + "Every [SndDataModel] in an assembly must declare a non-empty, unique serialized type name.",
        category: "Origo.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _unsupportedModelShape = new(
        id: "ORIGOSG012",
        title: "Unsupported SndDataModel generic or nesting shape",
        messageFormat:
        "SndDataModel '{0}' cannot be generic and cannot be nested inside a non-partial or generic containing type",
        category: "Origo.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _nonImmutableOrUnsupportedMember = new(
        id: "ORIGOSG013",
        title: "SndDataModel member is mutable or uses an unsupported type",
        messageFormat:
        "Member '{0}' on SndDataModel '{1}' is not allowed: {2}. "
        + "SndDataModel types must be deeply immutable and use only supported primitives, enums, "
        + "other [SndDataModel] types, ImmutableArray<T>, or ImmutableDictionary<string, T>.",
        category: "Origo.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _unsupportedConstruction = new(
        id: "ORIGOSG014",
        title: "SndDataModel cannot be constructed during deserialization",
        messageFormat:
        "SndDataModel '{0}' cannot be deserialized: {1}. "
        + "Declare a positional primary constructor or an accessible parameterless constructor with init-only properties.",
        category: "Origo.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor _duplicateSerializedFieldName = new(
        id: "ORIGOSG015",
        title: "Duplicate serialized field name in SndDataModel",
        messageFormat:
        "Properties '{0}' and '{1}' on SndDataModel '{2}' map to the same serialized field name '{3}'",
        category: "Origo.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
