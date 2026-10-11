"""Verify capture evidence without promoting it to audio transport acceptance."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

project = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(project / "tools/sync_audit"))
from review import AUDIO_CAPTURE_SHAPES, anchor, audio_capture_state


def identity(path):
    path = Path(path).resolve()
    return {"path": str(path), "size": path.stat().st_size,
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest().upper()}


def verify(record):
    actual = identity(record["path"])
    assert actual["sha256"] == record["sha256"], actual["path"]
    if "size" in record:
        assert actual["size"] == record["size"], actual["path"]
    return actual


def read(directory):
    return {name: (directory / name).read_text(encoding="utf-8-sig")
            for name in AUDIO_CAPTURE_SHAPES if (directory / name).exists()}


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before, current = read(args.before), read(args.current)
    assert audio_capture_state(before)["state"] == "original_missing_capture"
    assert audio_capture_state(current)["state"] == "capture_only_transport_open"
    assert audio_capture_state({})["state"] == "unrecognized"
    assert audio_capture_state(current)["verificationCeiling"] == "source_evidence"
    baseline = {str((args.current / name).resolve()): identity(args.current / name)["sha256"]
                for name in AUDIO_CAPTURE_SHAPES}
    mutations, anchors = [], []
    for name, markers in AUDIO_CAPTURE_SHAPES.items():
        for marker in markers:
            changed = dict(current)
            changed[name] = changed[name].replace(marker, "/* removed */")
            assert audio_capture_state(changed)["state"] == "unrecognized", marker
            mutations.append({"file": name, "removed": marker})
            anchors.append(anchor(args.current.resolve().parent, baseline, args.current.name + "/" + name, marker))
    runs, logs = [], []
    for directory, expected_failures, exit_code in (
            (args.before_run, 38, 1), (args.after_run, 0, 0)):
        result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
        assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
        assert result["testExit"] == exit_code and not result["nativeUnityExecution"]
        for record in result["hashes"]:
            verify(record)
        log = (directory / "run.log").read_text(encoding="utf-8-sig")
        assert f"SUMMARY checks=42 failures={expected_failures} nativeUnityExecution=false" in log
        assert "CASE_ERROR" not in log and "HOOK_ERROR" not in log
        cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
        assert len(cases) == 42 and len({name for _, name in cases}) == 42
        assert sum(state == "FAIL" for state, _ in cases) == expected_failures
        assert sum(name.startswith("control-") and state == "PASS" for state, name in cases) == 4
        il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
        assert "SUMMARY sites=3 failures=0 nativeUnityExecution=false" in il and "FAIL " not in il
        for site in range(1, 4):
            assert "PASS native-site-" + str(site) in il
        runs.append({"manifest": identity(directory / "result.json"), "raw": result,
                     "cases": cases, "nativeIl": identity(directory / "native-il.log")})
        logs.append(log)
    assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
    for name in ("AuthoredAudioCaptureTests.cs", "AuthoredAudioNativeIlTests.cs", "test_authored_audio_capture.ps1"):
        expected = identity(project / "tests" / name)["sha256"]
        for directory in (args.before_run, args.after_run):
            assert identity(directory / "inputs" / name)["sha256"] == expected, name
    for directory, source in ((args.before_run, args.before), (args.after_run, args.current)):
        for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
            assert identity(path)["sha256"] == identity(source / path.name)["sha256"], path.name
    protocol_name = "EtgMultiplayerProtocol.cs"
    assert (args.before / protocol_name).read_bytes() == (args.current / protocol_name).read_bytes()
    assert re.search(r"Revision\s*=\s*122\s*;", (args.current / protocol_name).read_text(encoding="utf-8-sig"))
    build = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert build["compileExit"] == 0
    for record in build["sources"] + build["references"]:
        verify(record)
    for name in ("compiler", "response", "artifact", "log"):
        verify(build[name])
    assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
    fault_cases = {
        "reorder": ("not-applicable-to-local-observation; network ordering remains open",
                    "playing-id-wrap-and-duplicate-not-event-identity"),
        "loss": ("explicit lossy ring; replacement is counted, never claimed reliable",
                 "bounded-ring-keeps-latest-not-reliable-outbox"),
        "conflicting-duplicate": ("reused native IDs are not identities; each observed call has its own sequence",
                                  "playing-id-wrap-and-duplicate-not-event-identity"),
        "wrap": ("no sequence wrap; native call still executes when capture refuses",
                 "sequence-exhaustion-refuses-no-wrap-native-continues"),
        "expiry": ("namespace invalidation only; no active-playback TTL or stop inference",
                   "changed-namespace-without-new-event-invalidates-snapshot"),
        "saturation": ("256 latest observations; 300 calls preserve native execution and count replacements",
                       "bounded-ring-keeps-latest-not-reliable-outbox"),
        "pool-reuse": ("clear releases references and preserves sequence; actual owner generation mapping remains open",
                       "clear-releases-owner-references-and-reuse-gets-new-sequence"),
        "owner-disappearance": ("invalid source/emitter rejected; network owner leases not yet implemented",
                                "invalid-metadata-preserves-native-source"),
        "floor-change": ("freeze before native call and reject reentrant namespace change",
                         "reentrant-origin-invalidated-floor"),
        "recovery": ("clear and recapture boundary only; active audio baseline remains open",
                     "reentrant-origin-invalidated-clear"),
    }
    for _, case in fault_cases.values():
        assert "PASS " + case in logs[1], case
    result = {
        "command": sys.argv, "passed": True, "before": audio_capture_state(before),
        "current": audio_capture_state(current), "mutations": mutations, "anchors": anchors,
        "matchedRuns": runs, "checks": 42, "beforeFailures": 38, "afterFailures": 0,
        "controls": 4, "nativeIlSites": 3, "build": identity(args.build),
        "productSourceCount": len(build["sources"]), "protocol": 122, "protocolUnchanged": True,
        "faultApplicability": {name: {"scope": text, "case": case} for name, (text, case) in fault_cases.items()},
        "explicitExceptions": ["client native behavior unchanged", "zero playing ID not classified as stop",
                               "unrelated PostEvent and arbitrary callbacks not intercepted or replayed",
                               "native exception object and returned playing ID unchanged"],
        "nativeProbe": {
            "preflight": "New isolated copies only; freeze protocol/source/build/native hashes, separate saves/config, record rollback; stopped research excluded.",
            "probes": ["All three callsites: observed record versus successful native PostEvent and playing ID",
                       "Both animator entrypoints: skipEvents/MuteAudio and callback-tag AUDIO_ENABLED exceptions",
                       "Custom AudioBaseObject, owner destruction/pool reuse and frame/floor reentry",
                       "One-shot/loop/stop classifications from Wwise runtime/assets, never event-name guessing",
                       "Ring saturation and diagnostic allocation/native Mono cost; no unbounded logging"],
            "assertions": "No extra/missing native host calls or gameplay callbacks; bounded retention and invalidation; native exception/return semantics preserved.",
            "rollback": "On failure stop isolated pair and restore its frozen rollback point; production plugin/save/config remain untouched.",
            "notYetImplemented": ["reliable event delivery and identity", "exact network owner/emitter mapping",
                                  "late-join active playback and stop recovery", "client playback/double-play suppression"],
        },
        "nativeUnityExecution": False, "deployed": False, "audioItemsClosed": 0,
        "verifier": identity(__file__), "rule": identity(project / "tools/sync_audit/review.py"),
    }
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 42, "beforeFailures": 38, "afterFailures": 0,
                      "mutations": len(mutations), "nativeIlSites": 3, "audioItemsClosed": 0,
                      "out": str(args.out)}))


if __name__ == "__main__":
    main()
