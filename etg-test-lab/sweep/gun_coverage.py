"""Export observations, not a replacement verdict, from isolated gun sweeps."""
import argparse
import collections
import csv
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from analyze_sweep import LAB, ROLES, build_report, integer, locate, read, valid_run
from sweep_gates import read_role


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


def check_legacy_attribution(root, report):
    # Old vetoes were shard-wide: every gun on the source roster inherited each
    # occurrence. Never use the report's claimed membership to select owners.
    state = read(root / "sweep_state.json")
    if state["config"] != report["config"] or state["attempts"] != report["attempts"]:
        raise ValueError("legacy report and source sweep state disagree")
    cfg = state["config"]
    ids = cfg["ids"]
    if not ids or not all(map(integer, ids)) or len(set(ids)) != len(ids):
        raise ValueError("bad legacy state IDs")
    actors = ROLES if cfg.get("directions") == "both" else (cfg.get("directions", "host"),)
    if any(actor not in ROLES for actor in actors):
        raise ValueError("unknown legacy direction")
    roster = {i: [] for i in ids}
    by_shard, completed = {}, set()
    for a in state["attempts"]:
        shard = a["dir"]
        if shard in by_shard:
            raise ValueError("duplicate source shard")
        folder = locate(root, a)
        batch = a["ids"]
        if (not batch or not all(map(integer, batch)) or len(set(batch)) != len(batch)
                or any(i not in roster for i in batch) or a["completedIds"] != batch[:len(a["completedIds"])]):
            raise ValueError("bad legacy shard roster/checkpoint prefix")
        count = by_shard[shard] = collections.Counter()
        completed.update(a["completedIds"])
        for gun in a["ids"]:
            roster[gun].append(shard)
        for role in ROLES:
            _, errors = read_role(folder, role, structured=False)
            count.update((shard, role, text[:500], "RED", None) for text in errors)

    def vetos(issues):
        return collections.Counter((i["shard"], i["role"], i["detail"], i["color"], i["seq"])
                                   for i in issues if i["code"] == "DUO_VETO")
    def conclusion(levels):
        if not levels <= {"RED", "YELLOW"}:
            raise ValueError("invalid historical issue severity")
        return "RED" if "RED" in levels else "YELLOW" if levels else "GREEN"
    if vetos(report["shardIssues"]) != sum(by_shard.values(), collections.Counter()):
        raise ValueError("unreported legacy veto: shard evidence differs")
    if [c["id"] for c in report["cases"]] != list(roster):
        raise ValueError("legacy case roster disagrees with sweep state")
    colors = {}
    for case in report["cases"]:
        gun = case["id"]
        owned = roster[gun]
        if case["attempts"] != owned:
            raise ValueError("legacy case attempts disagree with sweep state")
        expected = sum((by_shard[s] for s in owned), collections.Counter())
        if vetos(case["issues"]) != expected:
            raise ValueError("unreported legacy veto: case evidence differs")
        # Preserve historical non-veto decisions. Current tail/quantity gates did
        # not produce this archive; replaying them here can reject an intact run.
        other = [i for i in case["issues"] if i["code"] != "DUO_VETO"]
        levels = {i["color"] for i in other}
        levels.update(e[3] for e in expected)
        if gun not in completed:
            levels.add("YELLOW")
        color = conclusion(levels)
        if case["color"] != color or conclusion({i["color"] for i in case["issues"]}) != color:
            raise ValueError("inconsistent legacy case color")
        legs = case.get("legs", [])
        if ([(l["shard"], l["actor"], l["caseId"]) for l in legs] !=
                [(s, actor, f"gun_{gun}_{actor}") for s in owned for actor in actors]):
            raise ValueError("inconsistent legacy leg identity")
        # Raw driver events have no historical analyzer verdict. Check the
        # archived per-leg grading receipts and their copies in the case ledger.
        case_receipts = collections.Counter((i["shard"], i["role"], i["code"], i["detail"], i["color"])
                                            for i in other)
        for leg in legs:
            receipts = leg["issues"]
            status = conclusion({i["status"] for i in receipts})
            if leg["status"] != status:
                raise ValueError("inconsistent legacy leg status")
            for issue in receipts:
                detail = issue["detail"]
                key = (leg["shard"], leg["actor"], detail.split()[0], detail[:500], issue["status"])
                if case_receipts[key] <= 0:
                    raise ValueError("legacy tail receipt missing from case issues")
                case_receipts[key] -= 1
        colors[gun] = color
    return colors


