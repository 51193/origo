# Lifecycle (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Lifecycle](../../../Origo.Core.Kernel/Runtime/Lifecycle/README.md)

## Overview
Defines abstract interfaces for session management. `ISessionManager` and `ISessionRun` provide the strategy layer with session access capabilities decoupled from concrete implementations. These interfaces reside in the Abstractions layer, ensuring `ISndEntity` (which declares `OwningSession`) does not depend on the Runtime layer.

## Contracts

Full public signatures for `ISessionManager` and `ISessionRun` live in [contract-api.md](../../../generated/contract-api.md). Key behavioral contracts:

- **`ISessionManager`**: manages the reserved `"__foreground__"` slot (`ForegroundKey`), background sessions (`CreateBackgroundSession` / `DestroySession`), capability probing (`CanCreateSessions`), and `ForegroundSessionChanged` notifications on the runtime-lifetime facade. Frame processing and end-of-frame kill sweeps are kernel-internal (`ISessionManagerFrameDriver`) driven by `IOrigoFrameDriver.DriveFrame`.
- **`ISessionRun`**: inherits `ISndSceneReadAccess` (`GetEntities`, `FindByName`, `FindByData<T>`, `FindByStrategy`), owns the session blackboard, phase-checked `SessionStateMachines`, non-serialized runtime service registry (`SetRuntimeService` / `TryGetRuntimeService` / `RemoveRuntimeService`), immediate and deferred spawn APIs (`Spawn`, `SpawnMany`, `RequestSpawn`, `RequestSpawnMany`), and `RequestKillEntity`.

## Design Decisions

### Why ISessionRun/ISessionManager in Abstractions layer
Defined here so `ISndEntity.OwningSession` can reference `ISessionRun` without depending on Runtime layer. Concrete implementations remain in Runtime.

### Why SessionStateMachines returns IStateMachineContainer
Returns the Abstractions-layer interface, not concrete `StateMachineContainer`, maintaining abstraction consistency (`ISessionRun` also extends `ISndSceneReadAccess` so read-only scene queries share one contract). The interface implementation returns a phase-checked proxy: while a `BeforeSave`/`BeforeQuit` phase is active, including runtime hooks invoked from that phase, reads stay available while container and machine mutations throw. State-machine quit hooks (`OnPopBeforeQuit`) run under the same guard. `SaveCoordinator` uses the internal concrete accessor to serialize the session container after the hooks.

### Why CanCreateSessions property
`EmptySessionManager` (Null Object) violates LSP when its `CreateBackgroundSession` throws. `CanCreateSessions` lets consumers check capability first.

---
[↑ Back to Abstractions](../README.md)
