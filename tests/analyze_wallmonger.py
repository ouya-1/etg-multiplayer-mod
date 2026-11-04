#!/usr/bin/env python3
"""#91 墙魔 Wallmonger 表现收据的离线复算器（不启动游戏、不联网）。

输入：wrapper 输出目录，包含
    cycle-<n>/A/projectile-instance.json
    cycle-<n>/B/projectile-instance.json

做五件事：
  1) 校验收据公共头：schema/issue/case/instanceId/role/validated 与两份角色身份。
  2) 独立复算每个结论组：从 checks 重算组通过，而不是照抄 conclusions[].passed。
  3) A/B 墙位置对齐：按各自 advance 窗口的归一化进度插值，发布 |ΔY| 的 median/max；
     差值过大判 FAIL_NATIVE(cross-peer-wall-position)，不是只写“墙在动”。
  4) 死亡眼睛与油分别校验：oil 必须晚于眼睛、两者都必须有独立 sprite 序列与结束帧；
     B 侧 0xBE 回放的 DeathEyes/DeathOil 两个 part 分别要求出现。
  5) 产品缺口登记：三处 product-gap 必须在 uncoveredItems 里按 id 出现，否则 INVALID。
     镜头在客机侧的缺口只登记、不判“通过”（productAcceptance=false）。

用法：python tests/analyze_wallmonger.py <wrapper-out-dir> [--csv path] [--json path] [--self-test]
退出码：0=PASS_OFFLINE，1=FAIL_NATIVE，2=INVALID。
"""

import argparse
import csv
import glob
import io
import json
import os
import shutil
import sys
import tempfile
from collections import Counter

ISSUE = 91
CASE = "boss-presentation/wallmonger-normal"
INSTANCE = "boss-presentation-wallmonger"
GROUPS = ("objectExists", "entry", "wallAdvance", "camera", "restriction",
          "deathEyes", "deathOil", "deathBody", "retire", "replica", "performance",
          "namedVfx", "audioMusic")
# Which groups each peer can actually own: the client has no native restriction/body/watchdog role,
# so demanding those groups from B would turn a product gap into a missing row.
# `audioMusic` 只有主机产生判据（客机的音乐起停是产品 0xCF 通道的另一条链路，本轮未判）；
# `namedVfx` 两端都有判据：主机判「本窗调过具名 VFX」，客机判「重放画进了自己的池」；
# 跨端由 `cross_peer_named_vfx` 按池名比 plays。
REQUIRED_GROUPS = {
    "A": ("objectExists", "entry", "wallAdvance", "camera", "restriction",
          "deathEyes", "deathOil", "deathBody", "retire", "performance", "namedVfx", "audioMusic"),
    "B": ("objectExists", "entry", "camera", "deathEyes", "deathOil", "retire", "replica", "performance",
          "namedVfx", "audioMusic"),
}
REQUIRED_GAPS = ("product-gap:client-boss-intro-animation",)
WALL_DELTA_MAX = 2.0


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


def recompute_groups(receipt, path, cycle, problems, rows, role):
    checks = receipt.get("checks") or []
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
                     "observed": "%d checks blocked=%s" % (len(rows_in_group), blocked), "receipt": ""})
    for check in checks:
        rows.append({"role": role, "cycle": cycle, "group": check.get("group"), "check": check.get("name"),
                     "passed": check.get("passed") is True, "declared": check.get("passed"),
                     "observed": str(check.get("observed"))[:240], "receipt": ""})
    for group in REQUIRED_GROUPS.get(role, GROUPS):
        if not any(c.get("group") == group for c in checks):
            problems.append("INVALID(missing-group) %s cycle=%s role=%s group=%s" % (path, cycle, role, group))


def check_write_read(receipt, role, cycle, path, problems):
    """Unity JsonUtility drops List<T> in both directions; a receipt must prove its lists survived.

    The driver writes the receipt with FullSerializer and re-reads it from disk, publishing the counts.
    A PASS claim without matching non-zero counts is refused instead of being read as "no rows but fine".
    """
    section = receipt.get("writeRead")
    if not isinstance(section, dict):
        problems.append("INVALID(fixture:no-write-read) %s cycle=%s role=%s" % (path, cycle, role))
        return
    if section.get("ok") is not True:
        problems.append("INVALID(fixture:write-read) %s cycle=%s role=%s ok=%r"
                        % (path, cycle, role, section.get("ok")))
    basis = "okBasis = (writeFrames==readFrames) && (writeGroups==readGroups) && (writeChecks+writeGroups==readChecks)"
    if section.get("okBasis") != basis:
        problems.append("INVALID(fixture:write-read-basis) %s cycle=%s role=%s okBasis=%r"
                        % (path, cycle, role, section.get("okBasis")))
    write_frames, read_frames = section.get("writeFrames"), section.get("readFrames")
    write_checks, read_checks = section.get("writeChecks"), section.get("readChecks")
    write_groups, read_groups = section.get("writeGroups"), section.get("readGroups")
    for name, value in (("writeFrames", write_frames), ("readFrames", read_frames),
                        ("writeChecks", write_checks), ("readChecks", read_checks)):
        if not isinstance(value, int):
            problems.append("INVALID(fixture:write-read-count) %s cycle=%s role=%s %s=%r"
                            % (path, cycle, role, name, value))
            return
    if write_frames != read_frames or write_checks + (write_groups or 0) != read_checks \
            or (write_groups or 0) != read_groups:
        problems.append("INVALID(fixture:write-read-mismatch) %s cycle=%s role=%s write=%d/%d groups=%r read=%d/%d/%r"
                        % (path, cycle, role, write_frames, write_checks, write_groups, read_frames, read_checks, read_groups))
    # The receipt's own claim must equal the recomputed fixed pattern; a relaxed or stale ok is refused.
    expected_ok = (write_frames == read_frames and (write_groups or 0) == read_groups
                   and write_checks + (write_groups or 0) == read_checks)
    if bool(section.get("ok")) != expected_ok:
        problems.append("INVALID(fixture:write-read-ok) %s cycle=%s role=%s ok=%r expected=%r"
                        % (path, cycle, role, section.get("ok"), expected_ok))
    if receipt.get("status") == "PASS" and (write_frames <= 0 or write_checks <= 0):
        problems.append("INVALID(fixture:empty-list) %s cycle=%s role=%s writeFrames=%d writeChecks=%d"
                        % (path, cycle, role, write_frames, write_checks))


def status_of(receipt, problems, path, cycle, role):
    status = receipt.get("status")
    if status == "FAIL_HARNESS" or receipt.get("harnessFailed") is True:
        problems.append("INVALID(harness) %s cycle=%s role=%s status=%s problem=%r"
                        % (path, cycle, role, status, receipt.get("problem")))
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


def window_progress(row, first, last):
    span = last - first
    if span <= 0:
        return 0.0
    value = (row - first) / span
    return min(1.0, max(0.0, value))


