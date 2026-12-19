#!/usr/bin/env bash
# Regression tests for scripts/bash/python-env.sh.
#
# Verifies:
# - ORIGO_PYTHON pointing at an executable path containing spaces works;
# - multi-token ORIGO_PYTHON (e.g. launcher + flag such as `py -3`) works;
# - Python < 3.10 is rejected;
# - ORIGO_PYTHON_OPTIONAL=1 degrades cleanly when no valid Python exists.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"

FAIL() {
    echo "ERROR: $*" >&2
    exit 1
}

WORK="$(mktemp -d "${TMPDIR:-/tmp}/origo-python-env.XXXXXX")"
cleanup() {
    rm -rf "$WORK"
}
trap cleanup EXIT

# 1. Single-token executable path containing spaces (e.g. C:\Program Files\Python312\python.exe).
SPACED_DIR="$WORK/Program Files/Python312"
mkdir -p "$SPACED_DIR"
SPACED_PY="$SPACED_DIR/fake-python"
cat > "$SPACED_PY" <<'EOF'
#!/usr/bin/env bash
if [[ "${1:-}" == "-c" && "${2:-}" == *"sys.version_info"* ]]; then
    exit 0
fi
printf 'SPACED_OK:%s\n' "$*"
EOF
chmod +x "$SPACED_PY"

OUT="$(ORIGO_PYTHON="$SPACED_PY" bash -c '
    set -euo pipefail
    source "$1/scripts/bash/python-env.sh"
    [[ "$ORIGO_PYTHON_FOUND" == "1" ]]
    origo_python --version
' _ "$ROOT")"
[[ "$OUT" == "SPACED_OK:--version" ]] \
    || FAIL "spaced ORIGO_PYTHON path failed: '$OUT'"

# 2. Multi-token ORIGO_PYTHON (e.g. `py -3`).
BIN_DIR="$WORK/bin"
mkdir -p "$BIN_DIR"
cat > "$BIN_DIR/py" <<'EOF'
#!/usr/bin/env bash
if [[ "${1:-}" != "-3" ]]; then
    exit 1
fi
shift
if [[ "${1:-}" == "-c" && "${2:-}" == *"sys.version_info"* ]]; then
    exit 0
fi
printf 'MULTI_OK:%s\n' "$*"
EOF
chmod +x "$BIN_DIR/py"

OUT="$(PATH="$BIN_DIR:$PATH" ORIGO_PYTHON="py -3" bash -c '
    set -euo pipefail
    source "$1/scripts/bash/python-env.sh"
    [[ "$ORIGO_PYTHON_FOUND" == "1" ]]
    origo_python hello
' _ "$ROOT")"
[[ "$OUT" == "MULTI_OK:hello" ]] \
    || FAIL "multi-token ORIGO_PYTHON failed: '$OUT'"

# 3. Python < 3.10 is rejected even when explicitly specified and a valid python3 is on PATH.
BASH_BIN="$(command -v bash)"
cat > "$BIN_DIR/old-python" <<EOF
#!${BASH_BIN}
exit 1
EOF
chmod +x "$BIN_DIR/old-python"

cat > "$BIN_DIR/python3" <<EOF
#!${BASH_BIN}
if [[ "\${1:-}" == "-c" && "\${2:-}" == *"sys.version_info"* ]]; then
    exit 0
fi
printf 'FALLBACK_PYTHON3\n'
EOF
chmod +x "$BIN_DIR/python3"

if PATH="$BIN_DIR" ORIGO_PYTHON="$BIN_DIR/old-python" "$BASH_BIN" -c '
    source "$1/scripts/bash/python-env.sh"
' _ "$ROOT" >/dev/null 2>&1; then
    FAIL "ORIGO_PYTHON failing version probe must be rejected without falling back to PATH"
fi

# 4. ORIGO_PYTHON_OPTIONAL=1 degrades without exiting non-zero.
OUT="$(PATH="$BIN_DIR" ORIGO_PYTHON="$BIN_DIR/old-python" ORIGO_PYTHON_OPTIONAL=1 "$BASH_BIN" -c '
    set -euo pipefail
    source "$1/scripts/bash/python-env.sh"
    printf "FOUND=%s\n" "$ORIGO_PYTHON_FOUND"
' _ "$ROOT")"
[[ "$OUT" == "FOUND=0" ]] \
    || FAIL "ORIGO_PYTHON_OPTIONAL=1 did not degrade cleanly: '$OUT'"

echo "Python env resolver: OK"
