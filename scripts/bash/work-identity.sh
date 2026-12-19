#!/usr/bin/env bash
# Validate and create human-readable branch/worktree identities.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
source "$ROOT/scripts/bash/python-env.sh"
exec "${ORIGO_PYTHON_CMD[@]}" scripts/python/work_identity.py "$@"
