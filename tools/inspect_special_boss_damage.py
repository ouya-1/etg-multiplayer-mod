"""只读：找出哪些 projectile prefab 的 damageTypes 含 SpecialBossDamage(0x80)。

#622 的 w20 实测：BossFinalBullet_Agunim 的 prefab 是
`onlyAllowSpecialBossDamage=1, maximumHealth=3.0`（UnityPy 直读，见
`tools/inspect_agunim_health.py`），而玩家用普通枪 80 发命中 51 次、血量不动。

要过 `line4Kill`，必须先知道原版里什么东西能造成 0x80。
本脚本只读资源，不改任何文件。
"""

import argparse
import json
import os
import sys

import UnityPy

GAME = r"G:\SteamLibrary\steamapps\common\Enter the Gungeon"
ASSETS = os.path.join(GAME, "EtG_Data", "StreamingAssets", "Assets")
SPECIAL_BOSS_DAMAGE = 0x80


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", default=ASSETS)
    parser.add_argument("--out", default="")
    args = parser.parse_args()

    bundles = sorted(
        os.path.join(args.assets, name) for name in os.listdir(args.assets)
        if os.path.isfile(os.path.join(args.assets, name)))
    rows = []
    scanned = 0
    for bundle in bundles:
        try:
            environment = UnityPy.load(bundle)
        except Exception:
            continue
        scanned += 1
        for reader in environment.objects:
            if reader.type.name != "GameObject":
                continue
            try:
                game_object = reader.read()
            except Exception:
                continue
            name = game_object.m_Name or ""
            for entry in game_object.m_Component:
                component = entry.component.deref()
                if script_name(component) != "Projectile":
                    continue
                try:
                    tree = component.read_typetree()
                except Exception:
                    continue
                types = tree.get("damageTypes")
                if types is None:
                    continue
                if int(types) & SPECIAL_BOSS_DAMAGE:
                    rows.append({
                        "bundle": os.path.basename(bundle),
                        "projectile": name,
                        "damageTypes": types,
                    })
    rows.sort(key=lambda r: (r["bundle"], r["projectile"]))
    payload = {"readOnly": True, "unityPy": UnityPy.__version__,
               "bundlesScanned": scanned, "rows": rows, "found": len(rows)}
    text = json.dumps(payload, indent=1, ensure_ascii=False)
    if args.out:
        with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
        print("WROTE " + args.out + " bundles=" + str(scanned) + " found=" + str(len(rows)))
    else:
        print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
