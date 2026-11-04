"""读 Meduzi 的 SpinAttackBehavior 授权值（只读 UnityPy，不启动游戏）。

#84 N2/N5 那一格的两半都要先知道原版参数：

  * 身体动画：`spinBeginAnim`/`spinAnim`/`spinEndAnim` 是**逻辑名**，真实剪辑名由
    `AIAnimator.OtherAnimations` 解析（历史上 `spin_end` 实际是 `spin_out`）。
  * 枪口残留：`spinVfx` 是 `AIAnimator.OtherVFX` 里的一个 `NamedVFXPool` 名字，
    **不是** `AIBulletBank` 的弹。`SpawnMuzzleVfx` 决定转圈中段是否**每个间隔**再 spawn
    一堆枪口池对象（`decompiled/SpinAttackBehavior.cs:98-115`）——它是 True 还是 False，
    直接决定「中段枪口残留」这一问在原版是否会发生。

`BehaviorSpeculator._serializedStateValues["AttackBehaviors"]` 是一段内联 JSON，
`SpinAttackBehavior` 就在里面（不是 `m_Component` 上的独立组件）。

同一份产物还给出 `AIAnimator.OtherAnimations` 的**逻辑名 → 真实剪辑前缀**映射
（`spin_end` 实际是 `spin_out`，`spin_start` 实际是 `spin_charge`），
以及 `OtherVFX` 里的池名清单，用来核对 `spinVfx` 指的名字是否真的存在。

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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", required=True)
    parser.add_argument("--prefab", default="Meduzi")
    parser.add_argument("--out")
    options = parser.parse_args()

    import UnityPy
    environment = UnityPy.load(options.bundle)

    rows = []
    clips = {}
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour" or script_name(reader) != "AIAnimator":
            continue
        game_object = reader.read().m_GameObject
        if not game_object.path_id or game_object.read().m_Name != options.prefab:
            continue
        tree = reader.read_typetree()
        for entry in tree.get("OtherAnimations") or []:
            name = entry.get("name")
            anim = entry.get("anim") or {}
            if name and anim.get("Prefix"):
                clips[name] = anim["Prefix"]
        vfx = [pool.get("name") for pool in (tree.get("OtherVFX") or []) if pool.get("name")]
        clips["$otherVfx"] = vfx

    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour" or script_name(reader) != "BehaviorSpeculator":
            continue
        game_object = reader.read().m_GameObject
        if not game_object.path_id or game_object.read().m_Name != options.prefab:
            continue
        tree = reader.read_typetree()
        state = dict(zip(tree.get("_serializedStateKeys") or [], tree.get("_serializedStateValues") or []))
        raw = state.get("AttackBehaviors")
        if not raw:
            continue
        found = []

        def walk(node, out):
            if isinstance(node, dict):
                if str(node.get("$type", "")).endswith("SpinAttackBehavior"):
                    out.append({key: node.get(key) for key in (
                        "spinBeginAnim", "spinAnim", "spinEndAnim", "spinVfx",
                        "SpawnMuzzleVfx", "VfxMidDelay", "PreventConcurrentAttacks",
                        "ShootPoint", "BulletScript")})
                for value in node.values():
                    walk(value, out)
            elif isinstance(node, list):
                for value in node:
                    walk(value, out)

        try:
            walk(json.loads(raw), found)
        except ValueError:
            continue
        rows.append({"prefab": game_object.read().m_Name, "spinBehaviors": found})

    result = {"readOnly": True, "unityPy": UnityPy.__version__, "bundle": options.bundle,
              "animationKeys": clips, "rows": rows}
    text = json.dumps(result, ensure_ascii=False, indent=1)
    if options.out:
        with open(options.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0 if rows else 1


if __name__ == "__main__":
    sys.exit(main())
