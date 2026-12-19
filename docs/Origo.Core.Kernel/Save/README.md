# Save

> [↑ Back to Origo.Core.Kernel](../README.md)
> [↔ Related Tests: Save-Storage](../../Origo.Core.Tests/README.md) · [Save-Serialization](../../Origo.Core.Tests/README.md) · [Save-Meta](../../Origo.Core.Tests/README.md)

## Module Capability

Origo's persistence system. Responsible for the complete save lifecycle: payload construction, file read/write (two-phase write), snapshot management, path layout policy, and display metadata collection. Follows the "strict read, explicit failure, two-phase write" persistence contract.

## Sub-Modules

| Sub-Module | Capability | Details |
|-----------|-----------|---------|
| [Meta](Meta/README.md) | Display-metadata merge implementation | Delegate contributor adapter + registration-order merger; contributor contracts live in Contracts |
| [Serialization](Serialization/README.md) | Save serialization orchestration | BlackboardSerializer + SndSceneSerializer + SaveContext |
| [Storage](Storage/README.md) | Storage layer complete implementation | Two-phase write, strict read, path layout, snapshot management |

## This Layer's Core Files

| File | Responsibility |
|------|---------------|
| `PersistentBlackboard.cs` | Persistent blackboard: auto-saves to disk on every mutation; uses atomic write (temp file + rename + backup swap) to prevent file corruption on crash. Disk state is loaded explicitly via `LoadFromDisk()` (not at construction). Stale temp files from interrupted writes are cleaned up on load. |
| `SavePayloads.cs` | Save payload model: `SaveGamePayload` / `LevelPayload`; includes the internal `SavePayloadDisposal` used by internal boundaries to release node trees deterministically |
| `WellKnownKeys.cs` | `internal` — Blackboard key constants: `SessionTopology` / `ActiveSaveId`, etc. |
| `SaveCoordinator.cs` | Save coordinator: an independent class responsible for building save payloads, persisting progress state, managing metadata |

## Persistence Flow

```
ISndSaveOperations.RequestSaveGame(saveId)
    │
    ▼
SaveCoordinator.BuildSavePayload(...)
    ├── Collect SaveMetaBuildContext (after BeforeSave hooks)
    ├── Serialize Progress + Session blackboards, state machines, and SND scenes
    │
    ▼
DefaultSaveStorageService.WriteSavePayloadToCurrentThenSnapshot(...)
    └── Validate → Idempotency check → Two-phase write to current/ → Atomic backup-replace snapshot to save_{id}/
```

See [Storage/README.md](Storage/README.md) for the authoritative step-by-step Two-Phase Write protocol, Strict Read Rules, `.payload.sha` idempotency contract, `.extra_save_tx_*` rollback guarantees, and interrupted-snapshot `.bak` recovery rules.

## DataSourceNode Ownership

Every `DataSourceNode` tree in a `SaveGamePayload` / `LevelPayload` is owned by its caller and must be disposed when no longer needed. The framework uses `SavePayloadDisposal` at internal load/mount and write/snapshot boundaries to release temporary payloads promptly (including nodes created only to persist progress) instead of relying on GC. Payloads obtained through the save storage service read methods are caller-owned; write methods must fully consume the node trees during the call, so callers may dispose them immediately after the method returns. A strict read that fails after decoding some files disposes the partial progress/state-machine/level node trees before rethrowing, because no payload reaches the caller.

---
[↑ Back to Origo.Core.Kernel](../README.md)
