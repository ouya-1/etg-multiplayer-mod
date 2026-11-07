"""只读分析明确指定的双端日志；滚动窗口、累计计数和尖峰样本分别报告。"""

import argparse
from bisect import bisect_left
from collections import Counter
import json
from math import ceil
from pathlib import Path
import re
from statistics import median


STAMP = re.compile(r"^(\d{2}:\d{2}:\d{2}\.\d{3}) (.*)")
NUMBER = re.compile(r"(?:^|[ ,])([A-Za-z][\w/]*)=(-?\d+(?:\.\d+)?)")


def numbers(text):
    return {key: float(value) for key, value in NUMBER.findall(text)}


def seconds(stamp):
    hours, minutes, remaining = stamp.split(":")
    return int(hours) * 3600 + int(minutes) * 60 + float(remaining)


def spread(values):
    return {"count": len(values), "min": min(values), "median": median(values), "max": max(values)} if values else None


def parse_log(lines):
    result = {key: [] for key in ("frames", "ticks", "alloc", "spikes", "bursts", "loads", "floors", "focus", "versions", "links", "slow_packets", "error_lines", "goop_faults")}
    result["role_observations"] = Counter()
    current_floor = None
    profile = None
    previous_tick = None
    previous_alloc = None
    for line_number, line in enumerate(lines, 1):
        match = STAMP.match(line.lstrip("\ufeff"))
        if not match:
            continue
        stamp, text = match.groups()
        result.setdefault("first_stamp", stamp)
        result["last_stamp"] = stamp
        row = {"line": line_number, "stamp": stamp, **numbers(text)}
        if text.startswith("EtG Multiplayer "):
            version = re.search(r"v([\d.]+) protocol (\d+)", text)
            if version:
                result["versions"].append({"line": line_number, "version": version[1], "protocol": int(version[2])})
        elif text.startswith("FRAME-STATS "):
            result["frames"].append(row)
        elif text.startswith("PROFILE window="):
            profile = row
        elif text.startswith("PROFILE   phases:") and profile is not None:
            profile["phase_ms"] = numbers(text)
        elif text.startswith("TICKS window="):
            row["previous_line"] = previous_tick
            row["profile"] = profile
            row["worst_tick"] = re.search(r" worst=(\S+)", text)[1]
            role_match = re.search(r" role=(\w+)", text)
            row["report_role"] = role_match[1] if role_match else None
            result["ticks"].append(row)
            previous_tick = line_number
            profile = None
        elif text.startswith("ALLOC-ATTR role="):
            row["previous_line"] = previous_alloc
            result["alloc"].append(row)
            previous_alloc = line_number
        elif text.startswith("[ALLOC-SPIKE"):
            row["kind"] = text.split("]", 1)[0][1:]
            result["spikes"].append(row)
        elif text.startswith("ALLOC-SPIKE-SUMMARY "):
            result["recorder_summary"] = row
        elif text.startswith(("BURST-PLUGIN ", "STALL-OURS ")):
            row["kind"] = text.split(maxsplit=1)[0]
            row["phase_ms"] = numbers(text.split("phases:", 1)[1].split("combatParts:", 1)[0])
            result["bursts"].append(row)
        elif text.startswith("PROFILE load end "):
            result["loads"].append(row)
            if current_floor is not None and current_floor.get("ready_line") is None:
                current_floor.update(ready_line=line_number, ready_stamp=stamp)
        elif text.startswith("FLOOR-TRANSITION ") and "stage=descriptor-accepted " in text:
            if current_floor is not None:
                current_floor.update(end_line=line_number, end_stamp=stamp)
            current_floor = {"floor": int(row["floor"]), "begin_line": line_number, "begin_stamp": stamp}
            result["floors"].append(current_floor)
        elif text.startswith("FLOOR-NATIVE-STAGE ") and "stage=GameManager.LoadNextLevelAsync_CR status=created " in text:
            if current_floor is None or current_floor["floor"] != int(row["floor"]):
                if current_floor is not None:
                    current_floor.update(end_line=line_number, end_stamp=stamp)
                current_floor = {"floor": int(row["floor"]), "begin_line": line_number, "begin_stamp": stamp}
                result["floors"].append(current_floor)
        elif text.startswith("FLOOR-TRANSITION ") and "stage=native-ready " in text:
            current_floor.update(ready_line=line_number, ready_stamp=stamp)
        elif text.startswith("FLOOR-FINGERPRINT ") and current_floor is not None:
            current_floor.update(scene=re.search(r" scene=(\S+)", text)[1], seed=int(row["seed"]), rooms=int(row["rooms"]))
        elif text.startswith("Returned to the foyer after the run"):
            if current_floor is not None:
                current_floor.update(end_line=line_number, end_stamp=stamp)
                current_floor = None
        elif text.startswith(("BACKGROUND-INPUT-GUARD active ", "BACKGROUND-INPUT-GUARD inactive ")):
            result["focus"].append({"line": line_number, "stamp": stamp, "focused": int(row["focused"])})
        elif text.startswith("LINK "):
            result["links"].append({"line": line_number, "stamp": stamp, **{
                key: row[key] for key in ("rtt", "rxMs", "txMs") if key in row}})
        elif text.startswith("SLOW PACKET "):
            packet = re.search(r"outer=(\S+) inner=(\S+) len=(\d+) ms=([\d.]+)", text)
            result["slow_packets"].append({"line": line_number, "stamp": stamp, "outer": packet[1],
                                          "inner": packet[2], "length": int(packet[3]), "ms": float(packet[4])})
        elif "Exception" in text:
            category = "other"
            if text.startswith("Goop op apply fault:"):
                category = "goop-op-apply"
            elif text.startswith("Statue trail observation/render failed:"):
                category = "statue-trail"
            elif text.startswith("Local network address enumeration failed:"):
                category = "network-address-enumeration"
            elif text.startswith("Bashellisk death observation failed:"):
                category = "bashellisk-death"
            result["error_lines"].append({"line": line_number, "stamp": stamp, "category": category})
        elif text.startswith("[diag]"):
            state = re.search(r"link=(\w+), listen=\d+, hosting=(\w+), mySlot=(\d+), peers=(\d+)", text)
            if state:
                result["role_observations"]["/".join(state.groups())] += 1
            faults = re.search(r":gx(\d+):gl", text)
            if faults:
                result["goop_faults"].append({"line": line_number, "stamp": stamp, "count": int(faults[1])})
    result["line_count"] = line_number if result.get("first_stamp") else 0
    return result


