# Strategy Testing

> [↑ Back to usage](README.md)
> [↔ Related Tests: Strategy Testing Framework](../Origo.Core.Tests/README.md)

## Overview

External package consumers should install the published [`Origo.Testing`](../Origo.Testing/README.md)
package (`OrigoTestHost`, `OrigoTestHostBuilder`, `InMemoryFileSystem`, `TestLogger`,
`TestConsoleInput`, and `TestConsoleOutput`) to run deterministic, disk-free strategy,
persistence, template, and console tests strictly through the public shell API.

Within this repository, `StrategyTestScenario` (`Origo.Core.Tests/TestSupport`) is an
additional internal white-box facility for testing single-strategy lifecycle hooks in
isolation without starting a full runtime.

## EntityStrategy Testing

Used for testing passive strategies that inherit from `LifecycleStrategyBase` (with Process and lifecycle hooks).

Each scenario runs in three phases: configure, simulate, and inspect.

### Phase 1: Configure

```csharp
var harness = StrategyTestScenario
    .For<HealthStrategy>("core.health")  // Strategy type + index
    .WithEntityName("player")
    .WithData("hp", 100)
    .WithData("max_hp", 100)
    .WithSystemConfig("difficulty", "hard")
    .Build();  // Creates Harness (auto-fires AfterSpawn)
```

Configuration methods:

| Method | Description |
|--------|-------------|
| `WithEntityName(string)` | Set entity name (default `__test_entity__`) |
| `WithData<TValue>(key, value)` | Inject initial data into the entity |
| `WithSystemConfig<TValue>(key, value)` | Write configuration to the system blackboard |
| `WithProgressConfig<TValue>(key, value)` | Write configuration to the progress blackboard |
| `WithSessionConfig<TValue>(key, value)` | Write configuration to the session blackboard |
| `WithTemplate(key, SndMetaData)` | Register a template |

### Phase 2: Simulate

```csharp
harness.RunFrame();          // 1 frame (Process + flush deferred actions)
harness.RunFrames(60);       // 60 frames
harness.TriggerAfterLoad();  // Manually trigger lifecycle hooks
harness.TriggerBeforeSave();
harness.TriggerBeforeQuit();
```

Hook trigger methods: `TriggerAfterSpawn` / `TriggerAfterLoad` / `TriggerAfterAdd` / `TriggerBeforeRemove` / `TriggerBeforeSave` / `TriggerBeforeQuit` / `TriggerBeforeDead`

`TriggerBeforeSave` opens and closes a pass-scoped archive write window equivalent to the production save workflow (each pass binds its `IBeforeSaveContext` to a distinct window id): `ctx.ArchiveFiles` writes succeed inside the hook that received the view and throw both after it returns and during later `TriggerBeforeSave` passes, so a test cannot accidentally rely on writes outside `BeforeSave` or on a stale retained view.

### Phase 3: Inspect

```csharp
// Data access
int hp = harness.GetEntityData<int>("hp");
bool found = harness.TryGetEntityData<int>("lives", out var lives);

// Blackboard access
bool hasDifficulty = harness.SystemBlackboard.TryGet<string>("difficulty", out var difficulty);
bool hasScore = harness.SessionBlackboard.TryGet<int>("score", out var score);

// Side-effect inspection
harness.DeferredActionCount;      // Number of deferred actions executed

// Persistence orchestration (save/load/switch/delete) is host-only; the
// strategy harness records no persistence requests. See
// [Host-Owned Persistence and Lifecycle](strategy-lifecycle.md#host-owned-persistence-and-lifecycle).
```

## ActiveStrategy Testing

Used for testing active strategies that inherit from `ActiveStrategyBase` (only `Invoke` method, no lifecycle hooks).

### Configure & Execute

```csharp
var harness = StrategyTestScenario
    .ForActive<GenerateFoodKeyStrategy>("food.generate_key")
    .WithData("food.registry", "[]")
    .WithData("food.next_id", 1)
    .WithSessionConfig("seed", 42)
    .Build();

// Invoke the strategy, with optional input
var key = harness.Invoke() as string;
// Or with an input parameter
var result = harness.Invoke("some_input");

// Inspect entity data changes
var nextId = harness.GetEntityData<int>("food.next_id");
Assert.Equal(2, nextId);

// Invoke via entity's InvokeStrategy method (ensures delegation chain is correct)
var key2 = harness.InvokeViaEntity();
```

