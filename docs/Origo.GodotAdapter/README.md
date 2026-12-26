# Origo.GodotAdapter

> [↑ Back to Origo Manual](../README.md)

## Module Overview

**Origo.GodotAdapter** is the Godot 4.7.2 adapter layer for the Origo runtime kernel. It bridges the engine-agnostic abstractions in the Core layer with Godot engine's concrete APIs, including the file system (via `FileAccess`/`DirAccess`), logging output (via `GD.Print`), node lifecycle (via `Node`/`PackedScene`), and engine type serialization (`Vector2`/`Vector2I`/`Vector3`/`Vector3I`/`Vector4`, `Quaternion`, `Basis`, `Transform2D`/`Transform3D`, `Color`, `Rect2`/`Rect2I`, `Aabb`, and `Plane`).

## Root Files

| File | Responsibility |
|------|----------------|
| `AssemblyAttributes.cs` | `[assembly: SndInlineTypes(startKind: 128, ...)]`: registers the Godot engine types in the adapter TypedData kind range |
| `SndEntityNodeExtensions.cs` | `GetNativeNode()` / `GetNodeFromSnd<T>()` adapter convenience extensions in namespace `Origo.GodotAdapter` |

## Subsystem Overview

| Subsystem | Capability | Details |
|--------|------|------|
| [Bootstrap](Bootstrap/README.md) | Startup orchestration | OrigoAutoHost → OrigoDefaultEntry → Runtime creation + strategy discovery + Context binding |
| [Console](Console/README.md) | Godot console commands | press_button / tree_debug / camera_view commands + adapter layer CommandHandlerBase |
| [FileSystem](FileSystem/README.md) | Godot file system | IFileSystem implementation: FileAccess/DirAccess + res:// and user:// support |
| [Logging](Logging/README.md) | Godot logging | ILogger implementation: delegate-injected GD.Print/PushWarning/PushError |
| [Serialization](Serialization/README.md) | Godot type serialization | Godot engine values → DataSourceNode converters |
| [Snd](Snd/README.md) | Godot SND entities | internal ISndSceneHost implementation: GodotSndManager + GodotSndEntity + PackedSceneNodeFactory |
| — | TypedData inline | Source Generator generates extension methods and Kind registrations for the registered Godot types |

## Startup Flow

`OrigoDefaultEntry._Ready()` (or a derived entry that calls `base._Ready()` first) runs the complete Godot adapter startup:

```
OrigoDefaultEntry._Ready()
  ├── base._Ready()                          // OrigoAutoHost
  │   └── CreateRuntime()
  │       ├── GodotFileSystem + GodotSndManager (added as a child node)
  │       ├── AdapterHostKernelPort.CreateRuntime(options, sndManager, systemBlackboardPath, configureRegistry)
  │       │   ├── TypeStringMapping + default converter registry + GodotJsonConverterRegistry registrations
  │       │   ├── ConfigureStartupRegistry(typeMapping, registry)  // user hook for system-blackboard types
  │       │   ├── IDataSourceIoGateway / IFileMetaAccess / IPathResolver
  │       │   ├── PersistentBlackboard → LoadFromDisk()
  │       │   ├── ConsoleInputBuffer / ConsoleOutputChannel (or host-injected channels)
  │       │   ├── OrigoRuntime (creates SndWorld, deferred schedulers, OrigoConsole; SndContext adds SystemRuntime/SystemRun over it)
  │       │   └── ISndSceneHostRuntimeBinder.BindRuntimeDependencies(world, logger)  // binds world/logger + observer topology
  │       └── exposes Runtime, ConsoleInput, ConsoleOutputChannel on the host node
  ├── ConfigureStrategies(Runtime.SndWorld)  // ISndWorldAccess; manual registration before the freeze
  ├── register adapter handlers through IOrigoRuntime  // press_button, tree_debug, camera_view
  ├── AdapterHostKernelPort.CreateContext(...)  // creates SndContext + ISndContextAttachableSceneHost.BindContext(context)
  ├── Context = sndContext                   // exposed to presentation/game code
  ├── ConfigureSaveMetadataContributors(context)  // hook for extra save metadata contributors
  ├── (window close) OrigoDefaultEntry._Notification(NotificationWMCloseRequest) → Context.Shutdown() when IsInsideTree() && AutoAcceptQuit
  ├── (normal exit) GodotSndManager._ExitTree → Context.Shutdown()  // quit hooks + current/ cleanup
  ├── OrigoDefaultEntry._ExitTree → Context.Shutdown()              // idempotent backstop
  └── sndContext.Bootstrap()                 // Core-internal sequence:
        ├── scene-host readiness check (observer topology bound to a context)
        ├── ConfigureConverters hook
        ├── strategy discovery (reflection scan; Godot/GodotSharp prefixes skipped when auto-discovery is on)
        ├── ordering validation + registration freeze (SndStrategyPool.SealRegistration)
        ├── LoadSceneAliases / LoadTemplates
        └── RequestLoadMainMenuEntrySave (deferred; executed when the frame driver flushes)
```

