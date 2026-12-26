# Origo Agent — Mandatory Workflow & Development Rules

> **Language**: reply in the user's current language; ask once only if it is
> ambiguous. This file is the single authoritative entry point, injected every
> session. Hard gates stay inline; detailed procedures live in linked docs; on
> conflict this file wins and the other must be corrected in the same change.

## 0. Pre-work Gate (Mandatory Reading & Task Routing)

Before reading or modifying source, always read:

1. **This file** (`AGENTS.md`).
2. **Target and collaborator module docs (§1.4)**: the `docs/<subsystem>/` manual
   entry for the target plus upstream, downstream, and related facilities,
   followed by file git history (§1.8).
3. **`_origo_local/README.md` when `_origo_local/` is present** — untracked
   single-book handoff buffer; protocol in [docs/META.md](docs/META.md).

Read procedure docs **on demand** when the task touches their scope:

| Task scope | Required authority |
|------------|--------------------|
| Authoring/updating docs, commit messages, branch naming, SDK bootstrap, or `_origo_local/` | [docs/META.md](docs/META.md) |
| Writing/updating tests, layered test checks (`check.sh`), test doubles, or `InternalsVisibleTo` | [docs/Origo.Core.Tests/META-TEST.md](docs/Origo.Core.Tests/META-TEST.md) |
| Editing `CHANGELOG.md`, version stamps, or cutting a release | [docs/release-process.md](docs/release-process.md) |
| Opening, editing, reviewing, or merging a PR (incl. `pr-body-lint`) | [docs/review-process.md](docs/review-process.md) and [PULL_REQUEST_TEMPLATE.md](PULL_REQUEST_TEMPLATE.md) |
| Building gameplay or sample demos on Origo shell contracts | [docs/usage/agent-reference.md](docs/usage/agent-reference.md), [docs/generated/contract-api.md](docs/generated/contract-api.md), and `samples/<Demo>/Origo.<Demo>/Docs/` |

## 1. Core Principles

### 1.1 Fail-fast

- Throw when an interface contract is violated. Silent degradation and fallback are forbidden.
- Save/load must strictly validate integrity; fail explicitly instead of accepting a half-initialized state.
- Do not swallow exceptions, stuff defaults, or add defensive fallbacks just to get something running.

### 1.2 Early Development — No Backward-Compatibility Burden

Origo is pre-1.0 and does not carry compatibility shims or deprecation layers.

- **Forbidden**: compatibility shims, deprecation layers, dual-track APIs, migration shells, evolution traces, dead code, and markers such as `since v0.x`, `legacy`, or `new`.
- Make a clean breaking change and bring code plus docs to the current correct state. Record breaking changes per §4, prefixed with `BREAKING:`.
- **Forbidden**: public/internal members added solely for test convenience. Production code is written as if tests do not exist; tests use `InternalsVisibleTo`, reflection, or `Origo.TestSupport`.

### 1.3 Simplicity Over Redundancy — Actively Prune Waste

Simplicity beats redundancy across code, tests, docs, scripts, and process.

- **Single source of truth**: every rule, manifest, inventory, or abstraction has one authoritative home; never mirror prose, tables, scripts, or interfaces across files.
- **Prune continuously**: whenever a change makes a helper, wrapper, interface, doc section, test double, or CI step redundant, obsolete, or costlier than its value, delete it in the same change.
- **Minimum necessary indirection**: do not add pass-through wrappers, single-implementation internal interfaces, or multi-layer property bags without a real architectural boundary (e.g., Shell/Kernel isolation).
- **High-signal gates over ceremony**: keep automated invariants that catch real bugs (build, tests, coverage, API baseline, security); delete brittle mirror tests and low-ROI bookkeeping.

### 1.4 Full-Chain Understanding — Eliminating False-Positive Tech Debt Fixes

> Most frequently violated and most costly.

Before modifying source, read the docs and code of its **upstream, downstream,
and related facilities** to understand the collaboration contracts.

