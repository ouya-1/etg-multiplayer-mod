#!/usr/bin/env python3
"""#84 蛇发女妖 Gorgun/Meduzi 表现收据的离线复算器（不启动游戏、不联网）。

输入：wrapper 输出目录，包含
    cycle-<n>/native/A/projectile-instance.json
    cycle-<n>/native/B/projectile-instance.json

做四件事：
  1) 校验收据公共头：schema/issue/case/instanceId/role/validated/status 与两份角色身份。
  2) 独立复算每个结论组：从 checks 里重算组通过，而不是照抄 conclusions[].passed。
  3) 跨端不变式：A 的玩家石化计时 > 0 时，B 的 ghost 平色必须出现石色窗口；
     A 的碎裂必须由真实弹丸窗口观测到（shatterPulses > 0 而 shatterObserved=false 判产品失败）。
  4) 输出 CSV 与 summary JSON；FAIL_NATIVE 与 INVALID(夹具/覆盖不足) 分开报。

用法：python tests/analyze_gorgun.py <wrapper-out-dir> [--csv path] [--json path]
退出码：0=PASS_OFFLINE，1=FAIL_NATIVE，2=INVALID。
"""

import argparse
import csv
import glob
import json
import os
import sys

ISSUE = 84
CASE = "boss-presentation/gorgun-normal"
INSTANCE = "boss-presentation-gorgun-normal"
GROUPS = ("objectExists", "screenVisible", "peersSync", "performance")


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


