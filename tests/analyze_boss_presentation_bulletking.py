#!/usr/bin/env python3
"""#77 Bullet King presentation: offline matrix gate and native receipt recomputation.

Two modes, both machine-checkable and side-effect free:
  --offline <project>   : record/case-matrix/driver/shared-registration contract, no game, no native.
  --receipts <run-dir>  : re-computes every expected/observed/equal/reason item of the A/B
                          projectile-instance.json receipts and writes case-receipts-analysis.json.

Exit code 0 = every checked item holds; 1 = at least one failed; 2 = input/format error.
"""
import argparse
import hashlib
import json
import pathlib
import sys

CASES = ("intro", "toadie", "death")
GROUPS = ("objectExists", "screenVisible", "peersSync", "performance")
INSTANCE = "boss-presentation-bulletking"


class Failure(Exception):
    pass


def load_json(path):
    try:
        with open(path, "r", encoding="utf-8-sig") as handle:
            return json.load(handle)
    except (OSError, ValueError) as error:
        raise Failure("cannot read JSON %s: %s" % (path, error))


def digest(path):
    hasher = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(65536), b""):
            hasher.update(chunk)
    return hasher.hexdigest()


def equal(expected, observed):
    if isinstance(expected, bool) or isinstance(observed, bool):
        return isinstance(expected, bool) and isinstance(observed, bool) and expected == observed
    if isinstance(expected, (int, float)) and isinstance(observed, (int, float)):
        return abs(float(expected) - float(observed)) <= max(1e-4, abs(float(expected)) * 1e-4)
    return expected == observed


def offline(project):
    result = {"status": "PASS", "mode": "offline", "checks": [], "instance": INSTANCE}
    record_path = project / "tests" / "projectile-instances" / (INSTANCE + ".json")
    cases_path = project / "tests" / "fixtures" / "boss-presentation" / "bullet-king" / "cases.json"
    driver_path = project / "tests" / "RealPlayBossPresentationBulletKing.cs"
    probe_path = project / "tests" / "RealPlayProbe.cs"
    runner_path = project / "tests" / "run_real_play_probe.ps1"
    arena_path = project / "tests" / "RealPlayProjectileInstanceArena.cs"
    record = load_json(record_path)
    cases = load_json(cases_path)
    driver = driver_path.read_text(encoding="utf-8-sig")
    probe = probe_path.read_text(encoding="utf-8-sig")
    runner = runner_path.read_text(encoding="utf-8-sig")
    arena = arena_path.read_text(encoding="utf-8-sig")

    def check(name, condition, note=""):
        result["checks"].append({"id": name, "equal": bool(condition), "reason": note})
        if not condition:
            result["status"] = "FAIL"

    check("record.schema", record.get("schema") == 1, "schema 1")
    check("record.issue", record.get("issue_id") == 77, "#77")
    check("record.instance", record.get("instance") == INSTANCE, INSTANCE)
    entry = record.get("native_entry") or {}
    check("record.admitted", entry.get("admitted") is True, "native entry admitted")
    check("record.fixtureHealth", float(entry.get("fixture_health", -1)) == 100.0, "unique fixture health 100")
    check("record.cases", sorted(entry.get("cases") or []) == sorted(CASES), "intro/toadie/death")
    axes = entry.get("argv_axes") or {}
    for axis in ("Motion", "Performance"):
        check("record.axis." + axis, bool(axes.get(axis)), "argv axis published")
        check("record.axis." + axis + ".seconds",
              str(entry.get("motion_seconds" if axis == "Motion" else "performance_seconds")) in str(axes.get(axis, "")),
              "seconds frozen in argv")
    check("record.closure", sorted(entry.get("closure_requires") or []) == ["native", "performance"],
          "both native axes required")
    check("matrix.cases", sorted(cases.get("cases") or {}) == sorted(CASES), "three case rows")
    for case in CASES:
        row = cases["cases"][case]
        for kind in ("host_items", "client_items"):
            for item in row.get(kind) or []:
                check("matrix.item.%s.%s.%s" % (case, kind[:4], item["id"]),
                      ('"' + item["id"] + '"') in driver,
                      "driver publishes " + item["id"])
    for needle, tag in (
        ("InstallBossPresentationBulletKingDiagnostics(observation);", "probe.install"),
        ("if (BossPresentationBulletKingMode) ObserveBossPresentationBulletKingFrame();", "probe.frame"),
        ("else if (BossPresentationBulletKingMode) yield return BossPresentationBulletKingChecks();", "probe.checks"),
    ):
        check(tag, needle in probe, "append-only shared registration")
    check("runner.source", "'RealPlayBossPresentationBulletKing.cs'" in runner, "source list")
    check("runner.csc", "(Join-Path $inputs 'RealPlayBossPresentationBulletKing.cs')" in runner, "csc list")
    check("runner.admission", runner.count("'boss-presentation-bulletking'") >= 3, "three instance whitelists")
    check("arena.const", "BossPresentationBulletKingInstanceId" in arena, "instance id const")
    check("arena.admission", "new Admission(BossPresentationBulletKingInstanceId, Default)" in arena, "admission row")
    result["instanceCaseSha256"] = digest(record_path)
    result["casesSha256"] = digest(cases_path)
    result["driverSha256"] = digest(driver_path)
    return result


