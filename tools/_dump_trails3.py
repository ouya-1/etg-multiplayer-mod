import os
import glob
import json
import UnityPy

ASSET_DIR = r"G:/SteamLibrary/steamapps/common/Enter the Gungeon/EtG_Data/StreamingAssets/Assets"
paths = []
for name in os.listdir(ASSET_DIR):
    full = os.path.join(ASSET_DIR, name)
    if os.path.isfile(full):
        paths.append(full)
    elif os.path.isdir(full):
        paths.extend(p for p in glob.glob(os.path.join(full, "**", "*"), recursive=True) if os.path.isfile(p))

env = UnityPy.load(*paths)
by_key = {}
for r in env.objects:
    by_key[(r.assets_file.name, r.path_id)] = r

TARGETS = [2601443348831736561, -8342898541773356163, -4318625088673336249, 8984951209453628485,
           -5995237320747175550, 4777331060700458978, -3430652217735773962, -3682543121837807285]

def dump_gameobject(reader, depth=0):
    o = reader.read()
    out = {"_file": reader.assets_file.name, "pathId": reader.path_id, "name": o.m_Name,
           "components": [], "children": []}
    for c in o.m_Component:
        comp = c.component
        cr = comp.deref()
        rec = {"type": cr.type.name, "pathId": cr.path_id}
        if cr.type.name == "TrailRenderer":
            rec["data"] = cr.read_typetree()
        if cr.type.name == "Transform":
            t = comp.read()
            rec["localPos"] = {"x": t.m_LocalPosition.x, "y": t.m_LocalPosition.y, "z": t.m_LocalPosition.z}
            rec["localRot"] = {"x": t.m_LocalRotation.x, "y": t.m_LocalRotation.y,
                               "z": t.m_LocalRotation.z, "w": t.m_LocalRotation.w}
            rec["localScale"] = {"x": t.m_LocalScale.x, "y": t.m_LocalScale.y, "z": t.m_LocalScale.z}
            for child in t.m_Children:
                go = child.read().m_GameObject.deref()
                rec.setdefault("childNames", []).append(go.read().m_Name)
                out["children"].append(dump_gameobject(go, depth + 1))
        out["components"].append(rec)
    return out

for pid in TARGETS:
    for (fn, p), r in by_key.items():
        if p == pid and r.type.name == "GameObject":
            print("=== ", r.read().m_Name, pid, " ===")
            print(json.dumps(dump_gameobject(r), indent=2, default=str))
