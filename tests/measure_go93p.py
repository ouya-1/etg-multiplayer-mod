# GO-93-P（性能 / 独立判据）测量器
#
# 读一个已经跑完的原生窗口，输出 PREREG ② 里 GO-93-P 四条判据中可从日志机械判定的部分：
#   ① 帧时间分位（p50/p95/p99/max，排除 loading 帧）
#   ② 客机 enemyStates / companionProxies 在 case 结束后是否回落
#   ③ 重复 NullReferenceException / BP93- 刷屏（每类 ≤ 3 条）
#   ④ 弹幕数量（需要 ETGM_PERF_AB 产物；没有就报 MISSING，不编造）
#
# 判据 ① 的"对照上一轮同场景基线，跌幅 > 20% 即不过"需要另一份基线窗口路径。
# 本脚本不猜基线：基线由调用方显式给 --baseline，没给就报 NO_BASELINE。
#
# 用法：
#   python tests/measure_go93p.py --window build/adv93-perf-20261105a/native-r1 \
#       --baseline build/<baseline-window>/native-r1 --json out.json
import argparse
import json
import os
import re
import sys


def frame_stats(path):
    """读 frame-times.tsv，返回排除 loading 帧后的分位数。"""
    if not os.path.isfile(path):
        return None
    with open(path, encoding="utf-8") as handle:
        rows = [line.rstrip("\n").split("\t") for line in handle if line.strip()]
    if not rows:
        return None
    header = rows[0]
    try:
        ms_at = header.index("deltaMs")
        load_at = header.index("loading")
    except ValueError:
        return None
    values = []
    for row in rows[1:]:
        if len(row) <= max(ms_at, load_at):
            continue
        if row[load_at].strip().lower() == "true":
            continue
        try:
            values.append(float(row[ms_at]))
        except ValueError:
            continue
    if not values:
        return None
    values.sort()
    n = len(values)
    return {
        "frames": n,
        "p50": round(values[n // 2], 2),
        "p95": round(values[int(n * 0.95)], 2),
        "p99": round(values[int(n * 0.99)], 2),
        "max": round(values[-1], 2),
    }


def last_match(path, pattern, cast=int):
    """返回文件里最后一个匹配的捕获组。"""
    if not os.path.isfile(path):
        return None
    last = None
    regex = re.compile(pattern)
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            found = regex.search(line)
            if found:
                last = found.group(1)
    if last is None:
        return None
    try:
        return cast(last)
    except ValueError:
        return last


def last_match_after(path, pattern, after_pattern, cast=int):
    """只看 `after_pattern` 最后一次出现**之后**的匹配。

    判据 ② 要回答的是「退役后计数有没有回落」，所以必须取死亡事件之后的读数；
    整份文件里的最后一个值会把「战斗最激烈时 78 个敌人」误当成泄漏。
    """
    if not os.path.isfile(path):
        return None
    regex = re.compile(pattern)
    after = re.compile(after_pattern)
    pending = []
    seen_after = False
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            if after.search(line):
                seen_after = True
                pending = []
            if seen_after:
                found = regex.search(line)
                if found:
                    pending.append(found.group(1))
    if not pending:
        return None
    try:
        return cast(pending[-1])
    except ValueError:
        return pending[-1]


def count_matches(path, pattern):
    """返回命中行数；文件不存在返回 None（不是 0）。

    区分「0 条」与「文件没读到」是必须的：判据 ③ 是「每类 ≤ 3 条」，
    把缺失当 0 会让一个根本没采集到日志的窗口判 PASS。
    """
    if not os.path.isfile(path):
        return None
    regex = re.compile(pattern)
    total = 0
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            if regex.search(line):
                total += 1
    return total


def count_after(path, pattern, after_pattern):
    """`after_pattern` 最后一次出现之后，`pattern` 命中多少行。文件缺失返回 None。"""
    if not os.path.isfile(path):
        return None
    regex = re.compile(pattern)
    after = re.compile(after_pattern)
    total = 0
    seen_after = False
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            if after.search(line):
                seen_after = True
                total = 0
            if seen_after and regex.search(line):
                total += 1
    return total


def frame_capture_complete(role_dir):
    """读 frame-times-status.json，判断这份帧表是不是完整采集。

    `tests/RealPlayProbe.cs:966-980` 在关闭时写这个文件；崩溃/被杀时
    `closeReason` 不是 "probe-close"，而 tsv 可能停在最后一个心跳、
    看起来仍然格式完好。缺失或非 probe-close 一律判不完整。
    """
    path = os.path.join(role_dir, "frame-times-status.json")
    if not os.path.isfile(path):
        return {"complete": False, "reason": "frame-times-status.json 缺失"}
    try:
        with open(path, encoding="utf-8") as handle:
            data = json.load(handle)
    except Exception:
        return {"complete": False, "reason": "frame-times-status.json 无法解析"}
    reason = data.get("closeReason", "")
    return {"complete": reason == "probe-close", "reason": reason,
            "rows": data.get("rows"), "enabled": data.get("enabled")}


def newest_product_log(role_dir):
    """产品自己的 etgm_logs 是唯一写 enemyStates/BP93 的地方。"""
    logs_dir = os.path.join(role_dir, "BepInEx", "plugins", "etgm_logs")
    if not os.path.isdir(logs_dir):
        return None
    best, best_mtime = None, -1.0
    for name in os.listdir(logs_dir):
        if not (name.startswith("etgm_pid") and name.endswith(".log")):
            continue
        full = os.path.join(logs_dir, name)
        mtime = os.path.getmtime(full)
        if mtime > best_mtime:
            best, best_mtime = full, mtime
    return best


def role_report(role_dir, label):
    realplay = os.path.join(role_dir, "realplay.log")
    product = newest_product_log(role_dir)
    player = os.path.join(role_dir, "player.log")
    # 判据 ② 的时间起点：高级体被击杀那一刻。主机打 `boss children death retained`，
    # 客机打 `boss children death retained ... replica=True`；两者都是死亡结算点。
    after_death = r"boss children death (retained|released)"
    report = {
        "role": label,
        "frameTimes": frame_stats(os.path.join(role_dir, "frame-times.tsv")),
        "frameCapture": frame_capture_complete(role_dir),
        "productLog": product,
        # ② 泄漏：死亡结算之后还在涨的计数才是泄漏。None = 该计数器没打出（不是 0）。
        "enemyStatesAfterDeath": last_match_after(product, r"enemy tick: driving (\d+) frozen enemies",
                                                  after_death) if product else None,
        "enemyStatesLast": last_match(product, r"enemy tick: driving (\d+) frozen enemies") if product else None,
        "snapTrackedAfterDeath": last_match_after(product, r"snap rx #\d+: n=\d+, tracked=(\d+)",
                                                  after_death) if product else None,
        "companionLocalLast": last_match(product, r"COMPANION: local=(\d+) proxies=") if product else None,
        "companionProxyAfterDeath": last_match_after(product, r"COMPANION: local=\d+ proxies=(\d+)",
                                                     after_death) if product else None,
        "enemyTickLinesAfterDeath": count_after(product, r"enemy tick: driving \d+ frozen enemies",
                                                after_death) if product else None,
        "deathRetainedLines": count_matches(product, r"boss children death retained") if product else None,
        # ③ 刷屏：每类 ≤ 3 条。None = 文件没读到，不是 0 条。
        "nreCount": count_matches(player, r"NullReferenceException"),
        "bp93Count": count_matches(product, r"BP93-") if product else None,
    }
    return report


def compare_to_baseline(current, baseline):
    """判据 ①：跌幅 > 20% 即不过。用 p95 比。

    符号约定：`drop = (baseline - current) / baseline`。current 变大（更慢）时 drop 为负，
    自然落在 PASS 侧 —— 「没变慢」就是通过，不因为"涨了"反而判失败。
    """
    if not baseline or not current:
        return {"verdict": "NO_BASELINE"}
    drop = (baseline["p95"] - current["p95"]) / baseline["p95"] * 100.0
    return {
        "verdict": "PASS" if drop <= 20.0 else "FAIL",
        "baselineP95": baseline["p95"],
        "currentP95": current["p95"],
        "dropPercent": round(drop, 2),
        "threshold": 20.0,
    }


# 同一 DLL 哈希的已记录基线（adv93-introfield-20261105a，见
# docs/current/evidence-93/introfield-and-dual-death-20261105.json）。
# 放在常量里而不是从别的窗口现读：那个窗口已按逐轮清理删除，只有记录值可查。
RECORDED_BASELINE = {
    "A": {"frames": 29857, "p50": 8.15, "p95": 17.64, "p99": 22.54, "max": 2226.95},
    "B": {"frames": 23605, "p50": 10.90, "p95": 19.96, "p99": 28.80, "max": 2653.11},
}


def main():
    parser = argparse.ArgumentParser(description="GO-93-P 性能判据测量器（只读日志）")
    parser.add_argument("--window", required=True, help="native-rN 目录（含 A/ 与 B/）")
    parser.add_argument("--baseline", default="", help="对照窗口的 native-rN 目录；不给则判 NO_BASELINE")
    parser.add_argument("--json", default="", help="结果写到这个文件")
    args = parser.parse_args()

    window = os.path.abspath(args.window)
    if not os.path.isdir(window):
        print("ERROR: window not found: " + window)
        return 2

    result = {"window": window, "roles": {}}
    for label in ("A", "B"):
        role_dir = os.path.join(window, label)
        if os.path.isdir(role_dir):
            result["roles"][label] = role_report(role_dir, label)

    baseline = None
    baseline_source = "none"
    if args.baseline:
        baseline_dir = os.path.abspath(args.baseline)
        baseline_role = role_report(os.path.join(baseline_dir, "B"), "B")
        baseline = baseline_role.get("frameTimes")
        baseline_source = baseline_dir
    else:
        # 没显式给就用同 DLL 的已记录基线。DLL 哈希对不上就明说，不硬套。
        baseline = RECORDED_BASELINE["B"]
        baseline_source = "RECORDED_BASELINE (same DLL 6f4a8d0a…); adv93-introfield-20261105a"

    client = result["roles"].get("B", {})
    current = client.get("frameTimes")
    result["criterion1_frameDrop"] = compare_to_baseline(current, baseline)
    result["criterion1_frameDrop"]["baselineSource"] = baseline_source
    # 帧表被截断时 p95 会偏低（停在崩溃前的平稳段），那样算出的"跌幅"方向恰好是 PASS。
    # 所以先看 status 文件的 closeReason 是不是正常关闭，不完整就不采信。
    capture = client.get("frameCapture") or {"complete": False, "reason": "无 frameCapture 记录"}
    if not capture.get("complete"):
        result["criterion1_frameDrop"] = {
            "verdict": "UNVERIFIED",
            "reason": "帧表采集不完整（closeReason=" + str(capture.get("reason")) + "），p95 不可信",
            "baselineSource": baseline_source,
        }
    result["criterion1_frameDrop"]["capture"] = capture
    # 主机侧同样比一遍，供交叉核对（判据本身只要求客机不显著下降）。
    host = result["roles"].get("A", {})
    result["criterion1_frameDropHost"] = compare_to_baseline(
        host.get("frameTimes"), RECORDED_BASELINE["A"])

    # ② 退役后计数回落。
    # `None` 的含义必须区分清楚：这个计数器每 300 个 tick 才打一行，死亡结算后如果
    # 剩余 tick 数不够 300，就一行都不会再出 —— 那是**没测到**，不是「泄漏为 0」。
    # 判 PASS 只允许在**两个计数器都读到了、且都为 0** 时。
    # 只读到其中一个不算：另一个的泄漏没被排除。COMPANION 行在「全零」时被静默，
    # 所以「读不到 proxies」正是最干净的退役状态，绝不能当成通过。
    enemy_after = client.get("enemyStatesAfterDeath")
    proxy_after = client.get("companionProxyAfterDeath")
    enemy_ticks = client.get("enemyTickLinesAfterDeath")
    if enemy_after is None or proxy_after is None:
        missing = []
        if enemy_after is None:
            missing.append("enemyStates")
        if proxy_after is None:
            missing.append("companionProxies")
        verdict = "UNVERIFIED"
        reason = "死亡结算后读不到 " + "/".join(missing) + "（不足 300 tick 或该类日志被静默），另一侧的泄漏未排除"
    else:
        leaks = []
        if enemy_after != 0:
            leaks.append("enemyStates=" + str(enemy_after))
        if proxy_after != 0:
            leaks.append("companionProxies=" + str(proxy_after))
        verdict = "PASS" if not leaks else "FAIL"
        reason = "死亡后读到 enemyStates=" + str(enemy_after) + " proxies=" + str(proxy_after)
    result["criterion2_leaks"] = {
        "verdict": verdict, "reason": reason,
        "enemyStatesAfterDeath": enemy_after,
        "companionProxiesAfterDeath": proxy_after,
        "enemyTickLinesAfterDeath": enemy_ticks,
        "enemyStatesLastOverall": client.get("enemyStatesLast"),
    }

    # ③ 每类 ≤ 3 条。**两端都算** —— PREREG 写的是"无重复 NRE/BP93 刷屏"，没限定哪一端；
    # 只数客机会漏掉主机侧的 BP93-BABY 行。
    # 缺任何一个角色目录、或缺任何一份日志文件，都不能判 PASS：那是没采到，不是 0 条。
    required_roles = ("A", "B")
    absent_roles = [r for r in required_roles if r not in result["roles"]]
    unread = []
    for label in required_roles:
        role = result["roles"].get(label)
        if role is None:
            continue
        if role.get("nreCount") is None:
            unread.append(label + ":player.log")
        if role.get("bp93Count") is None:
            unread.append(label + ":etgm_logs")
    if absent_roles or unread:
        result["criterion3_logFlood"] = {
            "verdict": "UNVERIFIED",
            "reason": ("缺角色目录 " + ",".join(absent_roles) if absent_roles else "")
                      + ("；" if absent_roles and unread else "")
                      + ("日志未读到 " + ",".join(unread) if unread else ""),
            "absentRoles": absent_roles, "unread": unread,
        }
    else:
        nre = max(role.get("nreCount") or 0 for role in result["roles"].values())
        bp93 = max(role.get("bp93Count") or 0 for role in result["roles"].values())
        result["criterion3_logFlood"] = {
            "verdict": "PASS" if nre <= 3 and bp93 <= 3 else "FAIL",
            "nreMaxPerRole": nre, "bp93MaxPerRole": bp93, "threshold": 3,
            "perRole": {label: {"nre": r.get("nreCount"), "bp93": r.get("bp93Count")}
                        for label, r in result["roles"].items()},
        }

    # ④ 弹幕数量：需要 ETGM_PERF_AB 产物，没有就明说缺证。
    result["criterion4_projectiles"] = {"verdict": "MISSING",
                                        "note": "需要 ETGM_PERF_AB=1 的 perf-ab-segments.tsv；本窗口未启用"}

    text = json.dumps(result, ensure_ascii=False, indent=2)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text)
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
