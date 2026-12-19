#!/usr/bin/env bash
# Run Godot headless integration tests.
# Downloads the matching Godot binary if needed, then runs the test project.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"

# Keep using the caller's NuGet package cache when the headless Godot run
# redirects HOME below. The SDK is resolved before that redirect so
# dotnet-env.sh still sees the caller's $HOME/.dotnet; pinning the caller's
# package cache here keeps Godot.NET.Sdk resolvable in offline/local runs.
HOST_NUGET_PACKAGES="${NUGET_PACKAGES:-${HOME:-}/.nuget/packages}"

# Godot writes logs/caches under the XDG user directories. In containers and
# restricted sandboxes those directories are often read-only; redirect them to
# a repository-local (git-ignored) home before any Godot process runs.
GODOT_DATA_DIR="${XDG_DATA_HOME:-$HOME/.local/share}"
GODOT_CONFIG_DIR="${XDG_CONFIG_HOME:-$HOME/.config}"
GODOT_CACHE_DIR="${XDG_CACHE_HOME:-$HOME/.cache}"

# Resolve the SDK before changing HOME. dotnet-env.sh selects the repository
# root, then $HOME/.dotnet, then PATH; redirecting HOME first would make a
# default $HOME/.dotnet install invisible even though the installer reports
# that no PATH export is required.
source "$ROOT/scripts/bash/dotnet-env.sh"

if [[ ! -w "$GODOT_DATA_DIR" || ! -w "$GODOT_CONFIG_DIR" || ! -w "$GODOT_CACHE_DIR" ]]; then
    mkdir -p "$ROOT/.godot-home/.local/share" "$ROOT/.godot-home/.config" "$ROOT/.godot-home/.cache"
    export HOME="$ROOT/.godot-home"
    export XDG_DATA_HOME="$ROOT/.godot-home/.local/share"
    export XDG_CONFIG_HOME="$ROOT/.godot-home/.config"
    export XDG_CACHE_HOME="$ROOT/.godot-home/.cache"
fi

if [[ -z "${NUGET_PACKAGES:-}" && -d "$HOST_NUGET_PACKAGES" ]]; then
    export NUGET_PACKAGES="$HOST_NUGET_PACKAGES"
fi

source "$ROOT/scripts/bash/demo-acceptance-gate-lib.sh"
# Godot.NET.Sdk is a version-coupled pair across the adapter and the
# integration-test project. download-godot.sh owns the parse (and its error
# messages); fail here if the integration project ever drifts from the adapter
# authority.
ADAPTER_SDK_VERSION=$(bash scripts/bash/download-godot.sh --print-version)
INTEGRATION_SDK_VERSION=$(bash scripts/bash/download-godot.sh --print-version "$ROOT/Origo.GodotAdapter.Integration.Tests/Origo.GodotAdapter.Integration.Tests.csproj")
if [[ "$ADAPTER_SDK_VERSION" != "$INTEGRATION_SDK_VERSION" ]]; then
    echo "ERROR: Godot.NET.Sdk version mismatch:" >&2
    echo "  adapter:        $ADAPTER_SDK_VERSION" >&2
    echo "  integration:    $INTEGRATION_SDK_VERSION" >&2
    echo "Update both projects in the same change." >&2
    exit 1
fi

GODOT_BIN=$(bash scripts/bash/download-godot.sh)
echo "Using Godot binary: $GODOT_BIN"

echo ""
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo " Godot Headless Integration Tests"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo ""

# Clean stale Godot build caches to ensure a fresh build.
# This mirrors CI behavior (fresh checkout = no .godot/ residue).
# .godot_binary/ (downloaded Godot engine binary) is NOT cleaned — only
# compilation caches are removed.
echo "Cleaning Godot build caches..."
rm -rf "$ROOT/Origo.GodotAdapter/.godot/"
rm -rf "$ROOT/Origo.GodotAdapter.Integration.Tests/.godot/"

