"""Bind terminal regression to real sources and compile behavioral mutants."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import coin_terminal_state


def mutations(result, out):
    sources = {Path(row["path"]).name: Path(row["path"]) for row in result["sources"]}
    changes = [
        ("local-reallocation", "RecoveryProductMembers.cs",
         "coinTerminals.InstallTerminal(coinId, state, revision)", "coinTerminals.MarkTerminal(coinId, state, 0UL)",
         "3-prior-0-retains-host-revision-above-cut"),
        ("ignore-install-refusal", "RecoveryProductMembers.cs", "if (!installed) return;", "",
         "capacity-refusal-revokes-previous-ready"),
        ("wrong-revision", "EtgMultiplayerIncome.cs",
         "record.Revision = revision;\n            record.AuthoritativeTerminal", "record.Revision = nextRevision;\n            record.AuthoritativeTerminal",
         "3-prior-0-retains-host-revision-above-cut"),
        ("drop-immutable-import", "EtgMultiplayerIncome.cs",
         "if (record.AuthoritativeTerminal) return record.Revision == revision;", "",
         "conflicting-authoritative-revision-99-cannot-redecide-terminal"),
        ("drop-state-conflict", "EtgMultiplayerIncome.cs", "if (record.State != state) return false;", "",
         "conflicting-terminal-never-overwrites-first-decision-or-publishes-ready"),
        ("drop-capacity", "EtgMultiplayerIncome.cs", "if (!found && AtCapacity)", "if (false)",
         "capacity-refusal-revokes-previous-ready"),
        ("forget-authority", "EtgMultiplayerIncome.cs", "record.AuthoritativeTerminal = true;", "record.AuthoritativeTerminal = false;",
         "conflicting-authoritative-revision-101-cannot-redecide-terminal"),
        ("counter-restart", "EtgMultiplayerIncome.cs",
         "revision == uint.MaxValue ? 0u : revision + 1u", "revision == uint.MaxValue ? 1u : revision + 1u",
         "exhausted-local-counter-cannot-wrap-to-zero-or-restart"),
        ("allow-exhausted-allocation", "EtgMultiplayerIncome.cs", "if (!CanAllocateRevision()) return false;", "",
         "exhausted-counter-does-not-mutate-existing-grounded-record"),
        ("allow-zero-revision", "EtgMultiplayerIncome.cs", "coinId == 0u || revision == 0u", "coinId == 0u",
         "zero-authoritative-revision-is-not-local-allocation"),
        ("allow-invalid-state", "EtgMultiplayerIncome.cs",
         "(state != CoinTerminalState.Collected && state != CoinTerminalState.Expired)", "false",
         "invalid-terminal-state-0-cannot-install"),
    ]
    results = []
    for label, filename, old, new, expected in changes:
        source = sources[filename]
        text = source.read_text(encoding="utf-8-sig")
        assert old in text, label
        directory = out / label
        directory.mkdir()
        changed = directory / filename
        changed.write_text(text.replace(old, new), encoding="utf-8")
        artifact = directory / "CoinTerminalMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
        arguments = [str(changed) if arg == str(source) else "-out:" + str(artifact)
                     if arg.startswith("-out:") else arg for arg in arguments]
        command = [result["compiler"]["path"], "-noconfig", *arguments]
        compile_run = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", check=False)
        compile_log = directory / "compile.log"
        compile_log.write_text(compile_run.stdout + compile_run.stderr, encoding="utf-8")
        assert compile_run.returncode == 0, (label, compile_run.stdout, compile_run.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", check=False)
        log = directory / "tests.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 52, label
        assert ("FAIL", expected) in cases and f"SUMMARY checks=52 failures={failures}" in run.stdout, label
        results.append({"label": label, "command": command, "compileExit": compile_run.returncode,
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
        states = []
        runs = []
        for directory, source, failures in ((args.before_run, args.before, 29),
                                             (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 52, failures)
            provenance = extraction(directory, source)
            states.append(coin_terminal_state(*((source / filename).read_text(encoding="utf-8-sig")
                for filename in ("EtgMultiplayerCurrency.cs", "EtgMultiplayerIncome.cs"))))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_terminal_revision_reallocated"
        assert states[1]["state"] == "authoritative_terminal_import_only"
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
                       "sourceCount": len(build["sources"]), "checks": 52, "beforeFailures": 29,
                       "afterFailures": 0, "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helper": identity(project / "tests/test_recovery_durability_review.py"),
                       "verifier": identity(__file__), "protocol": 122, "protocolUnchanged": True,
                       "scope": "Baseline terminal import and local counter refusal only; full cut ordering and caller lifecycle are not closed.",
                       "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 52, "beforeFailures": 29, "productMutations": 11, "out": str(args.out)}))


if __name__ == "__main__":
    main()
