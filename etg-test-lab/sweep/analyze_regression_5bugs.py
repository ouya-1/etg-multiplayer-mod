#!/usr/bin/env python3
"""Single-duo regression: original four classes plus directional natural projectile/muzzle retirement."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import analyze_regression_4bugs as four
import analyze_pickup_sweep as pickup
from sweep_gates import (ROLES, RANK, grade_projectile_tail, grade_replica_progress, grade_ghost_library,
                         validate_duo, note, worst, safe)

IDS = [67, 147, 74]
GUNS = [(g, role) for g in (177, 345, 21) for role in ROLES]
SELECTORS = {"boomerang-client": 448, "homing-client": 284}
TRIALS = four.PLAN[:-2] + list(SELECTORS) + four.PLAN[-2:]
GUN_TAGS = [f"gun_{g}_{r}" for g, r in GUNS]
PLAN = GUN_TAGS + [case[-1] for case in pickup.phases(IDS)] + TRIALS


def split(rows, role, issues):
    windows = defaultdict(lambda: defaultdict(list))
    start, end = [four.one([r for r in rows if r["type"] == "reg5_" + kind], role + " " + kind, issues)
                  for kind in ("begin", "end")]
    active, room, order, finished = None, None, [], False
    for row in rows:
        event, p = row["type"], row["payload"]
        if event == "reg5_begin":
            room = row.get("room")
        if event == "reg5_abort":
            note(issues, "YELLOW", f"{role}: suite stopped after {p.get('after')}")
            continue
        if event == "reg5_end":
            if active is not None:
                note(issues, "YELLOW", role + ": open trial on suite exit")
            finished = True
            continue
        if not (event.startswith("reg4_") or event in ("case_begin", "case_end", "gun_begin", "gun_end")):
            continue
        tag = p.get("tag") if event.startswith("reg4_") else p.get("caseId")
        if not room or row.get("room") != room or row.get("floor") != 1 or finished:
            note(issues, "YELLOW", f"{role}: unpaired room or sequence at {row['seq']}")
        if event in ("case_begin", "gun_begin", "reg4_case_begin"):
            if active or tag not in PLAN or tag in order:
                note(issues, "RED", f"{role}: duplicate, overlapping or unknown case {tag}")
                continue
            active = tag
            order.append(tag)
        kind = event.removeprefix("reg4_")
        if active and kind == "target" and tag == active + "-hidden":
            kind = "hidden"
        elif not active or active != tag:
            note(issues, "YELLOW", f"{role}: orphan evidence seq={row['seq']}")
            continue
        windows[active][kind].append(row)
        if event in ("case_end", "gun_end", "reg4_case_end"):
            if event == "reg4_case_end" and p.get("clean") is not True:
                note(issues, "RED" if p.get("clean") is False else "YELLOW", f"{role}: cleanup {tag}")
            active = None
    if order != PLAN or active or not finished:
        note(issues, "YELLOW", f"{role}: incomplete or unordered 22-case roster")
    return windows, (start, end, room)


def grade_homing(client, selector, normal_id, issues):
    """A real item proc, native in-range choice, OnHitEnemy and destruction of ONE shot."""
    rows = client["homing"]
    trace = [r["payload"] for r in rows]
    # A truncated life cycle must not hide a positive lock/hit on the wrong body.
    for p in trace:
        if p.get("stage") in ("choice", "hit"):
            if not four.object_id(p.get("target")):
                note(issues, "YELLOW", "homing-client: missing native target")
            elif p["target"] != normal_id:
                note(issues, "RED", "homing-client: DORMANT_LOCK_OR_FOREIGN_TARGET in " + p["stage"])
    if not (selector.get("hooked") is True and selector.get("normalHit") is True
            and four.object_id(selector.get("modifierId"))
            and all(pickup.integer(selector.get(k), 1) for k in ("births", "itemCalls", "changes", "gathers", "moves"))
            and selector["changes"] <= selector["itemCalls"] and selector["moves"] <= selector["gathers"]):
        note(issues, "YELLOW", "homing-client: native proc, query, choice or same-shot hit unproven")
    if ([p.get("stage") for p in trace] != ["proc", "choice", "hit", "destroy"]
            or not selector or rows[0]["seq"] <= max(client[k][0]["seq"] for k in ("target", "hidden"))
            or rows[-1]["seq"] >= client["selector"][0]["seq"]):
        note(issues, "YELLOW", "homing-client: HOMING_TRACE_INCOMPLETE_OR_OUT_OF_ORDER")
        return trace
    proc, choice = trace[:2]
    if not all(four.object_id(p.get(k)) and p[k] == selector.get(k)
               for p in trace for k in ("shotId", "modifierId")):
        note(issues, "YELLOW", "homing-client: HOMING_SHOT_OR_MODIFIER_MISMATCH")
    if not (proc.get("pickupId") == 284 and pickup.integer(proc.get("gunId"), 0)
            and pickup.number(proc.get("beforeRadius")) and pickup.number(proc.get("radius"))
            and 0 <= proc["beforeRadius"] < proc["radius"]):
        note(issues, "YELLOW", "homing-client: #284 modifier change unproven")
    if not (choice.get("normalPresent") is True and pickup.integer(selector.get("gathers"), 1)
            and pickup.integer(choice.get("query"), 1, selector["gathers"])
            and pickup.number(choice.get("hiddenDist2")) and pickup.number(choice.get("normalDist2"))
            and 0 <= choice["hiddenDist2"] < choice["normalDist2"]):
        note(issues, "YELLOW", "homing-client: filtered query or nearer dormant challenge unproven")
    return trace


def grade_dormant_target(pair, tag, actor, issues):
    for role in ROLES:
        if pair[role]["homing"] and (role != "client" or tag != "homing-client"):
            note(issues, "RED", f"{role}: unexpected homing witness in {tag}")
        for kind in ("glaive", "selector"):
            for r in pair[role][kind]:
                q = r["payload"]
                if role != actor or q.get("hiddenQueued", 0) != 0 or q.get("unexpected", 0) != 0:
                    note(issues, "RED", f"{role}: DORMANT_LOCK_OR_FOREIGN_TARGET seq={r['seq']}")
        for r in pair[role]["health"]:
            q = r["payload"]
            if role != "host" or q.get("hiddenDamaged") is True or q.get("hiddenDormant") is False:
                note(issues, "RED", f"{role}: DORMANT_DAMAGE_OR_ACTIVATION seq={r['seq']}")
            if q.get("hiddenDamaged") is not False:
                note(issues, "YELLOW", "Dormant health not verified")
    if not all(pair[r]["target"] and pair[r]["hidden"] for r in ROLES):
        note(issues, "YELLOW", "Missing target fixture")
        return {}
    if tag not in SELECTORS:
        return four.glaive(pair, actor, issues)
    normal = four.target(pair, "target", four.NORMAL, issues)
    hidden = four.target(pair, "hidden", four.HIDDEN, issues)
    for role in ROLES:
        if any(normal[role].get(k) == hidden[role].get(k) for k in ("wire", "object")):
            note(issues, "RED", role + ": overlapping target identities")
    s = four.one(pair[actor]["selector"], tag + " selector", issues)
    h = four.one(pair["host"]["health"], tag + " authority", issues)
    if s:
        if s.get("pickupId") != SELECTORS[tag] or s.get("first") == hidden[actor].get("object"):
            note(issues, "RED", tag + ": WRONG_ITEM_OR_DORMANT_FIRST")
        if not (four.object_id(s.get("first")) and s.get("first") == normal[actor].get("object")
                and four.object_id(s.get("shotId"))
                and all(s.get(k) is True for k in ("used", "acquired", "owned", "fixture", "hiddenNearer", "retired"))
                and pickup.integer(s.get("moves"), 1) and pickup.integer(s.get("gathers"), 1)
                and all(pickup.integer(s.get(k), 0, 0) for k in ("hiddenQueued", "unexpected"))):
            note(issues, "YELLOW", tag + ": actual selector/normal target/retirement unproven")
    if h:
        if not pickup.integer(h.get("wire"), 0, 65535) or h.get("wire") != normal["host"].get("wire"):
            note(issues, "RED", "Authority observed wrong target")
        if h.get("hiddenDormant") is not True:
            note(issues, "YELLOW", "Missing dormant end state")
        # #448 can stun without damage. Do not copy the #656 damage / 6 s contract.
        if SELECTORS[tag] == 284 and not (
                pickup.integer(h.get("damageEvents"), 1) and pickup.number(h.get("before"))
                and pickup.number(h.get("after")) and 0 <= h["after"] < h["before"]):
            note(issues, "YELLOW", "Normal hit lacks host damage")
    proof = dict(normal=normal, hidden=hidden, selector=s, health=h)
    if SELECTORS[tag] == 284:
        proof["homing"] = grade_homing(pair[actor], s, normal[actor].get("object"), issues)
    return proof


def analyze(run, raw, launcher_exit=None, input_issues=(), seed=None):
    keys = pickup.analyze(IDS, run, raw, launcher_exit, input_issues)
    issues = keys["issues"]
    rows = {r: [x for x in raw.get(r, []) if isinstance(x, dict) and x.get("role") == r
                and isinstance(x.get("payload"), dict) and isinstance(x.get("type"), str)
                and type(x.get("seq")) is int] for r in ROLES}
    issues.extend(validate_duo(run, rows, launcher_exit, "pickup_sweep"))
    windows, identity = {}, {}
    for r in ROLES:
        windows[r], identity[r] = split(rows[r], r, issues)
    first, last, room = identity["host"]
    # New runs announce the assigned slot before the first gun. Legacy runs only
    # had it at the end. A missing end is still incomplete, not proof of a mismatch.
    slot = first.get("clientSlot", last.get("clientSlot"))
    if (identity["host"] != identity["client"] or not room or not first.get("run") or not first.get("roomKey")
            or not pickup.integer(slot, 1, 254) or not pickup.integer(last.get("clientSlot"), 1, 254)
            or last.get("clientSlot") != slot or not isinstance(run, dict) or first.get("seed") != run.get("seed")
            or not pickup.integer(first.get("seed"), 1) or (seed is not None and seed != first["seed"])):
        note(issues, "YELLOW", "Suite identity, roster, room, seed or slot unverified")
    cases = []
    for g, actor in GUNS:
        case = grade_projectile_tail(rows, g, actor, regression=True)
        for role in ROLES:
            for row in windows[role][case["caseId"]]["gun_begin"]:
                p = row["payload"]
                if (any(first.get(k) is not None and p.get(k) != first[k] for k in ("run", "roomKey"))
                        or (slot is not None and p.get("clientSlot") != slot)
                        or p.get("index") != (177, 345, 21).index(g) or p.get("total") != 3):
                    note(issues, "YELLOW", f"{role}: gun identity differs from suite: {case['caseId']}")
        cases.append(case)
    for case in keys["cases"]:
        observed = case["witness"].get("actorSlot")
        expected = 0 if case["phase"] == "host" else slot
        if observed is not None and expected is not None and observed != expected:
            note(issues, "YELLOW", f"Inconsistent pickup actor slot: {case['caseId']}")
        cases.append(case)
    for tag in TRIALS:
        pair = {r: windows[r][tag] for r in ROLES}
        kind, name = tag.split("-", 1)
        errors, proof = [], {}
        if kind == "bat":
            bindings = four.target(pair, "target", name, errors)
            poses = {r: pair[r]["body"] for r in ROLES}
            for r in ROLES:
                if any(x["payload"].get("object") != bindings[r].get("object") for x in poses[r]):
                    note(errors, "RED", r + ": wrong actor body")
            outcome, why = grade_replica_progress(poses, bindings["host"].get("wire"), "wire")
            if outcome != "GREEN":
                note(errors, outcome, why)
            proof = dict(binding=bindings, progress=why)
        elif kind == "mask":
            outcome, why = grade_ghost_library(rows, name, 0 if name == "host" else slot)
            if outcome != "GREEN":
                note(errors, outcome, why)
            proof = dict(library=why)
        else:
            proof = grade_dormant_target(pair, tag, name, errors)
        for r in ROLES:
            if pair[r]["case_begin"] and pair[r]["case_end"]:
                proof[r] = [pair[r]["case_begin"][0]["seq"], pair[r]["case_end"][0]["seq"]]
            else:
                note(errors, "YELLOW", r + ": missing native boundaries")
        cases.append(dict(caseId=tag, label=four.BATS.get(name, tag), status=worst(errors), issues=errors, witness=proof))
    for c in cases:
        c["status"] = max(c["status"], worst(issues), key=RANK.get)
    counts = Counter(c["status"] for c in cases)
    status = max(counts, key=RANK.get)
    seen = {x["payload"].get("caseId", x["payload"].get("tag")) for r in ROLES
            for x in rows[r] if isinstance(x["payload"].get("caseId", x["payload"].get("tag")), str)}
    return dict(scenario="regression_5bugs", status=status, exitCode=pickup.EXIT[status],
                counts=dict(counts), issues=issues, cases=cases, notRun=[tag for tag in PLAN if tag not in seen])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", required=True, type=Path)
    parser.add_argument("--launcher-exit", type=int)
    parser.add_argument("--seed", type=int)
    args = parser.parse_args()
    root = args.run_dir.absolute()
    for path in reversed([root, *root.parents]):
        safe(path)
    run, raw, errors = pickup.read_inputs(root)
    summary = analyze(run, raw, args.launcher_exit, errors, args.seed)
    summary["runDir"] = str(root)
    safe(root / "regression_5bugs_summary.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    lines = ["# 5-Bug: " + summary["status"], "", "Strict case barriers; clocks compared only locally.",
             "Native objects, animation and PostEvent evidence, not pixels or audible playback.", ""]
    lines.extend("- " + x["detail"] for x in summary["issues"])
    for c in summary["cases"]:
        if c["caseId"] in summary["notRun"] and c["status"] == "YELLOW":
            continue
        lines.append(f"- {c.get('label', c['caseId'])}: **{c['status']}**")
        proof = c["witness"]
        if "homing" in proof:
            s = proof["selector"]
            lines.append("  - #284: " + ", ".join(f"{k}={s.get(k)}" for k in
                         ("hooked", "births", "itemCalls", "changes", "shotId", "gathers", "moves", "normalHit", "retired")))
        charge = proof.get("charge")
        if charge and charge["chargeReady"] is not None:
            lines.append(f"  - Charge: heldMs={charge['heldMs']}, ready={charge['chargeReady']}, "
                         f"released={charge['released']}, births={charge['beforeRelease']}→{charge['births']}, "
                         f"clip={charge['clipCapacity']}, reloadSeen={proof.get('reloadSeen')}")
        hold = "charge (fire)" if c["caseId"].startswith("gun_21_") else "fire"
        for key, phase in (("remoteFire", hold), ("remoteDrain", "post-release (drain)")):
            group = proof.get(key)
            if group:
                lines.append(f"  - Remote {phase}: {group['samples']} samples, seq={group['first']}..{group['last']}, peaks "
                             + ", ".join(f"{k}={group[k]}" for k in ("shadow", "drawable", "muzzle", "shot77", "mesh79")))
        lines.extend("  - " + x["detail"] for x in c["issues"])
    if summary["notRun"]:
        lines.append(f"- No case events ({len(summary['notRun'])}): " + ", ".join(summary["notRun"]))
    safe(root / "regression_5bugs_report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(summary["status"], summary["counts"])
    return summary["exitCode"]


if __name__ == "__main__":
    raise SystemExit(main())
