"""Bind snapshot/recovery counterexamples to exact product spans and compiled faults."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project

COUNT = 65
UNCHANGED_CONTROLS = {
    "failed-client-write-does-not-publish-snapshot-or-income-durability",
    "identical-client-snapshot-does-not-write-twice",
    "future-client-format-rejected", "changed-client-payload-checksum-rejected",
    "host-and-income-file-formats-unchanged", "recovery-operation-budget-retained",
}
CHANGED = {"EtgMultiplayerRecoveryJournal.cs", "EtgMultiplayerRecoveryState.cs"}
COMPILED = {
    "EtgMultiplayerProtocol.cs", "EtgMultiplayerRecoveryReadiness.cs",
    "EtgMultiplayerReliableStream.cs", "EtgMultiplayerIncome.cs",
    "RecoveryPluginTests.cs", "RecoveryIncomePersistenceTests.cs",
    "RecoveryJournalIncomeTests.cs", "JournalProductMembers.cs",
}


def exact(path):
    with Path(path).open(encoding="utf-8-sig", newline="") as stream:
        return stream.read()


def load(path):
    return json.loads(exact(path))


def cases(text, failures):
    rows = re.findall(r"^(PASS|FAIL) (\S+)$", text, re.MULTILINE)
    assert len(rows) == len({name for _, name in rows}) == COUNT
    assert sum(status == "FAIL" for status, _ in rows) == failures
    assert f"SUMMARY checks={COUNT} failures={failures}" in text
    return rows


def read_run(directory, source, failures):
    directory, source = directory.resolve(), source.resolve()
    result = load(directory / "result.json")
    assert result["compileExit"] == 0 and result["testExit"] == bool(failures)
    assert result["status"] == ("FAIL" if failures else "PASS")
    assert result["nativeExecution"] is False and result["equipmentCases"] == 0
    assert len(result["inputs"]) == 15
    for row in result["inputs"]:
        verify(row)
        assert identity(row["frozen"])["sha256"] == row["sha256"]
        original = source if Path(row["path"]).name.startswith("EtgMultiplayer") else project / "tests"
        assert Path(row["path"]).resolve() == original / Path(row["path"]).name
    for row in result["outputHashes"]:
        verify(row)
    verify(result["extractor"])
    assert identity(result["extractor"]["frozen"])["sha256"] == result["extractor"]["sha256"]
    assert identity(result["compiler"])["sha256"] == result["compilerSha256"]
    arguments = result["arguments"]
    assert len(arguments) == 7 + len(COMPILED)
    assert arguments[:6] == ["-nologo", "-utf8output", "-codepage:65001", "-langversion:5",
                             "-target:exe", "-main:EtgMultiplayer.RecoveryJournalIncomeTests"]
    assert arguments[6] == "-out:" + str(directory / "RecoveryJournalIncomeTests.exe")
    assert set(arguments[7:]) == {str(directory / "inputs" / name) for name in COMPILED}
    extraction = load(directory / "inputs/JournalProductMembers.cs.identity.json")
    for row in [*extraction["parser"], extraction["extractor"], extraction["output"]]:
        verify(row)
    assert {(Path(row["source"]).name, row["member"]) for row in extraction["members"]} == {
        (name, member) for name, members in result["productMethods"].items() for member in members}
    assert {"CaptureClientJournal", "RestoreClientJournal", "CaptureRecoveryInventory",
            "ApplyRecoveryInventory", "EncodeClientJournal", "DecodeClientJournal",
            "PersistClientRecovery", "PackRecoveryFile", "UnpackRecoveryFile",
            "InstallIncomeBaseline", "ReconcileIncomeJournal", "TickIncomePersist"} <= {
                row["member"] for row in extraction["members"]}
    spans = []
    capture = None
    for row in extraction["members"]:
        assert identity(row["source"])["sha256"] == identity(source / Path(row["source"]).name)["sha256"] == row["sha256"]
        data = exact(row["source"]).encode("utf-16-le")
        span = data[row["start"] * 2:(row["start"] + row["length"]) * 2].decode("utf-16-le")
        spans.append(span)
        if row["member"] == "CaptureClientJournal":
            capture = span
    prefix = "".join(f"using {name};\n" for name in (
        "System.IO", "System.Net", "System.Reflection", "System.Security.Cryptography",
        "System", "System.Collections.Generic", "System.Text", "UnityEngine"))
    prefix += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
    assert exact(extraction["output"]["path"]) == prefix + "\n".join(spans) + "\n} }\n"
    log = (directory / "run.log").read_text(encoding="utf-8-sig")
    rows = cases(log, failures)
    for spend, balance in (("earned", 105), ("spent", 98)):
        for state in ("lagging", "equal", "ahead", "foreign", "missing", "unreadable"):
            expected = f"TRACE {state}-{spend} saved={balance} watermark={20 if failures else 25} restored={balance + (5 if failures else 0)}"
            assert expected in log
    return {"manifest": identity(directory / "result.json"), "raw": result,
            "extraction": identity(directory / "inputs/JournalProductMembers.cs.identity.json"),
            "cases": rows}, capture


def mutations(result, capture, out):
    source = Path(next(arg for arg in result["arguments"] if arg.endswith("JournalProductMembers.cs")))
    text = exact(source)
    changes = [
        ("durable-commit", "journal.incomeCommit = commit;", "journal.incomeCommit = wallet.DurableAppliedCommit;",
         "lagging-earned-snapshot-memory-watermark-without-durable-promotion"),
        ("durable-cumulative", "journal.incomeCumulative = cumulative;", "journal.incomeCumulative = wallet.DurableAppliedEarned;",
         "lagging-spent-restore-duplicate-reorder-no-recredit"),
        ("snapshot-balance", "journal.inventory.currency == currency", "true",
         "transient-balance-change-rejects-captured-inventory-vintage"),
        ("current-balance", "consumables.Currency == currency", "true", "spend-during-capture-rejects-mixed-snapshot"),
        ("wallet-revision", "wallet.WalletRevision == revision", "true", "revision-wrap-during-capture-rejects-mixed-snapshot"),
    ]
    for label, old in (
        ("floor", "myFloor == journal.floor"), ("wire", "wireSessionId == wire"),
        ("run", "runId == run"), ("epoch", "sessionEpoch == journal.epoch"),
        ("participant", "participantId == journal.identity"), ("host", "ParticipantForSlot(0) == journal.host"),
        ("slot", "mySlot == journal.slot"), ("stopped", "sessionStarted"), ("role", "IsClient"),
        ("instance", "ReferenceEquals(Instance, this)"),
        ("player", "ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)"),
        ("consumables", "ReferenceEquals(player.carriedConsumables, consumables)"),
    ):
        changes.append(("omit-" + label, old, "true", label + "-during-capture-rejects-mixed-snapshot"))
    rows = []
    for label, old, new, expected in changes + [
            ("accept-old-client", "private const ushort ClientJournalFormat = 11;",
             "private const ushort ClientJournalFormat = 10;", "ambiguous-format-ten-client-file-rejected")]:
        block = text if label == "accept-old-client" else capture
        assert block.count(old) == 1, (label, block.count(old))
        changed = block.replace(old, new)
        if block != text:
            assert text.count(capture) == 1
            changed = text.replace(capture, changed)
        directory = out / label
        directory.mkdir()
        target, exe = directory / source.name, directory / "Mutation.exe"
        target.write_text(changed, encoding="utf-8", newline="")
        command = [result["compiler"], *(str(target) if arg == str(source) else "-out:" + str(exe)
                   if arg.startswith("-out:") else arg for arg in result["arguments"])]
        compiled = subprocess.run(command, capture_output=True, timeout=60)
        compile_log = directory / "compile.log"
        compile_log.write_bytes(compiled.stdout + compiled.stderr)
        row = {"label": label, "command": command, "compileExit": compiled.returncode,
               "source": identity(target), "original": identity(source),
               "compileLog": identity(compile_log), "expectedFailure": expected}
        rows.append(row)
        if compiled.returncode == 0:
            run = subprocess.run([str(exe)], capture_output=True, timeout=60)
            log = directory / "run.log"
            log.write_bytes(run.stdout + run.stderr)
            output = run.stdout.decode("utf-8-sig").replace("\r\n", "\n")
            failures = len(re.findall(r"^FAIL ", output, re.MULTILINE))
            row.update(testExit=run.returncode, failures=failures, testCommand=[str(exe)],
                       artifact=identity(exe), testLog=identity(log))
        (out / "mutations.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8")
        assert compiled.returncode == 0, (label, str(compile_log))
        assert row["testExit"] == 1 and ("FAIL", expected) in cases(output, row["failures"]), label
        print("KILLED", label, flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv],
              "nativeExecution": False, "deployed": False, "equipmentCases": 0,
              "semanticDenominator": None, "terminalItems": 0,
              "open": ["native equipment failure atomicity and terminal receipts",
                       "actual crash/storage durability and isolated native two-end acceptance",
                       "all eight groups, per-item mappings and audio native pose/baseline"]}
    helpers = [Path(__file__), project / "tests/test_authored_audio_review.py"]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before, _ = read_run(args.before_run, args.before_source, 59)
        after, capture = read_run(args.after_run, project / "src", 0)
        assert {name for status, name in before["cases"] if status == "PASS"} == UNCHANGED_CONTROLS
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        maps = [{path.name: identity(path) for path in root.glob("*.cs")}
                for root in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and set(maps[0]) == set(maps[1])
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == CHANGED
        matrix_path = project / "local/sync-implementation-20261009-084000/matrix-v45.json"
        assert identity(matrix_path)["sha256"] == "0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6"
        assert {Path(row["path"]).name: row["sha256"] for row in load(matrix_path)["checkpoint"]["currentSources"]} == {
            name: row["sha256"] for name, row in maps[0].items()}
        inputs = [{Path(row["frozen"]).name: row["sha256"] for row in run["raw"]["inputs"]}
                  for run in (before, after)]
        assert set(inputs[0]) == set(inputs[1])
        assert {name for name in inputs[0] if inputs[0][name] != inputs[1][name]} == CHANGED
        build = load(args.build)
        assert build["compileExit"] == 0 and len(build["sources"]) == 281
        for row in [*build["references"], *build["sources"],
                    *(build[name] for name in ("compiler", "response", "artifact", "log", "runner"))]:
            verify(row)
        assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
            name: row["sha256"] for name, row in maps[1].items()}
        assert re.search(r"Revision\s*=\s*127\s*;", exact(project / "src/EtgMultiplayerProtocol.cs"))
        report.update(before=before, after=after, sources=maps, previousMatrix=identity(matrix_path),
                      build=identity(args.build), checks=COUNT, beforeFailures=59, afterFailures=0)
        report["mutations"] = mutations(after["raw"], capture, args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS snapshot recovery: 65 matched checks, 59 before failures, 18 compiled mutants")


if __name__ == "__main__":
    main()