def check_veto_index(report, shard, role, errors):
    index = report["rawVetoIndex"]
    if len(index) != report["summary"]["rawVetoCount"]:
        raise ValueError("raw veto count mismatch")
    found = [(n, e) for n, e in enumerate(index) if e["shard"] == shard and e["role"] == role]
    if len(found) != len(errors.records):
        raise ValueError(f"raw veto count changed: {shard}/{role}")
    refs = collections.defaultdict(list)
    for bucket in ("shardIssues", "caseIssues", "startupDiagnostics"):
        for ref in report[bucket]:
            if "rawIndex" in ref:
                refs[ref["rawIndex"]].append((bucket, ref))
    owners = collections.defaultdict(list)
    for case in report["cases"]:
        for issue in case["issues"]:
            if "rawIndex" in issue:
                owners[issue["rawIndex"]].append(case["id"])
    for (n, e), original in zip(found, errors.records):
        if (any(e.get(k) != v for k, v in original.items())
                or [k for k, ref in refs[n]] != [e["bucket"]]
                or (e["bucket"] == "caseIssues" and (owners[n] != [e["gun"]]
                    or refs[n][0][1]["caseId"] != e["caseId"]))
                or (e["bucket"] == "startupDiagnostics" and owners[n])
                or any(ref[k] != e[k] for _, ref in refs[n] for k in ("shard", "role", "seq"))):
            raise ValueError(f"veto evidence or attribution changed: {shard}/{role} #{n}")


def check_source_attribution(root, report):
    # Never derive expected ownership from the report being verified. Replay the native
    # rows, milestones, checkpoint, launcher receipts and both roles' actual case windows.
    state = read(root / "sweep_state.json")
    if state["config"] != report["config"] or state["attempts"] != report["attempts"]:
        raise ValueError("report and source sweep state disagree")
    _, source = build_report(root, state)
    def refs(issues):
        return [i for i in issues if "rawIndex" in i or i.get("code") in
                ("DUO_VETO", "STARTUP_ENVIRONMENT_WARNING")]
    def projection(r):
        return (r["summary"]["rawVetoCount"], r["summary"]["startupWarnings"],
                r["rawVetoIndex"], r["startupDiagnostics"], r["caseIssues"], refs(r["shardIssues"]),
                [(c["id"], c["color"], refs(c["issues"]),
                  [(leg["shard"], leg["actor"], leg["caseId"], leg["status"])
                   for leg in c.get("legs", [])]) for c in r["cases"]])
    if projection(report) != projection(source):
        raise ValueError("veto attribution disagrees with replay of original evidence")
    return source


def observations(roots):
    for root in roots:
        report = read(root / "sweep_report.json")
        indexed = "rawVetoIndex" in report
        if indexed:
            report = check_source_attribution(root, report)
        elif any(k in report for k in ("startupDiagnostics", "caseIssues")) or any(
                k in report["summary"] for k in ("startupWarnings", "rawVetoCount")):
            raise ValueError("structured veto report is missing rawVetoIndex")
        else:
            legacy_colors = check_legacy_attribution(root, report)
        config = report["config"]
        cases = {case["id"]: case for case in report["cases"]}
        for attempt in report["attempts"]:
            shard = attempt["dir"]
            folder = root / shard
            if not valid_run(read(folder / "run.json"), config):
                raise ValueError(f"run metadata mismatch: {folder}")
            streams = {}
            for role in ROLES:
                streams[role], errors = read_role(folder, role, structured=indexed)
                if indexed:
                    check_veto_index(report, shard, role, errors)
            veto = distinct(issue["code"] for issue in report["shardIssues"] if issue["shard"] == shard)
            for gun in attempt["ids"]:
                case = cases[gun]
                color = case["color"] if indexed else legacy_colors[gun]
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
                                      if issue["shard"] == shard and (issue.get("caseId") == leg["caseId"]
                                         if issue.get("caseId") else issue["role"] == actor)
                                      and issue not in report["shardIssues"])
                    yield dict(id=gun, name=case["name"], actor=actor, run=root.name, shard=shard,
                               mode=config["mode"], gunslinger=config["gunslinger"], trace=config["trace"],
                               checkpoint=int(gun in attempt["completedIds"]), caseColor=color,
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
