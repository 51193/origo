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
    ├── BuildSaveMetaContext()
    │       └── Collect SaveMetaBuildContext (saveId, levelId, blackboard, scene)
    ├── SerializeProgress()  →  progress.json
    ├── SerializeSession()   →  session.json
    └── BuildSndScene()  →  snd_scene.json
    │
    ▼
SaveGamePayload (complete save object)
    │
    ▼
SavePayloadWriter.WriteToCurrent(handle, payload, keepTransactionMarker: true)
    ├── Validate payload and check for case-variant level directories
    ├── Create .write_in_progress marker & invalidate current/.payload.sha
    ├── Write current/progress.json + progress_state_machines.json
    ├── Write current/level_*/snd_scene.json
    ├── Write current/level_*/session.json
    ├── Write current/level_*/session_state_machines.json
    ├── Write current/meta.map (display metadata and origo.format_version; a no-metadata v1 save may omit it)
    └── Keep .write_in_progress active across .payload.sha write and snapshot
    │
    ▼
DefaultSaveStorageService.WriteSavePayloadToCurrentThenSnapshot(...)
    ├── Validate payload, recover pending .extra_save_tx_rollback, and skip if no marker & both current/ + save_{id}/.payload.sha match
    ├── Write current/ + current/.payload.sha under one continuous .write_in_progress marker
    ├── Copy current/ → save_{id}.tmp/
    ├── Backup-replace: rename old save_{id}/ → save_{id}.bak/ → rename save_{id}.tmp/ → save_{id}/ → best-effort delete save_{id}.bak/
    └── Delete .write_in_progress marker
```

> Note: `current/.payload.sha` is written under the same continuous `.write_in_progress` marker before the snapshot copy starts, carrying the combined hash (payload + `extra/` directory); both `current/.payload.sha` and `save_{id}/.payload.sha` are verified for idempotent dedup.

> Save IDs must not end in `.tmp` or `.bak`: those suffixes are reserved for the staging and backup directories above. A crash between the two renames is recovered when the slot is next listed or read; a complete `.bak` is restored as the real slot, and incomplete staging/backup directories are never listed as saves. A backup whose only defect is a legacy level-directory name is not promoted; a direct read reports the actionable migration error naming the backup path instead.

## Strict Read Rules

- **current/ has `.write_in_progress`** → throw exception (previous write interrupted; needs handling)
- **Level three files partially present** → throw exception (data corruption)
- **progress.json or progress_state_machines.json missing on a full payload read** → throw exception; the narrower `ReadProgressNodeFromSnapshot` probe returns `null` when the snapshot has no progress file, because it does not claim a complete save exists
- **Format version below 1** → throw exception (the initial format is version 1; a no-metadata v1 save may omit the key, so an explicit 0/negative value is corrupt data)
- **Format version newer than the supported one** → throw exception (refuses to load future saves)
- **A level referenced by the topology has no payload** (foreground or background) → throw exception (an inconsistent topology; both foreground and background reject the silent fallback to an empty session)
- **A payload level not referenced by the topology** → throw exception (an unreferenced level would otherwise be read and silently ignored, losing its state on the next save)
- **A level directory whose name is not a valid level identity** (legacy mixed case or trailing period) → throw a migration error that names the director(y/ies) and instructs the lowercase/path-safe rename; the writer preserves such legacy data for explicit migration, so the reader neither skips it silently nor exposes a raw path-validation error. Snapshot read recovery raises the same error when a legacy level directory is the only reason an interrupted `.bak` backup cannot be promoted

## DataSourceNode Ownership

Every `DataSourceNode` tree in a `SaveGamePayload` / `LevelPayload` is owned by its caller and must be disposed when no longer needed. The framework uses `SavePayloadDisposal` at internal load/mount and write/snapshot boundaries to release temporary payloads promptly (including nodes created only to persist progress) instead of relying on GC. Payloads obtained through the save storage service read methods are caller-owned; write methods must fully consume the node trees during the call, so callers may dispose them immediately after the method returns. A strict read that fails after decoding some files disposes the partial progress/state-machine/level node trees before rethrowing, because no payload reaches the caller.

---
[↑ Back to Origo.Core.Kernel](../README.md)
