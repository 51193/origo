#!/usr/bin/env bash
# Build an itch.io-ready WebAssembly (HTML5) zip archive for a playable demo.
# Usage: package-demo-web.sh <evolution|match3> <version> <artifacts-dir>
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/bash/dotnet-env.sh
source "$ROOT/scripts/bash/dotnet-env.sh"

DEMO="${1:-}"
VERSION="${2:-}"
ARTIFACTS="${3:-}"

if [[ -z "$DEMO" || -z "$VERSION" || -z "$ARTIFACTS" ]]; then
    echo "ERROR: usage: $0 <evolution|match3> <version> <artifacts-dir>" >&2
    exit 2
fi

case "$DEMO" in
    evolution)
        PROJECT="$ROOT/samples/EvolutionDemo/Origo.EvolutionDemo"
        WEB_CSPROJ="$PROJECT/Origo.EvolutionDemo.Web/Origo.EvolutionDemo.Web.csproj"
        ASM_PREFIX="Origo.EvolutionDemo"
        ARCHIVE_NAME="origo-evolution-demo-${VERSION}-web.zip"
        ;;
    match3)
        PROJECT="$ROOT/samples/Match3Demo/Origo.Match3Demo"
        WEB_CSPROJ="$PROJECT/Origo.Match3Demo.Web/Origo.Match3Demo.Web.csproj"
        ASM_PREFIX="Origo.Match3Demo"
        ARCHIVE_NAME="origo-match3-demo-${VERSION}-web.zip"
        ;;
    *)
        echo "ERROR: unsupported demo '${DEMO}' (expected 'evolution' or 'match3')." >&2
        exit 2
        ;;
esac

if [[ ! -f "$WEB_CSPROJ" ]]; then
    echo "ERROR: Web host project not found: $WEB_CSPROJ" >&2
    exit 1
fi

GODOT="$(bash "$ROOT/scripts/bash/download-godot.sh")"
mkdir -p "$ARTIFACTS"
ARTIFACTS="$(cd "$ARTIFACTS" && pwd)"

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
OUT_DIR="${WORK}/web"
mkdir -p "$OUT_DIR"

dotnet publish "$WEB_CSPROJ" \
    --configuration Release \
    -p:OrigoWebBuild=true \
    -p:GodotEditor="$GODOT" \
    -p:TwoDogExternalGodotEditor="$GODOT" \
    -p:WasmAppDir="$OUT_DIR" \
    --nologo \
    -v minimal

for required_file in \
    "index.html" \
    "godot.wasm" \
    "godot.pck" \
    "_framework/dotnet.js" \
    "_framework/${ASM_PREFIX}.wasm" \
    "_framework/${ASM_PREFIX}.Logic.wasm"; do
    if [[ ! -s "${OUT_DIR}/${required_file}" ]]; then
        echo "ERROR: ${DEMO} web package is missing ${required_file}." >&2
        exit 1
    fi
done

ARCHIVE_PATH="${ARTIFACTS}/${ARCHIVE_NAME}"
rm -f "$ARCHIVE_PATH"
# Exclude precompressed .br/.gz siblings: itch.io and standard zip hosts serve
# the uncompressed paths referenced by index.html (with transport compression),
# and zipping .br/.gz copies would bloat the upload archive.
( cd "$OUT_DIR" && zip -rq "$ARCHIVE_PATH" . -x '*.br' -x '*.gz' )

# Consume the full listing stream rather than piping to `grep -q` under
# `set -o pipefail`.
archive_contains() {
    local pattern="$1"
    if ! unzip -Z1 "$ARCHIVE_PATH" | grep -E "$pattern" >/dev/null; then
        echo "ERROR: ${DEMO} web archive failed its structure check: ${pattern}" >&2
        exit 1
    fi
}

archive_contains '^index\.html$'
archive_contains '^godot\.wasm$'
archive_contains '^godot\.pck$'
archive_contains "^_framework/${ASM_PREFIX//./\\.}\\.wasm\$"
archive_contains "^_framework/${ASM_PREFIX//./\\.}\\.Logic\\.wasm\$"

echo "Packaged ${DEMO} web archive for version ${VERSION}:"
ls -lh "$ARCHIVE_PATH"
