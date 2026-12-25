#!/usr/bin/env python3
"""Regression tests for scripts/bash/validate-release-packages.sh.

Build synthetic but structurally real .nupkg fixtures, then exercise the
release artifact validator's happy path and its failure modes for missing
packages, version mismatches, dependency mismatches, analyzer loss, a missing
or leaked kernel implementation assembly, and unexpected packages. Run from
scripts/bash/lint-scripts.sh so the release gate is covered by normal CI and
local script lint.
"""

from __future__ import annotations

import shutil
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
VALIDATOR = ROOT / "scripts" / "bash" / "validate-release-packages.sh"
VERSION = "1.2.3"
# The adapter package must depend on the GodotSharp version matching the
# Godot.NET.Sdk pin; the fixture asks the same pin parser the validator uses so
# a Godot SDK bump cannot leave this test behind.
GODOT_SDK_VERSION = subprocess.run(
    ["bash", str(ROOT / "scripts" / "bash" / "download-godot.sh"), "--print-version"],
    text=True,
    capture_output=True,
    check=True,
).stdout.strip()
PACKAGE_IDS = (
    "Origo.Core.Contracts",
    "Origo.Core",
    "Origo.GodotAdapter",
    "Origo.ConsoleBridge",
    "Origo.Testing",
)
ANALYZER_ASSET = "analyzers/dotnet/cs/Origo.SourceGeneration.dll"
KERNEL_ASSET = "lib/net10.0/Origo.Core.Kernel.dll"
REF_KERNEL_ASSET = "ref/net10.0/Origo.Core.Kernel.dll"
RUNTIME_KERNEL_ASSET = "runtimes/any/lib/net10.0/Origo.Core.Kernel.dll"


def fail(message: str) -> None:
    print(f"ERROR: {message}", file=sys.stderr)
    raise SystemExit(1)


def run_validator(artifacts: Path) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        ["bash", str(VALIDATOR), str(artifacts), VERSION],
        text=True,
        capture_output=True,
        check=False,
    )


def write_package(
    directory: Path,
    package_id: str,
    version: str = VERSION,
    dependencies: tuple[tuple[str, ...], ...] = (),
    extra_entries: tuple[str, ...] = (),
    include_analyzer: bool = False,
    include_xml_doc: bool = True,
    extra_dependency_groups: tuple[tuple[str, tuple[tuple[str, ...], ...]], ...] = (),
) -> None:
    def render_deps(dep_list: tuple[tuple[str, ...], ...]) -> str:
        parts = []
        for dep in dep_list:
            dependency_id, dependency_version = dep[0], dep[1]
            exclude_attr = f' exclude="{dep[2]}"' if len(dep) > 2 and dep[2] else ""
            include_attr = f' include="{dep[3]}"' if len(dep) > 3 and dep[3] else ""
            parts.append(
                f'<dependency id="{dependency_id}" version="{dependency_version}"{exclude_attr}{include_attr}/>'
            )
        return "".join(parts)

    groups_xml = f'<group targetFramework="net10.0">{render_deps(dependencies)}</group>'
    for tfm, tfm_deps in extra_dependency_groups:
        groups_xml += f'<group targetFramework="{tfm}">{render_deps(tfm_deps)}</group>'
    nuspec = (
        '<?xml version="1.0" encoding="utf-8"?>'
        '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">'
        "<metadata>"
        f"<id>{package_id}</id>"
        f"<version>{version}</version>"
        f"<dependencies>{groups_xml}</dependencies>"
        "</metadata>"
        "</package>"
    )
    path = directory / f"{package_id}.{version}.nupkg"
    with zipfile.ZipFile(path, "w") as package:
        package.writestr(f"{package_id}.nuspec", nuspec)
        package.writestr(f"lib/net10.0/{package_id}.dll", b"fixture")
        if include_xml_doc:
            package.writestr(f"lib/net10.0/{package_id}.xml", b"<doc/>")
        if include_analyzer:
            package.writestr(ANALYZER_ASSET, b"fixture")
        for entry in extra_entries:
            package.writestr(entry, b"fixture")


def write_valid_packages(directory: Path) -> None:
    write_package(directory, "Origo.Core.Contracts", include_analyzer=True)
    write_package(
        directory,
        "Origo.Core",
        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "", "All"),),
        extra_entries=(KERNEL_ASSET,),
    )
    write_package(
        directory,
        "Origo.GodotAdapter",
        dependencies=(("Origo.Core", f"[{VERSION}]", "", "All"), ("GodotSharp", GODOT_SDK_VERSION)),
    )
    write_package(
        directory,
        "Origo.ConsoleBridge",
        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "", "All"),),
    )
    write_package(
        directory,
        "Origo.Testing",
        dependencies=(("Origo.Core", f"[{VERSION}]", "", "All"),),
    )


