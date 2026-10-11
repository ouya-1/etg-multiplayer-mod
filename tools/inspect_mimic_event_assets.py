"""Read only the audited Mimic owners and their named VFX resources."""
import argparse
import hashlib
import json
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr
from inspect_meduzi_muzzle_assets import describe


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--longitudinal", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("assets", nargs="+", type=Path)
    args = parser.parse_args()
    if args.out.exists():
        raise ValueError("Fresh evidence only")
    chains = json.loads(args.longitudinal.read_text(encoding="utf-8"))["chains"]
    targets = {int(c["resourcePath"][0]["to"].rsplit(":", 1)[1]) for c in chains}
    environment = UnityPy.load(*(str(p) for p in args.assets))
    owners = []
    for reader in environment.objects:
        if reader.type.name != "GameObject" or reader.path_id not in targets:
            continue
        go = reader.read()
        owner = {"name": go.m_Name, "file": reader.assets_file.name,
                 "pathId": reader.path_id, "vfx": []}
        for entry in go.m_Component:
            component = entry.component.deref()
            if component.type.name != "MonoBehaviour":
                continue
            script = component.read().m_Script.read().m_ClassName
            if script not in ("AIActor", "AIAnimator"):
                continue
            data = component.read_typetree()
            if script == "AIActor":
                owner["guid"] = data.get("EnemyGuid")
                continue
            for pool in data.get("OtherVFX", []):
                effects = []
                for group in pool["vfxPool"].get("effects", []):
                    for effect in group.get("effects", []):
                        pointer = PPtr(**effect["effect"], assetsfile=component.assets_file)
                        if pointer.path_id:
                            effects.append({"configuration": effect, "resource": describe(pointer.deref())})
                owner["vfx"].append({"name": pool["name"], "type": pool["vfxPool"]["type"],
                                     "groups": len(pool["vfxPool"].get("effects", [])), "effects": effects})
        owners.append(owner)
    if len(owners) != len(targets):
        raise ValueError("Not every audited owner was resolved")
    inputs = args.assets + [args.longitudinal, Path(__file__)]
    result = {"readOnly": True, "nativeUnityExecution": False, "unityPy": UnityPy.__version__,
              "inputs": [{"path": str(p.resolve()), "sha256": hashlib.file_digest(p.open("rb"), "sha256").hexdigest()}
                         for p in inputs], "owners": owners}
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(result, indent=2), encoding="utf-8")
    for owner in owners:
        print(json.dumps({"name": owner["name"], "guid": owner.get("guid"),
                          "vfx": [{"name": p["name"], "groups": p["groups"],
                                   "effects": [e["resource"]["name"] for e in p["effects"]]} for p in owner["vfx"]]}))


if __name__ == "__main__":
    main()
