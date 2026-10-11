"""Read-only cross-process capture checks. Failing footage is never admitted."""
import argparse
import bisect
import csv
import hashlib
import json
import math
from pathlib import Path

ROLES = "ABCD"
TICKS_PER_SECOND = 10_000_000
MAX_CAPTURE_GAP_SECONDS = 0.20
MAX_ALIGNMENT_SECONDS = 0.085
MAX_BOSS_POSITION_P95 = 0.50
MAX_BOSS_POSITION = 1.50
MAX_WIRE_TARGET_ERROR = 0.001
MAX_WIRE_AGE_SECONDS = 0.50


def table(path):
    with Path(path).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream, delimiter="\t"))


def percentile(values, fraction):
    ordered = sorted(values)
    if not ordered:
        raise ValueError("No samples")
    return ordered[min(len(ordered) - 1, math.ceil(len(ordered) * fraction) - 1)]


def nearest(rows, ticks, key="utcTicks"):
    if not rows:
        raise ValueError("No timestamped samples")
    clocks = [int(row[key]) for row in rows]
    at = bisect.bisect_left(clocks, ticks)
    candidates = rows[max(0, at - 1): min(len(rows), at + 1)]
    return min(candidates, key=lambda row: abs(int(row[key]) - ticks))


def distance(a, b, ax="x", ay="y", bx="x", by="y"):
    return math.hypot(float(a[ax]) - float(b[bx]), float(a[ay]) - float(b[by]))


def strictly_increasing(values):
    return all(after > before for before, after in zip(values, values[1:]))


