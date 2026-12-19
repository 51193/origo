#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"

HEADLESS=0
NO_BUILD=0
for arg in "$@"; do
  case "$arg" in
    --headless) HEADLESS=1 ;;
    --no-build) NO_BUILD=1 ;;
    *) echo "Unknown argument: $arg" >&2; exit 2 ;;
  esac
done

if [[ "$NO_BUILD" -eq 0 ]]; then
  "$REPO_ROOT/dotnet" build "$SCRIPT_DIR/Origo.Match3Demo.csproj"
fi

GODOT="$(bash "$REPO_ROOT/scripts/bash/download-godot.sh")"

if [[ "$HEADLESS" -eq 1 ]]; then
  HOME_DIR="${MATCH3_DEMO_SMOKE_HOME:-$SCRIPT_DIR/.godot-home-smoke}"
  rm -rf "$HOME_DIR"
  mkdir -p "$HOME_DIR/.local/share" "$HOME_DIR/.config" "$HOME_DIR/.cache"
  HOME="$HOME_DIR" \
    XDG_DATA_HOME="$HOME_DIR/.local/share" \
    XDG_CONFIG_HOME="$HOME_DIR/.config" \
    XDG_CACHE_HOME="$HOME_DIR/.cache" \
    ORIGO_MATCH3_SMOKE=1 \
    "$GODOT" --headless --path "$SCRIPT_DIR" --quit-after 800
else
  HOME_DIR="${MATCH3_DEMO_HOME:-$SCRIPT_DIR/.godot-home}"
  mkdir -p "$HOME_DIR/.local/share" "$HOME_DIR/.config" "$HOME_DIR/.cache"
  HOME="$HOME_DIR" \
    XDG_DATA_HOME="$HOME_DIR/.local/share" \
    XDG_CONFIG_HOME="$HOME_DIR/.config" \
    XDG_CACHE_HOME="$HOME_DIR/.cache" \
    "$GODOT" --path "$SCRIPT_DIR"
fi
