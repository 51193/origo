#!/usr/bin/env bash
# Download the Godot mono binary matching the Godot.NET.Sdk version
# pinned in Origo.GodotAdapter.csproj.
# `--print-version [<csproj>]` prints a pinned version and exits without
# downloading, so callers do not repeat the csproj parse (see below).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"

CSPROJ="$ROOT/Origo.GodotAdapter/Origo.GodotAdapter.csproj"
GODOT_CACHE_DIR="$ROOT/.godot_binary"

# Print the Godot.NET.Sdk version pinned in a csproj, e.g. "4.8.0".
# This is the only pin parser in the repository: the integration-test and
# package-consumer projects ask this script for the adapter (authority) version
# through --print-version instead of repeating the sed, so the pins cannot be
# parsed by divergent rules. Both failure messages and the exit status are kept
# for the download path and --print-version callers alike.
# sed -E is used instead of grep -P because macOS ships BSD grep without PCRE.
godot_sdk_version() {
    local csproj="$1"
    local version
    # An unreadable csproj must abort with sed's own status and message, as the
    # previous top-level parse did; inside a function the shell's errexit no
    # longer applies to this assignment, so fail fast explicitly.
    version=$(sed -nE 's#.*Godot\.NET\.Sdk/([0-9]+\.[0-9]+\.[0-9]+).*#\1#p' "$csproj" | head -1) || exit $?
    if [[ -z "$version" ]]; then
        echo "ERROR: Could not parse Godot.NET.Sdk version from $csproj" >&2
        exit 1
    fi
    if ! [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
        echo "ERROR: Parsed version '$version' does not match expected N.N.N format." >&2
        exit 1
    fi
    echo "$version"
}

# --print-version reports a pin and exits before any platform detection or
# download. Without an argument it prints the adapter pin; with a project path
# it prints that project's pin, which callers compare against the adapter pin
# to keep their own mismatch assertions.
if [[ "${1:-}" == "--print-version" ]]; then
    godot_sdk_version "${2:-$CSPROJ}"
    exit 0
fi

VERSION=$(godot_sdk_version "$CSPROJ")
# Godot omits the trailing ".0" from release tags and archive names for
# minor releases (e.g. Godot.NET.Sdk 4.8.0 -> release 4.8-stable).
RELEASE_VERSION="${VERSION%.0}"

echo "Godot.NET.Sdk version: $VERSION" >&2

# Determine platform-specific download
case "$(uname -s)" in
    Linux)
        ARCH=$(uname -m)
        if [[ "$ARCH" == "x86_64" ]]; then
            PLATFORM="linux_x86_64"
        elif [[ "$ARCH" == "aarch64" ]]; then
            PLATFORM="linux_arm64"
        else
            echo "ERROR: Unsupported Linux architecture: $ARCH" >&2
            exit 1
        fi
        ;;
    Darwin)
        ARCH=$(uname -m)
        if [[ "$ARCH" == "arm64" ]]; then
            PLATFORM="macos.arm64"
        elif [[ "$ARCH" == "x86_64" ]]; then
            PLATFORM="macos.x86_64"
        else
            echo "ERROR: Unsupported macOS architecture: $ARCH" >&2
            exit 1
        fi
        ;;
    CYGWIN*|MINGW*|MSYS*)
        PLATFORM="win64"
        ;;
    *)
        echo "ERROR: Unsupported OS: $(uname -s)" >&2
        exit 1
        ;;
esac

ARCHIVE="Godot_v${RELEASE_VERSION}-stable_mono_${PLATFORM}.zip"
DOWNLOAD_URL="https://github.com/godotengine/godot-builds/releases/download/${RELEASE_VERSION}-stable/${ARCHIVE}"
EXTRACT_DIR="${GODOT_CACHE_DIR}/${VERSION}"

find_godot_binary() {
    local search_dir="$1"
    local candidate=""
    if [[ "$PLATFORM" == "win64" ]]; then
        # Prefer the console wrapper on Windows so headless stdout/stderr are
        # attached to the calling shell instead of silently dropped. Consume the
        # full stream via awk rather than piping to head -1 (SIGPIPE under
        # pipefail) or using GNU-only find -quit (unsupported on macOS BSD find).
        candidate=$(find "$search_dir" -maxdepth 5 -type f -name "Godot*console*.exe" -print | awk 'NR == 1 { first = $0 } END { if (NR) print first }')
        if [[ -z "$candidate" ]]; then
            candidate=$(find "$search_dir" -maxdepth 5 -type f -name "Godot*.exe" -print | awk 'NR == 1 { first = $0 } END { if (NR) print first }')
        fi
    else
        candidate=$(find "$search_dir" -maxdepth 5 -type f -perm -111 -name "Godot*" ! -name "*.pdb" ! -name "*.xml" ! -name "*.dll" ! -name "*.zip" -print | awk 'NR == 1 { first = $0 } END { if (NR) print first }')
    fi
    printf '%s\n' "$candidate"
}

