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

    # #87 N1 入场 + 音效/音乐：这两维此前在本票零读数，判据按「该端自己有没有真的发生」重算。
    # 主机必须由原版 GenericIntroDoer 走完相位 0..5；客机不跑原生 intro 生命周期，
    # 只能判产品自己的通用入场素材通道（#317）有没有真的建出对象。
    intro = receipt.get("intro") or {}
    if role == "A":
        phases = list(intro.get("phases") or [])
        ok = bool(intro.get("triggered")) and bool(intro.get("runningSeen")) \
            and bool(intro.get("completed")) and len(phases) >= 5 \
            and as_int(intro.get("badPhases"), 0) == 0
        check(rows, "intro", "host original intro walked its phases", ok,
              "triggered=%s runningSeen=%s completed=%s phases=%s bad=%s" % (
                  intro.get("triggered"), intro.get("runningSeen"), intro.get("completed"),
                  phases, as_int(intro.get("badPhases"), 0)))
        check(rows, "intro", "host ran the original boss-intro lifecycle",
              as_int(intro.get("introLiveFrames"), 0) > 0,
              "isBossIntroFrames=%s" % as_int(intro.get("introLiveFrames"), 0))
    else:
        check(rows, "intro", "client drew intro sprites from the generic material channel",
              as_int(intro.get("introLiveFrames"), 0) > 0
              and as_int(intro.get("clientPeakSprites"), 0) > 0
              and len(list(intro.get("clientSprites") or [])) > 0,
              "introFrames=%s peak=%s sprites=%s" % (
                  as_int(intro.get("introLiveFrames"), 0), as_int(intro.get("clientPeakSprites"), 0),
                  list(intro.get("clientSprites") or [])))

    # #87 N4 死亡 / N5 退场：这两格此前零量具。客机侧的退役判据必须是
    # 「对象真的被销毁」而不是「从 enemyStates 表里没了」——产品在死亡终端当帧就摘表。
    death = receipt.get("deathRetire") or {}
    if role == "A":
        check(rows, "deathRetire", "host drove the boss death",
              bool(death.get("driverSeen")), "killFrame=%s" % as_int(death.get("killFrame")))
    else:
        clips = list(death.get("clips") or [])
        check(rows, "deathRetire", "client replica played the death clip and was destroyed",
              bool(death.get("replicaSeen")) and bool(death.get("deathClipSeen"))
              and as_int(death.get("replicaRemovedFrame")) >= 0,
              "seen=%s deathClip=%s removedFrame=%s clips=%s" % (
                  bool(death.get("replicaSeen")), bool(death.get("deathClipSeen")),
                  as_int(death.get("replicaRemovedFrame")), clips))
        check(rows, "deathRetire", "client left no bell/countdown/trail residue after death",
              as_int(death.get("residualBells"), -1) == 0
              and as_int(death.get("residualRings"), -1) == 0
              and as_int(death.get("residualStreams"), -1) == 0,
              "atFrame=%s bells=%s rings=%s streams=%s" % (
                  as_int(death.get("roomClearFrame")), death.get("residualBells"),
                  death.get("residualRings"), death.get("residualStreams")))

    audio = receipt.get("audio") or {}
    check(rows, "audio", "sound event meter installed", bool(audio.get("audioPatchInstalled")),
          "installed=%s problem=%s" % (audio.get("audioPatchInstalled"), audio.get("audioPatchProblem")))
    check(rows, "audio", "boss music meter installed", bool(audio.get("musicPatchInstalled")),
          "installed=%s problem=%s" % (audio.get("musicPatchInstalled"), audio.get("musicPatchProblem")))
    check(rows, "audio", "boss sound events fired on this end", as_int(audio.get("events"), 0) > 0,
          "events=%s names=%s" % (as_int(audio.get("events"), 0), len(list(audio.get("names") or []))))
    check(rows, "audio", "boss music started on this end", bool(audio.get("musicStarted")),
          "track=%s frame=%s" % (audio.get("musicTrack"), audio.get("musicStartFrame")))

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
        # 位姿采样是每 2 帧一次（`RealPlayBossPresentationMineflayer.cs` 的 `Time.frameCount % 2 == 0`）。
        # 窗口最后一两帧才建出来的副本因此可能只有 0 条位姿 —— 窗口 `native87pv3` 的 id 18
        # 就是 `firstFrame == lastFrame`、`poseFrames=[]`：副本**建出来了**，
        # 只是没赶上采样。把「建出但没采到」判成失败，等于要求窗口比被测行为活得更久。
        #
        # 容忍一条**尾部**缺口：缺位姿的副本必须全部是 id 最大的那几个，且它们都只活到
        # 窗口最后一帧附近。这样「产品整段没同步位姿」或「中间某一批副本全没位姿」依然会红，
        # 只有「赶不上采样的尾巴」被放过（`native87intro2` 的 id 16/17：`first=last=4265`，
        # 只活 1 帧，落在这个形状里）。
        posed = [row for row in bells if row.get("poseFrames")]
        unposed = [as_int(row.get("id")) for row in bells if not row.get("poseFrames")]
        tail_start = max([as_int(row.get("id")) for row in bells] or [0]) - len(unposed) + 1
        tail = [uid for uid in unposed if uid >= tail_start]
        check(rows, "bellSelected", "client bell and boss pose rows recorded",
              len(bells) > 0 and len(posed) * 2 > len(bells) and len(tail) == len(unposed)
              and len(receipt.get("bossPoses") or []) > 0,
              "bells=%d posed=%d unposed=%s tailStart=%d bossPoses=%d"
              % (len(bells), len(posed), unposed[:8], tail_start, len(receipt.get("bossPoses") or [])))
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


