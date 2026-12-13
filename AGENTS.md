# Origo Agent — Mandatory Workflow & Development Rules

> **Language**: reply in the user's current language; ask once only if it is
> ambiguous. This file is the single authoritative entry point, injected every
> session. Hard gates stay inline; detailed procedures live in linked docs; on
> conflict this file wins and the other must be corrected in the same change.

## 0. Pre-work Gate (Mandatory Reading & Task Routing)

Before reading or modifying source, always read:

1. **This file** (`AGENTS.md`).
2. **Target and collaborator module docs (§1.3)**: the `docs/<subsystem>/` manual
   entry for the target plus upstream, downstream, and related facilities,
   followed by file git history (§1.8).
3. **`_origo_local/README.md` and numbered chapters when `_origo_local/` is
   present** — single-book buffer; full protocol in `docs/META.md`
   §Local Agent Work Buffer.

Read the authoritative procedure documents **on demand when the task touches
their scope** (do not preload unrelated release or review manuals for routine
code/game work):

| Task scope | Required authority |
|------------|--------------------|
| Authoring/updating docs, commit/PR text, SDK bootstrap, or `_origo_local/` | [docs/META.md](docs/META.md) |
| Writing/updating tests, test doubles, or using `InternalsVisibleTo` | [docs/Origo.Core.Tests/META-TEST.md](docs/Origo.Core.Tests/META-TEST.md) |
| Editing `CHANGELOG.md`, version stamps, or cutting a release | [docs/release-process.md](docs/release-process.md) |
| Running a review round, blind audit, multi-PR remediation, or opening/merging a PR | [docs/review-process.md](docs/review-process.md) |
| Building gameplay or sample demos on Origo shell contracts | [docs/usage/agent-reference.md](docs/usage/agent-reference.md), [docs/generated/contract-api.md](docs/generated/contract-api.md), and `samples/<Demo>/Docs/` |

## 1. Core Principles

### 1.1 Fail-fast

- Throw when an interface contract is violated. Silent degradation and fallback are forbidden.
- Save/load must strictly validate integrity; fail explicitly instead of accepting a half-initialized state.
- Do not swallow exceptions, stuff defaults, or add defensive fallbacks just to get something running.

### 1.2 Early Development — No Backward-Compatibility Burden

This project is in early development and does not promise API stability, except the bounded 0.1.x shell contract in [shell-kernel-boundary](docs/architecture/shell-kernel-boundary.md); the kernel assembly keeps this rule.

- **Forbidden**: compatibility shims, deprecation layers, dual-track APIs, migration shells, evolution traces, dead code, and markers such as `since v0.x`, `legacy`, or `new`.
- Make a clean breaking change and bring code plus docs to the current correct state. Record breaking changes per §4, prefixed with `BREAKING:`.
- **Forbidden**: public/internal properties or methods added solely for test convenience. Production code is written as if tests do not exist; tests use `InternalsVisibleTo`, reflection, or `Origo.TestSupport` infrastructure.

### 1.3 Full-Chain Understanding — Eliminating False-Positive Tech Debt Fixes

> Most frequently violated and most costly.

Before modifying or extending source, read the docs and code of its
**upstream, downstream, and related facilities** to understand the
collaboration contracts.

- A module can be correct only with its collaborators; apparent redundancy, under-exposure, or duplication is often deliberate cross-module design.
- Do not treat an apparent design defect as tech debt before understanding the chain; such false-positive fixes introduce real bugs.
- Confirm suspected defects in the module README's design decisions or git history (§1.8). If unclear, ask the maintainer — do not change on speculation.
- Do not record cross-module co-designed constructs as `Fixed` in the Changelog.

### 1.4 Single Access Path — Eliminating Backdoors

> Every capability must have exactly one external access path. Backdoors breed bugs.

- A capability exposed by a dedicated interface (e.g. `ISessionRun.RequestKillEntity`) must have every alternative path sealed: make objects/methods `internal` and expose other capabilities through their own interfaces.
- **Forbidden**: hand-stitching low-level operations to simulate an interface. The orchestrated side effects (validation, hooks, state transitions, resource lifecycle) are skipped, and failures become extremely hard to diagnose.
- If a backdoor comes from an object that should not have the capability, treat it as a possible design defect and **ask the maintainer**. Do not auto-scan-and-fix deliberate cross-module collaboration.

### 1.5 Consistent Code Format — Local Equals CI

- All C# must pass `dotnet format --verify-no-changes --severity info`; `scripts/bash/format.sh` runs analyzer dead-code checks. Format is the first gate on C# code.
- `.editorconfig` defines whitespace, `var`, and analyzer severities. Private-field `_camelCase` naming is enforced by architecture tests in `Origo.Core.Tests`, `Origo.GodotAdapter.Tests`, `Origo.GodotAdapter.Integration.Tests`, `Origo.ConsoleBridge.Tests`, and `Origo.SourceGeneration.Tests`.
- Test projects use flat namespaces (`Origo.Core.Tests`, not nested); IDE0130 is suppressed for test paths. See `docs/Origo.Core.Tests/META-TEST.md`.
- Do not disable `.editorconfig` rules to bypass the gate.

