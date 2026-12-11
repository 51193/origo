# Snd

> [↑ Back to Origo.GodotAdapter](../README.en.md) · [↔ Core: Snd](../../Origo.Core.Contracts/Snd/README.en.md)

## Overview

The concrete implementation of the SND entity system in the Godot engine. Bridges Core's abstract `ISndEntity` / `INodeHandle` / `INodeFactory` / `ISndSceneHost` with Godot's `Node` / `PackedScene` lifecycle.

## Files

| File | Responsibility |
|------|------|
| `GodotSndManager.cs` | internal — Godot scene host: manages the GodotSndEntity collection, implements ISndSceneHost. Entity frame processing is driven uniformly by Core's `ISessionManagerFrameDriver.ProcessAllSessions` via `SceneHost.ProcessAll` through `IOrigoFrameDriver.DriveFrame` |
| `GodotSndEntity.cs` | internal — Godot entity: binds Core SndEntity to Godot Node lifecycle, delegates all ISndEntity calls |
| `GodotPackedSceneNodeFactory.cs` | INodeFactory implementation: creates Godot Nodes via PackedScene.Instantiate |
| `GodotNodeHandle.cs` | INodeHandle implementation: wraps Godot.Node, provides Free / SetVisible / UnsafeGetNode |
| `SndEntityCollection.cs` | internal — pure C# entity collection: entity add/remove, batch recovery rollback, kill marking, frame processing orchestration; no Godot dependency, covered directly by unit tests |

## Module Details

### GodotSndManager

The adapter layer's internal scene-host node, mounted in the Godot scene tree by `OrigoAutoHost`:

- **Implements ISndSceneHost (internal)**: CreateEntity / RecoverFromMetaList / RemoveAllEntities (framework-internal lifecycle operation) / RequestKillEntity / RemoveEntity / ProcessAll are **explicit interface implementations**, and `ISndSceneHost` / `ISndSceneAccess` are `internal` — business code can neither call them on the concrete type nor cast through the interfaces to bypass orchestration. Public reads go through the public `ISndSceneReadAccess` (`GetEntities` / `FindByName`). `RemoveAllEntities()` uses `Free()` (immediate release) rather than `QueueFree()`, since Core guarantees it is called at a safe lifecycle point.
- **Implements ISndContextAttachableSceneHost (internal)**: `BindContext(ISndContext, SndHookContexts)` is an **explicit interface implementation** and the interface is `internal` — context binding is a framework-orchestrated startup write path (driven by `SessionRun` construction / the bootstrap flow); the manager stores the facade for `_ExitTree` and hands entities only the hook views, so business code cannot rebind the context on the concrete type
- **Startup wiring sealed**: `BindRuntimeDependencies` is `internal` and is invoked by `AdapterHostKernelPort` through `ISndSceneHostRuntimeBinder` after runtime construction; runtime dependency binding (World + Logger) and observer-topology creation are framework-orchestrated startup wiring, and business code cannot rebind them on the concrete type
- **Implements IObserverTopologyHost** (internal): Exposes the per-scene-host `ObserverTopology` for Core observer mount/unmount orchestration
- **Implements IOwningSessionBindable** (internal): `SetOwningSession` binds a session to the host for the Core session-creation flow
- **Collection logic delegated**: entity add/remove, batch recovery rollback, kill marking, and frame processing orchestration live in pure C# `SndEntityCollection<T>` (internal, no Godot dependency) and are covered by unit tests directly; GodotSndManager only bridges the collection to the Godot node tree (`AddChild` / `RemoveChild` / `Free` injected via the `DetachAndFree` callback)
- **`_ExitTree` normal exit and fallback**: Godot calls this child node's `_ExitTree` before its parent entry's. When an active progress run is bound, `_ExitTree` calls `Context.Shutdown()` while the entity collection is still populated, so entity `BeforeQuit` hooks run; the entry's later call is idempotent. If no progress run/context is bound (or shutdown fails), it falls back to per-entity Core cleanup: tears down observer bindings (unsubscribe + `OnUnmounted` + pool reference return), releases strategies, then clears the collection through its detach callback, which removes each entity node from the manager and frees it. Hook failures log a warning and never interrupt cleanup; the framework teardown path empties the collection first, so the fallback no-ops there.
- **Rollback mechanism**: In `RecoverFromMetaList`, if an entity fails to load, the collection rolls back and releases all already-created entities (via the staged list in `SndEntityCollection`)
- **GetEntities()**: Returns a **snapshot** (not a live view) — consistent with the Core hosts' contract: iterating while the host is mutated does not throw "collection was modified", and the snapshot cannot be downcast to the mutable backing list (no manual mutations bypassing collection management)
- **BuildMetaList()**: Calls entities' `BuildSndMetaData()` to collect metadata
- **ProcessAll(delta)**: Implements the unified entry for `ISndSceneHost.ProcessAll`, called by Core's `ISessionManagerFrameDriver.ProcessAllSessions`, driving frame processing for every entity in the collection. Like `FullMemorySndSceneHost`, any container mutation during processing (e.g. a strategy calling `Spawn` inside `Process`, including an add paired with a remove that leaves the count unchanged) throws `InvalidOperationException` instead of silently skipping or double-processing entities; an entity added during processing is not processed in that frame

