import argparse
import json
from pathlib import Path
import sys
import xml.etree.ElementTree as ElementTree


def inspect(assets):
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    environment = UnityPy.load(*(str(assets / name) for name in (
        "enemies_base_001", "shared_auto_001", "shared_auto_002",
    )))

    def components(reader):
        result = {}
        for entry in reader.read().m_Component:
            component = entry.component.deref()
            name = component.type.name
            if name == "MonoBehaviour":
                name = component.read().m_Script.read().m_ClassName
            result[name] = component
        return result

    root = environment.container["assets/data/enemies/bulletmanmagic.prefab"].deref()
    root_components = components(root)
    actor = root_components["AIActor"].read_typetree()
    speculator = root_components["BehaviorSpeculator"].read_typetree()
    state = dict(zip(speculator["_serializedStateKeys"], speculator["_serializedStateValues"]))
    attack = json.loads(state["AttackBehaviors"])[0]["AttackBehaviors"][0]["Behavior"]
    bank = root_components["AIBulletBank"]
    entry = next(bullet for bullet in bank.read_typetree()["Bullets"] if bullet["Name"] == "astral")
    parent = PPtr(**entry["BulletObject"], assetsfile=bank.assets_file).deref()
    projectile = components(parent)["Projectile"]
    fields = projectile.read_typetree()
    impact = fields["hitEffects"]
    pop = PPtr(**impact["overrideMidairDeathVFX"], assetsfile=projectile.assets_file).deref()
    animator = components(pop)["tk2dSpriteAnimator"]
    animation = animator.read_typetree()
    library = PPtr(**animation["library"], assetsfile=animator.assets_file).deref()
    clip = library.read_typetree()["clips"][animation["defaultClipId"]]
    frame_audio = [(index, frame["eventAudio"]) for index, frame in enumerate(clip["frames"])
                   if frame["triggerEvent"] and frame["eventAudio"]]
    soundbanks = assets.parent / "Audio/GeneratedSoundBanks/Windows/SoundbanksInfo.xml"
    names = {"Play_BOSS_lichC_zap_01", "Play_WPN_wandbundle_shot_01"}
    events = {event.attrib["Name"]: event.attrib for event in ElementTree.parse(soundbanks).iter("Event")
              if event.attrib.get("Name") in names}
    checks = {
        "normal-magic-enemy": actor["EnemyGuid"] == "43426a2e39584871b287ac31df04b544",
        "normal-astral2-producer": attack["$type"] == "RemoteShootBehavior"
        and attack["remoteBulletScript"]["scriptTypeName"] == "BulletManMagicAstral2"
        and attack["Multifire"] is False,
        "bank-does-not-invent-shot-audio": entry["PlayAudio"] == 0 and entry["OverrideProjectile"] == 0,
        "parent-original-zap": fields["onDestroyEventName"] == "Play_BOSS_lichC_zap_01",
        "parent-not-death-vfx-bit": impact["HasProjectileDeathVFX"] == 0 and impact["alwaysUseMidair"] == 1,
        "separate-pop-prefab": pop.read().m_Name == "VFX_Magic_Bullet_Astral_Pop",
        "separate-pop-frame-audio": frame_audio == [(1, "Play_WPN_wandbundle_shot_01")],
        "pop-animation-unchanged": clip["name"] == "magic_bullet_astral_pop"
        and clip["fps"] == 12 and len(clip["frames"]) == 8,
        "installed-zap-event": events["Play_BOSS_lichC_zap_01"]["Id"] == "2605037387",
        "installed-pop-event-differs": events["Play_WPN_wandbundle_shot_01"]["Id"] == "3365376391",
    }
    report = {
        "issue": 672, "readOnly": True, "nativeUnityExecution": False,
        "unityPy": UnityPy.__version__, "checks": checks,
        "failures": sum(not value for value in checks.values()),
        "resources": {
            "enemy": root.read().m_Name, "guid": actor["EnemyGuid"],
            "script": attack["remoteBulletScript"]["scriptTypeName"],
            "parent": parent.read().m_Name, "event": fields["onDestroyEventName"],
            "pop": pop.read().m_Name, "popAudio": frame_audio, "installedEvents": events,
        },
        "limits": "Serialized resources and registrations only; no Wwise voice, audibility, network, or native execution.",
    }
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 1 if report["failures"] else 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--unitypy-site", type=Path, required=True)
    arguments = parser.parse_args()
    sys.path.insert(0, str(arguments.unitypy_site))
    sys.exit(inspect(arguments.assets))
