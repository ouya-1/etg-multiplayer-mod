"""Read-only 0x30 dispatch, arrival and sampled playback-mode evidence."""

import argparse
import csv
import json
import math
from collections import Counter, defaultdict
from pathlib import Path


def table(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream, delimiter="\t"))


def position_gap(gap, positions, client_frames):
    if not gap["exactArrivalSequences"]:
        return {"status": "UNCOVERED(position-arrival-boundaries)"}
    rows = [row for row in positions.get(gap["id"], [])
        if gap["clientBeforeTicks"] <= int(row["ticks"]) <= gap["clientAfterTicks"]]
    if len(rows) < 2:
        return {"status": "UNCOVERED(position-samples)", "rows": len(rows)}
    if any(not math.isfinite(float(row[key])) for row in rows
           for key in ("gameDelta", "worldX", "worldY", "screenX", "screenY")):
        return {"status": "UNCOVERED(position-nonfinite)", "rows": len(rows)}
    if any(int(later["frame"]) != int(earlier["frame"]) + 1 or int(later["ticks"]) <= int(earlier["ticks"])
           or later["objectId"] != earlier["objectId"]
           for earlier, later in zip(rows, rows[1:])):
        return {"status": "UNCOVERED(position-frame-gap-or-object-change)", "rows": len(rows)}
    conditions = {"activeRendererInView": all(int(row["active"]) == int(row["spriteEnabled"]) == int(row["inView"]) == 1 for row in rows),
        "gameClockAdvancing": all(float(row["gameDelta"]) > 0 for row in rows),
        "localFramesUnderOrEqual50Ms": all(float(client_frames[int(row["frame"])]["deltaMs"]) <= 50 for row in rows)}
    available = all(conditions.values())
    world_steps = [math.hypot(float(later["worldX"]) - float(earlier["worldX"]),
                             float(later["worldY"]) - float(earlier["worldY"])) for earlier, later in zip(rows, rows[1:])]
    screen_steps = [math.hypot(float(later["screenX"]) - float(earlier["screenX"]),
                              float(later["screenY"]) - float(earlier["screenY"])) for earlier, later in zip(rows, rows[1:])]
    stationary_spans = {}
    for name, steps, threshold in (("world", world_steps, 0.0001), ("screen", screen_steps, 0.5)):
        current = 0
        longest = 0
        for index, value in enumerate(steps):
            current = current + int(rows[index + 1]["ticks"]) - int(rows[index]["ticks"]) if value <= threshold else 0
            longest = max(longest, current)
        stationary_spans[name] = longest * 1000 / gap["clockFrequency"]
    return {"status": "OBSERVED(position-trajectory)" if available else "UNCOVERED(position-active-projection-or-game-clock)",
        "rows": len(rows), "firstFrame": int(rows[0]["frame"]), "lastFrame": int(rows[-1]["frame"]),
        "conditions": conditions,
        "spanMs": (int(rows[-1]["ticks"]) - int(rows[0]["ticks"])) * 1000 / gap["clockFrequency"],
        "arrivalGapMs": gap["clientArrivalGapMs"],
        "worldStepMin": min(world_steps), "worldStepMax": max(world_steps),
        "screenStepMinPixels": min(screen_steps), "screenStepMaxPixels": max(screen_steps),
        "worldStationarySteps": sum(value <= 0.0001 for value in world_steps),
        "screenStationarySteps": sum(value <= 0.5 for value in screen_steps),
        "longestWorldStationarySpanMs": stationary_spans["world"],
        "longestScreenStationarySpanMs": stationary_spans["screen"],
        "limits": "Only the reported interior sample span is observed, not necessarily the whole arrival gap. Late sprite-transform/projection samples are not occlusion, raster pixels or guaranteed final execution order; stationary thresholds are diagnostics and screen motion includes camera motion."}


