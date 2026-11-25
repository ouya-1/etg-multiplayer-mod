import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description="Read installed Cardboard Box 216 visual resources.")
    parser.add_argument("--game", required=True, type=Path)
    parser.add_argument("--unitypy-path", required=True, type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = args.game.resolve(strict=True) / "EtG_Data/StreamingAssets/Assets"
    environment = UnityPy.load(*(str(assets / name) for name in
                                 ("brave_resources_001", "shared_auto_001", "shared_auto_002")))
    items = []
    checks = {}
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour":
            continue
        component = reader.read()
        try:
            kind = component.m_Script.read().m_ClassName if component.m_Script.path_id else ""
        except FileNotFoundError:
            continue
        if kind != "CardboardBoxItem":
            continue
        item = reader.read_typetree()
        if item.get("PickupObjectId") != 216:
            continue
        prefab = PPtr(**item["prefabToAttachToPlayer"], assetsfile=reader.assets_file).deref()
        components = {}
        for entry in prefab.read().m_Component:
            target = entry.component.deref()
            name = target.type.name
            if name == "MonoBehaviour":
                name = target.read().m_Script.read().m_ClassName
            components[name] = target
        sprite = components["tk2dSprite"].read_typetree()
        animator = components["tk2dSpriteAnimator"].read_typetree()
        library = PPtr(**animator["library"], assetsfile=components["tk2dSpriteAnimator"].assets_file).deref()
        collection = PPtr(**sprite["collection"], assetsfile=components["tk2dSprite"].assets_file).deref()
        collection_data = collection.read_typetree()
        clips = library.read_typetree()["clips"]
        clip_rows = []
        definitions = []
        same_collection = True
        used = set()
        for index, clip in enumerate(clips):
            for frame in clip["frames"]:
                frame_collection = PPtr(**frame["spriteCollection"], assetsfile=library.assets_file).deref()
                same_collection = same_collection and frame_collection.path_id == collection.path_id and frame_collection.assets_file == collection.assets_file
                used.add(frame["spriteId"])
            clip_rows.append({"index": index, "name": clip["name"], "fps": clip["fps"],
                              "wrapMode": clip["wrapMode"], "sprites": [frame["spriteId"] for frame in clip["frames"]],
                              "audioEvents": [frame.get("eventAudio") for frame in clip["frames"] if frame.get("eventAudio")],
                              "materialEvents": any(frame.get("forceMaterialUpdate") or frame.get("eventLerpEmissive") for frame in clip["frames"])})
        for sprite_id in sorted(used):
            definition = collection_data["spriteDefinitions"][sprite_id]
            material = PPtr(**collection_data["materials"][definition["materialId"]], assetsfile=collection.assets_file).deref()
            direct = PPtr(**definition["material"], assetsfile=collection.assets_file).deref()
            shader = material.read().m_Shader.read_typetree()
            definitions.append({"sprite": sprite_id, "materialId": definition["materialId"],
                                "sameMaterial": material.path_id == direct.path_id and material.assets_file == direct.assets_file,
                                "shader": shader.get("m_ParsedForm", {}).get("m_Name", shader.get("m_Name")),
                                "colliderType": definition["colliderType"]})
        expected = {"idle": (5, [1, 25, 9, 15]), "idle_back": (5, [6, 19, 17, 22]),
                    "move_right_forward": (8, [8, 23, 5, 21]), "move_right_backwards": (8, [3, 7, 18, 4]),
                    "cardboard_on": (8, [13, 10, 24, 2, 1]), "cardboard_off": (14, [20, 12, 16, 0, 11, 0, 11])}
        checks = {
            "pureVisualPrefab": set(components) == {"Transform", "MeshFilter", "MeshRenderer", "tk2dSprite", "tk2dSpriteAnimator"},
            "noChildren": not components["Transform"].read().m_Children,
            "sixActualClips": len(clips) == 6 and all(row["name"] in expected and
                               (row["fps"], row["sprites"]) == expected[row["name"]] for row in clip_rows),
            "noAutomaticPlayback": animator["playAutomatically"] == 0,
            "sameCollection": same_collection,
            "materialArrayBinding": all(row["sameMaterial"] for row in definitions),
            "spriteColliderDefinitionsAreNone": all(row["colliderType"] == 1 for row in definitions),
            "noMaterialEvents": not any(row["materialEvents"] for row in clip_rows),
            "noOverride": sprite["OverrideMaterialMode"] == 0,
        }
        items.append({"itemId": 216, "name": item.get("itemName"), "timeCooldown": item.get("timeCooldown"),
                      "prefab": {"name": prefab.read().m_Name, "pathId": prefab.path_id, "components": list(components)},
                      "clips": clip_rows, "definitions": definitions})
    print(json.dumps({"readOnly": True, "nativeExecution": False, "unityPy": UnityPy.__version__,
                      "items": items, "checks": checks}, ensure_ascii=False, indent=2))
    if len(items) != 1 or not all(checks.values()):
        raise SystemExit("Cardboard Box resource binding failed.")


if __name__ == "__main__":
    main()
