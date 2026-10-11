"""Matched product execution, journal-failure mutations and bounded review evidence."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import RECOVERY_DURABILITY_SHAPES, anchor, recovery_baseline_state, recovery_durability_state


def read_run(directory, count, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == 0 and result["testExit"] == (1 if failures else 0)
    assert not result["nativeRuntime"]
    for record in result["sources"] + result["references"]:
        verify(record)
    for key in ("compiler", "runner", "response", "log", "artifact", "testLog"):
        verify(result[key])
    log = Path(result["testLog"]["path"]).read_text(encoding="utf-8-sig")
    assert f"SUMMARY checks={count} failures={failures}" in log
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == count
    assert sum(state == "FAIL" for state, _ in cases) == failures
    return result, cases


def extraction(directory, source):
    path = directory / "RecoveryProductMembers.cs.identity.json"
    manifest = json.loads(path.read_text(encoding="utf-8-sig"))
    for record in manifest["parser"] + [manifest["extractor"], manifest["output"]]:
        verify(record)
    required = {"InstallIncomeBaseline", "RequestIncomePersist", "TickIncomePersist", "WriteIncomeJournal",
                "IncomePersistRetrySeconds", "IncomePersistMaxAttempts", "RecoveryKindIncome"}
    assert required <= {row["member"] for row in manifest["members"]}
    with Path(manifest["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        output = stream.read()
    for row in manifest["members"]:
        assert identity(source / Path(row["source"]).name)["sha256"] == row["sha256"]
        assert identity(row["source"])["sha256"] == row["sha256"]
        with Path(row["source"]).open(encoding="utf-8-sig", newline="") as stream:
            text = stream.read().encode("utf-16-le")
        span = text[row["start"] * 2:(row["start"] + row["length"]) * 2].decode("utf-16-le")
        assert span in output, row["member"]
    return identity(path)


def product_mutations(result, out):
    original = next(Path(row["path"]) for row in result["sources"]
                    if Path(row["path"]).name == "RecoveryProductMembers.cs")
    source = original.read_text(encoding="utf-8-sig")
    changes = [
        ("adopt-as-durable", "wallet.AdoptPendingBaseline(", "wallet.AdoptBaseline(",
         "fresh-baseline-ack-never-leads-journal"),
        ("premature-ack", "SendIncomeAck(commitSeq, AckInMemory);", "SendIncomeAck(commitSeq, AckDurable);",
         "restored-baseline-ack-never-leads-journal"),
        ("drop-queue", "incomePersistPending = true;", "incomePersistPending = false;",
         "zero-baseline-ack-never-leads-journal"),
        ("promote-before-write", "WriteIncomeJournal(wallet, persistCommitSeq, persistCumulative);",
         "wallet.MarkPersistCompleted(persistCommitSeq, persistCumulative);\n"
         "                WriteIncomeJournal(wallet, persistCommitSeq, persistCumulative);",
         "same-branch-failed-write-does-not-ack-durable"),
        ("skip-backoff", "if (!incomePersistPending || now < incomePersistAt) return;",
         "if (!incomePersistPending) return;", "fresh-failure-backoff-is-retained"),
        ("stale-queued-cumulative", "persistCumulative = wallet.InMemoryAppliedEarned;",
         "persistCumulative = wallet.DurableAppliedEarned;",
         "coalesced-newer-persists-only-current-branch-newest-watermark"),
    ]
    results = []
    for label, old, new, expected in changes:
        assert old in source, label
        directory = out / label
        directory.mkdir()
        changed = directory / original.name
        changed.write_text(source.replace(old, new), encoding="utf-8")
        artifact = directory / "RecoveryMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
        arguments = [str(changed) if arg == str(original) else "-out:" + str(artifact)
                     if arg.startswith("-out:") else arg for arg in arguments]
        command = [result["compiler"]["path"], "-noconfig"] + arguments
        compile_run = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", check=False)
        compile_log = directory / "compile.log"
        compile_log.write_text(compile_run.stdout + compile_run.stderr, encoding="utf-8")
        assert compile_run.returncode == 0, (label, compile_run.stdout, compile_run.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", check=False)
        log = directory / "tests.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 38
        assert f"SUMMARY checks=38 failures={failures}" in run.stdout
        assert ("FAIL", expected) in cases
        results.append({"name": label, "command": command, "compileExit": compile_run.returncode,
                        "testCommand": [str(artifact)], "testExit": run.returncode,
                        "expectedFailure": expected, "failures": failures,
                        "source": identity(changed), "artifact": identity(artifact),
                        "compileLog": identity(compile_log), "testLog": identity(log)})
    return results


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "plugin-run", "core-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    before, current = ({name: (directory / name).read_text(encoding="utf-8-sig")
                        for name in RECOVERY_DURABILITY_SHAPES} for directory in (args.before, args.current))
    assert recovery_durability_state(before)["state"] == "original_baseline_ack_ahead_of_journal"
    assert recovery_durability_state(current)["state"] == "journal_completion_ack_only"
    assert recovery_durability_state(current)["verificationCeiling"] == "source_evidence"
    assert recovery_baseline_state(current["EtgMultiplayerCurrency.cs"])["state"] == "prerequisite_gate_only"
    mutations, anchors = [], []
    baseline = {str((args.current / name).resolve()): identity(args.current / name)["sha256"] for name in current}
    for name, markers in RECOVERY_DURABILITY_SHAPES.items():
        for marker in markers:
            changed = dict(current)
            changed[name] = changed[name].replace(marker, "/* removed */")
            assert recovery_durability_state(changed)["state"] != "journal_completion_ack_only", marker
            mutations.append({"file": name, "removed": marker})
            anchors.append(anchor(args.current.resolve().parent, baseline, args.current.name + "/" + name,
                                  marker.splitlines()[0]))
    runs = []
    for directory, source, failures in ((args.before_run, args.before, 30), (args.after_run, args.current, 0)):
        result, cases = read_run(directory, 38, failures)
        for fixture in ("RecoveryPluginTests.cs", "RecoveryIncomePersistenceTests.cs"):
            assert next(row["sha256"] for row in result["sources"] if Path(row["path"]).name == fixture) \
                == identity(project / "tests" / fixture)["sha256"]
        runs.append({"manifest": identity(directory / "result.json"), "cases": cases,
                     "extraction": extraction(directory, source)})
    assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
    read_run(args.plugin_run, 114, 0)
    read_run(args.core_run, 30, 0)
    build = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert build["compileExit"] == 0 and not build["nativeRuntime"]
    for row in build["sources"] + build["references"]:
        verify(row)
    for name in ("compiler", "runner", "response", "log", "artifact"):
        verify(build[name])
    assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
    protocol = "EtgMultiplayerProtocol.cs"
    assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes()
    assert re.search(r"Revision\s*=\s*122\s*;", (args.current / protocol).read_text(encoding="utf-8-sig"))
    product = product_mutations(result, args.out)
    faults = {
        "reorder": "114-case installer controls retain stale/conflicting rejection; not network delivery proof.",
        "loss": "38-case failed journal write/retry and duplicate before/after success; ACK transport loss remains open.",
        "conflicting-duplicate": "114-case conflict rejection and 38-case duplicate no-recredit remain tested.",
        "wrap": "Open: commit exhaustion/cut rollover not exercised by journal-order suite.",
        "expiry": "Backoff tested; packet TTL/multipart expiry remain open.",
        "saturation": "Newer queued watermark coalesces to one write; sustained native I/O saturation remains open.",
        "pool-reuse": "Open: native coin resource/pooled replica installation is an explicit fixture boundary.",
        "owner-disappearance": "114-case absent player/consumables defers installation; native lifecycle remains open.",
        "floor-change": "114-case floor provider invalidation tested; actual coin floor lifecycle remains open.",
        "recovery": "Restored no-recredit plus branch replacement after failed write tested; actual crash consistency remains open.",
    }
    report = {"command": sys.argv, "passed": True, "checks": 38, "beforeFailures": 30, "afterFailures": 0,
              "before": recovery_durability_state(before), "current": recovery_durability_state(current),
              "runs": runs, "plugin": identity(args.plugin_run / "result.json"),
              "core": identity(args.core_run / "result.json"), "build": identity(args.build),
              "productSourceCount": len(build["sources"]), "sourceMutations": mutations,
              "productMutations": product, "anchors": anchors, "faultApplicability": faults,
              "exceptions": ["Restored wallet relabels without recredit; stale covered ACK may remain durable.",
                             "AdoptBaseline remains the immutable snapshot restore operation; network uses AdoptPendingBaseline."],
              "nativeProbe": {
                  "preflight": "Freeze source/protocol122/native hashes and rollback point in new authorized isolated pair; saves/config separate; stopped research stays stopped.",
                  "cases": ["Delay and deny real income-journal writes; capture ACK state/commit/durable watermark and wallet delta.",
                            "Restore/reconnect zero/fresh/cross-branch/same-branch; duplicate and lose ACKs without recredit.",
                            "Kill isolated candidate between native wallet apply, journal replacement and player-save checkpoint; verify their coupled recovery policy."],
                  "failure": "Stop isolated candidate and roll back only its named deployment/config/save copies; preserve evidence and production installation."},
              "pending": ["Native file flush/crash durability and player-save coupling",
                          "Full recovery-provider-to-item mapping, coin render/lifecycle and remaining fault cases",
                          "Full inventory and every required native acceptance"],
              "protocol": 122, "protocolUnchanged": True, "fullInventoryItemsClosed": 0,
              "nativeUnityExecution": False, "deployed": False,
              "verifier": identity(__file__), "rule": identity(project / "tools/sync_audit/review.py")}
    with (args.out / "result.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 38, "beforeFailures": 30, "afterFailures": 0,
                      "productMutations": len(product), "out": str(args.out)}))


if __name__ == "__main__":
    main()
