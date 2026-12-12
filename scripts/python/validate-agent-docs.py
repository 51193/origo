#!/usr/bin/env python3
"""Meta guard for the Origo agent-instruction system.

Checks the root AGENTS.md, which is injected every session, for:
- size budget (keeps the every-turn context short and leaves headroom);
- mandatory section anchors, task-routing links, and hard-gate commands;
- existence of every local Markdown link target and heading anchor;
- known forbidden patterns;
- the tracked English docs/META authority sections and their anti-drift rules.

Run from scripts/bash/lint-scripts.sh and scripts/powershell/lint-scripts.ps1
so CI fails when the guard rails drift.
"""

from __future__ import annotations

from html import unescape
import re
import sys
from pathlib import Path
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[2]
AGENTS = ROOT / "AGENTS.md"
MAX_LINES = 300
MAX_BYTES = 16 * 1024

REQUIRED_HEADINGS = tuple(f"### 1.{number} " for number in range(1, 12))
REQUIRED_SNIPPETS = (
    "bash scripts/bash/test.sh",
    "bash scripts/bash/ci.sh",
    "bash scripts/bash/lint-commits.sh",
    "BREAKING:",
    "_origo_local/",
    "English documentation",
    "§Local Agent Work Buffer",
    "single-book mode",
    "root README",
    "numbered chapter",
    "docs/META.md",
    "docs/Origo.Core.Tests/META-TEST.md",
    "docs/release-process.md",
    "docs/review-process.md",
)
PREWORK_REQUIRED_ROUTES = (
    "docs/META.md",
    "docs/Origo.Core.Tests/META-TEST.md",
    "docs/release-process.md",
    "docs/review-process.md",
)
FORBIDDEN_PATTERNS = (
    re.compile(r"Before committing.{0,80}scripts/bash/ci\.sh"),
    re.compile(r"relevant `inbox` / `in-progress` / `blocked` item"),
)
META_FILES = (("en", ROOT / "docs/META.md"),)
META_REQUIRED_SNIPPETS = {
    "en": (
        "Environment Bootstrap",
        "Local Agent Work Buffer",
        "single-book work buffer",
        "English documentation",
        "contract-api.md",
        "Test harness",
        "related tests",
        "relevant git history",
        "unverified",
    ),
}
META_FORBIDDEN_PATTERNS = (
    re.compile(r"AGENTS\.md\s*§"),
)
LINK_PATTERN = re.compile(r"(?<!!)\[[^\]]*\]\(([^)]+)\)")
HEADING_RE = re.compile(r"^(#{1,6})\s+(.*?)\s*#*\s*$", re.MULTILINE)
EXTERNAL_PREFIXES = ("http://", "https://", "mailto:")


def strip_code_fences(text: str) -> str:
    lines = text.splitlines()
    result = []
    in_fence = False
    for line in lines:
        if line.lstrip().startswith("```"):
            in_fence = not in_fence
            result.append("")
            continue
        result.append("" if in_fence else line)
    return "\n".join(result)


def github_heading_slug(text: str) -> str:
    text = unescape(text)
    text = re.sub(r"`([^`]*)`", r"\1", text)
    text = re.sub(r"\\([\\`*_{}\[\]()#+\-.!<>|])", r"\1", text)
    text = re.sub(r"!\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(
        r"</?(?:a|abbr|b|br|code|em|i|kbd|mark|small|span|strong|sub|sup|u)\b[^>]*>",
        "",
        text,
        flags=re.IGNORECASE,
    )
    text = text.strip().lower()
    text = re.sub(r"[^\w\- ]", "", text)
    return text.replace(" ", "-")


def markdown_anchor_targets(path: Path) -> set[str]:
    text = strip_code_fences(path.read_text(encoding="utf-8"))
    anchors: set[str] = set()
    occurrences: dict[str, int] = {}
    for match in HEADING_RE.finditer(text):
        heading = match.group(2).strip()
        if not heading:
            continue
        base = github_heading_slug(heading)
        if not base:
            continue
        count = occurrences.get(base, 0)
        occurrences[base] = count + 1
        anchors.add(base if count == 0 else f"{base}-{count}")
    return anchors


