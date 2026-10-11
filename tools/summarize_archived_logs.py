"""Summarize indexed rolling windows, profiles, links and raw diag sizes without conflating them."""
import argparse
import collections
import hashlib
import json
import math
import re
import statistics
from pathlib import Path


def distribution(values):
    values = sorted(values)
    if not values:
        return {"n": 0}
    return {"n": len(values), "min": values[0], "median": statistics.median(values),
            "sampleP95": values[max(0, math.ceil(len(values) * .95) - 1)], "max": values[-1]}


def seconds(text):
    h, m, s = text.split(":")
    return int(h) * 3600 + int(m) * 60 + float(s)


def summarize(rows, start=None, end=None):
    rows = [r for r in rows if r["time"] and (not start or r["time"] >= start) and (not end or r["time"] <= end)]
    frames = [r for r in rows if r["category"] == "FRAME-STATS"]
    profiles = [r for r in rows if r["text"].startswith("PROFILE window=")]
    links = [r for r in rows if r["category"] == "LINK"]
    loads = [r for r in rows if r["text"].startswith("PROFILE load end")]
    phases = collections.Counter()
    for r in rows:
        if r["text"].startswith("PROFILE   phases:"):
            phases.update({k: float(v) for k, v in re.findall(r"(\w+)=(\d+(?:\.\d+)?)ms", r["text"])})
    bursts = [r for r in rows if r["category"] in ("BURST-PLUGIN", "STALL-OURS")]
    transitions = []
    previous = None
    for r in links:
        state = re.search(r"\blink=([^ ]+) peers=(\d+)", r["text"])
        if not state:
            continue
        current = state.group(1) + "/peers=" + state.group(2)
        if previous != current:
            transitions.append({"line": r["line"], "time": r["time"], "state": current})
            previous = current
    distinct_maxima = {}
    for row in frames:
        # Keep first observation of a repeated rolling maximum, not its last echo.
        distinct_maxima.setdefault(row["values"].get("maxMs", 0), row)
    return {"start": start, "end": end, "windowCount": len(frames),
            "rollingWindowValues": {k: distribution([r["values"][k] for r in frames if k in r["values"]])
                                    for k in ("avgMs", "p95Ms", "maxMs")},
            "worstDistinctRollingMaxima": [distinct_maxima[value] for value in sorted(distinct_maxima, reverse=True)[:8]],
            "profileWindowCount": len(profiles),
            "profileFieldMax": {k: max((r["values"].get(k, 0) for r in profiles), default=None) for k in
                ("worst", "invalid", "retries", "deferred", "stale", "pumpOverflow", "pumpOverflowBytes",
                 "pumpHardStop", "pumpLeftoverPeak", "recvBufferBytes")},
            "topProfileWindows": sorted(profiles, key=lambda r: r["values"].get("worst", 0), reverse=True)[:8],
            "observedProfilePhaseMs": phases.most_common(), "burstCount": len(bursts),
            "topBursts": sorted(bursts, key=lambda r: r["values"].get("plugin", 0), reverse=True)[:6],
            "linkSampleValues": {k: distribution([r["values"][k] for r in links if k in r["values"]]) for k in
                                 ("rtt", "rxMs", "txMs")},
            "linkTransitions": transitions,
            "loadEndCumulative": [{"line": r["line"], "time": r["time"], "text": r["text"]} for r in loads]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("index", type=Path)
    args = parser.parse_args()
    inventory = json.loads((args.index / "inventory.json").read_text(encoding="utf8"))
    results = []
    for entry in inventory["files"]:
        path = Path(inventory["root"]) / entry["path"]
        stem = ("host-" if "主机" in path.parent.name else "client-") + path.stem
        rows = json.loads((args.index / (stem + "-rows.json")).read_text(encoding="utf8"))
        diag_sizes, card_sizes = [], []
        card_bytes = 0
        longest = None
        resets = []
        lost_observations = collections.Counter()
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            for number, raw in enumerate(stream, 1):
                digest.update(raw)
                if b" [diag] " not in raw:
                    continue
                line = raw.decode("utf8", errors="replace")
                diag_sizes.append(len(raw))
                card = re.search(r", card=(.*?), wipe=", line)
                if card:
                    size = len(card.group(1).encode("utf8"))
                    card_bytes += size
                    if card_sizes and size < card_sizes[-1]:
                        resets.append({"line": number, "time": line[:12], "from": card_sizes[-1], "to": size})
                    card_sizes.append(size)
                if longest is None or longest["bytes"] < len(raw):
                    longest = {"line": number, "time": line[:12], "bytes": len(raw),
                               "cardBytes": size if card else None}
                lost = re.search(r", lost=(.*?), hbNoCount=", line)
                if lost:
                    lost_observations[lost.group(1)] += 1
        if digest.hexdigest() != entry["sha256"]:
            raise RuntimeError(f"Archive input changed since inventory: {path}")
        result = {"path": entry["path"], "archiveHashStillMatches": True,
                  "diagBytes": sum(diag_sizes), "diagSizeDistribution": distribution(diag_sizes),
                  "cardValueBytes": card_bytes, "cardSizeDistribution": distribution(card_sizes),
                  "largestDiag": longest, "cardResets": resets, "rawLostFieldObservations": lost_observations,
                  "allIndexedRows": summarize(rows)}
        if path.stem in ("etgm_pid18904", "etgm_pid27308"):
            # Restrict to the long second session, after ring warm-up, before exit.
            # This is not a pure-combat phase mask. Loading is excluded by profiler,
            # but cinematic and menu time cannot be perfectly classified from these logs.
            result["longSecondSession"] = summarize(rows, "21:12:30", "22:31:16")
        results.append(result)
    (args.index / "performance-summary.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf8")
    print("Validated SHA256 for", len(results), "archived .log files; wrote performance-summary.json")


if __name__ == "__main__":
    main()
