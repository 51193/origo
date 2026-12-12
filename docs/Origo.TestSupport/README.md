# Origo.TestSupport

> [↑ Back to Origo Manual](../README.md) · [↔ Test Engineering Meta-Instructions](../Origo.Core.Tests/META-TEST.md)

Shared test infrastructure for all Origo test projects. Provides engine-free test doubles, an in-memory file system, architecture-guardrail helpers, performance-benchmark reporting, offline level construction, and shared strategy base classes so production assemblies carry zero test-only hooks.

`Origo.Core.Tests` and `Origo.GodotAdapter.Tests` access internal helpers via `InternalsVisibleTo`; public test-support types are consumed directly by every referencing test project (`Origo.Core.Tests` imports `global using Origo.TestSupport;`).

## Subsystems and Facilities

| Directory / File | Visibility | Responsibility |
|------------------|------------|----------------|
| `Architecture/PrivateFieldNamingConvention.cs` | `public` | Reflectively verifies production private fields follow `_camelCase` naming |
| `Architecture/ShellApiClassificationInventory.cs` | `public` | Parses [shell-api-classification.md](../architecture/shell-api-classification.md) and verifies every exported assembly type is classified |
| `Metadata/TypedDataTestSupport.cs` | `internal` | Clears the process-wide `TypedData` kind registry and layered converter chains via `InternalsVisibleTo`/reflection, then replays Home registration |
| `Runtime/SndContextTestFrameDriver.cs` | `internal` | Test-side `FlushFrame` extension draining only the runtime deferred queue without processing entities or pumping the console |
| `FileSystem/MemoryFileSystem.cs` | `public` | Pure in-memory `IFileSystem` reference implementation (`Dictionary<string, string>` files + `HashSet<string>` directories; read/write/enumerate/delete/copy/rename/combine/parent) |
| `FileSystem/TestMemoryFileSystem.cs` | `public` | Decorator over `MemoryFileSystem` adding `SeedFile` and `ReadAllTextCallCount` tracking |
| `Logging/TestLogger.cs` | `public` | In-memory `ILogger` collecting messages into `Debugs`, `Infos`, `Warnings`, and `Errors` lists with `MinimumLevel` filtering |
| `Node/TestNodeHandle.cs` & `TestNodeFactory.cs` | `public` | `INodeHandle` / `INodeFactory` doubles tracking `FreeCount`, `IsVisible`, `CreatedHandles`, and configurable resource-ID creation failures |
| `Observer/TestObserverEvents.cs` | `public` | `TestObserverEvent` record (`"on_mounted"` / `"on_unmounted"` / `"on_data_changed"`) + `AsyncLocal`-backed `EventCollector` |
| `Reporting/PerfReporter.cs` | `public` | Dual-channel (`TextWriter` + xUnit `ITestOutputHelper`) benchmark table and metric emitter; duplicate `BENCH` metric keys within one process throw `InvalidOperationException` |
| `Scene/TestSndSceneHost.cs` | `public` | In-memory `ISndSceneHost` with `DummySndEntity` and `ClearAllCount`; **aligned with production host contracts** (`GetEntities()` returns a non-downcastable snapshot and `RemoveEntity` throws `InvalidOperationException` on unknown entities) |
| `Scene/StubSndSceneHost.cs` | `internal` | Zero-dependency stub host with `StubSndEntity` (data KV only; node access throws, strategy/observer calls no-op) for offline data-flow tests and `LevelBuilder` |
| `Snd/LevelBuilder.cs` | `internal` | Offline fluent `LevelPayload` builder (`AddEntity` / `AddEntityFromTemplate` / `AddEntities` / `SetSessionData` → `Build()` or `Commit()` to `current/`) |
| `Strategies/SharedTestStrategies.cs` & `TestStrategyIndices.cs` | `public` | Reusable abstract test strategy bases (`SharedFrameCounterStrategy`, `SharedEchoActiveStrategy`, `SharedKillProbeStrategy`, `SharedNoopLifecycleStrategy`, `SharedNoopStateMachineStrategy`) and deduplicated `test.*` index constants |

## Design Decisions

### Why naming rules use reflective tests instead of `dotnet format`

The private-field naming rule in `.editorconfig` is fix-only in `dotnet format --verify-no-changes`, so it cannot act as a failing gate. Architecture tests scan production-assembly private fields reflectively and enforce `_camelCase` in the normal test gate.

### Why `TypedData` reset and frame-flush helpers live in `Origo.TestSupport`

Per `AGENTS.md` §1.2, production code must not expose test-convenience methods:
- `TypedData`'s global kind registry is process-wide static state; `TypedDataTestSupport` reaches the internal registry via `InternalsVisibleTo` so production `TypedData` carries no `ResetForTesting` API.
- The production frame boundary is `IOrigoFrameDriver.DriveFrame`; `SndContextTestFrameDriver.FlushFrame` calls internal `OrigoRuntime.FlushEndOfFrameDeferred` so workflow tests can verify `enqueue -> flush -> effect` while production `ISndDeferredActions` remains sealed.

### Why `MemoryFileSystem` is a stateful in-memory implementation in `TestSupport`

`IFileSystem` methods form stateful collaborations (`Write -> Read -> Exists -> Rename -> Delete -> Enumerate`) that per-method mocking stubs cannot faithfully model. Because `MemoryFileSystem` has no production callers, it lives in `Origo.TestSupport` rather than `Origo.Core`, while `LevelBuilder` likewise stays out of production assemblies so game runtime levels always go through templates and `entry.json`.

### Why `Node` doubles are separate from `ISndSceneHost` doubles

Node lifecycle (`Create -> Query -> Free`) and scene-host entity container management are orthogonal; separate doubles let node-recovery rollback tests inject failing `TestNodeFactory` resource IDs without scene-host coupling.

### Why `PerfReporter` depends on xUnit `ITestOutputHelper` and test strategies use abstract base classes

Benchmark output must appear in both CI logs and xUnit test runners (`PerfReporter.ForTest(output)`). Shared test strategies use abstract base classes rather than interfaces so derived test spies inherit `LifecycleStrategyBase` / `ActiveStrategyBase` / `StateMachineStrategyBase` registration compatibility and override only the hooks under test.

---

[↑ Back to Origo Manual](../README.md)
