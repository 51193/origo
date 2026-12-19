#!/usr/bin/env bash
# Source-only helpers for scripts/bash/package-consumer-smoke.sh.
#
# These helpers keep the smoke's file checks free of `command | grep -q`
# pipelines. The smoke runs under `set -o pipefail`, where grep's early exit can
# make the producer fail with SIGPIPE even though the requested value was found.

canonicalize_directory() {
    (cd "$1" && pwd -P)
}

find_first_file() {
    local root="$1"
    shift
    local first="" line=""

    # Drain find output in pure bash: avoids GNU-only `-quit`, `| head -1`
    # SIGPIPE under pipefail, and extra external-tool dependencies.
    while IFS= read -r line; do
        if [[ -z "$first" ]]; then
            first="$line"
        fi
    done < <(find "$root" "$@" -print)
    printf '%s' "$first"
}
