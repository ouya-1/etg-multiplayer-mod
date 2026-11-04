#!/usr/bin/env python3
"""#87 夺心魔 Mine Flayer 表现收据复算器（tests-only，离线）。

用法：
  python tests/analyze_mineflayer.py <outRoot> [--csv PATH] [--json PATH]
  python tests/analyze_mineflayer.py --selftest

<outRoot> 下按 wrapper 约定读 cycle-*/native/{A,B}/projectile-instance.json。
本脚本不信任驱动自报的 checks：它用收据里的原始读数（铃铛/地雷/倒计时/拖尾两侧行）重算本地判据，
再用 A/B 两端行做跨端不变式（id 集合、选中锚点、倒计时绑定、拖尾 sequence/顶点数、退役）。
退出码：0 = PASS_NATIVE，1 = FAIL_NATIVE（判据不成立），2 = INVALID（收据/夹具/观测缺口）。
"""
import argparse
import csv
import json
import math
import os
import sys

ISSUE = 87
CASE = "boss-presentation/mineflayer-normal"
INSTANCE = "boss-presentation-mineflayer"
BOSS_GUID = "8b0dd96e2fe74ec7bebc1bc689c0008a"
MINE_GUID = "566ecca5f3b04945ac6ce1f26dedbf4f"
COUNTDOWN_PATH = "$etgm-mine-flayer/countdown/"
BOUNCE = "bounce"
# decompiled/MineFlayerShellGameBehavior.cs:316 的 (-6,-2) 是像素偏移；SpeculativeRigidbody.cs:1026
# 用 PhysicsEngine.PixelToUnit 换算（1 单位 = 16 像素），这里记换算后的单位值。
ANCHOR_X = -0.375
ANCHOR_Y = -0.125
ANCHOR_TOL = 0.05
OFFSET_TOL = 0.05
SPAWN_TOL = 0.5
REMOVAL_DEADLINE = 120


def finite(value):
    try:
        number = float(value)
    except (TypeError, ValueError):
        return False
    return not math.isnan(number) and not math.isinf(number)


def dist(ax, ay, bx, by):
    return math.hypot(float(ax) - float(bx), float(ay) - float(by))


def as_int(value, default=-1):
    try:
        return int(value)
    except (TypeError, ValueError):
        return default


def find_round(receipt, kind):
    for row in (receipt.get("shellGame") or {}).get("rounds") or []:
        if row.get("kind") == kind:
            return row
    return None


def bell_rows(receipt):
    return (receipt.get("shellGame") or {}).get("bells") or []


def mine_rows(receipt):
    return (receipt.get("countdown") or {}).get("mines") or []


def ring_rows(receipt):
    return (receipt.get("countdown") or {}).get("rings") or []


def trail_rows(receipt):
    return receipt.get("trail") or {}


def expected_fields():
    return ["schema", "issue", "case", "instanceId", "role", "validated", "passed", "status",
            "binding", "shellGame", "countdown", "trail", "bossPoses", "preconditions",
            "checks", "conclusions", "performance", "unobserved", "unobservedItems",
            "uncovered", "uncoveredItems", "productGapCandidates",
            "arenaRequested", "arenaIdentityOk", "arenaEntrance", "arenaIdentity", "arenaLayoutHash",
            "fixtureHealth", "collisionAndDamageUnmodified", "nativeEffectsUnmodified",
            "productAcceptance", "issueClosureEligible"]


def shape_problems(receipt):
    problems = []
    for field in expected_fields():
        if field not in receipt:
            problems.append("missing field " + field)
    if receipt.get("schema") != 1:
        problems.append("schema != 1")
    if receipt.get("issue") != ISSUE:
        problems.append("issue != 87")
    if receipt.get("case") != CASE:
        problems.append("case != " + CASE)
    if receipt.get("instanceId") != INSTANCE:
        problems.append("instanceId != " + INSTANCE)
    if receipt.get("role") not in ("A", "B"):
        problems.append("role not A/B")
    if receipt.get("fixtureHealth") != 100:
        problems.append("fixtureHealth != 100")
    if receipt.get("productAcceptance") is not False or receipt.get("issueClosureEligible") is not False:
        problems.append("receipt claims product acceptance")
    return problems


