import os
import glob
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
targets = {2601443348831736561, -8342898541773356163, -4318625088673336249, 8984951209453628485,
           -5995237320747175550, 4777331060700458978, -3430652217735773962, -3682543121837807285}
for r in env.objects:
    if r.path_id in targets:
        try:
            o = r.read()
            nm = getattr(o, "m_Name", "")
        except Exception as e:
            nm = "?" + str(e)
        print(r.assets_file.name, r.type.name, r.path_id, nm)
