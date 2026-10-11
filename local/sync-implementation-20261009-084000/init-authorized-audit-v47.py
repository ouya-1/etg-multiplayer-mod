"""Create a new audit baseline with the exact, separately authorized 14-file delta."""
import argparse
from datetime import datetime
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]
PWSH = Path(r"C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe")
ORIGINAL_FAILURE = PROJECT / "local/sync-audit-20261010-203940-539"
OTHER_FAILURE = PROJECT / "local/sync-audit-20261011-180612-489"


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def identity(path):
    path = Path(path).resolve()
    return {"path": str(path), "sha256": digest(path), "size": path.stat().st_size}


def write_new(path, value):
    with Path(path).open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(value, stream, indent=2, ensure_ascii=True)
        stream.write("\n")


def triplet(row):
    return row["path"], row["before"].upper(), (row.get("after") or "").upper()


def game_processes():
    command = (
        "$ErrorActionPreference='Stop'; "
        "if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }; "
        "@(Get-Process -Name EtG -ErrorAction SilentlyContinue | "
        "Select-Object Id,StartTime,Path) | ConvertTo-Json -Compress -AsArray"
    )
    raw = subprocess.check_output([str(PWSH), "-NoProfile", "-Command", command], text=True)
    return json.loads(raw or "[]")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    out = args.out.resolve()
    assert out.parent == PROJECT / "local" and out.name.startswith("sync-audit-")
    assert not out.exists(), "A failed or existing audit must never be reused."
    assert not game_processes(), "Existing EtG process; baseline capture not started."

    report = {
        "schema": 1, "status": "RUNNING", "started": datetime.now().astimezone().isoformat(),
        "targetCheckpoint": "V47", "audit": str(out), "checks": [],
        "authorization": {
            "messageRef": "m00781", "date": "2026-10-11", "timezone": "Asia/Shanghai",
            "meaning": "The user authorizes a current-hash comparison baseline, only in a new "
                       "audit, for the exact 12 previously confirmed changes and two PID19620 logs.",
            "scope": "Only the 14 paths joined below; no future or unrelated drift is waived.",
            "originalFailuresRemainFailed": True, "originalBaselineRemainsImmutable": True,
            "formalDeployment": False, "restoration": False, "deleteLogs": False,
            "resetSaves": False, "launchGameDuringAudit": False,
            "userWillNotLaunchGameDuringAudit": True,
        },
        "script": identity(__file__), "liveGameProcessesBefore": [],
    }

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        if not condition:
            raise AssertionError(name)

    command = [sys.executable, "-B", str(PROJECT / "tools/sync_audit/audit.py"),
               "init", "--project", str(PROJECT), "--out", str(out)]
    report["initializationCommand"] = command
    try:
        subprocess.run(command, check=True)
        inputs_path = out / "inputs.json"
        initial = out / "inputs.initial.json"
        with inputs_path.open("rb") as source, initial.open("xb") as target:
            shutil.copyfileobj(source, target)
        inputs = load(initial)
        current = {row["path"]: row for row in inputs["files"]}
        check("initial inputs have no duplicate paths", len(current) == len(inputs["files"]))
        report["initialInputs"] = identity(initial)
        report["frozenProgress"] = identity(PROJECT / "tools/sync_implementation_progress.json")
        progress_copy = out / "progress-before-v47.json"
        with (PROJECT / "tools/sync_implementation_progress.json").open("rb") as source:
            with progress_copy.open("xb") as target:
                shutil.copyfileobj(source, target)
        report["progressFreeze"] = identity(progress_copy)

        ack_path = LEDGER / "protection-user-confirmation-12-20261011-094427.json"
        log_path = LEDGER / "protection-user-confirmation-pid19620-20261011-095629.json"
        baseline_path = LEDGER / "before.json"
        prior_path = LEDGER / "protection-checkpoint-v45-final.json"
        capture_path = LEDGER / "v46-protection-drift-20261010-210442-460/result.json"
        report["basis"] = [identity(p) for p in
                           (ack_path, log_path, baseline_path, prior_path, capture_path)]
        ack, logs, baseline, prior, capture = map(
            load, (ack_path, log_path, baseline_path, prior_path, capture_path))
        changes, added = ack["acknowledgedChanges"], logs["acknowledgedNewFiles"]
        check("authorization is exactly 12 changes and two additions",
              len(changes) == 12 and len(added) == 2 and
              len({row["path"] for row in changes + added}) == 14)
        check("confirmation files remain the original acknowledged records",
              digest(ack_path) == "9708BC41F1A7C0D2D5F3C77C30FD2CDAA8C87AA0ABA3DA7491C5FC6A455339FC" and
              digest(ack_path) == logs["previousConfirmation"]["sha256"].upper() and
              digest(Path(ack["originalReport"]["path"])) == ack["originalReport"]["sha256"].upper() and
              digest(Path(logs["originalReport"]["path"])) == logs["originalReport"]["sha256"].upper())

        old_rows = {row["path"]: row for row in baseline["files"]}
        raw_changes, editable = [], []
        check("original implementation denominator retained", len(old_rows) == 27275)
        for path, row in old_rows.items():
            file = Path(path)
            after = current[path]["sha256"].upper() if path in current else (
                digest(file) if file.is_file() else None)
            if after != row["sha256"].upper():
                delta = {"path": path, "before": row["sha256"].upper(), "after": after}
                (editable if row["editable"] else raw_changes).append(delta)
        expected = prior["violations"] + [
            {"path": row["path"], "before": row["before"], "after": row["after"]}
            for row in changes]
        check("only the exact prior 92 missing files and 12 acknowledged changes",
              len(prior["violations"]) == 92 and len(raw_changes) == 104 and
              sorted(map(triplet, raw_changes)) == sorted(map(triplet, expected)) and
              all(row["after"] is None and not Path(row["path"]).exists()
                  for row in prior["violations"]))
        report["originalBaselineComparison"] = {
            "checked": len(old_rows), "rawViolations": raw_changes,
            "editableChanges": editable, "historicalMissing": prior["violations"],
            "newUnacknowledgedViolations": 0,
            "historicalMissingIsNotANewException": True,
        }

        original_inputs = load(ORIGINAL_FAILURE / "inputs.json")
        formal_roots = (PROJECT.parent / "BepInEx", PROJECT.parent / "EtG_Data")

        def formal(path):
            return any(Path(path).is_relative_to(root) for root in formal_roots)

        old_formal = {row["path"]: row for row in original_inputs["files"] if formal(row["path"])}
        new_formal = {path: row for path, row in current.items() if formal(path)}
        check("formal discovery adds only the two authorized PID19620 logs",
              set(new_formal) - set(old_formal) == {row["path"] for row in added} and
              not (set(old_formal) - set(new_formal)))
        changed_formal = {
            path for path in old_formal
            if old_formal[path]["sha256"].upper() != new_formal[path]["sha256"].upper()
        }
        check("formal hashes differ only at the 12 acknowledged exact paths",
              changed_formal == {row["path"] for row in changes})
        scope = []
        for row in changes + added:
            path = row["path"]
            observed = identity(path)
            confirmed = (row.get("after") or row.get("sha256")).upper()
            check("current and frozen hash matches acknowledged bytes: " + path,
                  observed["sha256"] == confirmed == current[path]["sha256"].upper() and
                  observed["size"] == row["bytes"] == current[path]["size"])
            is_change = "before" in row
            if is_change:
                check("original hash matches acknowledged before: " + path,
                      old_rows[path]["sha256"].upper() == row["before"].upper() ==
                      old_formal[path]["sha256"].upper())
            scope.append({
                **observed, "kind": "confirmed_changed" if is_change else "confirmed_added",
                "originalSha256": row.get("before"),
                "confirmation": str(ack_path if is_change else log_path),
                "newBaselineSha256": observed["sha256"],
                "futureChangesAllowed": False,
            })
        report["scope"] = scope
        report["formalDiscovery"] = {"before": len(old_formal), "after": len(new_formal),
                                    "changed": 12, "added": 2, "removed": 0}
        report["historicalNewLogByteEqualityProven"] = False
        report["historicalNewLogBoundary"] = (
            "The original protection report recorded new paths without hashes. "
            "These are current measured hashes, not a retroactive claim about that observation."
        )

        for row in capture["evidence"]:
            check("historical failed manifest matches frozen capture: " + row["path"],
                  digest(row["path"]) == row["sha256"].upper() == digest(row["frozen"]))
        for row in capture["snapshots"]:
            check("historical observed bytes remain intact: " + row["frozen"],
                  digest(row["frozen"]) == row["sha256"].upper())
        check("original failure is still FAIL",
              load(ORIGINAL_FAILURE / "audit-validation.json")["status"] == "FAIL")

        failures = []
        for root in (ORIGINAL_FAILURE, OTHER_FAILURE):
            paths = sorted(path for path in root.rglob("*") if path.is_file())
            check("frozen audit exists and has evidence: " + str(root), bool(paths))
            check("frozen audit has no external file targets: " + str(root),
                  all(path.resolve().is_relative_to(root.resolve()) for path in paths))
            failures.append({"path": str(root), "files": [identity(path) for path in paths]})
        frozen_manifest = out / "frozen-failures-before.json"
        write_new(frozen_manifest, failures)
        report["frozenFailures"] = identity(frozen_manifest)
        report["unchangedProtectionGate"] = identity(PROJECT / "tools/sync_audit/finalize.py")
        report["liveGameProcessesAfter"] = game_processes()
        check("no game process entered the baseline capture window", not report["liveGameProcessesAfter"])
        report["status"] = "PASS_SCOPED_BASELINE_RESET"
    except Exception as error:
        report["status"], report["error"] = "FAIL", repr(error)
        raise
    finally:
        report["finished"] = datetime.now().astimezone().isoformat()
        if out.is_dir():
            write_new(out / "baseline-reset-record.json", report)
        print(json.dumps({"status": report["status"], "audit": str(out),
                          "checks": len(report["checks"])}), flush=True)


if __name__ == "__main__":
    main()
