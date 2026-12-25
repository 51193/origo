# Blackboard

> [↑ Back to Origo.Core.Contracts](../README.md) · [↔ Abstractions: Blackboard](../../Origo.Core.Contracts/Abstractions/Blackboard/README.md) · [Related Tests: Blackboard](../../Origo.Core.Tests/README.md)

## Overview

The default in-memory implementation of the `IBlackboard` interface. Uses `Dictionary<string, TypedData>` as the underlying storage with `StringComparer.Ordinal` key comparison, ensuring case-sensitive exact matching of key names.

## Implementation Details

- **Key validation**: Both `SetValue` and `TryGet` perform defensive checks on empty/null keys, throwing `ArgumentException`
- **SetValue**: Creates a value type instance via `TypedDataFactory<T>.Create(value)` and stores it in the dictionary; the generic type is captured at compile time. A null of an unregistered reference type throws `ArgumentNullException` (a null of a registered reference kind such as `string` remains legal)
- **TryGet**: First looks up the `TypedData`, then extracts and validates the runtime type via the generated `TypedDataFactory<T>.TryExtract(td, out value)`. The signature is `bool TryGet<T>(string key, out T? value)`: a stored null of a registered reference kind returns `true` with `value == null`, and the nullable `out` parameter makes that visible to callers. Value-type arguments stay non-nullable in practice because an unconstrained `T?` annotation does not become `Nullable<T>`
- **SerializeAll/DeserializeAll**: Full export/import, no incremental merging. `DeserializeAll` validates every entry up front (rejecting blank keys, `TypedData.Null`, and unregistered null references) before replacing state — fail-fast atomic replacement semantics
- **Read-only projection**: `IBlackboard` extends `IReadOnlyBlackboard`; `ReadOnlyBlackboard` implements only `IReadOnlyBlackboard` (used by `SaveMetaBuildContext`), preventing both compile-time mutation and runtime downcast mutation

## Design Decisions

### Why sealed class

`TypedData` is a `readonly partial struct`; as a value type, it is stored inline in the dictionary, avoiding heap allocation and GC pressure. The struct only contains a type metadata handle and an `object` reference for the actual data — copy cost is minimal. Scenarios requiring customized blackboard behavior should use composition (wrapping a new `IBlackboard` implementation) or the decorator pattern rather than inheritance.

### Why null of an unregistered reference type is rejected

`TypedData` can preserve type information only for registered kinds or non-null references; a null of an unregistered reference type degrades the type to `object`, so the entry can neither be found by its original type nor serialized reliably. Instead of storing an unusable entry, `SetValue` fails fast with `ArgumentNullException` at the boundary.

### Why use Ordinal comparison

Key names are constants hardcoded in code (e.g., `"core.player.health"`), with no culture-related sorting involved. `Ordinal` provides the fastest string comparison performance.

### Why DeserializeAll is replacement rather than merge

Save recovery has "restore from a known state" semantics, not "incremental update." Residual keys would pollute a new session with old save data; replacement semantics are safer.

---
[↑ Back to Origo.Core.Contracts](../README.md)
