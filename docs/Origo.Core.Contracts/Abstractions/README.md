# Abstractions

> [↑ Back to Origo.Core.Contracts](../README.md)

## Module Capability

Base abstraction layer of Origo.Core.Contracts: leaf interfaces implemented by
platform hosts. Every interface uses only `System.*` types and references no Core
runtime implementation or concrete adapter.

## Sub-modules

| Sub-module | Capability | Details |
|------------|------------|---------|
| [Blackboard](Blackboard/README.md) | Key-value blackboard contract | `IBlackboard` |
| [Console](Console/README.md) | Console input/output abstraction | `IConsoleInputSource` + `IConsoleOutputChannel` |
| [Entity](Entity/README.md) | SND entity role contracts | `ISndEntity` and narrow interfaces |
| [FileSystem](FileSystem/README.md) | Platform file-system and path abstraction | `IFileSystem` + `IPathResolver` |
| [Lifecycle](Lifecycle/README.md) | Session lifecycle contracts | `ISessionManager` + `ISessionRun` |
| [Logging](Logging/README.md) | Engine-agnostic logging interfaces | `ILogger` + `ILogger<TCategory>` + `LogLevel` |
| [Node](Node/README.md) | Engine node abstraction | `INodeFactory` + `INodeHandle` |
| [Runtime](Runtime/README.md) | Runtime host and frame-driver contracts | `IOrigoFrameDriver` + `IOrigoRuntime` + `ISndWorldAccess` |
| [Scene](Scene/README.md) | Read-only scene-access contract | `ISndSceneReadAccess` |
| [Snd](Snd/README.md) | SND companion contracts | `ISnd*` role interfaces (blackboard, deferred, template, console, state-machine, save, lifecycle, file, archive) |
| [StateMachine](StateMachine/README.md) | State-machine contracts | `IStateMachine` + `IStateMachineContainer` + `IStateMachineContext` |

## Files at This Level

This directory contains only sub-directories and no direct `.cs` files.

---
[↑ Back to Origo.Core.Contracts](../README.md)
