#!/usr/bin/env bash
# Shell-only package consumer smoke test.
#
# Packs the five Origo shell packages into a fresh local feed, copies
# the tracked fixtures to isolated temporary directories with no repository
# project references, restores them through package restore only against an
# isolated NuGet package cache, builds with warnings as errors, proves kernel
# compile assets are inaccessible with negative probes, runs the Core-only
# OrigoHost and public ConsoleBridge paths, and starts the Godot consumer
# headlessly through the public OrigoDefaultEntry path.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"

# Keep the caller's NuGet package cache when HOME is redirected for Godot.
HOST_NUGET_PACKAGES="${NUGET_PACKAGES:-${HOME:-}/.nuget/packages}"

# Godot writes logs/caches under the XDG user directories. In containers and
# restricted sandboxes those directories are often read-only; redirect them to
# a repository-local (git-ignored) home before any Godot process runs.
GODOT_DATA_DIR="${XDG_DATA_HOME:-$HOME/.local/share}"
GODOT_CONFIG_DIR="${XDG_CONFIG_HOME:-$HOME/.config}"
GODOT_CACHE_DIR="${XDG_CACHE_HOME:-$HOME/.cache}"

# Resolve the SDK before changing HOME; dotnet-env.sh selects the repository
# root, then $HOME/.dotnet, then PATH. Redirecting HOME first would hide a
# default $HOME/.dotnet install that needs no PATH export.
source "$ROOT/scripts/bash/dotnet-env.sh"
source "$ROOT/scripts/bash/python-env.sh"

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

source "$ROOT/scripts/bash/package-consumer-smoke-lib.sh"

FAIL() {
    echo "ERROR: $*" >&2
    exit 1
}

VERSION=$(dotnet msbuild Origo.GodotAdapter/Origo.GodotAdapter.csproj -getProperty:Version -nologo | tr -d '\r' | tail -1)
[[ -n "$VERSION" ]] || FAIL "could not resolve the repository package version."
# Pin parsing lives in download-godot.sh so the adapter authority, the
# integration-test pin, and this consumer pin cannot be parsed by divergent
# rules; the mismatch assertion below keeps its own message.
SDK_VERSION=$(bash scripts/bash/download-godot.sh --print-version)
CONSUMER_SDK_VERSION=$(bash scripts/bash/download-godot.sh --print-version "$ROOT/tools/ShellPackageConsumer/OrigoShellPackageConsumer.csproj")
[[ "$SDK_VERSION" == "$CONSUMER_SDK_VERSION" ]] || FAIL "Godot.NET.Sdk pin mismatch: adapter=$SDK_VERSION consumer=$CONSUMER_SDK_VERSION"

WORK=$(mktemp -d "${TMPDIR:-/tmp}/origo-package-consumer.XXXXXX")
FEED="$WORK/feed"
CONSUMER_DIR="$WORK/consumer"
PROBE_DIR="$WORK/kernel-probe"
CORE_CONSUMER_DIR="$WORK/core-consumer"
CONSOLE_CONSUMER_DIR="$WORK/console-consumer"
TESTING_CONSUMER_DIR="$WORK/testing-consumer"
ISOLATED_PACKAGES="$WORK/packages"
cleanup() {
    rm -rf "$WORK"
}
trap cleanup EXIT

mkdir -p "$FEED" "$CONSUMER_DIR" "$PROBE_DIR" "$CORE_CONSUMER_DIR" "$CONSOLE_CONSUMER_DIR" "$TESTING_CONSUMER_DIR" "$ISOLATED_PACKAGES"

echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo " Shell-only package consumer smoke"
echo " package version: $VERSION"
echo " Godot.NET.Sdk:   $SDK_VERSION"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"

dotnet pack Origo.Core.Contracts/Origo.Core.Contracts.csproj --configuration Release --output "$FEED" >/dev/null
dotnet pack Origo.Core/Origo.Core.csproj --configuration Release --output "$FEED" >/dev/null
dotnet pack Origo.GodotAdapter/Origo.GodotAdapter.csproj --configuration Release --output "$FEED" >/dev/null
dotnet pack Origo.ConsoleBridge/Origo.ConsoleBridge.csproj --configuration Release --output "$FEED" >/dev/null
dotnet pack Origo.Testing/Origo.Testing.csproj --configuration Release --output "$FEED" >/dev/null

