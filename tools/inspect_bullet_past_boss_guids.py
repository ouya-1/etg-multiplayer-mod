"""Resolve the enemy GUIDs carried by the Bullet Past boss prefabs, read-only.

#622 的 `fs_bullet` 夹具需要 `BossFinalBullet_Agunim` / `BossFinalBullet_Gunon` 的
`AIActor.EnemyGuid`。`docs/current/boss-asset-table-20261025.md` 的 #100/#113/#114 一直标
「UNVERIFIED（缺 guid）」，本工具直接从资源里把它读出来，不猜、不用注释里的值。

判据：GUID 只认 `EncounterTrackable.m_EncounterGuid`（`AIActor.EnemyGuid`
在运行时就是它）。找不到就如实报 missing，不填占位值。
"""

import argparse
import json
from pathlib import Path

import UnityPy

TARGETS = {
    "BossFinalBullet_Agunim": "Agunim",
    "BossFinalBullet_Gunon": "Gunon",
}


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "MissingScript"


def read_guid(reader):
    """Return (guid, field) for a MonoBehaviour reader, or None.

    `EncounterTrackable` serializes the value as `m_encounterGuid` (lower-case `e`;
    `ProxyEncounterGuid` is the separate proxy field). Verified against the shipped
    typetree — guessing `m_EncounterGuid` yields a silent miss.
    """
    try:
        tree = reader.read_typetree()
    except Exception:
        return None
    for key in ("m_encounterGuid", "ProxyEncounterGuid"):
        value = tree.get(key)
        if isinstance(value, str) and len(value) == 32:
            return value, key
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
                 "encounterGuid": None, "guidSource": None, "scripts": []}
        for component in go.m_Component:
            try:
                target = component.component
                kind = script_name(target)
            except Exception:
                continue
            entry["scripts"].append(kind)
            if entry["encounterGuid"] is not None:
                continue
            found = read_guid(target)
            if found:
                entry["encounterGuid"], entry["guidSource"] = found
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
        found.update(scan(bundle, TARGETS))
    report = {"targets": TARGETS, "resolved": found}
    text = json.dumps(report, ensure_ascii=False, indent=2)
    if options.out:
        options.out.write_text(text, encoding="utf-8")
    print(text)


if __name__ == "__main__":
    main()
