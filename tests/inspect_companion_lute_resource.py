import argparse
import json
import os
from pathlib import Path

import UnityPy


def main():
    parser = argparse.ArgumentParser(description="只读鲁特琴与同伴增益标资源，不执行Unity/游戏方法体。")
    parser.add_argument("--bundle", type=Path, default=Path(__file__).resolve().parents[2]
                        / "EtG_Data/StreamingAssets/Assets/brave_resources_001")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if not output.is_relative_to(Path(os.environ["TEMP"]).resolve()):
        raise ValueError("Output must be under TEMP")
    if output.parent.exists():
        raise FileExistsError("Fresh output directory required")
    env = UnityPy.load(str(args.bundle))
    lute = [reader for reader in env.objects
            if reader.type.name == "GameObject" and reader.read().m_Name == "Lute_Gun"]
    if len(lute) != 1:
        raise ValueError(f"Expected one Lute_Gun root, got {len(lute)}")
    gun = None
    for entry in lute[0].read().m_Component:
        part = entry.component.deref()
        if part.type.name == "MonoBehaviour" and part.read().m_Script.deref().read_typetree()["m_ClassName"] == "Gun":
            gun = part.read_typetree()
    if gun is None:
        raise ValueError("Lute root Gun missing")
    key = "assets/resourcesbundle/global vfx/vfx_buff_status.prefab"
    effect = env.container[key].deref()
    components = []
    sprite = None
    child_count = None
    for entry in effect.read().m_Component:
        part = entry.component.deref()
        if part.type.name == "MonoBehaviour":
            name = part.read().m_Script.deref().read_typetree()["m_ClassName"]
            components.append(name)
            if name == "tk2dSprite":
                sprite = part.read_typetree()
        else:
            components.append(part.type.name)
        if part.type.name == "Transform":
            child_count = len(part.read_typetree()["m_Children"])
    if sprite is None:
        raise ValueError("Buff sprite missing")
    checks = [
        ("named Lute gun506", gun["PickupObjectId"] == 506),
        ("gun enables native companion buff", gun["IsLuteCompanionBuff"] == 1),
        ("exact buff prefab", effect.read().m_Name == "VFX_Buff_Status"),
        ("static sprite leaf", child_count == 0),
        ("no gameplay or animator components", sorted(components) == ["MeshFilter", "MeshRenderer", "Transform", "tk2dSprite"]),
        ("white buff sprite", all(sprite["_color"][axis] == 1 for axis in ("r", "g", "b", "a"))),
        ("unit buff sprite scale", all(sprite["_scale"][axis] == 1 for axis in ("x", "y", "z"))),
    ]
    report = {
        "issue": 448,
        "scope": "READONLY_LUTE_AND_BUFF_PREFAB_NOT_PIXEL_OR_RUNTIME_ACCEPTANCE",
        "bundle": str(args.bundle.resolve()),
        "gunRootPathId": lute[0].path_id,
        "gunId": gun["PickupObjectId"],
        "isLuteCompanionBuff": gun["IsLuteCompanionBuff"],
        "effectContainer": key,
        "effectRootPathId": effect.path_id,
        "components": components,
        "children": child_count,
        "spriteId": sprite["_spriteId"],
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
    print(f"COMPANION_LUTE_RESOURCE checks={report['checks']} failures={report['failures']} native=false result={output}")
    return 0 if report["failures"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
