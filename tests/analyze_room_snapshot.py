#!/usr/bin/env python3
# lane #297-a1 independent recomputation/validation for room snapshot/rewind/respawn receipts.
# Self-written; no code/resource from ETG-Gameplay-Dashboard (GPL-3.0-only) is copied or loaded.
# Python 3.7 compatible, no third-party packages.
#
# Usage:
#   python tests/analyze_room_snapshot.py --suite <suite-result.json> [--out analysis.json]
#   python tests/analyze_room_snapshot.py --selftest
#
# Exit codes: 0 = all checks passed (or selftest passed), 2 = a receipt/suite was rejected,
#             1 = usage/IO error.
import argparse
import copy
import hashlib
import json
import math
import os
import shutil
import sys
import tempfile

SCHEMA = 1
ISSUE = 297
STATUS_OK = "SNAPSHOT_OBSERVED"
REQUIRED_RECEIPT = [
    "schema", "issue", "runId", "suiteRunId", "caseId", "action", "status", "argv",
    "candidateSha256", "fixtureSha256", "cameraView", "windowStartFrame", "windowEndFrame",
    "windowFrames", "roleA", "roleB", "observationDrops", "inputRestored",
    "nativeUnityExecution", "productAcceptance", "snapshots", "diffs",
    "negativeControls", "uncovered",
]
REQUIRED_SUITE = [
    "schema", "issue", "suiteRunId", "status", "argv", "cameraView",
    "candidateSha256", "fixtureSha256", "windowStartFrame", "windowEndFrame",
    "windowFrames", "repeatsRequested", "cases", "uncovered",
]
PHASES = ("enter", "combat", "exit")
ACTIONS = ("snapshot", "rewind", "respawn", "intro")


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def load_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def is_sha256(value):
    if not isinstance(value, str) or len(value) != 64:
        return False
    try:
        int(value, 16)
    except ValueError:
        return False
    return True


def num(value, fallback=0.0):
    try:
        return float(value)
    except (TypeError, ValueError):
        return fallback


def diff_rows(baseline, after):
    """Recompute the fixture's diff rules from two snapshot objects."""
    rows = []
    expected = baseline.get("enemies") or []
    observed = after.get("enemies") or []
    matched = [False] * len(observed)
    for want in expected:
        found = -1
        for index in range(len(observed)):
            if matched[index]:
                continue
            have = observed[index]
            if have.get("enemyGuid") != want.get("enemyGuid"):
                continue
            dx = num(have.get("posX")) - num(want.get("posX"))
            dy = num(have.get("posY")) - num(want.get("posY"))
            if math.hypot(dx, dy) <= 0.25:
                found = index
                break
        item = "enemy[%d]:%s" % (int(num(want.get("slot"))), want.get("enemyGuid"))
        if found >= 0:
            matched[found] = True
            have = observed[found]
            health_equal = abs(num(have.get("health")) - num(want.get("health"))) <= 0.5
            phase_known = have.get("phase") in PHASES
            equal = health_equal and phase_known
            reason = None if equal else ("health differs" if not health_equal else "phase-not-observed")
            rows.append({"item": item, "equal": equal, "reason": reason})
        else:
            rows.append({"item": item, "equal": False, "reason": "enemy guid/position not restored"})
    for index in range(len(observed)):
        if matched[index]:
            continue
        have = observed[index]
        rows.append({
            "item": "enemy-extra[%d]:%s" % (int(num(have.get("slot"))), have.get("enemyGuid")),
            "equal": False,
            "reason": "enemy not present in baseline",
        })
    want_decor = baseline.get("decorations") or []
    have_decor = after.get("decorations") or []
    matched_decor = [False] * len(have_decor)
    for want in want_decor:
        found = -1
        for index in range(len(have_decor)):
            if matched_decor[index]:
                continue
            have = have_decor[index]
            if have.get("kind") != want.get("kind"):
                continue
            dx = num(have.get("posX")) - num(want.get("posX"))
            dy = num(have.get("posY")) - num(want.get("posY"))
            if math.hypot(dx, dy) <= 1.0:
                found = index
                break
        item = "decor[%s]:%s" % (want.get("kind"), want.get("name"))
        if found >= 0:
            matched_decor[found] = True
            have = have_decor[found]
            equal = (bool(want.get("present")) == bool(have.get("present"))
                     and bool(want.get("visible")) == bool(have.get("visible"))
                     and bool(want.get("broken")) == bool(have.get("broken")))
            want_state = want.get("materialState")
            if want_state is not None and want_state != have.get("materialState"):
                equal = False
            rows.append({"item": item, "equal": equal,
                         "reason": None if equal else "decoration state not restored"})
        else:
            rows.append({"item": item, "equal": False, "reason": "decoration missing after restore"})
    room = baseline.get("room") or {}
    room_after = after.get("room") or {}
    room_equal = (room.get("name") == room_after.get("name")
                  and room.get("category") == room_after.get("category"))
    rows.append({"item": "room", "equal": room_equal,
                 "reason": None if room_equal else "room identity changed"})
    return rows


