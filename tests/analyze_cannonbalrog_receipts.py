#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#86 加农巴尔罗格 Cannonbalrog 表现收据的离线复算器（不启动游戏、不联网）。

输入：一个 launch 输出目录，例如 build/lane-86-a3/native-86-<ts>/native-r1/，其中
    A/cannonbalrog-evidence.json + A/receipts/receipt-<case>.json（runner 直接布局，优先）
    B/cannonbalrog-evidence.json + B/receipts/receipt-<case>.json
    旧 staging 布局 native/<role>/ 仍可识别，仅作回退；路径解析不改变任何判据。
做四件事：
  1) 校验公共头字段（schema/issue/testId/instance/role/arena/fixture health）；
  2) 按 RULES 独立复算 4 个阶段 case（intro/combat/mergo/clear）的单元格，不照抄驱动结论；
  3) 产品缺口（client-boss-intro-gull-only）只记 UNCOVERED，不写通过；
  4) 输出 analysis/summary.json/csv；判据失败 -> exit 1；收据本身不成立 -> exit 2。

用法：
    python tests/analyze_cannonbalrog_receipts.py <launch-dir> [--cases all|intro,combat,...]
        [--json p] [--csv p]
    python tests/analyze_cannonbalrog_receipts.py --self-test [--json p]