# Normalize paths for Windows .NET tools when running under Git Bash/MSYS.
to_native_path() {
    local p="$1"
    case "$(uname -s)" in
        MINGW*|MSYS*|CYGWIN*)
            if command -v cygpath >/dev/null 2>&1; then
                cygpath -w "$p"
                return
            fi
            ;;
    esac
    printf '%s\n' "$p"
}

assert_assets_use_isolated_cache() {
    local assets_file="$1"
    local expected_cache="$2"
    local label="$3"
    if ! origo_python - "$assets_file" "$expected_cache" <<'PY'
import json
import os
import sys

assets_path, expected = sys.argv[1], sys.argv[2]
with open(assets_path, encoding="utf-8") as handle:
    doc = json.load(handle)

expected_norm = os.path.normcase(os.path.realpath(expected))
folders = doc.get("packageFolders") or {}
for folder in folders:
    if os.path.normcase(os.path.realpath(folder)) == expected_norm:
        sys.exit(0)
sys.exit(1)
PY
    then
        FAIL "$label did not use the isolated NuGet package cache."
    fi
}

# NuGet's project-to-project packing emits minimum versions. Rewrite the Origo
# dependencies to exact ranges before validating and restoring, matching the
# release pipeline's exact shell/kernel pairing contract.
origo_python scripts/python/normalize_package_dependencies.py "$FEED" "$VERSION"

# Exercise the release artifact validator against the same freshly packed
# feed, so normal CI and local runs cover exact identities, shell/kernel
# pairing, dependency direction, analyzer assets, and kernel isolation. The
# validator is the only place the required five-package set and the analyzer
# asset are asserted; the smoke does not repeat them, so those checks cannot
# drift between the two scripts.
bash scripts/bash/validate-release-packages.sh "$FEED" "$VERSION"

cp -R tools/ShellPackageConsumer/. "$CONSUMER_DIR/"
cp -R tools/ShellPackageConsumer/. "$PROBE_DIR/"
cp -R tools/CorePackageConsumer/. "$CORE_CONSUMER_DIR/"
cp -R tools/ConsoleBridgePackageConsumer/. "$CONSOLE_CONSUMER_DIR/"
cp -R tools/TestingPackageConsumer/. "$TESTING_CONSUMER_DIR/"

NATIVE_FEED="$(to_native_path "$FEED")"
cat > "$CONSUMER_DIR/nuget.config" <<NUGET_CONFIG
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-feed" value="$NATIVE_FEED" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
NUGET_CONFIG
cp "$CONSUMER_DIR/nuget.config" "$PROBE_DIR/nuget.config"
cp "$CONSUMER_DIR/nuget.config" "$CORE_CONSUMER_DIR/nuget.config"
cp "$CONSUMER_DIR/nuget.config" "$CONSOLE_CONSUMER_DIR/nuget.config"
cp "$CONSUMER_DIR/nuget.config" "$TESTING_CONSUMER_DIR/nuget.config"

grep -q "<ProjectReference" "$CONSUMER_DIR/OrigoShellPackageConsumer.csproj" \
    && FAIL "consumer fixture must not contain a ProjectReference."
grep -q "<ProjectReference" "$CORE_CONSUMER_DIR/OrigoCorePackageConsumer.csproj" \
    && FAIL "Core-only consumer fixture must not contain a ProjectReference."
grep -q "<ProjectReference" "$CONSOLE_CONSUMER_DIR/OrigoConsoleBridgePackageConsumer.csproj" \
    && FAIL "ConsoleBridge consumer fixture must not contain a ProjectReference."
grep -q "<ProjectReference" "$TESTING_CONSUMER_DIR/OrigoTestingPackageConsumer.csproj" \
    && FAIL "Testing consumer fixture must not contain a ProjectReference."