def verify(run):
    from PIL import Image, ImageStat

    run = Path(run).resolve()
    errors = []
    result = {"run": str(run), "status": "FAIL", "errors": errors, "roles": {}, "sync": {}}

    def require(condition, message):
        if not condition:
            errors.append(message)

    frames = {}
    entities = {}
    rooms = []
    loadouts = []
    product = run / "EtgMultiplayerMod.dll"
    result["productSha256"] = hashlib.sha256(product.read_bytes()).hexdigest().upper()
    for role in ROLES:
        folder = run / role
        rows = table(folder / "promo-frames.tsv")
        frames[role] = rows
        entities[role] = table(folder / "promo-entities.tsv")
        rooms.append(table(folder / "promo-room.tsv")[0])
        loadout = table(folder / "promo-loadout.tsv")[0]
        loadouts.append(loadout)
        require(loadout["invulnerable"] == "0", role + ": invulnerability was enabled")
        require(bool(rows), role + ": no captured frames")
        clocks = [int(row["utcTicks"]) for row in rows]
        require(strictly_increasing(clocks), role + ": frame UTC timestamps are not monotonic")
        require(strictly_increasing([int(row["engineFrame"]) for row in rows]),
                role + ": duplicate or reversed native engine frames")
        role_result = {"frames": len(rows), "loadout": loadout, "beats": {}}
        result["roles"][role] = role_result
        for row in rows:
            require((folder / "promo-frames" / ("%06d.jpg" % int(row["frame"]))).is_file(),
                    role + ": missing native frame " + row["frame"])
        for beat in ("lobby", "foyer", "combat"):
            selected = [row for row in rows if row["beat"] == beat]
            require(len(selected) >= 60, role + ": insufficient " + beat + " frames")
            if len(selected) < 2:
                continue
            timestamps = [int(row["utcTicks"]) for row in selected]
            gaps = [(b - a) / TICKS_PER_SECOND for a, b in zip(timestamps, timestamps[1:])]
            seconds = (timestamps[-1] - timestamps[0]) / TICKS_PER_SECOND
            stats = {"duration": seconds, "frames": len(selected),
                     "averageFps": (len(selected) - 1) / seconds,
                     "maxGapSeconds": max(gaps), "p95GapSeconds": percentile(gaps, 0.95)}
            role_result["beats"][beat] = stats
            require(max(gaps) <= MAX_CAPTURE_GAP_SECONDS,
                    "%s: %s capture gap %.3fs exceeds %.3fs" %
                    (role, beat, max(gaps), MAX_CAPTURE_GAP_SECONDS))
            require(stats["averageFps"] >= 18, role + ": " + beat + " is below 18 captured fps")
            require(all(row["members"] == "15" and int(row["peers"]) == (3 if role == "A" else 1)
                        for row in selected), role + ": " + beat + " lost a member or connection")
            if beat != "lobby":
                require(all(int(row["ghosts"]) == 3 for row in selected),
                        role + ": " + beat + " is missing teammate visuals")
            sample_indices = sorted(set(round(i * (len(selected) - 1) / 11) for i in range(12)))
            for index in sample_indices:
                path = folder / "promo-frames" / ("%06d.jpg" % int(selected[index]["frame"]))
                with Image.open(path) as image:
                    require(image.size == (1280, 720), role + ": unexpected native resolution")
                    thumb = image.convert("RGB").resize((160, 90))
                    require(max(ImageStat.Stat(thumb).stddev) >= 12,
                            role + ": blank or near-blank frame " + path.name)
                    require(len(thumb.getcolors(14401) or []) >= 128,
                            role + ": insufficient rendered detail in " + path.name)
        combat = [row for row in rows if row["beat"] == "combat"]
        if combat:
            require(int(combat[-1]["projectiles"]) > int(combat[0]["projectiles"])
                    or max(int(row["activeBeams"]) for row in combat) > 0,
                    role + ": native weapon did not produce projectiles or a beam")

    require(all(room == rooms[0] for room in rooms), "Native boss rooms differ across clients")
    result["room"] = rooms[0]
    require(len({entry["gun"] for entry in loadouts}) == 4, "The four loadouts are not distinct")
    result["loadouts"] = loadouts
    ids = {row["id"]: row["guid"] for row in table(run / "promo-boss-ids.tsv")}
    require(bool(ids), "No authoritative boss IDs")
    wire = {(row["floor"], row["id"], row["sequence"]): row
            for row in table(run / "A" / "promo-wire.tsv")}
    require(bool(wire), "No actual authority snapshot records")
    host_by_id = {
        id_: [row for row in entities["A"] if row["beat"] == "combat" and row["id"] == id_]
        for id_ in ids
    }
    for role in ROLES:
        combat = [row for row in frames[role] if row["beat"] == "combat"]
        if not combat:
            continue
        floor = combat[0]["floor"]
        for id_, guid in ids.items():
            samples = [row for row in entities[role] if row["beat"] == "combat" and row["id"] == id_]
            require(len(samples) == len(combat), role + ": boss entity missing from a combat frame: " + id_)
            require(all(row["guid"] == guid for row in samples), role + ": boss ID/GUID mismatch")
            require(len({row["sequence"] for row in samples}) >= 10,
                    role + ": insufficient live boss snapshots")
            visible = [row for row in samples if row["visible"] == "1"]
            require(len(visible) >= len(samples) * 0.75, role + ": boss is hidden for most of the recording")
            if visible:
                cropped = sum(float(row["left"]) < -0.02 or float(row["right"]) > 1.02
                              or float(row["bottom"]) < -0.02 or float(row["top"]) > 1.02 for row in visible)
                require(cropped == 0, role + ": boss leaves the shared camera framing")
            if role == "A" or not samples:
                continue
            errors_world, target_errors, ages, alignment, screen_errors = [], [], [], [], []
            missing_wire = 0
            for sample in samples:
                tick = int(sample["utcTicks"])
                source = wire.get((floor, id_, sample["sequence"]))
                if source is None:
                    missing_wire += 1
                else:
                    target_errors.append(distance(sample, source, "netX", "netY"))
                    ages.append((tick - int(source["utcTicks"])) / TICKS_PER_SECOND)
                host = nearest(host_by_id[id_], tick)
                offset = abs(int(host["utcTicks"]) - tick) / TICKS_PER_SECOND
                alignment.append(offset)
                errors_world.append(distance(sample, host))
                screen_errors.append(math.hypot(
                    (float(sample["left"]) + float(sample["right"])
                     - float(host["left"]) - float(host["right"])) * 640,
                    (float(sample["bottom"]) + float(sample["top"])
                     - float(host["bottom"]) - float(host["top"])) * 360))
            stats = {
                "samples": len(samples), "missingWireSamples": missing_wire,
                "worldErrorP95": percentile(errors_world, 0.95), "worldErrorMax": max(errors_world),
                "screenCenterErrorP95Pixels": percentile(screen_errors, 0.95),
                "alignmentMaxSeconds": max(alignment),
                "targetErrorMax": max(target_errors) if target_errors else None,
                "wireAgeP95Seconds": percentile(ages, 0.95) if ages else None,
                "wireAgeMaxSeconds": max(ages) if ages else None,
            }
            result["sync"][role + ":" + id_] = stats
            require(missing_wire == 0, role + ": rendered boss snapshot has no matching authority packet")
            require(max(alignment) <= MAX_ALIGNMENT_SECONDS, role + ": four-view timestamps cannot be aligned")
            require(stats["worldErrorP95"] <= MAX_BOSS_POSITION_P95,
                    "%s: boss position p95 %.3f exceeds %.3f world units" %
                    (role, stats["worldErrorP95"], MAX_BOSS_POSITION_P95))
            require(stats["worldErrorMax"] <= MAX_BOSS_POSITION,
                    "%s: boss position max %.3f exceeds %.3f world units" %
                    (role, stats["worldErrorMax"], MAX_BOSS_POSITION))
            require(bool(target_errors) and max(target_errors) <= MAX_WIRE_TARGET_ERROR,
                    role + ": received boss target differs from the actual authority packet")
            require(bool(ages) and max(ages) <= MAX_WIRE_AGE_SECONDS and min(ages) >= -0.05,
                    role + ": boss rendering uses stale or future authority data")

    result["thresholds"] = {
        "captureGapSeconds": MAX_CAPTURE_GAP_SECONDS, "alignmentSeconds": MAX_ALIGNMENT_SECONDS,
        "bossPositionP95WorldUnits": MAX_BOSS_POSITION_P95, "bossPositionMaxWorldUnits": MAX_BOSS_POSITION,
        "wireTargetErrorWorldUnits": MAX_WIRE_TARGET_ERROR, "wireAgeSeconds": MAX_WIRE_AGE_SECONDS,
    }
    result["status"] = "FAIL" if errors else "PASS"
    (run / "promo-verdict.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--run", required=True, type=Path)
    args = parser.parse_args()
    try:
        result = verify(args.run)
    except (OSError, ValueError, KeyError, IndexError) as error:
        print("PROMO FAIL: missing or invalid evidence: " + str(error), flush=True)
        return 1
    print(json.dumps(result, ensure_ascii=True, indent=2), flush=True)
    return 0 if result["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
