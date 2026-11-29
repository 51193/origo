# Origo.Core.Kernel

> [↑ Back to Origo Manual](../README.en.md)

## Module Overview

**Origo.Core.Kernel** is Origo's kernel implementation assembly, packaged inside
`Origo.Core`. It references
only `Origo.Core.Contracts` and carries runtime construction, SND internals,
persistence/storage, data-source codecs and factory, console routing, vendored
noise, deferred scheduling, and the internal `Origo.Core.Kernel.Ports`.
The assembly is embedded in the `Origo.Core` package as a compile asset but exports no types, so its implementation stays off the consumer API.

## Subsystems

| Subsystem | Capability | Details |
|-----------|------------|---------|
| [Abstractions](Abstractions/README.en.md) | Internal framework contracts | Entity lifecycle, node host, scene host/access, and session binding |
| [DataSource](DataSource/README.en.md) | Data-source implementation | JSON/Map codecs, factory, I/O gateway, converters, and path/file access |
| [Runtime](Runtime/README.en.md) | Runtime lifecycle and console | System/Progress/Session layers, frame queues, and console routing |
| [Save](Save/README.en.md) | Persistence implementation | Save coordinator, payloads, strict readers, atomic writes, and storage layout |
| [Snd](Snd/README.en.md) | SND implementation | Context/world, entity aggregate, scene host, strategy pool/managers, and observer topology |
| [StateMachine](StateMachine/README.en.md) | State-machine implementation | Stack machine and persistence models |
| [Ports](Ports/README.en.md) | Kernel-shell ports | Internal host-construction ports exposed to shell assemblies via `InternalsVisibleTo` |
| [Scheduling](Scheduling/README.en.md) | Deferred scheduling implementation | `ActionScheduler` + `ConcurrentActionQueue` |
| [Addons](Addons/README.en.md) | Vendored third-party libraries | FastNoiseLite noise implementation |

## Files at This Level

This directory contains only sub-directories and no direct `.cs` files.

## Architecture Constraints

- **Contracts-only dependency**: Kernel references neither `Origo.Core`, `Origo.GodotAdapter`, `Origo.ConsoleBridge`, nor any Godot assembly.
- **No exported types**: the kernel assembly exports no public types; consumers use Contracts and the Core shell facade and cannot name the internal implementation types (ordinary consumers; see the compile-boundary scope note).
- **Internal ports**: `Origo.Core.Kernel.Ports` members are internal and exposed to shell assemblies and tests only through `InternalsVisibleTo`.
- **Embedded assembly**: `Origo.Core` references the kernel project with `PrivateAssets="all"` and packs the assembly into its own `lib/`; there is no separate `Origo.Core.Kernel` package dependency.

## Dependency Direction

```
Origo.Core.Contracts
        ▲
        │
Origo.Core package
  ├── Origo.Core shell
  └── Origo.Core.Kernel assembly (internal)
```

---
[↑ Back to Origo Manual](../README.en.md)
