"""Join canonical endpoint journals; never turn a raw census or missing sample into an observation.

A normalized p4_non_tk2d payload is a closed single-borrow window, p4_melee a
single native ledger event, p4_lifecycle a flat LifecycleOperation journal row.
All carry run, fixtureIndex (selection ordinal, not gun ID), actor. Identity and
order come from the original endpoint envelope. Raw diagnostic rows cannot pass.
"""
import argparse
from collections import defaultdict
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import charged_melee_ledger as melee
import gun_lifecycle_gate as lifecycle
import non_tk2d_contract as nontk
from sweep_gates import read_role, safe, strict_json, validate_duo

TAG = {"non_tk2d": "p4_non_tk2d", "charged_melee": "p4_melee", "lifecycle": "p4_lifecycle"}
OP_FIELD = {"non_tk2d": "op", "charged_melee": "operationId", "lifecycle": "operation"}
ROLES = ("host", "client")
RANK = {"GREEN": 0, "UNPROVEN": 1, "PRECONDITION_MISSING": 2, "RED": 3}
EXIT = {"GREEN": 0, "RED": 1, "UNPROVEN": 2, "PRECONDITION_MISSING": 3}


def text(v):
    return isinstance(v, str) and bool(v.strip())


def num(v, lo, hi):
    return type(v) is int and lo <= v <= hi


