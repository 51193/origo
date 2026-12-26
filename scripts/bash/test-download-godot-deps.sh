#!/usr/bin/env bash
# Regression tests for the dependency handling in scripts/bash/download-godot.sh.
#
# A cold cache unpacks the engine archive, so the script must report a missing
# unzip before it starts downloading instead of failing inside the extraction
# with a bare "command not found"; a warm cache must keep working without
# unzip and without a download tool.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"

FAIL() {
    echo "ERROR: $*" >&2
    exit 1
}

WORK=$(mktemp -d "${TMPDIR:-/tmp}/origo-download-godot.XXXXXX")
cleanup() {
    rm -rf "$WORK"
}
trap cleanup EXIT

# The script resolves its project root from its own location and parses the
# adapter csproj, so give it a throwaway root that carries the same pin.
mkdir -p "$WORK/root/scripts/bash" "$WORK/root/Origo.GodotAdapter" "$WORK/bin"
cp "$ROOT/scripts/bash/download-godot.sh" "$WORK/root/scripts/bash/download-godot.sh"
cp "$ROOT/scripts/bash/godot-binaries.sha512" "$WORK/root/scripts/bash/godot-binaries.sha512"
printf '<Project Sdk="Godot.NET.Sdk/4.8.0"></Project>\n' \
    > "$WORK/root/Origo.GodotAdapter/Origo.GodotAdapter.csproj"

# A curated PATH: thin exec wrappers around the platform tools the script needs
# (keeping MSYS2/Windows executables next to their runtime DLLs instead of
# copying binaries via ln -s), with no unzip, curl, or wget until explicitly added.
wrap_tool() {
    local name="$1"
    local resolved
    resolved="$(command -v "$name")"
    cat > "$WORK/bin/$name" <<WRAP_EOF
#!/bin/sh
exec "${resolved}" "\$@"
WRAP_EOF
    chmod +x "$WORK/bin/$name"
}

for tool in bash dirname uname sed head find mkdir chmod awk rm; do
    wrap_tool "$tool"
done
if command -v sha512sum >/dev/null 2>&1; then
    wrap_tool sha512sum
elif command -v shasum >/dev/null 2>&1; then
    wrap_tool shasum
fi

run_script() {
    PATH="$WORK/bin" bash "$WORK/root/scripts/bash/download-godot.sh" 2>&1
}

# Cold cache without unzip: the dependency is reported up front and the
# download never starts.
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -ne 0 ]] || FAIL "a cold cache without unzip must fail: $OUTPUT"
grep -q "unzip is required" <<<"$OUTPUT" \
    || FAIL "missing the unzip dependency message: $OUTPUT"
if grep -q "Downloading Godot" <<<"$OUTPUT"; then
    FAIL "the download started before the unzip check: $OUTPUT"
fi

# Cold cache with unzip but without curl/wget: the download-tool message is the
# next failure, which shows the unzip and checksum-pin checks run first.
printf '#!/bin/sh\nexit 0\n' > "$WORK/bin/unzip"
chmod +x "$WORK/bin/unzip"
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -ne 0 ]] || FAIL "a cold cache without curl/wget must fail: $OUTPUT"
grep -q "Neither curl nor wget" <<<"$OUTPUT" \
    || FAIL "missing the download-tool message: $OUTPUT"

# Missing pinned checksum entry (or comments mentioning archive names) fails before starting a download.
cat > "$WORK/root/scripts/bash/godot-binaries.sha512" <<'COMMENT_EOF'
# Godot_v4.8-stable_mono_linux_arm64.zip
# Godot_v4.8-stable_mono_linux_x86_64.zip
# Godot_v4.8-stable_mono_macos.arm64.zip
# Godot_v4.8-stable_mono_macos.x86_64.zip
# Godot_v4.8-stable_mono_win64.zip
# empty checksum manifest
COMMENT_EOF
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -ne 0 ]] || FAIL "missing pinned SHA-512 must fail: $OUTPUT"
grep -q "No pinned SHA-512 checksum" <<<"$OUTPUT" \
    || FAIL "missing pinned-checksum error message: $OUTPUT"
cp "$ROOT/scripts/bash/godot-binaries.sha512" "$WORK/root/scripts/bash/godot-binaries.sha512"

# CRLF line endings in godot-binaries.sha512 (e.g. Windows checkout) must still parse cleanly.
awk '{ printf "%s\r\n", $0 }' "$ROOT/scripts/bash/godot-binaries.sha512" \
    > "$WORK/root/scripts/bash/godot-binaries.sha512"
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -ne 0 ]] || FAIL "CRLF manifest without curl/wget must still fail at download tool: $OUTPUT"
grep -q "Neither curl nor wget" <<<"$OUTPUT" \
    || FAIL "CRLF manifest failed before download-tool check: $OUTPUT"
