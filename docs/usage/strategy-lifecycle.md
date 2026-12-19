# Strategy Lifecycle

> [↑ Back to usage](README.md)

## Three Closed-Loop Pairs + One Special Hook

Strategy lifecycle hooks use a **paired closed-loop** design, similar to the RAII pattern. Each pair of hooks manages resource acquisition and release for a specific scope. **Resources acquired in one hook must be released in its corresponding paired hook.**

| Closed Loop | Acquisition Hook | Release Hook | Scope | Typical Resources |
|-------------|-----------------|-------------|-------|-------------------|
| **Game logic loop** | `AfterSpawn` | `BeforeDead` | The entity's entire game lifecycle (creation→death) | Manager register/unregister, global event broadcasting, world-level stats |
| **Runtime resource loop** | `AfterLoad` | `BeforeQuit` | One runtime session (load→quit/switch save) | Input capture, audio channels, mouse visibility, subscription to runtime managers |
| **Strategy-level loop** | `AfterAdd` | `BeforeRemove` | During strategy attachment (dynamic addition→removal) | Strategy-specific temporary data fields, exclusive references |
| **(Special)** | `BeforeSave` | No pair | Triggered at save time | Engine state→Data deferred sync |

## Hook Context Views

Each hook receives only the capabilities its phase owns. Persistence and
lifecycle orchestration (`Bootstrap`, `Shutdown`, save, load/continue, delete,
level switch/swap, console submission, static resource writes) stays on
`ISndContext` for host/UI code and is not available to strategies.

| Hook(s) | Context | Save-file writes | Save request | Progress state machines |
|---|---|---|---|---|
| `Process`, `AfterSpawn`, `AfterLoad`, `AfterAdd`, `BeforeRemove`, `BeforeDead`, observer hooks, active `Invoke` | `IStrategyContext` | no | no | yes |
| `BeforeSave` | `IBeforeSaveContext` | yes (`ISndArchiveFileAccess`, save-scoped `extra/`) | no | no |
| `BeforeQuit` | `IBeforeQuitContext` | no (read-only) | no | no |

All three extend `IStrategyHookContext`, exposing
`SystemBlackboard`/`ProgressBlackboard` and `Content` (read-only files,
`HasTemplate`, `CloneTemplate`/`TryCloneTemplate`, and template/entity-list
resolution); `IStrategyContext` and `IBeforeSaveContext` additionally inherit
`ISndDeferredActions` (`EnqueueBusinessDeferred`, `IsPersistenceIdle`), while
`IBeforeQuitContext` intentionally omits deferred scheduling. `ArchiveFiles` is
`ISndArchiveReadAccess` except in `BeforeSave`, where it is the writable
`ISndArchiveFileAccess` derived from it. A save is written as one consistent
snapshot: `BeforeSave` is the only write window, and the save workflow installs
the snapshot (rolling back `extra/` mutations automatically if a later hook or
pre-commit write fails). Writes are accepted only during the save window that
created the `IBeforeSaveContext`; a view retained from an earlier save is
rejected, so it can neither mutate `current/` after its snapshot nor write into
a later save. Reads stay available. Queue business work for other side effects,
but perform archive writes synchronously inside `BeforeSave`.
Save/load/switch/delete/continue are never exposed by a hook view; gameplay
signals the host, which owns the orchestration.

The hook parameter is phase-scoped, and the runtime view is also phase-checked:
while a `BeforeSave` or `BeforeQuit` phase is active, mutating a progress or
session state-machine container or machine throws while reads remain
available. The restriction is phase-wide: a runtime hook invoked from a
save/quit hook is covered too — for example a spawned entity's `AfterSpawn`,
`AddStrategy`/`AfterAdd`, an active `Invoke`, or observer callbacks. Save/quit
must not drive game logic, so a `BeforeSave` hook that spawns an entity whose
`AfterSpawn` initializes a state machine fails the save intentionally. Mutate
state machines only from normal runtime hooks outside save/quit; state-machine
`OnPopBeforeQuit` hooks run under the same quit guard.

### Host-Owned Persistence and Lifecycle

Persistence/lifecycle entry points are called on the host/UI `ISndContext`
([`OrigoHost.Context`](../Origo.Core/README.md) or
`OrigoDefaultEntry.Context`). Queued operations execute on the next frame;
synchronous operations run and throw at the call site:

| Operation | Host API | Execution |
|---|---|---|
| Save | `Persistence.Save.RequestSaveGame` / `RequestSaveGameAuto` | queued |
| Load | `Persistence.Save.RequestLoadGame` | queued |
| Continue | `Persistence.Save.SetContinueTarget` then `Persistence.Lifecycle.RequestContinueGame` | synchronous then queued |
| Initial / main-menu entry | `Persistence.Lifecycle.RequestLoadInitialSave` / `RequestLoadMainMenuEntrySave` | queued |
| Delete a slot | `Persistence.Save.DeleteSave` | synchronous |
| Foreground switch | `Persistence.Save.RequestSwitchForegroundLevel` / `RequestSwapForegroundLevel` | queued |
| Save listing | `Persistence.Save.ListSaves` / `ListSavesWithMetaData` | synchronous |

