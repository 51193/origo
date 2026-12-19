# shellcheck shell=bash
# Source-only Python 3.10+ resolver for repository bash scripts.
#
# Resolves an explicit ORIGO_PYTHON executable first, then tries platform-appropriate
# candidates (Windows Git Bash: `py -3`, `python`, `python3`; POSIX: `python3`, `python`)
# and verifies sys.version_info >= (3, 10).
#
# Sets:
#   ORIGO_PYTHON_CMD   — array of argv tokens (e.g. ("python3") or ("py" "-3"))
#   ORIGO_PYTHON_FOUND — "1" when resolved, "0" otherwise
# Defines:
#   origo_python "$@"  — executes "${ORIGO_PYTHON_CMD[@]}" "$@"
#
# Set ORIGO_PYTHON_OPTIONAL=1 before sourcing if the caller degrades gracefully
# when Python is missing.

ORIGO_PYTHON_CMD=()
ORIGO_PYTHON_FOUND=0
export PYTHONUTF8=1

_origo_probe_python() {
    "$@" -c 'import sys; raise SystemExit(0 if sys.version_info >= (3, 10) else 1)' >/dev/null 2>&1
}

if [[ -n "${ORIGO_PYTHON:-}" ]]; then
    if command -v "$ORIGO_PYTHON" >/dev/null 2>&1 \
        && _origo_probe_python "$ORIGO_PYTHON"; then
        ORIGO_PYTHON_CMD=("$ORIGO_PYTHON")
        ORIGO_PYTHON_FOUND=1
    else
        IFS=$' \t\n' read -r -a _origo_python_override <<< "$ORIGO_PYTHON"
        if [[ ${#_origo_python_override[@]} -gt 1 ]] \
            && command -v "${_origo_python_override[0]}" >/dev/null 2>&1 \
            && _origo_probe_python "${_origo_python_override[@]}"; then
            ORIGO_PYTHON_CMD=("${_origo_python_override[@]}")
            ORIGO_PYTHON_FOUND=1
        fi
        unset _origo_python_override
    fi
else
    case "$(uname -s)" in
        MINGW*|MSYS*|CYGWIN*)
            if command -v py >/dev/null 2>&1 && _origo_probe_python py -3; then
                ORIGO_PYTHON_CMD=(py -3)
                ORIGO_PYTHON_FOUND=1
            elif command -v python >/dev/null 2>&1 && _origo_probe_python python; then
                ORIGO_PYTHON_CMD=(python)
                ORIGO_PYTHON_FOUND=1
            elif command -v python3 >/dev/null 2>&1 && _origo_probe_python python3; then
                ORIGO_PYTHON_CMD=(python3)
                ORIGO_PYTHON_FOUND=1
            fi
            ;;
        *)
            if command -v python3 >/dev/null 2>&1 && _origo_probe_python python3; then
                ORIGO_PYTHON_CMD=(python3)
                ORIGO_PYTHON_FOUND=1
            elif command -v python >/dev/null 2>&1 && _origo_probe_python python; then
                ORIGO_PYTHON_CMD=(python)
                ORIGO_PYTHON_FOUND=1
            fi
            ;;
    esac
fi

unset -f _origo_probe_python

origo_python() {
    "${ORIGO_PYTHON_CMD[@]}" "$@"
}

if [[ "$ORIGO_PYTHON_FOUND" != "1" ]]; then
    if [[ "${ORIGO_PYTHON_OPTIONAL:-0}" == "1" ]]; then
        return 0
    fi
    echo "ERROR: Python 3.10+ is required (python3, py -3, or python; override with ORIGO_PYTHON)." >&2
    return 1
fi

return 0
