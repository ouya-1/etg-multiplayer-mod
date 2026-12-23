"""Desktop, same-machine Old King probe. Frame clocks never cross a process.
The only cross-role join is (run, floor receipt, boss wire, group key, projectile id).
"""
import argparse
from collections import Counter, defaultdict
from datetime import datetime
import json
from math import ceil
from pathlib import Path

from sweep_gates import ROLES, integral, note, po_load, po_one, po_status

KING = "5729c8b5ffa7415bb3d01205663a33ef"
ROOM = "OldBulletKing_Room_01"
SCENES = ["tt_castle", "tt_sewer", "tt5", "tt_cathedral"]
COLUMNS = ("frame elapsed gc0 gc1 gc2 heap live pending prepared native drawable colliding born removed "
           "packets30 bytes30 packets31 bytes31 flushTicks removeTicks udpPendingBytes "
           "goopCells vfxQueue vfxPending transportRecovery")
TIERS = ("1-60", "61-140", ">140")
TRACKING = {"BulletKingSuck1", "BulletKingHomingRing1", "BulletKingHomingBurst1"}
WARM, MEASURED = 120, 3000


def percentiles(values):
    seq = sorted(values)
    return {name: seq[ceil(len(seq) * p) - 1] if seq else None
            for name, p in (("p50", .50), ("p95", .95), ("p99", .99), ("max", 1))}


def timing(values):
    result = {"frames": len(values), **percentiles(values)}
    for limit in (33.3, 50, 100):
        longest = current = total = 0
        for ms in values:
            total += ms > limit
            current = current + 1 if ms > limit else 0
            longest = max(longest, current)
        result[f"over{limit}"] = total
        result[f"longestOver{limit}"] = longest
    return result


def tier(count):
    # Zero frames count in the all-frame distribution but cannot exercise a load tier.
    return TIERS[0 if count <= 60 else 1 if count <= 140 else 2]


def frame_metrics(payload, role, issues):
    rows = payload.get("frames")
    hz = payload.get("frequency")
    if not integral(payload.get("shots")) or not integral(payload.get("movingFrames")):
        note(issues, "YELLOW", f"{role}: missing input receipts")
    elif payload["shots"] or not 0 < payload["movingFrames"] <= MEASURED:
        note(issues, "INVALID", f"{role}: not the registered moving/no-fire fixture")
    if payload.get("lost"):
        note(issues, "YELLOW", f"{role}: interrupted: {payload['lost']}")
    if ("lost" not in payload or payload.get("columns") != COLUMNS or not integral(hz, 1)
            or not isinstance(rows, list) or len(rows) != WARM + MEASURED):
        note(issues, "YELLOW", f"{role}: require 120+3000 samples and clock/schema receipt")
        return {}
    names = COLUMNS.split()
    if any(not isinstance(r, list) or len(r) != len(names) or not all(integral(n) for n in r) for r in rows):
        note(issues, "YELLOW", f"{role}: incomplete or invalid counters")
        return {}
    data = [dict(zip(names, row)) for row in rows]
    if any(b["frame"] != a["frame"] + 1 for a, b in zip(data, data[1:])):
        note(issues, "YELLOW", f"{role}: nonconsecutive frame window")
        return {}
    if (any(r["elapsed"] <= 0 or max(r["drawable"], r["colliding"]) > r["native"] for r in data)
            or any(a[k] > b[k] for a, b in zip(data, data[1:]) for k in ("gc0", "gc1", "gc2"))):
        note(issues, "INVALID", f"{role}: invalid timing, lifetime or GC series")
        return {}
    before, samples = data[WARM - 1], data[WARM:]
    elapsed = [1000 * r["elapsed"] / hz for r in samples]
    all_frames = timing(elapsed)
    bins = {key: [] for key in TIERS}
    for row, ms in zip(samples, elapsed):
        if row["live"] > 0:
            bins[tier(row["live"])].append(ms)
    for key, values in bins.items():
        if not values:
            note(issues, "YELLOW", f"{role}: load tier {key} unobserved")
    totals = {k: sum(r[k] for r in samples) for k in
              ("born", "removed", "packets30", "bytes30", "packets31", "bytes31")}
    if not all(totals.values()):
        note(issues, "YELLOW", f"{role}: incomplete birth/removal/packet load")
    if any((r[p] == 0) != (r[b] == 0) or r[b] < r[p] * minimum for r in samples
           for p, b, minimum in (("packets30", "bytes30", 16), ("packets31", "bytes31", 12))):
        note(issues, "INVALID", f"{role}: packet accounting")
    peaks = {k: max(r[k] for r in samples) for k in
             ("live", "pending", "prepared", "native", "drawable", "colliding", "removed", "udpPendingBytes",
              "goopCells", "vfxQueue", "vfxPending", "transportRecovery")}
    if peaks["transportRecovery"]:
        note(issues, "YELLOW", f"{role}: transport recovery inside pressure window")
    if not peaks["drawable"] or not peaks["colliding"]:
        note(issues, "YELLOW", f"{role}: no drawable/colliding native pressure")
    return {"first": samples[0]["frame"], "last": samples[-1]["frame"], "frameMs": all_frames,
            "tiers": {k: timing(v) for k, v in bins.items()}, "peaks": peaks, "totals": totals,
            "pressureFrames": sum(map(len, bins.values())), "movingFrames": payload.get("movingFrames"),
            "gcDeltas": [samples[-1][k] - before[k] for k in ("gc0", "gc1", "gc2")],
            "netHeapBytes": samples[-1]["heap"] - before["heap"],
            "flushMs": percentiles(1000 * r["flushTicks"] / hz for r in samples),
            "destroyMs": percentiles(1000 * r["removeTicks"] / hz for r in samples if r["removed"]),
            "absoluteRisk": all_frames["p99"] > 33.3 or all_frames["over100"] >= 2}


