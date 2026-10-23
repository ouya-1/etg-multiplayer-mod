#!/usr/bin/env python3
"""#90 Kill Pillars presentation analyzer (offline recompute).

Reads the two role receipts produced by tests/RealPlayBossPresentationKillpillars.cs inside one
native window and recomputes, without trusting the driver verdict:
  * every selected stage case must carry one receipt per role with status
    NATIVE_OBSERVED_REVIEW_REQUIRED and every recorded check passed;
  * the cross-end invariants of tests/fixtures/boss-presentation/killpillars/killpillars.case.json:
    same statue/level on both peers, same per-level eye-trail resource, same node count,
    same etgm-statue guid set, dead ids retired while survivors keep their ids, and the
    last-kali survivor at level 3 with the authored 75% floor observed.
Declared UNCOVERED entries never flip the verdict; they are printed as-is.

Usage:
  python tests/analyze_killpillars.py --run <run-dir> [--json <out.json>]
  python tests/analyze_killpillars.py --self-test
Exit codes: 0 PASS, 1 FAIL_NATIVE, 2 INVALID (missing/malformed receipts).
"""
import argparse
import json
import os
import sys

CASES = ["four", "three", "two", "last-kali"]
ROLES = ["A", "B"]
PASS_STATUS = "NATIVE_OBSERVED_REVIEW_REQUIRED"


def load_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def find_receipts(run_dir):
    receipts = {"summary": {}, "case": {}, "problems": []}
    for role in ROLES:
        role_dir = os.path.join(run_dir, "native", role)
        summary = os.path.join(role_dir, "projectile-instance.json")
        if not os.path.isfile(summary):
            receipts["problems"].append("missing summary receipt: " + summary)
        else:
            try:
                receipts["summary"][role] = load_json(summary)
            except Exception as error:  # noqa: BLE001 - report, never guess
                receipts["problems"].append("bad summary " + summary + ": " + str(error))
        for case in CASES:
            path = os.path.join(role_dir, "receipts", "cycle-1", case + ".json")
            if not os.path.isfile(path):
                receipts["problems"].append("missing case receipt: " + path)
                continue
            try:
                receipts["case"][(role, case)] = load_json(path)
            except Exception as error:  # noqa: BLE001
                receipts["problems"].append("bad case " + path + ": " + str(error))
    return receipts


def stage_row(receipt, case):
    for row in receipt.get("stages") or []:
        if row.get("case") == case:
            return row
    return None


def alive_by_name(stage):
    result = {}
    for row in (stage or {}).get("alive") or []:
        result[row.get("statue")] = row
    return result


def dead_names(stage):
    return sorted(row.get("statue") for row in (stage or {}).get("dead") or [] if row.get("statue"))


def declared_cases(summary):
    text = str(summary.get("casesRequested") or "all")
    if text in ("", "all", "-"):
        return list(CASES)
    return [part for part in text.split(",") if part]


def check_case(case, summary_a, summary_b, receipt_a, receipt_b, failures):
    if receipt_a.get("status") != PASS_STATUS:
        failures.append(case + ": A case status=" + str(receipt_a.get("status")))
    if receipt_b.get("status") != PASS_STATUS:
        failures.append(case + ": B case status=" + str(receipt_b.get("status")))
    for role, receipt in (("A", receipt_a), ("B", receipt_b)):
        for row in receipt.get("checks") or []:
            if not row.get("passed"):
                failures.append(case + ": " + role + " check failed: " + str(row.get("name")))
    stage_a = stage_row(summary_a, case)
    stage_b = stage_row(summary_b, case)
    if stage_a is None:
        failures.append(case + ": A summary has no stage row")
        return
    if stage_b is None:
        failures.append(case + ": B summary has no stage row")
        return
    alive_a = alive_by_name(stage_a)
    alive_b = alive_by_name(stage_b)
    for name, row_a in alive_a.items():
        row_b = alive_b.get(name)
        if row_b is None:
            failures.append(case + ": B has no live row for survivor " + name)
            continue
        if int(row_a.get("level", -1)) != int(row_b.get("level", -2)):
            failures.append(case + ": level mismatch " + name + " A=" + str(row_a.get("level"))
                            + " B=" + str(row_b.get("level")))
        level = int(row_a.get("level", 0))
        if level >= 1:
            authored = row_a.get("eyeTrailVfx")
            client = row_b.get("clientResource")
            if not authored or authored == "-":
                failures.append(case + ": A level " + str(level) + " has no authored EyeTrailVFX for " + name)
            elif client != authored:
                failures.append(case + ": trail resource mismatch " + name + " A=" + str(authored)
                                + " B=" + str(client))
            if int(row_a.get("trailNodes", -1)) != int(row_b.get("clientNodes", -2)):
                failures.append(case + ": trail node count mismatch " + name + " A="
                                + str(row_a.get("trailNodes")) + " B=" + str(row_b.get("clientNodes")))
    dead_a = dead_names(stage_a)
    dead_b = dead_names(stage_b)
    if dead_a != dead_b:
        failures.append(case + ": dead statue set differs A=" + ",".join(dead_a) + " B=" + ",".join(dead_b))