# Rebuild .NET projects after cache clean. Godot.NET.Sdk projects output to
# .godot/mono/temp/bin/ even when built with dotnet build, so Godot will find
# the compiled assemblies.
echo "Building integration test project..."
dotnet build "$ROOT/Origo.GodotAdapter.Integration.Tests/Origo.GodotAdapter.Integration.Tests.csproj" --verbosity quiet
echo ""

set +e
GODOT_OUTPUT=$("$GODOT_BIN" --headless --path "$ROOT/Origo.GodotAdapter.Integration.Tests" 2>&1)
EXIT_CODE=$?
set -e

# Parse the runner's own result summary line. The runner fails itself
# (exit code 1) when zero tests are discovered; this parse is a second
# guard so CI cannot silently pass on "0 total".
TOTAL_TESTS=$(echo "$GODOT_OUTPUT" | sed -n 's/.*INTEGRATION_TEST_RESULTS: \([0-9][0-9]*\) total.*/\1/p' | tail -1)

if [[ -z "$TOTAL_TESTS" || "$TOTAL_TESTS" -eq 0 ]]; then
    echo ""
    echo "Integration tests FAILED: no results line with a positive test count was produced."
    echo "$GODOT_OUTPUT" | tail -20
    exit 1
fi

# Parse and display test results
if [[ $EXIT_CODE -eq 0 ]]; then
    echo ""
    echo "All $TOTAL_TESTS integration tests passed."
else
    echo ""
    echo "Integration tests FAILED (exit code: $EXIT_CODE, total: $TOTAL_TESTS)."
    echo "$GODOT_OUTPUT" | tail -30
fi

# Node/resource-leak gate: Godot still exits 0 when ObjectDB instances,
# resources, or GPU RIDs leak at exit. Match both Godot 4.7.2's real exit
# diagnostics and legacy wording so leaked fixtures or demo caches fail CI.
has_godot_exit_leaks() {
    local output="$1"
    grep -Eq 'ObjectDB instances were leaked|ObjectDB instances? leaked at exit|resources still in use at exit|RID allocations.*were leaked at exit|[0-9]+ RIDs? of type .* (was|were) leaked|Leaked unsafe reference to (deleted )?object' <<< "$output"
}

if has_godot_exit_leaks "$GODOT_OUTPUT"; then
    echo ""
    echo "Integration tests FAILED: Godot reported leaked ObjectDB/resource/RID instances."
    printf '%s\n' "$GODOT_OUTPUT" | grep -E -A10 'ObjectDB|resources still in use|RID allocations|RIDs? of type|Leaked instance|Leaked unsafe reference' || true
    exit 1
fi

