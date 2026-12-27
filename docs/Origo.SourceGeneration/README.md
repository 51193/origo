# Origo.SourceGeneration

> [↑ Back to Origo Manual](../README.md) · [↔ Core: Snd/Metadata](../Origo.Core.Contracts/Snd/Metadata/README.md)

## Overview

**Origo.SourceGeneration** is a Roslyn incremental source generator (`IIncrementalGenerator`) that generates type-specialized inline storage and strongly-typed accessors for the `TypedData` partial struct. It supports **Home/Adapter dual-mode** generation, allowing the Core layer and downstream adapter layers to declare their own type sets independently while automatically coordinating the global Kind value space.

> For the complete performance reasoning, step-by-step analysis, and extension guide, see **[pipeline.md](pipeline.md)**.

## Files

| File | Responsibility |
|------|------|
| `TypedDataGenerator.cs` | Roslyn `IIncrementalGenerator`: dual-mode code generator (main entry + attribute parsing + generation input extraction) |
| `TypedDataGenerator.AdapterGeneration.cs` | partial — Adapter mode code generation (Godot engine type extension methods) |
| `TypedDataGenerator.HomeGeneration.cs` | partial — Home mode code generation (Core BCL type extension methods) |
| `TypedDataGenerator.FactoryGeneration.cs` | partial — `TypedDataFactory<T>` Create/TryExtract branch generation (type mapping `TypedDataTypeMap` and Kind allocation live in HomeGeneration.cs) |
| `TypedDataGenerator.Diagnostics.cs` | partial — Diagnostics definitions (ORIGOSG001-009) |
| `SndDataModelGenerator.cs` | Roslyn `IIncrementalGenerator`: validates `[SndDataModel]` records for deep immutability and extracts incremental generation models |
| `SndDataModelGenerator.Emit.cs` | partial — Emits collection value-equality overrides, deterministic `DataSourceConverter<T>` implementations, and the assembly-level `ISndDataModelRegistrar` |
| `SndDataModelGenerator.Diagnostics.cs` | partial — Diagnostics definitions (ORIGOSG010-015) |
| `AnalyzerReleases.Shipped.md` | Analyzer release tracking (rules shipped in 0.0.9: `ORIGOSG001`-`ORIGOSG007`; 0.1.0: `ORIGOSG008`; `ORIGOSG009`-`ORIGOSG015` are recorded in `AnalyzerReleases.Unshipped.md`) |
| `AnalyzerReleases.Unshipped.md` | Analyzer release tracking (rules not yet in a formal release; currently lists `ORIGOSG009`-`ORIGOSG015`) |
| `pipeline.md` | Full-pipeline performance analysis: complete reasoning and benchmark notes from boxing problems to compile-time optimization |

## Dual-Mode Architecture

The Source Generator detects at compile time whether the current assembly is the "home" assembly for TypedData (i.e., the assembly defining the `TypedData` struct), and automatically switches the generation strategy:

| Mode | Applicable Assembly | Generated Content |
|------|-----------|---------|
| **Home** | Origo.Core.Contracts | `partial struct TypedData`'s KindMap, AsXxx/TryGetXxx methods, explicit operators; `TypedDataTypeMap`, `TypedDataObjectConverter`, `TypedDataFactory<T>`; `[ModuleInitializer]` KindTypeMap registration |
| **Adapter** | Origo.GodotAdapter (currently the only supported adapter layer) | Extension methods (`AsXxx` / `TryGetXxx`); single ordered `[ModuleInitializer]` registering KindTypeMap/KindInlineMap, FromObject/ToObject/Equals/GetHashCode bridges, and KindResolver. The adapter assembly must be in Origo.Core.Contracts's `InternalsVisibleTo` whitelist; otherwise ORIGOSG007 is reported and no code is generated |

### Home Mode Generated Content

