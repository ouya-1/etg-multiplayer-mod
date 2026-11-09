"""复算单端恢复保存诊断；不将观察开销、净堆差或嵌套耗时当成产品改善。"""

import argparse
from bisect import bisect_right
from collections import defaultdict
import csv
import json
from math import ceil
from pathlib import Path


FRAME_COLUMNS = "frame previousFrame startTicks endTicks loadingStart loadingEnd heapStart heapEnd gc0Start gc0End gc1Start gc1End gc2Start gc2End observerTicks observerNetHeap observerGc0 observerGc1 observerGc2 droppedSpans clientStart clientEnd".split()
SPAN_COLUMNS = "span parent method frame startTicks endTicks heapStart heapEnd gc0Start gc0End gc1Start gc1End gc2Start gc2End fault isClient result".split()
INSTANCE_COLUMNS = ["challengeInstanceBefore", "challengeInstanceAfter"]
METHODS = {0: "TickClientRecovery", 1: "PersistClientRecovery", 2: "CaptureClientJournal",
           3: "EncodeClientJournal", 4: "WriteRecoveryFile", 5: "PackRecoveryFile"}
CAPTURE_METHODS = {**METHODS, 4: "CaptureRecoveryInventory", 5: "CaptureRecoveryEquipment"}
CHALLENGE_METHODS = {**CAPTURE_METHODS, 5: "ChallengeManager.get_ChallengeModeType"}


def distribution(values):
    if not values:
        return None
    ordered = sorted(values)
    return {"count": len(ordered), "mean": sum(ordered) / len(ordered),
            **{name: ordered[ceil(len(ordered) * fraction) - 1] for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))},
            "max": ordered[-1]}


def read_table(path, columns):
    with path.open(encoding="utf-8-sig", newline="") as source:
        reader = csv.DictReader(source, delimiter="\t")
        if reader.fieldnames != columns:
            raise ValueError(f"INVALID(schema): {path.name}")
        rows = []
        for line, values in enumerate(reader, 2):
            if None in values or any(value is None for value in values.values()):
                raise ValueError(f"INVALID(row-width): {path.name}:{line}")
            rows.append({key: int(value) for key, value in values.items()})
        return rows


