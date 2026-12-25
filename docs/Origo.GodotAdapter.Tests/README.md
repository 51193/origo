# Origo.GodotAdapter.Tests

> [↑ Back to Origo Manual](../README.md)
> [↔ Module under test: Origo.GodotAdapter](../Origo.GodotAdapter/README.md) · [↔ Godot Headless Integration Tests](../Origo.GodotAdapter.Integration.Tests/README.md)

## Test Strategy Overview

The tests for `Origo.GodotAdapter` verify the engine-independent logic of the Godot 4 adapter layer: virtual path delegation (`res://` / `user://`), Godot math/geometry type serialization and `TypedData` layered accessors, adapter console command handlers and projection math, pure-C# entity collection orchestration, logging delegation, and architecture boundaries.

Since `GodotAdapter` links `GodotSharp`, **any native Godot engine call (including `new Node()` and `GD.Print`) SIGSEGVs the pure-.NET test host**. Source files whose bodies directly invoke Godot native APIs are excluded from Coverlet via `ExcludeByFile` in `Origo.GodotAdapter.Tests.csproj` with one documented technical reason per file:
- `GodotSndEntity.cs`, `GodotSndManager.cs`, `OrigoAutoHost.cs`, `OrigoDefaultEntry*.cs` (`Node` subclasses; instantiation and scene-tree calls require a live engine)
- `FileSystem/` (`GodotFileOperations.cs`, `GodotDirectoryOperations.cs`, `GodotFileSystem.cs` invoke static `Godot.FileAccess` / `DirAccess`; pure-C# path canonicalization lives in `GodotPathCanonicalizer.cs` and stays measured)
- `GodotNodeHandle.cs`, `GodotPackedSceneNodeFactory.cs` (require live engine nodes/resources)
- `CameraViewCommandHandler.cs` (`ExecuteCore` starts with `Engine.GetMainLoop()`)

To keep the exclusion surface minimal, entity-collection orchestration (add/remove, lookup, staged batch recovery rollback, frame iteration with mutation detection, kill marking) is extracted into pure-C# `SndEntityCollection<T>` (`Origo.GodotAdapter/Snd/SndEntityCollection.cs`) and path canonicalization / case-insensitive alias checks into `GodotPathCanonicalizer` (`Origo.GodotAdapter/FileSystem/GodotPathCanonicalizer.cs`), both unit-tested directly; generated `TypedData` accessors for every registered Godot type are covered parametrically by `GodotTypedDataGeneratedCoverageTests`. Coverlet enforces ≥ 90% minimum line coverage (`Threshold=90`, `ThresholdStat=minimum`, centralized in `Directory.Test.props`) over all non-excluded `[Origo.GodotAdapter]*` files, while engine-dependent files are verified inside a real `godot --headless` runtime by [Origo.GodotAdapter.Integration.Tests](../Origo.GodotAdapter.Integration.Tests/README.md).

## Test Layers

| Layer | Project | Runtime | Verification Scope |
|-------|---------|---------|--------------------|
| Unit tests | `Origo.GodotAdapter.Tests` | Pure .NET (`Microsoft.NET.Sdk`) | Architecture guards, pure-C# collection/rollback, Godot type converters & generated `TypedData` accessors, console command validation & projection math, path delegation, `GodotLogger` |
| Integration tests | `Origo.GodotAdapter.Integration.Tests` | Godot `--headless` (`Godot.NET.Sdk`) | Real `res://`/`user://` I/O, `Node` lifecycle & `_ExitTree` teardown, `PackedScene` loading, `OrigoAutoHost` / `OrigoDefaultEntry` bootstrap, ObjectDB leak checks |

## Test Suite Directory Map

| Test Directory | Verification Focus | Owning Production Docs |
|----------------|--------------------|------------------------|
| `Architecture/` | Adapter `SndContext` role-interface completeness, `ISessionManager` lifecycle path, `CommandHandlerBase` public visibility, `GodotSndEntity` internal lifecycle sealing, `GodotSndManager` write-path sealing, `_camelCase` private fields, no kernel types in public adapter signatures | [GodotAdapter](../Origo.GodotAdapter/README.md), [Shell API Baseline](../architecture/shell-api-baseline.md) |
| `Snd/` | `SndEntityCollection<T>` CRUD, snapshot iteration, mutation-during-process rejection, staged batch recovery rollback, assembly-load `TypedData` kind registration, `SndEntityNodeExtensions` (`GetNativeNode` / `GetNodeFromSnd<T>`), `GodotPackedSceneNodeFactory` constructor guard | [GodotAdapter/Snd](../Origo.GodotAdapter/Snd/README.md) |
| `Console/` | `press_button`, `camera_view`, and `tree_debug` validation/guards, `CommandHandlerBase` argument bounds, `ProjectionHelper` world-to-screen frustum and behind-camera math | [GodotAdapter/Console](../Origo.GodotAdapter/Console/README.md) |
| `FileSystem/` | `GodotFileSystem` `res://` / `user://` path combination and parent-directory delegation to `PathUtility`; `GodotPathCanonicalizer` symlink-chain resolution and case-insensitive alias detection | [GodotAdapter/FileSystem](../Origo.GodotAdapter/FileSystem/README.md) |
| `Logging/` | `GodotLogger` delegate injection, null-handler guard, and `MinimumLevel` filtering (default `Info`) | [GodotAdapter/Logging](../Origo.GodotAdapter/Logging/README.md) |
| `Serialization/` | Round-trip converters, `TypeStringMapping`, and parametric generated `TypedData` accessor/kind/object-converter coverage for all registered Godot types (`Kind >= 128`), plus `[Trait("Category", "Benchmark")]` throughput tests | [GodotAdapter/Serialization](../Origo.GodotAdapter/Serialization/README.md), [Performance Baselines](../benchmarks/README.md) |
| `TestSupport/` | Engine-free adapter test helpers (`NullFileSystem`, adapter-local `TestSndSceneHost`, `InMemorySndEntity`, `TestRuntimeHelper`) complementing shared [Origo.TestSupport](../Origo.TestSupport/README.md) doubles | [Origo.TestSupport](../Origo.TestSupport/README.md) |

## Local Test Support Facilities (`TestSupport/`)

Common doubles (`TestLogger`, `PerfReporter`, `MemoryFileSystem`, etc.) are referenced from [Origo.TestSupport](../Origo.TestSupport/README.md). `Origo.GodotAdapter.Tests/TestSupport/` defines four adapter-local helpers in the flat `Origo.GodotAdapter.Tests` namespace — note the deliberate contract divergences from shared `Origo.TestSupport` types:

| Facility | Type | Purpose & Contract Divergence |
|----------|------|-------------------------------|
| `NullFileSystem` | `IFileSystem` implementation | Minimal file-system stand-in: `ReadAllText`, `WriteAllText`, and `Copy` throw `NotSupportedException`; `Exists` and `DirectoryExists` return `false`; directory/delete/rename mutations are no-ops; `CombinePath` performs `/` concatenation, `GetParentDirectory` returns `""`, and enumerations return `[]` |
| `TestSndSceneHost` | `ISndSceneHost` implementation | **GodotAdapter-specific (shadows `Origo.TestSupport.TestSndSceneHost` in this project)**: dictionary-backed entity host supporting `AddEntity`, name lookup, `RemoveEntity` (dictionary remove; ignores unknown names rather than throwing `InvalidOperationException`), and `RequestKillEntity` (throws `InvalidOperationException` on missing or already-pending-kill entities and casts to `InMemorySndEntity`); `CreateEntity` throws `NotSupportedException`, `RecoverFromMetaList` is a no-op, and `BuildMetaList` returns `[]` |
| `InMemorySndEntity` | `ISndEntity` implementation | **GodotAdapter-specific**: dictionary-backed `SetData` / `GetData` / `TryGetData` (`GetData<T>` returns `default!` on missing or type-mismatched keys rather than throwing `InvalidOperationException` like shared `DummySndEntity.GetData<T>`), no-op strategy and observer add/remove/mount methods, `GetNode` throws `InvalidOperationException` (`GetNodeNames` returns `[]`), and `InvokeStrategy` returns `null` (whereas shared `DummySndEntity.InvokeStrategy` throws `InvalidOperationException`) |
| `TestRuntimeHelper` | Static factory | `CreateRuntime()` constructs `OrigoRuntime` + local `TestSndSceneHost` (`NullFileSystem`); `BootstrapForegroundSession()` seeds a main-menu entry save in `MemoryFileSystem` and flushes the deferred queue |

---

[↑ Back to Origo Manual](../README.md)
