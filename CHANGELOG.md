# Changelog

All notable **user-observable** changes to Origo are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/).

Repository-only tooling, CI, workflow, and documentation refactors stay in git
history. Sample gameplay/balance notes live under `samples/<Demo>/Docs/`.

## [Unreleased]

### Added

- **0.2.0 Shell Contracts & Runtime Capabilities**:
  - `IStrategyHookContext` common capability base shared by `IStrategyContext`,
    `IBeforeSaveContext`, and `IBeforeQuitContext`, exposing blackboards,
    structured logging, and read-only archive/content access.
  - `ISndArchiveReadAccess`, `ISndFileReadAccess`, and `ISndTemplateReadAccess`
    read-only base contracts composed by `ISndArchiveFileAccess`,
    `IStrategyContentReadAccess`, `ISndFileAccess`, and `ISndTemplateAccess`,
    with `HasTemplate` and `TryCloneTemplate` overloads.
  - `IReadOnlyBlackboard` read-only blackboard contract implemented by
    `IBlackboard` and `ReadOnlyBlackboard` (used in `SaveMetaBuildContext`).
  - `ISndEntity` in-memory transient scratchpad (`SetTransient<T>`,
    `TryGetTransient<T>`, `RemoveTransient`), excluded from persistence and
    cleared on entity teardown.
  - `ISessionRun` non-serialized runtime service store (`SetRuntimeService`,
    `TryGetRuntimeService`, `RemoveRuntimeService`), scene queries
    (`FindByData<T>`, `FindByStrategy` on both `ISessionRun` and
    `ISndSceneReadAccess`), and `ISndObserverStrategyAccess.HasObserverStrategy`.
  - Scene-level cross-entity lifecycle ordering via `StrategyIndexAttribute.Phase`
    (ascending phase passes across all entities during per-frame `Process(delta)`,
    with intra-phase `Before`/`After`).
  - Persistence and session lifecycle events: `ISndSaveOperations.SaveCompleted`,
    `ISndSaveOperations.LoadCompleted` (firing after pending persistence counts
    decrement, passing `""` for main-menu entry loads, with isolated subscriber
    error handling), and `ISessionManager.ForegroundSessionChanged` (firing on
    the unified runtime-lifetime facade after full mount/spawn/swap/switch
    completion and `null` on teardown even when quit hooks throw, without
    duplicate `null` on failed loads).
  - Structured active strategy results (`ActiveStrategyResult.Ok` / `Fail` with
    invariant validation, public `ActiveStrategyResultJsonConverter`, and
    `ActiveStrategyResults.IsOk` / `TryGetError`) and direct `TInput`
    invocation support on `ActiveStrategyJsonBase<TInput>`.
  - `ConsoleCommandHandlerBase.AllowNamedArgs` opt-in property (default `false`)
    so positional commands can accept `key=value` payloads cleanly while opt-in
    commands (such as `spawn`) enforce strict named-argument validation.
  - NuGet shell packages (`Origo.Core.Contracts`, `Origo.Core`,
    `Origo.ConsoleBridge`, `Origo.GodotAdapter`) now ship XML documentation
    files and expose transitive shell dependencies (`PrivateAssets="none"`).
- **Samples**:
  - Added playable **Match-3 Demo** (`samples/Match3Demo/`, 3D tabletop
    roguelike showcase built on Origo Shell + GodotAdapter) integrated into
    solution builds, tests, headless Godot smoke, and release archives.
  - Expanded **Evolution Demo** (`samples/EvolutionDemo/`) with Genome v4
    ecosystem simulation, HUD/console overlay, analysis tooling, and migration
    to 0.2.0 session runtime services, transient cache, and `FindByData` queries.

### Changed

- **BREAKING: Flattened `ISndContext.Runtime` and `ISndContext.State` facets**:
  - `ISndContextRuntime` now inherits `ISndDeferredActions` and exposes
    `TrySubmitConsoleCommand`, `SubscribeConsoleOutput`, and
    `UnsubscribeConsoleOutput` directly; `ISndContextRuntime.Deferred`,
    `ISndContextRuntime.ConsoleAccess`, and `ISndConsoleAccess` are removed.
    Migrate `ctx.Runtime.Deferred.*` / `ctx.Runtime.ConsoleAccess.*` to
    `ctx.Runtime.*`.
  - `ISndContextState` now inherits `ISndBlackboardAccess` and exposes
    `ProgressStateMachines` directly; `ISndContextState.Blackboard`,
    `ISndContextState.StateMachines`, and `ISndStateMachineAccess` are removed.
    Migrate `ctx.State.Blackboard.*` to `ctx.State.*` and
    `ctx.State.StateMachines.GetProgressStateMachines()` to
    `ctx.State.ProgressStateMachines`.
