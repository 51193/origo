# Snd

> [↑ Back to Origo.Core.Contracts](../README.md)

## Module Capability

SND contract layer. It contains the TypedData inline-storage/access model,
the entity metadata model, the stable strategy base classes, internal entity
capability contracts, the host/UI `ISndContext` facade, and the
capability-scoped strategy hook views.

## Sub-modules

| Sub-module | Capability | Details |
|------------|------------|---------|
| [Metadata](Metadata/README.md) | TypedData and entity metadata model | TypedData / SndMetaData / NodeMetaData / StrategyMetaData / DataMetaData / SndMetaFluentBuilder |

## Compact Areas Folded Here

- **Entity (`Entity/`)**: `internal` entity capability contracts shared by public strategy base classes and kernel/adapter implementations via `InternalsVisibleTo` (`ISndEntityRawSubscription`).
- **Strategy (`Strategy/`)**: stable strategy base classes, structured active-strategy results, and source-generator attributes (`BaseStrategy`, `LifecycleStrategyBase`, `ActiveStrategyBase`, `ActiveStrategyJsonBase`, `ActiveStrategyResult`, `ActiveStrategyResults`, `ActiveStrategyResultJsonConverter`, `ObserverStrategyBase`, `ObserveDataAttribute`, `StrategyIndexAttribute`).

## Files at This Level

| File | Responsibility |
|------|----------------|
| `ISndContext.cs` | Host/UI SND facade: Bootstrap + Shutdown + four typed facets |
| `ISndContextRuntime.cs` | Runtime facet: deferred actions + console access |
| `ISndContextState.cs` | State facet: blackboards + state machines + state-machine context |
| `ISndContextPersistence.cs` | Persistence facet: save + lifecycle + save-internal files + save paths |
| `ISndContextContent.cs` | Content facet: templates + static file access + entry config path |
| `IStrategyHookContext.cs` | Common capability base shared by `IStrategyContext`, `IBeforeSaveContext`, and `IBeforeQuitContext` (blackboards, structured logging, and read-only archive/content access) |
| `IStrategyContext.cs` | Runtime hook view: game state, deferred work, progress state machines, and read-only archive/content; persistence/lifecycle orchestration stays on the host/UI `ISndContext` |
| `IBeforeSaveContext.cs` | BeforeSave hook view: blackboards, deferred work, read-only content, and `ISndArchiveFileAccess` only during the save window that created the view |
| `IBeforeQuitContext.cs` | BeforeQuit hook view: blackboards and read-only content/archive files (omits deferred scheduling) |
| `IStrategyContentReadAccess.cs` | Read-only static content, template cloning, and template/entity-list resolution for strategy hooks (inherits `ISndFileReadAccess` and `ISndTemplateReadAccess`) |

This directory also contains the Entity, Metadata, and Strategy sub-directories.

---
[↑ Back to Origo.Core.Contracts](../README.md)
