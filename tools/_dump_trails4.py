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
by = {(r.assets_file.name, r.path_id): r for r in env.objects}

TRAILS = {
    "AK47_L1": 2601443348831736561,
    "AK47_L2": -8342898541773356163,
    "DesertEagle_L1": 8984951209453628485,
    "DesertEagle_L2": -5995237320747175550,
    "Shotgun_L2": 4777331060700458978,
    "Uzi_L1": -3430652217735773962,
    "Uzi_L2": -3682543121837807285,
    "Kali_L3": -4318625088673336249,
}

def summarize(reader):
    o = reader.read()
    out = {"name": o.m_Name, "components": [], "children": []}
    for c in o.m_Component:
        cr = c.component.deref()
        rec = {"type": cr.type.name}
        if cr.type.name == "MonoBehaviour":
            rec["script"] = c.component.read().m_Script.read().m_ClassName
        if cr.type.name == "Transform":
            t = c.component.read()
            rec["localPos"] = [t.m_LocalPosition.x, t.m_LocalPosition.y, t.m_LocalPosition.z]
            for ch in t.m_Children:
                go = ch.read().m_GameObject.deref()
                out["children"].append(summarize(go))
        if cr.type.name == "TrailRenderer":
            d = cr.read_typetree()
            p = d["m_Parameters"]
            rec["time"] = d["m_Time"]
            rec["sortingLayerName"] = d.get("m_SortingLayerName")
            rec["sortingLayerID"] = d.get("m_SortingLayerID")
            rec["sortingOrder"] = d.get("m_SortingOrder")
            rec["material"] = [m["m_PathID"] for m in d["m_Materials"]]
            rec["minVertexDistance"] = d.get("m_MinVertexDistance")
            rec["widthCurve"] = [(k["time"], k["value"]) for k in p["widthCurve"]["m_Curve"]]
            g = p["colorGradient"]
            rec["numColorKeys"] = g["m_NumColorKeys"]
            rec["numAlphaKeys"] = g["m_NumAlphaKeys"]
            rec["colors"] = [[round(g["key%d" % i][x], 3) for x in "rgba"] for i in range(5)]
            rec["ctimes"] = [g["ctime%d" % i] for i in range(5)]
            rec["atimes"] = [g["atime%d" % i] for i in range(5)]
            rec["alignment"] = p.get("alignment")
            rec["textureMode"] = p.get("textureMode")
            rec["autodestruct"] = d.get("m_Autodestruct")
            rec["emit"] = d.get("m_Enabled")
        out["components"].append(rec)
    return out

for label, pid in TRAILS.items():
    for (fn, p), r in by.items():
        if p == pid and r.type.name == "GameObject":
            print("###", label, pid)
            print(json.dumps(summarize(r), indent=1))
