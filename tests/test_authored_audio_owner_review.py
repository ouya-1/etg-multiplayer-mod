"""Matched actual audio capture/owner-hook evidence; no playback acceptance."""
import argparse
import json
from pathlib import Path
import re
import sys

from test_authored_audio_review import identity, verify, read, project
from review import AUDIO_CAPTURE_SHAPES, AUDIO_OWNER_SHAPES, anchor, audio_owner_state


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before, current = read(args.before), read(args.current)
    assert audio_owner_state(before)["state"] == "original_unbound_capture"
    assert audio_owner_state(current)["state"] == "roster_lease_only_transport_open"
    assert audio_owner_state({})["state"] == "unrecognized"
    assert audio_owner_state(current)["verificationCeiling"] == "source_evidence"
    baseline = {str((args.current / name).resolve()): identity(args.current / name)["sha256"]
                for name in AUDIO_CAPTURE_SHAPES}
    mutations, anchors = [], []
    for shapes in (AUDIO_CAPTURE_SHAPES, AUDIO_OWNER_SHAPES):
        for name, markers in shapes.items():
            for marker in markers:
                changed = dict(current)
                changed[name] = changed[name].replace(marker, "/* removed */")
                assert audio_owner_state(changed)["state"] == "unrecognized", marker
                mutations.append({"file": name, "removed": marker})
                anchors.append(anchor(args.current.resolve().parent, baseline,
                                      args.current.name + "/" + name, marker.splitlines()[0]))
    runs = []
    for directory, source, failures, exit_code in (
            (args.before_run, args.before, 39, 1), (args.after_run, args.current, 0, 0)):
        result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
        assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
        assert result["testExit"] == exit_code and not result["nativeUnityExecution"]
        for record in result["hashes"]:
            verify(record)
        log = (directory / "run.log").read_text(encoding="utf-8-sig")
        assert f"SUMMARY checks=84 failures={failures} nativeUnityExecution=false" in log
        assert "CASE_ERROR" not in log and "HOOK_ERROR" not in log
        cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
        assert len(cases) == len({name for _, name in cases}) == 84
        assert sum(state == "FAIL" for state, _ in cases) == failures
        assert sum(name.startswith("control-") and state == "PASS" for state, name in cases) == 5
        il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
        assert "SUMMARY sites=3 failures=0 nativeUnityExecution=false" in il
        assert "FAIL " not in il
        for site in range(1, 4):
            assert "PASS native-site-" + str(site) in il
        for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
            assert identity(path)["sha256"] == identity(source / path.name)["sha256"], path.name
        extraction = json.loads((directory / "inputs/ProductHook.cs.identity.json").read_text(encoding="utf-8-sig"))
        assert len(extraction["members"]) == 1
        verify(extraction["extractor"])
        verify(extraction["output"])
        for record in extraction["parser"]:
            verify(record)
        member = extraction["members"][0]
        assert member["member"] == "EnemyEnableHook"
        assert identity(member["source"])["sha256"] == member["sha256"]
        # Roslyn offsets count UTF-16 code units and include the source CRLFs.
        with Path(member["source"]).open(encoding="utf-8-sig", newline="") as stream:
            source_text = stream.read()
        span = source_text.encode("utf-16-le")[member["start"] * 2:(member["start"] + member["length"]) * 2].decode("utf-16-le")
        with Path(extraction["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
            assert span in stream.read()
        runs.append({"manifest": identity(directory / "result.json"), "raw": result,
                     "cases": cases, "extraction": extraction})
    assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
    for name in ("AuthoredAudioCaptureTests.cs", "AuthoredAudioNativeIlTests.cs", "test_authored_audio_capture.ps1"):
        for directory in (args.before_run, args.after_run):
            assert identity(directory / "inputs" / name)["sha256"] == identity(project / "tests" / name)["sha256"]
    protocol = "EtgMultiplayerProtocol.cs"
    assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes()
    assert re.search(r"Revision\s*=\s*122\s*;", (args.current / protocol).read_text(encoding="utf-8-sig"))
    build = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert build["compileExit"] == 0
    for record in build["sources"] + build["references"]:
        verify(record)
    for name in ("compiler", "response", "artifact", "log"):
        verify(build[name])
    assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
    before_cases = {name: state for state, name in runs[0]["cases"]}
    after_cases = {name: state for state, name in runs[1]["cases"]}
    behavioral = ["enemy-owner-reentrant-revocation-" + name for name in
                  ("roster-replace", "roster-remove", "actor-replace", "enable", "floor", "source-owner", "companion")]
    behavioral += ["enemy-owner-conflicting-roster-added-during-native-call",
                   "enemy-owner-unity-destroyed-during-native-actor",
                   "native-preserved-not-host", "reentrant-origin-invalidated-host",
                   "retained-observations-revoked-after-instance", "retained-observations-revoked-after-host"]
    for name in behavioral:
        assert before_cases[name] == "FAIL" and after_cases[name] == "PASS"
    faults = {
        "reorder": ("Local capture is synchronous; network order remains open, no historical owner re-attribution.",
                    "enemy-owner-not-inferred-after-native-late-registration"),
        "loss": ("Lossy diagnostic ring only, not delivery; no stop can be accepted through this ring.",
                 "bounded-ring-keeps-latest-not-reliable-outbox"),
        "conflicting-duplicate": ("An ambiguous roster rejects mapping; native playing IDs never serve as event identity.",
                                  "enemy-owner-conflicting-roster-added-during-native-call"),
        "wrap": ("Capture sequence refuses overflow without changing native PostEvent.",
                 "sequence-exhaustion-refuses-no-wrap-native-continues"),
        "expiry": ("Retained records must still match exact roster lease; no audio duration/TTL inferred.",
                   "enemy-owner-retained-record-revocation-roster-remove"),
        "saturation": ("256 retained records; lease revocation remains effective after 300 calls.",
                       "enemy-owner-budget-saturation-does-not-revive-revoked-records"),
        "pool-reuse": ("Actual EnemyEnableHook revokes the prior lease before OnEnemyEnabled; custom emitter reuse remains open.",
                       "enemy-owner-pooled-reenable-new-lease-same-actor-and-playing-id"),
        "owner-disappearance": ("Roster removal, actor/source/emitter Unity-null and source association checked.",
                                "enemy-owner-unity-destroyed-retained-actor"),
        "floor-change": ("Pre-native namespace plus roster floor must still match on return.",
                         "enemy-owner-reentrant-revocation-floor"),
        "recovery": ("Capture clear prevents old history becoming a new baseline; live playback recovery remains open.",
                     "enemy-owner-clear-and-recovery-do-not-republish-old-history"),
    }
    for _, case in faults.values():
        assert after_cases[case] == "PASS"
    result = {
        "command": sys.argv, "passed": True, "before": audio_owner_state(before), "current": audio_owner_state(current),
        "checks": 84, "beforeFailures": 39, "afterFailures": 0, "nativeControls": 5,
        "behavioralCounterexamples": behavioral, "mutations": mutations, "anchors": anchors, "runs": runs,
        "build": identity(args.build), "productSourceCount": len(build["sources"]),
        "protocol": 122, "protocolUnchanged": True, "nativeIlSites": 3,
        "faultApplicability": {key: {"scope": text, "case": case} for key, (text, case) in faults.items()},
        "exceptions": ["Unregistered/ambiguous/non-enemy/companion sources remain pending, not excluded",
                       "Custom emitter preserved, not substituted with enemy root",
                       "Zero playing ID and event names do not classify loop/stop",
                       "Client native behavior and native return/exception preserved"],
        "pending": ["Reliable delivery/dedupe and native playing-instance lifecycle",
                    "Exact emitter identity, routing, pooling and position",
                    "Client playback and double-play suppression",
                    "Live baseline, loop stop and late join recovery",
                    "Per-animation-item resource linkage and native validation"],
        "nativeProbe": {
            "preflight": "Freeze candidate/source/native/protocol hashes and rollback point in new isolated copies; separate saves/configuration; do not resume stopped research.",
            "cases": ["Three authored native sites and actual AIActor.OnEnable Harmony ordering",
                      "Same actor/source/emitter reused; unrelated actor remains valid",
                      "Emitter destruction, companion reassignment, same playing ID reuse, floor transition",
                      "Native post return/exception unchanged and no extra gameplay callbacks"],
            "failure": "Stop isolated pair and restore its rollback point; no production plugin/save/config changes.",
            "scope": "Probe roster lease only; cannot accept reliable audio or individual item playback.",
        },
        "nativeUnityExecution": False, "deployed": False, "audioItemsClosed": 0,
        "verifier": identity(__file__), "rule": identity(project / "tools/sync_audit/review.py"),
    }
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 84, "beforeFailures": 39, "afterFailures": 0,
                      "mutations": len(mutations), "behavioralCounterexamples": len(behavioral),
                      "audioItemsClosed": 0, "out": str(args.out)}))


if __name__ == "__main__":
    main()
