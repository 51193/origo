# Persistence: Storage Tests

> [↑ Back to Origo.Core.Tests](README.en.md)
> [↔ Module under test: Origo.Core.Kernel/Save/Storage](../Origo.Core.Kernel/Save/Storage/README.en.md)
> [↔ Behavior under test: usage/persistence-flow](../usage/persistence-flow.en.md)

## Behavior Overview

Validates the storage layer contract of the Origo persistence system: "strict reads, explicit failures, two-phase writes."
Covers `.write_in_progress` marker, level three-file-set integrity, missing `progress.json`,
snapshot creation/read round-trip, path policy customization, idempotent deduplication, Payload model defaults,
WellKnownKeys constants, SaveFileHandle path resolution and traversal protection, the
legacy mixed-case level-directory migration failure on read (including an interrupted backup
that is complete except for the legacy level name), and the
format-compatibility promise of the in-repository golden v1 save loaded through the shell entry.

## Test File List

| File | Verification Focus |
|------|-------------------|
| `SaveStorageContractTests.cs` | Storage contract: marker, three-file-set, two-phase write, snapshot, meta.map, path policy |
| `SaveStorageAndPayloadTests.cs` | Storage and Payload integration: write/read round-trip, LevelPayload write/read, snapshot atomicity, error recovery |
| `SaveLegacyLevelMigrationTests.cs` | Full shell load path: `RequestLoadGame` on a snapshot with a legacy mixed-case level directory fails with the actionable migration error (no partial `current/` restore) and loads normally after the lowercase rename + topology rewrite; the same contract is verified when the only remaining copy is a `.bak` backup (mixed case, trailing period, case-variant suffix, retry, and listing inertness) |
| `SaveIdempotencyTests.cs` | Idempotent deduplication: Payload SHA calculation, same/different payload write/skip, SHA file management |
| `SavePathLayoutTests.cs` | Path layout: directory file path assembly under default policy and invalid parameter guards |
| `SavePathPolicyContractTests.cs` | Path policy interface contract: ISavePathPolicy injection and policy-aware verification of all storage methods |
| `SavePathResolverTests.cs` | Path resolution: SaveFileHandle relative path extraction, parent directory creation, traversal attack rejection, leaf directory name |
| `SaveGamePayloadTests.cs` | Data model: SaveGamePayload/LevelPayload defaults, multi-level access, CustomMeta |
| `SavePayloadDisposalTests.cs` | Deterministic release at internal boundaries: payload node trees and progress snapshot nodes are disposed after load/mount, save/snapshot, and switch-foreground flows |
| `SavePayloadReaderDisposalTests.cs` | Failed strict reads dispose partial progress/state-machine node trees before rethrowing |
| `WellKnownKeysTests.cs` | Constants: ActiveSaveId, SessionTopology key name correctness |
| `SaveIdValidationTests.cs` | Save id validation: `RequestSaveGame`/`RequestLoadGame`/`SetContinueTarget` reject invalid ids (path separators / out-of-range chars), accept valid ids |
| `SaveExtraFilesRoundTripTests.cs` | extra/ side-channel files: snapshot-to-current copy round-trip, structure preservation, missing/empty dir tolerance, argument validation |
| `SaveFormatVersionTests.cs` | Save format version: origo.format_version written to meta.map, versions below 1 and newer versions rejected on load, missing version key tolerated, reserved keys hidden, public save-metadata listing |
| `SaveFormatGoldenTests.cs` | Golden v1 snapshot (`Save/Golden/v1/save_goldenv1/`): current-format load through `OrigoHost`, direct load from a complete `.bak` snapshot, save missing the format-version key, and future-version rejection without a partial mount |
| `SaveSnapshotMarkerTests.cs` | Snapshot integrity: no .write_in_progress residue in snapshot directory |
| `StaleLevelDirectoryCleanupTests.cs` | Verifies that after a full save `current/` is consistent with the payload's level set — level directories of destroyed background sessions are cleaned up, not leaked into subsequent snapshots |
| `Runtime/Lifecycle/BackgroundSaveHookTests.cs` | Verifies background BeforeSave progress-blackboard writes are captured, foreground/background topology writes are overridden or restored, and topology/payload mismatches (unreferenced level, duplicate level ID) are rejected on load |

## SaveStorageContractTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `WriteSaveToCurrent_CreatesMarkerDuringWrite` | After WriteToCurrent, progress.json exists, marker deleted | persistence-flow: Phase 1 |
| `ReadSavePayloadFromCurrent_WhenNoMarker_Succeeds` | Read Payload normally without marker | persistence-flow: Strict Reads |
| `WriteSavePayloadToCurrent_WritesAllExpectedFiles` | After write, current/ contains all expected files | persistence-flow: File Layout |
| `WriteSavePayloadToCurrentThenSnapshot_CreatesSnapshotDirectory` | Snapshot phase creates save_x/ directory with contents | persistence-flow: Phase 2 |
| `WriteSavePayloadToCurrentThenSnapshot_ThenReadBackRoundTrip` | Snapshot → read round-trip data consistent | persistence-flow |
| `SnapshotCurrentToSave_WritesAllLevelFiles` | SnapshotCurrentToSave writes all level files | persistence-flow: Phase 2 |
| `WriteSavePayloadToCurrent_ValidPayload_WritesSuccessfully` | Valid Payload correctly written to current/ | SaveGamePayload model |
| `WriteSavePayloadToCurrent_EmptySaveId_StillWrites` | Writes even with empty SaveId | SaveGamePayload model |
| `WriteSavePayloadToCurrentThenSnapshot_WithCustomMeta_WritesMetaMap` | CustomMeta non-empty writes meta.map | persistence-flow: meta.map |
| `WriteSavePayloadToCurrentThenSnapshot_WithoutCustomMeta_MetaMapNotCreated` | CustomMeta null in the current v1 format does not create meta.map; the reader treats the missing marker as v1 | persistence-flow: meta.map |
| `DefaultSaveStorageService_WithCustomPathPolicy_UsesCustomLayout` | ISavePathPolicy custom path layout effective | ISavePathPolicy |
| `EnumerateSaveIds_ReturnsCorrectList` | Enumerated saves do not include current directory | ISaveStorageService |
| `DeleteCurrentDirectory_RemovesAllCurrentFiles` | DeleteCurrentDirectory removes all current/ contents | ISaveStorageService |
| `TryReadLevelPayload_AllThreePresent_Succeeds` | All three level files present returns full LevelPayload | persistence-flow: Strict Reads |
| `WriteProgressOnlyToCurrent_RemovesMarkerOnSuccess` | Checkpoint write succeeds with no marker residue, files exist | persistence-flow: Two-Phase Write |
| `WriteLevelPayloadOnlyToCurrent_RemovesMarkerOnSuccess` | Level-only write succeeds with no marker, readable back | persistence-flow: Two-Phase Write |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `ReadSavePayloadFromCurrent_WhenWriteInProgressMarkerExists_Throws` | .write_in_progress file exists in current/ | InvalidOperationException |
| `TryReadLevelPayload_OnlySndSceneExists_Throws` | Level only has snd_scene.json | InvalidOperationException (data corruption) |
| `TryReadLevelPayload_OnlySessionExists_Throws` | Level only has session.json | InvalidOperationException (data corruption) |
| `TryReadLevelPayload_OnlyStateMachinesExists_Throws` | Level only has session_state_machines.json | InvalidOperationException (data corruption) |
| `TryReadLevelPayload_AnyTwoOfThree_Throws` | Any two of the three level files present | InvalidOperationException (data corruption) |
| `ReadSavePayloadFromCurrent_WhenProgressJsonMissing_Throws` | progress.json missing | InvalidOperationException |
| `ReadSavePayloadFromSnapshot_WhenSaveNotExist_Throws` | Non-existent save snapshot | InvalidOperationException |
| `WriteProgressOnlyToCurrent_Failure_LeavesMarkerSoReadersReject` | I/O failure mid checkpoint write (simulated second write throws) | IOException propagates, marker left so readers reject |
| `WriteLevelPayloadOnlyToCurrent_Failure_LeavesMarkerSoReadersReject` | Level-only write validation fails (Null nodes) | InvalidOperationException, marker left so readers reject |
| `WriteProgressOnlyToCurrent_WhenMarkerExists_ThrowsAndPreservesMarker` | An existing .write_in_progress marker protects current/ | InvalidOperationException, marker content preserved, no progress files written |
| `WriteLevelPayloadOnlyToCurrent_WhenOtherCheckpointFailed_ThrowsAndPreservesMarker` | A failed level_b checkpoint left the marker, then level_a checkpoint is attempted | InvalidOperationException, marker preserved, no level_a files written |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `TryReadLevelPayload_AllThreeMissing_ReturnsNull` | All three level files missing | Returns null (no save) |
| `StaleWriteMarker_AfterDeleteCurrentDirectory_WriteThenSucceeds` | stale marker → DeleteCurrentDirectory → rewrite | New data writable and readable |
| `RecoverFromStaleWriteMarker_CleanStateAfterRecovery` | Clean current/ state after recovery | No marker residue, data normal |
| `DeleteCurrentDirectory_WhenNoDirectory_DoesNotThrow` | Delete when current/ does not exist | Does not throw (idempotent) |

## SavePayloadDisposalTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `LoadGame_AfterMount_DisposesPayloadNodeTrees` | After `RequestLoadGame` mounts, every SaveGamePayload node tree returned by storage is disposed; accessing `Kind` throws ObjectDisposedException | SaveGamePayload ownership |
| `LoadInitialSave_AfterMount_DisposesPayloadNodeTrees` | The initial-save flow likewise disposes its payload node trees after mount | SaveGamePayload ownership |
| `SaveGame_AfterWrite_DisposesBuiltPayloadNodeTrees` | After `RequestSaveGame` writes and snapshots, the framework-built payload node trees are disposed | SaveGamePayload ownership |
| `SwitchForeground_DisposesPersistedAndTargetPayloadNodeTrees` | Foreground switch disposes the persisted LevelPayload, the target LevelPayload read from storage, and the progress/state-machine nodes written by `PersistProgress` | DataSourceNode ownership contract |

## SaveFormatVersionTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `Save_WritesFormatVersionToMetaMap` | Save writes `origo.format_version: 1` to meta.map | persistence-flow: meta.map |
| `ListSaves_HidesFrameworkReservedMetaKeys` | ListSaves/EnumerateSavesWithMetaData hide `origo.*` framework-reserved keys | persistence-flow: meta.map |
| `ListSavesWithMetaData_PublicFacadeReturnsDisplayMetaAndHidesReservedKeys` | `ctx.Persistence.Save.ListSavesWithMetaData()` returns display metadata through the public facade and hides reserved keys | persistence-flow: meta.map |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `Load_RejectsSaveWithNewerFormatVersion` | Save format version newer than current (99) | InvalidOperationException (load rejected) |
| `Load_RejectsFormatVersionBelowOne` | Explicit format version `0` or `-1` | InvalidOperationException (a no-metadata v1 save that omits the key maps to version 1) |
| `Load_RejectsCorruptFormatVersionValue` | meta.map carries an unparseable `origo.format_version` value | InvalidOperationException on flush (corrupt value is not treated as the missing-key default) |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `Load_AcceptsMissingFormatVersionKey` | Old save meta.map without version key | Treated as version 1, loads normally |

## SaveIdValidationTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `RequestSaveGame_ValidSaveId_Succeeds` | Valid lowercase save ids (`slot_001`, `a.b-c`, `save.slot1`) are accepted and enumerable after the flush | ISndSaveOperations.RequestSaveGame |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `RequestSaveGame_InvalidSaveId_Throws` | Save id with a path separator, traversal segment, space, out-of-range char, uppercase letter, dot-only value, or trailing dot | ArgumentException |
| `RequestLoadGame_InvalidSaveId_Throws` | Save id with a path separator, traversal segment, or space | ArgumentException |
| `SetContinueTarget_InvalidSaveId_Throws` | Save id with a path separator, traversal segment, or space | ArgumentException |

## SaveFormatGoldenTests Details

### Happy Path

| Test Method | Behavior Verified | Documentation Source |
|-------------|-------------------|----------------------|
| `GoldenV1Save_LoadsThroughShellHostAndPreservesState` | The in-repository v1 golden snapshot loads through the public `OrigoHost.RequestLoadGame` path; entity data, session blackboard, and `meta.map` display metadata match, while `origo.*` reserved keys stay hidden | persistence-flow: meta.map / strict read |
| `GoldenV1SaveWithoutFormatVersion_LoadsAsInitialFormat` | The golden snapshot without `origo.format_version` still loads as initial format version 1 | persistence-flow: strict read |
| `GoldenV1Backup_LoadsThroughShellHostAndRestoresSnapshot` | A complete golden v1 snapshot seeded as `save_recovered.bak` loads through the public `OrigoHost.RequestLoadGame` path; the backup is restored to `save_recovered` and removed, proving direct-load recovery without a prior list | persistence-flow: interrupted snapshot |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|-----------------|-------------------|
| `GoldenFutureFormatVersion_IsRejectedWithoutPartialMount` | The golden snapshot carries future format version 2 | `InvalidOperationException` (newer version unsupported) and no partially mounted `hero` entity remains |

## SaveSnapshotMarkerTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `Snapshot_DoesNotContainWriteInProgressMarker` | Snapshot directory has no `.write_in_progress` file after a full save | persistence-flow: Two-Phase Write |

## BackgroundSaveHookTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `BackgroundBeforeSave_ProgressWrite_IsIncludedInSnapshot` | A background BeforeSave hook writes progress state; the full-save progress node contains it | Save/Lifecycle: background hooks |
| `BackgroundBeforeSave_TopologyWrite_IsOverriddenByFramework` | A background BeforeSave hook writes a marker, then appends a bogus entry to the framework topology; the snapshot contains the marker, the real foreground/background set, and no bogus entry | Save/Lifecycle: framework-owned keys |
| `BackgroundBeforeSave_MalformedTopology_DoesNotAbortSave` | A background BeforeSave hook writes a marker, then replaces the topology with a malformed value; the snapshot contains the marker and the framework topology | Save/Lifecycle: framework-owned keys |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `BackgroundBeforeSave_ThrowingAfterTopologyWrite_RestoresFrameworkTopology` | A background BeforeSave hook overwrites the topology and then throws | The save fails, but the progress blackboard is restored to the framework topology for the next attempt |
| `ForegroundBeforeSave_ThrowingAfterTopologyWrite_RestoresFrameworkTopology` | A foreground BeforeSave hook overwrites the topology and then throws | The save fails, but the progress blackboard is restored to the framework topology for the next attempt |
| `Load_SnapshotWithUnreferencedBackgroundLevel_Throws` | A snapshot whose topology omits a background level while its payload still contains that level | InvalidOperationException instead of silently dropping the level |
| `Load_SnapshotWithDuplicateLevelIds_Throws` | A snapshot whose topology references the same level ID from two sessions | InvalidOperationException before any session mounts |

## StaleLevelDirectoryCleanupTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `SaveAfterDestroyingBackgroundSession_PrunesStaleLevelDirectory` | After saving foreground + background sessions each with one level, destroy the background and save again: neither `current/` nor the new snapshot contains the destroyed session's level directory; surviving levels are retained | Save/Storage: stale level directory cleanup |

## SaveStorageAndPayloadTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `SaveStorageFacade_WriteAndReadCurrent_RoundTrip` | WriteToCurrent → ReadFromCurrent round-trip data consistent | ISaveStorageService |
| `SaveStorageFacade_ReadProgressNodeFromSnapshot_WhenPresent_ReturnsContent` | Read back progress node content when snapshot exists | ISaveStorageService |
| `SaveStorageFacade_EnumerateSavesWithMetaData_SlotWithoutMetaMap_StillListed` | Save slot without meta.map still listed | ISaveStorageService |
| `SaveStorageFacade_SnapshotCurrentToSave_AndEnumerateSaveIds_Works` | WriteToCurrent → Snapshot → Enumerate full flow | ISaveStorageService |
| `SaveStorageFacade_SnapshotCurrentToSave_UsesTempDirectoryThenRename` | Snapshot uses .tmp directory then rename, no residue | persistence-flow: Phase 2 |
| `SnapshotCurrentToSave_OverwritingExistingSave_ReplacesContentAndLeavesNoBackup` | Overwriting existing save replaces content, no .bak/.tmp residue | ISaveStorageService |
| `SaveStorageFacade_DeleteSave_RemovesSlotAndRemnants` | Deletes the real slot and cleans the matching `.tmp`/`.bak` remnants | ISaveStorageService.DeleteSave |
| `SaveStorageFacade_DeleteSave_DoesNotTouchCurrentDirectory` | Deleting a slot leaves `current/` untouched | ISaveStorageService.DeleteSave |
| `WriteSavePayloadToCurrentThenSnapshot_EmptyPayloadSaveId_UsesTargetId` | An empty payload SaveId lets the write target name the slot | ISaveStorageService.WriteSavePayloadToCurrentThenSnapshot |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `SaveStorageFacade_EnumerateSaveIds_NullHandle_Throws` | null `SaveFileHandle` | ArgumentNullException |
| `SaveStorageFacade_SnapshotCurrentToSave_MissingCurrentDirectory_Throws` | current/ directory missing | InvalidOperationException, no save directory written |
| `SaveStorageFacade_SnapshotCurrentToSave_WhitespaceNewSaveId_Throws` | Whitespace save ID | ArgumentException |
| `SaveStorageFacade_ReadSavePayloadFromSnapshot_WhitespaceSaveId_Throws` | Whitespace save ID | ArgumentException |
| `SaveStorageFacade_ReadProgressFromSnapshot_LegacyLevelInOnlyBackup_ThrowsMigrationError` | Only `save_legacy.bak/` remains and its complete level directory is `level_Town/` | `InvalidOperationException` naming `level_Town` and the backup; the backup is neither promoted nor deleted |
| `SaveStorageFacade_ReadSavePayloadFromSnapshot_LegacyLevelInOnlyBackup_ThrowsMigrationError` | Full payload read on the same legacy backup | `InvalidOperationException` with the migration error; backup untouched |
| `SaveStorageFacade_TryReadLevelPayloadFromSnapshot_LegacyLevelInOnlyBackup_ThrowsMigrationError` | Level read on the same legacy backup | `InvalidOperationException` with the migration error instead of `null` |
| `DefaultSaveStorageService_ReadSavePayloadFromSnapshot_LegacyLevelInOnlyBackup_ThrowsMigrationError` | Production default service full payload read on the same legacy backup | `InvalidOperationException` with the migration error |
| `SaveStorageFacade_ReadProgressFromSnapshot_LegacyLevelBackupWithValidSibling_ThrowsMigrationError` | Complete backup with `level_default/` plus `level_Town/` | Migration error; the legacy name is the only blocker |
| `SaveStorageFacade_ReadProgressFromSnapshot_MultipleLegacyLevelsInBackup_ThrowsMigrationErrorNamingAll` | Complete backup with `level_Town/` and `level_City/` | One migration error naming both directories with plural wording |
| `SaveStorageFacade_ReadProgressFromSnapshot_DotOnlyLegacyLevelInOnlyBackup_ThrowsMigrationError` | Complete backup with `level_../` (dot-only legacy id, a valid POSIX directory) | Migration error naming `level_..`; no raw path-traversal `ArgumentException` on the in-memory host (a host that rejects `..` while enumerating is a separate adapter limitation) |
| `SaveStorageFacade_ReadProgressFromSnapshot_TrailingDotsLegacyLevelInOnlyBackup_ThrowsMigrationError` | Complete backup with `level_room../` | Migration error naming the directory; no raw path-traversal `ArgumentException` on the in-memory host |
| `DefaultSaveStorageService_ReadSavePayloadFromSnapshot_CustomLayoutLegacyLevelBackup_ThrowsMigrationError` | Custom policy with `custom_level_Town/` in `custom_save_recovered.bak/` | Migration error names the custom directory and the actual backup path |
| `SaveStorageFacade_ReadCurrent_MissingProgressStateMachines_Throws` | progress_state_machines.json missing | InvalidOperationException |
| `SaveStorageFacade_ReadCurrent_MissingSessionStateMachines_Throws` | session_state_machines.json missing | InvalidOperationException |
| `WriteToCurrent_WhenActiveLevelMissing_ThrowsWithoutWritingCurrent` | LevelPayload for ActiveLevelId missing | InvalidOperationException, no residue in current/ |
| `WriteSavePayloadToCurrentThenSnapshot_SaveIdMismatch_ThrowsBeforeWriting` | Payload SaveId differs from the target save id | ArgumentException, no `current/` or snapshot written |
| `DefaultSaveStorageService_WriteSavePayloadToCurrentThenSnapshot_SaveIdMismatch_Throws` | Same mismatch through the public default storage service | ArgumentException, no `current/` or snapshot written |
| `WriteSavePayloadToCurrentThenSnapshot_EmptyTargetIdWithPayloadSaveId_Throws` | Payload states a SaveId but the write target id is empty | ArgumentException ("does not match"); target id must be non-empty, no `current/` or snapshot written |
| `SaveStorageFacade_ReadCurrent_ActiveLevelPartial_MissingSession_Throws` | Active level missing session.json | InvalidOperationException |
| `SaveStorageFacade_ReadCurrent_BackgroundLevelPartial_MissingStateMachines_Throws` | Background level missing session_state_machines.json | InvalidOperationException |
| `SaveStorageFacade_ReadCurrent_WhenWriteMarkerExists_Throws` | .write_in_progress exists in current/ | InvalidOperationException |
| `SavePayloadReader_TryReadLevelPayloadFromCurrent_WhenWriteMarkerExists_Throws` | .write_in_progress exists when reading level | InvalidOperationException |
| `DefaultSaveStorageService_ResolveLevelPayload_WhenWriteMarkerExists_Throws` | .write_in_progress exists during ResolveLevelPayload | InvalidOperationException |
| `WriteSavePayloadToCurrentThenSnapshot_NullLogger_Throws` | null logger | ArgumentNullException |
| `WriteSavePayloadToCurrentThenSnapshot_WhenSnapshotFails_LogsError_LeavesMarkerAndUpdatedCurrent` | Copy fails during snapshot phase | InvalidOperationException, current/ remains in written state, marker residue |
| `SnapshotCurrentToSave_TempToFinalRenameFailsTwice_PreservesPreviousBackup` | Backup-replace temp→final rename fails twice | IOException; previous snapshot remains in the real slot and a successful rollback leaves no `.bak` |
| `SnapshotCurrentToSave_WhenRollbackRenameFails_PreservesBackupAndCanRecover` | Temp→final fails and the `.bak`→real-slot rollback also fails | InvalidOperationException (contains "previous snapshot could not be restored"); the previous snapshot remains only in `.bak`, `.tmp` remains; a later retry installs the new data and removes the backup |
| `SaveStorageFacade_SnapshotCurrentToSave_CleansUpTempOnFailure` | Snapshot Copy fails | .tmp directory cleaned up |
| `SaveStorageFacade_DeleteSave_MissingSlot_Throws` | Neither the target slot nor any remnant exists | InvalidOperationException |
| `SaveStorageFacade_WriteLevelPayloadOnly_NullStateMachines_NoFilesWritten` | LevelPayload with null SessionStateMachinesNode | InvalidOperationException, no level files written |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `SaveStorageFacade_ReadProgressNodeFromSnapshot_Missing_ReturnsNull` | Snapshot directory does not exist | Returns null |
| `SavePayloadReader_TryReadLevelPayloadFromCurrent_AllFilesAbsent_ReturnsNull` | All level files missing | Returns null |
| `SaveStorageFacade_WriteSavePayloadToCurrentThenSnapshot_WhenMarkerLeft_DoesNotIdempotentSkip` | Leftover write-in-progress marker with a matching snapshot hash (interrupted snapshot) | Retry rewrites and clears the marker, completing the snapshot |
| `SaveStorageFacade_EnumerateSaveIds_ReservedSuffixDirectories_AreNotSlots` | `.tmp`/`.bak` directories alongside a real `bar` slot | Only `bar` is enumerated; suffix directories are never user slots |
| `SaveStorageFacade_EnumerateSaveIds_InvalidDirectory_IsSkipped` | A directory whose derived id contains a space | The invalid id is skipped; valid slots and metadata listing still work |
| `SavePathLayout_ValidateSaveId_RejectsReservedSuffixes` | `foo.tmp`, `foo.bak`, `foo.TMP` | ArgumentException; `foo.tmpx` remains valid |
| `SavePathLayout_ValidateSaveId_RejectsCaseAndDotAliases` | uppercase, `.`, `..`, `...`, trailing-dot save IDs | ArgumentException; `slot.one` remains valid |
| `SavePathLayout_ValidateLevelId_RejectsCaseAndDotAliases` | uppercase/dot level IDs | ArgumentException; lowercase `town` remains valid |
| `SaveStorageFacade_HasCaseVariantSlot_DetectsLegacyUppercaseSlot` | legacy `save_Legacy/` directory | case-variant query true; unrelated ID false |
| `DefaultSaveStorageService_WriteToCaseVariantLegacySlot_Throws` | write `legacy` while `save_Legacy/` exists | ArgumentException with rename instruction |
| `SavePayloadWriter_CaseVariantLegacyLevel_Throws` | `current/level_Town/` while writing `town` | InvalidOperationException; legacy directory is not overwritten/pruned |
| `SnapshotCurrentToSave_WithoutProgressFiles_ThrowsAndDoesNotInstallSlot` | current/ has no progress pair | InvalidOperationException; no save or temp directory installed |
| `SnapshotCurrentToSave_IncompleteStaging_KeepsExistingSlotAndRemovesTemp` | existing save_001 plus an incomplete current/ | previous progress.json is unchanged; no .tmp residue |
| `SaveStorageFacade_RecoverInterruptedSnapshots_RestoresCompleteBackup` | Complete `save_recovered.bak` with no real slot | Backup restored as `save_recovered`; backup removed |
| `SaveStorageFacade_RecoverInterruptedSnapshots_LeavesIncompleteBackup` | Incomplete `.bak` only | Not enumerated; backup left untouched |
| `SaveStorageFacade_ReadProgressFromSnapshot_RecoversCompleteBackup` | Read a slot whose real directory is missing but complete `.bak` exists | Backup restored before read |
| `DefaultSaveStorageService_ReadProgressFromSnapshot_RecoversCompleteBackup` | Production default service reads a slot whose real directory is missing but complete `.bak` exists | Backup restored before read |
| `DefaultSaveStorageService_ReadSavePayloadFromSnapshot_RecoversCompleteBackup` | Production default service reads a complete payload from the same interrupted-snapshot state | Backup restored before the full payload read |
| `DefaultSaveStorageService_TryReadLevelPayloadFromSnapshot_RecoversCompleteBackup` | Production default service reads a level from the same interrupted-snapshot state | Backup restored before the level read |
| `SaveStorageFacade_EnumerateSaveIds_RecoversCaseVariantBackupSuffix` | Complete `save_recovered.BAK` on a case-sensitive filesystem | The actual discovered backup path is renamed; the slot is listed as `recovered` |
| `DefaultSaveStorageService_ReadProgressFromSnapshot_RecoversCaseVariantBackupSuffix` | Direct progress read from the same case-variant backup without a prior list | The actual backup path is renamed before the read |
| `DefaultSaveStorageService_TryReadLevelPayloadFromSnapshot_MissingRoot_ReturnsNull` | Save root does not exist and the file system throws on enumerating missing directories | Returns null instead of throwing; the host's not-yet-created save directory is a normal not-found state |
| `DefaultSaveStorageService_ReadProgressFromSnapshot_MissingRoot_ReturnsNull` | Progress read on the same missing-root state | Returns null without enumerating the missing directory |
| `DefaultSaveStorageService_ReadSavePayloadFromSnapshot_MissingRoot_ThrowsMissingProgress` | Full payload read on the same missing-root state | Fails fast with the missing-progress error, not a directory-enumeration error |
| `SaveStorageFacade_DeleteSave_RemovesCaseVariantBackup` | Real slot plus both `.bak` and `.BAK` remnants | All are removed; neither remnant can resurrect the deleted slot on a later enumeration |
| `SaveStorageFacade_EnumerateSaveIds_MalformedLevelInBackup_DoesNotThrow` | Complete backup with a malformed level directory name | The backup is treated as incomplete, left untouched, and does not break listing |
| `SaveStorageFacade_ReadProgressFromSnapshot_IncompleteLegacyLevelBackup_ReturnsNull` | Legacy `level_Town/` missing `session.json` | Returns `null`; the generic incomplete-backup path is preserved, so a rename is not advertised as a fix |
| `SaveStorageFacade_ReadProgressFromSnapshot_LegacyLevelWithIncompleteValidSibling_ReturnsNull` | Complete `level_Town/` plus `level_default/` missing `session.json` | Returns `null`; the legacy name is not the only defect |
| `SaveStorageFacade_EnumerateSaveIds_LegacyLevelBackupWithValidSibling_DoesNotPromote` | The same backup seen through enumeration | Empty list; backup untouched and no fake slot created |
| `SaveStorageFacade_EnumerateSaveIds_EmptyDotOnlyLevelBackup_DoesNotThrowOrPromote` | Root files plus an empty `level_../` directory | Listing and the progress probe stay inert (`[]` / `null`); no raw path-traversal error, backup untouched |
| `SaveStorageFacade_EnumerateSaveIds_UsesPolicyRecovery` | Custom `ISavePathPolicy` layout (custom save prefix and custom level directory names) with a complete interrupted snapshot | `EnumerateInterruptedSnapshots` and `TryGetLevelIdFromDirectory` drive recovery; the custom real slot is restored and listed |
| `DefaultSaveStorageService_ReadSavePayloadFromSnapshot_RecoversCustomLayout` | Direct full-payload read with the same custom policy, without a prior list; the snapshot also contains a non-active `bg` level under the custom level naming | The custom slot's backup is discovered through the policy and restored; `TryGetLevelIdFromDirectory` discovers the background level payload |
| `DefaultSaveStorageService_WriteSavePayloadToCurrent_PrunesCustomLevelDirectories` | Custom level directory layout with a stale level under `current/` | Stale custom level directory is pruned; the live custom level remains |
| `SaveStorageFacade_SnapshotCurrentToSave_PreservesRootMarkerButCopiesArchiveMarker` | Root `.write_in_progress` plus `extra/.write_in_progress` | Root marker is not copied; archive file with the same name is preserved |
| `WriteSavePayloadToCurrentThenSnapshot_WhenRenameFails_LogsErrorAndPreservesCurrent` | Adapter-style `IOException` during temp→final rename | Exception propagates, current/ remains, error is logged |

