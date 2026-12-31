#!/usr/bin/env python3
"""Focused tests for the change planner's pure classification rules."""

import importlib.util
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("origo_check", ROOT / "check.py")
MODULE = importlib.util.module_from_spec(SPEC)
sys.modules["origo_check"] = MODULE
SPEC.loader.exec_module(MODULE)


class PlannerTests(unittest.TestCase):
    def test_parse_name_status_keeps_both_rename_paths(self):
        changes = MODULE.parse_name_status("R100\tdocs/old.md\tdocs/new.md\n")
        self.assertEqual([change.path for change in changes], ["docs/old.md", "docs/new.md"])

    def test_reverse_test_closure_uses_evaluated_edges(self):
        graph = {"a": set(), "b.Tests.csproj": {"a"}, "c.Tests.csproj": {"b.Tests.csproj"}, "d": set()}
        self.assertEqual(MODULE.reverse_test_closure(graph, {"a"}), {"b.Tests.csproj", "c.Tests.csproj"})

    def test_full_contract_path_requires_full(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            projects = {
                "A/A.csproj": root / "A/A.csproj",
                "A.Tests/A.Tests.csproj": root / "A.Tests/A.Tests.csproj",
            }
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(root, [MODULE.Change("M", "global.json")], "base")
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertTrue(plan["requiresFull"])

    def test_docs_require_full_without_doc_gate(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            projects = {"A.Tests/A.Tests.csproj": root / "A.Tests.csproj"}
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(root, [MODULE.Change("M", "docs/META.md")], "base")
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertTrue(plan["requiresFull"])
            self.assertEqual(plan["additionalGates"], [])
            self.assertEqual(plan["selectedProjects"], [])
            self.assertNotIn("docs gate", " ".join(plan["reasons"]))

    def test_directory_test_props_requires_full(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            projects = {"A.Tests/A.Tests.csproj": root / "A.Tests.csproj"}
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(root, [MODULE.Change("M", "Directory.Test.props")], "base")
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertTrue(plan["requiresFull"])

    def test_bash_dispatch_commands(self):
        self.assertEqual(MODULE.godot_gate_command(), ["bash", "scripts/bash/godot-test.sh"])
        self.assertEqual(
            MODULE.full_gate_commands(),
            [["bash", "scripts/bash/ci.sh"], ["bash", "scripts/bash/lint-commits.sh"]],
        )
        self.assertEqual(MODULE.full_gate_hint(), "scripts/bash/check.sh full")

    def test_sample_godot_scripts_select_godot_gate(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            demo = "samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.csproj"
            logic_tests = "samples/EvolutionDemo/Origo.EvolutionDemo.Logic.Tests/Origo.EvolutionDemo.Logic.Tests.csproj"
            projects = {demo: root / "demo.csproj", logic_tests: root / "logic.tests.csproj"}
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(
                    root,
                    [MODULE.Change("M", "samples/EvolutionDemo/Origo.EvolutionDemo/Scripts/DemoUi.cs")],
                    "base",
                )
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertIn("godot", plan["additionalGates"])
            self.assertFalse(plan["requiresFull"])

    def test_match3_godot_script_selects_godot_gate_without_requiring_full(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            demo = "samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.csproj"
            projects = {demo: root / "match3.csproj"}
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(
                    root,
                    [MODULE.Change("M", "samples/EvolutionDemo/Origo.EvolutionDemo/Scripts/DemoEntry.cs")],
                    "base",
                )
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertEqual(plan["selectedProjects"], [])
            self.assertEqual(plan["additionalGates"], ["godot"])
            self.assertFalse(plan["requiresFull"])

    def test_sample_shell_scripts_and_checksums_require_full(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            demo = "samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.csproj"
            projects = {demo: root / "evo.csproj"}
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                sh_plan = MODULE.classify(
                    root,
                    [MODULE.Change("M", "samples/EvolutionDemo/Origo.EvolutionDemo/install-export-templates.sh")],
                    "base",
                )
                sha_plan = MODULE.classify(
                    root,
                    [MODULE.Change("M", "samples/EvolutionDemo/Origo.EvolutionDemo/export-templates.sha512")],
                    "base",
                )
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertTrue(sh_plan["requiresFull"])
            self.assertTrue(sha_plan["requiresFull"])

    def test_sample_logic_changes_select_unit_tests_and_godot_gate(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            match3_logic = "samples/EvolutionDemo/Origo.EvolutionDemo.Logic/Origo.EvolutionDemo.Logic.csproj"
            match3_tests = "samples/EvolutionDemo/Origo.EvolutionDemo.Logic.Tests/Origo.EvolutionDemo.Logic.Tests.csproj"
            evo_logic = "samples/EvolutionDemo/Origo.EvolutionDemo.Logic/Origo.EvolutionDemo.Logic.csproj"
            evo_tests = "samples/EvolutionDemo/Origo.EvolutionDemo.Logic.Tests/Origo.EvolutionDemo.Logic.Tests.csproj"
            projects = {
                match3_logic: root / "m3.csproj",
                match3_tests: root / "m3.tests.csproj",
                evo_logic: root / "evo.csproj",
                evo_tests: root / "evo.tests.csproj",
            }
            graph = {
                match3_logic: set(),
                match3_tests: {match3_logic},
                evo_logic: set(),
                evo_tests: {evo_logic},
            }
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: graph
                MODULE.fingerprint = lambda *_args: "test"
                m3_plan = MODULE.classify(
                    root,
                    [MODULE.Change("M", "samples/EvolutionDemo/Origo.EvolutionDemo.Logic/World.cs")],
                    "base",
                )
                evo_plan = MODULE.classify(
                    root,
                    [MODULE.Change("M", "samples/EvolutionDemo/Origo.EvolutionDemo.Logic/Genome.cs")],
                    "base",
                )
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertEqual(m3_plan["selectedProjects"], [match3_tests])
            self.assertEqual(m3_plan["additionalGates"], ["godot"])
            self.assertFalse(m3_plan["requiresFull"])
            self.assertEqual(evo_plan["selectedProjects"], [evo_tests])
            self.assertEqual(evo_plan["additionalGates"], ["godot"])
            self.assertFalse(evo_plan["requiresFull"])

    def test_integration_project_is_run_by_godot_gate_not_vstest(self):
        self.assertFalse(MODULE.test_project("Origo.GodotAdapter.Integration.Tests/Origo.GodotAdapter.Integration.Tests.csproj"))

    def test_core_contracts_and_kernel_source_changes_select_consumer_tests(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            contracts = "Origo.Core.Contracts/Origo.Core.Contracts.csproj"
            kernel = "Origo.Core.Kernel/Origo.Core.Kernel.csproj"
            core_tests = "Origo.Core.Tests/Origo.Core.Tests.csproj"
            projects = {
                contracts: root / "contracts.csproj",
                kernel: root / "kernel.csproj",
                core_tests: root / "core.tests.csproj",
            }
            graph = {contracts: set(), kernel: set(), core_tests: {contracts, kernel}}
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: graph
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(
                    root,
                    [
                        MODULE.Change("A", "Origo.Core.Contracts/New.cs"),
                        MODULE.Change("D", "Origo.Core.Kernel/Old.cs"),
                    ],
                    "base",
                )
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertNotIn("docs gate", plan["additionalGates"])
            self.assertFalse(any(project.startswith("tools/") for project in plan["selectedProjects"]))
            self.assertIn(core_tests, plan["selectedProjects"])

    def test_empty_plan_requires_full(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: {}
                MODULE.evaluated_references = lambda _root, _projects: {}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(root, [], "base")
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertTrue(plan["requiresFull"])
            self.assertIn("full", plan["reasons"][0])

    def test_quick_contract_rejects_benchmark_and_external_project(self):
        with self.assertRaises(RuntimeError):
            MODULE.validate_quick_filter("Category=Benchmark")
        with self.assertRaises(RuntimeError):
            MODULE.validate_quick_project("/tmp/foreign.csproj", {})

    def test_saved_plan_fingerprint_must_match(self):
        current = {"baseCommit": "base", "worktreeFingerprint": "new"}
        MODULE.validate_saved_plan(current, current)
        with self.assertRaises(RuntimeError):
            MODULE.validate_saved_plan(
                {"baseCommit": "base", "worktreeFingerprint": "old"}, current
            )

    def test_contracts_select_godot_and_full(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            projects = {
                "Origo.GodotAdapter/Origo.GodotAdapter.csproj": root / "adapter.csproj",
                "Origo.SourceGeneration/Origo.SourceGeneration.csproj": root / "source.csproj",
                "Origo.SourceGeneration.Tests/Origo.SourceGeneration.Tests.csproj": root / "source.tests.csproj",
                "Origo.Core.Tests/Origo.Core.Tests.csproj": root / "core.tests.csproj",
                "Origo.GodotAdapter.Tests/Origo.GodotAdapter.Tests.csproj": root / "adapter.tests.csproj",
            }
            original_project_files = MODULE.project_files
            original_evaluated = MODULE.evaluated_references
            original_fingerprint = MODULE.fingerprint
            try:
                MODULE.project_files = lambda _root: projects
                MODULE.evaluated_references = lambda _root, _projects: {name: set() for name in projects}
                MODULE.fingerprint = lambda *_args: "test"
                plan = MODULE.classify(
                    root,
                    [
                        MODULE.Change("A", "Origo.Core/NewThing.cs"),
                        MODULE.Change("M", "Origo.GodotAdapter/Bootstrap/Host.cs"),
                        MODULE.Change("M", "Origo.SourceGeneration/Generator.cs"),
                        MODULE.Change("M", "scripts/bash/format.sh"),
                    ],
                    "base",
                )
            finally:
                MODULE.project_files = original_project_files
                MODULE.evaluated_references = original_evaluated
                MODULE.fingerprint = original_fingerprint
            self.assertTrue(plan["requiresFull"])
            self.assertEqual(plan["additionalGates"], ["godot"])
            self.assertIn("Origo.SourceGeneration.Tests/Origo.SourceGeneration.Tests.csproj", plan["selectedProjects"])
            self.assertIn("Origo.Core.Tests/Origo.Core.Tests.csproj", plan["selectedProjects"])
            self.assertIn("Origo.GodotAdapter.Tests/Origo.GodotAdapter.Tests.csproj", plan["selectedProjects"])


if __name__ == "__main__":
    unittest.main()
