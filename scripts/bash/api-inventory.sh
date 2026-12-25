#!/usr/bin/env bash
# Shell API baseline gate: builds the five shell assemblies in Release and
# verifies (or regenerates) tools/ApiInventoryTool/shell-api-baseline.json.
# When ORIGO_PREVIOUS_API_BASELINE is explicitly set, also compares against it.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
source "$ROOT/scripts/bash/dotnet-env.sh"

BASELINE="$ROOT/tools/ApiInventoryTool/shell-api-baseline.json"
MODE="${1:-verify}"

echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo " Shell API inventory: $MODE"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"

dotnet build Origo.Core.Contracts/Origo.Core.Contracts.csproj --configuration Release
dotnet build Origo.Core/Origo.Core.csproj --configuration Release
dotnet build Origo.GodotAdapter/Origo.GodotAdapter.csproj --configuration Release
dotnet build Origo.ConsoleBridge/Origo.ConsoleBridge.csproj --configuration Release
dotnet build Origo.Testing/Origo.Testing.csproj --configuration Release

target_dir() {
  dotnet msbuild "$1" -getProperty:TargetDir -p:Configuration=Release -nologo | tr -d '\r'
}

CONTRACTS_DIR="$(target_dir Origo.Core.Contracts/Origo.Core.Contracts.csproj)"
CORE_DIR="$(target_dir Origo.Core/Origo.Core.csproj)"
ADAPTER_DIR="$(target_dir Origo.GodotAdapter/Origo.GodotAdapter.csproj)"
BRIDGE_DIR="$(target_dir Origo.ConsoleBridge/Origo.ConsoleBridge.csproj)"
TESTING_DIR="$(target_dir Origo.Testing/Origo.Testing.csproj)"

ASSEMBLY_ARGS=(
  --assembly "Origo.Core.Contracts=${CONTRACTS_DIR}Origo.Core.Contracts.dll"
  --assembly "Origo.Core=${CORE_DIR}Origo.Core.dll"
  --assembly "Origo.GodotAdapter=${ADAPTER_DIR}Origo.GodotAdapter.dll"
  --assembly "Origo.ConsoleBridge=${BRIDGE_DIR}Origo.ConsoleBridge.dll"
  --assembly "Origo.Testing=${TESTING_DIR}Origo.Testing.dll"
)
REFERENCE_ARGS=(
  --reference-dir "$CONTRACTS_DIR"
  --reference-dir "$CORE_DIR"
  --reference-dir "$ADAPTER_DIR"
  --reference-dir "$BRIDGE_DIR"
  --reference-dir "$TESTING_DIR"
)

if [[ "$MODE" == "generate" ]]; then
  dotnet run --project tools/ApiInventoryTool -- generate \
    "${ASSEMBLY_ARGS[@]}" "${REFERENCE_ARGS[@]}" --output "$BASELINE"
else
  dotnet run --project tools/ApiInventoryTool -- verify \
    "${ASSEMBLY_ARGS[@]}" "${REFERENCE_ARGS[@]}" --baseline "$BASELINE"
fi

if [[ -n "${ORIGO_PREVIOUS_API_BASELINE:-}" ]]; then
  if [[ ! -f "$ORIGO_PREVIOUS_API_BASELINE" ]]; then
    echo "ERROR: previous shell API baseline does not exist: $ORIGO_PREVIOUS_API_BASELINE" >&2
    exit 1
  fi
  CURRENT="$(mktemp)"
  trap 'rm -f "$CURRENT"' EXIT
  dotnet run --project tools/ApiInventoryTool -- generate \
    "${ASSEMBLY_ARGS[@]}" "${REFERENCE_ARGS[@]}" --output "$CURRENT"
  dotnet run --project tools/ApiInventoryTool -- compare \
    --previous "$ORIGO_PREVIOUS_API_BASELINE" --current "$CURRENT"
fi
echo "Shell API inventory: OK"