### GodotSndEntity

An internal Godot wrapper for Core `SndEntity`:

> **Internal type limitation**: `GodotSndEntity` is internal with an internal-only five-parameter constructor and no parameterless constructor — it cannot be created manually in the editor, instantiated from a `.tscn`, or discovered as an editor script type. Entities must be created via `GodotSndManager` (`CreateEntity`). This is deliberate: `GodotSndEntity`'s dependencies (`SndWorld`, `SndHookContexts`, logger, observer topology) can only be injected by the framework.

- **Lazy initialization**: `_entity` is created on first access via `SndWorld.CreateEntity`
- **Lifecycle separation**: `DetachFromManager()` sets the released flag and nulls the entity reference; engine-level release (`RemoveChild`/`Free`) is performed by the GodotSndManager `DetachAndFree` callback (the `SndEntityCollection` "engine work delegated via callback" contract)
- **BuildSndMetaData()**: Public wrapper for `BuildMetaData()`, used by GodotSndManager to collect metadata
- **IEntityLifecycle implementation**: Each method includes an `EnsureEntity()` guard (creates before use)
- **StableName**: Independently stores the entity's stable name (Godot Node's Name may be auto-modified with suffixes due to name conflicts)
- **GetNodeFromSnd<TNode>**: Godot-specific extension — looks up by logical name in the entity's SND node registry and casts to a concrete Godot type

### GodotPackedSceneNodeFactory

- **Constructor guard**: the constructor rejects a null parent so later attaches cannot target a null reference
- **Create**: `ResourceLoader.Load<PackedScene>(resourceId)` → `Instantiate<Node>()` → `parent.AddChild(node)` → returns GodotNodeHandle
- **Up-front node-name validation**: null or blank logical names are rejected before any resource load, then the name is checked with the engine-native `StringExtensions.ValidateNodeName`; if sanitization changes the name, `ArgumentException` is thrown so framework-side rules cannot drift from engine rules and requested names are never silently renamed
- resourceId is resolved on the Core side (`SndWorld` passes the `SndMappings.ResolveSceneAlias` delegate when creating entities), so the factory always receives the final path
- Loaded `PackedScene` instances are cached to avoid repeated disk I/O when the same resource is instantiated multiple times

### GodotNodeHandle

- **Name**: The node name cached at construction time, unaffected by Godot releasing the original node
- **Free()** → checks `IsInstanceValid(_node)` then calls `_node.Free()` if valid
- **SetVisible(bool)** → first checks `IsInstanceValid(_node)`, then sets the appropriate Visible property based on node type (`CanvasItem` or `Node3D`); for other node types without a `Visible` property it throws `InvalidOperationException` (fail-fast, no silent no-op)
- **UnsafeGetNode()** → `internal` — returns the underlying `Godot.Node` reference, used only by `SndEntityNodeExtensions.GetNativeNode()`

### SndEntityNodeExtensions

- **GetNativeNode(this INodeHandle)** → safely converts `INodeHandle` to a native `Godot.Node`. Only works when the handle is a `GodotNodeHandle`; a null handle throws `ArgumentNullException`, and a non-Godot handle returns null
- **GetNodeFromSnd<TNode>(this ISndEntity, string)** → resolves a node by logical name in the entity's SND node registry and casts to the specified type; an unregistered name throws `InvalidOperationException`, a null entity throws `ArgumentNullException`, a non-Godot handle or type mismatch returns null. Works for the strategy-facing inner `SndEntity` (registry lookup through its `INodeHandle`) and for the `GodotSndEntity` wrapper.

## Design Decisions

### Why GodotSndManager does not own a _Process loop

Entity frame processing is a Core orchestration responsibility. If `GodotSndManager` held its own `_Process` loop iterating entities and calling `ProcessSnd(delta)`, it would duplicate Core's frame processing logic and bypass the formal processing pipeline. Therefore frame processing is uniformly executed by Core's `ISessionManagerFrameDriver.ProcessAllSessions(delta)` via `SceneHost.ProcessAll(delta)`, through `IOrigoFrameDriver.DriveFrame(delta)`. `ProcessSnd` is `internal` — lifecycle orchestration can only be triggered via Core's `ISessionRun` and the batch hook pipeline; external code must not call it through the concrete `GodotSndEntity` type.

### Why GodotSndEntity uses lazy creation for the Core Entity

Core `SndEntity` requires `INodeFactory` injection, and `INodeFactory` needs the GodotSndEntity itself as the parent node. This is a construction ordering problem — GodotSndEntity is created first, then `INodeFactory` is constructed with itself as the parameter, then the Core Entity is created through the factory. Lazy creation resolves this circular dependency.

### Why StableName is independent of Godot Node.Name

