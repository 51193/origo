# State Machine

> [↑ Back to usage](README.md)

## Overview

Origo's state machine is a **string-stack** state machine. The stack stores only string identifiers; the specific semantics of Push/Pop are implemented by associated strategy hooks. This keeps the state machine itself lightweight, with all business logic concentrated in strategies.

## Contracts & Strategy Hooks

See [contract-api.md](../generated/contract-api.md) for the canonical signatures of `IStateMachine`, `IStateMachineContainer`, `StateMachineStrategyBase`, `StateMachineStrategyContext`, and `IStateMachineContext`.

- **`IStateMachine`** exposes runtime operations (`Push`, `TryPopRuntime`, `Peek`, `Snapshot`); load replay (`FlushAfterLoad`), deserialization (`RestoreStackWithoutHooks`), and quit teardown (`TryPopOnQuit`) are framework-internal.
- **`StateMachineStrategyBase`** provides four virtual hooks receiving `(StateMachineStrategyContext context, IStateMachineContext ctx)` where `context` carries `MachineKey`, `BeforeTop`, and `AfterTop`:
  - `OnPushRuntime` — runs during a runtime `Push` (rolled back if the hook throws).
  - `OnPushAfterLoad` — replays each loaded stack layer from bottom to top after restore.
  - `OnPopRuntime` — runs when popping at runtime.
  - `OnPopBeforeQuit` — runs when popping during session/progress teardown.

## Usage Examples

### Defining Push/Pop Strategies

```csharp
// Push strategy: logic executed on Push
[StrategyIndex("my_game.menu_push")]
public sealed class MenuPushStrategy : StateMachineStrategyBase
{
    public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
    {
        // context.AfterTop is the new stack top (the just-pushed value)
        if (context.AfterTop == "main_menu")
            ctx.SessionBlackboard?.SetValue("active_menu", context.AfterTop);
    }
}

// Pop strategy: logic executed on Pop
[StrategyIndex("my_game.menu_pop")]
public sealed class MenuPopStrategy : StateMachineStrategyBase
{
    public override void OnPopRuntime(StateMachineStrategyContext context, IStateMachineContext ctx)
    {
        // context.BeforeTop is the stack top before the pop
        var nextMenu = context.AfterTop;
        // Switch to next menu state...
    }
}
```

### Creating and Using a State Machine

```csharp
// Get the state machine container in ProgressRun or SessionRun
var container = sessionRun.SessionStateMachines;

// Create a state machine (returns existing instance if already present)
var sm = container.CreateOrGet(
    machineKey: "main_fsm",
    pushStrategyIndex: "my_game.menu_push",
    popStrategyIndex: "my_game.menu_pop");

// Runtime operations
sm.Push("main_menu");
sm.Push("settings");
sm.TryPopRuntime(out var popped);  // popped == "settings"
```

## Load Recovery (Two-Phase)

```
1. Deserialize → RestoreStackWithoutHooks(stack) (internal, invoked by the framework's load pipeline)
   → Restore stack content; trigger no strategy hooks

2. FlushAfterLoad()
   → Call OnPushAfterLoad for each layer from bottom to top
   → Replay initial state logic
```

The two-phase separation ensures that hook-triggering during stack structure adjustment (which would cause incomplete state) is avoided, and a unified replay happens after the adjustment is complete.

### Push Failure Rollback

`Push` first places the value on top of the stack and then invokes `OnPushRuntime`; if the hook throws, the pushed value is removed, the stack returns to its pre-Push state, and the exception propagates unchanged. A failed Push therefore never leaves the stack changed while the business logic did not run.

## Serialization Format

```json
{
  "machines": [
    {
      "key": "main_fsm",
      "pushIndex": "my_game.menu_push",
      "popIndex": "my_game.menu_pop",
      "stack": ["main_menu", "settings"]
    }
  ]
}
```

## Container Operations

> The first three rows below are `IStateMachineContainer` interface methods; `FlushAllAfterLoad`, `PopAllRuntime`, and `PopAllOnQuit` are internal methods of the concrete `StateMachineContainer` class (non-interface).

| Operation | Description | Source |
|-----------|-------------|--------|
| `CreateOrGet(key, pushIdx, popIdx)` | Create or get (throws if index differs) | Interface |
| `TryGet(key)` | Look up an existing state machine | Interface |
| `Remove(key)` | Remove and Dispose | Interface |
| `Clear()` | Release all state machines | Interface |
| `FlushAllAfterLoad()` | Replay all machines in insertion order | Implementation |
| `PopAllRuntime()` | Pop each machine empty in insertion order | Implementation |
| `PopAllOnQuit()` | Exit flow: pop each machine empty in insertion order | Implementation |

## Comparison with Entity Strategies

| Trait | Entity Strategy (LifecycleStrategyBase) | State Machine Strategy (StateMachineStrategyBase) |
|-------|------|------|
| Mount location | Entity (SndEntity) | State machine (StackStateMachine) |
| Data access | `entity.SetData/TryGetData` | `ctx.SessionBlackboard` |
| Lifecycle | Spawn-to-Dead strategy hooks | Push/Pop stack hooks |
| Applicable scenario | Entity behavior (movement, health, rendering) | Flow control (menu stack, level switching) |

## Related Documents

- [SND Entity Model](snd-entity-model.md) — Entity strategies
- [Session Model](session-model.md) — Session-level state machines

---
[↑ Back to usage](README.md)
