# Persistence Flow

> [↑ Back to usage](README.md)

## Overview

Origo's save system follows **strict read, explicit failure, two-phase write** contracts. All file I/O goes through `IDataSourceIoGateway`; direct `File.*` API calls are forbidden.

## File Layout

```
{saveRoot}/
├── current/                              # Active save (temporary, runtime state)
│   ├── .write_in_progress                # Write-in-progress marker
│   ├── .payload.sha                     # Combined payload + extra/ SHA-256 (idempotent dedup)
│   ├── progress.json                    # Progress blackboard (global progress + full session topology)
│   ├── progress_state_machines.json      # Progress-level state machine snapshot
│   ├── meta.map                         # Display metadata + format version (when present)
│   ├── extra/                           # Strategy archive files (follow save lifecycle)
│   └── level_{id}/                      # Per-level data
│       ├── snd_scene.json               # Level three-piece set:
│       ├── session.json                 #   - Scene entity list
│       └── session_state_machines.json   #   - Session blackboard
│                                         #   - Session state machines
├── save_001/                            # Snapshot save 1
│   ├── extra/                           # Strategy archive files (follow save lifecycle)
│   └── ... (same structure as above)
├── save_002/                            # Snapshot save 2
│   ├── extra/
│   └── ...
└── save_.../
```

Save IDs use lowercase ASCII letters, digits, `.`, `_`, and `-`; they must not end in `.tmp` or `.bak` (reserved for snapshot staging/backup) and must not be dot-only or end with `.` (Windows strips a trailing period). Mixed-case IDs are rejected because `save_{id}/` is the same directory as a differently-cased ID on default Windows/macOS file systems; level IDs follow the same lowercase, path-safe rule because they name `level_{id}/`. Legacy mixed-case or trailing-period level directories are preserved by the writer for explicit migration and are rejected on load with an error naming the directory and the rename instruction (`level_Town` → `level_town`, plus the matching session topology entry when that level is referenced). A process crash between the two rename steps is recovered when the slot is next listed or read: a complete `save_{id}.bak/` is restored as `save_{id}/`; incomplete staging/backup directories are not exposed as slots. When the only remaining copy is a backup that is complete except for a legacy level-directory name, the read reports the same migration error naming the backup path and every offending directory, while listing leaves that backup out of the slot list; after the documented rename inside the backup and topology update, the next read promotes and loads it.

## Two-Phase Write

The write starts with an idempotent-skip check after validating the payload:
when `current/` has no `.write_in_progress` marker, both `current/.payload.sha`
and the target snapshot's `.payload.sha` exist, and both match the current
payload plus the policy's `extra/` side hash, no file is written. Partial
checkpoints delete `current/.payload.sha` so a subsequent full save always
writes the updated state.

The combined hash is computed before any file is written, so payload text that
cannot round-trip fails there with no disk side effects: canonical node hashing
rejects an unpaired UTF-16 surrogate (JSON strings cannot carry it losslessly —
the encoder would replace it with U+FFFD), and a mismatched
`SaveGamePayload.SaveId` target is rejected before hashing as well.

The extra/ side of the combined hash is canonical: a format tag and the file
count frame the feed, and each relative file name and content hash is
length-prefixed. Two distinct extra-file sets therefore cannot hash-equal by
moving bytes across a name/content boundary, and a changed extra/ set always
rewrites the snapshot instead of being skipped as an unchanged retry.

The write target id must be non-empty because it names `save_{id}/`. A payload
whose `SaveGamePayload.SaveId` is non-empty must equal the target id: the write
fails with `ArgumentException` when they differ (including a set payload id with
an empty target), and an empty `SaveId` means the target id names the slot.

### Phase 1: Write to current/

1. Validate the payload and verify no case-variant legacy level directories
   conflict with live level IDs before mutating `current/`.
2. Create `current/.write_in_progress` and invalidate any stale
   `current/.payload.sha`.
3. Write `progress.json` and `progress_state_machines.json`.
4. Write `meta.map` with custom display metadata plus `origo.format_version`
   when display metadata exists or the framework format is newer than v1. A
   no-metadata v1 save may omit `meta.map`; the reader maps the missing marker
   to version 1. A framework-reserved `origo.*` key is never exposed as display
   metadata.
5. For each level, write `snd_scene.json`, `session.json`, and
   `session_state_machines.json`. The payload dictionary key must equal the
   level's `LevelId`; level directories not present in the payload are pruned.
6. Write `current/.payload.sha` with the combined payload + extra/ hash while
   keeping `current/.write_in_progress` continuously in place through Phase 2,
   so a crash before the snapshot finishes never exposes an unsnapshotted write.

