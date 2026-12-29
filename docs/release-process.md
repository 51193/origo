# Origo Release & Changelog Process

> [↑ Back to Origo Manual](README.md)

> Authoritative rules for `CHANGELOG.md`, version baselines, formal releases,
> and weekly snapshot builds.

## 1. Changelog Rules (`CHANGELOG.md`)

- Follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
  [Semantic Versioning](https://semver.org/).
- Record **user-observable** framework changes under `## [Unreleased]` using
  `Added`, `Changed`, `Deprecated`, `Removed`, `Fixed`, `Security`.
- Prefix breaking public Shell API changes with `BREAKING:` and include the
  migration path.
- **Do not** record repository-only tooling/CI/docs/workflow churn, deliberate
  cross-module designs as `Fixed`, or per-PR sample balance tweaks (samples
  keep their own notes under `samples/<Demo>/Origo.<Demo>/Docs/`).
- Baseline is the last formal release tag (`vx.y.z`): record final net state
  only, never intra-version churn.

## 2. Version Baseline Policy

- `main` always carries the next `-dev` version in `Directory.Build.props`
  (e.g., `0.2.0-dev`) and never a formal release version.
- Formal releases (`vx.y.z`) and weekly snapshots (`vx.y.z-nightly.YYYYMMDD`)
  are stamped by `.github/workflows/release.yml` on a **tag-only release
  commit**; the workflow never pushes commits back to `main`.

## 3. Release Artifacts (14 Archives)

Each formal or snapshot release publishes 14 verified archive assets (enforced
by `scripts/bash/validate-release-artifacts.sh`); loose `.nupkg` files and
`nuget.config` are bundled inside the framework archives rather than attached
individually:

- 2 framework bundle archives (`origo-framework-<ver>.zip`, `.tar.gz` —
  containing all 5 NuGet packages: `Origo.Core.Contracts`, `Origo.Core`,
  `Origo.GodotAdapter`, `Origo.ConsoleBridge`, `Origo.Testing`, plus
  `nuget.config`, `README.txt`, and `SHA256SUMS`)
- 2 documentation snapshot archives (`origo-docs-<ver>.zip`, `.tar.gz`)
- 2 source archives (`origo-source-<ver>.zip`, `.tar.gz`)
- 4 playable Evolution Demo archives (Linux, Windows, macOS, WebAssembly)
- 4 playable Match-3 Demo archives (Linux, Windows, macOS, WebAssembly)

## 4. Formal Release Checklist

Before tagging `vx.y.z` from `main`:

1. Ensure `CHANGELOG.md` has a clean, reviewed `## [x.y.z] - YYYY-MM-DD`
   section moved from `[Unreleased]` (and `[Unreleased]` is empty).
2. Verify `AnalyzerReleases.Shipped.md` / `AnalyzerReleases.Unshipped.md` in
   `Origo.SourceGeneration` are aligned for the release.
3. Ensure `Directory.Build.props` on `main` carries the next `-dev` baseline
   strictly newer than `x.y.z` (e.g., `0.2.1-dev` when cutting `0.2.0`), with
   matching `<AssemblyVersion>` and `<FileVersion>` (`scripts/bash/release-check.sh`
   enforces this so `main` stays ahead of the formal tag).
4. Run `bash scripts/bash/release-check.sh x.y.z` to validate metadata and
   release readiness.
5. Run full `bash scripts/bash/ci.sh` and `bash scripts/bash/lint-commits.sh`.
6. Push tag `vx.y.z` to `origin` to trigger `.github/workflows/release.yml`
   (use `workflow_dispatch` from `main` only to re-run an existing tag on
   `origin`), and verify all 14 archive assets and GitHub Release notes.

## 5. Weekly Snapshots

`.github/workflows/weekly-build.yml` runs on schedule (and manual dispatch),
checks whether `main` has commits in the ended UTC week window
(`[previous Monday 00:00, current Monday 00:00)`), and dispatches `release.yml`
with `snapshot=true` so snapshots are always published as GitHub
**Pre-releases** and never replace the repository's Latest formal release.
