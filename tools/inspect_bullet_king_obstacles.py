"""Read exact Bullet King exit obstacle geometry without running Unity."""

import argparse
import hashlib
import json
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr

from inspect_powderskull_visual_assets import script_name


def describe(reader):
    go = reader.read()
    result = {"name": go.m_Name, "asset": reader.assets_file.name,
              "pathId": reader.path_id, "components": []}
    for entry in go.m_Component:
        component = entry.component.deref()
        kind = script_name(component)
        value = {"type": kind, "pathId": component.path_id}
        if kind in ("Transform", "SpeculativeRigidbody", "tk2dSprite",
                    "tk2dSpriteAnimator", "MajorBreakable", "BulletKingWallOpenDoer"):
            value["data"] = component.read_typetree()
        if kind == "tk2dSprite":
            collection = PPtr(**value["data"]["collection"],
                              assetsfile=component.assets_file).deref()
            definitions = collection.read_typetree()["spriteDefinitions"]
            value["collisionDefinitions"] = [
                {"id": index, "definition": definition}
                for index, definition in enumerate(definitions)
                if index == value["data"]["_spriteId"]
                or definition["name"] == "throne_landed_001"
            ]
            value["collectionIdentity"] = {
                "asset": collection.assets_file.name, "pathId": collection.path_id}
        result["components"].append(value)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+")
    args = parser.parse_args()
    inputs = []
    for name in args.assets:
        path = Path(name).resolve(strict=True)
        with path.open("rb") as source:
            digest = hashlib.file_digest(source, "sha256").hexdigest()
        inputs.append({"path": str(path), "bytes": path.stat().st_size,
                       "sha256": digest})
    environment = UnityPy.load(*args.assets)
    roots = [describe(reader) for reader in environment.objects
             if reader.type.name == "GameObject"
             and reader.read().m_Name in ("BulletKingThrone", "BulletKingWall_layer_003")]
    names = {root["name"] for root in roots}
    if names != {"BulletKingThrone", "BulletKingWall_layer_003"}:
        raise ValueError("Missing exact Bullet King obstacle: %r" % names)
    print(json.dumps({"readOnly": True, "unityPy": UnityPy.__version__,
                      "inputs": inputs, "roots": roots}, indent=2))


if __name__ == "__main__":
    main()
