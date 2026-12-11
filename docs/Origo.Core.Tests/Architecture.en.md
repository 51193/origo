# Architecture Guardrail Tests

> [↑ Back to Origo.Core.Tests](README.en.md)
> [↔ Module under test: Origo.Core/README.en.md](../Origo.Core/README.en.md)
> [↔ Behavior under test: architecture/overview](../architecture/overview.en.md)

## Behavior Under Test Overview

Verifies Origo's architectural constraints: Core assembly does not reference Godot (layer isolation),
ISndContext is a pure composition interface (Interface Segregation Principle), strategies are validated
as stateless via reflection at registration (rejects mutable instance fields and writable properties; allows deeply immutable readonly fields), private-field naming is checked for Core, Kernel, Contracts, and Origo.TestSupport, the build settings that make the IDE dead-code analyzers run are pinned, and the guard detectors themselves are pinned by negative controls that require a known violation to be reported.

## Test File List

| File | Verification Focus |
|------|-------------------|
| `CoreArchitectureGuardrailTests.cs` | Layer isolation, interface composition, shell API classification completeness, Contracts/Kernel dependency direction, consumers can complete full workflow through pure interfaces |
| `AutoInitializerGuardTests.cs` | Strategy statelessness validation: mutable instance fields and writable instance properties rejected, static and readonly fields allowed; null-callback and meta-list guards. Missing `[StrategyIndex]` rejection is covered in [Snd-Strategy](Snd-Strategy.en.md) by `ActiveStrategyTests` / `ObserverStrategyTests` |
| `BuildGateGuardTests.cs` | Build configuration that makes the dead-code analyzers real: `EnforceCodeStyleInBuild`, warnings as errors, and the `IDE0051`/`IDE0052` severities |
| `ArchitectureGuardNegativeControlTests.cs` | Negative controls proving the private-field naming and shell API classification detectors actually report violations; a detector that silently returned an empty list would otherwise pass every positive guard |

## CoreArchitectureGuardrailTests Test Details

### Happy Path

