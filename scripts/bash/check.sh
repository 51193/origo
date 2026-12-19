#!/usr/bin/env bash
# Layered verification: plan, quick, affected, or full.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
source "$ROOT/scripts/bash/dotnet-env.sh"
source "$ROOT/scripts/bash/python-env.sh"
exec "${ORIGO_PYTHON_CMD[@]}" "$ROOT/scripts/python/check.py" "$@"
