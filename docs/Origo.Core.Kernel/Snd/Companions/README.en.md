# Companions

> [↑ Back to Snd](../README.en.md)

## Overview
The companion object layer for `SndContext`. Each companion is `internal sealed class` implementing one role interface exposed through the `ISndContext` typed facets. Most companions hold a back-reference to `SndContext` to access framework internal state; `SndContextFileAccess` / `SndContextArchiveFileAccess` are the exception — they inject their I/O dependencies directly (`IDataSourceIoGateway`, `IFileMetaAccess`, `IPathResolver`, etc.) and do not reference `SndContext`. `SndContextTemplateAccess` additionally loads template/alias maps and resolves entity-list JSON files through the I/O dependencies held by `SndContext`.

## Included Files

| File | Implements | Corresponding Property |
|------|-----------|------------------------|
| `SndContextBlackboardAccess.cs` | `ISndBlackboardAccess` | `ISndContext.State.Blackboard` |
| `SndContextRuntime` (nested in `SndContext.cs`) | `ISndContextRuntime` | `ISndContext.Runtime` (forwards to the two companions above) |
| `SndContextState` (nested in `SndContext.cs`) | `ISndContextState` | `ISndContext.State` (forwards to the state companions) |
| `SndContextPersistence` (nested in `SndContext.cs`) | `ISndContextPersistence` | `ISndContext.Persistence` (forwards to the save, lifecycle, archive-file, and path members) |
| `SndContextContent` (nested in `SndContext.cs`) | `ISndContextContent` | `ISndContext.Content` (forwards to the template, file-access, and entry-path members) |
| `SndContextDeferredActions.cs` | `ISndDeferredActions` | `ISndContext.Runtime.Deferred` |
| `SndContextTemplateAccess.cs` | `ISndTemplateAccess` | `ISndContext.Content.Template` |
| `SndContextConsoleAccess.cs` | `ISndConsoleAccess` | `ISndContext.Runtime.ConsoleAccess` |
| `SndContextStateMachineAccess.cs` | `ISndStateMachineAccess` | `ISndContext.State.StateMachines` |
| `SndContextSaveOperations.cs` | `ISndSaveOperations` | `ISndContext.Persistence.Save` |
| `SndContextLifecycleOperations.cs` | `ISndLifecycleOperations` | `ISndContext.Persistence.Lifecycle` |
| `SndContextStateMachineContext.cs` | `IStateMachineContext` | `ISndContext.State.StateMachineContext` |


## Design Decisions

### Why companion objects
`SndContext` aggregates 10+ role capabilities. Companion objects keep `ISndContext` clean — it only exposes companion properties without inheriting any role interface. Most companions hold a back-reference to access framework internal state; the two file-access companions inject their I/O dependencies directly (no `SndContext` reference).

### Why companions are internal
Framework implementation details. Host/UI code accesses via `ISndContext` companion properties; strategy hooks receive the capability views from `SndContext`, not the companions. Marking companions `internal` prevents hard dependencies on concrete implementation types.

### Why companions back-reference SndContext
Companions need access to `SndContext` internal state (`_systemRun`, `_progressRun`, etc.). Direct reference avoids exposing internals as public interface members.

---
[↑ Back to Snd](../README.en.md)