def analyze(case, run_id, ids, streams):
    """Group each operation across the two actual endpoint streams; never sort local journals."""
    issues, groups, reports, covered, variants = [], defaultdict(lambda: [[], []]), [], set(), set()

    def note(status, reason):
        issues.append({"status": status, "reason": reason})

    nfixtures = len(ids)
    for role in ROLES:
        active = None
        peer_witness, peer_conflict = None, False
        done = False
        for ev in streams.get(role, []):
            tag, p = ev["type"], ev["payload"]
            if ev.get("role") != role:
                note("UNPROVEN", role + ": wrong endpoint envelope")
                continue
            if tag == "driver_milestone" and p.get("stage") == "scenario_done":
                done = True
            if tag in ("p4_unproven", "p4_prereq_missing"):
                note("PRECONDITION_MISSING" if tag == "p4_prereq_missing" else "UNPROVEN",
                     role + ": " + str(p.get("reason", tag)))
                continue
            if tag == "p4_fixture_begin":
                idx, actor, inst = p.get("fixtureIndex"), p.get("actor"), p.get("fixtureGunInstance")
                valid = (not done and active is None and num(idx, 0, nfixtures-1)
                         and actor in ROLES and p.get("run") == run_id and p.get("p4Case") == case
                         and num(p.get("fixtureId"), 0, 2147483647) and p["fixtureId"] == ids[idx]
                         and type(inst) is int and inst != 0 and text(p.get("caseId"))
                         and num(p.get("actorSlot"), 0 if actor == "host" else 1, 0 if actor == "host" else 3)
                         and (actor != role or p.get("observedGunId") == ids[idx]))
                active = (idx, actor, p["actorSlot"], p["caseId"], inst) if valid else None
                peer_witness, peer_conflict = None, False
                if not valid:
                    note("UNPROVEN", role + ": invalid native fixture begin")
                continue
            if tag == "p4_lease_sample" and active and role != active[1]:
                # Replace, never accumulate, evidence in receiver journal order.
                # A contradictory gun/fixture invalidates this open window even if it switches back.
                peer_witness = None
                idx, actor, slot, cid, inst = active
                gun, op = p.get("effectiveGun"), p.get("operationId")
                frame = ev.get("frame")
                if (p.get("caseId") != cid or p.get("actorSlot") != slot or p.get("slot") != slot
                        or p.get("role", role) != role or p.get("side", "peer") != "peer"
                        or p.get("fixtureGunInstance", inst) != inst or p.get("fixtureId", ids[idx]) != ids[idx]
                        or p.get("fixtureIndex", idx) != idx or p.get("actor", actor) != actor
                        or p.get("run", run_id) != run_id or p.get("p4Case", case) != case
                        or not num(gun, 0, 2147483647) or gun != ids[idx]):
                    peer_conflict = True
                    note("UNPROVEN", role + ": conflicting receiver gun or fixture")
                elif not num(frame, 0, 2147483647) or not num(p.get("observedFrame", frame), frame, frame):
                    note("UNPROVEN", role + ": invalid or inconsistent receiver witness frame")
                elif not peer_conflict and num(op, 1, 4294967295):
                    peer_witness = (gun, op, frame)
                continue
            if tag == "p4_fixture_end":
                if active is None or (p.get("fixtureIndex"), p.get("actor"), p.get("actorSlot"),
                                      p.get("caseId"), p.get("fixtureGunInstance")) != active:
                    note("UNPROVEN", role + ": mismatched fixture end")
                active = None
                peer_witness, peer_conflict = None, False
                continue
            if tag not in TAG.values():
                continue
            if tag != TAG[case] or done or not text(run_id) or p.get("run") != run_id:
                note("UNPROVEN", role + ": unexpected case, run, or observation after scenario_done")
                continue
            idx, actor = p.get("fixtureIndex"), p.get("actor")
            if not num(idx, 0, nfixtures - 1) or actor not in ROLES or p.get("role", role) != role:
                note("UNPROVEN", role + ": unbound fixture ordinal/actor/role")
                continue
            source = role == actor
            slot = p.get("actorSlot" if case == "charged_melee" else "slot")
            if not num(slot, 0 if actor == "host" else 1, 0 if actor == "host" else 3):
                note("UNPROVEN", role + ": wrong actor slot")
                continue
            if (not active or (idx, actor, slot, p.get("caseId"), p.get("fixtureGunInstance")) != active
                    or p.get("fixtureId") != ids[idx] or (case == "charged_melee" and p.get("gun") != ids[idx])):
                note("UNPROVEN", role + ": observation outside its native fixture/instance")
                continue
            if not source:
                op, frame = p.get(OP_FIELD[case]), ev.get("frame")
                if (not num(op, 1, 4294967295) or not num(frame, 0, 2147483647)
                        or peer_witness != (ids[idx], op, frame)):
                    note("UNPROVEN", role + ": no current receiver gun/operation/frame witness")
                    continue
            key = active
            if case == "non_tk2d":
                if (p.get("side") != ("source" if source else "peer")
                        or not num(p.get("op"), 1, 65535) or not text(p.get("prefab"))
                        or not num(p.get("borrowGen"), 1, 2147483647)):
                    note("UNPROVEN", role + ": unbound non-tk2d borrow or wrong side")
                    continue
                key += tuple(p[k] for k in ("op", "prefab", "borrowGen"))
            elif case == "charged_melee":
                try:
                    key += melee.scope(p)
                except melee.Bad as exc:
                    note("UNPROVEN", role + ": " + str(exc))
                    continue
                if not num(p.get("frame"), 0, 2147483647) or p["frame"] != ev.get("frame"):
                    note("UNPROVEN", role + ": frame not bound to native sample")
                    continue
            else:
                if (p.get("role") != role or not text(p.get("room")) or not text(p.get("caseId"))
                        or p.get("variant") not in lifecycle.VARIANTS
                        or not num(p.get("operation"), 1, 2147483647)
                        or not num(p.get("epoch"), 1, 2147483647)):
                    note("UNPROVEN", role + ": unbound lifecycle identity")
                    continue
                key += tuple(p[k] for k in lifecycle.KEY)
            groups[key][0 if source else 1].append(p)

        if active:
            note("UNPROVEN", role + ": fixture window never closed")
    for key, (owner, peer) in groups.items():
        idx, actor = key[:2]
        covered.add((idx, actor))
        detail = {}
        try:
            if not owner or not peer:
                status, detail = "UNPROVEN", "missing independent endpoint"
            elif case == "non_tk2d":
                detail = nontk.grade(owner + peer)
                status = detail["status"]
            elif case == "charged_melee":
                detail = melee.grade(owner[0], owner, peer)
                status = detail["grade"]
            else:
                status, detail = lifecycle.score(owner, peer)
                variants.add((actor, owner[0]["variant"]))
        except (ValueError, TypeError, KeyError) as exc:
            status, detail = "UNPROVEN", "malformed observation: " + str(exc)
        reports.append({"identity": key, "status": status, "detail": detail})
    if not num(nfixtures, 1, 65536):
        note("UNPROVEN", "missing fixture plan")
    for i in range(nfixtures):
        for actor in ROLES:
            if (i, actor) not in covered:
                note("UNPROVEN", f"fixture {i}: no normalized {actor} operation")
    if case == "lifecycle":
        # A selected subset may prove individual operations, not the entire matrix.
        for actor in ROLES:
            for variant in lifecycle.VARIANTS:
                if (actor, variant) not in variants:
                    note("UNPROVEN", f"{actor}: unobserved lifecycle variant {variant}")
    return reports, issues