Any failure during `_Ready()` — including the `base._Ready()` call — marks the bootstrap failed (`MarkBootstrapFailed`), so the next `_Process` throws instead of driving a partially initialized runtime.

The Core host path differs: `OrigoHost.Create(options)` builds the runtime and context through the kernel host port over a `FullMemorySndSceneHost`, binds the world and its observer topology with `FullMemorySndSceneHost.BindWorld` (no `ISndSceneHostRuntimeBinder` stage and no Godot scene host), uses an in-memory system blackboard unless `OrigoHostOptions.FileSystem` is supplied, and the consumer calls `OrigoHost.Bootstrap()` / `OrigoHost.DriveFrame(delta)` itself; there is no `ConfigureStrategies` hook or adapter console-handler registration on that path, so strategies are registered on `Runtime.SndWorld` before `Bootstrap()`.

Design rationale for these steps is owned by [Bootstrap](Bootstrap/README.md).

## Architectural Constraints

- **No core business rules**: All business logic resides in the Core layer; the adapter layer only "translates"
- **No reverse dependencies**: Core never references any types from GodotAdapter
- **Godot types only appear in the adapter layer**: `Godot.Vector*`, `Godot.Node`, etc. never appear in the Core layer

### Strategy Lifecycle Isolation

The adapter layer does not participate in any aspect of strategy lifecycle management:

- **Does not trigger strategy hooks**: `GodotSndManager.CreateEntity` only creates the entity and Godot node, without calling hooks like `AfterSpawn` / `AfterLoad` / `BeforeDead`
- **Does not manage strategy teardown**: `RemoveEntity` only removes the Godot node and collection reference, without calling `ReleaseStrategiesOnly`
- **Does not flush the deferred pipeline**: The frame loop does not bypass Core to call the internal `FlushEndOfFrameDeferred` directly
- **`OrigoAutoHost._Process` is the sole frame entry point**: Within it, Core's `ProcessAll` → `FlushEndOfFrameDeferred` → `Console.ProcessPending` are delegated in order; the adapter layer only schedules, never makes decisions

All this orchestration is the unified responsibility of the Core layer's session lifecycle (`SessionManager` / `SessionRun`). For detailed separation principles, see [Architecture Overview](../architecture/overview.md#adapter-layer-and-core-layer-separation-principles).

### Bridge Pattern

`GodotSndEntity` embodies the bridge pattern: it implements both `ISndEntity` (Core public interface) and `IEntityLifecycle` (Core internal interface), internally holding a `SndEntity` instance and transparently delegating to it. It contains no business logic of its own — it serves solely as an adapter between the Godot Node and the Core SndEntity.


### Usage notes (common pitfalls)

Verified integration notes for embedding Origo into a Godot project:

