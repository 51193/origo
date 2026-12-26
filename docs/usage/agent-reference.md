# Agent Reference

> [↑ Back to usage](README.md)

A task-oriented guide for agents working on an Origo game or on the framework.
The canonical public signatures are generated in
[contract-api.md](../generated/contract-api.md); do not copy them into
hand-written documentation again.

## Ground rules

- Read [AGENTS.md](../../AGENTS.md) before changing framework source; the
  repository development loop is mandatory.
- Game code uses public contracts. Do not reach into internal kernel types or
  hand-stitch lifecycle operations that the framework orchestrates.
- Prefer explicit failure over silent fallback. Invalid IDs, missing payloads,
  unknown strategies, and partial saves must surface as exceptions.
- Origo focuses on runtime kernel ownership: define state, scenes, and
  stateless strategies; let Origo own deterministic orchestration, sessions,
  and strict persistence.

## Start a host

The Godot path is `OrigoDefaultEntry` (or a subclass that calls `base._Ready()`
first). The Core path is `OrigoHost.Create` followed by `Bootstrap` and
`DriveFrame` when the host should run.

```csharp
public partial class MyEntry : OrigoDefaultEntry
{
    protected override void ConfigureStrategies(ISndWorldAccess world)
        => world.RegisterStrategy(() => new MyStrategy());

    public override void _Ready()
    {
        AutoDiscoverStrategies = false; // manual registration and discovery are alternatives
        ConfigPath = "res://origo/entry/entry.json";
        base._Ready();
    }
}
```

Use discovery (`AutoDiscoverStrategies`, the default) **or** manual
registration, not both for the same index. Discovery scans every non-skipped
assembly and rejects duplicate indices.

After `base._Ready()`, `Runtime`, `Context`, `ConsoleInput`, and
`ConsoleOutputChannel` are available. The main-menu entry load is deferred and
runs when the frame driver flushes. `_Process` drives
`Runtime.DriveFrame(delta)`; a bootstrap failure makes later frames fail
instead of running a half-initialized runtime.

## Write a strategy

Strategies are stateless and pooled. Use `LifecycleStrategyBase` for entity
behavior and `ObserverStrategyBase` for data observation.

```csharp
[StrategyIndex("game.health")]
public sealed class HealthStrategy : LifecycleStrategyBase
{
    public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx)
    {
        entity.SetData("hp", 100);
    }

    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        if (entity.TryGetData<int>("hp", out var hp) && hp <= 0)
            entity.OwningSession.RequestKillEntity(entity.Name);
    }
}
```

`LifecycleStrategyBase` supplies the ordered lifecycle hooks (`AfterSpawn`,
`AfterLoad`, `AfterAdd`, `Process`, `BeforeRemove`, `BeforeSave`, `BeforeQuit`,
`BeforeDead`), but Core decides when they run.

### Observe data

```csharp
[StrategyIndex("game.hp_watcher")]
[ObserveData("hp")]
public sealed class HpWatcher : ObserverStrategyBase
{
    public override void OnDataChanged(
        ISndEntity entity, IStrategyContext ctx, ISndEntity target,
        string dataKey, TypedData oldValue, TypedData newValue)
    {
        var (found, hp) = newValue.TryGetInt32(out var value)
            ? (true, value)
            : (false, 0);
        if (found && hp <= 0)
            entity.SetData("game.over", true); // the host owns save/load orchestration
    }
}
```

Mount with `MountObserverStrategy(target, observerIndex)`. Observer bindings
are persisted and restored by the framework; do not manually reconnect them in
`AfterLoad`.

### Invoke an active strategy

Active strategies are indexed services separate from passive lifecycle
strategies. Invoke them through `ISndEntity.InvokeStrategy`; see
[Strategy Testing](strategy-testing.md). `ActiveStrategyJsonBase<TInput>`
accepts either a JSON string or a direct `TInput` instance, and structured
success/failure return values use `ActiveStrategyResult` /
`ActiveStrategyResults` (`Ok()`, `Fail(error)`, `IsOk`, `TryGetError`).

```csharp
var result = entity.InvokeStrategy("game.damage_service", new DamageInput(target, 10));
if (ActiveStrategyResults.TryGetError(result, out var error))
    // handle structured failure without throwing
```

