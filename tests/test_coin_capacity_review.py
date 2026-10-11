"""Match receiver capacity regressions, compiled mutants and real API identities."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import coin_capacity_state


def mutations(result, out):
    paths = {Path(row["path"]).name: Path(row["path"]) for row in result["sources"]}
    product = paths["RecoveryProductMembers.cs"]
    income = paths["EtgMultiplayerIncome.cs"]
    changes = [
        ("no-existing-ledger", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "candidate.InstallPreparedBaseline(this);", "", "invalid-0-no-destructive-reclamation"),
        ("ignore-duplicate", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (prior.State != incoming.State || prior.Revision != incoming.Revision) return false;",
         "", "terminal-prefix-duplicate-1-atomic"),
        ("ignore-terminal-state", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (prior.State != incoming.State\n", "if (false\n", "invalid-0-no-wallet-before-validation"),
        ("ignore-authority-revision", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "|| (prior.AuthoritativeTerminal && prior.Revision != incoming.Revision)", "",
         "invalid-1-no-destructive-reclamation"),
        ("ignore-live-blocker", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (liveIds.Contains(id)) continue;", "", "compaction-cannot-revive-same-snapshot-live-row"),
        ("frontier-without-cut", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "record.Revision <= frontier.Value && record.Revision <= cut", "record.Revision <= frontier.Value",
         "exception-frontier-alone-cannot-retire-grounded"),
        ("retain-obsolete-grounded", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "? frontier.HasValue && record.Revision <= frontier.Value && record.Revision <= cut", "? false",
         "full-False-live-True-reclaims-before-admission"),
        ("retain-obsolete-terminal", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         ": record.Revision <= cut;", ": false;", "full-True-live-False-reclaims-before-admission"),
        ("restart-at-exhausted-cut", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "candidate.AdvanceRevision(cut);", "", "exhausted-cut-cannot-restart-local-counter"),
        ("ignore-frontier-bound", income, "public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "frontier.HasValue && cutRevision > frontier.Value", "false",
         "cut-beyond-complete-frontier-is-invalid"),
        ("no-prepared-install", product, "private void InstallBaselineCoinState(", None,
         "coinTerminals.InstallPreparedBaseline(prepared);", "", "full-True-live-False-installs-exact-member"),
        ("discard-complete-proof", product, "private bool TryPrepareBaselineCoinState(", None,
         "coinSnapshotApplying ? (uint?)coinSnapshotRevisionBoundary : null", "(uint?)null",
         "full-False-live-True-reclaims-before-admission"),
    ]
    rows = []
    for label, path, start, end, old, new, expected in changes:
        text = path.read_text(encoding="utf-8-sig")
        begin = text.index(start)
        finish = text.index(end, begin + len(start)) if end else text.index("\n        }", begin) + 10
        body = text[begin:finish]
        assert body.count(old) == 1, (label, body.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / path.name
        changed.write_text(text[:begin] + body.replace(old, new) + text[finish:], encoding="utf-8")
        artifact = directory / "CoinCapacityMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 34, (
            label, run.stdout, run.stderr)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=34 failures={failures}" in run.stdout, label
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
        for directory, source, failures in ((args.before_run, args.before, 24), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 34, failures)
            provenance = extraction(directory, source)
            states.append(coin_capacity_state(*[(source / name).read_text(encoding="utf-8-sig")
                                                for name in ("EtgMultiplayerCurrency.cs", "EtgMultiplayerIncome.cs")]))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_coin_baseline_compaction_after_admission"
        assert states[1]["state"] == "validated_coin_baseline_reclamation_only"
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
        report.update({"states": states, "runs": runs, "build": identity(args.build), "sourceCount": len(build["sources"]),
                       "checks": 34, "beforeFailures": 24, "afterFailures": 0,
                       "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helpers": [identity(project / "tests" / name) for name in (
                           "test_recovery_durability_review.py", "test_authored_audio_review.py")],
                       "verifier": identity(__file__), "protocol": 124, "protocolUnchanged": True,
                       "scope": states[1]["scope"], "comparisonBoundary":
                       "Same fixtures, protocol, compiler, references and 34 case identities. Actual Roslyn-extracted chunk receiver, baseline/wallet and live installation; Unity allocation, transport and journal I/O are fixture boundaries.",
                       "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 34, "beforeFailures": 24,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