After enqueueing, advance the frame and observe `IsPersistenceIdle` or
`GetPendingPersistenceRequestCount`; asynchronous errors surface from the
frame, while `DeleteSave`, `SetContinueTarget`, and the list methods throw
immediately. The Evolution Demo is the reference host: `DemoUi.saveload.cs`
drives load/save/continue/delete, `DemoUi.cs` drives foreground box switching
and autosave, and `DemoSmokeRunner.cs` drives the headless switch check.

Game logic that must request a save or a transition signals the host instead of
calling a persistence API. A session/entity/progress blackboard request read by
the host is the simplest pattern:

```csharp
// Runtime hook: publish intent, do not call persistence.
entity.OwningSession.SessionBlackboard.SetValue("game.request.level", "forest_02");

// Host/UI: apply at a frame boundary and clear the request.
var session = host.Runtime.SessionManager.ForegroundSession;
if (session is not null
    && session.SessionBlackboard.TryGet<string>("game.request.level")
        is { found: true, value: { Length: > 0 } target })
{
    session.SessionBlackboard.SetValue("game.request.level", string.Empty);
    host.Context.Persistence.Save.RequestSwitchForegroundLevel(target);
}
```

Blackboards and entity data are serialized, so use a host-owned in-memory
request queue for transient requests (for example save-on-death) that must not
survive a save or must outlive the requesting entity. The host owns save
policy, save slots, loading screens, and pause; the same signal-and-apply
pattern covers save, load, and switch.

## Design Principles

### 1. Closed Loops Must Be Paired

Runtime non-persistent resources acquired in `AfterLoad` must be released in `BeforeQuit`. Do not rely on `BeforeRemove` — strategies are not necessarily removed on exit.

```csharp
// ✅ Correct: AfterLoad ↔ BeforeQuit paired (runtime non-persistent resources)
public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
{
    entity.OwningSession.FindByName("InputRouter")?.InvokeStrategy("input.capture_begin", entity.Name);
}

public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
{
    entity.OwningSession.FindByName("InputRouter")?.InvokeStrategy("input.capture_end", entity.Name);
}
```

```csharp
// ❌ Wrong: Acquired in AfterLoad, released in BeforeRemove (loop mismatch)
public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
{
    entity.OwningSession.FindByName("InputRouter")?.InvokeStrategy("input.capture_begin", entity.Name);
}

public override void BeforeRemove(ISndEntity entity, IStrategyContext ctx)
{
    entity.OwningSession.FindByName("InputRouter")?.InvokeStrategy("input.capture_end", entity.Name); // BeforeRemove is not fired on exit
}
```

### 2. Different Loops Are Not Equivalent

- `AfterSpawn` fires only once when the entity is **first created**
- `AfterLoad` fires every time the entity is **recovered from a save**

