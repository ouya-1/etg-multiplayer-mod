import argparse
import json
import sys
from pathlib import Path


def extract(game, unitypy_path):
    sys.path.insert(0, str(unitypy_path.resolve(strict=True)))
    import UnityPy

    assets = game.resolve(strict=True) / "EtG_Data/StreamingAssets/Assets"
    bundles = ("brave_resources_001", "shared_auto_001", "shared_auto_002")
    environment = UnityPy.load(*(str(assets / name) for name in bundles))

    def script_target(asset, file_id):
        if file_id == 0:
            return asset.name.lower()
        return asset.externals[file_id - 1].path.rsplit("/", 1)[-1].lower()

    scripts = {}
    for asset in environment.assets:
        for reader in asset.objects.values():
            if reader.type.name == "MonoScript":
                script = reader.read_typetree()
                scripts[(asset.name.lower(), reader.path_id)] = script["m_ClassName"]

    definitions = []
    unresolved = []
    fields = (
        "CanBeIgnited", "CanBeFrozen", "igniteSpreadTime", "freezeSpreadTime", "freezeLifespan",
        "fadePeriod", "usesLifespan", "lifespan", "SelfIgnites", "selfIgniteDelay",
        "ignitionChangesLifetime", "ignitedLifetime", "isOily", "usesWaterVfx",
        "goopDamageTypeInteractions",
    )
    for asset in environment.assets:
        for reader in asset.objects.values():
            if reader.type.name != "MonoBehaviour":
                continue
            head = reader.parse_monobehaviour_head()
            pointer = head.m_Script
            target = script_target(asset, pointer.m_FileID)
            class_name = scripts.get((target, pointer.m_PathID))
            if class_name is None:
                unresolved.append({
                    "asset": asset.name,
                    "pathId": reader.path_id,
                    "name": head.m_Name,
                    "scriptFileId": pointer.m_FileID,
                    "scriptPathId": pointer.m_PathID,
                    "target": target,
                })
                continue
            if class_name != "GoopDefinition":
                continue
            definition = reader.read_typetree()
            definitions.append({
                "name": definition["m_Name"],
                "asset": asset.name,
                "pathId": reader.path_id,
                "fields": {name: definition[name] for name in fields if name in definition},
            })

    return {
        "schema": 1,
        "unityPy": UnityPy.__version__,
        "assetRoot": str(assets),
        "bundles": list(bundles),
        "definitionCount": len(definitions),
        "definitions": definitions,
        "unresolvedScriptBindings": {"count": len(unresolved), "objects": unresolved},
        "scope": "Read-only GoopDefinition resource scan of the three named bundles; no Unity/game execution or full typetree output.",
    }


def main():
    parser = argparse.ArgumentParser(description="只读提取 GoopDefinition 资源字段供离线夹具使用。")
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--unitypy-path", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    arguments = parser.parse_args()
    resources = extract(arguments.game, arguments.unitypy_path)
    with arguments.output.open("x", encoding="utf-8") as destination:
        destination.write(json.dumps(resources, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps({
        "status": "written",
        "definitionCount": resources["definitionCount"],
        "unresolvedScriptBindingCount": resources["unresolvedScriptBindings"]["count"],
        "output": str(arguments.output.resolve()),
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
