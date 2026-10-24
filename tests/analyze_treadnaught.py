#!/usr/bin/env python3
"""#88 坦克 Treadnaught 表现收据的离线复算器（不启动游戏、不联网）。

输入：一次 runner 运行目录，含
    native/A/projectile-instance.json
    native/B/projectile-instance.json

做四件事：
  1) 校验收据公共头：schema/issue/case/instanceId/role/validated/status 与两个角色的身份。
  2) 独立复算每个 cycle 的结论组：从 checks 重算组通过，而不是照抄 conclusions[].passed。
  3) 跨端不变式：A 的入场/舱盖/炮塔/死亡分别与 B 的 0xAD 部件变化和死亡回放对应；
     客机排气不同步只能作为已知 product-gap，不判 A 失败。
  4) 输出 CSV 与 summary JSON；FAIL_NATIVE 与 INVALID(夹具/覆盖不足) 分开报。

--self-test 用 tests/fixtures/boss-presentation/treadnaught/golden/ 下的合成收据跑
正/负控（不是原生证据）。

用法：python tests/analyze_treadnaught.py <run-dir> [--csv path] [--json path]
      python tests/analyze_treadnaught.py --self-test
退出码：0=PASS_OFFLINE，1=FAIL_NATIVE，2=INVALID。
"""

import argparse
import csv
import json
import os
import sys

ISSUE = 88
CASE = "boss-presentation/treadnaught-normal"
INSTANCE = "boss-presentation-treadnaught"
GROUPS = ("objectExists", "screenVisible", "peersSync", "performance")
GAP_SLUGS = ("product-gap:treadnaught-exhaust-client", "product-gap:treadnaught-pophatch-flyer-client")
UNCOVERED_SLUGS = GAP_SLUGS + ("product-gap:client-boss-intro-gull-only", "issue60-resident-bullets", "lighting-audio")
ROLES = ("A", "B")


