# Stable Shell/Kernel Boundary

> [↑ Back to architecture](README.md)

This document defines Origo's stable shell, kernel, and consumer compatibility
boundary for 0.1.0 and records the implementation, verification, and release
plan. It corresponds to
[issue #34](https://github.com/51193/origo/issues/34).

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
independently evolving orchestration logic. 0.1.0 therefore keeps a single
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
  `StrategyIndexAttribute`, `ObserveDataAttribute`, `IStrategyContext`,
  `IBeforeSaveContext`, `IBeforeQuitContext`,
  `IStrategyContentReadAccess`, `IStrategyArchiveReadAccess`,
  `IStrategyArchiveWriteAccess`, and strategy extensions;
- data and metadata: `TypedData`, `SndMetaData`, node/strategy/data metadata,
  `SndMetaFluentBuilder`, `DataSourceNode`, and data-source contracts;
- persistence and files: `ISndSaveOperations`, `ISndLifecycleOperations`,
  `ISaveMetaContributor`, `ISndFileAccess`, `ISndArchiveFileAccess`,
  `ISndTemplateAccess`;
- blackboard, state machine, console, and logging abstractions;
- Godot entries: `OrigoAutoHost`, `OrigoDefaultEntry`, `SndEntityNodeExtensions`,
  `CommandHandlerBase`, `GodotFileSystem`, `GodotLogger`,
  `GodotJsonConverterRegistry`, `GodotPackedSceneNodeFactory`;
- ConsoleBridge: `ConsoleBridgeServer`, `ConsoleBridgeOptions`.

Concrete value types and interface members follow the public surface of
`Origo.Core.Contracts` and the shell assemblies. Every public type and member is
classified as a shell contract, tooling extension, kernel implementation, or
test-only before the contract is frozen. The current exports are listed in
[shell-api-classification](shell-api-baseline.md); kernel
implementation and test-only types do not enter the shell compilation surface.

### TypedData registration scope

`TypedData` in 0.1.0 supports first-party Origo type registration only. Its
public surface provides typed reads and writes plus JSON round-tripping; internal
storage, Kind registration, and layered bridges remain inside the implementation
boundary. The third-party adapter registration contract is provided by separate
follow-up design and is not opened in the 0.1.0 shell.

### Persistence and storage scope

The shell exposes save operations and display metadata only: `ISndSaveOperations`,
`ISndLifecycleOperations`, `ISaveMetaContributor`, `SaveMetaBuildContext`, and
`SaveMetaDataEntry`. `ISaveStorageService`, `ISavePathPolicy`, save payloads,
`PersistentBlackboard`, and `SndContextParameters` are kernel implementation
types; consumers do not depend on concrete storage layout or payload structure.
Custom storage and path policies are designed separately in a later version.

## Compatibility promise

0.1.0 is the first formal shell release. Within 0.1.x:

- **Source compatibility**: consumer code continues to compile against stable
  shell APIs after recompilation.
- **Behavior compatibility**: lifecycle ordering, observer binding recovery,
  save/load semantics, persistence completion signals, and fail-fast errors
  remain unchanged.
- **Persistence compatibility**: save format is identified by
  `origo.format_version`; format-version-1 reads, reads without the version
  key, and corrupted-data failure semantics are explicitly tested.
- **Generated-code compatibility**: `TryGetXxx`, nullable annotations, Kind
  allocation, and ORIGOSG diagnostics are recorded by the baseline gate; a
  reviewed annotation correction is handled through the approved-break process
  below instead of drifting silently.
- **SDK pairing**: 0.1.x supports .NET 10 and Godot.NET.Sdk 4.7.2; a wider range
  is opened after later verification.

0.1.x does not promise binary compatibility: consumers recompile after updating
shell packages. Backward-compatible additions to the consumer API are allowed
within 0.1.x, but must pass API baseline review and preserve source/behavior
compatibility.

Before 1.0 no external consumer base is promised, so the maintainer may approve a
breaking shell change when it materially improves the contract. An approved
break is handled end to end in one reviewed change: regenerate the shell API
baseline, list the removed/changed previous line with a reason and a `migration`
object in `tools/ApiInventoryTool/shell-api-approved-breaks.json` (a `replacement`
or a `none` family waiver id, plus the release that carries the break); a `none`
record must link to a family waiver in `tools/ApiInventoryTool/shell-api-waivers.json`
with the owner, approver, date, merge tip, release, no-consumer evidence, exact
lines, and revisit point; and record the change in the Changelog as `BREAKING:`
with a migration note. The approved-break file
is a review record, not a blanket compatibility waiver: an undeclared, malformed,
duplicate, dormant, or wrong-assembly entry fails the gate; an obsolete entry
whose line a newer release has already absorbed is reported for cleanup instead
of failing so the first post-release push stays green; missing-assembly failures
can never be approved. Once a consumer base is promised (1.0+), breaking changes follow
the normal major/minor policy instead.

The kernel implementation assembly makes no consumer compatibility promise, but kernel-shell port
contracts are governed by this document. Shell and kernel use exact version
pairing within 0.1.x so
restore cannot silently combine untested versions.

Godot-generated nested signal types are generated public surface and are
included automatically in the API baseline; they are produced by the Godot
source generator and are not maintained item by item in human documentation.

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

## Meta-instruction exception

The stable boundary needs one bounded exception: `Origo.Core`,
`Origo.Core.Contracts`, `Origo.GodotAdapter`, and `Origo.ConsoleBridge` promise
shell contract and behavior compatibility within 0.1.x; the implementation
kernel implementation assembly inside `Origo.Core` keeps the early-development rule of no compatibility
burden. The exception covers shell contracts, port
contracts, and compatibility tests only. It does not relax single access paths,
fail-fast behavior, or architectural isolation.

Source and documentation describe current state and do not use
version-evolution markers.

## Verification and gates

| Verification | Pass condition |
|--------------|----------------|
| Compilation boundary | A fresh shell-only consumer compiles; referencing kernel types fails |
| Behavior contracts | Lifecycle ordering, observer recovery, save/load, and fail-fast semantics remain unchanged |
| Compatibility tests | Shell entry lifecycle/observer/fail-fast/session-state contracts and golden v1 save-format tests pass in the normal and release test runs |
| Package integrity | No kernel compile-asset leakage; shell runtime and analyzer assets are complete; `scripts/bash/validate-release-packages.sh` asserts the four-package set and the analyzer asset on the smoke's local feed, and the smoke's restore, negative compile probe, and Godot headless startup pass |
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
| Shell and kernel versions drift | Use exact pairing in 0.1.x and run the compatibility matrix in CI |
| Godot entry discovery regresses | Run headless and editor entry tests on every Adapter change |

## Follow-up scope

Third-party TypedData adapter registration, analyzer-based API gates, binary
compatibility, custom storage and path extensions, and Adapter kernel
re-evaluation are separate work after 0.1.0. Their detailed context, acceptance
criteria, and implementation notes enter tracked design documents when that
work starts.

---
[↑ Back to architecture](README.md)
