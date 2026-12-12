# SND Scene Tests

> [↑ Back to Origo.Core.Tests](README.en.md)
> [↔ Module under test: Origo.Core.Kernel/Snd/Scene](../Origo.Core.Kernel/Snd/Scene/README.en.md)
> [↔ Behavior under test: usage/snd-entity-model](../usage/snd-entity-model.en.md)

## Behavior Under Test Overview

Validates the SND scene host layer implementations: StubSndSceneHost entity container operations (CreateEntity/FindByName/RecoverFromMetaList/RemoveAllEntities/BuildMetaList), FullMemorySndSceneHost binding prerequisites and error paths, and NullNodeFactory no-render behavior.

SndEntityFactory spawn orchestration and ProcessAll frame processing are covered by SndEntityLifecycleBatchTests; see [Snd-Entity.md](Snd-Entity.en.md).

## Test File List

| File | Verification Focus |
|------|-------------------|
| `MemorySndSceneHostTests.cs` | Basic entity add/remove/lookup/modify and list serialization behavior of StubSndSceneHost |
| `FullMemorySndSceneHostTests.cs` | Binding prerequisites for FullMemorySndSceneHost, error paths for CreateEntity/RemoveEntity/RequestKillEntity |
| `HookContextsValidationTests.cs` | `SndHookContexts.Validate` and `FullMemorySndSceneHost.BindContext` reject a partial runtime/BeforeSave/BeforeQuit carrier at the boundary |
| `NullNodeFactoryTests.cs` | NullNodeFactory returns NullNodeHandle; Free/SetVisible are no-ops |
| `SndEntityFactoryRollbackTests.cs` | Verifies that Spawn/SpawnMany roll back when an AfterSpawn hook throws (entity removal, outgoing and incoming observer-binding teardown, strategy/node release, original exception propagation); rollback order is correct on detach-invalidating hosts (Godot wrapper semantics) so the original exception is not masked; when a rollback step itself throws, the original exception still propagates and the remaining rollback steps all execute; an incoming binding from an already-fired survivor is removed so the next save/load round-trip stays loadable; incoming-binding discovery on a host whose observer topology is unavailable is best-effort and cannot mask the original failure; a binding remounted from `OnUnmounted` is removed by the bounded cleanup retry (before and after the outgoing-binding teardown); a hook that remounts forever hits the documented give-up bound, where the survivor keeps one dangling edge and strict reload rejects the save |

## MemorySndSceneHostTests Details

### Correct Paths

| Test Method | Behavior Verified | Documentation Source |
|-------------|------------------|---------------------|
| `Spawn_AddsEntityAndMeta` | CreateEntity adds the entity to the GetEntities list and BuildMetaList | ISndSceneHost |
| `FindByName_ReturnsEntity` | FindByName finds the created entity; returns null when not found | ISndSceneHost |
| `LoadFromMetaList_DoesNotClearExisting` | RecoverFromMetaList does not clear existing entities (caller handles cleanup) | ISndSceneHost |
| `ClearAll_RemovesEntitiesAndMeta` | After RemoveAllEntities, both GetEntities and BuildMetaList are empty | ISndSceneHost |
| `SerializeMetaList_ReturnsCorrectData` | BuildMetaList returns all current entity metadata | ISndSceneHost |

### Error Paths

| Test Method | Error Triggered | Expected Behavior |
|-------------|----------------|-------------------|
| `Spawn_ThrowsOnNull` | null metadata parameter | ArgumentNullException |
| `LoadFromMetaList_ThrowsOnNull` | null metaList parameter | ArgumentNullException |
| `RemoveEntity_Missing_Throws` | Removing a non-existent entity name | InvalidOperationException |

## FullMemorySndSceneHostTests Details

### Correct Paths

| Test Method | Behavior Verified | Documentation Source |
|-------------|------------------|---------------------|
| `CreateEntity_ReturnsEntityAndAddsToCollection` | CreateEntity returns an entity; FindByName can find it; GetEntities contains it | ISndSceneHost |
| `RemoveEntity_ExistingName_RemovesAndNotFoundAfter` | After RemoveEntity, FindByName returns null | ISndSceneHost |
| `RequestKillEntity_SetsPendingKillTrue` | RequestKillEntity sets IsPendingKill to true | ISndSceneHost |