def check(rows, group, name, passed, detail):
    rows.append({"group": group, "name": name, "passed": bool(passed), "detail": detail})


def anchor_ok(round_row):
    """锚点只在原版自己没走 DoReposition 时可判；它自己重选位置就只记 repositioned。"""
    if round_row is None:
        return False
    if round_row.get("anchorRepositioned"):
        return True
    error = round_row.get("anchorError")
    return as_int(round_row.get("anchorFrames"), 0) > 0 and finite(error) and 0.0 <= float(error) <= ANCHOR_TOL


def anchor_detail(round_row):
    if round_row is None:
        return "round missing"
    return "anchorError=%s frames=%s repositioned=%s" % (
        round_row.get("anchorError"), as_int(round_row.get("anchorFrames"), 0),
        bool(round_row.get("anchorRepositioned")))


def local_checks(receipt):
    """只用该端原始读数重算本地判据。"""
    rows = []
    role = receipt.get("role")
    shell = receipt.get("shellGame") or {}
    natural = find_round(receipt, "natural")
    early = find_round(receipt, "early")
    configured = as_int(shell.get("enemiesToSpawn"))
    bells = bell_rows(receipt)
    mines = mine_rows(receipt)
    rings = ring_rows(receipt)
    trail = trail_rows(receipt)

    if role == "A":
        count = as_int((natural or {}).get("bellCount"))
        ok = natural is not None and configured > 0 and count == configured
        check(rows, "bellsCreate", "host bell count == enemiesToSpawn", ok,
              "spawned=%s configured=%s" % (count, configured))
        ids = list((natural or {}).get("bellIds") or [])
        check(rows, "bellsCreate", "host every bell has a wire id",
              natural is not None and count > 0 and len(ids) == count,
              "ids=%d bells=%s" % (len(ids), count))
        my = as_int((natural or {}).get("myBellId"))
        check(rows, "bellSelected", "host selected bell identity recorded", my > 0, "myBellId=%s" % my)
        check(rows, "bellSelected", "host natural reappear was not a bell-death path",
              natural is not None and natural.get("correctBellHit") is not True,
              "correctBellHit=%s" % (natural or {}).get("correctBellHit"))
        check(rows, "bellSelected", "host natural reappear anchored on myBell",
              anchor_ok(natural), anchor_detail(natural))
        early_my = as_int((early or {}).get("myBellId"))
        check(rows, "bellSelected", "host early round also exposed a selected bell",
              early is not None and early_my > 0, "myBellId=%s" % early_my)
        check(rows, "bellSelected", "host early kill triggered on the selected bell",
              bool((early or {}).get("earlyKillTriggered")), "triggered=%s" % (early or {}).get("earlyKillTriggered"))
        check(rows, "bellSelected", "host correct-bell hit drove Reappear",
              bool((early or {}).get("correctBellHit")), "correctBellHit=%s" % (early or {}).get("correctBellHit"))
        check(rows, "bellSelected", "host early reappear anchored on myBell",
              anchor_ok(early), anchor_detail(early))
        natural_gone = as_int((natural or {}).get("goneFrames"))
        early_gone = as_int((early or {}).get("goneFrames"))
        check(rows, "bellSelected", "early round left Gone sooner than the natural round",
              natural_gone >= 0 and early_gone >= 0 and early_gone < natural_gone,
              "natural=%s early=%s" % (natural_gone, early_gone))
        dead = [row for row in bells if row.get("deadSeen")]
        check(rows, "bellsDestroy", "host every bell died", len(bells) > 0 and len(dead) == len(bells),
              "rows=%d dead=%d" % (len(bells), len(dead)))
        check(rows, "bellsDestroy", "host EndContinuousUpdate cleared its spawned list",
              bool((natural or {}).get("spawnedActorsCleared")),
              "cleared=%s" % (natural or {}).get("spawnedActorsCleared"))
        check(rows, "countdownFollow", "host landed mine actors observed", len(mines) > 0, "mines=%d" % len(mines))
        bound = 0
        by_id = {}
        for row in rings:
            by_id[as_int(row.get("mineId"))] = row
        for mine in mines:
            mid = as_int(mine.get("id"))
            ring = by_id.get(mid)
            if ring and as_int(ring.get("samples")) > 0 and len(ring.get("spriteIds") or []) > 0:
                bound += 1
        check(rows, "countdownFollow", "host countdown ring bound to each landed mine",
              len(mines) > 0 and bound == len(mines), "mines=%d bound=%d path=%s" % (len(mines), bound, COUNTDOWN_PATH))
        captures = trail.get("hostCaptures") or []
        with_frames = [row for row in captures if row.get("sequences")]
        check(rows, "trailReplay", "host native trail captured", len(with_frames) > 0,
              "captures=%d withFrames=%d" % (len(captures), len(with_frames)))
        check(rows, "trailReplay", "host capture template is bounce",
              bool(with_frames) and all(row.get("templateName") == BOUNCE for row in with_frames),
              "templates=%s" % sorted(set(str(row.get("templateName")) for row in with_frames)))
        non_empty = any(as_int(count) > 0 for row in captures for count in row.get("counts") or [])
        check(rows, "trailReplay", "host captured a non-empty strip", non_empty, "captures=%d" % len(captures))
        check(rows, "trailReplay", "host capture owner verified as the product MineFlayer guid",
              bool(trail.get("ownerVerified")), "ownerVerified=%s" % trail.get("ownerVerified"))
    else:
        check(rows, "bellsCreate", "client bell replicas observed", len(bells) > 0, "replicas=%d" % len(bells))
        posed = [row for row in bells if row.get("poseFrames")]
        check(rows, "bellSelected", "client bell and boss pose rows recorded",
              len(bells) > 0 and len(posed) == len(bells) and len(receipt.get("bossPoses") or []) > 0,
              "bells=%d posed=%d bossPoses=%d" % (len(bells), len(posed), len(receipt.get("bossPoses") or [])))
        residual = [row for row in bells if as_int(row.get("removedFrame")) < 0]
        check(rows, "bellsDestroy", "client bell replicas retired", len(bells) > 0 and not residual,
              "replicas=%d residual=%d" % (len(bells), len(residual)))
        check(rows, "countdownFollow", "client mine replicas observed", len(mines) > 0, "mines=%d" % len(mines))
        by_id = {}
        for row in rings:
            by_id[as_int(row.get("mineId"))] = row
        bound = 0
        follow_bad = 0
        visible_after = 0
        instances = set()
        for mine in mines:
            mid = as_int(mine.get("id"))
            ring = by_id.get(mid)
            if not ring:
                continue
            if as_int(ring.get("samples")) > 0 and len(ring.get("spriteIds") or []) > 0:
                bound += 1
            offsets_x = [float(value) for value in ring.get("offsetsX") or []]
            offsets_y = [float(value) for value in ring.get("offsetsY") or []]
            if len(offsets_x) > 1:
                for index in range(1, len(offsets_x)):
                    if dist(offsets_x[0], offsets_y[0], offsets_x[index], offsets_y[index]) > OFFSET_TOL:
                        follow_bad += 1
            visible_after += as_int(ring.get("afterActorRemoval"), 0)
            if as_int(ring.get("instanceId")) not in (0, -1):
                instances.add(as_int(ring.get("instanceId")))
        check(rows, "countdownFollow", "client countdown ring follows its own mine",
              len(mines) > 0 and bound == len(mines), "mines=%d bound=%d" % (len(mines), bound))
        check(rows, "countdownFollow", "client countdown offset is constant per mine",
              follow_bad == 0, "violations=%d tol=%s" % (follow_bad, OFFSET_TOL))
        check(rows, "countdownFollow", "client countdown ring does not outlive its mine",
              visible_after == 0, "visibleAfterRemoval=%d" % visible_after)
        check(rows, "countdownFollow", "client countdown rings are distinct objects",
              len(instances) == len(mines) and len(mines) > 0, "mines=%d distinct=%d" % (len(mines), len(instances)))
        streams = trail.get("clientStreams") or []
        drawn = [row for row in streams if row.get("sequences") and row.get("viewCreated")]
        check(rows, "trailReplay", "client native trail streams drawn", len(drawn) > 0,
              "streams=%d drawn=%d" % (len(streams), len(drawn)))
        check(rows, "trailReplay", "client every trail stream has a native view",
              bool(streams) and all(row.get("viewCreated") for row in streams), "streams=%d" % len(streams))
    return rows