## SaveLegacyLevelMigrationTests Details

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `RequestLoadGame_LegacyMixedCaseLevelDirectory_ThrowsMigrationError_ThenLoadsAfterRename` | A real `save_legacy_slot/` was produced by the normal save path and then converted to the legacy shape (`level_MainMenu/` plus `__foreground__=MainMenu=false` topology) | `RequestLoadGame` + `FlushFrame` throws `InvalidOperationException` naming `MainMenu`/`level_MainMenu` and the lowercase rename (never a raw path-validation `ArgumentException`); the failure happens before the restore write, so no partially restored `current/` payload/marker exists. After renaming to `level_mainmenu` and rewriting the topology id, the same load succeeds with foreground level `mainmenu` and a restored `current/` |
| `RequestLoadGame_LegacyLevelInOnlyBackup_ThrowsMigrationError_ThenLoadsAfterRename` | The same legacy slot is the only remaining copy, renamed to `save_legacy_slot.bak/` (no real slot) | The load throws the actionable migration error naming `level_MainMenu` and the actual backup path (not "Missing required progress.json"); a retry reports the same error; the backup is neither promoted nor deleted. After renaming inside the backup and rewriting the topology, the next load promotes the backup, removes it, and restores `current/` |
| `RequestLoadGame_LegacyTrailingPeriodLevelInOnlyBackup_ThrowsMigrationError` | Only `save_legacy_slot.bak/` remains with `level_mainmenu./` | Migration error naming the trailing-period directory; backup untouched |
| `RequestLoadGame_LegacyLevelInCaseVariantBackup_ThrowsMigrationError` | Only `save_legacy_slot.BAK/` remains with `level_MainMenu/` | Migration error names the case-variant path actually discovered, not a reconstructed lowercase name |
| `RequestLoadGame_IncompleteLegacyLevelInOnlyBackup_StillReportsMissingProgress` | Only `save_legacy_slot.bak/` remains, `level_MainMenu/` lacks `session.json` | The generic missing-`progress.json` error is preserved; the migration error must not claim a rename alone can fix an incomplete payload |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `ListSaves_LegacyLevelInOnlyBackup_DoesNotThrowOrPromote` | The only remaining copy is the legacy backup | Listing returns no slot, does not throw, leaves the backup untouched, and creates no fake `save_legacy_slot/` |

## SavePayloadReaderDisposalTests Details

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `ReadFromCurrent_MissingProgressStateMachines_DisposesProgressNode` | `progress.json` exists but `progress_state_machines.json` is missing | The already-decoded progress node is disposed before the read throws |
| `ReadFromCurrent_FutureFormatVersion_DisposesProgressTrees` | `meta.map` carries format version 99 | Progress and state-machine nodes are disposed before the format-version rejection |
| `ReadFromCurrent_CorruptLevelStateMachines_DisposesLevelTrees` | A level's state-machine read fails after scene/session were decoded | The already-decoded level nodes are disposed before the read throws |

## SaveIdempotencyTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `ComputePayloadHash_SamePayload_SameHash` | Same Payload produces same 64-char hex SHA | SavePayloadWriter |
| `ComputePayloadHash_DifferentProgressNode_DifferentHash` | ProgressNode change causes Hash change | SavePayloadWriter |
| `ComputePayloadHash_DifferentLevelContent_DifferentHash` | Level SessionNode change causes Hash change | SavePayloadWriter |
| `ComputePayloadHash_DifferentCustomMeta_DifferentHash` | CustomMeta value change causes Hash change | SavePayloadWriter |
| `ComputePayloadHash_CustomMetaOrder_Independent` | CustomMeta key order does not affect Hash | SavePayloadWriter |
| `ComputePayloadHash_CollidingMetaEncodings_DifferentHash` | Distinct maps with delimiter-like keys/values do not collide | SavePayloadWriter |
| `ComputePayloadHash_UnpairedSurrogateMeta_ThrowsInsteadOfColliding` | A lone UTF-16 surrogate is rejected instead of hashing as U+FFFD | SavePayloadWriter |
| `ComputePayloadHash_UnpairedSurrogateNodeText_ThrowsInsteadOfColliding` | Node text with a lone surrogate is rejected by canonical hashing instead of colliding with U+FFFD | DataSourceNode.ComputeSha256Hash |
| `WriteSavePayloadToCurrentThenSnapshot_CollidingMeta_WritesMeta` | A colliding metadata shape is written, not idempotent-skipped | SaveStorageFacade |
| `SaveStorageFacade_DeleteSave_BackupDeleteFailure_DoesNotResurrectSlot` | A failed backup delete leaves the real slot intact; the unremoved backup is not promoted while the real slot exists, so the deleted slot cannot be resurrected | SaveStorageFacade.DeleteSave |
| `ComputePayloadHash_LevelOrder_Independent` | Levels dictionary key order does not affect Hash | SavePayloadWriter |
| `WriteToCurrent_CreatesPayloadShaFile` | WriteToCurrent writes .payload.sha file | SavePayloadWriter |
| `WriteSavePayloadToCurrentThenSnapshot_SamePayloadTwice_SecondSkips` | Same Payload second write skipped, current/ not rebuilt | persistence-flow: Idempotent |
| `WriteSavePayloadToCurrentThenSnapshot_DifferentPayload_Overwrites` | Different Payload overwrites normally | persistence-flow: Idempotent |
| `WriteSavePayloadToCurrentThenSnapshot_NewSaveId_AlwaysWrites` | New SaveId always writes (no existing SHA to compare) | persistence-flow |
| `WriteSavePayloadToCurrentThenSnapshot_ExistingSaveNoSha_WritesAndCreatesSha` | Existing snapshot without .payload.sha writes and creates SHA | persistence-flow |
| `WriteSavePayloadToCurrentThenSnapshot_CorruptedShaFile_WritesAndOverwrites` | Existing snapshot .payload.sha corrupted, overwrites with correct SHA | persistence-flow |
| `WriteSavePayloadToCurrentThenSnapshot_WhenWriteMarkerExists_StillThrows` | Even with marker present, hash mismatch completes normally | persistence-flow: Idempotent |
| `SnapshotCurrentToSave_CopiesPayloadShaFile` | SnapshotCurrentToSave copies .payload.sha to snapshot | SaveStorageFacade |
| `WriteSavePayloadToCurrentThenSnapshot_IdempotentSkip_PreservesExistingSnapshot` | On idempotent skip, snapshot content unchanged | persistence-flow: Idempotent |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `WriteSavePayloadToCurrentThenSnapshot_ShaReadError_PropagatesException` | SHA file read fails | InvalidOperationException (propagates original exception) |
| `WriteSavePayloadToCurrentThenSnapshot_UnpairedSurrogateNodeText_ThrowsBeforeWriting` | Payload progress node text contains a lone UTF-16 surrogate | InvalidOperationException before any I/O; no `current/`, snapshot, or `.payload.sha` written |
| `SaveStorageFacade_ReadFromSnapshot_LegacyMixedCaseLevelDirectory_ThrowsMigrationError` | Snapshot contains `level_Town/` alongside a valid `level_default/` | InvalidOperationException names `level_Town` and instructs the lowercase rename instead of a raw ArgumentException; after renaming to `level_town` the same snapshot reads successfully |
| `SaveStorageFacade_ReadFromSnapshot_LegacyMixedCaseActiveLevelId_ThrowsMigrationError` | Active level id from the persisted topology is `Town` (legacy mixed case) | InvalidOperationException names `Town`/`level_Town` and instructs the rename; no parameter-validation ArgumentException |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `ComputePayloadHash_EmptyPayload_Works` | Payload with all empty nodes | Returns valid 64-char hex SHA |
| `ComputePayloadHash_NullCustomMeta_DoesNotThrow` | CustomMeta is null | Does not throw, computes Hash normally |

## SavePathLayoutTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `SavePathLayout_GetCurrentDirectory_ReturnsCurrent` | Returns "current" | SavePathLayout |
| `SavePathLayout_CurrentDirectoryName_Constant` | Constant value is "current" | SavePathLayout |
| `SavePathLayout_GetSaveDirectory_FormatsCorrectly` | saveId → "save_{id}" format | SavePathLayout |
| `SavePathLayout_GetProgressFile_CombinesCorrectly` | base → "base/progress.json" | SavePathLayout |
| `SavePathLayout_GetProgressStateMachinesFile_CombinesCorrectly` | base → "base/progress_state_machines.json" | SavePathLayout |
| `SavePathLayout_GetCustomMetaFile_CombinesCorrectly` | base → "base/meta.map" | SavePathLayout |
| `SavePathLayout_GetLevelDirectory_CombinesCorrectly` | base + levelId → "base/level_{levelId}" | SavePathLayout |
| `SavePathLayout_GetLevelSndSceneFile_CombinesCorrectly` | levelDir → "level_dir/snd_scene.json" | SavePathLayout |
| `SavePathLayout_GetLevelSessionFile_CombinesCorrectly` | levelDir → "level_dir/session.json" | SavePathLayout |
| `SavePathLayout_GetLevelSessionStateMachinesFile_CombinesCorrectly` | levelDir → "level_dir/session_state_machines.json" | SavePathLayout |
| `SavePathLayout_GetWriteInProgressMarker_CombinesCorrectly` | base → "base/.write_in_progress" | SavePathLayout |
| `SavePathLayout_WriteInProgressMarkerName_Constant` | Constant value is ".write_in_progress" | SavePathLayout |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `SavePathLayout_GetSaveDirectory_ThrowsOnInvalidId` | null / empty / whitespace saveId | ArgumentException |
| `SavePathLayout_GetProgressFile_ThrowsOnEmpty` | Empty base directory | ArgumentException |
| `SavePathLayout_GetProgressStateMachinesFile_ThrowsOnWhitespace` | Whitespace base directory | ArgumentException |
| `SavePathLayout_GetCustomMetaFile_ThrowsOnNull` | null base directory | ArgumentException |
| `SavePathLayout_GetLevelDirectory_ThrowsOnInvalidArgs` | Empty/whitespace base or levelId | ArgumentException |
| `SavePathLayout_GetLevelSndSceneFile_ThrowsOnEmpty` | Empty level directory | ArgumentException |
| `SavePathLayout_GetLevelSessionFile_ThrowsOnWhitespace` | Whitespace level directory | ArgumentException |
| `SavePathLayout_GetLevelSessionStateMachinesFile_ThrowsOnNull` | null level directory | ArgumentException |
| `SavePathLayout_GetWriteInProgressMarker_ThrowsOnEmpty` | Empty base directory | ArgumentException |

## SavePathPolicyContractTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `SndContext_DefaultStorage_Uses_Injected_SavePathPolicy` | SndContext default storage uses injected ISavePathPolicy | ISavePathPolicy |
| `SndContext_DefaultInitialStorage_Uses_Injected_SavePathPolicy` | SndContext initial storage uses injected ISavePathPolicy | ISavePathPolicy |
| `SystemRuntime_DefaultStorage_Uses_Injected_SavePathPolicy` | SystemRuntime default storage uses injected ISavePathPolicy | ISavePathPolicy |
| `DefaultSaveStorageService_EnumerateSaveIds_Uses_PathPolicy` | Save enumeration under a custom policy, verified through the public `ctx.Persistence.Save.ListSaves()` pipeline | ISavePathPolicy |
| `DefaultSaveStorageService_EnumerateSavesWithMetaData_Uses_PathPolicy` | Save-metadata enumeration under a custom policy, verified through the public `ctx.Persistence.Save.ListSavesWithMetaData()` pipeline | ISavePathPolicy |
| `DefaultSaveStorageService_WriteSavePayloadToCurrentThenSnapshot_Uses_PathPolicy` | Two-phase write fully passes through policy-assembled paths | ISavePathPolicy |
| `DefaultSaveStorageService_SnapshotCurrentToSave_Uses_PathPolicy` | SnapshotCurrentToSave assembles snapshot path through policy | ISavePathPolicy |
| `DefaultSaveStorageService_WriteSavePayloadToCurrent_Uses_PathPolicy` | WriteToCurrent assembles file paths through policy | ISavePathPolicy |
| `DefaultSaveStorageService_ReadWriteRoundTrip_Uses_PathPolicy` | Write→Read round-trip under policy-customized paths | ISavePathPolicy |
| `SessionStateMachineContext_SceneAccess_PointsToForegroundSession_ForegroundAndBackground` | In foreground/background Session state machines, SceneAccess each points to own SceneHost | StateMachineStrategyBase |
| `SessionStateMachineContext_SessionBlackboard_PointsToForegroundSession_ForegroundAndBackground` | In foreground/background Session state machines, SessionBlackboard each isolated | StateMachineStrategyBase |

## SavePathResolverTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `SavePathResolver_EnsureParentDirectory_CreatesParent` | Auto-creates parent directory when it does not exist | SaveFileHandle |
| `SavePathResolver_GetRelativePath_ExtractsRelative` | Extracts relative portion from absolute path | SaveFileHandle |
| `SavePathResolver_GetRelativePath_NestedPath` | Multi-level nested path extracts relative portion | SaveFileHandle |
| `SavePathResolver_GetLeafDirectoryName_ReturnsLastSegment` | Multi-segment path returns last segment | SaveFileHandle |
| `SavePathResolver_GetLeafDirectoryName_SingleSegment` | Single-segment path returns itself | SaveFileHandle |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `SavePathResolver_GetRelativePath_RejectsTraversalInRelativeSegment` | Path contains `../` traversal | ArgumentException |
| `SavePathResolver_GetRelativePath_WhitespaceRoot_ThrowsOnConstruction` | Empty/whitespace storage root path construction | ArgumentException |
| `SavePathResolver_RejectPathTraversal_ThrowsOnDotDot` | Input contains `..` variants | ArgumentException |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `SavePathResolver_EnsureParentDirectory_NoOpForRootFile` | File at root level, no parent directory creation needed | Does not throw |
| `SavePathResolver_GetRelativePath_ExactMatch_ReturnsEmpty` | Path exactly equals storage root | Returns empty string |
| `SavePathResolver_GetRelativePath_NoMatch_Throws` | Path not under storage root | InvalidOperationException; snapshot code fails instead of embedding the absolute path |
| `SavePathResolver_GetRelativePath_WindowsSeparators_StripsRoot` | Windows `\` root/full paths | Returns normalized relative path |
| `SavePathResolver_GetRelativePath_DriveRootCaseMismatch_StripsRoot` | Drive root casing differs from enumerated path | Windows roots compare case-insensitively |
| `SavePathResolver_GetRelativePath_SchemeRoot_StripsRoot` | `user://` root with a triple-slash enumerated path | Returns normalized relative path |
| `SavePathLayout_StripPathPrefix_SchemeRoot_NormalizesSeparators` | scheme root and Windows separators | Returns normalized relative path |
| `SavePathResolver_GetLeafDirectoryName_TrailingSlash` | Path with trailing slash | Returns last segment name |
| `SavePathResolver_GetLeafDirectoryName_EmptyOrWhitespace_ReturnsEmpty` | Empty/whitespace path | Returns empty string |
| `SavePathResolver_RejectPathTraversal_AllowsSafePaths` | Safe path (no `..`) | Does not throw |

## SaveGamePayloadTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `CurrentFormatVersion_IsOne` | FormatVersion constant value is 1 | SaveGamePayload |
| `WithSingleLevel_CanAccessLevel` | Single-level Payload accessible via Levels dictionary | SaveGamePayload |
| `WithMultipleLevels_AllAccessible` | Multi-level Payload all accessible | SaveGamePayload |
| `CustomMeta_CanBeSet` | CustomMeta dictionary settable and readable | SaveGamePayload |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `DefaultValues` | SaveGamePayload default construction | SaveId/ActiveLevelId are empty strings, ProgressNode IsNull, Levels non-null |
| `LevelPayload_DefaultValues` | LevelPayload default construction | LevelId is empty string, all Nodes IsNull |
| `CustomMeta_Null_Allowed` | CustomMeta set to null | null allowed |

## WellKnownKeysTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `WellKnownKeys_ActiveSaveId_HasExpectedValue` | ActiveSaveId = "origo.active_save_id" | WellKnownKeys |
| `WellKnownKeys_SessionTopology_HasExpectedValue` | SessionTopology = "origo.session_topology" | WellKnownKeys |

## SaveExtraFilesRoundTripTests Details

### Happy Path

