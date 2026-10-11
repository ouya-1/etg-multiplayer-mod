"""Publish structured V44 progress only after independent integration PASS."""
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
    integration_path = args.integration.resolve()
    integration = load(integration_path)
    assert integration_path.parent.parent == LEDGER
    assert integration["status"] == "PASS" and all(row["passed"] for row in integration["checks"])
    for record in integration["identities"] + integration["helpers"] + [integration["script"]]:
        path = Path(record["path"])
        assert digest(path) == record["sha256"].upper(), path
    progress_path = PROJECT / "tools/sync_implementation_progress.json"
    old = load(LEDGER / "matrix-v43.json")
    assert not (LEDGER / "matrix-v44.json").exists()
    assert digest(progress_path) == old["checkpoint"]["progress"]["sha256"].upper()
    assert digest(Path(integration["progressFreeze"]["path"])) == digest(progress_path)
    raw = progress_path.read_bytes()
    progress = json.loads(raw.decode("utf-8-sig"))
    assert progress["protocol"] == 126 and progress["phaseZero"]["counts"]["terminal"] == 0
    assert len(progress["groups"]) == 8
    root = relative(LEDGER)
    audit = "local/sync-audit-20261010-182559-409"
    proof = root + "/authored-audio-lifecycle-review-final-20261010-1825/result.json"
    evidence = [
        proof, relative(Path(integration["currentBuild"]["path"])),
        relative(Path(integration["currentRoute"]["path"])),
        root + "/authored-audio-lifecycle-checkpoint-v44.md",
        root + "/audit-tests-authored-audio-lifecycle-v44/result.json",
        *[root + "/" + action + "-authored-audio-lifecycle-v44-controls/result.json"
          for action in ("recovery", "recovery-plugin", "recovery-coin-grant", "recovery-coin-snapshot")],
        relative(integration_path), audit + "/index.json", audit + "/audit-validation.json",
        audit + "/artifact-repeatability.json", audit + "/final-repeatability.json",
        "build/real-play-20261010-181258-096/result.json",
    ]
    for path in evidence:
        assert (PROJECT / path).is_file(), path
    entry = {
        "state": "bounded-emitter-lifecycle-verified-offline-native-semantics-and-baseline-open",
        "protocol": 127, "itemsClosed": 0, "nativeExecution": False, "deploy": False,
        "scope": "Exact owner/emitter lease pairs; ordered immutable Position=3 and End=4; "
                 "moving emitter updates without PostEvent, terminal cleanup, bounded tracking "
                 "and scope/reentry fences. Evidence is not per-resource or Unity/Wwise acceptance.",
        "supersedes": "V43 moving-emitter and owner/emitter-termination gaps only at the bounded "
                      "actual-product managed-fixture level. Historical V43 evidence remains unchanged.",
        "regression": {"checks": 332, "beforeFailures": 27, "afterFailures": 0, "compiledMutants": 18,
                       "fullDllRoutes": 69, "realApiSources": 281,
                       "toolTests": 269, "controls": [30, 114, 51, 80]},
        "bounds": {"peerEmitters": 128, "lifecycleScansPerTick": 32, "sendsPerPeerPerTick": 8,
                   "outstandingSequenceSpan": 64},
        "evidence": evidence,
        "remaining": [
            "Native offset/orientation/RTPC, environments/listener overrides and each resource's "
            "one-shot, loop, stop and duration semantics.",
            "Active-playing overflow and reconnect baselines; storage ACK is not playback. "
            "Retire-before-Post avoids uncertain replay but does not establish zero loss.",
            "Independent semantic denominator, exact inventory identity mappings and ten-fault "
            "product regressions for every item across all eight groups.",
            "New authorized isolated two-end native acceptance after complete protection preflight; "
            "COMPILE_ONLY launched=0 is not runtime or native-storage-isolation proof.",
        ],
    }
    progress["protocol"] = 127
    phase = progress["phaseZero"]
    phase["authoredAudioLifecycleV44"] = entry
    phase["coordinatorToolTests"] = 269
    phase["currentFullAudit"] = {
        "path": audit, "state": "verified-incremental-audit-lifecycle-source-evidence-only",
        "refreshRequired": False, "sourceCount": 281, "counts": integration["counts"]["current"],
        "scope": "Nine-stage repeatable audit; seven forced code-related stages; ten final and three "
                 "artifact repeat checks; independent lifecycle/product identity integration PASS. "
                 "All findings are source evidence, not native acceptance or semantic completion.",
        "newItemsClosed": 0, "priorAudit": phase["currentFullAudit"]["path"],
        "integration": relative(integration_path),
    }
    phase["evidence"] = list(dict.fromkeys(phase["evidence"] + evidence))
    for group in progress["groups"]:
        if group["id"] in ("authority-events", "owned-presentation"):
            group["authoredAudioLifecycle"] = {
                "state": entry["state"], "itemsClosed": 0, "nativeExecution": False,
                "evidence": proof, "remaining": entry["remaining"],
            }
            group["evidence"] = list(dict.fromkeys(group["evidence"] + evidence))
        if group["id"] == "authority-events":
            group["remaining"][0] = (
                "authored audio native spatial/RTPC/one-shot/loop/stop semantics, active-playing "
                "overflow/reconnect baseline and per-resource native acceptance; bounded ordered "
                "position/termination and callback exclusion verified offline through V44")
    progress["commands"].append({
        "command": "py -3.13 -B " + relative(LEDGER / "verify-audit-v44.py") + " --audit " + audit,
        "exit": 0, "meaning": "Independent integration PASS: " + relative(integration_path) +
        "; bounded lifecycle product evidence only; full goal, all eight groups and terminal=0 retained.",
    })
    assert phase["counts"] == old["phaseZero"]["counts"]
    assert {row["id"]: row["status"] for row in progress["groups"]} == {
        row["id"]: row["status"] for row in old["groups"]}
    newline = "\r\n" if b"\r\n" in raw else "\n"
    output = (json.dumps(progress, ensure_ascii=False, indent=2) + "\n").replace("\n", newline)
    encoding = "utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"
    progress_path.write_bytes(output.encode(encoding))
    print(json.dumps({"status": "PROGRESS_UPDATED", "protocol": 127,
                      "sha256": digest(progress_path), "nativeExecution": False, "itemsClosed": 0}))


if __name__ == "__main__":
    main()
