# GO-93-P ④「弹幕数量与原生一致（不得减弹/降特效换性能）」的判定器。
#
# 为什么要分布而不是逐点相等：两端 `realplay.log` 的时间前缀是各自进程的
# `Time.realtimeSinceStartup`（tests/RealPlayProbe.cs:852），原点不同，
# 所以 `ADVDRAGUN-PROJ t=... n=...` 不能按时间戳直接配对。
# 但判据问的是「客机是不是少见了弹幕」，那是**分布**问题：
# 如果客机因为省性能而减弹，它的计数分布会整体低于主机。
# 所以比：样本数、分位、以及客机 p50/p95 相对主机的比例。
#
# 判据阈值（写死，跑完不改）：客机中位数不得低于主机的 80%。
# 低于 80% 就说明客机系统性少见了弹，那正是本判据要排除的。
#
# 用法：python -I tests/analyze_go93p_projectiles.py --window build/xxx/native-r1 --json out.json
import argparse
import json
import os
import re
import sys

FLOOR_PERCENT = 80.0
PROJ_LINE = re.compile(r"ADVDRAGUN-PROJ t=([0-9.]+) n=(-?\d+)")


def read_series(path):
    """读一个角色的 ADVDRAGUN-PROJ 序列。文件缺失返回 None（不是空列表）。"""
    if not os.path.isfile(path):
        return None
    series = []
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            found = PROJ_LINE.search(line)
            if not found:
                continue
            try:
                series.append(int(found.group(2)))
            except ValueError:
                continue
    return series


def stats(series):
    if not series:
        return None
    usable = [v for v in series if v >= 0]
    if not usable:
        return {"samples": len(series), "readable": 0, "note": "全部 n=-1（读数失败）"}
    usable.sort()
    n = len(usable)
    return {
        "samples": len(series),
        "readable": n,
        "min": usable[0],
        "p50": usable[n // 2],
        "p95": usable[int(n * 0.95)],
        "max": usable[-1],
        "mean": round(sum(usable) / n, 2),
    }


def main():
    parser = argparse.ArgumentParser(description="GO-93-P ④ 弹幕分布对比（只读日志）")
    parser.add_argument("--window", required=True, help="native-rN 目录（含 A/ 与 B/）")
    parser.add_argument("--json", default="")
    args = parser.parse_args()

    window = os.path.abspath(args.window)
    if not os.path.isdir(window):
        print("ERROR: window not found")
        return 2

    host_series = read_series(os.path.join(window, "A", "realplay.log"))
    client_series = read_series(os.path.join(window, "B", "realplay.log"))

    result = {"window": window, "floorPercent": FLOOR_PERCENT,
              "host": stats(host_series), "client": stats(client_series)}

    # 缺一端就 UNVERIFIED —— 没数据不等于一致。
    if not result["host"] or not result["client"]:
        result["verdict"] = "UNVERIFIED"
        result["reason"] = "一端或两端的 ADVDRAGUN-PROJ 序列为空/缺失"
    else:
        host_p50 = result["host"].get("p50")
        client_p50 = result["client"].get("p50")
        host_max = result["host"].get("max")
        client_max = result["client"].get("max")
        if None in (host_p50, client_p50) or host_p50 <= 0:
            result["verdict"] = "UNVERIFIED"
            result["reason"] = "基线不可用（主机 p50 为 0 或缺失）"
        else:
            ratio = round(client_p50 / host_p50 * 100.0, 1)
            max_ratio = round(client_max / host_max * 100.0, 1) if host_max else None
            result["medianRatioPercent"] = ratio
            result["peakRatioPercent"] = max_ratio
            result["verdict"] = "PASS" if ratio >= FLOOR_PERCENT else "FAIL"
            result["reason"] = ("客机中位数 " + str(client_p50) + " / 主机 " + str(host_p50)
                                + " = " + str(ratio) + "%（阈 " + str(FLOOR_PERCENT) + "%）")

    text = json.dumps(result, ensure_ascii=False, indent=2)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text)
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