"""

import argparse
import csv
import json
import os
import sys

CASES = ("intro", "combat", "mergo", "clear")
REQUIRED = ("schema", "issue", "testId", "instanceId", "role", "status", "arenaIdentityOk",
            "fixtureHealth", "fixtureHealthNoRefill", "uncovered", "unobserved")
PRODUCT_GAP = "UNCOVERED(product-gap:client-boss-intro-gull-only)"


def get(d, key, default=None):
    if not isinstance(d, dict):
        return default
    value = d.get(key, default)
    return default if value is None else value


def cell(name, expected, observed, equal, reason=""):
    return {"cell": name, "expected": expected, "observed": observed,
            "recomputedEqual": bool(equal), "reason": reason}


def num(value):
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def positive(value):
    v = num(value)
    return v is not None and v > 0


def zero(value):
    v = num(value)
    return v is not None and v == 0


def bool_true(value):
    return value is True or value == 1


def load_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def resolve_role_dir(launch, role):
    """Return one peer's evidence root, direct writer layout first.

    The runner writes each peer directly under the launch directory
    (<launch>/<role>/...). The legacy <launch>/native/<role> staging shape is
    still accepted as a fallback so wrappers that stage under native/ keep
    working. This changes path resolution only, never a judgement rule.
    """
    direct = os.path.join(launch, role)
    if os.path.isdir(direct):
        return direct
    staged = os.path.join(launch, "native", role)
    if os.path.isdir(staged):
        return staged
    return direct


def load_evidence(launch, role):
    path = os.path.join(resolve_role_dir(launch, role), "cannonbalrog-evidence.json")
    if not os.path.isfile(path):
        return None, path
    try:
        return load_json(path), path
    except (OSError, ValueError):
        return None, path


def load_receipt(launch, role, case):
    path = os.path.join(resolve_role_dir(launch, role), "receipts", "receipt-%s.json" % case)
    if not os.path.isfile(path):
        return None, path
    try:
        return load_json(path), path
    except (OSError, ValueError):
        return None, path


def common_problems(evidence, role):
    problems = []
    for key in REQUIRED:
        if key not in evidence:
            problems.append("missing evidence header field: " + key)
    if evidence.get("schema") != 1:
        problems.append("evidence schema is not 1")
    if evidence.get("issue") != 86:
        problems.append("evidence issue is not 86")
    if evidence.get("testId") != "boss-presentation/cannonbalrog-normal":
        problems.append("evidence testId is not boss-presentation/cannonbalrog-normal")
    if evidence.get("instanceId") != "boss-presentation-cannonbalrog":
        problems.append("evidence instanceId is not boss-presentation-cannonbalrog")
    if evidence.get("role") != role:
        problems.append("role mismatch: expected %s got %s" % (role, evidence.get("role")))
    if not evidence.get("arenaIdentityOk"):
        problems.append("fixture arena identity is not established")
    if num(get(evidence, "fixtureHealth", 0)) != 100:
        problems.append("fixture health ceiling is not 100")
    if not evidence.get("fixtureHealthNoRefill"):
        problems.append("fixture health refill is not disabled")
    # The driver publishes each gap as "<name> -- <why>" (RealPlayBossPresentationCannonbalrog.cs
    # BpCbUncovered). Require the declared gap at the start of a published element, not an exact
    # whole-string match, so the rationale the driver appends is not read as a missing declaration.
    uncovered = evidence.get("uncovered") or []
    if not any(item == PRODUCT_GAP or item.startswith(PRODUCT_GAP + " -- ") for item in uncovered):
        problems.append("the declared product gap is not published in the evidence")
    return problems


def case_cells(case, a, b):
    cells = []
    if case == "intro":
        cells.append(cell("n1.host.trigger", ">=0 frame", get(a, "triggerFrame", -1), num(get(a, "triggerFrame", -1)) >= 0))
        cells.append(cell("n1.host.completed", True, bool_true(get(a, "completed", False)), bool_true(get(a, "completed", False))))
        samples = num(get(a, "rateSamples", 0)) or 0
        first, last, maximum = num(get(a, "rateFirst")), num(get(a, "rateLast")), num(get(a, "rateMax"))
        drops = num(get(a, "rateDrops", 0)) or 0
        ramp = (samples >= 3 and first is not None and maximum is not None and maximum > 0
                and first < maximum * 0.5 and last is not None and last >= maximum * 0.9 and drops == 0)
        cells.append(cell("n1.host.rateRamp", "samples>=3, first<0.5*max, last>=0.9*max, no drops",
                          {"samples": samples, "first": first, "last": last, "max": maximum, "drops": drops}, ramp))
        cells.append(cell("n1.host.mainVisibleWhileBodyHidden", ">0 frames", get(a, "bodyHiddenMainVisibleFrames", 0),
                          positive(get(a, "bodyHiddenMainVisibleFrames", 0))))
        cells.append(cell("n1.host.trailOff", ">0 frames", get(a, "trailOffFrames", 0),
                          positive(get(a, "trailOffFrames", 0))))
        cells.append(cell("n1.client.mainSmoke", "peak>0 and visible frames>0",
                          {"peak": get(b, "clientMainPeak", 0), "visible": get(b, "clientMainVisibleFrames", 0)},
                          positive(get(b, "clientMainPeak", 0)) and positive(get(b, "clientMainVisibleFrames", 0))))
        cells.append(cell("n1.client.trailQuiet", "peak==0", get(b, "clientTrailPeak", 0), zero(get(b, "clientTrailPeak", 0))))
    elif case == "combat":
        cells.append(cell("n2.host.mainSmoke", "peak>0, visible>0, rate>0",
                          {"peak": get(a, "hostMainPeak", 0), "visible": get(a, "hostMainVisibleFrames", 0),
                           "rate": get(a, "hostMainRateMax", 0)},
                          positive(get(a, "hostMainPeak", 0)) and positive(get(a, "hostMainVisibleFrames", 0))
                          and positive(get(a, "hostMainRateMax", 0))))
        cells.append(cell("n2.host.trailSmoke", "peak>0, visible>0, emissionOn>0",
                          {"peak": get(a, "hostTrailPeak", 0), "visible": get(a, "hostTrailVisibleFrames", 0),
                           "emissionOn": get(a, "hostTrailEmissionOnFrames", 0)},
                          positive(get(a, "hostTrailPeak", 0)) and positive(get(a, "hostTrailVisibleFrames", 0))
                          and positive(get(a, "hostTrailEmissionOnFrames", 0))))
        cells.append(cell("n2.host.eyes", "both eyes visible with sprite ids",
                          {"frames": get(a, "hostEyeBothFrames", 0), "left": get(a, "hostEyeLeftId", ""),
                           "right": get(a, "hostEyeRightId", "")},
                          positive(get(a, "hostEyeBothFrames", 0)) and bool(get(a, "hostEyeLeftId", ""))
                          and bool(get(a, "hostEyeRightId", ""))))
        cells.append(cell("n2.client.mainSmoke", "peak>0 and visible>0",
                          {"peak": get(b, "clientMainPeak", 0), "visible": get(b, "clientMainVisibleFrames", 0)},
                          positive(get(b, "clientMainPeak", 0)) and positive(get(b, "clientMainVisibleFrames", 0))))
        cells.append(cell("n2.client.trailSmoke", "peak>0 and visible>0",
                          {"peak": get(b, "clientTrailPeak", 0), "visible": get(b, "clientTrailVisibleFrames", 0)},
                          positive(get(b, "clientTrailPeak", 0)) and positive(get(b, "clientTrailVisibleFrames", 0))))
        left_match = get(a, "hostEyeLeftId", "") == get(b, "clientEyeLeftId", "") and bool(get(a, "hostEyeLeftId", ""))
        right_match = get(a, "hostEyeRightId", "") == get(b, "clientEyeRightId", "") and bool(get(a, "hostEyeRightId", ""))
        cells.append(cell("n2.peers.eyeParity", "replica eye sprite ids equal the authority's",
                          {"authority": [get(a, "hostEyeLeftId", ""), get(a, "hostEyeRightId", "")],
                           "client": [get(b, "clientEyeLeftId", ""), get(b, "clientEyeRightId", "")]},
                          positive(get(b, "clientEyeBothFrames", 0)) and left_match and right_match))
    elif case == "mergo":
        mask = num(get(a, "mergoStatesMask", 0)) or 0
        cells.append(cell("n3.host.darkStart", True, bool_true(get(a, "hostDarkSeen", False)), bool_true(get(a, "hostDarkSeen", False))))
        cells.append(cell("n3.host.states", "Fading/OutAnim/Firing bits", int(mask), (int(mask) & 7) == 7))
        cells.append(cell("n3.host.bodyHidden", "body and shadow off frames>0",
                          {"body": get(a, "bodyOffDarkFrames", 0), "shadow": get(a, "shadowOffDarkFrames", 0)},
                          positive(get(a, "bodyOffDarkFrames", 0)) and positive(get(a, "shadowOffDarkFrames", 0))))
        cells.append(cell("n3.host.eyesHidden", ">0 frames", get(a, "eyesOffDarkFrames", 0),
                          positive(get(a, "eyesOffDarkFrames", 0))))
        cells.append(cell("n3.host.emissionOff", "main/trail off, rate max 0",
                          {"mainOff": get(a, "mainEmissionOffDarkFrames", 0), "trailOff": get(a, "trailEmissionOffDarkFrames", 0),
                           "mainRate": get(a, "mainRateMaxDark", 0), "trailRate": get(a, "trailRateMaxDark", 0)},
                          positive(get(a, "mainEmissionOffDarkFrames", 0))
                          and positive(get(a, "trailEmissionOffDarkFrames", 0))
                          and zero(get(a, "mainRateMaxDark", 0)) and zero(get(a, "trailRateMaxDark", 0))))
        cells.append(cell("n3.host.roomSmoke", "visible frames>0 and peak>0",
                          {"frames": get(a, "roomVisibleDarkFrames", 0), "peak": get(a, "roomPeakDark", 0)},
                          positive(get(a, "roomVisibleDarkFrames", 0)) and positive(get(a, "roomPeakDark", 0))))
        cells.append(cell("n3.host.restore", "dark ended and body/eyes/smoke restored",
                          {"ended": get(a, "hostDarkEnded", False), "body": get(a, "restoredBodyFrames", 0),
                           "eyes": get(a, "restoredEyeFrames", 0), "smoke": get(a, "restoredSmokeFrames", 0)},
                          bool_true(get(a, "hostDarkEnded", False)) and positive(get(a, "restoredBodyFrames", 0))
                          and positive(get(a, "restoredEyeFrames", 0)) and positive(get(a, "restoredSmokeFrames", 0))))
        cells.append(cell("n3.client.dark", "client room went dark then restored",
                          {"seen": get(b, "clientDarkSeen", False), "ended": get(b, "clientDarkEnded", False)},
                          bool_true(get(b, "clientDarkSeen", False)) and bool_true(get(b, "clientDarkEnded", False))))
        cells.append(cell("n3.client.bodyEyesHidden", "body and eyes hidden frames>0",
                          {"body": get(b, "clientBodyOffDarkFrames", 0), "eyes": get(b, "clientEyesOffDarkFrames", 0)},
                          positive(get(b, "clientBodyOffDarkFrames", 0)) and positive(get(b, "clientEyesOffDarkFrames", 0))))
        cells.append(cell("n3.client.roomSmoke", "visible frames>0 and peak>0",
                          {"frames": get(b, "clientRoomVisibleDarkFrames", 0), "peak": get(b, "clientRoomPeakDark", 0)},
                          positive(get(b, "clientRoomVisibleDarkFrames", 0)) and positive(get(b, "clientRoomPeakDark", 0))))
        cells.append(cell("n3.client.restore", "body/eyes/smoke restored",
                          {"body": get(b, "clientRestoredBodyFrames", 0), "eyes": get(b, "clientRestoredEyeFrames", 0),
                           "smoke": get(b, "clientRestoredSmokeFrames", 0)},
                          positive(get(b, "clientRestoredBodyFrames", 0)) and positive(get(b, "clientRestoredEyeFrames", 0))
                          and positive(get(b, "clientRestoredSmokeFrames", 0))))
    elif case == "clear":
        cells.append(cell("n5.host.death", "killed through HealthHaver.ApplyDamage",
                          {"killed": get(a, "killed", False), "dead": get(a, "hostActorDead", False)},
                          bool_true(get(a, "killed", False)) and bool_true(get(a, "hostActorDead", False))))
        cells.append(cell("n5.host.noBlackRoom", "dark false and 0 dark frames in clear window",
                          {"dark": get(a, "hostDarkFalse", False), "frames": get(a, "hostDarkFramesInClear", 0)},
                          bool_true(get(a, "hostDarkFalse", False)) and zero(get(a, "hostDarkFramesInClear", 0))))
        cells.append(cell("n5.host.roomClear", "authority enemies==0 and entity retired",
                          {"enemies": get(a, "hostNoEnemies", False), "retired": get(a, "hostEntityRetired", False)},
                          bool_true(get(a, "hostNoEnemies", False)) and bool_true(get(a, "hostEntityRetired", False))))
        cells.append(cell("n5.client.noBlackRoom", "client dark false and 0 dark frames in clear window",
                          {"dark": get(b, "clientDarkFalse", False), "frames": get(b, "clientDarkFramesInClear", 0)},
                          bool_true(get(b, "clientDarkFalse", False)) and zero(get(b, "clientDarkFramesInClear", 0))))
        net_enemies = num(get(b, "clientNetEnemies", -2))
        cells.append(cell("n5.client.clearState", "authoritative clear reached the client",
                          {"noEnemies": get(b, "clientNoEnemies", False), "netEnemies": get(b, "clientNetEnemies", -2)},
                          bool_true(get(b, "clientNoEnemies", False)) and net_enemies is not None
                          and int(net_enemies) == 0))
        cells.append(cell("n5.client.residue", "no replica smoke/eye left after clear",
                          {"smokeGone": get(b, "clientSmokeGone", False), "eyesGone": get(b, "clientEyesGone", False)},
                          bool_true(get(b, "clientSmokeGone", False)) and bool_true(get(b, "clientEyesGone", False))))
    return cells


def evaluate(case, a, b):
    cells = case_cells(case, a, b)
    failures = [c for c in cells if not c["recomputedEqual"]]
    return cells, ("PASS" if not failures else "FAIL_NATIVE"), failures


def parse_cases(value):
    if not value or value == "all":
        return list(CASES)
    requested = [part.strip() for part in value.split(",") if part.strip()]
    unknown = [part for part in requested if part not in CASES]
    if unknown:
        raise SystemExit("unknown case(s): " + ",".join(unknown))
    return requested


def write_outputs(summary, csv_path, json_path):
    if json_path:
        parent = os.path.dirname(os.path.abspath(json_path))
        if parent:
            os.makedirs(parent, exist_ok=True)
        with open(json_path, "w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2, sort_keys=True)
    if csv_path:
        parent = os.path.dirname(os.path.abspath(csv_path))
        if parent:
            os.makedirs(parent, exist_ok=True)
        with open(csv_path, "w", encoding="utf-8", newline="") as handle:
            writer = csv.writer(handle)
            writer.writerow(["case", "cell", "expected", "observed", "recomputedEqual", "reason"])
            for case in summary["cases"]:
                for row in summary["cases"][case]["cells"]:
                    writer.writerow([case, row["cell"], json.dumps(row["expected"], ensure_ascii=False),
                                     json.dumps(row["observed"], ensure_ascii=False),
                                     row["recomputedEqual"], row["reason"]])


def run_main(args):
    launch = args.launch
    cases = parse_cases(args.cases)
    problems = []
    evidence = {}
    for role in ("A", "B"):
        found, path = load_evidence(launch, role)
        if found is None:
            problems.append("missing evidence: " + path)
            continue
        evidence[role] = found
        problems.extend([role + ": " + item for item in common_problems(found, role)])
    if problems:
        summary = {"schema": 1, "issue": 86, "testId": "boss-presentation/cannonbalrog-normal",
                   "launch": launch, "verdict": "INVALID(receipts)", "problems": problems, "cases": {}}
        write_outputs(summary, args.csv, args.json)
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        return 2
    summary = {"schema": 1, "issue": 86, "testId": "boss-presentation/cannonbalrog-normal",
               "launch": launch, "verdict": "PASS", "cases": {}, "problems": []}
    for case in cases:
        receipts = {}
        missing = []
        for role in ("A", "B"):
            receipt, path = load_receipt(launch, role, case)
            if receipt is None:
                missing.append(path)
            else:
                receipts[role] = receipt
        if missing:
            summary["problems"].extend(["missing receipt: " + path for path in missing])
            summary["verdict"] = "INVALID(missing-receipts)"
            continue
        a = receipts["A"].get("cells") or {}
        b = receipts["B"].get("cells") or {}
        cells, verdict, failures = evaluate(case, a, b)
        summary["cases"][case] = {"verdict": verdict, "cells": cells,
                                  "failures": [c["cell"] for c in failures],
                                  "authorityChecks": receipts["A"].get("checks") or [],
                                  "clientChecks": receipts["B"].get("checks") or []}
        if verdict != "PASS":
            summary["verdict"] = "FAIL_NATIVE"
    if summary["verdict"] == "INVALID(missing-receipts)":
        write_outputs(summary, args.csv, args.json)
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        return 2
    write_outputs(summary, args.csv, args.json)
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    return 0 if summary["verdict"] == "PASS" else 1


def run_self_test(golden_root, json_path):
    results = []
    ok = True
    for name in sorted(os.listdir(golden_root)):
        folder = os.path.join(golden_root, name)
        if not os.path.isdir(folder):
            continue
        input_path = os.path.join(folder, "input.json")
        expect_path = os.path.join(folder, "expect.json")
        if not os.path.isfile(input_path) or not os.path.isfile(expect_path):
            results.append({"case": name, "expected": "<files>", "observed": "missing", "ok": False})
            ok = False
            continue
        payload = load_json(input_path)
        expect = load_json(expect_path)
        if not isinstance(payload.get("A"), dict) or not isinstance(payload.get("B"), dict):
            observed = "INVALID"
        else:
            _, verdict, _ = evaluate(payload.get("case"), payload["A"], payload["B"])
            observed = verdict
        expected = expect.get("verdict")
        passed = observed == expected
        results.append({"case": name, "expected": expected, "observed": observed, "ok": passed})
        if not passed:
            ok = False
    summary = {"schema": 1, "selfTest": results, "ok": ok}
    if json_path:
        parent = os.path.dirname(os.path.abspath(json_path))
        if parent:
            os.makedirs(parent, exist_ok=True)
        with open(json_path, "w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2, sort_keys=True)
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    return 0 if ok else 1


def main():
    parser = argparse.ArgumentParser(description="Cannonbalrog presentation receipt recomputation (#86)")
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
                                "fixtures", "boss-presentation", "cannonbalrog", "golden")
        return run_self_test(root, args.json)
    if not args.launch:
        parser.error("launch directory is required unless --self-test is used")
    return run_main(args)


if __name__ == "__main__":
    sys.exit(main())