def parse_marks(payload, role, metrics, issues):
    marks = payload.get("marks")
    if not isinstance(marks, list) or not marks:
        note(issues, "YELLOW", f"{role}: missing projectile ledger")
        return {}
    indexes = defaultdict(lambda: defaultdict(list))
    previous = -1
    for m in marks:
        if (not isinstance(m, list) or len(m) != 11 or not all(integral(v) for v in m[:7])
                or type(m[7]) is not int or type(m[8]) is not bool or type(m[10]) is not int
                or (m[9] is not None and not isinstance(m[9], str))):
            note(issues, "YELLOW", f"{role}: incomplete projectile mark")
            return {}
        stage, frame, entity, key, count, stamp, duration, owner, drawn, name, bank = m
        if (stage not in ((0, 1, 5, 8) if role == "host" else (2, 3, 4, 6, 7, 9))
                or stamp < previous or (stage != 7 and not entity) or (stage in (0, 1, 2, 3, 4, 7) and not key)):
            note(issues, "INVALID", f"{role}: invalid ledger order/identity")
            return {}
        previous = stamp
        indexes[stage][key if stage == 7 else entity].append(m)
    for kind, stage in zip(("born", "removed"), (1, 5) if role == "host" else (4, 6)):
        n = sum(metrics["first"] <= m[1] <= metrics["last"] for m in marks if m[0] == stage)
        if n != metrics["totals"][kind]:
            note(issues, "RED", f"{role}: {kind} frame/ledger counts {metrics['totals'][kind]} != {n}")
    return indexes


