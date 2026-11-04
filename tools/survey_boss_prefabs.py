#!/usr/bin/env python3
"""#87/#91/#93/#94/#95 静态适用性普查：从 prefab 直接读六类产出点。

只读 UnityPy，不启动游戏、不改资源。

为什么需要它：Boss 的音效绝大多数走 prefab 上的 `AIActor.animationAudioEvents`
（`decompiled/AIActor.cs:2155-2167` 的 `HandleAnimationEvent`），**不会**出现在
`decompiled/MineFlayer*.cs` 这类脚本文件里。只 grep 反编译脚本会把「有音频」
误判成「不适用」。

同理，`AdditionalBraveLight`、`ScreenShakeSettings`、`VFXPool` 引用、
`ChildAnimator` 挂的二级精灵，都在 prefab 序列化数据里，脚本里读不到。

输出每个 Boss 的：GUID、prefab 名、组件清单、以及六类产出点的原始值。
"""
import argparse
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

DEFAULT_BUNDLE = os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
    "..", "EtG_Data", "StreamingAssets", "Assets", "enemies_base_001")

# 名字前缀足以区分这批 Boss 的 prefab（同 bundle 内实测唯一）。
TARGETS = {
    "87-MineFlayer": ["MineFlayer"],
    "91-Wallmonger": ["DemonWall", "Wallmonger"],
    # "AdvancedDraGun" 不以 "DraGun" 开头，前缀表里必须单列；漏了它会把
    # #93 的换体后本体整具漏出普查（第一版就是这样）。
    "93-AdvancedDragun": ["AdvancedDraGun", "DraGun", "Dragun", "BabyDragun"],
    "94-ResourcefulRat": ["ResourcefulRat"],
    "95-MetalGearRat": ["MetalGearRat"],
}

SCALAR_COMPONENTS = {
    "AIActor": ["EnemyGuid", "animationAudioEvents", "bulletBank", "shootsGun",
                "SetsFacing", "ProcedurallyOutlined", "ChildAnimator"],
    "HealthHaver": ["UsesVerticalBossBar", "UsesSecondaryBossBar", "shakesCameraOnDamage",
                    "ManualDeathHandling", "persistsOnDeath", "spawnBulletScript"],
    "AIBulletBank": ["Animation", "unityAnimation", "GetsGunAndHand"],
    "BehaviorSpeculator": ["AttackBehaviors", "OtherBehaviors", "MovementBehaviors"],
    "GenericIntroDoer": ["InvisibleBeforeIntroAnim", "HideGunAndHand", "preIntroAnim",
                         "preIntroDirectionalAnim", "introAnim", "introDirectionalAnim",
                         "BossMusicEvent", "PreventBossMusic", "SkipBossCard", "cameraFocus"],
    "AIAnimator": ["OtherVFX", "OtherScreenShake", "ChildAnimator", "IdleAnimations"],
    "tk2dSprite": ["usesOverrideMaterial", "Collection"],
    "SpriteOutlineManager": [],
    "AdditionalBraveLight": ["LightColor", "LightIntensity", "FadeOnActorDeath"],
}


def component_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def brief(value, depth=0):
    """把 UnityPy 的嵌套结构压成可判读的小值，不吞掉「有没有」。"""
    if depth > 2:
        return "..."
    if isinstance(value, dict):
        if "$type" in value:
            return {"$type": value.get("$type", "").split(",")[0]}
        return {k: brief(v, depth + 1) for k, v in list(value.items())[:12]}
    if isinstance(value, list):
        if not value:
            return []
        return [brief(v, depth + 1) for v in value[:12]]
    return value


