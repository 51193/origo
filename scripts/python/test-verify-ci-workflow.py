#!/usr/bin/env python3
"""Unit tests for scripts/python/verify-ci-workflow.py."""

from __future__ import annotations

import importlib.util
import pathlib
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "scripts" / "python" / "verify-ci-workflow.py"
SPEC = importlib.util.spec_from_file_location("verify_ci_workflow", MODULE_PATH)
assert SPEC is not None and SPEC.loader is not None
MOD = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MOD)


class VerifyCiWorkflowTests(unittest.TestCase):
    def test_current_ci_workflow_passes(self) -> None:
        self.assertEqual([], MOD.verify_ci_workflow(ROOT / ".github" / "workflows" / "ci.yml"))

    def test_rejects_unpinned_action_and_missing_gate(self) -> None:
        bad_yaml = """
name: CI
on: [push]
permissions:
  contents: write
concurrency:
  group: ci
  cancel-in-progress: false
jobs:
  bash-lint:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
      - run: echo ok
"""
        with tempfile.TemporaryDirectory() as tmp:
            p = pathlib.Path(tmp) / "ci.yml"
            p.write_text(bad_yaml, encoding="utf-8")
            errors = MOD.verify_ci_workflow(p)
            self.assertTrue(any("permissions" in e for e in errors))
            self.assertTrue(any("cancel-in-progress" in e for e in errors))
            self.assertTrue(any("40-hex commit SHA" in e for e in errors))
            self.assertTrue(any("bash-build-and-test" in e for e in errors))

    def test_rejects_pull_request_target_job_escalation_run_interpolation_and_continue_on_error(self) -> None:
        bad_yaml = """
name: CI
on:
  pull_request_target:
    branches: [main]
permissions:
  contents: read
concurrency:
  group: ci
  cancel-in-progress: true
jobs:
  bash-lint:
    runs-on: ubuntu-latest
    permissions:
      contents: write
    continue-on-error: true
    steps:
      - uses: actions/checkout@0123456789abcdef0123456789abcdef01234567
      - name: Unsafe echo
        continue-on-error: true
        run: echo "${{ github.head_ref }}" && bash scripts/bash/lint-scripts.sh
"""
        with tempfile.TemporaryDirectory() as tmp:
            p = pathlib.Path(tmp) / "ci.yml"
            p.write_text(bad_yaml, encoding="utf-8")
            errors = MOD.verify_ci_workflow(p)
            self.assertTrue(any("pull_request_target" in e for e in errors))
            self.assertTrue(any("permissions escalation" in e for e in errors))
            self.assertTrue(any("env:" in e for e in errors))
            self.assertTrue(any("continue-on-error" in e for e in errors))

    def test_rejects_job_level_matrix_context_in_if(self) -> None:
        bad_yaml = """
name: CI
on: [push, pull_request]
permissions:
  contents: read
concurrency:
  group: ci
  cancel-in-progress: true
jobs:
  bash-build-and-test:
    strategy:
      matrix:
        os: [ubuntu-latest, windows-latest]
    if: matrix.os == 'ubuntu-latest'
    runs-on: ${{ matrix.os }}
    steps:
      - uses: actions/checkout@0123456789abcdef0123456789abcdef01234567
"""
        with tempfile.TemporaryDirectory() as tmp:
            p = pathlib.Path(tmp) / "ci.yml"
            p.write_text(bad_yaml, encoding="utf-8")
            errors = MOD.verify_ci_workflow(p)
            self.assertTrue(any("cannot reference the 'matrix' context" in e for e in errors))


if __name__ == "__main__":
    unittest.main()