def load(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def role_paths(run_dir):
    # Two layouts are accepted on purpose:
    #   * <run>/A/projectile-instance.json       -- the direct runner layout: the probe writes into the
    #     role's own game root ($run/<role>), which is what a wrapper-less GO produces;
    #   * <run>/native/A/projectile-instance.json -- a wrapper that stages the two peers under native/.
    direct = {role: os.path.join(run_dir, role, "projectile-instance.json") for role in ROLES}
    if all(os.path.isfile(path) for path in direct.values()):
        return direct
    return {role: os.path.join(run_dir, "native", role, "projectile-instance.json") for role in ROLES}


def check_header(receipt, role, path, problems):
    for key, expected in (("schema", 1), ("issue", ISSUE), ("case", CASE), ("instanceId", INSTANCE), ("role", role)):
        if receipt.get(key) != expected:
            problems.append("INVALID(header) %s field=%s expected=%r actual=%r"
                            % (path, key, expected, receipt.get(key)))
    if receipt.get("validated") is not True:
        problems.append("INVALID(not-validated) %s" % path)
    if receipt.get("productAcceptance") is not False or receipt.get("issueClosureEligible") is not False:
        problems.append("INVALID(boundary) %s productAcceptance=%r issueClosureEligible=%r"
                        % (path, receipt.get("productAcceptance"), receipt.get("issueClosureEligible")))
    for slug in GAP_SLUGS:
        if not any(slug in str(item) for item in receipt.get("productGapCandidates") or []):
            problems.append("INVALID(fixture-declaration) %s missing productGapCandidates %s" % (path, slug))
    for slug in UNCOVERED_SLUGS:
        if not any(slug in str(item) for item in receipt.get("uncoveredItems") or []):
            problems.append("INVALID(fixture-declaration) %s missing uncoveredItems %s" % (path, slug))


def receipt_status(receipt, path, role, problems):
    status = receipt.get("status")
    if status == "FAIL_HARNESS" or receipt.get("harnessFailed") is True:
        problems.append("INVALID(harness) %s role=%s status=%s" % (path, role, status))
        return "INVALID"
    if status == "FAIL_PRODUCT":
        problems.append("FAIL_NATIVE(status) %s role=%s" % (path, role))
        return "FAIL"
    if status == "INCOMPLETE" or receipt.get("unobservedItems"):
        problems.append("INVALID(incomplete-unobserved) %s role=%s unobserved=%r"
                        % (path, role, receipt.get("unobservedItems")))
        return "INVALID"
    if status != "PASS":
        problems.append("INVALID(status) %s role=%s status=%r" % (path, role, status))
        return "INVALID"
    return "PASS"


def cycles_of(receipt, path, role, problems):
    cycles = receipt.get("cycles")
    if not isinstance(cycles, list) or not cycles:
        problems.append("INVALID(cycles) %s role=%s cycles=%r" % (path, role, cycles))
        return {}
    result = {}
    for cycle in cycles:
        number = cycle.get("cycle")
        if number in result:
            problems.append("INVALID(cycles) %s role=%s duplicate cycle=%r" % (path, role, number))
            continue
        result[number] = cycle
    return result


def recompute_cycle_groups(cycle, role, path, rows, problems):
    checks = cycle.get("checks") or []
    declared = {row.get("group"): row for row in cycle.get("conclusions") or []}
    for group in GROUPS:
        group_checks = [c for c in checks if c.get("group") == group]
        recomputed = bool(group_checks) and all(c.get("passed") is True for c in group_checks)
        declared_row = declared.get(group)
        declared_passed = None if declared_row is None else declared_row.get("passed")
        if declared_row is None:
            problems.append("FAIL_NATIVE(group-missing) %s role=%s cycle=%s group=%s"
                            % (path, role, cycle.get("cycle"), group))
        elif declared_passed is not recomputed:
            problems.append("FAIL_NATIVE(group-recompute) %s role=%s cycle=%s group=%s declared=%r recomputed=%r"
                            % (path, role, cycle.get("cycle"), group, declared_passed, recomputed))
        rows.append({"role": role, "cycle": cycle.get("cycle"), "group": group, "check": "*group*",
                     "passed": recomputed, "declared": declared_passed,
                     "observed": "%d checks" % len(group_checks)})
    for check in checks:
        if check.get("group") not in GROUPS:
            problems.append("INVALID(group) %s role=%s cycle=%s group=%r"
                            % (path, role, cycle.get("cycle"), check.get("group")))
            continue
        rows.append({"role": role, "cycle": cycle.get("cycle"), "group": check.get("group"),
                     "check": check.get("name"), "passed": check.get("passed") is True,
                     "declared": check.get("passed"), "observed": str(check.get("observed"))[:240]})
    for item in cycle.get("unobservedItems") or []:
        problems.append("INVALID(incomplete-unobserved) %s role=%s cycle=%s item=%s"
                        % (path, role, cycle.get("cycle"), item))


def cross_end(a_cycle, b_cycle, rows, problems):
    cycle = a_cycle.get("cycle")
    entry = a_cycle.get("entry") or {}
    hatch = a_cycle.get("hatch") or {}
    death = a_cycle.get("death") or {}
    children = b_cycle.get("children") or {}
    replica = b_cycle.get("replica") or {}

    def row(name, ok, observed):
        rows.append({"role": "A/B", "cycle": cycle, "group": "peersSync", "check": name,
                     "passed": ok, "declared": ok, "observed": observed})
        if not ok:
            problems.append("FAIL_NATIVE(peer-%s) cycle=%s %s" % (name, cycle, observed))

    if entry.get("introCompleted"):
        row("guy-follow", (children.get("guyChanges") or 0) > 0,
            "A introCompleted and B guyChanges=%r" % children.get("guyChanges"))
    if hatch.get("popped"):
        row("hatch-follow", (children.get("hatchChanges") or 0) > 0,
            "A popped and B hatchChanges=%r" % children.get("hatchChanges"))
    turret_authority = (a_cycle.get("turretTravel") or 0) > 2 or (a_cycle.get("turretSpriteIdChanges") or 0) > 0
    if turret_authority:
        row("turret-follow", (children.get("turretChanges") or 0) > 0 or (children.get("turretTravel") or 0) > 2,
            "A turretTravel=%r spriteChanges=%r B turretChanges=%r travel=%r"
            % (a_cycle.get("turretTravel"), a_cycle.get("turretSpriteIdChanges"),
               children.get("turretChanges"), children.get("turretTravel")))
    if (death.get("explosionSpawns") or 0) > 0:
        # The private bossDeathShows counter reads back as 0 even on the host, so the product's own witness
        # line ("boss death show started via ...", src/EtgMultiplayerBossDeath.cs:115-117) is accepted as the
        # primary proof that the client started the show; the counter stays a secondary reading.
        witness = (replica.get("deathShowStarts") or 0) > 0 or (replica.get("deathShowLogLines") or 0) > 0
        ok = witness and ((replica.get("deathExplosions") or 0) > 0 or (replica.get("deathBigExplosions") or 0) > 0)
        row("death-replay", ok,
            "A explosions=%r B deathShows=%r deathShowLogLines=%r explosions=%r bigExplosions=%r"
            % (death.get("explosionSpawns"), replica.get("deathShowStarts"), replica.get("deathShowLogLines"),
               replica.get("deathExplosions"), replica.get("deathBigExplosions")))


def analyze(run_dir):
    problems = []
    rows = []
    summary = {"status": "PASS_OFFLINE", "runDir": os.path.abspath(run_dir), "cycles": 0,
               "receipts": {}, "checks": 0, "failed": 0, "incomplete": 0}
    paths = role_paths(run_dir)
    receipts = {}
    for role in ROLES:
        path = paths[role]
        if not os.path.isfile(path):
            problems.append("INVALID(receipt-missing) %s" % path)
            continue
        receipt = load(path)
        receipts[role] = receipt
        summary["receipts"][role] = os.path.abspath(path)
        check_header(receipt, role, path, problems)
        receipt_status(receipt, path, role, problems)
    if len(receipts) != 2:
        summary["problems"] = problems
        summary["status"] = "INVALID"
        return summary, rows

    cycle_sets = {}
    for role in ROLES:
        cycle_sets[role] = cycles_of(receipts[role], paths[role], role, problems)
        for number in sorted(cycle_sets[role]):
            recompute_cycle_groups(cycle_sets[role][number], role, paths[role], rows, problems)

    a_cycles, b_cycles = cycle_sets["A"], cycle_sets["B"]
    summary["cycles"] = len(a_cycles)
    if set(a_cycles) != set(b_cycles):
        problems.append("INVALID(cycle-set) A=%r B=%r" % (sorted(a_cycles), sorted(b_cycles)))
    for number in sorted(set(a_cycles) & set(b_cycles)):
        cross_end(a_cycles[number], b_cycles[number], rows, problems)

    summary["checks"] = len(rows)
    summary["failed"] = len([p for p in problems if p.startswith("FAIL_NATIVE")])
    summary["incomplete"] = len([p for p in problems if p.startswith("INVALID")])
    if summary["incomplete"]:
        summary["status"] = "INVALID"
    elif summary["failed"]:
        summary["status"] = "FAIL_NATIVE"
    else:
        summary["status"] = "PASS_OFFLINE"
    summary["problems"] = problems
    return summary, rows


def analyze_self_test():
    golden_root = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                               "fixtures", "boss-presentation", "treadnaught", "golden")
    if not os.path.isdir(golden_root):
        print("SELFTEST missing golden directory: %s" % golden_root)
        return 2
    failures = 0
    total = 0
    for name in sorted(os.listdir(golden_root)):
        case_dir = os.path.join(golden_root, name)
        if not os.path.isdir(case_dir):
            continue
        expect_path = os.path.join(case_dir, "expect.json")
        if not os.path.isfile(expect_path):
            print("SELFTEST %s missing expect.json" % name)
            failures += 1
            continue
        expect = load(expect_path)
        total += 1
        summary, _ = analyze(case_dir)
        expected_exit = int(expect.get("expected_exit"))
        actual_exit = 0 if summary["status"] == "PASS_OFFLINE" else 1 if summary["status"] == "FAIL_NATIVE" else 2
        contains = expect.get("must_contain") or []
        matched = all(any(needle in problem for problem in summary.get("problems") or []) for needle in contains)
        if actual_exit != expected_exit or not matched:
            failures += 1
            print("SELFTEST FAIL %s expected_exit=%d actual_exit=%d matched=%r status=%s"
                  % (name, expected_exit, actual_exit, matched, summary["status"]))
            for problem in summary.get("problems") or []:
                print("    %s" % problem)
        else:
            print("SELFTEST OK %s exit=%d status=%s" % (name, actual_exit, summary["status"]))
    if total == 0:
        print("SELFTEST no golden cases")
        return 2
    print("SELFTEST %d/%d passed" % (total - failures, total))
    return 0 if failures == 0 else 2


def main(argv):
    parser = argparse.ArgumentParser(description="Offline recomputation for the #88 Treadnaught presentation receipts")
    parser.add_argument("run_dir", nargs="?")
    parser.add_argument("--csv")
    parser.add_argument("--json")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return analyze_self_test()
    if not args.run_dir:
        parser.error("run_dir is required unless --self-test")
    summary, rows = analyze(args.run_dir)
    if args.csv:
        with open(args.csv, "w", newline="", encoding="utf-8") as handle:
            writer = csv.DictWriter(handle, fieldnames=["role", "cycle", "group", "check", "passed",
                                                        "declared", "observed"])
            writer.writeheader()
            for row in rows:
                writer.writerow(row)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(json.dumps({key: summary[key] for key in ("status", "cycles", "checks", "failed", "incomplete")},
                     ensure_ascii=False))
    for problem in summary.get("problems") or []:
        print(problem)
    return 0 if summary["status"] == "PASS_OFFLINE" else 1 if summary["status"] == "FAIL_NATIVE" else 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
