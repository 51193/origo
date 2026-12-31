# Capabilities

> [↑ Back to Usage Documentation](README.md)

What Origo provides, by capability area. Origo focuses on runtime kernel
ownership: game code describes state, scenes, and stateless strategies while
the kernel owns deterministic frame orchestration, sessions, strict
persistence, and console observability.

The [Evolution Demo](../../samples/EvolutionDemo/Origo.EvolutionDemo/README.md) and
external [Crimson Reliquary](https://github.com/51193/crimson-reliquary) game are the
playable reference consumers; their runtime needs are confirmed against this list,
including multi-session box swaps, mid-cascade Save/Load, per-box profiles, the
continue lifecycle, and save metadata.

## Host and runtime

| Capability | Description | Documentation |
|---|---|---|
| Host facade | `OrigoHost` creates a platform-independent host and exposes the stable runtime/context surfaces | [Origo.Core](../Origo.Core/README.md) |
| Bootstrap | One Core-owned startup sequence: strategy discovery/validation, alias/template loading, then entry load | [Architecture](../architecture/overview.md) |
| Shutdown | Idempotent teardown that runs quit hooks, releases the progress run, and removes the temporary working area | [Generated API](../generated/contract-api.md) |
| Frame ownership | Core owns frame order: entity processing, business deferred queue, pending-kill cleanup, system deferred queue, then console commands | [Architecture](../architecture/overview.md) |
| Deferred scheduling | Thread-safe business/system queues with snapshot-and-drain execution | [Scheduling](../Origo.Core.Kernel/Scheduling/README.md) |
| Persistent system blackboard | System blackboard values write through to `<SaveRootPath>/system.json` on mutation (adapter `SystemBlackboardSaveRoot`) and load before runtime construction, so they survive host recreation and New Game | [Origo.Core](../Origo.Core/README.md), [Bootstrap](../Origo.GodotAdapter/Bootstrap/README.md) |
| Startup type registry | `ConfigureStartupRegistry` on `OrigoHostOptions`/`OrigoDefaultEntry` registers type-name mappings and converters before the persisted system blackboard is read, so custom types round-trip | [Origo.Core](../Origo.Core/README.md), [Bootstrap](../Origo.GodotAdapter/Bootstrap/README.md) |
| Headless test host | `Origo.Testing` provides shell-only `OrigoTestHost`, `OrigoTestHostBuilder`, `InMemoryFileSystem`, `TestLogger`, and console doubles for disk-free strategy/runtime tests | [Origo.Testing](../Origo.Testing/README.md) |

## Entities and strategies

| Capability | Description | Documentation |
|---|---|---|
| SND model | Strategy (behavior), Node (presentation), and Data (state) are separate concerns | [SND Entity Model](snd-entity-model.md) |
| Strategy hooks | `AfterSpawn`, `AfterLoad`, `AfterAdd`, `Process`, `BeforeRemove`, `BeforeSave`, `BeforeQuit`, `BeforeDead` | [Strategy Lifecycle](strategy-lifecycle.md) |
| Strategy pool | Stateless shared strategies, validated at registration and released by reference counting | [Kernel/Snd/Strategy](../Origo.Core.Kernel/Snd/Strategy/README.md) |
| Strategy ordering | Scene-level cross-entity `Phase` (`[StrategyIndex(..., Phase = N)]`) plus intra-phase relative `Before`/`After` ordering projected over the complete registry | [Architecture](../architecture/overview.md) |
| Strategy hook contexts | `IStrategyContext` (runtime: game state, deferred work, progress state machines, read-only archive/content and template/entity-list resolution), `IBeforeSaveContext` (save write window), and `IBeforeQuitContext` (teardown); persistence/lifecycle orchestration stays on the host/UI `ISndContext` | [Strategy Lifecycle](strategy-lifecycle.md) |
| TypedData & transient state | Generated typed accessors with 16-byte inline storage for registered unmanaged value types (`SetData`/`TryGetData`), compile-time `DataKey<T>` descriptors, plus in-memory non-serialized entity scratchpad (`SetTransient`/`TryGetTransient`/`RemoveTransient`, cleared on teardown) | [SND Entity Model](snd-entity-model.md) |
| Data observation | Observer strategies react to entity data changes; bindings persist across saves and are restored on load | [SND Entity Model](snd-entity-model.md) |
| Cross-entity observation | Mount an observer against a target entity with lifecycle-aware mount/unmount | [SND Entity Model](snd-entity-model.md) |
| Active strategies | Indexed, externally invoked services through `ISndActiveStrategyAccess`, with typed `ActiveStrategyJsonBase<TInput>` and structured `ActiveStrategyResult` (`Ok`/`Fail`) | [Strategy Testing](strategy-testing.md) |
| Runtime strategy changes | Add/remove passive, active, and observer strategies with orchestrated lifecycle side effects | [Strategy Lifecycle](strategy-lifecycle.md) |
| Metadata builder | `SndMetaFluentBuilder` for entity metadata, lifecycle/active indices, and observer bindings | [Metadata](../Origo.Core.Contracts/Snd/Metadata/README.md) |
| Templates | Clone scene templates through the data-source boundary | [Core Contracts](../Origo.Core.Contracts/Snd/README.md) |

## Sessions

| Capability | Description | Documentation |
|---|---|---|
| Foreground/background sessions | Both use `ISessionRun` and the same strategy pipeline; no parallel entity model | [Session Model](session-model.md) |
| Session topology | The active session set, keys, levels, and processing flags are encoded in the progress data | [Session Model](session-model.md) |
| Level identity | A level is held by at most one session; conflicts fail before mounting | [Session Model](session-model.md) |
| Level switching | Foreground switches persist the old level, resolve the target, mount it, and persist the new topology as one ordered operation | [Persistence Flow](persistence-flow.md) |
| Box-preserving foreground swap | `RequestSwapForegroundLevel` persists the old foreground, remounts it as a background session with `syncProcess`, and mounts the target background as the new foreground; both boxes and their state survive the switch | [Runtime/Lifecycle](../Origo.Core.Kernel/Runtime/Lifecycle/README.md) |

## Persistence

| Capability | Description | Documentation |
|---|---|---|
| Two-phase write | Write the active `current/` workspace under a marker, then install a snapshot after validation | [Persistence Flow](persistence-flow.md) |
| Strict reads | Marker/three-file/format checks fail explicitly instead of accepting partial state | [Persistence Flow](persistence-flow.md) |
| Snapshot operations | Enumerate, inspect metadata, delete inactive slots, and choose a continue target | [Persistence Flow](persistence-flow.md) |
| Idempotent writes | Payload hashing avoids rewriting an unchanged snapshot | [Storage](../Origo.Core.Kernel/Save/Storage/README.md) |
| Display metadata | `ISaveMetaContributor` adds display-only metadata without mixing it into gameplay state | [Persistence Flow](persistence-flow.md) |
| Lifecycle entry points | `ISndContext.Persistence.Lifecycle` (`ISndLifecycleOperations`) exposes `IsBootstrapCompleted`, `HasContinueData`, `RequestContinueGame`, `RequestLoadInitialSave`, and `RequestLoadMainMenuEntrySave` | [Persistence Flow](persistence-flow.md) |
| Completion & transition events | `IsPersistenceIdle`, `IsBootstrapCompleted`, `ISndSaveOperations.SaveCompleted`/`LoadCompleted`, and `ISessionManager.ForegroundSessionChanged` notify UI/hosts without polling | [Persistence Flow](persistence-flow.md) |

## State machines

| Capability | Description | Documentation |
|---|---|---|
| String-stack state machine | A stack of identifiers whose behavior is supplied by push/pop strategies | [State Machine](state-machine.md) |
| Lifecycle-aware stack hooks | Runtime, after-load, and before-quit hooks with explicit stack-top context | [State Machine](state-machine.md) |

## Console

| Capability | Description | Documentation |
|---|---|---|
| Built-in commands | Entity inspection, data access, strategy invocation, save-slot operations, and help (the command reference is authoritative) | [Console Commands](console-commands.md) |
| Custom commands | Register command handlers through the public runtime surface | [Console Commands](console-commands.md) |
| TCP bridge | Loopback-only, single-connection console bridge; no authentication or encryption, intended for local debugging and automation | [ConsoleBridge](../Origo.ConsoleBridge/README.md) |
| Bounded input | The bridge bounds line length and the Core queue bounds pending commands and per-frame work | [ConsoleBridge](../Origo.ConsoleBridge/README.md) |

## Data and serialization

| Capability | Description | Documentation |
|---|---|---|
| DataSource tree | A single tree model over map/array/text/number/bool/null values with lazy expansion | [DataSource](../Origo.Core.Kernel/DataSource/README.md) |
| Codecs | JSON and `.map` codecs behind the gateway; no direct file-content bypass | [Codec](../Origo.Core.Kernel/DataSource/Codec/README.md) |
| Type-string mapping | Stable CLR type names for persistence and adapter registration | [Serialization](../Origo.Core.Contracts/Serialization/README.md) |
| Structured data models | Source-generated deeply immutable `[SndDataModel]` records with deterministic `DataSourceNode` converters, collection value equality, and `SndDataModelRegistration` startup wiring | [SND Entity Model](snd-entity-model.md), [SourceGeneration](../Origo.SourceGeneration/README.md) |
| Godot types | Godot engine values round-trip through registered converters and TypedData layers | [GodotAdapter/Serialization](../Origo.GodotAdapter/Serialization/README.md) |
| File access | Host code uses `ISndFileAccess` for resources and `ISndArchiveFileAccess` for save-scoped files; strategy hooks use read-only `IStrategyContentReadAccess` and `ISndArchiveReadAccess`, plus `ISndArchiveFileAccess` during `BeforeSave` | [Generated API](../generated/contract-api.md) |
| JSON Schemas | Draft 2020-12 schemas for `entry.json`, `snd_scene.json`, and entity templates for IDE/CI validation | [Schemas](../schemas/README.md) |

## Godot adapter

| Capability | Description | Documentation |
|---|---|---|
| File system | `res://` and `user://` access with path traversal protection | [GodotAdapter/FileSystem](../Origo.GodotAdapter/FileSystem/README.md) |
| Logging bridge | Core logging forwarded to Godot output facilities | [GodotAdapter/Logging](../Origo.GodotAdapter/Logging/README.md) |
| Packed scenes | Logical scene aliases resolve to instantiated engine nodes | [GodotAdapter/Snd](../Origo.GodotAdapter/Snd/README.md) |
| Entity bridge | `GodotSndEntity` connects the Core entity lifecycle to Godot nodes without owning lifecycle decisions | [GodotAdapter/Snd](../Origo.GodotAdapter/Snd/README.md) |
| Adapter console | `tree_debug`, `camera_view`, and `press_button` expose engine-side diagnostics | [GodotAdapter/Console](../Origo.GodotAdapter/Console/README.md) |

## Utilities

| Capability | Description | Documentation |
|---|---|---|
| Blackboard | Case-sensitive in-memory key-value state with serialization | [Blackboard](../Origo.Core.Contracts/Blackboard/README.md) |

## Design properties

| Property | Description |
|---|---|
| Engine isolation | Core has no engine dependency; the adapter implements Core abstractions and never owns lifecycle decisions |
| Fail-fast validation | Invalid IDs, partial saves, unknown strategies, and contract violations fail explicitly |
| Single access path | Capabilities are reached through their public interfaces and framework orchestration, not hand-stitched low-level calls |
| Public boundary | Stable consumer contracts are separated from kernel implementation details and checked by the shell API baseline |

---
[↑ Back to Usage Documentation](README.md)
