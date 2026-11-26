import argparse
import json
import math
import sys
from pathlib import Path


def probe(snapshot):
    resources = json.loads(Path(snapshot).read_text(encoding="utf-8-sig"))
    return validate(resources, str(Path(snapshot).resolve()))


def validate(resources, snapshot):
    cases = []
    for identifier, expected in ((169, (-1.0, 0.517, 0.6)), (155, (-0.25, 0.517, 0.9))):
        resource = resources[str(identifier)]
        if resource["id"] != identifier:
            raise ValueError(f"Wrong resource id: {identifier}")
        variants = resource["variants"]
        populated = [(index, variant) for index, variant in enumerate(variants) if variant]
        if len(populated) != 1:
            raise ValueError(f"Expected one actual black hole variant: {identifier}")
        index, variant = populated[0]
        if "BlackHoleDoer" not in variant["components"]:
            raise ValueError(f"Missing actual BlackHoleDoer: {identifier}")
        fields = variant["fields"]["BlackHoleDoer"]
        values = [fields[name] for name in ("distortStrength", "distortTimeScale", "distortRadiusFactor")]
        if not all(math.isclose(value, wanted, rel_tol=0.0, abs_tol=0.000002)
                   for value, wanted in zip(values, expected)):
            raise ValueError(f"Actual material fields disagree for {identifier}: {values}")
        if fields["introStyle"] != 0 or fields["outroStyle"] != 0:
            raise ValueError(f"Expected actual gradual/fade resource: {identifier}")
        if identifier == 169:
            charges = resource["module"]["chargeProjectiles"]
            if len(charges) != len(variants) or index != 4:
                raise ValueError("Actual charged variant layout differs")
            if any(entry["Projectile"]["m_PathID"] != 0 for entry in charges[:index]):
                raise ValueError("Early charged entry unexpectedly carries a projectile")
            if charges[index]["Projectile"]["m_PathID"] == 0:
                raise ValueError("Final charge lacks the actual projectile reference")
            if variant["fields"]["Projectile"]["m_GameObject"] != fields["m_GameObject"]:
                raise ValueError("Projectile and BlackHoleDoer do not share the resource root")
            binding = "actual module charge[4], Projectile and BlackHoleDoer on the same root"
        else:
            if index != 0 or resource["item"]["PickupObjectId"] != identifier:
                raise ValueError("Actual Singularity identity differs")
            if resource["item"]["objectToSpawn"] != fields["m_GameObject"]:
                raise ValueError("Singularity objectToSpawn does not bind the BlackHoleDoer root")
            binding = "actual item155 objectToSpawn -> BlackHoleDoer root"
        cases.append({"id": identifier, "variant": index, "binding": binding,
                      "strength": values[0], "timePulse": values[1], "radiusFactor": values[2],
                      "introDuration": fields["introDuration"], "outroDuration": fields["outroDuration"],
                      "coreDuration": fields["coreDuration"], "introStyle": fields["introStyle"],
                      "outroStyle": fields["outroStyle"], "radius": fields["radius"],
                      "damageRadius": fields["damageRadius"], "gravity": fields["gravitationalForce"],
                      "actorGravity": fields["gravitationalForceActors"], "enemyDps": fields["damageToEnemiesPerSecond"],
                      "destroysBullets": bool(fields["destroysBullets"]), "affectsBullets": bool(fields["affectsBullets"]),
                      "affectsDebris": bool(fields["affectsDebris"]), "destroysDebris": bool(fields["destroysDebris"]),
                      "affectsEnemies": bool(fields["affectsEnemies"])})
    return {"status": "passed", "input": snapshot, "cases": cases,
            "boundary": "Read-only supplied resource snapshot; no live asset extraction or native execution."}


def extract(game, unitypy_path):
    sys.path.insert(0, str(unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = game.resolve(strict=True) / "EtG_Data/StreamingAssets/Assets"
    environment = UnityPy.load(*(str(assets / name) for name in
                                 ("brave_resources_001", "shared_auto_001", "shared_auto_002")))
    database = next(reader for reader in environment.objects if reader.path_id == 6081573529375381590)
    if database.read().m_Script.read().m_ClassName != "PickupObjectDatabase":
        raise ValueError("Fixed database path is not the actual PickupObjectDatabase")
    objects = database.read_typetree()["Objects"]

    def reference(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref()

    def components(reader):
        result = {}
        for entry in reader.read().m_Component:
            target = entry.component.deref()
            kind = target.type.name
            if kind == "MonoBehaviour":
                kind = target.read().m_Script.read().m_ClassName
            result[kind] = target
        return result

    def root_snapshot(root_reader):
        root_components = components(root_reader)
        return {"name": root_reader.read().m_Name, "components": list(root_components),
                "fields": {name: reader.read_typetree() for name, reader in root_components.items()
                           if name in {"Projectile", "BlackHoleDoer", "tk2dSprite", "tk2dSpriteAnimator"}}}

    resources = {}
    for identifier in (169, 155):
        item_reader = reference(database, objects[identifier])
        item = item_reader.read_typetree()
        if item["PickupObjectId"] != identifier:
            raise ValueError(f"PickupObjectDatabase slot {identifier} binds a different item")
        root = root_snapshot(reference(item_reader, item["m_GameObject"]))
        resource = {"name": item["m_Name"], "id": identifier, "fields": root["fields"], "variants": []}
        if identifier == 169:
            module = item["singleModule"]
            resource["module"] = module
            for charge in module["chargeProjectiles"]:
                if charge["Projectile"]["m_PathID"] == 0:
                    resource["variants"].append(None)
                else:
                    projectile = reference(item_reader, charge["Projectile"])
                    projectile_root = reference(projectile, projectile.read_typetree()["m_GameObject"])
                    resource["variants"].append(root_snapshot(projectile_root))
        else:
            resource["item"] = item
            resource["variants"].append(root_snapshot(reference(item_reader, item["objectToSpawn"])))
        resources[str(identifier)] = resource
    return resources


def main():
    parser = argparse.ArgumentParser(description="Read actual black hole assets or validate a supplied snapshot; never modify game assets.")
    parser.add_argument("snapshot", nargs="?", type=Path)
    parser.add_argument("--game", type=Path)
    parser.add_argument("--unitypy-path", type=Path)
    parser.add_argument("--output", type=Path)
    arguments = parser.parse_args()
    if arguments.game or arguments.unitypy_path or arguments.output:
        if arguments.snapshot or not arguments.game or not arguments.unitypy_path or not arguments.output:
            parser.error("Extraction requires --game, --unitypy-path and --output, without a snapshot argument")
    elif not arguments.snapshot:
        parser.error("Supply a snapshot or the three extraction options")
    try:
        if arguments.game:
            resources = extract(arguments.game, arguments.unitypy_path)
            result = validate(resources, str(arguments.output.resolve()))
            with arguments.output.open("x", encoding="utf-8") as destination:
                destination.write(json.dumps(resources, ensure_ascii=False, indent=2) + "\n")
            result["boundary"] = "Read-only UnityPy extraction from three actual bundles and PickupObjectDatabase PPtr/root bindings; no native execution."
        else:
            result = probe(arguments.snapshot)
        print(json.dumps(result, ensure_ascii=False))
        return 0
    except (OSError, KeyError, TypeError, ValueError, StopIteration, ImportError) as error:
        print(json.dumps({"status": "failed", "error": str(error)}, ensure_ascii=False))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
