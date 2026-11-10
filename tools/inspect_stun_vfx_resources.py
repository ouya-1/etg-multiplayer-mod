"""Read Boxing Glove, Gun Nut and the authored stun ring without native execution."""

import argparse
import json
from pathlib import Path


def inspect(assets):
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    environment = UnityPy.load(str(assets / "brave_resources_001"),
                               str(assets / "shared_auto_001"), str(assets / "enemies_base_001"))
    database = environment.container["assets/resourcesbundle/pickupobjectdatabase.asset"].deref()
    gun = PPtr(**database.read_typetree()["Objects"][539], assetsfile=database.assets_file).deref()
    gun_fields = gun.read_typetree()
    gun_root = PPtr(**gun_fields["m_GameObject"], assetsfile=gun.assets_file).deref()
    charge = gun_fields["singleModule"]["chargeProjectiles"][0]
    projectile = PPtr(**charge["Projectile"], assetsfile=gun.assets_file).deref()
    projectile_fields = projectile.read_typetree()
    target = next(reader for reader in environment.objects
                  if reader.type.name == "GameObject" and reader.path_id == -1701779777761280463)
    target_components = {}
    for entry in target.read().m_Component:
        reader = entry.component.deref()
        if reader.type.name == "MonoBehaviour":
            name = reader.read().m_Script.read().m_ClassName
            if name in ("AIActor", "HealthHaver"):
                target_components[name] = reader
    actor = target_components["AIActor"].read_typetree()
    health = target_components["HealthHaver"].read_typetree()
    ring = environment.container["assets/resourcesbundle/global vfx/vfx_stun.prefab"].deref()
    components = []
    for entry in ring.read().m_Component:
        reader = entry.component.deref()
        name = reader.type.name
        if name == "MonoBehaviour":
            name = reader.read().m_Script.read().m_ClassName
            if name == "tk2dSpriteAnimator":
                animator = reader.read_typetree()
                library = PPtr(**animator["library"], assetsfile=reader.assets_file).deref().read_typetree()
                clip = library["clips"][animator["defaultClipId"]]
        components.append(name)
    checks = {
        "gun539": gun_fields["PickupObjectId"] == 539 and gun_root.read().m_Name == "Boxing_Glove_Gun",
        "unchargedEntry": charge["ChargeTime"] == 0 and projectile.path_id == 178515048267628902,
        "actualStunFlag": projectile_fields["AppliesStun"] == 1,
        "nativeChanceAndDuration": abs(projectile_fields["StunApplyChance"] - 0.3) < 0.000001
        and projectile_fields["AppliedStunDuration"] == 3,
        "survivingTargetDamage": projectile_fields["baseData"]["damage"] == 12
        and health["maximumHealth"] == 100,
        "ordinaryGunNut": target.read().m_Name == "GunNut"
        and actor["EnemyGuid"] == "ec8ea75b557d4e7b8ceeaacdf6f8238c" and health["bossHealthBar"] == 0,
        "targetNoConfiguredEffectImmunity": actor["ImmuneToAllEffects"] == 0
        and not actor["EffectResistances"] and health["usesInvulnerabilityPeriod"] == 0,
        "authoredRing": ring.read().m_Name == "VFX_Stun" and ring.path_id == 316616665299679074,
        "presentationOnlyComponents": sorted(components) == sorted(
            ["Transform", "MeshRenderer", "MeshFilter", "tk2dSprite", "tk2dSpriteAnimator"]),
        "authoredLoop": clip["name"] == "stun" and len(clip["frames"]) == 3
        and clip["fps"] == 10 and clip["wrapMode"] == 0 and animator["playAutomatically"] == 1,
    }
    return {
        "issue": 456,
        "native": False,
        "window": "NOT_USED",
        "gun": {"id": 539, "name": gun_root.read().m_Name, "component": gun.path_id,
                "projectile": projectile.path_id, "chargeTime": charge["ChargeTime"],
                "chance": projectile_fields["StunApplyChance"],
                "duration": projectile_fields["AppliedStunDuration"],
                "damage": projectile_fields["baseData"]["damage"]},
        "target": {"name": target.read().m_Name, "guid": actor["EnemyGuid"],
                   "maximumHealth": health["maximumHealth"], "root": target.path_id},
        "ring": {"name": ring.read().m_Name, "resource": ring.path_id, "components": components,
                 "clip": clip["name"], "frames": len(clip["frames"]), "fps": clip["fps"],
                 "wrapMode": clip["wrapMode"], "autoplay": animator["playAutomatically"]},
        "checks": checks,
        "checksFailed": sum(not passed for passed in checks.values()),
        "boundary": "SERIALIZED_RESOURCES_ONLY_NO_GAME_METHODS_OR_NATIVE_STUN_TRIGGER",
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
