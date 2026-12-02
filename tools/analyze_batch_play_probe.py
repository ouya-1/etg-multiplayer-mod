"""只读比较固定帧或自然交火探针，输出各端 PROFILE/ALLOC 的帧加权 JSON。"""

import argparse
from bisect import bisect_left
import csv
from datetime import datetime, time, timedelta
import json
from math import isfinite
from pathlib import Path
import re


ROLES = ("A", "B")
PROFILE = ("tail", "session", "net", "vitals", "telegraphs", "bossPresentation")
ALLOC = ("modKB/f", "preKB/f", "midKB/f")
SETTINGS = ("frameTimingPair", "pairFrames", "pairScenario", "pairFloor", "pairFrameRate",
            "seed", "networkProfile", "networkSeed", "probeProfile", "captureProfile", "perfCounters",
            "graphicsThreading", "graphicsBackend", "cameraView", "clockSource", "remotePoseClock",
            "pairFrameBufferedRequested", "captureEnv")
COMBAT_SETTINGS = SETTINGS[5:] + ("generationScheduler", "frameTiming", "fullRun")
SCENE = ("floor", "scene", "room", "character", "cameraSize", "targetFrameRate", "vSyncCount")
EDGE_SECONDS = 0.100
DAY_SECONDS = 86400
EXCEPTION = re.compile(r"\b\w*Exception(?:\[\w+\])?(?=\s*:|\s*$)")
MIRRORED = re.compile(r"^\[\w+\s*:\s*(?:EtG Multiplayer|RealPlayProbe)\s*\]")


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def read_table(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        yield from csv.DictReader(stream, delimiter="\t")


def local_seconds(clock):
    return clock.hour * 3600 + clock.minute * 60 + clock.second + clock.microsecond / 1e6


def wall_offset(stamp, start):
    return (local_seconds(time.fromisoformat(stamp)) - start + DAY_SECONDS / 2) % DAY_SECONDS - DAY_SECONDS / 2


def read_window(directory, role, frames):
    receipt = read_json(directory / "frame-timing-pair.json")
    if receipt["status"] != "RECORDED":
        raise ValueError(f"role recording status={receipt['status']!r}")
    start = read_json(directory / "frame-timing-pair-start.json")
    end = read_json(directory / "frame-timing-pair-end.json")
    first, last = receipt["firstFrame"], receipt["lastFrame"]
    scenario = receipt["scenario"]
    if (receipt["role"] != role or receipt["productAcceptance"] is not False
            or scenario not in ("Idle", "Combat", "Boss") or receipt["frames"] != frames
            or first != start["frame"] + 1 or last != end["frame"] - 1 or last - first + 1 != frames):
        raise ValueError("fixed-frame receipt or boundaries do not match")
    if any(state["loading"] or state["foyer"] or not state["sessionStarted"]
           or (scenario == "Idle" and state["inputOverridden"])
           or state["isClient"] != (role == "B") or state["vSyncCount"] != 0 for state in (start, end)):
        raise ValueError("role, session or scene not ready at boundary")
    scene = {name: start[name] for name in SCENE}
    if any(end[name] != value for name, value in scene.items()):
        raise ValueError("scene or frame settings changed within recording")
    rows = [row for row in read_table(directory / "frame-times.tsv") if first <= int(row["frame"]) <= last]
    if [int(row["frame"]) for row in rows] != list(range(first, last + 1)):
        raise ValueError(f"expected {frames} consecutive frame rows, found {len(rows)}")
    if any(row["loading"] != "False" for row in rows):
        raise ValueError("loading inside fixed frame range")
    bounds, timeline = frame_clock(rows)
    return {"firstFrame": first, "lastFrame": last, "frames": len(rows), "scenario": scenario, "scene": scene,
            **bounds}, timeline


def frame_clock(rows):
    if len(rows) < 2:
        raise ValueError("fewer than two wall clock frame anchors")
    timestamps = [datetime.fromisoformat(row["wallClock"]) for row in rows]
    first_wall, last_wall = timestamps[0], timestamps[-1]
    first_time, last_time = (float(row["seconds"]) for row in (rows[0], rows[-1]))
    if first_wall.utcoffset() is None or any(stamp.utcoffset() != first_wall.utcoffset() for stamp in timestamps):
        raise ValueError("fixed frame wall clock offset missing or changed")
    timeline = [(stamp - first_wall).total_seconds() for stamp in timestamps]
    if (any(previous >= following for previous, following in zip(timeline, timeline[1:]))
            or not all(isfinite(value) for value in (first_time, last_time)) or not timeline[-1] < DAY_SECONDS / 2
            or abs(timeline[-1] - (last_time - first_time)) > EDGE_SECONDS):
        raise ValueError("wall clock and Unity frame times do not agree")
    return {"firstWall": first_wall.isoformat(), "lastWall": last_wall.isoformat(), "wallSeconds": timeline[-1],
            "firstUnitySeconds": first_time, "lastUnitySeconds": last_time}, timeline


def check_load(directory, window, role):
    if window["scenario"] == "Idle":
        return None
    rows = list(read_table(directory / "pair-combat-load.tsv"))
    if [int(row["frame"]) for row in rows] != list(range(window["firstFrame"], window["lastFrame"] + 1)):
        raise ValueError("combat load table does not cover the fixed frame range")
    client = role == "B"
    actors, projectiles, invalid = [], [], []
    for row in rows:
        actors.append(int(row["initialActorsAlive"]))
        projectiles.append(int(row["projectileStates"]))
        native_ai = int(row["nativeAiEnabled"])
        native_boss_ai = int(row["nativeBossAiEnabled"]) if window["scenario"] == "Boss" else native_ai
        if (row["isClient"] != str(client) or row["sessionStarted"] != "True" or row["sameRoom"] != "True"
                or any(row[name] != "False" for name in ("loading", "inputOverridden", "dead", "ghost"))
                or not float(row["health"]) > 0 or actors[-1] <= 0
                or (native_ai != 0 or native_boss_ai != 0 if client else min(native_ai, native_boss_ai) <= 0)
                or (window["scenario"] == "Boss" and int(row["bossActorsAlive"]) <= 0)):
            invalid.append(int(row["frame"]))
    return {"invalidFrames": len(invalid), "firstInvalidFrame": next(iter(invalid), None),
            "actorsMinMax": [min(actors), max(actors)], "projectileStatesMinMax": [min(projectiles), max(projectiles)],
            "projectileStateNonzeroFrames": sum(count > 0 for count in projectiles)}


def read_combat(directory, terminal):
    rows = [(number, row) for number, row in enumerate(read_table(directory / "combat.tsv"), 2)
            if row.get("seconds") and row.get("phase")]
    fights = [(number, row) for number, row in rows if row["phase"] == "fight"]
    if len(fights) < 2:
        raise ValueError("fewer than two phase=fight rows in combat.tsv")
    (first_line, first), (last_line, last) = fights[0], fights[-1]
    start, end = float(first["seconds"]), float(last["seconds"])
    retained = [row for number, row in rows if first_line <= number <= last_line]
    seconds = [float(row["seconds"]) for row in retained]
    if (not all(isfinite(value) for value in seconds) or not start < end
            or any(previous > following for previous, following in zip(seconds, seconds[1:]))):
        raise ValueError("combat.tsv clock did not advance monotonically")
    fields = ("shots", "hits", "enemyShots", "deaths")
    counters = {}
    for field in fields:
        if first.get(field) not in (None, "") and last.get(field) not in (None, ""):
            before, after = int(first[field]), int(last[field])
            counters[field] = {"inInterval": after - before if after >= before else None, "atCutoff": after}
        else:
            counters[field] = {"inInterval": None, "atCutoff": None}
    hp = [float(row["hp"]) if row.get("hp") not in (None, "") else None for row in retained]
    later = next((row for number, row in rows if number > last_line), None)
    return {"scenario": "NativeCombat", "cutoff": {"source": str(directory / "combat.tsv"),
                "firstFightSeconds": start, "lastFightSeconds": end, "firstLine": first_line, "lastLine": last_line,
                "firstFloor": first.get("floor"), "lastFloor": last.get("floor"), "closed": terminal,
                "endReason": "observed-next-phase" if later else "terminal-last-fight-row" if terminal else "latest-visible-fight-row",
                "afterCutoff": {"phase": later["phase"], "seconds": float(later["seconds"])} if later else None},
            "observations": {**counters, "hpStart": hp[0], "hpEnd": hp[-1],
                "sampledHpLoss": sum(max(before - after, 0) for before, after in zip(hp, hp[1:]))
                                 if all(value is not None for value in hp) else None, "exactDamageDealt": None}}


def combat_clock(directory, cutoff):
    start, end = cutoff["firstFightSeconds"], cutoff["lastFightSeconds"]
    try:
        source = directory / "frame-times.tsv"
        if not source.is_file():
            source = directory / "frames.tsv"
        rows = [row for row in read_table(source) if start <= float(row["seconds"]) <= end]
        if not rows or float(rows[0]["seconds"]) - start > EDGE_SECONDS or end - float(rows[-1]["seconds"]) > EDGE_SECONDS:
            raise ValueError("frame table does not bracket combat cutoff")
        first, last = int(rows[0]["frame"]), int(rows[-1]["frame"])
        if [int(row["frame"]) for row in rows] != list(range(first, last + 1)):
            raise ValueError("nonconsecutive frame table inside combat cutoff")
        bounds, timeline = frame_clock(rows)
        return {**bounds, "frames": len(rows), "clockSource": str(source),
                "firstFrame": first, "lastFrame": last}, timeline, [
                    stamp for stamp, row in zip(timeline, rows) if row["loading"].lower() == "true"]
    except (OSError, ValueError, KeyError) as error:
        frame_gap = str(error)
    zone = datetime.fromisoformat(read_json(directory / "launch.json")["start"]).tzinfo
    source = directory / "realplay.log"
    offsets = []
    with source.open(encoding="utf-8-sig", errors="replace") as stream:
        for line in stream:
            if match := re.match(r"([\d.]+) MUSIC-TRACE utc=(\S+)", line):
                offsets.append(datetime.fromisoformat(match[2]) - timedelta(seconds=float(match[1])))
    if zone is None or len(offsets) < 2 or (max(offsets) - min(offsets)).total_seconds() > EDGE_SECONDS:
        raise ValueError(f"unavailable combat clock: {frame_gap}; no consistent MUSIC-TRACE anchors")
    anchor = min(offsets).astimezone(zone)
    return {"firstWall": (anchor + timedelta(seconds=start)).isoformat(),
            "lastWall": (anchor + timedelta(seconds=end)).isoformat(), "wallSeconds": end - start,
            "firstUnitySeconds": start, "lastUnitySeconds": end, "frames": None,
            "clockSource": f"{source} (MUSIC-TRACE; {len(offsets)} anchors)", "frameClockMissing": frame_gap}, None, []


def product_log(directory):
    pid = int(read_json(directory / "launch.json")["pid"])
    name = f"etgm_pid{pid}.log"
    source = directory / "BepInEx/plugins/etgm_logs" / name
    return source if source.is_file() else directory / "product-logs" / name


def combat_diagnostics(directory, window):
    result = {}
    cutoff = window.get("cutoff")
    wall_start = local_seconds(datetime.fromisoformat(window["firstWall"])) if "firstWall" in window else None
    sources = {"probe": directory / "realplay.log", "engine": directory / "player.log"}
    try:
        sources["product"] = product_log(directory)
    except (OSError, ValueError, KeyError):
        result["product"] = {"exceptionRecords": None}
    for label, source in sources.items():
        entry = {"source": str(source), "exceptionRecords": None, "inFightExceptionRecords": None}
        result[label] = entry
        try:
            with source.open(encoding="utf-8-sig", errors="replace") as stream:
                count, fight_count, observed = 0, 0, False
                failures, boss_evidence = [], []
                for number, line in enumerate(stream, 1):
                    observed = observed or bool(line.strip())
                    probe = re.match(r"([\d.]+) (.*)", line) if label == "probe" else None
                    if probe and probe[2].startswith("FAIL "):
                        failures.append({"line": number, "seconds": float(probe[1]), "message": probe[2].strip()})
                    if probe and probe[2].startswith("CHECK True COMBAT live native boss observed before first clear"):
                        boss_evidence.append({"line": number, "seconds": float(probe[1])})
                    if EXCEPTION.search(line) and not (label == "engine" and MIRRORED.match(line)):
                        count += 1
                        if probe and cutoff and cutoff["firstFightSeconds"] <= float(probe[1]) <= cutoff["lastFightSeconds"]:
                            fight_count += 1
                        if label == "product" and wall_start is not None and re.match(r"\d\d:\d\d:\d\d\.\d+ ", line):
                            fight_count += 0 <= wall_offset(line.split(" ", 1)[0], wall_start) <= window["wallSeconds"]
                entry["exceptionRecords"] = count if observed else None
                if observed and ((label == "probe" and cutoff) or (label == "product" and wall_start is not None)):
                    entry["inFightExceptionRecords"] = fight_count
                if label == "probe":
                    entry.update(failures=failures, bossClearEvidence=boss_evidence)
        except OSError:
            pass
    counts = [entry["exceptionRecords"] for entry in result.values()]
    return {**result, "totalExceptionRecords": sum(counts) if all(count is not None for count in counts) else None}


def summarize_windows(windows, names, per_frame):
    metrics = {}
    for name in names:
        observed = [(frames, values[name]) for _, frames, values, _ in windows if name in values]
        frames = sum(count for count, _ in observed)
        metrics[name] = {"value": (sum(value * (count if per_frame else 1) for count, value in observed) / frames
                                   if frames else None), "windows": len(observed), "frames": frames,
                         "status": "observed" if observed and len(observed) == len(windows) else
                                   "partial" if observed else "unavailable"}
    return {"windows": len(windows), "frames": sum(count for _, count, _, _ in windows),
            "lines": [line for line, _, _, _ in windows], "ranges": [bounds for _, _, _, bounds in windows],
            "metrics": metrics}


def read_metrics(directory, window, timeline, role, loading=(), adjacent_alloc=False, alloc_load_known=True):
    source = product_log(directory)
    wall_start = local_seconds(datetime.fromisoformat(window["firstWall"]))
    reports, allocations = [], []
    current = None
    previous_alloc = None
    with source.open(encoding="utf-8-sig", errors="replace") as stream:
        for number, line in enumerate(stream, 1):
            stamp, separator, message = line.rstrip().partition(" ")
            if not separator or not message.startswith(("PROFILE ", "ALLOC-ATTR ")):
                continue
            if message.startswith("PROFILE window="):
                current = None
                match = re.match(r"PROFILE window=([\d.]+)s frames=(\d+)\b", message)
            elif message.startswith("ALLOC-ATTR "):
                match = re.match(r"ALLOC-ATTR role=(\w+) t=([\d.]+) win=([\d.]+)s frames=(\d+)\b", message)
            else:
                if current is None:
                    continue
                if message.startswith("PROFILE   phases:"):
                    current.update((key, float(value)) for key, value in re.findall(r"(\w+)=([\d.]+)ms", message))
                elif match := re.match(r"PROFILE   combat-part=(\w+) n=\d+ total=([\d.]+)ms\b", message):
                    current[match[1]] = float(match[2])
                elif message.startswith("PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"):
                    current.update((key, float(total)) for key, total in
                                   re.findall(r"\b(\w+),\d+,([\d.]+),[\d.]+,\d+\b", message))
                continue
            if not match:
                continue
            allocation = message.startswith("ALLOC-ATTR ")
            width, frames = float(match[3 if allocation else 1]), int(match[4 if allocation else 2])
            wall_end = wall_offset(stamp, wall_start)
            if allocation:
                if match[1] != ("client" if role == "B" else "host"):
                    continue
                elapsed = float(match[2])
                prior = previous_alloc
                previous_alloc = (number, elapsed, wall_end)
            if timeline:
                before_report = bisect_left(timeline, wall_end) - 1
                if not 0 < frames <= before_report + 1:
                    continue
                earliest_end = timeline[before_report]
            else:
                earliest_end = wall_end - EDGE_SECONDS
            if (frames <= 0 or width <= 0 or earliest_end - width < EDGE_SECONDS
                    or wall_end + EDGE_SECONDS > window["wallSeconds"]):
                continue
            bounds = {"startOffsetSeconds": round(wall_end - width, 3), "endOffsetSeconds": round(wall_end, 3)}
            if allocation:
                if not alloc_load_known:
                    continue
                unity_start, allocation_start = elapsed - width, earliest_end - width
                if adjacent_alloc:
                    if not prior or abs(elapsed - prior[1] - width) > 0.151 or prior[2] < EDGE_SECONDS:
                        continue
                    unity_start, allocation_start = prior[1:]
                    bounds.update(previousLine=prior[0], startOffsetSeconds=round(allocation_start, 3))
                if (unity_start < window["firstUnitySeconds"] + EDGE_SECONDS
                        or elapsed + EDGE_SECONDS > window["lastUnitySeconds"]
                        or any(allocation_start - EDGE_SECONDS <= load <= wall_end for load in loading)):
                    continue
                values = {key: float(value) for key, value in re.findall(r"(\w+KB/f)=([\d.]+)", message)}
                bounds.update(startUnitySeconds=round(unity_start, 3), endUnitySeconds=elapsed)
                allocations.append((number, frames, values, bounds))
            elif not re.search(r"\bloadFrames=[1-9]\d*\b", message):
                current = {}
                reports.append((number, frames, current, bounds))
    return {"log": str(source), "profileMsPerFrame": summarize_windows(reports, PROFILE, False),
            "allocKBPerFrame": summarize_windows(allocations, ALLOC, True)}


def analyze_run(directory, frames=3120, mode="fixed"):
    report = {"directory": str(directory), "mode": mode, "roles": {role: {} for role in ROLES}}
    try:
        result = read_json(directory / "result.json")
        report.update(runnerStatus=result["status"], runnerFailure=result.get("failure"),
                      settings={name: result[name] for name in (SETTINGS if mode == "fixed" else COMBAT_SETTINGS)
                                if name in result})
    except (OSError, ValueError, KeyError) as error:
        report["runnerEvidenceMissing"] = str(error)
    for role, record in report["roles"].items():
        source = directory / role
        if mode == "combat":
            terminal = report.get("runnerStatus") in ("FAIL", "PASS", "RECORDED") or (source / "done.txt").is_file()
            try:
                record["window"] = read_combat(source, terminal)
            except (OSError, ValueError, KeyError) as error:
                record["windowMissing"] = str(error)
            cutoff = record.get("window", {}).get("cutoff")
            if cutoff:
                try:
                    clock, timeline, loading = combat_clock(source, cutoff)
                    record["window"].update(clock)
                    alloc_load_known = timeline is not None or (cutoff["firstFloor"] is not None
                        and cutoff["firstFloor"] == cutoff["lastFloor"])
                    record.update(read_metrics(source, record["window"], timeline, role, loading, adjacent_alloc=True,
                                               alloc_load_known=alloc_load_known))
                    if not alloc_load_known:
                        record["allocCoverageMissing"] = "no loading-frame evidence across multiple or unknown floors"
                except (OSError, ValueError, KeyError) as error:
                    record["metricsMissing"] = str(error)
            record["diagnostics"] = combat_diagnostics(source, record.get("window", {}))
            continue
        try:
            record["window"], timeline = read_window(source, role, frames)
        except (OSError, ValueError, KeyError) as error:
            record["windowMissing"] = str(error)
            record["diagnostics"] = combat_diagnostics(source, {})
            continue
        record["diagnostics"] = combat_diagnostics(source, record["window"])
        try:
            record["combatLoad"] = check_load(source, record["window"], role)
        except (OSError, ValueError, KeyError) as error:
            record["combatLoadMissing"] = str(error)
        try:
            record.update(read_metrics(source, record["window"], timeline, role))
        except (OSError, ValueError, KeyError) as error:
            record["metricsMissing"] = str(error)
    return report


def compare(candidate, baseline):
    if candidate["mode"] != baseline["mode"]:
        return {role: {"status": "INCOMPARABLE", "reason": "different sample modes"} for role in ROLES}
    results = {}
    for role in ROLES:
        newer, older = candidate["roles"][role], baseline["roles"][role]
        if any("window" not in record for record in (newer, older)):
            results[role] = {"status": "UNCOVERED", "reason": f"{candidate['mode']} sample missing or incomplete"}
            continue
        settings = [run.get("settings", {}) for run in (candidate, baseline)]
        combat = candidate["mode"] == baseline["mode"] == "combat"
        if combat and any(not record["window"]["cutoff"]["closed"] for record in (newer, older)):
            results[role] = {"status": "UNCOVERED", "reason": "natural combat cutoff not finalized"}
            continue
        required = ("seed", "networkProfile", "captureProfile") if combat else (
            "seed", "pairScenario", "pairFloor", "pairFrames", "pairFrameRate", "networkProfile", "captureProfile")
        if any((not combat and not values.get("frameTimingPair")) or any(values.get(key) is None for key in required)
               for values in settings):
            results[role] = {"status": "UNCOVERED", "reason": "runner settings missing"}
            continue
        differing = [key for key in (COMBAT_SETTINGS if combat else SETTINGS) if settings[0].get(key) != settings[1].get(key)]
        if combat:
            if any(newer["window"]["cutoff"][key] != older["window"]["cutoff"][key] for key in ("firstFloor", "lastFloor")):
                differing.append("fight floor extent")
        else:
            for record, values in zip((newer, older), settings):
                window = record["window"]
                if (window["scenario"], window["scene"]["floor"], window["frames"], window["scene"]["targetFrameRate"]) != (
                        values["pairScenario"], values["pairFloor"], values["pairFrames"], values["pairFrameRate"]):
                    differing.append("runner settings vs role receipt")
            if newer["window"]["scene"] != older["window"]["scene"]:
                differing.append("scene/room/character/camera or frame settings")
        if differing:
            results[role] = {"status": "INCOMPARABLE", "reason": differing}
            continue
        if not combat and any("combatLoad" not in record or (record["combatLoad"] and record["combatLoad"]["invalidFrames"])
                              for record in (newer, older)):
            results[role] = {"status": "UNCOVERED", "reason": "combat load missing or invalid within fixed frame range"}
            continue
        deltas = {}
        for family, names in (("profileMsPerFrame", PROFILE), ("allocKBPerFrame", ALLOC)):
            deltas[family] = {}
            for name in names:
                values = []
                for record in (newer, older):
                    group = record.get(family)
                    if group and group["windows"] and group["metrics"][name]["windows"] == group["windows"]:
                        values.append(group["metrics"][name]["value"])
                deltas[family][name] = values[0] - values[1] if len(values) == 2 else None
        count = sum(value is not None for group in deltas.values() for value in group.values())
        results[role] = {"status": "OBSERVED" if count == len(PROFILE) + len(ALLOC) else "PARTIAL" if count else "UNCOVERED",
                         "candidateMinusBaseline": deltas}
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("baseline", type=Path, nargs="?")
    parser.add_argument("--mode", choices=("fixed", "combat"), default="fixed")
    parser.add_argument("--frames", type=int, default=3120, help="expected consecutive fixed frames per role (default: 3120)")
    args = parser.parse_args()
    if args.frames < 2:
        parser.error("--frames must be at least 2")
    candidate = analyze_run(args.candidate, args.frames, args.mode)
    result = {"candidate": candidate, "limits": [
        "Independent per-role analysis; no cross-peer same-frame pairing or product acceptance.",
        "Only complete reported windows inside the sample; 100 ms edge margin. Loading PROFILE windows are excluded.",
        "Combat spans first to last fight row, including intervening walk. ALLOC requires adjacent reports inside the cutoff. HP loss is sampled, hits are contacts, exact damage dealt is unavailable.",
        "PROFILE top-eight omissions and empty/missing logs are unavailable, not zero. A delta requires that metric in every selected window on both runs.",
        "Exception records are counted per source across the run, excluding mirrored BepInEx lines from player.log. They are not a count of all possible faults.",
        "ALLOC is positive net-used heap attribution, not allocated bytes. Equal settings do not guarantee equal dynamic combat load.",
    ]}
    if args.baseline is not None:
        baseline = analyze_run(args.baseline, args.frames, args.mode)
        result.update(baseline=baseline, comparison=compare(candidate, baseline))
    print(json.dumps(result, ensure_ascii=True, indent=2))


if __name__ == "__main__":
    main()
