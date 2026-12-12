# Strategy Test Framework Tests

> [↑ Back to Origo.Core.Tests](README.en.md)
> [↔ Behavior under test: usage/strategy-testing](../usage/strategy-testing.en.md)

## Behavior Under Test Overview

Validates the correctness of the StrategyTestScenario test framework itself. This framework resides in `Origo.Core.Tests/TestSupport/` and is part of the test infrastructure (outlined in [Tests README](README.en.md)), with no corresponding production module.

Ensures that the framework's Harness correctly simulates EntityStrategy's Process/RunFrames/lifecycle hooks and ActiveStrategy's Invoke calls, and correctly records deferred side effects; persistence orchestration is host-only and not part of the harness.

## Test File List

| File | Verification Focus |
|------|-------------------|
| `StrategyTestScenarioTests.cs` | EntityStrategy Harness: Process/AfterSpawn/lifecycle hooks/blackboard/template cloning/side effects |
| `ActiveStrategyTestScenarioTests.cs` | ActiveStrategy Harness: Invoke/InvokeViaEntity/data read-write/blackboard/side effects/templates |

## StrategyTestScenarioTests Details

### Correct Paths

| Test Method | Behavior Verified | Documentation Source |
|-------------|------------------|---------------------|
| `Process_ModifiesDataAcrossFrames` | After RunFrames(5, 1.0), hp drops from 100 to 50 | strategy-testing: Phase 2 |
| `RunFrame_ExecutesDeferredActions` | RunFrame executes deferred actions | strategy-testing: Deferred actions |
| `Build_CallsAfterSpawn` | Build automatically triggers AfterSpawn → max_hp=200 | strategy-testing: Phase 1 |
| `HookViews_AreDistinctPhaseProjections` | The harness passes distinct runtime/BeforeSave/BeforeQuit views; cross-view casts fail | capability model |
| `HookViews_ContentIsReadOnlyProjection` | The phase views expose a read-only content projection; the harness `Content` cannot be cast to the host `ISndTemplateAccess` | capability model |
| `SystemBlackboardConfig_IsAccessible` | After WithSystemConfig, strategy can read SystemBlackboard | strategy-testing |
| `ProgressBlackboardConfig_IsAccessible` | After WithProgressConfig, strategy can read ProgressBlackboard | strategy-testing |
| `SessionBlackboardConfig_IsAccessible` | After WithSessionConfig, strategy can read SessionBlackboard | strategy-testing |
| `EntityName_DefaultsAndCanBeOverridden` | Default __test_entity__; WithEntityName("MyPlayer") overrides | strategy-testing |
| `Template_CanBeRegisteredAndCloned` | After WithTemplate, strategy can Clone to get template data | strategy-testing |
| `TriggerLifecycleHooks_ExecuteStrategyHooks` | After 3 hooks triggered, hook_count=3 | strategy-testing |
| `MultipleFrames_AccumulateCorrectly` | After 100 frames, frame_count=100 | strategy-testing |
| `TryGetEntityData_ReturnsTrueForExistingKey` | TryGetEntityData returns (true, value) for existing key | strategy-testing |

### Error Paths

| Test Method | Error Triggered | Expected Behavior |
|-------------|----------------|-------------------|
| `For_EmptyStrategyIndex_ThrowsArgumentException` | Empty strategy index | ArgumentException |
| `TryGetEntityData_ReturnsFalseForMissingKey` | Non-existent key | found=false |
| `TryGetEntityData_ReturnsFalseForTypeMismatch` | int read as string type | found=false |
| `WithTemplate_Null_ThrowsArgumentNullException` | null template | ArgumentNullException |

### Boundary Paths

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `WithEntityName_EmptyString_UsesDefault` | "  " whitespace name | Falls back to __test_entity__ |
| `TriggerBeforeSave_EnforcesArchiveWriteWindow` | BeforeSave archive writes inside `TriggerBeforeSave`, then the retained view writes after the hook | `WriteFile`, `WriteObject`, and `DeleteFile` succeed inside the window; delayed calls throw `InvalidOperationException` |
| `TriggerBeforeSave_RejectsRetainedViewDuringSubsequentBeforeSaveWindow` | Unopened default BeforeSave view plus a view retained from the first `TriggerBeforeSave` used inside a second `TriggerBeforeSave` | Unopened writes and stale-view writes throw `InvalidOperationException` even while the second pass is open; reads and the second pass's own writes succeed |

