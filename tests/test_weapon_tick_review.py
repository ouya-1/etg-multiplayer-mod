"""Link bounded source review to matched actual-product weapon tick regressions."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools/sync_audit"))
from review import WEAPON_TICK_SHAPES, anchor, weapon_tick_state


def identity(path):
    return {"path": str(path.resolve()),
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest().upper()}


def run_evidence(path):
    report = json.loads((path / "result.json").read_text(encoding="utf-8-sig"))
    assert report["compileExit"] == 0
    assert report["nativeUnityExecution"] is False
    for entry in report["hashes"]:
        assert identity(Path(entry["path"]))["sha256"] == entry["sha256"], entry["path"]
    log = (path / "run.log").read_text(encoding="utf-8-sig")
    assert "CASE_ERROR" not in log
    cases = re.findall(r"^(PASS|FAIL) (.+)$", log, re.MULTILINE)
    summary = re.search(r"WEAPON checks=(\d+) failures=(\d+)", log)
    assert summary and len(cases) == int(summary[1])
    assert sum(status == "FAIL" for status, _ in cases) == int(summary[2])
    return report, dict((name, status) for status, name in cases), int(summary[2])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", required=True, type=Path)
    parser.add_argument("--current", required=True, type=Path)
    parser.add_argument("--before-run", required=True, type=Path)
    parser.add_argument("--after-run", required=True, type=Path)
    parser.add_argument("--build", required=True, type=Path)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    files = tuple(WEAPON_TICK_SHAPES)
    before = {name: (args.before / name).read_text(encoding="utf-8-sig") for name in files}
    current = {name: (args.current / name).read_text(encoding="utf-8-sig") for name in files}
    assert weapon_tick_state(before)["state"] == "original_defect_shape"
    assert weapon_tick_state(current)["state"] == "candidate_handled"
    assert weapon_tick_state({})["state"] == "unrecognized"
    baseline = {str((args.current / name).resolve()): identity(args.current / name)["sha256"]
                for name in files}
    anchors = [anchor(args.current.resolve().parent, baseline, args.current.name + "/" + file,
                      marker.splitlines()[0])
               for file, markers in WEAPON_TICK_SHAPES.items() for marker in markers]
    mutations = []
    for file, markers in WEAPON_TICK_SHAPES.items():
        for marker in markers:
            changed = dict(current)
            changed[file] = changed[file].replace(marker, "/* removed */")
            assert weapon_tick_state(changed)["state"] == "unrecognized", (file, marker)
            mutations.append({"file": file, "removed": marker})
    old, old_cases, old_failures = run_evidence(args.before_run)
    new, new_cases, new_failures = run_evidence(args.after_run)
    assert old["testExit"] != 0 and new["testExit"] == 0
    assert set(old_cases) == set(new_cases) and len(new_cases) == 103
    assert old_failures == 10 and new_failures == 0
    # Same fixtures, but separately extracted actual before/after product members.
    old_hashes = {Path(row["path"]).name: row["sha256"] for row in old["hashes"]}
    new_hashes = {Path(row["path"]).name: row["sha256"] for row in new["hashes"]}
    for name in ("WeaponPresentationTests.cs", "WeaponDescriptorTests.cs",
                 "WeaponPresentationTickTests.cs", "Fixture.cs", "EtgMultiplayerProtocol.cs"):
        assert old_hashes[name] == new_hashes[name], name
    for name in files:
        assert old_hashes[name] == identity(args.before / name)["sha256"]
        assert new_hashes[name] == identity(args.current / name)["sha256"]
    protocol = args.current / "EtgMultiplayerProtocol.cs"
    assert identity(args.before / protocol.name)["sha256"] == identity(protocol)["sha256"]
    assert old["protocol"] == new["protocol"] == 122
    build = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert build["compileExit"] == 0 and build["nativeRuntime"] is False
    for row in build["sources"] + build["references"] + [build["artifact"]]:
        assert identity(Path(row["path"]))["sha256"] == row["sha256"], row["path"]
    faults = {
        "reordering": ["reordered sample cannot rewind animation", "stale shooter-visible revision cannot clear hidden reason"],
        "loss": ["lost descriptor later arrival draws current frame"],
        "conflicting-duplicates": ["same revision content conflict rejected even at later tick", "duplicate does not refresh arrival or replace descriptor"],
        "wrap": ["descriptor equipment sequence wraps", "sample tick wraps independently from equipment revision", "pose revision wrap clears prior hidden reason"],
        "expiry": ["expired pose hides after grace and current pose recovers"],
        "budget-saturation": ["descriptor slot saturation cannot retain unannounced owners", "positive pickup cache has bounded retained resources", "missing atlas lookup is rate bounded"],
        "pool-reuse": ["body replacement draws fresh weapon and hides deferred old one", "presentation release clears stale hiding for reused slot"],
        "owner-disappearance": ["owner disappearance sweep removes", "replacement peer cannot reuse previous identity"],
        "floor-change": ["floor mismatch and hide grace are cumulative then recover", "floor changes revoke drawable descriptor before new packet"],
        "recovery": ["constructor failure retries after resource recovery", "successful sprite retry restores through presentation", "current life recovery restores gun and white body"],
    }
    exceptions = ["stealth alone does not hide teammate gun or body",
                  "loading alone is informational not a hidden lobby teammate",
                  "collision-enabled template frame does not affect safe requested frame"]
    for names in list(faults.values()) + [exceptions]:
        assert all(new_cases.get(name) == "PASS" for name in names), names
    result = {
        "schema": 1, "command": sys.argv, "passed": True, "exit": 0, "protocol": 122,
        "before": weapon_tick_state(before), "current": weapon_tick_state(current),
        "mutations": mutations, "anchors": anchors, "checks": len(new_cases), "beforeFailures": old_failures,
        "afterFailures": new_failures,
        "fixedCounterexamples": [name for name, status in old_cases.items() if status == "FAIL"],
        "faults": {name: {"applicable": True, "cases": cases} for name, cases in faults.items()},
        "exceptions": exceptions, "nativeUnityExecution": False,
        "scope": "Common weapon footer lifecycle verified offline; not individual gun/item/projectile behavior, full recovery barrier or native acceptance.",
        "nativeProbe": "Freeze candidate122 and rollback hashes; verify isolated saves/config first. Two-end capture must compare held gun/body/frame/tint across lost descriptor, failed resource, 350ms hiding, 3s pose expiry, down/revive, floor and owner replacement. Record renderer/object lifetime after Unity deferred destruction; rollback on any failure.",
        "inputs": [identity(path) for path in (
            args.before_run / "result.json", args.after_run / "result.json", args.build,
            protocol, Path(__file__), Path(__file__).parents[1] / "tools/sync_audit/review.py")
        ] + [identity(root / name) for root in (args.before, args.current) for name in files],
    }
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"passed": True, "checks": len(new_cases), "beforeFailures": old_failures,
                      "afterFailures": new_failures, "mutations": len(mutations), "out": str(args.out)}))


if __name__ == "__main__":
    main()
