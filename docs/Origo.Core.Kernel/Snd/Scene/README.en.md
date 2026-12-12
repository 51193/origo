# Scene

> [↑ Back to Snd](../README.en.md)

## Overview

SND scene host implementation layer. Provides the full in-memory `ISndSceneHost` implementation (for background sessions); the lightweight stub host and offline `LevelBuilder` have moved to `Origo.TestSupport`. The scene host is solely responsible for entity container management (create/lookup/remove/frame update) and **does not trigger any strategy lifecycle hooks**. Hook orchestration belongs to higher-level session lifecycle: `SndEntityFactory` is responsible for AfterSpawn after spawn, `SessionRun` for batch hooks during load/save/quit/kill phases, and `SessionManager` drives multi-session frame updates and end-of-frame harvesting.

## Included Files

| File | Responsibility |
|------|---------------|
| `SndEntityFactory.cs` | Internal static utility: `Spawn(host, meta)` = `host.CreateEntity` + trigger AfterSpawn (rolls the entity back — remove from host + teardown observer bindings + release strategies/nodes — when the hook throws); `SpawnMany(host, metas)` = two-phase (create all first, then uniformly trigger AfterSpawn; staging-phase and hook-phase failures both roll back every entity whose AfterSpawn never fired) |
| `SndEntityNamePolicy.cs` | Single source of truth for entity-name uniqueness validation: shared by runtime `SndEntityFactory` and load-time `SndSceneSerializer`; rejects blank names, duplicate names within a batch, and names already present in the host |
| `FullMemorySndSceneHost.cs` | Full in-memory scene host, creates real SndEntity, holds per-scene-host observer topology, supports owning session binding |
| `ISndContextAttachableSceneHost.cs` | Internal interface: binds the full `ISndContext` and its `SndHookContexts` to the host during session construction (`BindContext`); a one-argument convenience binder resolves the views through the single internal source |
| `IObserverTopologyHost.cs` | `internal` interface: exposes the host's per-scene-host observer topology (`ObserverTopology`), used by `SessionRun`/`SessionManager` to orchestrate cross-entity observer binding teardown and load-time recovery |
| `NullNodeFactory.cs` | In-memory node factory, creates no-op handles |