### Differences from EntityStrategy Harness

| Capability | `For<T>` Harness | `ForActive<T>` Harness |
|------------|-----------------|----------------------|
| `Invoke(object?)` | ❌ None | ✅ Core method |
| `InvokeViaEntity()` | ❌ None | ✅ Delegation verification |
| `RunFrame` / `RunFrames` | ✅ | ❌ None (ActiveStrategy does not participate in frame updates) |
| `TriggerAfterSpawn` etc. hooks | ✅ | ❌ None |
| `FlushDeferredActions()` | (Auto in RunFrame) | ✅ Manual call |
| Blackboard/side-effects/templates | ✅ | ✅ |
| Auto-fire AfterSpawn | ✅ (in Build) | ❌ (ActiveStrategy has no such hook) |

### Complete Examples

#### Active Invocation Strategy

```csharp
[Test]
public void GenerateFoodKey_Invoke_ReturnsUniqueKey()
{
    var harness = StrategyTestScenario
        .ForActive<GenerateFoodKeyStrategy>("food.generate_key")
        .WithData("food.registry", "[]")
        .WithData("food.next_id", 1)
        .Build();

    var key = harness.Invoke() as string;

    Assert.That(key, Does.StartWith("Food_"));
    Assert.That(harness.GetEntityData<int>("food.next_id"), Is.EqualTo(2));
}
```

#### Strategy with Input Parameter

```csharp
[Test]
public void DamageCalc_Invoke_AppliesModifier()
{
    var harness = StrategyTestScenario
        .ForActive<DamageCalcStrategy>("combat.damage_calc")
        .WithData("base_damage", 50)
        .Build();

    var result = harness.Invoke(1.5f);  // Pass multiplier

    Assert.That(result, Is.EqualTo(75.0f));
}
```

#### Business Deferred Action Tracking

```csharp
[Test]
public void DeferredStrategy_EnqueuesAction()
{
    var harness = StrategyTestScenario
        .ForActive<DeferredProbeStrategy>("system.deferred_probe")
        .Build();

    harness.Invoke();
    harness.FlushDeferredActions();

    Assert.That(harness.DeferredActionCount, Is.EqualTo(1));
}
```

#### Template Cloning

```csharp
[Test]
public void TemplateStrategy_ClonesRegisteredTemplate()
{
    var template = new SndMetaData { Name = "base_enemy", ... };

    var harness = StrategyTestScenario
        .ForActive<EnemyFactoryStrategy>("factory.enemy")
        .WithTemplate("enemy_template", template)
        .Build();

    var enemyName = harness.Invoke() as string;

    Assert.That(enemyName, Is.Not.EqualTo("base_enemy"));
}
```

## Complete Example (EntityStrategy)

### Damage Strategy Test

```csharp
[Test]
public void DamageStrategy_ReducesHp_EachFrame()
{
    var harness = StrategyTestScenario
        .For<DamageTickStrategy>("core.damage_tick")
        .WithData("hp", 100f)
        .Build();

    harness.RunFrame();

    var hp = harness.GetEntityData<float>("hp");
    Assert.That(hp, Is.LessThan(100f));
}
```

> **Persistence is host-only.** Strategies cannot request a save/load/switch;
> those calls live on `ISndContext.Persistence`. Use `GameplaySimulationHarness`
> or `OrigoHost` for host-side persistence tests, not the strategy harness.

## Limitations

### Supported Capabilities

- Entity data read/write (SetData / GetData / TryGetData)
- Three-level blackboard access (System / Progress / Session)
- EntityStrategy: the full strategy lifecycle hooks + Process frame update
- ActiveStrategy: Invoke invocation + delegation verification via entity InvokeStrategy
- Deferred actions (BusinessDeferred)
- Template registration
- No persistence orchestration (save/load/switch/delete); those are host/UI
  operations and are covered by `GameplaySimulationHarness` / `OrigoHost` tests

### Unsupported Capabilities

- Entity node access (`GetNode`) — test entities do not support nodes
- Background session creation — requires full `SndContext` integration tests
- Multi-entity interaction — each Harness corresponds to one entity
- Engine-type operations — e.g., position calculation with `Vector2` (requires Godot converter registration)

## Related Documents

- [SND Entity Model](snd-entity-model.md) — Strategy writing
- [Agent Reference](agent-reference.md) — Task-oriented runtime guidance and generated API link

---
[↑ Back to usage](README.md)
