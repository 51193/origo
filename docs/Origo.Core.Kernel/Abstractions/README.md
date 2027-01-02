# Abstractions

> [↑ Back to Origo.Core.Kernel](../README.md)

## Module Capability

Kernel-internal implementation contracts used by the runtime, SND, and adapter bridges. The stable public abstraction surface lives in `Origo.Core.Contracts`; interfaces in this layer are internal so kernel implementation details cannot become consumer API. The contracts follow the Interface Segregation Principle (ISP), and each sub-module provides a cohesive set of interfaces.

## Sub-Modules

| Area | Capability | Details |
|------|-----------|---------|
| Entity (`Abstractions/Entity/`) | Internal SND entity lifecycle contract | `IEntityLifecycle` (internal); public entity role interfaces live in [Origo.Core.Contracts/Abstractions/Entity](../../Origo.Core.Contracts/Abstractions/Entity/README.md) |
| Scene (`Abstractions/Scene/`) | Internal SND scene orchestration contracts | `ISndSceneAccess` / `ISndSceneHost` / `IOwningSessionBindable` (internal); public `ISndSceneReadAccess` and scene design decisions live in [Origo.Core.Contracts/Abstractions/Scene](../../Origo.Core.Contracts/Abstractions/Scene/README.md); context-binding `ISndContextAttachableSceneHost` lives in [Snd/Scene](../Snd/Scene/README.md) |

### Why `IEntityLifecycle` is defined separately

Lifecycle hook triggering is controlled by the framework layer. Putting `RecoverForLifecycle`, `FireXxxHooks`, `ReleaseStrategiesOnly`, and `TeardownOnly` in a separate internal interface:
- keeps `ISndEntity` (business-facing) free of lifecycle orchestration capability;
- lets `SndEntityFactory` and `SessionRun` orchestrate batches uniformly through `IEntityLifecycle`;
- lets the Godot adapter's `GodotSndEntity` implement the interface by delegating to an inner `SndEntity`.

> Public entity, session, scene, state-machine, SND companion, and leaf contracts
> live in the stable contract package
> [Origo.Core.Contracts](../../Origo.Core.Contracts/Abstractions/README.md).

## Interface Hierarchy

```
IBlackboard  IConsole*  IFileSystem  ILogger  INode*  (Contracts)
IOrigoFrameDriver (Contracts)

ISessionManager  ISessionRun → IStateMachineContainer

ISndEntity ─── ISndDataAccess + ISndNodeAccess + ISndStrategyAccess
                + ISndActiveStrategyAccess + ISndObserverStrategyAccess

IEntityLifecycle                (Standalone internal interface, framework-internal, not a sub-interface of ISndEntity)

ISndContext ··· typed facets › State (blackboards + state machines)
                + Runtime (deferred + console) + Persistence (save + lifecycle)
                + Content (templates + file access + entry path)
                + ISndFileAccess + ISndArchiveFileAccess
                + IStateMachineContext

ISndSceneHost (internal) ─── ISndSceneAccess (internal)

IStateMachine ⟷ IStateMachineContext ⟷ IStateMachineContainer
                    │ (inherits ISndBlackboardAccess + ISndDeferredActions)
```

## Design Principles

- **Interface Segregation**: Large interfaces are split into small interfaces; consumers depend only on what they need (e.g., a strategy depends only on `ISndDataAccess`, not `ISndNodeAccess`)
- **Platform-agnostic**: All interfaces use only `System.*` types (`object` replaces `Godot.Node`)
- **public whitelist**: Do not expose interfaces preemptively for "maybe useful in the future"; every public interface must have a clear cross-assembly consumer
- **internal implementation interfaces**: e.g., `IEntityLifecycle` and `ISndSceneHost` are internal, used only within Core and adapter bridges

## This Layer's Files

This directory contains only sub-directories; there are no direct `.cs` files.

---
[↑ Back to Origo.Core.Kernel](../README.md)
