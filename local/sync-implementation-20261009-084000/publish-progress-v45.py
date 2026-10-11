"""Publish V45 only after current-source integration, retaining the complete goal."""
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
    old = load(LEDGER / "matrix-v44.json")
    assert not (LEDGER / "matrix-v45.json").exists()
    progress_path = PROJECT / "tools/sync_implementation_progress.json"
    assert digest(progress_path) == old["checkpoint"]["progress"]["sha256"].upper()
    assert digest(Path(integration["progressFreeze"]["path"])) == digest(progress_path)
    raw = progress_path.read_bytes()
    progress = json.loads(raw.decode("utf-8-sig"))
    assert progress["protocol"] == 127 and progress["phaseZero"]["counts"]["terminal"] == 0
    assert len(progress["groups"]) == 8
    root = relative(LEDGER)
    audit = "local/sync-audit-20261010-194527-218"
    proof = relative(Path(integration["orderProof"]["path"]))
    safety = relative(Path(integration["readonlyGate"]["path"]))
    evidence = [
        proof, safety, relative(Path(integration["poseContract"]["path"])),
        relative(Path(integration["currentBuild"]["path"])),
        relative(Path(integration["currentRoute"]["path"])),
        root + "/authored-audio-order-checkpoint-v45.md",
        root + "/audit-tests-authored-audio-order-v45-final/result.json",
        *[root + "/" + action + "-authored-audio-order-v45-controls/result.json"
          for action in ("recovery", "recovery-plugin", "recovery-coin-grant", "recovery-coin-snapshot")],
        relative(path), audit + "/index.json", audit + "/audit-validation.json",
        audit + "/artifact-repeatability.json", audit + "/final-repeatability.json",
        "build/real-play-20261010-190954-998/result.json",
    ]
    for name in evidence:
        assert (PROJECT / name).is_file(), name
    remaining = [
        "Native command-space pose including offset/orientation, first registration and "
        "static/virtual/manual setter semantics; RTPC, environments/listeners and resource-specific "
        "one-shot/loop/stop behavior remain unimplemented or unverified.",
        "Active-playing overflow/reconnect baseline remains open; storage ACK is not playback.",
        "Independent semantic denominator and exact identity-to-product-to-ten-fault mapping "
        "for every item across all eight groups remain open.",
        "Authorized isolated two-end native acceptance requires protection before Unity native "
        "Analytics first write. Current gate blocks both authorized and unauthorized live launches; "
        "COMPILE_ONLY is not native isolation or gameplay proof.",
    ]
    entry = {
        "state": "pending-event-position-barrier-verified-offline-native-semantics-open",
        "protocol": 127, "itemsClosed": 0, "nativeExecution": False, "deploy": False,
        "scope": "Suppress Position while any older journal event or native PostEvent invocation "
                 "is pending; retain terminal End progress and deferred emitter queue membership. "
                 "Global barrier survives partial 32-event drains and required-peer backpressure.",
        "supersedes": "V44 managed-fixture event/lifecycle ordering only. No wire change, "
                      "full-pose implementation, resource closeout or native playback claim.",
        "regression": {"checks": 338, "beforeFailures": 5, "afterFailures": 0,
                       "compiledMutants": 7, "fullDllRoutes": 69, "realApiSources": 281,
                       "toolTests": 276, "controls": [30, 114, 51, 80]},
        "evidence": evidence, "remaining": remaining,
    }
    phase = progress["phaseZero"]
    phase["authoredAudioOrderV45"] = entry
    phase["readonlyNativeLaunchV45"] = {
        "state": "authorized-bypass-removed-first-native-write-isolation-still-open",
        "checks": 8, "beforeFailures": 2, "afterFailures": 0,
        "legacyChecks": 17, "gateMutants": 3, "independentChecks": 311,
        "launched": 0, "nativeIsolationProven": False, "itemsClosed": 0,
        "evidence": safety,
    }
    phase["coordinatorToolTests"] = 276
    phase["currentFullAudit"] = {
        "path": audit, "state": "verified-incremental-audit-event-order-source-evidence-only",
        "refreshRequired": False, "sourceCount": 281, "counts": integration["counts"]["current"],
        "scope": "Nine repeatable stages, seven forced code-related stages, ten final and three "
                 "artifact repeat checks; independent product/protection integration. "
                 "Findings remain source evidence and do not close semantic items.",
        "newItemsClosed": 0, "priorAudit": phase["currentFullAudit"]["path"],
        "integration": relative(path),
    }
    phase["evidence"] = list(dict.fromkeys(phase["evidence"] + evidence))
    for group in progress["groups"]:
        if group["id"] in ("authority-events", "owned-presentation"):
            group["authoredAudioOrder"] = {
                "state": entry["state"], "itemsClosed": 0, "nativeExecution": False,
                "evidence": proof, "remaining": remaining,
            }
            group["evidence"] = list(dict.fromkeys(group["evidence"] + evidence))
        if group["id"] == "authority-events":
            group["remaining"][0] = (
                "authored audio native command-space pose/RTPC/resource semantics, active-playing "
                "overflow/reconnect baseline and per-resource native acceptance; ordered lifecycle "
                "and pending-event Position barrier verified offline through V45")
    progress["commands"].append({
        "command": "py -3.13 -B " + relative(LEDGER / "verify-audit-v45.py") + " --audit " + audit,
        "exit": 0, "meaning": "Independent integration PASS: " + relative(path) +
        "; bounded event-order and readonly-launch evidence, all eight groups and terminal=0 retained.",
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
