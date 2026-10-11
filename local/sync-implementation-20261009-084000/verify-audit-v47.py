"""Bind the authorized V47 audit, current product controls and independent reviews."""
import argparse
from datetime import datetime
import hashlib
import json
from pathlib import Path
import re
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]
PREVIOUS = PROJECT / "local/sync-audit-20261010-194527-218"
BUILD = LEDGER / "build-checkpoint-world-reload-20261011-1740/result.json"
CONTROLS = LEDGER / "v47-gates-after-20261011-185222-405/result.json"
NATIVE = PROJECT / "build/real-play-20261011-180224-020/result.json"
PREFLIGHT = PROJECT / "build/real-play-20261011-180159-716/result.json"
EARLIER = PROJECT / "build/real-play-20261011-173120-509/result.json"
PRODUCT_HASH = "E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457"
ADDED = {
    "EtgMultiplayerIdentityAnnouncements.cs", "EtgMultiplayerPlayerShotLease.cs",
    "EtgMultiplayerPlayerShotProduction.cs", "EtgMultiplayerRecoveryCommit.cs",
    "EtgMultiplayerRecoveryCompletion.cs", "EtgMultiplayerShrineTransactions.cs",
}
CHANGED = {
    "EtgMultiplayerCurrency.cs", "EtgMultiplayerEnvironment.cs", "EtgMultiplayerFloors.cs",
    "EtgMultiplayerGoop.cs", "EtgMultiplayerHostContinuation.cs", "EtgMultiplayerIdentity.cs",
    "EtgMultiplayerLifecycle.cs", "EtgMultiplayerMod.cs", "EtgMultiplayerNpcContributions.cs",
    "EtgMultiplayerNpcTradeStorage.cs", "EtgMultiplayerPlayerShots.cs", "EtgMultiplayerProtocol.cs",
    "EtgMultiplayerReconnect.cs", "EtgMultiplayerRecoveryJournal.cs", "EtgMultiplayerRecoveryState.cs",
    "EtgMultiplayerRestart.cs", "EtgMultiplayerSession.cs", "EtgMultiplayerShrineRules.cs",
    "EtgMultiplayerShrines.cs",
}
NEW_FINDINGS = {
    "F50-recovery-journal-income": "snapshot_applied_income_cut_native_acceptance_open",
    "F51-recovery-inventory-failure": "partial_inventory_refused_actor_quarantined_native_acceptance_open",
    "F52-goop-player-step": "player_step_lifetime_host_only_native_acceptance_open",
    "F53-receive-admission": "fair_receive_capacity_reserved_native_acceptance_open",
    "F54-floor-deadline": "bounded_floor_attempt_native_acceptance_open",
}


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def identity(path):
    path = Path(path).resolve()
    return {"path": str(path), "size": path.stat().st_size, "sha256": digest(path)}


def descriptors(value):
    if isinstance(value, dict):
        if isinstance(value.get("path"), str) and isinstance(value.get("sha256"), str):
            yield value
        for child in value.values():
            yield from descriptors(child)
    elif isinstance(value, list):
        for child in value:
            yield from descriptors(child)


