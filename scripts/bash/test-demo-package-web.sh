#!/usr/bin/env bash
# Regression tests for scripts/bash/package-demo-web.sh.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
FIXTURE="$(mktemp -d "${TMPDIR:-/tmp}/origo-demo-web.XXXXXX")"
cleanup() {
    rm -rf "$FIXTURE"
}
trap cleanup EXIT

VERSION="0.2.0"

FAIL() {
    echo "ERROR: $*" >&2
    exit 1
}

BIN="$FIXTURE/bin"
mkdir -p "$BIN"
for tool in basename bash cat chmod cp dirname find grep ls mktemp mkdir rm sed unzip zip; do
    tool_path="$(command -v "$tool" || true)"
    [[ -n "$tool_path" ]] || FAIL "required tool is missing: $tool"
    ln -s "$tool_path" "$BIN/$tool"
done

cat > "$BIN/dotnet" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
out_dir=""
csproj=""
for arg in "$@"; do
    case "$arg" in
        -p:WasmAppDir=*) out_dir="${arg#-p:WasmAppDir=}" ;;
        *.csproj) csproj="$arg" ;;
    esac
done
[[ -n "$out_dir" ]] || { echo "missing WasmAppDir" >&2; exit 1; }
asm_prefix="$(basename "$csproj" .Web.csproj)"
mkdir -p "$out_dir/_framework"
printf '<!doctype html>\n' > "$out_dir/index.html"
printf 'wasm\n' > "$out_dir/godot.wasm"
printf 'wasm-br\n' > "$out_dir/godot.wasm.br"
printf 'pck\n' > "$out_dir/godot.pck"
printf 'pck-gz\n' > "$out_dir/godot.pck.gz"
printf 'js\n' > "$out_dir/_framework/dotnet.js"
if [[ "${OMIT_FILE:-}" != "app" ]]; then
    printf 'app\n' > "$out_dir/_framework/${asm_prefix}.wasm"
fi
printf 'logic\n' > "$out_dir/_framework/${asm_prefix}.Logic.wasm"
EOF
chmod +x "$BIN/dotnet"

assert_web_project_prerequisites() {
    local rel_dir="$1"
    local asm_prefix="$2"
    local project_dir="$ROOT/$rel_dir"

    [[ -f "$project_dir/${asm_prefix}.Web/${asm_prefix}.Web.csproj" ]] \
        || FAIL "${asm_prefix} is missing Web host project"
    [[ -f "$project_dir/${asm_prefix}.Web/.gdignore" ]] \
        || FAIL "${asm_prefix}.Web is missing .gdignore"
    [[ -f "$project_dir/${asm_prefix}.Web/wwwroot/index.html" ]] \
        || FAIL "${asm_prefix}.Web is missing wwwroot/index.html"
    grep -qF 'name="Web"' "$project_dir/export_presets.cfg" \
        || FAIL "${asm_prefix} export_presets.cfg is missing Web preset"
    grep -qF '*.map' "$project_dir/export_presets.cfg" \
        || FAIL "${asm_prefix} export_presets.cfg Web preset must include *.map"
}

assert_web_project_prerequisites "samples/EvolutionDemo/Origo.EvolutionDemo" "Origo.EvolutionDemo"
assert_web_project_prerequisites "samples/Match3Demo/Origo.Match3Demo" "Origo.Match3Demo"

FAKE_ROOT="$FIXTURE/repo"
mkdir -p \
    "$FAKE_ROOT/scripts/bash" \
    "$FAKE_ROOT/samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.Web" \
    "$FAKE_ROOT/samples/Match3Demo/Origo.Match3Demo/Origo.Match3Demo.Web"
cp "$ROOT/scripts/bash/package-demo-web.sh" "$FAKE_ROOT/scripts/bash/package-demo-web.sh"
printf '#!/usr/bin/env bash\n' > "$FAKE_ROOT/scripts/bash/dotnet-env.sh"
cat > "$FAKE_ROOT/scripts/bash/download-godot.sh" <<EOF
#!/usr/bin/env bash
printf '%s\n' "$FAKE_ROOT/godot"
EOF
chmod +x "$FAKE_ROOT/scripts/bash/download-godot.sh"
printf '<Project />\n' > "$FAKE_ROOT/samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.Web/Origo.EvolutionDemo.Web.csproj"
printf '<Project />\n' > "$FAKE_ROOT/samples/Match3Demo/Origo.Match3Demo/Origo.Match3Demo.Web/Origo.Match3Demo.Web.csproj"

for demo in evolution match3; do
    if [[ "$demo" == "evolution" ]]; then
        asm_prefix="Origo.EvolutionDemo"
    else
        asm_prefix="Origo.Match3Demo"
    fi

    artifacts="$FAKE_ROOT/artifacts-${demo}"
    ( cd "$FAKE_ROOT" && PATH="$BIN" bash "$FAKE_ROOT/scripts/bash/package-demo-web.sh" "$demo" "$VERSION" "./artifacts-${demo}" >/dev/null )
    zip_path="${artifacts}/origo-${demo}-demo-${VERSION}-web.zip"
    [[ -s "$zip_path" ]] || FAIL "${demo}: missing output zip ${zip_path}"

    listing="$(unzip -Z1 "$zip_path")"
    grep -qxF "index.html" <<<"$listing" || FAIL "${demo}: missing root index.html"
    grep -qxF "godot.wasm" <<<"$listing" || FAIL "${demo}: missing root godot.wasm"
    grep -qxF "godot.pck" <<<"$listing" || FAIL "${demo}: missing root godot.pck"
    grep -qxF "_framework/${asm_prefix}.wasm" <<<"$listing" || FAIL "${demo}: missing ${asm_prefix}.wasm"
    grep -qxF "_framework/${asm_prefix}.Logic.wasm" <<<"$listing" || FAIL "${demo}: missing ${asm_prefix}.Logic.wasm"
    if grep -E '\.(br|gz)$' <<<"$listing" >/dev/null; then
        FAIL "${demo}: web zip must exclude .br/.gz precompressed siblings"
    fi
done

set +e
bad_out="$( cd "$FAKE_ROOT" && OMIT_FILE=app PATH="$BIN" bash "$FAKE_ROOT/scripts/bash/package-demo-web.sh" match3 "$VERSION" "$FIXTURE/broken-artifacts" 2>&1 )"
bad_code=$?
set -e
[[ $bad_code -ne 0 ]] || FAIL "expected missing wasm assembly to fail"
grep -qF "match3 web package is missing _framework/Origo.Match3Demo.wasm" <<<"$bad_out" \
    || FAIL "unexpected missing-assembly diagnostic: $bad_out"
[[ -z "$(find "$FIXTURE/broken-artifacts" -mindepth 1 -maxdepth 1 -print 2>/dev/null)" ]] \
    || FAIL "broken web package must not leave archive behind"

set +e
usage_out="$( cd "$FAKE_ROOT" && PATH="$BIN" bash "$FAKE_ROOT/scripts/bash/package-demo-web.sh" unknown "$VERSION" "$FIXTURE/bad-demo" 2>&1 )"
usage_code=$?
set -e
[[ $usage_code -eq 2 ]] || FAIL "expected exit 2 for unknown demo, got ${usage_code}: ${usage_out}"

echo "Demo Web packagers (EvolutionDemo + Match3Demo): OK"
