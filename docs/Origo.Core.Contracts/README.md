# Origo.Core.Contracts

> [↑ Back to Origo Manual](../README.md)

## Module Overview

**Origo.Core.Contracts** is Origo's stable consumer contract package: platform-
independent public interfaces, pure data, and extension contracts without
runtime construction, persistence, console routing, or Godot dependencies.
Shell assemblies and the embedded kernel assembly reference this contract layer
so consumers can compile against it.

## Subsystems

| Subsystem | Capability | Details |
|-----------|------------|---------|
| [Abstractions](Abstractions/README.md) | Platform-independent base abstractions | Logging, console I/O, file-system/path, node, frame-driver, runtime host, lifecycle, entity, scene, and state-machine contracts |
| [Runtime](Runtime/README.md) | Console tooling contracts | `IConsoleCommandHandler`, `CommandInvocation`, and the argument-validation base class |
| [Blackboard](Blackboard/README.md) | Shared blackboard implementation | In-memory `IBlackboard` implementation used by shell and kernel |
| [Logging](Logging/README.md) | Shared logging implementation | `Logger<T>`, `LogMessageBuilder`, and `NullLogger` |
| [Serialization](Serialization/README.md) | Shared type mapping | `TypeStringMapping` |
| [DataSource](DataSource/README.md) | Data-source contracts | Tree data node, I/O gateway, file-meta contract, converter bases, and registry |
| [Snd](Snd/README.md) | SND data contracts | TypedData, metadata, ISndContext, strategy bases, and internal entity query contracts |
| [Save](Save/README.md) | Save contracts | Display-meta contributors and save-slot entries |

## Compact Contract Areas (No Sub-Entry)

- **StateMachine (`StateMachine/`)**: `StateMachineStrategyBase` and per-operation `StateMachineContext` (interfaces live in [Abstractions/StateMachine](Abstractions/StateMachine/README.md); kernel stack implementation in [Origo.Core.Kernel/StateMachine](../Origo.Core.Kernel/StateMachine/README.md)).
- **Utility (`Utility/`)**:
  - `PathUtility.cs` — `Combine` (traversal guard runs **before every branch**, including an empty-string base and `scheme://` roots; null `basePath` throws `ArgumentNullException`), `GetParentDirectory` (parent extraction + root boundary handling), `NormalizeDirectoryPath` (preserves `/`, drive roots `C:\`, and `scheme://` roots while collapsing extra trailing separators like `user:///` to `user://`; null throws `ArgumentNullException`), and `ExtractGlobSuffix` (`"*.json"` → `".json"`).
  - `ValueInference.cs` — `internal` unified string-to-typed inference (`int → long → float → bool → string`; rejects `NaN`/`Infinity`), shared by console `bb_set` / `entity_set_data`.

## Files at This Level

| File | Responsibility |
|------|----------------|
| `OrigoMeta.cs` | Framework metadata: name, version, and default banner text |
| `OrigoHostOptions.cs` | Stable configuration model for the Core shell host facade |
| `AssemblyAttributes.cs` | `[assembly: SndInlineTypes(...)]` home-host inline type registration: system primitives and string supported by TypedData |

## Architecture Constraints

- **No engine dependency**: uses only `System.*` and the .NET BCL; references no Godot or adapter assembly.
- **Stable contracts only**: interfaces, pure data, extension bases, and tooling contracts; concrete implementations stay in kernel or shell packages.
- **One dependency direction**: `Origo.Core.Contracts` references neither `Origo.Core`, `Origo.Core.Kernel`, `Origo.GodotAdapter`, nor `Origo.ConsoleBridge`.

## Dependency Direction

```
Origo.Core.Contracts ──► Origo.SourceGeneration (analyzer packaging)
        ▲
        ├──────────────────────┐
        │                      │
Origo.Core package     Origo.ConsoleBridge shell
  ├── Origo.Core shell
  └── Origo.Core.Kernel assembly (internal)
        ▲
        │
Origo.GodotAdapter
```

Adapters, the console bridge, and implementations depend on the contract
layer; the contract layer never depends on an implementation.

---
[↑ Back to Origo Manual](../README.md)