- **BREAKING: Unified session, world, observer, and read-only contracts**:
  - `ISndArchiveFileAccess` now inherits `ISndArchiveReadAccess` instead of
    re-declaring read members; `IStrategyContentReadAccess` similarly inherits
    `ISndFileReadAccess` and `ISndTemplateReadAccess`.
  - Removed redundant `ISndWorldAccess.CloneMetaData` and `ResolveTemplate`
    (use `meta.DeepClone()` and `ISndContext.Content.Template`).
  - Removed string-target overloads from `ISndObserverStrategyAccess`
    (`MountObserverStrategy(ISndEntity, string)` and
    `UnmountObserverStrategy(ISndEntity, string)` are the sole overloads,
    paired with `HasObserverStrategy(ISndEntity, string)`).
  - `ISessionRun` now inherits `ISndSceneReadAccess` and replaces
    `GetSessionStateMachines()` with the `SessionStateMachines` property.
  - Moved framework-only `IStateMachine.TryPopOnQuit` and `FlushAfterLoad` to
    `internal` and added `[NotNullWhen(true)]` to `DataSourceNode.TryGetValue`,
    `IStateMachine.TryPopRuntime`, and `IStateMachineContainer.TryGet`.
  - `ReadOnlyBlackboard` now implements only `IReadOnlyBlackboard` (not
    `IBlackboard`), and `SaveMetaBuildContext` exposes `Progress` / `Session` as
    `IReadOnlyBlackboard`, preventing runtime downcast mutation.
- **BREAKING: `IBeforeQuitContext` no longer inherits `ISndDeferredActions`**:
  - Teardown hooks cannot schedule deferred business work; migrate shared
    cross-phase helpers to accept `IStrategyHookContext`.
- **BREAKING: `ISndDataAccess.TryGetData<T>` unified on tuple form**:
  - Removed redundant `bool TryGetData<T>(string name, out T? value)` overload
    to match `IBlackboard.TryGet<T>`. Migrate to
    `var (found, value) = entity.TryGetData<T>(key)`.
- **Performance**: `FullMemorySndSceneHost` and `SndEntityCollection<T>` use O(1)
  name indices, `DataSourceNode.Add` uses O(1) duplicate-key checks,
  `GodotSndManager` caches loaded `PackedScene` resources across spawns,
  `DataObserverManager` adds a single-subscriber fast path, and generated
  `TypedDataFactory<T>` uses direct `_ref` extraction and per-type volatile
  adapter kind caches.

### Removed

- **BREAKING**: Removed dead `ISndEntityStrategyQuery` interface and unused
  vendored internal `FastNoiseLite` source.

### Fixed

- **Core SND & Runtime/Save**:
  - Isolated per-observer incoming teardown in `SessionRun.KillPending`,
    blocked `DestroySession` during active session operations, mounted
    template/meta `observer_indices` during `SndEntityFactory.Spawn`/`SpawnMany`
    with full rollback, blocked `OrigoRuntime.DriveFrame` reentrancy, marked
    removed strategies and cleared `_processBuffer` during `ReleaseStrategiesOnly`
    / `Process`, forced hookless release with warning logging on non-converging
    `ReleaseAllEntitiesAndClear` teardown passes, cleared session state
    machines after entity/scene teardown and detached scene-host/event
    references on `SessionRun.Dispose` and load-failure reset, unified
    `SessionRun.SessionManager` with the runtime-lifetime facade, guarded
    `SessionManager` after disposal, blocked mounting observers (including
    zero-key observers) on non-subscribable, torn-down, or pending-kill
    entities (checking `IsTornDown` before `IsPendingKill`), and isolated
    observer-topology unsubscribe keys.
  - Made `SndContext` workflow/shutdown state (`IsPersistenceIdle`, terminal
    and cleanup-pending flags) thread-safe, blocked reentrant `Shutdown()`
    during `SaveCompleted` / `LoadCompleted` callbacks, rejected persistence
    requests immediately while shutdown cleanup is pending, phase-guarded
    `ISndContext.State.ProgressStateMachines`, routed
    `StateMachineContext.EnqueueBusinessDeferred` through the shutdown-guarded
    runtime facet, prevented failed bootstrap + manual entry load from marking
    `IsBootstrapCompleted`, and eliminated context downcasts via
    `ISndHookPhaseGuard`.
  - Hardened save/load orchestration and storage: pre-validated save payloads
    (including entity `NodeMetaData`/`StrategyMetaData`/`DataMetaData` presence,
    scene aliases, registered strategy/observer/state-machine indices, observer
    target names, background session topology tokens, blank keys, and null
    registered references) and main-menu entry configs before tearing down the
    active run, ran `SaveMetaMerger` contributors after `BeforeSave` hooks,
    journaled `ExtraDirectoryTransaction` rollback intent with
    `.extra_save_tx_rollback` before `BeforeSave` mutates `current/extra/`
    (recovering before archive access or subsequent saves and cleaning up on
    `current/` deletion and extra-file snapshot restore), kept `.write_in_progress`
    strictly scoped to actual `current/` mutations (after pre-write payload,
    level-id, and case-variant validation) with best-effort post-commit `.bak`
    cleanup during snapshot swaps, enforced exact `..` path-segment traversal
    validation, pre-skip payload validation, dual `current/` + snapshot
    `.payload.sha` idempotency check with invalidation on partial checkpoints, case-isolated `.bak`/`.tmp`
    recovery and deletion, dirty `current/` cleanup and stale `extra/` pruning
    on snapshot restore, post-commit-aware `PersistentBlackboard` rollback on
    `Persist()` failure, duplicate/blank name checks in
    `FullMemorySndSceneHost`, and deterministic ordinal sorting of background
    sessions.
  - Hardened codecs and converters: stripped UTF-8 BOM and emitted
    deterministic LF endings in JSON/Map/Raw codecs, rejected duplicate JSON
    object keys fail-fast in `JsonDataSourceCodec`, reported 1-based line
    numbers in `KeyValueFileParser`, rejected explicit `null` for collection/map
    fields in metadata/node/strategy converters, preserved whitespace in
    `DataSourceIoOptions` suffixes, and skipped OS metadata / unmigrated legacy
    level directories during snapshot copies.
  - Hardened console parsing and built-in handlers: supported quoted arguments
    and quoted named values (`key="a b"`), rejected empty/whitespace quoted
    command tokens and blank blackboard/entity/strategy keys cleanly, preserved
    unquoted positional payloads containing `=` / `="` (such as JSON),
    rejected malformed trailing characters after closing quotes, and rejected
    unknown named keys in `SpawnTemplateCommandHandler`.
  - Guarded observer mount rollback reentrancy, enforced deep `readonly`
    strategy pool immutability (rejecting `Immutable*.Builder` while permitting
    `init`-only properties and deeply immutable value types), fixed
    state-machine reentrancy (`PopAllRuntime` cap, reentrant pop, atomic
    restore, post-load dispose), validated old payload before teardown and
    resynchronized foreground topology on `SwapForeground` background-remount
    failure, rejected `origo.*` keys in `SaveMetaMerger`, and kept
    `.write_in_progress` continuous across `WritePayloadSha`.
