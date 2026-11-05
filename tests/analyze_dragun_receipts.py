#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#92 枪龙 High Dragun 表现收据的离线复算器（不启动游戏、不联网）。

输入：一个 launch 输出目录，例如 build/lane-92-a1/native-92-<ts>/native-r1/，其中
    native/A/dragun-evidence.json + native/A/receipts/receipt-<case>.json
    native/B/dragun-evidence.json + native/B/receipts/receipt-<case>.json
做四件事：
  1) 校验公共头字段（schema/issue/testId/instance/role/arena/fixture health/measurement）；
  2) 按 RULES 从 cells 独立复算 4 个阶段 case（intro/combat/near-death/death），不照抄驱动结论；
  3) 声明边界（product-gap 与 fixture-no-dragun-room-placeable）必须有，且不得折进通过；
  4) 输出 analysis/summary.json|csv；判据失败 -> exit 1；收据本身不成立 -> exit 2。

用法：
    python tests/analyze_dragun_receipts.py <launch-dir> [--cases all|intro,combat,...]
        [--json p] [--csv p]
    python tests/analyze_dragun_receipts.py --self-test [--golden <dir>] [--json p]
"""

import argparse
import csv
import json
import os
import sys

CASES = ("intro", "combat", "near-death", "death")
REQUIRED = ("schema", "issue", "testId", "instanceId", "role", "status", "measurement",
            "arenaIdentityOk", "fixtureHealth", "fixtureHealthNoRefill", "uncovered",
            "unobserved", "caseCells")
PRODUCT_GAP = "UNCOVERED(product-gap:client-boss-intro-gull-only)"
FIXTURE_BOUNDARY = "UNCOVERED(fixture:dragun-death-bridge-not-simulated)"
EXPECTED_TEST_ID = "boss-presentation/dragun-normal"
EXPECTED_INSTANCE = "boss-presentation-dragun"
ZOOM_MIN, ZOOM_MAX = 0.70, 0.80


def load_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def num(value, default=None):
    try:
        return float(value)
    except (TypeError, ValueError):
        return default


def truth(value):
    return value is True or value == 1


def text(value):
    return "" if value is None else str(value)


def cells_of(evidence, case):
    cases = evidence.get("caseCells") if isinstance(evidence, dict) else None
    if not isinstance(cases, dict):
        return {}
    value = cases.get(case)
    return value if isinstance(value, dict) else {}


def rule(name, ok):
    return {"rule": name, "ok": bool(ok)}


def zoom_ok(value):
    v = num(value, -1.0)
    return v is not None and ZOOM_MIN <= v <= ZOOM_MAX


def zoom_ok_or_absent(value):
    # The client camera is only asserted when the product actually exposed an override in the window;
    # the driver records -1 (and an unobserved note) when there was none.
    v = num(value, None)
    return v is not None and (v < 0 or ZOOM_MIN <= v <= ZOOM_MAX)


# ---------------------------------------------------------------- independent rules
def rules_intro(role, c):
    if role == "A":
        return [
            rule("triggerFrame>=0", num(c.get("triggerFrame"), -1) >= 0),
            rule("runningSeen", truth(c.get("runningSeen"))),
            rule("completed", truth(c.get("completed"))),
            rule("introDummyIntroSeen", truth(c.get("introDummyIntroSeen"))),
            rule("transitionRoarSeen", truth(c.get("transitionRoarSeen"))),
            rule("transitionIdleSeen", truth(c.get("transitionIdleSeen"))),
            rule("bodyHiddenFrames>0", num(c.get("bodyHiddenFrames"), 0) > 0),
            rule("limbsHiddenFrames>0", num(c.get("limbsHiddenFrames"), 0) > 0),
            rule("0.7<=cameraZoomMin<=0.8", zoom_ok(c.get("cameraZoomMin"))),
            rule("bossIntroFlagFrames>0", num(c.get("bossIntroFlagFrames"), 0) > 0),
            rule("endBodyOn==1", num(c.get("endBodyOn"), -1) == 1),
            rule("endLimbsOn==4", num(c.get("endLimbsOn"), -1) == 4),
            rule("abs(cameraZoomAfter-0.75)<=0.05", abs(num(c.get("cameraZoomAfter"), -1) - 0.75) <= 0.05),
            rule("placeableSpawnedByDriver", truth(c.get("placeableSpawnedByDriver"))),
            rule("roomPlaceableCount>=1", num(c.get("roomPlaceableCount"), 0) >= 1),
            rule("placeableInvariantSeen", truth(c.get("placeableInvariantSeen"))),
            rule("placeableInvariantAfter==false", not truth(c.get("placeableInvariantAfter"))),
        ]
    # Client-observable channels only: 0xBB (entrance lane) + 0xAD (children map). 0x70 body/running/zoom
    # are replayed for the Gull entrance only (UNCOVERED(product-gap:client-boss-intro-gull-only)); the
    # driver records them but never asserts them.
    #
    # `particleMax>0` is deliberately NOT a rule. The plain DraGun prefab has zero ParticleSystem
    # components in its whole subtree (61 objects, UnityPy re-read) and no DraGunThirdEyeController; the
    # three eye-exhaust systems exist only under AdvancedDraGun/GreenEye, which is #93's scope. Asserting
    # it here would pin an impossible condition on this ticket. The `particleMax` cell is still emitted by
    # the driver and stays readable in caseCells.intro (mirrored as thirdEyeParticleMax).
    return [
        rule("streams>0", num(c.get("streams"), 0) > 0),
        rule("partsMax>0", num(c.get("partsMax"), 0) > 0),
        rule("visibleMax>0", num(c.get("visibleMax"), 0) > 0),
        rule("childrenMax>0", num(c.get("childrenMax"), 0) > 0),
    ]


def rules_combat(role, c):
    if role == "A":
        return [
            rule("bodyFrames>0", num(c.get("bodyFrames"), 0) > 0),
            rule("limbsFrames>0", num(c.get("limbsFrames"), 0) > 0),
            rule("headTrackFrames>=30", num(c.get("headTrackFrames"), 0) >= 30),
            rule("playerWarps>=2", num(c.get("playerWarps"), 0) >= 2),
            rule("motionRestrictorFrames>0", num(c.get("motionRestrictorFrames"), 0) > 0),
            rule("0.7<=cameraZoomMax<=0.8", zoom_ok(c.get("cameraZoomMax"))),
            rule("childParts>0", num(c.get("childParts"), 0) > 0),
        ]
    return [
        rule("childrenParts>0", num(c.get("childrenParts"), 0) > 0),
    ]


def rules_near_death(role, c):
    if role == "A":
        clips = [part.strip() for part in text(c.get("clips")).split(",") if part.strip()]
        ambient_before = num(c.get("ambientBefore"), -1.0)
        ambient_after = num(c.get("ambientAfter"), -1.0)
        return [
            rule("damaged", truth(c.get("damaged"))),
            rule("nearDeathSeen", truth(c.get("nearDeathSeen"))),
            rule("clips hit_react,roar,blank",
                 all(name in clips for name in ("hit_react", "roar", "blank"))),
            rule("bodyHiddenFrames>0", num(c.get("bodyHiddenFrames"), 0) > 0),
            rule("crackCharMax>=0.5", num(c.get("crackCharMax"), -1) >= 0.5),
            rule("crackAmountMax>=0.5", num(c.get("crackAmountMax"), -1) >= 0.5),
            rule("ambientAfter>ambientBefore+0.1",
                 ambient_before is not None and ambient_after is not None
                 and ambient_before >= 0 and ambient_after > ambient_before + 0.1),
            rule("abs(minimumHealthAfter)<=0.001", abs(num(c.get("minimumHealthAfter"), -1)) <= 0.001),
            rule("weakFrames>0", num(c.get("weakFrames"), 0) > 0),
            rule("vulnerableFrames>0", num(c.get("vulnerableFrames"), 0) > 0),
            rule("killWindow", truth(c.get("killWindow"))),
        ]
    return [
        rule("crackMax>=0.5", num(c.get("crackMax"), -1) >= 0.5),
    ]


def rules_death(role, c):
    if role == "A":
        return [
            rule("killed", truth(c.get("killed"))),
            rule("deadSeen", truth(c.get("deadSeen"))),
            rule("heartBurstSeen", truth(c.get("heartBurstSeen"))),
            rule("deathDummyDieSeen", truth(c.get("deathDummyDieSeen"))),
            rule("renderersOffFrames>0", num(c.get("renderersOffFrames"), 0) > 0),
            rule("crackAmountMax>=100", num(c.get("crackAmountMax"), -1) >= 100),
            rule("fadeMin<=0.25", num(c.get("fadeMin"), 2.0) <= 0.25),
            rule("cameraRestored", truth(c.get("cameraRestored"))),
            rule("draGunKilled", truth(c.get("draGunKilled"))),
            rule("crackColorMax>=0.9", num(c.get("crackColorMax"), -1) >= 0.9),
            rule("not bridgeExtended", not truth(c.get("bridgeExtended"))),
        ]
    return [
        rule("deathViewSeen>=1", num(c.get("deathViewSeen"), 0) >= 1),
    ]


RULES = {
    "intro": rules_intro,
    "combat": rules_combat,
    "near-death": rules_near_death,
    "death": rules_death,
}


def common_problems(evidence, role):
    problems = []
    if not isinstance(evidence, dict):
        return ["evidence is not a JSON object"]
    for key in REQUIRED:
        if key not in evidence:
            problems.append("missing evidence header field: " + key)
    if evidence.get("schema") != 1:
        problems.append("evidence schema is not 1")
    if evidence.get("issue") != 92:
        problems.append("evidence issue is not 92")
    if evidence.get("testId") != EXPECTED_TEST_ID:
        problems.append("evidence testId is not " + EXPECTED_TEST_ID)
    if evidence.get("instanceId") != EXPECTED_INSTANCE:
        problems.append("evidence instanceId is not " + EXPECTED_INSTANCE)
    if evidence.get("role") != role:
        problems.append("role mismatch: expected %s got %s" % (role, evidence.get("role")))
    if not evidence.get("arenaIdentityOk"):
        problems.append("fixture arena identity is not established")
    if num(evidence.get("fixtureHealth"), 0) != 100:
        problems.append("fixture health ceiling is not 100")
    if not evidence.get("fixtureHealthNoRefill"):
        problems.append("fixture health refill is not disabled")
    measurement = text(evidence.get("measurement")).strip()
    canonical = {"motion": "Motion", "performance": "Performance"}.get(measurement.lower())
    if canonical is None:
        problems.append("measurement is not Motion/Performance: %s" % measurement)
    argv = text(evidence.get("argv")).lower()
    if canonical and ("-etgm-projectile-observation " + canonical).lower() not in argv:
        problems.append("argv does not carry -etgm-projectile-observation " + canonical)
    uncovered = evidence.get("uncovered")
    if isinstance(uncovered, list):
        joined = "\n".join(text(item) for item in uncovered)
        if PRODUCT_GAP not in joined:
            problems.append("uncovered omits " + PRODUCT_GAP)
        if FIXTURE_BOUNDARY not in joined:
            problems.append("uncovered omits " + FIXTURE_BOUNDARY)
    if not isinstance(evidence.get("unobserved"), list):
        problems.append("unobserved is not a list")
    return problems


def evaluate(evidence_a, evidence_b, cases, role_problems):
    """Return (status, cases_out, problems, measurements)."""
    problems = list(role_problems)
    cases_out = {}
    failed = False
    for case in cases:
        if case not in CASES:
            problems.append("unknown case requested: " + case)
            continue
        entry = {}
        for role, evidence in (("A", evidence_a), ("B", evidence_b)):
            cells = cells_of(evidence, case)
            if not cells:
                if role == "A":
                    problems.append("case %s has no authority cells" % case)
                entry[role] = {"verdict": "INVALID", "rules": []}
                problems.append("case %s has no %s cells" % (case, role))
                continue
            rules = RULES[case](role, cells)
            ok = all(item["ok"] for item in rules)
            if not ok:
                failed = True
            entry[role] = {"verdict": "PASS" if ok else "FAIL_NATIVE", "rules": rules}
        cases_out[case] = entry
    if problems:
        return "INVALID", cases_out, problems
    return ("PASS" if not failed else "FAIL_NATIVE"), cases_out, problems


def resolve_role_dir(launch, role):
    """F-family canonical layout is direct <launch>/<role>; the older <launch>/native/<role> still works.

    Direct is tried first so a launch that carries both cannot silently read a stale nested copy.
    """
    for relative in (role, os.path.join("native", role)):
        candidate = os.path.join(launch, relative)
        if os.path.isfile(os.path.join(candidate, "dragun-evidence.json")):
            return candidate
    return os.path.join(launch, role)


def analyze_launch(launch, cases):
    problems = []
    evidence = {}
    receipts = {}
    for role in ("A", "B"):
        peer = resolve_role_dir(launch, role)
        path = os.path.join(peer, "dragun-evidence.json")
        if not os.path.isfile(path):
            problems.append("missing evidence: " + path)
            evidence[role] = None
            continue
        try:
            evidence[role] = load_json(path)
        except (OSError, ValueError) as error:
            problems.append("unreadable evidence %s: %s" % (path, error))
            evidence[role] = None
            continue
        receipts[role] = {}
        for case in CASES:
            receipt_path = os.path.join(peer, "receipts", "receipt-%s.json" % case)
            if not os.path.isfile(receipt_path):
                problems.append("missing receipt: " + receipt_path)
                continue
            try:
                receipts[role][case] = load_json(receipt_path)
            except (OSError, ValueError) as error:
                problems.append("unreadable receipt %s: %s" % (receipt_path, error))
    role_problems = list(problems)
    for role in ("A", "B"):
        if evidence.get(role) is not None:
            role_problems.extend(common_problems(evidence[role], role))
    # receipt/evidence consistency (each receipt must repeat the same case cells)
    for role in ("A", "B"):
        for case, receipt in (receipts.get(role) or {}).items():
            if evidence.get(role) is None:
                continue
            if not isinstance(receipt, dict):
                role_problems.append("receipt %s/%s is not an object" % (role, case))
                continue
            if receipt.get("instanceId") != EXPECTED_INSTANCE or receipt.get("role") != role:
                role_problems.append("receipt %s/%s identity mismatch" % (role, case))
            ev_cells = cells_of(evidence[role], case)
            rc_cells = receipt.get("cells") if isinstance(receipt.get("cells"), dict) else {}
            for key, value in ev_cells.items():
                if rc_cells.get(key) != value:
                    role_problems.append("receipt %s/%s cell %s differs from evidence" % (role, case, key))
                    break
    if evidence.get("A") is not None and evidence.get("B") is not None:
        if evidence["A"].get("measurement") != evidence["B"].get("measurement"):
            role_problems.append("measurements differ between peers: %s vs %s"
                                 % (evidence["A"].get("measurement"), evidence["B"].get("measurement")))
    status, cases_out, problems = evaluate(evidence.get("A"), evidence.get("B"), cases, role_problems)
    summary = {
        "schema": 1,
        "issue": 92,
        "testId": EXPECTED_TEST_ID,
        "instanceId": EXPECTED_INSTANCE,
        "launch": os.path.abspath(launch),
        "measurement": (evidence.get("A") or {}).get("measurement"),
        "status": status,
        "cases": cases_out,
        "problems": problems,
        "productAcceptance": False,
        "issueClosureEligible": False,
    }
    return summary


def run_main(args):
    launch = args.launch
    if not os.path.isdir(launch):
        print("launch directory does not exist: " + launch)
        return 2
    cases = CASES if args.cases == "all" else tuple(part.strip() for part in args.cases.split(",") if part.strip())
    summary = analyze_launch(launch, cases)
    write_outputs(summary, launch, args.json, args.csv)
    print("status=%s cases=%d problems=%d" % (summary["status"], len(summary["cases"]), len(summary["problems"])))
    for case, entry in summary["cases"].items():
        line = "  %s: A=%s B=%s" % (case, entry.get("A", {}).get("verdict"), entry.get("B", {}).get("verdict"))
        print(line)
        for role in ("A", "B"):
            for item in entry.get(role, {}).get("rules", []):
                if not item["ok"]:
                    print("    FAIL %s %s" % (role, item["rule"]))
    for problem in summary["problems"]:
        print("  PROBLEM " + problem)
    if summary["status"] == "PASS":
        return 0
    if summary["status"] == "INVALID":
        return 2
    return 1


def write_outputs(summary, launch, json_path, csv_path):
    analysis = os.path.join(launch, "analysis")
    if not json_path:
        json_path = os.path.join(analysis, "summary.json")
    if not csv_path:
        csv_path = os.path.join(analysis, "summary.csv")
    for path in (json_path, csv_path):
        parent = os.path.dirname(os.path.abspath(path))
        if parent and not os.path.isdir(parent):
            os.makedirs(parent)
    with open(json_path, "w", encoding="utf-8") as handle:
        json.dump(summary, handle, ensure_ascii=False, indent=2, sort_keys=True)
        handle.write("\n")
    with open(csv_path, "w", encoding="utf-8", newline="") as handle:
        writer = csv.writer(handle)
        writer.writerow(["case", "role", "verdict", "rule", "ok"])
        for case, entry in summary["cases"].items():
            for role in ("A", "B"):
                side = entry.get(role, {})
                verdict = side.get("verdict", "INVALID")
                for item in side.get("rules", []):
                    writer.writerow([case, role, verdict, item["rule"], item["ok"]])


# ---------------------------------------------------------------- self test
def run_self_test(root, json_path):
    if not os.path.isdir(root):
        print("golden directory does not exist: " + root)
        return 2
    names = sorted(name for name in os.listdir(root)
                   if os.path.isdir(os.path.join(root, name)))
    if not names:
        print("no golden cases under " + root)
        return 2
    failures = 0
    results = []
    for name in names:
        case_dir = os.path.join(root, name)
        input_path = os.path.join(case_dir, "input.json")
        expect_path = os.path.join(case_dir, "expect.json")
        if not os.path.isfile(input_path) or not os.path.isfile(expect_path):
            print("golden %s is missing input.json/expect.json" % name)
            failures += 1
            continue
        try:
            payload = load_json(input_path)
            expected = load_json(expect_path).get("status")
        except (OSError, ValueError) as error:
            print("golden %s unreadable: %s" % (name, error))
            failures += 1
            continue
        sides = payload if isinstance(payload, dict) else {}
        evidence_a = sides.get("A")
        evidence_b = sides.get("B")
        problems = []
        for role, evidence in (("A", evidence_a), ("B", evidence_b)):
            if evidence == None:
                problems.append("golden %s has no %s evidence" % (name, role))
            else:
                problems.extend(common_problems(evidence, role))
        if evidence_a is not None and evidence_b is not None and evidence_a.get("measurement") != evidence_b.get("measurement"):
            problems.append("golden %s measurement mismatch" % name)
        status, cases_out, problems = evaluate(evidence_a, evidence_b, CASES, problems)
        ok = status == expected
        results.append({"golden": name, "status": status, "expected": expected, "ok": ok})
        print("selftest %-16s status=%-11s expected=%-11s %s" % (name, status, expected, "OK" if ok else "MISMATCH"))
        if not ok:
            failures += 1
            for problem in problems[:6]:
                print("    " + problem)
    if json_path:
        parent = os.path.dirname(os.path.abspath(json_path))
        if parent and not os.path.isdir(parent):
            os.makedirs(parent)
        with open(json_path, "w", encoding="utf-8") as handle:
            json.dump({"schema": 1, "issue": 92, "status": "PASS" if failures == 0 else "FAIL",
                       "results": results}, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print("selftest %s (%d golden)" % ("PASS" if failures == 0 else "FAIL", len(names)))
    return 0 if failures == 0 else 1


def main():
    parser = argparse.ArgumentParser(description="Dragun presentation receipt recomputation (#92)")
    parser.add_argument("launch", nargs="?", help="launch output directory")
    parser.add_argument("--cases", default="all")
    parser.add_argument("--json")
    parser.add_argument("--csv")
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--golden", default=None)
    args = parser.parse_args()
    if args.self_test:
        root = args.golden
        if not root:
            root = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                "fixtures", "boss-presentation", "dragun", "golden")
        return run_self_test(root, args.json)
    if not args.launch:
        parser.error("launch directory is required unless --self-test is used")
    return run_main(args)


if __name__ == "__main__":
    sys.exit(main())