def expect_success(artifacts: Path, label: str) -> None:
    result = run_validator(artifacts)
    if result.returncode != 0 or "Release package set OK: 5 packages" not in result.stdout:
        fail(f"{label} should pass:\nstdout={result.stdout}\nstderr={result.stderr}")


def expect_failure(artifacts: Path, label: str, message: str) -> None:
    result = run_validator(artifacts)
    if result.returncode != 1 or message not in result.stderr:
        fail(
            f"{label} should fail with '{message}':\n"
            f"stdout={result.stdout}\nstderr={result.stderr}"
        )


def main() -> int:
    if not VALIDATOR.is_file():
        fail(f"validator not found: {VALIDATOR}")

    with tempfile.TemporaryDirectory(prefix="origo-release-validator-tests.") as temp:
        base = Path(temp) / "valid"
        base.mkdir()
        write_valid_packages(base)
        expect_success(base, "valid package set")

        cases: list[tuple[str, str, callable]] = [
            (
                "missing package",
                "missing required package: Origo.ConsoleBridge",
                lambda case: (case / f"Origo.ConsoleBridge.{VERSION}.nupkg").unlink(),
            ),
            (
                "version mismatch",
                f"Origo.Core: package version 9.9.9 != release version {VERSION}",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        version="9.9.9",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "dependency mismatch",
                "Origo.Core: dependency Origo.Core.Contracts version 9.9.9",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", "9.9.9"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "ConsoleBridge dependency direction",
                "Origo.ConsoleBridge: Origo dependency set ['Origo.Core'] "
                "!= expected ['Origo.Core.Contracts']",
                lambda case: (
                    (case / f"Origo.ConsoleBridge.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.ConsoleBridge",
                        dependencies=(("Origo.Core", f"[{VERSION}]"),),
                    ),
                ),
            ),
            (
                "missing analyzer",
                "Origo.Core.Contracts is missing analyzers/dotnet/cs/Origo.SourceGeneration.dll",
                lambda case: (
                    (case / f"Origo.Core.Contracts.{VERSION}.nupkg").unlink(),
                    write_package(case, "Origo.Core.Contracts", include_analyzer=False),
                ),
            ),
            (
                "missing kernel assembly",
                "Origo.Core: kernel implementation assembly is not embedded in lib/.",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]"),),
                    ),
                ),
            ),
            (
                "kernel leaked into adapter",
                "Origo.GodotAdapter: kernel implementation assembly embedded",
                lambda case: (
                    (case / f"Origo.GodotAdapter.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.GodotAdapter",
                        dependencies=(("Origo.Core", f"[{VERSION}]"), ("GodotSharp", GODOT_SDK_VERSION)),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "kernel leaked into adapter ref",
                "Origo.GodotAdapter: kernel implementation assembly embedded",
                lambda case: (
                    (case / f"Origo.GodotAdapter.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.GodotAdapter",
                        dependencies=(("Origo.Core", f"[{VERSION}]"), ("GodotSharp", GODOT_SDK_VERSION)),
                        extra_entries=(REF_KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "kernel leaked into bridge runtimes",
                "Origo.ConsoleBridge: kernel implementation assembly embedded",
                lambda case: (
                    (case / f"Origo.ConsoleBridge.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.ConsoleBridge",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]"),),
                        extra_entries=(RUNTIME_KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "kernel leaked into testing",
                "Origo.Testing: kernel implementation assembly embedded",
                lambda case: (
                    (case / f"Origo.Testing.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Testing",
                        dependencies=(("Origo.Core", f"[{VERSION}]", "", "All"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "kernel only under ref in core",
                "Origo.Core: kernel implementation assembly is not embedded in lib/.",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]"),),
                        extra_entries=(REF_KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "GodotSharp version mismatch",
                f"Origo.GodotAdapter: dependency GodotSharp version 0.0.1 != {GODOT_SDK_VERSION}",
                lambda case: (
                    (case / f"Origo.GodotAdapter.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.GodotAdapter",
                        dependencies=(("Origo.Core", f"[{VERSION}]"), ("GodotSharp", "0.0.1")),
                    ),
                ),
            ),
            (
                "unexpected package",
                "unexpected package in release artifact set: Origo.Extra",
                lambda case: write_package(case, "Origo.Extra"),
            ),
            (
                "excluded transitive analyzers on Core",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['analyzers', 'build']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "Build,Analyzers"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "excluded transitive analyzers on Adapter",
                "Origo.GodotAdapter: dependency Origo.Core omits required transitive assets ['analyzers']",
                lambda case: (
                    (case / f"Origo.GodotAdapter.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.GodotAdapter",
                        dependencies=(
                            ("Origo.Core", f"[{VERSION}]", "Analyzers"),
                            ("GodotSharp", GODOT_SDK_VERSION),
                        ),
                    ),
                ),
            ),
            (
                "missing XML documentation",
                "Origo.Core.Contracts: missing XML documentation file lib/<tfm>/Origo.Core.Contracts.xml",
                lambda case: (
                    (case / f"Origo.Core.Contracts.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core.Contracts",
                        include_analyzer=True,
                        include_xml_doc=False,
                    ),
                ),
            ),
            (
                "multi-TFM earlier group exclude regression",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['build', 'buildtransitive']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "BuildTransitive"),),
                        extra_entries=(KERNEL_ASSET,),
                        extra_dependency_groups=(
                            ("net11.0", (("Origo.Core.Contracts", f"[{VERSION}]", "", "All"),)),
                        ),
                    ),
                ),
            ),
            (
                "include omitting analyzers",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['analyzers', 'build', 'buildtransitive']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "", "Runtime,Compile"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "include omitting build and buildTransitive",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['build', 'buildtransitive']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "", "Runtime,Compile,Analyzers"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "include omitting compile (PrivateAssets=compile output)",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['compile']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(
                            (
                                "Origo.Core.Contracts",
                                f"[{VERSION}]",
                                "",
                                "Runtime,Build,Native,ContentFiles,Analyzers,BuildTransitive",
                            ),
                        ),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "exclude compile",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['compile']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "Compile", "All"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "exclude runtime",
                "Origo.GodotAdapter: dependency Origo.Core omits required transitive assets ['runtime']",
                lambda case: (
                    (case / f"Origo.GodotAdapter.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.GodotAdapter",
                        dependencies=(
                            ("Origo.Core", f"[{VERSION}]", "Runtime", "All"),
                            ("GodotSharp", GODOT_SDK_VERSION),
                        ),
                    ),
                ),
            ),
            (
                "include only analyzers",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['build', 'buildtransitive', 'compile', 'runtime']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "", "Analyzers"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "include All with exclude Analyzers",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['analyzers']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "Analyzers", "All"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
            (
                "include None omits all required assets",
                "Origo.Core: dependency Origo.Core.Contracts omits required transitive assets ['analyzers', 'build', 'buildtransitive', 'compile', 'runtime']",
                lambda case: (
                    (case / f"Origo.Core.{VERSION}.nupkg").unlink(),
                    write_package(
                        case,
                        "Origo.Core",
                        dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", "", "None"),),
                        extra_entries=(KERNEL_ASSET,),
                    ),
                ),
            ),
        ]

        # Positive NuGet LibraryIncludeFlags cases:
        # 1. Omitted include/exclude defaults to NoContent.
        # 2. BuildTransitive implies Build (0x44).
        # 3. None is bitwise 0 when combined with other include flags or used in exclude.
        for label, exclude_attr, include_attr in (
            ("default omitted include/exclude", "", ""),
            ("BuildTransitive implies Build", "", "Runtime,Compile,Analyzers,BuildTransitive"),
            ("include with bitwise-zero None", "", "Runtime,Compile,Build,BuildTransitive,Analyzers,None"),
            ("exclude None", "None", "All"),
        ):
            ok_case = Path(temp) / label.replace(" ", "-").replace("/", "-")
            shutil.copytree(base, ok_case)
            (ok_case / f"Origo.Core.{VERSION}.nupkg").unlink()
            write_package(
                ok_case,
                "Origo.Core",
                dependencies=(("Origo.Core.Contracts", f"[{VERSION}]", exclude_attr, include_attr),),
                extra_entries=(KERNEL_ASSET,),
            )
            expect_success(ok_case, label)

        for case_name, expected_message, mutate in cases:
            case = Path(temp) / case_name.replace(" ", "-")
            shutil.copytree(base, case)
            mutate(case)
            expect_failure(case, case_name, expected_message)

    print("Release package validator: OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
