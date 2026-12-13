# Lifecycle (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Lifecycle](../../../Origo.Core.Kernel/Runtime/Lifecycle/README.md)

## Overview
Defines abstract interfaces for session management. `ISessionManager` and `ISessionRun` provide the strategy layer with session access capabilities decoupled from concrete implementations. These interfaces reside in the Abstractions layer, ensuring `ISndEntity` (which declares `OwningSession`) does not depend on the Runtime layer.

## Included Files

| File | Responsibility |
|------|------|
| `ISessionManager.cs` | Session manager: create/destroy/find sessions, manage full lifecycle of foreground and background sessions |
| `ISessionRun.cs` | Session runtime (does not inherit `IDisposable`; destruction goes through `ISessionManager.DestroySession` only): SessionBlackboard + entity operation facade (FindByName/GetEntities/Spawn/SpawnMany/RequestKillEntity) + SessionManager + LevelId + IsFrontSession + state machine container |

## ISessionManager Members

| Member | Description |
|------|------|
| `ForegroundKey` | Reserved key for foreground session (`"__foreground__"`) |
| `CanCreateSessions` | Whether sessions can currently be created. `EmptySessionManager` returns `false` |
| `ForegroundSession` | Current foreground session; null when none active |
| `Keys` | All mounted session keys |
| `TryGet(key)` | Get session by key |
| `Contains(key)` | Check if session exists |
| `CreateBackgroundSession(key, levelId, syncProcess)` | Create background level session |
| `DestroySession(key)` | Dispose and remove session |

Frame processing and the end-of-frame kill sweep are kernel-internal (`ISessionManagerFrameDriver`) and are driven by `IOrigoFrameDriver.DriveFrame`; they are not part of the public session contract.

## ISessionRun Members

| Member | Description |
|------|------|
| `SessionBlackboard` | Session-level blackboard |
| `LevelId` | Level unique identifier |
| `IsFrontSession` | Whether this is the foreground session |
| `GetSessionStateMachines()` | Session-level state machine container; mutations are phase-checked while a `BeforeSave`/`BeforeQuit` phase is active |
| `SessionManager` | Owning ISessionManager for cross-session access |
| `FindByName(name)` | Find entity by name in current session |
| `GetEntities()` | All alive entities in current session |
| `Spawn(meta)` | Create entity + trigger AfterSpawn |
| `SpawnMany(metaList)` | Batch create + uniform AfterSpawn |
| `RequestSpawn(meta)` | Queue an entity for deferred spawn at frame end (after pending kills, before system deferred actions); safe during `Process` |
| `RequestSpawnMany(metaList)` | Atomically validate and queue multiple entities for deferred spawn at frame end; safe during `Process` |
| `RequestKillEntity(name)` | Mark entity as pending destruction |

## Design Decisions

### Why ISessionRun/ISessionManager in Abstractions layer
Defined here so `ISndEntity.OwningSession` can reference `ISessionRun` without depending on Runtime layer. Concrete implementations remain in Runtime.

### Why GetSessionStateMachines() returns IStateMachineContainer
Returns the Abstractions-layer interface, not concrete `StateMachineContainer`, maintaining abstraction consistency. The interface implementation returns a phase-checked proxy: while a `BeforeSave`/`BeforeQuit` phase is active, including runtime hooks invoked from that phase, reads stay available while container and machine mutations throw. State-machine quit hooks (`OnPopBeforeQuit`) run under the same guard. `SaveCoordinator` uses the internal concrete accessor to serialize the session container after the hooks.

### Why CanCreateSessions property
`EmptySessionManager` (Null Object) violates LSP when its `CreateBackgroundSession` throws. `CanCreateSessions` lets consumers check capability first.

---
[↑ Back to Abstractions](../README.md)