# The local feed must be the only source of Origo packages. An ambient global
# package cache can contain the same package id/version from an earlier build,
# which would silently satisfy restore and make this smoke validate stale
# artifacts (or fail when the stale entry misses newer assets). Restore and
# build the consumer from an isolated package cache owned by this run. NuGet
# records the physical path in project.assets.json on macOS, where TMPDIR is
# reached through the /var symlink, so resolve the cache path before exporting.
ISOLATED_PACKAGES=$(canonicalize_directory "$ISOLATED_PACKAGES") \
    || FAIL "could not resolve the isolated NuGet package cache path."
NUGET_PACKAGES="$(to_native_path "$ISOLATED_PACKAGES")"
export NUGET_PACKAGES

(cd "$CONSUMER_DIR" && dotnet restore OrigoShellPackageConsumer.csproj \
    -p:OrigoShellPackageVersion="$VERSION" >/dev/null)

ASSETS=$(find_first_file "$CONSUMER_DIR" -path "*/obj/project.assets.json")
[[ -n "$ASSETS" ]] || FAIL "package restore did not produce project.assets.json."
assert_assets_use_isolated_cache "$ASSETS" "$NUGET_PACKAGES" "package restore"
for package in Origo.Core Origo.GodotAdapter Origo.Core.Contracts; do
    grep -q "\"$package/" "$ASSETS" || FAIL "package restore did not resolve $package."
done

