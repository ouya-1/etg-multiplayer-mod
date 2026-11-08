"""只读：读 Bullet Past 的 Agunim prefab，回答 OnlyAllowSpecialBossDamage 的真实取值。

背景：#622 的 w20 窗口里 `specialOnly=1`、`hp=maxHp=3.0`，
80 发命中 51 次而血量一点不掉。原生 `HealthHaver.cs:629` 会把
不含 `SpecialBossDamage(0x80)` 的伤害置 0，于是需要确认这个标记到底来自哪里：
prefab 上的序列化值，还是某段运行时代码。

本脚本只读，不写任何游戏资源。
"""

import argparse
import json
import os
import sys

import UnityPy

GAME = r"G:\SteamLibrary\steamapps\common\Enter the Gungeon"
DEFAULT_BUNDLE = os.path.join(GAME, "EtG_Data", "StreamingAssets", "Assets", "enemies_base_001")


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", default=DEFAULT_BUNDLE)
    parser.add_argument("--out", default="")
    args = parser.parse_args()

    if not os.path.exists(args.bundle):
        print("BUNDLE_MISSING " + args.bundle)
        return 2

    environment = UnityPy.load(args.bundle)
    rows = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        game_object = reader.read()
        name = game_object.m_Name or ""
        if "Agunim" not in name:
            continue
        for entry in game_object.m_Component:
            component = entry.component.deref()
            if script_name(component) != "HealthHaver":
                continue
            tree = component.read_typetree()
            rows.append({
                "prefab": name,
                "onlyAllowSpecialBossDamage": tree.get("OnlyAllowSpecialBossDamage"),
                "hasHealthBar": tree.get("HasHealthBar"),
                "maximumHealth": tree.get("maximumHealth"),
                "isBoss": tree.get("IsBoss"),
            })
    rows.sort(key=lambda r: r["prefab"])
    payload = {"readOnly": True, "unityPy": UnityPy.__version__,
               "bundle": args.bundle, "rows": rows, "found": len(rows)}
    text = json.dumps(payload, indent=1, ensure_ascii=False)
    if args.out:
        with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
        print("WROTE " + args.out + " found=" + str(len(rows)))
    else:
        print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
