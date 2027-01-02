# Architecture Overview

> [↑ Back to Architecture](README.md)

## Design Principles

The Origo framework follows these core design constraints:

- **Engine-agnostic**: Core has zero engine dependencies; all I/O goes through `IDataSourceIoGateway` + `IFileMetaAccess` + `IPathResolver` (with `IFileSystem` as an adapter/host-provided implementation detail)
- **Adapter-layer isolation**: The adapter layer only provides capability encapsulation and bridging; it must not fire strategy hooks or manage strategy lifecycles
- **Interface Segregation (ISP)**: `ISndContext` exposes capabilities through typed companion properties; `ISessionRun` returns an abstract `IStateMachineContainer`
- **Unidirectional dependency**: `Origo.GodotAdapter` → `Origo.Core` → `Origo.Core.Kernel` → `Origo.Core.Contracts`, with `Origo.Testing` → `Origo.Core` and `Origo.ConsoleBridge` → `Origo.Core.Contracts`; reverse is strictly forbidden
- **public whitelist**: Every public interface must have a clear cross-assembly consumer
- **Strategy as first-class citizen**: Strategies receive capability-scoped hook contexts (`IStrategyContext`, `IBeforeSaveContext`, `IBeforeQuitContext`) that expose game state, deferred work, and read-only content, while persistence/lifecycle orchestration stays on the host/UI facade
- **Single-threaded frame model**: One frame = one logical atomic boundary
- **Single access path**: Every capability has exactly one external path; bypasses skip the orchestrated side effects (hooks, validation, lifecycle) and are extremely hard to diagnose

## Project Design

Origo is a **deterministic, persistence-first, engine-agnostic C# game runtime kernel** using the SND (Strategy + Node + Data) entity model. It ships as five shell packages: `Origo.Core.Contracts` (stable consumer contracts), `Origo.Core` (consumer shell with the kernel implementation assembly inside it), `Origo.GodotAdapter` (Godot 4.8.0 adapter layer), `Origo.ConsoleBridge` (TCP remote console bridge), and `Origo.Testing` (shell-only in-memory test host and doubles); [Project Structure](#project-structure) lists their directories.

## Four-Layer Runtime

```
SystemRun (holds SystemRuntime, containing OrigoRuntime)
  ↓
ProgressRun (holds ProgressRuntime)
  ↓
SessionManager (holds SessionManagerRuntime)
  ↓
SessionRun (foreground + background)
```

### Capability Passing Rules

- Upper layers inject dependencies into lower layers; lower layers must not reference upper layers in reverse
- Each layer is constructed via structured parameter objects, not scattered parameters
- Each layer maintains its own aggregation container (`*Runtime`), centrally holding references

### Layer Responsibilities

| Layer | Container | Held Resources |
|-------|-----------|---------------|
| System | `SystemRuntime` | Logger, PathResolver, SaveRootPath, OrigoRuntime, SaveStorageService, SavePathPolicy, MetaAccess |
| Progress | `ProgressRuntime` | Logger, SaveStorageService, SndWorld, SceneHost, StateMachineContext, SndContext, SavePathPolicy |
| Session | `SessionManagerRuntime` | Logger, SaveStorageService, SndWorld, SceneHost, StateMachineContext, SndContext, ProgressBlackboard |
| Instance | `SessionRun` | SessionBlackboard, ISndSceneHost, StateMachineContainer (via RunStateScope) |

## SND Entity Model

```
Strategy + Node + Data
```

| Component | Description | Location |
|-----------|-------------|----------|
| **Strategy** | Behavioral logic, no instance-level mutable state | Strategy pool (globally shared) |
| **Node** | Presentation layer mapping, driven by engine implementation | Adapter layer (GodotNodeHandle) |
| **Data** | The single authoritative source for entity mutable state | SndDataManager (inline storage via TypedData struct) |

### Strategy Pool Constraints

- Strategies are explicitly registered via `[StrategyIndex("xxx")]`
- Missing index, null value, or type mismatch must throw an error
- Strategies are validated for statelessness at registration time via reflection (mutable instance/static fields, non-deeply-immutable `readonly`/`static readonly` fields, and writable instance/static properties are rejected; `const` and deeply immutable `readonly`/`static readonly` fields are allowed)
- Strategies follow the complete registry partial order; topological candidates use index Ordinal order

## Session Model

- Both foreground and background are expressed through `ISessionRun` — no two parallel type systems
- The foreground unique key is `__foreground__`
- The only difference is `IsFrontSession` and the injected `ISndSceneHost`
- Business logic must not branch on session implementation type

## Persistence