- **Contracts & SourceGeneration**:
  - Fixed `PathUtility.GetParentDirectory` for direct children of `/` and `C:\`
    and unified scheme parsing; made `TypedData.RegisterKind` thread-safe via
    CAS + `Volatile.Read` and canonicalized NaN / `-0.0` equality and hashing;
    hardened `Blackboard.DeserializeAll`, `TypedDataConverter.CreateNullData`,
    `DataSourceNode` (strict-shape accessors, null/disposed guards,
    `NumberStyles.Float`, nested lazy expansion), `DataSourceConverterRegistry`,
    `LogMessageBuilder` invariant-culture formatting, `ReadOnlySceneAccess`
    symmetric value equality / double-wrap avoidance, `SndMetaData.DeepClone`
    cycle-safe recursive array/dictionary and boxed `TypedData` cloning, and
    `SndMeta*` ordinal comparers / duplicate-index validation.
  - Fixed `TypedDataGenerator` incremental caching (value-equatable locations
    without `SyntaxTree` retention), eliminated double extraction, threaded
    `CancellationToken`, emitted `global::`-qualified type names, recursively
    skipped `TypeKind.Error`, rejected C# keyword and reserved Home BCL kind
    names, and made generated adapter type checks null-safe for reference types.
- **ConsoleBridge & GodotAdapter**:
  - Eliminated `ConsoleBridgeServer` disconnect/write disposal races and
    `Start()`/`Dispose()` races, disabled `ReuseAddress` on Windows, bounded
    wake-connect timeout, used UTF-8 without BOM, replayed backlog outside
    `_writerLock` without blocking publishers (re-queuing unsent lines in FIFO
    order on abort/disconnect and checking cancellation per line), reset
    `ActualPort` on rollback/dispose, moved detach logging outside
    `_writerLock`, and disconnected slow clients on replay budget abort.
  - Fixed `GodotSndEntity` dual-identity bug by registering the adapter facade
    in `SndWorld.CreateEntity`, handled `NotificationWMCloseRequest` in
    `OrigoDefaultEntry` (respecting `AutoAcceptQuit`), guarded `OrigoAutoHost`
    double-ready, validated `GodotNodeHandle` non-null construction and
    `IsInstanceValid` on access, guarded freed manager/host node creation and
    cleanup, cleared `GodotSndManager` `PackedScene` cache on
    `RemoveAllEntities` and avoided sealing `StrategyPool` on empty
    `ProcessAll`, added symlink safety, single-segment relative deletion, and
    fail-fast container deletion in `GodotDirectoryOperations`, switched
    `GodotFileOperations.Copy` to streaming 64 KB byte copies with same-path
    and explicit error/flush checks, and filtered non-finite coordinates in
    `ProjectionHelper`.

## [0.1.0] - 2026-10-19

### Added

- **Stable custom console command registration** — `IOrigoRuntime.RegisterConsoleCommandHandler` exposes the documented tooling extension path for `IConsoleCommandHandler` implementations. Core and adapter hosts register through the same shell contract, registration fails fast when either console channel is missing, and adapter built-in handlers now use the same path.

- **Shell-only package consumer smoke** — `scripts/package-consumer-smoke.sh` packs the shell/kernel packages into a fresh local feed, restores the tracked `Origo.Core` + `Origo.GodotAdapter` consumer fixture without project references, builds with warnings as errors, rejects kernel compile-asset leakage with a CS0246 negative probe, verifies the Contracts analyzer asset and kernel runtime assembly, and starts `OrigoDefaultEntry` headlessly. The smoke runs in the normal CI Godot job and local `scripts/ci.sh`; version pins and the launch flow are documented in `docs/usage/shell-package-consumer.en.md`.
- **Shell API baseline gate** — `scripts/api-inventory.sh` builds the shell projects in Release, runs the tracked Roslyn inventory in `tools/ApiInventoryTool`, and verifies `shell-api-baseline.json`; unapproved shell API additions, removals, or signature changes fail through `scripts/ci.sh`, the normal CI matrix, and the Release workflow until the baseline is updated in the same reviewed change. Previous-package validation auto-extracts the newest formal tag's baseline when `ORIGO_PREVIOUS_API_BASELINE` is unset; setting the variable overrides the automatic extraction.
- **Matt Pocock engineering skills integration** — GitHub Issues in `51193/origo` and optional local Markdown counterparts under `.scratch/issues/` share issue numbers; five default triage states and the existing English domain-documentation route are configured in `docs/agents/`, with `AGENTS.md` retaining authority.
- **Core shell/kernel package split** — `Origo.Core.Contracts` now carries the stable consumer surface (interfaces, pure data, metadata, strategy base classes, data-source contracts, logging abstractions, and shared pure helpers), `Origo.Core.Kernel` carries the runtime/SND/save/data-source/console implementations and internal `Origo.Core.Kernel.Ports`, and `Origo.Core` is the consumer shell package. The shell host facade `OrigoHost` / `OrigoHostOptions` and the stable `IOrigoRuntime` / `ISndWorldAccess` interfaces let a consumer compile and run a Core workflow while kernel compile assets stay out of the consumer restore graph.
- **Save slot deletion** — `ISndSaveOperations.DeleteSave` and `ISaveStorageService.DeleteSave` remove an inactive save snapshot together with any interrupted-snapshot `.tmp`/`.bak` remnants; the active save, the continue target, and running or pending persistence workflows are rejected.
- **Persistence console commands** — a Core `SndContext` registers `list_saves`, `save`, `load`, `delete_save`, and `switch_level` handlers on the runtime console. `save`/`load`/`switch_level` queue through the existing frame-driven `ISndSaveOperations` path; `list_saves` prints display metadata; `delete_save` completes synchronously after its safety guards pass.
- **Persistence workflow observability** — `ISndDeferredActions.IsPersistenceIdle` reports whether any save/load/level-switch/bootstrap request is pending or executing, and `ISndLifecycleOperations.IsBootstrapCompleted` reports whether the bootstrap main-menu entry load mounted successfully.

- **Weekly snapshot build workflow** — the Monday 02:30 UTC scheduled run publishes a `-nightly.YYYYMMDD` build only when the week that just ended ([previous Monday 00:00, current Monday 00:00) UTC) contains new commits, ignoring its own version-bump commits so idle weeks publish nothing; manual dispatch additionally covers the current partial week, and only `main` can run it. A publish derives the base version from `<Version>` (so `0.0.10` to `0.0.11` moves tag, package version, and assembly metadata together), bumps `<Version>` plus `AssemblyVersion` / `FileVersion` to that base, commits all three stamps to `main`, tags that commit as `v<base>-nightly.YYYYMMDD`, and then starts the Release workflow explicitly with `gh workflow run release.yml -f tag=<tag>`: a tag pushed with `GITHUB_TOKEN` does not fire the `push` trigger and `workflow_dispatch` is the documented exception, so the formal pipeline is reused without storing a personal access token. Automatic snapshots are published as pre-releases (the weekly job asks for one), so a snapshot never takes over as the repository's Latest release, while a hand-pushed tag keeps the release state chosen on GitHub.
- **Local agent work buffer (`_origo_local/`)** — scans, reviews, and design sessions can record structured findings and handoff state in a git-ignored single-book buffer under `_origo_local/`; implementation sessions claim the book and may close it only after the full development loop (source, tests, `scripts/ci.sh`, post-commit commit lint, changelog, docs sync) is complete. The entry summary is in `AGENTS.md` and the full tracked protocol in `docs/META.*`; the repository root `.gitignore` keeps the buffer out of version control.
- **`OrigoDefaultEntry.ConfigureStrategies` hook** — derived Godot entries can register strategies manually before `SndContext.Bootstrap` freezes the ordering registry, covering `AutoDiscoverStrategies = false` and strategies that auto-discovery cannot reach.
- **Layered development checks and work identity validation** — branch/worktree names identify the work type, creator, creation date, and purpose; `scripts/check.sh` provides explicit `plan`, `quick`, `affected`, and `full` levels without weakening the final full CI gate.

### Changed

- **BREAKING: duplicate shell runtime paths are removed** — `IOrigoRuntime` no longer exposes `SystemBlackboard`; use `ISndContext.Blackboard.SystemBlackboard`. `ISndWorldAccess` no longer exposes `ResolveMetaListFromJsonArray`; use `ISndContext.Template.ResolveMetaListFromJsonArray`. The kernel runtime keeps the single underlying implementation for both capabilities.

- **Previous shell API validation is automatic and additive in 0.1.x** — `scripts/api-inventory.sh` now auto-extracts the newest formal release tag's `shell-api-baseline.json` when `ORIGO_PREVIOUS_API_BASELINE` is not set, excluding the tag on the current commit. The previous-package compare allows backward-compatible additions while rejecting removals and signature changes; behavior breaks and removals remain targeted at 0.2.0.

- **Shell API baseline gate covers `Origo.ConsoleBridge`** — the tracked Roslyn inventory now includes the ConsoleBridge shell assembly, so public additions, removals, and signature changes on `ConsoleBridgeServer` or `ConsoleBridgeOptions` fail CI until the baseline is reviewed and updated in the same change. `Origo.ConsoleBridge` package consumption and loopback behavior remain covered by the package-consumer smoke.

- **Release pipeline ships the five-package shell/kernel set with compatibility gates** — the Release workflow now packs `Origo.Core.Contracts`, `Origo.Core.Kernel`, `Origo.Core`, `Origo.GodotAdapter`, and `Origo.ConsoleBridge`, runs script/workflow lint, the shell API baseline, behavior/save contract suite, benchmarks, Godot integration, and shell-only package consumer smoke, then validates exact versions, shell/kernel pairing, dependency direction, analyzer assets, and kernel isolation with `scripts/validate-release-packages.sh`. `AGENTS.md`, `docs/META.en.md`, `docs/release-process.en.md`, and the root installation guidance record the bounded 0.1.x shell exception and the artifact set.
- **BREAKING: Core implementation moved behind the shell/kernel boundary** — concrete runtime, SND, persistence/storage, data-source codec/factory, console routing, and state-machine implementation types now compile into `Origo.Core.Kernel` instead of `Origo.Core`. Consumers that referenced concrete `OrigoRuntime`, `SndWorld`, `SndContext`, `SndContextParameters`, or `SndEntity` must migrate to `IOrigoRuntime`, `ISndWorldAccess`, `ISndContext`, and the other Contracts interfaces; `OrigoHost` is the supported shell creation path.
- **BREAKING: Godot adapter bootstrap uses the Core kernel port and a stable runtime surface** — `OrigoAutoHost` now creates its runtime, system blackboard, console channels, observer topology, and SND context through `Origo.Core.Kernel.Ports.AdapterHostKernelPort`; its public `Runtime` is `IOrigoRuntime`, `SndManager` is implementation-internal, `OrigoDefaultEntry.ConfigureStrategies` receives `ISndWorldAccess`, and `CommandHandlerBase` holds `IOrigoRuntime`. Adapter code that referenced concrete kernel types through the entry classes must switch to those stable interfaces.
- **BREAKING: shared stable types moved to `Origo.Core.Contracts`** — strategy base classes and attributes, `GridPos`, `Blackboard`, `Logger<T>`, `LogMessageBuilder`, `NullLogger`, `TypeStringMapping`, `DataSourceConverterRegistry`, and `PathUtility` now live in the Contracts assembly. Source namespaces are unchanged, but compiled assembly identities changed and old binaries must be recompiled.
- **BREAKING: Godot adapter bridge and manager types are internal** — `GodotSndManager` and `GodotSndEntity` (including their Godot-generated nested signal types) are implementation details of the single `Origo.GodotAdapter` shell package. The supported entry surface remains `OrigoAutoHost`, `OrigoDefaultEntry`, `SndEntityNodeExtensions`, and the other documented adapter shell types; consumers that referenced the manager or entity classes directly must use those entries and the stable Core contracts.
- **Core shell/kernel and ConsoleBridge dependency direction** — `Origo.Core` references Kernel with `PrivateAssets="compile"` so restore supplies kernel runtime assets without kernel compile assets. `Origo.ConsoleBridge` references `Origo.Core.Contracts` directly, so a bridge-only consumer receives the console/logging contracts without Core shell, Kernel runtime, or Godot assets; `Origo.GodotAdapter` keeps private kernel compile access behind its single shell package.
- **Release workflow syncs version stamps from the tag and writes the release commit back to `main` and the tag** — a `v*` tag push now rewrites `Directory.Build.props` so `<Version>` equals the tag version and `AssemblyVersion` / `FileVersion` use its four-part numeric form, creates a `chore(release)` commit when anything changed, and runs validation, tests, benchmarks, and packing on that commit. Only after all of them succeed does the workflow issue one atomic push that fast-forwards `main` and moves the tag to the release commit, with lease checks on both refs, before creating the GitHub Release; validation or packing failures leave every ref untouched. The write-back requires the tag to be created on the current main tip and fails if `main` or the tag moved. The later formal-metadata checks (`CHANGELOG` version block, empty `[Unreleased]`, analyzer release tracking, and `docs/README.en.md` version stamps) still require a properly prepared tag.

- **BREAKING: persistence contracts expose workflow state and slot deletion** — `ISndDeferredActions` adds `IsPersistenceIdle`, `ISndLifecycleOperations` adds `IsBootstrapCompleted`, `ISndSaveOperations` adds `DeleteSave`, and `ISaveStorageService` adds `DeleteSave`. External implementations of these public interfaces must provide the new members. The new state members are observation-only and do not add a flush/execute bypass.

- **BREAKING: lifecycle strategies use `Before` / `After` ordering constraints** — `StrategyIndexAttribute.Priority` and `DefaultPriority` are removed. Startup registration validates all references and cycles, then freezes the complete graph. Entities project that order onto mounted strategies, retaining transitive relationships; unconstrained topological candidates use index Ordinal order. Process and batch lifecycle hooks follow the same direction.

- **Agent instruction system slimmed and corrected** — `AGENTS.md` is now a compact every-turn gate/router (234 lines, within the 16 KB budget) instead of a 741-line manual. Release/Changelog rules live in `docs/release-process.en.md`, red-first regression details in `docs/Origo.Core.Tests/META-TEST.en.md`, and `_origo_local/` is documented as a single-book buffer whose root README holds status. The development loop commits before the post-commit `scripts/ci.sh` and `scripts/lint-commits.sh`; the pre-tag checklist covers `verify-release.sh`, analyzer release tracking, and docs version stamps; any `.cs` add/rename/delete requires the corresponding mirror README file-list update whether it is part of the documented module surface. Added `scripts/validate-agent-docs.py` and an `origin/main` fallback in `scripts/lint-commits.sh`; the language directive follows the user's current language.
- **`GodotPackedSceneNodeFactory` validates its inputs up front** — the constructor now rejects a null parent, and `Create` rejects null or blank logical names in addition to Godot-prohibited node-name characters, all before loading or instantiating anything; framework validation can no longer drift from engine rules.
- **`StackStateMachine.Push` now rolls back when the push hook throws** — the stack value is pushed only as part of the hook dispatch attempt; if `OnPushRuntime` throws, the value is removed and the exception propagates, leaving the stack unchanged.
- **`SndMetaFluentBuilder.SetNode` rejects blank node names and resource IDs** — null or whitespace keys/values now fail at the fluent call site instead of being accepted into metadata and failing later during entity recovery or node lookup.
- **Benchmark regression gate retries once on a failed throughput comparison** — on the baseline machine, a throughput comparison failure now re-runs the full benchmark suite once, and only a throughput regression that fails both attempts is reported. Allocation gates fail immediately because this suite's allocation counts are deterministic.
- **BREAKING: `Blackboard.SetValue` rejects null for unregistered reference types** — a null reference of an unregistered CLR type cannot be recovered from `TypedData` (it degrades to `object`), so it now fails fast with `ArgumentNullException` instead of being stored as an unfindable entry. Null values for registered reference kinds such as `string` remain supported.
- **BREAKING: invalid save-meta contributor output now fails the save** — a contributor returning a null dictionary, a blank key, or a null value causes `RequestSaveGame` to throw `InvalidOperationException` with contributor context instead of silently dropping metadata, matching the interface contract and fail-fast policy.
- **BREAKING: save payload node trees are released deterministically** — framework load/mount and write/snapshot paths now dispose the `DataSourceNode` trees of `SaveGamePayload`/`LevelPayload` (and progress-only snapshots) as soon as they are no longer needed instead of relying on GC. Public `ISaveStorageService` read methods return caller-owned trees, and write implementations must consume their node trees during the call; implementations that retained the trees for later reads must be adapted.
- **Dependabot-authored commits are exempt from commit-message lint** — Dependabot supports only a commit-message prefix, not a custom message template, and its generated body lines exceed 72 characters. `.github/dependabot.yml` sets the `chore(deps)` prefix for every ecosystem, and `scripts/lint-commits.sh` skips Dependabot-authored commits so dependency PRs pass CI as proposed; human-authored commits keep the full subject and body gate.
- **Commit-message lint runs before local pushes** — the tracked `.githooks/pre-push` hook checks every pushed branch range with `scripts/lint-commits.sh` after one-time `core.hooksPath` setup, and the redundant GitHub Actions commit-lint workflow is removed so invalid messages fail before upload instead of after remote CI starts.

- **Superseded CI runs are cancelled per ref** — the CI workflow now uses a
  workflow-level concurrency group, so a newer run for the same ref cancels the
  older one. The release and weekly workflows keep their own non-cancelling
  groups.

- **The build fails on unused private members** — `Directory.Build.props` enables
  `EnforceCodeStyleInBuild` and `.editorconfig` raises `IDE0051` / `IDE0052` to
  errors, so an unused or unread private member now fails `dotnet build`, the
  `scripts/format.sh` analyzer pass, and CI instead of passing silently.

- **Release workflow guard and version-stamp helper** — the release and weekly
  workflows now share `scripts/write-version-stamp.py` instead of duplicating
  the rewrite, and the release-workflow guard rejects dynamic `uses:`
  references, actions outside the release job's reviewed allowlist, and any
  release creation in a run step (read-only `/releases` calls need an explicit
  `# guard: read-only` line immediately above); the version-stamp step must
  call the shared helper with the resolved tag. The guard is a run-text
  tripwire: scripts, tag trees, `env`/`with` values, and dynamically
  constructed commands are outside its reach.