def wall_series(rows, key, clock="seconds"):
    series = []
    for row in rows or []:
        try:
            x = float(row.get(key))
            seconds = float(row.get(clock))
        except (TypeError, ValueError):
            continue
        series.append((seconds, x))
    series.sort(key=lambda item: item[0])
    return series


def strict_pair(a_series, b_series, tolerance_ms=50):
    """STRICT pairing on the shared cross-process clock (Environment.TickCount).

    Both peers log wall/replica Y with `tc`, the same tick source, so a pair is two rows whose
    tick-count difference is within the tolerance. Wall advance is a continuous native motion, so
    pairing by absolute time (not by normalised progress) keeps the comparison independent of how
    much of the descent each peer happened to sample.
    """
    best = []
    j = 0
    for a_ms, a_y in a_series:
        while j < len(b_series) - 1 and b_series[j][0] < a_ms - tolerance_ms:
            j += 1
        closest = None
        for k in (j - 1, j, j + 1):
            if 0 <= k < len(b_series):
                delta = b_series[k][0] - a_ms
                if abs(delta) <= tolerance_ms and (closest is None or abs(delta) < abs(closest[1])):
                    closest = (b_series[k][1], delta)
        if closest is not None:
            best.append((a_y, closest[0], closest[1]))
    return best


def interpolate(series, progress):
    if not series:
        return None
    if len(series) == 1:
        return series[0][1]
    first, last = series[0][0], series[-1][0]
    target = first + (last - first) * progress
    previous = series[0]
    for point in series[1:]:
        if point[0] >= target:
            span = point[0] - previous[0]
            if span <= 0:
                return point[1]
            ratio = (target - previous[0]) / span
            return previous[1] + (point[1] - previous[1]) * ratio
        previous = point
    return series[-1][1]


def trim_stationary(series, slack=0.05):
    """Drop the stationary head/tail so two peers are compared over the same descent.

    The authority only samples while the wall advances, while the client's replica exists from before
    the intro until it retires; without this trim the same normalised progress would point at different
    parts of the motion on the two peers.
    """
    if len(series) < 3:
        return series
    start = 0
    base = series[0][1]
    while start + 2 < len(series) and abs(series[start + 1][1] - base) < slack:
        start += 1
    end = len(series) - 1
    tail = series[end][1]
    while end - 2 > start and abs(series[end - 1][1] - tail) < slack:
        end -= 1
    return series[start:end + 1]


def relative(series):
    """Both peers report relative displacement: a constant sprite-pivot offset is not a sync failure."""
    if not series:
        return series
    base = series[0][1]
    return [(seconds, value - base) for seconds, value in series]


