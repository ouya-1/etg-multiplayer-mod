"""只读：列出指定 GUID 的 prefab 上有哪些行为/控制器，用于核对 0xD4 适配器绑定。

不启动 Unity、不提取纹理、不改任何资源；只读序列化 metadata。
"""
import argparse
import hashlib
import json
import sys
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("--site", required=True)
parser.add_argument("--out", required=True)
parser.add_argument("--guid", action="append", required=True)
parser.add_argument("assets", nargs="+")
args = parser.parse_args()
sys.path.insert(0, str(Path(args.site).resolve(strict=True)))
import UnityPy

paths = [Path(x).resolve(strict=True) for x in args.assets]
out = Path(args.out)
if out.exists():
    raise ValueError("Fresh output required")


def script_name(reader):
    if reader.type.name != "MonoBehaviour":
        return reader.type.name
    pointer = reader.read().m_Script
    return pointer.read().m_ClassName if pointer.path_id else "<missing>"


def members(obj, limit=64):
    """behaviorSpeculator 一类容器上的列表字段名与长度（不解析元素内部）。"""
    try:
        return sorted(k for k in obj.read_typetree().keys() if not k.startswith("m_"))[:limit]
    except Exception:
        return []

record = {"status": "blocked", "readOnly": True, "productAcceptance": False,
          "scriptSha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
          "inputs": [{"path": str(p), "bytes": p.stat().st_size,
                      "sha256": hashlib.sha256(p.read_bytes()).hexdigest()} for p in paths]}
try:
    wanted = set(args.guid)
    env = UnityPy.load(*(str(p) for p in paths))
    found = {}
    for reader in env.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        guid = None
        names = []
        for entry in go.m_Component:
            component = entry.component.deref()
            name = script_name(component)
            names.append(name)
            if name == "AIActor":
                try:
                    guid = component.read_typetree().get("EnemyGuid")
                except Exception:
                    guid = None
        if guid not in wanted:
            continue
        behaviours = {}
        for entry in go.m_Component:
            component = entry.component.deref()
            name = script_name(component)
            if name in ("BehaviorSpeculator",):
                data = component.read_typetree()
                for key, value in data.items():
                    if isinstance(value, list):
                        behaviours[key] = len(value)
        found[guid] = {"name": go.m_Name, "layer": go.m_Layer,
                       "components": sorted(set(names)),
                       "behaviourLists": behaviours}
    record["prefabs"] = found
    record["missing"] = sorted(wanted - set(found))
    record["status"] = "passed" if found else "empty"
except Exception as error:
    record["error"] = type(error).__name__ + ": " + str(error)
    raise
finally:
    out.write_bytes(json.dumps(record, ensure_ascii=False, indent=2).encode("utf-8"))
