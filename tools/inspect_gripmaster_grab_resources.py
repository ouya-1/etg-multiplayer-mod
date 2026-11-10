"""Read GripMaster's default attack and hit frames without running native code."""

import argparse
import json
from pathlib import Path


def inspect(bundle):
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    environment = UnityPy.load(str(bundle))
    roots = [
        reader for reader in environment.objects
        if reader.type.name == "GameObject" and reader.read().m_Name == "GripMaster"
    ]
    if len(roots) != 1:
        raise ValueError(f"Expected one GripMaster root, found {len(roots)}")
    root = roots[0]
    components = {}
    for entry in root.read().m_Component:
        reader = entry.component.deref()
        if reader.type.name == "MonoBehaviour":
            name = reader.read().m_Script.read().m_ClassName
            if name in ("AIActor", "GripMasterController", "BehaviorSpeculator", "tk2dSpriteAnimator"):
                components[name] = reader
    actor = components["AIActor"].read_typetree()
    controller = components["GripMasterController"].read_typetree()
    speculator = components["BehaviorSpeculator"].read_typetree()
    states = dict(zip(speculator["_serializedStateKeys"], speculator["_serializedStateValues"]))
    groups = json.loads(states["AttackBehaviors"])
    attacks = groups[0]["AttackBehaviors"]
    attack_rows = []
    for index, item in enumerate(attacks):
        behavior = item["Behavior"]
        attack_rows.append({
            "slot": index,
            "name": item["NickName"],
            "probability": item["Probability"],
            "type": behavior["$type"],
            "fields": {
                key: behavior[key] for key in (
                    "TrackTime", "TellTime", "RoomsToSendBackward", "TellAnim", "GrabAnim", "MissAnim", "ShadowAnim"
                ) if key in behavior
            },
        })
    animator = components["tk2dSpriteAnimator"]
    library = PPtr(**animator.read_typetree()["library"], assetsfile=animator.assets_file).deref()
    clips = {}
    for clip in library.read_typetree()["clips"]:
        if clip["name"] not in ("grab", "grab_miss", "grab_shadow"):
            continue
        clips[clip["name"]] = {
            "fps": clip["fps"],
            "frames": len(clip["frames"]),
            "events": [
                {"frame": index, "info": frame.get("eventInfo"), "audio": frame.get("eventAudio")}
                for index, frame in enumerate(clip["frames"]) if frame.get("triggerEvent")
            ],
        }
    grab = attack_rows[0]
    grab_fields = grab["fields"]
    checks = {
        "gripmaster-guid": actor["EnemyGuid"] == "22fc2c2c45fb47cf9fb5f7b043a70122",
        "default-npc-form": controller["Grip_StartAsEnemy"] == 0,
        "three-attacks-before-end": controller["Grip_EndAfterNumAttacks"] == 3,
        "default-grab-slot": grab["type"] == "GripMasterBehavior" and grab["probability"] == 1,
        "default-shoot-disabled": attack_rows[1]["type"] == "ShootBehavior" and attack_rows[1]["probability"] == 0,
        "two-rooms-back": grab_fields["RoomsToSendBackward"] == 2,
        "track-and-tell": abs(grab_fields["TrackTime"] - 0.8) < 0.00001 and grab_fields["TellTime"] == 1.5,
        "grab-clip": grab_fields["GrabAnim"] == "grab" and clips["grab"]["frames"] == 77 and clips["grab"]["fps"] == 12,
        "grab-hit-frame": any(event["frame"] == 34 and event["info"] == "hit" for event in clips["grab"]["events"]),
        "grab-lift-frame": any(event["frame"] == 38 and event["info"] == "lift" for event in clips["grab"]["events"]),
        "miss-clip": grab_fields["MissAnim"] == "grab_miss" and clips["grab_miss"]["frames"] == 32,
        "miss-hit-is-separate": any(event["frame"] == 0 and event["info"] == "hit" for event in clips["grab_miss"]["events"]),
    }
    return {
        "task": "issue452-gripmaster-grab-resources",
        "readOnly": True,
        "nativeExecuted": False,
        "productAcceptance": False,
        "bundle": str(bundle),
        "unityPy": UnityPy.__version__,
        "root": {"name": "GripMaster", "asset": root.assets_file.name, "pathId": root.path_id},
        "guid": actor["EnemyGuid"],
        "controller": {key: controller[key] for key in (
            "Grip_StartAsEnemy", "Grip_EndOnEnemiesCleared", "Grip_EndAfterNumAttacks",
            "Grip_OverrideRoomsToSendBackward", "BecomeEnemyChance"
        )},
        "attacks": attack_rows,
        "clips": clips,
        "checks": checks,
        "checksPassed": sum(checks.values()),
        "checksFailed": len(checks) - sum(checks.values()),
        "limits": [
            "Default resource configuration is not a native attack, hit or banishment observation.",
            "Enemy-form End changes attack probabilities; this report covers the untransformed NPC configuration only.",
        ],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", type=Path, default=Path(__file__).resolve().parents[2] /
                        "EtG_Data/StreamingAssets/Assets/enemies_base_001")
    parser.add_argument("--json", type=Path)
    args = parser.parse_args()
    report = inspect(args.bundle.resolve(strict=True))
    text = json.dumps(report, ensure_ascii=False, indent=2)
    if args.json:
        with args.json.open("x", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 1 if report["checksFailed"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
