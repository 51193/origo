# Metadata

> [↑ Back to Snd](../README.md)

## Overview

The data model for SND entity metadata. These models are pure data containers with no business logic, serving solely as the standard contract for passing entity information between subsystems of the Core layer. Used for serialization/deserialization, network transmission, and save storage.

## Model Details

### TypedData

```csharp
public readonly partial struct TypedData : IEquatable<TypedData>
{
    internal readonly byte _kind;          // Type discriminant value (0 = Null)
    internal readonly InlineBits16 _inline; // Contiguous 16-byte inline payload (≤ 16-byte unmanaged value types)
    internal readonly object? _ref;        // Reference type or > 16-byte value type fallback

    public Type DataType { get; }
    public bool IsNull { get; }
}
```

The core type-preserving inline storage mechanism of the SND system. Registered unmanaged value types up to 16 bytes — both Home primitives (`int`, `float`, `double`, `bool`, etc.) and Adapter value types (`Vector2`, `Vector3`, `Vector4`, `Quaternion`, `Color`, `Rect2`, `Plane`, etc.) — are stored directly in the struct's contiguous 16-byte `_inline` payload with zero boxing and zero heap allocation. Reference types (`string`) and value types larger than 16 bytes (`Basis`, `Transform2D`, `Transform3D`, `Aabb`) are stored in the `_ref` field.

`TypedData` is a partial struct enhanced by a Source Generator — compile-time generated code provides strongly-typed `TryGetXxx` accessors for each registered type (`TryGetSingle(out v)`, `TryGetString(out string?)`, etc.) and explicit conversion operators for the primitive kinds. The generated `TypedDataFactory<T>` and the `AsXxx()` accessors are `internal` framework plumbing that consumers cannot call. See [Origo.SourceGeneration](../../../Origo.SourceGeneration/README.md).

Type discrimination is implemented via the `_kind` field. Discriminant value `0` is the `Null` sentinel (`default(TypedData)`). The `DataType` property returns the corresponding `System.Type` from the generated lookup table based on `_kind`.

`TypedData.RegisterKind(byte kind, Type type)` allows adapter layers to register their own types into the global `KindTypeMap[256]` via `[ModuleInitializer]`. Core primitive types and GodotAdapter engine types reside in distinct, non-overlapping Kind ranges with no conflict.

At serialization boundaries (during deserialization), construction occurs through internal pipelines of `TypedDataConverter.Read()`, `TypedDataTypeMap.GetKindForType`, and `TypedDataObjectConverter.FromObject`. Registered unmanaged value types ≤ 16 bytes go through `_inline`; larger value types and reference types go through `_ref`. `TypedDataLayeredRegistry` provides a chained callback mechanism for adapter-layer `FromObject` / `ToObject` / `Equals` / `GetHashCode` dispatch.

### TypedData Access Modes and Recommended Usage

`TypedData` provides the following read modes with different performance characteristics:

| Mode | Prerequisite | Boxing | Applicable |
|------|-------------|--------|------------|
| Generated strongly-typed accessors like `TryGetInt32(out int)` / `TryGetString(out string?)` | Known target type at compile time | **Zero boxing** | **Hot paths, known-type reads and type checks** (data change handling, per-frame reads/writes, replacing `is T` checks). `AsXxx()` (`internal` in both Home and Adapter modes) has no Kind guard and is reserved for framework-internal use after a switch match |
| `TypedDataObjectConverter.ToObject(td)` | Type-erased | Value types **boxed** | **Framework-internal cold paths only**: serialization, console/debug output, `ToString`. `internal`, external code cannot access |

**Recommended usage**:

- Always use `TryGetXxx` for value reads — it is zero-boxing and does not route through `ToObject`'s switch dispatch.
- Construct values through `TypedData.From<T>(value)` (for any non-null registered inline or reference type), explicit operators for the registered primitive kinds (for example `(TypedData)42`), or the typed storage APIs (`ISndDataAccess.SetData`, `IBlackboard.SetValue`, `SndMetaFluentBuilder`). The generated `TypedDataFactory<T>` is `internal` framework plumbing and is not part of the consumer surface.
- **Do not manually write kind dispatch or if-else chains to handle different TypedData types** — type discrimination logic is already encapsulated in generated code and `TypedDataObjectConverter`.

### SndMetaData

Aggregates all entity metadata:

