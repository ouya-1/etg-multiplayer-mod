"""Validate matched live-admission product runs and compiled branch mutations."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import COIN_ADMISSION_SHAPES, coin_admission_state


def mutations(result, out):
    source = next(Path(row["path"]) for row in result["sources"]
                  if Path(row["path"]).name == "RecoveryProductMembers.cs")
    text = source.read_text(encoding="utf-8-sig")
    guard = COIN_ADMISSION_SHAPES[1]
    changes = [
        ("ignore-admission", guard, guard.replace("!coinTerminals.MarkGrounded(coinId, revision)", "false"),
         "ready-0-prior-0-ledger-refusal-cannot-publish-ready"),
        ("always-refuse", guard, guard.replace("!coinTerminals.MarkGrounded(coinId, revision)", "true"),
         "exception-known-grounded-member-needs-no-new-slot"),
        ("skip-pending", guard, guard.replace("complete = false;", ""),
         "ready-1-prior-0-ledger-refusal-cannot-publish-ready"),
        ("skip-refusal-continue", guard, guard.replace("continue;", ""),
         "ready-0-prior-0-refusal-does-not-allocate-or-replace"),
        ("skip-repair-request", guard, guard.replace('RequestIncomeBaseline("live-coin-ledger");', ""),
         "ready-0-prior-0-refusal-requests-repair-without-extra-income"),
        ("skip-hold-count", guard, guard.replace("coinTerminalCapacityHolds++;", ""),
         "ready-0-prior-0-refusal-preserves-bounded-ledger"),
        ("discard-wire-revision", guard, guard.replace("MarkGrounded(coinId, revision)", "MarkGrounded(coinId, 1u)"),
         "ledger-revision-refusal-visible-0-cannot-bypass-admission"),
        ("skip-existing-admission", guard, guard.replace("if (!coinTerminals", "if (existing == null && !coinTerminals"),
         "ready-0-prior-1-ledger-refusal-cannot-publish-ready"),
        ("ignore-terminal", "if (coinTerminals.IsTerminal(coinId))", "if (false)",
         "exception-terminal-wins-even-at-capacity"),
        ("ignore-floor", "if (floor != (ushort)(IsClient ? myFloor : hostFloorCounter)) continue;", "",
         "exception-foreign-floor-needs-no-ledger-slot"),
        ("recreate-known", COIN_ADMISSION_SHAPES[2],
         "if (existing.phase != CoinPhaseGrounded) continue;",
         "exception-known-grounded-member-needs-no-new-slot"),
    ]
    results = []
    for label, old, new, expected in changes:
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / source.name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        artifact = directory / "CoinAdmissionMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 55, (label, run.stdout)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=55 failures={failures}" in run.stdout, label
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
        for directory, source, failures in ((args.before_run, args.before, 49), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 55, failures)
            provenance = extraction(directory, source)
            states.append(coin_admission_state((source / "EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_live_ledger_refusal_ignored"
        assert states[1]["state"] == "live_ledger_admission_gate_only"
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
                       "sourceCount": len(build["sources"]), "checks": 55, "beforeFailures": 49,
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
    print(json.dumps({"passed": True, "checks": 55, "beforeFailures": 49,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
