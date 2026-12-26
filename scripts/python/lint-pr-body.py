#!/usr/bin/env python3
"""Lint the pull-request title and body that GitHub uses for squash merges.

The PR title becomes the squash commit subject and the PR body becomes its
body. Local ``lint-commits.sh`` cannot see that generated commit, so the same
subject and body rules are checked on the PR event instead. Fenced code blocks,
Markdown table rows, and single-URL lines are exempt from the body-line rule
because they are not prose that can be wrapped.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys
from pathlib import Path

_CONVENTIONAL_SUBJECT = re.compile(
    r"^(feat|fix|docs|style|refactor|perf|test|build|ci|chore|revert)"
    r"(\([^)]*\))?!?: .+"
)


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description=(
            "Lint a PR title and body against squash-merge commit rules. "
            "With no CLI flags, reads the GitHub Actions event from "
            "GITHUB_EVENT_PATH."
        )
    )
    parser.add_argument(
        "--title",
        help="PR title to validate locally (requires --body or --body-file).",
    )
    body_group = parser.add_mutually_exclusive_group()
    body_group.add_argument(
        "--body",
        help="PR body text to validate locally.",
    )
    body_group.add_argument(
        "--body-file",
        help="Path to a file containing the PR body, or '-' for stdin.",
    )
    parser.add_argument(
        "--number",
        type=int,
        default=9999,
        help=(
            "Simulated PR number for local title-length checks "
            "(default: 9999, reserving 8 chars for ' (#9999)')."
        ),
    )
    return parser.parse_args(argv)


def lint_pull_request(
    title: str, body: str, number: int | None
) -> list[str]:
    failures: list[str] = []

    title = title.strip()
    subject = title
    if number and not re.search(rf"\(#{number}\)$", subject):
        subject = f"{subject} (#{number})"
    if not title:
        failures.append("PR title is empty.")
    elif "\n" in title or "\r" in title:
        failures.append("PR title must be a single line.")
    else:
        if not _CONVENTIONAL_SUBJECT.match(subject):
            failures.append(
                f"PR title does not become a Conventional Commit subject: '{subject}'"
            )
        if len(subject) > 72:
            failures.append(
                f"PR title becomes a subject longer than 72 characters: '{subject}'"
            )
        if title.endswith(".") or subject.endswith("."):
            failures.append(f"PR title must not end with a period: '{title}'")

    in_fence = False
    for line_number, line in enumerate(body.splitlines(), start=1):
        stripped = line.strip()
        if stripped.startswith("```"):
            in_fence = not in_fence
            continue
        if in_fence or not stripped:
            continue
        if stripped.startswith("|") or stripped.startswith(("http://", "https://")):
            continue
        if len(line) > 72:
            failures.append(
                f"body line {line_number} is longer than 72 characters: {line}"
            )
    if in_fence:
        failures.append("PR body has an unclosed fenced code block (```).")

    return failures


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    local_mode = (
        args.title is not None
        or args.body is not None
        or args.body_file is not None
    )

    if local_mode:
        if args.title is None:
            print("ERROR: --title is required in local mode.", file=sys.stderr)
            return 2
        if args.body is None and args.body_file is None:
            print(
                "ERROR: --body or --body-file is required in local mode.",
                file=sys.stderr,
            )
            return 2
        if args.number < 1:
            print(
                "ERROR: --number must be a positive integer.",
                file=sys.stderr,
            )
            return 2
        if args.body_file is not None:
            if args.body_file == "-":
                body = sys.stdin.read()
            else:
                body_path = Path(args.body_file)
                if not body_path.is_file():
                    print(
                        f"ERROR: --body-file not found: {args.body_file}",
                        file=sys.stderr,
                    )
                    return 2
                body = body_path.read_text(encoding="utf-8")
        else:
            body = args.body
        title = args.title
        number: int | None = args.number
    else:
        event_path = os.environ.get("GITHUB_EVENT_PATH")
        if not event_path:
            print(
                "ERROR: GITHUB_EVENT_PATH is not set. Pass --title and "
                "--body/--body-file to lint locally.",
                file=sys.stderr,
            )
            return 2

        event = json.loads(Path(event_path).read_text(encoding="utf-8"))
        pull_request = event.get("pull_request") or {}
        author = (pull_request.get("user") or {}).get("login", "")
        if author == "dependabot[bot]":
            print("Skipping Dependabot PR (bot-generated message).")
            return 0

        title = pull_request.get("title") or ""
        body = pull_request.get("body") or ""
        number = pull_request.get("number")

    failures = lint_pull_request(title, body, number)
    if failures:
        print(
            "The PR title/body become the squash commit message and must follow "
            "the commit-message rules:",
            file=sys.stderr,
        )
        for failure in failures:
            print(f"  - {failure}", file=sys.stderr)
        return 1

    print("PR title/body lint: OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