### 1.6 English Documentation — Co-located with Source

`docs/` is maintained as an English manual alongside the source tree.

- English documentation focuses on architectural boundaries, cross-module contracts, usage flows, and `Why / Why not` design decisions; `docs/generated/contract-api.md` owns public shell signatures and C# source owns `[Fact]`/`[Theory]` test method inventories.
- Keep links and local anchors valid across English manual entries and root files.
- Documentation is checked through `scripts/bash/docs.sh check` and the normal CI gates; generated docs are committed and docs-gated.
- Demo design/playtest docs live separately under `samples/<Demo>/Docs/`, not under `docs/`.

### 1.7 Source Code Comments — English Only, IntelliSense-Ready

- Every `public`/`protected` type/member has an English `<summary>`; `<inheritdoc />` is accepted for implementations/overrides whose base declaration carries the contract.
- `internal` classes implementing public interfaces should have English comments for role and non-trivial contracts (constructor preconditions, disposal, thread safety).
- Non-English XML comments on public API are defects and must be translated; non-public comments should trend English. Tests and vendored upstream source (currently `Origo.Core.Kernel/Addons/FastNoiseLite/FastNoiseLite.cs`) are exempt.
- DocFX/Sandcastle-style API generation is forbidden; `docs/` is the reference.

### 1.8 Git History Awareness — File History Informs Changes

- Before fixing/extending a file read its history: `git log --follow -p <file>` plus upstream/downstream collaborators. The current shape is the outcome of prior decisions and fixes (§1.3).
- Churn is a warning: do not re-fix back-and-forth regions on the same reasoning; confirm intent with the maintainer and pin any fix with a regression test.
- History is for understanding only; §1.2 still forbids evolution markers in code/docs.
- Review the final diff before committing; keep it minimal and intentional.

### 1.9 Dependency Updates — Version-Coupled Packages Move as One

- Dependabot PRs must pass as proposed. Version-coupled families are grouped in `.github/dependabot.yml`; never bump one member alone.
- `xunit.v3` / `xunit.v3.extensibility.core` move together; major updates wait for the coordinated xUnit v4 migration (packages, tests, `scripts/bash/test.sh`).
- `Microsoft.CodeAnalysis.*` is coupled to `global.json`'s Roslyn; bump it with the matching SDK.

### 1.10 Environment Bootstrap — Install the Required SDK, Never Downgrade the Request

- `global.json` is authoritative; never downgrade or edit it to match an already-installed SDK.
- Branches use `<type>/<creator>/<MMDD>/<purpose>`; validate with `scripts/bash/work-identity.sh`.
- Run `bash scripts/bash/install-dotnet.sh` to install and validate the SDK pinned by `global.json`; scripts source `scripts/bash/dotnet-env.sh`. Do not substitute per-session `PATH`/`DOTNET_ROOT`/`NUGET_PACKAGES` exports.
- Godot binaries are separate: `scripts/bash/download-godot.sh` reads `Godot.NET.Sdk` from `Origo.GodotAdapter/Origo.GodotAdapter.csproj` and caches under `.godot_binary/`.

### 1.11 Local Agent Work Buffer — `_origo_local/` (Untracked, Producer/Consumer)

> If a scan/review/design session finds work it cannot finish, or nears its context limit, write the finding and full context into `_origo_local/` before ending.

`_origo_local/` is git-ignored and must never be committed or staged. It uses
**single-book mode**: root README (`_origo_local/README.md`) is the live
index/status holder; each numbered chapter belongs to the same work item. Full
tracked protocol: `docs/META.md` §Local Agent Work Buffer.

- **Producer**: record status (`inbox`/`in-progress`/`blocked`/`done`/`superseded`), owner/date/baseline commit, evidence, full §1.3 chain context, scope/acceptance criteria, and commands run.
- **Consumer**: claim only after re-reading and revalidating context; set `in-progress`; never delete or rewrite another agent's `in-progress` work.
- **Closeout**: close only after §2 passes; record the commit hash and durable docs location. Never store secrets; mark stale items `superseded` rather than deleting them; migrate durable conclusions into `docs/`, tests, or `CHANGELOG.md`.

## 2. Development Loop (Mandatory Order)

> Every change closes these steps in order; do not rearrange or skip.

