"""Read serialized entrance configuration without loading or modifying the game."""

import argparse
import hashlib
import json
from pathlib import Path

import UnityPy


def inspect(path):
    environment = UnityPy.load(str(path))
    matches = []
    failures = []
    scanned = 0
    for obj in environment.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        scanned += 1
        try:
            tree = obj.read_typetree()
            fields = ("targetLevelName", "WorldLocks", "LevelToLoadOnPitfall")
            if not any(key in tree for key in fields):
                continue
            component = obj.read()
            script = component.m_Script.read()
            game_object = component.m_GameObject.read()
            matches.append(
                {
                    "serializedFile": obj.assets_file.name,
                    "pathId": obj.path_id,
                    "class": script.m_ClassName,
                    "gameObject": game_object.m_Name,
                    "fields": tree,
                }
            )
        except Exception as exc:
            failures.append({"pathId": obj.path_id, "error": str(exc)})
    with path.open("rb") as source:
        digest = hashlib.file_digest(source, "sha256").hexdigest().upper()
    return {
        "path": str(path.resolve()),
        "sha256": digest,
        "unityPy": UnityPy.__version__,
        "scannedComponents": scanned,
        "matches": matches,
        "failures": failures,
        "readOnly": True,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+", type=Path)
    args = parser.parse_args()
    print(json.dumps([inspect(path) for path in args.assets], indent=2))


if __name__ == "__main__":
    main()
