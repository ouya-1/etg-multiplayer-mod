import argparse
import json
import os
from pathlib import Path

import UnityPy


def main():
    parser = argparse.ArgumentParser(description="只读君坎根组件与左右动画配置，不执行Unity或游戏方法体。")
    parser.add_argument("--bundle", type=Path, default=Path(__file__).resolve().parents[2]
                        / "EtG_Data/StreamingAssets/Assets/enemies_base_001")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if not output.is_relative_to(Path(os.environ["TEMP"]).resolve()):
        raise ValueError("Output must be under TEMP")
    if output.parent.exists():
        raise FileExistsError("Fresh output directory required")
    env = UnityPy.load(str(args.bundle))
    roots = [reader for reader in env.objects
             if reader.type.name == "GameObject" and reader.read().m_Name == "SackKnight"]
    if len(roots) != 1:
        raise ValueError(f"Expected one SackKnight root, got {len(roots)}")
    root = roots[0]
    components = {}
    for component in root.read().m_Component:
        part = component.component.deref()
        if part.type.name != "MonoBehaviour":
            continue
        name = part.read().m_Script.deref().read_typetree()["m_ClassName"]
        if name in ("AIActor", "tk2dSprite", "AIAnimator"):
            components[name] = part.read_typetree()
    actor = components["AIActor"]
    sprite = components["tk2dSprite"]
    animator = components["AIAnimator"]
    attack = next(entry["anim"] for entry in animator["OtherAnimations"] if entry["name"] == "attack")
    checks = [
        ("SackKnight GUID", actor["EnemyGuid"] == "c6c8e59d0f5d41969c74e802c9d67d07"),
        ("sprite not horizontally flipped", sprite["_scale"]["x"] == 1),
        ("native movement facing", animator["facingType"] == 2),
    ]
    for label, animation in (("idle", animator["IdleAnimation"]), ("move", animator["MoveAnimation"]),
                             ("attack", attack)):
        checks.extend(((f"{label} TwoWayHorizontal", animation["Type"] == 2),
                       (f"{label} both directions unmirrored", animation["Flipped"] == [0, 0])))
    report = {
        "issue": 446,
        "scope": "READONLY_NATIVE_PREFAB_CONFIGURATION_NOT_PIXEL_OR_RUNTIME_ACCEPTANCE",
        "bundle": str(args.bundle.resolve()),
        "root": "SackKnight",
        "rootPathId": root.path_id,
        "enemyGuid": actor["EnemyGuid"],
        "spriteScale": sprite["_scale"],
        "facingType": animator["facingType"],
        "animations": {"idle": animator["IdleAnimation"], "move": animator["MoveAnimation"], "attack": attack},
        "native": False,
        "window": "NOT_USED",
        "checks": len(checks),
        "failures": sum(not passed for _, passed in checks),
        "cases": [{"name": name, "passed": passed} for name, passed in checks],
    }
    output.parent.mkdir()
    with output.open("x", encoding="utf-8", newline="\n") as handle:
        json.dump(report, handle, ensure_ascii=False, indent=2)
        handle.write("\n")
    print(f"COMPANION_FLIP_RESOURCE checks={report['checks']} failures={report['failures']} native=false result={output}")
    return 0 if report["failures"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