1. **Develop source** — satisfy §0/§1; read target history and collaborators first (§1.8/§1.3).
2. **Extend/adapt tests** — behavior tests for new public API; red-first real-path regression for bug fixes (§3); sync behavior-change tests.
3. **Iterate with tests** — use `bash scripts/bash/check.sh quick` or `bash scripts/bash/check.sh affected`; before commit run `bash scripts/bash/test.sh` (full coverage).
4. **Changelog alignment** — update `CHANGELOG.md` `[Unreleased]` for user-observable changes per §4 (or state inapplicability in the commit message for repository-only changes).
5. **Documentation** — update affected English manual entries and run `bash scripts/bash/docs.sh generate` when shell APIs change (§5).
6. **Commit** — source, tests, Changelog, and documentation together.
7. **Post-commit full CI** — run `bash scripts/bash/ci.sh` (lint-scripts → format → API baseline → test → benchmark → Godot → package consumer smoke). Fix/amend, then rerun.
8. **Commit lint** — run `bash scripts/bash/lint-commits.sh`; the local pre-push hook repeats it (`git config core.hooksPath .githooks`). Remote CI does not enforce commit lint.

State any inapplicable step in the commit message. **Partial completion is
forbidden.** Every pull request carries one module or one cohesive behavior;
review rounds, blind audits, and PR merges follow `docs/review-process.md`.

## 3. Test Requirements

- **New public API**: behavior tests. **Bug fix**: red-first real-path regression test (verify failure on unmodified code for the bug's own symptom, fix source, verify green unchanged, check sibling paths — see `docs/Origo.Core.Tests/META-TEST.md`). **Behavior change**: update existing tests. **Refactoring**: existing tests pass.
- Coverlet enforces ≥ 90% line coverage across the five measured projects (`Origo.Core.Tests`, `Origo.GodotAdapter.Tests`, `Origo.ConsoleBridge.Tests`, `Origo.SourceGeneration.Tests`, `tools/ApiInventoryTool.Tests`) in `scripts/bash/test.sh`, which also runs `samples/EvolutionDemo/Origo.EvolutionDemo.Logic.Tests` and `samples/EvolutionDemo/Origo.EvolutionDemo.Analysis.Tests`.
- `scripts/bash/godot-test.sh` runs `Origo.GodotAdapter.Integration.Tests` and the Evolution Demo headless acceptance smoke; `Origo.TestSupport` is the shared support library.

## 4. Changelog Conventions

Full rules live in `docs/release-process.md`.

- User-observable changes go under `CHANGELOG.md` `[Unreleased]`; repository-only tooling/docs/workflow changes stay in git commit and pull-request history (not `CHANGELOG.md`).
- Breaking changes use `Changed` / `Removed` prefixed with `BREAKING:` (plus migration path); contributor-only breaks update the owning docs and carry `BREAKING CHANGE:` in the commit/PR body.
- Baseline = last formal release tag (`vx.y.z`); record final state only, never intra-version churn or §1.3 deliberate cross-module designs as `Fixed`.

## 5. Documentation Rules

Update `docs/` in the same change when:

- **Public shell API changes**: update `shell-api-baseline.json`, `docs/architecture/shell-api-classification.md` (when exported types change), and regenerate `docs/generated/contract-api.md` (`bash scripts/bash/docs.sh generate`).
- **Subsystem boundaries, collaboration contracts, or `Why / Why not` design decisions change**: update the owning `docs/<subsystem>/README.md` or `docs/architecture/` entry.
- **Consumer workflows, config keys, or console commands change**: update `docs/usage/`.
- **Test harnesses, coverage boundaries, `InternalsVisibleTo` rules, or `IntegrationTestRunner` class counts change**: update `docs/Origo.*.Tests/` or `docs/benchmarks/`.
- **Sample gameplay, balance, or player-model baselines change**: update `samples/<Demo>/Docs/`.

Internal helper additions/renames that do not alter documented contracts or design decisions, and ordinary xUnit `[Fact]`/`[Theory]` method additions/renames, require no manual Markdown table sync. Full rules: `docs/META.md`.

## 6. Release Process

- `main` always carries the next `-dev` baseline in `Directory.Build.props` and never a formal release version; the Release workflow stamps `x.y.z` on a tag-only release commit.
- Before tagging `vx.y.z` on `main`, follow the full checklist in `docs/release-process.md` (`CHANGELOG.md`, `Directory.Build.props` next `-dev` bump, `AnalyzerReleases.Shipped.md`, `bash scripts/bash/release-check.sh x.y.z`, post-commit `ci.sh`, and `lint-commits.sh`).

## 7. Document Index

- Manual & usage: [Manual](docs/README.md), [usage](docs/usage/README.md), [generated API](docs/generated/contract-api.md).
- Process & tests: [META](docs/META.md), [release process](docs/release-process.md), [review process](docs/review-process.md), [META-TEST](docs/Origo.Core.Tests/META-TEST.md).
- Changes & scripts: [CHANGELOG.md](CHANGELOG.md), [scripts/README.md](scripts/README.md), [ci.sh](scripts/bash/ci.sh), [.editorconfig](.editorconfig), [.github/dependabot.yml](.github/dependabot.yml).

## Agent skills

External skill bindings under `docs/agents/`: [issue-tracker.md](docs/agents/issue-tracker.md) (`51193/origo` GitHub Issues + `.scratch/issues/`), [triage-labels.md](docs/agents/triage-labels.md) (five state roles + category labels), and [domain.md](docs/agents/domain.md) (single-context manual routing).
