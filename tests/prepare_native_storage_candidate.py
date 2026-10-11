"""Prepare metadata-only copies; never launch Unity or approve storage isolation."""

import argparse
import hashlib
import importlib.metadata
import json
from pathlib import Path
import re

import UnityPy


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def require(value, message):
    if not value:
        raise ValueError(message)


def objects(data):
    environment = UnityPy.load(data)
    result = {obj.path_id: obj for obj in environment.objects}
    require(len(result) == len(environment.objects), "duplicate object identity")
    return result


def rewrite_settings(original, company):
    require(re.fullmatch(r"EtGProbe[0-9]{2}", company) is not None, "invalid probe company")
    before = objects(original)
    settings = [obj for obj in before.values() if obj.type.name == "PlayerSettings"]
    require(len(settings) == 1, "expected exactly one PlayerSettings")
    settings = settings[0]
    tree = settings.read_typetree()
    require(tree["companyName"] == "Dodge Roll", "unexpected source company")
    require(tree["productName"] == "Enter the Gungeon", "unexpected source product")
    expected = dict(tree, companyName=company)
    old_payload = settings.get_raw_data()
    # save_typetree returns the new payload; get_raw_data still reads original bytes.
    new_payload = settings.save_typetree(expected)
    require(len(old_payload) == len(new_payload), "serialized object length changed")
    original_name = tree["companyName"].encode("utf-8")
    require(old_payload.count(original_name) == 1, "ambiguous company field bytes")
    name_offset = old_payload.index(original_name)
    end = name_offset + len(original_name)
    require(new_payload[:name_offset] == old_payload[:name_offset]
            and new_payload[end:] == old_payload[end:]
            and new_payload[name_offset:end] == company.encode("ascii"),
            "serialization changed bytes outside company field")
    start = settings.byte_start
    require(original[start:start + len(old_payload)] == old_payload, "object range mismatch")
    candidate = original[:start] + new_payload + original[start + len(old_payload):]
    after = objects(candidate)
    require(set(before) == set(after), "object identities changed")
    require(after[settings.path_id].read_typetree() == expected, "candidate typetree differs")
    for identity, obj in before.items():
        require(obj.type == after[identity].type, "object type changed")
        if identity != settings.path_id:
            require(obj.get_raw_data() == after[identity].get_raw_data(), "unrelated object changed")
    changes = [i for i, (a, b) in enumerate(zip(original, candidate)) if a != b]
    require(len(candidate) == len(original) and changes, "candidate length changed or edit missing")
    return candidate, {
        "objectCount": len(before),
        "playerSettingsPathId": settings.path_id,
        "playerSettingsByteStart": start,
        "companyByteOffset": start + name_offset,
        "changedByteOffsets": changes,
        "productName": tree["productName"],
        "productGUID": tree["productGUID"],
        "onlyCompanyChanged": True,
    }


def rewrite_app_info(original, company):
    require(re.fullmatch(r"EtGProbe[0-9]{2}", company) is not None, "invalid probe company")
    lines = original.splitlines(keepends=True)
    require(len(lines) == 2 and lines[0].rstrip(b"\r\n") == b"Dodge Roll"
            and lines[1].rstrip(b"\r\n") == b"Enter the Gungeon", "unexpected app.info")
    return company.encode("ascii") + lines[0][len(b"Dodge Roll"):] + lines[1]


def output_path(project, value):
    root = (project / "build").resolve()
    target = Path(value).resolve()
    require(target != root and target.is_relative_to(root), "output must be below project build")
    require(not target.exists(), "output exists; preserved")
    return target


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--company", required=True)
    parser.add_argument("--output", required=True)
    args = parser.parse_args()
    project = Path(__file__).resolve().parent.parent
    target = output_path(project, args.output)
    source = project.parent / "EtG_Data"
    names = ("globalgamemanagers", "app.info")
    originals = {name: (source / name).read_bytes() for name in names}
    candidate, checks = rewrite_settings(originals["globalgamemanagers"], args.company)
    outputs = {"globalgamemanagers": candidate,
               "app.info": rewrite_app_info(originals["app.info"], args.company)}
    for name in names:
        require((source / name).read_bytes() == originals[name], "source changed during preparation")
    target.mkdir(parents=True, exist_ok=False)
    data = target / "EtG_Data"
    data.mkdir()
    for name, value in outputs.items():
        with (data / name).open("xb") as stream:
            stream.write(value)
        require((data / name).read_bytes() == value, "candidate write verification failed")
    for name in names:
        require((source / name).read_bytes() == originals[name], "source changed before report")
    report = {
        "nativeUnityExecution": False,
        "nativeStorageIsolationVerified": False,
        "launchGateChanged": False,
        "sourceFilesUnchanged": True,
        "company": args.company,
        "unityPyVersion": importlib.metadata.version("UnityPy"),
        "toolSha256": sha(Path(__file__).read_bytes()),
        "checks": checks,
        "files": [{"source": str(source / name), "sourceSha256": sha(originals[name]),
                   "candidate": str(data / name), "candidateSha256": sha(outputs[name])}
                  for name in names],
    }
    with (target / "metadata-candidate.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps({"output": str(target), "nativeStorageIsolationVerified": False,
                      "changedBytes": len(checks["changedByteOffsets"])}))


if __name__ == "__main__":
    main()