- **Package consumer smoke delegates its package assertions to the release validator** —
  `scripts/package-consumer-smoke.sh` no longer queries the packed archive
  itself: the five-package set, analyzer asset, and Godot SDK pin are asserted
  by `scripts/validate-release-packages.sh`, which the smoke runs against the
  same feed, so the smoke no longer needs `unzip` for its own checks. Its
  self-test now pins physical-path resolution and first-file lookup only.

### Removed

- **BREAKING: DocSyncTool and its synchronization contract** — removed the obsolete documentation generator, validator, revision metadata, generated navigation hubs, bilingual Chinese content, CI/release gates, and dedicated tests. Documentation is now maintained as English Markdown alongside the source tree.

- **BREAKING: `Origo.sln` x64/x86 solution platforms** — the solution declares
  only the Any CPU configurations; no script, workflow, or project selected
  those platforms. Build with `dotnet build Origo.sln` and drop
  `-p:Platform=x64` / `-p:Platform=x86`, which now fail with MSB4126 instead of
  resolving to Any CPU.

### Fixed

- **Shell package consumer smoke is pipefail-safe and macOS path-safe** — `scripts/package-consumer-smoke.sh` resolves the run-owned NuGet cache to its physical path before comparing it with `project.assets.json` and uses pipe-free checks for its file-presence and early-exit queries, so the macOS `/var` temp-path alias no longer turns a valid isolated restore into a failure. `scripts/test-package-consumer-smoke-lib.sh` runs from `scripts/lint-scripts.sh` to pin physical-path resolution and first-file lookup behavior.

