"""Read the actual item-573 and TeleportVFX bindings without executing Unity."""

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
    database = environment.container[database_path].deref()
    item_reader = database.read().Objects[573].deref()
    item = item_reader.read()
    fields = item_reader.read_typetree()
    class_name = item.m_Script.deref().read().m_ClassName
    object_name = item.m_GameObject.deref().read().m_Name
    effect_reader = item.TeleportVFX.deref()
    effect_name = effect_reader.read().m_Name
    checks = [
        ("database-item-id", fields["PickupObjectId"] == 573),
        ("native-controller", class_name == "ChestTeleporterItem"),
        ("native-object", object_name == "ChestTeleporter"),
        ("native-teleport-effect", effect_name == "VFX_TimeTeleport"),
        ("native-cooldown", fields["damageCooldown"] == 500.0 and fields["timeCooldown"] == 0.0 and fields["roomCooldown"] == 0),
        ("reusable-item", fields["consumable"] == 0),
    ]
    result = {
        "issue": 474,
        "scope": "PASSIVE_RESOURCE_BINDINGS_NOT_RUNTIME_OR_PIXELS",
        "unityPy": UnityPy.__version__,
        "checks": len(checks),
        "failures": sum(not passed for _, passed in checks),
        "failedCases": [name for name, passed in checks if not passed],
        "item": {"database": database_path, "index": 573, "id": fields["PickupObjectId"], "class": class_name, "gameObject": object_name},
        "effect": {"field": "TeleportVFX", "gameObject": effect_name},
        "cooldown": {"damage": fields["damageCooldown"], "time": fields["timeCooldown"], "rooms": fields["roomCooldown"]},
        "nativeExecuted": False,
        "productAcceptance": False,
        "window": "NOT_USED",
    }
    if arguments.result:
        with arguments.result.open("x", encoding="utf-8", newline="\n") as handle:
            json.dump(result, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0 if result["failures"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
