# Stable Shell/Kernel Boundary

> [↑ Back to architecture](README.md)

This document defines Origo's shell, kernel, and consumer isolation boundary.
It originated in [issue #34](https://github.com/51193/origo/issues/34).

## Purpose and scope

Consumer contracts and implementation details no longer share one public
package surface. The stable boundary must:

- let game developers and agents compile and run by referencing shell packages
  only;
- let kernel implementations evolve independently while the kernel assembly
  stays internal (no exported types) inside the package;
- provide verifiable compatibility for lifecycle ordering, observer recovery,
  persistence semantics, and fail-fast behavior;
- preserve single access paths, interface segregation, adapter isolation, and
  stateless strategy rules;
- give the runnable consumer demo, machine API inventory, and consumer
  documentation a stable target surface.

The boundary does not freeze every currently exported type, expose kernel
implementation types, or allow compatibility layers to bypass orchestration,
validation, hooks, or resource lifecycle. ConsoleBridge JSON Lines,
third-party TypedData registration, and new gameplay capabilities are separate
follow-up work.

## Package and dependency topology

The stable boundary consists of:

| Package | Role | Contents |
|---------|------|----------|
| `Origo.Core.Contracts` | Stable contracts | Public interfaces, pure data types, metadata, strategy base classes, data-source contracts, logging abstractions, and shared pure helpers required by both shell and kernel |
| `Origo.Core` | Consumer shell and kernel implementation | `OrigoHost` facade and package entry point, plus the `Origo.Core.Kernel` implementation assembly inside the package; its compilation surface is Contracts plus shell types, and the kernel assembly exports no types |
| `Origo.GodotAdapter` | Godot shell | Godot `Node`-derived entries, adapter capability providers, and consumer extension points |
| `Origo.ConsoleBridge` | Console bridge shell | TCP console bridge server and options |
| `Origo.Testing` | Testing infrastructure shell | Shell-only `OrigoTestHost`, `OrigoTestHostBuilder`, `InMemoryFileSystem`, `TestLogger`, and console test channels |

Dependencies point in one direction:

```text
Origo.Core.Contracts
        ▲
        │
Origo.Core package
  ├── Origo.Core shell
  └── Origo.Core.Kernel assembly (internal implementation)
        ▲
        │ private compile
Origo.GodotAdapter shell ──► GodotSharp

Origo.ConsoleBridge shell ──► Origo.Core.Contracts

Origo.Testing shell ──► Origo.Core package
```

The kernel implementation assembly is packaged inside `Origo.Core` and exports
no types, so a consumer that references the package cannot compile against it.
`Origo.GodotAdapter` may use the kernel's private compilation surface and call
its internal ports, but its public signatures use only Contracts and shell
types. `Origo.ConsoleBridge` references `Origo.Core.Contracts` directly and
pulls no Core shell or kernel runtime assets.

### Adapter remains a single shell package

Adapter is a relatively fixed capability provider: Godot file system, logging,
serialization, node factory, and `Node`-derived entries. Its implementation
combines stable shell types with Core kernel ports and does not carry
independently evolving orchestration logic. Origo therefore keeps a single
`Origo.GodotAdapter` shell package and does not create
`Origo.GodotAdapter.Kernel`.

Adapter internals still stay out of the consumer compilation surface: non-shell
Godot bridge types, command handlers, and helpers remain internal. The public
types of `Origo.GodotAdapter` are real Godot types, so the Godot editor,
`.tscn` files, script class discovery, and serialization see them directly
without assembly forwarding.

If Adapter later gains an independent compatibility cycle, a replaceable
kernel, or orchestration shared by multiple adapters, introducing an Adapter
kernel is evaluated through this document's package-topology section.

## Stable consumer surface

`Origo.Core.Contracts` and the shell packages jointly provide these stable
capability groups:

- host and runtime: `IOrigoRuntime`, `ISndWorldAccess`, `IOrigoFrameDriver`,
  `OrigoMeta`, `OrigoHost`, `OrigoHostOptions`;
- context and sessions: `ISndContext`, `ISessionManager`, `ISessionRun`,
  `ISndSceneReadAccess`;
- SND entities and strategies: `ISndEntity` and narrow interfaces, lifecycle,
  active, observer, and state-machine strategy base classes,
  `StrategyIndexAttribute`, `ObserveDataAttribute`, `IStrategyHookContext`,
  `IStrategyContext`, `IBeforeSaveContext`, `IBeforeQuitContext`,
  `IStrategyContentReadAccess`, `ISndArchiveReadAccess`,
  `ISndArchiveFileAccess`, `ActiveStrategyResult`, `ActiveStrategyResults`,
  `ActiveStrategyResultJsonConverter`, and strategy extensions;
- data and metadata: `TypedData`, `SndMetaData`, node/strategy/data metadata,
  `SndMetaFluentBuilder`, `DataSourceNode`, and data-source contracts;
- persistence and files: `ISndSaveOperations`, `ISndLifecycleOperations`,
  `ISaveMetaContributor`, `ISndFileAccess`, `ISndArchiveReadAccess`,
  `ISndArchiveFileAccess`, `ISndTemplateAccess`;
- blackboard, state machine, console, and logging abstractions;
- Godot entries: `OrigoAutoHost`, `OrigoDefaultEntry`, `SndEntityNodeExtensions`,
  `CommandHandlerBase`, `GodotFileSystem`, `GodotLogger`,
  `GodotJsonConverterRegistry`, `GodotPackedSceneNodeFactory`;
- ConsoleBridge: `ConsoleBridgeServer`, `ConsoleBridgeOptions`;
- Testing: `OrigoTestHost`, `OrigoTestHostBuilder`, `InMemoryFileSystem`,
  `TestLogger`, `TestConsoleInput`, `TestConsoleOutput`.

Concrete value types and interface members follow the public surface of
`Origo.Core.Contracts` and the shell assemblies. The tracked public surface is
governed by the Roslyn metadata inventory in
`tools/ApiInventoryTool/shell-api-baseline.json` (documented in
[shell-api-baseline](shell-api-baseline.md) and rendered to
[contract-api.md](../generated/contract-api.md)); kernel implementation and
test-only types do not enter the shell compilation surface.

### TypedData registration scope

`TypedData` currently supports first-party Origo type registration only. Its
public surface provides typed reads and writes plus JSON round-tripping; internal
storage, Kind registration, and layered bridges remain inside the implementation
boundary. Third-party adapter registration is separate follow-up design work.

### Persistence and storage scope

The shell exposes save operations and display metadata only: `ISndSaveOperations`,
`ISndLifecycleOperations`, `ISaveMetaContributor`, `SaveMetaBuildContext`, and
`SaveMetaDataEntry`. `ISaveStorageService`, `ISavePathPolicy`, save payloads,
`PersistentBlackboard`, and `SndContextParameters` are kernel implementation
types; consumers do not depend on concrete storage layout or payload structure.
Custom storage and path policies are designed separately in a later version.

## Pre-1.0 Compatibility Policy

While Origo is pre-1.0, no external consumer base is promised and no
backward-compatibility shims or deprecation layers are maintained:

- **Clean breaking changes**: when a shell contract must change, update code
  and tests cleanly, regenerate `tools/ApiInventoryTool/shell-api-baseline.json`
  (`bash scripts/bash/api-inventory.sh generate`) and
  `docs/generated/contract-api.md` (`bash scripts/bash/docs.sh generate`), and
  record the change under `CHANGELOG.md` `[Unreleased]` prefixed with
  `BREAKING:` plus the migration path. Once a consumer base is promised (1.0+),
  breaking changes follow standard SemVer policy.
- **Behavior & persistence invariants**: lifecycle ordering, observer binding
  recovery, save/load integrity (`origo.format_version`, golden v1 snapshots,
  and corruption failure semantics), persistence completion signals, and
  fail-fast errors are pinned by contract and golden tests.
- **Generated-code baseline**: `TryGetXxx`, nullable annotations, Kind
  allocation, and `ORIGOSG` diagnostics are recorded by the baseline gate;
  Godot-generated nested signal types enter the baseline automatically.
- **Exact package pairing**: shell packages pin exact matching `Origo.*`
  versions so restore cannot silently combine mismatched packages, and the
  kernel implementation assembly inside `Origo.Core` exports no public types.
- **SDK pairing**: Origo targets .NET 10 (pinned by `global.json`) and
  `Godot.NET.Sdk` 4.8.0.

## Kernel-shell port rules

Kernel may own internal ports called only by shell, subject to:

- ports live in the `Origo.Core.Kernel.Ports` namespace and remain internal; the
  initial host-construction port is `HostKernelPort`;
- ports are exposed only to the `Origo.Core` and `Origo.GodotAdapter` shells
  through `InternalsVisibleTo`;
- ports call existing orchestration entry points and do not bypass validation,
  hooks, resource lifecycle, or state transitions;
- every port has a contract test, a reason to exist, and a removal condition;
- port types never appear in shell public signatures;
- shell does not duplicate kernel internals to simulate behavior.

The compile-boundary guarantee covers ordinary consumers that reference the
shell packages. `InternalsVisibleTo` uses simple assembly names without a
public key, so an assembly deliberately named as a friend (for example
`Origo.Core`) can access internals; friend-name spoofing is outside the
accidental-leak threat model, and the negative probes use ordinary consumer
names.

Adapter initialization, scene-host binding, observer topology, and lifecycle
calls use these ports. `Origo.GodotAdapter` does not create a second
orchestration path.

## Verification and gates

| Verification | Pass condition |
|--------------|----------------|
| Compilation boundary | A fresh shell-only consumer compiles; referencing kernel types fails |
| Behavior contracts | Lifecycle ordering, observer recovery, save/load, and fail-fast semantics remain unchanged |
| Compatibility tests | Shell entry lifecycle/observer/fail-fast/session-state contracts and golden v1 save-format tests pass in the normal and release test runs |
| Package integrity | No kernel compile-asset leakage; shell runtime and analyzer assets are complete; `scripts/bash/validate-release-packages.sh` asserts the five-package set and the analyzer asset on the smoke's local feed, and the smoke's restore, negative compile probe, and Godot headless startup pass |
| Compatibility matrix | Stable shell contracts pass contract tests on current kernels |
| Godot | Headless and editor verification covers Node entry discovery, startup, save recovery, and exit cleanup |
| API baseline | Unapproved shell API changes fail CI |
| Save format | `origo.format_version`, version-key-present/version-key-missing reads, and corruption failures pass golden tests |

## Risks and mitigations

| Risk | Mitigation |
|------|------------|
| Compatibility layer bypasses orchestration and becomes a backdoor | Ports call only existing orchestration entry points and are reviewed as single access paths |
| Contracts grows and freezes implementation | Freeze only consumer paths; keep implementation detail in kernel |
| Adapter public surface expands | Maintain the internal boundary and API baseline with the single shell package |
| Source Generator host identity drifts | Fix the host assembly in the build and maintain diagnostic/generated snapshots |
| Shell and kernel versions drift | Use exact package pairing and run the consumer smoke in CI |
| Godot entry discovery regresses | Run headless and editor entry tests on every Adapter change |

## Follow-up scope

Third-party TypedData adapter registration, analyzer-based API gates, binary
compatibility, custom storage and path extensions, and Adapter kernel
re-evaluation are separate follow-up work. Their detailed context, acceptance
criteria, and implementation notes enter tracked design documents when that
work starts.

---
[↑ Back to architecture](README.md)
