"""Verify matched adoption products, real API identities and compiled counterexamples."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import coin_adopt_state


def mutations(result, out):
    source = next(Path(row["path"]) for row in result["sources"] if Path(row["path"]).name == "RecoveryProductMembers.cs")
    text = source.read_text(encoding="utf-8-sig")
    changes = [
        ("premature-handoff", "if (!terminal && !installed)", "if (false)", "pending-0-preserves-native-and-retry"),
        ("no-repair-request", 'RequestIncomeBaseline("coin-adopt-pending");', "", "pending-0-requests-repair"),
        ("ignore-floor", "replica.floor == myFloor", "true", "pending-4-preserves-native-and-retry"),
        ("ignore-resource", "replica.pickupObjectId == announced.pickupObjectId", "true", "pending-5-preserves-native-and-retry"),
        ("ignore-registration", "coinIdByObject.TryGetValue(replica.pickup.GetInstanceID(), out registeredId)",
         "(registeredId = coinId) != 0u", "pending-3-preserves-native-and-retry"),
        ("reject-after-accept", "revision != 0u || announced.adoptedCoinId != 0u", "revision != 0u",
         "accepted-pending-cannot-be-rejected-later"),
        ("destroy-registered-native", "(replica == null || !ReferenceEquals(replica.pickup, announced.pickup))", "true",
         "exception-native-is-already-registered-replica"),
        ("keep-native-locked", "else if (announced.pickup != null && installed && !terminal)", "else if (false)",
         "exception-native-is-already-registered-replica"),
        ("receipt-new-revision", "existing.CoinId, existing.Revision", "existing.CoinId, coinTerminals.RevisionOf(existing.CoinId)",
         "terminal-retry-replays-original-acceptance"),
        ("prune-terminal", "if (receipt.Floor == hostFloorCounter) continue;",
         "if (!coinTerminals.IsTerminal(receipt.CoinId)) continue;", "terminal-key-not-pruned-or-reminted"),
        ("rejected-receipt-not-stored", "announcedByKey[key] = receipt;", "", "rejected-receipt-cannot-later-mint-same-token"),
        ("conflict-rejects-original", "coinAnnounceConflicts++;",
         "coinAnnounceConflicts++; SendWorldPacket(BuildCoinAdopt(token, 0u, 0u), connection.handle);",
         "conflicting-retry-never-rejects-accepted-token-10"),
    ]
    rows = []
    for label, old, new, expected in changes:
        assert text.count(old) == 1, (label, text.count(old))
        changed_text = text.replace(old, new)
        if label == "rejected-receipt-not-stored":
            changed_text = changed_text.replace("receipt.CoinId = world.coinId;",
                                                "announcedByKey[key] = receipt;\nreceipt.CoinId = world.coinId;")
        directory = out / label
        directory.mkdir()
        changed = directory / source.name
        changed.write_text(changed_text, encoding="utf-8")
        artifact = directory / "CoinAdoptMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(encoding="utf-8-sig").splitlines()]
        arguments = [str(changed) if arg == str(source) else "-out:" + str(artifact) if arg.startswith("-out:") else arg for arg in arguments]
        command = [result["compiler"]["path"], "-noconfig", *arguments]
        compiled = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", check=False)
        compile_log = directory / "compile.log"
        compile_log.write_text(compiled.stdout + compiled.stderr, encoding="utf-8")
        assert compiled.returncode == 0, (label, compiled.stdout, compiled.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", check=False)
        log = directory / "tests.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 55, (label, run.stdout, run.stderr)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=55 failures={failures}" in run.stdout, label
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode, "testCommand": [str(artifact)],
                     "testExit": run.returncode, "expectedFailure": expected, "failures": failures,
                     "source": identity(changed), "artifact": identity(artifact), "compileLog": identity(compile_log), "testLog": identity(log)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "itemsClosed": 0}
    try:
        runs, states = [], []
        for directory, source, failures in ((args.before_run, args.before, 39), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 55, failures)
            provenance = extraction(directory, source)
            states.append(coin_adopt_state((source / "EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_adopt_destroys_before_replica_and_forgets_receipt"
        assert states[1]["state"] == "immutable_floor_receipt_and_confirmed_handoff_only"
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        before_result = json.loads((args.before_run / "result.json").read_text(encoding="utf-8-sig"))
        for name in ("runner", "compiler"):
            assert before_result[name]["sha256"] == result[name]["sha256"]
        for row in result["sources"]:
            if Path(row["path"]).parent == project / "tests":
                assert next(old["sha256"] for old in before_result["sources"] if Path(old["path"]).name == Path(row["path"]).name) == row["sha256"]
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and not build["nativeRuntime"]
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "runner", "response", "log", "artifact"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        assert (args.before / "EtgMultiplayerProtocol.cs").read_bytes() == (args.current / "EtgMultiplayerProtocol.cs").read_bytes()
        report.update({"states": states, "runs": runs, "build": identity(args.build), "sourceCount": len(build["sources"]),
                       "checks": 55, "beforeFailures": 39, "afterFailures": 0, "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"), "helper": identity(project / "tests/test_recovery_durability_review.py"),
                       "verifier": identity(__file__), "protocol": 123, "protocolUnchanged": True, "scope": states[1]["scope"], "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 55, "beforeFailures": 39,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