def group_metrics(payloads, metrics, wire, issues):
    host, client = [parse_marks(payloads[r], r, metrics[r], issues) for r in ROLES]
    if not host or not client:
        return {}
    groups = defaultdict(list)
    first, last = metrics["host"]["first"], metrics["host"]["last"]
    for entity, sends in host[1].items():
        for send in sends:
            if first <= send[1] <= last:
                groups[send[3]].append(send)
    hz = payloads["client"]["frequency"]
    costs, waits, wait_frames, bursts = [], [], [], []
    scripts = Counter()
    coverage = Counter()
    tracking = set()
    complete = destroyed = old_king = 0
    defects = Counter()

    def fault(key, missing=False):
        defects[("YELLOW" if missing else "RED", key)] += 1

    for key, sent in groups.items():
        # A server group can contain incidental projectiles. Validate ALL its
        # members; count only actual Old King owner IDs for the 64-member gate.
        if not any(s[7] == wire for s in sent):
            continue
        if len({s[2] for s in sent}) != len(sent) or any(s[4] != len(sent) for s in sent):
            fault("host group count or duplicate id")
        commits = client[7].get(key, [])
        if len(commits) != 1:
            fault("missing or split group commit", not commits)
            continue
        batch = commits[0]
        if batch[4] != len(sent):
            fault("partial group commit")
        if not batch[6]:
            fault("missing whole-group duration", True)
        committed = []
        patterns = Counter()
        received = []
        for send in sent:
            entity = send[2]
            records = [host[0].get(entity, []), host[1][entity], client[2].get(entity, []),
                       client[3].get(entity, []), client[4].get(entity, []), host[5].get(entity, []),
                       client[6].get(entity, [])]
            if any(len(r) > 1 for r in records):
                fault("duplicate lifecycle")
                continue
            if not all(records):
                fault("missing capture/receive/prepare/draw/terminal", True)
                continue
            capture, _, rx, prep, draw, end, gone = (r[0] for r in records)
            if (any(r[3] != key for r in (capture, rx, prep, draw)) or draw[7] != send[7]
                    or draw[1] != batch[1] or not draw[8] or gone[8] or client[9].get(entity)
                    or not capture[5] <= send[5] <= end[5]
                    or not rx[5] <= prep[5] <= draw[5] <= batch[5] <= gone[5]
                    or not capture[1] <= send[1] <= end[1]
                    or not rx[1] <= prep[1] <= draw[1] <= gone[1]):
                fault("wrong group, split/hidden first display or retirement")
                continue
            committed.append(draw)
            received.append(rx)
            destroyed += 1
            if send[7] != wire:
                continue
            old_king += 1
            sources = host[8].get(entity, [])
            if not sources:
                fault("missing RootBullet/bank", True)
                continue
            source = sources[0]
            if (len(sources) != 1 or not source[9] or source[7] != wire or not source[10]
                    or source[5] > send[5] or source[1] != capture[1]):
                fault("unbound native script")
                continue
            name = source[9]
            patterns[name] += 1
            scripts[name] += 1
            if name in TRACKING and end[1] - send[1] >= 30:
                tracking.add(name)
        if len(sent) != len(committed):
            continue
        complete += 1
        first_rx = min(received, key=lambda m: m[5])
        costs.append(batch[6] * 1000 / hz)
        waits.append((batch[5] - first_rx[5]) * 1000 / hz)
        wait_frames.append(batch[1] - first_rx[1])
        if sum(patterns.values()) >= 64:
            signature = tuple(sorted(patterns.items()))
            coverage[signature] += 1
            bursts.append({"group": key, "members": len(sent), "oldKing": sum(patterns.values()),
                           "scripts": dict(patterns), "hostFrame": sent[0][1], "clientFrame": batch[1],
                           "firstShowMs": waits[-1], "commitMs": costs[-1]})
    for (status, issue), count in defects.items():
        note(issues, status, f"{issue} x{count}")
    if not bursts or not tracking:
        note(issues, "YELLOW", "need >=64 in one Old King group AND sustained homing/suction")
    return {"completeGroups": complete, "retiredIds": destroyed, "oldKingIds": old_king,
            "largeGroups": bursts, "tracking": sorted(tracking), "scripts": dict(scripts),
            "firstShowMs": percentiles(waits), "firstShowFrames": percentiles(wait_frames),
            "commitMs": percentiles(costs), "coverage": {str(k): v for k, v in coverage.items()}}

