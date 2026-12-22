"""Export observations, not a replacement verdict, from isolated gun sweeps."""
import argparse
import collections
import csv
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from analyze_sweep import LAB, ROLES, read, read_role, valid_run


def distinct(values):
    return "|".join(map(str, sorted(set(values))))


def direction(streams, gun, actor):
    peer = "client" if actor == "host" else "host"
    tag = f"gun_{gun}_{actor}"
    events = {role: collections.defaultdict(list) for role in ROLES}
    for role in ROLES:
        for event in streams[role]:
            if event["payload"].get("caseId") == tag:
                events[role][event["type"]].append(event)
    if not any(events.values()):
        return None

    def payloads(role, kind):
        return [event["payload"] for event in events[role][kind]]

    def last(role, kind):
        return (payloads(role, kind) or [{}])[-1]

    ended = True
    for role in ROLES:
        start, end = events[role]["case_begin"], events[role]["case_end"]
        ended &= (len(start) == len(end) == 1 and start[0]["seq"] < end[0]["seq"]
                  and all(event["payload"].get("actor") == actor and event["payload"].get("pickupObjectId") == gun
                          for event in start + end))
    stop = last(actor, "gun_stop")
    ending = last(actor, "case_end")
    fired = stop.get("fired") is True and ending.get("fired") is True
    if stop.get("fired") is False and ending.get("fired") is True:
        from sweep_gates import grade_projectile_tail
        fired = grade_projectile_tail(streams, gun, actor)["witness"].get("finalFire") is True
    hits = payloads(peer, "client_sync_witness")
    shots = [hit for hit in hits if hit.get("route") not in ("muzzle_lease", "muzzle_beam")]
    native = payloads(actor, "shot_native")
    instances = {shot["instance"] for shot in native}
    captures = payloads(actor, "shot_capture")
    sent = {item["wire"] for item in payloads(actor, "shot_sent")}
    visuals = payloads(peer, "shot_visual")
    received = {item["wire"] for item in visuals}
    linked = {item["wire"] for item in captures if item.get("instance") in instances}
    ranges = collections.defaultdict(dict)
    for event in events[peer]["shot_visual"]:
        item = event["payload"]
        spans = ranges[item["visual"]]
        span = spans.setdefault(item["wire"], [event["frame"], event["frame"]])
        span[1] = event["frame"]
    reuse = [sorted(spans.values()) for spans in ranges.values() if len(spans) > 1]
    overlap = sum(any(left[1] >= right[0] for left, right in zip(spans, spans[1:])) for spans in reuse)
    settle = [item for item in payloads(actor, "shot_census") if item["phase"] == "settle"]
    final = last(peer, "shot_census")
    return dict(ended=int(ended), fired=int(fired), fireAtStop=stop.get("fired"), detail=ending.get("detail"),
                effective=ending.get("effectivePickupObjectId"),
                decision=last(actor, "gun_decision").get("outcome"), peerDecision=last(peer, "gun_decision").get("outcome"),
                stopBirths=stop.get("births"), quietBirths=last(actor, "owner_quiet").get("births"),
                ownerDrawable=(settle or [{}])[-1].get("drawable"), peerPhase=final.get("phase"),
                peer77=final.get("shot77"), peerMesh=final.get("mesh79"), peerShadow=final.get("shadow"),
                routes=distinct(hit["route"] for hit in hits), witnesses=len(shots), native=len(native),
                noSprite=sum(shot["sprite"] is False for shot in native), templates=distinct(item["template"] for item in captures),
                sent77=len(sent), observed77=len(received), linked77=len(linked & sent & received),
                unobserved77=distinct(sent - received), unpaired77=distinct(received - sent),
                shell77=len({item["wire"] for item in visuals if item["shell"]}),
                enabled77=len({item["wire"] for item in visuals if item["drawing"] and item["alpha"] > 0}),
                camera77=len({item["wire"] for item in visuals if item["drawing"] and item["alpha"] > 0 and item["seenByCamera"]}),
                layers=distinct(item["layer"] for item in visuals), shaders=distinct(item["shader"] for item in visuals),
                reusedVisuals=len(reuse), overlappingSpans=overlap)


def observations(roots):
    for root in roots:
        report = read(root / "sweep_report.json")
        config = report["config"]
        cases = {case["id"]: case for case in report["cases"]}
        for attempt in report["attempts"]:
            shard = attempt["dir"]
            folder = root / shard
            if not valid_run(read(folder / "run.json"), config):
                raise ValueError(f"run metadata mismatch: {folder}")
            streams = {}
            for role in ROLES:
                streams[role], errors = read_role(folder, role)
                if errors and not any(issue["shard"] == shard and issue["code"] == "DUO_VETO" and issue["role"] == role
                                      for issue in report["shardIssues"]):
                    raise ValueError(f"new evidence error in {folder}: {errors[0]}")
            veto = distinct(issue["code"] for issue in report["shardIssues"] if issue["shard"] == shard)
            for gun in attempt["ids"]:
                case = cases[gun]
                for leg in case.get("legs", []):
                    if leg["shard"] != shard:
                        continue
                    actor = leg["actor"]
                    data = direction(streams, gun, actor)
                    if data is None:
                        continue
                    if config["mode"] != "desktop":
                        data["camera77"] = None
                    issues = distinct(issue["code"] for issue in case["issues"]
                                      if issue["shard"] == shard and issue["role"] == actor and issue not in report["shardIssues"])
                    yield dict(id=gun, name=case["name"], actor=actor, run=root.name, shard=shard,
                               mode=config["mode"], gunslinger=config["gunslinger"], trace=config["trace"],
                               checkpoint=int(gun in attempt["completedIds"]), caseColor=case["color"],
                               tail=leg["status"], shardIssues=veto, issues=issues, **data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runs", nargs="+", type=Path)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    rows = list(observations(args.runs))
    if not rows:
        parser.error("no observed directions")
    observed = {(row["id"], row["actor"]) for row in rows}
    for gun in read(LAB / "catalog" / "catalog.json")["guns"]:
        for role in ROLES:
            if (gun["pickupObjectId"], role) not in observed:
                rows.append(dict(id=gun["pickupObjectId"], name=gun["displayName"], actor=role, issues="NOT_RUN"))
    with args.out.open("x", encoding="utf-8-sig", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=rows[0])
        writer.writeheader()
        writer.writerows(sorted(rows, key=lambda row: (row["id"], row["actor"])))


if __name__ == "__main__":
    main()
