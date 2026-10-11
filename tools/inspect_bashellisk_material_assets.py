"""Read the native Bashellisk collection materials and outline shader schemas."""

import argparse
import hashlib
import json
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr

from inspect_powderskull_visual_assets import script_name


def resource_catalog(environment):
    """Follow the same prefab/pool/animation admission as the runtime resolver."""
    def pointer(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref() if value["m_PathID"] else None

    def identity(reader):
        return {"asset": reader.assets_file.name, "pathId": reader.path_id}

    def components(root):
        return [entry.component.deref() for entry in root.read().m_Component]

    roots = []
    for reader in environment.objects:
        if reader.type.name != "GameObject" or "bashellisk" not in reader.read().m_Name.lower():
            continue
        if any(script_name(component) == "BashelliskHeadController"
               for component in components(reader)):
            roots.append(reader)
    if len(roots) != 1:
        raise ValueError("Expected one Bashellisk prefab, found %d" % len(roots))
    collections, visited_roots = {}, set()

    def add_collection(reader, value, via):
        collection = pointer(reader, value)
        if collection is None:
            return
        key = (collection.assets_file.name, collection.path_id)
        if key not in collections:
            collections[key] = (collection, set())
        collections[key][1].add(via)

    def add_root(root):
        key = (root.assets_file.name, root.path_id)
        if key in visited_roots:
            return
        visited_roots.add(key)
        root_components = [(component, script_name(component)) for component in components(root)]
        for component, name in root_components:
            if name == "Transform":
                for child in component.read().m_Children:
                    add_root(child.read().m_GameObject.deref())
            elif name in ("tk2dSprite", "tk2dClippedSprite"):
                add_collection(component, component.read_typetree()["collection"],
                               root.read().m_Name + "/" + name)
            elif name == "tk2dSpriteAnimator" and any(
                    kind in ("tk2dSprite", "tk2dClippedSprite") for _, kind in root_components):
                library = pointer(component, component.read_typetree()["library"])
                if library is not None:
                    for clip in library.read_typetree()["clips"]:
                        for frame in clip["frames"]:
                            add_collection(library, frame["spriteCollection"],
                                           root.read().m_Name + "/clip:" + clip["name"])

    def add_pool(reader, pool):
        for complex_effect in pool["effects"]:
            for effect in complex_effect["effects"]:
                root = pointer(reader, effect["effect"])
                if root is not None:
                    add_root(root)

    root = roots[0]
    add_root(root)
    for component in components(root):
        name = script_name(component)
        if name == "BashelliskDeathController":
            add_pool(component, component.read_typetree()["HeadVfx"])
        elif name == "BashelliskHeadController":
            for value in component.read_typetree()["segmentPrefabs"]:
                segment = pointer(component, value)
                if segment is None:
                    continue
                segment_root = segment.read().m_GameObject.deref()
                add_root(segment_root)
                for candidate in components(segment_root):
                    if script_name(candidate) == "MajorBreakable":
                        add_pool(candidate, candidate.read_typetree()["breakVfx"])
    output = []
    for collection, references in collections.values():
        tree = collection.read_typetree()
        slots = []
        for index, value in enumerate(tree["materials"]):
            material = pointer(collection, value)
            record = {"index": index, "pointer": value, "present": material is not None,
                      "definitions": [{"index": i, "name": definition["name"],
                                       "material": definition["material"]}
                                      for i, definition in enumerate(tree["spriteDefinitions"])
                                      if definition["materialId"] == index]}
            if material is not None:
                data = material.read_typetree()
                shader = pointer(material, data["m_Shader"])
                record.update(identity(material))
                record.update({"name": data["m_Name"], "shaderPointer": data["m_Shader"],
                               "shaderName": shader.read_typetree()["m_ParsedForm"]["m_Name"]
                               if shader is not None else None})
            slots.append(record)
        output.append(dict(identity(collection), name=tree["spriteCollectionName"],
                           needMaterialInstance=tree["needMaterialInstance"],
                           hasPlatformData=tree["hasPlatformData"],
                           references=sorted(references), slots=slots))
    return {"prefab": dict(identity(root), name=root.read().m_Name),
            "rootCount": len(visited_roots), "collections": output}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", nargs="+")
    parser.add_argument("--resource-catalog", action="store_true")
    args = parser.parse_args()
    environment = UnityPy.load(*args.assets)
    collections = []
    shader_names = {"Brave/Internal/SinglePassOutline", "tk2d/SpriteOutlineCutout"}
    for reader in environment.objects:
        if (reader.type.name != "MonoBehaviour"
                or reader.assets_file.name != "CAB-42ab63df5f6567654c12f066d52a9200"):
            continue
        tree = reader.read_typetree()
        if tree.get("spriteCollectionName") != "Boss_Bashellisk_Collection":
            continue
        if script_name(reader) != "tk2dSpriteCollectionData":
            raise ValueError("Unexpected collection script")
        materials = []
        for pointer in tree["materials"]:
            material = PPtr(**pointer, assetsfile=reader.assets_file).deref()
            data = material.read_typetree()
            shader = PPtr(**data["m_Shader"], assetsfile=material.assets_file).deref()
            parsed = shader.read_typetree()["m_ParsedForm"]
            shader_names.add(parsed["m_Name"])
            materials.append({"asset": material.assets_file.name, "pathId": material.path_id,
                              "material": data, "shaderName": parsed["m_Name"]})
        collections.append({"asset": reader.assets_file.name, "pathId": reader.path_id,
                            "materials": materials, "definitions": [
                                {"name": d["name"], "materialId": d["materialId"]}
                                for d in tree["spriteDefinitions"]]})
    if len(collections) != 1:
        raise ValueError("Expected exactly one Bashellisk sprite collection")
    shaders = []
    for reader in environment.objects:
        if reader.type.name == "Shader":
            parsed = reader.read_typetree()["m_ParsedForm"]
            if parsed["m_Name"] in shader_names:
                shaders.append({"asset": reader.assets_file.name, "pathId": reader.path_id,
                                "schema": parsed["m_PropInfo"], "name": parsed["m_Name"]})
    print(json.dumps({"readOnly": True, "unityPy": UnityPy.__version__,
                      "inputs": [{"path": str(Path(p).resolve()),
                                  "sha256": hashlib.sha256(Path(p).read_bytes()).hexdigest()}
                                 for p in args.assets],
                      "collections": collections, "shaders": shaders,
                      "resourceCatalog": resource_catalog(environment) if args.resource_catalog else None},
                     indent=2))


if __name__ == "__main__":
    main()