def analyze(directory, mode="pressure"):
    run, rows, starts, issues = po_load(directory, "old_king_perf")
    metrics, payloads, routes, groups = {}, {}, {}, {}
    for role in ROLES:
        stream, start = rows[role], starts[role]
        boss = po_one(stream, "po_boss", issues, role)
        floors = [r["payload"] for r in stream if r["type"] == "boss_arena_floor_sync"]
        routes[role] = []
        if len(floors) != len(SCENES):
            note(issues, "YELLOW", f"{role}: missing floor receipts")
        else:
            for index, (row, scene) in enumerate(zip(floors, SCENES), 1):
                if (row.get("scene") != scene or row.get("generation") != index or row.get("role") != role
                        or not all(integral(row.get(k), 1) for k in ("epoch", "binding", "layoutHash"))
                        or type(row.get("seed")) is not int):
                    note(issues, "INVALID", f"{role}: invalid generation {scene}")
                routes[role].append("|".join(str(row.get(k)) for k in
                                             ("scene", "generation", "epoch", "seed", "layoutHash", "binding")))
            if start and routes[role][-1] != start.get("receipt"):
                note(issues, "INVALID", f"{role}: different Abbey receipt")
        if "mode" in start and "wire" in start and (
                start["mode"] != mode or not integral(start["wire"]) or start["wire"] > 65535):
            note(issues, "INVALID", f"{role}: mode or wire")
        sequence = [r["type"] for r in stream if r["type"].startswith("po_")]
        order = ["po_ready", "po_start", "po_boss"] + (["po_battle"] if mode == "battle" else ["po_perf", "po_end"])
        if sequence != [k for k in order if k in sequence]:
            note(issues, "INVALID", f"{role}: noncausal probe order")
        for row in stream:
            if row["type"] not in order[1:]:
                continue
            if "room" not in row or "floor" not in row:
                note(issues, "YELLOW", f"{role}: missing Abbey envelope")
            elif row["room"] != ROOM or row["floor"] != 4:
                note(issues, "INVALID", f"{role}: left the Abbey fixture")
        required = ("room", "guid", "tileset", "wire", "ai", "firing", "damageEnabled", "input",
                    "healthBonus", "maxHealth")
        if not all(k in boss for k in required):
            note(issues, "YELLOW", f"{role}: missing prerequisite receipts")
        elif (boss["room"] != ROOM or boss["guid"] != KING or boss["tileset"] != 8
              or ("wire" in start and boss["wire"] != start["wire"])
              or boss["ai"] is not (role == "host") or boss["firing"] is not True
              or boss["damageEnabled"] is not True or type(boss["maxHealth"]) not in (float, int)
              or boss["maxHealth"] <= 0 or boss["healthBonus"] != (0 if mode == "battle" else 97)
              or boss["input"] != ("strafe70-attack" if mode == "battle" else "strafe70-no-fire")):
            note(issues, "INVALID", f"{role}: no native Old King combat")
        if mode == "battle":
            battle = po_one(stream, "po_battle", issues, role)
            metrics[role] = battle
            if (not integral(battle.get("attacks"), 1) or type(battle.get("initialHp")) not in (float, int)
                    or battle["initialHp"] <= 0 or not all(battle.get(k) is True for k in ("bossGone", "cleared", "alive"))):
                note(issues, "YELLOW", f"{role}: normal fight incomplete")
        else:
            end = po_one(stream, "po_end", issues, role)
            if (not all(end.get(k) is True for k in ("connected", "sameRoom", "bound"))
                    or end.get("receipt") != start.get("receipt")):
                note(issues, "YELLOW", f"{role}: ended without live paired binding")
            payloads[role] = po_one(stream, "po_perf", issues, role)
            metrics[role] = frame_metrics(payloads[role], role, issues)
            if metrics[role]:
                data = metrics[role]
                data["probeEvents"] = dict(Counter(r["type"] for r in stream if integral(r.get("frame"))
                                                   and data["first"] <= r["frame"] <= data["last"]))
    if all(routes.values()) and routes["host"] != routes["client"]:
        note(issues, "INVALID", "peer floor receipts differ")
    if mode == "pressure" and all(metrics.values()) and integral(starts["host"].get("wire")):
        groups = group_metrics(payloads, metrics, starts["host"]["wire"], issues)
    return {"status": po_status(issues), "issues": issues, "mode": mode, "run": starts["host"].get("run"),
            "candidate": run.get("candidateDll"), "start": run.get("startedAtUtc"), "finish": run.get("finishedAtUtc"),
            "fixture": [run.get("seed"), starts["host"].get("cpu"), starts["host"].get("gpu"),
                        starts["host"].get("difficulty"), *(starts[r].get("gun") for r in ROLES),
                        [receipt.split("|")[3:5] for receipt in routes["host"]]],
            "roles": metrics, "groups": groups}