### Phase 2: Snapshot to save_{id}/

1. Prepare `save_{id}.tmp/` (delete a stale staging directory first).
2. Recursively copy `current/` into the staging directory. The root
   `.write_in_progress` marker is skipped; a file with that name below `extra/`
   is user data and is copied.
3. If `save_{id}/` exists, delete a stale `.bak` and rename `save_{id}/` to
   `save_{id}.bak/`.
4. Atomically rename `save_{id}.tmp/` to `save_{id}/`. If the rename fails, try
   to restore `.bak/` to `save_{id}/`; if rollback also fails, keep `.bak/` and
   report both failures.
5. After the new snapshot is installed, delete `save_{id}.bak/` on a best-effort
   basis (a transient failure logs a warning without rolling back or sticking
   the write marker; the next overwrite save or `DeleteSave` cleans it up).
6. After the snapshot succeeds, delete `current/.write_in_progress`. If the
   snapshot fails, leave the marker in place so the next read of `current/` is
   rejected; the failure is logged and rethrown.

A partial checkpoint (`WriteLevelPayloadOnlyToCurrent` or
`WriteProgressOnlyToCurrent`) writes only one component. It refuses to start
when `current/.write_in_progress` already exists, because that marker belongs to
an interrupted write of another component; deleting it after the partial write
would declare the whole directory healthy while the other component remained
half-written. The call fails before writing, leaves the marker in place, and
requires a full payload write or an explicit recovery before partial
checkpoints are accepted again.

The backup is never deleted before the new snapshot is installed. A crash
between the two renames leaves a complete `.bak` that the next list or direct
snapshot read restores as the real slot; `.tmp` is never listed as a save. A
backup that is complete except for a legacy level-directory name is not
promoted: a direct read reports the migration error with the backup path and
the offending directories, and listing leaves it out of the slot set.

## Strict Read Rules

| Condition | Behavior |
|-----------|----------|
| `current/` has `.write_in_progress` | Throw `InvalidOperationException` (interrupted write; must be handled first) |
| All three level files missing | Treated as "no save for this level" (`null`) |
| Level three files partially present | Throw exception (data corruption) |
| `progress.json` missing on a full payload read | Throw exception; the narrow `ReadProgressNodeFromSnapshot` probe returns `null` |
| Format version below 1 or newer than supported | Throw exception (0/negative is corrupt data; a newer version cannot be parsed) |
| A level-directory name is not a valid level identity | Throw exception naming the legacy director(y/ies) and instructing the lowercase/path-safe rename; do not silently skip legacy data. Snapshot read recovery applies the same rule when a legacy name is the only defect in an interrupted `.bak` backup, naming the actual backup path instead of reporting a missing `progress.json` |
| Topology and payload levels disagree | Throw exception (a referenced level has no payload, or a payload level is not referenced) |
| No level directories at all | Not a valid written save (the writer requires the active level); a full payload read fails on the missing active level. "No saves yet" is the business-layer signal from `ListSaves`/`HasContinueData`, not a reader result. |

## JSON Format Reference

### progress.json

The progress blackboard is a flat map where each key is a `TypedData` value. `origo.session_topology` is a required key.

```json
{
  "origo.session_topology": {
    "type": "String",
    "data": "__foreground__=default=false"
  }
}
```

### session.json

The session blackboard uses the same format as progress: a flat map `{key: TypedData}` structure. An empty blackboard is written as `{}`.

```json
{
  "high_score": { "type": "Int32", "data": 150 }
}
```

### snd_scene.json

Scene entities are a JSON array of `SndMetaData`. Each element contains `name`, `node`, `strategy`, `data`.

```json
[
  {
    "name": "Player",
    "node": { "pairs": { "root": "player" } },
    "strategy": {
      "lifecycle_indices": ["game.player_control"],
      "active_indices": [],
      "observer_indices": []
    },
    "data": {
      "pairs": {
        "hp": { "type": "Int32", "data": 100 },
        "position": { "type": "Single", "data": 320.0 }
      }
    }
  }
]
```

### TypedData Value Format

```json
{ "type": "TypeName", "data": value }
```

- `Int32` / `Single` / `Boolean` / `String` → JSON primitive type values
- Array types → JSON arrays

> **Note**: Blackboard TypedData is a flat map (no `pairs` wrapper), while entity data in `SndMetaData` and templates uses the `{ "pairs": { key: TypedData } }` nested structure. The two must not be confused.

## Save Structure

### SaveGamePayload

