import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--assets", required=True, type=Path)
    parser.add_argument("--unitypy-path", required=True, type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    bundles = sorted(path for path in args.assets.iterdir() if path.is_file())
    environment = UnityPy.load(*(str(path) for path in bundles))
    names = {"BulletMan", "GunNut", "Spectre", "Blizzbulon", "BulletShotgunMan", "BulletSkeleton"}
    actors, controllers, effects = [], [], []
    missing_scripts = []
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour":
            continue
        component = reader.read()
        if not component.m_Script.path_id:
            continue
        try:
            kind = component.m_Script.read().m_ClassName
        except FileNotFoundError as error:
            missing_scripts.append({"path": reader.path_id, "error": str(error)})
            continue
        if kind not in ("AIActor", "CorpseSpawnController", "FreezeOnDeath"):
            continue
        name = component.m_GameObject.read().m_Name
        if kind != "AIActor":
            controllers.append({"kind": kind, "name": name, "path": reader.path_id})
            continue
        if name not in names:
            continue
        tree = reader.read_typetree()
        corpse_pointer = tree["CorpseObject"]
        row = {"name": name, "guid": tree["EnemyGuid"], "corpseShadow": tree["CorpseShadow"],
               "palette": tree["optionalPalette"]["m_PathID"] != 0, "corpse": None}
        if corpse_pointer["m_PathID"]:
            corpse = PPtr(**corpse_pointer, assetsfile=reader.assets_file).deref().read()
            row["corpse"] = {"name": corpse.m_Name, "components": []}
            for entry in corpse.m_Component:
                corpse_component = entry.component.deref()
                if corpse_component.type.name == "MonoBehaviour":
                    row["corpse"]["components"].append(corpse_component.read().m_Script.read().m_ClassName)
        actors.append(row)
    for key, reader in environment.container.items():
        if "vfx_blackphantomdeath" not in key.lower():
            continue
        prefab = reader.deref().read()
        kinds = []
        for entry in prefab.m_Component:
            component = entry.component.deref()
            kinds.append(component.read().m_Script.read().m_ClassName
                         if component.type.name == "MonoBehaviour" else component.type.name)
        effects.append({"resource": key, "name": prefab.m_Name, "components": kinds})
    print(json.dumps({"issue": 1297, "nativeExecution": False, "unityPy": UnityPy.__version__,
                      "bundles": [path.name for path in bundles], "actors": sorted(actors, key=lambda row: row["name"]),
                      "controllers": controllers, "blackDeathEffects": effects,
                      "unresolvedScripts": missing_scripts}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