- **Release API baseline comparison excludes the release being validated** — `scripts/find-previous-api-baseline.sh` now skips the release tag passed through `ORIGO_CURRENT_RELEASE_TAG` by the Release workflow, so a version-sync commit created after the tag cannot make the current release its own previous baseline. The helper fixture and release-workflow guard cover the case.

- **Core shell host preserves continue state across restarts** — `OrigoHost` with a supplied `FileSystem` now persists the system blackboard at `<SaveRootPath>/system.json` and reloads it during host construction. Recreating a Core host over the same save root keeps the active/continue save target, so `HasContinueData()` and `RequestContinueGame()` behave consistently with the Godot adapter host.

- **Shell API baseline records modifiers, init accessors, extension `this`, and real enum/struct kinds** — `ApiInventoryTool` now resolves `System.Runtime` so SDK-built shell assemblies no longer report enums/structs as `Class`; it records C# type modifiers, `init` versus `set` accessors, extension-method `this` parameters, and recurses array/pointer elements, indexer parameters, and method generic constraints when rejecting kernel references. The tracked `shell-api-baseline.json` was regenerated to the corrected shape.

- **Dispatched release runs create the GitHub Release for the resolved tag** — `workflow_dispatch` runs execute from `main`, where `github.ref_name` is the branch, not the requested tag; the release action now receives the workflow's resolved tag explicitly instead of failing after all packages were built. The snapshot pre-release condition now tests its Boolean input directly instead of comparing it with the string `'true'`, so weekly snapshots are marked as pre-releases. `scripts/lint-scripts.sh` runs `scripts/validate-release-workflow.py` to keep both invariants in local and CI lint.

