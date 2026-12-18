#!/usr/bin/env python3
"""Verify high-signal security and gate invariants of .github/workflows/ci.yml."""

from __future__ import annotations

import pathlib
import re
import sys
from typing import Any

import yaml

SHA_USES_RE = re.compile(r"^[^@]+@[0-9a-f]{40}$")
REQUIRED_OS = {"ubuntu-latest", "windows-latest", "macos-latest"}
REQUIRED_BUILD_SCRIPTS = (
    "scripts/bash/format.sh",
    "scripts/bash/api-inventory.sh",
    "scripts/bash/test.sh",
    "scripts/bash/benchmark.sh",
)
REQUIRED_GODOT_SCRIPTS = (
    "scripts/bash/godot-test.sh",
    "scripts/bash/package-consumer-smoke.sh",
)


def _check_pinned_actions(doc: dict[str, Any], label: str, errors: list[str]) -> None:
    for job_name, job in (doc.get("jobs") or {}).items():
        if not isinstance(job, dict):
            continue
        for step in job.get("steps") or []:
            uses = step.get("uses") if isinstance(step, dict) else None
            if not uses or uses.startswith("./"):
                continue
            if not SHA_USES_RE.match(uses):
                errors.append(f"{label} job '{job_name}': action '{uses}' must be pinned to a 40-hex commit SHA.")


def _combined_runs(job: dict[str, Any]) -> str:
    return "\n".join(str(s.get("run", "")) for s in (job.get("steps") or []) if isinstance(s, dict))


def verify_ci_workflow(path: pathlib.Path) -> list[str]:
    errors: list[str] = []
    if not path.is_file():
        return [f"missing workflow: {path}"]
    doc = yaml.safe_load(path.read_text(encoding="utf-8"))
    if not isinstance(doc, dict):
        return [f"{path}: expected YAML mapping"]

    if doc.get("permissions") != {"contents": "read"}:
        errors.append("ci.yml: top-level permissions must be {contents: read}.")

    concurrency = doc.get("concurrency") or {}
    if not concurrency.get("cancel-in-progress"):
        errors.append("ci.yml: concurrency.cancel-in-progress must be true.")

    _check_pinned_actions(doc, "ci.yml", errors)

    jobs = doc.get("jobs") or {}
    for required in ("bash-lint", "bash-build-and-test", "godot-integration-tests"):
        if required not in jobs:
            errors.append(f"ci.yml: missing required job '{required}'.")

    if "bash-lint" in jobs and "scripts/bash/lint-scripts.sh" not in _combined_runs(jobs["bash-lint"]):
        errors.append("ci.yml: bash-lint must run scripts/bash/lint-scripts.sh.")

    if "bash-build-and-test" in jobs:
        job = jobs["bash-build-and-test"]
        os_list = set((((job.get("strategy") or {}).get("matrix") or {}).get("os")) or [])
        missing_os = REQUIRED_OS - os_list
        if missing_os:
            errors.append(f"ci.yml: bash-build-and-test matrix missing OS(es): {sorted(missing_os)}.")
        runs = _combined_runs(job)
        for script in REQUIRED_BUILD_SCRIPTS:
            if script not in runs:
                errors.append(f"ci.yml: bash-build-and-test must run {script}.")

    if "godot-integration-tests" in jobs:
        job = jobs["godot-integration-tests"]
        needs = job.get("needs")
        if needs != "bash-build-and-test" and (not isinstance(needs, list) or "bash-build-and-test" not in needs):
            errors.append("ci.yml: godot-integration-tests must depend on bash-build-and-test.")
        runs = _combined_runs(job)
        for script in REQUIRED_GODOT_SCRIPTS:
            if script not in runs:
                errors.append(f"ci.yml: godot-integration-tests must run {script}.")

    return errors


def main() -> int:
    root = pathlib.Path(__file__).resolve().parents[2]
    errors = verify_ci_workflow(root / ".github" / "workflows" / "ci.yml")
    if errors:
        for err in errors:
            print(f"ERROR: {err}", file=sys.stderr)
        return 1
    print("CI workflow guard: OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
