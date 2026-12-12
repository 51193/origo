# Snd (Abstractions)

> [↑ Back to Abstractions](../README.en.md) · [↔ Implementation: Snd](../../Snd/README.en.md)

## Overview
Role interface decomposition of ISndContext. The Snd role interfaces plus `IStateMachineContext` (from the StateMachine module) are decomposed by responsibility (ISP). ISndContext does not inherit any role interfaces; all capabilities are accessed through typed companion properties.

## Included Files

| File | Responsibility |
|------|------|
| `ISndBlackboardAccess.cs` | System + progress-level blackboard access |
| `ISndDeferredActions.cs` | Deferred action queue: enqueue + pending-persistence count + persistence-idle state |
| `ISndTemplateAccess.cs` | Template load/reload, deep clone by key, JSON entity-list resolution (including template shorthand) |
| `ISndConsoleAccess.cs` | Console command submit/output subscribe/output unsubscribe |
| `ISndStateMachineAccess.cs` | Progress-level state machine container. Returns `IStateMachineContainer?` |
| `ISndSaveOperations.cs` | Save list/read/write/delete + level switch + continue + meta contributor |
| `ISndLifecycleOperations.cs` | Bootstrap completion state + Continue/Initial/MainMenu entry points |
| `ISndFileAccess.cs` | File access: structured + strongly-typed + exists. All via IDataSourceIoGateway boundary |
| `ISndArchiveFileAccess.cs` | In-save file access: structured + strongly-typed + exists + delete |

## ISndContext Companion Properties

ISndContext declares only the two lifecycle methods and the typed companion properties:

| Member | Description |
|------|------|
| `Bootstrap()` | Entry point: strategy discovery → ordering validation and registration freeze → alias/template loading → entry save loading |
| `Shutdown()` | Idempotent teardown: run progress/session quit hooks, release the active progress run, and delete the temporary `current/` working directory; later bootstrap and persistence mutations fail explicitly. Rejected while a load/save/change-level workflow is in progress, from a `BeforeSave` or `BeforeQuit` hook phase, or during level-switch teardown |


ISndContext does not inherit any role interfaces; all capabilities are accessed through typed companion properties:

| Companion Property | Type | Responsibility |
|---------------|------|------|
| `State` | `ISndContextState` | Blackboards, progress state machines, and the state-machine context: `State.Blackboard`, `State.StateMachines`, `State.StateMachineContext` |
| `Runtime` | `ISndContextRuntime` | Frame-adjacent runtime facet: `Deferred` (queue + pending-persistence count + persistence-idle state) and `ConsoleAccess` (submit / output subscribe / unsubscribe) |
| `Persistence` | `ISndContextPersistence` | Save list/read/write/delete + level switch, save lifecycle entry points, save-internal file access, and the save root paths: `Persistence.Save`, `.Lifecycle`, `.ArchiveFileAccess`, `.SaveRootPath`, `.InitialSaveRootPath` |
| `Content` | `ISndContextContent` | Template load/reload/cloning, static resource file access, and the entry configuration path: `Content.Template`, `.FileAccess`, `.EntryConfigPath` |

## Relationship with IStateMachineContext

`IStateMachineContext` inherits the two shared role interfaces `ISndBlackboardAccess` and `ISndDeferredActions`, avoiding duplicate member definitions between the interfaces:

```
IStateMachineContext : ISndBlackboardAccess + ISndDeferredActions
                     + SessionBlackboard + SceneAccess
```

## Design Decisions

### Why persistence completion state lives on the existing role interfaces

Callers performing save/load orchestration already hold `ctx.Runtime.Deferred` and `ctx.Persistence.Lifecycle`. Placing `IsPersistenceIdle` on `ISndDeferredActions` and `IsBootstrapCompleted` on `ISndLifecycleOperations` avoids adding another companion purely for observation and exposes no waiting or flushing entry point that could bypass the frame driver.

`IsPersistenceIdle` covers every request tracked by `EnqueueTrackedSystemDeferred`: bootstrap entry loading, save, load, continue, and level switch. The count returns to zero whether a request succeeds or fails. `IsBootstrapCompleted` becomes true only after the main-menu entry enqueued by `Bootstrap()` has mounted successfully. A synchronous bootstrap failure or entry-load failure leaves it false; the failure itself remains observable as the exception propagated by the frame driver.

### Why decompose ISndContext

Decomposing the interface into narrow interfaces (the Snd role interfaces plus `IStateMachineContext`), each consumer can depend only on the narrow interfaces they need:

- Code that only needs blackboard access depends on `ISndBlackboardAccess`
- Code that only needs deferred queue depends on `ISndDeferredActions`
- Code that only needs save operations depends on `ISndSaveOperations`
- etc.

Strategy hooks receive one of three capability-scoped views rather than the full facade: `IStrategyContext` for runtime hooks (game state, deferred work, progress state machines, read-only template/entity-list resolution), `IBeforeSaveContext` for the save write window, and `IBeforeQuitContext` for teardown. `ISndContext` remains the host/UI facade and is not passed to strategies; save/load/switch/delete/continue orchestration is host/UI-only. A `BeforeSave` archive view is writable only during the save window that created it; a view retained from an earlier save is rejected, and reads stay available.