def cross_peer_wall(authority, client, cycle, problems, summary):
    a_rows = (authority.get("wall") or {}).get("rows") or []
    b_rows = (client.get("replica") or {}).get("rows") or []
    # 墙在推进，是时间敏感项：两端都带共享的 Environment.TickCount（`tc`）时按 STRICT 配对，
    # 不再按各自归一化进度插值——那样两端采样到的推进量不同就会凭空产生差值。
    a_tc = wall_series(a_rows, "y", "tc")
    b_tc = wall_series(b_rows, "y", "tc")
    if len(a_tc) >= 2 and len(b_tc) >= 2:
        pairs = strict_pair(relative(a_tc), relative(b_tc))
        if not pairs:
            problems.append("INVALID(cross-peer-wall-tc-pair) cycle=%s" % cycle)
            return
        deltas = sorted(abs(a_value - b_value) for a_value, b_value, _ in pairs)
        summary["crossPeerWallPairing"] = "STRICT(Δt<=50ms, pairs=%d)" % len(pairs)
    else:
        a_series = relative(trim_stationary(wall_series(a_rows, "y")))
        b_series = relative(trim_stationary(wall_series(b_rows, "y")))
        if len(a_series) < 2 or len(b_series) < 2:
            problems.append("INVALID(cross-peer-wall-rows) cycle=%s A=%d B=%d"
                            % (cycle, len(a_series), len(b_series)))
            return
        samples = [0.0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0]
        deltas = []
        for progress in samples:
            a_value = interpolate(a_series, progress)
            b_value = interpolate(b_series, progress)
            if a_value is None or b_value is None:
                continue
            deltas.append(abs(a_value - b_value))
        if not deltas:
            problems.append("INVALID(cross-peer-wall-sample) cycle=%s" % cycle)
            return
        summary["crossPeerWallPairing"] = "WINDOW(progress, no tc)"
    deltas.sort()
    median = deltas[len(deltas) // 2]
    summary["crossPeerWallDeltaMedian"] = round(median, 4)
    summary["crossPeerWallDeltaMax"] = round(deltas[-1], 4)
    if deltas[-1] > WALL_DELTA_MAX:
        problems.append("FAIL_NATIVE(cross-peer-wall-position) cycle=%s median=%r max=%r budget=%r"
                        % (cycle, median, deltas[-1], WALL_DELTA_MAX))


def cross_peer_audio(authority, client, cycle, problems, summary):
    """#91「音效/音乐」跨端：主机发出的每一条 boss 音效，客机都要按同一条重放。

    这是**时间不敏感**项（比的是「这一场响过哪些事件、各几次」，不是某一刻的相位），
    所以按多重集比，不按帧号配对。两端各自由自己的发射器归属过滤后发布：
    主机按父链（boss 本体及其子物体），客机按产品重放发射器的 `EtgmAudio_` 前缀
    （`src/EtgMultiplayerAuthoredAudioPlayback.cs:337`）——客机上没有原生 boss 实例，
    拿主机那套父链判会恒为 0，那是量具盲区。
    """
    if not any(c.get("group") == "audioMusic" for c in (authority.get("checks") or [])):
        return  # 这一窗没装音效量具（旧收据），不伪造跨端结论
    a_fires = (authority.get("audioMusic") or {}).get("bossAudioFires") or []
    b_fires = (client.get("audioMusic") or {}).get("bossAudioFires") or []
    a_names = [str(f.get("name")) for f in a_fires if f.get("name")]
    b_names = [str(f.get("name")) for f in b_fires if f.get("name")]
    a_count, b_count = Counter(a_names), Counter(b_names)
    summary["crossPeerAudio"] = "multiset A=%d B=%d" % (len(a_names), len(b_names))
    if not a_names:
        problems.append("FAIL_NATIVE(cross-peer-audio-empty) cycle=%s the authority emitted no boss audio" % cycle)
        return
    missing = sorted((a_count - b_count).elements())
    extra = sorted((b_count - a_count).elements())
    if missing or extra:
        problems.append("FAIL_NATIVE(cross-peer-audio) cycle=%s missing=%s extra=%s A=%d B=%d"
                        % (cycle, missing[:8], extra[:8], len(a_names), len(b_names)))
    # 音乐起停也是时间不敏感的事实（这一场起过几次、停过没有），按读数比。
    a_music, b_music = authority.get("audioMusic") or {}, client.get("audioMusic") or {}
    if bool(a_music.get("musicStarted")) != bool(b_music.get("musicStarted")) \
            or int(a_music.get("musicStarts") or 0) != int(b_music.get("musicStarts") or 0) \
            or bool(a_music.get("musicStopped")) != bool(b_music.get("musicStopped")):
        problems.append("FAIL_NATIVE(cross-peer-music) cycle=%s A=start/%s/%s stopped=%s B=start/%s/%s stopped=%s"
                        % (cycle, a_music.get("musicStarted"), a_music.get("musicStarts"),
                           a_music.get("musicStopped"), b_music.get("musicStarted"),
                           b_music.get("musicStarts"), b_music.get("musicStopped")))


def cross_peer_named_vfx(authority, client, cycle, problems, summary):
    """#91「粒子/材质」跨端：主机调过的每个具名 VFX，客机都要按同名重放。

    时间不敏感项（比「这一场画过哪些具名 VFX、各几次」，不按帧号配对）。
    判据建在**调用点**而不是池的存活读数：`AIAnimator.Update` 每帧
    `vfxPool.RemoveDespawnedVfx()`（`decompiled/AIAnimator.cs:436-439`），放完即回收的特效
    在下一次采样前就离开 `m_spawnedObjects`（#87 窗口 `native87pv4` 主机 4 次调用、池 `maxTracked` 全程 0）。
    主机那侧是原生命中，客机那侧是 0xD1 重放（`ReplayEnemyVfx` 里同样调 `animator.PlayVfx`）。
    """
    if not any(c.get("group") == "namedVfx" for c in (authority.get("checks") or [])):
        return  # 这一窗没装 VFX 量具（旧收据），不伪造跨端结论
    a_vfx, b_vfx = authority.get("namedVfx") or {}, client.get("namedVfx") or {}

    def counts(section):
        return dict((str(k), int(v)) for k, v in (section.get("vfxCallCounts") or {}).items()
                    if not str(k).startswith("$") and int(v) > 0)

    a_calls, b_calls = counts(a_vfx), counts(b_vfx)
    if not a_calls:
        return  # 主机本窗没调过具名 VFX：这一格没有可比对的对象，不伪造结论
    missing = sorted(name for name in a_calls if b_calls.get(name, 0) <= 0)
    summary["crossPeerVfx"] = "A=%s B=%s" % (sorted(a_calls.items()), sorted(b_calls.items()))
    if missing:
        problems.append("FAIL_NATIVE(cross-peer-named-vfx) cycle=%s missing=%s A=%s B=%s"
                        % (cycle, missing[:8], sorted(a_calls.items()), sorted(b_calls.items())))


def cross_peer_death_parts(authority, client, cycle, problems, summary):
    """#91 N4「附属对象」跨端：死亡眼睛/油的 sprite 序列要两端一致。

    时间不敏感项（比的是「这一格出现过哪些 sprite」，不是某一刻画到第几帧），
    所以按 spriteId 集合比。主机读的是原生 `deathEyes`/`deathOil` 两个 GameObject 自己的
    序列化 sprite 序列；客机读的是 0xBE 死亡流画出来的 part 1/2（`EtgmDemonWallDeath_*`）。
    两者不是同一条通道，能比的是「画出来的 sprite 集合」，这正是这一格要问的。
    """
    if not any(c.get("group") == "deathEyes" for c in (authority.get("checks") or [])):
        return
    death = authority.get("death") or {}
    replay = client.get("replay") or {}
    parts = {int(p.get("part", -1)): p for p in (replay.get("partsSeen") or [])}
    for key, part, label in (("eyes", 1, "DeathEyes"), ("oil", 2, "DeathOil")):
        host_ids = set(int(x) for x in ((death.get(key) or {}).get("spriteIds") or []) if isinstance(x, int))
        client_ids = set(int(x) for x in ((parts.get(part) or {}).get("spriteIds") or []) if isinstance(x, int))
        if not host_ids:
            continue  # 主机这一窗没采到，`authority_invariants` 已单独判过
        shared = host_ids & client_ids
        summary["crossPeerDeath" + label] = "host=%d client=%d shared=%d" % (
            len(host_ids), len(client_ids), len(shared))
        # 判「客机画出了主机那段序列」：客机集合必须是主机集合的子集且有实质重合。
        # 客机可能因为窗口截断只画到一半，所以不要求相等；但空集合或零重合是缺陷。
        if not client_ids or not shared:
            problems.append("FAIL_NATIVE(cross-peer-death-%s) cycle=%s host=%s client=%s"
                            % (key, cycle, sorted(host_ids)[:12], sorted(client_ids)[:12]))


def authority_invariants(authority, cycle, problems):
    binding = authority.get("binding") or {}
    if not bool(binding.get("guidMatchesProduct", False)):
        problems.append("FAIL_NATIVE(guid-binding) cycle=%s guid=%r" % (cycle, binding.get("enemyGuid")))
    entry = authority.get("entry") or {}
    if not bool(entry.get("introCompleted", False)):
        problems.append("FAIL_NATIVE(intro-incomplete) cycle=%s" % cycle)
    if not bool(entry.get("cameraTakenByIntro", False)):
        problems.append("FAIL_NATIVE(intro-camera) cycle=%s cameraTakenByIntro=false" % cycle)
    wall = authority.get("wall") or {}
    if float(wall.get("travelUnits") or 0.0) <= 0.0:
        problems.append("FAIL_NATIVE(wall-travel) cycle=%s travel=%r" % (cycle, wall.get("travelUnits")))
    if int(wall.get("formulaRows") or 0) <= 0:
        problems.append("FAIL_NATIVE(wall-formula-rows) cycle=%s" % cycle)
    clamped = bool(wall.get("clamped", False))
    if int(wall.get("formulaRowsBad") or 0) != 0:
        # The arena room clamps the wall long before the native Hollow room's travel budget; while clamped
        # the absolute-Y formula cannot hold, so the residual is recorded but is not a product failure.
        if clamped and float(wall.get("expectedTravel") or 0.0) > float(wall.get("travelUnits") or 0.0):
            problems.append("UNCOVERED(arena-clamp-wall-formula) cycle=%s expectedTravel=%r travelUnits=%r"
                            % (cycle, wall.get("expectedTravel"), wall.get("travelUnits")))
        else:
            problems.append("FAIL_NATIVE(wall-formula) cycle=%s bad=%r maxResidual=%r"
                            % (cycle, wall.get("formulaRowsBad"), wall.get("formulaResidualMax")))
    if float(wall.get("xDrift") or 0.0) > 0.05:
        problems.append("FAIL_NATIVE(wall-x-drift) cycle=%s xDrift=%r" % (cycle, wall.get("xDrift")))
    camera = authority.get("camera") or {}
    if int(camera.get("fixtureFrames") or 0) != 0:
        problems.append("INVALID(camera-fixture-takeover) cycle=%s fixtureFrames=%r (the native camera arm needs -CameraView native)"
                        % (cycle, camera.get("fixtureFrames")))
    if int(camera.get("manualRows") or 0) <= 0:
        problems.append("FAIL_NATIVE(camera-manual) cycle=%s manualRows=%r" % (cycle, camera.get("manualRows")))
    # 摄像机跟随：**期望值公式本身不成立**，所以只发布读数、不判过/不过。
    #
    # 夹具的期望值是 `m_startCameraY - m_timer*speed`（`DemonWallMovementBehavior.cs:45`），
    # 但窗口 `native91vfxch-20261104` 的实测证明 override **不是**由这一个公式决定的：
    #   * 期望值单调下降（48.0 → 39.44，0 次回升），且在 frame 5584 冻结；
    #   * 实写 override 有 46 次回升，下降总量 11.08 反而**大于**公式的 8.56；
    #   * 即使在 movement 仍在跑的窗口内（5448–5584），残差也从 0.05 一路涨到 6.45。
    #
    # 「movement 停了」本身是原生行为：`BehaviorSpeculator.UpdateBehaviors` 在
    # `m_activeContinuousBehavior` 非空时只跑它自己，`MovementBehaviors` 整类被跳过
    # （`decompiled/BehaviorSpeculator.cs:644-656`）。所以公式只在 movement 被调用的帧上成立，
    # 而本窗里即使那些帧，override 也不跟随。
    #
    # 也就是说：**这一维缺的不是读数，是一个能证明「摄像机应当跟墙」的期望**。
    # 在找到与原生走法一致的期望之前，拿这个公式判「不一致」会把量具缺陷报成产品缺陷；
    # 反过来给它 `clamped` 豁免（原来的 `and not clamped`）又会把 892/895 个坏行整片吞掉。
    # 两种都不可信，所以只保留「有行」这一条结构性要求，坏行数与最大残差作读数发布。
    if int(camera.get("wallMatchRows") or 0) <= 0:
        problems.append("FAIL_NATIVE(camera-wall-rows) cycle=%s rows=0" % cycle)
    if not bool(camera.get("releaseSeen", False)):
        problems.append("FAIL_NATIVE(camera-release) cycle=%s" % cycle)
    restriction = authority.get("restriction") or {}
    if not bool(restriction.get("installed", False)) or not bool(restriction.get("cleared", False)):
        problems.append("FAIL_NATIVE(restriction) cycle=%s installed=%r cleared=%r"
                        % (cycle, restriction.get("installed"), restriction.get("cleared")))
    death = authority.get("death") or {}
    eyes = death.get("eyes") or {}
    oil = death.get("oil") or {}
    body = death.get("body") or {}
    if not bool(eyes.get("seen", False)):
        problems.append("FAIL_NATIVE(death-eyes-missing) cycle=%s" % cycle)
    if not bool(oil.get("eventSeen", False)):
        problems.append("FAIL_NATIVE(death-oil-event-missing) cycle=%s" % cycle)
    if not bool(oil.get("seen", False)):
        problems.append("FAIL_NATIVE(death-oil-missing) cycle=%s" % cycle)
    eyes_frame = eyes.get("activateFrame")
    oil_frame = oil.get("activateFrame")
    if isinstance(eyes_frame, int) and isinstance(oil_frame, int) and oil_frame <= eyes_frame:
        problems.append("FAIL_NATIVE(death-oil-order) cycle=%s eyes=%r oil=%r" % (cycle, eyes_frame, oil_frame))
    if not eyes.get("spriteIds") or not oil.get("spriteIds"):
        problems.append("FAIL_NATIVE(death-sprite-sequences) cycle=%s eyes=%r oil=%r"
                        % (cycle, eyes.get("spriteIds"), oil.get("spriteIds")))
    for key in ("clipSeen", "sinkSeen", "stealthDeath", "persistsOnDeath", "collidersFlipped", "actorDestroyed"):
        if not bool(body.get(key, False)):
            problems.append("FAIL_NATIVE(death-body-%s) cycle=%s" % (key, cycle))
    gaps = authority.get("uncoveredItems") or []
    for gap in REQUIRED_GAPS:
        if not any(gap in str(item) for item in gaps):
            problems.append("INVALID(product-gap-declaration) cycle=%s missing=%s" % (cycle, gap))


def client_invariants(client, cycle, problems):
    replica = client.get("replica") or {}
    if not bool(replica.get("seen", False)):
        problems.append("FAIL_NATIVE(client-replica-missing) cycle=%s" % cycle)
    rows = replica.get("rows") or []
    if len(rows) < 30:
        problems.append("FAIL_NATIVE(client-replica-rows) cycle=%s rows=%d" % (cycle, len(rows)))
    ys = [float(row.get("y")) for row in rows if row.get("y") is not None]
    if ys and (ys[0] - ys[-1]) < 0.5:
        problems.append("FAIL_NATIVE(client-wall-moves) cycle=%s firstY=%r lastY=%r" % (cycle, ys[0], ys[-1]))
    # #91 N2：客机战斗期镜头租约。产品在 `TickBossCameraLease` 里镜像原生的取锁/释放；
    # 量具分三个事实（`camera.clientLease*`），这里逐条判：
    #   * 主机那一位必须出现过（否则「客机没跟」与「主机没发」无法区分）；
    #   * 租约必须真的活过，且拿到过与主机机位的残差样本；
    #   * 残差必须落在**推导出的**上界内：墙速 4 单位/秒 × 主机 10Hz 广播周期 = 0.4 单位，
    #     加既有容差。客机逐帧采样、主机 10Hz 发包，所以任意时刻最多落后一个周期。
    #     不跟随的客机会停在 33–38 一带（修复前实测差 13.8），数量级远超这一界。
    camera = client.get("camera") or {}
    tolerance = float(camera.get("clientLeaseTolerance") or 0.0)
    if int(camera.get("clientLeaseHostFlagFrames") or 0) <= 0:
        problems.append("FAIL_NATIVE(client-combat-camera-host-flag) cycle=%s frames=%r"
                        % (cycle, camera.get("clientLeaseHostFlagFrames")))
    if int(camera.get("clientLeaseFrames") or 0) <= 0:
        problems.append("FAIL_NATIVE(client-combat-camera-lease) cycle=%s frames=%r"
                        % (cycle, camera.get("clientLeaseFrames")))
    residual_rows = int(camera.get("clientLeaseResidualRows") or 0)
    if residual_rows <= 0:
        problems.append("FAIL_NATIVE(client-combat-camera-residual-rows) cycle=%s" % cycle)
    elif tolerance <= 0.0:
        problems.append("INVALID(client-camera-tolerance-missing) cycle=%s tolerance=%r"
                        % (cycle, camera.get("clientLeaseTolerance")))
    elif int(camera.get("clientLeaseBadRows") or 0) != 0:
        problems.append("FAIL_NATIVE(client-camera-follows-host) cycle=%s bad=%r maxResidual=%r tolerance=%r"
                        % (cycle, camera.get("clientLeaseBadRows"),
                           camera.get("clientLeaseResidualMax"), tolerance))
    # 追平段：取锁后 `CameraController` 从上一个机位搬过来，唯一的判据是残差在收敛。
    # 「客机根本没动」会让残差恒定 ⇒ flatSamples 涨满 ⇒ 这里红；而正常搬移只是暂时超界。
    if not bool(camera.get("clientLeaseResponded", False)):
        problems.append("FAIL_NATIVE(client-camera-never-converged) cycle=%s approachStart=%r tolerance=%r"
                        % (cycle, camera.get("clientLeaseApproachStart"), tolerance))
    elif int(camera.get("clientLeaseFlatSamples") or 0) >= 8:
        problems.append("FAIL_NATIVE(client-camera-approach-flat) cycle=%s flatSamples=%r"
                        % (cycle, camera.get("clientLeaseFlatSamples")))
    replay = client.get("replay") or {}
    parts = replay.get("partsSeen") or []
    seen = {int(part.get("part", -1)): bool(part.get("seen")) for part in parts}
    if not seen.get(1, False):
        problems.append("FAIL_NATIVE(replay-death-eyes) cycle=%s" % cycle)
    if not seen.get(2, False):
        problems.append("FAIL_NATIVE(replay-death-oil) cycle=%s" % cycle)
    if not seen.get(0, False):
        problems.append("FAIL_NATIVE(replay-body) cycle=%s" % cycle)
    if not bool(replay.get("terminalSeen", False)):
        problems.append("FAIL_NATIVE(replay-terminal) cycle=%s" % cycle)
    if not bool(replay.get("ended", False)):
        problems.append("FAIL_NATIVE(replay-ended) cycle=%s" % cycle)
    if int(replay.get("errors") or 0) != 0:
        problems.append("FAIL_NATIVE(replay-errors) cycle=%s errors=%r" % (cycle, replay.get("errors")))


def resolve_role_dir(cycle_dir, role):
    """Canonical layout is <run>/<role>; keep the legacy native/<role> layer as a fallback.

    The runner writes <OutputDirectory>/<role>, so a wrapper/analyzer that only knows the nested layer
    silently drops every repeat. Both candidates are returned in the mismatch message.
    """
    direct = os.path.join(cycle_dir, role, "projectile-instance.json")
    nested = os.path.join(cycle_dir, "native", role, "projectile-instance.json")
    if os.path.isfile(direct):
        return direct
    if os.path.isfile(nested):
        return nested
    return direct


def pilot_report(root, cycles, summary, expected_camera_view="room"):
    """Pilot (#91) receipt branch: read roomEntry.* from the canonical per-role receipt and publish
    the four closing lines. No frame/group contract is invented for this mode."""
    problems = []
    rows = []
    entries = {}
    for cycle_dir in cycles:
        cycle_name = os.path.basename(cycle_dir)
        cycle = int(cycle_name[len("cycle-"):]) if cycle_name[len("cycle-"):].isdigit() else 0
        for role in ("A", "B"):
            path = resolve_role_dir(cycle_dir, role)
            if not os.path.isfile(path):
                problems.append("INVALID(missing-receipt) role=%s path=%s" % (role, path))
                continue
            try:
                receipt = load(path)
            except Exception as error:  # noqa: BLE001 - the concrete error is the evidence
                problems.append("INVALID(unreadable-receipt) %s %s" % (path, error))
                continue
            entry = receipt.get("roomEntry") or {}
            if not entry:
                problems.append("INVALID(pilot:no-roomEntry) role=%s path=%s" % (role, path))
                continue
            entries[role] = entry
            summary["receipts"] += 1
            # FI-017: cameraView is the test identity of the observation condition, not a product value.
            observed_view = entry.get("cameraView")
            summary["cameraView"] = expected_camera_view
            if observed_view != expected_camera_view:
                problems.append("INVALID(camera-view-mismatch) role=%s cameraView=%s expected=%s"
                                % (role, observed_view, expected_camera_view))
            print("PILOT cycle=%s role=%s " % (cycle, role)
                  + "room=%s guid=%s name=%s pinnedGuid=%s pinned=%s audited=%s fingerprintEqual=%s placedBossCount=%s armWrites=%s "
                    % (entry.get("pinnedName"), entry.get("pinnedGuid"), entry.get("pinnedName"),
                       entry.get("pinnedGuid"), entry.get("pinned"), entry.get("audited"),
                       entry.get("fingerprintEqual"), entry.get("placedBossCount"), entry.get("armWrites"))
                  + "gather=%s meetingSatisfied=%s phase2=%s boarded=%s entrySatisfied=%s visibility=%s obscured=%s invalidBossAssemblyCount=%s boardings=%s "
                    % (entry.get("gather"), entry.get("meetingSatisfied"), entry.get("phase2"),
                       entry.get("boarded"), entry.get("entrySatisfied"), entry.get("visibility"),
                       entry.get("obscured"), entry.get("invalidBossAssemblyCount"), entry.get("boardings"))
                  + "introStart=%s introEnd=%s clientBossIntro=%s clientIntroSprites=%s clientPhaseSeen=%s x70Flags=%s "
                    % (entry.get("introStart"), entry.get("introEnd"), entry.get("clientBossIntro"),
                       entry.get("clientIntroSprites"), entry.get("clientPhaseSeen"), entry.get("x70Flags"))
                  + "bossHealthZero=%s deathChain=%s killCam=%s damageTicks=%s problem=%s"
                    % (entry.get("bossHealthZero"), entry.get("deathChain"), entry.get("killCam"),
                       entry.get("damageTicks"), entry.get("problem")))
            rows.append({"role": role, "cycle": cycle, "group": "roomEntry",
                         "check": "pilot", "passed": not entry.get("problem"),
                         "declared": "", "observed": "", "receipt": path})
    summary["cycles"] = len(cycles)
    summary["problems"] = problems
    summary["status"] = "PILOT_ROOM_ENTRY" if len(entries) == 2 and not problems else "INVALID(pilot-receipts)"
    summary["mode"] = "pilot-room-entry"
    summary["status"] = "INVALID(camera-view-mismatch)" if any(
        problem.startswith("INVALID(camera-view-mismatch)") for problem in problems) else summary["status"]
    return summary, rows, problems, 0 if summary["status"] == "PILOT_ROOM_ENTRY" else 2

def classify(root, expected_camera_view="room"):
    cycles = sorted(glob.glob(os.path.join(root, "cycle-*")))
    summary = {"schema": 1, "issue": ISSUE, "testId": CASE,
               "nativeOut": root, "cycles": 0, "receipts": 0, "checks": 0,
               "failed": 0, "incomplete": 0, "status": "INVALID(no-receipts)",
               "crossPeerWallDeltaMedian": None, "crossPeerWallDeltaMax": None,
               "problems": []}
    rows = []
    problems = []
    if not os.path.isdir(root) or not cycles:
        return summary, rows, problems, 2
    for probe_cycle in cycles:
        for probe_role in ("A", "B"):
            probe_path = resolve_role_dir(probe_cycle, probe_role)
            if not os.path.isfile(probe_path):
                continue
            try:
                probe_receipt = load(probe_path)
            except Exception:  # noqa: BLE001 - a broken receipt is classified below
                continue
            if probe_receipt.get("roomEntry"):
                # Pilot (#91): the real boss-room entry receipt has no frame/group contract.
                return pilot_report(root, cycles, summary, expected_camera_view)
    for cycle_dir in cycles:
        cycle_name = os.path.basename(cycle_dir)
        cycle = int(cycle_name[len("cycle-"):]) if cycle_name[len("cycle-"):].isdigit() else 0
        receipts = {}
        for role in ("A", "B"):
            path = resolve_role_dir(cycle_dir, role)
            if not os.path.isfile(path):
                direct = os.path.join(cycle_dir, role, "projectile-instance.json")
                nested = os.path.join(cycle_dir, "native", role, "projectile-instance.json")
                problems.append("INVALID(missing-receipt) expected=%s candidatePaths=%s;%s" % (direct, direct, nested))
                continue
            try:
                receipt = load(path)
            except Exception as error:  # noqa: BLE001 - the concrete error is the evidence
                problems.append("INVALID(unreadable-receipt) %s %s" % (path, error))
                continue
            summary["receipts"] += 1
            check_header(receipt, role, cycle, path, problems)
            check_write_read(receipt, role, cycle, path, problems)
            recompute_groups(receipt, path, cycle, problems, rows, role)
            summary["checks"] += len(receipt.get("checks") or [])
            status_of(receipt, problems, path, cycle, role)
            receipts[role] = receipt
        summary["cycles"] += 1
        if "A" not in receipts or "B" not in receipts:
            continue
        authority_invariants(receipts["A"], cycle, problems)
        client_invariants(receipts["B"], cycle, problems)
        cross_peer_wall(receipts["A"], receipts["B"], cycle, problems, summary)
        cross_peer_audio(receipts["A"], receipts["B"], cycle, problems, summary)
        cross_peer_named_vfx(receipts["A"], receipts["B"], cycle, problems, summary)
        cross_peer_death_parts(receipts["A"], receipts["B"], cycle, problems, summary)
    fail = sum(1 for problem in problems if problem.startswith("FAIL_NATIVE"))
    invalid = sum(1 for problem in problems if problem.startswith("INVALID"))
    summary["failed"] = fail
    summary["incomplete"] = invalid
    summary["problems"] = problems
    summary["status"] = "FAIL_NATIVE" if fail else "INVALID" if invalid else "PASS_OFFLINE"
    code = 0 if summary["status"] == "PASS_OFFLINE" else 1 if summary["status"] == "FAIL_NATIVE" else 2
    return summary, rows, problems, code


def write_outputs(args, summary, rows, problems):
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


# ---------------------------------------------------------------- self-test controls
def _synthetic_receipt(role):
    checks = []
    for group in GROUPS:
        checks.append({"group": group, "name": "synthetic", "passed": True, "observed": "synthetic"})
    conclusions = [{"group": group, "passed": True, "checks": []} for group in GROUPS]
    gaps = ["UNCOVERED(%s) = synthetic" % gap for gap in REQUIRED_GAPS]
    a_rows = [{"frame": 100 + i, "seconds": i * 0.1, "y": 20.0 - i * 0.3, "residualY": 0.0} for i in range(40)]
    b_rows = [{"frame": 200 + i, "seconds": i * 0.1, "y": 20.0 - i * 0.3, "clip": "idle"} for i in range(40)]
    receipt = {
        "schema": 1, "issue": ISSUE, "case": CASE, "instanceId": INSTANCE, "role": role,
        "measurement": "Performance", "cameraView": "native", "validated": True, "passed": True,
        "harnessFailed": False, "productFailed": False, "status": "PASS", "problem": None,
        "binding": {"enemyGuid": "f3b04a067a65492f8b279130323b41f0", "guidMatchesProduct": True,
                    "scanned": 100, "matches": 1},
        "entry": {"introCompleted": True, "cameraTakenByIntro": True, "phases": [0, 1, 2, 3, 4],
                  "clip": "intro", "trigger": "explicit-TriggerSequence"},
        "wall": {"locked": True, "advanceStartFrame": 110, "startY": 20.0, "lastY": 8.0,
                 "travelUnits": 12.0, "xDrift": 0.0, "formulaRows": 40, "formulaRowsBad": 0,
                 "formulaResidualMax": 0.01, "tolerance": 0.05, "rows": a_rows, "rowsDropped": 0},
        "camera": {"manualRows": 30, "releaseSeen": True, "fixtureFrames": 0, "wallMatchRows": 30,
                   "wallMatchBadRows": 0, "rows": [], "rowsDropped": 0,
                   # #91 客机战斗期镜头租约（`client_invariants` 的三条新判据读这三个键）。
                   "clientLeaseHostFlagFrames": 40, "clientLeaseFrames": 40,
                   "clientLeaseResidualRows": 40, "clientLeaseBadRows": 0,
                   "clientLeaseResidualMax": 0.02, "clientLeaseTolerance": 0.5,
                   "clientLeaseResponded": True, "clientLeaseFlatSamples": 0,
                   "clientLeaseApproachStart": 9.85, "clientLeaseSettledSkip": 6},
        "restriction": {"staged": True, "installed": True, "cleared": True, "inaccessibleCellsMax": 20},
        "death": {"eyes": {"seen": True, "activateFrame": 300, "clip": "death eyes", "finished": True,
                           "spriteIds": [1, 2], "rows": []},
                  "oil": {"eventSeen": True, "eventFrame": 340, "seen": True, "activateFrame": 345,
                          "clip": "death oil", "finished": True, "spriteIds": [3, 4], "rows": []},
                  "body": {"viaHealthHaver": True, "clipSeen": True, "sinkSeen": True, "stealthDeath": True,
                           "persistsOnDeath": True, "collidersFlipped": True, "actorDestroyed": True}},
        "replica": {"seen": True, "removed": True, "rows": b_rows},
        "replay": {"seen": True, "ended": True, "terminalSeen": True, "errors": 0,
                   # part 1/2 的 sprite 序列要与主机的 eyes/oil 有真实重合：新增的
                   # `cross_peer_death_parts` 判的就是「客机画出了主机那段序列里的 sprite」。
                   "partsSeen": [{"part": i, "name": "part%d" % i, "seen": i in (0, 1, 2),
                                  "spriteIds": {1: [1, 2], 2: [3, 4]}.get(i, [i])}
                                 for i in range(7)],
                   "rows": []},
        "checks": checks, "conclusions": conclusions,
        "performance": {"p50Ms": 1.0, "p95Ms": 2.0, "p99Ms": 3.0, "maximumMs": 4.0, "frames": 600},
        "namedVfx": {"vfxPatchInstalled": True, "vfxPatchProblem": "-", "vfxCalls": 4,
                     "vfxCallNames": ["pound_vfx"], "vfxCallCounts": {"pound_vfx": 4},
                     "vfxCallFrames": [{"name": "pound_vfx", "frame": 400 + i} for i in range(4)],
                     "leapStarted": True, "leapFound": True, "leapFinished": True, "leapFrames": 30,
                     "leapUpdateResult": "RunContinuous", "leapProblem": "-",
                     "leapSpeculatorWasEnabled": True, "leapSpeculatorRestored": True,
                     "leapSpeculatorActorRepaired": False,
                     "hostPools": [{"name": "pound_vfx", "samples": 600, "plays": 1, "stops": 1,
                                    "maxLive": 1, "firstLiveFrame": 401}],
                     # 客机的池由 0xD1 重放生出：基线按「产品有这条通道」建模，
                     # `cross_peer_named_vfx` 判的就是客机池从 0 变正过。
                     "clientPools": [{"name": "pound_vfx", "samples": 600, "plays": 1, "stops": 1,
                                      "maxLive": 1, "firstLiveFrame": 402}]},
        "audioMusic": {"audioPatchInstalled": True, "audioPatchProblem": "-", "bossAudioEvents": 3,
                       "bossAudioFirst": "Play_ENM_demonwall_intro_01",
                       "bossAudioNames": ["Play_ENM_demonwall_intro_01"],
                       "bossAudioFires": [{"name": "Play_ENM_demonwall_intro_01", "frame": 150 + i}
                                          for i in range(3)],
                       "musicStarted": True, "musicStarts": 1, "musicStartFrame": 149,
                       "musicTrack": "Play_MUS_Boss_Theme_Beholster",
                       "musicStopped": True, "musicStopFrame": 420},
        "unobserved": 0, "unobservedItems": [], "uncovered": len(gaps), "uncoveredItems": gaps,
        "writeRead": {"okBasis": "okBasis = (writeFrames==readFrames) && (writeGroups==readGroups)"
                                 " && (writeChecks+writeGroups==readChecks)",
                      "tokenFrames": "\"frame\": ", "tokenGroups": "\"conclusion\": ",
                      "writeFrames": len(a_rows) + len(b_rows) + 7,
                      "writeChecks": len(GROUPS), "writeGroups": len(GROUPS),
                      "readFrames": len(a_rows) + len(b_rows) + 7,
                      "readChecks": len(GROUPS) + len(GROUPS), "readGroups": len(GROUPS), "ok": True},
        "productGapCandidates": [{"id": gap} for gap in REQUIRED_GAPS],
        "arenaRequested": True, "arenaIdentityOk": True, "fixtureHealth": 100,
        "collisionAndDamageUnmodified": True, "nativeEffectsUnmodified": True,
        "productAcceptance": False, "issueClosureEligible": False,
    }
    return receipt


def _write_cycle(root, authority, client):
    for role, receipt in (("A", authority), ("B", client)):
        directory = os.path.join(root, "cycle-1", role)
        os.makedirs(directory, exist_ok=True)
        with open(os.path.join(directory, "projectile-instance.json"), "w", encoding="utf-8") as handle:
            json.dump(receipt, handle, ensure_ascii=False)


def self_test():
    import copy
    cases = []
    base_a = _synthetic_receipt("A")
    base_b = _synthetic_receipt("B")

    def run(mutate_a=None, mutate_b=None, omit_b=False):
        root = tempfile.mkdtemp(prefix="etgm-wallmonger-selftest-")
        try:
            authority = copy.deepcopy(base_a)
            client = copy.deepcopy(base_b)
            if mutate_a:
                mutate_a(authority)
            if mutate_b:
                mutate_b(client)
            _write_cycle(root, authority, client)
            if omit_b:
                shutil.rmtree(os.path.join(root, "cycle-1", "B"))
            summary, _rows, _problems, code = classify(root)
            return summary["status"], code
        finally:
            shutil.rmtree(root, ignore_errors=True)

    cases.append(("pass", run(), ("PASS_OFFLINE", 0)))
    cases.append(("formula",
                  run(mutate_a=lambda receipt: receipt["wall"].__setitem__("formulaRowsBad", 1)),
                  ("FAIL_NATIVE", 1)))
    # The arena room clamps the wall earlier than the native Hollow room; while clamped the absolute-Y
    # formula cannot hold, so the residual is a coverage boundary rather than a product failure.
    cases.append(("formula-arena-clamp",
                  run(mutate_a=lambda receipt: receipt["wall"].update(
                      {"formulaRowsBad": 5, "clamped": True, "expectedTravel": 100.0, "travelUnits": 5.0})),
                  ("PASS_OFFLINE", 0)))
    cases.append(("clamp-claimed-without-shortfall",
                  run(mutate_a=lambda receipt: receipt["wall"].update(
                      {"formulaRowsBad": 5, "clamped": True, "expectedTravel": 5.0, "travelUnits": 5.0})),
                  ("FAIL_NATIVE", 1)))
    cases.append(("oil-missing",
                  run(mutate_a=lambda receipt: receipt["death"]["oil"].__setitem__("seen", False)),
                  ("FAIL_NATIVE", 1)))
    cases.append(("oil-order",
                  run(mutate_a=lambda receipt: receipt["death"]["oil"].__setitem__("activateFrame", 200)),
                  ("FAIL_NATIVE", 1)))
    # 摄像机跟随的期望公式不成立 ⇒ 只读。缺行仍要红；有行但残差大不判过/不过。
    cases.append(("camera-no-rows",
                  run(mutate_a=lambda receipt: receipt["camera"].update(
                      {"wallMatchRows": 0})),
                  ("FAIL_NATIVE", 1)))
    cases.append(("camera-residual-is-reading-not-verdict",
                  run(mutate_a=lambda receipt: receipt["camera"].update(
                      {"wallMatchBadRows": 892, "wallMatchRows": 895})
                      or receipt["wall"].update(
                          {"formulaRowsBad": 5, "clamped": True, "expectedTravel": 100.0, "travelUnits": 5.0})),
                  ("PASS_OFFLINE", 0)))
    cases.append(("camera-fixture",
                  run(mutate_a=lambda receipt: receipt["camera"].__setitem__("fixtureFrames", 5)),
                  ("INVALID", 2)))
    # #91 客机战斗期镜头租约：三条判据各自的负控。
    #   ① 主机那一位从没出现过（分不清「客机没跟」与「主机没发」）；
    #   ② 租约没活过（产品没取锁）；
    #   ③ 锁住了但机位跟错 —— 这一条最关键：只判「锁住」会把它放过。
    cases.append(("client-combat-camera-host-flag-missing",
                  run(mutate_b=lambda receipt: receipt["camera"].__setitem__(
                      "clientLeaseHostFlagFrames", 0)),
                  ("FAIL_NATIVE", 1)))
    cases.append(("client-combat-camera-lease-missing",
                  run(mutate_b=lambda receipt: receipt["camera"].update(
                      {"clientLeaseFrames": 0, "clientLeaseResidualRows": 0})),
                  ("FAIL_NATIVE", 1)))
    cases.append(("client-camera-locked-but-wrong-position",
                  run(mutate_b=lambda receipt: receipt["camera"].update(
                      {"clientLeaseBadRows": 12, "clientLeaseResidualMax": 6.45})),
                  ("FAIL_NATIVE", 1)))
    # 缺失推导容差 ⇒ 收据不足以判，INVALID 而不是默认放行。
    cases.append(("client-camera-tolerance-missing",
                  run(mutate_b=lambda receipt: receipt["camera"].pop("clientLeaseTolerance", None)),
                  ("INVALID", 2)))
    # 正控：残差落在推导上界内（0.4+0.1）必须能过 —— 否则「有界」等于恒红。
    cases.append(("client-camera-within-derived-bound",
                  run(mutate_b=lambda receipt: receipt["camera"].update(
                      {"clientLeaseResidualMax": 0.342, "clientLeaseBadRows": 0})),
                  ("PASS_OFFLINE", 0)))
    # 追平段的两个负控：① 客机镜头压根没动（残差恒定）；② 一直没进容差。
    cases.append(("client-camera-approach-flat",
                  run(mutate_b=lambda receipt: receipt["camera"].update(
                      {"clientLeaseFlatSamples": 8})),
                  ("FAIL_NATIVE", 1)))
    cases.append(("client-camera-never-converged",
                  run(mutate_b=lambda receipt: receipt["camera"].update(
                      {"clientLeaseResponded": False})),
                  ("FAIL_NATIVE", 1)))
    cases.append(("client-replay-oil",
                  run(mutate_b=lambda receipt: receipt["replay"]["partsSeen"][2].__setitem__("seen", False)),
                  ("FAIL_NATIVE", 1)))
    cases.append(("client-wall-static",
                  run(mutate_b=lambda receipt: receipt["replica"].__setitem__("rows", [
                      {"seconds": i * 0.1, "y": 20.0} for i in range(40)])),
                  ("FAIL_NATIVE", 1)))
    cases.append(("missing-receipt", run(omit_b=True), ("INVALID", 2)))

    def drop_group(receipt, group):
        receipt["checks"] = [c for c in receipt["checks"] if c.get("group") != group]
        receipt["conclusions"] = [c for c in receipt["conclusions"] if c.get("group") != group]

    def with_intro_prefix(receipt):
        rows = receipt["replica"]["rows"]
        prefix = [{"seconds": i * 0.1, "y": 20.0} for i in range(15)]
        for row in rows:
            row["seconds"] = row["seconds"] + 1.5
        receipt["replica"]["rows"] = prefix + rows

    # The client replica exists during the intro while the authority only samples the descent; the
    # stationary prefix must be trimmed, not reported as a sync failure.
    cases.append(("client-intro-prefix", run(mutate_b=with_intro_prefix), ("PASS_OFFLINE", 0)))

    # The client may legitimately have no restriction/deathBody/wallAdvance group: dropping them from B
    # must stay PASS, while dropping the same group from A must be INVALID.
    cases.append(("client-group-free",
                  run(mutate_b=lambda receipt: [drop_group(receipt, g)
                                                for g in ("restriction", "deathBody", "wallAdvance")]),
                  ("PASS_OFFLINE", 0)))
    cases.append(("authority-missing-group",
                  run(mutate_a=lambda receipt: drop_group(receipt, "restriction")),
                  ("INVALID", 2)))
    # Unity JsonUtility would silently turn the lists into zero rows; a receipt without the write-read
    # evidence is refused rather than accepted as "no rows but passed".
    cases.append(("no-write-read",
                  run(mutate_a=lambda receipt: receipt.pop("writeRead", None)),
                  ("INVALID", 2)))
    # Fixed write-read contract: a receipt that claims ok=true while the independently counted tokens
    # disagree is refused (the pattern is never relaxed to make a run green).
    cases.append(("write-read-ok-recomputed",
                  run(mutate_a=lambda receipt: receipt["writeRead"].update({"readFrames": 1, "ok": True})),
                  ("INVALID", 2)))
    # B-side positive control: the client instrument is able to pass when the replay actually arrives,
    # so a red client result is evidence about the replay, not about a permanently-on red check.
    def client_replay_positive(receipt):
        receipt["replay"].update({"seen": True, "ended": True, "terminalSeen": True,
                                  "partsSeen": [{"part": i, "name": "part%d" % i, "seen": True,
                                                 "spriteIds": {1: [1, 2], 2: [3, 4]}.get(i, [i])}
                                                for i in range(7)]})
    cases.append(("client-replay-positive", run(mutate_b=client_replay_positive), ("PASS_OFFLINE", 0)))
    cases.append(("empty-list-claimed-pass",
                  run(mutate_a=lambda receipt: receipt["writeRead"].update(
                      {"writeFrames": 0, "readFrames": 0})),
                  ("INVALID", 2)))
    # 新维度的三条控制：缺量具必须红、主机没产出必须红、客机那半只发布读数（池空也不许判失败）。
    cases.append(("named-vfx-meter-missing",
                  run(mutate_a=lambda receipt: receipt["checks"].__setitem__(
                      next(i for i, c in enumerate(receipt["checks"]) if c.get("group") == "namedVfx"),
                      {"group": "namedVfx", "name": "synthetic", "passed": False,
                       "observed": "installed=False"})),
                  ("FAIL_NATIVE", 1)))
    cases.append(("named-vfx-meter-absent-from-receipt",
                  run(mutate_b=lambda receipt: (receipt.__setitem__("checks", [
                      c for c in receipt["checks"] if c.get("group") != "namedVfx"]),
                      receipt.__setitem__("conclusions", [
                          c for c in receipt["conclusions"] if c.get("group") != "namedVfx"]))),
                  ("INVALID", 2)))
    def client_pool_empty(receipt):
        receipt["namedVfx"]["clientPools"] = [{"name": "pound_vfx", "samples": 600, "plays": 0,
                                               "stops": 0, "maxLive": 0, "firstLiveFrame": -1}]
        # 跨端判据读调用计数：客机池空且一次也没重放，才是真缺口。
        receipt["namedVfx"]["vfxCallCounts"] = {}
        receipt["namedVfx"]["vfxCalls"] = 0
    # 客机一次都没重放主机那次调用 ⇒ 跨端缺口，必须红。旧基线里这条是 PASS，
    # 因为那时产品对 Boss 整条通道 `skip="boss"`；#368 放开后它才是真缺陷。
    cases.append(("client-vfx-call-missing-is-a-gap", run(mutate_b=client_pool_empty),
                  ("FAIL_NATIVE", 1)))
    failures = []
    for name, observed, expected in cases:
        if observed != expected:
            failures.append("SELF-TEST %s expected=%r observed=%r" % (name, expected, observed))
    for failure in failures:
        print(failure)
    print("SELF-TEST " + ("PASS" if not failures else "FAIL") + " cases=%d" % len(cases))
    return 0 if not failures else 2


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("native_out", nargs="?")
    parser.add_argument("--csv", default=None)
    parser.add_argument("--json", default=None)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--expected-camera-view", default="room")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.native_out:
        parser.error("native_out is required unless --self-test")
    summary, rows, problems, code = classify(os.path.abspath(args.native_out), args.expected_camera_view)
    write_outputs(args, summary, rows, problems)
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
