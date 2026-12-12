# Documentation Maintenance Meta-Instructions

> [↑ Back to Origo Manual](README.md)

> **⚠️ Mandatory Development Loop: every change must close the mandatory ordered loop owned by [AGENTS.md — Development Loop](../AGENTS.md#2-development-loop-mandatory-order); do not skip or rearrange its steps. Before modifying source code, read the documentation of its upstream, downstream, and related facilities. Never misdiagnose cross-module collaborative design as defects.**

## Documentation Positioning

`docs/` is the Origo framework's architecture, rationale, and usage manual, maintained alongside the source code in the same repository. Its goal is to preserve **contracts, boundaries, and `Why / Why not` design intent** that cannot be inferred from a single source file, while delegating compilable signatures and method-level test inventories to machine-checked sources of truth:

- **Public shell signatures**: generated from `tools/ApiInventoryTool/shell-api-baseline.json` into [contract-api.md](generated/contract-api.md) (`bash scripts/bash/docs.sh generate`) and backed by XML `<summary>` comments enforced by `ApiDocumentationGuardrailTests`.
- **Exported type ownership**: verified against `Assembly.GetExportedTypes()` in [shell-api-classification.md](architecture/shell-api-classification.md).
- **Per-method test inventories**: owned directly by `[Fact]` / `[Theory]` methods in `*.Tests/*.cs` (plus the count-checked class table in `docs/Origo.GodotAdapter.Integration.Tests/README.md`).

Do not duplicate full public signature tables or per-`[Fact]` test method tables into hand-written Markdown where they can silently drift.

## Bounded Shell Compatibility Exception

`Origo.Core`, `Origo.Core.Contracts`, `Origo.GodotAdapter`, and `Origo.ConsoleBridge` are 0.1.x shell packages that promise source/behavior compatibility, except for maintainer-approved pre-1.0 breaking changes recorded in `tools/ApiInventoryTool/shell-api-approved-breaks.json`; the kernel implementation assembly shipped inside `Origo.Core` and nightly builds make no consumer compatibility promise. The exception covers only shell contracts, kernel-shell ports, and compatibility tests; it never relaxes fail-fast, single-access-path, or architectural isolation rules. See [shell-kernel-boundary](architecture/shell-kernel-boundary.md), [shell-api-baseline](architecture/shell-api-baseline.md), and [release-process](release-process.md).

## Framework vs Sample Demo Documentation

`docs/` is the framework manual. A playable sample demo keeps a separate documentation set under `samples/<Demo>/Docs/`:

- **Framework docs** (`docs/`) describe architecture, subsystem contracts, `Why / Why not` design decisions, consumer usage, test infrastructure, and release/review processes.
- **Sample demo docs** (`samples/<Demo>/Docs/`) describe the game as a design artifact (**Problem → Thinking → Decision → Result**): player experience, playtest methods, balance decisions, representative player strategies, and archived baselines.
- `docs/` may link to a sample's docs, but must not absorb its design prose, playtest records, or balance baselines. A sample-only change updates `samples/<Demo>/Docs/`, not `docs/`.

## Writing Principles

### Subsystem-First Organization (Not 1:1 Directory Wrappers)

1. **Subsystem entry** (`docs/<Package>/<Subsystem>/README.md`): describes subsystem responsibility, collaboration boundaries, ordering/lifecycle/rollback invariants, key types/files where helpful for orientation, and `Why / Why not` design decisions.
2. **Compact or single-child subdirectories**: fold single-file or passthrough subdirectories into their owning subsystem or package `README.md` rather than creating thin 15-line wrapper files with no independent design rationale.
3. **Package root** (`docs/<Package>/README.md`): subsystem map, direct package-level contracts, and assembly/dependency constraints.
4. **Top level** (`docs/README.md`): audience paths and complete module/usage/process index.

### Link and Style Conventions

- Every manual entry begins with a parent navigation link (`[↑ Back to Xxx](path)`), links to its child entries (when it owns sub-entries), and may include horizontal cross-links (`[↔ Xxx](path)`). Leaf entries may repeat the parent link at the end.
- **No orphan documents**: every file under `docs/` is reachable from `docs/README.md` and validated by `scripts/bash/docs.sh check`.
- **Uncertain design decisions must be escalated to the maintainer; do not fabricate rationale.**
- **No evolution markers**: documentation describes current state only. Never write `"new"`, `"legacy"`, `"deprecated"`, `"since v0.x"`, or pre-implementation future-tense phase plans for already-shipped features.
- **No brittle implementation metrics**: do not record source line counts, approximate file sizes, or unverified test counts in prose. Keep exact counts only when contractual and machine-checked (such as `IntegrationTestRunner._minimumTestCount` in `validate_counts()`).

### English Documentation Mechanism

English documentation is the single maintained language for `docs/`. Every narrative file is hand-authored in English; the only generated file is [docs/generated/contract-api.md](generated/contract-api.md), produced from `tools/ApiInventoryTool/shell-api-baseline.json` and checked by `.githooks/pre-commit` and CI.

## Documentation Rules

### Situations Requiring Documentation Update

1. **Public shell API addition, removal, or signature change** → regenerate the API baseline (`bash scripts/bash/api-inventory.sh generate`), update [shell-api-classification.md](architecture/shell-api-classification.md) if exported types changed, regenerate [contract-api.md](generated/contract-api.md) (`bash scripts/bash/docs.sh generate`), and update affected usage/design prose.
2. **Subsystem addition, removal, rename, or inter-module dependency change** → update the affected package/subsystem `README.md` and cross-links.
3. **Design decision, lifecycle/ordering invariant, or collaboration contract change** → update the `Design Decisions` or contract section of the owning subsystem entry (or `docs/architecture/`).
4. **Config key, host option, or console command change** → update the relevant subsystem entry and `docs/usage/`.
5. **Test harness, support double, coverage exclusion/threshold, `InternalsVisibleTo` rule, or Godot `IntegrationTestRunner` class count change** → update `docs/Origo.*.Tests/README.md`, `META-TEST.md`, `docs/Origo.TestSupport/README.md`, or `docs/benchmarks/README.md`.
6. **Sample demo gameplay, content, playtest, or player-model change** → update `samples/<Demo>/Docs/` and refresh its archived baseline.
7. **Process or meta-rule change** → [AGENTS.md](../AGENTS.md) wins on conflict; update `AGENTS.md`, this file, [release-process.md](release-process.md), or [review-process.md](review-process.md) together without hard-coding `AGENTS.md` section numbers here.

### Situations NOT Requiring Documentation Update

- Internal implementation changes, helper extractions/renames, or performance optimizations that do not alter subsystem responsibilities, documented file/port maps, behavioral contracts, or design decisions.
- Adding, renaming, or deleting xUnit `[Fact]` / `[Theory]` test methods when test harnesses, coverage boundaries, and `InternalsVisibleTo` rules remain unchanged.

## Git Commit Message Format

All non-merge commits must follow Conventional Commits. Merge commits are exempt because Git/GitHub generates their subjects and bodies; `scripts/bash/lint-commits.sh` lints only non-merge commits. Enable repository hooks once per clone with `git config core.hooksPath .githooks`; `.githooks/pre-push` runs `scripts/bash/lint-commits.sh` across every branch range being pushed (valid type, ≤ 72-character subject, no trailing period, and body lines ≤ 72 characters). Dependabot-authored commits are skipped because Dependabot supports only the `.github/dependabot.yml` `chore(deps)` prefix and generates body lines exceeding 72 characters; human-authored commits in the same branch remain checked.

GitHub squash merge uses the pull-request title and body as the commit message. The `pr-body-lint` CI workflow runs `scripts/python/lint-pr-body.py` from `origin/main` on pull-request events to enforce a Conventional Commit title (allowing GitHub's ` (#number)` suffix) and ≤ 72-character prose lines (excluding fenced code blocks, table rows, and single-URL lines).

### Basic Format

```text
type: short description

Detailed paragraphs explaining **what** was changed and **why**, not
implementation details (the code diff already shows "how").

Multi-line body: each line no more than 72 characters, blank lines
between paragraphs.
```

### Types

| Type | Usage |
|------|-------|
| `feat` | New feature (user-facing or for downstream library consumers) |
| `fix` | Bug fix |
| `refactor` | Code restructuring that does not change external behavior |
| `perf` | Performance optimization |
| `docs` | Documentation-only changes |
| `test` | Test-only additions or modifications |
| `chore` | Build, dependencies, version bumps, and other maintenance changes |
| `build` | Build-system or external dependency changes |
| `ci` | CI configuration or CI script changes |
| `style` | Formatting/style changes that do not affect code meaning |
| `revert` | Revert a previous commit |

### Subject, Body, and Forbidden Practices

- **Subject**: English imperative mood (`add`, `fix`, `remove`, `extract`), lowercase start, single line ≤ 72 characters, no trailing period, external/contract focus rather than internal mechanics.
- **Body** (required when multi-paragraph, optional for trivial one-line fixes): explain **why** and **user/contributor impact**; place `BREAKING CHANGE:` paragraphs near the end and `Closes #xxx` / `Refs #xxx` on the final line.
- **Forbidden**: missing type prefix, empty or noise messages (`update`, `fix bug`, `wip`), diff-level implementation narration ("changed parameter A to B"), out-of-scope future plans, internal priority/phase markers (`P0`, `P1`, `Phase 1`), or unedited intermediate commit logs in squash merges.

## Branch and Worktree Naming

Work branches use `<type>/<creator>/<MMDD>/<purpose>`; sibling worktrees use `<repo>--<type>--<creator>--<MMDD>--<purpose>`. Creator and purpose are lowercase without meaningless numeric suffixes. `main`, `master`, `dependabot/**`, tags, and fork PR branches in CI are exempt; `codex/**` and `deepseek/**` are not. Validate or create via `bash scripts/bash/work-identity.sh validate` / `new` (creator resolves from `--creator`, local `origo.githubUser`, or `gh api user`).

## Pull Requests and Review Units

Pull-request scope, blind audit, remediation, evidence, and merge rules are owned by [review-process.md](review-process.md). PR titles and squash bodies follow §Git Commit Message Format above.

## Layered Test Checks

Use `bash scripts/bash/check.sh` (or `scripts/powershell/check.ps1`) in `plan`, `quick`, `affected`, or `full` mode:

- **`quick`**: requires explicit `--project` and `--filter` (excluding `Benchmark`), disables Coverlet (`-p:CollectCoverage=false`), reports `coverage: not-measured`, and fails explicitly if `0` tests execute.
- **`affected`**: computes reverse dependency closure over the MSBuild-evaluated project graph (including analyzer/source-generator edges) plus shared impact contracts (`Directory.Build.props`, `global.json`, `Origo.sln`, `.editorconfig`, `AGENTS.md`, `scripts/`, `.github/`, and Godot assets), running full non-Benchmark suites with their ≥ 90% Coverlet gates.
- **`full`**: runs `ci.sh` / `ci.ps1` followed by commit lint. Unknown paths, empty selections, stale plan fingerprints, and `docs/` changes stop and require `full`.

## Directory Structure Conventions

```text
docs/                                     # Framework manual root
├── README.md                          # Top-level English index
├── META.md                            # Documentation, commit, bootstrap, and buffer rules
├── release-process.md                    # Formal releases, snapshots, and Changelog rules
├── review-process.md                     # Review rounds, blind audit, PR units, merge rules
├── generated/                            # Committed Roslyn-generated shell API reference
├── usage/                                # Consumer task guides and package-adoption reference
├── architecture/                         # Architecture overview, boundaries, and decision records
├── agents/                               # External engineering-skill configuration files
├── benchmarks/                           # Performance baselines, baseline.json, and methodology
├── Origo.Core.Contracts/                 # Subsystem design docs for stable contracts
├── Origo.Core.Kernel/                    # Subsystem design docs for kernel implementations
├── Origo.Core/                           # Subsystem design docs for consumer shell helpers
├── Origo.GodotAdapter/                   # Subsystem design docs for the Godot 4 adapter
├── Origo.ConsoleBridge/                  # Loopback TCP console bridge design doc
├── Origo.SourceGeneration/               # Incremental generator design and pipeline analysis
├── Origo.TestSupport/                    # Consolidated test-support infrastructure and rationale
└── Origo.*.Tests/                        # Per-project test strategy, coverage boundaries, and META-TEST
```

Playable consumer demos and their local analysis/logic suites live under `samples/` (with game design/playtest docs under `samples/<Demo>/Docs/`); internal repository verification tools (`ApiInventoryTool` and package-consumer fixtures) live under `tools/`.

## Environment Bootstrap

- `scripts/bash/test.sh` assigns its test host a private writable `XDG_RUNTIME_DIR` so Coverlet's unload mutex never crashes with `IOException` on sandboxes where `/run/user/<id>` is read-only.

Configure the machine to match the repository — never downgrade or edit `global.json`:

1. `global.json` is the single authority for the required .NET SDK feature band.
2. Run `bash scripts/bash/install-dotnet.sh` (or `scripts/powershell/install-dotnet.ps1` on Windows). It installs and validates the pinned SDK (`DOTNET_INSTALL_DIR` wins, an existing repo-local `.dotnet/` is refreshed, otherwise `$HOME/.dotnet` is used, falling back to `.dotnet/` with the tracked `./dotnet` wrapper when `$HOME/.dotnet` is read-only).
3. Repository scripts source `scripts/bash/dotnet-env.sh` to select and validate that SDK against `global.json` before running commands. Do not substitute ad-hoc `PATH` / `DOTNET_ROOT` / `NUGET_PACKAGES` shell exports.
4. `scripts/bash/download-godot.sh` (and `download-godot.ps1`) parses `Godot.NET.Sdk` from `Origo.GodotAdapter/Origo.GodotAdapter.csproj` and caches the matching engine binary under `.godot_binary/`.

Scripts are grouped by language under `scripts/bash/`, `scripts/powershell/`, and `scripts/python/`; the Bash and PowerShell suites implement the same development gate sequence without invoking each other (verified by `scripts/bash/test-dev-suite.sh`). See [scripts/README.md](../scripts/README.md) and [Windows Development](usage/windows-development.md).

## Local Agent Work Buffer

`_origo_local/` is a git-ignored single-book work buffer for findings and handoffs that cannot be finished immediately. Root `README.md` is the live index/status holder; numbered chapters belong to the same work item.

- **Status**: `inbox`, `in-progress`, `blocked`, `done`, or `superseded`; record owner, date, and baseline commit.
- **Producer**: include problem evidence, official docs, upstream/downstream collaborators, related tests, relevant git history, scope/acceptance criteria, commands run, and known unknowns. Do not dump raw chat transcripts.
- **Consumer**: claim only after re-reading full chain context and revalidating baseline assumptions; set `in-progress` and record owner/branch or new baseline commit; never delete or rewrite another agent's `in-progress` work.
- **Closeout**: only after the full AGENTS development loop passes; record the final commit and durable documentation location. Never delete or mark `done` an unverified, partially implemented, or uncommitted item; leave an exact handoff instead (worktree state, changed files, commands run, failures, next action).
- **Constraints**: never `git add` or commit `_origo_local/`; never store secrets; mark stale items `superseded` with a replacement pointer; migrate durable conclusions into `docs/`, tests, or `CHANGELOG.md`.

## Manual Version and Generation

The manual references `<Version>` in `Directory.Build.props` rather than copying version literals (`scripts/bash/verify-release.sh` verifies the build stamps).

Public shell signatures in `docs/generated/contract-api.md` are generated locally from `tools/ApiInventoryTool/shell-api-baseline.json` and committed:

```bash
bash scripts/bash/docs.sh generate
bash scripts/bash/docs.sh check
```

`docs.sh check` (and `scripts/powershell/docs.ps1 check`) validates generated freshness, Markdown link targets and local heading anchors across root Markdown files, `docs/`, `scripts/README.md`, and `.github/`, orphan-document reachability from `docs/README.md`, contractual counts (`validate_counts()`), and summary-doc anti-brittle patterns (`SUMMARY_DOCS`). `.githooks/pre-commit` checks both staged generated artifacts and the worktree; `scripts/bash/test-docs.sh` runs `docs_generate_test.py` plus `docs.sh check` in the normal lint gate.

When extending generated or checked documentation in `scripts/python/docs_generate.py`:
- Register new generated pages in `GENERATED_ARTIFACTS` and document them in `docs/generated/README.md`.
- Add new top-level summary pages to `SUMMARY_DOCS`, and add new contractual counts to `validate_counts()` with an explicit code source of truth rather than free-floating prose numbers.
- Cover new generator or validator behavior in `scripts/python/docs_generate_test.py`. Change the generator/validator and source of truth in the same commit; a generated page is never the source of truth.

---
[↑ Back to Origo Manual](README.md)
