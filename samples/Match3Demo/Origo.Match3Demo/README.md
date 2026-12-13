# Origo 3D Match-3 Demo

A playable 3D Match-3 core demo built on `Origo.Core` and `Origo.GodotAdapter`,
designed to exercise Origo's full SND entity, template/alias, observer, state-machine,
deferred-spawn, and mid-cascade persistence pipelines.

Design notes live in [Docs](Docs/README.md).

## Gameplay Scope

- **8×8 vertical 3D board** with 5 distinct 3D gem shapes/colors (procedural meshes,
  no external art assets).
- **Click-to-swap** or **click-and-drag** via 3D `Camera3D` raycasting.
- **Multi-match special tiles**:
  - 4 horizontal → **Line-H** (clears entire row)
  - 4 vertical → **Line-V** (clears entire column)
  - L / T shape → **Bomb 3×3** (clears 3×3 area)
  - 5 in a row → **Color Bomb** (clears all tiles of target color)
- **Special + Special direct swap combos** (`Line+Line`, `Line+Bomb`, `Bomb+Bomb`,
  `ColorBomb+Normal`, `ColorBomb+Special`, `ColorBomb+ColorBomb`) and recursive
  chain reactions.
- **Deterministic gravity, cascades, and deadlock shuffle**.
- **Anytime Save/Load** (including mid-animation / mid-cascade!) via Origo's
  `ISndSaveOperations` + `ISaveMetaContributor`.

## Running

```bash
# Build and launch the windowed 3D demo
bash samples/Match3Demo/Origo.Match3Demo/run-demo.sh

# Run the deterministic headless acceptance smoke (includes mid-cascade Save/Load)
bash samples/Match3Demo/Origo.Match3Demo/run-demo.sh --headless
```

## Console Commands

- `match3_swap <ax> <ay> <bx> <by>` — swap two adjacent cells
- `match3_special <x> <y> <line_h|line_v|bomb_3x3|color_bomb|none>` — convert a cell
- `match3_board` — print an ASCII dump of the current board

## Pure Logic & SND Tests

```bash
./dotnet test samples/Match3Demo/Origo.Match3Demo.Logic.Tests/Origo.Match3Demo.Logic.Tests.csproj
```
