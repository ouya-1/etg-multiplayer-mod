"""只读：列出指定 GUID prefab 上 BehaviorSpeculator 各列表里的行为类型名。

FullSerializer 自定义序列化把元素放在 _objectReferences 里，逐项 deref 后取脚本类名即可，
不启动 Unity、不改资源。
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


record = {"status": "blocked", "readOnly": True, "productAcceptance": False,
          "scriptSha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
          "inputs": [{"path": str(p), "bytes": p.stat().st_size,
                      "sha256": hashlib.sha256(p.read_bytes()).hexdigest()} for p in paths]}
try:
    wanted = set(args.guid)
    env = UnityPy.load(*(str(p) for p in paths))
    wanted_path_ids = {}
    for reader in env.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        for entry in go.m_Component:
            component = entry.component.deref()
            if script_name(component) != "AIActor":
                continue
            try:
                guid = component.read_typetree().get("EnemyGuid")
            except Exception:
                continue
            if guid in wanted:
                wanted_path_ids[(reader.assets_file.name, reader.path_id)] = (guid, go.m_Name)

    found = {}
    for reader in env.objects:
        if reader.type.name != "GameObject":
            continue
        key = (reader.assets_file.name, reader.path_id)
        if key not in wanted_path_ids:
            continue
        guid, name = wanted_path_ids[key]
        tree = reader.read_typetree()
        lists = {}
        for entry in reader.read().m_Component:
            component = entry.component.deref()
            if script_name(component) != "BehaviorSpeculator":
                continue
            data = component.read_typetree()
            refs = data.get("_objectReferences") or []
            typed = []
            for ref in refs:
                if not ref or not ref.get("m_PathID"):
                    continue
                try:
                    from UnityPy.classes.PPtr import PPtr
                    target = PPtr(**ref, assetsfile=component.assets_file).deref()
                    if target is not None:
                        typed.append(script_name(target))
                except Exception as error:
                    typed.append("!" + type(error).__name__)
            for key_name, value in data.items():
                if isinstance(value, list) and key_name != "_objectReferences":
                    lists[key_name] = len(value)
            lists["_resolvedReferenceTypes"] = typed
            keys = data.get("_serializedStateKeys") or []
            values = data.get("_serializedStateValues") or []
            states = {}
            for index, key_name in enumerate(keys):
                if index >= len(values):
                    break
                value = values[index]
                if isinstance(value, list):
                    names = []
                    for item in value:
                        if isinstance(item, dict) and item.get("m_PathID"):
                            try:
                                from UnityPy.classes.PPtr import PPtr
                                target = PPtr(**item, assetsfile=component.assets_file).deref()
                                names.append(script_name(target) if target is not None else "<null>")
                            except Exception as error:
                                names.append("!" + type(error).__name__)
                        else:
                            names.append("<inline>")
                    states[key_name] = {"count": len(value), "types": names}
            lists["_states"] = states
        found[guid] = {"name": name, "lists": lists}
    record["prefabs"] = found
    record["status"] = "passed" if found else "empty"
except Exception as error:
    record["error"] = type(error).__name__ + ": " + str(error)
    raise
finally:
    out.write_bytes(json.dumps(record, ensure_ascii=False, indent=2).encode("utf-8"))
