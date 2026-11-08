"""Read-only: does fs_pilot carry an EndTimesNebulaController / NebulaRegisterer?

The client's Past background is flat white haze while the host shows a deep purple
nebula.  `EndTimesNebulaController` renders to its own RenderTexture through a
dedicated camera and feeds it to shaders via `Shader.SetGlobalTexture`; the
PastScene `World` frame only carries a bool, so nothing about the nebula itself is
transported.  Before deciding whether that path can be implemented at all we need
to know whether the *scene itself* ships the controller.

Usage:
    python -I -B -X utf8 tools/inspect_past_nebula_assets.py --scene fs_pilot
"""

import argparse
import json
import os
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr

WANTED = ("EndTimesNebulaController", "NebulaRegisterer")


def script_name(reader):
    try:
        return reader.read().m_Name
    except Exception:
        return "?"


def resolve(reader, value):
    return PPtr(**value, assetsfile=reader.assets_file).deref()


def scan(path):
    env = UnityPy.load(str(path))
    hits = []
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        try:
            mb = obj.read()
        except Exception:
            continue
        name = script_name(mb.m_Script)
        if name not in WANTED:
            continue
        go = None
        try:
            go = mb.m_GameObject.deref().read()
        except Exception:
            pass
        hits.append({
            "kind": name,
            "asset": os.path.basename(str(path)),
            "pathId": obj.path_id,
            "gameObject": getattr(go, "m_Name", None),
            "active": getattr(go, "m_IsActive", None),
        })
    return hits


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--scene", default="fs_pilot")
    ap.add_argument("--root", default=r"G:\SteamLibrary\steamapps\common\Enter the Gungeon")
    args = ap.parse_args()

    root = Path(args.root)
    candidates = list(root.glob("EtG_Data/StreamingAssets/**/*"))
    candidates += list(root.glob("EtG_Data/*"))
    # UnityPy opens bundles and serialized files alike; try everything that is a file
    # and let the loader sort it out.
    found = []
    scanned = 0
    for path in candidates:
        if not path.is_file():
            continue
        if path.suffix.lower() not in (".unity3d", ".bundle", ".assets", ".bytes", ".ress", ""):
            continue
        try:
            hits = scan(path)
        except Exception:
            continue
        scanned += 1
        if hits:
            found.extend(hits)

    print(json.dumps({
        "scene": args.scene,
        "scannedFiles": scanned,
        "hits": found,
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
