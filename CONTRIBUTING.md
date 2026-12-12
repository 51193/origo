# Contributing to Origo

Thanks for your interest in contributing. To avoid rule drift across documents,
each workflow policy has a single authoritative file:

## Essential reading and setup

- **Core rules & 8-step development loop**: [`AGENTS.md`](AGENTS.md) is the
  mandatory entry point for all repository changes (fail-fast, no compatibility
  shims, full-chain collaborator reading, single access path, test gates, and
  ordered verification).
- **Scripts & OS entry points**: [`scripts/README.md`](scripts/README.md) maps
  every `bash/`, `powershell/`, and `python/` gate (`ci.sh` / `ci.ps1`,
  `check.sh` / `check.ps1`, `test.sh`, `docs.sh`, `lint-commits.sh`).
- **Local Git hooks**: enable once per clone with
  `git config core.hooksPath .githooks` (`.githooks/pre-commit` validates
  generated docs and Markdown links; `.githooks/pre-push` enforces Conventional
  Commit lint before upload).
- **Documentation, commit messages & SDK bootstrap**:
  [`docs/META.md`](docs/META.md#git-commit-message-format).
- **Test architecture & `InternalsVisibleTo` boundaries**:
  [`docs/Origo.Core.Tests/META-TEST.md`](docs/Origo.Core.Tests/META-TEST.md).
- **Pull requests, single-module delivery & blind audit**:
  [`docs/review-process.md`](docs/review-process.md) and
  [`PULL_REQUEST_TEMPLATE.md`](PULL_REQUEST_TEMPLATE.md).
- **Changelog & releases**:
  [`docs/release-process.md`](docs/release-process.md).
- **Dependency updates**: centralized in `Directory.Packages.props` and grouped
  in [`.github/dependabot.yml`](.github/dependabot.yml) (whose comments own
  coupled package families and ignore rationale; see also `AGENTS.md` §1.9).

## Reporting issues and conduct

- Use the GitHub Issue templates under `.github/ISSUE_TEMPLATE/` for bug
  reports, feature requests, and design-gated tasks.
- Report security vulnerabilities privately per [`SECURITY.md`](SECURITY.md).
- Participation is governed by [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).
