import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description="Read the installed Rat maze prefab bindings.")
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--python-site", type=Path)
    args = parser.parse_args()
    if args.python_site:
        sys.path.insert(0, str(args.python_site))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = args.game / "EtG_Data" / "StreamingAssets" / "Assets"
    environment = UnityPy.load(str(assets / "dungeons" / "base_resourcefulrat"),
                               str(assets / "shared_auto_002"), str(assets / "flows_base_001"))
    matches = []
    for obj in environment.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        tree = obj.read_typetree()
        name = tree.get("m_Name", "")
        component = obj.read()
        script = component.m_Script.read()
        class_name = script.m_ClassName
        if class_name in ("ResourcefulRatMazeSystemController", "ResourcefulRatMazeRoomController",
                          "WarpWingPortalController", "Dungeon") or name in ("RAT_BASE", "ResourcefulRatLair_flow"):
            selected = {}
            if name == "ResourcefulRatLair_flow":
                selected["nodeCount"] = len(tree["m_nodes"])
                selected["ratBaseNodes"] = []
                for node in tree["m_nodes"]:
                    pointer = node["overrideExactRoom"]
                    if pointer["m_PathID"]:
                        room = PPtr(**pointer, assetsfile=obj.assets_file).deref()
                        if room.read_typetree().get("m_Name") == "RAT_BASE":
                            selected["ratBaseNodes"].append({"roomPathId": room.path_id,
                                "node": node["guidAsString"], "chance": node["percentChance"]})
            elif name == "RAT_BASE":
                selected["behaviours"] = []
                for placed in tree["placedObjects"]:
                    pointer = placed["nonenemyBehaviour"]
                    if pointer["m_PathID"]:
                        behaviour = PPtr(**pointer, assetsfile=obj.assets_file).deref()
                        data = behaviour.read()
                        selected["behaviours"].append({"file": behaviour.assets_file.name,
                            "pathId": behaviour.path_id, "class": data.m_Script.read().m_ClassName,
                            "gameObject": data.m_GameObject.read().m_Name,
                            "position": placed["contentsBasePosition"]})
            elif class_name == "Dungeon":
                selected = {"override": tree.get("LevelOverrideType"),
                            "warpWingDoors": tree.get("UsesWallWarpWingDoors"),
                            "flows": tree.get("PatternSettings", {}).get("flows")}
            else:
                selected["gameObject"] = component.m_GameObject.read().m_Name
            matches.append({"file": obj.assets_file.name, "pathId": obj.path_id,
                            "name": name, "class": class_name, "fields": selected})
    print(json.dumps({"unityPy": UnityPy.__version__, "readOnly": True,
                      "matches": matches}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
