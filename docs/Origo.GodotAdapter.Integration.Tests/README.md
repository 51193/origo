# Origo.GodotAdapter.Integration.Tests

> [↑ Back to Origo Manual](../README.md)

## Overview

**Origo.GodotAdapter.Integration.Tests** is an integration test project that runs inside a real Godot runtime.
Unlike the unit test project `Origo.GodotAdapter.Tests`, this project uses `Godot.NET.Sdk` and runs in
`godot --headless` mode, enabling verification of actual behavior of engine-dependent code.

## Scope and Boundary

This suite is the **behavior-in-real-engine contract**. It runs inside a real
Godot runtime against repository project references and verifies that adapter
and kernel integration behave correctly (commands, file-system operations,
entity lifecycle, bootstrap/exit, observers, save/reload).

It does **not** test NuGet packaging or external consumer adoption: package
restore, dependency/assets graphs, public-package compile isolation, and
consumer entry point startup are owned by
[the shell package consumer smoke](../usage/shell-package-consumer.md).
The CI Godot job runs this integration suite first, then the package smoke.
Keep the responsibilities distinct: a behavior regression belongs here; a
packaging/adoption regression belongs in the consumer smoke.

## Test Runner

Integration tests use a custom lightweight runner rather than xUnit:

- **`IntegrationTestRunner`**: `[GlobalClass]` AutoLoad Node, discovers and executes all
  `[IntegrationTest]`-marked methods via reflection in `_Ready()`.
  Supports two test modes:
  - **Immediate tests** (`[IntegrationTest]`): Executed immediately in `_Ready()`, suitable for tests
    that do not require tree operations
  - **Deferred tests** (`[DeferredTest]` + `IDeferredTestFixture`): Queued in `_Ready()`,
    executed in subsequent `_Process()` frames, suitable for tests requiring `AddChild` to SceneTree.
    `Setup()` method called in first frame (adds nodes to tree), test body executed in later frames.
- **`[IntegrationTest]`**: Custom attribute marking immediate test methods
- **`[DeferredTest]`**: Custom attribute marking deferred test methods
- **Assertions**: `IntegrationTestRunner.Assert(condition, message)` / `AssertEqual` /
  `AssertNotNull` / `AssertNull` / `AssertThrows<TException>` /
  `AssertContains` / `AssertEmpty` / `AssertNotEmpty`
- **Output**: Test results output to stdout with `INTEGRATION_TEST_RESULTS:` and
  `INTEGRATION_TEST_SUMMARY:` prefixes for easy CI parsing

## Capability Overview