def interior_rows(rows, intervals, whole_window=False):
    return [row for row in rows if any(begin < row["line"] <= end
            and (not whole_window or row["previous_line"] is not None and row["previous_line"] >= begin)
            for begin, end in intervals)]


def summarize(data):
    intervals = []
    floors = []
    retained_rings = []
    for floor in data["floors"]:
        if "ready_line" not in floor or "end_line" not in floor:
            continue
        frames = [row for row in data["frames"] if floor["ready_line"] < row["line"] < floor["end_line"]]
        if not frames:
            continue
        bases = [row for row in frames if row["frames"] - frames[0]["frames"] >= 120]
        if len(bases) < 2:
            continue
        begin, end = bases[0], bases[-1]
        intervals.append((begin["line"], end["line"]))
        rings = [row for row in bases if row["frames"] - row["window"] >= begin["frames"]]
        retained_rings.extend(rings)
        floors.append({**floor, "count_begin": begin, "count_end": end,
                       "counted_frames": int(end["frames"] - begin["frames"]),
                       "counted_over100": int(end["over100Total"] - begin["over100Total"]),
                       "elapsed_seconds": round(seconds(end["stamp"]) - seconds(begin["stamp"]), 3),
                       "retained_ring_reports": len(rings)})
    ticks = interior_rows(data["ticks"], intervals, whole_window=True)
    profiles = [row["profile"] for row in ticks if row["profile"] is not None]
    allocations = interior_rows(data["alloc"], intervals, whole_window=True)
    bursts = interior_rows(data["bursts"], intervals)
    frames_profile = sum(row["frames"] for row in profiles)
    frames_tick = sum(row["frames"] for row in ticks)
    frames_alloc = sum(row["frames"] for row in allocations)
    phase_totals = Counter()
    for profile in profiles:
        phase_totals.update(profile.get("phase_ms", {}))
    anchors = sorted(data["frames"] + data["alloc"], key=lambda row: (row["t"], row["line"]))
    anchor_times = [row["t"] for row in anchors]
    spikes = []
    for sample in data["spikes"]:
        start_position = bisect_left(anchor_times, sample["t"] - sample["wallMs"] / 1000 - 0.101)
        end_position = bisect_left(anchor_times, sample["t"] + 0.101)
        previous = anchors[start_position - 1] if start_position > 0 else None
        following = anchors[end_position] if end_position < len(anchors) else None
        sample_floor = None
        if previous is not None and following is not None:
            for floor in data["floors"]:
                if floor.get("ready_line", float("inf")) < previous["line"] < following["line"] < floor.get("end_line", -1):
                    sample_floor = floor["floor"]
                    break
        spikes.append({**sample, "floor_by_bracketing_anchors": sample_floor,
                       "previous_anchor": {key: previous[key] for key in ("line", "stamp", "t")} if previous else None,
                       "following_anchor": {key: following[key] for key in ("line", "stamp", "t")} if following else None})
    gameplay_spikes = [row for row in spikes if row["kind"] == "ALLOC-SPIKE" and row["floor_by_bracketing_anchors"] is not None]
    worst_ticks = Counter(row["worst_tick"] for row in ticks)
    all_ticks = Counter(row["worst_tick"] for row in data["ticks"])
    ticks_by_role = {}
    for report_role in sorted({row["report_role"] for row in data["ticks"] if row["report_role"] is not None}):
        samples = [row for row in data["ticks"] if row["report_role"] == report_role]
        ticks_by_role[report_role] = {"windows": len(samples), "session_tail_winner_windows": Counter(row["worst_tick"] for row in samples)}
    spike_heaps = {}
    for kind in sorted({row["kind"] for row in spikes}):
        samples = [row for row in spikes if row["kind"] == kind]
        spike_heaps[kind] = {"count": len(samples), "gc0_positive": sum(row["gc0"] > 0 for row in samples),
            **{key: spread([row[key] for row in samples if key in row]) for key in ("wallMs", "usedMB", "heapSizeMB", "heapDelta")}}
    heap_keys = ("modKB/f", "otherKB/f", "preKB/f", "midKB/f", "tailKB/f", "postUpdKB/f", "renderKB/f")
    links = interior_rows(data["links"], intervals)
    link_samples = {}
    for key in ("rtt", "rxMs", "txMs"):
        values = sorted(row[key] for row in links if key in row)
        link_samples[key] = {**spread(values), "sample_p95": values[ceil(len(values) * 0.95) - 1]} if values else None
    slow_packet_types = {}
    for message in sorted({row["inner"] for row in data["slow_packets"]}):
        packets = [row for row in data["slow_packets"] if row["inner"] == message]
        slow_packet_types[message] = {"ms": spread([row["ms"] for row in packets]), "lines": [row["line"] for row in packets]}
    return {"versions": data["versions"], "first_stamp": data.get("first_stamp"), "last_stamp": data.get("last_stamp"),
            "line_count": data["line_count"], "role_observations": data["role_observations"],
            "floor_interiors": floors,
            "interior_counts": {"frames": sum(row["counted_frames"] for row in floors),
                                "over100": sum(row["counted_over100"] for row in floors),
                                "elapsed_seconds": round(sum(row["elapsed_seconds"] for row in floors), 3),
                                "mean_ms": None, "p50_ms": None, "p95_ms": None, "p99_ms": None, "over50": None},
            "rolling_report_values_not_global_frame_percentiles": {
                key: spread([row[key] for row in retained_rings]) for key in ("avgMs", "p95Ms", "p99Ms", "maxMs")},
            "worst_p99_ring": max(retained_rings, key=lambda row: row["p99Ms"], default=None),
            "last_interior_ring": retained_rings[-1] if retained_rings else None,
            "profile_coverage": {"reported_windows": len(profiles), "tick_windows": len(ticks),
                                 "reported_frames": int(frames_profile), "tick_frames": int(frames_tick),
                                 "plugin_ms_per_reported_frame": round(sum(row["plugin"] for row in profiles) / frames_profile, 4) if frames_profile else None,
                                 "phase_ms_reported_top8_only": phase_totals, "session_tail_winner_windows": worst_ticks},
            "all_file_ticks_not_interior": {"windows": len(data["ticks"]), "session_tail_winner_windows": all_ticks,
                "by_report_role": ticks_by_role},
            "absolute_heap_top_samples_not_live_set": spike_heaps,
            "positive_net_heap_windows_not_allocation_bytes": {"windows": len(allocations), "frames": int(frames_alloc),
                "gc0_delta_sum": int(sum(row["gc"] for row in allocations)),
                "weighted_kib_per_frame": {key: round(sum(row[key] * row["frames"] for row in allocations) / frames_alloc, 4) if frames_alloc else None for key in heap_keys},
                "gc1": None, "gc2": None, "closed_frame_ledger": False},
            "sampled_plugin_events": {"count": len(bursts), "plugin_ms": spread([row["plugin"] for row in bursts]),
                "dominant_phase_counts": Counter(max(row["phase_ms"], key=row["phase_ms"].get) for row in bursts if row["phase_ms"]),
                "largest": sorted(bursts, key=lambda row: row["plugin"], reverse=True)[:8]},
            "recorder_summary_unfiltered": data.get("recorder_summary"), "spikes": spikes,
            "bracketed_floor_top_samples": {"count": len(gameplay_spikes),
                "gc0_positive": sum(row["gc0"] > 0 for row in gameplay_spikes),
                "wall_ms": spread([row["wallMs"] for row in gameplay_spikes])},
            "link_poll_values_not_packet_latencies": link_samples,
            "slow_packet_logged_samples_all_file": {"types": slow_packet_types,
                "maximum": max(data["slow_packets"], key=lambda row: row["ms"], default=None)},
            "exception_log_lines_not_event_totals": {"categories": Counter(row["category"] for row in data["error_lines"]),
                "lines": data["error_lines"]},
            "goop_fault_counter_maximum": max(data["goop_faults"], key=lambda row: row["count"], default=None),
            "focus_changes_in_interiors": interior_rows(data["focus"], intervals)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--host", required=True, type=Path)
    parser.add_argument("--client", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    result = {"method": [
        "仅两个明确指定的日志，不递归发现旧日志，不复制原文/用户身份/地址，不计算哈希。",
        "每层以ready后的第一条FRAME-STATS为锚，至少再过120个累计有效帧后取下一条为计数起点；终点是换层/返前厅前最后一条。",
        "累计frames/over100Total做差，不累加重叠ring的over50/over100，不平均p95/p99；全帧分位数缺证保留null。",
        "ring仅保留整个4096帧区间落在计数内段者；这是回顾性同局描述，不是固定3000帧/同帧率/同相机A/B。",
        "PROFILE/ALLOC只保留前一报告边界和当前边界都在内段的完整窗口；PROFILE仍可能缺少max<=22ms的窗口。",
        "ALLOC-ATTR是各段正净堆差而非实际申请字节，各段截零和时间错位不构成闭合账。",
        "SPIKE用正常报告锚点包围[t-wallMs/1000,t]完整区间；两端各留0.101秒容纳t及锚点最粗0.1秒打印舍入，不是跨端WINDOW配对。跨楼层/前厅边界者不进楼层样本数。",
        "ALLOC-SPIKE的wall/gc0/heapDelta同为Update起点到下个起点；engineMs来自前一引擎帧，不相减。",
        "TICKS全文件分布与完整楼层内段分开；worst名称只标聚合最槽，不给长帧因果。",
        "SPIKE的usedMB是帧末GC.GetTotalMemory(false)估计，heapSizeMB是mono_gc_get_heap_size容量；MB字段实际除1048576。不是可达live set、独立GC计时或完整暂停分布；role是退出dump时状态。",
        "同机单端源时间用于样本分段；不做跨机器same-tick/WINDOW配对，不推导单向网络时延。",
        "LINK是周期轮询：rtt是0.3指数平滑的心跳回显，含两端调度；rxMs/txMs是距最近收发的年龄，不是包延迟。",
        "SLOW PACKET是>20ms且约1秒限频的handler样本；Exception打印行数不是总异常数，Goop看gx累计计数。",
        "仅日志内段计数；缺逐帧表、逐帧gc1/2、分配栈、相机和帧率配置，不能据此证明修复成功。",
    ]}
    for role in ("host", "client"):
        path = getattr(args, role)
        with path.open(encoding="utf-8-sig") as stream:
            result[role] = {"source": path.name, **summarize(parse_log(stream))}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(args.output)


if __name__ == "__main__":
    main()
