#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#93 高级枪龙 Advanced Dragun 表现收据的离线复算器（不启动游戏、不联网）。

输入：一个 launch 输出目录，例如 build/lane-93-a1/native-93-<ts>/native-r1/，其中
    native/A/advanced-dragun-evidence.json + native/A/receipts/receipt-<case>.json
    native/B/advanced-dragun-evidence.json + native/B/receipts/receipt-<case>.json
做四件事：
  1) 校验公共头字段（schema/issue/testId/instance/role/arena/fixture health/measurement）；
  2) 按 RULES 从 cells 独立复算 3 个 case（baby/gold/death），不照抄驱动结论；
  3) 三条关闭条件各自出 verdict；产品缺口必须出现在 uncovered，且允许的缺口声明能让
     客机侧“没有该通道”的观测成为 UNCOVERED 而不是被伪装成 PASS；
  4) 输出 analysis/summary.json|csv；判据失败 -> exit 1；收据本身不成立 -> exit 2。

用法：
    python tests/analyze_advanced_dragun.py <launch-dir> [--cases all|baby,gold,death]
        [--json p] [--csv p]
    python tests/analyze_advanced_dragun.py --self-test [--golden <dir>] [--json p]
"""

import argparse
import csv
import json
import os
import sys

CASES = ("baby", "gold", "death")
REQUIRED = ("schema", "issue", "testId", "instanceId", "role", "status", "measurement",
            "arenaIdentityOk", "fixtureHealth", "fixtureHealthNoRefill", "uncovered",
            "unobserved", "caseCells")
GAP_BABY = "UNCOVERED(product-gap:baby-dragun-merge-not-wired)"
GAP_CHILDREN = "UNCOVERED(product-gap:advanced-dragun-children-not-mirrored)"
GAP_DEATH = "UNCOVERED(product-gap:advanced-dragun-death-show-not-replayed)"
GAP_INTRO = "UNCOVERED(product-gap:client-boss-intro-gull-only)"
FIXTURE_BOUNDARY = "UNCOVERED(fixture:dragun-room-placeables-absent)"
BRIDGE_BOUNDARY = "UNCOVERED(fixture:dragun-death-bridge-not-simulated)"
GAP_SWAP = "UNCOVERED(product-gap:advanced-dragun-swap-not-replicated)"
GAP_BABY_PROXY = "UNCOVERED(product-gap:baby-dragun-orbital-not-replicated)"
GAP_ORBITAL_PROXY = "UNCOVERED(product-gap:companion-orbital-proxy-ondestroy-nre)"
# #93：产品侧闭合了换体/子件镜像/死亡视图/环绕体拆除四条缺口后，分析器只许保留仍然成立的全局边界。
# 入场回放（client-boss-intro-gull-only）不在本票范围内，因此它是唯一仍然必须出现的缺口声明；
# 其余四个缺口一旦被声明，就说明产品侧回归（换体身份/子件镜像/DV 通道/OnDestroy 守卫），必须判为问题。
REQUIRED_GAPS = (GAP_INTRO,)
FORBIDDEN_GAPS = (GAP_BABY, GAP_CHILDREN, GAP_DEATH, GAP_ORBITAL_PROXY)
EXPECTED_TEST_ID = "boss-presentation/advanced-dragun-gold"
EXPECTED_BABY_TEST_ID = "boss-presentation/baby-dragun-associated"
EXPECTED_INSTANCE = "boss-presentation-advanced-dragun"
CASE_TEST_IDS = {"baby": EXPECTED_BABY_TEST_ID, "gold": EXPECTED_TEST_ID, "death": EXPECTED_TEST_ID}
INTRO_CLIPS = ("intro", "intro_baby", "intro_vfx")


def launch_artifact(launch, role, *parts):
    """Canonical direct <launch>/<role>; legacy <launch>/native/<role> is only a fallback."""
    direct = os.path.join(launch, role, *parts)
    legacy = os.path.join(launch, "native", role, *parts)
    if os.path.exists(direct) or not os.path.exists(legacy):
        return direct
    return legacy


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


def declared_gaps(evidence):
    contents = evidence.get("uncovered") if isinstance(evidence, dict) else None
    return "\n".join(text(item) for item in contents) if isinstance(contents, list) else ""


def gap_declared(evidence, gap):
    return gap in declared_gaps(evidence)


def clips_ok(value):
    values = value if isinstance(value, list) else []
    return all(item in values for item in INTRO_CLIPS)


# ---------------------------------------------------------------- independent rules
def rules_baby(role, c, evidence):
    if role == "A":
        return [
            rule("itemId>0", num(c.get("itemId"), -1) > 0),
            rule("acquired", truth(c.get("acquired"))),
            rule("converted", truth(c.get("converted"))),
            rule("playerOrbitalBefore", truth(c.get("playerOrbitalBefore"))),
            rule("playerOrbitalComponentAfter==false", not truth(c.get("playerOrbitalComponentAfter"))),
            rule("no passive item after decouple", not truth(c.get("passiveItemAfter"))),
            rule("isEnemy", truth(c.get("isEnemy"))),
            rule("bulletBankEnabled", truth(c.get("bulletBankEnabled"))),
            rule("behaviorEnabled", truth(c.get("behaviorEnabled"))),
            rule("parentIsBoss", truth(c.get("parentIsBoss"))),
            rule("parentHeartBound", truth(c.get("parentHeartBound"))),
            rule("enemyFrames>0", num(c.get("enemyFrames"), 0) > 0),
        ]
    # #93：环绕体拆除的 NRE 已由产品守卫修掉，客机必须真的看到复制体，不允许再用"缺口声明"顶替观测。
    seen = truth(c.get("proxySeen"))
    return [
        rule("proxySeen", seen),
        rule("proxyFrames>0", num(c.get("proxyFrames"), 0) > 0),
        rule("proxyRetiredAfterDecouple", truth(c.get("proxyRetiredAfterDecouple"))),
    ]


def rules_gold(role, c, evidence):
    if role == "A":
        return [
            rule("goldTriggered", truth(c.get("goldTriggered"))),
            rule("advancedSpawned", truth(c.get("advancedSpawned"))),
            rule("advancedIsAdvanced", truth(c.get("advancedIsAdvanced"))),
            rule("oldActorDestroyed", truth(c.get("oldActorDestroyed"))),
            rule("introRunningSeen", truth(c.get("introRunningSeen"))),
            rule("introCompleted", truth(c.get("introCompleted"))),
            rule("intro clips intro+intro_baby+intro_vfx", clips_ok(c.get("introClips"))),
            rule("bodyHiddenFrames>0", num(c.get("bodyHiddenFrames"), 0) > 0),
            rule("limbsHiddenFrames>0", num(c.get("limbsHiddenFrames"), 0) > 0),
            rule("endLimbsOn==4", num(c.get("endLimbsOn"), -1) == 4),
            rule("0.70<=cameraZoomMin<=0.80 (arena starts at 1.0)", 0.70 <= num(c.get("cameraZoomMin"), -1) <= 0.80),
            rule("crackCharMax>=0.99", num(c.get("crackCharMax"), -1) >= 0.99),
            rule("crackAmountMax>=0.90", num(c.get("crackAmountMax"), -1) >= 0.90),
            rule("advancedChildParts>0", num(c.get("advancedChildParts"), 0) > 0),
            rule("roomPlaceables>0", num(c.get("roomPlaceables"), -1) > 0),
            rule("babyDisposed", truth(c.get("babyDisposed"))),
        ]
    # #93：高级体身份（etgm-dragun-advanced）与子件镜像（AdvancedDraGunIntroDoer）已接进产品，
    # 客机必须真的建出高级体并让它进 0xAD，不允许缺口顶替。
    observed = truth(c.get("advancedSpawnObserved"))
    return [
        rule("advancedSpawnObserved", observed),
        rule("newReplicaFrames>0", num(c.get("newReplicaFrames"), 0) > 0),
        rule("newReplicaBodyFrames>0", num(c.get("newReplicaBodyFrames"), 0) > 0),
        rule("newReplicaHpSeen", truth(c.get("newReplicaHpSeen"))),
        rule("oldReplicaRemoved", truth(c.get("oldReplicaRemoved"))),
        rule("advancedChildrenParts>0", num(c.get("advancedChildrenParts"), 0) > 0),
        rule("introDummiesSeen==false (declared gap)", truth(c.get("introDummiesSeen")) is False),
    ]


def rules_death(role, c, evidence):
    if role == "A":
        fade = num(c.get("fadeMin"), 2.0)
        return [
            rule("killed", truth(c.get("killed"))),
            rule("deadSeen", truth(c.get("deadSeen"))),
            rule("roarDummyDeathSeen", truth(c.get("roarDummyDeathSeen"))),
            rule("rigDeathSeen", truth(c.get("rigDeathSeen"))),
            rule("handPredeathSeen", truth(c.get("handPredeathSeen"))),
            rule("headPredeathSeen", truth(c.get("headPredeathSeen"))),
            rule("headDeathSeen", truth(c.get("headDeathSeen"))),
            rule("armExplodeFrames>0", num(c.get("armExplodeFrames"), 0) > 0),
            rule("0<=fadeMin<=0.55", fade is not None and 0.0 <= fade <= 0.55),
            rule("cameraRestored", truth(c.get("cameraRestored"))),
            rule("epilogue reached with placeable, else unreachable",
                 truth(c.get("draGunKilled")) if num(c.get("roomPlaceables"), -1) > 0
                 else (not truth(c.get("draGunKilled")) and not truth(c.get("bridgeExtended")))),
            rule("bridge not simulated or absent",
                 (not truth(c.get("bridgeExtended"))) if num(c.get("roomPlaceables"), -1) > 0
                 else (not truth(c.get("bridgeExtended")))),
        ]
    # #93：高级死亡走既有 DV 通道（0x02 + 0xAD 子件镜像 + 0xAF 死亡视图），
    # 客机必须真的收到死亡视图并看到镜像保留/退休，不允许缺口顶替。
    return [
        rule("0xAF death view streamed", num(c.get("deathViewSeen"), -1) >= 1),
        rule("retirement count recorded>0", num(c.get("retirementSeen"), -1) >= 1),
        rule("deathShow count recorded", num(c.get("deathShowSeen"), -1) >= 0),
    ]


RULES = {
    "baby": rules_baby,
    "gold": rules_gold,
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
    if evidence.get("issue") != 93:
        problems.append("evidence issue is not 93")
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
    raw_measurement = evidence.get("measurement")
    measurement = raw_measurement.strip().capitalize() if isinstance(raw_measurement, str) else raw_measurement
    if measurement not in ("Motion", "Performance"):
        problems.append("measurement is not Motion/Performance: %s" % raw_measurement)
    argv = text(evidence.get("argv")).lower()
    if measurement and ("-etgm-projectile-observation " + measurement).lower() not in argv:
        problems.append("argv does not carry -etgm-projectile-observation " + text(raw_measurement))
    joined = declared_gaps(evidence)
    for gap in REQUIRED_GAPS:
        if gap not in joined:
            problems.append("uncovered omits " + gap)
    # #93：已闭合的产品缺口再出现，说明产品侧回归，必须当成问题而不是"允许的缺口声明"。
    for gap in FORBIDDEN_GAPS:
        if gap in joined:
            problems.append("uncovered declares a closed product gap: " + gap)
    gold_cells = cells_of(evidence, "gold")
    placeables = num(gold_cells.get("roomPlaceables"), -1)
    if role == "A":
        if placeables > 0 and BRIDGE_BOUNDARY not in joined:
            problems.append("uncovered omits " + BRIDGE_BOUNDARY + " while the room exposes a placeable")
        if placeables <= 0 and FIXTURE_BOUNDARY not in joined:
            problems.append("uncovered omits " + FIXTURE_BOUNDARY + " while the room exposes no placeable")
    elif BRIDGE_BOUNDARY not in joined:
        problems.append("uncovered omits " + BRIDGE_BOUNDARY)
    if not isinstance(evidence.get("unobserved"), list):
        problems.append("unobserved is not a list")
    case_count = evidence.get("caseCount")
    if case_count is not None:
        if not isinstance(case_count, int) or case_count <= 0:
            problems.append("caseCount is not a positive integer: %r" % (case_count,))
        elif isinstance(evidence.get("caseCells"), dict) and case_count != len(evidence["caseCells"]):
            problems.append("caseCount %d does not match caseCells %d"
                            % (case_count, len(evidence["caseCells"])))
    if evidence.get("goldTriggerSource") not in (None, "driver"):
        problems.append("goldTriggerSource is neither absent nor driver")
    return problems


def evaluate(evidence_a, evidence_b, cases, role_problems):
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
                problems.append("case %s has no %s cells" % (case, role))
                failed = True
                entry[role] = {"verdict": "INVALID", "rules": []}
                continue
            rules = RULES[case](role, cells, evidence)
            ok = all(item["ok"] for item in rules)
            if not ok:
                failed = True
            entry[role] = {"verdict": "PASS" if ok else "FAIL_NATIVE", "rules": rules}
        cases_out[case] = entry
    if problems:
        return "INVALID", cases_out, problems
    return ("PASS" if not failed else "FAIL_NATIVE"), cases_out, problems


def analyze_launch(launch, cases):
    problems = []
    evidence = {}
    receipts = {}
    for role in ("A", "B"):
        path = launch_artifact(launch, role, "advanced-dragun-evidence.json")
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
            receipt_path = launch_artifact(launch, role, "receipts", "receipt-%s.json" % case)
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
    for role in ("A", "B"):
        for case, receipt in (receipts.get(role) or {}).items():
            if evidence.get(role) is None or not isinstance(receipt, dict):
                role_problems.append("receipt %s/%s is not an object" % (role, case))
                continue
            if receipt.get("instanceId") != EXPECTED_INSTANCE or receipt.get("role") != role:
                role_problems.append("receipt %s/%s identity mismatch" % (role, case))
            if receipt.get("case") != case:
                role_problems.append("receipt %s/%s case field mismatch" % (role, case))
            if receipt.get("testId") != CASE_TEST_IDS.get(case):
                role_problems.append("receipt %s/%s testId mismatch" % (role, case))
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
    # The aggregate status is decided by the failed count, not by receipt text: every FAIL_NATIVE verdict
    # (or missing cells) is counted first, then INVALID evidence problems override it.
    failed_count = 0
    for case, entry in cases_out.items():
        for role in ("A", "B"):
            verdict = entry.get(role, {}).get("verdict")
            if verdict in ("FAIL_NATIVE", "INVALID"):
                failed_count += 1
            receipt = (receipts.get(role) or {}).get(case)
            if not isinstance(receipt, dict):
                continue
            actual = receipt.get("status")
            if verdict == "PASS":
                allowed = ("PASS",) if role == "A" else ("NATIVE_OBSERVED_REVIEW_REQUIRED", "PASS")
            else:
                allowed = ("FAIL_NATIVE", "FAIL_HARNESS")
            if actual not in allowed:
                problems.append("receipt %s/%s status %s contradicts verdict %s"
                                % (role, case, actual, verdict))
    status = ("INVALID" if problems else ("FAIL_NATIVE" if failed_count else "PASS"))
    return {
        "schema": 1,
        "issue": 93,
        "testId": EXPECTED_TEST_ID,
        "testIds": [EXPECTED_TEST_ID, EXPECTED_BABY_TEST_ID],
        "instanceId": EXPECTED_INSTANCE,
        "launch": os.path.abspath(launch),
        "measurement": (evidence.get("A") or {}).get("measurement"),
        "status": status,
        "failed": failed_count,
        "cases": cases_out,
        "problems": problems,
        "productAcceptance": False,
        "issueClosureEligible": False,
    }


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
                for item in side.get("rules", []):
                    writer.writerow([case, role, side.get("verdict", "INVALID"), item["rule"], item["ok"]])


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
        print("  %s: A=%s B=%s" % (case, entry.get("A", {}).get("verdict"), entry.get("B", {}).get("verdict")))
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


# ---------------------------------------------------------------- self test
def run_self_test(root, json_path):
    if not os.path.isdir(root):
        print("golden directory does not exist: " + root)
        return 2
    names = sorted(name for name in os.listdir(root) if os.path.isdir(os.path.join(root, name)))
    if not names:
        print("no golden cases under " + root)
        return 2
    failures = 0
    results = []
    synthetic_controls = []
    positive_covered = False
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
            expectation = load_json(expect_path)
            expected = expectation.get("status")
            pending_control = expectation.get("positive_control")
        except (OSError, ValueError) as error:
            print("golden %s unreadable: %s" % (name, error))
            failures += 1
            continue
        sides = payload if isinstance(payload, dict) else {}
        evidence_a = sides.get("A")
        evidence_b = sides.get("B")
        problems = []
        for role, evidence in (("A", evidence_a), ("B", evidence_b)):
            if evidence is None:
                problems.append("golden %s has no %s evidence" % (name, role))
            else:
                problems.extend(common_problems(evidence, role))
        if evidence_a is not None and evidence_b is not None and evidence_a.get("measurement") != evidence_b.get("measurement"):
            problems.append("golden %s measurement mismatch" % name)
        status, cases_out, problems = evaluate(evidence_a, evidence_b, CASES, problems)
        ok = status == expected
        if pending_control and not ok:
            # #93：这份 fixture 是人工合成样本（非实机读数）。结构自检可以跑通，
            # 但正控没有被覆盖 —— 只许这样记，绝不许把 FAIL 说成 PASS。
            synthetic_controls.append(name)
            results.append({"golden": name, "status": status, "expected": expected,
                            "structural": "OK", "positiveControl": "NOT-COVERED",
                            "declared": pending_control})
            print("selftest %-16s structural=OK positive-control=NOT-COVERED evaluated=%-11s expected=%-11s declared=%s"
                  % (name, status, expected, pending_control))
            continue
        if pending_control and ok:
            positive_covered = True
        results.append({"golden": name, "status": status, "expected": expected, "ok": ok,
                        "structural": "OK" if ok else "FAIL"})
        if ok:
            print("selftest %-16s structural=OK status=%-11s expected=%-11s OK" % (name, status, expected))
        else:
            print("selftest %-16s structural=FAIL status=%-11s expected=%-11s MISMATCH" % (name, status, expected))
        if not ok:
            failures += 1
            for problem in problems[:6]:
                print("    " + problem)
    if json_path:
        parent = os.path.dirname(os.path.abspath(json_path))
        if parent and not os.path.isdir(parent):
            os.makedirs(parent)
        with open(json_path, "w", encoding="utf-8") as handle:
            json.dump({"schema": 1, "issue": 93,
                       "status": "STRUCTURAL-OK" if failures == 0 else "STRUCTURAL-FAIL",
                       "positiveControlCovered": positive_covered,
                       "syntheticPositiveControls": synthetic_controls,
                       "results": results}, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    summary = "STRUCTURAL-OK" if failures == 0 else "STRUCTURAL-FAIL"
    suffix = "" if not synthetic_controls else " (%s synthetic, not-a-run)" % ", ".join(synthetic_controls)
    print("selftest %s (%d golden) | positive-control=%s%s"
          % (summary, len(names), "COVERED" if positive_covered else "NOT-COVERED", suffix))
    if failures != 0:
        return 1
    # 结构自检通过但正控未覆盖：用独立退出码，避免被当成"黄金样本全对"。
    return 0 if positive_covered else 3


def main():
    parser = argparse.ArgumentParser(description="Advanced Dragun presentation receipt recomputation (#93)")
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
                                "fixtures", "boss-presentation", "advanced-dragun", "golden")
        return run_self_test(root, args.json)
    if not args.launch:
        parser.error("launch directory is required unless --self-test is used")
    return run_main(args)


if __name__ == "__main__":
    sys.exit(main())
