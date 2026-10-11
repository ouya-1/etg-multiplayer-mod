"""Publish the verified recovery snapshot increment without narrowing the full goal."""
import argparse
import hashlib
import json
from pathlib import Path

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def relative(path):
    return path.resolve().relative_to(PROJECT).as_posix()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--integration", type=Path, required=True)
    args = parser.parse_args()
    path = args.integration.resolve()
    integration = load(path)
    assert path.parent.parent == LEDGER
    assert integration["status"] == "PASS" and all(row["passed"] for row in integration["checks"])
    for record in integration["identities"] + integration["helpers"] + [integration["script"]]:
        assert digest(Path(record["path"])) == record["sha256"].upper(), record["path"]
    old = load(LEDGER / "matrix-v45.json")
    assert not (LEDGER / "matrix-v46.json").exists()
    progress_path = PROJECT / "tools/sync_implementation_progress.json"
    assert digest(progress_path) == old["checkpoint"]["progress"]["sha256"].upper()
    assert digest(Path(integration["progressFreeze"]["path"])) == digest(progress_path)
    raw = progress_path.read_bytes()
    progress = json.loads(raw.decode("utf-8-sig"))
    assert progress["protocol"] == 127 and progress["phaseZero"]["counts"]["terminal"] == 0
    assert len(progress["groups"]) == 8
    root = relative(LEDGER)
    audit = "local/sync-audit-20261010-203940-539"
    proof = relative(Path(integration["recoveryProof"]["path"]))
    evidence = [
        proof, relative(Path(integration["currentBuild"]["path"])),
        root + "/recovery-journal-income-checkpoint-v46.md",
        root + "/audit-tests-recovery-journal-v46-final/result.json",
        *[root + "/" + action + "-recovery-journal-v46-controls/result.json"
          for action in ("recovery", "recovery-plugin", "recovery-coin-grant", "recovery-coin-snapshot")],
        relative(path), audit + "/index.json", audit + "/audit-validation.json",
        audit + "/artifact-repeatability.json", audit + "/final-repeatability.json",
    ]
    for name in evidence:
        assert (PROJECT / name).is_file(), name
    remaining = [
        "Native equipment mounting/deserialization and terminal receipt failure atomicity remain open; "
        "the tested real recovery chain uses empty inventory and explicit native boundary fixtures.",
        "Real filesystem crash durability, partial native recovery and authorized isolated two-end "
        "acceptance remain unverified. The known first-native-write protection boundary is unresolved.",
        "All eight groups, independent semantic denominator, exact per-item product mapping and "
        "ten-fault coverage remain open, including native audio pose/RTPC and active-playing baseline.",
    ]
    entry = {
        "state": "applied-income-snapshot-cut-verified-offline-native-recovery-open",
        "protocol": 127, "clientJournalFormat": 11, "hostAndIncomeFormat": 10,
        "itemsClosed": 0, "nativeExecution": False, "deploy": False,
        "scope": "Capture native balance with InMemoryAppliedCommit/InMemoryAppliedEarned; reject "
                 "mixed scope/player/wallet/balance snapshots before publishing recovery bytes. "
                 "Do not promote the separate income journal's durability watermark.",
        "supersedes": "V45 source-derived duplicate income snapshot finding F2 only for the exercised "
                      "managed capture/frame/restore/baseline chain. Ambiguous client format 10 "
                      "is rejected; no lossy repair or migration is invented.",
        "regression": {"checks": 65, "beforeFailures": 59, "afterFailures": 0,
                       "compiledMutants": 18, "equipmentCases": 0, "realApiSources": 281,
                       "toolTests": 283, "controls": [30, 114, 51, 80]},
        "evidence": evidence, "remaining": remaining,
    }
    phase = progress["phaseZero"]
    phase["recoveryJournalIncomeV46"] = entry
    phase["coordinatorToolTests"] = 283
    phase["currentFullAudit"] = {
        "path": audit, "state": "verified-incremental-audit-recovery-snapshot-source-evidence-only",
        "refreshRequired": False, "sourceCount": 281, "counts": integration["counts"]["current"],
        "scope": "Nine repeatable stages, seven forced code-related stages, ten final and three "
                 "artifact repeat checks; independent product/protection integration. "
                 "Source findings do not close semantic items.",
        "newItemsClosed": 0, "priorAudit": phase["currentFullAudit"]["path"],
        "integration": relative(path),
    }
    phase["evidence"] = list(dict.fromkeys(phase["evidence"] + evidence))
    for group in progress["groups"]:
        if group["id"] in ("recovery-namespace", "transaction-result"):
            group["recoveryJournalIncome"] = {
                "state": entry["state"], "itemsClosed": 0, "nativeExecution": False,
                "evidence": proof, "remaining": remaining,
            }
            group["evidence"] = list(dict.fromkeys(group["evidence"] + evidence))
    progress["commands"].append({
        "command": "py -3.13 -B " + relative(LEDGER / "verify-audit-v46.py") + " --audit " + audit,
        "exit": 0, "meaning": "Independent integration PASS: " + relative(path) +
        "; applied-income snapshot evidence only, all eight groups and terminal=0 retained.",
    })
    assert phase["counts"] == old["phaseZero"]["counts"]
    assert {row["id"]: row["status"] for row in progress["groups"]} == {
        row["id"]: row["status"] for row in old["groups"]}
    newline = "\r\n" if b"\r\n" in raw else "\n"
    output = (json.dumps(progress, ensure_ascii=False, indent=2) + "\n").replace("\n", newline)
    progress_path.write_bytes(output.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    print(json.dumps({"status": "PROGRESS_UPDATED", "protocol": 127, "sha256": digest(progress_path),
                      "nativeExecution": False, "itemsClosed": 0}))


if __name__ == "__main__":
    main()
