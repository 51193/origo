# Origo Review, Audit, and Pull Request Process

> Detailed procedure for review rounds, blind audits, and PR merges.
> Core rules live in [AGENTS.md](../AGENTS.md); issue labels live in
> [docs/agents/triage-labels.md](agents/triage-labels.md).

## 1. PR Scope & Hygiene

- Every pull request should carry one cohesive module or behavior. Multi-module
  changes are allowed when a contract/refactoring spans callers end-to-end;
  state why in the PR body.
- Keep PR titles and bodies compliant with Conventional Commits and the
  72-character line limit (`scripts/python/lint-pr-body.py`), because GitHub
  squash-merge uses them as the final commit message.
- Keep PR bodies focused on technical scope, behavior changes, and
  verification — never paste raw agent dialogue or internal review-round
  bookkeeping into public PR descriptions.
- Disclose AI agent assistance in the PR body.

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

1. Run local verification proportionate to the change scope and confidence:
   targeted checks (`scripts/bash/check.sh affected`, `scripts/bash/format.sh`,
   `scripts/bash/api-inventory.sh`, and affected test suites) for routine PRs,
   or full `bash scripts/bash/ci.sh` for cross-cutting changes and before any
   release.
2. Run `bash scripts/bash/lint-commits.sh` to verify commit subjects/bodies.
3. Wait for all required GitHub Actions checks (`bash-lint`,
   `bash-build-and-test`, `godot-integration-tests`, `pr-body-lint`, `CodeQL`)
   to pass before squash-merging and deleting the branch. Routine PRs run the
   lightweight Linux CI tier (lint, format, API baseline, full tests + ≥ 90%
   coverage, and Godot headless integration); pushes to `main` and manual
   dispatches run the full cross-platform CI matrix (adding Windows,
   benchmarks with cross-machine 0 B allocation gates, and package consumer
   smoke), and the Release workflow runs the complete release verification
   suite on Ubuntu.

## 4. Deferred Findings

Never use PR descriptions as a backlog. Track deferred P2/P3 items as GitHub
Issues using [docs/agents/issue-tracker.md](agents/issue-tracker.md) and
[docs/agents/triage-labels.md](agents/triage-labels.md).
