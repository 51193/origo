#!/usr/bin/env bash
# Origo performance benchmarks + regression gate.
#
# Runs TypedData micro-benchmarks (SG-generated inline vs boxing), core subsystem
# benchmarks (entity lifecycle, observer topology, DataSourceNode, Blackboard, save
# persistence, concurrent queue, strategy performance), and Godot adapter
# throughput benchmarks.
#
# Tagged [Trait("Category","Benchmark")], these run here only: they are excluded
# from the regular test run (scripts/bash/test.sh filters them out) and executed by
# this dedicated CI step, which scripts/bash/ci.sh invokes.
#
# Every measurement is emitted as a machine-readable BENCH|... line by
# PerfReporter.EmitMetric and compared against docs/benchmarks/baseline.json.
# Comparison is meaningful only on the machine that captured the baseline
# (scripts/bash/ci.sh on a developer machine): ops/s depends on CPU frequency scaling
# and tiered-JIT state, and even allocation counts vary across machines/runtime
# builds because JIT inlining decisions change per-instruction allocation.
# GitHub Actions runners are random VMs with fresh machine ids: throughput and
# non-zero allocation ratios are skipped on a machine mismatch, while
# deterministic zero-allocation invariants (baseline alloc == 0 B) and missing
# metric checks are enforced on every machine including CI. On the baseline
# machine, a failed throughput comparison triggers one automatic full
# rerun; only a throughput regression that fails both attempts is reported,
# which filters transient CPU/GC/JIT noise without hiding deterministic
# regressions. Allocation-only failures fail immediately.
# A baseline metric with no measurement in the current run means a benchmark was
# removed or renamed; that check is machine-independent and fails on every
# machine (including CI), so deleting a benchmark cannot silently shrink the
# monitored surface. Only --update-baseline records an intentional removal.
# Pass --update-baseline to refresh baseline.json from the current run
# (e.g. after a confirmed improvement or an environment change).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
source "$ROOT/scripts/bash/dotnet-env.sh"
source "$ROOT/scripts/bash/python-env.sh"

BASELINE="docs/benchmarks/baseline.json"
OPS_THRESHOLD=0.50
ALLOC_THRESHOLD=0.20
UPDATE_BASELINE=0
for arg in "$@"; do
  if [[ "$arg" == "--update-baseline" ]]; then
    UPDATE_BASELINE=1
  else
    echo "Unknown argument: $arg" >&2
    echo "Usage: $0 [--update-baseline]" >&2
    exit 2
  fi
done

MACHINE_ID="$(cat /etc/machine-id 2>/dev/null || hostname || echo unknown)"

# Run failure and comparison failure are tracked independently: the python
# comparison may pass on a non-baseline machine (where throughput and non-zero
# allocation ratios are skipped) while a benchmark project failed to build or
# run. A failed benchmark run must never be masked by a passing comparison.
RUN_EXIT_CODE=0
COMPARE_EXIT_CODE=0
RUN_LOG="$(mktemp)"
CURRENT_JSON="$(mktemp)"
trap 'rm -f "$RUN_LOG" "$CURRENT_JSON"' EXIT

run_benchmark() {
  local label="$1"
  local project="$2"
  echo ""
  echo ">>> $label"
  echo ""
  # Run benchmark collections sequentially so sibling benchmark classes do not
  # contend on CPU cores, GC cycles, or background Tier-1 JIT/PGO compilation.
  dotnet test "$project" \
    --configuration Release \
    --filter "Category=Benchmark" \
    --logger "console;verbosity=detailed" \
    -p:CollectCoverage=false \
    -- xUnit.ParallelizeTestCollections=false 2>&1 | tee -a "$RUN_LOG" || RUN_EXIT_CODE=$?
}

# Write the collected metrics as the baseline document. The first capture and
# --update-baseline share this writer so the baseline schema (schema version,
# machine id, sorted keys) cannot drift between the two paths.
write_baseline() {
  origo_python - "$CURRENT_JSON" "$BASELINE" "$MACHINE_ID" <<'EOF'
import json, sys
with open(sys.argv[1], encoding='utf-8') as f:
    metrics = json.load(f)
doc = {"schema_version": 1, "machine_id": sys.argv[3], "metrics": metrics}
with open(sys.argv[2], 'w', encoding='utf-8') as f:
    json.dump(doc, f, indent=2, sort_keys=True)
EOF
}