## Sessions and persistence

- The foreground session is reached through `entity.OwningSession`; global
  orchestration uses `IOrigoRuntime.SessionManager`.
- Background sessions share `ISessionRun`, so the same strategy and save
  contracts apply.
- A level ID is held by at most one session. Resolve conflicts through the
  documented session API, not by mounting a second session directly.
- Save requests are deferred and complete under the frame loop. Use the
  completion state (`IsPersistenceIdle`, `IsBootstrapCompleted`) when an agent
  must wait for the framework.
- `AfterLoad` is for restoring live state; framework-managed observer and
  session state is restored by the load pipeline.

Full data layout and recovery rules: [Persistence Flow](persistence-flow.md).

## Console

The TCP bridge is loopback-only and has no authentication or encryption. It is
for local debugging and agent automation, never public exposure.

Built-in commands cover entity inspection, data access, strategy invocation,
save-slot operations, and help. The authoritative command list is
[Console Commands](console-commands.md); custom handlers register through
`IOrigoRuntime.RegisterConsoleCommandHandler`.

## Contract surface

Strategy hooks receive a capability-scoped view, not the host facade:

| Hook(s) | Context | Capabilities |
|---|---|---|
| `Process`, `AfterSpawn`, `AfterLoad`, `AfterAdd`, `BeforeRemove`, `BeforeDead`, observer hooks, active `Invoke` | `IStrategyContext` | blackboards, deferred work, progress state machines, read-only archive/content, and template/entity-list resolution |
| `BeforeSave` | `IBeforeSaveContext` | blackboards, deferred work, read-only content; `ISndArchiveFileAccess` archive writes only during the window that created the view; no progress or session state-machine mutation |
| `BeforeQuit` | `IBeforeQuitContext` | blackboards, read-only content/archive; no deferred work, writes, or progress/session state-machine mutation |

A save is written as one consistent snapshot: only `BeforeSave` may write
save-scoped `extra/` files, writes outside the save window that created the
context throw (including a view retained from an earlier save), and the save
workflow installs the snapshot. While a `BeforeSave`/`BeforeQuit` phase is
active, progress and session state-machine containers/machines are readable but
cannot be mutated; the restriction is phase-wide and also covers runtime hooks
invoked from that phase (a spawned entity's `AfterSpawn`, `AddStrategy`/
`AfterAdd`, an active `Invoke`, observer callbacks). Save-time spawns whose
`AfterSpawn` initializes a state machine therefore fail the save by design;
mutate state machines from normal runtime hooks outside save/quit.
Hooks cannot call `Bootstrap`, `Shutdown`, save/load/continue/delete/level-switch,
submit console commands, or write static resources. Persistence and lifecycle
orchestration are host/UI operations on `ISndContext.Persistence`; gameplay
signals the host through a session/progress blackboard or a host-owned request
queue (see [Strategy Lifecycle](strategy-lifecycle.md#host-owned-persistence-and-lifecycle)).

`ISndContext` remains the host/UI facade: `Bootstrap`, `Shutdown`, and the
four companion facets (`State`, `Runtime`, `Persistence`, `Content`). See
[Strategy Lifecycle](strategy-lifecycle.md) for the hook-side contract.

Interface declarations, member signatures, package ownership, and overloads:
[generated contract API](../generated/contract-api.md).

## Verification expectations

- A bug fix needs a real-path regression test; a behavior change updates the
  affected docs and Changelog.
- Run the layer-appropriate tests first, then verification proportionate to
  change scope (`check.sh affected` for routine PRs, `ci.sh` for cross-cutting
  changes or releases).
- Do not claim a UI or gameplay behavior from headless projection alone.
- Do not add public surface for test convenience.
- Framework changes follow the [Review and Pull-Request
  Process](../review-process.md): P1/P2 review findings and their fixes are
  independently blind-audited, delivery uses cohesive thematic pull requests,
  and fixes expand tests around the changed behavior.

See [Strategy Testing](strategy-testing.md), [Strategy Lifecycle](strategy-lifecycle.md),
and [Design Patterns](design-patterns.md) for task-specific guidance.
