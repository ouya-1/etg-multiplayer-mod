"""Read authored statue eye resources without loading or changing the game."""

import argparse
import json

import UnityPy
from UnityPy.classes.PPtr import PPtr


def describe_game_object(reader, visited=None):
    visited = set() if visited is None else visited
    obj = reader.read()
    identity = (reader.assets_file.name, reader.path_id)
    if identity in visited:
        return {"reference": identity}
    visited.add(identity)
    result = {"identity": identity, "name": obj.m_Name, "components": [], "children": []}
    for entry in obj.m_Component:
        component = entry.component
        reader = component.deref()
        record = {"type": reader.type.name, "pathId": reader.path_id}
        if reader.type.name == "MonoBehaviour":
            data = component.read()
            record["script"] = data.m_Script.read().m_ClassName
        if reader.type.name in ("TrailRenderer", "ParticleSystem", "MonoBehaviour"):
            record["data"] = reader.read_typetree()
        result["components"].append(record)
        if reader.type.name == "Transform":
            for child in component.read().m_Children:
                result["children"].append(describe_game_object(child.read().m_GameObject.deref(), visited))
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+")
    args = parser.parse_args()
    environment = UnityPy.load(*args.assets)
    statue_scripts = {reader.path_id for reader in environment.objects
                      if reader.type.name == "MonoScript"
                      and reader.read().m_ClassName == "BossStatueController"}
    roots = []
    controllers = []
    for reader in environment.objects:
        if reader.type.name == "MonoBehaviour":
            obj = reader.read()
            if (obj.m_Script.path_id in statue_scripts
                    and obj.m_Script.read().m_ClassName == "BossStatueController"):
                data = reader.read_typetree()
                eyes = []
                for level, entry in enumerate(data["levelData"]):
                    pointer = PPtr(**entry["EyeTrailVFX"], assetsfile=reader.assets_file)
                    if pointer.path_id:
                        eyes.append({"level": level, "resource": describe_game_object(pointer.deref())})
                controllers.append({"asset": reader.assets_file.name,
                                    "pathId": reader.path_id,
                                    "data": data, "combatEyes": eyes})
        if reader.type.name != "GameObject":
            continue
        obj = reader.read()
        name = obj.m_Name.lower()
        if ("statue" in name and ("eye" in name or "trail" in name)) or name == "boss_statue":
            roots.append(describe_game_object(reader))
    print(json.dumps({"readOnly": True, "unityPy": UnityPy.__version__,
                      "roots": roots, "controllers": controllers}, indent=2))


if __name__ == "__main__":
    main()
