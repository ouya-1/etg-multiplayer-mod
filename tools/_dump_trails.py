"""Dump the actual combat eye-trail GameObjects' full component tree (read-only)."""
import os
import glob
import json
import UnityPy

ASSET_DIR = r"G:/SteamLibrary/steamapps/common/Enter the Gungeon/EtG_Data/StreamingAssets/Assets"

def paths():
    out = []
    for name in os.listdir(ASSET_DIR):
        full = os.path.join(ASSET_DIR, name)
        if os.path.isfile(full):
            out.append(full)
        elif os.path.isdir(full):
            out.extend(p for p in glob.glob(os.path.join(full, "**", "*"), recursive=True) if os.path.isfile(p))
    return out

TARGETS = {
    ("CAB-42ab63df5f6567654c12f066d52a9200", 2601443348831736561),
    ("CAB-42ab63df5f6567654c12f066d52a9200", -8342898541773356163),
    ("CAB-42ab63df5f6567654c12f066d52a9200", -4318625088673336249),
    ("CAB-42ab63df5f6567654c12f066d52a9200", 8984951209453628485),
    ("CAB-42ab63df5f6567654c12f066d52a9200", -5995237320747175550),
    ("CAB-42ab63df5f6567654c12f066d52a9200", 4777331060700458978),
    ("CAB-42ab63df5f6567654c12f066d52a9200", -3430652217735773962),
    ("CAB-42ab63df5f6567654c12f066d52a9200", -3682543121837807285),
}

def main():
    env = UnityPy.load(*paths())
    found = {}
    for reader in env.objects:
        key = (reader.assets_file.name, reader.path_id)
        if key in TARGETS:
            obj = reader.read()
            entry = {"type": reader.type.name, "pathId": reader.path_id, "name": obj.m_Name}
            if reader.type.name == "GameObject":
                entry["components"] = [{"type": c.component.deref().type.name,
                                        "pathId": c.component.path_id} for c in obj.m_Component]
            found[str(key)] = entry
    print(json.dumps(found, indent=2))

if __name__ == "__main__":
    main()
