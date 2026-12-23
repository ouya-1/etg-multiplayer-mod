#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#85 Ammoconda/Bashellisk 表现收据独立复算器。

判据与 etg-test-lab/offline/World/RealPlayBossPresentationAmmocondaChecks.cs 同一口径，但**独立实现**：
驱动写 receipts（facts）+ frames（逐帧主机节段/客机部件），本脚本只读这些原始文件复算，
不信任驱动自己写的 verdict。

用法：
  py -3 -B etg-test-lab/offline/Gameplay/analyze_ammoconda_receipts.py --self-test
  py -3 -B etg-test-lab/offline/Gameplay/analyze_ammoconda_receipts.py --offline
  py -3 -B etg-test-lab/offline/Gameplay/analyze_ammoconda_receipts.py --root <run>/ammoconda/run-<cand8>-s<sec>-r<rep> --write
  （收据根就是驱动两端共享的 windowDir：<run>/ammoconda/run-<cand8>-s<sec>-r<rep>；不是 <run>/ammoconda 本身）

退出码：0 = PASS；1 = FAIL（判据不成立）；2 = INVALID（输入/契约不成立）。
"""
import argparse
import copy
import glob
import json
import math
import os
import sys

POS_TOLERANCE = 1.0
MATCH_RATE_MINIMUM = 0.99
COLOR_TOLERANCE = 8
TIME_TOLERANCE = 0.06
EXPECTED_CASES = ("n1", "n2", "n3", "n4", "n5")
REQUIRED_UNCOVERED = (
    "product-gap:ammoconda-feed-pickupcr",
    "product-gap:client-boss-intro-gull-only",
)


def load_receipts(root):
    receipts = {}
    for path in glob.glob(os.path.join(root, "ammoconda-*-c*-[AB].json")):
        try:
            with open(path, "r", encoding="utf-8") as handle:
                data = json.load(handle)
        except Exception as error:  # noqa: BLE001 - 输入不成立要如实报
            return None, "receipt-unreadable:%s:%s" % (os.path.basename(path), error)
        key = (data.get("case"), data.get("cycle"), data.get("role"))
        receipts[key] = data
    return receipts, None


def load_frames(root):
    frames = {}
    for path in glob.glob(os.path.join(root, "ammoconda-*-c*-[AB]-frames.tsv")):
        name = os.path.basename(path)
        parts = name.split("-")
        # ammoconda-<case>-c<cycle>-<role>-frames.tsv
        case = parts[1]
        cycle = int(parts[2][1:])
        role = parts[3]
        rows = []
        with open(path, "r", encoding="utf-8") as handle:
            for line in handle:
                fields = line.strip().split("\t")
                if len(fields) < 14:
                    continue
                try:
                    rows.append({
                        "side": fields[0], "t": float(fields[1]), "index": int(fields[2]),
                        "x": float(fields[3]), "y": float(fields[4]), "sprite": int(fields[5]),
                        "flipx": fields[6] == "1", "flipy": fields[7] == "1",
                        "r": int(fields[8]), "g": int(fields[9]), "b": int(fields[10]), "a": int(fields[11]),
                        "headx": float(fields[12]), "heady": float(fields[13]),
                    })
                except ValueError:
                    continue
        frames[(case, cycle, role)] = rows
    return frames


def percentile(values, fraction):
    if not values:
        return 0.0
    ordered = sorted(values)
    index = min(len(ordered) - 1, max(0, int(math.ceil(fraction * len(ordered))) - 1))
    return ordered[index]


def group_by_time(rows):
    samples = {}
    for row in rows:
        bucket = round(row["t"] * 20.0) / 20.0
        samples.setdefault(bucket, []).append(row)
    return samples


WARMUP_SECONDS = 1.0


def cross_compare(host_rows, client_rows):
    """主机节段 vs 客机部件的同时间比较：数量吻合率、位置 p95、sprite/flip/颜色一致率。

    位置比较用**相对头部的偏移**（客机部件位置 = 客机头部位置 + 平滑偏移），避免把姿态插值
    的头部滞后算成节段错误；窗口前 WARMUP_SECONDS 秒是 0xAC/0x10 首次到达的暖机，不计入。
    """
    host_rows = [row for row in host_rows if row["t"] >= WARMUP_SECONDS]
    client_rows = [row for row in client_rows if row["t"] >= WARMUP_SECONDS]
    host_samples = group_by_time(host_rows)
    client_samples = group_by_time(client_rows)
    host_times = sorted(host_samples.keys())
    if not host_times or not client_samples:
        return None
    count_total = 0
    count_match = 0
    pos_errors = []
    sprite_total = 0
    sprite_match = 0
    flip_total = 0
    flip_match = 0
    color_total = 0
    color_match = 0
    for client_time in sorted(client_samples.keys()):
        nearest = min(host_times, key=lambda value: abs(value - client_time))
        if abs(nearest - client_time) > TIME_TOLERANCE:
            continue
        host_parts = sorted(host_samples[nearest], key=lambda row: row["index"])
        client_parts = sorted(client_samples[client_time], key=lambda row: row["index"])
        count_total += 1
        if len(host_parts) == len(client_parts):
            count_match += 1
        for index in range(min(len(host_parts), len(client_parts))):
            host = host_parts[index]
            client = client_parts[index]
            host_rel_x = host["x"] - host["headx"]
            host_rel_y = host["y"] - host["heady"]
            client_rel_x = client["x"] - client["headx"]
            client_rel_y = client["y"] - client["heady"]
            pos_errors.append(math.hypot(host_rel_x - client_rel_x, host_rel_y - client_rel_y))
            sprite_total += 1
            if host["sprite"] == client["sprite"]:
                sprite_match += 1
            flip_total += 1
            if host["flipx"] == client["flipx"] and host["flipy"] == client["flipy"]:
                flip_match += 1
            color_total += 1
            if (abs(host["r"] - client["r"]) <= COLOR_TOLERANCE
                    and abs(host["g"] - client["g"]) <= COLOR_TOLERANCE
                    and abs(host["b"] - client["b"]) <= COLOR_TOLERANCE
                    and abs(host["a"] - client["a"]) <= COLOR_TOLERANCE):
                color_match += 1
    if count_total == 0 or sprite_total == 0:
        return None
    return {
        "countRate": count_match / float(count_total),
        "posP95": percentile(pos_errors, 0.95),
        "spriteRate": sprite_match / float(sprite_total),
        "flipRate": flip_match / float(flip_total),
        "colorRate": color_match / float(color_total),
        "samples": count_total,
        "pairs": sprite_total,
    }


def fact_int(receipt, key, default=-1):
    try:
        return int(receipt["facts"].get(key, default))
    except (KeyError, TypeError, ValueError):
        return default


def fact_bool(receipt, key):
    return str(receipt.get("facts", {}).get(key, "")).lower() == "true"


def judge(receipts, frames, write_rows=None):
    """返回 (ok, rows, reason)。rows 是逐 (case,cycle) 的复算行。"""
    rows = []
    failures = []
    selectors = {str(receipt.get("selector", "")) for receipt in receipts.values()}
    if "ammoconda-fed" in selectors and not any(key[0] == "n3" for key in receipts):
        failures.append("missing-fed-receipts")
    cycles = sorted({key[1] for key in receipts})
    if not cycles:
        return False, rows, "no-receipts"
    for cycle in cycles:
        for case in EXPECTED_CASES:
            host = receipts.get((case, cycle, "A"))
            client = receipts.get((case, cycle, "B"))
            present = (case, cycle) in {key[:2] for key in receipts}
            if not present:
                continue  # normal 周期没有 n3，属预期
            if host is None or client is None:
                failures.append("%s/c%d:missing-role" % (case, cycle))
                continue
            for side, receipt in (("A", host), ("B", client)):
                prefix = "%s/c%d/%s" % (case, cycle, side)
                if not str(receipt.get("verdict", "")).startswith("PASS"):
                    failures.append(prefix + ":driver-verdict:" + str(receipt.get("verdict")))
                if int(receipt.get("windowFrames", 0) or 0) <= 0:
                    failures.append(prefix + ":window-empty")
            host_rows = frames.get((case, cycle, "A"), [])
            client_rows = frames.get((case, cycle, "B"), [])
            compare = cross_compare(host_rows, client_rows)
            row = {
                "case": case,
                "cycle": cycle,
                "hostFrames": len(host_rows),
                "clientFrames": len(client_rows),
                "hostBodyPeak": fact_int(host, "hostBodyPeak"),
                "clientPartPeak": fact_int(client, "clientPartPeak"),
                "hostGrowDelta": fact_int(host, "hostGrowDelta"),
                "clientGrowFrames": fact_int(client, "clientGrowFrames"),
                "hostSegmentGone": fact_int(host, "hostSegmentGone"),
                "clientDeathPartPeak": fact_int(client, "clientDeathPartPeak"),
                "clientResidue": fact_int(client, "clientResidue"),
                "countRate": None if compare is None else round(compare["countRate"], 4),
                "posP95": None if compare is None else round(compare["posP95"], 4),
                "spriteRate": None if compare is None else round(compare["spriteRate"], 4),
                "flipRate": None if compare is None else round(compare["flipRate"], 4),
                "colorRate": None if compare is None else round(compare["colorRate"], 4),
                "samples": 0 if compare is None else compare["samples"],
            }
            rows.append(row)
            prefix = "%s/c%d" % (case, cycle)
            if case in ("n1", "n2"):
                if compare is None:
                    failures.append(prefix + ":no-cross-samples")
                else:
                    if compare["samples"] < 5:
                        failures.append(prefix + ":too-few-samples")
                    if compare["countRate"] < MATCH_RATE_MINIMUM:
                        failures.append(prefix + ":count-rate")
                    if compare["posP95"] > POS_TOLERANCE:
                        failures.append(prefix + ":pos-p95")
                    if compare["spriteRate"] < MATCH_RATE_MINIMUM:
                        failures.append(prefix + ":sprite-rate")
                    if compare["flipRate"] < MATCH_RATE_MINIMUM:
                        failures.append(prefix + ":flip-rate")
                    if compare["colorRate"] < MATCH_RATE_MINIMUM:
                        failures.append(prefix + ":color-rate")
            elif case == "n3":
                if fact_int(host, "hostPickupPeak") < 1:
                    failures.append(prefix + ":no-pickup")
                if fact_int(host, "hostGrowDelta") < 1:
                    failures.append(prefix + ":no-grow")
                if not fact_bool(host, "hostBiteOpenSeen"):
                    failures.append(prefix + ":no-bite-open")
                if fact_int(client, "clientGrowFrames") < 0:
                    failures.append(prefix + ":client-no-grow")
                if fact_int(client, "clientPartPeak") < max(1, fact_int(host, "hostBodyPeak") - 1):
                    failures.append(prefix + ":client-part-lag")
            elif case == "n4":
                if fact_int(host, "hostSegmentGone") < 1:
                    failures.append(prefix + ":host-no-segment-death")
                if not fact_bool(host, "hostActorGone"):
                    failures.append(prefix + ":host-actor-not-gone")
                if fact_int(client, "clientDeathPartPeak") < 1:
                    failures.append(prefix + ":client-no-death-parts")
            elif case == "n5":
                if not fact_bool(host, "hostActorGone"):
                    failures.append(prefix + ":host-actor-still-there")
                if fact_int(client, "clientResidue") != 0:
                    failures.append(prefix + ":client-residue")
    if write_rows is not None:
        write_rows.extend(rows)
    if failures:
        return False, rows, ";".join(failures[:12])
    return True, rows, "ok"


def write_tsv(path, rows):
    columns = ["case", "cycle", "hostFrames", "clientFrames", "hostBodyPeak", "clientPartPeak",
               "hostGrowDelta", "clientGrowFrames", "hostSegmentGone", "clientDeathPartPeak",
               "clientResidue", "countRate", "posP95", "spriteRate", "flipRate", "colorRate", "samples"]
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\t".join(columns) + "\n")
        for row in rows:
            handle.write("\t".join("-" if row.get(column) is None else str(row.get(column))
                                   for column in columns) + "\n")


def synthetic_dataset():
    host_rows = []
    client_rows = []
    for step in range(40):
        t = step * 0.05
        for index in range(2):
            host_rows.append({"side": "H", "t": t, "index": index, "x": 1.0 + index, "y": 3.0,
                              "sprite": 10 + index, "flipx": False, "flipy": False,
                              "r": 200, "g": 200, "b": 200, "a": 255, "headx": 0.0, "heady": 1.0})
            client_rows.append({"side": "C", "t": t, "index": index, "x": 1.0 + index, "y": 3.0,
                                "sprite": 10 + index, "flipx": False, "flipy": False,
                                "r": 200, "g": 200, "b": 200, "a": 255, "headx": 0.0, "heady": 1.0})
    receipts = {}
    for cycle in (1, 2):
        for case in EXPECTED_CASES:
            host_facts = {"windowFrames": "40", "hostBodyPeak": "3", "hostBodyFirst": "3",
                          "hostGrowDelta": "1", "hostPickupPeak": "1", "hostBiteOpenSeen": "true",
                          "hostSegmentGone": "2", "hostSegmentTotal": "2", "hostActorGone": "true"}
            client_facts = {"windowFrames": "40", "clientPartPeak": "2", "clientPartFirst": "2",
                            "clientGrowFrames": "12", "clientDeathPartPeak": "3", "clientResidue": "0"}
            receipts[(case, cycle, "A")] = {"case": case, "cycle": cycle, "role": "A",
                                            "windowFrames": 40, "verdict": "PASS", "facts": host_facts}
            receipts[(case, cycle, "B")] = {"case": case, "cycle": cycle, "role": "B",
                                            "windowFrames": 40, "verdict": "PASS", "facts": client_facts}
    frames = {}
    for cycle in (1, 2):
        for case in EXPECTED_CASES:
            frames[(case, cycle, "A")] = host_rows
            frames[(case, cycle, "B")] = client_rows
    return receipts, frames


def run_self_test():
    receipts, frames = synthetic_dataset()
    ok, _rows, reason = judge(receipts, frames)
    if not ok:
        print("SELF-TEST FAIL: positive control rejected: " + reason)
        return 1
    print("SELF-TEST positive control: PASS")
    negatives = []

    mutated = copy.deepcopy(receipts)
    for key in mutated:
        mutated[key]["windowFrames"] = 0
        mutated[key]["facts"]["windowFrames"] = "0"
        mutated[key]["verdict"] = "INVALID(window-empty)"
    negatives.append(("window-empty", mutated, frames))

    mutated = copy.deepcopy(receipts)
    for key in mutated:
        if key[0] == "n3":
            mutated[key]["facts"]["hostGrowDelta"] = "0"
    negatives.append(("feed-no-grow", mutated, frames))

    mutated = copy.deepcopy(receipts)
    for key in mutated:
        if key[0] == "n4":
            mutated[key]["facts"]["clientDeathPartPeak"] = "0"
    negatives.append(("death-no-client-parts", mutated, frames))

    mutated = copy.deepcopy(receipts)
    broken_frames = dict(frames)
    for key in list(broken_frames):
        if key[2] == "B":
            broken_frames[key] = [dict(row, x=row["x"] + 5.0) for row in broken_frames[key]]
    negatives.append(("pose-desync", mutated, broken_frames))

    for name, negative_receipts, negative_frames in negatives:
        ok, _rows, reason = judge(negative_receipts, negative_frames)
        if ok:
            print("SELF-TEST FAIL: negative control accepted: " + name)
            return 1
        print("SELF-TEST negative control rejected as expected: %s (%s)" % (name, reason.split(";")[0]))
    print("SELF-TEST PASS")
    return 0


def run_offline(root):
    project = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
    record_path = os.path.join(project, "etg-test-lab", "fixtures", "projectile-instances", "boss-presentation-ammoconda.json")
    problems = []
    if not os.path.isfile(record_path):
        problems.append("instance-record-missing")
        record = {}
    else:
        with open(record_path, "r", encoding="utf-8") as handle:
            record = json.load(handle)
        if record.get("schema") != 1:
            problems.append("schema")
        if record.get("issue_id") != 85:
            problems.append("issue")
        entry = record.get("native_entry", {})
        if entry.get("admitted") is not True:
            problems.append("admitted")
        if entry.get("instance") != "boss-presentation-ammoconda":
            problems.append("instance-id")
        for key in ("script", "checks", "analyzer"):
            value = entry.get(key) or ""
            if not value or not os.path.isfile(os.path.join(project, value)):
                problems.append("missing:" + key)
        uncovered = "\n".join(record.get("uncovered_declared", []))
        for slug in REQUIRED_UNCOVERED:
            if slug not in uncovered:
                problems.append("uncovered:" + slug)
    fixtures = os.path.join(project, "etg-test-lab", "fixtures", "boss-presentation", "ammoconda")
    for name in ("catalog.json", "ammoconda-normal.json", "ammoconda-fed.json"):
        path = os.path.join(fixtures, name)
        if not os.path.isfile(path):
            problems.append("fixture-missing:" + name)
            continue
        with open(path, "r", encoding="utf-8") as handle:
            data = json.load(handle)
        if name != "catalog.json":
            if not data.get("cells"):
                problems.append("fixture-cells:" + name)
            if data.get("test_id") not in ("boss-presentation/ammoconda-normal", "boss-presentation/ammoconda-fed"):
                problems.append("fixture-test-id:" + name)
    if problems:
        print("OFFLINE FAIL: " + ";".join(problems))
        return 2
    print("OFFLINE PASS")
    return 0


def main(argv):
    parser = argparse.ArgumentParser(description="#85 Ammoconda presentation receipt analyzer")
    parser.add_argument("--root", default=None)
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--offline", action="store_true")
    options = parser.parse_args(argv)
    if options.self_test:
        return run_self_test()
    if options.offline:
        return run_offline(options.root)
    if not options.root:
        parser.error("--root is required unless --self-test/--offline")
    receipts, error = load_receipts(options.root)
    if receipts is None:
        print("INVALID: " + error)
        return 2
    frames = load_frames(options.root)
    rows = []
    ok, _rows, reason = judge(receipts, frames, rows)
    if options.write:
        write_tsv(os.path.join(options.root, "ammoconda-analysis.tsv"), rows)
    print(("PASS " if ok else "FAIL ") + reason)
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
