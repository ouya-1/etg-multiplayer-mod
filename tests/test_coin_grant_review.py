"""Verify actual grant products, API identities and bounded compiled mutations."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import coin_grant_state


def mutations(result, out):
    paths = {Path(row["path"]).name: Path(row["path"]) for row in result["sources"]}
    product = paths["RecoveryProductMembers.cs"]
    income = paths["EtgMultiplayerIncome.cs"]
    changes = [
        ("host-no-admission", product, "private void GrantTeamIncome(", "private void FinishCoin(",
         "if (!coinTerminals.CanMarkTerminal(coin.coinId))", "if (false)", "host-exhausted-revision-before-commit"),
        ("host-no-revision", product, "private void GrantTeamIncome(", "private void FinishCoin(",
         "commit.TerminalRevision = coin.revision;", "", "host-publishes-post-terminal-revision"),
        ("grant-no-decode", product, "private void HandleCoinGrant(", None,
         "commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);", "commit.TerminalRevision = 0;",
         "grant-imports-authority-and-wallet"),
        ("ledger-no-decode", product, "private void HandleCoinLedger(", None,
         "commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);", "commit.TerminalRevision = 0;",
         "ledger-imports-authority-and-wallet"),
        ("grant-no-wire-revision", product, "private byte[] BuildCoinGrant(", None,
         "Array.Copy(BitConverter.GetBytes(commit.TerminalRevision), 0, packet, 61, 4);", "", "grant-wire-revision"),
        ("ledger-no-wire-revision", product, "private byte[] BuildCoinLedger(", None,
         "Array.Copy(BitConverter.GetBytes(commit.TerminalRevision), 0, packet, 61, 4);", "", "ledger-wire-revision"),
        ("skip-pre-wallet", product, "private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "if (!hostSide && commit.CoinId != 0u && (commit.TerminalRevision == 0u",
         "if (false && (commit.TerminalRevision == 0u", "grant-rejected-before-wallet-3"),
        ("ignore-cut", product, "private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "commit.TerminalRevision > coinTerminals.CutRevision", "true", "grant-covered-cut-no-resurrection"),
        ("local-terminal-revision", product, "private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "coinTerminals.InstallTerminal(commit.CoinId, CoinTerminalState.Collected, commit.TerminalRevision)",
         "coinTerminals.MarkTerminal(commit.CoinId, CoinTerminalState.Collected, commit.CommitSeq)",
         "grant-imports-authority-and-wallet"),
        ("duplicate-flight", product, "private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "if (!alreadyTerminal)", "if (true)", "grant-duplicate-no-second-flight-or-credit"),
        ("keep-income-installed", product, "private void HoldCoinGrant(", None,
         "incomeBaselineInstalled = false;", "", "grant-pending-installed-refusal"),
        ("keep-live-installed", product, "private void HoldCoinGrant(", None,
         "liveCoinsInstalled = false;", "", "grant-pending-installed-refusal"),
        ("keep-ready", product, "private void HoldCoinGrant(", None,
         'if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-grant-incomplete");',
         "", "grant-rejected-holds-ready-0"),
        ("no-repair", product, "private void HoldCoinGrant(", None,
         'RequestIncomeBaseline("coin-grant-ledger");', "", "ledger-rejected-holds-ready-0"),
        ("ignore-grounded-order", income, "public bool CanInstallTerminal(", "public bool InstallTerminal(",
         "return revision > record.Revision;", "return true;", "grant-rejected-before-wallet-4"),
        ("ignore-capacity", income, "public bool CanInstallTerminal(", "public bool InstallTerminal(",
         "return !AtCapacity;", "return true;", "grant-rejected-before-wallet-3"),
        ("host-zero-id", income, "public bool CanMarkTerminal(", "public bool CanInstallTerminal(",
         "coinId != 0u && nextRevision != 0u", "nextRevision != 0u", "host-zero-coin-cannot-mint"),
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
        artifact = directory / "CoinGrantMutation.exe"
        args = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(encoding="utf-8-sig").splitlines()]
        args = [str(changed) if arg == str(path) else "-out:" + str(artifact) if arg.startswith("-out:") else arg for arg in args]
        command = [result["compiler"]["path"], "-noconfig", *args]
        compiled = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", check=False)
        compile_log = directory / "compile.log"
        compile_log.write_text(compiled.stdout + compiled.stderr, encoding="utf-8")
        assert compiled.returncode == 0, (label, compiled.stdout, compiled.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", check=False)
        log = directory / "tests.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 51, (label, run.stdout, run.stderr)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=51 failures={failures}" in run.stdout, label
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode, "testCommand": [str(artifact)],
                     "testExit": run.returncode, "expectedFailure": expected, "failures": failures,
                     "source": identity(changed), "artifact": identity(artifact), "compileLog": identity(compile_log),
                     "testLog": identity(log)})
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
            result, cases = read_run(directory, 51, failures)
            provenance = extraction(directory, source)
            states.append(coin_grant_state({name: (source / name).read_text(encoding="utf-8-sig")
                                           for name in ("EtgMultiplayerCurrency.cs", "EtgMultiplayerIncome.cs", "EtgMultiplayerProtocol.cs")}))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance, "cases": cases})
        assert states[0]["state"] == "original_grant_terminal_revision_absent"
        assert states[1]["state"] == "authoritative_grant_revision_admission_only"
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        before_result = json.loads((args.before_run / "result.json").read_text(encoding="utf-8-sig"))
        for name in ("runner", "compiler"):
            assert before_result[name]["sha256"] == result[name]["sha256"]
        for row in result["sources"]:
            if Path(row["path"]).parent == project / "tests":
                assert next(old["sha256"] for old in before_result["sources"] if Path(old["path"]).name == Path(row["path"]).name) == row["sha256"]
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and not build["nativeRuntime"]
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "runner", "response", "log", "artifact"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        old_protocol = (args.before / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
        new_protocol = (args.current / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
        assert new_protocol == old_protocol.replace("public const byte Revision = 123;",
            "// 124: grants and coin ledger repairs carry the authoritative terminal revision.\n"
            "        public const byte Revision = 124;")
        report.update({"states": states, "runs": runs, "build": identity(args.build), "sourceCount": len(build["sources"]),
                       "checks": 51, "beforeFailures": 41, "afterFailures": 0, "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helper": identity(project / "tests/test_recovery_durability_review.py"), "verifier": identity(__file__),
                       "protocolBefore": 123, "protocolAfter": 124, "scope": states[1]["scope"],
                       "comparisonBoundary": "Same fixture and 51 assertions; protocol intentionally changes 123/61-byte to 124/65-byte. TerminalRevision field injection is the documented old/new fixture boundary.",
                       "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 51, "beforeFailures": 41,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
