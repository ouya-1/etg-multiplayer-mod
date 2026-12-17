#!/usr/bin/env python3
"""Strict one-duo analysis. Actual root motion is measured within an endpoint, never by matching clocks."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import analyze_pickup_sweep as pickup
from sweep_gates import safe

BATS = {"2feb50a6a40f4f50982e89fd276f6f15": "Bullat", "2d4f8b5404614e7d8b235006acde427a": "Shotgat",
        "b4666cb6ef4f4b038ba8924fd8adf38f": "Grenat", "7ec3e8146f634c559a7d58b19191cd43": "Spirat"}
NORMAL, HIDDEN = "01972dee89fc4404a5c408d50007dad5", "05cb719e0178478685dc610f8b3e8bfc"
ROLES = pickup.ROLES
PLAN = (["bat-" + guid for guid in BATS] + ["glaive-" + r for r in ROLES] + ["mask-" + r for r in ROLES])
STAGES = ("base", "wear", "walk", "roll", "restore")
KEYS = [67, 147]


def object_id(value):
    return pickup.integer(value, -(2**31), 2**31 - 1) and value != 0


def one(rows, name, issues):
    if len(rows) != 1:
        pickup.finding(issues, "RED" if rows else "YELLOW", f"{name}: expected 1, found {len(rows)}")
        return {}
    return rows[0]["payload"]


def split(role, rows, issues):
    """Enforce begin -> four pickup phases -> eight native trials -> end -> clean exit."""
    windows = defaultdict(lambda: defaultdict(list))
    begin = one([r for r in rows if r["type"] == "reg4_begin"], role + " begin", issues)
    end = one([r for r in rows if r["type"] == "reg4_end"], role + " end", issues)
    room, current, order, pickups = None, None, [], []
    started = finished = False
    for row in rows:
        event, p = row["type"], row["payload"]
        if event == "case_end":
            pickups.append(p.get("caseId"))
            if not started or order or finished:
                pickup.finding(issues, "RED", f"{role}: pickup outside suite or after native trials")
        if event == "driver_milestone" and p.get("stage") == "scenario_done" and not finished:
            pickup.finding(issues, "YELLOW", f"{role}: suite did not finish before driver exit")
        if not event.startswith("reg4_"):
            continue
        tag = p.get("tag")
        if event == "reg4_begin":
            room, started = row.get("room"), True
        if not started or finished or row.get("floor") != 1 or not room or row.get("room") != room:
            pickup.finding(issues, "RED", f"{role}: misplaced event seq={row['seq']}")
        if event == "reg4_begin":
            continue
        if event == "reg4_end":
            finished = True
            continue
        if event == "reg4_case_begin":
            if current is not None or tag not in PLAN:
                pickup.finding(issues, "RED", f"{role}: overlapping/unknown case {tag}")
                continue
            current = tag
            order.append(tag)
        kind = event.removeprefix("reg4_")
        if current and kind == "target" and tag == current + "-hidden":
            kind = "hidden"
        elif not current or tag != current:
            pickup.finding(issues, "RED", f"{role}: event outside {tag}")
            continue
        windows[current][kind].append(row)
        if event == "reg4_case_end":
            if p.get("clean") is not True:
                pickup.finding(issues, "RED", f"{role}: incomplete cleanup {tag}")
            current = None
    if pickups != [case[-1] for case in pickup.phases(KEYS)] or current or order != PLAN:
        pickup.finding(issues, "YELLOW", f"{role}: incomplete or unordered suite")
    return (begin, end, room), windows


def body(row):
    p = row["payload"]
    return (pickup.integer(row.get("frame"), 0) and object_id(p.get("body")) and object_id(p.get("animator"))
            and object_id(p.get("library")) and isinstance(p.get("clip"), str) and p["clip"]
            and pickup.integer(p.get("frames"), 1) and pickup.integer(p.get("currentFrame"), 0, p["frames"] - 1)
            and pickup.integer(p.get("spriteId"), 0) and p["spriteId"] == p.get("expectedId")
            and p.get("sameCollection") is True)


def progress(rows, stage, issues, label):
    # At least three consecutive Unity updates within one non-frozen multi-frame clip.
    # A clip swap, animator restart, child motion or counter-only advance is not proof.
    previous = run = prior_pose = None
    eligible = changes = 0
    witnesses = {}
    for row in rows:
        p = row["payload"]
        if not (body(row) and p["frames"] > 1 and pickup.number(p.get("fps")) and p["fps"] > .0001
                and p.get("playing") is True and p.get("paused") is False):
            previous = None
            continue
        clip = p["clip"].lower()
        if ((stage == "walk" and not any(x in clip for x in ("run", "walk", "move")))
                or (stage == "roll" and not any(x in clip for x in ("roll", "dodge")))):
            previous = None
            continue
        eligible += 1
        key = (p["body"], p["animator"], p["library"], clip, p["frames"])
        frame = row["frame"]
        if previous != (key, frame - 1):
            run = (frame, row["seq"], p["spriteId"])
            changes = 0
        elif p["currentFrame"] != prior_pose[0] and p["spriteId"] != prior_pose[1]:
            changes += 1
        previous = key, frame
        prior_pose = p["currentFrame"], p["spriteId"]
        if changes >= 2 and clip not in witnesses:
            witnesses[clip] = dict(startSeq=run[1], endSeq=row["seq"], startFrame=run[0],
                                   endFrame=frame, changes=changes, sprites=[run[2], p["spriteId"]])
    if not witnesses:
        pickup.finding(issues, "RED" if eligible >= 3 else "YELLOW",
                       f"{label}: no consecutive root frame + sprite advance ({eligible} eligible)")
    return witnesses


def target(pair, key, guid, issues):
    result = {}
    for role in ROLES:
        p = one(pair[role][key], f"{role} {key}", issues)
        result[role] = p
        if not p:
            continue
        visible = key == "target"
        if (p.get("guid") != guid or not pickup.integer(p.get("wire"), 0, 65535)
                or not object_id(p.get("object")) or p.get("active") is not visible
                or p.get("gone") is not (not visible)):
            pickup.finding(issues, "RED", f"{role}: invalid {key} binding/activation")
        if guid in (NORMAL, HIDDEN):
            if p.get("collidable") is not visible or (role == "host" and
                    (p.get("registered") is not visible or p.get("preloaded") is not (not visible))):
                pickup.finding(issues, "RED", f"{role}: incomplete normal vs native dormant fixture")
    if result["host"].get("wire") != result["client"].get("wire"):
        pickup.finding(issues, "RED", f"{key}: wire mismatch")
    return result


def bat(pair, guid, issues):
    bindings = target(pair, "target", guid, issues)
    witnesses = {}
    for role in ROLES:
        rows = pair[role]["body"]
        if any(r["payload"].get(k) != bindings[role].get(k) for r in rows for k in ("wire", "object")):
            pickup.finding(issues, "RED", f"{role}: wrong sampled bat")
        witnesses[role] = progress(rows, "bat", issues, role)
    if not witnesses["host"].keys() & witnesses["client"].keys():
        pickup.finding(issues, "YELLOW", "No common advancing host/client clip")
    return {"binding": bindings, "progress": witnesses}


def glaive(pair, actor, issues):
    normal, hidden = target(pair, "target", NORMAL, issues), target(pair, "hidden", HIDDEN, issues)
    for role in ROLES:
        if any(normal[role].get(k) == hidden[role].get(k) for k in ("wire", "object")):
            pickup.finding(issues, "RED", f"{role}: target identities overlap")
        if (role != actor and pair[role]["glaive"]) or (role != "host" and pair[role]["health"]):
            pickup.finding(issues, "RED", f"{role}: unexpected firing/authority")
    shot = one(pair[actor]["glaive"], actor + " throw", issues)
    health = one(pair["host"]["health"], "host target damage", issues)
    if shot:
        if not (shot.get("gunId") == 656 and object_id(shot.get("shotId"))
                and pickup.integer(shot.get("count"), 1, 1) and pickup.integer(shot.get("gathers"), 1)
                and pickup.integer(shot.get("moves"), 1) and shot.get("first") == normal[actor].get("object")
                and all(shot.get(key) is True for key in ("owned", "fixture", "hiddenNearer", "normalHit", "retired"))
                and all(pickup.integer(shot.get(key), 0, 0) for key in ("hiddenQueued", "unexpected"))
                and pickup.integer(shot.get("flightMs"), 1, 6000)):
            pickup.finding(issues, "RED", f"{actor}: invalid #656 selection, hit, or bounded retirement")
    if health and not (health.get("wire") == normal["host"].get("wire") and health.get("hiddenDormant") is True
                       and pickup.integer(health.get("damageEvents"), 1)
                       and all(pickup.number(health.get(k)) for k in ("before", "after"))
                       and 0 <= health["after"] < health["before"]):
        pickup.finding(issues, "RED", "Missing authoritative damage or hidden target became active")
    return {"normal": normal, "hidden": hidden, "shot": shot, "health": health}


def mask(pair, actor, slot, issues):
    peer = "client" if actor == "host" else "host"
    action = one(pair[actor]["mask"], actor + " #607", issues)
    if pair[peer]["mask"] or pair[actor]["body"]:
        pickup.finding(issues, "RED", "Mask action/ghost observed on wrong role")
    if action and not (action.get("pickupId") == 607 and action.get("slot") == slot and
                       all(action.get(k) is True for k in ("picked", "rolled", "dropped"))
                       and pickup.number(action.get("distance")) and action["distance"] >= 1.5):
        pickup.finding(issues, "RED", f"{actor}: #607 native pickup/walk/roll/drop incomplete")
    by_stage, order = defaultdict(list), []
    for row in pair[peer]["body"]:
        p = row["payload"]
        stage = p.get("stage")
        if stage not in STAGES or p.get("slot") != slot or not object_id(p.get("ghost")):
            pickup.finding(issues, "RED", f"{peer}: wrong remote ghost/phase")
            continue
        if not order or order[-1] != stage:
            order.append(stage)
        if body(row):
            by_stage[stage].append(row)
    if order != list(STAGES) or not all(by_stage[s] for s in STAGES):
        pickup.finding(issues, "YELLOW", f"{peer}: incomplete ordered ghost stages")
        return {"action": action}
    # Ignore transport lag at stage entry. The final sample must show the actual library.
    tails = {stage: by_stage[stage][-1]["payload"] for stage in STAGES}
    base = tails["base"]["library"]
    worn = tails["wear"]["library"]
    if base == worn or any(p.get("masked") is not (stage in ("wear", "walk", "roll"))
                            or p["library"] != (base if stage in ("base", "restore") else worn)
                            for stage, p in tails.items()):
        pickup.finding(issues, "RED", f"{peer}: #607 library swap/restoration not observed")
    proof = {"action": action, "libraries": [base, worn, tails["restore"]["library"]]}
    for stage in ("walk", "roll"):
        masked = [r for r in by_stage[stage] if r["payload"]["library"] == worn
                  and r["payload"].get("masked") is True]
        proof[stage] = progress(masked, stage, issues, peer + " " + stage)
    return proof


def analyze(run, raw, launcher_exit=None, input_issues=(), seed=None):
    keys = pickup.analyze(KEYS, run, raw, launcher_exit, input_issues)
    cases, issues = keys["cases"], keys["issues"]
    infos, windows = {}, {}
    for role in ROLES:
        rows = [r for r in raw.get(role, []) if isinstance(r, dict) and isinstance(r.get("payload"), dict)
                and isinstance(r.get("type"), str) and r.get("role") == role and type(r.get("seq")) is int]
        infos[role], windows[role] = split(role, rows, issues)
    start, end, room = infos["host"]
    slot = end.get("clientSlot")
    if (infos["host"] != infos["client"] or not room or not start.get("run") or not start.get("roomKey")
            or not pickup.integer(slot, 1, 254) or not isinstance(run, dict)
            or not pickup.integer(start.get("seed"), 1) or start["seed"] != run.get("seed")
            or (seed is not None and seed != run.get("seed")) or run.get("mode") not in ("headless", "desktop")):
        pickup.finding(issues, "YELLOW", "Missing or mismatched suite, room, role slot, seed or launch mode")
    for case in cases:
        if case["witness"].get("actorSlot") != (0 if case["phase"] == "host" else slot):
            pickup.finding(issues, "YELLOW", "Missing/mismatched pickup actor slot")
    for tag in PLAN:
        pair = {r: windows[r][tag] for r in ROLES}
        kind, name = tag.split("-", 1)
        errors = []
        if kind == "bat":
            witness = bat(pair, name, errors)
        elif kind == "glaive":
            witness = glaive(pair, name, errors)
        else:
            witness = mask(pair, name, 0 if name == "host" else slot, errors)
        cases.append(dict(caseId=tag, label=BATS.get(name, tag), status=pickup.level(errors),
                          issues=errors, witness=witness))
    for case in cases:
        case["status"] = max(case["status"], pickup.level(issues), key=pickup.LEVEL.get)
    counts = Counter(c["status"] for c in cases)
    status = max(counts, key=pickup.LEVEL.get)
    return dict(scenario="regression_4bugs", status=status, exitCode=pickup.EXIT[status],
                counts=dict(counts), issues=issues, cases=cases)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--run-dir", type=Path, required=True)
    ap.add_argument("--launcher-exit", type=int)
    ap.add_argument("--seed", type=int)
    args = ap.parse_args()
    root = args.run_dir.absolute()
    for path in reversed([root, *root.parents]):
        safe(path)
    run, raw, errors = pickup.read_inputs(root)
    summary = analyze(run, raw, args.launcher_exit, errors, args.seed)
    safe(root / "regression_4bugs_summary.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    lines = ["# 4-Bug: " + summary["status"], "",
             "Strict case/identity pairing. Frame progression is local, not cross-end frame alignment.",
             "Headless: root sprite and PostEvent evidence, not screen pixels or audibility.", ""]
    for issue in summary["issues"]:
        lines.append(f"- {issue['status']}: {issue['detail']}")
    for case in summary["cases"]:
        lines.append(f"- {case.get('label', case['caseId'])}: **{case['status']}**")
        lines.extend("  - " + x["detail"] for x in case["issues"])
    safe(root / "regression_4bugs_report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(summary["status"], summary["counts"])
    return summary["exitCode"]


if __name__ == "__main__":
    raise SystemExit(main())
