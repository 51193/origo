#!/usr/bin/env bash
# Shell API baseline gate.
#
# 1. Builds the shell projects in Release with the repository's warning-as-error
#    settings, so compiler or source-generator diagnostics stop the gate before
#    any inventory is produced.
# 2. Runs the tracked Roslyn inventory over the real Release assemblies and
#    either verifies it against the committed JSON baseline or regenerates the
#    baseline for an approved API change.
# 3. Runs previous-package validation. An explicit
#    ORIGO_PREVIOUS_API_BASELINE overrides auto-detection; otherwise the newest
#    formal release tag not newer than the current source version is used when it
#    contains the tracked baseline. A tag-only release commit is a metadata-only
#    child of main, so the helper accepts it even though it is not an ancestor
#    of HEAD; releases before the baseline tool exists skip this comparison with
#    an explicit message. Baseline resolution is fail-closed: formal release tags
#    that exist but cannot be resolved as a usable previous baseline abort the
#    gate instead of silently disabling the comparison. Reviewed pre-1.0 breaks
#    are declared in tools/ApiInventoryTool/shell-api-approved-breaks.json and
#    passed to the compare command when that file exists; family no-replacement
#    waivers live in tools/ApiInventoryTool/shell-api-waivers.json.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
source "$ROOT/scripts/bash/dotnet-env.sh"

BASELINE="$ROOT/tools/ApiInventoryTool/shell-api-baseline.json"
APPROVED_BREAKS="$ROOT/tools/ApiInventoryTool/shell-api-approved-breaks.json"
WAIVERS="$ROOT/tools/ApiInventoryTool/shell-api-waivers.json"
MODE="${1:-verify}"

echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo " Shell API inventory: $MODE"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"

dotnet build Origo.Core.Contracts/Origo.Core.Contracts.csproj --configuration Release
dotnet build Origo.Core/Origo.Core.csproj --configuration Release
dotnet build Origo.GodotAdapter/Origo.GodotAdapter.csproj --configuration Release
dotnet build Origo.ConsoleBridge/Origo.ConsoleBridge.csproj --configuration Release

target_dir() {
  dotnet msbuild "$1" -getProperty:TargetDir -p:Configuration=Release -nologo | tr -d '\r'
}

CONTRACTS_DIR="$(target_dir Origo.Core.Contracts/Origo.Core.Contracts.csproj)"
CORE_DIR="$(target_dir Origo.Core/Origo.Core.csproj)"
ADAPTER_DIR="$(target_dir Origo.GodotAdapter/Origo.GodotAdapter.csproj)"
BRIDGE_DIR="$(target_dir Origo.ConsoleBridge/Origo.ConsoleBridge.csproj)"

ASSEMBLY_ARGS=(
  --assembly "Origo.Core.Contracts=${CONTRACTS_DIR}Origo.Core.Contracts.dll"
  --assembly "Origo.Core=${CORE_DIR}Origo.Core.dll"
  --assembly "Origo.GodotAdapter=${ADAPTER_DIR}Origo.GodotAdapter.dll"
  --assembly "Origo.ConsoleBridge=${BRIDGE_DIR}Origo.ConsoleBridge.dll"
)
REFERENCE_ARGS=(
  --reference-dir "$CONTRACTS_DIR"
  --reference-dir "$CORE_DIR"
  --reference-dir "$ADAPTER_DIR"
  --reference-dir "$BRIDGE_DIR"
)

if [[ "$MODE" == "generate" ]]; then
  dotnet run --project tools/ApiInventoryTool -- generate \
    "${ASSEMBLY_ARGS[@]}" "${REFERENCE_ARGS[@]}" --output "$BASELINE"
else
  dotnet run --project tools/ApiInventoryTool -- verify \
    "${ASSEMBLY_ARGS[@]}" "${REFERENCE_ARGS[@]}" --baseline "$BASELINE"
fi

CURRENT=""
AUTO_PREVIOUS=""
cleanup() {
  if [[ -n "$CURRENT" ]]; then
    rm -f "$CURRENT"
  fi
  if [[ -n "$AUTO_PREVIOUS" ]]; then
    rm -f "$AUTO_PREVIOUS"
  fi
}
trap cleanup EXIT

PREVIOUS="${ORIGO_PREVIOUS_API_BASELINE:-}"
if [[ -z "$PREVIOUS" ]]; then
  if ! PREVIOUS="$(bash scripts/bash/find-previous-api-baseline.sh)"; then
    echo "ERROR: previous shell API baseline resolution failed." >&2
    echo "Refusing to skip previous-package validation after the diagnostic above." >&2
    exit 1
  fi
  AUTO_PREVIOUS="$PREVIOUS"
fi

if [[ -n "$PREVIOUS" ]]; then
  if [[ ! -f "$PREVIOUS" ]]; then
    echo "ERROR: previous shell API baseline does not exist: $PREVIOUS" >&2
    exit 1
  fi
  SOURCE_KIND="auto-detected"
  if [[ -n "${ORIGO_PREVIOUS_API_BASELINE:-}" ]]; then
    SOURCE_KIND="explicit"
  fi
  echo ""
  echo "Previous-package validation: using ${SOURCE_KIND} shell API baseline."
  CURRENT="$(mktemp)"
  dotnet run --project tools/ApiInventoryTool -- generate \
    "${ASSEMBLY_ARGS[@]}" "${REFERENCE_ARGS[@]}" --output "$CURRENT"
  COMPARE_ARGS=(--previous "$PREVIOUS" --current "$CURRENT")
  if [[ -f "$APPROVED_BREAKS" ]]; then
    [[ -f "$WAIVERS" ]] || {
      echo "ERROR: approved breaks exist but the waiver file is missing: $WAIVERS" >&2
      exit 1
    }
    SOURCE_VERSION="$(dotnet msbuild Origo.Core/Origo.Core.csproj -getProperty:Version -p:Configuration=Release -nologo | tr -d '\r')"
    RELEASE="${SOURCE_VERSION%%-*}"
    if [[ ! "$RELEASE" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
      echo "ERROR: source version '$SOURCE_VERSION' has no usable x.y.z form." >&2
      exit 1
    fi
    COMPARE_ARGS+=(--approved-breaks "$APPROVED_BREAKS" --release "$RELEASE" --waivers "$WAIVERS")
  fi
  dotnet run --project tools/ApiInventoryTool -- compare "${COMPARE_ARGS[@]}"
else
  echo ""
  echo "Previous-package validation: no previous formal release shell API baseline"
  echo "is available (releases before the baseline tool was introduced skip this"
  echo "gate). Set ORIGO_PREVIOUS_API_BASELINE to override auto-detection."
fi
echo "Shell API inventory: OK"
