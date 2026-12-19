#!/usr/bin/env bash
# Build the self-contained playable Match-3 demo packages for a release.
# Usage: package-release.sh <version> <artifacts-dir>
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$ROOT/scripts/bash/dotnet-env.sh"
PROJECT="$ROOT/samples/Match3Demo/Origo.Match3Demo"
VERSION="${1:?version required (x.y.z or x.y.z-suffix)}"
ARTIFACTS="${2:?artifacts directory required}"
GODOT="$(bash "$ROOT/scripts/bash/download-godot.sh")"
mkdir -p "$ARTIFACTS"
ARTIFACTS="$(cd "$ARTIFACTS" && pwd)"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "${WORK}/linux" "${WORK}/windows" "${WORK}/macos"

dotnet build "$PROJECT/Origo.Match3Demo.csproj" --configuration Release --nologo -v minimal

"$GODOT" --headless --path "$PROJECT" --editor --quit

export_platform() {
    local preset="$1"
    local output="$2"
    mkdir -p "$(dirname "$output")"
    "$GODOT" --headless --path "$PROJECT" --export-release "$preset" "$output"
}

export_platform "Linux" "${WORK}/linux/OrigoMatch3Demo.x86_64"
export_platform "Windows" "${WORK}/windows/OrigoMatch3Demo.exe"
export_platform "macOS" "${WORK}/macos/OrigoMatch3Demo.app"

test -x "${WORK}/linux/OrigoMatch3Demo.x86_64"
test -f "${WORK}/windows/OrigoMatch3Demo.exe"
macos_executable="$(find "${WORK}/macos/OrigoMatch3Demo.app/Contents/MacOS" \
    -maxdepth 1 -type f -perm -111 -print -quit)"
if [[ -z "$macos_executable" ]]; then
    echo "ERROR: macOS Match-3 demo export does not contain the app executable." >&2
    exit 1
fi

for demo_platform in linux windows macos; do
    for demo_assembly in Origo.Match3Demo.dll Origo.Match3Demo.Logic.dll; do
        if [[ -z "$(find "${WORK}/${demo_platform}" -type f \
            -name "${demo_assembly}" -print -quit)" ]]; then
            echo "ERROR: ${demo_platform} Match-3 demo package is missing ${demo_assembly}." >&2
            exit 1
        fi
    done
done

cat > "${WORK}/README.txt" <<'README'
Origo Match-3 Demo (3D)

Self-contained playable package. Launch the platform executable:
  Linux:   ./OrigoMatch3Demo.x86_64
  Windows: OrigoMatch3Demo.exe
  macOS:   OrigoMatch3Demo.app

The package includes the Godot runtime and the game's .NET assemblies.
README
cp "${WORK}/README.txt" "${WORK}/linux/README.txt"
cp "${WORK}/README.txt" "${WORK}/windows/README.txt"
cp "${WORK}/README.txt" "${WORK}/macos/README.txt"

rm -f \
    "${ARTIFACTS}/origo-match3-demo-${VERSION}-linux-x86_64.tar.gz" \
    "${ARTIFACTS}/origo-match3-demo-${VERSION}-windows-x86_64.zip" \
    "${ARTIFACTS}/origo-match3-demo-${VERSION}-macos-universal.zip"
tar -C "${WORK}/linux" -czf \
    "${ARTIFACTS}/origo-match3-demo-${VERSION}-linux-x86_64.tar.gz" .
( cd "${WORK}/windows" && zip -rq "${ARTIFACTS}/origo-match3-demo-${VERSION}-windows-x86_64.zip" . )
( cd "${WORK}/macos" && zip -rq "${ARTIFACTS}/origo-match3-demo-${VERSION}-macos-universal.zip" OrigoMatch3Demo.app README.txt )

archive_contains() {
    local label="$1"
    local pattern="$2"
    shift 2
    if ! "$@" | grep -E "$pattern" >/dev/null; then
        echo "ERROR: ${label} Match-3 demo archive failed its structure check: ${pattern}" >&2
        exit 1
    fi
}

archive_contains "Linux" '(^|/)OrigoMatch3Demo\.x86_64$' tar -tzf "${ARTIFACTS}/origo-match3-demo-${VERSION}-linux-x86_64.tar.gz"
archive_contains "Linux" '(^|/)data_Origo\.Match3Demo_.*/Origo\.Match3Demo\.dll$' tar -tzf "${ARTIFACTS}/origo-match3-demo-${VERSION}-linux-x86_64.tar.gz"
archive_contains "Windows" '(^|/)OrigoMatch3Demo\.exe$' unzip -Z1 "${ARTIFACTS}/origo-match3-demo-${VERSION}-windows-x86_64.zip"
archive_contains "Windows" '(^|/)data_Origo\.Match3Demo_.*/Origo\.Match3Demo\.dll$' unzip -Z1 "${ARTIFACTS}/origo-match3-demo-${VERSION}-windows-x86_64.zip"
archive_contains "macOS" 'OrigoMatch3Demo\.app/Contents/MacOS/[^/]+$' unzip -Z1 "${ARTIFACTS}/origo-match3-demo-${VERSION}-macos-universal.zip"
archive_contains "macOS" 'data_Origo\.Match3Demo_.*/Origo\.Match3Demo\.dll$' unzip -Z1 "${ARTIFACTS}/origo-match3-demo-${VERSION}-macos-universal.zip"

echo "Packaged Match-3 demo artifacts for version ${VERSION} into ${ARTIFACTS}"