| Test Method | Verified Behavior | Doc Reference |
|------------|-------------------|---------------|
| `CoreAssembly_ShouldNotReferenceGodot` | Core assembly does not reference any Godot assemblies | architecture/overview: platform independence |
| `CoreAssembly_ShouldNotContainTestOnlyStubOrLevelBuilder` | The Core production assembly contains no test/offline stubs (StubSndSceneHost/StubSndEntity/LevelBuilder); they belong in Origo.TestSupport | AGENTS.md: early-development rule |
| `SceneWriteInterfacesAndSpawnFactory_AreInternal` | `ISndSceneHost`/`ISndSceneAccess`/`ISndContextAttachableSceneHost`/`IOwningSessionBindable` and `SndEntityFactory` are internal | architecture/overview: single access path |
| `PrivateFields_FollowUnderscoreCamelCase` | Core, Kernel, and Contracts production private fields follow `_camelCase` naming | .editorconfig naming rule |
| `TestSupport_PrivateFields_FollowUnderscoreCamelCase` | Origo.TestSupport private fields follow `_camelCase` naming | .editorconfig naming rule |
| `ISndContext_ShouldBeCompositionInterface_WithCompanionProperties` | ISndContext declares only `Bootstrap()` and `Shutdown()` as methods; all capabilities are companion facet properties | Snd Abstraction: ISP |
| `ISndContext_ShouldExposeAllRoleInterfacesAsCompanionProperties` | ISndContext exposes all role-interface capabilities through typed companion properties (runtime facet for deferred/console, state facet for blackboards/state machines, persistence facet for save/lifecycle/archive/paths, content facet for templates/files/entry path), not interface inheritance | Snd Abstraction: ISndContext composition |
| `SndContext_ShouldNotImplementRoleInterfaces` | The SndContext concrete type implements no role interfaces (pure composition object) | Snd Abstraction: ISndContext composition |
| `SndContext_CompanionProperties_ShareConsistentState` | Companion properties share the same blackboard instances (SystemBlackboard/ProgressBlackboard) | Snd Abstraction: ISndContext composition |
| `IStateMachineContext_ShouldInheritSharedRoleInterfaces` | IStateMachineContext inherits ISndBlackboardAccess + ISndDeferredActions | StateMachine Abstraction |
| `StrategyHookContexts_ShouldExposeOnlyPhaseCapabilities` | The three hook views declare exactly their phase members (no save/load/switch request), inherit only `ISndBlackboardAccess`/`ISndDeferredActions`, keep the BeforeSave archive view a read-only subtype, the concrete internal views implement only their phase interface (no `ISndContext` downcast), and the nested archive/content projections/state-machine proxies do not implement host write surfaces | Snd Abstraction: capability views |
| `ShellRuntimeSurfaces_ShouldExposeSingleBlackboardAndMetaListPaths` | No flat system-blackboard shortcut on `IOrigoRuntime`; metadata-list resolution is absent from `ISndWorldAccess` and stays on the template capability | architecture/overview: single access path |
| `DeferredFlush_ShouldNotBePublicBusinessSurface` | Frame flushing goes only through `IOrigoFrameDriver.DriveFrame`; `ISndDeferredActions` and `OrigoRuntime` expose no bypassable public flush | architecture/overview: single access path |
| `ConsolePump_ShouldNotBePublicBusinessSurface` | Console processing goes only through `IOrigoFrameDriver.DriveFrame`; `ISndConsoleAccess` and `OrigoConsole` expose no bypassable public pump | architecture/overview: single access path |
| `SessionFrameSteps_ShouldNotBePublicBusinessSurface` | Session frame steps go only through the kernel frame driver; `ISessionManager` exposes no bypassable `ProcessAllSessions`/`KillPendingAllSessions` | architecture/overview: single access path |
| `IEntityLifecycle_ShouldBeInternal` | IEntityLifecycle is internal — business code must not trigger lifecycle hooks directly | Runtime: lifecycle orchestration |
| `SndEntity_LifecycleMethods_ShouldBeInternal` | Concrete lifecycle methods like SndEntity.Process are internal, invoked only by framework orchestration | Runtime: lifecycle orchestration |
| `Consumer_UsingOnlyPublicInterfaces_CanPerformSaveLoadWorkflow` | Completes save→load workflow using only public interfaces | architecture/overview: test strategy |
| `Consumer_AccessesAllRoleInterfaces_ThroughISndContext` | All role-interface capabilities accessible through ISndContext (including ISndFileAccess file read/write, ISndArchiveFileAccess in-archive files) | Snd Abstraction |
| `SaveLoad_TriggeredThroughISndSaveOperations` | Save/Load triggered through ISndSaveOperations interface | persistence-flow |
| `SessionLifecycle_ManagedThroughISessionManager` | Session lifecycle managed through ISessionManager | session-model |
| `ISessionRun_ProvidesRuntimeAccess` | ISessionRun provides Blackboard/SceneHost/StateMachines access | session-model |
| `SessionManager_ProvidesCreateAndDestroyOperations` | ISessionManager provides CreateBackgroundSession/DestroySession | session-model |
| `ConsoleCommandHandlerBase_ShouldBePublic_SoExternalProjectsCanExtendIt` | ConsoleCommandHandlerBase is public, external projects can derive custom command handlers | console-bridge |
| `ShellApiClassification_CoversEveryCoreExport` | Every Core export appears exactly once in the English classification table; a new export must update the classification first | architecture/shell-api-classification |
| `ShellApiClassification_CoversEveryContractsExport` | Every `Origo.Core.Contracts` export appears exactly once in the English classification table | architecture/shell-api-classification |
| `ShellApiClassification_CoversEveryKernelExport` | Every `Origo.Core.Kernel` export appears exactly once in the English classification table | architecture/shell-api-classification |
| `Kernel_ShouldNotReferenceImplementationsOrGodot` | Kernel references neither `Origo.Core`, adapter, nor ConsoleBridge assemblies, and references no Godot assembly | architecture/shell-kernel-boundary |
| `Kernel_ShouldReferenceContracts` | Kernel explicitly references `Origo.Core.Contracts` | architecture/shell-kernel-boundary |
| `Core_ShouldReferenceKernel` | `Origo.Core` explicitly references `Origo.Core.Kernel` | architecture/shell-kernel-boundary |
| `TypedData_ShouldLiveInContractsAssembly` | The TypedData type identity lives in `Origo.Core.Contracts` | architecture/shell-kernel-boundary |
| `CoreAssembly_ShouldNotDeclareTypedData` | The `Origo.Core` assembly no longer declares the TypedData type | architecture/shell-kernel-boundary |
| `DataSourceNode_ShouldLiveInContractsAssembly` | The DataSourceNode type identity lives in `Origo.Core.Contracts` | architecture/shell-kernel-boundary |
| `Contracts_ShouldNotReferenceImplementationsOrGodot` | The contracts assembly references neither `Origo.Core`, adapter, nor ConsoleBridge assemblies, and references no Godot assembly | architecture/shell-kernel-boundary |
| `Core_ShouldReferenceContracts` | The `Origo.Core` assembly explicitly references `Origo.Core.Contracts`, pinning the contract dependency direction | architecture/shell-kernel-boundary |
| `BootstrapUtilitiesAndMappingLoaders_AreInternal` | `OrigoAutoInitializer` is internal and `SndWorld.LoadSceneAliases`/`LoadTemplates` expose no public methods | architecture/overview: single access path |
| `OrigoRuntimeAndSndWorld_ShouldLiveInKernelAssembly` | OrigoRuntime/SndWorld/SndContext/SndContextParameters all live in the `Origo.Core.Kernel` assembly | architecture/shell-kernel-boundary |
| `RuntimeContracts_ShouldLiveInContractsAssembly` | IOrigoRuntime/ISndWorldAccess/OrigoHostOptions all live in the `Origo.Core.Contracts` assembly | architecture/shell-kernel-boundary |
| `SndEntityContract_ShouldLiveInContractsAssembly` | The `ISndEntity` contract identity lives in the `Origo.Core.Contracts` assembly | architecture/shell-kernel-boundary |
| `SndContextContract_ShouldLiveInContractsAssembly` | The `ISndContext` contract identity lives in the `Origo.Core.Contracts` assembly | architecture/shell-kernel-boundary |

