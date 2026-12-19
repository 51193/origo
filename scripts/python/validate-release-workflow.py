#!/usr/bin/env python3
"""Verify high-signal invariants of release.yml, weekly-build.yml, and composite actions."""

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
REQUIRED_RELEASE_SCRIPTS = (
    "verify-release-provenance.sh",
    "verify-release.sh",
    "validate-release-source.sh",
    "validate-release-artifacts.sh",
    "validate-release-packages.sh",
)


def _check_pinned_steps(steps: list[Any], label: str, errors: list[str]) -> None:
    for idx, step in enumerate(steps or []):
        if not isinstance(step, dict):
            continue
        uses = step.get("uses")
        if uses and not uses.startswith("./") and not SHA_USES_RE.match(uses):
            errors.append(f"{label}: action '{uses}' must be pinned to a 40-hex commit SHA.")
        run_text = step.get("run")
        if isinstance(run_text, str) and UNSAFE_RUN_EXPR_RE.search(run_text):
            step_label = step.get("name") or f"step #{idx + 1}"
            errors.append(
                f"{label} ({step_label}): pass dynamic ${{{{ ... }}}} values via env: instead of interpolating directly in run:."
            )


def _needs_contains(job: dict[str, Any], target: str) -> bool:
    needs = job.get("needs")
    return needs == target or (isinstance(needs, list) and target in needs)


def _combined_runs(job: dict[str, Any]) -> str:
    return "\n".join(str(s.get("run", "")) for s in (job.get("steps") or []) if isinstance(s, dict))


def validate_workflows(repo_root: pathlib.Path) -> list[str]:
    errors: list[str] = []
    workflows_dir = repo_root / ".github" / "workflows"
    actions_dir = repo_root / ".github" / "actions"

    # 1. All workflow and composite action external uses must be SHA-pinned.
    for wf in sorted(workflows_dir.glob("*.yml")):
        doc = yaml.safe_load(wf.read_text(encoding="utf-8"))
        if not isinstance(doc, dict):
            errors.append(f"{wf.name}: expected YAML mapping.")
            continue
        for job_name, job in (doc.get("jobs") or {}).items():
            if isinstance(job, dict):
                _check_pinned_steps(job.get("steps") or [], f"{wf.name}:{job_name}", errors)

    if actions_dir.is_dir():
        for act in sorted(actions_dir.rglob("action.yml")):
            doc = yaml.safe_load(act.read_text(encoding="utf-8"))
            if isinstance(doc, dict):
                _check_pinned_steps((doc.get("runs") or {}).get("steps") or [], str(act.relative_to(repo_root)), errors)

    # 2. release.yml semantic invariants
    release_path = workflows_dir / "release.yml"
    if not release_path.is_file():
        errors.append("release.yml is missing.")
    else:
        rel = yaml.safe_load(release_path.read_text(encoding="utf-8"))
        jobs = (rel or {}).get("jobs") or {}
        verify_job = jobs.get("verify-tag")
        if not isinstance(verify_job, dict):
            errors.append("release.yml: missing 'verify-tag' pre-flight job.")
        else:
            verify_runs = _combined_runs(verify_job)
            if ("verify-release-provenance.sh" not in verify_runs
                    or "refs/remotes/origin/main:scripts/bash/verify-release-provenance.sh" not in verify_runs
                    or "refs/remotes/origin/main:scripts/bash/python-env.sh" not in verify_runs
                    or "rm -rf .release-validators" not in verify_runs
                    or ".release-validators/" not in verify_runs):
                errors.append(
                    "release.yml: verify-tag job must clean and stage trusted verify-release-provenance.sh and python-env.sh from origin/main into .release-validators/."
                )

        godot_job = jobs.get("godot-integration-tests")
        if not isinstance(godot_job, dict):
            errors.append("release.yml: missing 'godot-integration-tests' job.")
        elif not _needs_contains(godot_job, "verify-tag"):
            errors.append("release.yml: godot-integration-tests must depend on verify-tag.")

        rel_job = jobs.get("release")
        if not isinstance(rel_job, dict):
            errors.append("release.yml: missing 'release' job.")
        else:
            if not _needs_contains(rel_job, "godot-integration-tests"):
                errors.append("release.yml: release job must depend on godot-integration-tests.")
            runs = _combined_runs(rel_job)
            required_staged = (
                "rm -rf .release-validators",
                "refs/remotes/origin/main:scripts/bash/verify-release-provenance.sh",
                "refs/remotes/origin/main:scripts/bash/python-env.sh",
                "refs/remotes/origin/main:scripts/bash/verify-release.sh",
                "refs/remotes/origin/main:scripts/bash/validate-release-source.sh",
                "refs/remotes/origin/main:scripts/bash/validate-release-artifacts.sh",
                ".release-validators/scripts/python-env.sh",
                ".release-validators/",
            )
            if any(token not in runs for token in required_staged):
                errors.append(
                    "release.yml: release job must clean and stage all trusted validators and python-env.sh from origin/main into .release-validators/ and .release-validators/scripts/."
                )
            for script in REQUIRED_RELEASE_SCRIPTS:
                if script not in runs:
                    errors.append(f"release.yml: release job must invoke {script}.")
            if "git push origin main" in runs or "git push origin HEAD:main" in runs:
                errors.append("release.yml: release job must never push commits to main.")

            # Verify checkout has fetch-depth: 0 and gh-release sets tag_name + prerelease.
            has_full_checkout = False
            has_gh_release = False
            for step in rel_job.get("steps") or []:
                if not isinstance(step, dict):
                    continue
                uses = str(step.get("uses", ""))
                with_cfg = step.get("with") or {}
                if uses.startswith("actions/checkout@") and with_cfg.get("fetch-depth") == 0:
                    has_full_checkout = True
                if uses.startswith("softprops/action-gh-release@"):
                    has_gh_release = True
                    if "steps.resolve-tag.outputs.tag" not in str(with_cfg.get("tag_name", "")):
                        errors.append("release.yml: action-gh-release must pass steps.resolve-tag.outputs.tag as tag_name.")
                    prerelease = str(with_cfg.get("prerelease", ""))
                    if "inputs.snapshot" not in prerelease or "contains(" not in prerelease:
                        errors.append("release.yml: action-gh-release must set prerelease from inputs.snapshot and hyphenated tag.")
                    if "== 'true'" in prerelease or '== "true"' in prerelease:
                        errors.append("release.yml: do not string-compare boolean inputs.snapshot.")
            if not has_full_checkout:
                errors.append("release.yml: release job must checkout with fetch-depth: 0.")
            if not has_gh_release:
                errors.append("release.yml: release job must publish via softprops/action-gh-release.")

    # 3. weekly-build.yml semantic invariants
    weekly_path = workflows_dir / "weekly-build.yml"
    if not weekly_path.is_file():
        errors.append("weekly-build.yml is missing.")
    else:
        weekly = yaml.safe_load(weekly_path.read_text(encoding="utf-8"))
        jobs = (weekly or {}).get("jobs") or {}
        if not jobs:
            errors.append("weekly-build.yml: no jobs defined.")
        else:
            all_runs = "\n".join(_combined_runs(j) for j in jobs.values() if isinstance(j, dict))
            if "release.yml" not in all_runs or "snapshot=true" not in all_runs:
                errors.append("weekly-build.yml: must dispatch release.yml with snapshot=true.")

    return errors


def main() -> int:
    root = pathlib.Path(__file__).resolve().parents[2]
    errors = validate_workflows(root)
    if errors:
        for err in errors:
            print(f"ERROR: {err}", file=sys.stderr)
        return 1
    print("Release workflow guard: OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
