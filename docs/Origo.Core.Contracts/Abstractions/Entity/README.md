# Entity (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Snd/Entity](../../../Origo.Core.Kernel/Snd/Entity/README.md)

## Overview
Defines the abstract interface system for SND entities following ISP. Five capabilities (data, nodes, passive strategies, active strategies, observer strategies) are split into independent interfaces, composed by `ISndEntity`.

## Included Files

| File | Responsibility |
|------|------|
| `ISndDataAccess.cs` | Data write, safe read, strong-assertion read |
| `ISndNodeAccess.cs` | Node query and enumeration |
| `ISndStrategyAccess.cs` | Passive strategy add/remove |
| `ISndActiveStrategyAccess.cs` | Active strategy add/remove/invoke |
| `ISndObserverStrategyAccess.cs` | Observer strategy mount/unmount (self and cross-entity) |
| `ISndEntity.cs` | Composite: inherits five capability interfaces + `Name` + `IsPendingKill` + `OwningSession` |

> `IEntityLifecycle` (the `internal` framework-internal lifecycle contract) lives in [Origo.Core.Kernel/Abstractions/Entity](../../../Origo.Core.Kernel/Abstractions/Entity/README.md).

## Interface Details

### ISndDataAccess

| Member | Description |
|------|------|
| `SetData<T>(name, value)` | Write named data; skips notification if value unchanged |
| `TryGetData<T>(name)` | Safe read, returns `(found, value?)`. For keys that may be absent or of unknown type |
| `TryGetData<T>(name, out value)` | Out-parameter variant of the safe read, supporting the `if (TryGetData("hp", out var hp))` idiom without discarding the found flag |
| `GetData<T>(name)` | Strong-assertion read; throws `InvalidOperationException` if missing/type-mismatch. For callers that know the data must exist (fail-fast) |
| `RemoveData(name)` | Removes the key if present and notifies observers with `(oldValue, TypedData.Null)`; returns `true` when removed |
| `ContainsData(name)` | Returns whether the key currently exists |
| `GetDataKeys()` | Returns a snapshot of all currently stored data keys |

> Data change observation is not on this interface. Reacting to data changes goes through `ObserverStrategyBase.OnDataChanged`, mounted via `ISndObserverStrategyAccess`. See [Snd/Strategy](../../Snd/README.md).

### ISndNodeAccess

| Member | Description |
|------|------|
| `GetNode(name)` | Get node handle by name |
| `GetNodeNames()` | Returns a snapshot of the mounted node names; later changes do not affect it |

### ISndStrategyAccess

| Member | Description |
|------|------|
| `AddStrategy(index)` | Dynamically add strategy |
| `RemoveStrategy(index)` | Remove strategy |
| `HasStrategy(index)` | Returns whether the passive strategy is currently mounted |

### ISndActiveStrategyAccess

| Member | Description |
|------|------|
| `AddActiveStrategy(index)` | Add active strategy |
| `RemoveActiveStrategy(index)` | Remove active strategy |
| `HasActiveStrategy(index)` | Returns whether the active strategy is currently attached |
| `InvokeStrategy(strategyIndex, input?)` | Invoke strategy and return result |

### ISndObserverStrategyAccess

Unified entry point for entity observation. Observer strategies (`ObserverStrategyBase`) mount onto target entities by strategy index; the framework auto-wires the target's data changes and calls back `OnMounted` / `OnUnmounted` on mount/unmount. Self-observation (`targetName == entity.Name`) and cross-entity observation use the same API and the same binding topology format; bindings are persisted via `StrategyMetaData.ObserverIndices` and automatically restored on load.

| Member | Description |
|------|------|
| `MountObserverStrategy(targetName, observerIndex)` | Mount by name. `targetName == own Name` is self-observation; cross-entity name resolution needs the scene host, so use the `ISndEntity` overload instead |
| `UnmountObserverStrategy(targetName, observerIndex)` | Unmount by name, triggers `OnUnmounted` |
| `MountObserverStrategy(target, observerIndex)` | Mount with resolved target entity (preferred for cross-entity; the target is obtained via `entity.OwningSession.FindByName(name)`) |
| `UnmountObserverStrategy(target, observerIndex)` | Unmount by target entity, triggers `OnUnmounted` |

### ISndEntity

`ISndEntity : ISndDataAccess, ISndNodeAccess, ISndStrategyAccess, ISndActiveStrategyAccess, ISndObserverStrategyAccess`

Composite interface with own members:

| Member | Description |
|------|------|
| `Name { get; }` | Stable entity identifier |
| `OwningSession { get; }` | The entity's owning `ISessionRun` (non-null, fail-fast): auto-bound by the scene host at creation (`FullMemorySndSceneHost.CreateEntity` / `GodotSndManager.CreateEntity` / `RecoverFromMetaList` paths). Strategies reach their own session directly (same-session operations) and other sessions via `OwningSession.SessionManager`. Accessing it before binding throws `InvalidOperationException` |
| `IsPendingKill { get; }` | Marked pending destruction; the framework destroys the entity at end of frame (after the business deferred queue, before the system deferred queue). Strategies should check this flag before operating on an entity |

## Design Decisions

### Why split into five access interfaces

The five sub-interfaces (`ISndDataAccess`, `ISndNodeAccess`, `ISndStrategyAccess`, `ISndActiveStrategyAccess`, `ISndObserverStrategyAccess`) form the composition contract of `ISndEntity`, aiming for clear responsibility separation and internal testability. External code depends on `ISndEntity` directly without referencing the sub-interfaces; the ISP split serves framework-internal implementation clarity and fine-grained test mock control.

### Why active strategies separated into ISndActiveStrategyAccess

Active and passive strategies share the `BaseStrategy` and `SndStrategyPool` infrastructure but keep fully independent containers: active uses a Dictionary for O(1) index lookup without frame iteration; passive uses a sorted list iterated in partial order every frame. The interface separation keeps consumers from coupling to unnecessary strategy types.

### Why observation unified as observer strategies

Data change responses and lifecycle observation converge into a single first-class strategy type, `ObserverStrategyBase`, mounted by strategy index through `ISndObserverStrategyAccess` instead of exposing delegate subscription APIs on the entity. Benefits: observation logic is stateless and poolable like any strategy; binding topology serializes alongside entities (`ObserverIndices`) and auto-restores on load, so no manual reconnection in `AfterLoad`; wiring, unwiring, and persistence are governed centrally by `ObserverTopology`, eliminating error-prone delegate identity matching and manual unsubscription.

### Why TryGetData uses found/value tuple

See Blackboard's [design decisions](../Blackboard/README.md#design-decisions) for the storage rationale.

### Why observer hook signatures include target parameter

Strategy instances are shared across entities via `SndStrategyPool` and must not hold entity references in instance fields. The `OnMounted` / `OnDataChanged` / `OnUnmounted` callbacks receive both `entity` (the observer) and `target` (the observed), letting stateless strategies distinguish the two without holding references. Self-observation: `entity == target`.

---
[↑ Back to Abstractions](../README.md)
