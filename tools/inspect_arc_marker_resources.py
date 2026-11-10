"""Read Last Human's grenade and independent landing marker without native execution."""

import argparse
import json
from pathlib import Path


def inspect(assets):
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    environment = UnityPy.load(str(assets / "enemies_base_001"), str(assets / "shared_auto_001"))
    roots = [reader for reader in environment.objects
             if reader.type.name == "GameObject" and reader.read().m_Name == "BossFinalRobot"]
    if len(roots) != 1:
        raise ValueError(f"Expected one Last Human root, found {len(roots)}")
    root = roots[0]
    components = {}
    for entry in root.read().m_Component:
        reader = entry.component.deref()
        if reader.type.name == "MonoBehaviour":
            name = reader.read().m_Script.read().m_ClassName
            if name in ("AIActor", "AIBulletBank", "BehaviorSpeculator"):
                components[name] = reader
    actor = components["AIActor"].read_typetree()
    speculator = components["BehaviorSpeculator"].read_typetree()
    states = dict(zip(speculator["_serializedStateKeys"], speculator["_serializedStateValues"]))
    attack = json.loads(states["AttackBehaviors"])[1]["AttackBehaviors"][3]
    bank = components["AIBulletBank"]
    bullet = next(entry for entry in bank.read_typetree()["Bullets"] if entry["Name"] == "grenade")
    prefab = PPtr(**bullet["BulletObject"], assetsfile=bank.assets_file).deref()
    arc = next(entry.component.deref() for entry in prefab.read().m_Component
               if entry.component.deref().type.name == "MonoBehaviour"
               and entry.component.deref().read().m_Script.read().m_ClassName == "ArcProjectile")
    arc_fields = arc.read_typetree()
    marker = PPtr(**arc_fields["LandingTargetSprite"], assetsfile=arc.assets_file).deref()
    marker_components = []
    for entry in marker.read().m_Component:
        reader = entry.component.deref()
        name = reader.type.name
        if name == "MonoBehaviour":
            name = reader.read().m_Script.read().m_ClassName
            if name == "tk2dSpriteAnimator":
                animator = reader.read_typetree()
                library = PPtr(**animator["library"], assetsfile=reader.assets_file).deref()
                clip = library.read_typetree()["clips"][animator["defaultClipId"]]
        marker_components.append(name)
    checks = {
        "last-human-guid": actor["EnemyGuid"] == "880bbe4ce1014740ba6b4e2ea521e49d",
        "native-grenade-script": attack["Probability"] == 1 and attack["Behavior"]["$type"] == "ShootBehavior"
        and attack["Behavior"]["BulletScript"]["scriptTypeName"] == "BossFinalRobotGrenades1",
        "grenade-arc-prefab": prefab.read().m_Name == "BossFinalRobot_Grenade_Projectile",
        "arc-flight-config": arc_fields["startingHeight"] == 0 and arc_fields["startingZSpeed"] == 5.5
        and arc_fields["gravity"] == -10 and arc_fields["destroyOnGroundContact"] == 1,
        "independent-rocket-crosshair": marker.read().m_Name == "RocketCrosshair"
        and marker.path_id != prefab.path_id,
        "marker-component-set": sorted(marker_components) == sorted([
            "Transform", "MeshRenderer", "MeshFilter", "tk2dSprite", "tk2dSpriteAnimator"]),
        "marker-animation": clip["name"] == "Rocket_Impact_Crosshairs"
        and len(clip["frames"]) == 10 and clip["fps"] == 6 and clip["wrapMode"] == 2,
        "marker-not-autoplay": animator["playAutomatically"] == 0,
    }
    return {
        "task": "issue454-arc-marker-resources", "nativeExecuted": False, "productAcceptance": False,
        "root": {"asset": root.assets_file.name, "pathId": root.path_id, "guid": actor["EnemyGuid"]},
        "attack": {"path": "AttackBehaviors[1].AttackBehaviors[3]", "name": attack["NickName"],
                   "probability": attack["Probability"], "script": attack["Behavior"]["BulletScript"]["scriptTypeName"]},
        "grenade": {"name": prefab.read().m_Name, "pathId": prefab.path_id,
                    "arc": {key: arc_fields[key] for key in (
                        "startingHeight", "startingZSpeed", "gravity", "destroyOnGroundContact")}},
        "marker": {"name": marker.read().m_Name, "asset": marker.assets_file.name,
                   "pathId": marker.path_id, "components": marker_components,
                   "clip": clip["name"], "frames": len(clip["frames"]), "fps": clip["fps"]},
        "checks": checks, "checksPassed": sum(checks.values()),
        "checksFailed": len(checks) - sum(checks.values()),
        "limits": ["Resource binding is not native marker birth, retirement or pixel evidence."],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", type=Path, default=Path(__file__).resolve().parents[2]
                        / "EtG_Data/StreamingAssets/Assets")
    parser.add_argument("--json", type=Path)
    args = parser.parse_args()
    report = inspect(args.assets.resolve(strict=True))
    text = json.dumps(report, ensure_ascii=False, indent=2)
    if args.json:
        with args.json.open("x", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 1 if report["checksFailed"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