def findings(path):
    with Path(path).open(encoding="utf-8-sig") as stream:
        rows = [json.loads(line) for line in stream if line.strip()]
    result = {row["id"]: row for row in rows}
    assert len(result) == len(rows), "duplicate finding identity"
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    parser.add_argument("--audit-review", type=Path, required=True)
    parser.add_argument("--product-review", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    out = LEDGER / ("audit-integration-v47-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "command": [sys.executable, *sys.argv],
              "checks": [], "identities": [], "itemsClosed": 0, "nativeExecuted": False}
    bound = {}
    measured = {}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        assert condition, name

    def verify(record):
        path = Path(record["path"]).resolve()
        check("file exists " + str(path), path.is_file())
        stat = path.stat()
        cache_key = (str(path), stat.st_size, stat.st_mtime_ns)
        sha = measured.setdefault(cache_key, None)
        if sha is None:
            sha = measured[cache_key] = digest(path)
        check("identity " + str(path), sha == record["sha256"].upper()
              and ("size" not in record or stat.st_size == record["size"]))
        actual = {"path": str(path), "size": stat.st_size, "sha256": sha}
        check("no conflicting consumed identity " + str(path),
              str(path) not in bound or bound[str(path)] == actual)
        bound[str(path)] = actual

    def bind(path):
        record = identity(path)
        verify(record)
        return load(path)

    def review(path, status, prefix):
        path = path.resolve()
        check("independent review owned path " + prefix,
              path.is_relative_to(LEDGER) and
              path.relative_to(LEDGER).parts[0].startswith(prefix))
        result = bind(path)
        check("independent review " + status, result["status"] == status and result["checks"]
              and all(row["passed"] is True for row in result["checks"]))
        check("independent review has concrete inputs " + prefix,
              bool(result["consumed"]) and isinstance(result["script"], dict))
        for row in result["consumed"] + [result["script"]]:
            verify(row)
        return identity(path)

    try:
        check("fresh audit is a direct project local directory",
              audit.parent == PROJECT / "local" and audit.name.startswith("sync-audit-")
              and audit not in (PREVIOUS, PROJECT / "local/sync-audit-20261010-203940-539"))
        matrix_path = LEDGER / "matrix-v45.json"
        check("last accepted V45 identity", digest(matrix_path) ==
              "0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6")
        old_matrix = bind(matrix_path)
        progress = PROJECT / "tools/sync_implementation_progress.json"
        freeze = audit / "progress-before-v47.json"
        check("progress unchanged before independent acceptance",
              digest(progress) == digest(freeze) ==
              old_matrix["checkpoint"]["progress"]["sha256"].upper())
        bind(freeze)
        report["progressFreeze"] = identity(freeze)
        report["auditReview"] = review(args.audit_review, "PASS_AUDIT_PROTECTION_INTEGRATION",
                                      "pi-v47-audit-review-")
        report["productReview"] = review(args.product_review, "PASS_BOUNDED_PRODUCT_INTEGRATION",
                                        "pi-v47-product-review-")
        baseline = bind(audit / "baseline-reset-record.json")
        check("scoped baseline reset passed", baseline["status"] == "PASS_SCOPED_BASELINE_RESET"
              and len(baseline["checks"]) == 60 and
              all(row["passed"] is True for row in baseline["checks"]))
        initial = bind(audit / "inputs.initial.json")
        inputs = bind(audit / "inputs.json")
        check("initial file baseline never rewritten", inputs["files"] == initial["files"])
        for row in inputs["files"]:
            verify(row)
        sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
        from audit import protected_files
        check("no new protected path", {str(path.resolve()) for path in protected_files(PROJECT)}
              <= {str(Path(row["path"]).resolve()) for row in inputs["files"]})
        frozen_failures = bind(audit / "frozen-failures-before.json")
        for directory in frozen_failures:
            root = Path(directory["path"])
            check("frozen failure file set " + str(root),
                  {str(path.resolve()) for path in root.rglob("*") if path.is_file()} ==
                  {str(Path(row["path"]).resolve()) for row in directory["files"]})
            for row in directory["files"]:
                verify(row)
        check("original failed audit remains FAIL", load(PROJECT /
              "local/sync-audit-20261010-203940-539/audit-validation.json")["status"] == "FAIL")
        for root in (PREVIOUS, audit):
            for row in bind(root / "index.json")["artifacts"]:
                verify(row)
        validation = bind(audit / "audit-validation.json")
        check("all final gates including protected baseline", validation["status"] == "PASS"
              and all(value is True for value in validation["checks"].values())
              and validation["checks"]["protected_baseline_unchanged"] is True)
        check("nine exact stage repeats", len(validation["repeatability"]) == 9 and
              all(rows and all(value is True for value in rows.values())
                  for rows in validation["repeatability"].values()))
        for name, count in (("final-repeatability.json", 10), ("artifact-repeatability.json", 3)):
            repeat = bind(audit / name)
            check("exact repeat " + name, repeat["status"] == "PASS"
                  and len(repeat["comparison"]) == count
                  and all(value is True for value in repeat["comparison"].values())
                  and repeat["before"] == repeat["after"])
            for filename, sha in repeat["after"].items():
                verify({"path": str(audit / filename), "sha256": sha})
        execution = bind(audit / "pipeline-execution.json")
        runs = execution["history"] + [execution]
        check("two completed pipeline invocations", len(runs) == 2
              and all(run.get("finished") for run in runs))
        check("initial reuse then complete forced pipeline",
              [len(run["commands"]) for run in runs] == [8, 10])
        for run in runs:
            for row in run["commands"]:
                check("executed command succeeded " + str(row["command"]), row["exitCode"] == 0)
                verify({"path": row["log"], "sha256": row["logSha256"]})
        build = bind(BUILD)
        for row in descriptors(build):
            verify(row)
        current = {str(path.resolve()): digest(path) for path in (PROJECT / "src").glob("*.cs")}
        old = {row["path"]: row["sha256"].upper() for row in old_matrix["checkpoint"]["currentSources"]}
        added = {Path(path).name for path in current.keys() - old.keys()}
        removed = {Path(path).name for path in old.keys() - current.keys()}
        changed = {Path(path).name for path in current.keys() & old.keys() if current[path] != old[path]}
        check("exact six added nineteen changed zero removed",
              added == ADDED and changed == CHANGED and not removed)
        check("287 current sources and seventeen real API references",
              len(current) == len(build["sources"]) == 287 and len(build["references"]) == 17
              and build["compileExit"] == 0 and build["nativeRuntime"] is False and current ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]} ==
              {row["path"]: row["sha256"].upper() for row in inputs["files"]
               if row["role"] == "current_product_source"})
        check("exact candidate DLL and protocol131", build["artifact"]["sha256"].upper() == PRODUCT_HASH
              and re.search(r"public const byte Revision\s*=\s*131\s*;",
                            (PROJECT / "src/EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")))
        batch = bind(CONTROLS)
        check("all thirteen current-source controls", batch["status"] == "PASS_CURRENT_PRODUCT_CONTROLS"
              and len(batch["runs"]) == 13 and not batch["failed"]
              and all(row["exit"] == 0 for row in batch["runs"])
              and batch["nativeUnityExecution"] is False and batch["productEdited"] is False)
        for row in descriptors(batch):
            verify(row)
        for row in batch["runs"]:
            for result in row["results"]:
                for record in descriptors(load(result["path"])):
                    verify(record)
        native, preflight, earlier = bind(NATIVE), bind(PREFLIGHT), bind(EARLIER)
        check("current frozen native preflight", preflight["status"] == "COMPILE_ONLY"
              and preflight["launched"] == 0 and preflight["productHash"] == PRODUCT_HASH)
        check("current full host restart world and third floor",
              native["status"] == "PASS" and native["productHash"] == PRODUCT_HASH
              and native["hostRestart"] is True and native["hostRestartWorldMutation"] is True
              and native["floorCount"] == 3 and native["launched"] == 3
              and native["deliberateInterruptions"] == 1 and native["saveChangesAllowed"] is True
              and native["nativeIsolationVerified"] is False and native["faultCheckCompleted"] is True)
        finalization = bind(NATIVE.parent / "process-finalization.json")
        check("all owned native processes disposed", not finalization["failures"]
              and len(finalization["processes"]) == 3 and
              all(row["result"]["disposed"] is True and not row["result"]["failures"]
                  for row in finalization["processes"]))
        check("earlier client restart remains distinct historical DLL evidence",
              earlier["status"] == "PASS" and earlier["recoveryRestart"] is True
              and earlier["productHash"] ==
              "0D08C7B56826540ADCA1CA3D4D3516206FF1F1783B24DFF07936DE2AFEC3ABDE"
              and earlier["productHash"] != PRODUCT_HASH)
        prior_findings, new_findings = findings(PREVIOUS / "findings.jsonl"), findings(audit / "findings.jsonl")
        check("all forty-nine prior findings retained unchanged", len(prior_findings) == 49
              and prior_findings.keys() <= new_findings.keys() and
              all(row["seedStatus"] == new_findings[key]["seedStatus"] for key, row in prior_findings.items()))
        check("exact five bounded source findings", {
            key: row["seedStatus"] for key, row in new_findings.items()
            if key not in prior_findings} == NEW_FINDINGS)
        check("source-evidence ceiling retained",
              all(row["verificationLevel"] == "source_evidence" for row in new_findings.values()))
        check("unknown denominator and zero terminal items retained",
              old_matrix["phaseZero"]["counts"]["terminal"] == 0 and
              old_matrix["phaseZero"]["counts"]["confirmedIndependentVisibleMechanisms"] is None)
        report.update(
            audit=str(audit), sourceCount=287, protocol=131, currentBuild=identity(BUILD),
            currentControls=identity(CONTROLS), currentNative=identity(NATIVE),
            earlierRecoveryRestart=identity(EARLIER),
            sourceDelta={"added": sorted(added), "changed": sorted(changed), "removed": sorted(removed)},
            counts=validation["counts"],
            controlSummary={"currentSuites": 13, "auditToolTests": 339, "reliableIdentity": 245,
                            "historicalRegressionControls": [30, 114, 51, 80],
                            "hostTickGuardMutantsKilled": 2, "nativeUnityExecution": False},
            status="PASS")
    except Exception as error:
        report["status"], report["error"] = "FAIL", repr(error)
        raise
    finally:
        report["identities"] = list(bound.values())
        report["script"] = identity(Path(__file__).resolve())
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out),
                          "checks": len(report["checks"])}), flush=True)


if __name__ == "__main__":
    main()
