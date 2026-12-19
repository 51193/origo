#!/usr/bin/env python3
"""Unit tests for scripts/python/validate-release-workflow.py."""

from __future__ import annotations

import importlib.util
import pathlib
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "scripts" / "python" / "validate-release-workflow.py"
SPEC = importlib.util.spec_from_file_location("validate_release_workflow", MODULE_PATH)
assert SPEC is not None and SPEC.loader is not None
MOD = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MOD)


class ValidateReleaseWorkflowTests(unittest.TestCase):
    def test_current_repository_workflows_pass(self) -> None:
        self.assertEqual([], MOD.validate_workflows(ROOT))

    def test_rejects_missing_fetch_depth_and_bad_prerelease(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = pathlib.Path(tmp)
            wf = root / ".github" / "workflows"
            wf.mkdir(parents=True)
            (wf / "release.yml").write_text(
                """
name: Release
on: workflow_dispatch
jobs:
  release:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
      - run: git push origin main
      - uses: softprops/action-gh-release@0123456789abcdef0123456789abcdef01234567
        with:
          prerelease: ${{ inputs.snapshot == 'true' }}
""",
                encoding="utf-8",
            )
            (wf / "weekly-build.yml").write_text(
                "name: Weekly\non: workflow_dispatch\njobs:\n  w:\n    runs-on: ubuntu-latest\n    steps:\n      - run: echo ${{ steps.check.outputs.tag }}\n",
                encoding="utf-8",
            )
            errors = MOD.validate_workflows(root)
            self.assertTrue(any("40-hex commit SHA" in e for e in errors))
            self.assertTrue(any("fetch-depth: 0" in e for e in errors))
            self.assertTrue(any("never push commits to main" in e for e in errors))
            self.assertTrue(any("string-compare boolean" in e for e in errors))
            self.assertTrue(any("snapshot=true" in e for e in errors))
            self.assertTrue(any("verify-tag" in e for e in errors))
            self.assertTrue(any("godot-integration-tests" in e for e in errors))
            self.assertTrue(any(".release-validators/" in e for e in errors))
            self.assertTrue(any("env:" in e for e in errors))


if __name__ == "__main__":
    unittest.main()
