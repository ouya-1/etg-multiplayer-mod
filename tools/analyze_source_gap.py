"""Read-only 0x30 dispatch, arrival and sampled playback-mode evidence."""

import argparse
import csv
import json
from collections import Counter, defaultdict
from pathlib import Path


def table(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream, delimiter="\t"))


def analyze(directory):
    frames = json.loads((directory / "frame-analysis.json").read_text(encoding="utf-8-sig"))
    native = json.loads((directory / "native-analysis.json").read_text(encoding="utf-8-sig"))
    runtime = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    if runtime["status"] != "RECORDED" or not runtime["sourceGapTraceRequested"]:
        raise ValueError("UNCOVERED(source-gap-run)")
    packets = {}
    samples = {}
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
        samples[role] = table(source / "source-gap-playback.tsv")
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
            for member_index in range(min(int(row["records"]), 8)):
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
                "limits": "State-mode sample, not pixels; exact sequence/member anchors do not exclude network/queue effects or unrecorded members beyond first8"})
            index += 1
    return {"status": "OBSERVED(sampled-source-gap-state)", "productAcceptance": False,
        "packetRows": {role: len(rows) for role, rows in packets.items()}, "sampledEntityCount": len(by_entity),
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
            "Only 0x30 and at most eight contemporaneous selected replicas are sampled; it is not a census",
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