## ActiveStrategyTestScenarioTests Details

### Correct Paths

| Test Method | Behavior Verified | Documentation Source |
|-------------|------------------|---------------------|
| `Invoke_WithNoInput_ReturnsExpectedResult` | Build → Invoke with no input returns strategy default 42 | strategy-testing: ActiveStrategy |
| `Invoke_WithInput_PassesInputToStrategy` | Build → Invoke("hello") passes the string; strategy returns the same value | strategy-testing: ActiveStrategy |
| `Invoke_WithComplexInput_PassesThrough` | Anonymous object input passed to strategy and returned as-is | strategy-testing: ActiveStrategy |
| `Strategy_ReadsEntityData_SetViaBuilder` | WithData sets counter/label; strategy reads them and concatenates into return string | strategy-testing: ActiveStrategy |
| `Strategy_WritesEntityData_HarnessCanReadBack` | Strategy writes invoke_count/invoke_status; Harness reads back via GetEntityData | strategy-testing: ActiveStrategy |
| `MultipleInvokes_IncrementData` | After 3 Invokes, invoke_count=3 | strategy-testing: ActiveStrategy |
| `InvokeViaEntity_DelegatesToStrategy` | InvokeViaEntity with no input delegates to strategy returning 42 | strategy-testing: ActiveStrategy |
| `InvokeViaEntity_WithInput_DelegatesCorrectly` | InvokeViaEntity("world") delegates to strategy returning "world" | strategy-testing: ActiveStrategy |
| `SystemConfig_AccessibleInStrategy` | After WithSystemConfig, strategy reads via SystemBlackboard | strategy-testing: Blackboard |
| `ProgressConfig_AccessibleInStrategy` | After WithProgressConfig, strategy reads via ProgressBlackboard | strategy-testing: Blackboard |
| `SessionConfig_AccessibleInStrategy` | After WithSessionConfig, strategy reads via SessionBlackboard | strategy-testing: Blackboard |
| `AllThreeBlackboards_Accessible` | All three blackboard layers configured; strategy can read all | strategy-testing: Blackboard |
| `DefaultEntityName_IsTestEntity` | Default entity name is __test_entity__ | strategy-testing: ActiveStrategy |
| `CustomEntityName_PassedToStrategy` | After WithEntityName("MyCustomEntity"), strategy gets it via entity.Name | strategy-testing: ActiveStrategy |
| `Strategy_EnqueueBusinessDeferred_TracksCount` | Invoke → FlushDeferredActions; DeferredActionCount=1 | strategy-testing: Deferred actions |
| `Strategy_MultipleDeferredActions_TracksAll` | WithData("defer_count", 3) → Invoke → Flush; count=3 | strategy-testing: Deferred actions |
| `WithTemplate_RegistersTemplateForCloning` | After WithTemplate, CloneTemplate gets template data and concatenates into return string | strategy-testing: Templates |
| `Entity_AfterBuild_IsAccessible` | After Build, Entity is non-null; Name is __test_entity__ | strategy-testing: ActiveStrategy |
| `FoodKeyGeneration_Invoke_GeneratesSequentialKeys` | 3 Invokes produce Food_xxxx ascending keys; next_id=4 | strategy-testing: ActiveStrategy |

### Error Paths

| Test Method | Error Triggered | Expected Behavior |
|-------------|----------------|-------------------|
| `GetEntityData_WithMissingKey_Throws` | Reading non-existent key | InvalidOperationException |
| `GetEntityData_WithWrongType_Throws` | Reading int field as string type | InvalidOperationException |
| `ForActive_WithNullOrEmptyIndex_Throws` | null/empty/whitespace strategy index | ArgumentException |
| `WithTemplate_WithNull_Throws` | null template | ArgumentNullException |

### Boundary Paths

