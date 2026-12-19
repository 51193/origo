#!/usr/bin/env bash
# Regression tests for the EvolutionDemo and Match3Demo release packagers
# (samples/<Demo>/Origo.<Demo>/package-release.sh).
#
# The Release workflow invokes each demo packager from the repository root with
# a relative "./artifacts" path, while the platform archives are exported and
# zipped from temporary directories. The real packaging, archive layout, path
# handling, and .NET payload assertions run here; the .NET build and the Godot
# engine are replaced with stubs so the regression stays inside the Bash lint
# gate.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
FIXTURE="$(mktemp -d "${TMPDIR:-/tmp}/origo-demo-release.XXXXXX")"
cleanup() {
    rm -rf "$FIXTURE"
}
trap cleanup EXIT

VERSION="0.1.1"
PACKAGER_NAME="package-release.sh"

FAIL() {
    echo "ERROR: $*" >&2
    exit 1
}

# A curated PATH: the tools the packagers need, without a real .NET SDK or
# Godot engine, so this test controls both external boundaries.
BIN="$FIXTURE/bin"
mkdir -p "$BIN"
for tool in bash cat chmod cp dirname find grep gzip head ls mktemp mkdir rm sed tar unzip zip; do
    tool_path="$(command -v "$tool" || true)"
    [[ -n "$tool_path" ]] || FAIL "required tool is missing: $tool"
    ln -s "$tool_path" "$BIN/$tool"
done
printf '#!/bin/sh\nexit 0\n' > "$BIN/dotnet"
chmod +x "$BIN/dotnet"

assert_project_prerequisites() {
    local rel_dir="$1"
    local asm_prefix="$2"
    local project_dir="$ROOT/$rel_dir"

    [[ -f "$project_dir/${asm_prefix}.sln" ]] \
        || FAIL "${asm_prefix} is missing the solution file Godot exports from"
    grep -qF "\"${asm_prefix}.csproj\"" "$project_dir/${asm_prefix}.sln" \
        || FAIL "${asm_prefix} solution does not reference the demo project"
    grep -qxF 'textures/vram_compression/import_etc2_astc=true' \
        "$project_dir/project.godot" \
        || FAIL "${asm_prefix} does not enable the ETC2/ASTC import flag required by the macOS universal export"

    # Under `set -o pipefail`, piping an archive listing into `grep -q` closes
    # the pipe on the first match while tar/unzip is still writing and can fail
    # a passing check with a spurious write error.
    if grep -nE '\|[[:space:]]*grep[[:space:]]+-q' \
        "$project_dir/$PACKAGER_NAME" >/dev/null; then
        FAIL "${asm_prefix} package-release.sh pipes an archive listing into grep -q"
    fi
}

write_fake_demo_root() {
    local fake_root="$1"
    local rel_dir="$2"
    local asm_prefix="$3"
    local macos_bin="$4"
    local omit_payload_platform="$5"
    local omit_macos_executable="$6"

    mkdir -p "$fake_root/$rel_dir" "$fake_root/scripts/bash"
    cp "$ROOT/$rel_dir/$PACKAGER_NAME" "$fake_root/$rel_dir/$PACKAGER_NAME"
    printf '#!/usr/bin/env bash\n' > "$fake_root/scripts/bash/dotnet-env.sh"
    cat > "$fake_root/scripts/bash/download-godot.sh" <<EOF
#!/usr/bin/env bash
printf '%s\\n' "$fake_root/godot"
EOF
    chmod +x "$fake_root/scripts/bash/download-godot.sh"
    cat > "$fake_root/godot" <<EOF
#!/usr/bin/env bash
set -euo pipefail
asm_prefix='$asm_prefix'
macos_bin='$macos_bin'
omit_payload_platform='$omit_payload_platform'
omit_macos_executable=$omit_macos_executable
preset=""
output=""
while ((\$# > 0)); do
    case "\$1" in
        --export-release)
            preset="\$2"
            output="\$3"
            shift 3
            ;;
        *)
            shift
            ;;
    esac
done
[[ -n "\$output" ]] || exit 0
add_payload() {
    local directory="\$1"
    mkdir -p "\$directory"
    printf 'fixture assembly %s\n' "\$preset" > "\$directory/\${asm_prefix}.dll"
    printf 'fixture logic assembly\n' > "\$directory/\${asm_prefix}.Logic.dll"
}
if [[ "\$preset" == "macOS" ]]; then
    mkdir -p "\$output/Contents/MacOS"
    if [[ "\$omit_macos_executable" != true ]]; then
        printf 'fixture macOS\n' > "\$output/Contents/MacOS/\${macos_bin}"
        chmod +x "\$output/Contents/MacOS/\${macos_bin}"
    fi
    if [[ "\$omit_payload_platform" != macOS ]]; then
        add_payload "\$output/Contents/Resources/data_\${asm_prefix}_macos_arm64"
        add_payload "\$output/Contents/Resources/data_\${asm_prefix}_macos_x86_64"
    fi
else
    mkdir -p "\$(dirname "\$output")"
    printf 'fixture %s\n' "\$preset" > "\$output"
    chmod +x "\$output"
    case "\$preset" in
        Linux) data_dir="\$(dirname "\$output")/data_\${asm_prefix}_linuxbsd_x86_64" ;;
        Windows) data_dir="\$(dirname "\$output")/data_\${asm_prefix}_windows_x86_64" ;;
        *) echo "unexpected preset: \$preset" >&2; exit 1 ;;
    esac
    if [[ "\$omit_payload_platform" != "\$preset" ]]; then
        add_payload "\$data_dir"
    fi