def receipts(run_dir):
    result = {"status": "PASS", "mode": "receipts", "peers": {}, "items": 0, "falseItems": []}
    record_path = run_dir / "inputs" / (INSTANCE + ".json")
    if not record_path.exists():
        # The runner freezes the record as inputs/projectile-instance.json
        # (tests/run_real_play_probe.ps1: $instanceFrozenPath = Join-Path $inputs 'projectile-instance.json'),
        # not under the instance's original name. The earlier fallback repeated the same test, so it
        # could never match and every receipts run aborted as "no frozen instance record".
        frozen = run_dir / "inputs" / "projectile-instance.json"
        record_path = frozen if frozen.exists() else None
    if record_path is None or not pathlib.Path(record_path).exists():
        raise Failure("run directory has no frozen instance record")
    record = load_json(record_path)
    allowed = {item.get("slug") for item in record.get("uncovered") or []}
    for peer in ("A", "B"):
        evidence_path = run_dir / peer / "projectile-instance.json"
        if not evidence_path.exists():
            raise Failure("peer %s published no projectile-instance.json" % peer)
        evidence = load_json(evidence_path)
        peer_result = {"status": "PASS", "cases": 0, "items": 0, "failures": []}
        for key, expected in (("issue", 77), ("instanceId", INSTANCE)):
            if evidence.get(key) != expected:
                peer_result["failures"].append("peer %s %s=%r expected %r" % (peer, key, evidence.get(key), expected))
        if evidence.get("status") != "NATIVE_OBSERVED_REVIEW_REQUIRED":
            peer_result["failures"].append("peer %s status=%r" % (peer, evidence.get("status")))
        if float(evidence.get("fixtureHealth", -1)) != 100.0:
            peer_result["failures"].append("peer %s fixtureHealth=%r" % (peer, evidence.get("fixtureHealth")))
        for name in GROUPS:
            group = (evidence.get("conclusions") or {}).get(name)
            if not group or not group.get("passed") or not group.get("checks"):
                peer_result["failures"].append("peer %s conclusion group %s missing/empty/not-passed" % (peer, name))
        rows = evidence.get("cases") or []
        for case in CASES:
            case_rows = [row for row in rows if row.get("case") == case]
            if len(case_rows) != int(evidence.get("rounds") or 0):
                peer_result["failures"].append("peer %s case %s rows=%d rounds=%r" % (peer, case, len(case_rows), evidence.get("rounds")))
            for row in case_rows:
                peer_result["cases"] += 1
                if row.get("status") != "OBSERVED":
                    peer_result["failures"].append("peer %s %s r%s status=%r" % (peer, case, row.get("repeat"), row.get("status")))
                if int(row.get("windowFrames") or 0) <= 0:
                    peer_result["failures"].append("peer %s %s r%s windowFrames=0" % (peer, case, row.get("repeat")))
                items = row.get("items") or []
                if not items:
                    peer_result["failures"].append("peer %s %s r%s has no items" % (peer, case, row.get("repeat")))
                for item in items:
                    peer_result["items"] += 1
                    recomputed = equal(item.get("expected"), item.get("observed"))
                    if recomputed != bool(item.get("equal")):
                        peer_result["failures"].append("peer %s %s r%s item %s equal mismatch (expected=%r observed=%r equal=%r)"
                                                       % (peer, case, row.get("repeat"), item.get("id"), item.get("expected"),
                                                          item.get("observed"), item.get("equal")))
                    if item.get("equal") is not True:
                        result["falseItems"].append({"peer": peer, "case": case, "repeat": row.get("repeat"),
                                                     "item": item.get("id"), "expected": item.get("expected"),
                                                     "observed": item.get("observed"), "reason": item.get("reason")})
                for slug in row.get("uncovered") or []:
                    if slug not in allowed:
                        peer_result["failures"].append("peer %s %s r%s unregistered uncovered %r" % (peer, case, row.get("repeat"), slug))
                if row.get("drops"):
                    peer_result["failures"].append("peer %s %s r%s drops=%r" % (peer, case, row.get("repeat"), row.get("drops")))
        if peer_result["failures"]:
            peer_result["status"] = "FAIL"
            result["status"] = "FAIL"
        result["peers"][peer] = peer_result
    result["items"] = sum(peer.get("items", 0) for peer in result["peers"].values())
    if result["falseItems"]:
        result["status"] = "FAIL"
    out_path = run_dir / "case-receipts-analysis.json"
    with open(out_path, "w", encoding="utf-8") as handle:
        json.dump(result, handle, ensure_ascii=False, indent=2, sort_keys=True)
    result["analysisPath"] = str(out_path)
    return result


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--offline", metavar="PROJECT")
    mode.add_argument("--receipts", metavar="RUN_DIR")
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)
    try:
        if args.offline:
            project = pathlib.Path(args.offline).resolve()
            result = offline(project)
        else:
            result = receipts(pathlib.Path(args.receipts).resolve())
    except Failure as error:
        print("ANALYZER-ERROR " + str(error), file=sys.stderr)
        return 2
    text = json.dumps(result, ensure_ascii=False, indent=2, sort_keys=True)
    print(text)
    return 0 if result.get("status") == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
