import argparse
import json
import sys
from pathlib import Path


def inspect(assets):
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    environment = UnityPy.load(str(assets / "enemies_base_001"), str(assets / "shared_auto_001"))
    rows = {}
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        root = reader.read()
        if root.m_Name not in ("HighPriest", "BulletShark", "BabyShelleton", "GatlingGull"):
            continue
        components = {}
        for entry in root.m_Component:
            component = entry.component.deref()
            if component.type.name == "MonoBehaviour":
                name = component.read().m_Script.read().m_ClassName
                components[name] = component
        row = {"guid": components["AIActor"].read_typetree()["EnemyGuid"]}
        if root.m_Name == "HighPriest":
            speculator = components["BehaviorSpeculator"].read_typetree()
            state = dict(zip(speculator["_serializedStateKeys"], speculator["_serializedStateValues"]))
            row["dash"] = [behavior for behavior in json.loads(state["AttackBehaviors"])
                           if behavior.get("$type") == "DashBehavior"]
        if root.m_Name in ("BulletShark", "BabyShelleton"):
            bank = components["AIBulletBank"].read_typetree()
            row["bullets"] = [{key: bullet[key] for key in (
                "Name", "PlayAudio", "AudioSwitch", "AudioEvent")} for bullet in bank["Bullets"]]
        if root.m_Name == "GatlingGull":
            animator = components["tk2dSpriteAnimator"]
            library = PPtr(**animator.read_typetree()["library"], assetsfile=animator.assets_file).deref()
            row["intro_audio"] = [(clip["name"], index, frame["eventAudio"])
                                 for clip in library.read_typetree()["clips"]
                                 if clip["name"] in ("fly", "pick_up", "fly_pick_up", "land_feathered",
                                                     "awaken_feathered", "awaken_plucked")
                                 for index, frame in enumerate(clip["frames"])
                                 if frame["triggerEvent"] and frame["eventAudio"]]
        rows[root.m_Name] = row
    checks = {
        "priest-guid": rows["HighPriest"]["guid"] == "6c43fddfd401456c916089fdd1c99b1c",
        "priest-authored-dash-enabled": len(rows["HighPriest"]["dash"]) == 1
        and rows["HighPriest"]["dash"][0]["enableShadowTrail"] is True,
        "shark-default-audio-enabled": rows["BulletShark"]["bullets"][0] == {
            "Name": "default", "PlayAudio": 1, "AudioSwitch": "EarthwormGun",
            "AudioEvent": "Play_WPN_Gun_Shot_01"},
        "shark-tell-does-not-post": rows["BulletShark"]["bullets"][1]["PlayAudio"] == 0,
        "baby-shelleton-default-audio-enabled": rows["BabyShelleton"]["bullets"][0] == {
            "Name": "default", "PlayAudio": 1, "AudioSwitch": "TinyPew",
            "AudioEvent": "Play_WPN_Gun_Shot_01"},
        "gull-local-voice-must-remain": rows["GatlingGull"]["intro_audio"] == [
            ("awaken_plucked", 14, "PLAY_ANM_gull_intro_01")],
    }
    print(json.dumps({"readOnly": True, "nativeExecuted": False, "unityPy": UnityPy.__version__,
                      "resources": rows, "checks": checks}, ensure_ascii=False, indent=2))
    return 0 if all(checks.values()) else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--unitypy-site", type=Path)
    options = parser.parse_args()
    if options.unitypy_site:
        sys.path.insert(0, str(options.unitypy_site))
    sys.exit(inspect(options.assets))
