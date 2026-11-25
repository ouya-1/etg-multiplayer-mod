import argparse
import json
from pathlib import Path
import site
import sys

sys.path.append(site.getusersitepackages())
import UnityPy


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--game-root", type=Path, required=True)
    arguments = parser.parse_args()
    assets = arguments.game_root / "EtG_Data" / "StreamingAssets" / "Assets"
    environment = UnityPy.load(str(assets / "enemies_base_001"), str(assets / "shared_auto_001"))
    rows = []
    for reader in environment.objects:
        if reader.type.name != "GameObject":
            continue
        actor = reader.read()
        if actor.m_Name not in ("Met", "LeadMaiden", "GunNut_Spectre"):
            continue
        guid = None
        events = []
        for actor_entry in actor.m_Component:
            actor_part = actor_entry.component.read()
            if not hasattr(actor_part, "m_Script") or not actor_part.m_Script.path_id:
                continue
            actor_kind = actor_part.m_Script.read().m_ClassName
            if actor_kind == "AIActor":
                guid = actor_entry.component.read_typetree()["EnemyGuid"]
            if actor_kind == "tk2dSpriteAnimator":
                for actor_clip in actor_part.library.read().clips:
                    for frame_index, frame in enumerate(actor_clip.frames):
                        if frame.eventVfx:
                            events.append({"clip": actor_clip.name, "frame": frame_index, "vfx": frame.eventVfx})
        for entry in actor.m_Component:
            component = entry.component.read()
            if not hasattr(component, "m_Script") or not component.m_Script.path_id:
                continue
            if component.m_Script.read().m_ClassName != "AIAnimator":
                continue
            animator_tree = entry.component.read_typetree()
            for pool in animator_tree["OtherVFX"]:
                for group in pool["vfxPool"]["effects"]:
                    for effect in group["effects"]:
                        prefab = reader.assets_file.objects[effect["effect"]["m_PathID"]].read()
                        row = {
                            "actor": actor.m_Name,
                            "guid": guid,
                            "event": pool["name"],
                            "prefab": prefab.m_Name,
                            "persistsOnDeath": effect["persistsOnDeath"],
                            "forceKillVfxOnPreDeath": animator_tree["ForceKillVfxOnPreDeath"],
                            "birthEvents": [event for event in events if event["vfx"] == pool["name"]],
                        }
                        for prefab_entry in prefab.m_Component:
                            part = prefab_entry.component.read()
                            if not hasattr(part, "m_Script") or not part.m_Script.path_id:
                                continue
                            kind = part.m_Script.read().m_ClassName
                            tree = prefab_entry.component.read_typetree()
                            if kind == "SpriteAnimatorKiller":
                                row["killer"] = {key: tree[key] for key in (
                                    "m_Enabled", "onlyDisable", "delayDestructionTime", "fadeTime"
                                )}
                            if kind == "tk2dSpriteAnimator":
                                library = part.library.read()
                                clip = library.clips[tree["defaultClipId"]]
                                row["animation"] = {
                                    "name": clip.name,
                                    "wrapMode": clip.wrapMode,
                                    "frames": len(clip.frames),
                                    "fps": clip.fps,
                                    "playAutomatically": tree["playAutomatically"],
                                }
                        rows.append(row)
    expected = {("Met", "fire_vfx"), ("LeadMaiden", "attack"), ("LeadMaiden", "move_vfx")}
    expected.update(("GunNut_Spectre", "slam_" + direction) for direction in ("north", "east", "south", "west"))
    assert {(row["actor"], row["event"]) for row in rows} == expected, rows
    for row in rows:
        assert row["persistsOnDeath"] == 0
        assert row["killer"]["m_Enabled"] == 1 and row["killer"]["onlyDisable"] == 0
        assert row["animation"]["playAutomatically"] == 1
        if (row["actor"], row["event"]) in (("Met", "fire_vfx"), ("LeadMaiden", "move_vfx")):
            assert row["animation"]["wrapMode"] == 2
            assert row["forceKillVfxOnPreDeath"] == 0
        if row["actor"] == "GunNut_Spectre":
            assert row["guid"] == "383175a55879441d90933b5c4e60cf6f"
            assert row["prefab"] == "VFX_Gunnut_Spectre_Muzzleflash"
            assert row["forceKillVfxOnPreDeath"] == 1
            assert row["animation"]["wrapMode"] == 2
            assert row["animation"]["frames"] == 16 and row["animation"]["fps"] == 15
            assert len(row["birthEvents"]) == 1 and row["birthEvents"][0]["frame"] == 6
    print(json.dumps({"readOnly": True, "gameExecution": False, "rows": rows}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
