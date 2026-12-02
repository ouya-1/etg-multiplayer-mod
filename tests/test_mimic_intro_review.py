"""Review-rule tests; actual product evidence is in MimicIntroPresentationTests.cs."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools/sync_audit"))
from review import mimic_intro_state

parser = argparse.ArgumentParser()
parser.add_argument("--before", type=Path, required=True)
parser.add_argument("--current", type=Path, required=True)
parser.add_argument("--out", type=Path, required=True)
parser.add_argument("--before-run", type=Path)
parser.add_argument("--after-run", type=Path)
parser.add_argument("--build", type=Path)
args = parser.parse_args()
names = ("EtgMultiplayerMimicIntro.cs", "EtgMultiplayerCannonbalrogEyes.cs",
         "EtgMultiplayerBeholsterCharge.cs", "EtgMultiplayerBeholsterChargeWire.cs")
def read(directory):
    return {name: (directory / name).read_text(encoding="utf-8-sig") for name in names if (directory / name).exists()}
old, current = read(args.before), read(args.current)
assert mimic_intro_state(old)["state"] == "original_capture_gap"
assert mimic_intro_state(current)["state"] == "candidate_handled"
mutations = [
    ("EtgMultiplayerMimicIntro.cs", "state.floor != hostFloorCounter"),
    ("EtgMultiplayerMimicIntro.cs", "IsEnemyTombstoned(id)"),
    ("EtgMultiplayerMimicIntro.cs", "owner.sources.Clear();"),
    ("EtgMultiplayerMimicIntro.cs", "sprites.Length == 1 && sprites[0] is tk2dSprite"),
    ("EtgMultiplayerMimicIntro.cs", '"2ebf8ef6728648089babb507dec4edb7"'),
    ("EtgMultiplayerCannonbalrogEyes.cs", 'if (name == "intro_shoot") { plugin.ObserveMimicIntro(id, actor); return; }'),
    ("EtgMultiplayerBeholsterCharge.cs", "TrackChargeCandidates();"),
    ("EtgMultiplayerBeholsterChargeWire.cs", "&& sprite.Kind != MimicIntro"),
]
for name, marker in mutations:
    assert marker in current[name]
    changed = dict(current)
    changed[name] = changed[name].replace(marker, "/* removed */")
    assert mimic_intro_state(changed)["state"] == "unrecognized", (name, marker)
changed = dict(current)
changed["EtgMultiplayerMimicIntro.cs"] += "\nactor.aiAnimator.PlayVfx(\"intro_shoot\");"
assert mimic_intro_state(changed)["state"] == "unrecognized"
assert mimic_intro_state(current)["verificationCeiling"] == "source_evidence"
result = {"command": sys.argv, "before": mimic_intro_state(old), "current": mimic_intro_state(current),
          "mutations": len(mutations) + 1, "passed": True, "productExecution": False,
          "sources": [{"directory": str(directory.resolve()), "files": {
              name: hashlib.sha256((directory / name).read_bytes()).hexdigest().upper()
              for name in names if (directory / name).exists()}} for directory in (args.before, args.current)]}
if any((args.before_run, args.after_run, args.build)):
    assert all((args.before_run, args.after_run, args.build)), "All matched-run/build inputs required"
    project = Path(__file__).resolve().parents[1]

    def identity(path):
        path = Path(path).resolve()
        return {"path": str(path), "size": path.stat().st_size,
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest().upper()}

    def verify_record(record, path_key="path"):
        actual = identity(record[path_key])
        assert actual["sha256"] == record["sha256"], actual["path"]
        if "size" in record:
            assert actual["size"] == record["size"], actual["path"]
        return actual

    runs = []
    for directory, failures, expected_failure in (
            (args.before_run, 42, True), (args.after_run, 0, False)):
        evidence = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
        assert evidence["compileExit"] == 0 and evidence["complete"]
        assert evidence["testExit"] == (1 if expected_failure else 0)
        assert evidence["expectFailure"] == expected_failure
        assert (evidence["protocol"], evidence["checks"], evidence["failures"]) == (122, 65, failures)
        assert not evidence["nativeUnityExecution"] and not evidence["deployed"]
        for record in evidence["inputHashes"]:
            verify_record(record, "snapshot")
        log = (directory / "test.log").read_text(encoding="utf-8-sig")
        assert "Beholster charge: 310 checks, 0 failures." in log
        assert "CASE_ERROR" not in log and "UNEXPECTED" not in log
        assert sum(line.startswith("FAIL ") for line in log.splitlines()) == failures
        runs.append((evidence, log))
    before_inputs = {r["name"]: r for r in runs[0][0]["inputHashes"] if r["role"] != "product"}
    after_inputs = {r["name"]: r for r in runs[1][0]["inputHashes"] if r["role"] != "product"}
    assert before_inputs.keys() == after_inputs.keys()
    for name, record in before_inputs.items():
        assert record["sha256"] == after_inputs[name]["sha256"], name
    for record in runs[1][0]["inputHashes"]:
        live = (project / "tests" if record["role"] == "fixture" else args.current) / record["name"]
        assert identity(live)["sha256"] == record["sha256"], str(live)
    candidate = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert candidate["compileExit"] == 0
    for record in candidate["sources"] + candidate["references"]:
        verify_record(record)
    for key in ("compiler", "response", "log", "artifact"):
        verify_record(candidate[key])
    assert {Path(r["path"]).resolve() for r in candidate["sources"]} == set((project / "src").glob("*.cs"))
    guids = ("d8d651e3484f471ba8a2daa4bf535ce6", "abfb454340294a0992f4173d6e5898a8",
             "2ebf8ef6728648089babb507dec4edb7")
    faults = ("reorder", "loss", "conflicting-duplicate", "wrap", "expiry", "saturation",
              "pool-reuse", "owner-disappearance", "floor-change", "recovery")
    for guid in guids:
        for fault in faults:
            assert "FAIL mimic:" + guid + ":" + fault in runs[0][1]
    result["matchedProductRuns"] = {
        "before": identity(args.before_run / "result.json"),
        "after": identity(args.after_run / "result.json"),
        "checks": 65, "beforeFailures": 42, "afterFailures": 0, "controls": 310,
        "protocol": 122, "rejectedReaders": [120, 121],
        "fixtureInputs": list(after_inputs.values()),
        "ownerFaultMatrix": [{"guid": guid, "faults": list(faults)} for guid in guids],
        "build": identity(args.build), "productSourcesVerified": len(candidate["sources"]),
        "artifacts": [identity(directory / name) for directory in (args.before_run, args.after_run)
                      for name in ("test.log", "lease-visual-charge.exe",
                                   "test_lease_visual_charge.ps1")],
        "compiler": identity(runs[1][0]["compiler"]), "verifier": identity(__file__),
        "nativeUnityExecution": False,
        "scope": "The same three intro_shoot VFX resources only; audio and other authored effects remain open."}
with args.out.open("x", encoding="utf-8") as stream:
    json.dump(result, stream, indent=2)
print(json.dumps(result, sort_keys=True))
