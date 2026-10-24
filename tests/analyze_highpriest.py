#!/usr/bin/env python3
"""#89 大祭司 High Priest 表现收据的离线复算器（不启动游戏、不联网）。

输入：wrapper 输出目录，包含
    cycle-<n>/native/A/projectile-instance.json
    cycle-<n>/native/B/projectile-instance.json

做四件事：
  1) 校验收据公共头：schema/issue/case/instanceId/role/validated/status 与两份角色身份。
  2) 独立复算每个结论组：从 checks 里重算组通过，而不是照抄 conclusions[].passed。
  3) 跨端不变式（票面三条各自独立，不合并成一条）：
     * 独立头部与项链：B 的 head/amulet spriteId 集合必须分别是对应 A 集合的子集（客机不得
       凭空出现 A 没见过的帧），且两个稳定 path 各自有 ≥2 个 spriteId（各自独立动画）。
     * Mergo 黑房：A 的 combatEnter / phaseExit / phaseEnter / clearRestore 必须是四个独立的
       帧且按时间递增；B 端必须观测到 dark 与 dark 复原，且 B 的复原晚于 B 的 dark。
     * 消失/返回：A 的 vanish/return 必须挂在攻击子状态下（states 全、introViolationFrames==0、
       introReplayedOnVanish==false），不得以重播入场卡充数。
  4) 输出 CSV 与 summary JSON；FAIL_NATIVE 与 INVALID(夹具/覆盖不足) 分开报。

用法：python tests/analyze_highpriest.py <wrapper-out-dir> [--csv path] [--json path]
      [--expect-observation Motion|Performance]
退出码：0=PASS_OFFLINE，1=FAIL_NATIVE，2=INVALID。
"""

import argparse
import csv
import glob
import json
import os
import sys

ISSUE = 89
CASE = "boss-presentation/high-priest-normal"
INSTANCE = "boss-presentation-highpriest"
GROUPS = ("objectExists", "screenVisible", "peersSync", "performance")
HEAD_PATH = "$etgm-high-priest/head/"
AMULET_PATH = "$etgm-high-priest/amulet/"
PRODUCT_GAP = "product-gap:client-boss-intro-gull-only"


def gate_unreached(receipt):
    """A Mergo-window criterion the original readiness gate never let start is a coverage gap."""
    items = receipt.get("unobservedItems") or []
    return any("mergo-gate-not-reached" in str(item) for item in items)


def check_write_read(receipt, path, cycle, role, problems):
    block = receipt.get("writeRead") or {}
    if not block:
        problems.append("INVALID(receipt-missing-writeRead) %s" % path)
        return
    keys = ["writeFrames", "readFrames", "writeChecks", "readChecks", "writeGroups", "readGroups"]
    missing = [key for key in keys if block.get(key) is None]
    if missing:
        problems.append("INVALID(writeRead-missing-counts) %s %s" % (path, ",".join(missing)))
        return
    mismatch = []
    for written, read in (("writeFrames", "readFrames"), ("writeChecks", "readChecks"),
                          ("writeGroups", "readGroups")):
        if block.get(written) != block.get(read):
            mismatch.append("%s=%r/%r" % (written, block.get(written), block.get(read)))
    if block.get("ok") is not True or mismatch or not block.get("writeChecks") or not block.get("writeGroups"):
        problems.append("FAIL_HARNESS(writeRead) cycle=%s role=%s ok=%r mismatch=%s"
                        % (cycle, role, block.get("ok"), ",".join(mismatch)))


def check_health_gate(receipt, cycle, role, problems):
    mergo = receipt.get("mergo") or {}
    thresholds = mergo.get("healthThresholds") or []
    if not thresholds or gate_unreached(receipt):
        return
    rows = mergo.get("gateRows") or []
    blocked = any("credits=0" in str((row or {}).get("gate", "")) for row in rows)
    if not blocked:
        return
    if (mergo.get("healthGateDamageCount") or 0) < 1 or (mergo.get("healthGateDamageTotal") or 0) <= 0:
        problems.append("FAIL_NATIVE(mergo-health-gate-not-advanced) cycle=%s role=%s thresholds=%d"
                        % (cycle, role, len(thresholds)))


