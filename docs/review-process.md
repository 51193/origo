# Origo Review, Audit, and Pull Request Process

> [↑ Back to Origo Manual](README.md)

> Detailed procedure for review rounds, blind audits, and PR merges.
> Core rules live in [AGENTS.md](../AGENTS.md); issue labels live in
> [docs/agents/triage-labels.md](agents/triage-labels.md).

## 1. PR Scope, Thematic Batching & Hygiene

- **Cohesive thematic PRs**: group closely related fixes, refactors, or
  features into one dedicated branch (`<type>/<creator>/<MMDD>/<purpose>`)
  and one pull request rather than mixing unrelated subsystems into a
  mega-PR or splitting trivial siblings across dozens of micro-PRs.
  Multi-module changes are allowed when a contract or refactoring spans
  callers end-to-end; state why in the PR body.
- **Sequential merge cadence for multi-PR campaigns**: when addressing
  multiple themes (such as a codebase audit or multi-stage remediation),
  deliver them **one PR at a time** — complete implementation, tests,
  review, blind review, and full CI on the current PR and squash-merge it
  into `main` before branching the next theme from the updated `main`.
- **Iterative audit–remediation loop**: after all planned thematic PRs
  are merged, run a fresh re-audit against updated `main`. If new
  concrete defects are found, open follow-up thematic PR(s) and repeat
  until a re-audit finds no new P1/P2 defects.
- **Defer architectural & trade-off decisions**: do not silently commit
  unapproved breaking Shell API changes, policy shifts, or behavioral
  trade-offs during a remediation campaign. Record every such decision
  (options, impact, and trade-offs) in a single consolidated list and
  present it to the maintainer for explicit approval.
- Keep PR bodies focused on technical scope, behavior changes, and
  verification — never paste raw agent dialogue, internal review-round
  bookkeeping, or internal priority/phase labels (`P0`, `P1`, `Phase 1`)
  into public PR descriptions.
- Disclose AI agent assistance in the PR body.

### 1.1 PR Title & Body Lint Rules (`pr-body-lint`)

GitHub squash-merge turns the PR title into the final commit subject
(appending ` (#<number>)`) and the PR body into the commit body. CI
enforces these rules on every PR via `scripts/python/lint-pr-body.py`
(always loaded from `origin/main`):

- **Title format**: Conventional Commit subject matching
  `^(feat|fix|docs|style|refactor|perf|test|build|ci|chore|revert)(\([^)]*\))?!?: .+`.
- **Title length**: `len("<title> (#<number>)") <= 72`. Reserve at least
  7–8 characters for ` (#<number>)` — keep the PR title itself
  **≤ 64 characters**.
- **No trailing period**: neither the title nor the rendered subject may
  end with `.`.
- **Body line length**: every non-exempt line (including leading spaces
  and Markdown bullets/headings) must have **`len(line) <= 72`**.
- **Body exemptions**: only blank lines, lines inside fenced code blocks
  (`` ``` ``), Markdown table rows starting with `|`, and lines whose
  trimmed text starts with `http://` or `https://` are exempt from the
  72-character check. Prose or bullet lines containing inline links or
  backticks are **not** exempt.
- **Verify locally before opening/editing a PR**: draft the PR body using
  [PULL_REQUEST_TEMPLATE.md](../PULL_REQUEST_TEMPLATE.md) and run
  `bash scripts/bash/lint-pr-body.sh --title "<title>" --body-file <file>`
  before `gh pr create` or `gh pr edit` so `pr-body-lint` passes on the
  first push.

## 2. Severity Levels & Independent Blind Audit

- **P1 (Blocker)**: data loss, corruption, crash, security/isolation breach,
  broken public contract, or CI gate failure. Must be fixed before merge.
- **P2 (Important)**: logic bug, race/reentrancy defect, missing validation, or
  significant maintenance hazard. Fix in the PR or file a tracked GitHub issue
  per [triage-labels.md](agents/triage-labels.md).
- **P3 (Minor)**: clarity, naming, or non-blocking polish.

When a PR fixes P1/P2 security, data-integrity, or public-contract issues, run
an independent blind review (fresh context, diff + surrounding collaborators)
before merging. Formatting-only amends or clean rebases onto `main` do not
require repeating a full blind audit unless conflict resolution altered logic.

## 3. Verification Before Merge

1. Run local verification proportionate to the change scope and confidence per
   [AGENTS.md — Development Loop](../AGENTS.md#2-development-loop-mandatory-order)
   (including `scripts/bash/lint-scripts.sh` for docs/scripts/branch validation
   and `scripts/bash/godot-test.sh` when Godot integration is affected).
2. Run `bash scripts/bash/lint-commits.sh` to verify commit subjects/bodies,
   and run `bash scripts/bash/lint-pr-body.sh --title "<title>" --body-file <file>`
   before opening or editing the PR.
3. Wait for all required GitHub Actions checks (`bash-lint`,
   `bash-build-and-test`, `godot-integration-tests`, `pr-body-lint`, and
   CodeQL `analyze`) to pass before squash-merging and deleting the branch.
   Routine PRs run the lightweight Linux CI tier (lint, format, API baseline,
   full tests + ≥ 90% coverage, and Godot headless integration); pushes to
   `main` and manual dispatches run the full cross-platform CI matrix (adding
   Windows, benchmarks with cross-machine 0 B allocation gates, and package
   consumer smoke), and the Release workflow runs the complete release
   verification suite on Ubuntu.

## 4. Deferred Findings

Never use PR descriptions as a backlog. Track deferred P2/P3 items as GitHub
Issues using [docs/agents/issue-tracker.md](agents/issue-tracker.md) and the
state/category labels in [docs/agents/triage-labels.md](agents/triage-labels.md)
(`bug` for incorrect behavior; `tech-debt` for confirmed pre-existing findings
whose behavior is correct but whose remediation costs more than its return).