def verify_snapshot(snapshot, label, checks):
    if not isinstance(snapshot, dict):
        checks.append((label + ":object", False, "snapshot is not an object"))
        return
    checks.append((label + ":schema", int(num(snapshot.get("schema"))) == SCHEMA, "schema==1"))
    checks.append((label + ":issue", int(num(snapshot.get("issue"))) == ISSUE, "issue==297"))
    camera = snapshot.get("camera") or {}
    checks.append((label + ":camera", camera.get("view") == "room", "camera.view==room"))
    enemies = snapshot.get("enemies")
    checks.append((label + ":enemies-array", isinstance(enemies, list), "enemies is array"))
    if isinstance(enemies, list):
        for row in enemies:
            guid = row.get("enemyGuid")
            ok = isinstance(guid, str) and len(guid) > 0 and guid != "unknown"
            ok = ok and row.get("phase") in PHASES
            ok = ok and math.isfinite(num(row.get("posX"), float("nan"))) \
                and math.isfinite(num(row.get("posY"), float("nan")))
            checks.append((label + ":enemy-fields", ok, "guid/phase/pos finite"))
    decorations = snapshot.get("decorations")
    checks.append((label + ":decor-array", isinstance(decorations, list), "decorations is array"))


def verify_receipt(receipt_path, checks):
    receipt = load_json(receipt_path)
    prefix = os.path.basename(receipt_path)
    missing = [name for name in REQUIRED_RECEIPT if name not in receipt]
    checks.append((prefix + ":required-fields", not missing, "missing=" + ",".join(missing)))
    if missing:
        return False
    checks.append((prefix + ":schema", int(num(receipt.get("schema"))) == SCHEMA, "schema==1"))
    checks.append((prefix + ":issue", int(num(receipt.get("issue"))) == ISSUE, "issue==297"))
    checks.append((prefix + ":camera", receipt.get("cameraView") == "room", "cameraView==room"))
    checks.append((prefix + ":product-acceptance", receipt.get("productAcceptance") is False, "productAcceptance=false"))
    checks.append((prefix + ":input-restored", receipt.get("inputRestored") == "NA", "inputRestored==NA"))
    checks.append((prefix + ":status", isinstance(receipt.get("status"), str), "status string"))
    checks.append((prefix + ":action", receipt.get("action") in ACTIONS, "known action"))
    checks.append((prefix + ":candidate-sha", is_sha256(receipt.get("candidateSha256")), "candidate sha256"))
    checks.append((prefix + ":fixture-sha", is_sha256(receipt.get("fixtureSha256")), "fixture sha256"))
    argv = receipt.get("argv")
    checks.append((prefix + ":argv", isinstance(argv, list) and len(argv) > 0, "argv non-empty"))
    uncovered = receipt.get("uncovered")
    checks.append((prefix + ":uncovered-array", isinstance(uncovered, list), "uncovered is array"))
    controls = receipt.get("negativeControls") or []
    controls_ok = len(controls) >= 5 and all(bool(item.get("passed")) for item in controls)
    checks.append((prefix + ":negative-controls", controls_ok, "at least 5 controls, all passed"))
    base_dir = os.path.dirname(os.path.abspath(receipt_path))
    snapshots = {}
    kinds = []
    for index, ref in enumerate(receipt.get("snapshots") or []):
        rel = ref.get("path")
        if not isinstance(rel, str) or not rel:
            checks.append((prefix + ":snapshot-path:%d" % index, False, "path missing"))
            continue
        path = os.path.normpath(os.path.join(base_dir, rel))
        if not os.path.isfile(path):
            checks.append((prefix + ":snapshot-exists:%d" % index, False, path))
            continue
        actual = sha256_file(path)
        checks.append((prefix + ":snapshot-sha:%d" % index, actual == str(ref.get("sha256", "")).upper(),
                       "sha256 match"))
        try:
            snapshot = load_json(path)
        except Exception as error:
            checks.append((prefix + ":snapshot-json:%d" % index, False, str(error)))
            continue
        verify_snapshot(snapshot, prefix + ":snapshot:%d" % index, checks)
        kind = ref.get("kind")
        kinds.append(kind)
        snapshots[str(kind)] = snapshot
    checks.append((prefix + ":baseline-present", "baseline" in snapshots, "baseline snapshot recorded"))
    action = receipt.get("action")
    if action in ACTIONS and action != "snapshot" and action != "intro":
        after_kind = "after-" + action
        checks.append((prefix + ":after-present", after_kind in snapshots, after_kind + " snapshot recorded"))
        if "baseline" in snapshots and after_kind in snapshots:
            recomputed = diff_rows(snapshots["baseline"], snapshots[after_kind])
            by_item = {}
            for row in recomputed:
                by_item[row["item"]] = row
            receipt_diffs = receipt.get("diffs") or []
            receipt_map = {}
            for row in receipt_diffs:
                receipt_map[str(row.get("item"))] = row
            mismatches = []
            for item, expected_row in by_item.items():
                got = receipt_map.get(item)
                if got is None:
                    mismatches.append(item + ":missing-in-receipt")
                    continue
                if bool(got.get("equal")) != bool(expected_row["equal"]):
                    mismatches.append(item + ":equal-mismatch")
                if not bool(expected_row["equal"]) and not str(got.get("reason") or "").strip():
                    mismatches.append(item + ":reason-empty")
            for item in receipt_map:
                if item not in by_item:
                    mismatches.append(item + ":extra-in-receipt")
            checks.append((prefix + ":recomputed-diffs", not mismatches,
                           "mismatches=" + ",".join(mismatches)))
        else:
            checks.append((prefix + ":recomputed-diffs", False, "missing baseline/after snapshot"))
    return all(passed for _, passed, _ in checks)


