"""读 Meduzi 尖叫弹 prefab 上的 UVScrollTriggerableInitializer 配置（只读，不启动游戏）。

#84 N2「粒子/拖尾/材质」那一格问的是 UV：同 id / 同 offset / 同材质。
判「产品重放得对不对」之前，先得知道**原版是什么**：

  1. `MeduziScream2.TimedBullet.Top`（decompiled/MeduziScream2.cs:47-53、:87）在
     `Projectile.sprite` 上取 `UVScrollTriggerableInitializer`，先 `TriggerAnimation()`，
     等 `Wait(45)` 再 `ResetAnimation()`。
  2. `UVScrollTriggerableInitializer.TriggerAnimation` 只写两个材质浮点：
     `_TimeOffset = Time.realtimeSinceStartup % (NumberFrames * TimePerFrame)`、
     `_ForcedFrame = -1`；`ResetAnimation` 只写 `_ForcedFrame = 0`。
     所以这两个浮点就是 UV 状态的全集（着色器本身是否另读全局时间不在本工具范围）。

本工具回答的是资源侧那一半：这具 boss 的尖叫弹到底挂没挂这个组件、参数是多少、
子弹名是什么。它不证明运行时行为。

用法：
    python tools/inspect_meduzi_uv_bullet.py --bundle <enemies_base_001> [--out x.json]
"""
import argparse
import json
import sys


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def kind(obj):
    read_type = getattr(obj, "type", None)
    return read_type.name if read_type is not None else type(obj).__name__


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", required=True)
    parser.add_argument("--out")
    options = parser.parse_args()

    import UnityPy
    environment = UnityPy.load(options.bundle)

    # 1) 全 bundle 里所有 UVScrollTriggerableInitializer，记它们的宿主对象与参数。
    components = []
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour" or script_name(reader) != "UVScrollTriggerableInitializer":
            continue
        tree = reader.read_typetree()
        game_object = reader.read().m_GameObject
        name = game_object.read().m_Name if game_object.path_id else "<detached>"
        components.append({"owner": name, "pathId": reader.path_id,
                           "NumberFrames": tree.get("NumberFrames"),
                           "TimePerFrame": tree.get("TimePerFrame")})

    # 2) 组件挂在子弹 prefab 的 `Sprite` 子对象上，而 bank 引用的是**子弹 prefab 根**。
    #    所以先算出「组件 owner 的 GameObject path_id → 祖先链 path_id 集合」，
    #    再拿 bank 的 BulletObject path_id 去命中。注意 `m_FileID` 必须一起看：
    #    同一个 bank 里 `default` 指向 FileID 1 的共享弹，只有 `scream` 指向 FileID 0 的本文件子弹。
    ancestor_ids = {}   # 组件 owner path_id -> set(祖先 path_id，含自身)
    ancestor_names = {}
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour" or script_name(reader) != "UVScrollTriggerableInitializer":
            continue
        game_object = reader.read().m_GameObject
        if not game_object.path_id:
            continue
        # 已解析的 GameObject 没有 m_PathID，所以路径 id 只能从 PPtr 上取：
        # 一路拿着「当前 GameObject 的 PPtr」，再沿 Transform 的 m_Father 上移。
        chain_ids, chain_names = [], []
        node_ptr = game_object
        for _ in range(12):
            if node_ptr is None or not node_ptr.path_id:
                break
            node = node_ptr.read()
            chain_ids.append(node_ptr.path_id)
            chain_names.append(node.m_Name)
            transform = None
            for entry in node.m_Component:
                if not entry.component.path_id:
                    continue
                read = entry.component.read()
                if kind(read) in ("Transform", "RectTransform"):
                    transform = read
                    break
            if transform is None:
                break
            father = getattr(transform, "m_Father", None)
            if father is None or father.path_id == 0:
                break
            node_ptr = father.read().m_GameObject
        ancestor_ids[game_object.path_id] = [i for i in chain_ids if i]
        ancestor_names[game_object.path_id] = chain_names

    links = []
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour" or script_name(reader) != "AIBulletBank":
            continue
        tree = reader.read_typetree()
        bank_go = reader.read().m_GameObject
        for index, bullet in enumerate(tree.get("Bullets") or []):
            # typetree 里的字段名是 `m_PathID`/`m_FileID`（`path_id` 只存在于已解析的 PPtr 上）。
            reference = bullet.get("BulletObject") or {}
            if reference.get("m_FileID") != 0:
                continue
            pointer = reference.get("m_PathID") or reference.get("path_id")
            if not pointer:
                continue
            for owner_id, chain in ancestor_ids.items():
                if pointer not in chain:
                    continue
                links.append({"bankEntryIndex": index, "bankEntryName": bullet.get("Name"),
                              "bulletPrefab": ancestor_names[owner_id][-1],
                              "uvComponentOwner": ancestor_names[owner_id][0],
                              "bankHost": bank_go.read().m_Name if bank_go.path_id else "<detached>"})

    result = {"readOnly": True, "unityPy": UnityPy.__version__, "bundle": options.bundle,
              "components": components, "bankLinks": links}
    text = json.dumps(result, ensure_ascii=False, indent=1)
    if options.out:
        with open(options.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
