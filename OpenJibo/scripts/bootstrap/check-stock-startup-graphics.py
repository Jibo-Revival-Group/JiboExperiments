#!/usr/bin/env python3
"""Audit a detached ARM graphics dependency set without loading its libraries."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess


def elf_info(path):
    report = subprocess.run(
        ["readelf", "-W", "-h", "-A", "-d", "-V", "--", str(path)],
        check=True,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        env={"LC_ALL": "C"},
        timeout=15,
    ).stdout
    if not all(re.search(pattern, report, re.MULTILINE) for pattern in (
        r"^\s*Class:\s*ELF32\s*$",
        r"^\s*Data:.*little endian",
        r"^\s*Type:\s*DYN\b",
        r"^\s*Machine:\s*ARM\s*$",
        r"^\s*Flags:.*Version5 EABI",
    )) or "soft-float ABI" in report:
        raise ValueError(f"{path.name} is incompatible with the stock ARM ELF ABI")
    if re.search(r"^\s*Tag_CPU_arch:\s*v(?:[89]|[1-9][0-9])", report, re.MULTILINE):
        raise ValueError(f"{path.name} declares a CPU architecture newer than ARMv7")

    needed = re.findall(r"\(NEEDED\).*\[([^\]]+)\]", report)
    definitions = set()
    requirements = {}
    section = ""
    provider = None
    for line in report.splitlines():
        if line.startswith("Version ") and " section " in line:
            section = line.split()[1]
        if section == "definition":
            match = re.search(r"\bName: (\S+)", line)
            if match:
                definitions.add(match[1])
        if section == "needs":
            match = re.search(r"\bFile: (\S+)", line)
            if match:
                provider = match[1]
            match = re.search(r"\bName: (\S+)", line)
            if match:
                requirements.setdefault(provider, set()).add(match[1])
    uses_embedded_paths = bool(re.search(r"\((?:RPATH|RUNPATH)\)", report))
    return needed, definitions, requirements, uses_embedded_paths


def find_library(name, directories):
    if Path(name).name != name or name in ("", ".", ".."):
        raise ValueError("Expected a library name without a path")
    for root, directory in directories:
        entry = directory / name
        if entry.exists() or entry.is_symlink():
            resolved = entry.resolve(strict=True)
            if not resolved.is_relative_to(root) or not resolved.is_file():
                raise ValueError(f"{name} resolves outside its library tree or is not a file")
            return resolved
    raise ValueError(f"Missing library {name}")


def inspect(stock, candidate, entrypoints):
    stock_dirs = [stock / relative for relative in ("usr/local/electron", "lib", "usr/lib", "usr/local/lib")]
    if any(not directory.resolve().is_relative_to(stock) for directory in stock_dirs):
        raise ValueError("A stock library directory resolves outside the detached root")
    if candidate == stock or candidate.is_relative_to(stock) or stock.is_relative_to(candidate):
        raise ValueError("Use separate stock and candidate library trees")
    for name in ("ld-linux-armhf.so.3", "libc.so.6"):
        path = candidate / name
        if path.exists() or path.is_symlink():
            raise ValueError(f"Keep the stock runtime's {name}")
    directories = [(candidate, candidate)] + [(stock, directory) for directory in stock_dirs]
    entries = {name: find_library(name, directories[:1]) for name in entrypoints}
    pending = list(entries.values())
    libraries = {}
    versions = []
    embedded_paths = set()
    while pending:
        path = pending.pop()
        if path in libraries:
            continue
        needed, defined, required, uses_embedded_paths = elf_info(path)
        libraries[path] = defined
        if uses_embedded_paths:
            embedded_paths.add(path.name)
        for name in sorted(set(needed) | set(required)):
            provider = find_library(name, directories)
            pending.append(provider)
            for version in sorted(required.get(name, ())):
                versions.append((path.name, provider, version))
    for consumer, provider, version in versions:
        if version not in libraries[provider]:
            raise ValueError(f"{consumer} requires {version} from {provider.name}, which does not export it")
    hashes = {}
    for name, path in entries.items():
        with path.open("rb") as library:
            hashes[name] = hashlib.file_digest(library, "sha256").hexdigest()
    return {
        "declaredDependenciesVerified": True,
        "entrypointSha256": hashes,
        "inspectedLibraries": len(libraries),
        "versionRequirementsChecked": len(versions),
        "embeddedSearchPathsToReview": sorted(embedded_paths),
        "runtimeWebGLVerified": False,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stock_root", type=Path)
    parser.add_argument("candidate_dir", type=Path)
    parser.add_argument("entrypoints", nargs="+", help="Library names used by the selected backend")
    args = parser.parse_args()
    try:
        stock = args.stock_root.resolve(strict=True)
        candidate = args.candidate_dir.resolve(strict=True)
        if not stock.is_dir() or not candidate.is_dir() or stock == Path("/") or candidate == Path("/"):
            raise ValueError("Expected detached stock and candidate directories")
        result = inspect(stock, candidate, args.entrypoints)
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        parser.exit(1, f"Graphics intake stopped: {error}\n")
    print(json.dumps(result, sort_keys=True))


if __name__ == "__main__":
    main()
