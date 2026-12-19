# Origo.Core.Tests

> [↑ Back to Origo Manual](../README.md)
> [↔ Test Engineering Meta-Instructions](META-TEST.md) · [↔ Modules under test: Contracts](../Origo.Core.Contracts/README.md) · [Kernel](../Origo.Core.Kernel/README.md) · [Core](../Origo.Core/README.md)

## Test Strategy Overview

The tests for `Origo.Core`, `Origo.Core.Contracts`, and `Origo.Core.Kernel` follow a **behavior-oriented, contract-oriented** approach:

- **Verify through public contracts first**: Each test verifies a behavioral contract described in `usage/` or module documentation rather than internal code shape. When behavior is reachable through `OrigoHost`, `ISndContext`, `ISessionManager`, or `ISessionRun`, do not reach into `internal` types via `InternalsVisibleTo`. Permitted exemptions are governed by the [InternalsVisibleTo Whitelist Principle](META-TEST.md#2-internalsvisibleto-whitelist).
- **Happy, error, and boundary paths**: Every capability covers normal orchestration, fail-fast exception contracts, and boundary inputs.
- **In-memory I/O (`MemoryFileSystem`)**: Core file operations cross `IDataSourceIoGateway`, `IFileMetaAccess`, and `IPathResolver` rather than `System.IO.File`, so persistence and template tests run against `MemoryFileSystem` without disk side effects.
- **Strategy isolation (`StrategyTestScenario`)**: Single-strategy lifecycle and active-strategy scenarios can run without constructing a full host (see [Strategy Testing](../usage/strategy-testing.md)).
- **Coverage and sequential runner policy**: Coverlet enforces ≥ 90% minimum line coverage per measured assembly (`scripts/bash/test.sh`). Solution test runs pass `-m:1` intentionally because parallel test processes on multi-core Windows runners can stall xUnit v3's assembly-info child process past 1 second and trigger `xunit/xunit#3576` JSON discovery corruption; do not remove `-m:1` until the coordinated xUnit v4 / Microsoft Testing Platform migration.

## Test Support Facilities

Test support comes from [Origo.TestSupport](../Origo.TestSupport/README.md), this project's `TestSupport/` directory, and production console types used directly:

| Facility | Type | Purpose |
|----------|------|---------|
| `MemoryFileSystem` | `IFileSystem` implementation | In-memory file system supporting full read/write/enumerate/copy/rename/delete, for I/O tests |
| `TestSndSceneHost` | `ISndSceneHost` implementation | Render-free scene host, maintains entity list, records Spawn/ClearAll calls |
| `TestLogger` | `ILogger` implementation | Collects logs into lists, supports categorized queries by level (Debug/Info/Warning/Error) |
| `TestNodeFactory` | `INodeFactory` implementation | Node factory capable of injecting failing resources |
| `DummySndEntity` | `ISndEntity` implementation | In-memory entity implementation, provides SetData/GetData/TryGetData |
| `NullSndContext` | `ISndContext` null object implementation | Null context for runtime-only unit tests; queries return empty objects, mutation operations (save/load/level switch, etc.) explicitly throw for fail-fast |
| `StrategyStateTestsDefinition` | xUnit `[CollectionDefinition]` | Defines `StrategyStateTests` serial collection (`DisableParallelization`), for strategy test classes with static mutable state to run serially, preventing cross-test pollution |
| `TestFactory` | Static factory class | Quickly creates commonly used compositions: `OrigoRuntime` / `SndWorld` / `ProgressRun` / `ConverterRegistry`, etc. |
| `GameplaySimulationHarness` | Fluent Builder + Harness | Creates a complete frame-driven game simulation environment (`OrigoRuntime` + `SndContext` + background game session with `syncProcess=true`), supporting `DriveFrame`/`RunFrames`/`SpawnEntity`/`GetEntityData`/`SaveAndReload` |
| `SharedTestStrategies.cs` | Abstract base class collection | `SharedFrameCounterStrategy`, `SharedEchoActiveStrategy`, `SharedKillProbeStrategy`, `SharedNoopLifecycleStrategy`, `SharedNoopStateMachineStrategy` — referenced by integration test files via thin sealed subclasses |
| `TestObserverEvent` / `EventCollector` | Structured event recording | `TestObserverEvent` record + `EventCollector` static `AsyncLocal` collector + `SharedDataChangeObserverStrategy` abstract base class for typed observer assertions |
| `PerfReporter` | Performance reporter | Dual-channel (`Console.Out` + `ITestOutputHelper`) benchmark table/metric emitter; duplicate metric keys within one process throw `InvalidOperationException` |
| `ConsoleInputBuffer` | `IConsoleInputSource` implementation | Console input queue (Kernel production code, used directly in tests) |
| `ConsoleOutputChannel` | `IConsoleOutputChannel` implementation | Console output channel (Kernel production code, used directly in tests) |
| `PrivateFieldNamingConvention` | Architecture guardrail helper | Reflectively verifies production private fields follow `_camelCase` |

Internal `Origo.TestSupport` facilities (`LevelBuilder`, `StubSndSceneHost`, `StubSndEntity`, `TypedDataTestSupport`, `SndContextTestFrameDriver`) are exposed to `Origo.Core.Tests` and `Origo.GodotAdapter.Tests` via `InternalsVisibleTo`.

## Test Suite Directory Map

| Test Directory / Area | Verification Scope | Owning Production / Usage Docs |
|-----------------------|--------------------|-------------------------------|
| `Architecture/` | Engine isolation, Contracts/Kernel dependency direction, `ISndContext` pure companion composition, strategy statelessness, `_camelCase` field naming, dead-code analyzer MSBuild flags, shell/kernel export isolation, negative controls | [Architecture Overview](../architecture/overview.md), [Shell API Baseline](../architecture/shell-api-baseline.md) |
| `Abstractions/` | `MemoryFileSystem`, `NullLogger`, and test-double contract parity | [Origo.TestSupport](../Origo.TestSupport/README.md) |
| `Blackboard/` | `Blackboard` CRUD, key validation, unregistered-null rejection, full-replacement serialization | [Contracts/Blackboard](../Origo.Core.Contracts/Blackboard/README.md) |
| `Compatibility/` | Public `OrigoHost` entry lifecycle ordering, observer recovery, fail-fast startup sealing, background session transitions, `HostKernelPort` / `AdapterHostKernelPort` binder and option projection guards | [Shell/Kernel Boundary](../architecture/shell-kernel-boundary.md), [Kernel/Ports](../Origo.Core.Kernel/Ports/README.md) |
| `DataSource/` | `DataSourceNode` tree/lazy expansion/canonical SHA-256/cycle rejection, JSON & `.map` codecs, converter registry, `TypedData` & `SndMetaData` converters, non-finite float rejection, deterministic disposal | [Contracts/DataSource](../Origo.Core.Contracts/DataSource/README.md), [Kernel/DataSource](../Origo.Core.Kernel/DataSource/README.md) |
| `Logging/`, `Meta/`, `Serialization/`, `Utility/` | `LogMessageBuilder`, `OrigoMeta`, `TypeStringMapping`, `PathUtility` (`scheme://` & root preservation, traversal rejection), `ValueInference` | [Contracts](../Origo.Core.Contracts/README.md) |
| `StateMachine/` | `StackStateMachine` push/pop/after-load replay/rollback, `StateMachineContainer` persistence | [Kernel/StateMachine](../Origo.Core.Kernel/StateMachine/README.md) |
| `Scheduling/` & `Runtime/` | `ConcurrentActionQueue` snapshot-drain & recursion cap, `OrigoRuntime` frame driving, console parser/router/256-per-frame bound/built-in handlers, `ProgressRun` / `SessionManager` / `SessionRun` lifecycle & topology | [Kernel/Scheduling](../Origo.Core.Kernel/Scheduling/README.md), [Kernel/Runtime](../Origo.Core.Kernel/Runtime/README.md), [Console Commands](../usage/console-commands.md) |
| `Save/` (including `Save/Golden/v1/`) | Two-phase write, `.write_in_progress` markers, three-file level integrity, `ISavePathPolicy`, SHA-256 idempotency, interrupted `.bak` recovery, legacy mixed-case migration errors, `extra/` archive files, `SaveMetaMerger`, `DataSourceNode` disposal, and golden v1 format compatibility | [Kernel/Save](../Origo.Core.Kernel/Save/README.md), [Persistence Flow](../usage/persistence-flow.md) |
| `Snd/` | `SndEntity` CRUD/hooks/rollback, `DataObserverManager` & `ObserverTopology` bidirectional teardown, `TypedData` & `SndMetaFluentBuilder`, `FullMemorySndSceneHost`, `SndStrategyPool` & `LifecycleStrategyOrder`, `SndContext` companions, `ISndFileAccess` / `ISndArchiveFileAccess` | [Contracts/Snd](../Origo.Core.Contracts/Snd/README.md), [Kernel/Snd](../Origo.Core.Kernel/Snd/README.md) |
| `TestSupport/` & `Testing/Integration/` | `StrategyTestScenario` / `ActiveStrategyTestScenario` self-tests (including `StrategyTestContext` file access) and `GameplaySimulationHarness` multi-frame full-pipeline simulations | [Strategy Testing](../usage/strategy-testing.md) |
| `Benchmarks/` | `[Trait("Category", "Benchmark")]` throughput and allocation suite executed separately by `scripts/bash/benchmark.sh` | [Performance Baselines](../benchmarks/README.md) |

## Design Decisions

### Why compatibility tests drive through `OrigoHost` instead of an internal harness

The shell boundary contract is verified end-to-end for shell consumers. `Compatibility/` tests drive only stable entry points (`OrigoHost`, `ISndContext`, `ISessionRun`, `ISndWorldAccess`), while golden v1 save snapshots in `Save/SaveFormatGoldenTests.cs` load real persisted directories through `OrigoHost`. If a kernel change bypasses port orchestration, lifecycle hooks, observer recovery, or state transitions fail directly instead of being masked by a test double. Standalone `PackageReference` adoption and CS0122/CS0246 kernel-isolation probes run separately in `scripts/bash/package-consumer-smoke.sh` (see [Shell Package Consumer](../usage/shell-package-consumer.md)).

### Why kernel-port tests cover missing binders and file systems

`AdapterHostKernelPort` is the kernel-shell construction entry parallel to `HostKernelPort`. Port contract tests verify both the binding sequence and explicit fail-fast rejection when the runtime binder, context binder, or file system is missing, preventing silent fallback from bypassing observer topology, context binding, or option projection.

### Why `StrategyTestContext` includes a built-in `MemoryFileSystem` pipeline

Strategy unit tests frequently exercise `ISndFileAccess` (reading configs or recipes, writing structured data). `StrategyTestContext` wires `MemoryFileSystem` → `DataSourceIoGateway` → `DataSourceConverterRegistry` automatically on construction so isolated strategy tests can verify real suffix routing and converter round-trips in memory with zero boilerplate.

---

[↑ Back to Origo Manual](../README.md)
