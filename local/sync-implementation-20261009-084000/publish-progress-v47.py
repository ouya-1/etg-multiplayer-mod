"""Publish V47 progress only from a fully bound, independently reviewed audit."""
import argparse
import hashlib
import json
from pathlib import Path

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def verify(record):
    path = Path(record["path"])
    assert path.is_file() and digest(path) == record["sha256"].upper(), str(path)
    assert "size" not in record or path.stat().st_size == record["size"], str(path)


def relative(path):
    return Path(path).resolve().relative_to(PROJECT).as_posix()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--integration", type=Path, required=True)
    args = parser.parse_args()
    integration_path = args.integration.resolve()
    integration = load(integration_path)
    assert integration_path.parent.parent == LEDGER
    assert integration["status"] == "PASS"
    assert integration["checks"] and all(row["passed"] is True for row in integration["checks"])
    for record in integration["identities"] + [integration["script"]]:
        verify(record)
    assert not (LEDGER / "matrix-v47.json").exists()
    versions = [int(path.stem[8:]) for path in LEDGER.glob("matrix-v*.json")
                if path.stem[8:].isdigit()]
    assert max(versions) == 45, "V47 must explicitly follow the last accepted V45, not invent V46"
    old = load(LEDGER / "matrix-v45.json")
    progress_path = PROJECT / "tools/sync_implementation_progress.json"
    assert digest(progress_path) == old["checkpoint"]["progress"]["sha256"].upper()
    assert integration["progressFreeze"]["sha256"].upper() == digest(progress_path)
    verify(integration["progressFreeze"])
    raw = progress_path.read_bytes()
    progress = json.loads(raw.decode("utf-8-sig"))
    assert progress["protocol"] == 127 and progress["status"] == "in-progress"
    assert progress["phaseZero"]["counts"]["terminal"] == 0 and len(progress["groups"]) == 8
    assert integration["sourceCount"] == 287 and integration["protocol"] == 131
    audit = relative(integration["audit"])
    root = relative(LEDGER)
    shot_counterexample = LEDGER / "pi-shot-next-20261011-190935-083/before-01/result.json"
    shot_before = load(shot_counterexample)
    assert (shot_before["status"] == "FAIL_ACTUAL_PRODUCT_PATH"
            and shot_before["compileExit"] == 0 and shot_before["testExit"] == 1
            and shot_before["checks"] == 87 and len(shot_before["failures"]) == 8
            and not shot_before["nativeUnityExecution"])
    evidence = list(dict.fromkeys([
        relative(integration_path), relative(integration["auditReview"]["path"]),
        relative(integration["productReview"]["path"]),
        relative(integration["currentBuild"]["path"]),
        relative(integration["currentControls"]["path"]),
        relative(integration["currentNative"]["path"]),
        relative(integration["earlierRecoveryRestart"]["path"]),
        relative(shot_counterexample),
        root + "/v47gc-194653005/result.json",
        root + "/checkpoint-v47.md",
        audit + "/baseline-reset-record.json", audit + "/frozen-failures-before.json",
        audit + "/index.json", audit + "/audit-validation.json",
        audit + "/artifact-repeatability.json", audit + "/final-repeatability.json",
    ]))
    for name in evidence:
        assert (PROJECT / name).is_file(), name
    remaining = [
        "Resolve the independent semantic denominator and exact per-item producer, transport, "
        "consumer, ownership, cleanup, resource and ten-fault mapping for all visible mechanisms.",
        "Continue recovery terminal effects, native partial-failure and persistence contracts, "
        "host continuation, shots, budgets, cross-floor leases and seat reuse beyond bounded controls.",
        "Fix the known native projectile owner-transfer defect: eight current-product failures "
        "out of 87 checks; stale player presentation, backpressure and same-object reacquisition "
        "remain open. The proposed source is not in the V47 DLL.",
        "Continue transaction reservation/debit/delivery, shrines, companions, synergies, orbitals, "
        "followers, hovering guns and Phantom Agunim presentation ownership.",
        "Complete native nine-float audio pose, registration and setter semantics, RTPC, play "
        "identity, overflow, reconnect, resource-specific lifecycle and actual audibility.",
        "Continue every other player-visible synchronization item not represented by these "
        "milestones. Eight groups and V47 are not a completion ceiling.",
        "Native tests use the explicitly authorized save-protection waiver, not verified "
        "isolation. Preserve exact process ownership, formal non-save files, frozen candidates, "
        "fault and finalization gates; no formal plugin deployment or forced readiness.",
    ]
    progress["protocol"] = 131
    progress["scope"] = (
        "Implement and accept all player-visible synchronization, not only eight groups or "
        "a version milestone. V47 binds bounded current-product and native host-restart evidence. "
        "The semantic denominator remains unknown and no semantic item is closed. "
        "The user-authorized 14-path baseline reset exists only in the new audit; all other "
        "protection and all frozen failures remain intact."
    )
    progress["remainingCommon"] = remaining
    phase = progress["phaseZero"]
    phase["recoveryAndOwnershipV47"] = {
        "state": "current-product-controls-and-bounded-native-host-world-verified-full-goal-open",
        "protocol": 131, "sourceCount": 287, "itemsClosed": 0, "deploy": False,
        "sourceDelta": integration["sourceDelta"],
        "currentControls": integration["controlSummary"],
        "nativeScope": {
            "currentHostRestartWorld": relative(integration["currentNative"]["path"]),
            "floorCount": 3, "controlledHostRestarts": 1,
            "earlierRecoveryRestart": relative(integration["earlierRecoveryRestart"]["path"]),
            "earlierRecoveryUsesDifferentDll": True,
            "saveChangesAllowed": True, "nativeIsolationVerified": False,
            "fullGoalAcceptance": False,
        },
        "evidence": evidence, "remaining": remaining,
    }
    phase["authorizedBaselineV47"] = {
        "state": "exact-user-confirmed-current-hash-baseline-only-in-new-audit",
        "authorizationMessageRef": "m00781", "changedPaths": 12, "newLogs": 2,
        "futureOrUnrelatedChangesAllowed": False, "originalFailuresRemainFailed": True,
        "formalDeployment": False, "restoration": False, "deleteLogs": False,
        "resetSaves": False, "evidence": audit + "/baseline-reset-record.json",
    }
    phase["knownShotOwnerTransferV47"] = {
        "state": "current-product-counterexample-open-next-increment",
        "checks": 87, "failures": 8, "priorControlsPassing": 74,
        "nativeUnityExecution": False, "fixIncludedInCheckpoint": False,
        "itemsClosed": 0, "evidence": relative(shot_counterexample),
    }
    phase["nativePolicyV47"] = {
        "state": "run-local-native-tests-authorized-save-protection-waived",
        "saveChangesAllowed": True, "nativeIsolationVerified": False, "deploy": False,
        "scope": "Supersedes historical isolation blockers, not ownership or non-save protection.",
        "historicalPolicyEntriesRetained": True,
    }
    phase["coordinatorToolTests"] = 339
    prior_audit = phase["currentFullAudit"]["path"]
    phase["currentFullAudit"] = {
        "path": audit, "state": "verified-current-source-audit-with-scoped-authorized-baseline",
        "refreshRequired": False, "sourceCount": 287, "counts": integration["counts"],
        "priorAudit": prior_audit, "integration": relative(integration_path),
        "newItemsClosed": 0,
        "scope": "Nine stages, forced repeat, artifact/final repeats and independent audit/product "
                 "integration. Source-evidence counts are not an independent semantic denominator.",
    }
    phase["workerAllocation"] = {
        "state": "2026-10-11-1900-refresh-user-authorized-and-task-tools-observed",
        "authorizationMessageRef": "m01077", "availabilityIsTimeSensitive": True,
        "permanentAvailabilityClaim": False,
        "rule": "402 Budget pool quota has been exhausted stops further Pi allocation until the "
                "next permitted refresh and availability verification; no provider or pool bypass.",
    }
    phase["evidence"] = list(dict.fromkeys(phase["evidence"] + evidence))
    for group in progress["groups"]:
        group["recoveryAndOwnershipV47"] = {
            "state": "bounded-cross-cutting-controls-not-mechanism-closeout",
            "itemsClosed": 0, "evidence": relative(integration_path),
        }
        group["evidence"] = list(dict.fromkeys(group["evidence"] + evidence))
    progress["commands"].append({
        "command": "py -3.13 -B " + root + "/verify-audit-v47.py --audit " + audit,
        "exit": 0, "meaning": "Independent current audit and product integration PASS: "
        + relative(integration_path) + ". Explicit V47 follows accepted V45; V46 was not accepted.",
    })
    assert phase["counts"] == old["phaseZero"]["counts"]
    assert {row["id"]: row["status"] for row in progress["groups"]} == {
        row["id"]: row["status"] for row in old["groups"]}
    newline = "\r\n" if b"\r\n" in raw else "\n"
    output = (json.dumps(progress, ensure_ascii=False, indent=2) + "\n").replace("\n", newline)
    progress_path.write_bytes(output.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    print(json.dumps({"status": "PROGRESS_UPDATED", "checkpoint": "V47", "protocol": 131,
                      "sha256": digest(progress_path), "itemsClosed": 0}))


if __name__ == "__main__":
    main()
