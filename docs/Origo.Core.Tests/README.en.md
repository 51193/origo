# Origo.Core.Tests

> [↑ Back to Origo Manual](../README.en.md)
> [↔ Test Documentation Meta-Instructions](META-TEST.en.md)

## Test Strategy Overview

The tests for Origo.Core follow the "**behavior-oriented, documentation-contract-oriented**" principle:

- **Do not test internal implementation details**: Each test verifies a specific behavioral contract
  described in `usage/` or module documentation, not the internal shape of code. Principle: if behavior
  can be verified through public interfaces like `ISndContext` / `ISessionManager`, `InternalsVisibleTo`
  should not be used to directly access internal types. See
  [Test Documentation Meta-Instructions — InternalsVisibleTo Whitelist Principle](META-TEST.en.md#internalsvisibleto-whitelist-principle).
- **Happy path, error path, boundary path equally covered**: Each capability document organizes test
  methods by these three path categories.
- **Use TestMemoryFileSystem**: All file I/O tests use the in-memory file system (`TestMemoryFileSystem`), no real
  disk operations. Strategy test context (`StrategyTestContext`) has built-in `MemoryFileSystem` full
  pipeline, supporting ISndFileAccess behavioral verification.
- **Strategy isolation testing**: `StrategyTestScenario` framework allows testing individual strategy
  lifecycles in a completely runtime-free environment.

## Test Support Facilities

Test support comes from `Origo.TestSupport`, the test project's own `TestSupport/` files, and production console types used directly:

| Facility | Type | Purpose |
|----------|------|---------|
| `TestMemoryFileSystem` | `IFileSystem` implementation | In-memory file system supporting full read/write/enumerate/copy/rename/delete, for I/O tests |
| `TestSndSceneHost` | `ISndSceneHost` implementation | Render-free scene host, maintains entity list, records Spawn/ClearAll calls |
| `TestLogger` | `ILogger` implementation | Collects logs into lists, supports categorized queries by level (Debug/Info/Warning/Error) |
| `TestNodeFactory` | `INodeFactory` implementation | Node factory capable of injecting failing resources |
| `DummySndEntity` | `ISndEntity` implementation | In-memory entity implementation, provides SetData/GetData/TryGetData |
| `NullSndContext` | `ISndContext` null object implementation | Null context for runtime-only unit tests; also implements the three hook views and the internal hook-context source; queries return empty objects, mutation operations (save/load/level switch, etc.) explicitly throw for fail-fast |
| `HookContextTestExtensions` | Static hook-view projection | Projects a full context onto `SndHookContexts` for tests that invoke a hook directly; delegates to the internal source resolver |
| `StrategyHookViews.cs` | Phase-specific view projections | `StrategyRuntimeHookView`, `StrategyBeforeSaveHookView`, and `StrategyBeforeQuitHookView` project `StrategyTestContext` so the harness hands each hook only its phase interface and cross-view casts fail like production; `StrategyContentReadAccess` keeps `Content` from being cast to the host `ISndTemplateAccess` |
| `ShutdownTestContext` | AsyncLocal full-context capture | Lets a hook exercise host-level `Shutdown`; `Require()` fails explicitly when a test forgot to bind the context |
| `StrategyStateTestsDefinition` | xUnit `[CollectionDefinition]` | Defines `StrategyStateTests` serial collection (`DisableParallelization`), for strategy test classes with static mutable state to run serially, preventing cross-test pollution |
| `TestFactory` | Static factory class | Quickly creates commonly used compositions: OrigoRuntime / SndWorld / ProgressRun / ConverterRegistry, etc. |
| `GameplaySimulationHarness` | Fluent Builder + Harness | One-click creation of complete frame-driven game simulation environment: OrigoRuntime + SndContext + background game session (syncProcess=true), supports DriveFrame/RunFrames/SpawnEntity/GetEntityData/SaveAndReload |
| `SharedTestStrategies.cs` | Abstract base class collection | `SharedFrameCounterStrategy`, `SharedEchoActiveStrategy`, `SharedKillProbeStrategy`, `SharedNoopLifecycleStrategy`, `SharedNoopStateMachineStrategy` — referenced by integration test files via thin sealed subclasses, eliminating duplicate strategy definitions |
| `TestObserverEvent` / `EventCollector` | Structured event recording | `TestObserverEvent` record (EventType/TargetName/DataKey/OldValue/NewValue) + `EventCollector` static AsyncLocal collector + `SharedDataChangeObserverStrategy` abstract base class — observer test assertions upgrade from substring matching to typed field exact comparison |
| `PerfReporter` | Performance reporter | Performance test output formatting: `Report`, `CompareTable`, and `ReportTable` methods print time/throughput/allocation comparisons. Supports dual-channel output (`Console.Out` + `ITestOutputHelper`), ensuring results visible in both CI and local; duplicate metric keys within one process throw `InvalidOperationException` |
| `ConsoleInputBuffer` | `IConsoleInputSource` implementation | Console input queue (Core production code, used directly in tests) |
| `ConsoleOutputChannel` | `IConsoleOutputChannel` implementation | Console output channel (Core production code, used directly in tests) |
| `PrivateFieldNamingConvention` | Architecture guardrail helper | Reflectively verifies production private fields follow `_camelCase` (dotnet format cannot verify fix-only naming rules) |

Test-support types are consumed directly by referencing test projects; the `internal` facilities (`LevelBuilder`, `StubSndSceneHost`, `StubSndEntity`, `TypedDataTestSupport`, `SndContextTestFrameDriver`) are exposed to `Origo.Core.Tests` and `Origo.GodotAdapter.Tests` via `InternalsVisibleTo`.

## Capability Document Index

Tests are grouped by **capability under test**, each document corresponding to an independent capability:

| Capability | Document | Verification Focus |
|-----------|----------|-------------------|
| Architecture Guardrails | [Architecture.md](Architecture.en.md) | Layer isolation (Core does not reference Godot), Contracts/Kernel dependency direction, interface composition (ISndContext pure composition), strategy statelessness validation, shell API classification completeness, build gate settings that enforce the dead-code analyzers |
| Test Doubles | [Abstractions.md](Abstractions.en.md) | TestMemoryFileSystem / NullLogger / TestMemoryFileSystemAdditional correctness |
| Blackboard | [Blackboard.md](Blackboard.en.md) | Set/Get/TryGet/Clear/SerializeAll/DeserializeAll full lifecycle + key validation |
| Data Observer | [DataObserver.md](DataObserver.en.md) | Subscribe/Unsubscribe/Notify/Multiple subscribers/Re-entrancy safety/Clear |
| Data Source | [DataSource.md](DataSource.en.md) | DataSourceNode creation/access/lazy expansion, JSON encoding/decoding, Map encoding/decoding, type converter registration, TypedData converters, SndMetaData converters, IDisposable |
| Logging | [Logging.md](Logging.en.md) | LogMessageBuilder structured construction (prefix/suffix/elapsed) |
| Type Serialization | [TypeStringMapping.md](TypeStringMapping.en.md) | TypeStringMapping bidirectional mapping, BCL pre-registration, conflict detection |
| Scheduling | [Scheduling.md](Scheduling.en.md) | ConcurrentActionQueue enqueue/drain/concurrency safety/recursive depth protection |
| Console | [Console.md](Console.en.md) | Command parser/router/input queue/output channel, built-in Core and adapter command handlers, type inference |
| Runtime Core | [Runtime-Core.md](Runtime-Core.en.md) | OrigoRuntime construction, console injection, deferred frame action execution |
| Shell Compatibility | [Compatibility.md](Compatibility.en.md) | Lifecycle ordering, observer recovery, fail-fast, and session transitions through the public OrigoHost entry; kernel port binding/validation is not bypassed; golden v1 save loading is in Save-Storage |
| Session Lifecycle | [Session-Lifecycle.md](Session-Lifecycle.en.md) | Session creation/destruction/switching, Dispose semantics, foreground/background protocol consistency, topology encoding/decoding |
| Persistence: Storage | [Save-Storage.md](Save-Storage.en.md) | Two-phase write, write_in_progress marker contract, level three-piece set integrity, path strategy, snapshot read/write, idempotent dedup |
| Persistence: Serialization | [Save-Serialization.md](Save-Serialization.en.md) | BlackboardSerializer, SndSceneSerializer, SaveContext orchestration |
| Persistence: Metadata | [Save-Meta.md](Save-Meta.en.md) | ISaveMetaContributor, SaveMetaMerger, meta.map encoding/decoding |
| SND Entity | [Snd-Entity.md](Snd-Entity.en.md) | SndEntity CRUD, AfterLoad hook, AutoInitializer recovery, batch lifecycle, owning session binding |
| SND Metadata | [Snd-Metadata.md](Snd-Metadata.en.md) | TypedData struct value semantics and IEquatable, SndMetaData deep copy, SG output verification, Fluent construction, TypedData integration |
| Performance Benchmarks | [Benchmarks.md](Benchmarks.en.md) | `[Category=Benchmark]` suite (run separately by `benchmark.sh`): TypedData real simulation + Entity lifecycle + Observer topology + DataSourceNode + Blackboard + Save + Concurrent queue + Strategy performance |
| SND Scene | [Snd-Scene.md](Snd-Scene.en.md) | MemorySndSceneHost and FullMemorySndSceneHost Spawn/FindByName/LoadFromMetaList/ClearAll/CreateEntity/RemoveEntity/RequestKillEntity, NullNodeFactory |
| SND Strategy | [Snd-Strategy.md](Snd-Strategy.en.md) | Strategy partial ordering, pool reference counting/recycling, entity strategy lifecycle hooks, observer strategies, active strategy Invoke, strategy pool Get/Release and Process scaling performance measurement |
| SND Context | [Snd-Context.md](Snd-Context.en.md) | SndContext save/load/continue workflow, LevelBuilder, template resolution |
| File Access | [Snd-FileAccess.md](Snd-FileAccess.en.md) | ISndFileAccess DataSourceNode read/write round-trip on SndContext, strongly-typed round-trip, overwrite semantics, error/boundary paths |
| StrategyTestContext File Access | [StrategyTestContext-FileAccess.md](StrategyTestContext-FileAccess.en.md) | ISndFileAccess in-memory file system behavior on StrategyTestContext, DataSourceNode and strongly-typed round-trips |
| Archive File Access | [Snd-ArchiveFileAccess.md](Snd-ArchiveFileAccess.en.md) | ISndArchiveFileAccess extra/ subdirectory file operations on SndContext, DeleteFile, path traversal protection, save/load round-trips |
| State Machine | [StateMachine.md](StateMachine.en.md) | StackStateMachine push/pop/recovery/FlushAfterLoad, empty stack/empty string/Dispose boundary tests, Container CreateOrGet/serialization |
| Strategy Test Framework | [StrategyTestScenario.md](StrategyTestScenario.en.md) | Three-phase pattern (configure/run/assert), EntityStrategy harness, ActiveStrategy harness |
| Frame-Driven Integration Tests | [Testing/Integration/Integration.md](Testing/Integration/Integration.en.md) | GameplaySimulationHarness full runtime simulation: SndContext → Bootstrap → DriveFrame frame loop → Entity processing/Blackboard interaction/Deferred actions |
| Paths & Value Inference | [Utility.md](Utility.en.md) | PathUtility path operations + ValueInference int→long→float→bool→string inference |
| Framework Meta-Info | [Meta.md](Meta.en.md) | OrigoMeta records: default banner non-empty, ToString includes name and version, value equality semantics |

---

[↑ Back to Origo Manual](../README.en.md)