run_benchmark \
  "SourceGeneration micro-benchmarks — TypedData inline vs boxing (value + reference types)" \
  "Origo.SourceGeneration.Tests/Origo.SourceGeneration.Tests.csproj"

run_benchmark \
  "Core real-world benchmarks — dictionary-backed, observer, serialization simulations" \
  "Origo.Core.Tests/Origo.Core.Tests.csproj"

run_benchmark \
  "GodotAdapter benchmarks — Godot-typed TypedData write/read/convert throughput" \
  "Origo.GodotAdapter.Tests/Origo.GodotAdapter.Tests.csproj"

echo ""
echo ">>> Comparing against baseline: $BASELINE"

origo_python - "$RUN_LOG" "$CURRENT_JSON" <<'EOF'
import json, re, sys
log, out = sys.argv[1], sys.argv[2]
metrics = {}
with open(log, encoding='utf-8', errors='replace') as f:
    for line in f:
        m = re.match(r'^\s*BENCH\|([^|]+)\|([^|]*)\|([^|]*)\|([0-9.]+)\|(-?[0-9]+)\s*$', line)
        if not m:
            continue
        kind, label, side, ops, alloc = m.groups()
        key = f"{kind}|{label}|{side}" if side else f"{kind}|{label}"
        if key in metrics:
            print(f"ERROR: duplicate BENCH metric key '{key}' in one benchmark run; "
                  "labels must be unique per test so baseline entries cannot overwrite each other.",
                  file=sys.stderr)
            sys.exit(1)
        metrics[key] = {"ops": float(ops), "alloc": int(alloc)}
json.dump(metrics, open(out, 'w'), indent=2, sort_keys=True)
EOF

if [[ ! -f "$BASELINE" ]]; then
  if [[ $RUN_EXIT_CODE -ne 0 ]]; then
    echo ""
    echo "Benchmark run failed; no baseline captured." >&2
    exit $RUN_EXIT_CODE
  fi
  echo ""
  echo "No baseline found ($BASELINE). Capturing current run as the baseline."
  write_baseline
  METRIC_COUNT="$(origo_python -c 'import json, sys; print(len(json.load(open(sys.argv[1], encoding="utf-8"))))' "$CURRENT_JSON")"
  echo "Baseline written with ${METRIC_COUNT} metric(s) on machine '$MACHINE_ID'."
  echo "NOTE: verify docs/benchmarks/baseline.json reflects a representative machine,"
  echo "      and commit it together with benchmark-related changes."
  exit $RUN_EXIT_CODE
fi

if [[ "$UPDATE_BASELINE" == "1" ]]; then
  if [[ $RUN_EXIT_CODE -ne 0 ]]; then
    echo ""
    echo "Benchmark run failed; baseline not updated." >&2
    exit $RUN_EXIT_CODE
  fi
  write_baseline
  METRIC_COUNT="$(origo_python -c 'import json, sys; print(len(json.load(open(sys.argv[1], encoding="utf-8"))))' "$CURRENT_JSON")"
  echo "Baseline updated with ${METRIC_COUNT} metric(s) on machine '$MACHINE_ID'."
  exit $RUN_EXIT_CODE
fi

set +e
origo_python - "$CURRENT_JSON" "$BASELINE" "$OPS_THRESHOLD" "$ALLOC_THRESHOLD" "$MACHINE_ID" <<'EOF'
import json, sys
current_path, baseline_path = sys.argv[1], sys.argv[2]
ops_th, alloc_th = float(sys.argv[3]), float(sys.argv[4])
machine_id = sys.argv[5]
current = json.load(open(current_path))
baseline = json.load(open(baseline_path))

# Throughput and non-zero allocation ratio gates only apply on the machine
# the baseline was captured on (CI runners have fresh machine ids and varying
# CPU/JIT profiles). Deterministic zero-allocation invariants (baseline == 0 B)
# and missing-metric checks are enforced on every machine, including CI.
same_machine = baseline.get("machine_id") == machine_id
if not same_machine:
    print(f"  Baseline machine '{baseline.get('machine_id')}' != current '{machine_id}':")
    print("  throughput and non-zero allocation ratio gates SKIPPED across machines;")
    print("  zero-allocation invariants (0 B baseline) and missing-metric gates still enforced.")

