import argparse
import json
import math
import sys
from pathlib import Path


def extract(game, unitypy_path):
    sys.path.insert(0, str(unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = game.resolve(strict=True) / "EtG_Data/StreamingAssets/Assets"
    bundles = ("brave_resources_001", "shared_auto_001", "shared_auto_002")
    environment = UnityPy.load(*(str(assets / name) for name in bundles))
    database = environment.container["assets/resourcesbundle/pickupobjectdatabase.asset"].deref()

    def dereference(reader, pointer):
        if pointer["m_PathID"] == 0:
            return None
        return PPtr(**pointer, assetsfile=reader.assets_file).deref()

    def component_type(reader):
        if reader.type.name != "MonoBehaviour":
            return reader.type.name
        script = reader.read().m_Script
        return script.read().m_ClassName if script.m_PathID else None

    def address(reader):
        return {"asset": reader.assets_file.name, "pathId": reader.path_id}

    targets = {}
    bindings = []
    unresolved = []
    gun_count = 0
    for slot, pointer in enumerate(database.read_typetree()["Objects"]):
        gun = dereference(database, pointer)
        if gun is None:
            continue
        kind = component_type(gun)
        if kind is None:
            unresolved.append({"databaseSlot": slot, **address(gun)})
            continue
        if kind != "Gun":
            continue
        gun_count += 1
        fields = gun.read_typetree()
        critical = dereference(gun, fields["CriticalReplacementProjectile"])
        if critical is None or component_type(critical) != "InstantDamageOneEnemyProjectile":
            continue
        bindings.append({"gunId": fields["PickupObjectId"], "databaseSlot": slot,
                         "gunName": fields["gunName"], "binding": "Gun.CriticalReplacementProjectile",
                         "target": address(critical), "criticalSettings": {
                             name: fields[name] for name in
                             ("CanCriticalFire", "CriticalChance", "CriticalDamageMultiplier")}})
        key = (critical.assets_file.name, critical.path_id)
        if key in targets:
            continue
        parameters = critical.read_typetree()
        root = dereference(critical, parameters["m_GameObject"])
        visual = dereference(critical, parameters["DamagedEnemyVFX"])
        names = ("m_Enabled", "damageTypes", "ignoreDamageCaps", "HasFixedKnockbackDirection",
                 "FixedKnockbackDirection", "DoesWhiteFlash", "DoesCameraFlash", "DoesStickyFriction",
                 "StickyFrictionDuration", "DoesAmbientVFX", "AmbientVFXTime", "minTimeBetweenAmbientVFX")
        selected = {name: parameters[name] for name in names}
        selected["baseData"] = {name: parameters["baseData"][name] for name in ("damage", "force", "speed", "range")}
        components = []
        for entry in root.read().m_Component:
            component = entry.component.deref()
            components.append({"class": component_type(component), "pathId": component.path_id})
        targets[key] = {"name": root.read().m_Name, "componentPathId": critical.path_id,
                        "asset": critical.assets_file.name, "components": components,
                        "parameters": selected, "resolvedReferences": {
                            "DamagedEnemyVFX": {**address(visual), "name": visual.read().m_Name} if visual else None}}
    return {"scope": "Installed PickupObjectDatabase critical replacement bindings in three bundles only; no ordinary/charge/final traversal or native execution.",
            "unityPy": UnityPy.__version__, "assetRoot": str(assets), "bundles": list(bundles),
            "gunCount": gun_count, "targets": list(targets.values()), "bindings": bindings,
            "unresolvedDatabaseScripts": unresolved}


def validate(resources):
    enabled = [entry for entry in resources["bindings"] if entry["criticalSettings"]["CanCriticalFire"]]
    if len(resources["targets"]) != 1 or len(enabled) != 1 or enabled[0]["gunId"] != 537:
        raise ValueError("Expected gun537 as the sole enabled installed instant-single critical binding")
    target = resources["targets"][0]
    if target["name"] != "Critical_Pistol_Critical_Projectile":
        raise ValueError("Installed critical projectile differs")
    fields = target["parameters"]
    expected = {"DoesWhiteFlash": 1, "DoesStickyFriction": 1, "DoesCameraFlash": 0, "DoesAmbientVFX": 0}
    if any(fields[name] != value for name, value in expected.items()):
        raise ValueError("Installed performed-effect switches differ")
    if fields["baseData"]["damage"] != 100 or fields["baseData"]["force"] != 150:
        raise ValueError("Installed damage or knockback inputs differ")
    if not math.isclose(fields["StickyFrictionDuration"], 0.6, rel_tol=0, abs_tol=0.000001):
        raise ValueError("Installed sticky duration differs")
    if target["resolvedReferences"]["DamagedEnemyVFX"]["name"] != "VFX_Explosion_Firework":
        raise ValueError("Installed hit-effect resource differs")
    if any("Sprite" in (entry["class"] or "") for entry in target["components"]):
        raise ValueError("Installed instant-single root unexpectedly has a sprite")
    return {"status": "passed", "gunCount": resources["gunCount"], "target": target["name"],
            "enabledGuns": [entry["gunId"] for entry in enabled],
            "nativeExecution": False, "scope": resources["scope"]}


def main():
    parser = argparse.ArgumentParser(description="只读提取瞬时单目标暴击资源，供离线夹具重新生成输入。")
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--unitypy-path", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    arguments = parser.parse_args()
    resources = extract(arguments.game, arguments.unitypy_path)
    result = validate(resources)
    with arguments.output.open("x", encoding="utf-8") as destination:
        destination.write(json.dumps(resources, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps(result, ensure_ascii=False))


if __name__ == "__main__":
    main()