def analyze(frames, spans, status, start_frame, end_frame, warmup=120, take=3000, client_state=1):
    if start_frame > end_frame or warmup < 0 or take <= 0 or client_state not in (0, 1):
        raise ValueError("INVALID(selection)")
    methods = CAPTURE_METHODS if status.get("captureDetailRequested", False) else METHODS
    if status.get("challengeDetailRequested", False):
        if not status.get("captureDetailRequested", False):
            raise ValueError("INVALID(challenge-detail-without-capture)")
        methods = CHALLENGE_METHODS
    instance_anchor = status.get("instanceAnchorRequested", False)
    if instance_anchor and not status.get("challengeDetailRequested", False):
        raise ValueError("INVALID(instance-anchor-without-challenge)")
    frequency = status["stopwatchFrequency"]
    if not isinstance(frequency, int) or frequency <= 0:
        raise ValueError("INVALID(clock-frequency)")
    reasons = []
    if status["state"] != "closed":
        reasons.append("UNCOVERED(recording-not-closed)")
    for key in ("droppedFrames", "droppedSpans", "offThreadCalls", "activeSpan"):
        if status[key] != 0:
            reasons.append(f"UNCOVERED({key}={status[key]})")
    if status["frameRows"] != len(frames) or status["spanRows"] != len(spans):
        reasons.append("UNCOVERED(status-row-count)")
    if status["methods"] != len(methods):
        reasons.append("UNCOVERED(method-coverage)")
    previous = None
    frame_ids = set()
    for frame in frames:
        if frame["frame"] in frame_ids or frame["startTicks"] >= frame["endTicks"]:
            raise ValueError("INVALID(frame-order)")
        if previous is not None and (frame["startTicks"] < previous["endTicks"] or frame["frame"] <= previous["frame"]):
            raise ValueError("INVALID(overlapping-frames)")
        if previous is not None and (frame["startTicks"] != previous["endTicks"] or frame["previousFrame"] != previous["frame"]):
            reasons.append("UNCOVERED(frame-interval-gap)")
        if any(frame[f"gc{generation}End"] < frame[f"gc{generation}Start"] for generation in range(3)):
            raise ValueError("INVALID(gc-counter-decrease)")
        if frame["loadingStart"] not in (0, 1) or frame["loadingEnd"] not in (0, 1):
            raise ValueError("INVALID(loading-flag)")
        if frame["clientStart"] not in (0, 1) or frame["clientEnd"] not in (0, 1):
            raise ValueError("INVALID(client-state)")
        frame_ids.add(frame["frame"])
        previous = frame
    by_span = {}
    for span in spans:
        if span["span"] in by_span or span["span"] <= 0 or span["endTicks"] < span["startTicks"] or span["method"] not in methods:
            raise ValueError("INVALID(span-shape)")
        if any(span[f"gc{generation}End"] < span[f"gc{generation}Start"] for generation in range(3)):
            raise ValueError("INVALID(span-gc-counter-decrease)")
        allowed_results = (-1, 0, 1, 2, 3) if methods[span["method"]] == "ChallengeManager.get_ChallengeModeType" else (-1, 0, 1)
        if span["isClient"] not in (0, 1) or span["result"] not in allowed_results:
            raise ValueError("INVALID(span-result-or-role)")
        if instance_anchor:
            expected = (0, 1) if span["method"] == 5 else (-1,)
            if any(span.get(key) not in expected for key in INSTANCE_COLUMNS):
                raise ValueError("UNCOVERED(challenge-instance-anchor)")
        by_span[span["span"]] = span
    children = defaultdict(list)
    for span in spans:
        if span["parent"]:
            parent = by_span.get(span["parent"])
            if parent is None:
                reasons.append("UNCOVERED(missing-parent-span)")
            elif not (parent["span"] < span["span"] and parent["startTicks"] <= span["startTicks"] <= span["endTicks"] <= parent["endTicks"]):
                raise ValueError("INVALID(span-parent-range)")
            children[span["parent"]].append(span)
    all_frames_by_end = [frame["endTicks"] for frame in frames]
    spans_by_frame = defaultdict(list)
    unmatched = []
    for span in spans:
        index = bisect_right(all_frames_by_end, span["startTicks"])
        if index == len(frames) or span["startTicks"] < frames[index]["startTicks"] or span["endTicks"] > frames[index]["endTicks"]:
            unmatched.append(span["span"])
        else:
            spans_by_frame[frames[index]["frame"]].append(span)
    candidates = [frame for frame in frames if start_frame <= frame["frame"] <= end_frame]
    role_frames = [frame for frame in candidates if frame["clientStart"] == frame["clientEnd"] == client_state]
    if any(frame["clientStart"] != frame["clientEnd"] for frame in candidates):
        reasons.append("UNCOVERED(role-transition-in-range)")
    no_loading = [frame for frame in role_frames if not frame["loadingStart"] and not frame["loadingEnd"]]
    selected = no_loading[warmup:warmup + take]
    if len(selected) != take:
        reasons.append(f"UNCOVERED(insufficient-frames={len(selected)}/{take})")
    if any(frame["frame"] != frame["previousFrame"] + 1 for frame in selected):
        reasons.append("UNCOVERED(unity-frame-gap)")
    if any(frame["droppedSpans"] for frame in selected):
        reasons.append("UNCOVERED(selected-span-loss)")
    unmatched_selected = [span_id for span_id in unmatched if selected and
        by_span[span_id]["endTicks"] > selected[0]["startTicks"] and by_span[span_id]["startTicks"] < selected[-1]["endTicks"]]
    if unmatched_selected:
        reasons.append("UNCOVERED(spans-cross-selected-frame-boundaries)")
    method_samples = defaultdict(list)
    method_self_ms = defaultdict(list)
    write_callers = defaultdict(list)
    detail = []
    for frame in selected:
        frame_spans = spans_by_frame[frame["frame"]]
        roots = [span for span in frame_spans if span["parent"] == 0]
        roots.sort(key=lambda span: (span["startTicks"], span["span"]))
        for first, second in zip(roots, roots[1:]):
            if second["startTicks"] < first["endTicks"]:
                raise ValueError("INVALID(overlapping-root-spans)")
        span_ticks = sum(span["endTicks"] - span["startTicks"] for span in roots)
        span_heap = sum(span["heapEnd"] - span["heapStart"] for span in roots)
        for span in frame_spans:
            if span["isClient"] != client_state:
                reasons.append("UNCOVERED(span-role-differs-from-frame)")
            if any(not frame[f"gc{generation}Start"] <= span[f"gc{generation}Start"] <= span[f"gc{generation}End"] <= frame[f"gc{generation}End"] for generation in range(3)):
                reasons.append("UNCOVERED(span-frame-gc-boundary-mismatch)")
            direct = sorted(children[span["span"]], key=lambda child: (child["startTicks"], child["span"]))
            for first, second in zip(direct, direct[1:]):
                if second["startTicks"] < first["endTicks"]:
                    raise ValueError("INVALID(overlapping-child-spans)")
            inclusive = span["endTicks"] - span["startTicks"]
            self_ticks = inclusive - sum(child["endTicks"] - child["startTicks"] for child in direct)
            if span["isClient"] == client_state:
                method_samples[span["method"]].append(span)
                method_self_ms[span["method"]].append(self_ticks * 1000 / frequency)
            if methods[span["method"]] == "WriteRecoveryFile":
                ancestor = span
                while ancestor["parent"] in by_span and ancestor["method"] != 1:
                    ancestor = by_span[ancestor["parent"]]
                group = "client-persist" if ancestor["method"] == 1 and span["isClient"] == ancestor["isClient"] == 1 else "other-or-unobserved-caller"
                write_callers[group].append(span)
        wall_ticks = frame["endTicks"] - frame["startTicks"]
        row = {"frame": frame["frame"], "previousFrame": frame["previousFrame"], "startTicks": frame["startTicks"],
               "endTicks": frame["endTicks"], "wallMs": wall_ticks * 1000 / frequency,
               "gcDelta": [frame[f"gc{generation}End"] - frame[f"gc{generation}Start"] for generation in range(3)],
               "netHeapBytes": frame["heapEnd"] - frame["heapStart"],
               "instrumentedRootMs": span_ticks * 1000 / frequency, "instrumentedRootNetHeapBytes": span_heap,
               "clientStart": frame["clientStart"], "clientEnd": frame["clientEnd"],
               "observerMs": frame["observerTicks"] * 1000 / frequency,
               "observerNetHeapBytes": frame["observerNetHeap"],
               "uncoveredMs": (wall_ticks - span_ticks - frame["observerTicks"]) * 1000 / frequency,
               "uncoveredNetHeapBytes": frame["heapEnd"] - frame["heapStart"] - span_heap - frame["observerNetHeap"],
               "spanIds": [span["span"] for span in frame_spans],
               "methodIds": sorted({span["method"] for span in frame_spans}),
               "faultedSpans": sum(span["fault"] != 0 for span in frame_spans)}
        detail.append(row)
    method_summary = {}
    for method, name in methods.items():
        samples = method_samples[method]
        heap_deltas = [span["heapEnd"] - span["heapStart"] for span in samples]
        method_summary[name] = {"calls": len(samples),
            "inclusiveMs": distribution([(span["endTicks"] - span["startTicks"]) * 1000 / frequency for span in samples]),
            "selfMs": distribution(method_self_ms[method]),
            "netHeapBytes": distribution(heap_deltas),
            "signedNetHeapBytes": sum(heap_deltas), "positiveNetHeapBytes": sum(max(delta, 0) for delta in heap_deltas),
            "negativeHeapCalls": sum(delta < 0 for delta in heap_deltas),
            "positiveNetKiBPerFrame": sum(max(delta, 0) for delta in heap_deltas) / len(selected) / 1024 if selected else None,
            "positiveNetKiBPerCall": sum(max(delta, 0) for delta in heap_deltas) / len(samples) / 1024 if samples else None,
            "callsWithGc": sum(any(span[f"gc{generation}End"] > span[f"gc{generation}Start"] for generation in range(3)) for span in samples),
            "faultedCalls": sum(span["fault"] != 0 for span in samples)}
        if method == 1:
            method_summary[name]["returnTrue"] = sum(span["result"] == 1 for span in samples)
            method_summary[name]["returnFalse"] = sum(span["result"] == 0 for span in samples)
        if name == "ChallengeManager.get_ChallengeModeType":
            method_summary[name]["returnModes"] = {str(value): sum(span["result"] == value for span in samples)
                for value in sorted({span["result"] for span in samples})}
            method_summary[name]["instanceTransitions"] = {key: sum(
                str(span["challengeInstanceBefore"]) + "->" + str(span["challengeInstanceAfter"]) == key for span in samples)
                for key in sorted({str(span["challengeInstanceBefore"]) + "->" + str(span["challengeInstanceAfter"]) for span in samples})} if instance_anchor else None
    return {"status": "UNCOVERED" if reasons else "OBSERVED", "reasons": sorted(set(reasons)),
            "role": status["role"], "selection": {"startFrame": start_frame, "endFrame": end_frame,
                "inputFrames": len(frames), "rangeFrames": len(candidates), "clientState": client_state,
                "roleExcluded": len(candidates) - len(role_frames), "loadingExcluded": len(role_frames) - len(no_loading),
                "warmupRequested": warmup, "warmupExcluded": min(warmup, len(no_loading)), "requestedFrames": take, "selectedFrames": len(selected)},
            "frameMs": distribution([frame["wallMs"] for frame in detail]),
            "over50": sum(frame["wallMs"] > 50 for frame in detail), "over100": sum(frame["wallMs"] > 100 for frame in detail),
            "gcDeltas": [sum(frame["gcDelta"][generation] for frame in detail) for generation in range(3)],
            "captureDetailRequested": status.get("captureDetailRequested", False),
            "challengeDetailRequested": status.get("challengeDetailRequested", False),
            "instanceAnchorRequested": instance_anchor,
            "methods": method_summary, "unmatchedSpanIds": unmatched, "unmatchedSelectedSpanIds": unmatched_selected,
            "writeCallers": {group: {"calls": len(samples),
                "inclusiveMs": distribution([(span["endTicks"] - span["startTicks"]) * 1000 / frequency for span in samples])}
                for group, samples in write_callers.items()},
            "longFrames": [frame for frame in detail if frame["wallMs"] > 50],
            "limits": ["Single-end diagnosis, not an A/B performance improvement or visible-behavior acceptance.",
                       "Frame label is the ending recovery Late mark, after the existing frame-times sampling; method entry frame can differ. Match absolute ticks, not labels from other tables.",
                       "Unmatched spans outside the selected interval stay listed without invalidating the interior; missing parents, dropped records and unfinished calls remain recording-wide gaps.",
                       "Inclusive nested costs and GC deltas must not be summed across method rows.",
                       "Per-call positive net-used parts and negative counts preserve collector quantization; they are not actual allocated bytes and must not be summed across parents and children.",
                       "instrumentedRoot includes all observed roots, not only client persistence; shared write helpers require a PersistClientRecovery ancestor and isClient=1.",
                       "Heap is signed process net-used change, not allocated bytes; uncovered residual can be negative.",
                       "observerMs/netHeap cover the preceding Late writer only, not Harmony hook overhead or its later GC consequences.",
                       "UNCOVERED(full-frame-heap-ledger): recovery/observer intervals do not split every Update/Late/render component.",
                       "WriteRecoveryFile self time still includes runtime, filesystem operations, GC and scheduler waits; not pure disk latency.",
                       "Persist returnTrue includes unchanged/no-op paths; only a child write span proves that a write helper was invoked, not durability or restored-state correctness.",
                       "Warm-up/loading filters do not establish the same scenario, camera, frame rate or native product path."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--start-frame", required=True, type=int)
    parser.add_argument("--end-frame", required=True, type=int)
    parser.add_argument("--warmup", default=120, type=int)
    parser.add_argument("--frames", default=3000, type=int)
    parser.add_argument("--client-state", required=True, choices=("client", "nonclient"))
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    status = json.loads((args.directory / "recovery-trace-status.json").read_text(encoding="utf-8"))
    frame_rows = read_table(args.directory / "recovery-frames.tsv", FRAME_COLUMNS)
    span_rows = read_table(args.directory / "recovery-spans.tsv", SPAN_COLUMNS
                          + (INSTANCE_COLUMNS if status.get("instanceAnchorRequested", False) else []))
    result = analyze(frame_rows, span_rows, status, args.start_frame, args.end_frame, args.warmup, args.frames, int(args.client_state == "client"))
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], args.output)


if __name__ == "__main__":
    main()
