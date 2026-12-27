# SND Entity Model

> [↑ Back to usage](README.md)

## Model

```
Strategy + Node + Data
```

The SND model decomposes game entities into three orthogonal dimensions:

| Dimension | Purpose | Storage Location | Mutability |
|-----------|---------|-----------------|------------|
| **Strategy** | Behavioral logic | Strategy pool (globally reused) | Immutable (shared statelessly) |
| **Node** | Presentation-layer mapping | Engine scene tree | Engine-managed |
| **Data** | Mutable state | SndDataManager (TypedData) | Mutable (single authoritative source) |

## Strategy System

### Base Classes

```
BaseStrategy (abstract, base class for all strategies)
├── LifecycleStrategyBase     → full entity lifecycle hooks
├── ActiveStrategyBase     → Invoke(entity, ctx, input)
├── ObserverStrategyBase   → OnMounted / OnDataChanged / OnUnmounted
└── StateMachineStrategyBase → state machine hooks
```

### Observer Strategies

`ObserverStrategyBase` is a first-class citizen in the SND strategy hierarchy, on par with `LifecycleStrategyBase` and `ActiveStrategyBase`. Observer strategies respond to data changes and binding lifecycles; the framework automatically manages wiring persistence.

Three virtual methods:

| Hook | Trigger | Typical Use |
|------|---------|------------|
| `OnMounted(entity, ctx, target)` | Binding established (mount / load recovery) | Initialize derived state from current data |
| `OnDataChanged(entity, ctx, target, dataKey, oldValue, newValue)` | Observed data changes | Reactive logic (e.g., intent status changes) |
| `OnUnmounted(entity, ctx, target)` | Binding terminated (explicit unmount / target death / observer exit) | Clean up state |

Declare keys to observe:

```csharp
[StrategyIndex("character.intent_watcher")]
[ObserveData("character.intent_status")]
public sealed class IntentWatcher : ObserverStrategyBase
{
    public override void OnDataChanged(ISndEntity entity, IStrategyContext ctx,
        ISndEntity target, string dataKey,
        TypedData oldValue, TypedData newValue)
    {
        if (newValue.TryGetString(out var status) && status is "completed" or "failed")
            entity.SetData("character.intent", "");
    }
}
```

Mounting and unmounting:

```csharp
// EntityStrategy establishes self-observation in AfterSpawn
entity.MountObserverStrategy(entity, "character.intent_watcher");

// Query whether an observer binding is currently mounted
bool watching = entity.HasObserverStrategy(entity, "character.intent_watcher");

// Unmount in BeforeDead
entity.UnmountObserverStrategy(entity, "character.intent_watcher");
```

- Observation strategies are mounted via `MountObserverStrategy(target, strategyIndex)` and queried via `HasObserverStrategy(target, strategyIndex)`
- `entity` = observer entity, `target` = observed entity; both are the same entity for self-observation
- `observer_indices` in entity metadata/templates are mounted automatically on spawn (`Spawn` / `SpawnMany`) as well as restored on load
- Self-observation and cross-entity observation use the same mount API and the same binding topology format
- Like Data/Strategy, Observer bindings are persisted on save and auto-restored on load
### Entity Strategy Lifecycle Hooks

Hooks listed in execution order:

| Hook | Trigger | Typical Use |
|------|---------|------------|
| `AfterSpawn(entity, ctx)` | After new entity creation (uniformly fired by `SndEntityFactory.Spawn` / `SpawnMany`) | Initialize properties (hp, position, etc.) |
| `AfterLoad(entity, ctx)` | After recovering from a save (batch RecoverFromMetaList does not fire; fired uniformly by upper layer) | Re-register events, etc., after recovery |
| `AfterAdd(entity, ctx)` | Strategy dynamically added to entity | Add state logic dynamically |
| `Process(entity, delta, ctx)` | Every frame | Continuous logic (movement, timers, etc.) |
| `BeforeRemove(entity, ctx)` | Before strategy is removed | Clean up subscriptions/resources |
| `BeforeSave(entity, ctx)` | Before saving for serialization | Flush pending write data |
| `BeforeQuit(entity, ctx)` | Entity normal exit | Release runtime resources; persistence orchestration is host/UI-only |
| `BeforeDead(entity, ctx)` | Before entity destruction (batch RemoveAllEntities does not fire; fired uniformly by upper layer) | Death effects, drops, etc. |

### Writing Strategies

```csharp
[StrategyIndex("my_game.damage_tick")]
public sealed class DamageTickStrategy : LifecycleStrategyBase
{
    public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
    {
        if (!entity.TryGetData<float>("hp", out var hp)) return;

        entity.SetData("hp", hp - 5f * (float)delta);

        if (hp <= 0)
            entity.SetData("game.player_died", true); // the host owns save orchestration
    }
}
```

### Strategy Pool Rules

