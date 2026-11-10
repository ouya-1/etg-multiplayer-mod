"""Read the two real RemoteShootBehavior bindings without running the game."""

import argparse
import json
import os
from pathlib import Path
import sys

import UnityPy


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset-root", type=Path, required=True)
    parser.add_argument("--output-directory", type=Path, required=True)
    arguments = parser.parse_args()
    asset_root = arguments.asset_root.resolve(strict=True)
    output = arguments.output_directory.resolve()
    output.relative_to(Path(os.environ["TEMP"]).resolve())
    output.mkdir(exist_ok=False)
    environment = UnityPy.load(*(str((asset_root / name).resolve(strict=True)) for name in (
        "enemies_base_001", "shared_auto_001", "shared_auto_002",
    )))
    expected = {
        "bulletmanmagic": {
            "guid": "43426a2e39584871b287ac31df04b544",
            "script": "BulletManMagicAstral2", "multifire": False,
            "tell": 1.5, "fire": 2.75, "midshot": 0.0, "shootVfx": None,
        },
        "killithid": {
            "guid": "3e98ccecf7334ff2800188c417e67c15",
            "script": "KillithidDisruption1", "multifire": True,
            "tell": 1.0, "fire": 3.5, "midshot": 0.7, "shootVfx": "magic",
        },
    }
    records = []
    for prefab_name, binding in expected.items():
        container = "assets/data/enemies/" + prefab_name + ".prefab"
        prefab_reader = environment.container[container].deref()
        prefab = prefab_reader.read()
        components = {}
        for entry in prefab.m_Component:
            reader = entry.component.deref()
            if reader.type.name != "MonoBehaviour":
                continue
            script = reader.read().m_Script.read().m_ClassName
            if script in ("AIActor", "BehaviorSpeculator"):
                components[script] = reader.read_typetree()
        speculator = components["BehaviorSpeculator"]
        states = dict(zip(speculator["_serializedStateKeys"], speculator["_serializedStateValues"]))
        groups = json.loads(states["AttackBehaviors"])
        group = groups[0]
        choice = group["AttackBehaviors"][0]
        if group["$type"] != "AttackBehaviorGroup" or choice["Behavior"]["$type"] != "RemoteShootBehavior":
            raise ValueError(prefab_name + ": first attack must be the remote-shot group member")
        behavior = choice["Behavior"]
        checks = {
            "guid": components["AIActor"]["EnemyGuid"] == binding["guid"],
            "positive_probability": choice["Probability"] == 1.0,
            "radius_enabled": behavior["DefineRadius"] is True,
            "radius_4_to_12": behavior["MinRadius"] == 4.0 and behavior["MaxRadius"] == 12.0,
            "footprint_1_by_1": behavior["RemoteFootprint"] == {"x": 1, "y": 1},
            "bullet_script": behavior["remoteBulletScript"]["scriptTypeName"] == binding["script"],
            "multifire": behavior["Multifire"] is binding["multifire"],
            "attack_timing": behavior["TellTime"] == binding["tell"]
            and behavior["FireTime"] == binding["fire"]
            and abs(behavior["MidShotTime"] - binding["midshot"]) < 0.000001,
            "attack_animation": behavior["TellAnim"] == "attack",
            "source_vfx": behavior["ShootVfx"] == binding["shootVfx"] and not behavior["RemoteVfx"],
            "no_behavior_los_requirement": behavior["RequiresLineOfSight"] is False,
        }
        if binding["multifire"]:
            checks["two_to_five_shots"] = behavior["MinShots"] == 2 and behavior["MaxShots"] == 5
        records.append({"prefab": prefab.m_Name, "container": container,
                        "guid": components["AIActor"]["EnemyGuid"],
                        "behavior": behavior, "checks": checks})
    checks_count = sum(len(record["checks"]) for record in records)
    failures = sum(not passed for record in records for passed in record["checks"].values())
    report = {
        "issue": 485, "scope": "READ_ONLY_RESOURCE_BINDINGS", "unityPy": UnityPy.__version__,
        "checks": checks_count, "failures": failures, "prefabs": records,
        "nativeExecuted": False, "productAcceptance": False, "window": "NOT_USED",
        "limits": "Serialized source bindings only; no Harmony, selection, gameplay or pixel validation.",
    }
    (output / "result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("REMOTE_SHOOT_RESOURCES checks={} failures={}".format(checks_count, failures))
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