> The owning session binding interface [`IOwningSessionBindable`](../../Abstractions/Scene/README.en.md) is defined in the Abstractions/Scene layer and implemented by `FullMemorySndSceneHost` (and the adapter layer's `GodotSndManager`).

## Module Details

### Strategy Lifecycle Hook Orchestration Attribution

The scene host only creates/recovers/contains entities; hooks are uniformly triggered in batch by callers at the appropriate phase:

| Phase | Orchestrator | Description |
|-------|-------------|-------------|
| AfterSpawn | `SndEntityFactory.Spawn` / `SpawnMany` | After creation (batch creates all first), uniformly `FireAfterSpawnHooks()` |
| AfterLoad + observer binding recovery | `SessionRun.LoadFromPayload` | First `FireAfterLoadHooks()`, then wire from `ObserverIndices` via host topology `RecoverBindingsFor` |
| BeforeSave | `SessionRun` (`BuildLevelPayload`) | `FireBeforeSaveHooks(context)` on all entities before serialization with the save-scoped `IBeforeSaveContext` |
| Observer bidirectional teardown + BeforeDead + physical removal | `SessionRun.KillPending` | Called by `ISessionManagerFrameDriver.KillPendingAllSessions` at end of frame for each session |
| BeforeQuit + release + clear | `SessionRun.Dispose` | `FireBeforeQuitHooks()` → `ReleaseStrategiesOnly` + `TeardownOnly` → `SceneHost.RemoveAllEntities()` |
| Frame update | `ISessionManagerFrameDriver.ProcessAllSessions` | Pass-through `SceneHost.ProcessAll(delta)` for sessions participating in Process |

`SceneHost.CreateEntity` is only responsible for creation and recovery (`RecoverForLifecycle`); it does not trigger any hooks.

### FullMemorySndSceneHost

The default scene host for background sessions. Key characteristics:
- Creates full `SndEntity` via `SndWorld.CreateEntity` (not a simple in-memory entity)
- Implements `IObserverTopologyHost`: creates per-scene-host `ObserverTopology` on `BindWorld` and injects it into every entity it creates; all observer bindings for entities within this host are centralized in this topology
- Implements `IOwningSessionBindable`: during `SessionRun` construction, the owning session is bound via `SetOwningSession`; thereafter, every entity created by `CreateEntity` is auto-bound to that session's `OwningSession` via `entity.BindSession` after `RecoverForLifecycle`
- Implements `ISndContextAttachableSceneHost`: `ISndContext` and its three hook views (`SndHookContexts`) are injected via `BindContext` during session construction; entity creation receives only the views
- Requires deferred binding of `SndWorld` and `ISndContext` (accommodating `OrigoRuntime`'s two-phase construction)
- **Entity container management**: only responsible for creating, finding, and removing entities; does not trigger any strategy hooks
- **CreateEntity**: creates entity, recovers data/strategies/nodes (via `RecoverForLifecycle`), binds owning session; does not trigger AfterSpawn hooks
- **RecoverFromMetaList**: only recovers entity data/strategies/nodes (does not trigger AfterLoad hooks), used for save loading scenarios. First sets entity name via `entity.Name = metaData.Name`, then registers entity in the internal collection, and finally calls `RecoverForLifecycle(meta)`. Therefore, before hooks execute, `FindByName` can find all registered entities.
- **RemoveEntity**: only removes the entity from the collection; does not release strategy references, does not release engine resources, and does not trigger hooks (strategy release and resource reclamation are completed by `SessionRun.KillPending` before this method is called)
- **RemoveAllEntities**: only clears the internal collection
- **ProcessAll**: iterates the entities alive at frame start with a fixed loop bound and detects any container mutation (including a count-neutral add/remove); a mutation throws `InvalidOperationException` and an entity added during processing is not processed in that frame

### NullNodeFactory / NullNodeHandle

Used by `FullMemorySndSceneHost`. `Create()` returns a handle not bound to any engine node; all operations (`Free`, `SetVisible`) are no-ops. Core-layer background sessions do not need actual rendered nodes.

## Design Decisions

### Why the scene host does not trigger strategy hooks

All strategy lifecycle hook triggering is uniformly orchestrated by session lifecycle (`SndEntityFactory` / `SessionRun` / `SessionManager`). The scene host is solely responsible for entity container management. This separation of concerns ensures:

- The Godot adapter layer (`GodotSndManager`) does not participate in strategy lifecycle management
- Batch operations can proceed in two phases: "create/recover all" and then "trigger all hooks"
- During hook triggering, all entities are fully recovered and registered in the lookup collection, enabling loading-order-independent cross-entity interoperability

### Why Core keeps only the full in-memory host

`FullMemorySndSceneHost` is the only in-memory host in the Core runtime and provides full strategy lifecycle support, but it requires the upstream `SndWorld` and `ISndContext` dependencies. The zero-dependency `StubSndSceneHost` / `StubSndEntity` and offline `LevelBuilder` are test-support facilities and have moved to `Origo.TestSupport`, outside the production assembly.

### Why spawn logic is centralized in SndEntityFactory

`SndEntityFactory.Spawn/SpawnMany` is the single authoritative implementation of "create entity + trigger AfterSpawn". `ISessionRun.Spawn/SpawnMany` delegates to it; adapter layers and auto-initializers also reuse it. A single source ensures that adjusting spawn behavior only requires one change, avoiding divergence from multiple spawn logic paths. `SndEntityFactory.SpawnMany` uses a two-phase approach (all created first, then uniformly trigger hooks), making all sibling entities visible during AfterSpawn hooks. **Failure rollback**: when AfterSpawn throws the entity already exists (strategies/nodes acquired); `Spawn` rolls it back immediately (remove the incoming observer bindings that surviving entities hold on it, `TeardownObserverBindings` + `ReleaseStrategiesOnly` + `TeardownOnly`, and finally physical removal from the host) and rethrows, so no half-initialized entity or leaked strategy reference survives; the rollback steps are **independently protected** — a throwing step (e.g. a user `OnUnmounted` hook inside `TeardownObserverBindings`) neither masks the original AfterSpawn failure nor skips the remaining steps (teardown steps are best-effort: the static factory has no logger to report their failures through, so the original exception is authoritative); `SpawnMany` keeps entities whose hooks already fired and rolls back the rest (the throwing one and all not-yet-fired ones). Because staging makes siblings resolvable inside hooks, an already-fired survivor may have mounted an observer binding onto a rolled-back entity: that incoming binding is removed first, with the target entity's data/strategy resources still alive, so on the normal path the survivor's persisted `ObserverIndices` does not reference an entity the scene no longer contains (the strict read rejects such a dangling binding on load). The incoming cleanup runs twice: once before the outgoing-binding teardown, and again after it, because an outgoing binding's `OnUnmounted` hook can itself mount a fresh survivor-to-dying binding. Incoming-binding discovery is best-effort too: a host whose observer topology is unavailable (unbound adapter host) can neither mask the original AfterSpawn failure nor skip the teardown steps. A user `OnUnmounted` hook can also mount a replacement binding onto the dying target while its previous binding is being removed; each cleanup pass is retried a bounded number of times (three attempts) while the incoming index is non-empty, keeping the rollback finite. If a pathological hook keeps remounting after the last attempt, the cleanup **gives up** and does not claim success: the surviving observer keeps one live binding to the removed entity, which strict save recovery rejects when that save is loaded. Entity teardown only removes outgoing bindings, so it cannot repair that last survivor-to-dying edge. The original AfterSpawn exception still wins. If the **staging phase** itself fails (the host rejects a meta), every already-created entity is rolled back too — staged entities never fired AfterSpawn and must not remain on the host as registered-but-never-spawned ghosts.

### Why entity names are validated before creation

Lookup, observer topology, save recovery, and entity identity (session/name) all key on entity names; duplicates make those paths ambiguous or collapse two entities into one identity. `SndEntityFactory` and `SndSceneSerializer` validate before any host creation/recovery (unique within the batch and against the host's current entities), so ambiguity is rejected before the container changes.

### Why FullMemorySndSceneHost uses deferred binding for World/Context

`OrigoRuntime`'s two-phase construction (first create host, then inject runtime dependencies) requires hosts to support deferred binding. Providing these dependencies in the constructor would create a cycle: `SndWorld` creation requires `OrigoRuntime`, and host creation happens before `SndWorld`.

### Why entities are registered in the lookup collection before hooks are triggered

Strategy hooks may need to reference sibling entities during creation (e.g., using `FindByName` to find dependency entities, mounting cross-entity observer bindings). Registering first then triggering hooks ensures all entities are always retrievable throughout the entire lifecycle. In batch mode, all entities are registered first, then hooks are triggered uniformly, further strengthening this guarantee.

### Why observer topology is per-scene-host

Observer bindings form a session-internal directed graph (target resolution always within a single host's `FindByName` scope). Each host that creates real `SndEntity` instances (`FullMemorySndSceneHost`, `GodotSndManager`) holds an `ObserverTopology` and implements `IObserverTopologyHost`, with the topology sharing the host's lifecycle. `SessionRun` obtains the host topology via this interface, orchestrating kill/clear bidirectional teardown and load-time recovery for **all entity types** — bare `SndEntity` and adapter wrapper entities (e.g., Godot foreground entities) — since teardown resolves bindings by entity name and operates through the `ISndEntityRawSubscription` interface, independent of the concrete entity type. Centralizing to host-level topology means entities do not need to expose their internal observer managers in reverse to accomplish cross-entity wiring, teardown, and recovery.

### Why entities bind to owning session at creation time

Strategy hooks learn which session they belong to via `entity.OwningSession` (rather than reverse-querying a global context). Ownership is determined at entity **creation time**: during `SessionRun` construction, the session binds itself to the host via `IOwningSessionBindable.SetOwningSession`; thereafter, every entity created by the host's `CreateEntity` is bound to that session via `entity.BindSession` after `RecoverForLifecycle`.

Thus, regardless of whether the entity is created through the `SessionManager` orchestration path or **directly spawned into some background session's host** (e.g., pre-building a world in the background before switching to foreground), its `OwningSession` always points to the session that truly owns it; hook attribution will not be misjudged.

---

[↑ Back to Snd](../README.en.md)
