#!/usr/bin/env bash
# Validate the packed release artifact set: identities, exact shell/kernel
# pairing, dependency direction, analyzer delivery, and kernel isolation.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
source "$ROOT/scripts/bash/python-env.sh"

ARTIFACTS_DIR="${1:-./artifacts}"
VERSION="${2:-}"
[[ -n "$VERSION" ]] || { echo "ERROR: usage: $0 <artifacts-dir> <version>" >&2; exit 2; }
[[ -d "$ARTIFACTS_DIR" ]] || { echo "ERROR: artifacts directory not found: $ARTIFACTS_DIR" >&2; exit 2; }

# The adapter package must depend on the GodotSharp version that matches the
# Godot.NET.Sdk pin the adapter is built against. The pin parser lives in
# download-godot.sh, so a Godot SDK bump cannot leave this expectation behind.
GODOT_SDK_VERSION=$(bash "$ROOT/scripts/bash/download-godot.sh" --print-version)

origo_python - "$ARTIFACTS_DIR" "$VERSION" "$GODOT_SDK_VERSION" <<'PY'
import os
import re
import sys
import xml.etree.ElementTree as ET
import zipfile

artifacts_dir, version, godot_sdk_version = sys.argv[1], sys.argv[2], sys.argv[3]
expected = {
    "Origo.Core.Contracts",
    "Origo.Core",
    "Origo.GodotAdapter",
    "Origo.ConsoleBridge",
    "Origo.Testing",
}
failures = []


def nuspec(path):
    with zipfile.ZipFile(path) as package:
        name = next(n for n in package.namelist() if n.endswith(".nuspec"))
        return ET.fromstring(package.read(name))


def dependency_groups(root):
    ns = {"n": root.tag.split("}")[0].strip("{")}
    groups = []
    group_nodes = root.findall(".//n:dependencies/n:group", ns)
    if group_nodes:
        for group in group_nodes:
            tfm = group.get("targetFramework") or "<default>"
            entries = {}
            for dep in group.findall("n:dependency", ns):
                entries[dep.get("id")] = {
                    "version": (dep.get("version") or "").strip(),
                    "include": (dep.get("include") or "").strip(),
                    "exclude": (dep.get("exclude") or "").strip(),
                }
            groups.append((tfm, entries))
    else:
        entries = {}
        for dep in root.findall(".//n:dependency", ns):
            entries[dep.get("id")] = {
                "version": (dep.get("version") or "").strip(),
                "include": (dep.get("include") or "").strip(),
                "exclude": (dep.get("exclude") or "").strip(),
            }
        groups.append(("<default>", entries))
    return groups


packages = {}
for filename in os.listdir(artifacts_dir):
    if not filename.endswith(".nupkg") or filename.endswith(".symbols.nupkg"):
        continue
    path = os.path.join(artifacts_dir, filename)
    root = nuspec(path)
    package_id = root.find(".//{*}id").text
    package_version = root.find(".//{*}version").text
    if package_id in packages:
        failures.append(f"duplicate package id: {package_id}")
    packages[package_id] = (path, package_version, dependency_groups(root))

for package_id in sorted(expected - set(packages)):
    failures.append(f"missing required package: {package_id}")
for package_id in sorted(set(packages) - expected):
    failures.append(f"unexpected package in release artifact set: {package_id}")

for package_id, (_, package_version, _) in packages.items():
    if package_version != version:
        failures.append(f"{package_id}: package version {package_version} != release version {version}")

if "Origo.GodotAdapter.Kernel" in packages:
    failures.append("Origo.GodotAdapter.Kernel must not exist; Adapter is one shell package.")

pairing = {
    "Origo.ConsoleBridge": {"Origo.Core.Contracts": version},
    "Origo.Core": {"Origo.Core.Contracts": version},
    "Origo.GodotAdapter": {"Origo.Core": version, "GodotSharp": godot_sdk_version},
    "Origo.Testing": {"Origo.Core": version},
}
# Mirror NuGet.LibraryModel.LibraryIncludeFlags / LibraryIncludeFlagUtils.GetFlags:
# 7 bits (Runtime, Compile, Build, Native, ContentFiles, Analyzers, BuildTransitive);
# BuildTransitive implies Build (0x44); None is bitwise 0; omitted include defaults to
# NoContent (all bits except ContentFiles).
all_assets = {
    "compile",
    "runtime",
    "contentfiles",
    "build",
    "buildtransitive",
    "analyzers",
    "native",
}
default_included_assets = all_assets - {"contentfiles"}
required_origo_assets = {
    "compile",
    "runtime",
    "build",
    "buildtransitive",
    "analyzers",
}
asset_flag_map = {
    "all": all_assets,
    "none": set(),
    "compile": {"compile"},
    "runtime": {"runtime"},
    "contentfiles": {"contentfiles"},
    "build": {"build"},
    "buildtransitive": {"buildtransitive", "build"},
    "analyzers": {"analyzers"},
    "native": {"native"},
}


