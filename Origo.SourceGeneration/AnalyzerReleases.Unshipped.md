; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
ORIGOSG009 | Origo.SourceGeneration | Error | TypedDataGenerator: void, ref-like, static, unbound-generic, nullable-value, or special runtime types cannot appear in generated accessor signatures
ORIGOSG010 | Origo.SourceGeneration | Error | SndDataModelGenerator: target type must be a sealed partial record class or readonly partial record struct
ORIGOSG011 | Origo.SourceGeneration | Error | SndDataModelGenerator: SndDataModel typeName must be non-empty and unique within the assembly
ORIGOSG012 | Origo.SourceGeneration | Error | SndDataModelGenerator: generic SndDataModel types and models nested in non-partial or generic containing types are not supported
ORIGOSG013 | Origo.SourceGeneration | Error | SndDataModelGenerator: SndDataModel members must be deeply immutable and use supported serializable types
ORIGOSG014 | Origo.SourceGeneration | Error | SndDataModelGenerator: SndDataModel must have an accessible constructor or init-only properties covering all persistent members
ORIGOSG015 | Origo.SourceGeneration | Error | SndDataModelGenerator: SndDataModel properties must map to unique serialized field names
