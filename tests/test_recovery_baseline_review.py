"""Matched actual baseline/prerequisite regression and bounded audit delta."""
import argparse
import json
from pathlib import Path
import re
import sys

from test_authored_audio_review import identity, verify, project
from review import RECOVERY_BASELINE_SHAPES, anchor, recovery_baseline_state


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "core-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    filename = "EtgMultiplayerCurrency.cs"
    before = (args.before / filename).read_text(encoding="utf-8-sig")
    current = (args.current / filename).read_text(encoding="utf-8-sig")
    assert recovery_baseline_state(before)["state"] == "original_partial_install_before_ready"
    assert recovery_baseline_state(current)["state"] == "prerequisite_gate_only"
    assert recovery_baseline_state("")["state"] == "unrecognized"
    assert recovery_baseline_state(current)["verificationCeiling"] == "source_evidence"
    mutations, anchors = [], []
    baseline = {str((args.current / filename).resolve()): identity(args.current / filename)["sha256"]}
    for marker in RECOVERY_BASELINE_SHAPES:
        changed = current.replace(marker, "/* removed */")
        assert recovery_baseline_state(changed)["state"] != "prerequisite_gate_only", marker
        mutations.append({"removed": marker, "state": recovery_baseline_state(changed)["state"]})
        anchors.append(anchor(args.current.resolve().parent, baseline,
                              args.current.name + "/" + filename, marker.splitlines()[0]))
    gate = RECOVERY_BASELINE_SHAPES[7]
    changed = current.replace(gate, "").replace("if (commitSeq != 0UL)", gate + "\n            if (commitSeq != 0UL)")
    assert recovery_baseline_state(changed)["state"] == "unrecognized"
    mutations.append({"moved": "readiness gate after restored/fresh wallet reset", "state": "unrecognized"})
    runs = []
    fixture_hash = identity(project / "tests/RecoveryPluginTests.cs")["sha256"]
    for directory, source, failures in ((args.before_run, args.before, 70), (args.after_run, args.current, 0)):
        result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
        assert result["compileExit"] == 0 and result["testExit"] == (1 if failures else 0)
        assert not result["nativeRuntime"]
        for record in result["sources"] + result["references"]:
            verify(record)
        for name in ("compiler", "runner", "response", "log", "artifact", "testLog"):
            verify(result[name])
        assert next(row["sha256"] for row in result["sources"]
                    if Path(row["path"]).name == "RecoveryPluginTests.cs") == fixture_hash
        log = Path(result["testLog"]["path"]).read_text(encoding="utf-8-sig")
        assert f"SUMMARY checks=114 failures={failures}" in log
        cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
        assert len(cases) == len({name for _, name in cases}) == 114
        assert sum(state == "FAIL" for state, _ in cases) == failures
        extraction_path = directory / "RecoveryProductMembers.cs.identity.json"
        extraction = json.loads(extraction_path.read_text(encoding="utf-8-sig"))
        verify(extraction["extractor"])
        verify(extraction["output"])
        for record in extraction["parser"]:
            verify(record)
        assert {row["member"] for row in extraction["members"]} == {
            "IncomeDomainProvider", "IncomeDomainReady", "OnIncomeRecoveryCancelled", "IncomeApplicationReady",
            "InstallIncomeBaseline", "InstallBaselineCoinState", "baselineIdFrom", "SyntheticCommit",
            "CommitContentHash", "BeginRecoveryBarrier", "RecoveryBaselineReady", "TickRecoveryBarrier",
            "RecoveryNamespaceMatches"}
        with Path(extraction["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
            extracted = stream.read()
        for member in extraction["members"]:
            assert identity(member["source"])["sha256"] == member["sha256"]
            assert identity(source / Path(member["source"]).name)["sha256"] == member["sha256"]
            with Path(member["source"]).open(encoding="utf-8-sig", newline="") as stream:
                text = stream.read().encode("utf-16-le")
            span = text[member["start"] * 2:(member["start"] + member["length"]) * 2].decode("utf-16-le")
            assert span in extracted, member["member"]
        runs.append({"manifest": identity(directory / "result.json"), "cases": cases,
                     "extraction": identity(extraction_path)})
    assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
    old_cases, new_cases = ({name: state for state, name in run["cases"]} for run in runs)
    conditions = ("session-stopped", "slot-unassigned", "manager-missing", "foyer", "level-loading",
                  "pending-start", "follow-timer", "loading-descriptor", "player-missing", "consumables-missing")
    counterexamples = []
    for variant in ("zero", "nonzero", "restored"):
        for condition in conditions:
            name = variant + "-" + condition + "-defers-entire-install"
            assert old_cases[name] == "FAIL" and new_cases[name] == "PASS"
            counterexamples.append(name)
            for suffix in ("retry-installs-once", "duplicate-never-recredits"):
                assert new_cases[variant + "-" + condition + "-" + suffix] == "PASS"
    assert all(state == "PASS" for state, _ in runs[0]["cases"][:24])
    core = json.loads((args.core_run / "result.json").read_text(encoding="utf-8-sig"))
    assert core["compileExit"] == core["testExit"] == 0 and not core["nativeRuntime"]
    for record in core["sources"] + core["references"]:
        verify(record)
    for name in ("compiler", "runner", "response", "log", "artifact", "testLog"):
        verify(core[name])
    assert "SUMMARY checks=30 failures=0" in Path(core["testLog"]["path"]).read_text(encoding="utf-8-sig")
    build = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert build["compileExit"] == 0 and not build["nativeRuntime"]
    for record in build["sources"] + build["references"]:
        verify(record)
    for name in ("compiler", "runner", "response", "artifact", "log"):
        verify(build[name])
    assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
    assert (args.before / "EtgMultiplayerProtocol.cs").read_bytes() == (args.current / "EtgMultiplayerProtocol.cs").read_bytes()
    assert re.search(r"Revision\s*=\s*122\s*;", (args.current / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig"))
    faults = {
        "reorder": {"status": "tested", "case": "reordered-baseline-cannot-rewind-and-recredit-wallet"},
        "loss": {"status": "retry-tested-transport-open", "case": "zero-manager-missing-retry-installs-once"},
        "conflicting-duplicate": {"status": "tested", "case": "conflicting-baseline-requests-recovery"},
        "wrap": {"status": "open", "reason": "Commit/cut serial exhaustion not exercised by prerequisite suite; not waived."},
        "expiry": {"status": "open", "reason": "No packet-age or multipart retention test in this installer fixture."},
        "saturation": {"status": "open", "reason": "No queue/terminal/live-coin budget is modeled here."},
        "pool-reuse": {"status": "native-open", "reason": "Actual coin replica creation and reuse remain outside fixture."},
        "owner-disappearance": {"status": "tested-prerequisite-only", "case": "restored-player-missing-defers-entire-install"},
        "floor-change": {"status": "tested-provider-only", "case": "floor-change-rejects-old-income"},
        "recovery": {"status": "tested", "case": "restored-wallet-exception-adopts-without-recredit"},
    }
    for fault in faults.values():
        if "case" in fault:
            assert new_cases[fault["case"]] == "PASS"
    result = {
        "command": sys.argv, "passed": True, "before": recovery_baseline_state(before),
        "current": recovery_baseline_state(current), "runs": runs, "checks": 114, "beforeFailures": 70,
        "afterFailures": 0, "originalControls": 24, "core": identity(args.core_run / "result.json"),
        "build": identity(args.build), "productSourceCount": len(build["sources"]),
        "behavioralCounterexamples": counterexamples, "mutations": mutations, "anchors": anchors,
        "faultApplicability": faults, "protocol": 122, "protocolUnchanged": True,
        "exceptions": ["Restored wallet adopts without credit, but only once native prerequisites exist.",
                       "Stale/conflicting same-branch inputs may ACK/reject without installation; no durability promotion.",
                       "Host owns authority; explicit floor readiness remains a separate prerequisite."],
        "providerScope": ["RecoveryHandshakeProvider", "IncomeDomainProvider:income", "IncomeDomainProvider:live-coins"],
        "pending": ["Full provider-to-item mapping and every other recovery domain",
                    "Native coin resource/render/owner installation and persistence semantics",
                    "All open ten-fault entries and full-group completion audit"],
        "nativeProbe": {
            "preflight": "Freeze source/native/protocol hashes and rollback point in new isolated pair; separate saves/config; preserve stopped research.",
            "cases": ["Zero/fresh/restored incoming baseline before and after level readiness",
                      "Native player/consumables unavailable then valid; retry and duplicate without extra credit",
                      "Floor provider incomplete while wallet ready; no early gameplay",
                      "Actual live-coin resource failure and persistence/ACK durability boundaries"],
            "failure": "Stop isolated candidate pair and restore rollback point; never modify production plugins/saves/config.",
        },
        "nativeUnityExecution": False, "deployed": False, "fullInventoryItemsClosed": 0,
        "verifier": identity(__file__), "rule": identity(project / "tools/sync_audit/review.py"),
    }
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 114, "beforeFailures": 70, "afterFailures": 0,
                      "mutations": len(mutations), "counterexamples": len(counterexamples), "out": str(args.out)}))


if __name__ == "__main__":
    main()