cp "$ROOT/scripts/bash/godot-binaries.sha512" "$WORK/root/scripts/bash/godot-binaries.sha512"

# Missing sha512sum/shasum must fail before starting a download.
rm -f "$WORK/bin/sha512sum" "$WORK/bin/shasum"
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -ne 0 ]] || FAIL "missing sha512sum/shasum must fail: $OUTPUT"
grep -q "sha512sum or shasum is required" <<<"$OUTPUT" \
    || FAIL "missing sha512sum/shasum error message: $OUTPUT"
if command -v sha512sum >/dev/null 2>&1; then
    wrap_tool sha512sum
elif command -v shasum >/dev/null 2>&1; then
    wrap_tool shasum
fi

# Tampered download must fail SHA-512 verification before unzip runs.
cat > "$WORK/bin/curl" <<'CURL_EOF'
#!/bin/sh
out=""
while [ $# -gt 0 ]; do
    if [ "$1" = "-o" ]; then
        out="$2"
        shift 2
    else
        shift
    fi
done
printf 'tampered payload\n' > "$out"
CURL_EOF
chmod +x "$WORK/bin/curl"
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -ne 0 ]] || FAIL "tampered download must fail SHA-512 verification: $OUTPUT"
grep -q "SHA-512 checksum mismatch" <<<"$OUTPUT" \
    || FAIL "missing SHA-512 mismatch error message: $OUTPUT"
if [[ -n "$(find "$WORK/root/.godot_binary/4.8.0" -name '*.zip' -print)" ]]; then
    FAIL "tampered zip archive was not removed after SHA-512 failure"
fi

# Matching SHA-512 download passes verification and extracts cleanly.
PAYLOAD_HASH="$(printf 'tampered payload\n' | { sha512sum -b 2>/dev/null || shasum -b -a 512; } | awk '{ gsub(/^\\/, "", $1); print tolower($1); exit }')"
cat > "$WORK/root/scripts/bash/godot-binaries.sha512" <<SHA_EOF
${PAYLOAD_HASH}  Godot_v4.8-stable_mono_linux_arm64.zip
${PAYLOAD_HASH}  Godot_v4.8-stable_mono_linux_x86_64.zip
${PAYLOAD_HASH}  Godot_v4.8-stable_mono_macos.arm64.zip
${PAYLOAD_HASH}  Godot_v4.8-stable_mono_macos.x86_64.zip
${PAYLOAD_HASH}  Godot_v4.8-stable_mono_win64.zip
SHA_EOF
cat > "$WORK/bin/unzip" <<'UNZIP_EOF'
#!/bin/sh
dest=""
while [ $# -gt 0 ]; do
    if [ "$1" = "-d" ]; then
        dest="$2"
        shift 2
    else
        shift
    fi
done
mkdir -p "$dest/engine"
printf '#!/bin/sh\nexit 0\n' > "$dest/engine/Godot_v4.8-stable_mono_linux.x86_64"
printf '#!/bin/sh\nexit 0\n' > "$dest/engine/Godot_v4.8-stable_mono_win64_console.exe"
chmod +x "$dest/engine/Godot_v4.8-stable_mono_linux.x86_64" "$dest/engine/Godot_v4.8-stable_mono_win64_console.exe"
UNZIP_EOF
chmod +x "$WORK/bin/unzip"
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -eq 0 ]] || FAIL "matching SHA-512 download must pass verification and extract: $OUTPUT"
rm -rf "$WORK/root/.godot_binary" "$WORK/bin/curl" "$WORK/bin/unzip"
cp "$ROOT/scripts/bash/godot-binaries.sha512" "$WORK/root/scripts/bash/godot-binaries.sha512"

# Warm cache: the cached engine is reused without unzip or a download tool.
CACHED="$WORK/root/.godot_binary/4.8.0/engine"
mkdir -p "$CACHED"
printf '#!/bin/sh\nexit 0\n' > "$CACHED/Godot_v4.8-stable_mono_linux.x86_64"
printf '#!/bin/sh\nexit 0\n' > "$CACHED/Godot_v4.8-stable_mono_win64_console.exe"
chmod +x "$CACHED/Godot_v4.8-stable_mono_linux.x86_64" "$CACHED/Godot_v4.8-stable_mono_win64_console.exe"
set +e
OUTPUT=$(run_script)
STATUS=$?
set -e
[[ $STATUS -eq 0 ]] || FAIL "a warm cache must be used without unzip: $OUTPUT"
grep -q "Godot binary cached" <<<"$OUTPUT" \
    || FAIL "the warm cache path did not report the cached binary: $OUTPUT"

echo "Download-godot dependency handling: OK"
