# FastNoiseLite (Vendored Addon)

> [↑ Back to Origo.Core.Kernel](../../README.md)

## Overview

Vendored third-party noise library **FastNoiseLite v1.1.1** by Jordan Peck (MIT license), located under `Origo.Core.Kernel/Addons/FastNoiseLite/FastNoiseLite.cs`. Provides OpenSimplex2, OpenSimplex2S, Cellular (Worley), Perlin, Value, ValueCubic, fractal layering (FBm, Ridged, PingPong), and Domain Warp noise generation.

Vendor files in `Addons/` keep the upstream algorithm and member shape unchanged; each vendored file records the mechanical adaptations required by this repository's gates (namespace, visibility, private-field naming, formatter/analyzer style). Visibility may be lowered to `internal` so a vendored type stays off the consumer compile surface; the algorithm and member names are not rewritten. Feature logic is built in outer-layer modules, never inside the vendored file.

## Design Decisions

### Why vendor rather than consume a NuGet package

FastNoiseLite is a single-file C# implementation with zero external dependencies and a stable upstream release (`v1.1.1`). Vendoring avoids extra package dependency management while preserving full deterministic control; attribution lives in root `THIRD_PARTY_NOTICES.md`.

### Why keep the algorithm unmodified

Keeping the upstream math, constants, and API untouched preserves upstream traceability, benchmark comparability, and MIT license clarity.

### Why use `float` as the base numeric type

Controlled via `using FNLfloat = float;`. Single-precision float matches native game-engine coordinate types (including Godot) and avoids `double -> float` conversion overhead.

## Upstream Adaptation

`FastNoiseLite.cs` differs from upstream v1.1.1 only by mechanical adaptations required by repository gates:

- file-scoped `namespace Origo.Core.Addons.FastNoiseLite`;
- private fields/constants renamed to `_camelCase` (enforced by the private-field naming architecture guard);
- formatter/analyzer rewrites (`dotnet format` style, enum ordering, `var` usage, XML-comment formatting) so the file passes `scripts/bash/format.sh` (upstream comments are exempt from the `ApiDocumentationGuardrailTests` summary check).

To re-vendor an upstream release: replace `FastNoiseLite.cs` with upstream source, re-apply the namespace and `_camelCase` private-field renames, run `bash scripts/bash/format.sh` plus noise tests and benchmarks, and update this document and `THIRD_PARTY_NOTICES.md` in the same change.

---
[↑ Back to Origo.Core.Kernel](../../README.md)