| Category | Generated Content | Notes |
|---------|---------|------|
| **KindMap** | `partial struct TypedData { internal static class KindMap { const byte Int32 = 5; ... } }` | One `const byte` discriminator per registered type, numbered from `StartKind` |
| **Kind registration** | `TypedDataHomeKindRegistration` + `[ModuleInitializer]` | Calls `TypedData.RegisterKind()` to populate the global `KindTypeMap[]`, independent of any static constructor, allowing multiple assemblies to each register their own types |
| **Strongly-typed construction** | `explicit operator TypedData(...)` | Explicit conversion operators for each system type, writing values inline into struct fields |
| **Strongly-typed reads** | `AsXxx()` (`internal`) / `TryGetXxx()` (`public`) | Accessor methods, direct field reads via Kind discriminator; `AsXxx` has no Kind guard (framework-internal, called only after a switch match), business reads use `TryGetXxx` |
| **Generic factory** | `TypedDataFactory<T>` | `Create(T)` / `TryExtract(TypedData, out T)`, if-else chain with JIT constant folding |
| **Serialization bridge** | `TypedDataObjectConverter` | `ToObject` / `FromObject`, switch dispatch + `TypedDataLayeredRegistry` fallback chain |
| **Type mapping** | `TypedDataTypeMap` | `GetKindForType(Type)`, if-else chain + `TypedDataLayeredRegistry.ResolveKind` fallback |

### Adapter Mode Generated Content

| Category | Generated Content | Notes |
|---------|---------|------|
| **Extension methods** | `TypedDataLayeredExtensions` static class (`internal`) | `this TypedData` extension methods: `TryGetVector3`, `AsVector3`, etc., unpacking ≤ 16-byte unmanaged structs directly from `_inline` via JIT-constant `InlineBits16.CanInline<T>()` and reading larger/reference types from `_ref`. Consistent with the home assembly's internal `AsXxx`, the whole class is `internal` — unguarded read paths are not exposed to business code, which reads via `ISndEntity.TryGetData<T>` or `TryGetXxx` |
| **Module initializer** | `TypedDataAdapterRegistration` + `[ModuleInitializer]` | Single initializer enforcing strict publication order: `RegisterKinds` → `RegisterConverters` → `RegisterTypeMap` |
| **Kind registration** | `TypedDataAdapterKindRegistration` | Calls `TypedData.RegisterKind(startKind + i, typeof(T), InlineBits16.CanInline<T>())` |
| **Conversion bridges** | `TypedDataAdapterConverterRegistration` | Registers `FromObject`, `ToObject`, `Equals`, and `GetHashCode` fallbacks on `TypedDataLayeredRegistry` |
| **Type resolution** | `TypedDataAdapterTypeMapRegistration` | Calls `TypedDataLayeredRegistry.RegisterKindResolver` last (release fence), providing a `Type → kind` if-else chain |

### Kind Value Segmentation

Kind values are `byte`s, with each layer's starting value controlled by `SndInlineTypesAttribute`'s `StartKind` parameter:

| Layer | StartKind | Kind Range | Type Count |
|----|-----------|----------|--------|
| Core | default | home kind range | BCL values: numeric primitives, `bool`, `char`, and `string` |
| GodotAdapter | 128 | adapter range | registered Godot engine value types |
| Reserved (future adapters) | 192 | reserved range | Requires adding the assembly to Origo.Core.Contracts's `InternalsVisibleTo` whitelist first |
| Fallback | — | `TypedData.UnregisteredKind` | Fallback for unregistered types |

### Type Inlining Strategy

`TypedData` stores a contiguous 16-byte unmanaged payload (`InlineBits16 _inline`, total struct size 32 bytes) alongside `_kind` and `_ref`. Eligibility for inline adapter value types is evaluated at JIT time via `InlineBits16.CanInline<T>()` (`typeof(T).IsValueType && !RuntimeHelpers.IsReferenceOrContainsReferences<T>() && Unsafe.SizeOf<T>() <= 16`), so the JIT folds the decision to a compile-time constant per closed generic type regardless of platform or Godot `real_t` precision.

