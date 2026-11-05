import argparse
import json
import os
import stat
from pathlib import Path

import UnityPy


def main():
    parser = argparse.ArgumentParser(description="Read-only curse pot prefab and animation bindings; no Unity execution.")
    parser.add_argument("--asset-root", type=Path, required=True)
    parser.add_argument("--output-dir", type=Path, required=True)
    arguments = parser.parse_args()
    output = arguments.output_dir.absolute()
    temporary = Path(os.environ["TEMP"]).absolute()
    if temporary not in output.parents or output.exists():
        raise ValueError("Output must be a fresh directory under TEMP")
    for ancestor in [output, *output.parents]:
        if ancestor.exists() and ancestor.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError("Reparse ancestor: " + str(ancestor))
    output.mkdir()
    environment = UnityPy.load(
        str(arguments.asset_root / "shared_auto_001"),
        str(arguments.asset_root / "brave_resources_001"),
    )
    prefab_path = "assets/data/prefabs/stamp objects/catacombs set dressing/curse pot.prefab"
    placeable_path = "assets/data/dungeonplaceables/traps/curse pot.asset"
    prefab = environment.container[prefab_path].deref()
    prefab_data = prefab.read_typetree()
    components = {}
    for entry in prefab_data["m_Component"]:
        reader = prefab.assets_file.objects[entry["component"]["m_PathID"]]
        name = reader.type.name
        if name == "MonoBehaviour":
            name = reader.read().m_Script.deref().read().m_ClassName
        components[name] = reader
    controller = components["CursePotController"].read_typetree()
    animator = components["tk2dSpriteAnimator"].read_typetree()
    library = components["tk2dSpriteAnimator"].assets_file.objects[animator["library"]["m_PathID"]]
    clips = {clip["name"]: clip for clip in library.read_typetree()["clips"]}
    body = components["SpeculativeRigidbody"].read_typetree()
    trigger = next(collider for collider in body["PixelColliders"] if collider["IsTrigger"])
    placeable = environment.container[placeable_path].deref()
    variant = placeable.read_typetree()["variantTiers"][0]
    checks = [
        ("idle-name", controller["IdleAnim"] == "curse_pot_idle"),
        ("excited-name", controller["AnimToPlayWhenExcited"] == "curse_pot_curse"),
        ("configured-curse-time", controller["TimeToCursePoint"] == 1.5),
        ("circle-binding", controller["CircleSprite"]["m_PathID"] != 0),
        ("shadow-binding", controller["ShadowSprite"]["m_PathID"] != 0),
        ("idle-clip", len(clips[controller["IdleAnim"]]["frames"]) == 4 and clips[controller["IdleAnim"]]["fps"] == 6.0),
        ("excited-clip", len(clips[controller["AnimToPlayWhenExcited"]]["frames"]) == 6 and clips[controller["AnimToPlayWhenExcited"]]["fps"] == 8.0),
        ("excited-loop", clips[controller["AnimToPlayWhenExcited"]]["wrapMode"] == 0),
        ("native-circular-trigger", trigger["ColliderGenerationMode"] == 3 and trigger["ManualDiameter"] == 160),
        ("placeable-prefab-binding", variant["nonDatabasePlaceable"]["m_FileID"] == 0 and variant["nonDatabasePlaceable"]["m_PathID"] == prefab.path_id),
    ]
    result = {
        "issue": 465,
        "scope": "PASSIVE_RESOURCE_BINDINGS_ONLY_NOT_UNITY_OR_PIXELS",
        "native": False,
        "window": "NOT_USED",
        "checks": len(checks),
        "failures": sum(not passed for _, passed in checks),
        "failedCases": [name for name, passed in checks if not passed],
        "prefab": {"path": prefab_path, "pathID": prefab.path_id, "file": prefab.assets_file.name},
        "controllerPathID": components["CursePotController"].path_id,
        "libraryPathID": library.path_id,
        "idle": {"name": controller["IdleAnim"], "fps": clips[controller["IdleAnim"]]["fps"], "frames": len(clips[controller["IdleAnim"]]["frames"])},
        "excited": {"name": controller["AnimToPlayWhenExcited"], "fps": clips[controller["AnimToPlayWhenExcited"]]["fps"], "frames": len(clips[controller["AnimToPlayWhenExcited"]]["frames"])},
        "timeToCursePoint": controller["TimeToCursePoint"],
        "placeable": {"path": placeable_path, "pathID": placeable.path_id},
    }
    (output / "result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("CURSE_POT_RESOURCE_STATIC checks=" + str(result["checks"]) + " failures=" + str(result["failures"]) + " native=false")
    print("RESULT " + str(output / "result.json"))
    return 0 if result["failures"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