- **Statelessness enforcement**: Strategy classes must not declare instance fields or writable properties (validated via reflection at registration)
- **Registration**: `[StrategyIndex("xxx.yyy")]` attribute + assembly scanning
- **Index naming**: Dot-separated namespace + lowercase snake_case segments (e.g., `core.player.health`)
- **Ordering constraints**: `Before` / `After` type attributes declare the lifecycle partial order; the frozen complete registry determines execution order.
- **Reference counting**: When the same strategy is referenced by multiple entities, count increments; only recycled when all are released


### JSON contract for active strategies (ActiveStrategyJsonBase)

Active strategies (`ActiveStrategyBase`) exchange JSON payloads with callers through the
raw `InvokeStrategy(string strategyIndex, object? input = null)` method; callers serialize the
input and deserialize the result. **Return values must be valid JSON** when the caller
deserializes them; a bare string (e.g. `"ok"`) is not JSON, so the caller must handle it
explicitly. Prefer
inheriting `ActiveStrategyJsonBase<TInput>` — the base class owns input deserialization and
output serialization, and subclasses implement strongly-typed `Execute` returning plain
objects (strings / bool / POCOs):

```csharp
[StrategyIndex("shop.buy")]
public sealed class ShopBuyStrategy : ActiveStrategyJsonBase<int?>
{
    protected override object? Execute(ISndEntity entity, IStrategyContext ctx, int? slot)
    {
        if (slot is null || slot < 0)
            return ActiveStrategyResults.Err("Invalid request");
        // ...
        return ActiveStrategyResults.Ok();
    }
}
```

See `ActiveStrategyResults` for the success/error conventions (`Ok()` / `Err(message)`,
error messages prefixed with `err:`). When the input is not valid JSON, the base class
does not throw: it returns the explicit error result `"err:Invalid request"`. This is the
strategy service boundary's explicit-failure protocol, so callers always observe the
failure.

### Entity identity comparison

The `ISndEntity` a strategy receives and the entities returned by
`ISessionRun.GetEntities()` should be compared by owning session and entity name
(guarding the unbound case where owning session is unavailable) rather than
relying solely on `ReferenceEquals`.

> Unique entity names within a session are enforced by the framework (spawn and load
> orchestration validate before creating); `FindByName`, observer topology, and save
> recovery all key on names.

### Forbidden Actions in Strategies

- Holding `IDisposable` fields or unmanaged resources
- Caching cross-frame mutable context objects
- Declaring instance fields to store runtime data (should be stored in entity Data)

## Entity Data

### TypedData

`readonly partial struct`, achieving value-type inline storage via discriminated union. At compile time, the Source Generator emits strongly-typed accessors for registered types.

```csharp
public readonly partial struct TypedData : IEquatable<TypedData>
{
    internal byte _kind;          // 0=Null, 1=Byte, ..., 5=Int32, ..., 128+=Adapter
    internal InlineBits16 _inline; // Unmanaged value types ≤ 16 bytes use inline storage
    internal object? _ref;        // Reference types or > 16-byte value types fallback

    public Type DataType { get; }    // e.g., typeof(int)
    public bool IsNull { get; }

    // Strongly-typed accessors generated by Source Generator
    public bool TryGetInt32(out int value);
    public bool TryGetSingle(out float value);
    public bool TryGetString(out string? value);
    // ... one TryGetXxx per registered type
}
```

- **On write**: Generic `SetData<T>` inline-writes registered unmanaged value types ≤ 16 bytes directly into `_inline` via `TypedDataFactory<T>.Create(value)` (both Home primitives and Adapter types such as `Vector3`/`Color`/`Quaternion`), with zero boxing and zero heap allocation; larger value types and reference types store in `_ref`
- **On read**: `TypedDataFactory<T>.TryExtract(td, out var value)` dispatches by discriminant; registered types use direct field reading or Kind checks, unregistered types fall back to `is T`
- **On serialization**: The internal boxing accessor is used only at the serialization boundary; `TypedDataConverter` converts types to strings and maps bidirectionally via `TypeStringMapping`. The public `TypedData` surface intentionally exposes typed accessors (`TryGetInt32`, `TryGetString`, ...) instead of a boxing `Data` property, so consumer code should use `TryGetData<T>`/typed conversions.
- **Multi-adapter support**: GodotAdapter registers its engine types via `[assembly: SndInlineTypes(startKind: 128, ...)]`; the runtime resolves Kind values through the `TypedDataLayeredRegistry` delegate chain. `TypedDataTypeMap.GetKindForType(typeof(Vector3))` returns a deterministic registered Kind, avoiding `is T` pattern matching
- **Unregistered types**: Fall back to the `_ref` path (kind=`TypedData.UnregisteredKind`), with performance equivalent to the class-based approach

### Safe Reading