## AutoInitializerGuardTests Test Details

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|------------|-----------------|-------------------|
| `SndWorld_RegisterStrategy_WithStatefulInstanceField_Throws` | Registering strategy with instance fields | InvalidOperationException naming the offending field (`_counter`); the counter advanced by Process proves the field is mutable instance state |
| `SndWorld_RegisterStrategy_WithWritableInstanceProperty_Throws` | Registering strategy with writable instance properties | InvalidOperationException (contains "invalid instance members") |
| `SndWorld_RegisterTypeMappings_NullCallback_Throws` | null callback | ArgumentNullException |

### Happy Path

| Test Method | Verified Behavior | Doc Reference |
|------------|-------------------|---------------|
| `SndWorld_RegisterStrategy_WithOnlyStaticFields_Succeeds` | Strategy with only static fields registers successfully | snd-entity-model: strategy pool rules |
| `SndWorld_RegisterStrategy_WithReadonlyInstanceField_Succeeds` | Strategy with readonly instance field registers successfully (framework allows readonly fields) | snd-entity-model |
| `SndWorld_WriteMetaListNode_NonListEnumerable_UsesToListPath` | Non-List IEnumerable as meta list goes through ToList path, serializes correctly | snd-entity-model |

### Boundary Path

| Test Method | Boundary Condition | Expected Behavior |
|------------|-------------------|-------------------|
| `DiscoverAndRegisterStrategies_WithBroadSkipPrefixes_ReturnsZero` | Skip all assemblies (Origo prefix) | Registers 0 strategies |
| `DiscoverAndRegisterStrategies_SkippingTestAssembly_DoesNotRegisterFromSkippedAssembly` | Skip the test assembly itself | Registers 0 strategies |

## BuildGateGuardTests Test Details

### Happy Path

| Test Method | Verified Behavior | Doc Reference |
|------------|-------------------|---------------|
| `BuildProperties_EnableCodeStyleAnalyzers_AndTreatWarningsAsErrors` | `Directory.Build.props` keeps `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors` enabled, so the IDE analyzers run during the build and a warning fails it | META-TEST: Dead-Code Gate |
| `EditorConfig_MakesDeadCodeAnalyzersErrors` | `.editorconfig` keeps `IDE0051` (unused private member) and `IDE0052` (unread private member) at error severity | META-TEST: Dead-Code Gate |

## ArchitectureGuardNegativeControlTests Test Details

### Happy Path

| Test Method | Verified Behavior | Doc Reference |
|------------|-------------------|---------------|
| `PrivateFieldNamingConvention_ReportsNonConformingPrivateFields` | The detector reports exactly the two known non-conforming private fields of the fixture and reports nothing for the conforming fixture | AGENTS.md: consistent code format |
| `PrivateFieldNamingConvention_CleanFixture_ReportsNoViolations` | A conforming fixture produces no violations (control for the reporting assertions) | AGENTS.md: consistent code format |
| `PrivateFieldNamingConvention_AssemblyScan_ReportsFixtureViolations` | The assembly-level entry point reports the known fixture fields, proving the full assembly scan reaches them | AGENTS.md: consistent code format |
| `ShellApiClassification_ValidTable_ReportsNoViolations` | The tracked table read through the table-path entry point reports no violations for the Core assembly (control) | architecture/shell-api-classification |

### Error Path

| Test Method | Triggered Error | Expected Behavior |
|------------|----------------|-------------------|
| `ShellApiClassification_MissingRow_ReportsUnclassifiedType` | A table copy with one exported `Origo.Core` row removed | Violation names the removed type as "not classified" |
| `ShellApiClassification_UnknownClassification_IsReported` | A table copy with an invalid classification value | Violation reports `unknown classification` |
| `ShellApiClassification_NotExportedRow_IsReported` | A table copy with a row for a type that is not exported | Violation reports the type "is not exported at this commit" |
| `ShellApiClassification_DuplicateRow_IsReported` | A table copy with a duplicated row | Violation reports `duplicate classification row` |
| `ShellApiClassification_MissingTable_Throws` | A missing classification table file | `FileNotFoundException` instead of silently accepting the assembly |

## Known Coverage Gaps

None — the public-API exposure concern is covered by existing guards rather than an uncovered gap:

- A public signature cannot reference an internal type: the C# compiler rejects the inconsistent accessibility (for example `CS0051`), so an "internal concrete type name in public API" case cannot compile, let alone ship.
- Kernel types leaking into `Origo.Core` / `Origo.GodotAdapter` public signatures are rejected by `CoreShellPublicSignatures_ShouldNotExposeKernelTypes` and `AdapterShellPublicSignatures_ShouldNotExposeKernelTypes`.
- The exported shell surface is pinned by the `ShellApiClassification_*` guards and by the Roslyn API baseline gate (`scripts/bash/api-inventory.sh`).

---

[↑ Back to Origo.Core.Tests](README.en.md)