| Test Method | Verified Behavior | Reference |
|-------------|-----------------|-----------|
| `CopyDirectoryFromSnapshot_SeededFiles_AllCopiedToCurrent` | All seeded files under snapshot save_001/extra are copied to current/extra | SaveStorageFacade.CopyDirectoryFromSnapshot |
| `CopyDirectoryFromSnapshot_SubdirectoryStructurePreserved` | Subdirectory hierarchy preserved after copy | SaveStorageFacade.CopyDirectoryFromSnapshot |
| `CopyDirectoryFromSnapshot_ExistingFilesInCurrent_Overwrites` | Existing same-name files in current are overwritten by snapshot content | SaveStorageFacade.CopyDirectoryFromSnapshot |
| `RestoreExtraFilesFromSourceSnapshot_CopiesAcrossStorageRoots` | Copies save_000/extra from the source storage service into the destination service's current/extra (across storage roots) | ISaveStorageService.RestoreExtraFilesFromSnapshot |
| `ExtraFiles_FullSaveLoadRoundTrip_PreservesMultipleFiles` | Multiple extra files survive save→load round-trip with content and structure | persistence-flow: extra |
| `ExtraFiles_SaveLoadRoundTrip_SubdirectoryPreserved` | Extra files in subdirectories survive round-trip | persistence-flow: extra |
| `ExtraFiles_SaveTwice_SameSlot_HasLatestContent` | Saving twice to the same slot, load yields latest content | persistence-flow: extra |
| `ExtraFiles_SaveLoadRoundTrip_TypeDataRoundTrip_PreservesNumbers` | TypedData write/read (int/bool/string) round-trip preserves values | persistence-flow: extra |
| `ExtraFiles_DeleteFileThenSave_FileNotInSnapshot` | Deleted file is not in snapshot after save | persistence-flow: extra |
| `ExtraFiles_DifferentContent_DifferentCombinedHash` | Extra content change changes .payload.sha hash | persistence-flow: Idempotent |
| `ExtraFiles_DistinctFileSetsWithFramingCollision_AreNotDeduplicated` | A file name containing another file's hash cannot make distinct extra sets hash-equal; the second save writes and reloads the new set | persistence-flow: Idempotent |
| `ExtraFiles_LoadWithoutExtra_DoesNotThrowAndPreviousStateCleared` | Loading a save without extra directory does not throw | persistence-flow: extra |
| `IdempotentSkip_UnchangedPayloadAndExtra_SkipHappens` | Second save skipped idempotently with log when payload and extra hashes unchanged | persistence-flow: Idempotent |
| `CombineHashes_EmptySide_ProducesConsistentFormat` | Combining with an empty side still yields 64-char hex | SaveAtomicWriter |
| `CombineHashes_SamePayload_EmptyAndNonEmptySide_DifferentResult` | Same payload hash, empty side vs non-empty side produce different results | SaveAtomicWriter |
| `CombineHashes_WithExtra_DifferentFromPayloadHash` | Combined hash with extra differs from pure payload hash | SaveAtomicWriter |
| `ComputeCombinedHash_ExtraFileContent_ProduceDifferentHashes` | Adding/changing an extra/ file changes the combined hash (production hash entry point) | SaveAtomicWriter.ComputeCombinedHash |
| `ComputeCombinedHash_CustomExtraDirectory_IncludesExtraData` | A policy whose extra directory is `archive/` | Combined hash changes when `archive/` content changes |
| `RestoreExtraFilesFromSnapshot_CustomExtraDirectory_UsesPolicy` | A policy whose extra directory is `archive/` | Snapshot `save_001/archive/` is restored to `current/archive/` |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `CopyDirectoryFromSnapshot_SourceDirectoryDoesNotExist_ReturnsSilently` | No extra/ directory in snapshot | Returns silently, no exception |
| `CopyDirectoryFromSnapshot_EmptySourceDirectory_DoesNothing` | extra/ is an empty directory | current/extra created but stays empty |
| `RestoreExtraFilesFromSourceSnapshot_SourceWithoutExtra_ReturnsSilently` | Source snapshot has no extra/ directory | Returns silently; destination extra/ is not created |
| `ComputeCombinedHash_NoExtraDirectoryAndEmptyExtraDirectory_ProduceSameHash` | No extra/ directory vs an empty extra/ directory | Same combined hash (both contribute an empty side hash) |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|-------------|----------------|-------------------|
| `CopyDirectoryFromSnapshot_NullHandle_Throws` | handle is null | ArgumentNullException |
| `CopyDirectoryFromSnapshot_EmptySaveId_Throws` | saveId is empty string | ArgumentException |
| `CopyDirectoryFromSnapshot_EmptyDirName_Throws` | relativeDirName is empty string | ArgumentException |
| `RestoreExtraFilesFromSourceSnapshot_NullSource_Throws` | sourceStorage is null | ArgumentNullException |

## Test Helper Strategies

| Strategy Class | Defined In | Purpose |
|---------------|-----------|---------|
| `CustomSavePathPolicy` | SaveStorageContractTests.cs | Custom ISavePathPolicy, all methods generate prefixed test paths |
| `FailOnCopyFileSystem` | SaveStorageAndPayloadTests.cs | Throws exception when Copy target matches substring, simulates snapshot copy failure |
| `FailOnRenameFileSystem` | SaveStorageAndPayloadTests.cs | Throws on temp→final or `.bak`→real-slot rename, simulating backup-replace and rollback failure |
| `ThrowingOnReadFileSystem` | SaveIdempotencyTests.cs | Throws exception when ReadAllText accesses specified path, simulates SHA file read failure |
| `TestPrefixedPathPolicy` | SavePathPolicyContractTests.cs | Prefixed custom ISavePathPolicy, verifying policy injection through all storage methods |
| `PrefixedRecoveryPathPolicy` | SaveStorageAndPayloadTests.cs | Custom save/level directory layout with interrupted-snapshot and level-id enumeration overrides, verifying policy-aware recovery |
| `SceneContractStrategy` | SavePathPolicyContractTests.cs | State machine strategy, collects SceneHost entity names in OnPushRuntime |
| `BbContractStrategy` | SavePathPolicyContractTests.cs | State machine strategy, collects SessionBlackboard values in OnPushRuntime |
| `NoOpPopContractStrategy` | SavePathPolicyContractTests.cs | Empty state machine strategy implementation for contract test state machine Push |

## Known Coverage Gaps

| Gap Description | Impact | Reference |
|----------------|--------|-----------|
| Queuing behavior of concurrent requests during SaveStorageFacade write | Concurrency safety | — |
| Performance of snapshot with many level files (deep directory tree recursive copy) | I/O behavior under extreme scenarios | — |
| Godot host enumerating a `..`-suffixed legacy level directory | The adapter's path guard runs before save recovery; the in-memory test host does not model it | [#183](https://github.com/51193/origo/issues/183) |

## Design Decisions

### Why use TestMemoryFileSystem instead of the real file system

Per the documented I/O boundary, Core file operations go through `IDataSourceIoGateway` + `IFileMetaAccess` + `IPathResolver` (`IFileSystem` is the adapter/host implementation). Therefore tests use the in-memory `TestMemoryFileSystem` rather than the real file system; this keeps the Core layer platform-independent.

### Why some tests construct DefaultSaveStorageService directly (whitelist exemption)

`DefaultSaveStorageService` is an internal type; its injection into SndContext is verified through the public
`ISaveStorageService` chain (e.g. `SndContext_DefaultStorage_Uses_Injected_SavePathPolicy`,
`DefaultSaveStorageService_EnumerateSaveIds_Uses_PathPolicy` via `ctx.Persistence.Save.ListSaves()`).

However, the storage layer's **isolated contract verification** (per-method path assertions under a custom
`ISavePathPolicy` injection, and read/write round-trips of low-level methods with no public equivalent such as
`SnapshotCurrentToSave` / `WriteSavePayloadToCurrent` /
`ReadSavePayloadFromCurrent`) cannot be faithfully reproduced through the public pipeline —
`RequestSaveGame`/`RequestLoadGame` also carries progress files and idempotency logic, making it impossible to
isolate the storage service itself. `EnumerateSavesWithMetaData` now has the public equivalent
`ctx.Persistence.Save.ListSavesWithMetaData()` and must be verified through that path. These cases construct `DefaultSaveStorageService` directly via
`InternalsVisibleTo` and are recorded as exemptions under META-TEST whitelist item 7 ("low-level operations
with no public equivalent").

### Why separate SaveStorageContractTests is needed

The original persistence tests were scattered across `LifecycleRunsTests`, `DisposeSemanticsTests`,
and `SndContextWorkflowTests`. `SaveStorageContractTests` consolidates the 7 strict-read rules described in the documentation, making contract verification an independent, auditable test unit.

---

[↑ Back to Origo.Core.Tests](README.en.md)