| Test Method | Boundary Condition | Expected Behavior |
|-------------|-------------------|-------------------|
| `Invoke_WithNullInput_StrategyReceivesNull` | Invoke with no input passes null | Strategy receives null and returns null |
| `Invoke_StrategyReturnsNull_IsNull` | Strategy returns null | Invoke returns null |
| `TryGetEntityData_WithMissingKey_ReturnsFalse` | TryGetEntityData for non-existent key | found=false |
| `WithEntityName_EmptyOrWhitespace_ResetsToDefault` | WithEntityName("  ") whitespace name | Entity name falls back to __test_entity__ |
| `Entity_AfterBuild_StartswithCleanData` | After Build without WithData, the first Invoke creates the strategy-owned key | key absent before Invoke, 1 after |

## Test Helper Strategies

| Strategy Class | Defined In | Purpose |
|----------------|-----------|---------|
| `DamageStrategy` | `StrategyTestScenarioTests.cs` | Deducts hp each frame via Process; verifies multi-frame accumulation |
| `DeferredActionStrategy` | `StrategyTestScenarioTests.cs` | EnqueueBusinessDeferred during Process |
| `AfterSpawnInitStrategy` | `StrategyTestScenarioTests.cs` | Sets max_hp=200 in AfterSpawn |
| `BeforeSaveWindowStrategy` | `StrategyTestScenarioTests.cs` | Exercises the harness BeforeSave archive window and retains the view for post-window checks |
| `CrossPassBeforeSaveWindowStrategy` | `StrategyTestScenarioTests.cs` | Retains the first-pass `IBeforeSaveContext` and verifies it cannot write during a second `TriggerBeforeSave` pass |
| `BlackboardReaderStrategy` | `StrategyTestScenarioTests.cs` | Reads SystemBlackboard to entity data |
| `ProgressBlackboardReaderStrategy` | `StrategyTestScenarioTests.cs` | Reads ProgressBlackboard |
| `SessionBlackboardReaderStrategy` | `StrategyTestScenarioTests.cs` | Reads SessionBlackboard |
| `TemplateCloneStrategy` | `StrategyTestScenarioTests.cs` | CloneTemplate to obtain template data |
| `LifecycleRecordingStrategy` | `StrategyTestScenarioTests.cs` | Increments hook_count across 3 hooks |
| `FrameCounterStrategy` | `StrategyTestScenarioTests.cs` | Increments frame_count each frame |
| `NopStrategy` | `StrategyTestScenarioTests.cs` | Empty strategy for default value verification |
| `SimpleAnswerStrategy` | `ActiveStrategyTestScenarioTests.cs` | Invoke returns 42 |
| `EchoInputStrategy` | `ActiveStrategyTestScenarioTests.cs` | Invoke returns input |
| `DataWritingStrategy` | `ActiveStrategyTestScenarioTests.cs` | Writes entity data during Invoke |
| `BusinessDeferredStrategy` | `ActiveStrategyTestScenarioTests.cs` | EnqueueBusinessDeferred 1 or defer_count times |
| `TemplateCloneStrategy` | `ActiveStrategyTestScenarioTests.cs` | CloneTemplate and serialize data |
| `DataReadingStrategy` | `ActiveStrategyTestScenarioTests.cs` | Reads entity data and concatenates string |
| `BlackboardReadingStrategy` | `ActiveStrategyTestScenarioTests.cs` | Reads from three blackboard layers |
| `EntityNameStrategy` | `ActiveStrategyTestScenarioTests.cs` | Returns entity.Name |
| `NullReturnStrategy` | `ActiveStrategyTestScenarioTests.cs` | Invoke returns null |
| `FoodKeyGeneratorStrategy` | `ActiveStrategyTestScenarioTests.cs` | Generates Food_xxxx format keys |

`TriggerBeforeSave` opens the production-equivalent archive write window around the hook; writes after it returns throw, so the harness does not mask a lifecycle misuse. Hooks receive phase-specific projections; persistence orchestration is host-only and the harness records no save/load/switch requests.

## Known Coverage Gaps

| Gap Description | Impact | Documentation Basis |
|-----------------|--------|---------------------|
| Behavior of Harness's Entity property when accessed before Build | Defensive programming | strategy-testing |
| Multi-strategy entity testing (multiple strategies on one entity) | Inter-strategy interaction verification | snd-entity-model |
| BeforeDead hook behavior verification | BeforeDead is not tested | strategy-testing: TriggerBeforeDead |

---

[↑ Back to Origo.Core.Tests](README.en.md)