Entities registered to a manager in `AfterSpawn` do not need to re-register when recovered from a save (the save already contains the manager's state).

```csharp
// Game logic loop: register with global manager (only on first creation)
public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
{
    var mgr = entity.OwningSession.FindByName("FoodManager");
    mgr.InvokeStrategy("food.register", entity.Name);
}

public override void BeforeDead(ISndEntity entity, IStrategyContext ctx)
{
    var mgr = entity.OwningSession.FindByName("FoodManager");
    mgr.InvokeStrategy("food.unregister", entity.Name);
}
```

### 3. AfterLoad Should Not Do Business Initialization

After save recovery, all of the entity's Data is already in the correct persisted state. `AfterLoad` should only restore **runtime non-persistent resources** (such as registering with runtime managers, rebuilding runtime caches, etc.); it should not reset business flows or restart logic. Data observation is handled by observer strategies, whose bindings are persisted with saves and auto-restored on load; no need to rebuild in `AfterLoad`.

```csharp
// ✅ Correct: AfterLoad only restores runtime non-persistent resources (e.g., registering with runtime managers)
public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
{
    entity.OwningSession.FindByName("CombatManager")?.InvokeStrategy("combat.register", entity.Name);
}

// ❌ Wrong: AfterLoad resets business state (Data already has the correct value)
public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
{
    entity.SetData("hp", 100);  // Overwrites the correct value from the save
}
```

### 4. BeforeQuit Can Safely Access Session Resources

During `BeforeQuit` execution, `entity.OwningSession`'s entity operations (`FindByName`/`GetEntities`) and `entity.OwningSession.SessionBlackboard` are guaranteed to be accessible. The framework's Dispose flow uses a two-phase flag to ensure session resources are only marked as disposed after all BeforeQuit hooks have completed.

Even if a BeforeQuit hook throws an exception, the framework ensures — via `try/finally` — that entity cleanup and scene container clearing always complete, leaving no residual entities that could cause infinite error loops.

```csharp
// ✅ Safe: Accessing session resources in BeforeQuit
public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
{
    var session = entity.OwningSession;

    var mgr = session.FindByName("MyManager");
    mgr?.InvokeStrategy("my.unregister", entity.Name);
}
```

> Note: Data observation is handled by observer strategies, whose bindings are auto-unmounted by the framework on entity exit/death (firing `OnUnmounted`). There is no need to manually unsubscribe in BeforeQuit. BeforeQuit is only for releasing runtime resources outside observer strategies (e.g., unregistering from external managers).

### 5. BeforeSave for Deferred Sync

For engine-managed state (such as `Node3D.GlobalTransform`), there is no need to write to entity Data every frame. Sync once at `BeforeSave` time to reduce unnecessary data write overhead.

> Creating or destroying sessions is forbidden while BeforeSave hooks run: the save coordinator snapshots the session topology and session set before invoking hooks, so `ISessionManager.CreateBackgroundSession` / `DestroySession` throw `InvalidOperationException`, preventing incomplete saves or topology/payload mismatches.

```csharp
public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
{
    var node = entity.GetNode("root").GetNativeNode();
    if (node is Node3D node3d)
        entity.SetData("transform", node3d.GlobalTransform);
}
```

## Strategy-Level Closed Loop: Dynamic Strategy Resource Management

Dynamically added/removed strategies (such as action strategies) use `AfterAdd` / `BeforeRemove` to manage strategy-specific temporary data:

```csharp
[StrategyIndex("game.action.move_to")]
public sealed class MoveToActionStrategy : LifecycleStrategyBase
{
    public override void AfterAdd(ISndEntity entity, IStrategyContext ctx)
    {
        entity.SetData("action.progress", 0f);
    }

    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        // Execute movement logic...
    }

    public override void BeforeRemove(ISndEntity entity, IStrategyContext ctx)
    {
        entity.SetData("action.progress", -1f);
    }
}
```

## Complete Closed-Loop Example

```csharp
[StrategyIndex("game.character.core")]
public sealed class CharacterCoreStrategy : LifecycleStrategyBase
{
    // Game logic loop: register/unregister with manager (AfterSpawn ↔ BeforeDead paired)
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        entity.OwningSession.FindByName("CharacterManager")?.InvokeStrategy("character.register", entity.Name);

        // Observation loop: mount hp observer strategy (bindings persist with saves, auto-restore on load, auto-unmount on death)
        entity.MountObserverStrategy(entity, "game.character.hp_death");
    }

    public override void BeforeDead(ISndEntity entity, IStrategyContext ctx)
    {
        entity.OwningSession.FindByName("CharacterManager")?.InvokeStrategy("character.unregister", entity.Name);
    }
}

// Observer strategy: mark death when hp reaches zero
[StrategyIndex("game.character.hp_death")]
[ObserveData("hp")]
public sealed class HpDeathObserver : ObserverStrategyBase
{
    public override void OnDataChanged(ISndEntity entity, IStrategyContext ctx,
        ISndEntity target, string dataKey,
        TypedData oldValue, TypedData newValue)
    {
        if (newValue.TryGetInt32(out var hp) && hp <= 0)
            entity.SetData("is_dead", true);
    }
}
```

The lifecycle example above omits the special `BeforeSave` hook that syncs engine state on save; its code and rationale live in [BeforeSave for Deferred Sync](#5-beforesave-for-deferred-sync).

## Common Mistakes

| Mistake | Consequence | Correct Approach |
|---------|------------|-----------------|
| Manually subscribe/unsubscribe data changes in lifecycle hooks | Disconnected from save persistence & load recovery; prone to leaks | Use observer strategies (`ObserverStrategyBase`); bindings auto-persist and auto-unmount |
| Initialize runtime resources in `AfterSpawn` | Resources not established when recovering from a save | Initialize runtime resources in `AfterLoad` |
| Reset Data values in `AfterLoad` | Overwrites the correct persisted state from the save | `AfterLoad` only restores non-persistent resources |
| Sync engine state to Data every frame | Unnecessary write overhead | Use `BeforeSave` for deferred sync |
| Mix acquisition/release from different loops | Resource leaks or exceptions | Strictly pair acquisition/release hooks from the same loop |

---

## Next Document

- [Design Patterns](design-patterns.md) — Common design patterns for the strategy system
- [SND Entity Model](snd-entity-model.md) — Model fundamentals

---
[↑ Back to usage](README.md)
