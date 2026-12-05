# Release & Changelog Process

> [↑ Back to Origo Manual](README.en.md)

This file is the detailed authority for Origo **version snapshots, formal releases,
and Changelog rules**. [AGENTS.md](../AGENTS.md) remains the mandatory gate and
routing document; if a hard gate conflicts with this file, AGENTS.md wins and
this file must be corrected. The development loop is in AGENTS.md's Development
Loop section; documentation maintenance rules are in [META.en.md](META.en.md),
and pull-request units and review rules are in
[review-process.en.md](review-process.en.md).

## Changelog Conventions

`CHANGELOG.md` follows [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/)
and [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

The Changelog records changes that a package consumer, game code, saved data, or
a released artifact consumer can observe. Published release status (pre-release
or Latest), artifact names/sets, and artifact contents are user-observable and
stay in this Changelog. Repository-only maintenance changes (CI workflow
mechanics, scripts, provenance/validators/preflight checks that do not change the
published result, documentation generation, and contributor workflow) are
recorded in [maintenance-log.en.md](maintenance-log.en.md); they do not belong
in the Changelog even when they are large or breaking for contributors. The
maintenance log is rolling: release preparation does not clear, tag, or archive
it.

| Category | Meaning |
|----------|---------|
| `Added` | New features |
| `Changed` | Changes to existing behavior |
| `Deprecated` | Features that will be removed |
| `Removed` | Removed features |
| `Fixed` | Bug fixes |
| `Security` | Security improvements |

**Breaking changes do not get a separate category**: for user-observable
changes, classify them under `Changed` (behavior change) or `Removed` (API
removal), prefix the entry with `BREAKING:`, and document the migration path in
the body; the approved-break entry records the same migration as `replacement`
or `none` with the release that carries the break. A `none` entry also links to
a family waiver in `tools/ApiInventoryTool/shell-api-waivers.json` with the
owner, approver, date, merge tip, release, no-consumer evidence, exact lines,
and revisit point. Contributor-only breaking changes go to the maintenance log with the
same `BREAKING:` prefix.

### Baseline and Versions

- The baseline is the **last formal release tag** (for example `v0.1.0`), not a
  nightly tag.
- Identifiers such as `-nightly`, `-alpha`, or `-preview` are snapshot labels,
  not semantic versions. Those changes stay in `[Unreleased]`; only an unsuffixed
  formal version creates a `## [x.y.z] - YYYY-MM-DD` block.
- Do not record intra-version back-and-forth (added then removed, introduced then
  fixed). Record only the final state.
- Describe user-visible behavior impact, not internal implementation details; do
  not mis-record deliberate cross-module designs as `Fixed`.

### Source Version Model

- `main` carries the **next development baseline**, for example `0.1.1-dev`
  with `AssemblyVersion` / `FileVersion` `0.1.1.0`. It never carries the release
  version.
- A release tag carries the exact release version. The Release workflow rewrites
  `Directory.Build.props` from the tag in a metadata-only commit, moves **only
  the tag** to that commit, and leaves `main` untouched. The commit is not on
  `main`; its parent is the main commit the release was cut from.
- `docs/README.en.md` refers to `Directory.Build.props` instead of copying the
  version, so documentation cannot drift from the build stamp.
- The development baseline must be newer than the latest formal release before
  a weekly snapshot runs; the weekly workflow fails explicitly instead of
  publishing a snapshot that sorts below an existing release.

### Writing Process

1. Find the last formal release tag.
2. Compare that tag with the current HEAD.
3. Filter out intra-version churn and repository-only maintenance changes;
   route the latter to `docs/maintenance-log.en.md`.
4. Categorize significant user-visible changes and write them into the matching
   categories under `[Unreleased]`; do not describe internal implementation
   details that no consumer can observe.

## Weekly Snapshot Builds

- The scheduled run is every Monday at **02:30 UTC** and covers the **week that
  just ended**: `[previous Monday 00:00, current Monday 00:00) UTC`. The run
  only starts from `main` and stamps/tags the last first-parent commit inside
  that window;
  commits made after the cutoff are not included even when they have landed
  before the scheduled run starts.
- `workflow_dispatch` can snapshot the current partial week on demand.
- Snapshot tags look like `v<base>-nightly.YYYYMMDD`, where `<base>` is derived
  from the development `<Version>` in `Directory.Build.props`.
- A publish rewrites `<Version>` to the snapshot version and derives
  `AssemblyVersion` / `FileVersion` from its numeric base, commits the stamps in
  the runner checkout, tags that commit, and pushes **only the tag**; it then
  starts the Release workflow with `gh workflow run release.yml -f tag=<tag>`.
  The tagged commit already carries the snapshot version stamps, so the release
  pipeline finds nothing to rewrite and never creates a release commit. A
  snapshot therefore never writes to `main`, branch rules that require a pull
  request cannot block one, and `main` keeps its development baseline. The
  explicit dispatch is required because a tag pushed with `GITHUB_TOKEN` does
  not trigger `push` workflows and `workflow_dispatch` is the documented
  exception, so no personal access token or GitHub App is needed.
- Before publishing, the workflow checks that the development base is newer than
  the latest formal release tag. If a post-release base bump was forgotten, the
  job fails with the required fix instead of creating `0.1.1-nightly.*` below an
  existing `0.1.1`.
- The weekly job asks for a snapshot release (`gh workflow run ... -f
  snapshot=true`). The Release action receives `prerelease` at creation (the
  `snapshot` input or any tag containing `-`), and the later edit step is an
  idempotent repair, so a cancelled/failed edit cannot leave an automatic
  snapshot as the repository's Latest release. Only a formal `vx.y.z` tag pushed
  by hand keeps the release state chosen on GitHub.
- An already-pushed snapshot tag is complete only when its GitHub Release is
  published (not a draft), marked pre-release, and carries exactly the fourteen
  expected asset names (four packages, source tar/zip archives, two
  documentation archives, three playable demo archives, the framework
  zip/tar.gz bundles, and `nuget.config`); an extra or misnamed asset is
  incomplete. A run scans all nightly tags for the current
  base; every missing/draft/partial release is dispatched, and the current
  week's tag is still created when the window has commits. GitHub API errors
  other than 404 fail the job instead of being mistaken for an orphan. This
  recovers an orphan from an earlier day without consuming the current
  snapshot.
- Snapshot tags reuse the formal release pipeline for packages, source archives,
  and documentation snapshots; `verify-release.sh` skips formal metadata
  verification for versions containing `-`.

## Formal Release Checklist

Complete these steps in order:

1. Choose the new version `x.y.z` (no `-nightly` or similar suffix).
2. Move `[Unreleased]` content into a `## [x.y.z] - YYYY-MM-DD` block and clear
   `[Unreleased]`.
3. Keep `main` on a development baseline: set `<Version>` to the next planned
   version with a `-dev` suffix (for example `0.1.2-dev`) and set
   `AssemblyVersion` / `FileVersion` to its numeric form. Do **not** commit the
   release version; the Release workflow stamps `x.y.z` on the tag-only release
   commit. If the baseline already names the release as `x.y.z-dev`, advance it
   to the next planned base in the same release-prep PR (for example
   `0.1.2-dev` when releasing `0.1.1`); the weekly job rejects a base that is
   not newer than the latest formal release.
4. Move shipped rules from `Origo.SourceGeneration/AnalyzerReleases.Unshipped.md`
   to `AnalyzerReleases.Shipped.md` and add a `## Release x.y.z` block.
5. Commit `CHANGELOG.md`, the analyzer release files, the next development
   baseline in `Directory.Build.props`, and all other documentation changes
   together.
6. Run `bash scripts/bash/release-check.sh x.y.z` on that commit and confirm it
   passes. The helper first rejects a HEAD baseline that is not a newer `-dev`
   version, whose `AssemblyVersion` / `FileVersion` do not match that baseline,
   or a target that is not newer than the latest formal `vx.y.z` tag, then
   creates a temporary worktree, stamps `x.y.z` there, and runs
   `scripts/bash/verify-release.sh`; the caller checkout is not modified. That
   verifier requires the stamped `<Version>` and `AssemblyVersion` /
   `FileVersion`, the matching `## [x.y.z] - YYYY-MM-DD` CHANGELOG block, an
   empty `[Unreleased]`, the exact analyzer shipped block, and no unshipped
   rules in `AnalyzerReleases.Unshipped.md`. Documentation refers to the build stamp
   instead of duplicating the version.
7. Run the full `bash scripts/bash/ci.sh` on that commit and confirm every
   compatibility gate listed under Release Pipeline Artifacts below passes.
8. Run `bash scripts/bash/lint-commits.sh` on that commit; fix and amend if it fails.
9. Create and push tag `vx.y.z` on the verified commit. A formal tag must point
   at a commit reachable from `main` (or at the previous metadata-only release
   commit on a rerun); the Release workflow rejects a tag on an unmerged feature
   commit.
10. The Release workflow verifies provenance, creates the tag-only release
    commit, runs the gates, moves the tag to it after packing succeeds, and
    creates the GitHub Release. `main` stays on its development baseline.

## Release Pipeline Artifacts

The Release workflow starts from a pushed `v*` tag or from `workflow_dispatch`
with the `tag` input, which is how weekly snapshots start it. The tag is resolved
first; every step below then applies to that tag:

- Before stamping, fetch the validators from `origin/main` and verify tag provenance with `scripts/bash/verify-release-provenance.sh`: a formal tag must point at main history or the metadata-only release commit from an earlier run; a snapshot tag must point at main history or at a weekly/release version-stamp commit based on main. The metadata commit's subject must name the tag's exact version, may change only the three version elements in `Directory.Build.props`, and cannot smuggle extra MSBuild logic. The validators — including `validate-release-artifacts.sh` — are not executed from the tag tree, so a release tag that predates the artifact-set checker can still be released. `verify-release.sh` resolves the repository root as two directories above itself, so the workflow stages it at `<repo>/.release-validators/scripts/verify-release.sh`; staging it one level deeper would make it search for `CHANGELOG.md` under `.release-validators`. Tag creation remains a trusted operation: a tag-triggered workflow still uses the workflow file at the tag, so the gate prevents accidental unmerged tags rather than a malicious tag writer;
- Rewrite `Directory.Build.props` from the tag through the shared `scripts/python/write-version-stamp.py` helper (also used by the weekly snapshot workflow): accept exactly `x.y.z` or `x.y.z-<suffix>`, strip only the leading `v` for `<Version>`, and derive `AssemblyVersion` / `FileVersion` from `x.y.z.0` (a `-nightly` / `-alpha` suffix stays only in `<Version>`). If anything changed, the pipeline creates a `chore(release): sync version stamps to <tag>` commit whose parent is the tagged main commit. The tag-recheck step runs even when no rewrite was needed, so a stale tag can never survive a rerun; a hyphenated tag is always published as a pre-release;
- Run `verify-release.sh`, `scripts/bash/lint-scripts.sh`, and the full test suite. The automatic rewrite covers only the version stamps; the formal metadata (CHANGELOG version block, empty `[Unreleased]`, and analyzer shipped block) must still be present in the tagged commit;
- Run all compatibility gates: `scripts/bash/lint-scripts.sh` (script, workflow, and instruction guards),
  `scripts/bash/api-inventory.sh` (shell API baseline; normal CI checks out full history and tags and fails before the gate if no formal release tag is visible, then auto-extracts the previous formal tag's baseline when no explicit previous baseline is set; resolution fails closed when formal tags exist but no usable baseline can be resolved (the pre-first-release skip is explicit), allowing compatible additions while rejecting removals/signature changes — reviewed pre-1.0 breaking changes are filtered only when listed in the approved-break file, where a dormant entry fails and an obsolete entry is reported for cleanup),
  `scripts/bash/test.sh` (behavior and save contracts), benchmarks, Godot headless
  integration, and `scripts/bash/package-consumer-smoke.sh` (shell-only restore,
  negative compile probe, and startup);
- Pack `Origo.Core.Contracts`, `Origo.Core`, `Origo.GodotAdapter`, and
  `Origo.ConsoleBridge` as NuGet packages; the `Origo.Core` package embeds the
  kernel implementation assembly;
- Run `scripts/bash/validate-release-packages.sh` to validate the four package
  identities and versions, exact shell/kernel pairing, dependency direction
  (including the adapter's `GodotSharp` dependency matching the repository's
  Godot.NET.Sdk pin), analyzer assets, and kernel isolation; any missing,
  unexpected, or mismatched package aborts the release;
- Pack `Origo.Core.Contracts`, `Origo.Core.Kernel`, `Origo.Core`,
  `Origo.GodotAdapter`, and `Origo.ConsoleBridge` as NuGet packages;
- Run `scripts/python/normalize_package_dependencies.py` on the packed set to
  rewrite every `Origo.*` dependency to the exact `[x.y.z]` range; NuGet's
  project-to-project packing otherwise emits bare minimum versions;
- Run `scripts/bash/validate-release-packages.sh` to validate the five package
  identities and versions, exact shell/kernel pairing (including the exact
  dependency ranges), dependency direction (including the adapter's
  `GodotSharp` dependency matching the repository's Godot.NET.Sdk pin),
  analyzer assets, and kernel isolation; any missing, unexpected, or
  mismatched package aborts the release;
- Build `origo-source-<version>.tar.gz` and `origo-source-<version>.zip` with
  `git archive` from the release commit and validate the tar archive with
  `scripts/bash/validate-release-source.sh`. Both archives must carry the
  exact `<Version>` / `AssemblyVersion` / `<FileVersion>`, the expected
  `origo-<version>/` root, and, for a formal release, the same metadata verifier
  as the checkout. The custom archives are retained even though GitHub's
  auto-generated source has the same file contents: its root is
  `51193-origo-<commit>/`, and it cannot be validated before the tag moves.
- Run the staged `validate-release-artifacts.sh` (fetched from `main` with the
  other validators) on the packed artifact directory after the source-archive
  validation to assert the exact fourteen
  attachment names (four packages, the source tar/zip archives, the two
  documentation archives, three playable demo archives, the framework bundle
  zip/tar.gz, and `nuget.config`) with no extras; this check runs before the tag
  moves;
- Build a documentation snapshot archive containing `docs/`, `AGENTS.md`,
  `CHANGELOG.md`, and `Directory.Build.props` (the version authority referenced
  by the manual);
- Only after tests, package validation, source-archive validation, and
  artifact-set validation succeed, move **only the tag** to the release commit
  with a lease check. `main` is
  never written, so branch rules that require a pull request cannot block a
  release. Validation or packing failures leave every ref untouched. A fresh
  workflow run -- including a GitHub re-run, whose checkout now uses an
  explicit ref -- resolves the tag's current target first, so a tag already
  moved by this pipeline does not produce a duplicate release commit;
- Attach the fourteen release artifacts (four packages, the source tar/zip
  archives, the two documentation archives, three playable demo archives, the
  framework bundle zip/tar.gz, and `nuget.config`) to
  the GitHub Release; pass `prerelease` when the run was started as a snapshot
  (the `snapshot` input, which the weekly job sets) or when the tag contains `-`.
  Only a formal `x.y.z` tag pushed by hand keeps the release state chosen on
  GitHub.

The release commit is not on `main`: `main` keeps the development baseline and
the tag is the only ref that moves. Local clones that already fetched the old tag
need `git fetch --tags --force` to see the release commit. The pipeline uses
`GITHUB_TOKEN`, which does not trigger another workflow run; every validation,
test, benchmark, and pack step runs in the same run. If the process requires
release tags to be immutable, create the tag after the stamped commit exists
(for example a dispatch-created tag) instead of moving an existing tag.

Packages are not pushed to nuget.org as formal artifacts; consumers download them
from the GitHub Release and configure a local package source. The release
attaches `nuget.config` from the tracked template
[`nuget.config.example`](../nuget.config.example), and
[Shell-Only Package Consumption Verification](usage/shell-package-consumer.en.md)
documents the package-only restore path that the CI smoke test verifies.

## Related Files

- [CHANGELOG.md](../CHANGELOG.md)
- [Maintenance Log](maintenance-log.en.md)
- [scripts/bash/verify-release.sh](../scripts/bash/verify-release.sh)
- [scripts/bash/release-check.sh](../scripts/bash/release-check.sh)
- [scripts/bash/validate-release-source.sh](../scripts/bash/validate-release-source.sh)
- [scripts/bash/validate-release-artifacts.sh](../scripts/bash/validate-release-artifacts.sh)
- [scripts/bash/verify-release-provenance.sh](../scripts/bash/verify-release-provenance.sh)
- [scripts/bash/check-weekly-base.sh](../scripts/bash/check-weekly-base.sh)
- [scripts/bash/find-previous-api-baseline.sh](../scripts/bash/find-previous-api-baseline.sh)
- [.github/workflows/release.yml](../.github/workflows/release.yml)
- [.github/workflows/weekly-build.yml](../.github/workflows/weekly-build.yml)

---
[↑ Back to Origo Manual](README.en.md)
