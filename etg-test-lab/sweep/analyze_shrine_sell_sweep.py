"""Cleanse/SellPit: GREEN=0, RED=1 observed violation, YELLOW=2 insufficient proof."""
import argparse
import json
from pathlib import Path
import stat

ROLES = ("host", "client")
CASES = ("shrine_case", "sellpit_case")
EXIT = {"GREEN": 0, "RED": 1, "YELLOW": 2}


def safe(p):
    if p.is_symlink() or (p.exists() and getattr(p.lstat(), "st_file_attributes", 0)
                          & stat.FILE_ATTRIBUTE_REPARSE_POINT):
        raise ValueError("Link/reparse point: " + str(p))
    return p


def strict(pairs):
    row = dict(pairs)
    if len(row) != len(pairs):
        raise ValueError("duplicate JSON keys")
    return row


def grade(issues):
    return "RED" if issues["RED"] else "YELLOW" if issues["YELLOW"] else "GREEN"


def analyze(run, logs, launcher_exit=None):
    global_issues = {"RED": [], "YELLOW": []}
    if run.get("scenario") != "shrine_sell_sweep" or launcher_exit not in (0, None) or run.get("runnerError"):
        global_issues["YELLOW"].append("Launcher/scenario not verified")
    residual = run.get("residualEtgCount")
    if type(residual) is not int or residual != 0:
        global_issues["RED" if type(residual) is int and residual > 0 else "YELLOW"].append("Residual EtG count not zero or unknown")
    windows = {c: {} for c in CASES}
    for role in ROLES:
        rec = (run.get("roles") or {}).get(role, {})
        if type(rec.get("exitCode")) is not int or rec["exitCode"] != 0:
            global_issues["YELLOW"].append(role + " exit not proven")
        seq = 0
        ready = done = False
        active = None
        for row in logs[role]:
            p, name = row["payload"], row["type"]
            if (type(row["seq"]) is not int or row["seq"] <= seq or row.get("role") != role
                    or not isinstance(p, dict) or not isinstance(name, str)):
                raise ValueError(role + " invalid role, sequence or payload")
            if row["seq"] != seq + 1 or name in ("probe_overflow", "probe_drop", "probe_warn"):
                global_issues["YELLOW"].append(role + " dropped evidence or probe warning")
            if name == "probe_hook_warn" and str(p.get("hook", "")).startswith(("sale", "shrine", "event_queue", "flush_error")):
                global_issues["YELLOW"].append(role + " missing probe hook")
            seq = row["seq"]
            if name == "shrine_sell_probe_ready":
                if ready:
                    global_issues["YELLOW"].append(role + " duplicate probe readiness")
                ready = p.get("ok", True) is True
            if name == "driver_milestone" and p.get("stage") == "scenario_done":
                if done or active or p.get("detail") != "shrine_sell_sweep":
                    global_issues["YELLOW"].append(role + " incorrect completion marker")
                done = True
            if name == "driver_milestone" and p.get("stage") in ("scenario_failed", "driver_error"):
                global_issues["YELLOW"].append(f"{role} driver failure seq={seq}")
            if name == "case_begin":
                case = p["caseId"]
                if case == "sellpit_case" and role not in windows["shrine_case"]:
                    global_issues["YELLOW"].append(role + " case order mismatch")
                if active or done or not ready or role in windows[case]:
                    global_issues["YELLOW"].append(f"{role} unready or overlapping case seq={seq}")
                active = case
                windows[active][role] = []
            if active:
                if name in ("unity_error", "bepinex_error"):
                    global_issues["YELLOW"].append(f"{role} runtime error seq={seq}")
                if p.get("caseId", active) != active:
                    raise ValueError(role + " case mismatch")
                windows[active][role].append((name, p, seq))
            if name == "case_end":
                if not active or p["caseId"] != active:
                    raise ValueError(role + " unmatched case_end")
                active = None
        if not ready or not done or active:  # all cases must close
            global_issues["YELLOW"].append(role + " probe readiness or completion missing")

    cases = []
    for case, roles in windows.items():
        issues = {"RED": [], "YELLOW": []}
        def events(role, name, **key):
            return [(seq, p) for n, p, seq in roles.get(role, []) if n == name and
                    all(type(p.get(k)) is type(v) and p[k] == v for k, v in key.items())]

        def rows(role, name, **key):
            return [p for _, p in events(role, name, **key)]

        def require(value, reason, violation=False):
            if not value:
                issues["RED" if violation else "YELLOW"].append(reason)

        def one(role, name):
            found = rows(role, name, caseId=case)
            require(len(found) == 1, role + " expected one " + name)
            return found[0] if found else {}

        def positive(x):
            return type(x) is int and x > 0

        def check(p, **expected):
            for k, value in expected.items():
                if type(p.get(k)) is not type(value) and not (type(value) is int and type(p.get(k)) is float):
                    require(False, "missing/invalid " + k)
                else:
                    require(p[k] == value, f"{k}: expected {value}, saw {p[k]}", True)

        for role in ROLES:
            end = one(role, "case_end")
            require(end.get("status") == "ok", role + " incomplete/error", end.get("status") == "error")
        if case == "shrine_case":
            result = one("client", "shrine_result")
            poor = one("client", "shrine_poor")
            check(poor, before=4, after=4, curseBefore=1, curseAfter=1, costCalls=0, requests=0, granted=False)
            key = {k: result.get(k) for k in ("shrineId", "slot", "binding", "txn")}
            require(all(map(positive, key.values())) and key["txn"] < 2**32 - 1 and key["slot"] < 255
                    and key["binding"] < 2**32 and key["shrineId"] < 2**31, "invalid transaction identity")
            check(result, repeatMode=2)
            if positive(key["txn"]):
                check(result, repeatTxn=key["txn"])
            require(rows("client", "shrine_ack_suppressed", **key), "no same-transaction terminal ACK delay witness")
            require(rows("host", "shrine_replay", direction="recv", mode=2, duplicate=True, **key),
                    "no host ledger replay witness")
            check(result, poorBefore=4, poorAfter=4, poorCurseBefore=1, poorCurseAfter=1,
                  paidBefore=5, paidAfter=0, paidCurseBefore=1, paidCurseAfter=0,
                  repeatAfter=0, repeatCurseAfter=0, costCalls=1, repeatTriggered=True)
            for role in ROLES:
                fixture = one(role, "shrine_fixture")
                check(fixture, **{k: v for k, v in key.items() if k != "txn" and positive(v)})
                incoming = role == "host"
                uses = events(role, "shrine_use", direction="recv" if incoming else "send", **key)
                states = events(role, "shrine_state", direction="send" if incoming else "recv", **key)
                initial = next((s for s, p in uses if p.get("mode") == 1), None)
                outcome = [s for s, p in uses if p.get("mode") == 2]
                require(initial and len(outcome) >= 2 and initial < outcome[0], role + " missing ordered 0x96 outcome retry")
                if len(outcome) >= 2 and initial:
                    require(any(initial < s < outcome[0] and p.get("verdict") == 3 for s, p in states)
                            and any(s > outcome[1] and p.get("verdict") == 0 for s, p in states),
                            role + " missing ordered reservation and terminal replay ACK")
                    if not incoming:
                        dropped = events(role, "shrine_ack_suppressed", direction="recv", verdict=0, **key)
                        require(len(dropped) == 1 and outcome[0] < dropped[0][0] < outcome[1],
                                "client does not prove one terminal grant suppressed before native retry")
                for u in rows(role, "shrine_use", direction="recv" if incoming else "send"):
                    if u.get("shrineId") == key["shrineId"] and u.get("slot") == key["slot"]:
                        require(u.get("txn") == key["txn"] and u.get("binding") == key["binding"],
                                role + " ambiguous transaction identity")
                require(len(states) >= 2, role + " missing reservation/terminal ACK")
        else:
            host, client = [one(r, "sale_result") for r in ROLES]
            host_receipts = rows("host", "sale_packet", message=0x56, direction="send")
            client_receipts = rows("client", "sale_packet", message=0x56, direction="recv")
            for receipt in host_receipts:
                drop_key = {k: receipt.get(k) for k in ("operation", "binding", "netId")}
                if not all(map(positive, drop_key.values())) or not any(
                        all(p.get(k) == v for k, v in drop_key.items()) for p in client_receipts):
                    continue
                if not rows("host", "sale_packet", message=0x5D, direction="send", **drop_key):
                    gates = rows("host", "sale_native_gate", **drop_key)
                    gate_labels = sorted({str(p.get("gate", "unknown")) for p in gates})
                    require(False, f"drop {drop_key} acknowledged by both roles but no 0x5D sale begin; "
                                   f"native gate={','.join(gate_labels) if gate_labels else 'unrecorded (trigger cause unknown)'}")
                    break
            for role in ROLES:
                for event in rows(role, "sale_timeout", caseId=case):
                    require(False, f"{role}: SellPit timed out at {event.get('phase')} "
                                   f"(operation={event.get('operation')}, netId={event.get('netId')}, "
                                   f"walletDelta={event.get('walletDelta')})")
            key = {k: host.get(k) for k in ("netId", "slot", "binding", "operation", "itemId", "expected")}
            require(all(map(positive, key.values())), "incomplete sale identity/value")
            check(client, **{k: v for k, v in key.items() if positive(v)})
            for role in ROLES:
                hand = one(role, "sale_handshake")
                check(hand, **{k: v for k, v in key.items() if positive(v)})
                result = events(role, "sale_result", caseId=case)
                ack = events(role, "sale_handshake", caseId=case)
                require(result and ack and result[0][0] < ack[0][0], role + " missing paired terminal handshake")
            expected = key["expected"]
            check(host, sales=1)
            coins = rows("host", "sale_coin")
            require(coins and all(positive(c.get("coinId")) and positive(c.get("value")) for c in coins),
                    "missing host coin evidence")
            values = {c.get("coinId"): c.get("value") for c in coins}
            require(len(values) == len(coins), "duplicate spawned coin", True)
            if positive(expected) and coins and all(map(positive, values.values())):
                check(host, spawnCalls=1, spawnAmount=expected)
                require(sum(values.values()) == expected, "spawn total mismatch", True)
            net, op, binding = key["netId"], key["operation"], key["binding"]
            def packets(role, msg, direction="recv", **fields):
                matches = rows(role, "sale_packet", message=msg, direction=direction, **fields)
                require(matches, f"{role} missing {direction} 0x{msg:02x} keyed packet")
                return matches
            identity = dict(netId=net, operation=op, binding=binding)
            packets("host", 0x50, netId=0, operation=op, binding=binding)
            receipts = packets("host", 0x64, kind=1, revision=1, **identity)
            removals = packets("host", 0x55, sold=True, **identity)
            for ack in receipts + removals:
                check(ack, accepted=True)
            by_revision = {}
            for role in ROLES:
                for credit in rows(role, "sale_credit"):
                    require(credit.get("coinId") in values, role + " unbound income")
            for role, data in zip(ROLES, [host, client]):
                direction = "send" if role == "host" else "recv"
                packets(role, 0x56, direction, **identity)
                sales = packets(role, 0x5D, direction, **identity)
                packets(role, 0x53, direction, sold=True, **identity)
                begin = events(role, "sale_packet", message=0x5D, direction=direction, revision=1, **identity)
                remove = events(role, "sale_packet", message=0x53, direction=direction, sold=True, **identity)
                require(begin and remove and begin[0][0] < remove[0][0], role + " missing ordered sale begin/removal")
                revs = {}
                for packet in sales:
                    rev, scale = packet.get("revision"), packet.get("scale")
                    valid = positive(rev) and type(scale) in (int, float) and 0 <= scale <= 1
                    require(valid, role + " invalid sale revision/scale")
                    if valid:
                        require(rev not in revs or revs[rev] == scale, role + " conflicting scale for revision", True)
                        revs[rev] = scale
                by_revision[role] = revs
                check(data, disappeared=True, sales=1 if role == "host" else 0)
                if type(data.get("before")) is int and positive(expected):
                    check(data, after=data["before"] + expected)
                else:
                    require(False, role + " missing wallet evidence")
                for coin, value in values.items():
                    credits = rows(role, "sale_credit", coinId=coin)
                    require(len(credits) == 1, role + " missing/duplicate credit", len(credits) > 1)
                    if credits and positive(value):
                        check(credits[0], delta=value)
            for rev, scale in by_revision["client"].items():
                require(rev in by_revision["host"], f"client revision {rev} lacks host publication")
                if rev in by_revision["host"]:
                    require(by_revision["host"][rev] == scale, f"host/client revision {rev} scale mismatch", True)
        cases.append(dict(caseId=case, status=grade(issues), key=key, issues=issues))
    levels = [grade(global_issues)] + [c["status"] for c in cases]
    status = max(levels, key=["GREEN", "YELLOW", "RED"].index)
    return dict(scenario="shrine_sell_sweep", status=status, issues=global_issues, cases=cases)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", type=Path, required=True)
    parser.add_argument("--launcher-exit", type=int)
    args = parser.parse_args()
    root = args.run_dir.absolute()
    for path in reversed([root, *root.parents]):
        safe(path)
    try:
        run = json.loads(safe(root / "run.json").read_text("utf-8-sig"), object_pairs_hook=strict)
        logs = {}
        for role in ROLES:
            with safe(root / (role + ".events.ndjson")).open(encoding="utf-8-sig") as f:
                logs[role] = [json.loads(line, object_pairs_hook=strict) for line in f]
        result = analyze(run, logs, args.launcher_exit)
    except (OSError, ValueError, TypeError, KeyError, AttributeError) as exc:
        result = dict(scenario="shrine_sell_sweep", status="YELLOW", issues={"YELLOW": [str(exc)]}, cases=[])
    lines = ["# Shrine / SellPit: " + result["status"],
             "GREEN: complete evidence. YELLOW: incomplete. RED: observed violation.",
             "Ordinary SellBegin ACK only; pit opening and audiovisual acceptance excluded."]
    for section in [result] + result["cases"]:
        if "caseId" in section:
            lines.append("\n## " + section["caseId"] + ": " + section["status"])
        for grade_name, details in section["issues"].items():
            lines.extend("- " + grade_name + ": " + d for d in details)
    safe(root / "shrine_sell_sweep_summary.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    safe(root / "shrine_sell_sweep_report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(lines[0])
    return EXIT[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
