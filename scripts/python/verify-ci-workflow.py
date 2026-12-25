#!/usr/bin/env python3
"""Verify high-signal security and gate invariants of .github/workflows/ci.yml."""

from __future__ import annotations

import pathlib
import re
import sys
from typing import Any

import yaml

SHA_USES_RE = re.compile(r"^[^@]+@[0-9a-f]{40}$")
UNSAFE_RUN_EXPR_RE = re.compile(
    r"\$\{\{[^}]*\b(github\.event\.|github\.head_ref\b|inputs\.|steps\.)"
)
REQUIRED_OS = {"ubuntu-latest", "windows-latest"}
REQUIRED_JOBS = ("bash-lint", "bash-build-and-test", "godot-integration-tests")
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


def _check_run_expressions(doc: dict[str, Any], label: str, errors: list[str]) -> None:
    for job_name, job in (doc.get("jobs") or {}).items():
        if not isinstance(job, dict):
            continue
        for idx, step in enumerate(job.get("steps") or []):
            if not isinstance(step, dict):
                continue
            run_text = step.get("run")
            if isinstance(run_text, str) and UNSAFE_RUN_EXPR_RE.search(run_text):
                step_label = step.get("name") or f"step #{idx + 1}"
                errors.append(
                    f"{label} job '{job_name}' ({step_label}): pass dynamic ${{{{ ... }}}} values via env: instead of interpolating directly in run:."
                )


def _check_triggers_and_permissions(doc: dict[str, Any], label: str, errors: list[str]) -> None:
    triggers = doc.get("on")
    if triggers is None:
        # PyYAML (YAML 1.1) parses bare `on:` as boolean True.
        triggers = doc.get(True)
    if isinstance(triggers, dict) and "pull_request_target" in triggers:
        errors.append(f"{label}: pull_request_target is forbidden.")
    elif isinstance(triggers, list) and "pull_request_target" in triggers:
        errors.append(f"{label}: pull_request_target is forbidden.")
    elif triggers == "pull_request_target":
        errors.append(f"{label}: pull_request_target is forbidden.")

    for job_name, job in (doc.get("jobs") or {}).items():
        if not isinstance(job, dict):
            continue
        job_if = job.get("if")
        if isinstance(job_if, str) and re.search(r"\bmatrix\.", job_if):
            errors.append(
                f"{label} job '{job_name}': job-level if: cannot reference the 'matrix' context (evaluated before matrix expansion)."
            )
        job_perms = job.get("permissions")
        if job_perms is not None and job_perms not in ({}, {"contents": "read"}):
            errors.append(
                f"{label} job '{job_name}': job-level permissions escalation '{job_perms}' is forbidden."
            )


def _check_no_continue_on_error(jobs: dict[str, Any], label: str, errors: list[str]) -> None:
    for required in REQUIRED_JOBS:
        job = jobs.get(required)
        if not isinstance(job, dict):
            continue
        if job.get("continue-on-error") is True:
            errors.append(f"{label}: required job '{required}' must not set continue-on-error: true.")
        for idx, step in enumerate(job.get("steps") or []):
            if isinstance(step, dict) and step.get("continue-on-error") is True:
                step_label = step.get("name") or f"step #{idx + 1}"
                errors.append(
                    f"{label}: required job '{required}' ({step_label}) must not set continue-on-error: true."
                )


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
    _check_triggers_and_permissions(doc, "ci.yml", errors)
    _check_run_expressions(doc, "ci.yml", errors)

    jobs = doc.get("jobs") or {}
    for required in REQUIRED_JOBS:
        if required not in jobs:
            errors.append(f"ci.yml: missing required job '{required}'.")
    _check_no_continue_on_error(jobs, "ci.yml", errors)

    if "bash-lint" in jobs and "scripts/bash/lint-scripts.sh" not in _combined_runs(jobs["bash-lint"]):
        errors.append("ci.yml: bash-lint must run scripts/bash/lint-scripts.sh.")

    if "bash-build-and-test" in jobs:
        job = jobs["bash-build-and-test"]
        raw_os = (((job.get("strategy") or {}).get("matrix") or {}).get("os"))
        if isinstance(raw_os, list):
            os_list = set(raw_os)
            missing_os = REQUIRED_OS - os_list
        elif isinstance(raw_os, str):
            missing_os = {os_name for os_name in REQUIRED_OS if os_name not in raw_os}
        else:
            missing_os = set(REQUIRED_OS)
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