- **Shell-only package consumer smoke uses an isolated NuGet cache** — the smoke restored through the ambient global packages folder, so an Origo package with the same id/version from an earlier build could satisfy restore and make the run validate stale artifacts or fail against the fresh local feed. Consumer restore/build now uses a temporary `NUGET_PACKAGES` directory owned by the script, asserts that `project.assets.json` points at it, and removes it with the temporary work directory; `docs/usage/shell-package-consumer.en.md` records the isolation.

- **Formal release metadata verification checks the version stamps** — `scripts/verify-release.sh` now fails when `Directory.Build.props` `<Version>` differs from `TAG_VERSION`, or when `AssemblyVersion` / `FileVersion` are not the four-part numeric form of that version. The pre-tag checklist therefore catches a stale or hand-edited version stamp before the tag is created; snapshot releases continue to skip formal metadata checks. `scripts/test-verify-release.sh` runs from `scripts/lint-scripts.sh` to pin the pass, mismatch, and snapshot-skip behavior.

- **Malformed save payloads with a null `Levels` map fail fast** — `ProgressRun.LoadFromPayload` now validates the payload's level map before deserializing progress or mounting sessions. A custom `ISaveStorageService` implementation returning a payload with `Levels == null` receives an `InvalidOperationException` instead of a `NullReferenceException` after partial progress deserialization, and no partially mounted session is left behind.