def recompute_groups(receipt, path, cycle, problems, rows, role):
    checks = receipt.get("checks") or []
    # 驱动侧把本组内的 unobserved 项也算作「组不通过」（RealPlayBossPresentationGorgun.cs:1531-1534）。
    # 复算必须用同一条判定，否则观测缺口会被读成产品失败。
    unobserved = receipt.get("unobservedItems") or []
    for conclusion in receipt.get("conclusions") or []:
        group = conclusion.get("group")
        if group not in GROUPS:
            problems.append("INVALID(group) %s cycle=%s group=%r" % (path, cycle, group))
            continue
        rows_in_group = [c for c in checks if c.get("group") == group]
        blocked = any(str(item).startswith(group + ":") for item in unobserved)
        recomputed = bool(rows_in_group) and all(c.get("passed") is True for c in rows_in_group) and not blocked
        declared = conclusion.get("passed")
        if declared is not recomputed:
            problems.append("FAIL_NATIVE(group-recompute) %s cycle=%s role=%s group=%s declared=%r recomputed=%r"
                            % (path, cycle, role, group, declared, recomputed))
        rows.append({"role": role, "cycle": cycle, "group": group, "check": "*group*",
                     "passed": recomputed, "declared": declared,
                     "observed": "%d checks unobserved=%d" % (len(rows_in_group), int(blocked)),
                     "receipt": os.path.relpath(path, path and os.path.dirname(os.path.dirname(os.path.dirname(path))) or ".").replace("\\", "/")})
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


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("native_out")
    parser.add_argument("--csv", default=None)
    parser.add_argument("--json", default=None)
    args = parser.parse_args(argv)

    root = os.path.abspath(args.native_out)
    cycles = sorted(glob.glob(os.path.join(root, "cycle-*")))
    summary = {"schema": 1, "issue": ISSUE, "testId": "boss-presentation/gorgun-normal",
               "nativeOut": root, "cycles": 0, "receipts": 0, "checks": 0,
               "failed": 0, "incomplete": 0, "status": "INVALID(no-receipts)", "problems": []}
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
            path = os.path.join(cycle_dir, role, "projectile-instance.json")
            if not os.path.isfile(path):
                # 旧 runner 布局把两端放在 <run>/native/<role>/；现役布局是直接 <run>/<role>/。
                legacy = os.path.join(cycle_dir, "native", role, "projectile-instance.json")
                path = legacy if os.path.isfile(legacy) else path
            if not os.path.isfile(path):
                problems.append("INVALID(missing-receipt) %s" % path)
                continue
            try:
                receipt = load(path)
            except Exception as error:  # noqa: BLE001 - concrete error is the evidence
                problems.append("INVALID(unreadable-receipt) %s %s" % (path, error))
                continue
            summary["receipts"] += 1
            check_header(receipt, role, cycle, path, problems)
            recompute_groups(receipt, path, cycle, problems, rows, role)
            summary["checks"] += len(receipt.get("checks") or [])
            status_of(receipt, problems, path, cycle, role)
            receipts[role] = receipt
        summary["cycles"] += 1
        if "A" not in receipts or "B" not in receipts:
            continue
        authority = receipts["A"]
        client = receipts["B"]
        stone = authority.get("stone") or {}
        ghost = client.get("ghost") or {}
        death = authority.get("death") or {}
        if stone.get("playerTimerFrames", 0) and not ghost.get("stoneFrames", 0):
            problems.append("FAIL_NATIVE(cross-peer-petrify) cycle=%s A.playerTimerFrames=%r B.ghost.stoneFrames=%r"
                            % (cycle, stone.get("playerTimerFrames"), ghost.get("stoneFrames")))
        if not bool((authority.get("binding") or {}).get("guidMatchesProduct", False)):
            problems.append("FAIL_NATIVE(guid-binding) cycle=%s guid=%r"
                            % (cycle, (authority.get("binding") or {}).get("enemyGuid")))
        if bool(death.get("shatterPulses", 0)) and not bool(death.get("shatterObserved", False)):
            problems.append("FAIL_NATIVE(corpse-shatter) cycle=%s pulses=%r burst=%r rigidbody=%r"
                            % (cycle, death.get("shatterPulses"), death.get("shatterBurstPlayed"),
                               death.get("shatterRigidbodyDisabled")))
        if not bool((authority.get("entry") or {}).get("introCompleted", False)):
            problems.append("FAIL_NATIVE(intro-incomplete) cycle=%s" % cycle)
        if not bool((client.get("replica") or {}).get("seen", False)):
            problems.append("FAIL_NATIVE(client-replica-missing) cycle=%s" % cycle)
        # #84 N3 跨端不变式：主机本体在战斗阶段实际播过的 dive/surface，客机副本也要在
        # **战斗阶段**播过。夹具两端各自只判本端集合，跨端只能在这里做。
        # 剪辑名一律从主机收据读（`crawl.diveClip`/`surfaceClip`），不写死字面量——
        # `MeduziUnderwaterBehavior` 的字段默认是 teleport_out/teleport_in，prefab 可覆盖。
        crawl = authority.get("crawl") or {}
        client_fight = set((client.get("replica") or {}).get("fightClips") or [])
        for key in ("diveClip", "surfaceClip"):
            clip = crawl.get(key)
            if not clip:
                problems.append("FAIL_NATIVE(cross-peer-clip-unbound) cycle=%s key=%s" % (cycle, key))
            elif clip not in client_fight:
                problems.append("FAIL_NATIVE(cross-peer-%s) cycle=%s host=%r clientFight=%r"
                                % (key, cycle, clip, sorted(client_fight)))
        # #84 N2「身体动画」跨端不变式：主机本体实际播过的**转圈**剪辑，客机副本也要播过。
        # 剪辑名从主机收据读（`spinClips`），不写死字面量——逻辑名与真实剪辑名不同
        # （`spin_start`→`spin_charge`、`spin_end`→`spin_out`，见
        # `docs/current/issue84-meduzi-spin-20261106.json`），写死会把资源改名当成产品缺陷。
        # 只比**转圈三个**：`idle_gun` 是恢复态，副本本来就有。
        spin_clips = (authority.get("audioMusic") or {}).get("spinClips") or []
        for clip in spin_clips:
            if clip == "idle_gun":
                continue
            if clip not in client_fight:
                problems.append("FAIL_NATIVE(cross-peer-spin-clip) cycle=%s host=%r clientFight=%r"
                                % (cycle, clip, sorted(client_fight)))
        # #84 N2「UV」跨端不变式：同一发尖叫弹的 `_TimeOffset` 必须逐位相同。
        # 原版的 offset 是 `Time.realtimeSinceStartup % (NumberFrames * TimePerFrame)`
        # （`decompiled/UVScrollTriggerableInitializer.cs:16-17`），两端时钟原点不同，
        # 所以只有**把主机的值发过去**才可能相等；相等即证明产品确实复述了它。
        # 没有共同弹号 = 缺证（UNOBSERVED），不判产品失败。
        uv_host = (authority.get("audioMusic") or {}).get("uvRows") or []
        uv_client = (client.get("audioMusic") or {}).get("uvRows") or []
        # 不能写成 `if uv_host or uv_client:` ——两侧都空时那样会**静默通过**，
        # 而「两侧都没有一行 Trigger 样本」恰恰是证据缺失，不是通过。所以恒判。
        def uv_values(rows):
            out = {}
            for row in rows:
                if row.get("forcedFrame") is None or abs(float(row["forcedFrame"]) + 1.0) > .001:
                    continue      # 只比 Trigger 之后：出生时那段 0 是 OnSpawned 的 Reset
                out.setdefault(int(row.get("netId", -1)), set()).add(float(row.get("offset", 0.0)))
            return out
        host_uv, client_uv = uv_values(uv_host), uv_values(uv_client)
        if not host_uv or not client_uv:
            problems.append("INVALID(cross-peer-uv-unbound) cycle=%s host=%d client=%d"
                            " (no Trigger-frame samples; UV not observed)"
                            % (cycle, len(host_uv), len(client_uv)))
        else:
            shared = sorted(set(host_uv) & set(client_uv))
            if not shared:
                problems.append("INVALID(cross-peer-uv-unbound) cycle=%s host=%d client=%d (no shared id)"
                                % (cycle, len(host_uv), len(client_uv)))
            else:
                mismatched = [key for key in shared if not (host_uv[key] & client_uv[key])]
                if mismatched:
                    problems.append("FAIL_NATIVE(cross-peer-uv) cycle=%s ids=%r host=%r client=%r"
                                    % (cycle, mismatched[:8],
                                       [sorted(host_uv[k]) for k in mismatched[:4]],
                                       [sorted(client_uv[k]) for k in mismatched[:4]]))
        # #84 N2「Scream2 电弧」：原版只在 `m_bulletsFromSafeDir == 4` 的那批弹上加
        # `BulletArcLightningController`（`decompiled/MeduziScream2.cs:43-47`），产品在
        # 客机侧用同一套 `Initialize` 重放。判据是**同一发弹**两端都得有电弧组件：
        # 主机有而客机没有 = 产品的电弧重放失效。
        #
        # 不判半径相等：两端的 `m_currentRadius` 各自按 `BraveTime.DeltaTime * velocity` 推进
        # （`BulletArcLightningController.cs:44-49`），不是同一时间基准上的量，比它会把
        # 「采样时刻不同」读成缺陷。这里只判存在性与几何下限（顶点已铺开、角度跨度为正）。
        arc_host = (authority.get("audioMusic") or {}).get("arcIds") or []
        arc_client = (client.get("audioMusic") or {}).get("arcIds") or []
        # id 用驱动侧发布的去重表，不用 `arcRows`：行表有 256 行上限，
        # 主机侧一次尖叫就有 4810 次采样，用行表会得到被截断的 id 集合。
        host_arc_ids = set(int(x) for x in arc_host)
        client_arc_ids = set(int(x) for x in arc_client)
        arc_client_rows = (client.get("audioMusic") or {}).get("arcRows") or []
        if not host_arc_ids:
            # 主机自己没产生电弧 = 这一窗没走到电弧那一段，是缺证不是产品失败。
            problems.append("INVALID(cross-peer-arc-unbound) cycle=%s host=0 client=%d"
                            " (authority produced no arc this window)" % (cycle, len(client_arc_ids)))
        else:
            missing = sorted(host_arc_ids - client_arc_ids)
            if missing:
                problems.append("FAIL_NATIVE(cross-peer-arc) cycle=%s ids=%r host=%d client=%d"
                                % (cycle, missing[:8], len(host_arc_ids), len(client_arc_ids)))
            else:
                flat = [row for row in arc_client_rows
                        if not (float(row.get("end", 0.0)) > float(row.get("start", 0.0)))]
                if flat:
                    problems.append("FAIL_NATIVE(cross-peer-arc-span) cycle=%s rows=%d (client arc has no angular span)"
                                    % (cycle, len(flat)))
    fail = sum(1 for problem in problems if problem.startswith("FAIL_NATIVE"))
    invalid = sum(1 for problem in problems if problem.startswith("INVALID"))
    summary["failed"] = fail
    summary["incomplete"] = invalid
    summary["problems"] = problems
    summary["status"] = "FAIL_NATIVE" if fail else "INVALID" if invalid else "PASS_OFFLINE"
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