### Error Paths

| Test Method | Error Triggered | Expected Behavior |
|-------------|----------------|-------------------|
| `CreateEntity_NullMeta_ThrowsArgumentNull` | null metadata (paramName="metaData") | ArgumentNullException |
| `CreateEntity_BeforeBindWorld_ThrowsInvalidOperation` | BindWorld not yet called | InvalidOperationException, message contains "SndWorld" |
| `CreateEntity_BeforeBindContext_ThrowsInvalidOperation` | BindContext not yet called | InvalidOperationException, message contains "hook contexts" |
| `FullMemorySceneHost_BindContext_NullBeforeSave_Throws` | `BindContext` receives a carrier without the BeforeSave view | ArgumentNullException at bind time |
| `FullMemorySceneHost_BindContext_NullBeforeQuit_Throws` | `BindContext` receives a carrier without the BeforeQuit view | ArgumentNullException at bind time |
| `RemoveEntity_NonexistentName_ThrowsInvalidOperation` | Non-existent entity name | InvalidOperationException, message contains entity name |
| `RequestKillEntity_DoubleRequest_ThrowsInvalidOperation` | Duplicate RequestKillEntity call | InvalidOperationException, message contains "already pending kill" |
| `CreateEntity_EmptyName_Throws` | Empty entity name in metadata | ArgumentException (paramName="metaData") |
| `CreateEntity_WhitespaceName_Throws` | Whitespace-only entity name in metadata | ArgumentException |

## NullNodeFactoryTests Details

### Correct Paths

| Test Method | Behavior Verified | Documentation Source |
|-------------|------------------|---------------------|
| `NullNodeFactory_CreatesNullNodeHandle` | Create returns a non-null handle; Free/SetVisible are no-ops | INodeFactory |

## SndEntityFactoryRollbackTests Details

### Error Paths

| Test Method | Error Triggered | Expected Behavior |
|-------------|----------------|-------------------|
| `Spawn_AfterSpawnHookThrows_RollsBackEntityAndStrategyReferences` | AfterSpawn hook of Spawn throws InvalidOperationException | Half-initialized entity removed from the host (FindByName returns null); acquired strategy references returned (LogPoolLeaks emits no refCount warning); original exception propagates |
| `SpawnMany_AfterSpawnHookThrows_RollsBackUnfiredEntitiesOnly` | AfterSpawn hook of the second entity in SpawnMany throws InvalidOperationException | E1 whose hook already fired stays; E2 and E3 whose hooks never fired are fully rolled back; rolled-back strategy references returned |
| `Spawn_AfterSpawnHookThrows_OnDetachInvalidatingHost_PropagatesOriginalException` | AfterSpawn throws on a detach-invalidating host (Godot wrapper semantics) | Teardown happens before removal; the original exception is not masked by ObjectDisposedException |
| `Spawn_AfterSpawnHookThrows_WhenRollbackStepAlsoThrows_PropagatesOriginalAndCompletesRollback` | AfterSpawn throws and `TeardownObserverBindings` (OnUnmounted hook) also throws during rollback | Original AfterSpawn exception propagates; `ReleaseStrategiesOnly`/`TeardownOnly`/`RemoveEntity` all still execute; host removal is best-effort |
| `Spawn_DuplicateName_ThrowsBeforeCreating` | Host already contains an entity with the same name | InvalidOperationException (contains "already exists"), and no second entity is created |
| `SpawnMany_DuplicateNameInBatch_ThrowsBeforeStagingAnyEntity` | Duplicate name inside the same batch | InvalidOperationException, and no entity in the batch is created |
| `SpawnMany_CreateEntityThrows_RollsBackAlreadyStagedEntities` | CreateEntity fails mid-batch for the second entity (unregistered strategy index) | InvalidOperationException; already-staged entities removed from the host, acquired strategy references returned |
| `SpawnMany_AfterSpawnHookThrows_RemovesIncomingObserverBindingsFromSurvivors` | A survivor's AfterSpawn mounts an observer binding onto a later staged sibling whose own AfterSpawn then throws | The survivor keeps no binding to the rolled-back entity: `OnUnmounted` ran for that binding, its serialized `ObserverIndices` is empty, and a save + full reload (strict observer recovery) succeeds with the reloaded survivor still binding-free |
| `SpawnMany_AfterSpawnHookThrows_RetriesIncomingBindingCreatedByOnUnmounted` | The observer's `OnUnmounted` hook mounts a replacement binding onto the dying target while rollback removes the original one | The bounded retry removes the replacement as well: `OnUnmounted` ran twice, the remount guard fired once, and the survivor's `ObserverIndices` is empty |
| `SpawnMany_AfterSpawnHookThrows_RemovesBindingCreatedByOutgoingOnUnmounted` | The doomed entity holds an outgoing observer binding whose `OnUnmounted` hook (fired during `TeardownObserverBindings`) mounts a survivor → dying binding | The post-teardown incoming cleanup pass removes that binding: the survivor's `ObserverIndices` is empty and a save + full reload (strict observer recovery) succeeds |
| `SpawnMany_AfterSpawnHookThrows_RemountingHookCleanupIsBounded` | A pathological `OnUnmounted` hook keeps remounting a survivor → dying binding (`RemountLimit = int.MaxValue`) | Rollback terminates with bounded work (two cleanup passes × three attempts: six unmounts/remounts); the documented give-up outcome is asserted: the survivor keeps one live binding to the removed entity, and the subsequent save is rejected by strict reload recovery |
| `Spawn_AfterSpawnHookThrows_TopologyDiscoveryThrows_PropagatesOriginalAndStillRollsBack` | AfterSpawn throws on a host whose `IObserverTopologyHost.ObserverTopology` accessor throws (unbound adapter host) | The original AfterSpawn exception propagates unchanged; `ReleaseStrategiesOnly`/`TeardownOnly`/`RemoveEntity` still run and the entity is removed (incoming-binding discovery is best-effort) |