- **`WriteObject` releases converter-created nodes deterministically** — `ISndFileAccess.WriteObject` and `ISndArchiveFileAccess.WriteObject` now dispose the `DataSourceNode` returned by the registered converter after the write completes, including when the gateway throws, instead of leaving the tree for GC.

- **Duplicate strategy indices in entity metadata now fail recovery** — a duplicated lifecycle index mounted the same pooled instance twice, running its `Process` twice per frame; a duplicated active index overwrote the dictionary entry and leaked one pool reference. Entity and active recovery now reject duplicate indices before acquiring or releasing anything, matching the public mount contract and the strict save-read policy.

- **`ConsoleBridgeServer.Dispose` no longer abandons a connection accepted while disposal races the accept loop** — disposal now cancels active reads, wakes the pending accept with a loopback connection, joins the accept loop, and only then closes the listener. Previously an aborted accept could discard a connection that had already completed at the OS level, leaving the client's blocked read hanging (observed as a Windows CI `TimeoutException` in the agent-disposal test).
- **`OrigoAutoHost` runtime metadata now reports the repository version** — the version logged as `OrigoMeta.Version` previously used the four-part assembly version (`0.0.9.0`); it now uses the assembly informational version (`0.0.9`, or the full `-nightly` suffix), matching `Directory.Build.props` and the release tag.
- **A failed lifecycle workflow no longer leaves the disposed `ProgressRun` reachable as active** — when disposing the previous progress run throws (for example a state-machine quit hook), `SndContext` now clears the progress-run reference as part of the same cleanup block, so the next save/load request fails with the documented “no active ProgressRun” contract instead of operating on a disposed instance.
- **`TypedData` generated accessors now expose their XML summaries to IntelliSense** — the source generator emitted `[MethodImpl]` before the `/// <summary>` block, so the compiler did not associate the comments with the generated public members. Doc comments are now emitted before attributes, making `TryGetXxx` and conversion operators show their English summaries in the IDE.
- **`TypedData` generated source is line-ending deterministic** — the source generator no longer emits CRLF on Windows via `StringBuilder.AppendLine`; generated Home and Adapter sources now always use LF, so identical input produces identical generated text on every build host.

