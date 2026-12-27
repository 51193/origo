using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Origo.SourceGeneration;

/// <summary>
///     Incremental source generator that validates <c>[SndDataModel]</c> records for deep
///     immutability, emits collection value-equality overrides where needed, generates
///     <c>DataSourceConverter&lt;T&gt;</c> implementations over <c>DataSourceNode</c>, and
///     emits an assembly-level <c>ISndDataModelRegistrar</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed partial class SndDataModelGenerator : IIncrementalGenerator
{
    private const string _attributeFullName = "Origo.Core.Snd.Metadata.SndDataModelAttribute";
    private const string _immutableArrayMetadataName = "System.Collections.Immutable.ImmutableArray`1";
    private const string _immutableDictionaryMetadataName = "System.Collections.Immutable.ImmutableDictionary`2";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var modelsProvider = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                _attributeFullName,
                predicate: static (node, _) => node is TypeDeclarationSyntax,
                transform: static (ctx, ct) => ExtractModel(ctx, ct))
            .Where(static m => m is not null)
            .Select(static (m, _) => m!);

        var collectedProvider = modelsProvider.Collect();

        var sourceProvider = collectedProvider.WithComparer(ModelBatchEqualityComparer.SemanticOnly);
        var diagnosticProvider = collectedProvider.WithComparer(ModelBatchEqualityComparer.WithLocations);

        context.RegisterSourceOutput(sourceProvider, EmitModels);
        context.RegisterSourceOutput(diagnosticProvider, EmitDiagnostics);
    }

    private static ModelCandidate? ExtractModel(GeneratorAttributeSyntaxContext ctx, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ctx.TargetSymbol is not INamedTypeSymbol typeSymbol)
            return null;

        var attr = ctx.Attributes.FirstOrDefault(a =>
            a.AttributeClass?.ToDisplayString() == _attributeFullName);
        if (attr is null)
            return null;

        var typeLocation = ModelLocationInfo.CreateFrom(ctx.TargetNode.GetLocation());
        var attrLocation = ModelLocationInfo.CreateFrom(
            attr.ApplicationSyntaxReference?.GetSyntax(ct).GetLocation() ?? ctx.TargetNode.GetLocation());

        var diagnostics = new List<PendingDiagnostic>();
        var fullName = typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var displayName = typeSymbol.ToDisplayString();

        var typeName = ExtractTypeName(attr);
        if (string.IsNullOrWhiteSpace(typeName))
        {
            diagnostics.Add(new PendingDiagnostic(
                "ORIGOSG011",
                attrLocation,
                [displayName, typeName ?? "<null>"]));
        }

        var isStruct = typeSymbol.TypeKind == TypeKind.Struct;
        var isAllPartial = IsAllDeclarationsPartial(typeSymbol, ct);
        var hasAllowedBaseType = isStruct || typeSymbol.BaseType?.SpecialType == SpecialType.System_Object;
        var isValidRecordDeclaration =
            typeSymbol.IsRecord
            && isAllPartial
            && !typeSymbol.IsAbstract
            && hasAllowedBaseType
            && (isStruct ? typeSymbol.IsReadOnly : typeSymbol.IsSealed);

        if (!isValidRecordDeclaration)
        {
            diagnostics.Add(new PendingDiagnostic(
                "ORIGOSG010",
                typeLocation,
                [displayName]));
        }

        var containingTypes = new List<ContainingTypeInfo>();
        var invalidShape = typeSymbol.IsGenericType
            || typeSymbol.IsFileLocal
            || !IsAccessibleWithinAssembly(typeSymbol.DeclaredAccessibility);
        var current = typeSymbol.ContainingType;
        while (current is not null)
        {
            if (current.IsGenericType
                || current.TypeKind == TypeKind.Interface
                || current.IsFileLocal
                || !IsAccessibleWithinAssembly(current.DeclaredAccessibility)
                || !IsAllDeclarationsPartial(current, ct))
                invalidShape = true;

            containingTypes.Add(new ContainingTypeInfo(
                current.Name,
                GetTypeKeyword(current)));
            current = current.ContainingType;
        }
        containingTypes.Reverse();

        if (invalidShape)
        {
            diagnostics.Add(new PendingDiagnostic(
                "ORIGOSG012",
                typeLocation,
                [displayName]));
        }

        // Check instance fields: reject any user-declared instance field (mutable or readonly),
        // because persistent data must be declared as properties so nothing is silently omitted from saves.
        foreach (var member in typeSymbol.GetMembers())
        {
            if (member is IFieldSymbol field && !field.IsStatic && !field.IsImplicitlyDeclared)
            {
                var fieldLoc = ModelLocationInfo.CreateFrom(field.Locations.FirstOrDefault()) ?? typeLocation;
                diagnostics.Add(new PendingDiagnostic(
                    "ORIGOSG013",
                    fieldLoc,
                    [field.Name, displayName, "user-declared instance fields are not allowed; declare persistent state as init-only or primary-constructor properties"]));
            }
        }

        // Collect persistent properties.
        var properties = new List<PropertyModel>();
        var seenFieldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var hasCollectionMember = false;
        var hasUserDeclaredEquals = HasUserDeclaredEquals(typeSymbol);
        var hasUserDeclaredGetHashCode = HasUserDeclaredGetHashCode(typeSymbol);

        foreach (var member in typeSymbol.GetMembers())
        {
            if (member is not IPropertySymbol prop || prop.IsStatic || prop.IsIndexer)
                continue;
            if (prop.IsImplicitlyDeclared || string.Equals(prop.Name, "EqualityContract", StringComparison.Ordinal))
                continue;

            // Ignore pure computed properties (get-only with no backing field).
            if (prop.SetMethod is null && !HasBackingField(typeSymbol, prop.Name))
                continue;

            var propLoc = ModelLocationInfo.CreateFrom(prop.Locations.FirstOrDefault()) ?? typeLocation;

            if (prop.SetMethod is not null && !prop.SetMethod.IsInitOnly)
            {
                diagnostics.Add(new PendingDiagnostic(
                    "ORIGOSG013",
                    propLoc,
                    [prop.Name, displayName, "property setter must be 'init' (mutable 'set' is forbidden)"]));
                continue;
            }

            if (prop.GetMethod is null || !IsAccessibleWithinAssembly(prop.GetMethod.DeclaredAccessibility))
            {
                diagnostics.Add(new PendingDiagnostic(
                    "ORIGOSG013",
                    propLoc,
                    [prop.Name, displayName, "persistent property must have an assembly-accessible getter"]));
                continue;
            }

            var typeShape = AnalyzeTypeShape(prop.Type, out var rejectionReason);
            if (typeShape is null)
            {
                diagnostics.Add(new PendingDiagnostic(
                    "ORIGOSG013",
                    propLoc,
                    [prop.Name, displayName, rejectionReason ?? $"unsupported type '{prop.Type.ToDisplayString()}'"]));
                continue;
            }

            if (typeShape.ContainsCollection)
                hasCollectionMember = true;

            var serializedName = ToCamelCase(prop.Name);
            if (seenFieldNames.TryGetValue(serializedName, out var existingProp))
            {
                diagnostics.Add(new PendingDiagnostic(
                    "ORIGOSG015",
                    propLoc,
                    [existingProp, prop.Name, displayName, serializedName]));
                continue;
            }
            seenFieldNames[serializedName] = prop.Name;

            properties.Add(new PropertyModel(
                prop.Name,
                serializedName,
                prop.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                typeShape,
                prop.SetMethod is { IsInitOnly: true }
                    && IsAccessibleWithinAssembly(prop.SetMethod.DeclaredAccessibility)));
        }

        // Determine construction strategy: matching primary/positional constructor or parameterless + init.
        var ctorParameterNames = ResolveConstructionPlan(typeSymbol, properties, displayName, typeLocation, diagnostics);

        var namespaceName = typeSymbol.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : typeSymbol.ContainingNamespace.ToDisplayString();

        var hintName = BuildSafeIdentifier(typeSymbol);
        var needsGeneratedEquality = hasCollectionMember && !hasUserDeclaredEquals && !hasUserDeclaredGetHashCode;

        return new ModelCandidate(
            fullName: fullName,
            displayName: displayName,
            simpleName: typeSymbol.Name,
            safeIdentifier: hintName,
            ns: namespaceName,
            typeName: typeName ?? string.Empty,
            isStruct: isStruct,
            containingTypes: [.. containingTypes],
            properties: [.. properties],
            ctorParameterProperties: [.. ctorParameterNames],
            needsGeneratedEquality: needsGeneratedEquality,
            typeLocation: typeLocation,
            attributeLocation: attrLocation,
            diagnostics: [.. diagnostics]);
    }

    private static List<string> ResolveConstructionPlan(
        INamedTypeSymbol typeSymbol,
        List<PropertyModel> properties,
        string displayName,
        ModelLocationInfo? typeLocation,
        List<PendingDiagnostic> diagnostics)
    {
        if (diagnostics.Count > 0)
            return [];

        var propsByIgnoreCase = new Dictionary<string, List<PropertyModel>>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in properties)
        {
            if (!propsByIgnoreCase.TryGetValue(prop.Name, out var bucket))
            {
                bucket = [];
                propsByIgnoreCase[prop.Name] = bucket;
            }
            bucket.Add(prop);
        }

        // Prefer a constructor whose parameters match persistent properties (typical positional record).
        IMethodSymbol? bestCtor = null;
        var bestCtorMatches = new List<string>();
        var ambiguous = false;

        foreach (var ctor in typeSymbol.InstanceConstructors)
        {
            if (!IsAccessibleWithinAssembly(ctor.DeclaredAccessibility))
                continue;
            // Skip record copy constructor: Foo(Foo original)
            if (ctor.Parameters.Length == 1
                && SymbolEqualityComparer.Default.Equals(ctor.Parameters[0].Type, typeSymbol))
                continue;

            var matched = new List<string>();
            var allParamsMatch = true;
            foreach (var param in ctor.Parameters)
            {
                if (!propsByIgnoreCase.TryGetValue(param.Name, out var candidates))
                {
                    allParamsMatch = false;
                    break;
                }

                var paramFullType = param.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                var exactMatch = candidates.FirstOrDefault(p =>
                    string.Equals(p.Name, param.Name, StringComparison.Ordinal)
                    && string.Equals(p.FullTypeName, paramFullType, StringComparison.Ordinal));
                var prop = exactMatch ?? (candidates.Count == 1
                    && string.Equals(candidates[0].FullTypeName, paramFullType, StringComparison.Ordinal)
                    ? candidates[0]
                    : null);
                if (prop is null)
                {
                    allParamsMatch = false;
                    break;
                }
                matched.Add(prop.Name);
            }

            if (!allParamsMatch)
                continue;

            var matchedSet = new HashSet<string>(matched, StringComparer.Ordinal);
            var uncoveredWithoutInit = properties.Any(p => !matchedSet.Contains(p.Name) && !p.HasInitSetter);
            if (uncoveredWithoutInit)
                continue;

            if (bestCtor is null || ctor.Parameters.Length > bestCtor.Parameters.Length)
            {
                bestCtor = ctor;
                bestCtorMatches = matched;
                ambiguous = false;
            }
            else if (ctor.Parameters.Length == bestCtor.Parameters.Length)
            {
                ambiguous = true;
            }
        }

        if (bestCtor is null)
        {
            diagnostics.Add(new PendingDiagnostic(
                "ORIGOSG014",
                typeLocation,
                [displayName, "no accessible constructor matches the persistent properties"]));
            return [];
        }

        if (ambiguous)
        {
            diagnostics.Add(new PendingDiagnostic(
                "ORIGOSG014",
                typeLocation,
                [displayName, "multiple accessible constructors match the persistent properties ambiguously"]));
            return [];
        }

        return bestCtorMatches;
    }

    private static TypeShape? AnalyzeTypeShape(ITypeSymbol type, out string? rejectionReason)
    {
        rejectionReason = null;

        // Nullable<T>
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullableNamed)
        {
            var inner = AnalyzeTypeShape(nullableNamed.TypeArguments[0], out rejectionReason);
            if (inner is null)
                return null;
            if (inner.Kind == TypeShapeKind.ImmutableArray)
            {
                rejectionReason = "Nullable<ImmutableArray<T>> is not supported; use ImmutableArray<T> directly";
                return null;
            }
            return inner.WithNullableValueType(true);
        }

        var isNullableRef = type.IsReferenceType && type.NullableAnnotation == NullableAnnotation.Annotated;
        var nonNullType = isNullableRef ? type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : type;
        var nonNullFullName = nonNullType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        switch (nonNullType.SpecialType)
        {
            case SpecialType.System_Boolean:
            case SpecialType.System_Byte:
            case SpecialType.System_SByte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
            case SpecialType.System_Decimal:
            case SpecialType.System_Char:
            case SpecialType.System_String:
                return new TypeShape(
                    TypeShapeKind.Primitive,
                    nonNullFullName,
                    nonNullType.SpecialType,
                    isNullableValueType: false,
                    isNullableReference: isNullableRef,
                    elementShape: null);
        }

        if (nonNullType is INamedTypeSymbol named)
        {
            var metadataName = GetFullMetadataName(named);
            if (metadataName is "System.Guid" or "System.DateTime" or "System.DateTimeOffset" or "System.TimeSpan")
            {
                return new TypeShape(
                    TypeShapeKind.WellKnownScalar,
                    nonNullFullName,
                    SpecialType.None,
                    isNullableValueType: false,
                    isNullableReference: false,
                    elementShape: null);
            }

            if (named.TypeKind == TypeKind.Enum)
            {
                if (named.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"))
                {
                    rejectionReason = $"[Flags] enum '{named.ToDisplayString()}' is not supported; use non-flags enums or ImmutableArray<TEnum>";
                    return null;
                }
                return new TypeShape(
                    TypeShapeKind.Enum,
                    nonNullFullName,
                    SpecialType.None,
                    isNullableValueType: false,
                    isNullableReference: false,
                    elementShape: null);
            }

            if (named.OriginalDefinition is not null)
            {
                var origMeta = GetFullMetadataName(named.OriginalDefinition);
                if (origMeta == _immutableArrayMetadataName && named.TypeArguments.Length == 1)
                {
                    var elem = AnalyzeTypeShape(named.TypeArguments[0], out rejectionReason);
                    if (elem is null)
                        return null;
                    return new TypeShape(
                        TypeShapeKind.ImmutableArray,
                        nonNullFullName,
                        SpecialType.None,
                        isNullableValueType: false,
                        isNullableReference: false,
                        elementShape: elem);
                }

                if (origMeta == _immutableDictionaryMetadataName && named.TypeArguments.Length == 2)
                {
                    if (named.TypeArguments[0].SpecialType != SpecialType.System_String)
                    {
                        rejectionReason = "ImmutableDictionary keys must be of type 'string'";
                        return null;
                    }
                    var valShape = AnalyzeTypeShape(named.TypeArguments[1], out rejectionReason);
                    if (valShape is null)
                        return null;
                    return new TypeShape(
                        TypeShapeKind.ImmutableDictionary,
                        nonNullFullName,
                        SpecialType.None,
                        isNullableValueType: false,
                        isNullableReference: isNullableRef,
                        elementShape: valShape);
                }
            }

            if (HasSndDataModelAttribute(named))
            {
                return new TypeShape(
                    TypeShapeKind.NestedModel,
                    nonNullFullName,
                    SpecialType.None,
                    isNullableValueType: false,
                    isNullableReference: isNullableRef,
                    elementShape: null);
            }
        }

        rejectionReason = $"type '{type.ToDisplayString()}' is not a supported deeply immutable SndDataModel type";
        return null;
    }

    private static bool HasSndDataModelAttribute(INamedTypeSymbol symbol) =>
        symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == _attributeFullName);

    private static string? ExtractTypeName(AttributeData attr)
    {
        if (attr.ConstructorArguments.Length > 0
            && attr.ConstructorArguments[0].Value is string s)
            return s;
        return null;
    }

    private static bool IsAllDeclarationsPartial(INamedTypeSymbol symbol, CancellationToken ct)
    {
        if (symbol.DeclaringSyntaxReferences.Length == 0)
            return false;

        foreach (var syntaxRef in symbol.DeclaringSyntaxReferences)
        {
            if (syntaxRef.GetSyntax(ct) is not TypeDeclarationSyntax decl)
                return false;
            if (!decl.Modifiers.Any(SyntaxKind.PartialKeyword))
                return false;
        }

        return true;
    }

    private static bool HasBackingField(INamedTypeSymbol typeSymbol, string propertyName)
    {
        var expected = $"<{propertyName}>k__BackingField";
        foreach (var member in typeSymbol.GetMembers())
        {
            if (member is IFieldSymbol field && string.Equals(field.Name, expected, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool IsAccessibleWithinAssembly(Accessibility accessibility) =>
        accessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal;

    private static bool HasUserDeclaredGetHashCode(INamedTypeSymbol typeSymbol)
    {
        foreach (var member in typeSymbol.GetMembers("GetHashCode"))
        {
            if (member is IMethodSymbol method
                && !method.IsImplicitlyDeclared
                && method.Parameters.Length == 0)
                return true;
        }
        return false;
    }

    private static bool HasUserDeclaredEquals(INamedTypeSymbol typeSymbol)
    {
        foreach (var member in typeSymbol.GetMembers("Equals"))
        {
            if (member is IMethodSymbol method
                && !method.IsImplicitlyDeclared
                && method.Parameters.Length == 1
                && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, typeSymbol))
                return true;
        }
        return false;
    }

    private static string GetTypeKeyword(INamedTypeSymbol symbol) =>
        symbol.TypeKind switch
        {
            TypeKind.Struct => symbol.IsRecord ? "record struct" : "struct",
            _ => symbol.IsRecord ? "record" : "class"
        };

    private static string GetFullMetadataName(INamedTypeSymbol symbol)
    {
        var ns = symbol.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : symbol.ContainingNamespace.ToDisplayString() + ".";
        return ns + symbol.MetadataName;
    }

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name) || char.IsLower(name[0]))
            return name;
        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static string BuildSafeIdentifier(INamedTypeSymbol symbol)
    {
        var raw = symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
        var chars = new char[raw.Length];
        for (var i = 0; i < raw.Length; i++)
            chars[i] = char.IsLetterOrDigit(raw[i]) ? raw[i] : '_';
        return new string(chars);
    }

    // ── Incremental value-equatable models ──

    private enum TypeShapeKind
    {
        Primitive,
        WellKnownScalar,
        Enum,
        NestedModel,
        ImmutableArray,
        ImmutableDictionary
    }

    private sealed class TypeShape(
        TypeShapeKind kind,
        string nonNullFullTypeName,
        SpecialType specialType,
        bool isNullableValueType,
        bool isNullableReference,
        TypeShape? elementShape) : IEquatable<TypeShape>
    {
        public TypeShapeKind Kind { get; } = kind;
        public string NonNullFullTypeName { get; } = nonNullFullTypeName;
        public SpecialType SpecialType { get; } = specialType;
        public bool IsNullableValueType { get; } = isNullableValueType;
        public bool IsNullableReference { get; } = isNullableReference;
        public TypeShape? ElementShape { get; } = elementShape;

        public bool ContainsCollection =>
            Kind is TypeShapeKind.ImmutableArray or TypeShapeKind.ImmutableDictionary
            || (ElementShape?.ContainsCollection ?? false);

        public TypeShape WithNullableValueType(bool isNullable) =>
            new(Kind, NonNullFullTypeName, SpecialType, isNullable, false, ElementShape);

        public TypeShape AsNonNullable() =>
            new(Kind, NonNullFullTypeName, SpecialType, false, false, ElementShape);

        public bool Equals(TypeShape? other) =>
            other is not null
            && Kind == other.Kind
            && string.Equals(NonNullFullTypeName, other.NonNullFullTypeName, StringComparison.Ordinal)
            && SpecialType == other.SpecialType
            && IsNullableValueType == other.IsNullableValueType
            && IsNullableReference == other.IsNullableReference
            && Equals(ElementShape, other.ElementShape);

        public override bool Equals(object? obj) => obj is TypeShape other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var h = (int)Kind;
                h = (h * 31) + StringComparer.Ordinal.GetHashCode(NonNullFullTypeName);
                h = (h * 31) + (int)SpecialType;
                h = (h * 31) + (IsNullableValueType ? 1 : 0);
                h = (h * 31) + (IsNullableReference ? 1 : 0);
                h = (h * 31) + (ElementShape?.GetHashCode() ?? 0);
                return h;
            }
        }
    }

    private sealed class PropertyModel(
        string name,
        string serializedName,
        string fullTypeName,
        TypeShape shape,
        bool hasInitSetter) : IEquatable<PropertyModel>
    {
        public string Name { get; } = name;
        public string SerializedName { get; } = serializedName;
        public string FullTypeName { get; } = fullTypeName;
        public TypeShape Shape { get; } = shape;
        public bool HasInitSetter { get; } = hasInitSetter;

        public bool Equals(PropertyModel? other) =>
            other is not null
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(SerializedName, other.SerializedName, StringComparison.Ordinal)
            && string.Equals(FullTypeName, other.FullTypeName, StringComparison.Ordinal)
            && Shape.Equals(other.Shape)
            && HasInitSetter == other.HasInitSetter;

        public override bool Equals(object? obj) => obj is PropertyModel other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var h = StringComparer.Ordinal.GetHashCode(Name);
                h = (h * 31) + StringComparer.Ordinal.GetHashCode(SerializedName);
                h = (h * 31) + Shape.GetHashCode();
                return h;
            }
        }
    }

    private sealed class ContainingTypeInfo(string name, string keyword) : IEquatable<ContainingTypeInfo>
    {
        public string Name { get; } = name;
        public string Keyword { get; } = keyword;

        public bool Equals(ContainingTypeInfo? other) =>
            other is not null
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Keyword, other.Keyword, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ContainingTypeInfo other && Equals(other);

        public override int GetHashCode() =>
            (StringComparer.Ordinal.GetHashCode(Name) * 31) + StringComparer.Ordinal.GetHashCode(Keyword);
    }

    private sealed class ModelLocationInfo(string filePath, TextSpan textSpan, LinePositionSpan lineSpan)
        : IEquatable<ModelLocationInfo>
    {
        public string FilePath { get; } = filePath;
        public TextSpan TextSpan { get; } = textSpan;
        public LinePositionSpan LineSpan { get; } = lineSpan;

        public static ModelLocationInfo? CreateFrom(Location? location)
        {
            if (location is null || !location.IsInSource || location.SourceTree is null)
                return null;
            var lineSpan = location.GetLineSpan();
            return new ModelLocationInfo(location.SourceTree.FilePath, location.SourceSpan, lineSpan.Span);
        }

        public Location ToLocation() => Location.Create(FilePath, TextSpan, LineSpan);

        public bool Equals(ModelLocationInfo? other) =>
            other is not null
            && string.Equals(FilePath, other.FilePath, StringComparison.Ordinal)
            && TextSpan.Equals(other.TextSpan)
            && LineSpan.Equals(other.LineSpan);

        public override bool Equals(object? obj) => obj is ModelLocationInfo other && Equals(other);

        public override int GetHashCode() =>
            (StringComparer.Ordinal.GetHashCode(FilePath) * 31) + TextSpan.GetHashCode();
    }

    private sealed class PendingDiagnostic(
        string id,
        ModelLocationInfo? location,
        ImmutableArray<string> args)
    {
        public string Id { get; } = id;
        public ModelLocationInfo? Location { get; } = location;
        public ImmutableArray<string> Args { get; } = args;

        public bool SemanticEquals(PendingDiagnostic other) =>
            string.Equals(Id, other.Id, StringComparison.Ordinal)
            && Args.SequenceEqual(other.Args, StringComparer.Ordinal);

        public bool FullEquals(PendingDiagnostic other) =>
            SemanticEquals(other) && Equals(Location, other.Location);
    }

    private sealed class ModelCandidate(
        string fullName,
        string displayName,
        string simpleName,
        string safeIdentifier,
        string ns,
        string typeName,
        bool isStruct,
        ImmutableArray<ContainingTypeInfo> containingTypes,
        ImmutableArray<PropertyModel> properties,
        ImmutableArray<string> ctorParameterProperties,
        bool needsGeneratedEquality,
        ModelLocationInfo? typeLocation,
        ModelLocationInfo? attributeLocation,
        ImmutableArray<PendingDiagnostic> diagnostics)
    {
        public string FullName { get; } = fullName;
        public string DisplayName { get; } = displayName;
        public string SimpleName { get; } = simpleName;
        public string SafeIdentifier { get; } = safeIdentifier;
        public string Namespace { get; } = ns;
        public string TypeName { get; } = typeName;
        public bool IsStruct { get; } = isStruct;
        public ImmutableArray<ContainingTypeInfo> ContainingTypes { get; } = containingTypes;
        public ImmutableArray<PropertyModel> Properties { get; } = properties;
        public ImmutableArray<string> CtorParameterProperties { get; } = ctorParameterProperties;
        public bool NeedsGeneratedEquality { get; } = needsGeneratedEquality;
        public ModelLocationInfo? TypeLocation { get; } = typeLocation;
        public ModelLocationInfo? AttributeLocation { get; } = attributeLocation;
        public ImmutableArray<PendingDiagnostic> Diagnostics { get; } = diagnostics;

        public bool IsValid => Diagnostics.Length == 0;
    }

    private sealed class ModelBatchEqualityComparer : IEqualityComparer<ImmutableArray<ModelCandidate>>
    {
        public static readonly ModelBatchEqualityComparer SemanticOnly = new(includeLocations: false);
        public static readonly ModelBatchEqualityComparer WithLocations = new(includeLocations: true);

        private readonly bool _includeLocations;

        private ModelBatchEqualityComparer(bool includeLocations) => _includeLocations = includeLocations;

        public bool Equals(ImmutableArray<ModelCandidate> x, ImmutableArray<ModelCandidate> y)
        {
            if (x.Length != y.Length) return false;
            for (var i = 0; i < x.Length; i++)
            {
                var a = x[i];
                var b = y[i];
                if (!string.Equals(a.FullName, b.FullName, StringComparison.Ordinal)
                    || !string.Equals(a.TypeName, b.TypeName, StringComparison.Ordinal)
                    || a.IsStruct != b.IsStruct
                    || a.NeedsGeneratedEquality != b.NeedsGeneratedEquality
                    || !a.ContainingTypes.SequenceEqual(b.ContainingTypes)
                    || !a.Properties.SequenceEqual(b.Properties)
                    || !a.CtorParameterProperties.SequenceEqual(b.CtorParameterProperties, StringComparer.Ordinal))
                    return false;

                if (a.Diagnostics.Length != b.Diagnostics.Length)
                    return false;
                for (var d = 0; d < a.Diagnostics.Length; d++)
                {
                    var eq = _includeLocations
                        ? a.Diagnostics[d].FullEquals(b.Diagnostics[d])
                        : a.Diagnostics[d].SemanticEquals(b.Diagnostics[d]);
                    if (!eq) return false;
                }

                if (_includeLocations
                    && (!Equals(a.TypeLocation, b.TypeLocation) || !Equals(a.AttributeLocation, b.AttributeLocation)))
                    return false;
            }

            return true;
        }

        public int GetHashCode(ImmutableArray<ModelCandidate> obj)
        {
            unchecked
            {
                var hash = 17;
                foreach (var item in obj)
                {
                    hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(item.FullName);
                    hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(item.TypeName);
                    hash = (hash * 31) + item.Properties.Length;
                    hash = (hash * 31) + item.Diagnostics.Length;
                }
                return hash;
            }
        }
    }
}
