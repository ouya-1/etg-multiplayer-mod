"""Bind the pickup before/after proof and compile mutations of the real prefix."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import COIN_PICKUP_SHAPES, coin_pickup_state


def mutations(result, out):
    path = next(Path(row["path"]) for row in result["sources"] if Path(row["path"]).name == "RecoveryProductMembers.cs")
    text = path.read_text(encoding="utf-8-sig")
    begin = text.index("public static bool CurrencyPickupPrefix(")
    finish = text.index("\n        }", begin) + 10
    body = text[begin:finish]
    changes = [
        ("native-fallback", COIN_PICKUP_SHAPES[5], COIN_PICKUP_SHAPES[5].replace("return false;", "return true;"),
         "refusal-0-never-falls-back-to-native-credit"),
        ("no-observation", "plugin.ObserveWorldCoin(__instance);", "",
         "unobserved-host-touch-enters-team-commit"),
        ("no-pending-rearm", COIN_PICKUP_SHAPES[5], COIN_PICKUP_SHAPES[5].replace(
            "plugin.ResetCoinPickupLatch(__instance);", ""), "refusal-0-retains-retryable-native-and-identity"),
        ("no-loading-guard", "|| gm.IsLoadingLevel", "", "registered-unready-True-cannot-commit"),
        ("no-foyer-guard", "|| gm.IsFoyer", "", "registered-unready-False-cannot-commit"),
        ("no-instance-binding", "!ReferenceEquals(coin.pickup, __instance) || ", "",
         "stale-identity-floor-phase-0-cannot-grant"),
        ("no-floor-binding", "|| coin.floor != (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter)", "",
         "stale-identity-floor-phase-1-cannot-grant"),
        ("no-grounded-binding", "|| coin.phase != CoinPhaseGrounded", "",
         "stale-identity-floor-phase-2-cannot-grant"),
        ("no-ghost-rearm", COIN_PICKUP_SHAPES[8], COIN_PICKUP_SHAPES[8].replace(
            "plugin.ResetCoinPickupLatch(__instance);", ""), "client-ghost-touch-rearms-without-claim"),
        ("no-host-refusal-rearm", COIN_PICKUP_SHAPES[11], "", "registered-terminal-refusal-rearms-host-touch"),
        ("no-client-claim", "plugin.BeginLocalCoinClaim(coin, player);", "",
         "client-registered-touch-uses-product-claim"),
        ("no-host-grant", COIN_PICKUP_SHAPES[10], "", "unobserved-host-touch-enters-team-commit"),
        ("no-meta-exception", "if (__instance.IsMetaCurrency) return true;", "",
         "exception-meta-remains-native"),
        ("no-session-exception", "|| !plugin.sessionStarted", "", "exception-no-session-remains-native"),
    ]
    rows = []
    for label, old, new, expected in changes:
        assert body.count(old) == 1, (label, body.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / path.name
        changed.write_text(text[:begin] + body.replace(old, new) + text[finish:], encoding="utf-8")
        artifact = directory / "CoinPickupMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 37, (label, run.stdout)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=37 failures={failures}" in run.stdout, label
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
        for directory, source, failures in ((args.before_run, args.before, 30), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 37, failures)
            provenance = extraction(directory, source)
            for row in result["sources"]:
                name = Path(row["path"]).name
                if name.startswith("EtgMultiplayer"):
                    assert row["sha256"] == identity(source / name)["sha256"], name
            states.append(coin_pickup_state((source / "EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_unregistered_native_credit_bypass"
        assert states[1]["state"] == "registered_team_pickup_and_retry_only"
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
                       "sourceCount": len(build["sources"]), "checks": 37, "beforeFailures": 30, "afterFailures": 0,
                       "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helpers": [identity(project / "tests" / name) for name in (
                           "test_recovery_durability_review.py", "test_authored_audio_review.py")],
                       "verifier": identity(__file__), "protocol": 124, "protocolUnchanged": True,
                       "scope": states[1]["scope"], "comparisonBoundary":
                       "Same fixtures, protocol, compiler, references and 37 case identities. Actual pickup prefix, "
                       "observation, registration, terminal, grant wallet and client claim. Unity native collision, "
                       "flight rendering, packet delivery and journal I/O are fixture boundaries.", "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 37, "beforeFailures": 30,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
