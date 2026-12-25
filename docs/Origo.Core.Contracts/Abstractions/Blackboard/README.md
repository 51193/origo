# Blackboard (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Blackboard](../../../Origo.Core.Contracts/Blackboard/README.md)

## Overview

Defines the read-only `IReadOnlyBlackboard` and mutable `IBlackboard` (extending `IReadOnlyBlackboard`) key-value blackboard interfaces, providing global/progress/session-level shared state for the Core layer. All blackboard operations maintain type safety through generic methods, internally using `TypedData` to preserve type information and ensure types are not lost after serialization/deserialization.

## Design Decisions

### Why use TypedData to wrap values
Storing values directly as `object` would lose precise types during serialization (e.g., confusing `int` and `float`). `TypedData` is a `readonly partial struct` that carries type metadata as an inline value type during storage, avoiding heap allocation overhead while enabling precise restoration of original types after JSON deserialization. This is critical for numeric-sensitive game logic such as damage calculations.

### Why use generic TryGet rather than object
`TryGet<T>(string key, out T? value)` forces the caller to declare the expected type, catching type mismatches at compile time. Additionally, the standard C# `Try*` `bool` + `out` pattern avoids the ambiguity of `null` checking — `default(T)` for value types cannot be distinguished from "key not found," so the `bool` return value is mandatory for disambiguation.

### Why not provide event subscriptions
The blackboard is a pure data container. Change notification responsibility belongs to upper-layer modules (such as `SndDataManager`'s data observers). Adding events at the blackboard layer would introduce unnecessary coupling and lifecycle management burden.

---
[↑ Back to Abstractions](../README.md)