if [[ $EXIT_CODE -eq 0 ]]; then
    # The playable demo carries its own headless acceptance harness (caps,
    # camera fit, checkpoint provenance and save/load). Run it in the same CI
    # gate so those integration-level assertions cannot rot outside CI.
    DEMO_SMOKE_HOME="$(mktemp -d "${TMPDIR:-/tmp}/origo-demo-smoke.XXXXXX")"
    DEMO_CONTINUE_HOME="$(mktemp -d "${TMPDIR:-/tmp}/origo-demo-continue.XXXXXX")"
    MATCH3_SMOKE_HOME="$(mktemp -d "${TMPDIR:-/tmp}/origo-match3-smoke.XXXXXX")"
    trap 'rm -rf "$DEMO_SMOKE_HOME" "$DEMO_CONTINUE_HOME" "$MATCH3_SMOKE_HOME"' EXIT
    echo ""
    echo "Building Evolution Demo for the headless acceptance smoke..."
    dotnet build "$ROOT/samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.csproj"         --configuration Debug --nologo --verbosity quiet
    echo "Running Evolution Demo headless acceptance smoke..."
    set +e
    DEMO_OUTPUT=$(EVOLUTION_DEMO_SMOKE_HOME="$DEMO_SMOKE_HOME"         ORIGO_DEMO_CAMPAIGN_AUTOPLAY=1         bash "$ROOT/samples/EvolutionDemo/Origo.EvolutionDemo/run-demo.sh" --no-build --headless         --seconds 2 --fast-forward 150 --checkpoint-interval 60 --save-slot ci_smoke 2>&1)
    DEMO_EXIT=$?
    set -e
    printf '%s\n' "$DEMO_OUTPUT"
    require_demo_acceptance_markers "$DEMO_EXIT" "$DEMO_OUTPUT" 2 || exit 1
    if has_godot_exit_leaks "$DEMO_OUTPUT"; then
        echo "Evolution Demo smoke FAILED: Godot reported leaked ObjectDB/resource/RID instances." >&2
        printf '%s\n' "$DEMO_OUTPUT" | grep -E -A10 'ObjectDB|resources still in use|RID allocations|RIDs? of type|Leaked instance|Leaked unsafe reference' >&2 || true
        exit 1
    fi

    # The Continue path needs a fresh user-data home: with a benchmark save
    # slot the runner takes the benchmark branch and never reaches Continue,
    # and a reused home would leave the benchmark saves visible to the policy.
    echo "Running Evolution Demo continue acceptance smoke..."
    set +e
    DEMO_CONTINUE_OUTPUT=$(EVOLUTION_DEMO_SMOKE_HOME="$DEMO_CONTINUE_HOME"         ORIGO_DEMO_CAMPAIGN_AUTOPLAY=1         bash "$ROOT/samples/EvolutionDemo/Origo.EvolutionDemo/run-demo.sh" --no-build --headless         --seconds 2 --fast-forward 150 --checkpoint-interval 60 2>&1)
    DEMO_CONTINUE_EXIT=$?
    set -e
    printf '%s\n' "$DEMO_CONTINUE_OUTPUT"
    require_demo_continue_markers "$DEMO_CONTINUE_EXIT" "$DEMO_CONTINUE_OUTPUT" 2 || exit 1
    if has_godot_exit_leaks "$DEMO_CONTINUE_OUTPUT"; then
        echo "Evolution Demo continue smoke FAILED: Godot reported leaked ObjectDB/resource/RID instances." >&2
        printf '%s\n' "$DEMO_CONTINUE_OUTPUT" | grep -E -A10 'ObjectDB|resources still in use|RID allocations|RIDs? of type|Leaked instance|Leaked unsafe reference' >&2 || true
        exit 1
    fi

    echo ""
    echo "Building Match-3 Demo for the headless acceptance smoke..."
    dotnet build "$ROOT/samples/Match3Demo/Origo.Match3Demo/Origo.Match3Demo.csproj" --configuration Debug --nologo --verbosity quiet
    echo "Running Match-3 Demo headless acceptance smoke..."
    set +e
    MATCH3_OUTPUT=$(MATCH3_DEMO_SMOKE_HOME="$MATCH3_SMOKE_HOME" \
        bash "$ROOT/samples/Match3Demo/Origo.Match3Demo/run-demo.sh" --no-build --headless 2>&1)
    MATCH3_EXIT=$?
    set -e
    printf '%s\n' "$MATCH3_OUTPUT"
    if [[ "$MATCH3_EXIT" -ne 0 ]]; then
        echo "Match-3 Demo smoke FAILED (exit code: $MATCH3_EXIT)." >&2
        exit 1
    fi
    if [[ "$MATCH3_OUTPUT" != *"MATCH3_SMOKE_OK"* ]]; then
        echo "Match-3 Demo smoke FAILED: missing MATCH3_SMOKE_OK marker." >&2
        exit 1
    fi
    if has_godot_exit_leaks "$MATCH3_OUTPUT"; then
        echo "Match-3 Demo smoke FAILED: Godot reported leaked ObjectDB/resource/RID instances." >&2
        printf '%s\n' "$MATCH3_OUTPUT" | grep -E -A10 'ObjectDB|resources still in use|RID allocations|RIDs? of type|Leaked instance|Leaked unsafe reference' >&2 || true
        exit 1
    fi
fi

exit $EXIT_CODE
