"""只读：列出敌人 prefab 上 `AIActor.CorpseObject` 是否为空（不启动 Unity、不改资源）。

为什么需要它（#412）：产品的尸体位置通道 0x87 只在死亡描述符策略为 `CorpseAuthoritative`
时认领尸体，而 `CorpseExpectedNatively` 要求原生 `actor.CorpseObject != null`
（`AIActor.cs:3039` 的留尸分支同一条件）。所以「这具敌人原版到底留不留尸体」
决定了 0x87 有没有东西可同步——这是判断「残差是通道缺失还是原版本就无尸体」的唯一依据。

用法（Windows，UnityPy 1.25.4）：

    python -I tools/inspect_enemy_corpse_objects.py \
        --bundle "G:/SteamLibrary/steamapps/common/Enter the Gungeon/EtG_Data/StreamingAssets/Assets/enemies_base_001" \
        --name Spectre --name GunNut --name BulletKing

输出每个命中 prefab 的 `m_FileID` / `m_PathID`：`m_PathID == 0` 即 **null**（原版不留尸体）。
`m_FileID != 0` 表示引用在外部 CAB（本工具不 deref，避免额外加载）。
"""
import argparse
import json
import sys


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", required=True)
    parser.add_argument("--name", action="append", required=True)
    parser.add_argument("--out")
    options = parser.parse_args()

    import UnityPy
    environment = UnityPy.load(options.bundle)
    wanted = set(options.name)
    rows = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        game_object = reader.read()
        if game_object.m_Name not in wanted:
            continue
        for entry in game_object.m_Component:
            component = entry.component.deref()
            if script_name(component) != "AIActor":
                continue
            tree = component.read_typetree()
            corpse = tree.get("CorpseObject") or {}
            path_id = corpse.get("m_PathID") or 0
            file_id = corpse.get("m_FileID") or 0
            rows.append({
                "prefab": game_object.m_Name,
                "enemyGuid": tree.get("EnemyGuid"),
                "corpsePathId": path_id,
                "corpseFileId": file_id,
                # null 就是原版不留尸体；LOCAL/EXTERNAL 只说明引用位置，不 deref。
                "corpseObject": "null" if not path_id else ("local" if file_id == 0 else "external"),
                "stealthDeath": tree.get("StealthDeath"),
            })
    rows.sort(key=lambda r: r["prefab"])
    result = {"readOnly": True, "unityPy": UnityPy.__version__,
              "bundle": options.bundle, "rows": rows, "found": len(rows)}
    text = json.dumps(result, ensure_ascii=False, indent=1)
    if options.out:
        with open(options.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0 if rows else 1


if __name__ == "__main__":
    sys.exit(main())
