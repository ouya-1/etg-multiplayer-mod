import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--unitypy-path", type=Path, required=True)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    names = ("enemies_base_001", "shared_auto_001", "shared_auto_002", "shared_base_001")
    environment = UnityPy.load(*(str(args.assets / name) for name in names))
    rows = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        actor = reader.read()
        components = {}
        for entry in actor.m_Component:
            component = entry.component.deref()
            if component.type.name != "MonoBehaviour":
                continue
            parsed = component.read()
            if not parsed.m_Script.path_id:
                continue
            kind = parsed.m_Script.read().m_ClassName
            if kind in ("AIActor", "HealthHaver", "AIAnimator", "tk2dSpriteAnimator"):
                components[kind] = component
        if "HealthHaver" not in components:
            continue
        health = components["HealthHaver"].read_typetree()
        if not health["spawnBulletScript"] or not health["overrideDeathAnimBulletScript"]:
            continue
        override = health["overrideDeathAnimBulletScript"]
        animator = components["tk2dSpriteAnimator"]
        animation = animator.read_typetree()
        library = PPtr(**animation["library"], assetsfile=animator.assets_file).deref().read_typetree()
        clips = [clip for clip in library["clips"] if clip["name"] == override]
        ai = components["AIAnimator"].read_typetree() if "AIAnimator" in components else {}
        bindings = [binding for binding in ai.get("OtherAnimations", []) if binding["name"] == override]
        rows.append({"name": actor.m_Name, "chance": health["chanceToSpawnBulletScript"],
                     "noCorpseWhenSelected": health["noCorpseWhenBulletScriptDeath"],
                     "override": override, "bindings": bindings,
                     "clips": [{"name": clip["name"], "fps": clip["fps"], "frames": len(clip["frames"]),
                                "wrapMode": clip["wrapMode"],
                                "fireFrames": [index for index, frame in enumerate(clip["frames"])
                                               if frame["triggerEvent"] and frame["eventInfo"] == "fire"]}
                               for clip in clips]})
    print(json.dumps({"nativeExecution": False, "unityPy": UnityPy.__version__,
                      "bundles": names, "actors": sorted(rows, key=lambda row: row["name"])},
                     ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
