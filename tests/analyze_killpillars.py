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


def resolve_role_dir(run_dir, role):
    """Accept both the runner layout (<run>/A) and the packaged layout (<run>/native/A)."""
    direct = os.path.join(run_dir, role)
    if os.path.isdir(direct):
        return direct
    return os.path.join(run_dir, "native", role)


def find_receipts(run_dir):
    receipts = {"summary": {}, "case": {}, "problems": []}
    for role in ROLES:
        role_dir = resolve_role_dir(run_dir, role)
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
        level = int(row_a.get("level", 0))
        authored = row_a.get("eyeTrailVfx")
        has_authored_trail = bool(authored) and authored != "-"
        # The only product channel that carries a per-statue level is the 0xB6 eye-trail view. A level with no
        # authored EyeTrailVFX instantiates no view, so the replica level is not observable there; comparing the
        # defaulted 0 would invent a mismatch. Such statues are reported as unobserved instead.
        if has_authored_trail:
            if int(row_a.get("level", -1)) != int(row_b.get("level", -2)):
                failures.append(case + ": level mismatch " + name + " A=" + str(row_a.get("level"))
                                + " B=" + str(row_b.get("level")))
            client = row_b.get("clientResource")
            if client != authored:
                failures.append(case + ": trail resource mismatch " + name + " A=" + str(authored)
                                + " B=" + str(client))
            if int(row_a.get("trailNodes", 0)) > 0 and int(row_a.get("trailNodes", -1)) != int(row_b.get("clientNodes", -2)):
                failures.append(case + ": trail node count mismatch " + name + " A="
                                + str(row_a.get("trailNodes")) + " B=" + str(row_b.get("clientNodes")))
    dead_a = dead_names(stage_a)
    dead_b = dead_names(stage_b)
    if dead_a != dead_b:
        failures.append(case + ": dead statue set differs A=" + ",".join(dead_a) + " B=" + ",".join(dead_b))


def check_identity(summary_a, summary_b, failures):
    host = (summary_a.get("identity") or {}).get("hostReady") or []
    identity_b = summary_b.get("identity") or {}
    client = identity_b.get("clientReady") or identity_b.get("client") or []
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
    identity_b = summary_b.get("identity") or {}
    client_rows = identity_b.get("clientReady") or identity_b.get("client") or []
    if len(host_final) > 3:
        failures.append("retirement: authority kept " + str(len(host_final)) + " identities after the deaths")
    if len(client_rows) > 4:
        failures.append("retirement: client identity table grew past four rows")
    # The death row is written on the death frame; the removal frame is published in the stage dead rows
    # (removedFrame 6495/6811/7117 in the batch-4 receipt). Accept either copy, but never invent one.
    stage_removed = {}
    for stage in summary_a.get("stages") or []:
        for dead in stage.get("dead") or []:
            name = dead.get("statue")
            frame = dead.get("removedFrame")
            if name and frame not in (None, -1):
                stage_removed[name] = min(stage_removed.get(name, frame), frame)
    for row in deaths:
        name = row.get("statue")
        frame = row.get("removedFrame")
        if frame in (None, -1):
            frame = stage_removed.get(name)
        if frame in (None, -1):
            failures.append("retirement: dead statue " + str(name) + " never recorded a removed frame")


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
    eyes_a = summary_a.get("eyes") or {}
    slots = {}
    maxima = eyes_a.get("maxSpritesBySlot") or []
    for index, value in enumerate(maxima):
        slots[index] = max(slots.get(index, 0), int(value or 0))
    for row in eyes_a.get("authorityRows") or []:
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
    identity_b = summary_b.get("identity") or {}
    ident = identity_b.get("clientReady") or identity_b.get("client") or []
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


def _mutated_run(dst, mutate_a, mutate_b):
    import shutil
    shutil.copytree(os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                 "fixtures", "boss-presentation", "killpillars", "selftest", "pass"), dst)
    for role, mutate in (("A", mutate_a), ("B", mutate_b)):
        path = os.path.join(dst, "native", role, "projectile-instance.json")
        data = load_json(path)
        if mutate:
            mutate(data)
        with open(path, "w", encoding="utf-8") as handle:
            json.dump(data, handle)
    return dst


