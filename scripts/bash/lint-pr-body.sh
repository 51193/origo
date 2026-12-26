#!/usr/bin/env bash
# Local Conventional Commit and 72-character line lint for PR titles and bodies.
# Usage:
#   bash scripts/bash/lint-pr-body.sh --title "fix: short title" --body-file pr.md
#   bash scripts/bash/lint-pr-body.sh --title "fix: short title" --body-file - < pr.md
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
source "$ROOT/scripts/bash/python-env.sh"
exec "${ORIGO_PYTHON_CMD[@]}" "$ROOT/scripts/python/lint-pr-body.py" "$@"