def dispatch_gaps(packets, frames, client_frames, client_load, host_load, host_gc, client_gc, frequency, playback):
    partial_packets = [packet for packet in packets["A"] if int(packet["records"]) > (23 if "id22" in packet else 8)]
    arrivals = defaultdict(list)
    for packet in packets["B"]:
        for index in range(min(int(packet["records"]), 23 if "id22" in packet else 8)):
            arrivals[(int(packet["sequence"]), int(packet["sourceMillis"]), int(packet["id" + str(index)]))].append(packet)
    previous = {}
    gaps = []
    first = frames["roles"]["A"]["firstFrame"] + 120
    last = frames["roles"]["A"]["lastFrame"]
    client_first = frames["roles"]["B"]["firstFrame"] + 120
    client_last = frames["roles"]["B"]["lastFrame"]
    for packet in packets["A"]:
        if not first <= int(packet["frame"]) <= last:
            continue
        for index in range(min(int(packet["records"]), 23 if "id22" in packet else 8)):
            identity = int(packet["id" + str(index)])
            prior = previous.get(identity)
            previous[identity] = packet
            if prior is None:
                continue
            start, end = int(prior["ticks"]), int(packet["ticks"])
            gap_ms = (end - start) * 1000 / frequency
            if gap_ms <= 100:
                continue
            unrecorded_members = [{"sequence": int(partial["sequence"]), "frame": int(partial["frame"]),
                "records": int(partial["records"])} for partial in partial_packets if start < int(partial["ticks"]) < end]
            before_key = (int(prior["sequence"]), int(prior["sourceMillis"]), identity)
            after_key = (int(packet["sequence"]), int(packet["sourceMillis"]), identity)
            before_arrivals, after_arrivals = arrivals[before_key], arrivals[after_key]
            before = max(before_arrivals, key=lambda row: int(row["ticks"])) if before_arrivals else None
            after = min(after_arrivals, key=lambda row: int(row["ticks"])) if after_arrivals else None
            exact = before is not None and after is not None and int(after["ticks"]) > int(before["ticks"])
            arrival_ms = None
            normal = None
            living = None
            client_overlap = None
            observed_modes = None
            if exact:
                arrival_start, arrival_end = int(before["ticks"]), int(after["ticks"])
                arrival_ms = (arrival_end - arrival_start) * 1000 / frequency
                selected = list(range(int(before["frame"]), int(after["frame"]) + 1))
                if selected and all(client_first <= frame <= client_last and frame in client_frames and frame in client_load for frame in selected):
                    normal = all(float(client_frames[frame]["deltaMs"]) <= 50 for frame in selected)
                    living = all(client_load[frame]["dead"] == "False" and client_load[frame]["ghost"] == "False"
                        and client_load[frame]["loading"] == "False" and client_load[frame]["inputOverridden"] == "False"
                        and client_load[frame]["sameRoom"] == "True" and float(client_load[frame]["health"]) > 0 for frame in selected)
                client_overlap = sum(cycle["startTicks"] < arrival_end and cycle["endTicks"] > arrival_start for cycle in client_gc)
                observed_modes = dict(Counter(int(row["mode"]) for row in playback.get(identity, [])
                    if arrival_start <= int(row["ticks"]) <= arrival_end))
            matching = [cycle for cycle in host_gc if cycle["startTicks"] < end and cycle["endTicks"] > start]
            host_selected = list(range(int(prior["frame"]), int(packet["frame"]) + 1))
            host_actors = min(int(host_load[frame]["initialActorsAlive"]) for frame in host_selected) \
                if all(frame in host_load and "initialActorsAlive" in host_load[frame] for frame in host_selected) else None
            client_actors = min(int(client_load[frame]["initialActorsAlive"]) for frame in selected) \
                if exact and all(frame in client_load and "initialActorsAlive" in client_load[frame] for frame in selected) else None
            gaps.append({"id": identity, "beforeSequence": before_key[0], "afterSequence": after_key[0],
                "clockFrequency": frequency,
                "beforeSourceMillis": before_key[1], "afterSourceMillis": after_key[1],
                "hostBeforeTicks": start, "hostAfterTicks": end,
                "hostBeforeFrame": int(prior["frame"]), "hostAfterFrame": int(packet["frame"]),
                "clientBeforeTicks": int(before["ticks"]) if exact else None,
                "clientAfterTicks": int(after["ticks"]) if exact else None,
                "clientBeforeFrame": int(before["frame"]) if exact else None,
                "clientAfterFrame": int(after["frame"]) if exact else None,
                "hostDispatchGapMs": gap_ms, "hostGcOverlapCount": len(matching),
                "hostMemberContinuity": "UNCOVERED(intervening-unrecorded-packet-members)" if unrecorded_members else "OBSERVED(recorded-member-continuity)",
                "hostInterveningPartialPackets": unrecorded_members,
                "hostGcOverlapMs": sum((min(end, cycle["endTicks"]) - max(start, cycle["startTicks"])) * 1000 / frequency for cycle in matching),
                "exactArrivalSequences": exact, "clientArrivalGapMs": arrival_ms,
                "sampledPlaybackModeRowsDuringArrivalGap": observed_modes,
                "clientFramesUnderOrEqual50Ms": normal, "clientLifeAndRoomValid": living, "clientGcOverlapCount": client_overlap,
                "hostInitialActorsAliveMin": host_actors, "clientInitialActorsAliveMin": client_actors})
    unique = {(row["beforeSequence"], row["beforeSourceMillis"], row["afterSequence"], row["afterSourceMillis"]) for row in gaps}
    joint = [row for row in gaps if row["hostGcOverlapCount"] > 0 and row["exactArrivalSequences"]
        and row["clientFramesUnderOrEqual50Ms"] is True and row["clientLifeAndRoomValid"] is True and row["clientGcOverlapCount"] == 0]
    return {"thresholdMs": 100, "memberGapsOverThreshold": len(gaps), "uniquePacketPairsOverThreshold": len(unique),
        "hostGcAssociatedMemberGaps": sum(row["hostGcOverlapCount"] > 0 for row in gaps),
        "memberGapsWithUnrecordedInterveningMembers": sum(bool(row["hostInterveningPartialPackets"]) for row in gaps),
        "livingNormalClientNoGcExactArrivalHostGcMemberGaps": len(joint),
        "livingNormalClientNoGcExactArrivalHostGcUniquePacketPairs": len({(row["beforeSequence"], row["beforeSourceMillis"],
            row["afterSequence"], row["afterSourceMillis"]) for row in joint}),
        "threeInitialActorsEachEndJointMemberGaps": sum(row["hostInitialActorsAliveMin"] == 3
            and row["clientInitialActorsAliveMin"] == 3 for row in joint),
        "gaps": gaps, "limits": ["Threshold is a diagnostic dispatch-gap threshold, not a HOLD/pixel-stall criterion.",
            "Only the recorded member columns are observed; old first-eight tables can miss intervening members and create apparent member gaps.",
            "Member gaps and unique packet pairs are separate denominators; neither counts independent causal stalls.",
            "Handler-entry matching is not accepted-record or SDK-delivery evidence, and collector overlap is association only."]}