(cd "$CONSUMER_DIR" && dotnet build OrigoShellPackageConsumer.csproj \
    --no-restore -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" >/dev/null)

[[ -n "$(find_first_file "$CONSUMER_DIR/.godot" -type f -name "Origo.Core.Kernel.dll")" ]] \
    || FAIL "kernel runtime assembly was not provided by package restore."

(cd "$CONSOLE_CONSUMER_DIR" && dotnet restore OrigoConsoleBridgePackageConsumer.csproj \
    -p:OrigoShellPackageVersion="$VERSION" >/dev/null)

CONSOLE_ASSETS=$(find_first_file "$CONSOLE_CONSUMER_DIR" -path "*/obj/project.assets.json")
[[ -n "$CONSOLE_ASSETS" ]] || FAIL "ConsoleBridge consumer restore did not produce project.assets.json."
assert_assets_use_isolated_cache "$CONSOLE_ASSETS" "$NUGET_PACKAGES" "ConsoleBridge consumer restore"
for package in Origo.ConsoleBridge Origo.Core.Contracts; do
    grep -Fq "\"$package/" "$CONSOLE_ASSETS" \
        || FAIL "ConsoleBridge consumer restore did not resolve $package."
done
if grep -Fq '"Origo.Core/' "$CONSOLE_ASSETS"; then
    FAIL "ConsoleBridge consumer unexpectedly resolved Origo.Core."
fi

(cd "$CONSOLE_CONSUMER_DIR" && dotnet build OrigoConsoleBridgePackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" >/dev/null)
if [[ -n "$(find_first_file "$CONSOLE_CONSUMER_DIR" -type f \( -name "Origo.Core.dll" -o -name "Origo.Core.Kernel.dll" \))" ]]; then
    FAIL "ConsoleBridge consumer build unexpectedly received Core shell or Kernel runtime assemblies."
fi
set +e
CONSOLE_STARTUP_OUTPUT=$(cd "$CONSOLE_CONSUMER_DIR" && dotnet run \
    --project OrigoConsoleBridgePackageConsumer.csproj \
    --configuration Release --no-build --no-restore 2>&1)
CONSOLE_EXIT=$?
set -e
if [[ $CONSOLE_EXIT -ne 0 ]]; then
    echo "$CONSOLE_STARTUP_OUTPUT" | tail -30
    FAIL "ConsoleBridge consumer exited with $CONSOLE_EXIT."
fi
if ! grep -q "CONSOLE_BRIDGE_PACKAGE_CONSUMER_OK" <<<"$CONSOLE_STARTUP_OUTPUT"; then
    echo "$CONSOLE_STARTUP_OUTPUT" | tail -30
    FAIL "ConsoleBridge consumer startup did not print CONSOLE_BRIDGE_PACKAGE_CONSUMER_OK."
fi
echo "$CONSOLE_STARTUP_OUTPUT" | grep "CONSOLE_BRIDGE_PACKAGE_CONSUMER_OK"

cp "$CONSOLE_CONSUMER_DIR/KernelLeakProbe.cs.template" "$CONSOLE_CONSUMER_DIR/KernelLeakProbe.cs"
set +e
CONSOLE_PROBE_OUTPUT=$(cd "$CONSOLE_CONSUMER_DIR" && dotnet build OrigoConsoleBridgePackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
CONSOLE_PROBE_EXIT=$?
set -e
if [[ $CONSOLE_PROBE_EXIT -eq 0 ]]; then
    FAIL "ConsoleBridge kernel leak probe unexpectedly succeeded; kernel compile assets leaked through the shell package."
fi
if ! grep -q "CS0246" <<<"$CONSOLE_PROBE_OUTPUT"; then
    echo "$CONSOLE_PROBE_OUTPUT" | tail -20
    FAIL "ConsoleBridge kernel leak probe failed without the expected CS0246 diagnostic (no kernel assembly)."
fi

cp "$PROBE_DIR/KernelLeakProbe.cs.template" "$PROBE_DIR/KernelLeakProbe.cs"
set +e
PROBE_OUTPUT=$(cd "$PROBE_DIR" && dotnet build OrigoShellPackageConsumer.csproj \
    -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
PROBE_EXIT=$?
set -e
if [[ $PROBE_EXIT -eq 0 ]]; then
    FAIL "negative compile probe unexpectedly succeeded; kernel compile assets leaked."
fi
grep -q "CS0122" <<<"$PROBE_OUTPUT" \
    || { tail -20 <<<"$PROBE_OUTPUT"; FAIL "negative probe failed without the expected CS0122 diagnostic (kernel assembly present but internal)."; }

# Core-only fixture: references only the Origo.Core package and starts the
# shell host in a console process. It must not pull adapter, ConsoleBridge, or
# Godot assets into the restore graph, and it must not require a Godot engine.
set +e
CORE_RESTORE_OUTPUT=$(cd "$CORE_CONSUMER_DIR" && dotnet restore OrigoCorePackageConsumer.csproj \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
CORE_RESTORE_EXIT=$?
set -e
if [[ $CORE_RESTORE_EXIT -ne 0 ]]; then
    echo "$CORE_RESTORE_OUTPUT" | tail -30
    FAIL "Core-only consumer restore failed with $CORE_RESTORE_EXIT."
fi

CORE_ASSETS=$(find_first_file "$CORE_CONSUMER_DIR" -path "*/obj/project.assets.json")
[[ -n "$CORE_ASSETS" ]] || FAIL "Core-only consumer restore did not produce project.assets.json."
assert_assets_use_isolated_cache "$CORE_ASSETS" "$NUGET_PACKAGES" "Core-only consumer restore"
for package in Origo.Core Origo.Core.Contracts; do
    grep -Fq "\"$package/" "$CORE_ASSETS" \
        || FAIL "Core-only consumer restore did not resolve $package."
done
for package in Origo.GodotAdapter Origo.ConsoleBridge Origo.Testing GodotSharp; do
    if grep -Fq "\"$package/" "$CORE_ASSETS"; then
        FAIL "Core-only consumer unexpectedly resolved $package."
    fi
done

set +e
CORE_BUILD_OUTPUT=$(cd "$CORE_CONSUMER_DIR" && dotnet build OrigoCorePackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
CORE_BUILD_EXIT=$?
set -e
if [[ $CORE_BUILD_EXIT -ne 0 ]]; then
    echo "$CORE_BUILD_OUTPUT" | tail -40
    FAIL "Core-only consumer build failed with $CORE_BUILD_EXIT."
fi

set +e
CORE_STARTUP_OUTPUT=$(cd "$CORE_CONSUMER_DIR" && dotnet run \
    --project OrigoCorePackageConsumer.csproj \
    --configuration Release --no-build --no-restore 2>&1)
CORE_EXIT=$?
set -e
if [[ $CORE_EXIT -ne 0 ]]; then
    echo "$CORE_STARTUP_OUTPUT" | tail -30
    FAIL "Core-only consumer exited with $CORE_EXIT."
fi
if ! grep -q "CORE_CONSUMER_STARTUP_OK" <<<"$CORE_STARTUP_OUTPUT"; then
    echo "$CORE_STARTUP_OUTPUT" | tail -30
    FAIL "Core-only consumer did not print CORE_CONSUMER_STARTUP_OK."
fi
echo "$CORE_STARTUP_OUTPUT" | grep "CORE_CONSUMER_STARTUP_OK"

cp "$CORE_CONSUMER_DIR/AnalyzerDeliveryProbe.cs.template" "$CORE_CONSUMER_DIR/AnalyzerDeliveryProbe.cs"
set +e
CORE_ANALYZER_OUTPUT=$(cd "$CORE_CONSUMER_DIR" && dotnet build OrigoCorePackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
CORE_ANALYZER_EXIT=$?
set -e
rm -f "$CORE_CONSUMER_DIR/AnalyzerDeliveryProbe.cs"
if [[ $CORE_ANALYZER_EXIT -eq 0 ]]; then
    FAIL "Core-only transitive analyzer probe unexpectedly succeeded; Origo.SourceGeneration did not flow transitively through Origo.Core."
fi
if ! grep -q "ORIGOSG007" <<<"$CORE_ANALYZER_OUTPUT"; then
    echo "$CORE_ANALYZER_OUTPUT" | tail -20
    FAIL "Core-only transitive analyzer probe failed without the expected ORIGOSG007 diagnostic."
fi

cp "$CORE_CONSUMER_DIR/KernelLeakProbe.cs.template" "$CORE_CONSUMER_DIR/KernelLeakProbe.cs"
set +e
CORE_PROBE_OUTPUT=$(cd "$CORE_CONSUMER_DIR" && dotnet build OrigoCorePackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
CORE_PROBE_EXIT=$?
set -e
if [[ $CORE_PROBE_EXIT -eq 0 ]]; then
    FAIL "Core-only kernel leak probe unexpectedly succeeded; kernel compile assets leaked through the Origo.Core package."
fi
if ! grep -q "CS0122" <<<"$CORE_PROBE_OUTPUT"; then
    echo "$CORE_PROBE_OUTPUT" | tail -20
    FAIL "Core-only kernel leak probe failed without the expected CS0122 diagnostic (kernel assembly present but internal)."
fi

# Testing package fixture: references only Origo.Testing and exercises
# OrigoTestHost end-to-end without Godot, ConsoleBridge, or xUnit dependencies.
(cd "$TESTING_CONSUMER_DIR" && dotnet restore OrigoTestingPackageConsumer.csproj \
    -p:OrigoShellPackageVersion="$VERSION" >/dev/null)

TESTING_ASSETS=$(find_first_file "$TESTING_CONSUMER_DIR" -path "*/obj/project.assets.json")
[[ -n "$TESTING_ASSETS" ]] || FAIL "Testing consumer restore did not produce project.assets.json."
assert_assets_use_isolated_cache "$TESTING_ASSETS" "$NUGET_PACKAGES" "Testing consumer restore"
for package in Origo.Testing Origo.Core Origo.Core.Contracts; do
    grep -Fq "\"$package/" "$TESTING_ASSETS" \
        || FAIL "Testing consumer restore did not resolve $package."
done
for package in Origo.GodotAdapter Origo.ConsoleBridge GodotSharp xunit; do
    if grep -Fqi "\"$package" "$TESTING_ASSETS"; then
        FAIL "Testing consumer unexpectedly resolved $package."
    fi
done

(cd "$TESTING_CONSUMER_DIR" && dotnet build OrigoTestingPackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" >/dev/null)

set +e
TESTING_STARTUP_OUTPUT=$(cd "$TESTING_CONSUMER_DIR" && dotnet run \
    --project OrigoTestingPackageConsumer.csproj \
    --configuration Release --no-build --no-restore 2>&1)
TESTING_EXIT=$?
set -e
if [[ $TESTING_EXIT -ne 0 ]]; then
    echo "$TESTING_STARTUP_OUTPUT" | tail -30
    FAIL "Testing consumer exited with $TESTING_EXIT."
fi
if ! grep -q "TESTING_PACKAGE_CONSUMER_OK" <<<"$TESTING_STARTUP_OUTPUT"; then
    echo "$TESTING_STARTUP_OUTPUT" | tail -30
    FAIL "Testing consumer did not print TESTING_PACKAGE_CONSUMER_OK."
fi
echo "$TESTING_STARTUP_OUTPUT" | grep "TESTING_PACKAGE_CONSUMER_OK"

cp "$TESTING_CONSUMER_DIR/KernelLeakProbe.cs.template" "$TESTING_CONSUMER_DIR/KernelLeakProbe.cs"
set +e
TESTING_PROBE_OUTPUT=$(cd "$TESTING_CONSUMER_DIR" && dotnet build OrigoTestingPackageConsumer.csproj \
    --no-restore --configuration Release -warnaserror \
    -p:OrigoShellPackageVersion="$VERSION" 2>&1)
TESTING_PROBE_EXIT=$?
set -e
if [[ $TESTING_PROBE_EXIT -eq 0 ]]; then
    FAIL "Testing kernel leak probe unexpectedly succeeded; kernel compile assets leaked through Origo.Testing."
fi
if ! grep -q "CS0122" <<<"$TESTING_PROBE_OUTPUT"; then
    echo "$TESTING_PROBE_OUTPUT" | tail -20
    FAIL "Testing kernel leak probe failed without the expected CS0122 diagnostic (kernel assembly present but internal)."
fi

GODOT_BIN=$(bash scripts/bash/download-godot.sh)
echo "Using Godot binary: $GODOT_BIN"

# Import resources once so the first real run is not affected by Godot's
# resource-import side effects.
"$GODOT_BIN" --headless --path "$CONSUMER_DIR" --import >/dev/null 2>&1 || true

set +e
STARTUP_OUTPUT=$("$GODOT_BIN" --headless --path "$CONSUMER_DIR" --quit-after 10 2>&1)
STARTUP_EXIT=$?
set -e

if [[ $STARTUP_EXIT -ne 0 ]]; then
    echo "$STARTUP_OUTPUT" | tail -30
    FAIL "consumer startup exited with $STARTUP_EXIT."
fi
if ! grep -q "SHELL_CONSUMER_STARTUP_OK" <<<"$STARTUP_OUTPUT"; then
    echo "$STARTUP_OUTPUT" | tail -30
    FAIL "consumer startup did not print SHELL_CONSUMER_STARTUP_OK."
fi
if grep -q "SHELL_CONSUMER_STARTUP_FAILED" <<<"$STARTUP_OUTPUT"; then
    echo "$STARTUP_OUTPUT" | tail -30
    FAIL "consumer startup reported SHELL_CONSUMER_STARTUP_FAILED."
fi
if ! grep -q "DEMO_CONSUMER_OK" <<<"$STARTUP_OUTPUT"; then
    echo "$STARTUP_OUTPUT" | tail -30
    FAIL "consumer startup did not complete the authored demo capability scenario."
fi
if ! grep -q "CONTENT_CONSUMER_OK" <<<"$STARTUP_OUTPUT"; then
    echo "$STARTUP_OUTPUT" | tail -30
    FAIL "consumer startup did not exercise the Content facet."
fi
if grep -Eq 'ObjectDB instances were leaked|ObjectDB instances? leaked at exit|resources still in use at exit|RID allocations.*were leaked at exit|[0-9]+ RIDs? of type .* (was|were) leaked|Leaked unsafe reference to (deleted )?object' <<<"$STARTUP_OUTPUT"; then
    echo "$STARTUP_OUTPUT" | grep -E -A10 'ObjectDB|resources still in use|RID allocations|RIDs? of type|Leaked instance|Leaked unsafe reference' >&2 || true
    FAIL "consumer startup reported leaked Godot ObjectDB/resource/RID instances."
fi

echo "$STARTUP_OUTPUT" | grep "DEMO_CONSUMER_OK"
echo "$STARTUP_OUTPUT" | grep "CONTENT_CONSUMER_OK"
echo "$STARTUP_OUTPUT" | grep "SHELL_CONSUMER_STARTUP_OK"
echo ""
echo "Package consumer smoke: OK"
