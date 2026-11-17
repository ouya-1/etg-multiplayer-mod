"""Verify actual recovery callers, native fault fixtures and compiled mutants."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_journal_income_review import exact, load

COUNT = 425
COMPILED = {
    "EtgMultiplayerProtocol.cs", "EtgMultiplayerRecoveryReadiness.cs",
    "EtgMultiplayerReliableStream.cs", "EtgMultiplayerIncome.cs",
    "RecoveryPluginTests.cs", "RecoveryIncomePersistenceTests.cs",
    "RecoveryJournalIncomeTests.cs", "JournalProductMembers.cs", "RecoveryInventoryFailureTests.cs",
}


def cases(text, failures, count=COUNT):
    rows = re.findall(r"^(PASS|FAIL) (\S+)$", text, re.MULTILINE)
    assert len(rows) == len({name for _, name in rows}) == count
    assert sum(status == "FAIL" for status, _ in rows) == failures
    assert f"CHECKS {count} FAILURES {failures}" in text
    return rows


def read_run(directory, source, failures, count=COUNT):
    directory, source = directory.resolve(), source.resolve()
    result = load(directory / "result.json")
    assert result["status"] == ("FAIL" if failures else "PASS")
    assert result["compileExit"] == 0 and result["testExit"] == bool(failures)
    assert result["nativeExecution"] is False and result["equipmentFixture"] is True
    assert result["equipmentCases"] == count and len(result["inputs"]) == 17
    for row in result["inputs"]:
        verify(row)
        assert identity(row["frozen"])["sha256"] == row["sha256"]
        root = source if Path(row["path"]).name.startswith("EtgMultiplayer") else project / "tests"
        assert Path(row["path"]).resolve() == root / Path(row["path"]).name
    for row in result["outputHashes"]:
        verify(row)
    verify(result["extractor"])
    assert identity(result["extractor"]["frozen"])["sha256"] == result["extractor"]["sha256"]
    assert identity(result["compiler"])["sha256"] == result["compilerSha256"]
    args = result["arguments"]
    assert len(args) == 8 + len(COMPILED)
    assert args[:7] == ["-nologo", "-utf8output", "-codepage:65001", "-langversion:5",
                       "-target:exe", "-define:RECOVERY_EQUIPMENT",
                       "-main:EtgMultiplayer.RecoveryInventoryFailureTests"]
    assert args[7] == "-out:" + str(directory / "RecoveryJournalIncomeTests.exe")
    assert set(args[8:]) == {str(directory / "inputs" / name) for name in COMPILED}
    extraction = load(directory / "inputs/JournalProductMembers.cs.identity.json")
    for row in [*extraction["parser"], extraction["extractor"], extraction["output"]]:
        verify(row)
    assert {(Path(row["source"]).name, row["member"]) for row in extraction["members"]} == {
        (name, member) for name, members in result["productMethods"].items() for member in members}
    spans, members = [], {}
    for row in extraction["members"]:
        assert identity(row["source"])["sha256"] == identity(source / Path(row["source"]).name)["sha256"] == row["sha256"]
        data = exact(row["source"]).encode("utf-16-le")
        span = data[row["start"] * 2:(row["start"] + row["length"]) * 2].decode("utf-16-le")
        spans.append(span)
        members[row["member"]] = span
    assert {"ApplyRecoveryInventory", "CreateRecoveryItem", "MountRecoveryItem", "MountRecoveryGun",
            "DeserializeRecoveryItem", "RestoreClientJournal", "PrepareRecoveryForFloorLoad",
            "TickClientRecovery", "RestoreCheckpointPlayer", "TickHostContinuation"} <= members.keys()
    prefix = "".join(f"using {name};\n" for name in (
        "System.IO", "System.Net", "System.Reflection", "System.Security.Cryptography",
        "System", "System.Collections.Generic", "System.Text", "UnityEngine"))
    prefix += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
    assert exact(extraction["output"]["path"]) == prefix + "\n".join(spans) + "\n} }\n"
    rows = cases((directory / "run.log").read_text(encoding="utf-8-sig"), failures, count)
    return {"manifest": identity(directory / "result.json"), "raw": result,
            "extraction": identity(directory / "inputs/JournalProductMembers.cs.identity.json"), "cases": rows}, members


def mutations(result, members, out):
    source = Path(next(arg for arg in result["arguments"] if arg.endswith("JournalProductMembers.cs")))
    text = exact(source)
    changes = [
        ("partial-item", "MountRecoveryItem",
         'throw new InvalidDataException("A saved item was not fully restored.", error);', "return mounted;",
         "equipment-2-client-item-state-cannot-commit"),
        ("partial-gun", "MountRecoveryGun",
         'throw new InvalidDataException("A saved gun was not fully restored.", error);', "return mounted ? gun : null;",
         "equipment-1-host-gun-deserialize-cannot-commit"),
        ("skip-deserialize-failure", "DeserializeRecoveryItem",
         'throw new InvalidDataException("A saved item could not be deserialized.", error);', "",
         "equipment-3-preload-item-deserialize-cannot-commit"),
        ("replay-uncertain-actor", "ApplyRecoveryInventory",
         "!recoveryInventoryQuarantine.Contains(player)", "true",
         "equipment-2-client-pickup-after-does-not-replay-uncertain-native"),
        ("unbounded-quarantine", "ApplyRecoveryInventory",
         "recoveryInventoryQuarantine.Count < 8", "true",
         "equipment-quarantine-bounded-at-eight-before-native"),
        ("retain-destroyed-actors", "ApplyRecoveryInventory",
         "if (recoveryInventoryQuarantine[i] == null)", "if (false)",
         "equipment-destroyed-players-release-quarantine-capacity"),
        ("lose-failed-actor", "ApplyRecoveryInventory",
         "if (!completed)", "if (!completed && recoveryInventoryQuarantine.Remove(player))",
         "equipment-2-preload-item-state-does-not-replay-uncertain-native"),
        ("skip-unmounted-cleanup", "ApplyRecoveryInventory", "if (!completed)", "if (false)",
         "equipment-2-client-clear-guns-unmounted-clones-cleaned"),
        ("leak-ground-state-clone", "CreateRecoveryItem",
         "UnityEngine.Object.Destroy(clone);\n                throw;",
         "throw;", "equipment-2-client-ground-state-unmounted-clones-cleaned"),
        ("invent-fallback-gun", "ApplyRecoveryInventory",
         "player.stats.RecalculateStats(player, false, false);",
         "player.inventory.AddGunToInventory((Gun)PickupObjectDatabase.GetById(player.startingGunIds[0]), true); "
         "player.stats.RecalculateStats(player, false, false);",
         "equipment-2-client-success"),
        ("lose-passive-identity", "ApplyRecoveryInventory",
         "RequireRecovery(RecoveryItemMounted(restored, player),\n                        \"A restored passive",
         "RequireRecovery(true,\n                        \"A restored passive",
         "equipment-native-finalization-passive-identity-cannot-commit"),
    ]
    for label, marker in (
        ("floor", "(IsClient ? myFloor : hostFloorCounter) == inventoryFloor"),
        ("wire", "wireSessionId == inventoryWire"), ("run", "runId == inventoryRun"),
        ("epoch", "sessionEpoch == inventoryEpoch"), ("slot", "mySlot == inventorySlot"),
        ("participant", "participantId == inventoryParticipant"), ("role", "IsClient == inventoryClient"),
        ("player", "ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)"),
        ("instance", "Instance == this"),
    ):
        changes.append(("omit-" + label, "ApplyRecoveryInventory", marker, "true",
                        "equipment-native-finalization-" + label + "-cannot-commit"))
    rows = []
    for label, member, old, new, expected in changes:
        block = members[member]
        # Product files retain CRLF; markers are authored as portable LF.
        old = old.replace("\n", "\r\n") if "\r\n" in block else old
        new = new.replace("\n", "\r\n") if "\r\n" in block else new
        assert block.count(old) == 1 and text.count(block) == 1, label
        directory = out / label
        directory.mkdir()
        target, exe = directory / source.name, directory / "Mutation.exe"
        target.write_text(text.replace(block, block.replace(old, new)), encoding="utf-8", newline="")
        command = [result["compiler"], *(str(target) if arg == str(source) else "-out:" + str(exe)
                   if arg.startswith("-out:") else arg for arg in result["arguments"])]
        compile = subprocess.run(command, capture_output=True, timeout=60)
        log = directory / "compile.log"
        log.write_bytes(compile.stdout + compile.stderr)
        row = {"label": label, "command": command, "compileExit": compile.returncode,
               "source": identity(target), "original": identity(source),
               "compileLog": identity(log), "expectedFailure": expected}
        rows.append(row)
        if compile.returncode == 0:
            run = subprocess.run([str(exe)], capture_output=True, timeout=60)
            log = directory / "run.log"
            log.write_bytes(run.stdout + run.stderr)
            output = run.stdout.decode("utf-8-sig").replace("\r\n", "\n")
            row.update(testExit=run.returncode, testCommand=[str(exe)], testLog=identity(log),
                       artifact=identity(exe), failures=len(re.findall(r"^FAIL ", output, re.MULTILINE)))
        (out / "mutations.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8")
        assert compile.returncode == 0, label
        assert row["testExit"] == 1 and ("FAIL", expected) in cases(output, row["failures"]), label
        print("KILLED", label, flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "previous-build", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv], "nativeExecution": False,
              "deployed": False, "semanticDenominator": None, "terminalItems": 0,
              "open": ["native side-effect rollback and per-item recovery acceptance",
                       "post-inventory NPC/drop/vitals restore failures and prepared-player ownership",
                       "formal protection drift, incremental audit and isolated native two-end acceptance",
                       "all eight groups, semantic inventory and audio pose/baseline"]}
    helpers = [Path(__file__), project / "tests/test_authored_audio_review.py",
               project / "tests/test_recovery_journal_income_review.py"]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before, _ = read_run(args.before_run, args.before_source, 195)
        after, members = read_run(args.after_run, project / "src", 0)
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        maps = [{path.name: identity(path) for path in root.glob("*.cs")} for root in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and maps[0].keys() == maps[1].keys()
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == {"EtgMultiplayerRecoveryState.cs"}
        previous = load(args.previous_build)
        assert previous["compileExit"] == 0
        assert {Path(row["path"]).name: row["sha256"] for row in previous["sources"]} == {
            name: row["sha256"] for name, row in maps[0].items()}
        inputs = [{Path(row["path"]).name: row["sha256"] for row in run["raw"]["inputs"]} for run in (before, after)]
        assert {name for name in inputs[0] if inputs[0][name] != inputs[1][name]} == {"EtgMultiplayerRecoveryState.cs"}
        build = load(args.build)
        assert build["compileExit"] == 0 and len(build["sources"]) == 281
        for row in [*build["sources"], *build["references"],
                    *(build[key] for key in ("compiler", "response", "artifact", "log", "runner"))]:
            verify(row)
        for key in ("compiler", "response", "artifact", "log", "runner"):
            verify(previous[key])
        assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
            name: row["sha256"] for name, row in maps[1].items()}
        report.update(before=before, after=after, sources=maps, previousBuild=identity(args.previous_build),
                      build=identity(args.build), checks=COUNT, beforeFailures=195, afterFailures=0)
        report["mutations"] = mutations(after["raw"], members, args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS equipment recovery: 425 matched checks, 195 before failures, 20 compiled mutants")


if __name__ == "__main__":
    main()
