"""Read-only native platform components, with hashed asset inputs."""
import argparse
import hashlib
import importlib.metadata
import json
from pathlib import Path

import UnityPy


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=False)
    report = {"schema": 1, "unityPy": importlib.metadata.version("UnityPy"),
              "inputs": [], "platforms": [], "errors": []}
    for path in sorted(args.assets.iterdir()):
        if not path.is_file():
            continue
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        report["inputs"].append({"path": str(path.resolve()), "sha256": digest})
    environment = UnityPy.load(str(args.assets))
    for obj in environment.objects:
        if obj.type.name != "GameObject":
            continue
        data = obj.read()
        if not (data.m_Name.startswith("B_Floater_")
                or data.m_Name.startswith("C_Rotato_")
                or data.m_Name == "A_StartingPlatform"):
            continue
        entry = {"name": data.m_Name, "pathId": obj.path_id,
                 "serializedFile": str(obj.assets_file.name), "components": []}
        report["platforms"].append(entry)
        for reference in data.m_Component:
            try:
                component = reference.component.deref()
                row = {"type": component.type.name, "pathId": component.path_id,
                       "data": component.read_typetree()}
                if component.type.name == "MonoBehaviour":
                    script = component.read().m_Script.deref().read()
                    row["scriptClass"] = script.m_ClassName
                    row["scriptAssembly"] = script.m_AssemblyName
                entry["components"].append(row)
            except Exception as error:
                report["errors"].append({"object": data.m_Name, "error": repr(error)})
    (args.output / "report.json").write_text(
        json.dumps(report, ensure_ascii=True, indent=2), encoding="utf-8")
    print(json.dumps({"output": str(args.output.resolve()),
                      "platforms": len(report["platforms"]),
                      "errors": report["errors"]}, ensure_ascii=True))
    return 0 if report["platforms"] and not report["errors"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