- **Export override timing**: Setting Export properties (e.g. `ConfigPath`) on an
  `OrigoDefaultEntry` subclass inside the constructor has no effect — Godot re-assigns
  defaults when instantiating the scene. Assign them inside `_Ready`, before calling
  `base._Ready()`.
- **Command line runs do not rebuild C#**: `godot --path .` loads the previously built
  DLL. The editor rebuilds automatically; from the command line run `dotnet build` first
  (or use `dotnet build && godot --path .`).
- **Avoid spaces in the project name**: Godot 4.7.2 may fail to load the C#
  project assembly when `project.godot` `config/name` contains spaces
  (`Failed to load project assembly`, followed by "associated class could not
  be found" script errors). Use an assembly-safe name without spaces in
  `config/name`; display the desired title in game UI instead.
- **Full-screen UI swallows 3D clicks**: A Control covering the whole screen defaults to
  `mouse_filter = Stop`, blocking all mouse events so 3D interactions (e.g. board clicks)
  stop working. Set `MouseFilter = Ignore` on the UI root; keep child panels at Stop so
  their buttons respond.
- **Input stage selection**: Right-button presses can be consumed by the GUI system before
  reaching `_UnhandledInput`. Use `_Input` for global fallback input (camera drag/zoom)
  and `_UnhandledInput` for scene-object interaction.
- **`LookAt` colinear warning**: With the camera directly above the target,
  `LookAt(target, Vector3.Up)` warns "Target and up vectors are colinear" every frame.
  Use a horizontal up vector (e.g. `Vector3.Back`) when the pitch is near vertical.
- **Anchor presets**: `SetAnchorsPreset(RightWide)` only sets anchors, leaving offsets at
  zero (zero-width panel). Use `SetAnchorsAndOffsetsPreset` and set `OffsetLeft` etc.
- **Headless viewport**: In headless mode the viewport size is 0 and screen↔world
  conversions (`Camera3D.UnprojectPosition`) return invalid values. Tests that depend on
  a real viewport (e.g. click chains) must run in GUI mode.

## Bridges with Core

| Core Interface | Adapter Implementation | File |
|-----------|------------|------|
| `IFileSystem` | `GodotFileSystem` | [FileSystem/](FileSystem/README.md) |
| `ILogger` | `GodotLogger` | [Logging/](Logging/README.md) |
| `ISndSceneHost` (internal) / `ISndSceneReadAccess` (public) | `GodotSndManager` | [Snd/](Snd/README.md) |
| `INodeFactory` | `GodotPackedSceneNodeFactory` | [Snd/](Snd/README.md) |
| `INodeHandle` | `GodotNodeHandle` | [Snd/](Snd/README.md) |
| `IConsoleCommandHandler` | `CommandHandlerBase` + subclasses | [Console/](Console/README.md) |

## TypedData Multi-Layer Inlining

Origo.GodotAdapter references the `Origo.SourceGeneration` source generator and registers the Godot engine types at the assembly level via `[assembly: SndInlineTypes(startKind: 128, ...)]`. At compile time, the SG automatically generates extension methods (`TryGetVector2` / `AsVector3`, etc., inside the `internal` `TypedDataLayeredExtensions` class), `[ModuleInitializer]` registration logic, and KindResolver/Converter bridges.

- **Assembly load registers**: When the GodotAdapter assembly is referenced or loaded, its generated `[ModuleInitializer]` methods automatically perform Kind / Converter / TypeMap registration; no extra initialization entry point is needed. Tests force assembly loading by referencing a public type.
- **Separate adapter kind range**: Does not conflict with the Core layer's home-kind range, ensuring that `(TypedData)42` created in Core won't be misinterpreted as `Vector2` in GodotAdapter.

See [Origo.SourceGeneration documentation](../Origo.SourceGeneration/README.md) for details.

---
[↑ Back to Origo Manual](../README.md)
