# Entity (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Snd/Entity](../../Snd/Entity/README.md)

## Overview
Framework-internal SND entity lifecycle contract. `IEntityLifecycle` is an `internal` interface defined separately for framework/adapter-layer shared implementation. The public entity role interfaces following ISP (`ISndDataAccess`, `ISndNodeAccess`, `ISndStrategyAccess`, `ISndActiveStrategyAccess`, `ISndObserverStrategyAccess`, composed by `ISndEntity`) live in [Origo.Core.Contracts/Abstractions/Entity](../../../Origo.Core.Contracts/Abstractions/Entity/README.md).

## Design Decisions

### Why IEntityLifecycle defined separately

Lifecycle hook triggering is controlled by the framework layer. Putting `RecoverForLifecycle`, `FireXxxHooks`, `ReleaseStrategiesOnly`, `TeardownOnly` in a separate interface:
- keeps `ISndEntity` (business-facing) free of lifecycle orchestration capability
- lets `SndEntityFactory` and `SessionRun` orchestrate batches uniformly through `IEntityLifecycle`
- lets Godot adapter's `GodotSndEntity` implement the interface by delegating to an inner `SndEntity`

---
[↑ Back to Abstractions](../README.md)