### Why save/quit hook views exclude progress state machines

`BeforeSave` and `BeforeQuit` are persistence/teardown phases, not simulation. Progress state machines are game logic; letting a save/quit hook mutate them would make gameplay behavior depend on save/quit timing. The save workflow serializes the progress state-machine container after `BeforeSave` hooks, so runtime hooks must keep the machines current during normal frames. `BeforeSave` may still flush entity data and the progress blackboard; only the runtime `IStrategyContext` exposes `ProgressStateMachines`. The runtime view is phase-checked: while a `BeforeSave`/`BeforeQuit` phase is active, container and machine mutations throw and reads remain available. The restriction is phase-wide, not limited to a view retained before the hook: a runtime hook invoked from a save/quit hook — a spawned entity's `AfterSpawn`, `AddStrategy`/`AfterAdd`, an active `Invoke`, or observer teardown — is also rejected. Save/quit work must not drive game logic; a `BeforeSave` hook that spawns an entity whose `AfterSpawn` initializes a state machine therefore fails the save intentionally. Session-level state machines reached through `entity.OwningSession` use the same phase guard; persistence serializes the session container after the hooks through the internal concrete accessor. State-machine quit hooks (`OnPopBeforeQuit`) run under the same quit guard, so they cannot mutate progress/session state machines through a retained view either.

The same ownership rule applies to save/load/switch/delete/continue: they are host/UI orchestration, not hook capabilities. A hook that needs one signals the host through a session/progress blackboard or a host-owned request queue.

### Why companion properties rather than interface inheritance
Eliminates naming conflicts between role interfaces (e.g., multiple `Clear()`) and provides clearer call semantics (`ctx.Persistence.Save.RequestLoadGame(...)`).

### Why SessionManager is not on ISndContext
Strategies access it through `entity.OwningSession.SessionManager` — safer than global context lookup by key. Global access remains available through `IOrigoRuntime.SessionManager`, so the context facade does not duplicate it.

### Why ISndContext does not provide session and entity-destruction members

- Session access: strategies use `entity.OwningSession` to reach their session; the entity knows its session and no global context key lookup is needed.
- Front-session detection: `IsFrontSession` is a convenience property derivable from `SessionManager.ForegroundSession`.
- Entity destruction: always goes through `entity.OwningSession.RequestKillEntity(name)` or `ISessionRun.RequestKillEntity(name)`; no global context entry point exists.

### Why GetProgressStateMachines() returns IStateMachineContainer

Abstractions-layer return values must not reference Runtime-layer concrete types. `IStateMachineContainer` lives in `Origo.Core.Abstractions.StateMachine`; returning this abstract interface instead of the concrete `StateMachineContainer` keeps `ISndStateMachineAccess` consumers free of transitive dependencies on Runtime internals (`StackStateMachine`, `SndStrategyPool`, etc.).

### Why IStateMachineContext also inherits role interfaces
`SystemBlackboard`, `ProgressBlackboard`, `EnqueueBusinessDeferred` are semantically identical; reuse via inheritance avoids duplicate definitions.

### Why ISndFileAccess exposes DataSourceNode rather than raw file text

All file operations go through three base interfaces — `IDataSourceIoGateway` (content I/O), `IFileMetaAccess` (file metadata), `IPathResolver` (path arithmetic). `ISndFileAccess` methods delegate to the corresponding interface:

- `ReadFile` / `WriteFile` → `IDataSourceIoGateway.ReadTree` / `WriteTree` → structured `DataSourceNode` tree
- `ReadObject<T>` / `WriteObject<T>` → Gateway plus `DataSourceConverterRegistry` → strongly-typed objects
- `FileExists` → `IFileMetaAccess.FileExists`

Host/UI code must not call `IFileSystem` directly (it is a host/adapter-layer extension point); strategies also cannot reach it, and instead receive the read-only `IStrategyContentReadAccess` / `IStrategyArchiveReadAccess` views (plus `IStrategyArchiveWriteAccess` only inside `BeforeSave`). Neither surface parses raw JSON/Map text — suffix routing, codec policy, and I/O error semantics are governed on the Gateway side. Path concatenation (`CombinePath`, `GetParentDirectory`) and directory checks (`DirectoryExists`) come from the framework-internal `IPathResolver` and `IFileMetaAccess`, and are not exposed through `ISndFileAccess`.

### Why WriteFile does not restrict paths

`ISndFileAccess.WriteFile` is a deliberately open file-write capability for host/UI code; the framework does not adjudicate which paths business code may write. Framework save writes never go through this path (they are orchestrated by `SaveCoordinator` / `SaveStorageFacade` with write markers and atomic swapping), so the open write path cannot bypass the framework's persistence guarantees. Strategies do not receive this open write capability; scoped write access (the in-save `extra/` directory) is provided by `IStrategyArchiveWriteAccess` during `BeforeSave`, and by `ISndArchiveFileAccess` for host/UI code.

---
[↑ Back to Abstractions](../README.en.md)
