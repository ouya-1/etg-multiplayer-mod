"""Resolve Wallmonger's authored death sprites and animation events, read-only."""

import argparse
import hashlib
import json
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr

from inspect_powderskull_visual_assets import script_name


def reference(reader):
    return {"asset": reader.assets_file.name, "pathId": reader.path_id}


def resolve(reader, value):
    return PPtr(**value, assetsfile=reader.assets_file).deref()


def sprite_node(reader):
    result = reference(reader)
    go = reader.read()
    result.update(name=go.m_Name, active=go.m_IsActive, layer=go.m_Layer,
                  components=[], children=[])
    for entry in go.m_Component:
        component = entry.component.deref()
        kind = script_name(component)
        record = dict(reference(component), type=kind)
        if kind in ("Transform", "tk2dSprite", "tk2dSpriteAnimator", "MeshRenderer",
                    "SpriteAnimatorKiller", "AIAnimator", "AIActor", "HealthHaver"):
            data = component.read_typetree()
            record["data"] = data
            if kind == "tk2dSprite":
                collection = resolve(component, data["collection"])
                collection_data = collection.read_typetree()
                definitions = collection_data["spriteDefinitions"]
                record["collection"] = dict(
                    reference(collection),
                    name=collection.read().m_GameObject.read().m_Name,
                    sprites=[definition["name"] for definition in definitions],
                    definitions=definitions,
                    materials=collection_data["materials"],
                    needMaterialInstance=collection_data["needMaterialInstance"])
            if kind == "tk2dSpriteAnimator":
                library = resolve(component, data["library"])
                record["library"] = dict(reference(library), data=library.read_typetree())
        result["components"].append(record)
        if kind == "Transform":
            result["children"] = [
                sprite_node(child.read().m_GameObject.deref())
                for child in component.read().m_Children
            ]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+")
    args = parser.parse_args()
    paths = [Path(value).resolve(strict=True) for value in args.assets]
    environment = UnityPy.load(*map(str, paths))
    roots = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        if "demonwall" not in go.m_Name.lower():
            continue
        components = [entry.component.deref() for entry in go.m_Component]
        controllers = [c for c in components if script_name(c) == "DemonWallDeathController"]
        if not controllers:
            continue
        if len(controllers) != 1:
            raise ValueError("Ambiguous Wallmonger death controller")
        controller = controllers[0]
        data = controller.read_typetree()
        actor = next(c for c in components if script_name(c) == "AIActor")
        root = dict(reference(reader), name=go.m_Name,
                    enemyGuid=actor.read_typetree()["EnemyGuid"],
                    controller=dict(reference(controller), data=data),
                    tree=sprite_node(reader))
        root["references"] = {
            key: dict(reference(resolve(controller, data[key])),
                      name=resolve(controller, data[key]).read().m_Name)
            for key in ("deathEyes", "deathOil")
        }
        actor_data = actor.read_typetree()
        if actor_data["ShadowPrefab"]["m_PathID"]:
            root["shadowPrefab"] = sprite_node(resolve(actor, actor_data["ShadowPrefab"]))
        roots.append(root)
    if len(roots) != 1:
        raise ValueError("Expected one Wallmonger root, found %d" % len(roots))
    print(json.dumps({
        "readOnly": True, "unityPy": UnityPy.__version__,
        "inputs": [{"path": str(path), "sha256": hashlib.file_digest(
            path.open("rb"), "sha256").hexdigest().upper()} for path in paths],
        "roots": roots,
    }, indent=2))


if __name__ == "__main__":
    main()