Persistence is orchestrated in the Core layer and split by phase ownership: save requests enter through `ISndSaveOperations` and are deferred to the progress layer, where `ProgressRun` (through its `SaveCoordinator`) builds the `SaveGamePayload` from the progress blackboard, the per-level scene/session payloads, and the merged display metadata; the save storage service (`ISaveStorageService`, default `DefaultSaveStorageService` over `SaveStorageFacade` and `SaveAtomicWriter`) owns the write itself — phase 1 writes the active `current/` workspace under a `.write_in_progress` marker, phase 2 snapshots it atomically into `save_{id}/` — together with strict read validation; and load recovery is owned by the session lifecycle (`ProgressRun.SessionLoading.cs`), which consumes the payload the storage layer reads back. Every read fails fast on a partial or interrupted save instead of degrading to a half-initialized state.

The directory layout, phase steps, strict-read rules, and JSON formats are documented once in [Persistence Flow](../usage/persistence-flow.md).

## Concurrency Model

Origo uses a single-threaded frame loop model:
- Lifecycle actions are executed sequentially through deferred queues (`ConcurrentActionQueue`)
- A single frame is treated as a logical atomic boundary
- Cross-frame semantics fall into recoverable state (blackboard, state machines, entity Data)

> **Deferred direction**: Stateless strategies provide a foundation for entity-level concurrency, but in-entity strategy ordering, cross-entity calls, observer notifications, and container mutation still require serial semantics. The candidate design is an "entity concurrency" flag + concurrency-mode data + a parallel batch followed by a serial batch; deferred because there is no performance bottleneck today. See [#45](https://github.com/51193/origo/issues/45) for the full trade-off.

## I/O Boundary

All file operations in the Core layer go through three interfaces:
- `IDataSourceIoGateway`: Content read/write through `ReadTree(filePath)` and `WriteTree(filePath, node, overwrite)`. All file content I/O is routed through codecs, with zero bypass.
- `IFileMetaAccess`: File metadata operations (FileExists, directory management, enumeration, deletion, copy)
- `IPathResolver`: Platform path operations (CombinePath, GetParentDirectory)

`IFileSystem` is a platform implementation detail: Core-internal modules do not depend on it directly and instead use the three interfaces above. The interface remains public so adapters and test hosts can provide custom file-system implementations, but business code must not depend on `IFileSystem` to bypass codec routing.

```
Business modules → DataSourceNode → IDataSourceIoGateway / IFileMetaAccess / IPathResolver → IFileSystem (adapter/host-provided) → File system
```

Suffix routing, codec strategy, and I/O error semantics are centrally governed on the Gateway side. Raw text files like `.sha` and `.write_in_progress` also go through the codec route via `RawStringDataSourceCodec` — there is no direct read/write bypass. The Gateway uses a fail-fast strategy: when codec decoding fails (e.g., `.map` file format error), the Gateway wraps the exception as an `InvalidOperationException` containing the file path and immediately throws — it does not swallow errors.

`IDataSourceIoGateway` is the framework's hard I/O content boundary: **any module within the system (including strategies) should access file content through this boundary**. File metadata operations (existence checks, directory management, etc.) go through `IFileMetaAccess`, and path operations through `IPathResolver`. Strategy hooks reach file content through the read-only `IStrategyContentReadAccess` and `ISndArchiveReadAccess` projections (and, only inside `BeforeSave`, the writable `ISndArchiveFileAccess`); those projections delegate to the same three interfaces, so strategies do not handle raw text parsing or platform path differences themselves.

> **Deferred direction**: Mount the local file system, save directories, and network resources as `DataSourceNode` tree roots, replacing several file APIs with navigation such as `path -> to -> file -> entity -> health_point`. Synchronous tree reads are sufficient for local files today, but remote nodes would block the frame, so this is deferred. See [#44](https://github.com/51193/origo/issues/44) for the full trade-off.

## Adapter Layer and Core Layer Separation Principles

The separation of the adapter layer and Core layer is the core architectural constraint of the Origo framework. The adapter layer's responsibilities are strictly limited to two items; everything else is implemented in the Core layer.

### Interface Abstraction Design

The Core layer follows the Interface Segregation Principle (ISP); `ISndContext` exposes capabilities through typed companion properties:

| Role Interface | Responsibility |
|---------------|---------------|
| `ISndBlackboardAccess` | System-level + progress-level blackboard access (inherited by `ISndContextState`) |
| `ISndDeferredActions` | Deferred action queues and persistence completion observation (inherited by `ISndContextRuntime`) |
| `ISndTemplateAccess` | Template loading and cloning |
| `ISndContextRuntime` | Frame-adjacent runtime facet: deferred actions + console submission/subscription |
| `ISndContextState` | Progress-level state facet: blackboards + `ProgressStateMachines` + `StateMachineContext` |
| `ISndSaveOperations` | Save/load/level switch/continue + `SaveCompleted` / `LoadCompleted` events |
| `ISndLifecycleOperations` | Lifecycle entry points (Continue/Initial/MainMenu) |
| `ISndFileAccess` | Static resource file access (via DataSource boundary + built-in parsing) |
| `ISndArchiveFileAccess` | In-save file access (paths relative to the save's active `extra/` subdirectory, following save lifecycle; extends `ISndArchiveReadAccess`) |

Additionally, `ISessionManager`, `ISessionRun`, and the read-only scene view `ISndSceneReadAccess` live in the Abstractions layer. `ISessionRun` exposes mutable `ISndEntity` scene queries directly while `ISndSceneReadAccess` returns compile-time read-only `IReadOnlySndEntity` views for state-machine and save-metadata hooks. `ISessionRun.SessionStateMachines` exposes `IStateMachineContainer` (Abstractions layer interface) rather than a concrete `StateMachineContainer`, ensuring the interface layer is fully decoupled from the Runtime implementation.

Strategy hooks do not receive this facade. The kernel projects three capability views from the bound context — `IStrategyContext` for runtime hooks, `IBeforeSaveContext` for the save write window, and `IBeforeQuitContext` for teardown — and hands them to the entity at creation time. The views expose game state, deferred work, read-only content/archive access, and (only in `BeforeSave`) save-scoped archive writes bound to the window that created the view; progress state-machine mutation is phase-checked while a save/quit phase is active, including runtime hooks invoked from that phase. `Bootstrap`, `Shutdown`, save/load/switch/delete/continue, console submission, and the full static-write facade stay on `ISndContext` for host/UI code.

### Adapter Layer Responsibilities (Only Two)

| Responsibility | Description | Example |
|---------------|-------------|---------|
| **Capability Provision** | Encapsulate engine-native capabilities as implementations of Core abstraction interfaces | `GodotFileSystem : IFileSystem`, `GodotLogger : ILogger`, `GodotNodeHandle : INodeHandle`, `GodotPackedSceneNodeFactory : INodeFactory` |
| **Bridging** | Inject adapter-layer implementations into the Core layer during startup to complete assembly | `OrigoAutoHost` (creates Runtime + SndManager), `OrigoDefaultEntry` (default entry orchestration) |

### Adapter Layer Forbidden Actions

| Forbidden | Reason | Counter-Example |
|-----------|--------|-----------------|
| **Fire strategy lifecycle hooks** | Strategies are a Core layer concept; hook firing timing and order must be centrally orchestrated by Core | `GodotSndManager` must not call `FireAfterSpawnHooks()`, `FireBeforeDeadHooks()`, etc. |
| **Manage strategy release/ref counting** | Strategy pool, ref counting, and partial-order sorting are managed in Core's `SndStrategyPool` and `SndStrategyManager` | `GodotSndManager` must not call `ReleaseStrategiesOnly()` during normal lifecycle orchestration (see the teardown-fallback exception below) |
| **Directly call Core pipeline methods** | The timing and order of frame boundary operations (entity processing → business queue → kill entities → system queue → console) are controlled by Core. The adapter layer should only call `IOrigoFrameDriver.DriveFrame(delta)` to hand over frame control | The adapter layer must not directly call the internal `FlushEndOfFrameDeferred` or `ProcessPending` |
| **Directly drive Core startup flow** | Strategy discovery, ordering validation and registration freeze, alias/template loading, and entry save loading are internal Core orchestration, uniformly executed in `SndContext.Bootstrap()`. The adapter layer only passes configuration via `SndContextParameters` | The adapter layer must not directly call `OrigoAutoInitializer.DiscoverAndRegisterStrategies()`, `LoadSceneAliases()`, `LoadTemplates()`, `RequestLoadMainMenuEntrySave()` |
| **Hold Core orchestration state** | The state machine for entity lifecycle management (e.g., pending kill, teardown flow) is maintained by the Core layer | The adapter layer should not have methods like `QuitFromManager`, `DeadFromManager` |
| **Load engine-agnostic business configuration** | Template parsing, alias mapping, and strategy index resolution are all done in Core | The adapter layer should not read and parse business configurations like `snd_templates.map` |

The only adapter-side exception is the documented last-resort `GodotSndManager._ExitTree` fallback: when the manager node leaves the scene tree with no active progress run — Core session teardown was bypassed, for example business code removing the manager node directly — it tears down the remaining entities' observer bindings (which runs their `OnUnmounted` hooks) and returns their strategy-pool references before clearing the collection. Normal entry exit never takes that path: the manager shuts the `ISndContext` down while the entity collection is still populated, so Core orchestrates the quit hooks, strategy release, and cleanup. The fallback exists only to keep an already-bypassed teardown from leaking Core-side state; it does not run while a live session exists, and it fires no other lifecycle hook.

### Core Layer Responsibilities

| Responsibility | Description |
|---------------|-------------|
| **Strategy system** | Strategy base classes, strategy pool, strategy manager, lifecycle hook definitions and firing |
| **Entity lifecycle orchestration** | `SndEntityFactory.Spawn`/`SpawnMany` (AfterSpawn), `SessionRun` load/save/quit and `KillPending` (via the kernel frame driver's end-of-frame sweep) uniformly orchestrate all hooks |
| **Scene host abstraction** | `ISndSceneHost` only defines container operations (create/lookup/remove), without hook semantics |
| **Deferred action pipeline** | `ConcurrentActionQueue` business queue + system queue, `IOrigoFrameDriver.DriveFrame` uniformly flushes |
| **Startup orchestration** | `SndContext.Bootstrap()` uniformly executes strategy discovery → ordering validation and registration freeze → alias/template loading → entry save loading |

### Responsibility Division in the Frame Loop

```
Godot._Process
  └── OrigoAutoHost._Process              ← Adapter layer (sole frame entry)
        └── IOrigoFrameDriver.DriveFrame(delta)  ← Core: unified frame boundary
              ├── ISessionManagerFrameDriver.ProcessAllSessions(delta, true) ← Core: entity frame processing (includes foreground)
              ├── FlushEndOfFrameDeferred() ← Core: deferred actions + the kernel frame driver's KillPendingAllSessions
              └── Console.ProcessPending() ← Core: console
```

The frame loop entry is in the adapter layer (Godot's `_Process` callback), but control is immediately handed to the Core layer via `IOrigoFrameDriver.DriveFrame(delta)`. The adapter layer does not participate in any logical decisions within the frame, and is unaware of the internal frame ordering (entity processing, business deferred queue, pending-kill cleanup, system deferred queue, console pump) within Core.

## Project Structure

```
Origo.Core.Contracts/ # Stable consumer contracts and shared pure helpers
├── Abstractions/     # Interfaces for logging/console/files/node/runtime host/lifecycle/scene/snd/state machine
├── Blackboard/       # Shared in-memory blackboard implementation
├── DataSource/       # Data node, I/O, file-meta, converter, and registry contracts
├── Logging/          # Logger<T>, LogMessageBuilder, NullLogger
├── Runtime/          # Console handler/invocation model and argument-validation contracts
├── Save/Meta/        # Save-meta contracts
├── Serialization/    # TypeStringMapping
├── Snd/              # TypedData/metadata, ISndContext, strategy bases, internal entity queries
├── StateMachine/     # State-machine strategy base/context
├── Utility/          # PathUtility and internal value inference
├── AssemblyAttributes.cs # Home inline-type registration
├── OrigoHostOptions.cs   # Shell host configuration
└── OrigoMeta.cs      # Framework metadata

Origo.Core.Kernel/    # Kernel implementation assembly (packaged inside Origo.Core)
├── Abstractions/     # Internal entity/node/scene contracts
├── DataSource/       # JSON/Map codec, factory, converters, and I/O
├── Ports/            # Internal kernel-shell host construction port
├── Runtime/          # Lifecycle, console routing, and frame scheduling
├── Save/             # Persistence, payloads, atomic writes, and storage
├── Scheduling/       # Deferred queues
├── Snd/              # Context/world/entity/scene/strategy implementation
└── StateMachine/     # Stack state machine and persistence models

Origo.Core/           # Consumer shell package
└── OrigoHost.cs      # Host facade over internal kernel ports

Origo.SourceGeneration/    # Roslyn source generators
├── TypedDataGenerator*.cs    # Home/Adapter dual-mode TypedData generation
└── SndDataModelGenerator*.cs # Persistent [SndDataModel] converter & equality generation

Origo.GodotAdapter/   # Godot adapter layer
├── Bootstrap/        # Startup orchestration
├── Console/          # Godot commands
├── FileSystem/       # Godot file system
├── Logging/          # Godot logging
├── Serialization/    # Godot type serialization
└── Snd/              # Godot entities + manager + node factory

Origo.ConsoleBridge/  # TCP remote console

Origo.Testing/        # Consumer shell testing infrastructure
├── OrigoTestHost.cs         # Disposable in-memory test host over OrigoHost
├── OrigoTestHostBuilder.cs  # Fluent builder for levels, templates, strategies, console
├── InMemoryFileSystem.cs    # Disk-free IFileSystem implementation
├── TestLogger.cs            # Thread-safe structured log collector
└── TestConsole*.cs          # In-memory console input/output doubles
```

## Testing Strategy

- Core side: engine dependency leaks, lifecycle boundaries, persistence contracts, strategy pool constraints
- Adapter side: host assembly, path strategy, serialization registration runnable under the Godot environment
- Coverlet enforces ≥ 90% minimum line coverage per assembly (`ThresholdStat=minimum`) across all measured assemblies
- Test directory structure mirrors production code

---
[↑ Back to Architecture](README.md)