fails = []
alloc_regressed_any = False
throughput_regressed = False
skipped = 0
# Metrics present in the baseline but absent from the current run mean a
# benchmark was removed or renamed, which would silently shrink the measured
# surface (the loop below iterates only over current metrics). This check is
# machine-independent: it must fail on CI runners too, where the numeric
# comparison gates are skipped.
missing = sorted(key for key in baseline.get("metrics", {}) if key not in current)
# Throughput gates only apply to min-of-rounds measurements (CompareTable /
# Compare / Report kinds); single-shot ReportTable rows swing with CPU
# frequency scaling, so only their allocation is gated.
THROUGHPUT_GATED_KINDS = {"CompareTable", "Compare", "Report"}
for key, cur in sorted(current.items()):
    base = baseline.get("metrics", {}).get(key)
    if base is None:
        skipped += 1
        print(f"  NEW metric (no baseline): {key}")
        continue
    if base["alloc"] == 0:
        # A zero baseline with any positive current allocation is a
        # deterministic regression on every machine (including CI): something
        # now allocates where nothing did before.
        if cur["alloc"] > 0:
            alloc_regressed_any = True
            fails.append(f"  FAIL allocation: {key} {cur['alloc']} B vs baseline {base['alloc']} B")
    elif same_machine:
        if cur["alloc"] / base["alloc"] > 1.0 + alloc_th:
            alloc_regressed_any = True
            fails.append(f"  FAIL allocation: {key} {cur['alloc']} B vs baseline {base['alloc']} B")
    if not same_machine:
        continue
    kind = key.split("|", 1)[0]
    if kind in THROUGHPUT_GATED_KINDS:
        # A zero throughput baseline is not comparable; keep the metric
        # gated only when a meaningful baseline exists.
        ops_regressed = base["ops"] > 0 and cur["ops"] / base["ops"] < 1.0 - ops_th
        if ops_regressed:
            throughput_regressed = True
            fails.append(f"  FAIL throughput: {key} {cur['ops']:.0f} ops/s vs baseline {base['ops']:.0f}")

if skipped:
    print(f"  {skipped} metric(s) without baseline entries (new benchmarks).")

if missing:
    print(f"  {len(missing)} baseline metric(s) missing from this run (benchmark removed or renamed):")
    for key in missing:
        print(f"    {key}")
        fails.append(
            f"  FAIL missing metric: {key} (baseline measurement has no current benchmark; "
            "run --update-baseline only if the measurement was intentionally removed)"
        )

if fails:
    print("")
    print(f"BENCHMARK REGRESSION DETECTED — {len(fails)} violation(s):")
    for fail in fails:
        print(fail)
    print("")
    print("If the change is a real improvement or the environment changed,")
    print("re-run with: bash scripts/bash/benchmark.sh --update-baseline")
    print("and commit the refreshed docs/benchmarks/baseline.json.")
    print("A metric reported as MISSING must be restored, or its intentional removal")
    print("recorded with the same --update-baseline command.")
    # Exit 2 marks a throughput failure, which the shell retries once to
    # filter out CPU frequency/GC/JIT noise; allocation-only failures exit 1
    # immediately because allocation counts are deterministic in this suite.
    # A missing metric is deterministic too (the benchmark is gone), so it
    # never enters the throughput retry path.
    if missing or alloc_regressed_any:
        sys.exit(1)
    sys.exit(2 if throughput_regressed else 1)

print("All expected benchmark metrics are present and within thresholds.")
EOF
COMPARE_EXIT_CODE=$?
set -e

if [[ $RUN_EXIT_CODE -ne 0 ]]; then
  exit 1
fi

if [[ $COMPARE_EXIT_CODE -eq 2 ]]; then
  # Throughput measurements on the baseline machine can be perturbed by
  # CPU frequency/thermal state or JIT/GC timing. Re-run the whole
  # benchmark once; a real code regression fails both attempts, while a
  # transient measurement failure clears on the second run. Allocation-only
  # failures (exit 1, handled below) skip the retry because this suite's
  # allocation counts are deterministic.
  if [[ "${BENCHMARK_RETRY:-0}" != "1" ]]; then
    echo ""
    echo "Benchmark throughput comparison failed; rerunning once to rule out transient noise."
    rm -f "$RUN_LOG" "$CURRENT_JSON"
    export BENCHMARK_RETRY=1
    exec "$ROOT/scripts/bash/benchmark.sh" "$@"
  fi

  exit 1
fi

if [[ $COMPARE_EXIT_CODE -ne 0 ]]; then
  exit 1
fi

exit 0