| Field | Type | Description |
|-------|------|-------------|
| `Name` | `string` | Entity unique identifier name; per-session uniqueness is enforced by spawn/load orchestration (lookup, observer topology, save recovery, and entity identity (session/name) all key on names) |
| `NodeMetaData` | `NodeMetaData?` | Node mapping; nullable in raw metadata (used by strict-read detection), but spawn/recovery requires non-null; the builder emits an empty mapping by default |
| `StrategyMetaData` | `StrategyMetaData?` | Strategy index list |
| `DataMetaData` | `DataMetaData?` | Data dictionary; defaults to empty container |

Provides a `DeepClone()` method: creates new metadata dictionary/list containers and recursively clones arrays (any rank, cycle-safe) and string dictionaries (`Dictionary<string, string>`, `SortedDictionary<string, string>`, `ConcurrentDictionary<string, string>`) stored inside `TypedData`, preventing template cloning from aliasing those mutable collections across spawned entities while leaving opaque/immutable references untouched.

### DataMetaData

Wraps a `Dictionary<string, TypedData>`. Each key corresponds to a typed entity data point. Since `TypedData` is a value type (struct), dictionary values cannot be null; missing data points are represented by not containing the corresponding key.

### NodeMetaData

Wraps `Dictionary<string, string>`, storing logical node name to resource identifier mappings. The semantics of specific resource IDs are defined by the adapter layer (e.g., `res://` paths in Godot).

### StrategyMetaData

Wraps `List<string>`, storing the list of strategy indices associated with this entity (e.g., `["core.health", "gameplay.movement"]`).

### SndMetaFluentBuilder

```csharp
var meta = new SndMetaFluentBuilder("Player")
    .SetInt("hp", 100)
    .SetFloat("speed", 200f)
    .SetBool("alive", true)
    .AddLifecycleStrategy("game.player_move")
    .SetNode("scene", "res://player.tscn")
    .Build();
```

Fluent chained API for building `SndMetaData`, eliminating the manual `meta.DataMetaData ??= new DataMetaData()` + `meta.DataMetaData.Pairs["key"] = <TypedData explicit conversion>` boilerplate (`TypedData` exposes no `new TypedData(Type, object?)` universal constructor, see below).

New builders return metadata containing empty `NodeMetaData` and `StrategyMetaData` sections, so the result is directly usable with `ISessionRun.Spawn` and scene recovery without manual empty-object construction:

```csharp
var marketMeta = new SndMetaFluentBuilder("MarketSim")
    .AddLifecycleStrategy("game.market_sim")
    .Build();
session.Spawn(marketMeta);
```

The `SndMetaFluentBuilder.From(SndMetaData)` static factory supports fluent data addition after `ctx.Content.CloneTemplate`. `From` preserves the original metadata fields so a missing section in a corrupted template is not masked:

```csharp
var meta = SndMetaFluentBuilder.From(ctx.Content.CloneTemplate("player_template", "Player"))
    .SetInt("hp", 100)
    .Build();
```

Observer bindings use `AddObserverBinding(target, observerIndices)`, which generates the framework serialization shape `{ "<target>": ["<observer>"] }`. Multiple calls for the same target merge indices; duplicate observer indices fail immediately:

```csharp
var watcher = new SndMetaFluentBuilder("Watcher")
    .AddObserverBinding("Player", "watch.hp", "watch.energy")
    .AddObserverBinding("Goblin", "watch.threat")
    .Build();
```

Typed Set methods include `SetInt`, `SetFloat`, `SetDouble`, `SetLong`, `SetBool`, `SetString`, `SetBytes`, and generic `SetData<T>` (supporting adapter-registered inline types such as Godot `Vector3` and `Color`). Every setter rejects a null, empty, or whitespace key with `ArgumentException`, matching `SetNode` and `AddObserverBinding`: a blank key cannot be retrieved later and would persist an unreachable value. `AddLifecycleStrategy` and `AddActiveStrategy` likewise reject a null or blank strategy index, because an unresolved index would otherwise fail only later during spawn or recovery. `Build()` returns the completed `SndMetaData`.

## Design Decisions

### Why TypedData is a value type (readonly partial struct)

TypedData stores entity runtime mutable state (e.g., `hp = 100`, `speed = 3.5f`), the vast majority of which are value types. Using a class (reference type) would mean every `SetData` requires a heap allocation of a TypedData value (constructed via the `(TypedData)value` explicit conversion), generating significant GC pressure for frequently updated game entities (multiple reads/writes per frame).

