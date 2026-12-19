#!/usr/bin/env bash
# Self-test for committed documentation generation and local links.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
source "$ROOT/scripts/bash/python-env.sh"
PYTHONDONTWRITEBYTECODE=1 origo_python "$ROOT/scripts/python/docs_generate_test.py"
bash "$ROOT/scripts/bash/docs.sh" check