fi
EOF
    chmod +x "$fake_root/godot"
}

run_packager() {
    local label="$1"
    local fake_root="$2"
    local rel_dir="$3"
    local directory="$4"
    shift 4
    local output code
    set +e
    output="$( cd "$directory" \
        && PATH="$BIN" bash "$fake_root/$rel_dir/$PACKAGER_NAME" "$@" 2>&1 )"
    code=$?
    set -e
    if [[ $code -ne 0 ]]; then
        FAIL "$label: demo packager failed (exit ${code}):
$output"
    fi
}

assert_no_archives() {
    local label="$1"
    local artifacts="$2"
    [[ -z "$(find "$artifacts" -mindepth 1 -maxdepth 1 -print 2>/dev/null)" ]] \
        || FAIL "$label: broken demo package was archived:
$(find "$artifacts" -mindepth 1 -maxdepth 1 -print | sort)"
}

expect_export_failure() {
    local label="$1"
    local fake_root="$2"
    local rel_dir="$3"
    local diagnostic="$4"
    local output code
    set +e
    output="$( cd "$fake_root" \
        && PATH="$BIN" bash "$fake_root/$rel_dir/$PACKAGER_NAME" \
            "$VERSION" ./artifacts 2>&1 )"
    code=$?
    set -e
    [[ $code -ne 0 ]] || FAIL "$label: expected the packager to fail:
$output"
    grep -qF "$diagnostic" <<<"$output" \
        || FAIL "$label: missing diagnostic '${diagnostic}':
$output"
    assert_no_archives "$label" "$fake_root/artifacts"
}

assert_demo_archives() {
    local label="$1"
    local artifacts="$2"
    local archive_prefix="$3"
    local exe_prefix="$4"
    local asm_regex="$5"
    local linux_archive="$artifacts/${archive_prefix}-${VERSION}-linux-x86_64.tar.gz"
    local windows_archive="$artifacts/${archive_prefix}-${VERSION}-windows-x86_64.zip"
    local macos_archive="$artifacts/${archive_prefix}-${VERSION}-macos-universal.zip"
    local archive

    for archive in "$linux_archive" "$windows_archive" "$macos_archive"; do
        [[ -s "$archive" ]] || FAIL "$label: missing or empty ${archive}"
    done
    [[ "$(find "$artifacts" -mindepth 1 -maxdepth 1 -type f | wc -l)" -eq 3 ]] \
        || FAIL "$label: expected exactly three demo archives in ${artifacts}:
$(find "$artifacts" -mindepth 1 -maxdepth 1 -type f | sort)"

    tar -tzf "$linux_archive" | grep -E "(^|/)${exe_prefix}\\.x86_64\$" >/dev/null \
        || FAIL "$label: Linux archive does not carry ${exe_prefix}.x86_64"
    unzip -Z1 "$windows_archive" | grep -E "(^|/)${exe_prefix}\\.exe\$" >/dev/null \
        || FAIL "$label: Windows archive does not carry ${exe_prefix}.exe"
    unzip -Z1 "$macos_archive" \
        | grep -E "${exe_prefix}\\.app/Contents/MacOS/[^/]+\$" >/dev/null \
        || FAIL "$label: macOS archive does not carry the app executable"
    tar -tzf "$linux_archive" | grep -E '(^|/)README\.txt$' >/dev/null \
        || FAIL "$label: Linux archive is missing README.txt"
    unzip -Z1 "$windows_archive" | grep -E '(^|/)README\.txt$' >/dev/null \
        || FAIL "$label: Windows archive is missing README.txt"
    unzip -Z1 "$macos_archive" | grep -E '(^|/)README\.txt$' >/dev/null \
        || FAIL "$label: macOS archive is missing README.txt"

    tar -tzf "$linux_archive" \
        | grep -E "(^|/)data_${asm_regex}_.*/${asm_regex}\\.dll\$" >/dev/null \
        || FAIL "$label: Linux archive is missing the .NET publish payload"
    unzip -Z1 "$windows_archive" \
        | grep -E "(^|/)data_${asm_regex}_.*/${asm_regex}\\.dll\$" >/dev/null \
        || FAIL "$label: Windows archive is missing the .NET publish payload"
    unzip -Z1 "$macos_archive" \
        | grep -E "data_${asm_regex}_.*/${asm_regex}\\.dll\$" >/dev/null \
        || FAIL "$label: macOS archive is missing the .NET publish payload"
}