## Test Helper Strategies

| Strategy Class | Defined In | Purpose |
|----------------|-----------|---------|
| `ThrowingAfterSpawnStrategy` | SndEntityFactoryRollbackTests.cs | AfterSpawn hook throws InvalidOperationException ("Intentional AfterSpawn failure"); verifies Spawn/SpawnMany rollback |
| `NormalStrategy` | SndEntityFactoryRollbackTests.cs | Normal lifecycle strategy; the entity whose hook fired (E1) survives in SpawnMany |
| `NormalTwoStrategy` | SndEntityFactoryRollbackTests.cs | Normal lifecycle strategy; rollback candidate whose hook never fired (E3); verifies unfired entities are rolled back |
| `MountSiblingObserverStrategy` | SndEntityFactoryRollbackTests.cs | AfterSpawn resolves the staged sibling "E2" via `OwningSession.FindByName` and mounts a recording observer on it (two-phase staging makes siblings resolvable) |
| `RecordingObserver` | SndEntityFactoryRollbackTests.cs | Observer strategy recording each `OnUnmounted` target name; proves the incoming binding was cleaned up and released |
| `MountRemountSiblingObserverStrategy` | SndEntityFactoryRollbackTests.cs | AfterSpawn mounts the remounting observer onto the staged sibling "E2" |
| `RemountOnUnmountObserver` | SndEntityFactoryRollbackTests.cs | Observer whose `OnUnmounted` mounts a replacement binding onto the dying target up to `RemountLimit` times; verifies the bounded incoming-binding cleanup retry and its give-up bound |
| `MountOutgoingSiblingObserverStrategy` | SndEntityFactoryRollbackTests.cs | Doomed lifecycle strategy: mounts an outgoing observer binding onto the surviving sibling "E1" during AfterSpawn, then throws |
| `OutgoingRemountOnUnmountedObserver` | SndEntityFactoryRollbackTests.cs | Observer whose `OnUnmounted` (outgoing-binding teardown) mounts a survivor → dying binding; verifies the post-teardown incoming cleanup pass |

## Known Coverage Gaps

| Gap Description | Impact | Documentation Basis |
|-----------------|--------|---------------------|
| Thread safety of concurrent CreateEntity/RemoveEntity | Whether the scene host promises thread safety | ISndSceneHost |

---

[↑ Back to Origo.Core.Tests](README.en.md)