| Type | Storage | Notes |
|------|---------|-------|
| System primitive value types declared in the home (Origo.Core.Contracts) assembly (`byte`/`sbyte`/`short`/`ushort`/`int`/`uint`/`long`/`ulong`/`float`/`double`/`bool`/`char`) | Inlined in `_inline.Lo` (first 8 bytes of `InlineBits16`) | Zero heap allocation, zero boxing; explicit operators generated in Home |
| Adapter-registered unmanaged value types ≤ 16 bytes (e.g. `Vector2`, `Vector2I`, `Vector3`, `Vector3I`, `Vector4`, `Quaternion`, `Color`, `Rect2`, `Rect2I`, `Plane`) | Inlined in `_inline` (`InlineBits16`) | Zero heap allocation, zero boxing on `Create`, `TryExtract`, `TryGetXxx`, `Equals`, and `GetHashCode` |
| Reference types (`string`) and adapter value types > 16 bytes or containing GC references (`Basis`, `Transform2D`, `Transform3D`, `Aabb`) | Stored in `_ref : object?` field | Kind-guarded dispatch without `is T` on registered paths |
| Unregistered types | `_ref : object?` fallback | Kind=`TypedData.UnregisteredKind`, restored through `TypedDataObjectConverter.FromObject` during deserialization |

> Discriminator `0` is fixed as the `Null` sentinel value (`default(TypedData)`). Inlining candidates are determined precisely by a `SpecialType` whitelist (the system primitive value types enumerated in the first row of the table above), not by type display name matching.

## Type Validation and Diagnostics

The generator validates the storage model for each registered type before generation; violations are reported as compile errors (fail-fast) rather than generating silently-returning-`0`/`default` accessors. Invalid types are excluded from generation, and the reported errors cause the build to fail.

Diagnostic messages carry the corresponding `SndInlineTypesAttribute` syntax location, marking the offending attribute line with a red squiggle in the IDE, with click-to-navigate support to the source location.