def check_identity(summary_a, summary_b, failures):
    host = (summary_a.get("identity") or {}).get("hostReady") or []
    client = (summary_b.get("identity") or {}).get("client") or []
    prefix = "etgm-statue:"
    host_guids = sorted(row.get("guid") for row in host if str(row.get("guid", "")).startswith(prefix))
    client_guids = sorted(row.get("guid") for row in client if str(row.get("guid", "")).startswith(prefix))
    if len(host_guids) != 4:
        failures.append("identity: authority published " + str(len(host_guids)) + " etgm-statue ids, expected 4")
    if host_guids != client_guids:
        failures.append("identity: host/client guid sets differ host=" + ",".join(host_guids)
                        + " client=" + ",".join(client_guids))
    if not (summary_a.get("identity") or {}).get("recomputable"):
        failures.append("identity: etgm-statue identity is not recomputable from the dummy prefab")
    for row in client:
        if row.get("levelDataMatchesDummy") is False:
            failures.append("identity: replica " + str(row.get("statue")) + " level data differs from the dummy prefab")


def check_retirement(summary_a, summary_b, failures):
    deaths = (summary_a.get("retirement") or {}).get("deaths") or []
    dead_names_a = sorted(row.get("statue") for row in deaths if row.get("statue"))
    if len(dead_names_a) != 3:
        failures.append("retirement: expected three dead statues on the authority, got " + str(len(dead_names_a)))
    host_final = (summary_a.get("identity") or {}).get("host") or []
    client_rows = (summary_b.get("identity") or {}).get("client") or []
    if len(host_final) > 3:
        failures.append("retirement: authority kept " + str(len(host_final)) + " identities after the deaths")
    if len(client_rows) > 4:
        failures.append("retirement: client identity table grew past four rows")
    for row in deaths:
        if row.get("removedFrame") in (None, -1):
            failures.append("retirement: dead statue " + str(row.get("statue")) + " never recorded a removed frame")


def check_kali(summary_a, summary_b, failures):
    kali = summary_a.get("kali") or {}
    if kali.get("survivorLevel") != 3:
        failures.append("kali: last survivor level=" + str(kali.get("survivorLevel")) + ", expected 3")
    if not kali.get("isKali"):
        failures.append("kali: last survivor never reported IsKali")
    if not (kali.get("transformClipSeen") or kali.get("floorObserved")):
        failures.append("kali: neither kaliTransformAnim nor the 75% floor was observed")
    maximum = float(kali.get("healthMax") or -1)
    before = float(kali.get("healthBefore") or -1)
    after = float(kali.get("healthAfter") or -1)
    if maximum > 0 and before > 0:
        if not (before < 0.74 * maximum and after >= 0.74 * maximum):
            failures.append("kali: health floor not exercised before=" + str(before) + " after=" + str(after)
                            + " max=" + str(maximum))
    stage_b = stage_row(summary_b, "last-kali")
    if stage_b is not None:
        levels = [int(row.get("level", -1)) for row in alive_by_name(stage_b).values()]
        if levels != [3]:
            failures.append("kali: client survivor level rows=" + repr(levels) + ", expected [3]")


def check_eyes(summary_a, summary_b, failures):
    rows = (summary_a.get("eyes") or {}).get("authorityRows") or []
    slots = {}
    for row in rows:
        slot = row.get("slot")
        slots[slot] = max(slots.get(slot, 0), int(row.get("sprites") or 0))
    if sum(1 for value in slots.values() if value > 0) != 4:
        failures.append("eyes: authority eye sprites covered " + str(sum(1 for v in slots.values() if v > 0))
                        + " of four statues")
    client_rows = (summary_b.get("eyes") or {}).get("clientRows") or []
    per_id = {}
    for row in client_rows:
        key = row.get("id")
        per_id[key] = max(per_id.get(key, 0), int(row.get("sprites") or 0))
    ident = (summary_b.get("identity") or {}).get("client") or []
    covered = 0
    for row in ident:
        if per_id.get(row.get("id"), 0) > 0:
            covered += 1
    if covered != 4:
        failures.append("eyes: client received eye frames for " + str(covered) + " of four replicas")