def analyze(directory):
    frames = json.loads((directory / "frame-analysis.json").read_text(encoding="utf-8-sig"))
    native = json.loads((directory / "native-analysis.json").read_text(encoding="utf-8-sig"))
    runtime = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    if runtime["status"] != "RECORDED" or not runtime["sourceGapTraceRequested"]:
        raise ValueError("UNCOVERED(source-gap-run)")
    packets = {}
    samples = {}
    positions = defaultdict(list)
    position_requested = False
    frequency = None
    for role in ("A", "B"):
        source = directory / role
        status = json.loads((source / "source-gap-status.json").read_text(encoding="utf-8-sig"))
        if status["status"] != "RECORDED" or status["packetDropped"] or status["sampleDropped"]:
            raise ValueError("UNCOVERED(source-gap-recording-or-truncation)")
        if frequency is not None and frequency != status["clockFrequency"]:
            raise ValueError("INVALID(source-gap-QPC-frequency)")
        frequency = status["clockFrequency"]
        packets[role] = table(source / "source-gap-packets.tsv")
        member_capacity = status.get("packetMemberCapacity", 8)
        if member_capacity not in (8, 23) or any("id" + str(index) not in row
                for row in packets[role] for index in range(member_capacity)):
            raise ValueError("UNCOVERED(source-gap-member-columns)")
        samples[role] = table(source / "source-gap-playback.tsv")
        if status.get("positionRequested", False):
            position_requested = True
            recorded_positions = table(source / "source-gap-positions.tsv")
            if status["positionDropped"] or len(recorded_positions) != status["positionRows"]:
                raise ValueError("UNCOVERED(position-recording-or-truncation)")
            if [int(row["ticks"]) for row in recorded_positions] != sorted(int(row["ticks"]) for row in recorded_positions):
                raise ValueError("INVALID(position-row-order)")
            if role == "B":
                for row in recorded_positions:
                    if frames["roles"]["B"]["firstFrame"] + 120 <= int(row["frame"]) <= frames["roles"]["B"]["lastFrame"]:
                        positions[int(row["id"])].append(row)
        if len(packets[role]) != status["packetRows"] or len(samples[role]) != status["sampleRows"]:
            raise ValueError("UNCOVERED(source-gap-row-count)")
        receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
        if status["firstFrame"] != receipt["firstFrame"] or status["lastFrame"] != receipt["lastFrame"]:
            raise ValueError("INVALID(source-gap-boundaries)")
        for rows in (packets[role], samples[role]):
            if any(not receipt["firstFrame"] <= int(row["frame"]) <= receipt["lastFrame"] for row in rows):
                raise ValueError("INVALID(source-gap-row-outside-window)")
            if [int(row["ticks"]) for row in rows] != sorted(int(row["ticks"]) for row in rows):
                raise ValueError("INVALID(source-gap-row-order)")
    if not frequency or not packets["A"] or not packets["B"] or not samples["B"]:
        return {"status": "UNCOVERED(source-gap-no-dispatch-arrival-or-playback)", "episodes": []}
    if native["status"] != "OBSERVED":
        raise ValueError("UNCOVERED(source-gap-native-GC)")
    members = {role: defaultdict(list) for role in ("A", "B")}
    for role in ("A", "B"):
        for row in packets[role]:
            for member_index in range(min(int(row["records"]), 23 if "id22" in row else 8)):
                members[role][(int(row["sourceMillis"]), int(row["id" + str(member_index)]))].append(row)
    by_entity = defaultdict(list)
    modes = Counter()
    retained_first = frames["roles"]["B"]["firstFrame"] + 120
    for row in samples["B"]:
        if int(row["frame"]) >= retained_first:
            by_entity[int(row["id"])].append(row)
            modes[int(row["mode"])] += 1
    client_frames = {int(row["frame"]): row for row in table(directory / "B/frame-times.tsv")}
    client_load = {int(row["frame"]): row for row in table(directory / "B/pair-combat-load.tsv")}
    host_load = {int(row["frame"]): row for row in table(directory / "A/pair-combat-load.tsv")}
    host_gc = native["roles"]["A"]["gcCycles"]
    client_gc = native["roles"]["B"]["gcCycles"]
    episodes = []
    for identity, rows in by_entity.items():
        index = 0
        while index < len(rows):
            if int(rows[index]["mode"]) != 2:
                index += 1
                continue
            begin = index
            while index + 1 < len(rows) and int(rows[index + 1]["mode"]) == 2 \
                    and int(rows[index + 1]["frame"]) == int(rows[index]["frame"]) + 1 \
                    and rows[index + 1]["sourceMillis"] == rows[begin]["sourceMillis"]:
                index += 1
            end = index
            before = rows[begin - 1] if begin else None
            following = rows[end + 1] if end + 1 < len(rows) else None
            observed_boundaries = before is not None and following is not None \
                and int(before["frame"]) == int(rows[begin]["frame"]) - 1 \
                and int(following["frame"]) == int(rows[end]["frame"]) + 1 \
                and int(before["mode"]) != 2 and int(following["mode"]) != 2
            start_ticks = int(before["ticks"]) if before else int(rows[begin]["ticks"])
            end_ticks = int(rows[end]["ticks"])
            local_gc = [cycle for cycle in client_gc if cycle["startTicks"] < end_ticks and cycle["endTicks"] > start_ticks]
            normal_frames = all(float(client_frames[int(row["frame"])]["deltaMs"]) <= 50
                for row in rows[max(0, begin - 1):end + 1])
            valid_life = all(client_load[int(row["frame"])]["dead"] == "False"
                and client_load[int(row["frame"])]["ghost"] == "False"
                and client_load[int(row["frame"])]["loading"] == "False"
                and client_load[int(row["frame"])]["inputOverridden"] == "False"
                and client_load[int(row["frame"])]["sameRoom"] == "True"
                and float(client_load[int(row["frame"])]["health"]) > 0
                for row in rows[max(0, begin - 1):end + 1])
            game_clock_advancing = before is not None and float(rows[end]["displayTime"]) > float(before["displayTime"]) \
                and all(float(row["gameDelta"]) > 0 for row in rows[begin:end + 1])
            previous_source = int(rows[begin]["sourceMillis"])
            next_source = int(following["sourceMillis"]) if following else None
            prior_dispatch = members["A"].get((previous_source, identity), [])
            next_dispatch = members["A"].get((next_source, identity), []) if next_source is not None else []
            prior_arrival = members["B"].get((previous_source, identity), [])
            next_arrival = members["B"].get((next_source, identity), []) if next_source is not None else []
            matching_host_gc = []
            dispatch_gap_ms = None
            arrival_gap_ms = None
            exact_packet_sequences = False
            if prior_dispatch and next_dispatch and prior_arrival and next_arrival \
                    and 0 < ((next_source - previous_source) & 0xFFFFFFFF) < 0x80000000:
                prior_matches = [row for row in prior_dispatch if row["sequence"] in {item["sequence"] for item in prior_arrival}]
                next_matches = [row for row in next_dispatch if row["sequence"] in {item["sequence"] for item in next_arrival}]
                exact_packet_sequences = bool(prior_matches and next_matches)
                if exact_packet_sequences:
                    prior = max(prior_matches, key=lambda row: int(row["ticks"]))
                    following_packet = min(next_matches, key=lambda row: int(row["ticks"]))
                    prior_ticks = int(prior["ticks"])
                    next_ticks = int(following_packet["ticks"])
                    arrival_gap_ms = (min(int(row["ticks"]) for row in next_arrival if row["sequence"] == following_packet["sequence"])
                        - max(int(row["ticks"]) for row in prior_arrival if row["sequence"] == prior["sequence"])) * 1000 / frequency
                if exact_packet_sequences and next_ticks > prior_ticks:
                    dispatch_gap_ms = (next_ticks - prior_ticks) * 1000 / frequency
                    matching_host_gc = [cycle["startTicks"] for cycle in host_gc
                        if cycle["startTicks"] < next_ticks and cycle["endTicks"] > prior_ticks]
            episodes.append({"id": identity, "firstFrame": int(rows[begin]["frame"]), "lastFrame": int(rows[end]["frame"]),
                "sampleFrames": end - begin + 1, "sampleSpanMs": (end_ticks - start_ticks) * 1000 / frequency,
                "sourceMillis": previous_source, "nextSourceMillis": next_source,
                "clientFramesUnderOrEqual50Ms": normal_frames, "clientGcOverlapCount": len(local_gc),
                "hostDispatchGapMs": dispatch_gap_ms, "hostGcOverlapStartTicks": matching_host_gc,
                "clientArrivalGapMs": arrival_gap_ms, "exactPacketSequences": exact_packet_sequences,
                "observedEpisodeBoundaries": observed_boundaries,
                "clientLifeAndRoomValid": valid_life, "clientGameClockAdvancing": game_clock_advancing,
                "followingSampleExists": following is not None,
                "limits": "State-mode sample, not pixels; exact sequence/member anchors do not exclude network/queue effects or unrecorded members beyond the recorded columns"})
            index += 1
    gaps = dispatch_gaps(packets, frames, client_frames, client_load, host_load, host_gc, client_gc, frequency, by_entity)
    if position_requested:
        for gap in gaps["gaps"]:
            gap["positionTrajectory"] = position_gap(gap, positions, client_frames)
    return {"status": "OBSERVED(sampled-source-gap-state)", "productAcceptance": False,
        "positionRequested": position_requested, "dispatchGaps": gaps,
        "packetRows": {role: len(rows) for role, rows in packets.items()}, "sampledEntityCount": len(by_entity),
        "packetMemberCapacity": {role: 23 if packets[role] and "id22" in packets[role][0] else 8 for role in ("A", "B")},
        "sampledModeRows": dict(modes), "holdEpisodes": len(episodes),
        "normalClientNoGcHoldEpisodes": sum(row["observedEpisodeBoundaries"]
            and row["clientFramesUnderOrEqual50Ms"] and row["clientGcOverlapCount"] == 0 for row in episodes),
        "normalClientNoGcHostGcAssociatedEpisodes": sum(row["clientFramesUnderOrEqual50Ms"]
            and row["observedEpisodeBoundaries"] and row["clientGcOverlapCount"] == 0
            and bool(row["hostGcOverlapStartTicks"]) for row in episodes),
        "exactMemberNormalClientNoGcHostGcAssociatedEpisodes": sum(row["clientFramesUnderOrEqual50Ms"]
            and row["observedEpisodeBoundaries"] and row["clientGcOverlapCount"] == 0 and row["exactPacketSequences"]
            and bool(row["hostGcOverlapStartTicks"]) for row in episodes),
        "livingAdvancingExactMemberNormalClientNoGcHostGcAssociatedEpisodes": sum(row["clientFramesUnderOrEqual50Ms"]
            and row["observedEpisodeBoundaries"] and row["clientGcOverlapCount"] == 0 and row["exactPacketSequences"]
            and row["clientLifeAndRoomValid"] and row["clientGameClockAdvancing"]
            and bool(row["hostGcOverlapStartTicks"]) for row in episodes),
        "episodes": episodes, "limits": [
            "Only 0x30 dispatch/handler packets are recorded; playback/positions still sample at most eight contemporaneous selected replicas, not a pixel census",
            "QPC intervals are from the same machine; no same-tick or WINDOW frame matching is used",
            "HOLD is the product's returned sample mode, not proof of a visible stall or the cause of that mode",
            "Host dispatch is wrapper acceptance, not SDK send acceptance; client handler entry is not per-record acceptance",
            "Host collector overlap with a dispatch gap is an association, not exclusive host-GC causality",
            "Client local frame time and GC overlap are separate from replica sample starvation",
            "No product fix, timing threshold change, frequency reduction or heap strategy is asserted"]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    options = parser.parse_args()
    result = analyze(options.directory)
    options.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], options.output)


if __name__ == "__main__":
    main()
