"""Read actual item-625 combat-room bindings without running Unity or Wwise."""

import argparse
import json
from pathlib import Path

import UnityPy


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset-root", type=Path, required=True)
    parser.add_argument("--result", type=Path)
    arguments = parser.parse_args()
    if arguments.result and arguments.result.exists():
        raise FileExistsError(arguments.result)
    environment = UnityPy.load(
        str(arguments.asset_root / "brave_resources_001"),
        str(arguments.asset_root / "shared_auto_001"),
    )
    database_path = "assets/resourcesbundle/pickupobjectdatabase.asset"
    item_reader = environment.container[database_path].deref().read().Objects[625].deref()
    item = item_reader.read()
    fields = item_reader.read_typetree()
    class_name = item.m_Script.deref().read().m_ClassName
    object_name = item.m_GameObject.deref().read().m_Name
    effect_name = item.DrillVFXPrefab.deref().read().m_Name
    room = item.GenericFallbackCombatRoom.deref().read_typetree()
    qualities = ("D", "C", "B", "A", "S")
    waves = {quality: fields[quality + "_Quality_Waves"] for quality in qualities}
    checks = [
        ("database-item-id", fields["PickupObjectId"] == 625),
        ("native-controller", class_name == "PaydayDrillItem"),
        ("native-object", object_name == "PaydayDrill"),
        ("drill-effect", effect_name == "VFX_Drill"),
        ("fallback-room", room["m_Name"] == "Payday Drill Fallback Room" and room["m_width"] == 24 and room["m_height"] == 18),
        ("fallback-coop", room["InvalidInCoop"] == 0),
        ("native-delays", fields["DelayPreExpansion"] == 2.5 and fields["DelayPostExpansionPreEnemies"] == 2.0),
        ("native-cooldown", fields["damageCooldown"] == 250.0 and fields["timeCooldown"] == 0.0 and fields["roomCooldown"] == 0 and fields["consumable"] == 0),
        ("wave-counts", [len(waves[quality]) for quality in qualities] == [1, 1, 2, 2, 3]),
        ("wave-enemies", all(0 < wave["MinEnemies"] <= wave["MaxEnemies"] for quality in qualities for wave in waves[quality])),
    ]
    report = {
        "issue": 476,
        "scope": "PASSIVE_RESOURCE_BINDINGS_NOT_RUNTIME_OR_PIXELS",
        "unityPy": UnityPy.__version__,
        "checks": len(checks),
        "failures": sum(not passed for _, passed in checks),
        "failedCases": [name for name, passed in checks if not passed],
        "item": {"database": database_path, "index": 625, "id": fields["PickupObjectId"], "class": class_name, "gameObject": object_name},
        "effect": {"field": "DrillVFXPrefab", "gameObject": effect_name},
        "fallback": {"name": room["m_Name"], "guid": room["GUID"], "width": room["m_width"], "height": room["m_height"], "category": room["category"], "invalidInCoop": room["InvalidInCoop"]},
        "delays": {"preExpansion": fields["DelayPreExpansion"], "preEnemies": fields["DelayPostExpansionPreEnemies"]},
        "waves": waves,
        "nativeExecuted": False,
        "productAcceptance": False,
        "window": "NOT_USED",
    }
    if arguments.result:
        with arguments.result.open("x", encoding="utf-8", newline="\n") as handle:
            json.dump(report, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0 if report["failures"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
