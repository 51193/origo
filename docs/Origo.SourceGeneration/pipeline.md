# TypedData Compile-Time Optimization: Full Pipeline Analysis

> [↑ Back to Origo.SourceGeneration](README.md) ·
> [↔ Baseline Data](../benchmarks/baseline.md) ·
> [↔ TypedData Documentation](../Origo.Core.Contracts/Snd/Metadata/README.md)

## Overview

This document is a systematic analysis of the **why, how, and why it works** for the TypedData source generator. It walks through the complete reasoning chain from problem → solution → pipeline → performance data → boundary limitations, serving as a reference for future maintenance and extension development.

**Target audience**: Developers who need to further extend TypedData capabilities on the Origo framework, adapt to new runtimes, or understand performance trade-off details. Before reading this document, it is recommended to first read the [Origo.SourceGeneration README](README.md) for an overview of the dual-mode architecture and generated content.

---

## 1. Problem Origin: The Performance Trap of Generic Data Dictionaries

### 1.1 Business Requirements

Game entities carry various attributes: HP `int`, movement speed `float`, name `string`, coordinates `Vector3`, and so on. The framework needs a generic mechanism to accommodate these arbitrary-typed data. The direct approach is:

```csharp
Dictionary<string, object> _data;
_data["hp"] = 100;      // int boxed
_data["speed"] = 3.5f;  // float boxed
```

### 1.2 The Cost of Boxing

C# value types (`int`, `float`, `bool`, etc.) are not heap objects and cannot be directly stored in an `object` slot. When assigned to `object`, the CLR must perform **boxing**:

1. Allocate a new object on the managed heap (for an `int`, typically a 24-byte heap object containing syncblk + method table pointer + 4 bytes of data + padding)
2. Copy the value type's contents into the heap object
3. Store a reference to that object in the Dictionary's entries array

The reverse operation on reads is **unboxing**: runtime type check + heap-to-stack/register copy.

### 1.3 Impact on Game Engines

| Metric | Boxing Approach |
|------|------------|
| Per `int` write | 1 heap allocation (~24 bytes) + GC object tracking |
| 2 million `int` writes | ~107 MB heap allocation |
| Per GC trigger | Scan all live boxed objects, STW (Stop-The-World) |
| Thousands of reads/writes per frame | GC latency accumulation → frame rate jitter |

In a 60 FPS game, GC consuming 2-5ms out of a 16ms per-frame budget is enough to cause frame drops. Offline batch processing might not care, but for real-time frame loops, boxing on the hot path must be eliminated.

---

## 2. Prerequisites: Why Only C# Can Do This

The TypedData approach relies on three C# / .NET-specific mechanisms. From the perspective of Java or other runtimes, this approach would seem impossible. These prerequisites are explained first.

### 2.1 Generics Do Not Erase Types

C# generics fully preserve type parameter information in IL and runtime metadata after compilation. `List<int>` and `List<float>` are different types. The key expression `typeof(T)` is not compile-time syntactic sugar — it is a real `System.Type` instance at runtime:

```csharp
static byte LookupKind<T>()
{
    // This is legal in C# because T is not erased
    if (typeof(T) == typeof(int))  return 5;
    if (typeof(T) == typeof(float)) return 9;
    return 0;
}
```

**Java comparison**: Generics are erased to `Object` after compilation; the `T.class` expression simply does not exist in bytecode.

### 2.2 Value Type Generics Produce Separate Machine Code

When the CLR's JIT compiler encounters `TypedDataFactory<int>` and `TypedDataFactory<float>`, they generate **two completely independent native machine code** fragments, because `int` (4 bytes) and `float` (IEEE 754 single precision) have completely different register layouts and read/write instruction sequences.

This is equivalent to C++ template code expansion (`std::vector<int>` and `std::vector<float>` are two separate assembly outputs). Reference type generics (like `TypedDataFactory<string>`) share the same code because all references are 8-byte pointers.

### 2.3 JIT Constant Folding + Dead Code Elimination

When compiling `TypedDataFactory<int>`, the JIT encounters:

```csharp
if (typeof(T) == typeof(byte))   // typeof(int) == typeof(byte) → false
    ...
if (typeof(T) == typeof(int))    // typeof(int) == typeof(int)  → true
    ...
```