As a value type, inline storage eliminates heap allocations. `Dictionary<string, TypedData>` values are directly embedded in dictionary entries; value types live on the stack or inline in collections without producing standalone GC objects.

### Why use Source Generator to generate type members

Each BC primitive type needs consistent constructor, accessor, factory method, and serialization bridge code. Manually maintaining boilerplate for many types is error-prone and leads to inter-type inconsistency. The Source Generator reads `[assembly: SndInlineTypes]` attributes and auto-generates optimal implementations for all registered types, ensuring zero-boxing reads and writes.

### Why TypedData.DataType is a Type rather than a string

`System.Type` enables direct runtime type checking and conversion (e.g., `ConverterRegistry.Read(type, node)` during serialization). The cost of recovering a `Type` from a `string` is paid only once at deserialization. For registered types, `DataType` reads from a compile-time-generated static lookup table (zero reflection); for unregistered types, the runtime type is obtained via `_ref?.GetType()`.

### Why DeepClone clones arrays and string dictionaries rather than arbitrary object graphs

Entity templates commonly store primitive/nested arrays and string maps in `TypedData`; aliasing those collections across entities spawned from the same template causes silent cross-entity state corruption. `DeepClone()` therefore recursively clones arrays and built-in string dictionaries (with reference-cycle protection), while avoiding reflection-based copying of arbitrary user/engine reference types that cannot safely be cloned generically.

### Why TypedData uses ModuleInitializer + RegisterKind

`static TypedData()` static constructor can only exist in the defining assembly, whereas in a multi-adapter architecture, downstream assemblies like GodotAdapter need to register their own types into the same `KindTypeMap` array. `ModuleInitializer` allows multiple assemblies to each call `TypedData.RegisterKind()` at load time, executing in dependency order (Core before Adapter), enabling composition of global type registrations.

> **Lazy module-initializer caveat**: An adapter assembly's `[ModuleInitializer]` runs only when that assembly is first touched by the CLR. Because engine types such as `Godot.Vector3` live in `GodotSharp` rather than `Origo.GodotAdapter`, calling `TypedData.From(new Vector3(...))` before `Origo.GodotAdapter` is loaded stamps the value with `UnregisteredKind` (`255`), which will not compare equal to a post-load registered value (`_kind = 130`). In Godot games `OrigoAutoHost` loads `Origo.GodotAdapter` before gameplay runs; in pure unit tests or static initializers that construct adapter values before creating a host, touch an `Origo.GodotAdapter` type or run its module initializer first.

### Why layered fallback chains are cached

`TypedDataLayeredRegistry` registers adapter callbacks as multicast delegates.
Reading a non-inline adapter value (for example Godot `Vector3`) calls
`Delegate.GetInvocationList()`, which allocates a new delegate array on every
read. The registry therefore caches the invocation array at registration time
and resolves from the cached array; the public `Blackboard.TryGet<Vector3>`
steady-state path no longer allocates 32 bytes per read. Registration happens
in module initializers before normal use, so the cache is built once.

### Why TypedData does not expose an `object?` boxing accessor

Returning value types like `int`/`float` as `object?` on the CLR **inevitably triggers a boxing allocation**. If TypedData exposed such a property, regardless of its name (`Data` or otherwise), it would become the most natural way for secondary developers to extract values from TypedData — because it "works for all types" without needing to learn generics or `TryGetXxx`. This is precisely the **backdoor** prohibited by §1.4: a fully-featured, simpler access path that obscures the existence of zero-boxing `TryGetXxx`.

TypedData deliberately does not expose a boxing accessor. There is only one consumer path to extract a value: known type at compile time → `TryGetXxx`, JIT-folded to zero-overhead field reads. Framework-internal cold paths that require type erasure (serialization, console debugging, `ToString`) are handled by `internal` `TypedDataObjectConverter.ToObject`, inaccessible to external code.

Similarly, TypedData does not expose a `new TypedData(Type, object?)` universal constructor. Consumer construction goes through explicit operators for the primitive kinds (`(TypedData)42`) or the typed storage APIs; the generated `TypedDataFactory<T>` remains `internal` framework plumbing.

---

[↑ Back to Snd](../README.md)