def verify_suite(suite_path, checks):
    suite = load_json(suite_path)
    prefix = "suite"
    missing = [name for name in REQUIRED_SUITE if name not in suite]
    checks.append((prefix + ":required-fields", not missing, "missing=" + ",".join(missing)))
    if missing:
        return False
    checks.append((prefix + ":schema", int(num(suite.get("schema"))) == SCHEMA, "schema==1"))
    checks.append((prefix + ":issue", int(num(suite.get("issue"))) == ISSUE, "issue==297"))
    checks.append((prefix + ":camera", suite.get("cameraView") == "room", "cameraView==room"))
    checks.append((prefix + ":product-acceptance", suite.get("productAcceptance") is False, "productAcceptance=false"))
    checks.append((prefix + ":input-restored", suite.get("inputRestored") == "NA", "inputRestored==NA"))
    checks.append((prefix + ":uncovered-array", isinstance(suite.get("uncovered"), list), "uncovered is array"))
    repeats = int(num(suite.get("repeatsRequested")))
    checks.append((prefix + ":repeats", repeats >= 3, "repeatsRequested>=3"))
    base_dir = os.path.dirname(os.path.abspath(suite_path))
    cases = suite.get("cases") or []
    action_counts = {}
    receipts = []
    for case_row in cases:
        case_id = str(case_row.get("caseId"))
        action = str(case_row.get("action"))
        action_counts[action] = action_counts.get(action, 0) + 1
        checks.append((prefix + ":case-status:" + case_id, case_row.get("status") == STATUS_OK,
                       "case status SNAPSHOT_OBSERVED"))
        rel = str(case_row.get("receiptPath") or "")
        receipt_path = os.path.normpath(os.path.join(base_dir, rel))
        checks.append((prefix + ":case-receipt-exists:" + case_id, os.path.isfile(receipt_path), receipt_path))
        if not os.path.isfile(receipt_path):
            continue
        checks.append((prefix + ":case-receipt-sha:" + case_id,
                       sha256_file(receipt_path) == str(case_row.get("receiptSha256", "")).upper(),
                       "receipt sha256 matches suite row"))
        verify_receipt(receipt_path, checks)
        receipts.append(load_json(receipt_path))
    for action in ACTION_COUNT_KEYS:
        if action_counts.get(action, 0) > 0:
            checks.append((prefix + ":repeats:" + action, action_counts[action] >= 3,
                           "at least 3 repeat receipts for " + action))
    expected_cases = repeats * len([action for action in ACTION_COUNT_KEYS if action_counts.get(action, 0) > 0])
    checks.append((prefix + ":case-count", len(cases) == expected_cases,
                   "cases=%d expected=%d" % (len(cases), expected_cases)))
    return all(passed for _, passed, _ in checks)