| Diagnostic ID | Severity | Trigger Condition |
|---------|---------|---------|
| `ORIGOSG001` | Error | A system primitive type is registered in a non-home (adapter layer) assembly's `SndInlineTypes` group. Inlined primitive types are exclusive to Origo.Core.Contracts; adapter layers may only register reference types or non-system value types (going through `_ref`). |
| `ORIGOSG002` | Error | An uninlinable and unsupported value type (such as `decimal` or a custom struct) is registered in the home assembly. The home assembly only permits registering supported system primitive types and reference types. `void` and ref-like/static types are reported as ORIGOSG009 instead. |
| `ORIGOSG003` | Error | A registered type's Kind value (`startKind` + position within group) falls outside the `byte` valid range `[1, 254]`. This includes cases where a Kind overflow wraps around to an already-occupied value, silently conflicting with another type. |
| `ORIGOSG004` | Error | Multiple `SndInlineTypes` groups have overlapping `startKind` ranges, causing the same Kind byte to be assigned to multiple different types. Each inlined type must map to a unique Kind. |
| `ORIGOSG005` | Error | Multiple registered types produce the same generated identifier (KindName): same-named types from different namespaces, generic instantiations whose names collapse to one identifier, and the same type registered more than once with different kind values (re-registering the same type with the same kind is idempotent and silently deduplicated, matching the runtime `RegisterKind` semantics). The reserved identifiers `Null`, the generated `KindMap` class name, and the Home inline kind names are rejected too — `KindMap` always emits the sentinel `Null = 0` (and value types would also collide with the handwritten `IsNull` property), so a type named `Null` or `KindMap` reports ORIGOSG005 and is dropped; an adapter-layer **custom type whose sanitized name equals a Home inline kind name** (e.g. the user's own `Int32`) would generate a public extension method that consumers bind to instead of the Home instance accessor (silent semantic divergence), also ORIGOSG005. Generated accessor identifiers derive from the type name; any identifier collision would emit uncompilable duplicate members or divergent semantics. |
| `ORIGOSG006` | Error | A registered type's sanitized KindName **is not a valid C# identifier**; pointer and array types are unnamed, so their sanitized kind name is the empty string. Such registrations report ORIGOSG006 and are dropped. The identifier check runs before the kind-name-collision check, so two unnamed/invalid registrations report ORIGOSG006 per type instead of one ORIGOSG005 with an empty kind name. |
| `ORIGOSG007` | Error | A non-home assembly declares `SndInlineTypes` adapter registrations but is not in Origo.Core.Contracts's `InternalsVisibleTo` allowlist. Adapter-mode generated code needs `TypedData._kind/_ref` and the internal registration APIs. The generator reports ORIGOSG007 at the attribute line and emits no source instead of a wall of CS0122/CS0117 errors. |
| `ORIGOSG008` | Error | The `SndInlineTypes` attribute contains a null element or a null `params` array. A null placeholder does not reserve a kind value, so every type after it would silently receive a lower kind than its declared position; the generator reports ORIGOSG008 and emits no source. |
| `ORIGOSG009` | Error | A registered type cannot appear in generated accessor signatures: `void`, a ref-like type (for example `Span<T>`), a static class, an unbound generic definition, a nullable value type such as `int?`, or a special runtime type such as `TypedReference`. The generator reports ORIGOSG009 and drops the registration instead of emitting uncompilable code. |
| `ORIGOSG010` | Error | A `[SndDataModel]` target type is not declared as a `sealed partial record` or `readonly partial record struct`. |
| `ORIGOSG011` | Error | A `[SndDataModel]` declares a null/whitespace `typeName` or collides with another `[SndDataModel]` `typeName` in the same assembly. |
| `ORIGOSG012` | Error | A `[SndDataModel]` type is generic or nested inside a non-partial or generic containing type. |
| `ORIGOSG013` | Error | A `[SndDataModel]` declares a mutable setter, an instance field, or a member whose type is not deeply immutable and serializable (supported types: BCL primitives, `string`, `Guid`, `DateTime`, `DateTimeOffset`, `TimeSpan`, enums, nested `[SndDataModel]` types, `Nullable<T>`, `ImmutableArray<T>`, and `ImmutableDictionary<string, T>`). |
| `ORIGOSG014` | Error | A `[SndDataModel]` has no unambiguous accessible constructor (or parameterless constructor + `init` properties) covering all persistent properties. |
| `ORIGOSG015` | Error | Two persistent properties on a `[SndDataModel]` map to the same camelCase serialized field name. |

## Registration Mechanism

```csharp
// Core layer (default StartKind=1)
[assembly: SndInlineTypes(
    typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
    typeof(int), typeof(uint), typeof(long), typeof(ulong),
    typeof(float), typeof(double), typeof(bool), typeof(char), typeof(string)
)]

// Adapter layer (specified StartKind)
[assembly: SndInlineTypes(startKind: 128,
    typeof(Vector2), typeof(Vector2I),
    typeof(Vector3), typeof(Vector3I), typeof(Vector4),
    typeof(Quaternion), typeof(Basis),
    typeof(Transform2D), typeof(Transform3D),
    typeof(Color), typeof(Rect2), typeof(Rect2I),
    typeof(Aabb), typeof(Plane)
)]
```

`SndInlineTypesAttribute` is defined in the `Origo.Core.Snd.Metadata` namespace. The `StartKind` parameter (default `1`) controls the Kind start offset.

## Multi-Layer Runtime Extensions

### TypedDataLayeredRegistry

Located in `Origo.Core.Snd.Metadata`, provides a chained callback registration mechanism that allows multiple adapter layers to concurrently contribute their own type mappings:

| Registration Method | Registered Delegate Shape | Called From |
|---------|--------------|------------|
| `RegisterKindResolver(Func<Type, byte>)` | `Type → kind`, returns 0 for not handled | `TypedDataTypeMap.GetKindForType` |
| `RegisterFromObjectFallback(Func<byte, object, (InlineBits16, object?)?>)` | `(kind, value) → (inlineBits, refValue)?`, returns null for not handled | `TypedDataObjectConverter.FromObject` |
| `RegisterToObjectFallback(Func<TypedData, object?>)` | `TypedData → object?`, returns null for not handled | `TypedDataObjectConverter.ToObject` |
| `RegisterEqualsFallback(Func<TypedData, TypedData, bool?>)` | `(a, b) → bool?`, returns null for not handled | `TypedData.Equals` (inline adapter kinds) |
| `RegisterGetHashCodeFallback(Func<TypedData, int?>)` | `TypedData → int?`, returns null for not handled | `TypedData.GetHashCode` (inline adapter kinds) |

### TypedData.RegisterKind

`TypedData` provides the `internal static void RegisterKind(byte kind, Type type, bool isInline = false)` method, allowing external assemblies (via `InternalsVisibleTo`) to write kind → Type and inline-eligibility mappings into `KindTypeMap[256]` and `KindInlineMap[256]`. Each layer's `[ModuleInitializer]` calls this method before registering its kind resolver. Validation rules: Kind `0` (Null sentinel) is ignored; Kind `255` (`UnregisteredKind` sentinel) is rejected with `ArgumentOutOfRangeException`; a null type throws `ArgumentNullException`; registering a different type to an already-occupied kind throws `InvalidOperationException` (idempotent re-registration of the same type is allowed).

## Design Decisions

### Why Home/Adapter dual mode instead of single centralized generation

Single centralized generation would require the SG to scan all downstream adapter assemblies when compiling Core, but Core compiles before adapter layers — at that point, adapter layer metadata does not yet exist. Dual mode allows each layer to compile and generate independently, assembling at runtime via `TypedDataLayeredRegistry` + `ModuleInitializer`.

### Why ModuleInitializer instead of static TypedData()

`static TypedData()` can only exist once; adapter layers cannot append `KindTypeMap` entries. `ModuleInitializer` allows multiple assemblies to each register their own Kind mappings, executing in assembly load order (Core before GodotAdapter).

### Why adapter inline eligibility uses JIT-constant `InlineBits16.CanInline<T>()`

External engine value types (such as Godot's `Vector3`, `Color`, `Transform3D`) can change size across engine builds (for example `real_t = float` vs `real_t = double`), so the Source Generator does not hardcode byte sizes at Roslyn compile time. Instead, `InlineBits16.CanInline<T>()` checks `typeof(T).IsValueType && !RuntimeHelpers.IsReferenceOrContainsReferences<T>() && Unsafe.SizeOf<T>() <= 16`, which RyuJIT folds to a compile-time constant per closed generic type. Qualifying structs (such as `Vector2`, `Vector3`, `Vector4`, `Quaternion`, `Color`, `Rect2`, `Plane` on standard `float` builds) store inline with zero heap allocation, while larger or reference-containing structs automatically use `_ref`.

### Why out-of-range registration is an error, not a silent degradation

The storage model has only two paths: inlining (home system primitives) and `_ref` (everything else). If out-of-range cases like "registering a system primitive in an adapter layer" or "registering an uninlinable value type in the home assembly" were silently accepted, the generator could only produce accessors returning `0`/`default`, causing data to be silently corrupted across round-trips. Following the framework's "explicit failure preferred" constraint, the generator reports `ORIGOSG001`/`ORIGOSG002` compile errors for such out-of-range registrations and excludes the offending type, exposing the problem at build time rather than at runtime.

### Why Kind space range and uniqueness are validated at compile time

Kind is a `byte`; at runtime `TypedData.RegisterKind` throws `InvalidOperationException` when a kind is registered to a different type than an existing mapping (idempotent re-registration of the same type is allowed), so types can never silently overwrite each other. Kinds are computed as `startKind` plus intra-group position; if `startKind` is too large or there are too many types, the Kind value overflows past 255 and wraps around to an already-occupied small value, conflicting with existing types. The generator therefore enforces three invariants at compile time: Kind must fall within `[1, 254]` (`ORIGOSG003`, evaluated on the true value, not relying on `byte` truncation), each Kind must be uniquely mapped (`ORIGOSG004`, detecting overlapping `startKind` ranges), and every generated identifier must be unique (`ORIGOSG005`, detecting same-named types across namespaces, collapsing generic instantiations, duplicate registrations of the same type with different kinds, and reserved identifiers `Null`, `KindMap`, and the Home inline kind names). Violating types are excluded and build errors are reported, so Kind conflicts are exposed at build time rather than corrupting saves at runtime.

---

[↑ Back to Origo Manual](../README.md)