- A module can be correct only with its collaborators; apparent redundancy or under-exposure is sometimes deliberate cross-module design (e.g. Shell/Kernel isolation).
- Confirm suspected defects in module docs or git history (§1.8). If unclear, ask the maintainer — do not change on speculation.
- Do not record deliberate cross-module designs as `Fixed` in `CHANGELOG.md`.

### 1.5 Single Access Path — Eliminating Backdoors

- A capability exposed by a dedicated interface (e.g. `ISessionRun.RequestKillEntity`) must have alternative paths sealed (`internal`).
- **Forbidden**: hand-stitching low-level operations to bypass orchestrated side effects (validation, hooks, state transitions, resource lifecycle).
- If a backdoor comes from an object that should not have the capability, ask the maintainer before altering cross-module boundaries.

### 1.6 Consistent Code Format — Local Equals CI

- All C# must pass `dotnet format --verify-no-changes --severity info`; `scripts/bash/format.sh` runs analyzer dead-code checks. Do not disable `.editorconfig` rules to bypass the gate.
- Private-field `_camelCase` naming is enforced by architecture tests across the test projects; test projects use flat namespaces (`Origo.Core.Tests`, etc.).

### 1.7 English Documentation & XML Comments

- `docs/` is an English manual focused on architectural boundaries, collaboration contracts, and `Why / Why not` design decisions. `docs/generated/contract-api.md` owns public shell signatures and C# source owns test inventories — never duplicate them in hand-written tables.
- Every `public`/`protected` type/member has an English `<summary>` (or `<inheritdoc />`). Non-English XML comments on public API are defects.
- Demo playtest/balance docs live under `samples/<Demo>/Origo.<Demo>/Docs/`, not `docs/`.

### 1.8 Git History Awareness

- Before fixing/extending a file, read `git log --follow -p <file>` plus collaborators. Do not re-fix churn regions on the same reasoning without pinning intent with a regression test.
- Review the final diff before committing; keep it minimal and intentional.

### 1.9 Dependency Updates & Environment Bootstrap

