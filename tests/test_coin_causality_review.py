"""Bind terminal-causality regressions to actual product, compiler and API inputs."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import COIN_CAUSALITY_SHAPES, coin_causality_state


def mutations(result, out):
    income = next(Path(row["path"]) for row in result["sources"]
                  if Path(row["path"]).name == "EtgMultiplayerIncome.cs")
    text = income.read_text(encoding="utf-8-sig")
    changes = []
    for index, prefix, variable, field in (
            (1, "direct", "revision", "record"), (2, "baseline", "incoming.Revision", "prior")):
        start, end, marker = COIN_CAUSALITY_SHAPES[index]
        state = "state" if index == 1 else "incoming.State"
        expected = (lambda s, r: f"direct-{s}-{r}-preflight-agrees") if index == 1 else (
            lambda s, r: f"baseline-{s}-0-{r}-refused-before-reclamation")
        changes.extend([
            (prefix + "-no-guard", start, end, marker, "", expected(3, 9)),
            (prefix + "-equal-accepted", start, end, marker,
             marker.replace(variable + " <=", variable + " <"), expected(3, 10)),
            (prefix + "-expired-only", start, end, marker,
             marker.replace("if (found", f"if ({state} == CoinTerminalState.Expired && found"), expected(3, 9)),
            (prefix + "-collected-only", start, end, marker,
             marker.replace("if (found", f"if ({state} == CoinTerminalState.Collected && found"), expected(4, 9)),
            (prefix + "-reversed-order", start, end, marker,
             marker.replace(variable + " <=", variable + " >="),
             "direct-3-11-preflight-agrees" if index == 1 else "exception-newer-terminal-3-0"),
            (prefix + "-reject-provisional", start, end, marker,
             marker.replace(f" && {field}.State == CoinTerminalState.Grounded", ""),
             "exception-provisional-counter-3" if index == 1 else "exception-baseline-provisional-counter-3"),
        ])
    rows = []
    for label, start, end, old, new, expected in changes:
        begin, finish = text.index(start), text.index(end, text.index(start))
        body = text[begin:finish]
        assert body.count(old) == 1 and old != new, label
        directory = out / label
        directory.mkdir()
        changed = directory / income.name
        changed.write_text(text[:begin] + body.replace(old, new) + text[finish:], encoding="utf-8")
        artifact = directory / "CoinCausalityMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
        arguments = [str(changed) if arg == str(income) else "-out:" + str(artifact)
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 60, (
            label, run.stdout, run.stderr)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=60 failures={failures}" in run.stdout, label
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
        for directory, source, failures in ((args.before_run, args.before, 41), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 60, failures)
            provenance = extraction(directory, source)
            states.append(coin_causality_state((source / "EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig")))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_terminal_writes_without_grounded_order"
        assert states[1]["state"] == "grounded_to_terminal_causality_only"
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
        assert identity(args.before / "EtgMultiplayerProtocol.cs")["sha256"] == identity(
            args.current / "EtgMultiplayerProtocol.cs")["sha256"]
        report.update({"states": states, "runs": runs, "build": identity(args.build), "sourceCount": len(build["sources"]),
                       "checks": 60, "beforeFailures": 41, "afterFailures": 0,
                       "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helpers": [identity(project / "tests" / name) for name in (
                           "test_recovery_durability_review.py", "test_authored_audio_review.py")],
                       "verifier": identity(__file__), "protocol": 124, "protocolUnchanged": True,
                       "scope": states[1]["scope"], "comparisonBoundary":
                       "Same fixtures, protocol, compiler, references and 60 case identities. Actual ledger and Roslyn-extracted spawn, chunk receiver, baseline/wallet and live installation; Unity allocation, transport and journal I/O are fixture boundaries.",
                       "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 60, "beforeFailures": 41,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