def parse_nuget_asset_flags(raw):
    flags = set()
    for token in raw.split(","):
        normalized = token.strip().lower()
        if normalized:
            flags |= asset_flag_map.get(normalized, set())
    return flags


for package_id, requirements in pairing.items():
    if package_id not in packages:
        continue
    for tfm, deps in packages[package_id][2]:
        for dependency_id, required_version in requirements.items():
            expected_version = (
                f"[{required_version}]" if dependency_id.startswith("Origo.") else required_version
            )
            if dependency_id not in deps:
                failures.append(
                    f"{package_id} ({tfm}): missing dependency {dependency_id} {expected_version}"
                )
                continue
            if deps[dependency_id]["version"] != expected_version:
                failures.append(
                    f"{package_id}: dependency {dependency_id} version "
                    f"{deps[dependency_id]['version']} != {expected_version}"
                )
            if dependency_id.startswith("Origo."):
                include_raw = deps[dependency_id]["include"]
                exclude_raw = deps[dependency_id]["exclude"]
                effective = (
                    parse_nuget_asset_flags(include_raw)
                    if include_raw
                    else set(default_included_assets)
                )
                effective -= parse_nuget_asset_flags(exclude_raw)

                missing_assets = sorted(required_origo_assets - effective)
                if missing_assets:
                    failures.append(
                        f"{package_id}: dependency {dependency_id} omits required transitive assets "
                        f"{missing_assets} (include='{include_raw}', exclude='{exclude_raw}'; "
                        'PrivateAssets="none" is required for transitive assets)'
                    )

expected_origo_dependencies = {
    "Origo.Core.Contracts": set(),
    "Origo.Core": {"Origo.Core.Contracts"},
    "Origo.GodotAdapter": {"Origo.Core"},
    "Origo.ConsoleBridge": {"Origo.Core.Contracts"},
    "Origo.Testing": {"Origo.Core"},
}
for package_id, expected_deps in expected_origo_dependencies.items():
    if package_id not in packages:
        continue
    for tfm, deps in packages[package_id][2]:
        actual_deps = {dep for dep in deps if dep.startswith("Origo.")}
        if actual_deps != expected_deps:
            failures.append(
                f"{package_id}: Origo dependency set {sorted(actual_deps)} "
                f"!= expected {sorted(expected_deps)}")

for package_id in sorted(expected & set(packages)):
    with zipfile.ZipFile(packages[package_id][0]) as package:
        names = set(package.namelist())
        dll_tfms = sorted(
            n.split("/")[1]
            for n in names
            if n.startswith("lib/") and n.count("/") == 2 and n.endswith(f"/{package_id}.dll")
        )
        xml_tfms = sorted(
            n.split("/")[1]
            for n in names
            if n.startswith("lib/") and n.count("/") == 2 and n.endswith(f"/{package_id}.xml")
        )
        if not xml_tfms:
            failures.append(f"{package_id}: missing XML documentation file lib/<tfm>/{package_id}.xml")
        for tfm in dll_tfms:
            if f"lib/{tfm}/{package_id}.xml" not in names:
                failures.append(
                    f"{package_id}: missing sibling XML documentation file lib/{tfm}/{package_id}.xml"
                )

if "Origo.Core.Contracts" in packages:
    with zipfile.ZipFile(packages["Origo.Core.Contracts"][0]) as package:
        if not any(name == "analyzers/dotnet/cs/Origo.SourceGeneration.dll" for name in package.namelist()):
            failures.append("Origo.Core.Contracts is missing analyzers/dotnet/cs/Origo.SourceGeneration.dll")

kernel_members = {}
for shell_package in ("Origo.Core", "Origo.GodotAdapter", "Origo.ConsoleBridge", "Origo.Testing"):
    if shell_package not in packages:
        continue
    with zipfile.ZipFile(packages[shell_package][0]) as package:
        kernel_members[shell_package] = [
            n for n in package.namelist()
            if n.endswith("/Origo.Core.Kernel.dll")
        ]
core_kernel = kernel_members.get("Origo.Core", [])
if "Origo.Core" in packages and not any(n.startswith("lib/") and n.count("/") >= 2 for n in core_kernel):
    failures.append("Origo.Core: kernel implementation assembly is not embedded in lib/.")
for shell_package in ("Origo.GodotAdapter", "Origo.ConsoleBridge", "Origo.Testing"):
    if kernel_members.get(shell_package):
        failures.append(
            f"{shell_package}: kernel implementation assembly embedded: "
            f"{kernel_members[shell_package]}")

if failures:
    print("Release package validation FAILED:", file=sys.stderr)
    for failure in failures:
        print(f"  - {failure}", file=sys.stderr)
    sys.exit(1)

print(f"Release package set OK: {len(packages)} packages at exact version {version}.")
PY