def cross_checks(a, b, readings=None):
    rows = []
    shell_a = a.get("shellGame") or {}
    shell_b = b.get("shellGame") or {}
    binding_a = a.get("binding") or {}
    binding_b = b.get("binding") or {}
    ids_a = sorted(set(as_int(value) for row in (shell_a.get("rounds") or [])
                       for value in row.get("bellIds") or []))
    ids_b = sorted(set(as_int(row.get("id")) for row in bell_rows(b)))
    # 客机 id 集合逐个对主机 id 结账，分三类：
    #   多出来的（客机有、主机没有）        -> 失败
    #   少的但仍在产品待建队列里            -> 缺证（窗口截断，副本还没建出来）
    #   少的且队列里也没有                  -> 失败（真丢了）
    #
    # 判等会把窗口截断读成产品失败（`native87pv2` 18 缺 1，而 `shoot8`/`pv1` 同条件 18/18）；
    # 只判子集会漏掉真丢的。`pendingEnemySpawns` 是产品自己的帧配额队列
    # （`src/EtgMultiplayerMod.cs:2653-2666`），客机收据发布它的快照
    # （`namedVfx.pendingSpawnIds`），用它区分这两件事。
    vfx_b_raw = b.get("namedVfx") or {}
    # 「客机收据里到底有没有这个读数」必须与「读数为空」分开。
    # 少了这个区分，旧收据（没有 `pendingSpawnIds` 键）会让每个缺失 id 都被判成
    # 「既没建出、也不在队列里」——把「这一窗没装量具」读成产品丢件。
    queue_measured = "pendingSpawnIds" in vfx_b_raw
    pending_b = set(as_int(x) for x in (vfx_b_raw.get("pendingSpawnIds") or []))
    extra = sorted(set(ids_b) - set(ids_a))
    missing = sorted(set(ids_a) - set(ids_b))
    deferred = [bell for bell in missing if bell in pending_b]
    # 没有队列读数时**不放过**缺失：不能区分延迟与丢件 ≠ 可以当作没事。
    # 这时按「缺失即失败」处理，并要求调用方补量具——否则「没装量具」会变成免检通道。
    lost = [bell for bell in missing if bell not in pending_b]
    # #87：`lost` 只说明「没记进铃铛表」，不区分产品责任：
    #   墓碑里有、铃铛表里没有 -> 客机收到过这一具，但移除包先到就 bury 了（产品时序）
    #   两处都没有             -> 定义包从没到过客机（主机没发 / 收包路径）
    # 这条读数不参与通过判定（判据仍是 `not lost`，不放宽），只把 lost 分类发布出去，
    # 让下一次窗口能直接读出归属而不是靠推断。旧收据没有这个键，按「未测量」处理。
    buried_b = set(as_int(x) for x in (vfx_b_raw.get("buriedWithoutReplicaIds") or []))
    burial_measured = "buriedWithoutReplicaIds" in vfx_b_raw
    lost_buried = [bell for bell in lost if bell in buried_b]
    lost_neverarrived = [bell for bell in lost if bell not in buried_b]
    check(rows, "bellsCreate", "client bell wire ids reconcile with the authority's",
          bool(ids_a) and not extra and not lost,
          "authority=%d client=%d extra=%s deferred=%s lost=%s queueMeasured=%s"
          % (len(ids_a), len(ids_b), extra[:8], deferred[:8], lost[:8], queue_measured))
    if readings is not None:
        readings["lostAttribution"] = (
            "measured=%s buriedBeforeRecord=%s neverArrived=%s"
            % (burial_measured, lost_buried[:8], lost_neverarrived[:8]))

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

    # #87「粒子/材质」：主机实际发出的具名 VFX，客机一条都没有。
    #
    # 判据建在**调用点**，不建在池的存活对象数上：池计数有两层盲区
    # （`VFXComplex.cs:221` 只在 `keepReferences && !persistsOnDeath` 时把对象收进
    # `m_spawnedObjects`；且放完就停用）。窗口 `native87pv2` 里主机 `PlayVfx` 调了 4 次
    # （poof×2 / bong×1 / shoot×1）而三个池的 `maxTracked` 全程 0 —— 池计数读不到，
    # 调用计数读得到。
    #
    # 这是**曾经**在代码里确认的产品缺口：`src/EtgMultiplayerEnemyVfx.cs` 的
    # `EnemyVfxClassify` 原来对 `HasHealthBar` 直接 `skip = "boss"`，Mine Flayer 是 Boss
    # ⇒ 它的具名 VFX 不在通用通道内。该行 **2026-11-04 已删**（只留 Meduzi 整条 GUID 排除），
    # 所以「客机 0 次」现在不再是可预期的，而是缺口的读数。
    #
    # 判据仍按**池**发：`plays` 只在该池 live 从 0 变正时自增，是「真的画出来了」。
    # 调用点计数在客机上走重放路径，证明不了池里有没有东西，只作读数发布。
    vfx_a = a.get("namedVfx") or {}
    vfx_b = b.get("namedVfx") or {}
    calls_a = as_int(vfx_a.get("vfxCalls"))
    calls_b = as_int(vfx_b.get("vfxCalls"))
    # 两条都只在**收据里确实带了这个段**时才判：合成基线与早于本轮的历史收据没有
    # `namedVfx`，把它们判红等于要求一份当时不存在的读数（selftest 的 baseline
    # 与 anchor-repositioned 两个控制就是这么红的）。缺失 = 该窗没装量具，跳过。
    # 只看「量具装没装」。旧窗有 `namedVfx` 段但没有这两个计数（那是本轮之前生成的收据），
    # 拿段是否存在当门会把旧窗判红。
    if vfx_a.get("vfxPatchInstalled") or vfx_b.get("vfxPatchInstalled"):
        check(rows, "namedVfx", "both peers installed the PlayVfx call-site meter",
              bool(vfx_a.get("vfxPatchInstalled")) and bool(vfx_b.get("vfxPatchInstalled")),
              "authority=%s client=%s problems=%s/%s"
              % (vfx_a.get("vfxPatchInstalled"), vfx_b.get("vfxPatchInstalled"),
                 vfx_a.get("vfxPatchProblem"), vfx_b.get("vfxPatchProblem")))
        check(rows, "namedVfx", "authority produced named VFX calls this window",
              calls_a > 0, "calls=%d names=%s" % (calls_a, vfx_a.get("vfxCallNames")))
        # 跨端：主机调过的每个具名 VFX，客机都要按同名重放一次。时间不敏感项。
        #
        # 判据建在**调用点**而不是池的 `plays`：`AIAnimator.Update` 每帧调
        # `vfxPool.RemoveDespawnedVfx()`（`decompiled/AIAnimator.cs:436-439`），放完即回收的特效
        # 在下一次采样前就离开 `m_spawnedObjects`。窗口 `native87pv4` 主机 `PlayVfx` 4 次、
        # 三个池 `maxTracked` 全程 0 就是这条盲区。客机的重放走 `ReplayEnemyVfx` 里的
        # `animator.PlayVfx`，同一个 postfix 数得到（Wallmonger 窗 B 端 calls=2 已证）。
        names_a = dict((str(k), as_int(v)) for k, v in (vfx_a.get("vfxCallCounts") or {}).items()
                       if not str(k).startswith("$") and as_int(v) > 0)
        names_b = dict((str(k), as_int(v)) for k, v in (vfx_b.get("vfxCallCounts") or {}).items()
                       if not str(k).startswith("$") and as_int(v) > 0)
        if names_a:
            # 只判「缺」：这个计数器不过在进程里按名字数过一次，两端都包含同窗其它敌人；
            # 客机多出来的那些不是本票的缺陷（也不能证明是），所以不作失败条件。
            missing = sorted(name for name in names_a if names_b.get(name, 0) <= 0)
            check(rows, "namedVfx", "client replayed every named VFX the authority played",
                  not missing, "authority=%s client=%s missing=%s"
                  % (sorted(names_a.items()), sorted(names_b.items()), missing[:8]))
    summary_vfx = "authority calls=%d %s client calls=%d poolsA=%s poolsB=%s" % (
        calls_a, vfx_a.get("vfxCallNames"), calls_b,
        sorted((str(r.get("name")), as_int(r.get("plays"))) for r in (vfx_a.get("pools") or [])),
        sorted((str(r.get("name")), as_int(r.get("plays"))) for r in (vfx_b.get("pools") or [])))
    if readings is not None:
        readings["namedVfx"] = summary_vfx

    early = find_round(a, "early")
    natural = find_round(a, "natural")
    my = as_int((early or {}).get("myBellId"))
    check(rows, "bellSelected", "authority published the selected bell id", my > 0, "myBellId=%s" % my)
    check(rows, "bellSelected", "client holds a replica of the selected bell", my > 0 and my in ids_b,
          "myBellId=%s clientIds=%s" % (my, ids_b))
    # 与上一条同源：副本数只要不多于主机，且不缺「既没建出、也不在待建队列里」的那部分。
    check(rows, "bellSelected", "client replica count accounts for every authority bell",
          bool(ids_b) and len(ids_b) <= len(ids_a) and not lost,
          "authority=%d client=%d deferred=%d lost=%s queueMeasured=%s"
          % (len(ids_a), len(ids_b), len(deferred), lost[:8], queue_measured))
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
        # 判「两端画的是同一个倒计时环」——同 collection、且绝大多数帧号重合。
        #
        # 不能判逐帧集合的子集/相等：两端各自逐帧采样（`samples` 在 `native87pv4` 是 440 vs 444），
        # 环又是动画，边界那一帧天然一侧采到、另一侧没采到。窗口 `native87pv4` 的
        # mine 27 两端各 24 个 id、23 个重合，只差 `#722` / `#716` 各一个 ——
        # 判子集会把这个采样相位差读成产品缺陷。
        #
        # 仍然能红：不同 collection（产品没建环 / 建错对象）、或重合度崩掉时会失败。
        def collection_of(ids):
            return set(value.split("#")[0] for value in ids)
        shared_ids = host_ids & client_ids
        same_collection = bool(host_ids) and collection_of(host_ids) == collection_of(client_ids)
        check(rows, "countdownFollow", "client countdown draws the authority's sprite ring",
              bool(client_ids) and same_collection and len(shared_ids) * 10 >= max(len(host_ids), len(client_ids)) * 9,
              "mineId=%s shared=%d/%d/%d collections=%s/%s"
              % (mine_id, len(shared_ids), len(host_ids), len(client_ids),
                 sorted(collection_of(host_ids)), sorted(collection_of(client_ids))))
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


