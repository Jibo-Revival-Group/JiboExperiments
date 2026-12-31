#!/usr/bin/env python3
"""Report wake model bindings and files from an extracted Jibo services tree."""

import argparse
import json
from pathlib import Path, PurePosixPath


MODEL_ROOT = PurePosixPath("/usr/local/share/asr")
WAKE_TEMPLATES = ("hey_jibo_resident", "hey_jibo", "hey_jibo_cloud")
MODEL_FILES = ("net.raw", "search.raw", "lts.raw")
PHRASE_SPOTTER = "SENSORY_PHRASESPOTTING"


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def model_name(binding):
    path = PurePosixPath(binding)
    if path.parent != MODEL_ROOT or path.name in ("", ".."):
        raise ValueError("wake model binding is outside the stock ASR model directory")
    return path.name


def resource(path):
    try:
        if path.is_file():
            size = path.stat().st_size
            return {"state": "present" if size else "empty", "bytes": size}
        return {"state": "unresolved-link" if path.is_symlink() else "missing"}
    except OSError:
        return {"state": "unreadable"}


def inspect_model(directory):
    manifest = directory / "manifest.txt"
    fields = {}
    if manifest.is_file():
        for line in manifest.read_text(encoding="utf-8-sig").splitlines():
            key, separator, value = line.partition("=")
            if separator:
                fields[key.strip()] = value.strip()
    if fields.get("type") != PHRASE_SPOTTER:
        return None

    vocabulary = []
    in_vocabulary = False
    config = directory / "config.txt"
    if config.is_file():
        for line in config.read_text(encoding="utf-8-sig").splitlines():
            line = line.strip()
            if line.startswith("::"):
                in_vocabulary = line == "::Vocabulary"
            elif in_vocabulary and line:
                vocabulary.append(line)

    files = {name: resource(directory / name) for name in MODEL_FILES}
    return {
        "name": directory.name,
        "vocabulary": vocabulary,
        "files": files,
        "runtimeFilesPresent": all(entry["state"] == "present" for entry in files.values()),
    }


def inspect(services):
    config = services / "etc"
    jetstream = read_json(config / "jibo-jetstream-service.json")
    asr = read_json(config / "jibo-asr-service.json")["AsrService"]
    resident = json.loads(asr["resident_task"])
    templates = asr["task_templates"]
    bindings = {"jetstream": model_name(jetstream["RecogHJ"]["config_path"])}
    for name in WAKE_TEMPLATES:
        # The first object describes the phrase spotter. Later objects are for
        # speaker identity, audio capture, or command recognition after wake.
        spotter, _ = json.JSONDecoder().raw_decode(templates[name]["input_template"].lstrip())
        bindings[name] = model_name(spotter["path"])

    models = []
    for directory in sorted((services / "share" / "asr").iterdir()):
        if directory.is_dir():
            model = inspect_model(directory)
            if model is not None:
                models.append(model)

    bound_models = set(bindings.values())
    ready_models = {model["name"] for model in models if model["runtimeFilesPresent"]}
    return {
        "residentHotphrase": resident["hotphrase"],
        "wakeModelBindings": bindings,
        "bindingsAgree": len(bound_models) == 1,
        "boundModelFilesPresent": bound_models.issubset(ready_models),
        "phraseSpotters": models,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("services", type=Path, help="extracted services directory with etc/ and share/")
    args = parser.parse_args()
    try:
        report = inspect(args.services)
    except (KeyError, OSError, TypeError, ValueError):
        # Never print raw service configuration or unvalidated values on parse errors.
        parser.exit(2, "Could not read the stock wake detector configuration or model inventory.\n")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