```csharp
SaveGamePayload {
    SaveId,                     // Save slot ID (must equal a non-empty write target when set; empty lets the target name the slot)
    ActiveLevelId,              // Current active level
    ProgressNode,               // Progress blackboard: global progress + session topology (DataSourceNode)
    ProgressStateMachinesNode,  // Progress-level state machines
    CustomMeta,                 // Display metadata dictionary
    Levels: {                   // All level data (key = levelId; no duplicate levelId entries — the framework validates levelId uniqueness before building the payload)
        {levelId}: LevelPayload {
            LevelId,
            SndSceneNode,               // Scene entity list
            SessionNode,                // Session blackboard
            SessionStateMachinesNode    // Session state machines
        }
    }
}
```

> **Node ownership**: Every `DataSourceNode` tree inside a `SaveGamePayload` / `LevelPayload` must be disposed by its owner. The framework releases temporary payloads it creates at internal load/mount and write/snapshot boundaries; payloads returned by the save storage service read methods are owned by the caller, and write methods must consume their node trees during the call.

## Save API

### Requesting a Save

Persistence is a host/UI operation: strategy hooks, including runtime hooks,
do not expose save/load/switch/delete requests. Gameplay signals the host
through a session/progress blackboard or a host-owned request queue; the host
calls the persistence API at a frame boundary (see
[Host-Owned Persistence and Lifecycle](strategy-lifecycle.md#host-owned-persistence-and-lifecycle)).

```csharp
// Host/UI code holding the full ISndContext:
ctx.Persistence.Save.RequestSaveGame("my_save_id");
ctx.Persistence.Save.RequestSaveGameAuto();

// ProgressRun handles these requests:
// - Snapshot current/extra/ so any BeforeSave archive mutations roll back if
//   a later hook or payload/snapshot write fails before commit
// - Run BeforeSave hooks on foreground and background sessions (flushing data
//   and writing save-scoped extra/ files)
// - Invoke registered ISaveMetaContributor instances after BeforeSave hooks so
//   display metadata observes flushed state
// - Collect Progress/Session blackboards, state machines, and SND scenes
// - Two-phase write to current/ then atomic snapshot to save_{id}/, committing
//   the extra/ transaction once the snapshot succeeds
```

### Requesting a Load

Load requests pre-validate the target snapshot (format version, payload
readability, and level/topology integrity) or entry configuration before
tearing down the active progress run or modifying `current/`. An invalid,
corrupt, or future-version save fails fast while leaving the running session
intact.

```csharp
// Host/UI code holding the full ISndContext:
ctx.Persistence.Save.RequestLoadGame("my_save_id");        // Load a specific slot
ctx.Persistence.Lifecycle.RequestContinueGame();           // Try to continue the game
ctx.Persistence.Lifecycle.RequestLoadInitialSave();        // Load the initial save
ctx.Persistence.Lifecycle.RequestLoadMainMenuEntrySave();  // Load the main menu entry save
```

### Enumerating Saves

```csharp
// Host/UI code holding the full ISndContext:
// Get all save slot IDs
var ids = ctx.Persistence.Save.ListSaves();

// Get save slots + display metadata (for save selection UI)
var entries = ctx.Persistence.Save.ListSavesWithMetaData();
// entries[i].SaveId → "001"
// entries[i].MetaData → { "play_time": "2h30m", "level": "town" }
```

### Deleting a Save

```csharp
// Host/UI code holding the full ISndContext:
// Synchronously delete an inactive slot and its .tmp/.bak remnants
ctx.Persistence.Save.DeleteSave("old_slot");
```

Deletion rejects the save currently backing the current progress run, the continue target, and any state where a persistence request is executing or pending; a missing slot throws `InvalidOperationException` explicitly. Storage-level behavior is provided by `ISaveStorageService.DeleteSave`.

### Observing Persistence Completion

```csharp
// Host/UI code holding the full ISndContext:
// Whether a save/load/continue/switch/bootstrap-entry request is executing or pending
bool persistenceIdle = ctx.Runtime.IsPersistenceIdle;

// Whether the main-menu entry enqueued by Bootstrap() mounted successfully
bool bootstrapped = ctx.Persistence.Lifecycle.IsBootstrapCompleted;
```

Runtime/save strategy hooks (`IStrategyContext`, `IBeforeSaveContext`) can observe the same state via `ctx.IsPersistenceIdle` and `ctx.GetPendingPersistenceRequestCount()` on `ISndDeferredActions` without orchestrating it. Host/UI code can also subscribe to `ISndSaveOperations.SaveCompleted` / `LoadCompleted` and `ISessionManager.ForegroundSessionChanged` instead of polling:

- `SaveCompleted` and `LoadCompleted` fire only after the workflow succeeds and the pending persistence request count decrements, so `IsPersistenceIdle` is already `true` (when no other requests are queued) and follow-up calls such as `DeleteSave` are permitted directly inside handlers. Reentrant `Shutdown()` inside `SaveCompleted` or `LoadCompleted` throws `InvalidOperationException` so callbacks cannot tear down the context mid-notification.
- `LoadCompleted` receives the loaded slot ID (`"000"` for the initial save, or `""` for a synthetic main-menu entry load).
- `ForegroundSessionChanged` fires through the unified runtime-lifetime `ISessionManager` facade (`runtime.SessionManager` and `session.SessionManager`) after foreground mount, entity spawn, and topology sync complete (or `null` when the foreground session tears down).

These properties are observation-only; they provide no wait, flush, or execution entry point. Callers still advance the frame thread through `IOrigoFrameDriver.DriveFrame`. When an entry load fails, `DriveFrame` propagates the exception under fail-fast; `IsBootstrapCompleted` stays false while the request count still returns to zero on the exception path.

## meta.map Display Metadata

Display metadata is separated from business data. `meta.map` only stores the minimal summary information needed for the save selection UI:

```
save_id: my_save_001
level_name: Town
play_time: 2h30m
player_name: Alice
```

Custom metadata is contributed through the `ISaveMetaContributor` interface, registered via `ctx.Persistence.Save.RegisterSaveMetaContributor(...)`:

```csharp
// Contributor implementation
class MySaveMetaContributor : ISaveMetaContributor
{
    public IReadOnlyDictionary<string, string> Contribute(in SaveMetaBuildContext context)
    {
        return new Dictionary<string, string>
        {
            ["play_time"] = CalculatePlayTime(),
            ["player_name"] = context.Progress?.TryGet<string>("player_name").value ?? ""
        };
    }
}

// Registration (host setup, for example OrigoDefaultEntry.ConfigureSaveMetadataContributors)
ctx.Persistence.Save.RegisterSaveMetaContributor(new MySaveMetaContributor());
// A delegate overload can also be used:
ctx.Persistence.Save.RegisterSaveMetaContributor((context) => new Dictionary<string, string>
{
    ["custom"] = "value"
});
```

## Path Policy

`ISavePathPolicy` controls directory and file layout. It is a **Kernel-only extension point**: it is not part of the published shell API, no shell/adapter host option accepts a custom policy, and package consumers use the default layout. The shape below documents the repository implementation contract; do not depend on it from package-only game code.

```csharp
internal interface ISavePathPolicy
{
    string GetCurrentDirectory();
    string GetSaveDirectory(string saveId);
    string GetProgressFile(string baseDir);
    string GetProgressStateMachinesFile(string baseDir);
    string GetCustomMetaFile(string baseDir);
    string GetLevelDirectory(string baseDir, string levelId);
    string GetLevelSndSceneFile(string levelDirectory);
    string GetLevelSessionFile(string levelDirectory);
    string GetLevelSessionStateMachinesFile(string levelDirectory);
    string GetWriteInProgressMarker(string baseDir);
    string GetPayloadShaFile(string baseDir);
    string GetExtraDirectory(string baseDir);
    IReadOnlyList<string> EnumerateSaveIds(IFileMetaAccess metaAccess, string saveRootPath);
    IReadOnlyDictionary<string, string> EnumerateInterruptedSnapshots(
        IFileMetaAccess metaAccess,
        string saveRootPath);
    string? TryGetLevelIdFromDirectory(string directoryPath);
}
```

`EnumerateSaveIds` is the slot enumeration hook for a custom layout; `EnumerateInterruptedSnapshots` maps each save ID to the actual backup directory path used by interrupted-snapshot recovery, and `TryGetLevelIdFromDirectory` is the inverse mapping used when discovering level payloads and checking snapshot completeness. The default implementations recognize the standard `save_`, `level_`, and `.bak` naming; a custom policy overrides the applicable hooks so `ListSaves`, `ListSavesWithMetaData`, direct loads, and recovery see the same slots and levels that writes created. `GetExtraDirectory` is also used by extra-file restore and the idempotency side hash, so a policy that renames `extra/` remains consistent across save and load.

Directory/slot members may rename any directory segment. File-path members must keep the suffix that routes their content type (`.json`, `.map`, `.sha`, `.write_in_progress`): all payload file content goes through `IDataSourceIoGateway` suffix routing, so a custom policy that renames `progress.json` to another suffix makes every subsequent write/read fail with an explicit "no codec configured" error.

The default implementation `DefaultSavePathPolicy` → `SavePathLayout` provides the standard layout.

## Related Documents

- [Session Model](session-model.md) — Relationship between Session and saves
- [Architecture Overview](../architecture/overview.md) — Persistence's position in the overall architecture

---
[↑ Back to usage](README.md)