| Test Class | File | Tests | Engine Dependency Covered |
|-----------|------|-------|--------------------------|
| GodotRuntimeSmokeTests | `Tests/GodotRuntimeSmokeTests.cs` | 5 | Godot runtime smoke (GD.Print, FileAccess/DirAccess static classes, Vector2 type, SceneTree) |
| PrivateFieldNamingIntegrationTests | `Tests/PrivateFieldNamingIntegrationTests.cs` | 1 | Reflectively scans the integration test assembly itself and verifies private fields follow the repository `_camelCase` convention |
| GodotFileSystemIntegrationTests | `Tests/GodotFileSystemIntegrationTests.cs` | 7 | `GodotFileSystem` (`res://`/`user://` read/write, directory creation, file enumeration, rename of files and directories, deletion) |
| GodotFileOperationsIntegrationTests | `Tests/GodotFileOperationsIntegrationTests.cs` | 12 | `GodotFileOperations` (ReadAllText/WriteAllText/Copy/Delete guards and correctness; nested writes create parent directories; same-path, normalized `./`, symlinked-ancestor relative symlink, case-variant, and POSIX hardlink copy preservation) |
| GodotDirectoryOperationsIntegrationTests | `Tests/GodotDirectoryOperationsIntegrationTests.cs` | 13 | `GodotDirectoryOperations` (Create/Exists/EnumerateFiles/Recursive/EnumerateDirectories/DeleteRecursive, root-path deletion guard, single-segment relative deletion, hidden-file enumeration/deletion, dot-suffixed legacy backup recovery) |
| GodotNodeHandleIntegrationTests | `Tests/GodotNodeHandleIntegrationTests.cs` | 8 | `GodotNodeHandle` (Name cache, Free, SetVisible for CanvasItem/Node3D, UnsafeGetNode) |
| GodotSndManagerInitializationTests | `Tests/GodotSndManagerInitializationTests.cs` | 6 | `GodotSndManager.BindRuntimeDependencies` / `BindContext` (null guards, chained bind flow); unbound entity operations throw the NotReady contract error instead of NRE |
| GodotSndEntityIntegrationTests | `Tests/GodotSndEntityIntegrationTests.cs` | 13 | `GodotSndEntity` (construction null guards, SetData/GetData/TryGetData, type safety, pre-recovery/post-release checks, predelete cleanup, outer facade identity in strategy hooks) |
| GodotSndManagerIntegrationTests | `Tests/GodotSndManagerIntegrationTests.cs` | 11 | `GodotSndManager` (BindRuntimeDeps double bind guard, BindContext order guard, null context/view guards, ProcessAll empty list without sealing registration, RemoveAllEntities packed-scene cache cleanup) |
| GodotSndManagerCreationIntegrationTests | `Tests/GodotSndManagerCreationIntegrationTests.cs` | 5 | `GodotSndManager` (CreateEntity/RemoveEntity/BuildMetaList/RequestKillEntity/GetEntities) |
| GodotPackedSceneNodeFactoryIntegrationTests | `Tests/GodotPackedSceneNodeFactoryIntegrationTests.cs` | 6 | `GodotPackedSceneNodeFactory` (valid/invalid scene loading, child node adding, cache reuse, up-front rejection of blank and Godot-invalid node names) |
| OrigoAutoHostBootstrapIntegrationTests | `Tests/OrigoAutoHostBootstrapIntegrationTests.cs` | 3 | `OrigoAutoHost` full `_Ready()` startup (Runtime/SndManager/ConsoleChannels, Runtime.Meta.Version aligned with the assembly informational version) |
| AdapterCommandHandlerIntegrationTests | `Tests/AdapterCommandHandlerIntegrationTests.cs` | 9 | `TreeDebugCommandHandler`, `PressButtonCommandHandler`, `CameraViewCommandHandler`; subtree/press boundary, visible-none diagnostics, hidden-node and hidden-ancestor filtering with the 3D/UI counter split |
| OrigoDefaultEntryBootstrapIntegrationTests | `Tests/OrigoDefaultEntryBootstrapIntegrationTests.cs` | 1 | `OrigoDefaultEntry` complete default property values |
| BootstrapIntegrationTests | `Tests/BootstrapIntegrationTests.cs` | 2 | `OrigoAutoHost` / `OrigoDefaultEntry` property defaults and instantiation |
| SndEntityNodeExtensionsIntegrationTests | `Tests/SndEntityNodeExtensionsIntegrationTests.cs` | 3 | `SndEntityNodeExtensions` (GetNativeNode/GetNodeFromSnd type guards) |
| GodotAdapterTypedDataRegistrationIntegrationTests | `Tests/GodotAdapterTypedDataRegistrationIntegrationTests.cs` | 1 | GodotAdapter assembly load triggers the generated `[ModuleInitializer]` kind registration |
| ObserverSaveReloadIntegrationTests | `Tests/ObserverSaveReloadIntegrationTests.cs` | 3 | Observer bindings restored across save/load; session destroy fires OnUnmounted |
| UserDataCleanupIntegrationTests | `Tests/UserDataCleanupIntegrationTests.cs` | 5 | Pre-test user:// cleanup: leftover write markers / prefixed artifacts removed, non-test and Godot system content preserved, idempotent |
| GodotSndManagerExitTreeIntegrationTests | `Tests/GodotSndManagerExitTreeIntegrationTests.cs` | 2 | `GodotSndManager._ExitTree` out-of-contract cleanup: removing the manager node directly leaves no strategy-pool reference leaks on the Core side, and strategy release still runs when `OnUnmounted` throws |
| OrigoDefaultEntryExitTreeIntegrationTests | `Tests/OrigoDefaultEntryExitTreeIntegrationTests.cs` | 3 | Normal `OrigoDefaultEntry` exit runs foreground `BeforeQuit` once; `NotificationWMCloseRequest` skips shutdown when `AutoAcceptQuit` is `false` and shuts down idempotently once when `true` |
| OrigoDefaultEntryBootstrapFailureTests | `Tests/OrigoDefaultEntryBootstrapFailureTests.cs` | 1 | `OrigoDefaultEntry` derived entry failure after base._Ready(): the next frame must fail fast instead of driving a half-initialized runtime |
| OrigoDefaultEntryContextIntegrationTests | `Tests/OrigoDefaultEntryContextIntegrationTests.cs` | 1 | `OrigoDefaultEntry.Context` exposes the SndContext after successful startup and shares the same instance with `ConfigureSaveMetadataContributors` |
| OrigoDefaultEntryStrategyRegistrationIntegrationTests | `Tests/OrigoDefaultEntryStrategyRegistrationIntegrationTests.cs` | 1 | A derived entry overrides `ConfigureStrategies` to register a strategy manually before `Bootstrap` seals the registry |

The table is the suite inventory; `IntegrationTestRunner` pins the executable
discovered-test floor. The local documentation check compares the table sum with
that floor, so intentional additions or removals must update both the table and
the runner.

## Running

### CI

```bash
bash scripts/bash/godot-test.sh
```

This script automatically:
1. Parses `Godot.NET.Sdk` version from `Origo.GodotAdapter.csproj`
2. Downloads the matching Godot mono binary (cached in `.godot_binary/`)
3. Runs `godot --headless --path Origo.GodotAdapter.Integration.Tests`
4. Parses exit code and displays results; leaked ObjectDB nodes fail the script even when tests pass

### Local

```bash
# One-click run (auto-downloads Godot binary)
bash scripts/bash/godot-test.sh

# Manual mode (existing Godot installation)
godot --headless --path Origo.GodotAdapter.Integration.Tests
```