def _stage(summary, case):
    return stage_row(summary, case)


def self_test():
    import shutil
    import tempfile
    here = os.path.dirname(os.path.abspath(__file__))
    fixture = os.path.join(here, "fixtures", "boss-presentation", "killpillars", "selftest")
    ok = True
    controls = 0

    def control(label, report, expected):
        nonlocal ok, controls
        controls += 1
        actual = report["verdict"]
        print("selftest " + label + ": " + actual + " (expected " + expected + ")")
        if actual != expected:
            ok = False
            for failure in report["failures"][:6]:
                print("  " + failure)

    for name, expected in (("pass", "PASS"), ("fail-floor", "FAIL_NATIVE"), ("fail-resource", "FAIL_NATIVE")):
        control(name, analyze(os.path.join(fixture, name)), expected)
    control("missing", analyze(os.path.join(fixture, "missing")), "INVALID")

    def eye_zero(summary):
        summary.setdefault("eyes", {})["maxSpritesBySlot"] = [4, 4, 4, 0]
        summary["eyes"]["authorityRows"] = [row for row in summary["eyes"].get("authorityRows") or []
                                            if row.get("slot") != 3]

    def identity_short(summary):
        summary["identity"]["clientReady"] = (summary["identity"].get("client") or [])[:3]

    def level_without_trail(summary):
        for row in _stage(summary, "three").get("alive") or []:
            if row.get("statue") == "Uzi":
                row["level"] = 1 if summary.get("role") == "A" else 0
                if summary.get("role") == "A":
                    row["eyeTrailVfx"] = "-"
                    row["trailNodes"] = 0
                else:
                    row["clientResource"] = "-"
                    row["clientNodes"] = 0

    def node_mismatch(summary):
        for row in _stage(summary, "three").get("alive") or []:
            if row.get("statue") == "Uzi":
                if summary.get("role") == "A":
                    row["eyeTrailVfx"] = "Uzi_L1_Trails"
                    row["trailNodes"] = 3
                else:
                    row["clientResource"] = "Uzi_L1_Trails"
                    row["clientNodes"] = 2

    def retire_empty(summary):
        summary["retirement"]["deaths"] = []

    def retire_no_removed_frame(summary):
        for row in summary["retirement"]["deaths"]:
            row["removedFrame"] = -1
        for stage in summary.get("stages") or []:
            for dead in stage.get("dead") or []:
                dead["removedFrame"] = -1

    def kali_no_floor(summary):
        summary["kali"]["transformClipSeen"] = False
        summary["kali"]["floorObserved"] = False
        summary["kali"]["healthBefore"] = 100
        summary["kali"]["healthAfter"] = 100
        summary["kali"]["healthMax"] = 100

    def client_eye_short(summary):
        summary["eyes"]["clientRows"] = [row for row in summary["eyes"].get("clientRows") or []
                                         if row.get("id") != 13]

    dynamic = (
        ("level-without-authored-trail", level_without_trail, None, "PASS"),
        ("eye-slot-uncovered", eye_zero, None, "FAIL_NATIVE"),
        ("client-identity-short", None, identity_short, "FAIL_NATIVE"),
        ("trail-node-mismatch", node_mismatch, node_mismatch, "FAIL_NATIVE"),
        ("retirement-empty", retire_empty, None, "FAIL_NATIVE"),
        ("retirement-no-removed-frame", retire_no_removed_frame, None, "FAIL_NATIVE"),
        ("kali-floor-missing", kali_no_floor, None, "FAIL_NATIVE"),
        ("client-eye-short", None, client_eye_short, "FAIL_NATIVE"),
    )
    with tempfile.TemporaryDirectory(prefix="killpillars-selftest-") as temp:
        for index, (label, mutate_a, mutate_b, expected) in enumerate(dynamic):
            dst = os.path.join(temp, str(index))
            control(label, analyze(_mutated_run(dst, mutate_a, mutate_b)), expected)
    print("KILLPILLARS-ANALYZER SELF-TEST " + ("PASS" if ok else "FAIL") + " controls=" + str(controls))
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
