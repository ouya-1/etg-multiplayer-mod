"""复算双端指定层固定帧窗；诊断量具对照不是产品优化验收。"""

import argparse
import csv
import json
from math import ceil, isfinite
from pathlib import Path
import re


FRAME_COLUMNS = "seconds deltaMs frame loading wallClock clockText gc0 gc1 gc2 heapBytes heapSizeBytes".split()
STATE_FIELDS = "floor scene room character playerX playerY playerZ cameraX cameraY cameraZ cameraSize health targetFrameRate vSyncCount".split()
COMBAT_STATE_FIELDS = "floor scene room character cameraSize targetFrameRate vSyncCount".split()
COMBAT_COLUMNS = "frame isClient sessionStarted loading sameRoom inputOverridden dead ghost health initialActorsAlive nativeAiEnabled projectileStates".split()
BOSS_COLUMNS = COMBAT_COLUMNS + ["bossActorsAlive", "nativeBossAiEnabled"]
BOSS_RAW_COLUMNS = BOSS_COLUMNS + "bossPresent bossGone bossActive bossLiving bossInRoom bossInstance".split()


# EtgMultiplayerTickSections: 14 session + 22 tail + 7 pre. The hash is nested.
TOP_SLOTS = set("""
sess:TickNativeSessionExit sess:TickNativeSessionExitTeardown sess:TickPeerMaintenance
sess:TickRecoveryBarrier sess:TickParticipantHello sess:TickClientRecovery sess:TickHostCheckpoints
sess:TickNetworkEmulation sess:TickSend sess:TickSession sess:TickSteamBridge sess:TickGroundLootSweep
sess:TickFoyerLobby sess:TickFoyerGate tail:TickPlayerName tail:TickPauseMenuLabel tail:TickReopenNetworkMenu
tail:TickFoyerRestart tail:TickNativeKeyRebind tail:TickExitGate tail:TickMasteryAndHiddenFloor
tail:TickSharedPickups tail:TickCurrency tail:TickGoop tail:TickGoopResend tail:TickGoopRequest
tail:TickGoopRepair tail:TickGoopBaselineOutbox tail:ServiceCatalogBroadcast tail:TickGoopBaselineInstall
tail:TickPickupSharingInput tail:TickDropInfoText tail:TickPickupHighlight tail:TickSettlement
tail:TickFlipMonitor tail:ProcessTransportRecovery pre:EnforceWindowArrangement pre:TickKeyConflictNotice
pre:TickGodMode pre:TickSteamSocketsFlow pre:ProcessTransportRecoveryBeforeReceive
pre:PumpReceive pre:ProcessTransportRecoveryAfterReceive
""".split())