def nested_behavior_variants(environment, behaviors):
    """从 `BehaviorSpeculator` 的内联 JSON 里取指定行为类型的变体。

    变体不在 `m_Component` 里：攻击行为是 `_serializedStateValues` 里一段
    FullSerializer JSON（`AttackBehaviors`）。按组件名找不到，必须解析那串。
    """
    rows = []
    for reader in environment.objects:
        if reader.type.name != "MonoBehaviour":
            continue
        try:
            tree = reader.read_typetree()
        except Exception:  # noqa: BLE001 - a non-typetree object is simply not a speculator
            continue
        if not isinstance(tree, dict) or "_serializedStateKeys" not in tree:
            continue
        state = dict(zip(tree.get("_serializedStateKeys") or [],
                         tree.get("_serializedStateValues") or []))
        for blob in state.values():
            if not isinstance(blob, str) or "{" not in blob:
                continue
            try:
                parsed = json.loads(blob)
            except ValueError:
                continue

            def walk(node):
                if isinstance(node, dict):
                    if any(str(node.get("$type", "")).endswith(name) for name in behaviors):
                        rows.append(dict((k, node.get(k)) for k in FIELDS_OF_INTEREST if k in node))
                    for value in node.values():
                        walk(value)
                elif isinstance(node, list):
                    for value in node:
                        walk(value)

            walk(parsed)
    return rows


FIELDS_OF_INTEREST = ("requiresTransparency", "shadowSupport", "disappearAnim",
                      "reappearAnim", "GoneTime", "MaxGoneTime", "crawlSpeed",
                      "enemiesToSpawn", "spawnBulletScript")


def clip_frame_events(environment, library_path_id):
    """读 `tk2dSpriteAnimation` 的每条剪辑的逐帧事件。

    这是本普查里最容易被漏掉的产出点：帧上空闲的 `eventAudio`/`eventVfx`/
    `eventStopVfx` 由原生在播帧时消费，脚本文件里一个字都看不到。
    """
    for reader in environment.objects:
        if reader.path_id != library_path_id:
            continue
        tree = reader.read_typetree()
        rows = []
        for clip in tree.get("clips") or []:
            events = []
            for frame in clip.get("frames") or []:
                for key in ("eventAudio", "eventVfx", "eventStopVfx", "eventInfo"):
                    value = frame.get(key)
                    if value:
                        events.append(key + "=" + str(value))
            rows.append({"clip": clip.get("name"), "frames": len(clip.get("frames") or []),
                         "events": events})
        return rows
    return []


def survey(bundle, out_path):
    import UnityPy
    environment = UnityPy.load(bundle)
    result = {"readOnly": True, "unityPy": UnityPy.__version__, "bundle": bundle, "bosses": {}}
    pending = dict((name, list(prefixes)) for name, prefixes in TARGETS.items())

    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        game_object = reader.read()
        name = game_object.m_Name
        owner = None
        for key, prefixes in pending.items():
            if any(name.startswith(prefix) for prefix in prefixes):
                owner = key
                break
        if owner is None:
            continue
        row = result["bosses"].setdefault(owner, {"prefabs": []})
        prefab = {"prefab": name, "components": {}}
        for entry in game_object.m_Component:
            component = entry.component.deref()
            if component is None:
                continue
            script = component_name(component)
            try:
                tree = component.read_typetree()
            except Exception as error:  # noqa: BLE001 - record why, do not guess
                prefab["components"][script] = {"readError": str(error)}
                continue
            wanted = SCALAR_COMPONENTS.get(script)
            if wanted is None:
                prefab["components"][script] = {}
            else:
                prefab["components"][script] = dict((key, brief(tree.get(key))) for key in wanted)
            if script == "tk2dSpriteAnimator":
                library = tree.get("library") or {}
                path_id = library.get("m_PathID")
                if path_id:
                    prefab["animationLibrary"] = {"pathId": path_id,
                                                  "clips": clip_frame_events(environment, path_id)}
        row["prefabs"].append(prefab)

    result["nestedBehaviors"] = nested_behavior_variants(
        environment, ("MineFlayerShellGameBehavior", "MeduziUnderwaterBehavior",
                      "SpinAttackBehavior"))

    text = json.dumps(result, ensure_ascii=False, indent=1)
    if out_path:
        with open(out_path, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0 if result["bosses"] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", default=DEFAULT_BUNDLE)
    parser.add_argument("--out")
    options = parser.parse_args()
    return survey(options.bundle, options.out)


if __name__ == "__main__":
    sys.exit(main())