ACTION_COUNT_KEYS = ("snapshot", "rewind", "respawn")


def write_analysis(out_path, suite_path, ok, checks):
    failures = [{"check": name, "detail": detail} for name, passed, detail in checks if not passed]
    analysis = {
        "schema": 1,
        "lane": "297-a1",
        "issue": 297,
        "status": "ANALYZED_OK" if ok else "ANALYZED_FAIL",
        "suite": os.path.abspath(suite_path),
        "suiteSha256": sha256_file(suite_path),
        "checkCount": len(checks),
        "failureCount": len(failures),
        "failures": failures,
        "checks": [{"check": name, "passed": bool(passed), "detail": detail} for name, passed, detail in checks],
        "productAcceptance": False,
        "note": "independent recomputation only; never product acceptance",
    }
    with open(out_path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(analysis, handle, indent=2, sort_keys=False)
        handle.write("\n")
    return analysis


def run_suite(suite_path, out_path):
    checks = []
    try:
        ok = verify_suite(suite_path, checks)
    except Exception as error:
        checks.append(("exception", False, "%s: %s" % (type(error).__name__, error)))
        ok = False
    analysis = write_analysis(out_path, suite_path, ok, checks)
    print("ANALYSIS %s checks=%d failures=%d out=%s" % (
        analysis["status"], analysis["checkCount"], analysis["failureCount"], out_path))
    return 0 if ok else 2


# ---------------------------------------------------------------------------
# Offline self-test: synthesize receipts/snapshots in a temp directory and assert the
# verifier accepts the valid shape and rejects each negative shape. Synthetic data is
# never written outside the temp directory and is not evidence.
# ---------------------------------------------------------------------------
def write_json(path, value):
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(value, handle, indent=2)
        handle.write("\n")


def make_snapshot(case_id, kind, action, repeat_index, pos_x=10.0, health=10.0, room_name="T00ARENA33"):
    return {
        "schema": 1,
        "lane": "297-a1",
        "issue": 297,
        "runId": "synthetic-suite-" + case_id,
        "suiteRunId": "synthetic-suite",
        "caseId": case_id,
        "repeatIndex": repeat_index,
        "mode": action,
        "room": {"name": room_name, "guid": "synthetic", "category": "NORMAL",
                 "baseX": 0, "baseY": 0, "width": 20, "height": 20,
                 "procedural": False, "visibility": "CURRENT", "visibilityCurrent": True},
        "camera": {"view": "room", "zoom": 4.0},
        "entry": {"frame": 100, "seconds": 1.0, "phase": kind},
        "enemies": [{"slot": 0, "enemyGuid": "a" * 32, "name": "SyntheticEnemy",
                     "cellX": int(pos_x), "cellY": 10, "posX": pos_x, "posY": 10.0,
                     "health": health, "maxHealth": 10.0, "spawnGroup": "active-enemies",
                     "wave": 0, "phase": "combat", "spawnFrame": -1, "firstSeenFrame": 100,
                     "clip": "idle", "rendererEnabled": True, "vfx": []}],
        "decorations": [],
        "boss": {"introDoer": "none", "phases": [], "phaseFrames": [], "clips": [],
                 "musicEvents": [], "bossCardSeen": False, "skipPath": "off"},
    }


def make_receipt(root, case_id, action, repeat_index, diffs, negative_passed=True):
    case_dir = os.path.join(root, "snapshots", case_id)
    os.makedirs(case_dir, exist_ok=True)
    baseline = make_snapshot(case_id, "baseline", action, repeat_index)
    after = make_snapshot(case_id, "after-" + action, action, repeat_index)
    refs = []
    for kind, snapshot in (("baseline", baseline), ("after-" + action, after)):
        rel = "snapshots/%s/%s-1.json" % (case_id, kind)
        path = os.path.join(root, rel)
        write_json(path, snapshot)
        refs.append({"path": rel, "sha256": sha256_file(path), "kind": kind})
    controls = [{"name": "schema-missing-candidate-sha", "passed": True, "detail": "failed-as-expected"},
                {"name": "schema-missing-run-id", "passed": True, "detail": "failed-as-expected"},
                {"name": "schema-missing-argv", "passed": True, "detail": "failed-as-expected"},
                {"name": "schema-native-camera-view-rejected", "passed": True, "detail": "failed-as-expected"},
                {"name": "schema-product-acceptance-true-rejected", "passed": True, "detail": "failed-as-expected"}]
    if not negative_passed:
        controls[0] = {"name": "schema-missing-candidate-sha", "passed": False, "detail": "accepted invalid"}
    receipt = {
        "schema": 1, "issue": 297, "runId": "synthetic-" + case_id,
        "suiteRunId": "synthetic-suite", "caseId": case_id, "action": action,
        "repeatIndex": repeat_index, "repeatsRequested": 3, "observeFrames": 30,
        "status": STATUS_OK, "error": None, "argv": ["-etgm-snapshot-root", "x"],
        "candidateSha256": "b" * 64, "fixtureSha256": "c" * 64, "deployedSha256": "d" * 64,
        "cameraView": "room", "cameraZoom": 4.0, "roleMode": "actor",
        "roleA": "A", "roleB": None, "launchStartUtc": "2026-10-24T00:00:00Z",
        "launchEndUtc": "2026-10-24T00:01:00Z", "launchSeconds": 60.0,
        "windowStartFrame": 100, "windowEndFrame": 200, "windowFrames": 100,
        "observationDrops": 0, "inputRestored": "NA",
        "inputRestoredNote": "fixture-injects-no-input", "nativeUnityExecution": True,
        "productAcceptance": False, "snapshots": refs,
        "diffs": diffs if diffs is not None else diff_rows(baseline, after),
        "negativeControls": controls, "uncovered": [],
        "externalMonitoring": {"tool": "none", "attached": False, "startedBeforeTargetFrame": False,
                               "durationSeconds": 0, "samples": 0, "coverageFrames": 0,
                               "covered": False, "note": "offline"},
    }
    path = os.path.join(root, "result-%s.json" % case_id)
    write_json(path, receipt)
    return path, receipt


def make_suite(root, action="rewind", repeat=3, mutate=None):
    cases = []
    for index in range(repeat):
        case_id = "%s-r%d" % (action, index)
        path, receipt = make_receipt(root, case_id, action, index, None)
        if mutate is not None:
            mutate(path, receipt, root, case_id)
            write_json(path, receipt)
        cases.append({"caseId": case_id, "action": action, "repeatIndex": index,
                      "status": STATUS_OK, "receiptPath": os.path.basename(path),
                      "receiptSha256": sha256_file(path), "snapshotCount": 2,
                      "diffCount": len(receipt.get("diffs") or []), "unequalDiffs": 0,
                      "uncoveredCount": 0})
    suite = {"schema": 1, "lane": "297-a1", "issue": 297, "suiteRunId": "synthetic-suite",
             "status": STATUS_OK, "error": None, "argv": ["-etgm-snapshot-root", "x"],
             "mode": "room", "roleMode": "actor", "roleA": "A", "roleB": None,
             "cameraView": "room", "candidateSha256": "b" * 64, "fixtureSha256": "c" * 64,
             "deployedSha256": "d" * 64, "launchStartUtc": "2026-10-24T00:00:00Z",
             "launchEndUtc": "2026-10-24T00:01:00Z", "launchSeconds": 60.0,
             "wallClockSeconds": 60.0, "windowStartFrame": 100, "windowEndFrame": 200,
             "windowFrames": 100, "repeatsRequested": repeat, "observeFrames": 30,
             "inputRestored": "NA", "inputRestoredNote": "fixture-injects-no-input",
             "nativeUnityExecution": True, "productAcceptance": False,
             "externalMonitoring": {"tool": "none", "attached": False,
                                    "startedBeforeTargetFrame": False, "durationSeconds": 0,
                                    "samples": 0, "coverageFrames": 0, "covered": False,
                                    "note": "offline"},
             "cases": cases, "uncovered": []}
    suite_path = os.path.join(root, "suite-result.json")
    write_json(suite_path, suite)
    return suite_path


def run_selftest():
    temp_root = tempfile.mkdtemp(prefix="room-snapshot-selftest-")
    results = []

    def check(name, expected_ok, suite_path):
        checks = []
        try:
            ok = verify_suite(suite_path, checks)
        except Exception:
            ok = False
        results.append((name, ok == expected_ok, ok, expected_ok))

    try:
        valid_dir = os.path.join(temp_root, "valid")
        os.makedirs(valid_dir)
        check("valid-suite", True, make_suite(valid_dir))

        short_dir = os.path.join(temp_root, "short")
        os.makedirs(short_dir)
        check("n-lt-3-rejected", False, make_suite(short_dir, repeat=2))

        sha_dir = os.path.join(temp_root, "sha")
        os.makedirs(sha_dir)

        def mutate_sha(path, receipt, root, case_id):
            snapshot_path = os.path.join(root, receipt["snapshots"][0]["path"])
            with open(snapshot_path, "a", encoding="utf-8") as handle:
                handle.write(" ")
        check("snapshot-sha-drift-rejected", False, make_suite(sha_dir, mutate=mutate_sha))

        native_dir = os.path.join(temp_root, "native")
        os.makedirs(native_dir)

        def mutate_native(path, receipt, root, case_id):
            receipt["cameraView"] = "native"
        check("camera-native-rejected", False, make_suite(native_dir, mutate=mutate_native))

        acceptance_dir = os.path.join(temp_root, "acceptance")
        os.makedirs(acceptance_dir)

        def mutate_acceptance(path, receipt, root, case_id):
            receipt["productAcceptance"] = True
        check("product-acceptance-rejected", False, make_suite(acceptance_dir, mutate=mutate_acceptance))

        control_dir = os.path.join(temp_root, "controls")
        os.makedirs(control_dir)

        def mutate_control(path, receipt, root, case_id):
            receipt["negativeControls"][0]["passed"] = False
        check("negative-control-failure-rejected", False, make_suite(control_dir, mutate=mutate_control))

        diff_dir = os.path.join(temp_root, "diff")
        os.makedirs(diff_dir)

        def mutate_diff(path, receipt, root, case_id):
            # Keep the receipt's "equal" diff rows but move the after-snapshot: recomputation must fail.
            after_path = os.path.join(root, receipt["snapshots"][1]["path"])
            snapshot = load_json(after_path)
            snapshot["enemies"][0]["posX"] = snapshot["enemies"][0]["posX"] + 5.0
            write_json(after_path, snapshot)
            receipt["snapshots"][1]["sha256"] = sha256_file(after_path)
        check("perturbed-snapshot-diff-mismatch-rejected", False, make_suite(diff_dir, mutate=mutate_diff))

        missing_dir = os.path.join(temp_root, "missing")
        os.makedirs(missing_dir)
        suite_path = make_suite(missing_dir)
        suite = load_json(suite_path)
        del suite["uncovered"]
        write_json(suite_path, suite)
        check("missing-suite-field-rejected", False, suite_path)

        failed = [row for row in results if not row[1]]
        for name, passed, actual, expected in results:
            print("SELFTEST %s %s (actual_ok=%s expected_ok=%s)" % (
                "PASS" if passed else "FAIL", name, actual, expected))
        if failed:
            print("SELFTEST_FAIL %d/%d" % (len(failed), len(results)))
            return 1
        print("SELFTEST_PASS %d/%d" % (len(results), len(results)))
        return 0
    finally:
        shutil.rmtree(temp_root, ignore_errors=True)


def main(argv=None):
    parser = argparse.ArgumentParser(description="lane 297-a1 room snapshot receipt analyzer")
    parser.add_argument("--suite", help="suite-result.json produced by the fixture")
    parser.add_argument("--out", help="analysis.json output path (default: next to the suite)")
    parser.add_argument("--selftest", action="store_true", help="run the offline negative-control selftest")
    args = parser.parse_args(argv)
    if args.selftest:
        return run_selftest()
    if not args.suite:
        parser.print_help()
        return 1
    suite_path = os.path.abspath(args.suite)
    if not os.path.isfile(suite_path):
        print("suite not found: " + suite_path)
        return 1
    out_path = os.path.abspath(args.out) if args.out else os.path.join(
        os.path.dirname(suite_path), "analysis.json")
    return run_suite(suite_path, out_path)


if __name__ == "__main__":
    sys.exit(main())
