"""Resolve the enemy GUIDs carried by the Bullet Past boss prefabs, read-only.

#622 的 `fs_bullet` 夹具需要 `BossFinalBullet_Agunim` / `BossFinalBullet_Gunon` 的
`AIActor.EnemyGuid`。`docs/current/boss-asset-table-20261025.md` 的 #100/#113/#114 一直标
「UNVERIFIED（缺 guid）」，本工具直接从资源里把它读出来，不猜、不用注释里的值。

**判据只认 `AIActor.EnemyGuid`。** 夹具在运行时按 `actor.EnemyGuid` 精确匹配
（`tests/RealPlayBossPastFixture.cs:24`），两者必须是同一个字段。
`EncounterTrackable.m_encounterGuid` 是**图鉴 GUID，与它不同值**——
本工具初版就误用了那个，产出的值在原生窗口里被
`INVALID(fixture:past-boss-not-found)` 直接证伪（见
`docs/current/evidence-614-622/bullet-past-w1-20261108.md`）。别再混用。
"""

import argparse
import json
from pathlib import Path

import UnityPy

TARGETS = {
    "BossFinalBullet_Agunim": "Agunim",
    "BossFinalBullet_Gunon": "Gunon",
}
# 对照组：Pilot Past 的 boss，其 EnemyGuid 已由现役夹具验证过。
CONTROL = "BossFinalRogue"
CONTROL_GUID = "b98b10fca77d469e80fb45f3c5badec5"


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def read_enemy_guid(reader):
    """Return (enemyGuid, field) for an AIActor reader, or None."""
    try:
        tree = reader.read_typetree()
    except Exception:
        return None
    value = tree.get("EnemyGuid")
    if isinstance(value, str) and len(value) == 32:
        return value, "EnemyGuid"
    return None


def scan(bundle_path, wanted):
    env = UnityPy.load(str(bundle_path))
    results = {}
    for obj in env.objects:
        if obj.type.name != "GameObject":
            continue
        try:
            go = obj.read()
        except Exception:
            continue
        name = getattr(go, "m_Name", "") or ""
        if name not in wanted:
            continue
        entry = {"asset": bundle_path.name, "pathId": obj.path_id, "name": name,
                 "enemyGuid": None, "guidSource": None, "scripts": []}
        for component in go.m_Component:
            try:
                target = component.component
                kind = script_name(target)
            except Exception:
                continue
            entry["scripts"].append(kind)
            if entry["enemyGuid"] is not None:
                continue
            found = read_enemy_guid(target)
            if found:
                entry["enemyGuid"], entry["guidSource"] = found
        results[name] = entry
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", default=r"G:\SteamLibrary\steamapps\common\Enter the Gungeon")
    parser.add_argument("--out", type=Path)
    options = parser.parse_args()
    assets = Path(options.game) / "EtG_Data" / "StreamingAssets" / "Assets"
    found = {}
    for bundle in sorted(assets.iterdir()):
        if not bundle.is_file():
            continue
        found.update(scan(bundle, dict(TARGETS, **{CONTROL: "control"})))
    report = {"targets": TARGETS, "resolved": found}
    control = found.get(CONTROL)
    report["control"] = {
        "name": CONTROL,
        "expected": CONTROL_GUID,
        "actual": control["enemyGuid"] if control else None,
        "matches": bool(control) and control["enemyGuid"] == CONTROL_GUID,
    }
    text = json.dumps(report, ensure_ascii=False, indent=2)
    if options.out:
        options.out.write_text(text, encoding="utf-8")
    print(text)


if __name__ == "__main__":
    main()