def check_performance(summary_a, summary_b, failures):
    for role, summary in (("A", summary_a), ("B", summary_b)):
        perf = summary.get("performance") or {}
        if int(perf.get("frames") or 0) < 100:
            failures.append("performance: " + role + " frames=" + str(perf.get("frames")))
        for key in ("p50", "p95", "p99", "max"):
            value = perf.get(key)
            if value is None or not isinstance(value, (int, float)):
                failures.append("performance: " + role + " missing " + key)


def analyze(run_dir):
    receipts = find_receipts(run_dir)
    report = {"runDir": run_dir, "verdict": "INVALID", "failures": [], "cases": {},
              "uncovered": [], "problems": receipts["problems"]}
    if receipts["problems"]:
        return report
    summary_a = receipts["summary"]["A"]
    summary_b = receipts["summary"]["B"]
    failures = report["failures"]
    if summary_a.get("status") != PASS_STATUS:
        failures.append("A summary status=" + str(summary_a.get("status")))
    if summary_b.get("status") != PASS_STATUS:
        failures.append("B summary status=" + str(summary_b.get("status")))
    if summary_a.get("harnessFailed") or summary_b.get("harnessFailed"):
        failures.append("a role reported a harness failure")
    selected = declared_cases(summary_a)
    for case in CASES:
        receipt_a = receipts["case"].get(("A", case))
        receipt_b = receipts["case"].get(("B", case))
        if case not in selected:
            report["cases"][case] = "SKIPPED"
            continue
        if not receipt_a or not receipt_b:
            failures.append(case + ": missing per-case receipt")
            report["cases"][case] = "MISSING"
            continue
        check_case(case, summary_a, summary_b, receipt_a, receipt_b, failures)
        report["cases"][case] = "PASS" if not failures else "CHECKED"
    check_identity(summary_a, summary_b, failures)
    check_retirement(summary_a, summary_b, failures)
    check_kali(summary_a, summary_b, failures)
    check_eyes(summary_a, summary_b, failures)
    check_performance(summary_a, summary_b, failures)
    report["uncovered"] = sorted(set((summary_a.get("uncovered") or []) + (summary_b.get("uncovered") or [])))
    report["verdict"] = "PASS" if not failures else "FAIL_NATIVE"
    return report


def self_test():
    here = os.path.dirname(os.path.abspath(__file__))
    fixture = os.path.join(here, "fixtures", "boss-presentation", "killpillars", "selftest")
    ok = True
    for name, expected in (("pass", "PASS"), ("fail-floor", "FAIL_NATIVE"), ("fail-resource", "FAIL_NATIVE")):
        run_dir = os.path.join(fixture, name)
        report = analyze(run_dir)
        actual = report["verdict"]
        print("selftest " + name + ": " + actual + " (expected " + expected + ")")
        if actual != expected:
            ok = False
            for failure in report["failures"][:8]:
                print("  " + failure)
    missing = analyze(os.path.join(fixture, "missing"))
    print("selftest missing: " + missing["verdict"] + " (expected INVALID)")
    if missing["verdict"] != "INVALID":
        ok = False
    print("KILLPILLARS-ANALYZER SELF-TEST " + ("PASS" if ok else "FAIL"))
    return 0 if ok else 1


def main(argv):
    parser = argparse.ArgumentParser(description="Kill Pillars presentation analyzer (issue 90)")
    parser.add_argument("--run", help="native window run directory")
    parser.add_argument("--json", help="write the report to this path")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.run:
        parser.error("--run is required unless --self-test is given")
    report = analyze(os.path.abspath(args.run))
    text = json.dumps(report, indent=2, ensure_ascii=False)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text + "\n")
    print(text)
    print("KILLPILLARS-ANALYSIS verdict=" + report["verdict"] + " failures=" + str(len(report["failures"])))
    if report["verdict"] == "PASS":
        return 0
    if report["verdict"] == "FAIL_NATIVE":
        return 1
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
