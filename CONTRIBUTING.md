# Contributing to Origo

Thanks for your interest in contributing. To avoid rule drift across documents,
each workflow policy has a single authoritative file:

## Essential reading and setup

- **Core rules & development loop**: [`AGENTS.md`](AGENTS.md) is the
  mandatory entry point for all repository changes (fail-fast, no compatibility
  shims, full-chain collaborator reading, single access path, test gates, and
  ordered verification).
- **Scripts & entry points**: [`scripts/README.md`](scripts/README.md) maps
  every `bash/` and `python/` gate (`ci.sh`, `check.sh`, `test.sh`, `docs.sh`,
  `lint-commits.sh`, `lint-pr-body.sh`).
- **Local Git hooks**: enable once per clone with
  `git config core.hooksPath .githooks` (`.githooks/pre-commit` validates
  generated docs and Markdown links; `.githooks/pre-push` enforces Conventional
  Commit lint before upload).
- **Documentation, commit messages & SDK bootstrap**:
  [`docs/META.md`](docs/META.md#git-commit-message-format).
- **Test architecture & `InternalsVisibleTo` boundaries**:
  [`docs/Origo.Core.Tests/META-TEST.md`](docs/Origo.Core.Tests/META-TEST.md).
- **Pull requests, thematic delivery, PR lint & blind audit**:
  [`docs/review-process.md`](docs/review-process.md) and
  [`PULL_REQUEST_TEMPLATE.md`](PULL_REQUEST_TEMPLATE.md).
- **Changelog & releases**:
  [`docs/release-process.md`](docs/release-process.md).
- **Dependency updates**: centralized in `Directory.Packages.props` and grouped
  in [`.github/dependabot.yml`](.github/dependabot.yml) (whose comments own
  coupled package families and ignore rationale; see also
  [AGENTS.md — Dependency Updates](AGENTS.md#19-dependency-updates--environment-bootstrap)).

## Reporting issues and conduct

- Use the GitHub Issue templates under `.github/ISSUE_TEMPLATE/` for bug
  reports, feature requests, and design-gated tasks.
- Report security vulnerabilities privately per [`SECURITY.md`](SECURITY.md).
- Participation is governed by [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).