If nodes with the same name exist in Godot's scene tree, Godot automatically appends suffixes like `@2`, `@3` to the Name. SND entity lookups depend on stable names and cannot use Godot-modified Names. `StableName` is set at Spawn/Load time and is unaffected by Godot's automatic renaming of `Node.Name`.

### Why RecoverFromMetaList uses a rollback mechanism

If loading 100 entities and the 50th fails, the first 49 created entities are in an incomplete state (AfterLoad hooks may have fired but the scene is incomplete). Rollback releases all of them to prevent residual corrupted entities from contaminating subsequent operations.

### Why DetachFromManager must remove from list before releasing

If the node is directly released during iteration over `_entities`, Godot's node tree changes could cause subsequent iterations to skip entities or double-process. Remove first, release later, ensures safe list iteration.

### Adapter layer entity bridging: Why GodotSndEntity must hand-write forwarding

`GodotSndEntity` is dominated by mechanical forwarding to the wrapped `SndEntity`; the remaining code is engine-specific node/entity logic and infrastructure. Exact line counts change with every contract addition, so the categories below describe responsibility rather than size:

| Category | Notes |
|------|------|
| Pure forwarding boilerplate | `ISndEntity`, `IEntityLifecycle`, and `ISndEntityRawSubscription` members follow the pattern `Entity.Foo(...)` |
| Engine-specific logic | `StableName` ↔ `Node.Name` sync, `Free()` cleanup, `GetNodeFromSnd<TNode>()` Godot node escape, `EnsureEntity()` lazy creation |
| Infrastructure | Field declarations, constructors, guard methods, usings |

#### Why it cannot be extracted to a base class or auto-generated

**C# single inheritance is the fundamental constraint.** `GodotSndEntity` must inherit `Godot.Node` to be mounted in the Godot scene tree. If Core provided an abstract base class `SndEntityBridge`, the Godot adapter could not simultaneously inherit both the base class and `Node`. The same applies to Unity (must inherit `MonoBehaviour`).

Other technical approaches also lack sufficient ROI:

- **Default interface methods (DIMs)**: Require modifying the contract design of core interfaces like `ISndEntity`, adding abstract properties as indirection access points, which contradicts the current ISP decomposition direction. `IEntityLifecycle`'s explicit interface implementation semantics also conflict with DIMs.
- **Source generator auto-forwarding**: Eliminating the hand-written forwarding would require a new Roslyn incremental source generator and its ongoing maintenance burden. Entity bridging accounts for only a small part of total engine adapter effort; the real cost is in the scene host, file system, serialization, and other components.
- **Standalone delegate object** (`SndEntityProxy`): Moving forwarding code from the adapter to a delegate class still requires the adapter to implement `ISndEntity` and forward calls to the delegate object — no boilerplate reduction.

In summary, under the C# single-inheritance constraint, the current hand-written forwarding approach is already optimal and not worth code changes for further optimization.

#### Reference for future adapter layer authors

When a new engine adapter needs to implement its own entity bridge, the following pure forwarding boilerplate can be directly copied (method signatures and implementations are identical, only type names need replacement):

```
ISndEntity:
  SetData / GetData / TryGetData
  GetNode / GetNodeNames
  AddStrategy / RemoveStrategy
  AddActiveStrategy / RemoveActiveStrategy / InvokeStrategy
  MountObserverStrategy / UnmountObserverStrategy (two overload groups)

IEntityLifecycle (explicit interface implementation):
  RecoverForLifecycle / FireAfterSpawnHooks / FireAfterLoadHooks
  FireBeforeSaveHooks(IBeforeSaveContext) / FireBeforeSaveHooks (direct entity tests)
  FireBeforeQuitHooks / FireBeforeDeadHooks
  ReleaseStrategiesOnly / TeardownOnly / TeardownObserverBindings / BuildMetaData

ISndEntityRawSubscription (explicit interface implementation):
  SubscribeDataRaw / UnsubscribeDataRaw
```

The following must be rewritten in each adapter (engine-specific parts):

| Logic | Godot Implementation | Unity Replacement |
|------|-----------|---------------|
| Engine base class | `: Node` | `: MonoBehaviour` |
| Entity cleanup | `Free()` | `Destroy(gameObject)` |
| Name sync | `StableName` / `Node.Name` | Equivalent concept (`gameObject.name`) |
| Node access | `GetNodeFromSnd<TNode>()` returns `Godot.Node` | Returns `UnityEngine.GameObject` / `Component` |
| Node factory | `GodotPackedSceneNodeFactory`, with self as parent | `UnityPrefabNodeFactory`, instantiate under own Transform |
| Lazy creation | `_world.CreateEntity(nodeFactory, ...)` | Same call, but with Unity's `INodeFactory` |

The real adaptation cost is in `ISndSceneHost` (scene entity management), `IFileSystem` (engine file API), `ILogger` (engine log API), `INodeFactory/INodeHandle` (node lifecycle), Bootstrap, and other components.

---

[↑ Back to Origo.GodotAdapter](../README.en.md)
