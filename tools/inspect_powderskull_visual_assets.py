"""Read Cannonbalrog's exact authored visual tree without running Unity."""

import argparse
import json

import UnityPy
from UnityPy.classes.PPtr import PPtr


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def describe(reader, visited=None):
    visited = set() if visited is None else visited
    identity = (reader.assets_file.name, reader.path_id)
    if identity in visited:
        raise ValueError("Repeated visual hierarchy object: %r" % (identity,))
    visited.add(identity)
    go = reader.read()
    result = {"asset": identity[0], "pathId": identity[1], "name": go.m_Name,
              "layer": go.m_Layer, "components": [], "children": []}
    for entry in go.m_Component:
        component = entry.component.deref()
        name = script_name(component)
        record = {"type": name, "pathId": component.path_id}
        if name == "AIActor":
            record["enemyGuid"] = component.read_typetree()["EnemyGuid"]
        if name in (
            "Transform", "ParticleSystem", "ParticleSystemRenderer",
            "PowderSkullParticleController", "GiantPowderSkullIntroDoer",
            "tk2dSprite", "tk2dSpriteAnimator", "SpriteAnimatorKiller",
            "ParticleKiller", "MeshRenderer",
        ):
            record["data"] = component.read_typetree()
        if name == "tk2dSprite":
            value = record["data"]["collection"]
            pointer = PPtr(**value, assetsfile=component.assets_file)
            collection = pointer.deref()
            record["collection"] = {
                "asset": collection.assets_file.name, "pathId": collection.path_id,
                "name": collection.read().m_GameObject.read().m_Name,
                "spriteCount": len(collection.read_typetree()["spriteDefinitions"]),
            }
        if name == "AIAnimator":
            data = component.read_typetree()
            record["otherVfx"] = data.get("OtherVFX")
            record["resolvedOtherVfx"] = []

            def resolve(value):
                if isinstance(value, dict):
                    for key, child in value.items():
                        if key == "effect" and isinstance(child, dict) and child.get("m_PathID"):
                            pointer = PPtr(**child, assetsfile=component.assets_file)
                            record["resolvedOtherVfx"].append(describe(pointer.deref()))
                        else:
                            resolve(child)
                elif isinstance(value, list):
                    for child in value:
                        resolve(child)

            resolve(record["otherVfx"])
        result["components"].append(record)
        if name == "Transform":
            for child in component.read().m_Children:
                result["children"].append(
                    describe(child.read().m_GameObject.deref(), visited)
                )
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+")
    args = parser.parse_args()
    environment = UnityPy.load(*args.assets)
    roots = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        if "powder" not in go.m_Name.lower():
            continue
        if any(script_name(entry.component.deref()) == "GiantPowderSkullIntroDoer"
               for entry in go.m_Component):
            roots.append(describe(reader))
    if len(roots) != 1:
        raise ValueError("Expected one Cannonbalrog root, found %d" % len(roots))
    print(json.dumps({"readOnly": True, "unityPy": UnityPy.__version__,
                      "roots": roots}, indent=2))


if __name__ == "__main__":
    main()
