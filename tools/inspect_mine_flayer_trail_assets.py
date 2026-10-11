"""Read Mine Flayer bullet-bank and trail resources without running Unity."""

import argparse
import json

import UnityPy
from UnityPy.classes.PPtr import PPtr

from inspect_powderskull_visual_assets import script_name


def describe(reader, visited=None):
    visited = set() if visited is None else visited
    identity = (reader.assets_file.name, reader.path_id)
    if identity in visited:
        raise ValueError("Repeated hierarchy object: %r" % (identity,))
    visited.add(identity)
    go = reader.read()
    result = {"asset": identity[0], "pathId": identity[1], "name": go.m_Name,
              "layer": go.m_Layer, "components": [], "children": []}
    for entry in go.m_Component:
        component = entry.component.deref()
        name = script_name(component)
        record = {"type": name, "pathId": component.path_id}
        if name in ("Transform", "CustomTrailRenderer", "TrailRenderer",
                    "TrailController", "ProjectileTrailRendererController",
                    "ProjectileSpawnedTrailModifier", "MeshRenderer",
                    "tk2dSprite", "Projectile"):
            record["data"] = component.read_typetree()
        if name == "CustomTrailRenderer":
            material = PPtr(**record["data"]["material"],
                            assetsfile=component.assets_file).deref()
            record["material"] = {
                "asset": material.assets_file.name, "pathId": material.path_id,
                "data": material.read_typetree(),
            }
            shader = PPtr(**record["material"]["data"]["m_Shader"],
                          assetsfile=material.assets_file).deref()
            shader_data = shader.read_typetree()
            record["material"]["shader"] = {
                "asset": shader.assets_file.name, "pathId": shader.path_id,
                "name": shader_data.get("m_Name") or shader_data.get(
                    "m_ParsedForm", {}).get("m_Name"),
            }
        if name == "ProjectileSpawnedTrailModifier":
            record["trailPrefab"] = describe(PPtr(
                **record["data"]["TrailPrefab"],
                assetsfile=component.assets_file).deref())
        result["components"].append(record)
        if name == "Transform":
            result["children"] = [
                describe(child.read().m_GameObject.deref(), visited)
                for child in component.read().m_Children
            ]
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
        if go.m_Name != "MineFlayer":
            continue
        root = {"asset": reader.assets_file.name, "pathId": reader.path_id,
                "name": go.m_Name, "bullets": []}
        for entry in go.m_Component:
            component = entry.component.deref()
            name = script_name(component)
            if name == "AIActor":
                root["enemyGuid"] = component.read_typetree()["EnemyGuid"]
            if name == "AIBulletBank":
                for bullet in component.read_typetree()["Bullets"]:
                    root["bullets"].append({
                        "name": bullet["Name"],
                        "prefab": describe(PPtr(
                            **bullet["BulletObject"],
                            assetsfile=component.assets_file).deref()),
                    })
        roots.append(root)
    if len(roots) != 1 or not roots[0]["bullets"]:
        raise ValueError("Expected exactly one MineFlayer bullet bank")
    print(json.dumps({"readOnly": True, "unityPy": UnityPy.__version__,
                      "roots": roots}, indent=2))


if __name__ == "__main__":
    main()