def raw_diagnostics(streams):
    """Keep incomplete runtime evidence visible without awarding it a closed window."""
    tags = {"p4_fixture_begin", "p4_fixture_end", "p4_fixture_cleanup", "p4_lease_sample",
            "p4_body_sample", "p4_native_retire", "p4_held_sample", "p4_native_release",
            "shot_native", "shot_source_wire", "p4_receiver_wire", "p4_receiver_retired"}
    out = {}
    for role, events in streams.items():
        counts = {}
        for ev in events:
            kind, p = ev["type"], ev["payload"]
            if kind not in tags:
                continue
            cid = p.get("caseId")
            if not text(cid):
                cid = "<unbound>"
            bucket = counts.setdefault(cid, {})
            bucket[kind] = bucket.get(kind, 0) + 1
            if kind == "p4_lease_sample" and p.get("leaseRead") is True:
                bucket["readLeaseSamples"] = bucket.get("readLeaseSamples", 0) + 1
            if (kind == "p4_body_sample" and p.get("sourceMatches") is True
                    and text(p.get("actualPrefab")) and num(p.get("borrowGen"), 1, 2147483647)):
                bucket["sourcePrefabBorrowSamples"] = bucket.get("sourcePrefabBorrowSamples", 0) + 1
        out[role] = counts
    return out


def run_report(root, case, seed, launcher):
    root = safe(root)
    m = strict_json(safe(root / "run.json").read_text(encoding="utf-8-sig"))
    if not isinstance(m, dict):
        raise ValueError("invalid run.json")
    rows, issues = {}, []
    for role in ROLES:
        rows[role], faults = read_role(root, role)
        issues.extend({"status": "UNPROVEN", "reason": f} for f in faults)
    for issue in validate_duo(m, rows, launcher, "gun_p4"):
        issues.append({"status": "RED" if issue["status"] == "RED" else "UNPROVEN",
                       "reason": issue["detail"]})
    ids, run_id, digest = m.get("p4Ids"), m.get("runId"), m.get("modSha256")
    if (not isinstance(ids, list) or not 1 <= len(ids) <= 65536
            or not all(num(v, 0, 2147483647) for v in ids) or len(set(ids)) != len(ids)):
        raise ValueError("missing or invalid fixture selection")
    if (m.get("p4Case") != case or not num(m.get("seed"), 1, 2147483647)
            or m["seed"] != seed or not isinstance(digest, str)
            or not re.fullmatch("[0-9a-fA-F]{64}", digest) or not isinstance(run_id, str)
            or not re.fullmatch("[0-9a-fA-F]{32}", run_id)):
        issues.append({"status": "UNPROVEN", "reason": "run/case/seed/snapshot identity unverified"})
    windows, findings = analyze(case, run_id, ids, rows)
    issues.extend(findings)
    status = max((x["status"] for x in windows + issues), key=RANK.get, default="UNPROVEN")
    return dict(status=status, case=case, runId=run_id, mode=m.get("mode"), seed=m.get("seed"),
                modSha256=digest, launcherExit=launcher, roles=m.get("roles"),
                residualEtgCount=m.get("residualEtgCount"), observations=windows, issues=issues,
                rawDiagnostics=raw_diagnostics(rows),
                desktopVisualAndAudibleAcceptance="UNPROVEN: requires independent desktop evidence")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", type=Path, required=True)
    parser.add_argument("--case", choices=TAG, required=True)
    parser.add_argument("--seed", type=int, required=True)
    parser.add_argument("--launcher-exit", type=int, required=True)
    a = parser.parse_args(argv)
    try:
        report = run_report(a.run_dir, a.case, a.seed, a.launcher_exit)
    except (OSError, ValueError, TypeError, KeyError, RecursionError) as exc:
        report = {"status": "UNPROVEN", "case": a.case, "reason": str(exc), "launcherExit": a.launcher_exit}
    data = json.dumps(report, indent=2, ensure_ascii=True)
    print(data)
    try:
        with safe(safe(a.run_dir) / "gun_p4_report.json").open("x", encoding="utf-8") as out:
            out.write(data + "\n")
    except (OSError, ValueError) as exc:
        print("Cannot save report:", exc, file=sys.stderr)
        return EXIT["UNPROVEN"] if report["status"] == "GREEN" else EXIT[report["status"]]
    return EXIT[report["status"]]


if __name__ == "__main__":
    sys.exit(main())
