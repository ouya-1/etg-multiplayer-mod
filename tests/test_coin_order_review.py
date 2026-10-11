"""Bind actual spawn/remove regressions to frozen sources and test compiled mutations."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import COIN_ORDER_SHAPES, coin_order_state


def mutations(result, out):
    source = next(Path(row["path"]) for row in result["sources"]
                  if Path(row["path"]).name == "RecoveryProductMembers.cs")
    text = source.read_text(encoding="utf-8-sig")
    cut, _, grounded, refusal = COIN_ORDER_SHAPES
    changes = [
        ("spawn-cut", "HandleCoinSpawn", cut, cut.replace("revision <= coinTerminals.CutRevision", "false"),
         "spawned-0-compacted-cut-refuses-spawn-99"),
        ("spawn-equal-cut", "HandleCoinSpawn", cut, cut.replace("revision <=", "revision <"),
         "spawned-0-compacted-cut-refuses-spawn-100"),
        ("spawn-zero-id", "HandleCoinSpawn", cut, cut.replace("coinId == 0u || ", ""),
         "invalid-id-or-revision-0-does-not-enter-ledger"),
        ("remove-cut", "HandleCoinRemove", cut, cut.replace("revision <= coinTerminals.CutRevision", "false"),
         "exception-baseline-survivor-below-cut-ignores-old-remove"),
        ("remove-grounded", "HandleCoinRemove", grounded, grounded.replace("revision <=", "revision <"),
         "remove-2-cannot-precede-grounded-revision"),
        ("remove-local-revision", "HandleCoinRemove", refusal,
         refusal.replace("InstallTerminal(coinId, CoinTerminalState.Expired, revision)", "MarkTerminal(coinId, CoinTerminalState.Expired, 0UL)"),
         "spawned-0-remove-installs-host-revision-before-destroy"),
        ("ignore-refusal", "HandleCoinRemove", refusal, refusal.replace("!coinTerminals.InstallTerminal(coinId, CoinTerminalState.Expired, revision)", "false"),
         "full-ready-0-visible-0-refused-remove-revokes-ready-and-requests"),
        ("forget-income-pending", "HandleCoinRemove", refusal, refusal.replace("incomeBaselineInstalled = false;", ""),
         "full-ready-0-visible-0-refused-remove-revokes-ready-and-requests"),
        ("forget-live-pending", "HandleCoinRemove", refusal, refusal.replace("liveCoinsInstalled = false;", ""),
         "full-ready-0-visible-0-refused-remove-revokes-ready-and-requests"),
        ("forget-cancel", "HandleCoinRemove", refusal,
         refusal.replace('recoveryReadiness.CancelInstall("coin-remove-incomplete");', "{}"),
         "full-ready-1-visible-0-refused-remove-revokes-ready-and-requests"),
        ("forget-request", "HandleCoinRemove", refusal, refusal.replace('RequestIncomeBaseline("coin-remove-ledger");', ""),
         "full-ready-0-visible-0-refused-remove-revokes-ready-and-requests"),
        ("destroy-on-refusal", "HandleCoinRemove", refusal, refusal.replace("return;", ""),
         "full-ready-0-visible-1-refusal-does-not-mutate-untracked-copy"),
        ("forget-capacity-count", "HandleCoinRemove", refusal, refusal.replace("coinTerminalCapacityHolds++;", ""),
         "full-ready-0-visible-0-repair-request-throttled"),
    ]
    results = []
    for label, owner, old, new, expected in changes:
        start = text.index("private void " + owner + "(")
        end = text.index("\n        private ", start + 1)
        body = text[start:end]
        assert body.count(old) == 1, (label, body.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / source.name
        changed.write_text(text[:start] + body.replace(old, new) + text[end:], encoding="utf-8")
        artifact = directory / "CoinOrderMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 51, (label, run.stdout)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=51 failures={failures}" in run.stdout, label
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
        for directory, source, failures in ((args.before_run, args.before, 38), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 51, failures)
            provenance = extraction(directory, source)
            states.append(coin_order_state((source / "EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_remove_revision_ignored_and_spawn_cut_missing"
        assert states[1]["state"] == "incremental_spawn_remove_order_gate_only"
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        before_result = json.loads((args.before_run / "result.json").read_text(encoding="utf-8-sig"))
        for name in ("runner", "compiler"):
            assert before_result[name]["sha256"] == result[name]["sha256"]
        for row in result["sources"]:
            if Path(row["path"]).parent == project / "tests":
                assert next(old["sha256"] for old in before_result["sources"]
                            if Path(old["path"]).name == Path(row["path"]).name) == row["sha256"]
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and not build["nativeRuntime"]
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "runner", "response", "log", "artifact"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        assert (args.before / "EtgMultiplayerProtocol.cs").read_bytes() == (args.current / "EtgMultiplayerProtocol.cs").read_bytes()
        report.update({"states": states, "runs": runs, "build": identity(args.build),
                       "sourceCount": len(build["sources"]), "checks": 51, "beforeFailures": 38,
                       "afterFailures": 0, "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helper": identity(project / "tests/test_recovery_durability_review.py"),
                       "verifier": identity(__file__), "protocol": 122, "protocolUnchanged": True,
                       "scope": states[1]["scope"], "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 51, "beforeFailures": 38,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