def tick_heap_windows(source, selected, role):
    paths = sorted((source / "product-logs").glob("etgm_pid*.log"))
    if not paths:
        paths = sorted((source / "BepInEx/plugins/etgm_logs").glob("etgm_pid*.log"))
    if not paths:
        return {"status": "UNCOVERED(tick-heap-log)", "windows": []}
    groups = []
    for path in paths:
        current = None
        for line_number, text in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
            if " TICKS window=" in text and " heap=net-used " in text:
                fields = dict(re.findall(r"(\S+)=([^ ]+)", text.split(" TICKS ", 1)[1]))
                current = {"source": path.name, "line": line_number, "fields": fields, "slots": []}
                groups.append(current)
            elif current is not None and " TICKS   " in text:
                detail = text.split(" TICKS   ", 1)[1]
                fields = dict(re.findall(r"(\S+)=([^ ]+)", detail))
                if "netPosKB/f" in fields:
                    current["slots"].append({"name": detail.split()[0], **fields})
    first_frame = int(selected[0]["frame"])
    last_frame = int(selected[-1]["frame"])
    windows = []
    for group in groups:
        fields = group["fields"]
        first = int(fields["firstFrame"])
        # Update reports the completed window BEFORE measuring the new frame.
        last = int(fields["frame"]) - 1
        if not first_frame <= first <= last <= last_frame:
            continue
        frames = int(fields.get("heapFrames", fields["frames"]))
        slots = group["slots"]
        nested = [slot for slot in slots if slot["name"].startswith("nested:")]
        top_slots = [slot for slot in slots if not slot["name"].startswith("nested:")]
        if fields["role"] != ("client" if role == "B" else "host"):
            raise ValueError(f"INVALID(tick-heap-role): {role}")
        if (frames != last - first + 1 or {slot["name"] for slot in top_slots} != TOP_SLOTS
                or len({slot["name"] for slot in slots}) != len(slots)):
            raise ValueError(f"UNCOVERED(tick-heap-window-or-detail): {role} line {group['line']}")
        if ("nestedCalls" not in fields or len(nested) != 1
                or nested[0]["name"] != "nested:CheckpointLayoutHash"
                or nested[0].get("scope") != "nested" or nested[0].get("parent") != "sess:TickSession"
                or int(nested[0]["n"]) != int(fields["nestedCalls"])):
            raise ValueError(f"UNCOVERED(tick-heap-nested-detail): {role} line {group['line']}")
        windows.append({"source": group["source"], "line": group["line"], "firstFrame": first,
            "lastFrame": last, "frames": frames, "windowSeconds": float(fields["window"].removesuffix("s")),
            "heapProbeMs": float(fields["heapProbeMs"]), "heapReads": int(fields["heapReads"]),
            "negativeCalls": int(fields["negCalls"]), "netWorst": fields["netWorst"],
            "slots": [{"name": slot["name"], "calls": int(slot["n"]),
                **({"p95Ms": float(slot["p95"].removesuffix("ms")),
                    "maxMs": float(slot["max"].removesuffix("ms")),
                    "avgMs": float(slot["avg"].removesuffix("ms"))}
                   if "p95" in slot and slot["p95"].endswith("ms") and "max" in slot and slot["max"].endswith("ms")
                   and "avg" in slot and slot["avg"].endswith("ms") else {}),
                "positiveNetKiBPerFrame": float(slot["netPosKB/f"]),
                "positiveNetKiBPerCall": float(slot["netPosKB/call"]),
                "signedNetKiBPerFrame": float(slot["netKB/f"]), "negativeCalls": int(slot["negCalls"])}
                for slot in slots]})
    if not windows:
        return {"status": "UNCOVERED(full-tick-heap-window)", "windows": []}
    frames = sum(window["frames"] for window in windows)
    names = [slot["name"] for slot in windows[0]["slots"]]
    totals = []
    for name in names:
        rows = [(window, next(slot for slot in window["slots"] if slot["name"] == name)) for window in windows]
        calls = sum(slot["calls"] for window, slot in rows)
        positive = sum(slot["positiveNetKiBPerFrame"] * window["frames"] for window, slot in rows)
        signed = sum(slot["signedNetKiBPerFrame"] * window["frames"] for window, slot in rows)
        totals.append({"name": name, "calls": calls, "positiveNetKiBPerFrame": positive / frames,
            "positiveNetKiBPerCall": positive / calls if calls else 0,
            "signedNetKiBPerFrame": signed / frames, "negativeCalls": sum(slot["negativeCalls"] for window, slot in rows)})
    totals.sort(key=lambda row: row["positiveNetKiBPerFrame"], reverse=True)
    nested_totals = [row for row in totals if row["name"].startswith("nested:")]
    for row in nested_totals:
        calls = row["calls"]
        timed = [(window, next(slot for slot in window["slots"] if slot["name"] == row["name"]))
            for window in windows if "maxMs" in next(slot for slot in window["slots"] if slot["name"] == row["name"])]
        weighted = sum(float(slot["avgMs"]) * int(slot["calls"]) for window, slot in timed)
        timed_calls = sum(int(slot["calls"]) for window, slot in timed)
        row.update({"timedCalls": timed_calls,
            "timeP95MsMax": max((float(slot["p95Ms"]) for window, slot in timed), default=None),
            "timeMaxMs": max((float(slot["maxMs"]) for window, slot in timed), default=None),
            "timeAvgMsWeighted": weighted / timed_calls if timed_calls else None})
    totals = [row for row in totals if not row["name"].startswith("nested:")]
    return {"status": "OBSERVED", "windows": windows, "frames": frames, "slots": totals,
        "nestedSlots": nested_totals,
        "heapProbeMsPerFrame": sum(window["heapProbeMs"] for window in windows) / frames,
        "positiveNetPre21SlotsKiBPerFrame": sum(row["positiveNetKiBPerFrame"] for row in totals
            if row["name"].startswith(("pre:", "sess:"))),
        "positiveNetFront7SlotsKiBPerFrame": sum(row["positiveNetKiBPerFrame"] for row in totals
            if row["name"].startswith("pre:")),
        "negativeCalls": sum(window["negativeCalls"] for window in windows),
        "limits": ["Only complete 10s windows entirely inside the registered retained-frame interval are used.",
            "Values are rounded net-used observations, not allocated bytes; positive parts do not close against ALLOC-ATTR.",
            "heapFrames counts frames with measured Begin calls, including loading; the legacy profiler frames field excludes loading and uses a different endpoint.",
            "First candidate without heapFrames is usable here only when its complete no-loading range has frames == last-first+1.",
            "netWorst ranks positive net sum per common measured frame, not the most expensive individual call.",
            "Nested hash net-used is inclusive within TickSession and is never added to the top-level sums.",
            "Heap probe time measures the bracketing clock interval, not all observer or logging cost."]}


