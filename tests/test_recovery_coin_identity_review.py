"""Matched receiver execution and compiled mutations; no native acceptance."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import (RECOVERY_COIN_IDENTITY_SHAPES, anchor, recovery_coin_identity_state,
                    recovery_coin_state, recovery_baseline_state, recovery_durability_state)


def product_mutations(result, out):
    original = next(Path(row["path"]) for row in result["sources"]
                    if Path(row["path"]).name == "RecoveryProductMembers.cs")
    source = original.read_text(encoding="utf-8-sig")
    compare = "if (packet[first + field] != packet[at + field]) return false;"
    changes = [
        ("bypass-preflight", "if (!ValidateLiveCoinBaselineRows(packet, coinOffset, coinCount))",
         "if (false)", "fresh-resource-reject-before-wallet-namespace-and-ack"),
        ("reject-identical", compare, "return false;", "identical-duplicate-is-accepted-once"),
        ("compare-padding", "field < CoinBaselineCoinSize - 2", "field < CoinBaselineCoinSize",
         "reserved-padding-is-not-semantic-identity"),
        ("drop-retry-request", 'RequestIncomeBaseline("conflicting-coin-baseline");', "{ }",
         "fresh-resource-reject-before-wallet-namespace-and-ack"),
    ]
    for field, start, end in (("resource", 4, 6), ("amount", 6, 8), ("position-x", 8, 12),
                              ("position-y", 12, 16), ("revision", 16, 20), ("source-event", 20, 28),
                              ("ordinal", 28, 32), ("floor", 32, 34)):
        changes.append(("ignore-" + field, compare,
                        f"if ((field < {start} || field >= {end}) && packet[first + field] != packet[at + field]) return false;",
                        "fresh-" + field + "-reject-before-wallet-namespace-and-ack"))
    results = []
    for label, old, new, expected in changes:
        assert source.count(old) == 1, label
        directory = out / label
        directory.mkdir()
        changed = directory / original.name
        changed.write_text(source.replace(old, new), encoding="utf-8")
        artifact = directory / "RecoveryCoinIdentityMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 68, label
        assert f"SUMMARY checks=68 failures={failures}" in run.stdout, label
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
                 "coin-run", "core-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    filename = "EtgMultiplayerCurrency.cs"
    before, current = ((directory / filename).read_text(encoding="utf-8-sig")
                       for directory in (args.before, args.current))
    assert recovery_coin_identity_state(before)["state"] == "original_conflicting_coin_rows_accepted"
    assert recovery_coin_identity_state(current)["state"] == "coin_row_identity_preflight_only"
    assert recovery_coin_identity_state(current)["verificationCeiling"] == "source_evidence"
    assert recovery_coin_state(current)["state"] == "materialization_gates_readiness_only"
    assert recovery_baseline_state(current)["state"] == "prerequisite_gate_only"
    assert recovery_durability_state({
        filename: current, "EtgMultiplayerIncome.cs": (args.current / "EtgMultiplayerIncome.cs").read_text(
            encoding="utf-8-sig")})["state"] == "journal_completion_ack_only"
    mutations, anchors = [], []
    baseline = {str((args.current / filename).resolve()): identity(args.current / filename)["sha256"]}
    for marker in RECOVERY_COIN_IDENTITY_SHAPES:
        changed = current.replace(marker, "/* removed */")
        assert recovery_coin_identity_state(changed)["state"] != "coin_row_identity_preflight_only", marker
        mutations.append({"removed": marker})
        anchors.append(anchor(args.current.resolve().parent, baseline, args.current.name + "/" + filename,
                              marker.splitlines()[0]))
    runs = []
    for directory, source, failures in ((args.before_run, args.before, 48), (args.after_run, args.current, 0)):
        result, cases = read_run(directory, 68, failures)
        for fixture in ("RecoveryPluginTests.cs", "RecoveryIncomePersistenceTests.cs",
                        "RecoveryLiveCoinTests.cs", "RecoveryCoinIdentityTests.cs"):
            assert next(row["sha256"] for row in result["sources"] if Path(row["path"]).name == fixture) \
                == identity(project / "tests" / fixture)["sha256"]
        extracted = extraction(directory, source)
        members = json.loads(Path(extracted["path"]).read_text(encoding="utf-8-sig"))["members"]
        names = {row["member"] for row in members}
        assert {"HandleCoinBaseline", "InstallBaselineCoinState", "ApplyLiveCoinBaseline", "CreateCoinReplica",
                "DestroyCoinReplica", "RequestIncomeBaseline", "WorldCoin", "CoinBaselineCoinSize"} <= names
        assert ("ValidateLiveCoinBaselineRows" in names) == (failures == 0)
        runs.append({"manifest": identity(directory / "result.json"), "cases": cases, "extraction": extracted})
    assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
    controls = {}
    for label, directory, count in (("plugin", args.plugin_run, 114), ("income", args.income_run, 38),
                                    ("coins", args.coin_run, 38), ("core", args.core_run, 30)):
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
        "command": sys.argv, "passed": True, "checks": 68, "beforeFailures": 48, "afterFailures": 0,
        "before": recovery_coin_identity_state(before), "current": recovery_coin_identity_state(current),
        "runs": runs, "controls": controls, "build": identity(args.build),
        "productSourceCount": len(build["sources"]), "sourceMutations": mutations,
        "productMutations": product, "anchors": anchors,
        "faultApplicability": {
            "reorder": "Within-packet conflict is rejected regardless of content field; cross-packet revision/cut ordering remains open.",
            "loss": "A rejected packet requests a baseline without credit, then valid retry succeeds; actual datagram loss remains open.",
            "conflicting-duplicate": "Eight semantic fields in fresh/Ready states preserve wallet, namespace, terminal prefix, replica and readiness before rejection.",
            "wrap": "Not closed: this check compares identities, not serial ordering; coin-ID exhaustion and terminal-cut rollover remain open.",
            "expiry": "Immediate retry requests are throttled; packet TTL and multipart expiry remain open.",
            "saturation": "Not closed: dictionary allocation is bounded by wire count, but maximal input, memory and native spawn saturation require separate tests.",
            "pool-reuse": "Ready conflict preserves the existing replica; actual Unity pool and instance-ID reuse remain open.",
            "owner-disappearance": "Installer114 retains unavailable-player controls; native owner lifetime remains open.",
            "floor-change": "Conflicting floor fields reject before mutation; actual transitions and cross-floor pruning remain separate.",
            "recovery": "Fresh and already-Ready namespaces reject without partial mutation; valid retry installs once with no extra wallet credit.",
        },
        "exceptions": ["Identical duplicate rows are accepted once; bytes 34-35 are reserved, not semantic identity.",
                       "Distinct IDs with equal contents are separate coins; an empty baseline is valid."],
        "nativeProbe": {
            "preflight": "Freeze source/DLL/protocol122/assets and rollback point in an authorized isolated pair with separate saves/config; do not restart stopped research.",
            "cases": ["Inject a conflicting same-ID row after envelope validation for each semantic field, both during join and after Ready; capture wallet, namespace, terminal set, requests and replica count.",
                      "Retry identical, reserved-padding-only and corrected rows; assert one visible replica per ID, no extra wallet credit and bounded request frequency.",
                      "Repeat during native floor loading and replica pool reuse; retain old failures until these exact frozen versions pass."],
            "failure": "Stop and roll back only the isolated candidate to its recorded point; preserve evidence and leave production saves/plugins untouched.",
        },
        "pending": ["Cross-packet coin revision/cut ordering, wrap, saturation and remaining recovery providers",
                    "Full semantic inventory, per-item regressions and isolated native acceptance"],
        "protocol": 122, "protocolUnchanged": True, "fullInventoryItemsClosed": 0,
        "nativeUnityExecution": False, "deployed": False, "verifier": identity(__file__),
        "helper": identity(project / "tests/test_recovery_durability_review.py"),
        "rule": identity(project / "tools/sync_audit/review.py"),
    }
    with (args.out / "result.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 68, "beforeFailures": 48, "afterFailures": 0,
                      "productMutations": len(product), "out": str(args.out)}))


if __name__ == "__main__":
    main()