def validate(root: Path = ROOT) -> tuple[list[str], int, int]:
    agents = root / "AGENTS.md"
    if not agents.is_file():
        return (
            ["AGENTS.md is missing; it is the repository marker and agent entry point."],
            0,
            0,
        )

    text = agents.read_text(encoding="utf-8")
    lines = text.splitlines()
    byte_count = len(text.encode("utf-8"))
    errors: list[str] = []

    if len(lines) > MAX_LINES:
        errors.append(
            f"AGENTS.md has {len(lines)} lines (budget: {MAX_LINES}); "
            "move detail into docs/ instead of growing the injected context."
        )
    if byte_count > MAX_BYTES:
        errors.append(
            f"AGENTS.md has {byte_count} bytes (budget: {MAX_BYTES}); "
            "move detail into docs/ instead of growing the injected context."
        )

    for heading in REQUIRED_HEADINGS:
        if not any(line.startswith(heading) for line in lines):
            errors.append(f"AGENTS.md is missing mandatory heading '{heading.strip()}'.")

    for snippet in REQUIRED_SNIPPETS:
        if snippet not in text:
            errors.append(f"AGENTS.md is missing mandatory hard-gate text: '{snippet}'.")

    try:
        prework_start = next(
            index for index, line in enumerate(lines)
            if line.startswith("## 0. Pre-work Gate")
        )
        prework_end = next(
            (index for index in range(prework_start + 1, len(lines))
             if lines[index].startswith("## ")),
            len(lines),
        )
        prework = "\n".join(lines[prework_start:prework_end])
    except StopIteration:
        prework = ""
    for route in PREWORK_REQUIRED_ROUTES:
        if route not in prework:
            errors.append(
                f"AGENTS.md Pre-work Gate must route to {route}."
            )

    for pattern in FORBIDDEN_PATTERNS:
        if pattern.search(text):
            errors.append(f"AGENTS.md contains forbidden pattern: /{pattern.pattern}/")

    meta_files = tuple((lang, root / rel.relative_to(ROOT)) for lang, rel in META_FILES)
    for language, meta_path in meta_files:
        if not meta_path.is_file():
            errors.append(
                f"{meta_path.relative_to(root).as_posix()} is missing; "
                "META is the tracked authority for environment and buffer rules."
            )
            continue

        meta_text = meta_path.read_text(encoding="utf-8")
        for snippet in META_REQUIRED_SNIPPETS[language]:
            if snippet not in meta_text:
                errors.append(
                    f"{meta_path.relative_to(root).as_posix()} is missing mandatory authority text: '{snippet}'."
                )
        for pattern in META_FORBIDDEN_PATTERNS:
            if pattern.search(meta_text):
                errors.append(
                    f"{meta_path.relative_to(root).as_posix()} contains forbidden drift pattern: /{pattern.pattern}/"
                )

    for match in LINK_PATTERN.finditer(strip_code_fences(text)):
        raw_target = match.group(1).strip()
        if raw_target.startswith(EXTERNAL_PREFIXES):
            continue
        if raw_target.startswith("#"):
            resolved = agents
            fragment = raw_target[1:]
        else:
            target, _, fragment = raw_target.partition("#")
            target = target.split("?", 1)[0]
            if not target:
                continue
            resolved = (agents.parent / target).resolve()
            if not resolved.exists():
                rel_display = (
                    resolved.relative_to(root).as_posix()
                    if resolved.is_relative_to(root)
                    else str(resolved)
                )
                errors.append(
                    f"AGENTS.md link target does not exist: '{raw_target}' -> {rel_display}"
                )
                continue
        if fragment and resolved.suffix.lower() == ".md":
            fragment = unquote(fragment)
            if not re.fullmatch(r"L\d+(?:-L?\d+)?", fragment):
                if fragment not in markdown_anchor_targets(resolved):
                    errors.append(
                        f"AGENTS.md link anchor does not exist: '{raw_target}'"
                    )

    return errors, len(lines), byte_count


def main() -> int:
    errors, line_count, byte_count = validate(ROOT)
    if errors:
        print("Agent-doc guard FAILED:", file=sys.stderr)
        for error in errors:
            print(f"  - {error}", file=sys.stderr)
        return 1

    print(f"Agent-doc guard: OK ({line_count} lines, {byte_count} bytes).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