def analyze(directory, frequency_windows=1):
    if frequency_windows not in (1, 4, 10):
        raise ValueError("INVALID(pair-frequency-window-count)")
    runtime = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    finalization = json.loads((directory / "process-finalization.json").read_text(encoding="utf-8-sig"))
    if runtime["status"] != "RECORDED" or runtime["frameTimingPair"] is not True or runtime["productAcceptance"] is not False:
        raise ValueError("INVALID(pair-recording-status)")
    expected_frames = 120 + 3000 * frequency_windows
    if runtime["roles"] != ["A", "B"] or runtime["pairFrames"] != expected_frames:
        raise ValueError("INVALID(pair-window-contract): requires A/B and the registered 120+3000*n frames")
    if finalization["failures"]:
        raise ValueError("UNCOVERED(owned-process-finalization)")
    scenario = runtime.get("pairScenario", "Idle")
    if scenario not in ("Idle", "Combat", "Boss"):
        raise ValueError("INVALID(unknown-pair-scenario)")
    target_floor = runtime.get("pairFloor", 1)
    if target_floor not in range(1, 6) or (target_floor != 1 and scenario != "Boss"):
        raise ValueError("INVALID(pair-target-floor)")
    state_fields = COMBAT_STATE_FIELDS if scenario in ("Combat", "Boss") else STATE_FIELDS
    roles = {}
    for role in runtime["roles"]:
        source = directory / role
        receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
        start = json.loads((source / "frame-timing-pair-start.json").read_text(encoding="utf-8-sig"))
        end = json.loads((source / "frame-timing-pair-end.json").read_text(encoding="utf-8-sig"))
        if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["productAcceptance"] is not False:
            raise ValueError(f"INVALID(role-recording-status): {role}")
        if receipt.get("scenario", "Idle") != scenario:
            raise ValueError(f"INVALID(different-recording-scenario): {role}")
        if receipt["frames"] != expected_frames or receipt["firstFrame"] != start["frame"] + 1 or receipt["lastFrame"] != end["frame"] - 1:
            raise ValueError(f"INVALID(recording-boundaries): {role}")
        for state in (start, end):
            if state["isClient"] != (role == "B") or not state["sessionStarted"] or state["floor"] != target_floor:
                raise ValueError(f"INVALID(product-role-or-floor): {role}")
            if state["loading"] or state["foyer"] or (scenario == "Idle" and state["inputOverridden"]):
                raise ValueError(f"INVALID(scene-not-ready): {role}")
            if state["targetFrameRate"] != runtime["pairFrameRate"] or state["vSyncCount"] != 0:
                raise ValueError(f"INVALID(frame-rate-contract): {role}")
        if any(start[field] != end[field] for field in state_fields):
            raise ValueError(f"INVALID(changed-scenario): {role}")
        with (source / "frame-times.tsv").open(encoding="utf-8-sig", newline="") as stream:
            table = csv.DictReader(stream, delimiter="\t")
            if table.fieldnames != FRAME_COLUMNS:
                raise ValueError(f"INVALID(frame-schema): {role}")
            all_rows = list(table)
            window = [row for row in all_rows if receipt["firstFrame"] <= int(row["frame"]) <= receipt["lastFrame"]]
        buffer_receipt = None
        if "pairFrameBufferedRequested" in runtime:
            buffer_receipt = json.loads((source / "frame-times-status.json").read_text(encoding="utf-8-sig"))
            buffered = runtime["pairFrameBufferedRequested"]
            if buffer_receipt["pairFrameBuffered"] != buffered or buffer_receipt["pairSampleRows"] != expected_frames:
                raise ValueError(f"UNCOVERED(pair-buffer-sample-count): {role}")
            if buffer_receipt["pairFlushedRows"] != (expected_frames if buffered else 0):
                raise ValueError(f"UNCOVERED(pair-buffer-flush-count): {role}")
            if buffer_receipt["closeReason"] != "probe-close" or buffer_receipt["rows"] != len(all_rows) \
                    or buffer_receipt["writtenRows"] != len(all_rows):
                raise ValueError(f"UNCOVERED(pair-frame-table-close): {role}")
        if [int(row["frame"]) for row in window] != list(range(receipt["firstFrame"], receipt["lastFrame"] + 1)) or len(window) != expected_frames:
            raise ValueError(f"UNCOVERED(nonconsecutive-or-short-window): {role}")
        if any(row["loading"] != "False" for row in window):
            raise ValueError(f"INVALID(loading-inside-fixed-window): {role}")
        selected = window[120:]
        intervals = sorted(float(row["deltaMs"]) for row in selected)
        if any(not isfinite(t) or t <= 0 for t in intervals):
            raise ValueError(f"INVALID(frame-duration): {role}")
        before = window[119]
        long_frames = []
        gc_events = []
        positive_net_used = 0
        negative_used_frames = 0
        for row in selected:
            used_delta = int(row["heapBytes"]) - int(before["heapBytes"])
            positive_net_used += max(used_delta, 0)
            negative_used_frames += used_delta < 0
            gc_delta = [int(row[key]) - int(before[key]) for key in ("gc0", "gc1", "gc2")]
            if gc_delta[0] > 0:
                gc_events.append({"frame": int(row["frame"]), "seconds": float(row["seconds"]),
                    "wallMs": float(row["deltaMs"]), "gcDelta": gc_delta,
                    "netHeapBytes": int(row["heapBytes"]) - int(before["heapBytes"])})
            if float(row["deltaMs"]) > 50:
                long_frames.append({"frame": int(row["frame"]), "wallMs": float(row["deltaMs"]),
                    "gcDelta": [int(row[key]) - int(before[key]) for key in ("gc0", "gc1", "gc2")],
                    "netHeapBytes": int(row["heapBytes"]) - int(before["heapBytes"]),
                    "usedHeapStartBytes": int(before["heapBytes"]), "usedHeapEndBytes": int(row["heapBytes"]),
                    "heapCapacityStartBytes": int(before["heapSizeBytes"]), "heapCapacityEndBytes": int(row["heapSizeBytes"])})
            before = row
        roles[role] = {
            "firstFrame": receipt["firstFrame"], "lastFrame": receipt["lastFrame"], "windowFrames": len(window),
            "warmupFrames": 120, "analyzedFrames": len(selected), "loadingFrames": 0,
            "scenario": {field: start[field] for field in state_fields},
            "boundaryStates": {"start": start, "end": end},
            "frameTableOutput": buffer_receipt,
            "startUtc": start["observedUtc"], "endUtc": end["observedUtc"],
            "frameMs": {"mean": sum(intervals) / len(intervals),
                **{name: intervals[ceil(len(intervals) * fraction) - 1] for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))},
                "max": intervals[-1]},
            "over50": sum(value > 50 for value in intervals), "over100": sum(value > 100 for value in intervals),
            "gcDeltas": [int(selected[-1][key]) - int(window[119][key]) for key in ("gc0", "gc1", "gc2")],
            "netHeapBytes": int(selected[-1]["heapBytes"]) - int(window[119]["heapBytes"]),
            "positiveNetUsedBytes": positive_net_used,
            "positiveNetUsedKiBPerFrame": positive_net_used / len(selected) / 1024,
            "negativeUsedFrames": negative_used_frames,
            "heapCapacityStart": int(window[119]["heapSizeBytes"]), "heapCapacityEnd": int(selected[-1]["heapSizeBytes"]),
            "absoluteHeapBytes": {"usedMin": min(int(row["heapBytes"]) for row in selected),
                "usedMax": max(int(row["heapBytes"]) for row in selected),
                "usedStart": int(window[119]["heapBytes"]), "usedEnd": int(selected[-1]["heapBytes"]),
                "capacityMin": min(int(row["heapSizeBytes"]) for row in selected),
                "capacityMax": max(int(row["heapSizeBytes"]) for row in selected)},
            "longFrames": long_frames,
            "gcEvents": gc_events,
            "observedSeconds": sum(float(row["deltaMs"]) for row in selected) / 1000,
            "gc0EventsPerMinute": (int(selected[-1]["gc0"]) - int(window[119]["gc0"])) * 60000
                / sum(float(row["deltaMs"]) for row in selected),
            "gc0IntervalsSeconds": [following["seconds"] - previous["seconds"]
                for previous, following in zip(gc_events, gc_events[1:])]}
        roles[role]["tickHeap"] = tick_heap_windows(source, selected, role)
        if frequency_windows > 1:
            blocks = []
            for block_index in range(frequency_windows):
                block = selected[block_index * 3000:(block_index + 1) * 3000]
                previous = window[119 + block_index * 3000]
                frame_ms = sorted(float(row["deltaMs"]) for row in block)
                used_deltas = [int(current["heapBytes"]) - int(earlier["heapBytes"])
                    for earlier, current in zip([previous, *block[:-1]], block)]
                blocks.append({"firstFrame": int(block[0]["frame"]), "lastFrame": int(block[-1]["frame"]),
                    "frames": 3000, "meanMs": sum(frame_ms) / 3000,
                    **{name + "Ms": frame_ms[ceil(3000 * fraction) - 1]
                        for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))},
                    "maxMs": frame_ms[-1], "over50": sum(value > 50 for value in frame_ms),
                    "over100": sum(value > 100 for value in frame_ms),
                    "gcDeltas": [int(block[-1][key]) - int(previous[key]) for key in ("gc0", "gc1", "gc2")],
                    "observedSeconds": sum(frame_ms) / 1000,
                    "usedStartBytes": int(previous["heapBytes"]), "usedEndBytes": int(block[-1]["heapBytes"]),
                    "netUsedBytes": sum(used_deltas),
                    "positiveNetUsedBytes": sum(max(value, 0) for value in used_deltas),
                    "negativeUsedFrames": sum(value < 0 for value in used_deltas),
                    "capacityMinBytes": min(int(row["heapSizeBytes"]) for row in block),
                    "capacityMaxBytes": max(int(row["heapSizeBytes"]) for row in block)})
            roles[role]["frequencyWindows"] = blocks
        if scenario in ("Combat", "Boss"):
            with (source / "pair-combat-load.tsv").open(encoding="utf-8-sig", newline="") as stream:
                table = csv.DictReader(stream, delimiter="\t")
                raw_boss = scenario == "Boss" and table.fieldnames == BOSS_RAW_COLUMNS
                if table.fieldnames != (BOSS_COLUMNS if scenario == "Boss" else COMBAT_COLUMNS) and not raw_boss:
                    raise ValueError(f"INVALID(combat-load-schema): {role}")
                load = list(table)
            if [int(row["frame"]) for row in load] != list(range(receipt["firstFrame"], receipt["lastFrame"] + 1)):
                raise ValueError(f"UNCOVERED(nonconsecutive-combat-load): {role}")
            measured_load = load[120:]
            counts = [int(row["projectileStates"]) for row in measured_load]
            if min(counts) < 0:
                raise ValueError(f"INVALID(negative-projectile-count): {role}")
            # No load in an entire retained block cannot be hidden by warm-up or another block.
            empty_blocks = [i for i in range(frequency_windows) if not any(counts[i * 3000:(i + 1) * 3000])]
            invalid_load = [int(row["frame"]) for row in measured_load if
                row["isClient"] != str(role == "B") or row["sessionStarted"] != "True" or row["loading"] != "False"
                or row["sameRoom"] != "True" or row["dead"] != "False" or row["ghost"] != "False"
                or row["inputOverridden"] != "False" or not isfinite(float(row["health"]))
                or float(row["health"]) <= 0 or int(row["initialActorsAlive"]) <= 0
                or (role == "A" and int(row["nativeAiEnabled"]) <= 0) or (role == "B" and int(row["nativeAiEnabled"]) != 0)
                or (scenario == "Boss" and (int(row["bossActorsAlive"]) <= 0
                    or (role == "A" and int(row["nativeBossAiEnabled"]) <= 0)
                    or (role == "B" and int(row["nativeBossAiEnabled"]) != 0)))]
            roles[role]["combatLoad"] = {
                "status": "UNCOVERED(combat-load-or-life)" if invalid_load or empty_blocks else "OBSERVED",
                "zeroProjectileBlocks": empty_blocks,
                "invalidFrames": len(invalid_load), "firstInvalidFrame": invalid_load[0] if invalid_load else None,
                "firstDeathOrGhostFrame": next((int(row["frame"]) for row in load if row["dead"] == "True" or row["ghost"] == "True"), None),
                "initialActorsAliveMin": min(int(row["initialActorsAlive"]) for row in measured_load),
                "initialActorsAliveMax": max(int(row["initialActorsAlive"]) for row in measured_load),
                "nativeAiEnabledMin": min(int(row["nativeAiEnabled"]) for row in measured_load),
                "nativeAiEnabledMax": max(int(row["nativeAiEnabled"]) for row in measured_load),
                "projectileStatesMin": min(int(row["projectileStates"]) for row in measured_load),
                "projectileStatesMax": max(int(row["projectileStates"]) for row in measured_load),
                "projectileStateNonzeroFrames": sum(int(row["projectileStates"]) > 0 for row in measured_load)}
            if scenario == "Boss":
                roles[role]["combatLoad"].update(
                    bossActorsAliveMin=min(int(row["bossActorsAlive"]) for row in measured_load),
                    bossActorsAliveMax=max(int(row["bossActorsAlive"]) for row in measured_load),
                    nativeBossAiEnabledMin=min(int(row["nativeBossAiEnabled"]) for row in measured_load),
                    nativeBossAiEnabledMax=max(int(row["nativeBossAiEnabled"]) for row in measured_load))
                if raw_boss:
                    missing_boss = [int(row["frame"]) for row in measured_load if int(row["bossPresent"]) <= 0
                        or int(row["bossLiving"]) <= 0 or int(row["bossInRoom"]) <= 0]
                    roles[role]["bossPresence"] = {
                        "status": "UNCOVERED(boss-presence)" if missing_boss else "OBSERVED",
                        "missingFrames": len(missing_boss), "firstMissingFrame": missing_boss[0] if missing_boss else None,
                        "goneFrames": sum(int(row["bossGone"]) > 0 for row in measured_load),
                        "inactiveFrames": sum(int(row["bossActive"]) <= 0 for row in measured_load),
                        "zeroAttackableFrames": sum(int(row["bossActorsAlive"]) <= 0 for row in measured_load),
                        "zeroAttackableWithoutGoneFrames": sum(int(row["bossActorsAlive"]) <= 0 and int(row["bossGone"]) <= 0 for row in measured_load),
                        "instanceIds": sorted({int(row["bossInstance"]) for row in measured_load}),
                        "limits": "Original combatLoad validity is unchanged; presence is not an attackable-phase, full actor-table or visible-pixel proof"}
            by_frame = {int(row["frame"]): row for row in measured_load}
            for sample in long_frames:
                sample["combatLoad"] = by_frame[sample["frame"]]
    if roles["A"]["scenario"] != roles["B"]["scenario"]:
        raise ValueError("INVALID(different-peer-scenarios)")
    valid_load = scenario == "Idle" or all(role["combatLoad"]["status"] == "OBSERVED" for role in roles.values())
    floor_label = "first-floor" if target_floor == 1 else "floor-" + str(target_floor)
    return {"status": "OBSERVED" if valid_load else "UNCOVERED(combat-load-or-life)", "directory": str(directory), "productAcceptance": False,
        "pairScenario": scenario,
        "scope": f"Current product {floor_label} natural boss/replica observation with diagnostic health100; not normal difficulty or an optimization result" if scenario == "Boss"
            else f"Current product {floor_label} natural enemy/replica load reproduction; not Steam or an optimization result" if scenario == "Combat"
            else f"Current product {floor_label} idle host/client frame baseline; not combat, Steam or an optimization result",
        "observer": {"recoveryTrace": runtime["recoveryTraceRequested"],
            "pairFrameBuffered": runtime.get("pairFrameBufferedRequested"),
            "phaseTrace": runtime["captureEnv"]["ETGM_PHASE_TRACE"] == "1"},
        "roles": roles,
        "limits": ["Each peer uses its own exact consecutive frame window; no same-tick or WINDOW pairing is claimed.",
            "State receipts are boundary snapshots, not proof that every scene property stayed constant inside the window.",
            "frame-times uses adjacent probe Late entry timestamps; recovery and phase clocks must not be substituted by frame labels.",
            "Heap is signed net-used change, not allocated bytes; gc0/1/2 are reported separately and not summed.",
            "Positive net-used sums max(each adjacent used delta, 0); negative frames remain counted and neither value is actual allocated bytes.",
            "Long-window GC rate uses the collection-counter delta; intervals use positive sample times and cannot reconstruct multiple collections inside one sample.",
            "Absolute used heap is an allocator endpoint, not a measured reachable live set or an independent GC pause timer.",
            "Combat projectileStates are product dictionary counts, not proof that every state is a visible live projectile; initial actors are sampled separately.",
            "Combat uses prescribed movement without firing, natural damage and a native follow camera; death or absent load is not a valid non-reproduction result.",
            "UNCOVERED(full-frame-heap-ledger): Update/Late/render heap and GC anchors are not all present.",
            "Observer on/off measurements are not product fixes; missing trace files in an off arm are expected."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--frequency-windows", type=int, choices=(1, 4, 10), default=1)
    arguments = parser.parse_args()
    result = analyze(arguments.directory, arguments.frequency_windows)
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], arguments.output)


if __name__ == "__main__":
    main()