## File Structure

```
Origo.GodotAdapter.Integration.Tests/
├── project.godot                          # Godot 4 project config
├── Origo.GodotAdapter.Integration.Tests.csproj
├── Runner/
│   ├── IntegrationTestRunner.cs           # AutoLoad test runner
│   ├── IntegrationTestAttribute.cs        # [IntegrationTest] attribute
│   ├── DeferredTestAttribute.cs           # [DeferredTest] attribute (frame-advanced tests)
│   ├── IDeferredTestFixture.cs            # Deferred test fixture interface
│   └── TestResult.cs                      # Result DTO
├── Tests/
│   ├── GodotRuntimeSmokeTests.cs          # Runtime smoke tests
│   ├── PrivateFieldNamingIntegrationTests.cs # Integration assembly private-field naming guard
│   ├── GodotFileSystemIntegrationTests.cs # File system integration tests
│   ├── GodotFileOperationsIntegrationTests.cs # File operation guard tests
│   ├── GodotDirectoryOperationsIntegrationTests.cs # Directory operation tests
│   ├── GodotNodeHandleIntegrationTests.cs # Node handle tests
│   ├── GodotSndManagerInitializationTests.cs # BindRuntimeDependencies/BindContext initialization tests
│   ├── GodotSndEntityIntegrationTests.cs # SND Entity tests
│   ├── GodotSndManagerIntegrationTests.cs # SND Manager tests
│   ├── GodotSndManagerCreationIntegrationTests.cs # Entity create/remove tests
│   ├── GodotSndManagerExitTreeIntegrationTests.cs # Manager _ExitTree teardown-fallback tests
│   ├── GodotPackedSceneNodeFactoryIntegrationTests.cs # PackedScene loading tests
│   ├── OrigoAutoHostBootstrapIntegrationTests.cs # Full startup tests
│   ├── AdapterCommandHandlerIntegrationTests.cs # Command handler tests
│   ├── SndEntityNodeExtensionsIntegrationTests.cs # Extension method tests
│   ├── GodotAdapterTypedDataRegistrationIntegrationTests.cs # Assembly-load-triggered TypedData kind registration tests
│   ├── BootstrapIntegrationTests.cs       # Bootstrap defaults / instantiation tests
│   ├── OrigoDefaultEntryBootstrapIntegrationTests.cs # Default entry property tests
│   ├── ObserverSaveReloadIntegrationTests.cs # Observer binding save/load recovery tests
│   ├── UserDataCleanupIntegrationTests.cs # Test-process user:// cleanup tests
│   ├── OrigoDefaultEntryBootstrapFailureTests.cs # Derived entry bootstrap failure fail-fast test
│   ├── OrigoDefaultEntryContextIntegrationTests.cs # Context exposure / shared-instance test
│   ├── OrigoDefaultEntryExitTreeIntegrationTests.cs # Normal entry exit runs BeforeQuit exactly once
│   └── OrigoDefaultEntryStrategyRegistrationIntegrationTests.cs # ConfigureStrategies manual-registration test
├── TestSupport/
│   ├── StubConsoleOutput.cs
│   ├── StubNodeFactory.cs
│   └── IntegrationTestHarness.cs
└── TestScenes/
    ├── minimal.tscn                       # Minimal root scene (project main scene)
    ├── empty_scene.json                   # Empty scene payload referenced by test_entry_levels.json
    ├── test_entry_levels.json             # Entry-level fixture for OrigoDefaultEntry context tests
    ├── empty_scene_aliases.map            # Empty scene-alias map for OrigoDefaultEntry tests
    ├── empty_templates.map                # Empty template map for entry and mapping tests
    └── test_empty_node.tscn               # Packed-scene loading fixture
```

## Version Management

- **`Godot.NET.Sdk` MSBuild SDK reference**: Not updated by Dependabot's NuGet ecosystem
  (a `<Project Sdk="...">` reference is not a `PackageReference`); bump it together with the
  adapter and consumer pins. `scripts/bash/godot-test.sh`, `scripts/bash/package-consumer-smoke.sh`, and
  `scripts/bash/validate-release-packages.sh` fail when the pins drift
- **Godot engine binary**: `scripts/bash/download-godot.sh` parses the SDK version from `Origo.GodotAdapter/Origo.GodotAdapter.csproj`, verifies the downloaded archive against the pinned SHA-512 digest in `scripts/bash/godot-binaries.sha512`, and caches it under `.godot_binary/`. Bump `godot-binaries.sha512` whenever the `Godot.NET.Sdk` pin advances

## Complementarity with Unit Tests

| Dimension | Unit Tests | Integration Tests |
|-----------|-----------|-------------------|
| Runtime | Pure .NET | Godot `--headless` |
| Speed | Fast (milliseconds) | Slower (requires Godot engine startup) |
| Coverage | Core logic, serialization, path handling | Real file I/O, Node lifecycle, engine API |
| CI Role | Primary blocking gate (with coverage threshold) | Supplementary blocking gate |

---

[↑ Back to Origo Manual](../README.md)
