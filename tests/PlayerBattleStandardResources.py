import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--unitypy-path", type=Path, required=True)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = args.game.resolve(strict=True) / "EtG_Data/StreamingAssets/Assets"
    environment = UnityPy.load(*(str(assets / name) for name in
                                 ("brave_resources_001", "shared_auto_001", "shared_auto_002")))
    database = next(reader for reader in environment.objects if reader.path_id == 6081573529375381590)

    def reference(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref()

    def components(reader):
        result = {}
        for entry in reader.read().m_Component:
            target = entry.component.deref()
            kind = target.type.name
            if kind == "MonoBehaviour":
                kind = target.read().m_Script.read().m_ClassName
            result[kind] = target
        return result

    item_reader = reference(database, database.read_typetree()["Objects"][529])
    item = item_reader.read_typetree()
    root = reference(item_reader, item["OverheadVFXSprite"])
    root_components = components(root)
    transform = root_components["Transform"]
    children = transform.read().m_Children
    child_transform = children[0].deref()
    child = child_transform.read().m_GameObject.deref()
    child_components = components(child)
    sprite_reader = child_components["tk2dSprite"]
    sprite = sprite_reader.read_typetree()
    collection_reader = reference(sprite_reader, sprite["collection"])
    collection = collection_reader.read_typetree()
    front = collection["spriteDefinitions"][34]
    back = collection["spriteDefinitions"][60]
    position = child_transform.read_typetree()["m_LocalPosition"]
    checks = {
        "actual529": item["PickupObjectId"] == 529,
        "actualAttachment": root.read().m_Name == "BattleStandardAttachment",
        "pureRoot": set(root_components) == {"Transform"},
        "oneSpriteChild": len(children) == 1 and "tk2dSprite" in child_components,
        "noAnimationOrGameplay": set(child_components) <= {"Transform", "MeshFilter", "MeshRenderer", "tk2dSprite"},
        "defaultFront": sprite["_spriteId"] == 34 and front["name"] == "battle_standard_001",
        "actualBack": back["name"] == "battle_standard_back_001",
        "actualLocalOffset": position == {"x": -0.375, "y": -0.25, "z": -0.25},
        "noMaterialOverride": sprite["OverrideMaterialMode"] == 0,
        "originalBuffValues": abs(item["CharmDurationMultiplier"] - 1.5) < 0.00001
                              and abs(item["CompanionDamageMultiplier"] - 1.8) < 0.00001,
    }
    print(json.dumps({"readOnly": True, "nativeExecution": False, "unityPy": UnityPy.__version__,
                      "rootComponents": list(root_components), "childComponents": list(child_components),
                      "itemPathId": item_reader.path_id, "rootPathId": root.path_id,
                      "spritePathId": sprite_reader.path_id, "collectionPathId": collection_reader.path_id,
                      "front": front["name"], "back": back["name"], "localPosition": position,
                      "checks": checks}, ensure_ascii=False, indent=2))
    if not all(checks.values()):
        raise SystemExit("BattleStandard resource binding failed.")


if __name__ == "__main__":
    main()
