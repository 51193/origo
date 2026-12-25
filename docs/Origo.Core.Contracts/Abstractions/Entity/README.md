# Entity (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Snd/Entity](../../../Origo.Core.Kernel/Snd/Entity/README.md)

## Overview
Defines the abstract interface system for SND entities following ISP. Five capabilities (data, nodes, passive strategies, active strategies, observer strategies) are split into independent interfaces, composed by `ISndEntity`.

## Design Decisions

### Why split into five access interfaces

The five sub-interfaces (`ISndDataAccess`, `ISndNodeAccess`, `ISndStrategyAccess`, `ISndActiveStrategyAccess`, `ISndObserverStrategyAccess`) form the composition contract of `ISndEntity`, aiming for clear responsibility separation and internal testability. External code depends on `ISndEntity` directly without referencing the sub-interfaces; the ISP split serves framework-internal implementation clarity and fine-grained test mock control.

### Why active strategies separated into ISndActiveStrategyAccess

Active and passive strategies share the `BaseStrategy` and `SndStrategyPool` infrastructure but keep fully independent containers: active uses a Dictionary for O(1) index lookup without frame iteration; passive uses a sorted list iterated in partial order every frame. The interface separation keeps consumers from coupling to unnecessary strategy types.

### Why observation unified as observer strategies

Data change responses and lifecycle observation converge into a single first-class strategy type, `ObserverStrategyBase`, mounted by strategy index through `ISndObserverStrategyAccess` instead of exposing delegate subscription APIs on the entity. Benefits: observation logic is stateless and poolable like any strategy; binding topology serializes alongside entities (`ObserverIndices`) and auto-restores on load, so no manual reconnection in `AfterLoad`; wiring, unwiring, and persistence are governed centrally by `ObserverTopology`, eliminating error-prone delegate identity matching and manual unsubscription.

### Why TryGetData uses the bool + out pattern

See Blackboard's [design decisions](../Blackboard/README.md#design-decisions) for the storage rationale.

### Why observer hook signatures include target parameter

Strategy instances are shared across entities via `SndStrategyPool` and must not hold entity references in instance fields. The `OnMounted` / `OnDataChanged` / `OnUnmounted` callbacks receive both `entity` (the observer) and `target` (the observed), letting stateless strategies distinguish the two without holding references. Self-observation: `entity == target`.

---
[↑ Back to Abstractions](../README.md)
