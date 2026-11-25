import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description="Read the installed Cheese Wheel player VFX bindings.")
    parser.add_argument("--game", required=True, type=Path)
    parser.add_argument("--unitypy-path", required=True, type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = args.game.resolve(strict=True) / "EtG_Data" / "StreamingAssets" / "Assets"
    bundles = [assets / name for name in ("brave_resources_001", "shared_auto_001", "shared_auto_002")]
    environment = UnityPy.load(*(str(path.resolve(strict=True)) for path in bundles))

    unresolved_scripts = 0

    def script_name(reader):
        nonlocal unresolved_scripts
        if reader.type.name != "MonoBehaviour":
            return reader.type.name
        component = reader.read()
        if not component.m_Script.path_id:
            return "<missing>"
        try:
            return component.m_Script.read().m_ClassName
        except FileNotFoundError:
            unresolved_scripts += 1
            return "<unresolved>"

    items = []
    checks = {}
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour" or script_name(reader) != "CheeseWheelItem":
            continue
        tree = reader.read_typetree()
        item_id = tree.get("PickupObjectId")
        if item_id != 662:
            continue
        effect_pointer = tree["TransformationVFX"]
        effect = PPtr(**effect_pointer, assetsfile=reader.assets_file).deref()
        game_object = effect.read()
        components = []
        readers = {}
        for entry in game_object.m_Component:
            component = entry.component.deref()
            kind = script_name(component)
            readers[kind] = component
            details = {}
            if kind == "tk2dSprite":
                sprite = component.read_typetree()
                details = {"spriteId": sprite.get("spriteId", sprite.get("_spriteId")),
                           "collection": sprite.get("collection")}
            elif kind == "tk2dSpriteAnimator":
                animator = component.read_typetree()
                details = {"defaultClipId": animator.get("defaultClipId"),
                           "library": animator.get("library"), "playAutomatically": animator["playAutomatically"]}
            components.append({"type": component.type.name, "script": kind,
                               "pathId": component.path_id, "details": details})
        library = PPtr(**animator["library"], assetsfile=readers["tk2dSpriteAnimator"].assets_file).deref()
        collection = PPtr(**sprite["collection"], assetsfile=readers["tk2dSprite"].assets_file).deref()
        collection_data = collection.read_typetree()
        clips = library.read_typetree()["clips"]
        selected = []
        used_sprites = set()
        same_collection = True
        material_events = False
        material_update_events = False
        for index, clip in enumerate(clips):
            if clip["name"] not in ("Resourceful_Rat_pac_intro", "Resourceful_Rat_pac_player", "Resourceful_Rat_pac_outro"):
                continue
            for frame in clip["frames"]:
                frame_collection = PPtr(**frame["spriteCollection"], assetsfile=library.assets_file).deref()
                same_collection = same_collection and frame_collection.path_id == collection.path_id and frame_collection.assets_file == collection.assets_file
                material_events = material_events or bool(frame.get("eventLerpEmissive"))
                material_update_events = material_update_events or bool(frame.get("forceMaterialUpdate"))
                used_sprites.add(frame["spriteId"])
            selected.append({"index": index, "name": clip["name"], "fps": clip["fps"], "wrapMode": clip["wrapMode"],
                             "sprites": [frame["spriteId"] for frame in clip["frames"]],
                             "forceMaterialUpdateFrames": [index for index, frame in enumerate(clip["frames"]) if frame.get("forceMaterialUpdate")],
                             "emissiveEvents": any(frame.get("eventLerpEmissive") for frame in clip["frames"])})
        definitions = []
        material_membership = True
        for sprite_id in sorted(used_sprites):
            definition = collection_data["spriteDefinitions"][sprite_id]
            definition_material = PPtr(**definition["material"], assetsfile=collection.assets_file).deref()
            indexed_material = PPtr(**collection_data["materials"][definition["materialId"]], assetsfile=collection.assets_file).deref()
            same_material = definition_material.path_id == indexed_material.path_id and definition_material.assets_file == indexed_material.assets_file
            material_membership = material_membership and same_material
            shader = indexed_material.read().m_Shader.read_typetree()
            definitions.append({"sprite": sprite_id, "materialId": definition["materialId"],
                                "definitionMaterial": definition_material.path_id,
                                "indexedMaterial": indexed_material.path_id,
                                "sameResource": same_material,
                                "shader": shader.get("m_ParsedForm", {}).get("m_Name", shader.get("m_Name")),
                                "colliderType": definition["colliderType"]})
        checks = {
            "purePrefabComponents": set(readers) == {"Transform", "MeshFilter", "MeshRenderer", "tk2dSprite", "tk2dSpriteAnimator"},
            "noChildControllers": not readers["Transform"].read().m_Children,
            "defaultIntro": clips[animator["defaultClipId"]]["name"] == "Resourceful_Rat_pac_intro" and animator["playAutomatically"] == 1,
            "threeNativeClips": len(selected) == 3,
            "sameCollection": same_collection,
            "definitionMaterialInArray": material_membership,
            "noMaterialMutationEvents": not material_events and not material_update_events,
            "spriteColliderDefinitionsAreNone": all(row["colliderType"] == 1 for row in definitions),
            "noMaterialOverride": sprite["OverrideMaterialMode"] == 0,
        }
        items.append({"bundle": reader.assets_file.name, "pathId": reader.path_id,
                      "name": tree.get("itemName"), "pickupObjectId": item_id,
                      "durationSeconds": tree.get("duration"),
                      "transformationVfx": {"bundle": effect.assets_file.name, "pathId": effect.path_id,
                                             "name": game_object.m_Name, "components": components},
                      "collection": {"pathId": collection.path_id,
                                     "needMaterialInstance": collection_data["needMaterialInstance"],
                                     "hasPlatformData": collection_data["hasPlatformData"]},
                      "clips": selected, "definitions": definitions})
    result = {"readOnly": True, "nativeExecution": False, "unityPy": UnityPy.__version__,
              "bundles": [path.name for path in bundles], "unresolvedScriptReferences": unresolved_scripts,
              "item662": items, "checks": checks}
    print(json.dumps(result, ensure_ascii=False, indent=2))
    if len(items) != 1:
        raise SystemExit("Expected exactly one installed CheeseWheelItem id 662.")
    if not all(checks.values()):
        raise SystemExit("Cheese resource binding check failed.")


if __name__ == "__main__":
    main()
