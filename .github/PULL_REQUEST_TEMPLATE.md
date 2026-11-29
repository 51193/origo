# Pull Request

## What changed

<!-- One cohesive module or behavior. Link the issue when one exists. -->

## Checklist

- [ ] New shell API has a named consumer and acceptance path recorded in the
      consumer evidence ledger, with an owner and an `R-*` removal condition
      (`docs/architecture/shell-api-classification.en.md`).
- [ ] A no-replacement removal has a recorded family waiver
      (`tools/ApiInventoryTool/shell-api-waivers.json`) with the owner,
      approver, approval date, merge tip, release, evidence citing the ledger
      row and search, exact `{ assembly, api }` lines, revisit point, and the
      independent maintainer attestation.
- [ ] Breaking changes are `BREAKING:` under `Changed`/`Removed` with a
      migration note; contributor-only changes are in the maintenance log.
- [ ] Tests, English module docs, Changelog/maintenance log, and the shell API
      baseline are updated in this PR.
- [ ] `bash scripts/bash/ci.sh` and `bash scripts/bash/lint-commits.sh` pass.
