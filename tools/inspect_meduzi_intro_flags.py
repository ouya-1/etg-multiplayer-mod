"""Read Meduzi's authored prefab flags without loading the game or changing assets.

只读 UnityPy，回答 #84 两个资源事实：

 1. `GenericIntroDoer.InvisibleBeforeIntroAnim` —— 原生在 PreIntroAnim 阶段
    `ToggleRenderers(false)`（`decompiled/GenericIntroDoer.cs:618-621`），
    播完再 `ToggleRenderers(true)`（`:246-249`）。判「入场显隐」先得知道
    这具 prefab 有没有打开这个开关。
 2. 三个 `MeduziUnderwaterBehavior` 变体的 `requiresTransparency` —— 水下覆盖
    材质分支的门（`decompiled/MeduziUnderwaterBehavior.cs:201/:321/:410`）。

注意第 2 项**不在** `m_Component` 里：AttackBehaviors 是 `BehaviorSpeculator` 的
`_serializedStateValues` 里一段内联 JSON 字符串。所以必须解析那串 JSON，
按组件名找是找不到的。

`--scan-all` 另外给出「同 bundle 里有多少 GenericIntroDoer 开了这个标志」，
用作对照，证明读到 0 不是检索失灵。

不作为产品验收：只读 prefab 序列化值，不证明运行时行为。
"""
import argparse
import json
import sys


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def underwater_variants(reader):
    """从 BehaviorSpeculator 的内联 AttackBehaviors JSON 里取水下变体。"""
    tree = reader.read_typetree()
    keys = tree.get("_serializedStateKeys") or []
    values = tree.get("_serializedStateValues") or []
    state = dict(zip(keys, values))
    raw = state.get("AttackBehaviors")
    if not raw:
        return []
    # 这串是 FullSerializer 的 JSON；$type 在这里承载真实行为类型。
    def walk(node, out):
        if isinstance(node, dict):
            if str(node.get("$type", "")).endswith("MeduziUnderwaterBehavior"):
                out.append({
                    "requiresTransparency": node.get("requiresTransparency"),
                    "GoneTime": node.get("GoneTime"),
                    "crawlSpeed": node.get("crawlSpeed"),
                    "disappearAnim": node.get("disappearAnim"),
                    "reappearAnim": node.get("reappearAnim"),
                })
            for value in node.values():
                walk(value, out)
        elif isinstance(node, list):
            for value in node:
                walk(value, out)
    found = []
    try:
        walk(json.loads(raw), found)
    except ValueError:
        return []
    return found


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", required=True)
    parser.add_argument("--guid")
    parser.add_argument("--scan-all", action="store_true",
                        help="count GenericIntroDoer across the whole bundle (positive control)")
    parser.add_argument("--out")
    options = parser.parse_args()
    if not options.guid and not options.scan_all:
        parser.error("need --guid or --scan-all")

    import UnityPy
    environment = UnityPy.load(options.bundle)
    rows = []
    control = {"genericIntroDoerSeen": 0, "invisibleBeforeIntroAnimTrue": 0, "truePrefabs": []}
    wanted = (options.guid or "").lower()

    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        game_object = reader.read()
        actor = None
        intro = None
        underwater = []
        for entry in game_object.m_Component:
            component = entry.component.deref()
            name = script_name(component)
            if name == "AIActor":
                actor = component.read_typetree()
            elif name == "GenericIntroDoer":
                data = component.read_typetree()
                intro = {
                    "InvisibleBeforeIntroAnim": data.get("InvisibleBeforeIntroAnim"),
                    "HideGunAndHand": data.get("HideGunAndHand"),
                    "preIntroAnim": data.get("preIntroAnim"),
                    "preIntroDirectionalAnim": data.get("preIntroDirectionalAnim"),
                }
                control["genericIntroDoerSeen"] += 1
                if data.get("InvisibleBeforeIntroAnim"):
                    control["invisibleBeforeIntroAnimTrue"] += 1
                    control["truePrefabs"].append(game_object.m_Name)
            elif name == "BehaviorSpeculator":
                underwater.extend(underwater_variants(component))
        if not wanted or actor is None or str(actor.get("EnemyGuid", "")).lower() != wanted:
            continue
        rows.append({"prefab": game_object.m_Name, "enemyGuid": actor.get("EnemyGuid"),
                     "intro": intro, "underwater": underwater})

    result = {"readOnly": True, "unityPy": UnityPy.__version__, "bundle": options.bundle,
              "rows": rows, "introControl": control}
    text = json.dumps(result, ensure_ascii=False, indent=1)
    if options.out:
        with open(options.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0 if rows else 1


if __name__ == "__main__":
    sys.exit(main())