`typeof(T)` for a concrete `T = int` is a JIT-time constant. The JIT can determine at compile time that `typeof(int) == typeof(byte)` is always `false`, and directly eliminate that branch from the generated machine code. Only the `typeof(T) == typeof(int)` branch, where the condition is `true`, is retained.

**This is the source of the performance**: what appears in source code as a giant if-else chain becomes, after JIT, machine code containing only the single branch for the target type.

### 2.4 Roslyn Source Generator

The C# compiler allows inserting source generators — during compilation, the generator can read all metadata of the current assembly (types, attributes, method signatures, etc.), then dynamically produce new `.cs` source files appended to the compilation. Generated code is fully equivalent to hand-written code.

---

## 3. TypedData Struct Design

```csharp
public readonly partial struct TypedData : IEquatable<TypedData>
{
    internal readonly byte _kind;           // Type tag
    internal readonly InlineBits16 _inline; // Contiguous 16-byte raw storage for ≤ 16-byte unmanaged value types
    internal readonly object? _ref;         // Reference types or > 16-byte structs
}
```

Physical layout (32 bytes, power-of-two aligned so array elements never straddle a 64-byte cache line):

```
Offset  0  [_kind]   1 byte
Offset  1  [padding] 7 bytes (alignment to 8-byte InlineBits16 boundary)
Offset  8  [_inline] 16 bytes (InlineBits16: long Lo + long Hi)
Offset 24  [_ref]    8 bytes (managed reference pointer)
```

### 3.1 Field Responsibilities

| Field | What It Holds | How It Is Used |
|------|--------|--------|
| `_kind` | `0` = null, `1-254` = registered types, `255` = unregistered | All type discrimination and `switch` dispatch is based on it |
| `_inline` | `int`, `float`, `double`, `bool`, `long`, and ≤ 16-byte adapter unmanaged structs (`Vector2`, `Vector3`, `Vector4`, `Quaternion`, `Color`, `Rect2`, `Plane`, etc.) | Direct unaligned bit-copy via `InlineBits16.FromValue<T>` / `ToValue<T>` with zero boxing |
| `_ref` | `string`, > 16-byte value types (`Transform2D`, `Aabb`, `Basis`, `Transform3D`), and arbitrary unregistered types | Managed reference, no extra wrapping |

### 3.2 Why 32 Bytes

`_inline` (`InlineBits16`) and `_ref` (managed reference) cannot share memory — the GC must independently scan every managed reference pointer to determine object liveness. Expanding `_inline` from 8 bytes to 16 bytes keeps GC scanning completely separate while covering all 10 ≤ 16-byte Godot engine value types (`Vector2`, `Vector3`, `Vector4`, `Quaternion`, `Color`, `Rect2`, `Plane`, etc.) inline with zero heap allocation:

```
byte (1B) + padding (7B) + InlineBits16 (16B) + object? (8B) = 32B
```

Squeezing to 16 or 24 bytes would sacrifice 128-bit engine-struct inlining (re-introducing heap boxing on `Vector3`/`Color`) or 64-bit primitive inlining and is net negative.

---

## 4. Full Pipeline Breakdown

### 4.1 Registration Phase: Declaring Type Sets