def compare(pairs, battle=None):
    """Pre-registered pair gate. Do not pick the best three from a longer series."""
    issues, votes, risks = [], Counter(), []
    valid = 0
    previous, seen = None, set()
    if len(pairs) < 3:
        note(issues, "YELLOW", "need at least three alternating baseline/candidate pairs")
    if not battle:
        note(issues, "YELLOW", "separate normal battle not supplied")
    runs = [run for pair in pairs for run in pair] + ([battle] if battle else [])
    for index, result in enumerate(runs):
        if result["status"] != "GREEN":
            note(issues, result["status"], f"run {index + 1}: see individual issues")
            continue
        try:
            start, end = (datetime.fromisoformat(result[k].replace("Z", "+00:00")) for k in ("start", "finish"))
            if (result["run"] in seen or start >= end or previous and previous > start
                    or (pairs and (result["fixture"] != pairs[0][0]["fixture"]
                                   or result["candidate"] != pairs[0][1 if result is battle else index % 2]["candidate"]))):
                note(issues, "INVALID", f"run {index + 1}: order, identity or setup differs")
            previous = end
            seen.add(result["run"])
        except (TypeError, ValueError, AttributeError):
            note(issues, "INVALID", "unverifiable run chronology")
    for index, (base, candidate) in enumerate(pairs, 1):
        if base["status"] != "GREEN" or candidate["status"] != "GREEN":
            continue
        if base["candidate"] == candidate["candidate"]:
            note(issues, "INVALID", f"pair {index}: identical candidate paths")
            continue
        a, b = base["groups"], candidate["groups"]
        if (a["coverage"] != b["coverage"] or a["tracking"] != b["tracking"]
                or set(a["scripts"]) != set(b["scripts"])):
            note(issues, "YELLOW", f"pair {index}: different attack mix or large-group load")
            continue
        if any(b["scripts"][key] < count for key, count in a["scripts"].items()):
            note(issues, "YELLOW", f"pair {index}: fewer projectiles; cannot claim improvement")
            continue
        if b["firstShowFrames"]["p95"] > a["firstShowFrames"]["p95"]:
            note(issues, "YELLOW", f"pair {index}: increased first-show latency")
        valid += 1
        for role in ROLES:
            new, old = candidate["roles"][role], base["roles"][role]
            if new["absoluteRisk"]:
                risks.append(f"{role} pair {index}: p99 >33.3ms or repeated >100ms")
            for name in ("all", *TIERS):
                a_ms = old["frameMs"] if name == "all" else old["tiers"][name]
                b_ms = new["frameMs"] if name == "all" else new["tiers"][name]
                slow_p99 = b_ms["p99"] >= max(a_ms["p99"] * 1.20, a_ms["p99"] + 3)
                if slow_p99:
                    votes[f"{role}:{name}:p99"] += 1
                # Count threshold is per full 3,000 frames, never unequal bin sizes.
                if name == "all":
                    stalls = b_ms["over50"] >= max(a_ms["over50"] * 2, a_ms["over50"] + 5)
                    if stalls:
                        votes[f"{role}:all:over50"] += 1
                    if stalls or slow_p99:
                        votes[f"{role}:all:either"] += 1
    if valid < 3:
        note(issues, "YELLOW", f"only {valid} comparable pairs")
    elif any(count >= 2 for count in votes.values()):
        note(issues, "RED", "paired regression: " + ", ".join(k for k, v in votes.items() if v >= 2))
    if risks:
        note(issues, "YELLOW", "absolute risk remains; distinct from paired regression")
    return {"status": po_status(issues), "issues": issues, "comparablePairs": valid, "votes": dict(votes),
            "absoluteRisk": risks, "runs": runs, "scope": "Desktop loopback, STRICT entity/operation pairing. "
            "Heap is net change; GC counts are not pause durations. Inner packets are not datagrams. "
            "UDP pending bytes are not reliable send debt. Native counts include all active projectiles. "
            "Pressure has +97 diagnostic health and no shooting; separate battle uses normal health. "
            "Frame time includes inherited probe/audio/logging overhead. "
            "No attribution of stalls to a specific effect; no Steam/four-player claim."}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--run-dir", type=Path)
    group.add_argument("--pair", type=Path, nargs=2, action="append", metavar=("BASELINE", "CANDIDATE"))
    parser.add_argument("--battle-dir", type=Path)
    args = parser.parse_args()
    battle = analyze(args.battle_dir, "battle") if args.battle_dir else None
    if args.run_dir:
        result = compare([], battle)
        single = analyze(args.run_dir)
        result["runs"].insert(0, single)
        result["issues"].extend(single["issues"])
        result["status"] = po_status(result["issues"])
    else:
        result = compare([(analyze(a), analyze(b)) for a, b in args.pair], battle)
    print(json.dumps(result, ensure_ascii=False, allow_nan=False, indent=2))
    return {"GREEN": 0, "RED": 1, "YELLOW": 2, "INVALID": 3}[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
