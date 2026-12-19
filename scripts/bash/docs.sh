#!/usr/bin/env bash
# Generate or validate committed documentation artifacts locally.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"

source "$ROOT/scripts/bash/python-env.sh"

origo_python scripts/python/docs_generate.py "${1:-check}"