The framework applies `[assembly: SndInlineTypes(...)]` at the assembly level; the complete Core and adapter registration lists are held in [Origo.SourceGeneration README](README.md#registration-mechanism).

Kind allocation rules and the complete `ORIGOSG001`–`ORIGOSG009` diagnostic table
live in [README.md](README.md#kind-value-segmentation) and
[README.md](README.md#type-validation-and-diagnostics); they are maintained
once there. The invariants this page relies on: each layer's starting Kind comes
from `SndInlineTypesAttribute.StartKind`, the home assembly owns the BCL primitive
range, adapter layers take their own ranges, and every registration is validated
at compile time.

These diagnostics are reported as Errors at compile time, causing build failure. Issues like Kind conflicts or out-of-range values **never reach runtime**.

#### Why Validate Kind at Compile Time

At runtime `TypedData.RegisterKind` already detects conflicts — registering a different type to an occupied kind throws `InvalidOperationException` (idempotent re-registration of the same type is allowed). But relying on runtime detection alone would let the corruption risk reach runtime. Compile-time enforcement (range, numeric uniqueness, and generated-identifier uniqueness) means Kind conflicts are caught at build time.

---

### 4.2 Linking Phase: Source Generator Produces Code

The Source Generator is invoked at compile time through the Roslyn `IIncrementalGenerator` pipeline. It scans the assembly for all `[assembly: SndInlineTypes]` attributes, then generates a `TypedData.g.cs` source file appended to the current compilation.

The generated content falls into two sets based on **whether the current compilation assembly is the home assembly for TypedData**:

#### Home Mode (Origo.Core.Contracts)

| Category | Output |
|---------|------|
| **KindMap** | `partial struct TypedData { KindMap { const byte Int32 = 5; ... } }` |
| **Inline accessors** | `AsInt32()` / `TryGetInt32(out v)`, etc., directly operating on `_inlineBits` |
| **Explicit conversions** | `explicit operator TypedData(int value)` |
| **Generic factory** | `TypedDataFactory<T>`: includes `Create` (T → TypedData) and `TryExtract` (TypedData → T) |
| **Type mapping** | `TypedDataTypeMap.GetKindForType(Type)` |
| **Object converter** | `TypedDataObjectConverter`: `ToObject` / `FromObject` |
| **Kind registration** | `[ModuleInitializer]` calls `TypedData.RegisterKind()` |

#### Adapter Mode (Origo.GodotAdapter, etc.)

| Category | Output |
|---------|------|
| **Extension methods** | `td.TryGetVector3(out Vector3 v)`, etc. (via `_ref` path) |
| **Kind registration** | `[ModuleInitializer]` calls `TypedData.RegisterKind()` |
| **Conversion fallbacks** | Registers `FromObject`/`ToObject` fallback delegates with `TypedDataLayeredRegistry` |
| **Type resolution** | Registers a `Type → kind` if-else chain with `TypedDataLayeredRegistry` |

#### Source Generator Code Location

The generator source lives under `Origo.SourceGeneration/` as five partial files: `TypedDataGenerator.cs` (pipeline and input extraction), `TypedDataGenerator.HomeGeneration.cs` (home-assembly generation), `TypedDataGenerator.AdapterGeneration.cs` (adapter generation), `TypedDataGenerator.FactoryGeneration.cs` (`TypedDataFactory<T>` branch generation), and `TypedDataGenerator.Diagnostics.cs` (diagnostic definitions). The core `GenerateTypedDataFactory` (`TypedDataGenerator.FactoryGeneration.cs`) iterates all registered types and generates `typeof(T) == typeof(...)`-style branches one by one.

---

### 4.3 Write Path: T → TypedData

Taking `entity.SetData("hp", 100)` as an example:

```
Caller → SndDataManager.SetData<int>("hp", 100)
       → TypedDataFactory<int>.Create(100)
```

**Pre-JIT** code of `TypedDataFactory<int>.Create`:

```csharp
public static TypedData Create(T value)
{
    if (typeof(T) == typeof(byte))
    {
        byte local = Unsafe.As<T, byte>(ref value);
        return new TypedData(1, local, null);
    }
    if (typeof(T) == typeof(sbyte))
    {
        sbyte local = Unsafe.As<T, sbyte>(ref value);
        return new TypedData(2, local, null);
    }
    // ... 9 similar branches ...
    if (typeof(T) == typeof(int))
    {
        int local = Unsafe.As<T, int>(ref value);       // JIT: typeof(T)==typeof(int) → true
        return new TypedData(5, local, null);            // _kind=5, _inlineBits=100, _ref=null
    }
    // ... uint, long, ulong, float, double, bool, char ...
    if (typeof(T) == typeof(string))
    {
        return new TypedData(13, 0, value);
    }
    // fallback: unregistered types
    var kind = TypedDataTypeMap.GetKindForType(typeof(T));
    if (kind != 0)
    {
        var result = TypedDataObjectConverter.FromObject(kind, value!);
        return new TypedData(kind, result.inlineBits, result.refValue);
    }
    return new TypedData(TypedData.UnregisteredKind, 0, value);
}
```

**Post-JIT** actual machine code executed (for `TypedDataFactory<int>`):

```
store _kind=5, store _inlineBits=100, store _ref=null
```

#### Why It Is Fast

| Dimension | Generated (TypedData struct) | Boxed (OldTypedData class) |
|------|------------------------|---------------------------|
| Heap allocation | 0 (value type embedded in dictionary entries array) | 1 gen-0 heap allocation per `int` write |
| Write | Two `stfld` (store _kind + _inlineBits) | `newobj` + `stfld` + GC accounting |
| GC pressure | 0 (no independent objects) | Each gen-0 GC must scan all boxes |
| Assignment to dictionary's `object` key | Bypassed — `TypedData` is a struct, directly embedded | Boxed reference stored in dictionary |

**Benchmark data** (2 million writes):

| Type | Generated (Mops/s) | Boxed (Mops/s) | Ratio | Allocation (Gen/Boxed) |
|------|--------------:|--------------:|:----:|----------------|
| Int32 | 908 | 69.6 | **13.0x** | 0 B / 106.81 MB |
| Int64 | 893 | 70.9 | **12.6x** | 0 B / 106.81 MB |
| Single | 866 | 71.4 | **12.1x** | 0 B / 106.81 MB |
| Double | 881 | 72.3 | **12.2x** | 0 B / 106.81 MB |
| Boolean | 891 | 71.3 | **12.5x** | 0 B / 106.81 MB |
| Char | 910 | 71.6 | **12.7x** | 0 B / 106.81 MB |
| String | 563 | 110 | **5.1x** | 0 B / 61.04 MB |

Value type writes achieve **12–13x throughput** with **zero byte allocation**. String writes are also 5.1x (reference types don't need boxing into another reference type object, but still require constructing the `OldTypedData` wrapper class).

---

### 4.4 Read Path: TypedData → T

#### TryGetXxx Path (Hot Path)

```csharp
// Caller:
if (entity.TryGetData<int>("hp", out var hp)) { ... }
// → SndDataManager.TryGetData<int>
// → _data.TryGetValue("hp", out TypedData td)
// → TypedDataFactory<int>.TryExtract(td, out hp)
```

**Pre-JIT** `TryExtract`:

```csharp
public static bool TryExtract(TypedData source, out T value)
{
    if (typeof(T) == typeof(byte) && source._kind == 1)
    {
        byte local = (byte)source._inlineBits;
        value = Unsafe.As<byte, T>(ref local);
        return true;
    }
    // ... 10 similar branches ...
    if (typeof(T) == typeof(int) && source._kind == 5)     // ← JIT only keeps this line
    {
        int local = (int)source._inlineBits;                 // Direct field read
        value = Unsafe.As<int, T>(ref local);                // no-op (T is already int)
        return true;
    }
    // ... float, double, bool, char, string ...
    if (typeof(T) == typeof(string) && source._kind == 13)
    {
        object? rawRef = source._ref;
        value = Unsafe.As<object?, T>(ref rawRef)!;   // bit reinterpretation (no castclass); null yields found=true + null
    }
    // fallback: registered but non-inline types → ToObject + cast
    if (source._kind != 0 && source._kind != TypedData.UnregisteredKind)
    {
        var obj = TypedDataObjectConverter.ToObject(source);
        if (obj is T t1) { value = t1; return true; }
    }
    // last resort: unregistered types
    if (source._ref is T t2) { value = t2; return true; }
    value = default!;
    return false;
}
```

**Post-JIT** (for `TypedDataFactory<int>`):

```csharp
if (source._kind == 5) { value = (int)source._inlineBits; return true; }
// fallback ...
```

Two instructions: byte comparison + register read.

#### Why Single Reads Are Nearly Tied (≤ 1.10x)

**Benchmark data** (10 million reads, 0 byte allocation on both sides):

| Type | Generated (Mops/s) | Boxed (Mops/s) | Ratio |
|------|--------------:|--------------:|:----:|
| Int32 | 550 | 581 | 1.06x (boxed slightly faster) |
| Int64 | 551 | 580 | 1.06x (boxed slightly faster) |
| Single | 551 | 568 | 1.03x (nearly tied) |
| Double | 560 | 584 | 1.04x (boxed slightly faster) |
| Boolean | 530 | 583 | 1.10x (boxed slightly faster) |
| Char | 545 | 584 | 1.07x (boxed slightly faster) |
| String (IsString) | 586 | 576 | 1.02x (generated slightly faster) |

Analysis: The boxed side's code path is also: take `object` reference → check type metadata (method table pointer) → unbox copy. The work on both sides is similar — both are type discrimination + field reads. The ~10% slower generated side is not due to instruction count, but to cache affinity differences caused by struct size (see Chapter 5).

#### Why Mixed Dispatch Pulls Ahead

```csharp
// Generated: each TryGetXxx checks _kind + reads field, zero boxing
td.TryGetInt32(out _);
td.TryGetSingle(out _);
td.TryGetBoolean(out _);
td.TryGetString(out _);
td.TryGetDouble(out _);

// Boxed baseline: reads a pre-boxed object reference and performs is T checks; construction boxes once, reads do not box
data is int;
data is float;
data is bool;
data is string;
data is double;
```

**Benchmark**: Mixed dispatch generated **1.54x** faster than boxed (~1250 vs ~812 Mops/s), 0 byte allocation on both sides. The boxed baseline stores pre-boxed `object` values and excludes pool construction from the timed loop; its remaining overhead is the shared `is T` dispatch (both sides do type discrimination plus field reads), not per-read re-boxing.

#### Special Handling of TryGetString

```csharp
// Generated: guarded by _kind == String, uses Unsafe.As<string> instead of (string)_ref
if (_kind == KindMap.String) { value = Unsafe.As<string>(_ref)!; return true; }
```

Why not use `(string)_ref` (castclass): `_kind == String` already proves `_ref` is a `string` instance, making castclass redundant. More critically, castclass may throw exceptions — this blocks the JIT's elimination and hoisting optimizations for TryGetString calls whose results are discarded. On the observer notification path, removing castclass brings the generated side to parity with boxed `is string` (~5390 vs ~5170 Mops/s).

---

### 4.5 Object Boundary Paths: ToObject / FromObject / Internal Boxed Access

`TypedDataObjectConverter.ToObject` serves cold paths where the type is unknown at compile time (serialization, console output, `ToString`, and internal type-erased conversions):

```csharp
public static object? ToObject(TypedData td)
{
    switch (td._kind)
    {
        case 0:  return null;
        case 1:  return td.AsByte();          // _inlineBits → byte → boxed as object
        case 5:  return td.AsInt32();         // _inlineBits → int → boxed as object
        case 13: return td._ref;              // Reference type returned directly
        // ... adapter cases provided by TypedDataLayeredRegistry ...
    }
    var obj = TypedDataLayeredRegistry.ResolveToObject(td);
    if (obj is not null) return obj;
    return td._ref;
}
```

Value types read through `ToObject` **inevitably incur boxing** — because the return type is `object`.

#### Performance Trade-offs of `TypedDataObjectConverter.ToObject` Iteration

`TypedDataObjectConverter.ToObject` is a framework-internal facility for handling type-erased scenarios. It accepts `TypedData` and returns `object?` — value types are necessarily boxed. TypedData deliberately exposes no public boxing value-access property, to avoid creating the backdoor prohibited by §1.4. This path is only accessible via `internal`. Here is its performance data:

**Benchmark** (2048-key heterogeneous dictionary `ToObject` iteration, 80% value types):

| Metric | Generated Side | Boxed Side |
|------|-------|-------|
| Throughput | ~404 Mops/s | ~2800 Mops/s |
| Ratio | **0.14x** (boxed 6.9x faster) | — |
| Allocation | 37.49 MB | 0 B |

This is the inherent cost of the type-erased path. **But it is not a real hot path**:

- Framework-internal hot/warm paths (data change signal handling, load validation, entity observation) uniformly use zero-boxing `TryGetXxx`
- `TypedDataObjectConverter.ToObject` is only used for framework-internal serialization and cold paths, not exposed to external callers
- **Even the worst case will not appear on a hot path** — this path is only open to internal serialization and debug code

---

### 4.6 Adapter Layer Extension Chain: From Compilation to Runtime

#### Why a Two-Layer Architecture Is Needed

Origo.Core.Contracts defines `TypedData`; Origo.GodotAdapter is a separate, independent DLL compiled **after** Contracts. A single centralized code generation cannot work — when Core is being generated, adapter layer metadata does not yet exist.

Solution: Let each layer compile and generate independently, assembling via `ModuleInitializer` at runtime.

#### Runtime Assembly Flow

```
Program start
  ├─ Origo.Core.Contracts.dll loaded
  │    └─ ModuleInitializer runs
  │         ├─ RegisterKind(1, typeof(byte))
  │         ├─ RegisterKind(5, typeof(int))
  │         └─ ... Core primitive types ...
  │
  └─ Origo.GodotAdapter.dll loaded (depends on Core, therefore always after)
       └─ ModuleInitializer runs
            ├─ RegisterKind(128, typeof(Vector2))
            ├─ RegisterKind(130, typeof(Vector3))
            └─ ... registered Godot types ...
            ├─ RegisterKindResolver(if-else chain for Godot types)
            ├─ RegisterFromObjectFallback(switch for Godot types)
            └─ RegisterToObjectFallback(switch for Godot types)
```

#### Adapter Layer Read/Write Resolution Flow

```csharp
// Read fast path: TypedDataFactory<Vector3>.TryExtract(td, out v3)
// 1. All Home typeof(T)==... branches are eliminated by the JIT for T = Vector3
// 2. Direct fast path checks source._ref is T (with null handling for reference types)
//    — no delegate-chain walk needed when the value is already boxed/stored in _ref
//
// Write fast path: TypedDataFactory<Vector3>.Create(v3)
// 1. Home branches are eliminated by the JIT for T = Vector3
// 2. Per-type volatile AdapterKindCache caches (KindResolverHandlers snapshot, resolved kind)
//    so repeat calls resolve kind=130 in O(1) without re-walking TypedDataLayeredRegistry
//    while still invalidating safely if another adapter layer registers later
```

#### TypedDataLayeredRegistry

```csharp
internal static class TypedDataLayeredRegistry
{
    // Multi-layer delegate chain, each layer registers one callback.
    private static Func<Type, byte>? _kindResolverChain;
    private static Func<byte, object, (long, object?)?>? _fromObjectChain;
    private static Func<TypedData, object?>? _toObjectChain;

    // Registration also caches the multicast invocation array; ResolveXxx reads
    // that cache and returns the first non-null/0 result without allocating.
}
```

The delegate assembly order is the `ModuleInitializer` execution order (Core before Adapter, matching DLL load dependency direction).

#### Adapter Inline Storage vs `_ref` Fallback

At runtime `TypedData.CanInline<T>()` is a JIT-constant check (`typeof(T).IsValueType && !RuntimeHelpers.IsReferenceOrContainsReferences<T>() && Unsafe.SizeOf<T>() <= 16`). Registered adapter unmanaged structs ≤ 16 bytes (`Vector2`, `Vector2I`, `Vector3`, `Vector3I`, `Vector4`, `Quaternion`, `Color`, `Rect2`, `Rect2I`, `Plane`) are stored inline in `_inline` with `_ref == null` and zero heap allocation; equality and hashing dispatch through zero-boxing `TypedDataLayeredRegistry` callbacks. Larger structs (`Transform2D`, `Aabb`, `Basis`, `Transform3D`) fall back to `_ref` while keeping their registered Kind byte for dispatch.

---

## 5. Cache Effects and Structural Limitations

### 5.1 Struct Size vs. Cache Line

CPU cache lines are 64 bytes. `TypedData` is 32 bytes, so one cache line holds exactly `2` elements cleanly aligned without straddling cache lines; whereas the value slot in a `Dictionary<string, object>` entries array is an 8-byte reference, with one cache line holding `8`.

This means that during dense array traversal, `TypedData` has a lower cache hit rate than an array of 8-byte object references. This is the **structural reason why single-read micro-benchmarks slightly favor boxed references** — cache density rather than instruction count.

### 5.2 Internal Field Offsets

```
offset 0:  _kind (1B)
offset 1:  padding (7B)
offset 8:  _inline (16B)
offset 24: _ref (8B)
```

Because `TypedData` is 32 bytes (power of two), individual elements never straddle two 64-byte cache lines, while `_ref` reads still traverse 4× the memory footprint of a plain `object[]`.

### 5.3 Why It Cannot Be Squeezed Smaller

`InlineBits16` and managed reference `object?` cannot share memory — the GC must independently scan each reference pointer to determine object liveness. Thus the minimum safe layout supporting 16-byte engine value types is `byte (1B) + padding (7B) + InlineBits16 (16B) + reference (8B) = 32B`.

---

## 6. Performance Panorama

Authoritative machine-checked benchmark numbers live in [benchmarks/baseline.md](../benchmarks/baseline.md) and `docs/benchmarks/baseline.json`. Key takeaways:

- **Home primitive writes**: ~11–12× faster than boxing with `0 B` heap allocation.
- **Godot `Vector3` writes & reads**: **3.39× faster** on writes and **5.75× faster** on reads than boxed fallback, with `40 B` measurement-frame overhead (eliminating multi-megabyte boxing).
- **Mixed dispatch & cast chains**: faster than boxed `is T` chains with `0 B` allocation.
- **Cold type-erased paths (`ToObject`)**: unavoidable boxing confined to internal serialization/console paths with no public consumer entry point.

---

## 7. How to Extend

### 7.1 Adding a New System Primitive Type (Register in Core Layer)

If the framework needs to support a new BCL ≤ 8-byte primitive value type (note: pointer-sized `nint`/`nuint` are intentionally rejected as unsafe native handles):

1. Append `typeof(...)` to the `[SndInlineTypes]` array in `Origo.Core.Contracts/AssemblyAttributes.cs`
2. Add the corresponding `SpecialType` match in `TypedDataGenerator.cs`'s `IsInlineCandidate`
3. If the type has special read/write logic (e.g., `float`'s `BitConverter`), add handling in the `InlineTypeExprs` helper in `TypedDataGenerator.cs` (`Pack` / `Unpack`) — the single source for all bit-pattern expressions, shared by the home accessor, conversion, and factory generation
4. Run `bash scripts/bash/test.sh` to pass full test suite + coverage gate
5. Update Changelog and performance data tables in this document

### 7.2 Adding Adapter Layer Types (Register in a New Adapter Assembly)

0. Precondition: the new adapter assembly must be in Origo.Core.Contracts's `InternalsVisibleTo` allowlist. Otherwise the generator reports `ORIGOSG007` and emits no source.
1. Add `[assembly: SndInlineTypes(startKind: <unoccupied range>, typeof(NewType), ...)]` to the new assembly
2. Choose Kind range: check the validation range in `TypedDataGenerator.cs`'s `KindValue` (1-254), ensure no overlap with other adapters
3. Source Generator will auto-detect this assembly is not Home → use Adapter mode → generate complete extension methods + ModuleInitializer registration chain
4. Adapter layer types go through `_ref` path (unless they are ≤8-byte system primitive types, but such types should not be registered by adapters — `ORIGOSG001` will block them)

### 7.3 Adding New Source Generator Diagnostic Rules

Append `static readonly DiagnosticDescriptor` in `TypedDataGenerator.Diagnostics.cs`, and append validation logic in `BuildGenerationPlan`/`ValidateAndFilter`; the separate diagnostic output reports the plan diagnostics against the current compilation. Note: for each added validation, a corresponding `ORIGOSG00X` test case must also be added (in the `Origo.SourceGeneration.Tests` project).

---

## 8. Related Documents

| Document | Content |
|------|------|
| [Origo.SourceGeneration README](README.md) | Dual-mode architecture, generated content catalog, registration mechanism, design decisions |
| [TypedData documentation](../Origo.Core.Contracts/Snd/Metadata/README.md) | TypedData struct, access patterns, recommended usage |
| [Performance baseline](../benchmarks/baseline.md) | All benchmark data, methodology, validity limitations |
| [Origo.Core.Tests / Benchmarks](../benchmarks/README.md) | Real-world simulation benchmark notes |

---

[↑ Back to Origo.SourceGeneration](README.md)
