"""Verify namespace regressions against source spans and compiled product mutations."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from test_coin_host_cut_review import retry_extraction
from test_coin_expiry_review import tick_extraction
from review import COIN_NAMESPACE_SHAPES, coin_namespace_state


def mutations(result, out):
    paths = {Path(row["path"]).name: Path(row["path"]) for row in result["sources"]}
    namespace = paths["EtgMultiplayerCoinNamespace.cs"]
    product = paths["RecoveryProductMembers.cs"]
    transfer = paths["EtgMultiplayerCoinBaselineTransfer.cs"]
    income = paths["EtgMultiplayerIncome.cs"]
    roll = "private bool TryRolloverHostCoins("
    accept = "private bool AcceptCoinPacket("
    changes = [
        ("no-generation-advance", namespace, roll, "coinNamespace++;", "",
         "exhausted-authority-rolls-over", "rollover-live-revision-is-above-retired-cut"),
        ("future-event-admitted", namespace, accept, "generation == coinNamespace", "generation >= coinNamespace",
         "future-event-requires-complete-baseline"),
        ("old-event-admitted", namespace, accept, "generation == coinNamespace", "generation <= coinNamespace",
         "late-old-spawn-above-new-cut-cannot-resurrect"),
        ("future-event-no-hold", namespace, accept, "HoldCoinGrant();", "",
         "future-event-requires-complete-baseline"),
        ("covered-grant-no-ack", namespace, accept, "SendIncomeAck(commit.CommitSeq, WalletAckState());", "",
         "covered-old-grant-acks-without-terminal-or-wallet-replay"),
        ("covered-grant-recredit", namespace, accept, "SendIncomeAck(commit.CommitSeq, WalletAckState());",
         "GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency++; SendIncomeAck(commit.CommitSeq, WalletAckState());",
         "covered-old-grant-acks-without-terminal-or-wallet-replay"),
        ("no-exhaustion-gate", namespace, roll, "!coinTerminals.RevisionExhausted || ", "",
         "ordinary-revision-does-not-roll"),
        ("no-floor-proof", namespace, roll, "coin.floor != hostFloorCounter", "false",
         "invalid-proof-or-role-1-cannot-reset-authority"),
        ("no-revision-proof", namespace, roll, "coin.revision != record.Revision", "false",
         "invalid-proof-or-role-0-cannot-reset-authority"),
        ("no-finite-proof", namespace, roll, "float.IsNaN(coin.position.x)", "false",
         "invalid-proof-or-role-2-cannot-reset-authority"),
        ("no-host-role", namespace, roll, "!hosting || ", "",
         "invalid-proof-or-role-4-cannot-reset-authority"),
        ("no-session-role", namespace, roll, "!sessionStarted || ", "",
         "invalid-proof-or-role-5-cannot-reset-authority"),
        ("snapshot-old-generation", namespace, roll, "BuildCoinBaseline(replacement, coinNamespace + 1)",
         "BuildCoinBaseline(replacement, coinNamespace)", "complete-baseline-installs-namespace-and-retains-replica"),
        ("reset-income-on-roll", namespace, roll, "coinNamespace++;",
         "coinNamespace++; incomeLedger.CommitSeq = 0; incomeLedger.TotalCommitted = 0;",
         "rollover-preserves-income-and-pending-delivery"),
        ("recycle-coin-ids", namespace, roll, "coinNamespace++;", "coinNamespace++; nextCoinId = 1;",
         "post-rollover-registration-does-not-recycle-id"),
        ("keep-pending-expiry", namespace, roll, "pendingCoinExpirations.Clear();", "",
         "rollover-resolves-pending-expiry-without-minting-income"),
        ("skip-third-peer", namespace, roll, "slot <= 3", "slot <= 2",
         "rollover-supersedes-all-peers-with-one-immutable-snapshot"),
        ("no-empty-revision-reservation", income, "internal static CoinTerminalLedger CreateNamespace(",
         "nextRevision = 2", "nextRevision = 1", "empty-rollover-first-new-spawn-is-above-cut-and-materializes"),
        ("no-transfer-tick-recovery", transfer, "private void TickCoinBaselineTransfers(",
         "TryRolloverHostCoins();", "", "actual-entry-1-recovers-exhaustion"),
        ("no-grant-entry-recovery", product, "private void GrantTeamIncome(",
         "TryRolloverHostCoins();", "", "actual-entry-2-recovers-exhaustion"),
        ("no-native-admission-recovery", transfer, "private bool TryAdvanceHostCoinCut(",
         "TryRolloverHostCoins();", "", "actual-entry-3-recovers-exhaustion"),
        ("reuse-old-terminal-ledger", product, "private bool TryPrepareBaselineCoinState(",
         "installingCoinNamespace > coinNamespace\n                ? new CoinTerminalLedger() : coinTerminals",
         "coinTerminals", "replacement-retires-absent-old-namespace-state"),
    ]
    rows = []
    for change in changes:
        label, path, start, old, new, *expected = change
        text = path.read_text(encoding="utf-8-sig")
        begin = text.index(start)
        finish = text.index("\n        }", begin) + 10
        body = text[begin:finish]
        assert body.count(old) == 1 and old != new, (label, body.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / path.name
        changed.write_text(text[:begin] + body.replace(old, new) + text[finish:], encoding="utf-8")
        artifact = directory / "CoinNamespaceMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
        assert arguments.count(str(path)) == 1
        arguments = [str(changed) if arg == str(path) else "-out:" + str(artifact)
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 59, (
            label, run.stdout, run.stderr)
        assert any(("FAIL", name) in cases for name in expected), (label, expected)
        assert f"SUMMARY checks=59 failures={failures}" in run.stdout, label
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode,
                     "testCommand": [str(artifact)], "testExit": run.returncode, "expectedFailure": expected,
                     "failures": failures, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log)})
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
        for directory, source, failures in ((args.before_run, args.before, 37), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 59, failures)
            provenance = extraction(directory, source)
            ticks = [retry_extraction(directory, source),
                     tick_extraction(directory, source, "CoinExpiryProduct.cs",
                                     "if (hosting && now - coinExpiryScanAt > CoinExpiryScanSeconds)"),
                     tick_extraction(directory, source, "CoinFlightNullProduct.cs", "CoinFlight flight = coinFlights[i];")]
            for row in result["sources"]:
                name = Path(row["path"]).name
                if name.startswith("EtgMultiplayer"):
                    assert row["sha256"] == identity(source / name)["sha256"], name
            states.append(coin_namespace_state({name: (source / name).read_text(encoding="utf-8-sig")
                                                for name in COIN_NAMESPACE_SHAPES if (source / name).exists()}))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance,
                         "tickExtractions": ticks, "cases": cases})
        assert states[0]["state"] == "original_exhaustion_without_coin_namespace"
        assert states[1]["state"] == "versioned_coin_namespace_replacement_only"
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        before_result = json.loads((args.before_run / "result.json").read_text(encoding="utf-8-sig"))
        for name in ("runner", "compiler"):
            assert before_result[name]["sha256"] == result[name]["sha256"]
        for row in result["sources"]:
            if Path(row["path"]).parent == project / "tests":
                assert next(old["sha256"] for old in before_result["sources"]
                            if Path(old["path"]).name == Path(row["path"]).name) == row["sha256"]
        assert result["references"] == before_result["references"]
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and not build["nativeRuntime"]
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "runner", "response", "log", "artifact"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        assert build["runner"]["sha256"] == result["runner"]["sha256"]
        for source, revision in ((args.before, 124), (args.current, 125)):
            assert "public const byte Revision = " + str(revision) + ";" in (
                source / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
        report.update({"states": states, "runs": runs, "build": identity(args.build), "sourceCount": len(build["sources"]),
                       "checks": 59, "beforeFailures": 37, "afterFailures": 0,
                       "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helpers": [identity(project / "tests" / name) for name in (
                           "test_recovery_durability_review.py", "test_authored_audio_review.py",
                           "test_coin_host_cut_review.py", "test_coin_expiry_review.py")],
                       "verifier": identity(__file__), "protocolBefore": 124, "protocol": 125,
                       "scope": states[1]["scope"], "comparisonBoundary":
                       "Same fixture, compiler, references and 59 named cases; explicitly different versioned wire. "
                       "Actual namespace, ledger, host entry, grant, snapshot and extracted install/lifecycle paths. "
                       "Unity allocation, transport, journal and ACK capture remain fixture boundaries.",
                       "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 59, "beforeFailures": 37,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
