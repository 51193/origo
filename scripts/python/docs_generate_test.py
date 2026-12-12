#!/usr/bin/env python3
"""Focused tests for the local documentation generator/formatter."""

from __future__ import annotations

import importlib.util
import json
import re
import subprocess
import tempfile
import unittest
from unittest.mock import patch
from pathlib import Path

ROOT = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("origo_docs_generate", ROOT / "docs_generate.py")
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
SPEC.loader.exec_module(MODULE)


class DocsGenerateTests(unittest.TestCase):
    def test_type_declaration_normalization(self):
        self.assertEqual(
            MODULE.format_declaration("public sealed Class Origo.Core.Host :"),
            "public sealed class Origo.Core.Host",
        )
        self.assertEqual(
            MODULE.format_declaration("public Interface Origo.Core.ISndContext :"),
            "public interface Origo.Core.ISndContext",
        )

    def test_member_normalization(self):
        self.assertEqual(
            MODULE.format_member(
                "Origo.Core.Options.public int Port get:public set:public",
                "Origo.Core.Options",
            ),
            "public int Port { get; set; }",
        )
        self.assertEqual(
            MODULE.format_member(
                "Origo.Core.ISndContext.ISndSaveOperations Save get:public",
                "Origo.Core.ISndContext",
            ),
            "ISndSaveOperations Save { get; }",
        )

    def test_type_declaration_handles_readonly_and_record(self):
        self.assertEqual(
            MODULE.format_declaration("public readonly Struct Origo.Core.GridPos :"),
            "public readonly struct Origo.Core.GridPos",
        )
        self.assertEqual(
            MODULE.format_declaration("public sealed Record Origo.Core.OrigoMeta :"),
            "public sealed record Origo.Core.OrigoMeta",
        )

    def test_type_declaration_handles_delegate_and_custom_struct_kinds(self):
        self.assertEqual(
            MODULE.format_declaration("public Delegate Origo.Fixture.Handler :"),
            "public delegate Origo.Fixture.Handler",
        )
        self.assertEqual(
            MODULE.format_declaration("public readonly RecordStruct Origo.Fixture.Pair :"),
            "public readonly record struct Origo.Fixture.Pair",
        )
        self.assertEqual(
            MODULE.format_declaration("public ref Struct Origo.Fixture.Span :"),
            "public ref struct Origo.Fixture.Span",
        )
        self.assertEqual(
            MODULE.format_declaration("public abstract Record Origo.Fixture.Base :"),
            "public abstract record Origo.Fixture.Base",
        )

    def test_declaration_kind_token_does_not_rewrite_type_name(self):
        self.assertEqual(
            MODULE.format_declaration("public Class Struct :"),
            "public class Struct",
        )

    def test_render_contract_api_renders_variance_and_flow_attributes(self):
        original = MODULE.BASELINE
        with tempfile.TemporaryDirectory() as directory:
            baseline = Path(directory) / "baseline.json"
            baseline.write_text(
                json.dumps(
                    {
                        "schemaVersion": 2,
                        "assemblies": [
                            {
                                "name": "Fixture",
                                "api": [
                                    "T:public Interface Origo.Fixture.ISource<out T> : ",
                                    "M:Origo.Fixture.ISource<out T>.T Read()",
                                    "M:Origo.Fixture.ISource<out T>.bool TryRead"
                                    "([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T value)",
                                    "M:Origo.Fixture.ISource<out T>."
                                    "[return: System.Diagnostics.CodeAnalysis.MaybeNull] public T? ReadOrNull()",
                                    "T:public Delegate Origo.Fixture.Handler : ",
                                    "M:Origo.Fixture.Handler.public void Invoke(string value)",
                                ],
                            }
                        ],
                    }
                ),
                encoding="utf-8",
            )
            MODULE.BASELINE = baseline
            try:
                rendered = MODULE.render_contract_api()
            finally:
                MODULE.BASELINE = original

        # Variance is part of the declaration; it must not leak into constructed
        # member signatures, and flow attributes must be rendered inline.
        self.assertIn("### `Origo.Fixture.ISource<out T>`", rendered)
        self.assertIn("public interface Origo.Fixture.ISource<out T>", rendered)
        self.assertIn(
            "bool TryRead([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T value)",
            rendered,
        )
        self.assertIn(
            "[return: System.Diagnostics.CodeAnalysis.MaybeNull] public T? ReadOrNull()",
            rendered,
        )
        self.assertNotIn("Origo.Fixture.ISource<out T>.bool TryRead", rendered)

        # Declaration kinds the inventory can emit (delegates and the struct
        # family) render as C# keywords, not Roslyn TypeKind words.
        self.assertIn("### `Origo.Fixture.Handler`", rendered)
        self.assertIn("public delegate Origo.Fixture.Handler", rendered)
        self.assertIn("public void Invoke(string value)", rendered)

    def test_member_normalization_handles_init_and_protected(self):
        self.assertEqual(
            MODULE.format_member(
                "Origo.Core.X.public int X get:public init:public",
                "Origo.Core.X",
            ),
            "public int X { get; init; }",
        )
        self.assertEqual(
            MODULE.format_member(
                "Origo.Core.X.protected int X get:protected",
                "Origo.Core.X",
            ),
            "protected int X { get; }",
        )
        self.assertEqual(
            MODULE.format_member(
                "Origo.Core.X.public int X get:protected",
                "Origo.Core.X",
            ),
            "public int X { protected get; }",
        )
        self.assertEqual(
            MODULE.format_member(
                "Origo.Core.X.T Get<T>(); where T : class",
                "Origo.Core.X",
            ),
            "T Get<T>() where T : class",
        )

    def test_contract_api_is_generated_from_baseline(self):
        rendered = MODULE.render_contract_api()
        self.assertTrue(rendered.startswith(MODULE.GENERATED_HEADER))
        self.assertIn("Origo.Core.Snd.ISndContext", rendered)
        self.assertIn("Origo.Core.Abstractions.Snd.ISndSaveOperations", rendered)

    def test_render_rejects_unmatched_baseline_entry(self):
        original = MODULE.BASELINE
        with tempfile.TemporaryDirectory() as directory:
            baseline = Path(directory) / "baseline.json"
            baseline.write_text(
                json.dumps(
                    {
                        "assemblies": [
                            {
                                "name": "Fixture",
                                "api": [
                                    "T:public sealed Class Origo.Fixture.Type : ",
                                    "M:Origo.Fixture.Unrelated.public void Missing()",
                                ],
                            }
                        ]
                    }
                ),
                encoding="utf-8",
            )
            MODULE.BASELINE = baseline
            try:
                with self.assertRaises(ValueError):
                    MODULE.render_contract_api()
            finally:
                MODULE.BASELINE = original

    def test_contract_api_covers_every_baseline_type_and_member(self):
        data = json.loads(MODULE.BASELINE.read_text(encoding="utf-8"))
        rendered = MODULE.render_contract_api()
        # Parse the raw inventory independently of the generator's regex/helpers.
        raw_type_re = re.compile(r"(Origo\.[A-Za-z0-9_.]+(?:<[^>]+>)?)(?: :|$)")
        expected_types: set[str] = set()
        expected_type_entries = 0
        expected_member_counts: dict[str, int] = {}
        for assembly in data["assemblies"]:
            entries = assembly["api"]
            for entry in entries:
                if entry.startswith("T:"):
                    match = raw_type_re.search(entry)
                    if match:
                        expected_types.add(match.group(1))
                        expected_type_entries += 1
            for entry in entries:
                if entry.startswith("T:"):
                    continue
                body = entry.split(":", 1)[-1]
                matches = [
                    type_name
                    for type_name in expected_types
                    if body.startswith(type_name + ".")
                ]
                if not matches or "<Clone>$" in body:
                    continue
                owner = max(matches, key=len)
                expected_member_counts[owner] = expected_member_counts.get(owner, 0) + 1
        sections = {
            type_name: body
            for type_name, body in re.findall(
                r"### `([^`]+)`\n\n```csharp\n(.*?)\n```", rendered, re.DOTALL
            )
        }
        self.assertEqual(set(sections), expected_types)
        self.assertEqual(len(sections), expected_type_entries)
        self.assertEqual(
            sum(len(body.splitlines()) - 1 for body in sections.values()),
            sum(expected_member_counts.values()),
        )
        for type_name in expected_types:
            section_lines = sections[type_name].splitlines()
            self.assertGreaterEqual(len(section_lines), 1)
            rendered_member_count = len(section_lines) - 1  # first line is declaration
            self.assertEqual(
                rendered_member_count,
                expected_member_counts.get(type_name, 0),
                type_name,
            )

    def test_summary_content_rejects_quick_start_reference(self):
        original = MODULE.SUMMARY_DOCS
        with tempfile.TemporaryDirectory(dir=MODULE.ROOT) as directory:
            path = Path(directory) / "summary.md"
            path.write_text("placeholder quick start\n", encoding="utf-8")
            MODULE.SUMMARY_DOCS = [path]
            try:
                errors = MODULE.validate_summary_content()
                self.assertTrue(any("quick-start" in error for error in errors))
            finally:
                MODULE.SUMMARY_DOCS = original

    def test_current_generated_content_and_links(self):
        self.assertEqual(MODULE.check_generated(), [])
        self.assertEqual(MODULE.validate_generated_registry(), [])
        self.assertEqual(MODULE.validate_links(), [])
        self.assertEqual(MODULE.validate_no_orphan_docs(), [])
        self.assertEqual(MODULE.validate_no_language_suffix_docs(), [])

    def test_validate_no_orphan_docs_rejects_unlinked_doc(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "docs/README.md").write_text(
                "# Manual\n\n[linked](linked.md)\n", encoding="utf-8"
            )
            (root / "docs/linked.md").write_text("# Linked\n", encoding="utf-8")
            (root / "docs/orphan.md").write_text("# Orphan\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_no_orphan_docs()
                self.assertEqual(len(errors), 1)
                self.assertIn("docs/orphan.md", errors[0])
            finally:
                MODULE.ROOT = original

    def test_validate_no_orphan_docs_fails_closed_when_entry_missing(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "docs/stray.md").write_text("# Stray\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_no_orphan_docs()
                self.assertEqual(len(errors), 1)
                self.assertIn("docs/README.md: manual entry point is missing", errors[0])
            finally:
                MODULE.ROOT = original

    def test_validate_no_language_suffix_docs_rejects_en_and_zh_suffixes(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "docs/README.md").write_text("# Manual\n", encoding="utf-8")
            (root / "docs/legacy.en.md").write_text("# Legacy EN\n", encoding="utf-8")
            (root / "docs/legacy.zh.md").write_text("# Legacy ZH\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_no_language_suffix_docs()
                self.assertEqual(len(errors), 2)
                self.assertIn("docs/legacy.en.md", errors[0])
                self.assertIn("docs/legacy.zh.md", errors[1])
            finally:
                MODULE.ROOT = original

    def test_current_contractual_counts(self):
        self.assertEqual(MODULE.validate_counts(), [])

    def test_validate_counts_rejects_missing_sources(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            MODULE.ROOT = Path(directory)
            try:
                errors = MODULE.validate_counts()
                self.assertTrue(any("missing" in error for error in errors))
            finally:
                MODULE.ROOT = original

    def test_check_generated_rejects_stale_content(self):
        original_generated = MODULE.GENERATED
        original_artifacts = MODULE.GENERATED_ARTIFACTS
        with tempfile.TemporaryDirectory() as directory:
            stale = Path(directory) / "stale.md"
            stale.write_text("stale\n", encoding="utf-8")
            MODULE.GENERATED = stale
            MODULE.GENERATED_ARTIFACTS = {stale: lambda: "expected\n"}
            try:
                self.assertTrue(MODULE.check_generated())
            finally:
                MODULE.GENERATED = original_generated
                MODULE.GENERATED_ARTIFACTS = original_artifacts

    def test_validate_links_rejects_missing_repository_target(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "README.md").write_text(
                "[missing](https://github.com/51193/origo/blob/main/docs/missing.md)\n",
                encoding="utf-8",
            )
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_links()
                self.assertTrue(any("repository link target" in error for error in errors))
            finally:
                MODULE.ROOT = original

    def test_generated_registry_rejects_unregistered_file(self):
        original_generated = MODULE.GENERATED
        original_artifacts = MODULE.GENERATED_ARTIFACTS
        with tempfile.TemporaryDirectory() as directory:
            generated_dir = Path(directory)
            (generated_dir / "unregistered.md").write_text("x\n", encoding="utf-8")
            MODULE.GENERATED = generated_dir / "registered.md"
            MODULE.GENERATED_ARTIFACTS = {}
            try:
                errors = MODULE.validate_generated_registry()
                self.assertTrue(any("not registered" in error for error in errors))
            finally:
                MODULE.GENERATED = original_generated
                MODULE.GENERATED_ARTIFACTS = original_artifacts

    def test_check_staged_rejects_untracked_registered_file(self):
        original_generated = MODULE.GENERATED
        original_artifacts = MODULE.GENERATED_ARTIFACTS
        with tempfile.TemporaryDirectory() as directory:
            artifact = Path(directory) / "artifact.md"
            artifact.write_text("expected\n", encoding="utf-8")
            MODULE.GENERATED = artifact
            MODULE.GENERATED_ARTIFACTS = {artifact: lambda: "expected\n"}
            completed = subprocess.CompletedProcess([], 1, "", "")
            try:
                with patch.object(MODULE.subprocess, "run", return_value=completed):
                    errors = MODULE.check_staged_generated()
                self.assertTrue(any("not staged or tracked" in error for error in errors))
            finally:
                MODULE.GENERATED = original_generated
                MODULE.GENERATED_ARTIFACTS = original_artifacts

    def test_check_staged_rejects_missing_registered_file(self):
        original_artifacts = MODULE.GENERATED_ARTIFACTS
        with tempfile.TemporaryDirectory() as directory:
            artifact = Path(directory) / "missing.md"
            MODULE.GENERATED_ARTIFACTS = {artifact: lambda: "expected\n"}
            completed = subprocess.CompletedProcess([], 1, "", "")
            try:
                with patch.object(MODULE.subprocess, "run", return_value=completed):
                    errors = MODULE.check_staged_generated()
                self.assertTrue(any("not staged or tracked" in error for error in errors))
            finally:
                MODULE.GENERATED_ARTIFACTS = original_artifacts

    def test_github_heading_slug_matches_link_anchors(self):
        self.assertEqual(
            MODULE.github_heading_slug("list_saves / save / load / delete_save / switch_level"),
            "list_saves--save--load--delete_save--switch_level",
        )
        self.assertEqual(MODULE.github_heading_slug("bb_set"), "bb_set")
        self.assertEqual(
            MODULE.github_heading_slug("`TypedData` **Data** (object?)"),
            "typeddata-data-object",
        )

    def test_github_heading_slug_preserves_generic_identifiers(self):
        self.assertEqual(
            MODULE.github_heading_slug(r"ILogger\<TCategory\>"),
            "iloggertcategory",
        )
        self.assertEqual(
            MODULE.github_heading_slug(
                "`Origo.Core.Abstractions.Logging.ILogger<out TCategory>`"
            ),
            "origocoreabstractionsloggingiloggerout-tcategory",
        )

    def test_validate_links_accepts_generic_heading_anchor(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "README.md").write_text(
                "[generic](docs/README.md#iloggertcategory)\n", encoding="utf-8"
            )
            (root / "docs/README.md").write_text(
                "### ILogger\\<TCategory\\>\n", encoding="utf-8"
            )
            MODULE.ROOT = root
            try:
                self.assertEqual(MODULE.validate_links(), [])
            finally:
                MODULE.ROOT = original

    def test_validate_links_ignores_blob_line_anchor_ranges(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "README.md").write_text(
                "[lines](docs/README.md#L10-L20)\n", encoding="utf-8"
            )
            (root / "docs/README.md").write_text("# Manual\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                self.assertEqual(MODULE.validate_links(), [])
            finally:
                MODULE.ROOT = original

    def test_validate_links_accepts_local_and_duplicate_heading_anchors(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "README.md").write_text(
                "# Title\n\n## Repeat\n\n## Repeat\n\n"
                "[same](#repeat-1) [other](docs/README.md#section-two) "
                "[encoded](docs/README.md#section%2Dtwo)\n",
                encoding="utf-8",
            )
            (root / "docs/README.md").write_text(
                "# Manual\n\n## Section Two\n", encoding="utf-8"
            )
            MODULE.ROOT = root
            try:
                self.assertEqual(MODULE.validate_links(), [])
            finally:
                MODULE.ROOT = original

    def test_validate_links_rejects_missing_local_anchor(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "README.md").write_text(
                "# Title\n\n[bad](docs/README.md#missing-heading)\n",
                encoding="utf-8",
            )
            (root / "docs/README.md").write_text("# Manual\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_links()
                self.assertTrue(
                    any("missing local anchor" in error for error in errors), errors
                )
            finally:
                MODULE.ROOT = original

    def test_validate_links_rejects_missing_same_file_anchor(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "README.md").write_text(
                "# Title\n\n[bad](#missing)\n", encoding="utf-8"
            )
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_links()
                self.assertTrue(
                    any("missing local anchor" in error for error in errors), errors
                )
            finally:
                MODULE.ROOT = original

    def test_validate_links_rejects_missing_local_target(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "README.md").write_text("[missing](docs/missing.md)\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_links()
                self.assertTrue(any("missing link target" in error for error in errors))
            finally:
                MODULE.ROOT = original



    def test_validate_links_covers_script_map_and_github_markdown(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "docs/README.md").write_text("# Manual\n", encoding="utf-8")
            (root / "AGENTS.md").write_text("# Agents\n", encoding="utf-8")
            (root / "scripts").mkdir()
            (root / "scripts/README.md").write_text(
                "[agents](../AGENTS.md) · [manual](../docs/README.md)\n",
                encoding="utf-8",
            )
            (root / ".github/ISSUE_TEMPLATE").mkdir(parents=True)
            (root / ".github/ISSUE_TEMPLATE/bug_report.md").write_text(
                "[manual](../../docs/README.md)\n", encoding="utf-8"
            )
            MODULE.ROOT = root
            try:
                self.assertEqual(MODULE.validate_links(), [])
            finally:
                MODULE.ROOT = original

    def test_validate_links_rejects_broken_script_map_link(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            (root / "scripts").mkdir()
            (root / "scripts/README.md").write_text(
                "[missing](missing-script.md)\n", encoding="utf-8"
            )
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_links()
                self.assertTrue(
                    any(
                        "scripts/README.md" in error and "missing-script.md" in error
                        for error in errors
                    ),
                    errors,
                )
            finally:
                MODULE.ROOT = original

    def test_validate_links_rejects_broken_github_markdown_link(self):
        original = MODULE.ROOT
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            template = root / ".github/ISSUE_TEMPLATE/bug_report.md"
            template.parent.mkdir(parents=True)
            template.write_text("[missing](../../docs/missing.md)\n", encoding="utf-8")
            MODULE.ROOT = root
            try:
                errors = MODULE.validate_links()
                self.assertTrue(
                    any(
                        ".github/ISSUE_TEMPLATE/bug_report.md" in error
                        and "missing.md" in error
                        for error in errors
                    ),
                    errors,
                )
            finally:
                MODULE.ROOT = original


AGENT_SPEC = importlib.util.spec_from_file_location(
    "origo_validate_agent_docs", ROOT / "validate-agent-docs.py"
)
AGENT_GUARD = importlib.util.module_from_spec(AGENT_SPEC)
assert AGENT_SPEC.loader is not None
AGENT_SPEC.loader.exec_module(AGENT_GUARD)


class AgentDocsGuardTests(unittest.TestCase):
    def test_current_repository_passes_agent_doc_guard_with_headroom(self):
        errors, line_count, byte_count = AGENT_GUARD.validate(AGENT_GUARD.ROOT)
        self.assertEqual(errors, [])
        self.assertLess(line_count, AGENT_GUARD.MAX_LINES)
        self.assertLess(byte_count, AGENT_GUARD.MAX_BYTES - 1024)

    def test_guard_rejects_missing_prework_route_and_broken_anchor(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs").mkdir()
            agents_text = (AGENT_GUARD.ROOT / "AGENTS.md").read_text(encoding="utf-8")
            meta_text = (AGENT_GUARD.ROOT / "docs/META.md").read_text(encoding="utf-8")
            # Remove one required pre-work route and append a broken anchor link.
            mutated_agents = agents_text.replace(
                "[docs/review-process.md](docs/review-process.md)",
                "removed-route",
                1,
            ) + "\n[broken](docs/META.md#non-existent-heading)\n"
            (root / "AGENTS.md").write_text(mutated_agents, encoding="utf-8")
            (root / "docs/META.md").write_text(
                meta_text + "\nDrift reference: AGENTS.md §1.2\n",
                encoding="utf-8",
            )
            errors, _, _ = AGENT_GUARD.validate(root)
            self.assertTrue(
                any("Pre-work Gate must route to docs/review-process.md" in e for e in errors),
                errors,
            )
            self.assertTrue(
                any("link anchor does not exist" in e for e in errors),
                errors,
            )
            self.assertTrue(
                any("forbidden drift pattern" in e for e in errors),
                errors,
            )


if __name__ == "__main__":
    unittest.main()