def resolve_role_dir(root, role):
    """F-family canonical layout is direct <root>/<role>; the older runner layout is <root>/native/<role>."""
    direct = os.path.join(root, role)
    if os.path.isdir(direct):
        return direct
    nested = os.path.join(root, "native", role)
    if os.path.isdir(nested):
        return nested
    return direct


def load(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def check_header(receipt, role, cycle, path, problems):
    expected = {"schema": 1, "issue": ISSUE, "case": CASE, "instanceId": INSTANCE, "role": role}
    for key, value in expected.items():
        if receipt.get(key) != value:
            problems.append("INVALID(header) %s cycle=%s field=%s expected=%r actual=%r"
                            % (path, cycle, key, value, receipt.get(key)))
    if receipt.get("validated") is not True:
        problems.append("INVALID(not-validated) %s cycle=%s" % (path, cycle))
    if receipt.get("productAcceptance") is not False or receipt.get("issueClosureEligible") is not False:
        problems.append("INVALID(boundary) %s cycle=%s productAcceptance=%r issueClosureEligible=%r"
                        % (path, cycle, receipt.get("productAcceptance"), receipt.get("issueClosureEligible")))
    if receipt.get("fixtureHealth") != 100:
        problems.append("INVALID(fixture-health) %s cycle=%s fixtureHealth=%r"
                        % (path, cycle, receipt.get("fixtureHealth")))


def recompute_groups(receipt, path, cycle, problems, rows, role):
    checks = receipt.get("checks") or []
    for conclusion in receipt.get("conclusions") or []:
        group = conclusion.get("group")
        if group not in GROUPS:
            problems.append("INVALID(group) %s cycle=%s group=%r" % (path, cycle, group))
            continue
        rows_in_group = [c for c in checks if c.get("group") == group]
        recomputed = bool(rows_in_group) and all(c.get("passed") is True for c in rows_in_group)
        declared = conclusion.get("passed")
        if declared is not recomputed:
            problems.append("FAIL_NATIVE(group-recompute) %s cycle=%s role=%s group=%s declared=%r recomputed=%r"
                            % (path, cycle, role, group, declared, recomputed))
        rows.append({"role": role, "cycle": cycle, "group": group, "check": "*group*",
                     "passed": recomputed, "declared": declared,
                     "observed": "%d checks" % len(rows_in_group), "receipt": ""})
    for check in checks:
        rows.append({"role": role, "cycle": cycle, "group": check.get("group"), "check": check.get("name"),
                     "passed": check.get("passed") is True, "declared": check.get("passed"),
                     "observed": str(check.get("observed"))[:240], "receipt": ""})


def status_of(receipt, problems, path, cycle, role):
    status = receipt.get("status")
    if status == "FAIL_HARNESS" or receipt.get("harnessFailed") is True:
        problems.append("INVALID(harness) %s cycle=%s role=%s status=%s" % (path, cycle, role, status))
        return "INVALID"
    if status == "FAIL_PRODUCT":
        problems.append("FAIL_NATIVE(status) %s cycle=%s role=%s" % (path, cycle, role))
        return "FAIL"
    if status == "INCOMPLETE":
        problems.append("INVALID(incomplete-unobserved) %s cycle=%s role=%s unobserved=%r"
                        % (path, cycle, role, receipt.get("unobservedItems")))
        return "INVALID"
    if status != "PASS":
        problems.append("INVALID(status) %s cycle=%s role=%s status=%r" % (path, cycle, role, status))
        return "INVALID"
    return "PASS"


def as_int(value, fallback=-1):
    try:
        return int(value)
    except (TypeError, ValueError):
        return fallback


def as_set(values):
    result = set()
    for value in values or []:
        if isinstance(value, int):
            result.add(value)
    return result


def check_cross_peer(authority, client, cycle, problems, expect_observation):
    a_head = authority.get("head") or {}
    a_amulet = authority.get("amulet") or {}
    b_children = client.get("children") or {}
    b_head = b_children.get("head") or {}
    b_amulet = b_children.get("amulet") or {}
    mergo = authority.get("mergo") or {}
    darkness = authority.get("darkness") or {}
    death = authority.get("death") or {}
    replica = client.get("replica") or {}
    performance = authority.get("performance") or {}
    client_performance = client.get("performance") or {}

    # 1) independent head and amulet, recorded separately on both peers
    if not authority.get("head"):
        problems.append("FAIL_NATIVE(head-missing) cycle=%s" % cycle)
    if not authority.get("amulet"):
        problems.append("FAIL_NATIVE(amulet-missing) cycle=%s" % cycle)
    if a_head.get("present") is not True or a_amulet.get("present") is not True:
        problems.append("FAIL_NATIVE(head-amulet-present) cycle=%s head=%r amulet=%r"
                        % (cycle, a_head.get("present"), a_amulet.get("present")))
    if authority.get("checks") is not None:
        separate = [c for c in authority.get("checks") or []
                    if c.get("name") == "head and amulet are recorded as two independent sub-objects"]
        if not separate or separate[0].get("passed") is not True:
            problems.append("FAIL_NATIVE(head-amulet-not-separate) cycle=%s" % cycle)
    # 1b) the native shadow object exists on both peers (GameActor.CreateShadow runs after Awake, so a
    # spawn-time probe legitimately sees none; the receipts carry the late-resolved observation).
    a_shadow = (authority.get("binding") or {}).get("shadow")
    b_shadow = replica.get("shadow")
    b_actor_seen = replica.get("actorSeen")
    if a_shadow is not True:
        problems.append("FAIL_NATIVE(authority-shadow-missing) cycle=%s shadow=%r" % (cycle, a_shadow))
    if b_actor_seen is not True:
        problems.append("FAIL_NATIVE(client-replica-actor-missing) cycle=%s actorSeen=%r" % (cycle, b_actor_seen))
    elif b_shadow is not True:
        problems.append("FAIL_NATIVE(client-shadow-missing) cycle=%s shadow=%r" % (cycle, b_shadow))

    stable = b_children.get("pathsSeen") or []
    if HEAD_PATH not in stable or AMULET_PATH not in stable:
        problems.append("FAIL_NATIVE(client-stable-paths) cycle=%s paths=%r" % (cycle, stable))
    if b_children.get("headPath") != HEAD_PATH or b_children.get("amuletPath") != AMULET_PATH:
        problems.append("INVALID(stable-path-contract) cycle=%s headPath=%r amuletPath=%r"
                        % (cycle, b_children.get("headPath"), b_children.get("amuletPath")))
    a_head_ids = as_set(a_head.get("spriteIds"))
    a_amulet_ids = as_set(a_amulet.get("spriteIds"))
    b_head_ids = as_set(b_head.get("spriteIds"))
    b_amulet_ids = as_set(b_amulet.get("spriteIds"))
    if not a_head_ids or not a_amulet_ids:
        problems.append("INVALID(auth-head-frames) cycle=%s head=%d amulet=%d"
                        % (cycle, len(a_head_ids), len(a_amulet_ids)))
    if len(b_head_ids) < 2:
        problems.append("FAIL_NATIVE(client-head-animation) cycle=%s headSpriteIds=%r"
                        % (cycle, sorted(b_head_ids)))
    if len(b_amulet_ids) < 2:
        problems.append("FAIL_NATIVE(client-amulet-animation) cycle=%s amuletSpriteIds=%r"
                        % (cycle, sorted(b_amulet_ids)))
    if a_head_ids and not b_head_ids.issubset(a_head_ids):
        problems.append("FAIL_NATIVE(client-head-invented-frames) cycle=%s b=%r a=%r"
                        % (cycle, sorted(b_head_ids - a_head_ids), sorted(a_head_ids)))
    if a_amulet_ids and not b_amulet_ids.issubset(a_amulet_ids):
        problems.append("FAIL_NATIVE(client-amulet-invented-frames) cycle=%s b=%r a=%r"
                        % (cycle, sorted(b_amulet_ids - a_amulet_ids), sorted(a_amulet_ids)))

    # 2) Mergo black room: three moments recorded separately, never merged
    combat_enter = as_int(darkness.get("combatEnterFrame"))
    phase_exit = as_int(darkness.get("phaseExitFrame"))
    phase_enter = as_int(darkness.get("phaseEnterFrame"))
    clear_restore = as_int(darkness.get("clearRestoreFrame"))
    pre_death_end = as_int(darkness.get("preDeathEndFrame"))
    death_frame = as_int(death.get("deathFrame"))
    cleared_frame = as_int(death.get("roomClearedFrame"))
    if darkness.get("hookInstalled") is not True:
        problems.append("INVALID(darkness-hook) cycle=%s" % cycle)
    if darkness.get("darkSeen") is not True:
        problems.append("FAIL_NATIVE(darkness-never-seen) cycle=%s" % cycle)
    if min(combat_enter, phase_exit, phase_enter, clear_restore) < 0:
        problems.append("FAIL_NATIVE(darkness-moments-missing) cycle=%s combatEnter=%r phaseExit=%r phaseEnter=%r clearRestore=%r"
                        % (cycle, combat_enter, phase_exit, phase_enter, clear_restore))
    else:
        if not (combat_enter < phase_exit < phase_enter < clear_restore):
            problems.append("FAIL_NATIVE(darkness-moment-order) cycle=%s combatEnter=%r phaseExit=%r phaseEnter=%r clearRestore=%r"
                            % (cycle, combat_enter, phase_exit, phase_enter, clear_restore))
        if len({combat_enter, phase_exit, phase_enter, clear_restore}) != 4:
            problems.append("FAIL_NATIVE(darkness-moments-merged) cycle=%s frames=%r"
                            % (cycle, [combat_enter, phase_exit, phase_enter, clear_restore]))
    calls = darkness.get("callRows") or []
    kinds = [row.get("kind") for row in calls if isinstance(row, dict)]
    if "become" not in kinds or "end" not in kinds:
        problems.append("FAIL_NATIVE(darkness-calls) cycle=%s kinds=%r" % (cycle, kinds))
    if death.get("viaHealthHaver") is not True:
        problems.append("FAIL_NATIVE(death-path) cycle=%s" % cycle)
    if death_frame < 0 or cleared_frame < 0:
        problems.append("FAIL_NATIVE(death-clear) cycle=%s death=%r roomCleared=%r"
                        % (cycle, death_frame, cleared_frame))
    elif cleared_frame < death_frame:
        problems.append("FAIL_NATIVE(clear-before-death) cycle=%s death=%r roomCleared=%r"
                        % (cycle, death_frame, cleared_frame))
    if pre_death_end >= 0 and death_frame >= 0 and pre_death_end < death_frame:
        problems.append("FAIL_NATIVE(predeath-order) cycle=%s death=%r preDeathEnd=%r"
                        % (cycle, death_frame, pre_death_end))
    if pre_death_end < 0:
        problems.append("FAIL_NATIVE(predeath-dark-end) cycle=%s explicit=%r"
                        % (cycle, darkness.get("preDeathExplicitDispatch")))
    if replica.get("darkSeen") is not True:
        problems.append("FAIL_NATIVE(client-dark-missing) cycle=%s" % cycle)
    if replica.get("darkCleared") is not True:
        problems.append("FAIL_NATIVE(client-dark-restore-missing) cycle=%s clearFrame=%r"
                        % (cycle, replica.get("clearFrame")))
    replica_dark = as_int(replica.get("darkFrame"))
    replica_clear = as_int(replica.get("clearFrame"))
    if replica_dark >= 0 and replica_clear >= 0 and replica_clear <= replica_dark:
        problems.append("FAIL_NATIVE(client-dark-order) cycle=%s dark=%r clear=%r"
                        % (cycle, replica_dark, replica_clear))

    # 3) vanish/return are attack sub-states; no entrance card was replayed
    states = set(mergo.get("statesSeen") or [])
    for required in ("OutAnim", "Fading", "Firing", "Unfading", "InAnim"):
        if required not in states:
            problems.append("FAIL_NATIVE(mergo-state) cycle=%s missing=%s states=%r"
                            % (cycle, required, sorted(states)))
    if as_int(mergo.get("introViolationFrames")) != 0 or mergo.get("introReplayedOnVanish") is not False:
        problems.append("FAIL_NATIVE(intro-replayed-on-vanish) cycle=%s violationFrames=%r replayed=%r"
                        % (cycle, mergo.get("introViolationFrames"), mergo.get("introReplayedOnVanish")))
    if mergo.get("attackSubState") is not True:
        problems.append("FAIL_NATIVE(attack-sub-state) cycle=%s" % cycle)
    if as_int(mergo.get("renderersOffFrame")) < 0 or as_int(mergo.get("renderersOnFrame")) < 0:
        problems.append("FAIL_NATIVE(vanish-return-frames) cycle=%s off=%r on=%r"
                        % (cycle, mergo.get("renderersOffFrame"), mergo.get("renderersOnFrame")))
    if as_int(mergo.get("attackStarts")) < 2:
        problems.append("FAIL_NATIVE(mergo-attacks) cycle=%s starts=%r" % (cycle, mergo.get("attackStarts")))

    # 4) measurement identity (the #84 lesson: a Performance window must never be recorded as Motion)
    measurement_a = str(authority.get("measurement") or "-").lower()
    measurement_b = str(client.get("measurement") or "-").lower()
    if measurement_a != measurement_b:
        problems.append("FAIL_NATIVE(measurement-mismatch) cycle=%s A=%r B=%r"
                        % (cycle, measurement_a, measurement_b))
    if measurement_a not in ("motion", "performance"):
        problems.append("INVALID(measurement-value) cycle=%s measurement=%r" % (cycle, measurement_a))
    if expect_observation and measurement_a != expect_observation.lower():
        problems.append("FAIL_NATIVE(measurement-not-forwarded) cycle=%s expected=%r actual=%r"
                        % (cycle, expect_observation, measurement_a))

    # 5) declared coverage boundary: the client intro gap is present on both receipts and never passed
    for role, receipt in (("A", authority), ("B", client)):
        gaps = receipt.get("productGapCandidates") or []
        if PRODUCT_GAP not in gaps:
            problems.append("INVALID(product-gap-listing) cycle=%s role=%s gaps=%r" % (cycle, role, gaps))
        uncovered = " ".join(str(item) for item in (receipt.get("uncoveredItems") or []))
        if PRODUCT_GAP not in uncovered:
            problems.append("INVALID(product-gap-uncovered) cycle=%s role=%s" % (cycle, role))
    if not bool(authority.get("uncovered")):
        problems.append("INVALID(uncovered-not-declared) cycle=%s" % cycle)

    # 6) performance shape only (no threshold)
    if as_int(performance.get("frames")) < 100 or as_int(client_performance.get("frames")) < 100:
        problems.append("INVALID(performance-samples) cycle=%s A=%r B=%r"
                        % (cycle, performance.get("frames"), client_performance.get("frames")))
    if not bool(replica.get("seen")):
        problems.append("FAIL_NATIVE(client-replica-missing) cycle=%s" % cycle)
    if not bool((authority.get("entry") or {}).get("introCompleted")):
        problems.append("FAIL_NATIVE(intro-incomplete) cycle=%s" % cycle)


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("native_out")
    parser.add_argument("--csv", default=None)
    parser.add_argument("--json", default=None)
    parser.add_argument("--expect-observation", default=None,
                        choices=["Motion", "Performance", "motion", "performance"])
    args = parser.parse_args(argv)

    root = os.path.abspath(args.native_out)
    cycles = sorted(glob.glob(os.path.join(root, "cycle-*")))
    if os.path.isdir(root) and not cycles:
        # A direct (single) run root carries the role directories itself.
        if os.path.isdir(resolve_role_dir(root, "A")) or os.path.isdir(resolve_role_dir(root, "B")):
            cycles = [root]
    summary = {"schema": 1, "issue": ISSUE, "testId": CASE,
               "nativeOut": root, "cycles": 0, "receipts": 0, "checks": 0,
               "failed": 0, "incomplete": 0, "uncovered": 0,
               "status": "INVALID(no-receipts)", "problems": []}
    rows = []
    problems = []
    if not os.path.isdir(root) or not cycles:
        print("INVALID no cycle-* directories under %s" % root)
        return 2
    for cycle_dir in cycles:
        cycle_name = os.path.basename(cycle_dir)
        cycle = int(cycle_name[len("cycle-"):]) if cycle_name[len("cycle-"):].isdigit() else 0
        receipts = {}
        for role in ("A", "B"):
            path = os.path.join(resolve_role_dir(cycle_dir, role), "projectile-instance.json")
            if not os.path.isfile(path):
                problems.append("INVALID(missing-receipt) %s" % path)
                continue
            try:
                receipt = load(path)
            except Exception as error:  # noqa: BLE001 - the concrete error is the evidence
                problems.append("INVALID(unreadable-receipt) %s %s" % (path, error))
                continue
            summary["receipts"] += 1
            if gate_unreached(receipt):
                problems.append("UNCOVERED(fixture:mergo-gate-not-reached) cycle=%s role=%s" % (cycle, role))
                summary["uncovered"] += 1
                continue
            check_write_read(receipt, path, cycle, role, problems)
            check_health_gate(receipt, cycle, role, problems)
            check_header(receipt, role, cycle, path, problems)
            recompute_groups(receipt, path, cycle, problems, rows, role)
            summary["checks"] += len(receipt.get("checks") or [])
            status_of(receipt, problems, path, cycle, role)
            receipts[role] = receipt
        summary["cycles"] += 1
        if "A" not in receipts or "B" not in receipts:
            continue
        check_cross_peer(receipts["A"], receipts["B"], cycle, problems, args.expect_observation)
    fail = sum(1 for problem in problems if problem.startswith("FAIL_NATIVE"))
    invalid = sum(1 for problem in problems if problem.startswith("INVALID"))
    summary["failed"] = fail
    summary["incomplete"] = invalid
    summary["problems"] = problems
    summary["status"] = ("FAIL_NATIVE" if fail else "INVALID" if invalid
                        else "INCOMPLETE_FIXTURE" if summary["uncovered"] else "PASS_OFFLINE")
    if args.csv:
        with open(args.csv, "w", newline="", encoding="utf-8") as handle:
            writer = csv.DictWriter(handle, fieldnames=["role", "cycle", "group", "check", "passed",
                                                        "declared", "observed", "receipt"])
            writer.writeheader()
            for row in rows:
                writer.writerow(row)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(json.dumps({key: summary[key] for key in ("status", "cycles", "receipts", "checks", "failed", "incomplete")},
                     ensure_ascii=False))
    for problem in problems:
        print(problem)
    return 0 if summary["status"] == "PASS_OFFLINE" else 1 if summary["status"] == "FAIL_NATIVE" else 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
