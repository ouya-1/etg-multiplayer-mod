"""Bind lifecycle regressions to product spans, API compilation and real mutants."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from test_coin_host_cut_review import retry_extraction
from review import coin_expiry_state


def tick_extraction(directory, source, name, marker):
    path = directory / (name + ".identity.json")
    manifest = json.loads(path.read_text(encoding="utf-8-sig"))
    for key in ("source", "extractor", "output"):
        verify(manifest[key])
    assert Path(manifest["source"]["path"]).resolve() == (source / "EtgMultiplayerCurrency.cs").resolve()
    with Path(manifest["source"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        text = stream.read().encode("utf-16-le")
    start, length = manifest["start"], manifest["length"]
    assert type(start) is int and type(length) is int and start >= 0 and length > 0
    span = text[start * 2:(start + length) * 2].decode("utf-16-le")
    assert marker in span
    with Path(manifest["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        assert stream.read() == manifest["prefix"] + span + manifest["suffix"]
    return identity(path)


def mutations(result, out):
    paths = {Path(row["path"]).name: Path(row["path"]) for row in result["sources"]}
    product = paths["RecoveryProductMembers.cs"]
    flight = paths["CoinFlightNullProduct.cs"]
    expiry = paths["CoinExpiryProduct.cs"]
    transfer = paths["EtgMultiplayerCoinBaselineTransfer.cs"]
    retire = "private void RetireCoinView("
    expire = "private bool TryExpireWorldCoin("
    reset = "private void WorldCoinReset("
    clear = "private void ClearWorldCoins("
    changes = [
        ("no-terminal-transition", product, expire,
         "coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL)", "false",
         "native-expiry-publishes-new-terminal"),
        ("no-existing-terminal", product, expire, "|| coinTerminals.IsTerminal(coin.coinId)", "",
         "collected-decision-is-not-republished-as-expired"),
        ("ignore-refusal", product, expire, "if (!complete)", "if (false)",
         "refused-expiry-retains-unresolved-identity"),
        ("publish-before-confirmation", product, expire, "coinBaselineDeliveries.Clear();",
         "HostAnnounceCoinRemoval(coin.coinId); coinBaselineDeliveries.Clear();",
         "refused-expiry-cannot-publish-grounded-revision-as-removal"),
        ("keep-stale-deliveries", product, expire, "coinBaselineDeliveries.Clear();", "",
         "refused-expiry-invalidates-stale-deliveries"),
        ("forget-pending-expiry", product, expire, "pendingCoinExpirations.Add(coin.coinId)", "true",
         "unresolved-expiry-holds-new-and-queued-baselines"),
        ("never-release-pending", product, expire, "pendingCoinExpirations.Remove(coin.coinId);", "",
         "authoritative-repair-releases-pending-expiry"),
        ("republish-collected-as-expired", product, expire, "&& state == CoinTerminalState.Expired", "",
         "collected-decision-is-not-republished-as-expired"),
        ("keep-fake-null-index", product, retire, "if (pair.Value == coin.coinId)", "if (false)",
         "native-fake-null-clears-reverse-index"),
        ("destroy-rebound-owner", product, retire, "&& owner == coin.coinId", "",
         "exception-retired-flight-cannot-destroy-rebound-object"),
        ("keep-detached-reference", product, retire, "coin.pickup = null;", "",
         "active-flight-lost-owner-False-stops-before-motion"),
        ("reset-leaves-flight-view", product, reset,
         "foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);", "",
         "branch-reset-destroys-detached-flight"),
        ("floor-leaves-flight-view", product, clear,
         "foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);", "",
         "floor-clear-destroys-detached-collection-flight"),
        ("reset-keeps-removal-retries", product, reset, "coinRemoveResends.Clear();", "",
         "new-branch-reset-drops-old-removal-retries"),
        ("floor-keeps-claims", product, clear, "clientClaims.Clear();", "",
         "floor-clear-drops-old-delivery-and-claim-work"),
        ("client-invents-expiry", product, clear,
         "if (hosting)\n            {\n                foreach (WorldCoin coin",
         "if (true)\n            {\n                foreach (WorldCoin coin",
         "client-floor-clear-cannot-invent-terminal-authority"),
        ("flight-null-keeps-index", flight, "", "RetireCoinView(flight.coin); coinFlights.RemoveAt(i);",
         "coinFlights.RemoveAt(i);", "native-destroyed-flight-retires-managed-index"),
        ("flight-ignores-owner", flight, "",
         "if (!coinIdByObject.TryGetValue(flight.coin.pickup.GetInstanceID(), out viewOwner)\n"
         "                    || viewOwner != flight.coin.coinId)", "if (false)",
         "active-flight-lost-owner-False-stops-before-motion"),
        ("client-expires-authority", expiry, "",
         "hosting && now - coinExpiryScanAt > CoinExpiryScanSeconds",
         "now - coinExpiryScanAt > CoinExpiryScanSeconds", "exception-client-tick-cannot-expire-authority"),
        ("no-expiry-interval", expiry, "", "now - coinExpiryScanAt > CoinExpiryScanSeconds", "true",
         "exception-expiry-scan-keeps-interval-bound"),
        ("queue-ignores-pending", transfer, "private void QueueCoinBaseline(",
         "if (pendingCoinExpirations.Count != 0) return;", "",
         "unresolved-expiry-holds-new-and-queued-baselines"),
    ]
    rows = []
    for label, path, start, old, new, expected in changes:
        text = path.read_text(encoding="utf-8-sig")
        begin = text.index(start) if start else 0
        finish = text.index("\n        }", begin) + 10 if start else len(text)
        body = text[begin:finish]
        assert body.count(old) == 1, (label, body.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / path.name
        changed.write_text(text[:begin] + body.replace(old, new) + text[finish:], encoding="utf-8")
        artifact = directory / "CoinExpiryMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 36, (label, run.stdout)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=36 failures={failures}" in run.stdout, label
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
        for directory, source, failures in ((args.before_run, args.before, 18), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 36, failures)
            provenance = extraction(directory, source)
            ticks = [
                retry_extraction(directory, source),
                tick_extraction(directory, source, "CoinExpiryProduct.cs",
                                "if (hosting && now - coinExpiryScanAt > CoinExpiryScanSeconds)"),
                tick_extraction(directory, source, "CoinFlightNullProduct.cs", "CoinFlight flight = coinFlights[i];"),
            ]
            for row in result["sources"]:
                name = Path(row["path"]).name
                if name.startswith("EtgMultiplayer"):
                    assert row["sha256"] == identity(source / name)["sha256"], name
            states.append(coin_expiry_state({name: (source / name).read_text(encoding="utf-8-sig")
                                            for name in ("EtgMultiplayerCurrency.cs",
                                                         "EtgMultiplayerCoinBaselineTransfer.cs")}))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance,
                         "tickExtractions": ticks, "cases": cases})
        assert states[0]["state"] == "original_unchecked_expiry_and_floor_retirement"
        assert states[1]["state"] == "confirmed_expiry_and_identity_safe_retirement_only"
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
        assert identity(args.before / "EtgMultiplayerProtocol.cs")["sha256"] == identity(
            args.current / "EtgMultiplayerProtocol.cs")["sha256"]
        report.update({"states": states, "runs": runs, "build": identity(args.build),
                       "sourceCount": len(build["sources"]), "checks": 36, "beforeFailures": 18, "afterFailures": 0,
                       "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helpers": [identity(project / "tests" / name) for name in (
                           "test_recovery_durability_review.py", "test_authored_audio_review.py",
                           "test_coin_host_cut_review.py")],
                       "verifier": identity(__file__), "protocol": 124, "protocolUnchanged": True,
                       "scope": states[1]["scope"], "comparisonBoundary":
                       "Same fixtures, compiler, references, protocol and 36 case identities. Actual expiry, "
                       "floor/reset, terminal, native-view retirement and snapshot paths; exact TickCurrency "
                       "statements precede flight motion. Unity fake-null/destruction, rendering, network "
                       "delivery and external authoritative recovery are fixture boundaries.", "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 36, "beforeFailures": 18,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