```csharp
// Safe reads use TryGetData<T>; check the return value before using the out parameter (strong assertion via GetData<T>)
if (entity.TryGetData<int>("hp", out var hp)) { /* use hp */ }

// Read the declared numeric type directly.
if (entity.TryGetData<float>("speed", out var speed)) { /* use speed */ }
```

### Structured Persistent Models (`[SndDataModel]`)

For structured entity or blackboard state (records with nested models, enums, `ImmutableArray<T>`, or `ImmutableDictionary<string, T>`), mark a `sealed partial record` or `readonly partial record struct` with `[SndDataModel("...")]`:

```csharp
[SndDataModel("my_game.weapon_slot")]
public sealed partial record WeaponSlotData(string WeaponId, int Level, bool Evolved);

[SndDataModel("my_game.arsenal")]
public sealed partial record ArsenalData(ImmutableArray<WeaponSlotData> Weapons);
```

Register generated models during host startup (`OrigoHostOptions.ConfigureStartupRegistry` or `OrigoDefaultEntry.ConfigureStartupRegistry`):

```csharp
SndDataModelRegistration.RegisterFromAssembly(
    typeof(ArsenalData).Assembly,
    typeMapping,
    converterRegistry);
```

The source generator validates deep immutability at compile time (`ORIGOSG010`–`ORIGOSG015`), emits value-equality overrides for immutable collection members so `SetData` observer deduplication works by content, and emits deterministic `DataSourceConverter<T>` implementations over `DataSourceNode` without hand-written JSON or converter boilerplate.

### Data Observation

Data changes are responded to via `ObserverStrategyBase`'s `OnDataChanged` callback:

```csharp
[StrategyIndex("my_game.hp_watcher")]
[ObserveData("hp")]
public sealed class HpWatcher : ObserverStrategyBase
{
    public override void OnDataChanged(ISndEntity entity, IStrategyContext ctx,
        ISndEntity target, string dataKey,
        TypedData oldValue, TypedData newValue)
    {
        if (newValue.TryGetInt32(out var hp) && hp <= 0)
            entity.SetData("game.entity_died", true); // the host owns save orchestration
    }
}
```

After mounting the observer strategy, the framework auto-manages wiring and persistence:

```csharp
// Mount in EntityStrategy's AfterSpawn
entity.MountObserverStrategy(entity, "my_game.hp_watcher");
```

Observer binding relationships are persisted into save files via the `StrategyMetaData.ObserverIndices` field and auto-restored on load; no need to manually re-mount in AfterLoad.

## Strategy Execution Order

Declare index arrays with `Before` / `After` on `StrategyIndexAttribute`:

```csharp
[StrategyIndex("game.perception", Before = new[] { "game.scheduling" })]
[StrategyIndex("game.scheduling", Before = new[] { "game.action" })]
```

Each attribute belongs to its respective strategy type. A complete registry A → B → C still places A before C when an entity mounts only A/C; constraints do not require targets to be mounted. Topological candidates use index `StringComparer.Ordinal`, making registration, mount and load input order irrelevant. Process, AfterSpawn, AfterLoad, BeforeSave, BeforeQuit and BeforeDead run in the same direction; AfterAdd / BeforeRemove operate on the current strategy only.

Registration must finish during startup. Bootstrap seals after discovery and public startup workflows seal before execution. Direct entity use seals before the first nonempty lifecycle recovery or dynamic mount. Unknown indices, non-lifecycle references, blank/null declarations, self references and cycles fail explicitly, with an actual cycle path. Saves retain mounted indices; recovery sorts with the frozen relationships.

> **Ordering boundary**: The ordinal rule above describes topological candidate selection over the complete registry; it does not mean that any two unrelated mounted strategies keep ordinal order on every entity. Registered but unmounted strategies participate in the global order, and their constraints can change the relative order of two mounted strategies. Declare explicit `Before` / `After` constraints when stable order matters. See the [architecture decision record](../architecture/strategy-ordering.md) for the full analysis, known issues, and evolution options.

## Entity Metadata

The entity serialization format:

```json
{
  "name": "player",
  "node": {
    "pairs": {
      "main": "res://scenes/player.tscn"
    }
  },
  "strategy": {
    "lifecycle_indices": ["my_game.health", "my_game.movement"],
    "active_indices": ["my_game.move_to"],
    "observer_indices": [
      { "player": ["my_game.hp_watcher"] }
    ]
  },
  "data": {
    "pairs": {
      "hp": { "type": "Int32", "data": 100 },
      "pos": { "type": "Vector2", "data": { "x": 10, "y": 20 } }
    }
  }
}
```

## Next Document

- [Session Model](session-model.md) — Foreground/background sessions
- [Persistence Flow](persistence-flow.md) — Save/load
- [Strategy Testing](strategy-testing.md) — StrategyTestScenario

---
[↑ Back to usage](README.md)