if [[ -d "$EXTRACT_DIR" ]]; then
    GODOT_BIN=$(find_godot_binary "$EXTRACT_DIR")
    if [[ -n "$GODOT_BIN" ]] && [[ -x "$GODOT_BIN" ]]; then
        echo "Godot binary cached: $GODOT_BIN" >&2
        echo "$GODOT_BIN"
        exit 0
    fi
fi

# The cache is cold, so the archive has to be verified and unpacked below:
# check pinned checksums and required tools before downloading.
if ! command -v unzip &> /dev/null; then
    echo "ERROR: unzip is required to extract $ARCHIVE; install unzip or warm the cache at $EXTRACT_DIR." >&2
    exit 1
fi

CHECKSUMS="$ROOT/scripts/bash/godot-binaries.sha512"
if [[ ! -f "$CHECKSUMS" ]]; then
    echo "ERROR: Missing pinned Godot binary checksums: $CHECKSUMS" >&2
    exit 1
fi
EXPECTED_SHA512="$(awk -v archive="$ARCHIVE" '{ sub(/\r$/, "") } !/^[[:space:]]*#/ && NF == 2 && length($1) == 128 && $1 ~ /^[0-9a-fA-F]+$/ && $2 == archive { print tolower($1); exit }' "$CHECKSUMS")"
if [[ -z "$EXPECTED_SHA512" ]]; then
    echo "ERROR: No pinned SHA-512 checksum for $ARCHIVE in $CHECKSUMS" >&2
    echo "Update scripts/bash/godot-binaries.sha512 with the Godot.NET.Sdk pin." >&2
    exit 1
fi

if ! command -v sha512sum &> /dev/null && ! command -v shasum &> /dev/null; then
    echo "ERROR: sha512sum or shasum is required to verify $ARCHIVE." >&2
    exit 1
fi

echo "Downloading Godot $VERSION for $PLATFORM..." >&2
echo "URL: $DOWNLOAD_URL" >&2

mkdir -p "$EXTRACT_DIR"

if command -v curl &> /dev/null; then
    curl -fSL --progress-bar -o "$EXTRACT_DIR/$ARCHIVE" "$DOWNLOAD_URL"
elif command -v wget &> /dev/null; then
    wget -q --show-progress -O "$EXTRACT_DIR/$ARCHIVE" "$DOWNLOAD_URL"
else
    echo "ERROR: Neither curl nor wget found." >&2
    exit 1
fi

verify_sha512() {
    local expected="$1"
    local file="$2"
    local actual=""
    if command -v sha512sum &> /dev/null; then
        actual="$(sha512sum -b "$file" | awk '{ gsub(/^\\/, "", $1); print tolower($1); exit }')"
    else
        actual="$(shasum -b -a 512 "$file" | awk '{ gsub(/^\\/, "", $1); print tolower($1); exit }')"
    fi
    [[ -n "$actual" && "$actual" == "$expected" ]]
}

if ! verify_sha512 "$EXPECTED_SHA512" "$EXTRACT_DIR/$ARCHIVE"; then
    rm -f "$EXTRACT_DIR/$ARCHIVE"
    echo "ERROR: SHA-512 checksum mismatch for $ARCHIVE; removed downloaded archive." >&2
    exit 1
fi

echo "Extracting..." >&2
unzip -qo "$EXTRACT_DIR/$ARCHIVE" -d "$EXTRACT_DIR"

GODOT_BIN=$(find_godot_binary "$EXTRACT_DIR")
if [[ -z "$GODOT_BIN" ]]; then
    echo "ERROR: Could not find Godot binary in extracted files." >&2
    ls -la "$EXTRACT_DIR" >&2
    exit 1
fi

chmod +x "$GODOT_BIN"
echo "Godot binary ready: $GODOT_BIN" >&2
echo "$GODOT_BIN"