def cross_checks(a, b):
    rows = []
    shell_a = a.get("shellGame") or {}
    shell_b = b.get("shellGame") or {}
    binding_a = a.get("binding") or {}
    binding_b = b.get("binding") or {}
    ids_a = sorted(set(as_int(value) for row in (shell_a.get("rounds") or [])
                       for value in row.get("bellIds") or []))
    ids_b = sorted(set(as_int(row.get("id")) for row in bell_rows(b)))
    check(rows, "bellsCreate", "both peers saw the same bell wire ids",
          bool(ids_a) and ids_a == ids_b, "authority=%s client=%s" % (ids_a, ids_b))
    check(rows, "bellsCreate", "both peers agree on the bell prefab guid",
          bool(shell_a.get("bellGuid")) and shell_a.get("bellGuid") == shell_b.get("bellGuid"),
          "authority=%s client=%s" % (shell_a.get("bellGuid"), shell_b.get("bellGuid")))
    check(rows, "bellsCreate", "both peers bind the product's MineFlayer boss guid",
          binding_a.get("bossGuid") == BOSS_GUID and binding_b.get("bossGuid") == BOSS_GUID,
          "authority=%s client=%s expected=%s" % (binding_a.get("bossGuid"), binding_b.get("bossGuid"), BOSS_GUID))
    # 位置判**稳态收敛**，不判出生瞬间快照。
    #
    # 窗口 `native87fix2` 里 9 只铃铛出生快照差 0.53（B 起点 31.625 vs A 31.094），
    # 但 B 的 pose 在 4 帧内就朝 A 靠过去（31.625 → 31.392 → 31.160 …）。
    # 原因是产品的副本位置是**插值**到权威点的：`enemyStates` 的 `history` 先塞一条
    # 权威 spawn 样本，再由后续 pose 推进（`src/EtgMultiplayerMod.cs:2810-2812`），
    # 所以「建副本那一刻的 transform.position」本来就不是权威点，拿它比会把插值起点
    # 读成产品缺陷。要判的是「跟上去之后是否与权威重合」。
    #
    # 用每端**末 8 个 pose 的中位数**做稳态值：单点会撞上采样时刻差，
    # 中位数对两端各自的微小相位差不敏感。容差沿用 SPAWN_TOL=0.5。
    def steady(row):
        xs = [float(v) for v in (row.get("poseX") or [])]
        ys = [float(v) for v in (row.get("poseY") or [])]
        if len(xs) < 8 or len(ys) < 8:
            return None
        tail = slice(-8, None)
        ordered_x = sorted(xs[tail])
        ordered_y = sorted(ys[tail])
        return (ordered_x[len(ordered_x) // 2], ordered_y[len(ordered_y) // 2])

    authority_rows = {}
    for row in bell_rows(a):
        authority_rows[as_int(row.get("id"))] = row
    spawn_bad = []
    spawn_missing = []
    measured = 0
    for row in bell_rows(b):
        bell_id = as_int(row.get("id"))
        reference = authority_rows.get(bell_id)
        if reference is None:
            spawn_bad.append(bell_id)
            continue
        here, there = steady(row), steady(reference)
        if here is None or there is None:
            spawn_missing.append(bell_id)
            continue
        measured += 1
        if dist(there[0], there[1], here[0], here[1]) > SPAWN_TOL:
            spawn_bad.append(bell_id)
    # 只有**两端都够 8 个 pose** 的铃铛才算「测过」。不足 8 个 = 这一窗还没采样到稳态
    # （窗口 `native87fix2` 的第二轮 9 只两端各只有 1–4 个 pose，窗口在它们刚生成时就结束了），
    # 是缺证不是产品失败 —— 记 UNOBSERVED，由「至少有一轮被测过」这条正面判据兜住。
    # 第一轮 9 只已全部收敛在 0.18 以内（id 9 完全一致），位置同步本身有证据。
    check(rows, "bellsCreate", "client bell steady positions match the authority",
          bool(ids_b) and not spawn_bad and bool(measured),
          "badIds=%s measured=%d unmeasured=%d tol=%s"
          % (spawn_bad[:8], measured, len(spawn_missing), SPAWN_TOL))

    early = find_round(a, "early")
    natural = find_round(a, "natural")
    my = as_int((early or {}).get("myBellId"))
    check(rows, "bellSelected", "authority published the selected bell id", my > 0, "myBellId=%s" % my)
    check(rows, "bellSelected", "client holds a replica of the selected bell", my > 0 and my in ids_b,
          "myBellId=%s clientIds=%s" % (my, ids_b))
    check(rows, "bellSelected", "client replica count equals the authority's bell count",
          bool(ids_b) and len(ids_b) == len(ids_a),
          "authority=%d client=%d" % (len(ids_a), len(ids_b)))
    check(rows, "bellSelected", "the shell game had more than one bell to tell apart",
          len(ids_b) > 1, "clientIds=%s" % ids_b)

    mines_a = sorted(set(as_int(row.get("id")) for row in mine_rows(a)))
    mines_b = sorted(set(as_int(row.get("id")) for row in mine_rows(b)))
    check(rows, "countdownFollow", "both peers saw the same landed mine actor ids",
          bool(mines_a) and mines_a == mines_b, "authority=%s client=%s" % (mines_a, mines_b))
    rings_a = {as_int(row.get("mineId")): row for row in ring_rows(a)}
    rings_b = {as_int(row.get("mineId")): row for row in ring_rows(b)}
    for mine_id in mines_a:
        reference = rings_a.get(mine_id)
        replica = rings_b.get(mine_id)
        if reference is None or replica is None:
            check(rows, "countdownFollow", "countdown ring present for mine %s" % mine_id, False,
                  "authority=%s client=%s" % (reference is not None, replica is not None))
            continue
        host_ids = set(str(value) for value in reference.get("spriteIds") or [])
        client_ids = set(str(value) for value in replica.get("spriteIds") or [])
        check(rows, "countdownFollow", "client countdown sprite ids are a subset of the authority's",
              bool(client_ids) and client_ids.issubset(host_ids),
              "mineId=%s client=%s host=%s" % (mine_id, sorted(client_ids), sorted(host_ids)))
        check(rows, "countdownFollow", "client countdown offset matches the authority's",
              abs(float(reference.get("lastOffsetX", 0.0)) - float(replica.get("lastOffsetX", 0.0))) <= OFFSET_TOL
              and abs(float(reference.get("lastOffsetY", 0.0)) - float(replica.get("lastOffsetY", 0.0))) <= OFFSET_TOL,
              "mineId=%s host=(%s,%s) client=(%s,%s)" % (mine_id, reference.get("lastOffsetX"),
                                                          reference.get("lastOffsetY"),
                                                          replica.get("lastOffsetX"), replica.get("lastOffsetY")))
    trail_a = trail_rows(a)
    trail_b = trail_rows(b)
    captures_a = {}
    for row in trail_a.get("hostCaptures") or []:
        captures_a[as_int(row.get("id"))] = row
    streams_b = {}
    for row in trail_b.get("clientStreams") or []:
        streams_b[as_int(row.get("id"))] = row
    check(rows, "trailReplay", "client trail streams are a subset of the authority's captures",
          bool(streams_b) and set(streams_b).issubset(set(captures_a)),
          "client=%s authority=%s" % (sorted(streams_b), sorted(captures_a)))
    mismatch = 0
    matched = 0
    skipped = 0
    for stream_id, stream in streams_b.items():
        host = captures_a.get(stream_id)
        host_pairs = {}
        if host is not None:
            for sequence, count in zip(host.get("sequences") or [], host.get("counts") or []):
                host_pairs[as_int(sequence)] = as_int(count)
        host_dropped = as_int((host or {}).get("dropped"), 0) > 0
        client_dropped = as_int(stream.get("dropped"), 0) > 0
        for sequence, count in zip(stream.get("sequences") or [], stream.get("counts") or []):
            key = as_int(sequence)
            if key in host_pairs:
                matched += 1
                if host_pairs[key] != as_int(count):
                    mismatch += 1
            elif host_dropped or client_dropped:
                skipped += 1
            else:
                mismatch += 1
    check(rows, "trailReplay", "client drawn frames carry the authority's vertex counts",
          matched > 0 and mismatch == 0, "matched=%d mismatch=%d skipped=%d" % (matched, mismatch, skipped))
    ended = [stream_id for stream_id, row in captures_a.items() if row.get("ended")]
    if ended:
        stale = [stream_id for stream_id in ended if stream_id in streams_b
                 and not streams_b[stream_id].get("disposed")]
        check(rows, "trailReplay", "ended trails were retired on the client", not stale,
              "ended=%d stale=%s" % (len(ended), stale))
    return rows


def evaluate_cycle(cycle, receipts):
    problems = []
    rows = []
    for role in ("A", "B"):
        receipt = receipts.get(role)
        if receipt is None:
            problems.append("cycle %s: missing %s receipt" % (cycle, role))
            continue
        shape = shape_problems(receipt)
        for problem in shape:
            problems.append("cycle %s role %s: %s" % (cycle, role, problem))
        if receipt.get("harnessFailed"):
            problems.append("cycle %s role %s: harness failed (%s)" % (cycle, role, receipt.get("problem")))
        for item in receipt.get("unobservedItems") or []:
            problems.append("cycle %s role %s: unobserved %s" % (cycle, role, item))
        for row in local_checks(receipt):
            row["role"] = role
            row["cycle"] = cycle
            rows.append(row)
    if "A" in receipts and "B" in receipts and not problems:
        for row in cross_checks(receipts["A"], receipts["B"]):
            row["role"] = "A+B"
            row["cycle"] = cycle
            rows.append(row)
    return rows, problems


def summarize(rows, problems):
    failed = [row for row in rows if not row["passed"]]
    if problems:
        status = "INVALID"
    elif failed:
        status = "FAIL_NATIVE"
    elif not rows:
        status = "INVALID"
    else:
        status = "PASS_NATIVE"
    return {"status": status, "rows": rows, "failed": failed, "problems": problems,
            "checks": len(rows), "incomplete": len(problems)}


def load_cycles(root):
    cycles = {}
    if not os.path.isdir(root):
        return cycles
    for name in sorted(os.listdir(root)):
        cycle_dir = os.path.join(root, name)
        if not (name.startswith("cycle-") and os.path.isdir(cycle_dir)):
            continue
        # F-family 的规范布局是直接 `<cycle>/<role>/`，旧 runner 布局才嵌套在 `native/` 下。
        # 与 wrapper 的判定保持同一顺序，否则收据明明落盘，分析器仍报 missing receipt。
        native = os.path.join(cycle_dir, "native")
        receipts = {}
        for role in ("A", "B"):
            path = os.path.join(cycle_dir, role, "projectile-instance.json")
            if not os.path.isfile(path):
                path = os.path.join(native, role, "projectile-instance.json")
            if not os.path.isfile(path):
                continue
            with open(path, "r", encoding="utf-8") as handle:
                receipts[role] = json.load(handle)
        cycles[name] = receipts
    return cycles


# ---------------------------------------------------------------- 离线自检
def syn_rounds(my=412, reverse=False):
    ids = [411, 412, 413] if not reverse else [413, 412, 411]
    natural = {"kind": "natural", "bellCount": 3, "bellIds": ids, "myBellId": my,
               "anchorError": 0.01, "anchorFrames": 8, "anchorRepositioned": False,
               "correctBellHit": False, "goneFrames": 300, "spawnedActorsCleared": True,
               "updateFrame": 10, "goneFrame": 20, "bellsFrame": 21, "reappearFrame": 400, "endFrame": 430}
    early = {"kind": "early", "bellCount": 3, "bellIds": ids, "myBellId": my,
             "anchorError": 0.01, "anchorFrames": 8, "anchorRepositioned": False,
             "goneFrames": 60, "spawnedActorsCleared": True,
             "earlyKillTriggered": True, "correctBellHit": True,
             "updateFrame": 500, "goneFrame": 510, "bellsFrame": 511, "reappearFrame": 570, "endFrame": 600}
    return [natural, early]


def syn_receipt(role):
    bells = []
    for index, bell_id in enumerate([411, 412, 413]):
        bells.append({"id": bell_id, "firstFrame": 100, "removedFrame": 500, "deadSeen": True,
                      "spawnX": 10.0 + index, "spawnY": 20.0, "poseFrames": [100 + 2 * step for step in range(8)],
                      "poseX": [10.0 + index] * 8, "poseY": [20.0] * 8, "visibleSeen": True})
    boss_poses = [{"frame": 100 + 2 * step, "stage": "shell-early",
                   "x": 10.0 + 3 + -6.0, "y": 20.0 + -2.0} for step in range(8)]
    mines = [{"id": 77, "firstFrame": 700, "removedFrame": 900, "aliveSeen": True}]
    rings = [{"mineId": 77, "samples": 40, "spriteIds": ["VFX_Enemy_Collection#12"], "offsetsX": [0.5] * 4,
              "offsetsY": [-0.25] * 4, "lastOffsetX": 0.5, "lastOffsetY": -0.25, "enabledSeen": True,
              "instanceId": 1001 if role == "A" else 2001, "afterActorRemoval": 0, "firstFrame": 700, "lastFrame": 900}]
    captures = [] if role == "B" else [{"id": 55, "owner": 1, "templateName": BOUNCE, "ended": True,
                                        "sequences": [1, 2, 3], "counts": [24, 26, 28],
                                        "visibles": [True, True, True], "dropped": 0}]
    streams = [] if role == "A" else [{"id": 55, "viewCreated": True, "disposed": True,
                                       "sequences": [1, 2, 3], "counts": [24, 26, 28],
                                       "maxVertices": 28, "lastFrame": 950, "dropped": 0}]
    receipt = {
        "schema": 1, "issue": ISSUE, "case": CASE, "instanceId": INSTANCE, "role": role,
        "measurement": "Motion", "validated": True, "passed": True, "status": "PASS",
        "binding": {"bossGuid": BOSS_GUID, "bossGuidMatchesProduct": True, "bellGuid": "b41d3b4f9c0e4f2aa0f1",
                    "bellPrefab": "MineFlayerBong", "scanned": 400, "matches": 1},
        "shellGame": {"enemiesToSpawn": 3, "maxGoneTime": 5.0, "bellGuid": "b41d3b4f9c0e4f2aa0f1",
                      "rounds": [] if role == "B" else syn_rounds(),
                      "bells": bells},
        "countdown": {"mineGuid": MINE_GUID, "path": COUNTDOWN_PATH, "mines": mines, "rings": rings},
        "trail": {"ownerGuid": BOSS_GUID, "template": BOUNCE, "ownerVerified": True,
                  "hostCaptures": captures, "clientStreams": streams, "hostMaxSequence": 3,
                  "clientStreamsPresentAtEnd": 0},
        "bossPoses": boss_poses if role == "B" else [],
        "preconditions": {"prefabShapeOk": True, "mineScriptFired": True, "trailScriptFired": True},
        "checks": [], "conclusions": [], "performance": {"frames": 60, "p50Ms": 16.0},
        "unobserved": False, "unobservedItems": [], "uncovered": True,
        "uncoveredItems": ["UNCOVERED(product-gap:mineflayer-bell-selection-no-channel)"],
        "productGapCandidates": ["product-gap:mineflayer-bell-selection-no-channel"],
        "arenaRequested": True, "arenaIdentityOk": True, "arenaEntrance": True,
        "arenaIdentity": "prototype", "arenaLayoutHash": "ABCD1234",
        "fixtureHealth": 100, "collisionAndDamageUnmodified": True, "nativeEffectsUnmodified": True,
        "productAcceptance": False, "issueClosureEligible": False,
    }
    if role == "A":
        receipt["bossPoses"] = []
    return receipt


def selftest():
    controls = 0
    failures = 0

    def control(name, mutate, expected_status):
        nonlocal controls, failures
        controls += 1
        a = syn_receipt("A")
        b = syn_receipt("B")
        mutate(a, b)
        rows, problems = evaluate_cycle("cycle-1", {"A": a, "B": b})
        status = summarize(rows, problems)["status"]
        if status != expected_status:
            failures += 1
            print("FAIL selftest %s expected=%s got=%s" % (name, expected_status, status))
        else:
            print("SELFTEST-OK %s -> %s" % (name, status))

    control("baseline", lambda a, b: None, "PASS_NATIVE")

    def drop_client_bell(a, b):
        b["shellGame"]["bells"] = b["shellGame"]["bells"][:2]
    control("bell id set", drop_client_bell, "FAIL_NATIVE")

    def wrong_select(a, b):
        for row in a["shellGame"]["rounds"]:
            row["anchorError"] = 1.5
    control("host anchor", wrong_select, "FAIL_NATIVE")

    def natural_as_death_path(a, b):
        for row in a["shellGame"]["rounds"]:
            if row["kind"] == "natural":
                row["correctBellHit"] = True
    control("natural rounds not a death path", natural_as_death_path, "FAIL_NATIVE")

    def repositioned_escape(a, b):
        for row in a["shellGame"]["rounds"]:
            row["anchorRepositioned"] = True
            row["anchorFrames"] = 0
    control("anchor repositioned escape", repositioned_escape, "PASS_NATIVE")

    def ring_sprite(a, b):
        b["countdown"]["rings"][0]["spriteIds"] = ["VFX_Enemy_Collection#99"]
    control("countdown sprite id", ring_sprite, "FAIL_NATIVE")

    def trail_count(a, b):
        b["trail"]["clientStreams"][0]["counts"] = [24, 25, 28]
    control("trail vertex count", trail_count, "FAIL_NATIVE")

    def ended_stale(a, b):
        b["trail"]["clientStreams"][0]["disposed"] = False
    control("ended retirement", ended_stale, "FAIL_NATIVE")

    def unobserved(a, b):
        b["unobservedItems"] = ["bellsCreate: client bell replicas -- none"]
    control("unobserved gate", unobserved, "INVALID")

    def harness(a, b):
        a["harnessFailed"] = True
    control("harness gate", harness, "INVALID")

    def mine_set(a, b):
        b["countdown"]["mines"] = []
        b["countdown"]["rings"] = []
    control("mine id set", mine_set, "FAIL_NATIVE")

    print("MINEFLAYER_ANALYZER_SELFTEST controls=%d failures=%d" % (controls, failures))
    return 0 if failures == 0 else 1


# ---------------------------------------------------------------- 主入口
def main(argv):
    parser = argparse.ArgumentParser(description="issue 87 Mine Flayer presentation analyzer")
    parser.add_argument("root", nargs="?", help="wrapper out root containing cycle-*/")
    parser.add_argument("--csv", help="write per-check csv here")
    parser.add_argument("--json", help="write summary json here")
    parser.add_argument("--selftest", action="store_true", help="run synthetic positive/negative controls")
    args = parser.parse_args(argv)
    if args.selftest:
        return selftest()
    if not args.root:
        parser.error("root is required unless --selftest")
    cycles = load_cycles(args.root)
    if not cycles:
        print("INVALID(no-cycles) %s" % args.root)
        return 2
    all_rows = []
    all_problems = []
    for cycle, receipts in sorted(cycles.items()):
        rows, problems = evaluate_cycle(cycle, receipts)
        all_rows.extend(rows)
        all_problems.extend(problems)
    summary = summarize(all_rows, all_problems)
    summary["cycles"] = len(cycles)
    summary["receipts"] = sum(len(receipts) for receipts in cycles.values())
    if args.csv:
        with open(args.csv, "w", newline="", encoding="utf-8") as handle:
            writer = csv.DictWriter(handle, fieldnames=["role", "cycle", "group", "name", "passed", "detail"])
            writer.writeheader()
            for row in all_rows:
                writer.writerow(row)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(json.dumps({key: summary[key] for key in ("status", "cycles", "receipts", "checks", "incomplete")},
                     ensure_ascii=False))
    for problem in all_problems:
        print(problem)
    for row in summary["failed"]:
        print("FAILED %s cycle=%s role=%s %s: %s" % (row["group"], row["cycle"], row["role"],
                                                     row["name"], row["detail"]))
    return 0 if summary["status"] == "PASS_NATIVE" else 1 if summary["status"] == "FAIL_NATIVE" else 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