def evaluate_cycle(cycle, receipts, readings=None):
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
        for row in cross_checks(receipts["A"], receipts["B"], readings):
            row["role"] = "A+B"
            row["cycle"] = cycle
            rows.append(row)
    return rows, problems


def summarize(rows, problems, readings=None):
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
            "checks": len(rows), "incomplete": len(problems), "readings": readings or {}}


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
        # #87 N1 入场 + 音效/音乐：基线按「两端都真的跑过」建模。
        "intro": ({"triggered": True, "runningSeen": True, "completed": True,
                   "triggerFrame": 10, "endFrame": 200, "phases": [0, 1, 2, 3, 4, 5],
                   "badPhases": 0, "materialIds": [12], "introLiveFrames": 200,
                   "clientPeakSprites": 0, "clientSprites": []}
                  if role == "A" else
                  {"triggered": False, "runningSeen": False, "completed": False,
                   "triggerFrame": -1, "endFrame": -1, "phases": [], "badPhases": 0,
                   "materialIds": [], "introLiveFrames": 120, "clientPeakSprites": 1,
                   "clientSprites": [12]}),
        "deathRetire": ({"driverSeen": True, "killFrame": 800}
                        if role == "A" else
                        {"replicaSeen": True, "deathClipSeen": True, "replicaRemovedFrame": 900,
                         "clips": ["mine_flayer_die"], "roomCleared": True, "roomClearFrame": 900,
                         "residualBells": 0, "residualRings": 0, "residualStreams": 0}),
        "audio": {"audioPatchInstalled": True, "audioPatchProblem": "-",
                  "musicPatchInstalled": True, "musicPatchProblem": "-",
                  "events": 6 if role == "A" else 6,
                  "names": ["Play_ENM_mineflayer_intro_01"],
                  "fires": [], "musicStarted": True, "musicTrack": "Play_MUS_Boss_Theme_Beholster",
                  "musicStartFrame": 12, "musicStopped": True, "musicStopFrame": 900},
        # 基线按「产品已放开 Boss 具名 VFX」建模：主机画过 poof，客机同名也重放过。
        "namedVfx": {"vfxPatchInstalled": True, "vfxPatchProblem": "-",
                     "vfxCalls": 2 if role == "A" else 2,
                     "vfxCallNames": ["poof"],
                     "vfxCallCounts": {"poof": 2},
                     "pools": [{"name": "poof", "samples": 60, "plays": 1, "stops": 1, "maxLive": 1,
                                "maxTracked": 1, "firstLiveFrame": 120},
                               {"name": "bong", "samples": 60, "plays": 0, "stops": 0, "maxLive": 0,
                                "maxTracked": 0, "firstLiveFrame": -1}]},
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
        rows, problems = evaluate_cycle("cycle-1", {"A": a, "B": b}, {})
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

    def client_vfx_pool_empty(a, b):
        for row in b["namedVfx"]["pools"]:
            row["plays"] = 0
            row["maxLive"] = 0
        b["namedVfx"]["vfxCallCounts"] = {}
        b["namedVfx"]["vfxCalls"] = 0
    # 主机画过 `poof` 而客机一次没重放 —— 通用通道放开后这就是跨端缺口，必须红。
    control("client vfx call missing", client_vfx_pool_empty, "FAIL_NATIVE")

    # #87 N1/音效：新分组必须可证伪，不能永远绿。
    def host_intro_stuck(a, b):
        a["intro"]["completed"] = False
        a["intro"]["phases"] = [0, 1]
    control("host intro never finished", host_intro_stuck, "FAIL_NATIVE")

    def client_intro_absent(a, b):
        b["intro"]["introLiveFrames"] = 0
        b["intro"]["clientPeakSprites"] = 0
        b["intro"]["clientSprites"] = []
    control("client never drew intro material", client_intro_absent, "FAIL_NATIVE")

    def no_sound_events(a, b):
        a["audio"]["events"] = 0
    control("no boss sound events", no_sound_events, "FAIL_NATIVE")

    def no_death_clip(a, b):
        b["deathRetire"]["deathClipSeen"] = False
        b["deathRetire"]["clips"] = ["mine_flayer_idle"]
    control("client never played the death clip", no_death_clip, "FAIL_NATIVE")

    def replica_never_destroyed(a, b):
        b["deathRetire"]["replicaRemovedFrame"] = -1
    control("client replica never destroyed", replica_never_destroyed, "FAIL_NATIVE")

    def residue_at_clear(a, b):
        b["deathRetire"]["residualBells"] = 2
    control("bells still present after death", residue_at_clear, "FAIL_NATIVE")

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
    readings = {}
    for cycle, receipts in sorted(cycles.items()):
        rows, problems = evaluate_cycle(cycle, receipts, readings)
        all_rows.extend(rows)
        all_problems.extend(problems)
    summary = summarize(all_rows, all_problems, readings)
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
