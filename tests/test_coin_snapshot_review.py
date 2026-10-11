"""Bind full logical snapshots and the actual enveloped transfer to executable evidence."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import COIN_SNAPSHOT_SHAPES, coin_snapshot_state


def mutations(result, out):
    extracted, transfer, wire = "RecoveryProductMembers.cs", "EtgMultiplayerCoinBaselineTransfer.cs", "EtgMultiplayerCoinBaselineWire.cs"
    changes = [
        ("truncate-live", extracted, "coins.Add(pair.Value);", "coins.Add(pair.Value); if (coins.Count >= 256) break;",
         "snapshot-full-live-1024"),
        ("truncate-terminal", extracted, "byte[] packet = new byte[", "byte[] packet = new byte[", None),
        ("skip-frontier", extracted, "if (coinSnapshotApplying && pair.Value.revision > coinSnapshotRevisionBoundary) continue;", "",
         "transfer-post-frontier-spawn-survives-prune"),
        ("raw-unenveloped", transfer, "WrapRunPacket(delivery.snapshot.Packet(delivery.cursor))",
         "delivery.snapshot.Packet(delivery.cursor)", "transfer-no-partial-wallet-or-replicas"),
        ("skip-throttle", transfer, "if (now < delivery.nextAt) continue;", "",
         "transfer-tick-throttle"),
        ("skip-incarnation", transfer, "|| peer.incarnationId != delivery.incarnation", "",
         "transfer-incarnation-retires-cursor"),
        ("skip-epoch", transfer, "sessionEpoch != delivery.epoch || ", "",
         "transfer-epoch-retires-cursor"),
        ("skip-floor", transfer, "|| hostFloorCounter != delivery.snapshot.floor", "",
         "transfer-floor-retires-cursor"),
        ("buffer-consumed-not-accepted", transfer, " && result != SendResult.BufferConsumed", "",
         "transfer-buffer-consumed-advances-once"),
        ("skip-ready-cancel", transfer, 'recoveryReadiness.CancelInstall("coin-snapshot-pending");', "{}",
         "transfer-partial-revokes-ready-and-requests"),
        ("skip-request", transfer, 'RequestIncomeBaseline("coin-snapshot-incomplete");', "",
         "transfer-partial-revokes-ready-and-requests"),
        ("skip-applying", transfer, "coinSnapshotApplying = true;", "coinSnapshotApplying = false;",
         "transfer-post-frontier-spawn-survives-prune"),
        ("skip-digest", wire, "valid &= actual[i] == digest[i];", "valid &= true;",
         "wire-whole-digest-required"),
        ("skip-duplicate-conflict", wire, "if (conflict) { finished", "if (false) { finished",
         "wire-conflicting-duplicate"),
        ("replay-old-snapshot", wire, "sequence < newest || ", "",
         "wire-old-sequence-ignored"),
        ("skip-epoch-reset", wire, "|| epoch != currentEpoch ", " ",
         "wire-epoch-clears-partial"),
        ("skip-wire-reset", wire, "wire != currentWire || ", "",
         "wire-session-clears-partial"),
        ("skip-clone", wire, "bytes = (byte[])payload.Clone();", "bytes = payload;",
         "wire-snapshot-clones-input"),
        ("accept-old-revision", wire, "|| packet[5] != WireProtocol.Revision", "",
         "wire-invalid-field-5"),
    ]
    results = []
    for label, filename, old, new, expected in changes:
        source = next(Path(row["path"]) for row in result["sources"] if Path(row["path"]).name == filename)
        text = source.read_text(encoding="utf-8-sig")
        if label == "replay-old-snapshot":
            # Reallocate for old sequences too, isolating replay from use-after-release.
            assert text.count("if (sequence > newest)") == 1
            text = text.replace("if (sequence > newest)", "if (sequence != newest)")
        if label == "truncate-terminal":
            old = "List<WorldCoin> coins = new List<WorldCoin>();"
            new = "if (terminals.Count > 64) terminals.RemoveRange(64, terminals.Count - 64);\n" + old
            expected = "snapshot-full-terminals-4096"
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / source.name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        artifact = directory / "CoinSnapshotMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
        arguments = [str(changed) if arg == str(source) else "-out:" + str(artifact)
                     if arg.startswith("-out:") else arg for arg in arguments]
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 80, (label, run.stdout, run.stderr)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=80 failures={failures}" in run.stdout, label
        results.append({"label": label, "command": command, "compileExit": compiled.returncode,
                        "testCommand": [str(artifact)], "testExit": run.returncode, "failures": failures,
                        "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                        "compileLog": identity(compile_log), "testLog": identity(log)})
    return results


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "itemsClosed": 0}
    try:
        states, runs = [], []
        for directory, source, count, failures in (
                (args.before_run, args.before, 50, 8), (args.after_run, args.current, 80, 0)):
            result, cases = read_run(directory, count, failures)
            provenance = extraction(directory, source)
            sources = {path.name: path.read_text(encoding="utf-8-sig") for path in source.glob("*.cs")}
            states.append(coin_snapshot_state(sources))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_truncated_single_packet"
        assert states[1]["state"] == "bounded_complete_coin_snapshot_path_only"
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"][:50]]
        before_result = json.loads((args.before_run / "result.json").read_text(encoding="utf-8-sig"))
        for name in ("runner", "compiler"):
            assert before_result[name]["sha256"] == result[name]["sha256"]
        for row in result["sources"]:
            if Path(row["path"]).parent == project / "tests" or Path(row["path"]).name == "EtgMultiplayerCoinBaselineWire.cs":
                assert next(old["sha256"] for old in before_result["sources"]
                            if Path(old["path"]).name == Path(row["path"]).name) == row["sha256"]
            if Path(row["path"]).parent == args.current.resolve():
                assert row["sha256"] == identity(args.current / Path(row["path"]).name)["sha256"]
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and not build["nativeRuntime"]
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "runner", "response", "log", "artifact"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        old_protocol = (args.before / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
        new_protocol = (args.current / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
        expected_protocol = old_protocol.replace("public const byte Revision = 122;",
            "// 123: bounded, digest-checked complete coin snapshots replace truncated single packets.\n"
            "        public const byte Revision = 123;")
        assert new_protocol == expected_protocol
        report.update({"states": states, "runs": runs, "build": identity(args.build),
                       "sourceCount": len(build["sources"]), "commonChecks": 50, "currentChecks": 80,
                       "beforeFailures": 8, "afterFailures": 0, "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helper": identity(project / "tests/test_recovery_durability_review.py"),
                       "verifier": identity(__file__), "protocolBefore": 122, "protocolAfter": 123,
                       "comparisonBoundary": "50 shared fixture checks; old builder truncation is the paired counterexample. New wire helper is explicit shared common, 30 transfer checks are current-only. Protocol change is intentional and old fragment revision is rejected.",
                       "scope": states[1]["scope"], "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "currentChecks": 80, "commonChecks": 50, "beforeFailures": 8,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
