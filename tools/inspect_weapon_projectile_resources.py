"""Read native gun projectile bindings for the special-projectile audit; no game execution."""

import argparse
import json
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr


def dereference(reader, pointer):
    return PPtr(**pointer, assetsfile=reader.assets_file).deref() if pointer["m_PathID"] else None


def describe_projectile(reader):
    tree = reader.read_typetree()
    root = dereference(reader, tree["m_GameObject"])
    result = {"name": root.read().m_Name, "pathId": reader.path_id,
              "type": reader.read().m_Script.read().m_ClassName,
              "components": [], "sprites": [], "afterImages": [], "aimedSpawns": []}
    pending = [root]
    while pending:
        game_object = pending.pop()
        for entry in game_object.read().m_Component:
            component = entry.component.deref()
            if component.type.name == "Transform":
                pending.extend(child.read().m_GameObject.deref() for child in component.read().m_Children)
            if component.type.name != "MonoBehaviour":
                continue
            name = component.read().m_Script.read().m_ClassName
            result["components"].append(name)
            if name in ("tk2dSprite", "tk2dTiledSprite", "tk2dClippedSprite"):
                fields = component.read_typetree()
                collection = dereference(component, fields["collection"])
                result["sprites"].append({"type": name, "frame": fields["_spriteId"],
                                          "collection": collection.path_id if collection else None})
            elif name == "AfterImageTrailController":
                fields = component.read_typetree()
                result["afterImages"].append({key: fields.get(key) for key in (
                    "m_Enabled", "spawnShadows", "shadowTimeDelay", "shadowLifetime", "minTranslation",
                    "maxEmission", "minEmission", "targetHeight", "dashColor", "OptionalImageShader",
                    "UseTargetLayer", "TargetLayer")})
            elif name == "SpawnProjModifier":
                fields = component.read_typetree()
                result["aimedSpawns"].append({key: fields.get(key) for key in (
                    "spawnProjectilesInFlight", "usesComplexSpawnInFlight", "inFlightAimAtEnemies")})
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset-root", type=Path, required=True)
    parser.add_argument("--gun-ids", type=int, nargs="*")
    options = parser.parse_args()
    environment = UnityPy.load(*(str(options.asset_root / name) for name in (
        "brave_resources_001", "shared_auto_001", "shared_auto_002")))
    database = environment.container["assets/resourcesbundle/pickupobjectdatabase.asset"].deref()
    records = []
    for gun_id, pointer in enumerate(database.read_typetree()["Objects"]):
        if options.gun_ids is not None and gun_id not in options.gun_ids:
            continue
        gun = dereference(database, pointer)
        if gun is None or gun.read().m_Script.read().m_ClassName != "Gun":
            continue
        fields = gun.read_typetree()
        volley = dereference(gun, fields["rawVolley"])
        modules = volley.read_typetree()["projectiles"] if volley else [fields["singleModule"]]
        source = volley if volley else gun
        for module_index, module in enumerate(modules):
            projectiles = [("normal", variant, entry) for variant, entry in enumerate(module["projectiles"])]
            projectiles.extend(("charge", variant, entry["Projectile"])
                               for variant, entry in enumerate(module["chargeProjectiles"]))
            for kind, variant, projectile_pointer in projectiles:
                projectile = dereference(source, projectile_pointer)
                if projectile is None:
                    continue
                record = {"gunId": gun_id, "gunName": fields["gunName"], "module": module_index,
                          "kind": kind, "variant": variant, "projectile": describe_projectile(projectile)}
                records.append(record)
    print(json.dumps({"unityPy": UnityPy.__version__, "nativeExecution": False,
                      "scope": "Serialized default/raw volley normal and charged projectile bindings only; alternate/final/runtime modifiers are not included.",
                      "records": records}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
