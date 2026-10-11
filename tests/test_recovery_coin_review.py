"""Frozen actual-product coin installation regressions; no native acceptance."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import (RECOVERY_COIN_SHAPES, anchor, recovery_coin_state,
                    recovery_baseline_state, recovery_durability_state)


def product_mutations(result, out):
    original = next(Path(row["path"]) for row in result["sources"]
                    if Path(row["path"]).name == "RecoveryProductMembers.cs")
    source = original.read_text(encoding="utf-8-sig")
    changes = (
        ("ignore-incomplete", "if (!ApplyLiveCoinBaseline(packet, coinOffset, coinCount)) return;",
         "ApplyLiveCoinBaseline(packet, coinOffset, coinCount);",
         "missing-template-failed-materialization-stays-pending"),
        ("skip-missing-retry", "if (existing.phase != CoinPhaseGrounded || existing.pickup != null) continue;",
         "if (existing != null) continue;", "partial-baseline-retry-creates-only-missing-member"),
        ("retain-dead-registration", "coinIdByObject.Remove(coin.pickup.GetInstanceID());",
         "{ }", "destroyed-object-reverse-registration-is-removed"),
        ("ignore-terminal", "if (coinTerminals.IsTerminal(coinId))",
         "if (false)", "terminal-before-baseline-never-revives-grounded-copy"),
        ("retain-ready-latch", 'recoveryReadiness.CancelInstall("live-coin-baseline-incomplete");',
         "{ }", "nonthrowing-failure-revokes-previous-ready-latch"),
        ("retain-success-flags",
         "incomeBaselineInstalled = false;\n            liveCoinsInstalled = false;\n            try",
         "try", "exception-does-not-retain-prior-success-flags"),
    )
    results = []
    for label, old, new, expected in changes:
        assert source.count(old) >= 1, label
        directory = out / label
        directory.mkdir()
        changed = directory / original.name
        changed.write_text(source.replace(old, new), encoding="utf-8")
        artifact = directory / "RecoveryCoinMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 38, label
        assert f"SUMMARY checks=38 failures={failures}" in run.stdout, label
        assert ("FAIL", expected) in cases, label
        results.append({"name": label, "command": command, "compileExit": compile_run.returncode,
                        "testCommand": [str(artifact)], "testExit": run.returncode,
                        "expectedFailure": expected, "failures": failures,
                        "source": identity(changed), "artifact": identity(artifact),
                        "compileLog": identity(compile_log), "testLog": identity(log)})
    return results


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "plugin-run", "income-run",
                 "core-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    filename = "EtgMultiplayerCurrency.cs"
    before, current = ((directory / filename).read_text(encoding="utf-8-sig")
                       for directory in (args.before, args.current))
    assert recovery_coin_state(before)["state"] == "original_coin_missing_but_ready"
    assert recovery_coin_state(current)["state"] == "materialization_gates_readiness_only"
    assert recovery_coin_state(current)["verificationCeiling"] == "source_evidence"
    assert recovery_baseline_state(current)["state"] == "prerequisite_gate_only"
    assert recovery_durability_state({
        filename: current, "EtgMultiplayerIncome.cs": (args.current / "EtgMultiplayerIncome.cs").read_text(
            encoding="utf-8-sig")})["state"] == "journal_completion_ack_only"
    mutations, anchors = [], []
    baseline = {str((args.current / filename).resolve()): identity(args.current / filename)["sha256"]}
    for marker in RECOVERY_COIN_SHAPES:
        changed = current.replace(marker, "/* removed */")
        assert recovery_coin_state(changed)["state"] != "materialization_gates_readiness_only", marker
        mutations.append({"removed": marker})
        anchors.append(anchor(args.current.resolve().parent, baseline, args.current.name + "/" + filename,
                              marker.splitlines()[0]))
    gate = "if (!ApplyLiveCoinBaseline(packet, coinOffset, coinCount)) return;"
    changed = current.replace(gate, "").replace("liveCoinsInstalled = true;",
                                                "liveCoinsInstalled = true;\n" + gate)
    assert recovery_coin_state(changed)["state"] != "materialization_gates_readiness_only"
    mutations.append({"moved": gate, "after": "liveCoinsInstalled = true;"})
    runs = []
    for directory, source, failures in ((args.before_run, args.before, 29), (args.after_run, args.current, 0)):
        result, cases = read_run(directory, 38, failures)
        for fixture in ("RecoveryPluginTests.cs", "RecoveryIncomePersistenceTests.cs", "RecoveryLiveCoinTests.cs"):
            assert next(row["sha256"] for row in result["sources"] if Path(row["path"]).name == fixture) \
                == identity(project / "tests" / fixture)["sha256"]
        extracted = extraction(directory, source)
        members = json.loads(Path(extracted["path"]).read_text(encoding="utf-8-sig"))["members"]
        assert {"InstallBaselineCoinState", "ApplyLiveCoinBaseline", "CreateCoinReplica", "DestroyCoinReplica",
                "RequestIncomeBaseline", "WorldCoin", "CoinBaselineCoinSize"} <= {row["member"] for row in members}
        runs.append({"manifest": identity(directory / "result.json"), "cases": cases, "extraction": extracted})
    assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
    controls = {}
    for label, directory, count in (("plugin", args.plugin_run, 114), ("income", args.income_run, 38),
                                    ("core", args.core_run, 30)):
        read_run(directory, count, 0)
        controls[label] = identity(directory / "result.json")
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
    report = {
        "command": sys.argv, "passed": True, "checks": 38, "beforeFailures": 29, "afterFailures": 0,
        "before": recovery_coin_state(before), "current": recovery_coin_state(current), "runs": runs,
        "controls": controls, "build": identity(args.build), "productSourceCount": len(build["sources"]),
        "sourceMutations": mutations, "productMutations": product, "anchors": anchors,
        "faultApplicability": {
            "reorder": "Terminal-before-baseline cannot revive a grounded copy; installer114 retains stale/conflict guards.",
            "loss": "Missing coin presentation keeps baseline requests enabled and throttled; actual datagram loss remains open.",
            "conflicting-duplicate": "Repeated/partial coin installs are idempotent; installer114 tests income conflicts. Conflicting coin-row identity remains open.",
            "wrap": "Open: coin ID exhaustion and terminal cut rollover are not tested by materialization cases.",
            "expiry": "Request throttle tested; transport TTL and multipart expiry remain open.",
            "saturation": "Partial two-coin success tested, not a bound or saturation claim; native spawn budget remains open.",
            "pool-reuse": "Destroyed Unity-style fake-null registry replacement tested; actual Unity reuse/instance-ID reuse remain open.",
            "owner-disappearance": "Installer114 tests unavailable player; actual scene owner lifetime remains open.",
            "floor-change": "Other-floor rows excluded and stale grounded entries removed; actual transition/render lifetime remains open.",
            "recovery": "Previous Ready is revoked for null and throwing spawn; same namespace can retry without recredit.",
        },
        "exceptions": ["Empty baseline requires no asset; other-floor entries are not created.",
                       "Collecting-phase presentation survives pruning and is not respawned as grounded.",
                       "Missing-component orphan is destroyed; spawn exceptions propagate and restore the observation guard."],
        "nativeProbe": {
            "preflight": "Freeze candidate/protocol122/asset hashes and rollback point in authorized isolated pair; separate saves/config; stopped research remains stopped.",
            "cases": ["Remove then restore one exact coin prefab binding; observe pending recovery, bounded requests and one replica per authoritative ID.",
                      "Fail the second allocation, destroy a replica, pool/reuse native IDs and repeat the baseline; check reverse registry, rendering and collision without extra wallet credit.",
                      "Install terminal prefix before stale grounded rows; then change floor while allocations fail and verify old-floor replicas and gameplay gate."],
            "failure": "Stop and roll back only the isolated candidate; retain logs/hashes and leave installed plugins and production saves untouched.",
        },
        "pending": ["Native renderer/collision/pooling and stopped-scope boundary review",
                    "Coin-row conflict/cut wrap, saturation and every remaining provider-to-item mapping",
                    "Full inventory and per-item regression/native acceptance"],
        "protocol": 122, "protocolUnchanged": True, "fullInventoryItemsClosed": 0,
        "nativeUnityExecution": False, "deployed": False, "verifier": identity(__file__),
        "helper": identity(project / "tests/test_recovery_durability_review.py"),
        "rule": identity(project / "tools/sync_audit/review.py"),
    }
    with (args.out / "result.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 38, "beforeFailures": 29, "afterFailures": 0,
                      "productMutations": len(product), "out": str(args.out)}))


if __name__ == "__main__":
    main()