- Version-coupled packages (`xunit.v3`*, `Microsoft.CodeAnalysis.*` with `global.json`) move together per `.github/dependabot.yml`.
- `global.json` is authoritative; never downgrade it. Use `bash scripts/bash/install-dotnet.sh` and `scripts/bash/download-godot.sh` (details in [docs/META.md](docs/META.md#environment-bootstrap)).

## 2. Development Loop (Mandatory Order)

1. **Branch & develop source** — work on a valid branch (`bash scripts/bash/work-identity.sh new ...` / `validate`); satisfy §0/§1 and prune any newly redundant code/docs (§1.3).
2. **Extend/adapt tests** — behavior tests for new public API; red-first real-path regression for bug fixes (§3); sync behavior-change tests.
3. **Iterate with tests** — `bash scripts/bash/check.sh quick` or `affected`; before commit run `bash scripts/bash/test.sh`.
4. **Changelog alignment** — update `CHANGELOG.md` `[Unreleased]` for user-observable changes per §4.
5. **Documentation** — update affected English docs, and run `bash scripts/bash/api-inventory.sh generate` + `bash scripts/bash/docs.sh generate` when shell APIs change (§4).
6. **Commit** — source, tests, Changelog, and docs together.
7. **Post-commit verification** — choose verification depth based on change scope and confidence: run targeted checks (`bash scripts/bash/check.sh affected`, `scripts/bash/format.sh`, `scripts/bash/api-inventory.sh`, `scripts/bash/lint-scripts.sh`, `scripts/bash/godot-test.sh`, or affected test suites) for routine PRs, or full `bash scripts/bash/ci.sh` (lint-scripts → format → API baseline → test → benchmark → Godot → package consumer smoke) for cross-cutting changes and before cutting a release. Fix/amend, then rerun.
8. **Commit & PR lint** — run `bash scripts/bash/lint-commits.sh` (repeated by `.githooks/pre-push`). Before running `gh pr create` or `gh pr edit`, follow [docs/review-process.md §1.1](docs/review-process.md#11-pr-title--body-lint-rules-pr-body-lint) and [PULL_REQUEST_TEMPLATE.md](PULL_REQUEST_TEMPLATE.md), and verify locally with `bash scripts/bash/lint-pr-body.sh --title "<title>" --body-file <file>` (Conventional Commit title ≤ 64 chars with no trailing `.`, every non-exempt body line ≤ 72 chars).

State any inapplicable step in the commit message. **Partial completion is forbidden.**

### Action → Local Gate Quick Reference

Run the matching local gate **before** the remote action:

| Trigger / Action | Mandatory local gate command | Authority |
|------------------|------------------------------|-----------|
| Create or validate a work branch | `bash scripts/bash/work-identity.sh new ...` / `validate` | [META §Branch](docs/META.md#branch-and-worktree-naming) |
| Iterate on C# code / tests | `bash scripts/bash/check.sh quick` or `affected`, then `bash scripts/bash/test.sh` | [META-TEST §7](docs/Origo.Core.Tests/META-TEST.md#7-layered-test-checks-checksh) |
| Format & dead-code check | `bash scripts/bash/format.sh` | §1.6 |
| Change public shell API | `bash scripts/bash/api-inventory.sh generate` && `bash scripts/bash/docs.sh generate` | §4 |
| Edit docs, links, scripts, or workflows | `bash scripts/bash/docs.sh check` && `bash scripts/bash/lint-scripts.sh` | [META](docs/META.md) |
| Before `git push` | `bash scripts/bash/lint-commits.sh` | [META §Commit](docs/META.md#git-commit-message-format) |
| Before `gh pr create` / `gh pr edit` | `bash scripts/bash/lint-pr-body.sh --title "<title>" --body-file <file>` | [review-process §1.1](docs/review-process.md#11-pr-title--body-lint-rules-pr-body-lint) |
| Cross-cutting change or pre-release | `bash scripts/bash/ci.sh` (+ `bash scripts/bash/release-check.sh x.y.z`) | [release-process](docs/release-process.md) |

## 3. Test Requirements

- **New public API**: behavior tests. **Bug fix**: red-first real-path regression test (see [META-TEST.md](docs/Origo.Core.Tests/META-TEST.md)). **Behavior change**: update existing tests. **Refactoring**: existing tests pass.
- Coverlet enforces ≥ 90% minimum line coverage per assembly across all measured projects pinned in `scripts/bash/test.sh` (which also runs sample tests). `scripts/bash/godot-test.sh` runs Godot integration tests and demo headless smokes.

## 4. Changelog & Documentation Alignment

- **Changelog** (full rules in [docs/release-process.md](docs/release-process.md)): user-observable framework changes go under `CHANGELOG.md` `[Unreleased]`; prefix breaking changes with `BREAKING:`; omit repository-only tooling/docs/CI churn and per-PR sample tweaks.
- **Docs** (full rules in [docs/META.md](docs/META.md)): when public shell APIs change, run `bash scripts/bash/api-inventory.sh generate` and `bash scripts/bash/docs.sh generate`. Update `docs/` when boundaries, contracts, workflows, or `Why / Why not` decisions change.

## 5. Document Index

- Manual & API: [Manual](docs/README.md), [usage](docs/usage/README.md), [generated API](docs/generated/contract-api.md), [shell-kernel boundary](docs/architecture/shell-kernel-boundary.md).
- Process & tests: [META](docs/META.md), [release process](docs/release-process.md), [review process](docs/review-process.md), [META-TEST](docs/Origo.Core.Tests/META-TEST.md).
- Agent skills: [issue-tracker.md](docs/agents/issue-tracker.md), [triage-labels.md](docs/agents/triage-labels.md), [domain.md](docs/agents/domain.md).
