"""Verify prepared-inventory ownership on actual product callers and compiled mutants."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_journal_income_review import exact, load
from test_recovery_inventory_failure_review import read_run, cases

COUNT = 479
CHANGED = {"EtgMultiplayerReconnect.cs", "EtgMultiplayerRecoveryJournal.cs", "EtgMultiplayerRestart.cs"}


def mutations(result, members, out):
    source = Path(next(arg for arg in result["arguments"] if arg.endswith("JournalProductMembers.cs")))
    text = exact(source)
    changes = []
    for label, marker in (
        ("player-shared-containers", "!ReferenceEquals(prepared.player, player)"),
        ("destroyed-player", "player == null"),
        ("inventory", "!ReferenceEquals(prepared.inventory, player.inventory)"),
        ("consumables", "!ReferenceEquals(prepared.consumables, player.carriedConsumables)"),
        ("wire", "prepared.wire != wireSessionId"), ("run", "prepared.run != runId"),
        ("participant", "prepared.participant != participantId"),
        ("host", "prepared.host != ParticipantForSlot(0)"), ("epoch", "prepared.epoch != sessionEpoch"),
        ("slot", "prepared.slot != mySlot"), ("floor", "prepared.floor != myFloor"),
        ("stopped", "!sessionStarted"), ("role", "!IsClient"), ("instance", "Instance != this"),
        ("journal", "!ReferenceEquals(prepared.journal, journal)"),
        ("journal-null", "!ReferenceEquals(pendingClientJournal, journal)"),
    ):
        stage = "-restore-refuses" if label == "journal-null" else "-preload-refuses"
        changes.append(("omit-" + label, "ClientInventoryPreparationMatches", marker, "false",
                        "equipment-prepared-" + label + stage))
    changes += [
        ("accept-longer-snapshot", "ClientInventoryPreparationMatches",
         "if (bytes.Length != prepared.bytes.Length) return false;",
         "if (bytes.Length != prepared.bytes.Length) return true;",
         "equipment-prepared-journal-grants-preload-refuses"),
        ("omit-content-comparison", "ClientInventoryPreparationMatches",
         "if (bytes[i] != prepared.bytes[i]) return false;", ";",
         "equipment-prepared-journal-currency-preload-refuses"),
        ("forget-consumed-attempt", "PrepareRecoveryForFloorLoad", "clientInventoryPreparation = prepared;", "",
         "equipment-prepared-during-native-journal-cannot-replay-or-commit"),
        ("skip-post-native-validation", "PrepareRecoveryForFloorLoad",
         "RequireRecovery(ClientInventoryPreparationMatches(prepared, journal, player),",
         "RequireRecovery(true,", "equipment-prepared-during-native-journal-currency-cannot-replay-or-commit"),
        ("accept-incomplete-attempt", "RequireClientInventoryPreparation",
         "clientRecoveryInventoryPrepared && clientInventoryPreparation != null\n"
         "                && clientInventoryPreparation.completed",
         "clientInventoryPreparation != null",
         "equipment-prepared-incomplete-attempt-stays-invalid-after-content-restored"),
        ("retain-record-on-reset", "ClearClientInventoryPreparation", "clientInventoryPreparation = null;", "",
         "equipment-prepared-explicit-reset-allows-new-player"),
        ("skip-restore-binding", "RestoreClientJournal",
         "RequireClientInventoryPreparation(journal, player);", ";",
         "equipment-prepared-player-restore-refuses"),
    ]
    rows = []
    for label, member, old, new, expected in changes:
        block = members[member]
        if "\r\n" in block:
            old, new = old.replace("\n", "\r\n"), new.replace("\n", "\r\n")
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
               "source": identity(target), "original": identity(source), "compileLog": identity(log),
               "expectedFailure": expected}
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
        assert row["testExit"] == 1 and ("FAIL", expected) in cases(output, row["failures"], COUNT), label
        print("KILLED", label, flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "previous-build", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv],
              "nativeExecution": False, "deployed": False, "terminalItems": 0, "semanticDenominator": None,
              "open": ["native floor callbacks and per-item recovery acceptance",
                       "post-inventory NPC/drop/vitals atomicity and rollback",
                       "formal protection drift and incremental audit",
                       "all eight groups, audio pose/baseline and isolated native two-end acceptance"]}
    helpers = [Path(__file__), project / "tests/test_recovery_inventory_failure_review.py",
               project / "tests/test_authored_audio_review.py", project / "tests/test_recovery_journal_income_review.py"]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before, _ = read_run(args.before_run, args.before_source, 46, COUNT)
        after, members = read_run(args.after_run, project / "src", 0, COUNT)
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        assert all(status == "PASS" for status, name in before["cases"] if not name.startswith("equipment-prepared-"))
        maps = [{path.name: identity(path) for path in root.glob("*.cs")} for root in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and maps[0].keys() == maps[1].keys()
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == CHANGED
        previous, build = load(args.previous_build), load(args.build)
        for result in (previous, build):
            assert result["compileExit"] == 0 and len(result["sources"]) == 281
            for row in [*result["references"], *(result[key] for key in ("compiler", "response", "artifact", "log", "runner"))]:
                verify(row)
        for row in build["sources"]:
            verify(row)
        for source_map, result in zip(maps, (previous, build)):
            assert {Path(row["path"]).name: row["sha256"] for row in result["sources"]} == {
                name: row["sha256"] for name, row in source_map.items()}
        inputs = [{Path(row["path"]).name: row["sha256"] for row in run["raw"]["inputs"]} for run in (before, after)]
        assert {name for name in inputs[0] if inputs[0][name] != inputs[1][name]} == CHANGED - {"EtgMultiplayerRestart.cs"}
        old_restart, new_restart = (exact(root / "EtgMultiplayerRestart.cs") for root in (args.before_source, project / "src"))
        assert old_restart.count("clientRecoveryInventoryPrepared = false;") == 1
        assert old_restart.replace("clientRecoveryInventoryPrepared = false;", "ClearClientInventoryPreparation();") == new_restart
        reconnect = exact(project / "src/EtgMultiplayerReconnect.cs")
        assert reconnect.count("ClearClientInventoryPreparation();") == 2
        assert reconnect.count("clientRecoveryInventoryPrepared = false;") == 1
        report.update(before=before, after=after, sources=maps, previousBuild=identity(args.previous_build),
                      build=identity(args.build), checks=COUNT, beforeFailures=46, afterFailures=0)
        report["mutations"] = mutations(after["raw"], members, args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS prepared recovery: 479 matched checks, 46 before failures, 23 compiled mutants")


if __name__ == "__main__":
    main()
