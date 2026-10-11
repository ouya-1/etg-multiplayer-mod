"""Inspect Meduzi's authored bullet-bank muzzle resources without running Unity."""

import argparse
import json

import UnityPy
from UnityPy.classes.PPtr import PPtr


def describe(reader):
    go = reader.read()
    result = {"asset": reader.assets_file.name, "pathId": reader.path_id,
              "name": go.m_Name, "components": [], "children": []}
    for entry in go.m_Component:
        component = entry.component.deref()
        record = {"type": component.type.name}
        if component.type.name == "MonoBehaviour":
            record["script"] = component.read().m_Script.read().m_ClassName
            if record["script"] in ("tk2dSprite", "tk2dSpriteAnimator",
                                     "SpriteAnimatorKiller", "ParticleKiller"):
                record["data"] = component.read_typetree()
        result["components"].append(record)
        if component.type.name == "Transform":
            record["transform"] = component.read_typetree()
            result["children"] = [
                describe(child.read().m_GameObject.deref())
                for child in component.read().m_Children
            ]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+")
    args = parser.parse_args()
    environment = UnityPy.load(*args.assets)
    result = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        if "meduzi" not in go.m_Name.lower():
            continue
        for entry in go.m_Component:
            component = entry.component.deref()
            if component.type.name != "MonoBehaviour":
                continue
            if component.read().m_Script.read().m_ClassName != "AIBulletBank":
                continue
            data = component.read_typetree()
            bank = {"name": go.m_Name, "asset": reader.assets_file.name,
                    "pathId": reader.path_id, "data": data, "resources": []}

            def resolve(value):
                if isinstance(value, dict):
                    for key, child in value.items():
                        if key == "effect" and isinstance(child, dict) and child.get("m_PathID"):
                            pointer = PPtr(**child, assetsfile=component.assets_file)
                            bank["resources"].append(describe(pointer.deref()))
                        else:
                            resolve(child)
                elif isinstance(value, list):
                    for child in value:
                        resolve(child)

            resolve(data)
            result.append(bank)
    print(json.dumps({"readOnly": True, "unityPy": UnityPy.__version__,
                      "banks": result}, indent=2))


if __name__ == "__main__":
    main()
