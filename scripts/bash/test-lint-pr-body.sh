#!/usr/bin/env bash
# Regression tests for scripts/python/lint-pr-body.py.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
source "$ROOT/scripts/bash/python-env.sh"
TMP="$(mktemp -d "${TMPDIR:-/tmp}/origo-pr-body.XXXXXX")"
cleanup() {
    rm -rf "$TMP"
}
trap cleanup EXIT

write_event() {
    local body="$1"
    local author="${2:-human}"
    local title="${3:-fix: test change}"
    origo_python - "$TMP/event.json" "$body" "$author" "$title" <<'PY'
import json
import sys
path, body, author, title = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4]
with open(path, "w", encoding="utf-8") as handle:
    json.dump({
        "pull_request": {
            "body": body,
            "title": title,
            "number": 91,
            "user": {"login": author},
        }
    }, handle)
PY
}

expect_pass() {
    GITHUB_EVENT_PATH="$TMP/event.json" origo_python "$ROOT/scripts/python/lint-pr-body.py" >/dev/null
}

expect_fail() {
    if GITHUB_EVENT_PATH="$TMP/event.json" origo_python "$ROOT/scripts/python/lint-pr-body.py" >/dev/null 2>&1; then
        echo "ERROR: $1 was accepted." >&2
        exit 1
    fi
}

write_event "short body"$'\n'"another short line"
expect_pass

write_event "$(origo_python -c 'print("x" * 73)')"
expect_fail "overlong PR body line"

write_event "short" "human" "Add an untyped title"
expect_fail "non-conventional PR title"

write_event "short" "human" "fix: $(origo_python -c 'print("x" * 70)')"
expect_fail "overlong PR title"

write_event "short" "human" "fix: trailing period."
expect_fail "PR title ending with a period"

# The repository's own PR template must pass, or every new PR starts red.
write_event "$(cat "$ROOT/PULL_REQUEST_TEMPLATE.md")"
expect_pass

write_event "short"$'\n''```'$'\n'"$(origo_python -c 'print("x" * 100)')"$'\n''```'
expect_pass

write_event "short"$'\n'"| $(origo_python -c 'print("x" * 100)') |"
expect_pass

write_event "$(origo_python -c 'print("x" * 100)')" "dependabot[bot]"
expect_pass

# Local CLI mode via scripts/bash/lint-pr-body.sh (reserves 8 chars for ' (#9999)').
printf 'short body\nanother short line\n' > "$TMP/body.md"
bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: local cli check" --body-file "$TMP/body.md" >/dev/null
printf 'short body\n' | bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: stdin body check" --body-file - >/dev/null

# 64-character title passes with default --number 9999 (64 + 8 == 72); 65-character title fails.
TITLE_64="fix: $(origo_python -c 'print("a" * 59)')"
TITLE_65="fix: $(origo_python -c 'print("a" * 60)')"
bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "$TITLE_64" --body "ok" >/dev/null
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "$TITLE_65" --body "ok" >/dev/null 2>&1; then
    echo "ERROR: 65-character local PR title was accepted." >&2
    exit 1
fi

if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body "$(origo_python -c 'print("x" * 73)')" >/dev/null 2>&1; then
    echo "ERROR: overlong local PR body line was accepted." >&2
    exit 1
fi

# Single-URL lines are exempt; prose lines with inline links are not.
bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body "https://example.com/$(origo_python -c 'print("a" * 80)')" >/dev/null
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body "See [docs](https://example.com/$(origo_python -c 'print("a" * 60)'))" >/dev/null 2>&1; then
    echo "ERROR: overlong prose line with inline URL was accepted." >&2
    exit 1
fi

# Unclosed fenced code block must fail rather than exempting trailing prose.
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body $'```\nunclosed' >/dev/null 2>&1; then
    echo "ERROR: unclosed fenced code block was accepted." >&2
    exit 1
fi

# Local CLI argument validation: require both --title and --body/--body-file, and positive --number.
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --body "ok" >/dev/null 2>&1; then
    echo "ERROR: local mode without --title was accepted." >&2
    exit 1
fi
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" >/dev/null 2>&1; then
    echo "ERROR: local mode without --body/--body-file was accepted." >&2
    exit 1
fi
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body "ok" --number 0 >/dev/null 2>&1; then
    echo "ERROR: --number 0 was accepted." >&2
    exit 1
fi
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body "ok" --number -1 >/dev/null 2>&1; then
    echo "ERROR: negative --number was accepted." >&2
    exit 1
fi
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title $'fix: line 1\nline 2' --body "ok" >/dev/null 2>&1; then
    echo "ERROR: multi-line local PR title was accepted." >&2
    exit 1
fi
if bash "$ROOT/scripts/bash/lint-pr-body.sh" --title "fix: ok" --body-file "$TMP/missing.md" >/dev/null 2>&1; then
    echo "ERROR: missing --body-file was accepted." >&2
    exit 1
fi

echo "PR title/body lint: OK"
