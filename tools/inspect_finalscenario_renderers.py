"""Read-only: list the renderers fs_pilot ships, to name the background object.

The client's Past background is flat white while the host shows a deep purple
starfield.  w29 proved the Pixelator switches are identical on both peers, and the
nebula-controller theory was refuted, so the next question is simply: what does the
scene itself contain, and what is the background called?

Usage:
    python -I -B -X utf8 tools/inspect_finalscenario_renderers.py --bundle finalscenario_pilot
"""

import argparse
import json
import os
from pathlib import Path

import UnityPy


def read_name(obj, attr):
    try:
        return getattr(obj.read(), attr)
    except Exception:
        return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--bundle", default="finalscenario_pilot")
    ap.add_argument("--root", default=r"G:\SteamLibrary\steamapps\common\Enter the Gungeon")
    ap.add_argument("--limit", type=int, default=200)
    args = ap.parse_args()

    path = Path(args.root) / "EtG_Data/StreamingAssets/Assets/dungeons" / args.bundle
    if not path.exists():
        raise SystemExit("BUNDLE_MISSING " + str(path))

    env = UnityPy.load(str(path))
    game_objects = {}
    renderers = []

    for obj in env.objects:
        if obj.type.name == "GameObject":
            name = read_name(obj, "m_Name")
            if name is None:
                continue
            game_objects[obj.path_id] = name
        elif obj.type.name in ("MeshRenderer", "SpriteRenderer", "ParticleSystemRenderer"):
            try:
                r = obj.read()
            except Exception:
                continue
            go = None
            try:
                go = r.m_GameObject.deref().read()
            except Exception:
                pass
            renderers.append({
                "type": obj.type.name,
                "gameObject": getattr(go, "m_Name", None),
                "enabled": getattr(r, "m_Enabled", None),
                "sortingLayer": getattr(r, "m_SortingLayer", None),
                "sortingOrder": getattr(r, "m_SortingOrder", None),
            })

    renderers.sort(key=lambda x: (x["type"], str(x["gameObject"])))
    print(json.dumps({
        "bundle": args.bundle,
        "gameObjects": len(game_objects),
        "renderers": len(renderers),
        "sample": renderers[: args.limit],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