- **Generated `TypedData.TryGetString` now declares `out string?`** — null is a legal stored value for the registered string kind (the kind is preserved while the reference is null), so the previous non-nullable `out string` annotation hid that result from consumers and contradicted the handwritten API reference.
- **`RandomNumberGenerator` sequence restored to canonical XorShift128+** — the stateless refactor rotated the wrong state half and mixed the wrong operand, so seeded sequences no longer matched the documented algorithm. The canonical transition is restored and pinned by reference-vector regression tests.
- **`entity_set_data` preserves an existing `Int64` key** — a key previously inferred as `long` can now be updated by a subsequent command instead of failing with “Cannot parse as Int64”.
- **Blank observer-binding targets fail metadata writes** — `StrategyMetaDataConverter` now rejects blank targets instead of silently dropping the binding, matching the strict read path.
- **`SessionRun.Dispose` commits its disposed state when host cleanup throws** — a throwing `RemoveAllEntities` no longer leaves the run permanently stuck between `_disposing` and `_disposed`; subsequent access fails with `ObjectDisposedException` as documented.
- **`SndArchetypeLoader.TryLoad` disposes its source node** — the `DataSourceNode` returned by `ISndFileAccess.ReadFile` is now released after its attributes are copied.
- **Godot package consumer smoke on macOS** — cached `.app` binaries are discovered below the bundle root, the headless test preserves the caller's NuGet cache when redirecting `HOME`, and temporary consumer projects are restored and built from their own directory so generated C# script paths remain valid `res://` paths.

- **The SDK bootstrap detects and repairs a stale repository-local SDK** —
  `scripts/dotnet-env.sh` now selects the same root order as
  `scripts/install-dotnet.sh` (and falls back to the dotnet on PATH when no
  root is installed) and validates the selected SDK against `global.json`
  before exporting anything, failing with the required version, the selected
  path, the installed SDKs, and the repair command instead of letting the host
  suggest an edit to `global.json`. A repository-local SDK that no longer satisfies the pin
  now fails every gate script with that message instead of a raw SDK-resolution
  error. `scripts/install-dotnet.sh` installs into that same root (an explicit
  `DOTNET_INSTALL_DIR`, then an existing repository-local `.dotnet/`, then
  `$HOME/.dotnet`), refreshes rather than abandons a stale local SDK, checks for
  `curl`, and verifies the installed SDK before reporting success; the root
  `./dotnet` wrapper applies the same selection. `scripts/test-dotnet-env.sh`
  pins the stale, satisfying, system-fallback, installer-target, and wrapper
  cases and runs from `scripts/lint-scripts.sh`.

- **The Godot download reports a missing `unzip` before downloading** —
  `scripts/download-godot.sh` checks the extraction dependency up front, so a
  cold engine cache without `unzip` fails with that message instead of a bare
  "command not found" inside the extraction.
  `scripts/test-download-godot-deps.sh` pins the cold-cache failure, that the
  check precedes the download, and the warm cache path, and runs from
  `scripts/lint-scripts.sh`.

- **Fork pull requests pass the branch-identity check** — `scripts/lint-scripts.sh`
  validated the source branch name of every pull request, so a fork branch such
  as `fix-typo` failed CI even though its name is outside the repository
  owners' control. The CI job now marks fork pull requests, and
  `scripts/work-identity.sh validate` skips the naming rule for them while
  same-repository pull request branches stay validated.

- **`ORIGOSG008` for null `SndInlineTypes` elements** — a null placeholder in
  the attribute now fails the build with an actionable error instead of
  silently renumbering the types after it; the rule ships with 0.1.0.

- **Auto-save ids and alias maps stay unambiguous** — repeated
  `RequestSaveGameAuto` calls within one millisecond now receive distinct ids; a
  null value in a scene or template alias map throws with the offending key
  instead of silently becoming an empty string; and the key collections returned
  by the blackboard, node, and strategy lookups are snapshots, so enumerating
  them cannot break when the underlying collection mutates.


## Pre-0.1.0 Archive

Releases `0.0.1` through `0.0.9` are archived in [docs/archive/CHANGELOG-0.0.x.md](docs/archive/CHANGELOG-0.0.x.md).
