"""Read Gunboots and actual player body collections without native execution."""

import argparse
import json
import os
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr


def inspect(assets):
    environment = UnityPy.load(*(str(assets / name) for name in (
        "brave_resources_001", "shared_auto_001", "shared_auto_002")))

    def reference(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref()

    def components(root):
        for entry in root.read().m_Component:
            reader = entry.component.deref()
            if reader.type.name == "MonoBehaviour":
                yield reader.read().m_Script.read().m_ClassName, reader
            elif reader.type.name == "Transform":
                for child in reader.read().m_Children:
                    yield from components(child.read().m_GameObject.deref())

    database = environment.container["assets/resourcesbundle/pickupobjectdatabase.asset"].deref()
    boots = reference(database, database.read_typetree()["Objects"][315])
    boots_fields = boots.read_typetree()
    checks = {
        "pickup315_is_downwell": boots.read().m_Script.read().m_ClassName == "DownwellBootsItem"
        and boots_fields["PickupObjectId"] == 315,
    }
    overrides = []
    for item_id, script, field in ((160, "BulletArmorItem", "knightLibrary"),
                                   (607, "BankMaskItem", "OverrideAnimLib"),
                                   (667, "RatBootsItem", "RatAnimationLibrary")):
        item = reference(database, database.read_typetree()["Objects"][item_id])
        fields = item.read_typetree()
        checks["override_item_" + str(item_id)] = item.read().m_Script.read().m_ClassName == script
        overrides.append(("item" + str(item_id), reference(item, fields[field])))
    players = []
    for name in ("PlayerBullet", "PlayerConvict", "PlayerGuide", "PlayerRogue", "PlayerRobot",
                 "PlayerMarine", "PlayerEevee", "PlayerGunslinger", "PlayerCoopCultist",
                 "PlayerRogueShip", "PlayerCoopShip"):
        prefab = environment.container["assets/resourcesbundle/" + name.lower() + ".prefab"].deref()
        body = None
        player = None
        randomizer = None
        for script, reader in components(prefab):
            if script in ("PlayerController", "PlayerSpaceshipController"):
                player = reader
            if script == "CharacterAnimationRandomizer":
                randomizer = reader
            if script == "tk2dSpriteAnimator":
                owner = reference(reader, reader.read_typetree()["m_GameObject"])
                if owner.read().m_Name == "PlayerSprite":
                    body = reader
        checks[name + "_actual_body"] = body is not None and player is not None
        if body is None or player is None:
            continue
        libraries = [("base", reference(body, body.read_typetree()["library"]))]
        alternate = player.read_typetree()["AlternateCostumeLibrary"]
        if alternate["m_PathID"]:
            libraries.append(("alternate", reference(player, alternate)))
        corpse = player.read_typetree().get("TimefallCorpseLibrary")
        if corpse and corpse["m_PathID"]:
            libraries.append(("shipCorpse", reference(player, corpse)))
        if randomizer is not None:
            for index, pointer in enumerate(randomizer.read_typetree()["AnimationLibraries"]):
                libraries.append(("random" + str(index), reference(randomizer, pointer)))
        if name == "PlayerEevee":
            checks["eevee_real_randomizer"] = randomizer is not None
        libraries.extend(overrides)
        collections = {}
        for kind, library in libraries:
            frame_count = 0
            seen = set()
            for clip in library.read_typetree()["clips"]:
                for frame in clip["frames"]:
                    frame_count += 1
                    pointer = frame["spriteCollection"]
                    identity = (pointer["m_FileID"], pointer["m_PathID"])
                    if identity in seen:
                        continue
                    seen.add(identity)
                    collection = reference(library, pointer).read_typetree()
                    guid = collection["spriteCollectionGUID"]
                    checks[name + "_" + kind + "_" + guid] = bool(guid) and bool(collection["spriteDefinitions"])
                    entry = collections.setdefault(guid, {
                        "guid": guid, "name": collection["spriteCollectionName"],
                        "spriteCount": len(collection["spriteDefinitions"]), "libraries": [],
                        "guidPrefabRegistered": ("assets/resourcesbundle/tk2d/tk2d_" + guid + ".prefab")
                        in environment.container,
                    })
                    if kind not in entry["libraries"]:
                        entry["libraries"].append(kind)
            checks[name + "_" + kind + "_frames"] = frame_count > 0
        players.append({"prefab": name, "collections": list(collections.values())})
    return {
        "issue": 637, "scope": "READ_ONLY_SERIALIZED_RESOURCES", "nativeExecuted": False,
        "window": "NOT_USED", "players": players, "checks": checks,
        "failures": sum(not value for value in checks.values()),
        "limits": "Verifies prefab body and alternate-library collection bindings; no Unity render, Harmony, network, timing or pixel acceptance.",
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--output-directory", type=Path, required=True)
    arguments = parser.parse_args()
    output = arguments.output_directory.resolve()
    output.relative_to(Path(os.environ["TEMP"]).resolve())
    output.mkdir(exist_ok=False)
    report = inspect(arguments.assets.resolve(strict=True))
    (output / "result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("DOWNWELL_RESOURCES checks={} failures={}".format(len(report["checks"]), report["failures"]))
    return 1 if report["failures"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