verify_demo_packager() {
    local slug="$1"
    local rel_dir="$2"
    local asm_prefix="$3"
    local asm_regex="$4"
    local archive_prefix="$5"
    local exe_prefix="$6"
    local macos_bin="$7"
    local msg_prefix="$8"

    assert_project_prerequisites "$rel_dir" "$asm_prefix"

    local fake_root="$FIXTURE/${slug}-repo"
    write_fake_demo_root "$fake_root" "$rel_dir" "$asm_prefix" "$macos_bin" "" false
    run_packager "${slug} relative artifacts path" "$fake_root" "$rel_dir" "$fake_root" \
        "$VERSION" ./artifacts
    assert_demo_archives "${slug} relative artifacts path" "$fake_root/artifacts" \
        "$archive_prefix" "$exe_prefix" "$asm_regex"

    mkdir -p "$FIXTURE/${slug}-elsewhere"
    run_packager "${slug} absolute artifacts path" "$fake_root" "$rel_dir" \
        "$FIXTURE/${slug}-elsewhere" "$VERSION" "$FIXTURE/${slug}-absolute-artifacts"
    assert_demo_archives "${slug} absolute artifacts path" "$FIXTURE/${slug}-absolute-artifacts" \
        "$archive_prefix" "$exe_prefix" "$asm_regex"

    while read -r platform preset; do
        local broken_root="$FIXTURE/${slug}-broken-${platform}"
        write_fake_demo_root "$broken_root" "$rel_dir" "$asm_prefix" "$macos_bin" "$preset" false
        expect_export_failure "${slug} missing ${platform} .NET payload" "$broken_root" "$rel_dir" \
            "ERROR: ${platform} ${msg_prefix}demo package is missing ${asm_prefix}.dll."
    done <<'PLATFORMS'
linux Linux
windows Windows
macos macOS
PLATFORMS

    local no_exec_root="$FIXTURE/${slug}-broken-macos-exec"
    write_fake_demo_root "$no_exec_root" "$rel_dir" "$asm_prefix" "$macos_bin" "" true
    expect_export_failure "${slug} missing macOS app executable" "$no_exec_root" "$rel_dir" \
        "ERROR: macOS ${msg_prefix}demo export does not contain the app executable."

    set +e
    local output code
    output="$( cd "$fake_root" && PATH="$BIN" bash "$fake_root/$rel_dir/$PACKAGER_NAME" 2>&1 )"
    code=$?
    set -e
    [[ $code -ne 0 ]] || FAIL "${slug}: missing arguments must fail"
    grep -qF "version required" <<<"$output" \
        || FAIL "${slug}: missing version diagnostic:
$output"

    set +e
    output="$( cd "$fake_root" && PATH="$BIN" bash "$fake_root/$rel_dir/$PACKAGER_NAME" "$VERSION" 2>&1 )"
    code=$?
    set -e
    [[ $code -ne 0 ]] || FAIL "${slug}: missing artifacts directory must fail"
    grep -qF "artifacts directory required" <<<"$output" \
        || FAIL "${slug}: missing artifacts directory diagnostic:
$output"
}

verify_demo_packager \
    "evolution" \
    "samples/EvolutionDemo/Origo.EvolutionDemo" \
    "Origo.EvolutionDemo" \
    'Origo\.EvolutionDemo' \
    "origo-evolution-demo" \
    "OrigoEvolutionDemo" \
    "Origo Evolution Demo" \
    ""

verify_demo_packager \
    "match3" \
    "samples/Match3Demo/Origo.Match3Demo" \
    "Origo.Match3Demo" \
    'Origo\.Match3Demo' \
    "origo-match3-demo" \
    "OrigoMatch3Demo" \
    "OrigoMatch3Demo" \
    "Match-3 "

echo "Demo release packagers (EvolutionDemo + Match3Demo): OK"
