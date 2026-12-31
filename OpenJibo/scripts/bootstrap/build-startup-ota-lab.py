#!/usr/bin/env python3
"""Build two deterministic Startup packages for offline OTA lab work."""
import argparse
import hashlib
import io
import json
from pathlib import Path
from zipfile import ZIP_STORED, ZipFile, ZipInfo


ROOT = Path(__file__).resolve().parents[3]
SKILL = Path("OpenJibo/robot/skills/openjibo-startup")
BASELINE = "0.3.0"
CANDIDATE = "0.3.1"
PAYLOAD = {
    "LICENSE": Path("LICENSE"),
    "index.html": SKILL / "index.html",
    "openjibo-hero.png": SKILL / "openjibo-hero.png",
    "package.json": SKILL / "package.json",
    "startup.js": SKILL / "startup.js",
}


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def json_bytes(value):
    return (json.dumps(value, indent=2, sort_keys=True) + "\n").encode("utf-8")


def zip_bytes(members):
    output = io.BytesIO()
    with ZipFile(output, "w") as archive:
        for name, data in sorted(members.items()):
            entry = ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            entry.compress_type = ZIP_STORED
            archive.writestr(entry, data)
    return output.getvalue()


def build(root):
    source = {}
    for name, relative_path in PAYLOAD.items():
        data = (root / relative_path).read_bytes()
        if name != "openjibo-hero.png":
            data = data.decode("utf-8").replace("\r\n", "\n").encode("utf-8")
        source[name] = data
    manifest = json.loads(source["package.json"])
    if (manifest.get("name"), manifest.get("version"), manifest.get("license"),
            manifest.get("main"), manifest.get("jibo")) != (
            "openjibo-startup", BASELINE, "MIT", "startup.js", {"main": "index.html"}):
        raise ValueError("Unexpected Startup baseline manifest")

    status = b"<p>Startup skill loaded</p>"
    if source["index.html"].count(status) != 1:
        raise ValueError("Expected exactly one Startup status marker")
    candidate = {
        **source,
        "package.json": json_bytes({**manifest, "version": CANDIDATE}),
        "index.html": source["index.html"].replace(
            status, status + f"<p>OTA lab candidate {CANDIDATE}</p>".encode("utf-8")),
    }

    bundle = {}
    releases = []
    for version, files in ((BASELINE, source), (CANDIDATE, candidate)):
        filename = f"openjibo-startup-{version}.zip"
        package = zip_bytes(files)
        bundle[filename] = package
        releases.append({
            "file": filename,
            "version": version,
            "sha256": sha256(package),
            "sizeBytes": len(package),
            "members": {
                name: {"sha256": sha256(data), "sizeBytes": len(data)}
                for name, data in files.items()
            },
        })
    bundle["lab-inventory.json"] = json_bytes({
        "schema": "openjibo.startup-ota-lab-inventory.v1",
        "scope": "offline-lab",
        "sources": {
            name: {"path": path.as_posix(), "sha256": sha256(source[name])}
            for name, path in PAYLOAD.items()
        },
        "candidateChanges": ["package.json", "index.html"],
        "declaredLicense": "MIT",
        "releaseSignaturesPresent": False,
        "redistributionReviewComplete": False,
        "releases": releases,
    })
    return zip_bytes(bundle)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="New output ZIP in an existing directory")
    args = parser.parse_args()
    try:
        bundle = build(ROOT)
        with args.output.open("xb") as output:
            output.write(bundle)
    except (OSError, ValueError) as error:
        parser.exit(2, f"OTA lab build failed: {error}\n")
    print(f"Unsigned offline bundle SHA-256 {sha256(bundle)}")


if __name__ == "__main__":
    main()
