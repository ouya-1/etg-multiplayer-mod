"""#361/#362: check same-source ping snapshot consistency in product logs.

Usage:
  python -I tests/analyze_ping_display_native.py <run-dir> --slots A=0 B=1 [--out result.json]
  python -I tests/analyze_ping_display_native.py <run-dir> --slots A=0 B=1 C=2 D=3

--slots is required: declare every expected role (A-D) and its unique slot (0-3).
There must be 2-4 ends and exactly one host at slot 0; role names do not imply slots.
Each role needs one BepInEx/plugins/etgm_logs/etgm_pid*.log under <run-dir>/<role>/.
The host must publish at least six tables over 25 s. Each client must receive at
least six tables in publication order; missing tables are reported as gaps.

HUD-PING needs the existing role/s0/s1/s2/s3 prefix and new decimal metadata, e.g.
  HUD-PING role=client s0=-- s1=60ms s2=-- s3=-- visible=3 own=1
visible is a bitmask (1 << slot), and own must equal the declared slot. Only
visible rows are compared with that end's latest table, or -- after 15 s. Hidden
rows may be -- while the table still contains a departed player's number. Every
end must log its own visible row; each client must show its own numeric value at
least once. The host's own slot normally remains --. Old logs without visible/own
FAIL for missing evidence; their values cannot establish row visibility.

For each end, HUD samples must cover its local first-to-last table interval,
including the middle, with at most 6 s at either edge or between samples. This is
the product's 5 s logging cadence plus 1 s scheduling allowance, fixed before
analysis. Samples outside that interval still undergo value/metadata checks,
including 15 s expiry; no extra 15 s recording tail is required. No cross-end
time-window pairing is performed. Sequence matching uses values, not packet IDs.
PASS establishes log consistency only, not actual pixels, line RTT accuracy,
transport type, or deployment topology.
"""
import argparse
import json
import re
import sys
from pathlib import Path

LINE = re.compile(r"^(\d\d):(\d\d):(\d\d)\.(\d+) (.*)$")
TABLE = re.compile(r"PING-(PUBLISH|RECV) table=(\S+)")
HUD = re.compile(r"HUD-PING role=(host|client) s0=(\S+) s1=(\S+) s2=(\S+) s3=(\S+)")
STALE_SECONDS = 15.0
HUD_COVERAGE_SECONDS = 6.0


def seconds(match):
    hour, minute, second, fraction = match.group(1), match.group(2), match.group(3), match.group(4)
    return int(hour) * 3600 + int(minute) * 60 + int(second) + float("0." + fraction)


def table_values(text):
    parts = text.split("/")
    if len(parts) != 4:
        raise ValueError("bad table " + text)
    return tuple(None if part == "--" else int(part) for part in parts)


def hud_values(groups):
    out = []
    for value in groups:
        out.append(None if value == "--" else int(value[:-2]) if value.endswith("ms") else int(value))
    return tuple(out)


def read_role(path):
    tables, huds = [], []
    for raw in path.read_text(encoding="utf-8", errors="replace").splitlines():
        line = LINE.match(raw)
        if not line:
            continue
        timestamp, body = seconds(line), line.group(5)
        table = TABLE.search(body)
        if table:
            tables.append((timestamp, table.group(1), table_values(table.group(2))))
            continue
        hud = HUD.search(body)
        if hud:
            suffix = body[hud.end():]
            visible = re.search(r"\bvisible=(\d+)(?=\s|$)", suffix)
            own = re.search(r"\bown=(\d+)(?=\s|$)", suffix)
            huds.append((timestamp, hud.group(1), hud_values(hud.groups()[1:]),
                         int(visible.group(1)) if visible else None,
                         int(own.group(1)) if own else None))
    return tables, huds


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", type=Path)
    parser.add_argument("--slots", nargs="+", required=True, metavar="ROLE=SLOT")
    parser.add_argument("--out", type=Path)
    args = parser.parse_args(argv)
    slots = {}
    for assignment in args.slots:
        if not re.fullmatch(r"[ABCD]=[0-3]", assignment):
            parser.error("each --slots entry must be ROLE=SLOT, with role A-D and slot 0-3")
        role, slot_text = assignment.split("=")
        slot = int(slot_text)
        if role in slots or slot in slots.values():
            parser.error("--slots must contain unique roles and unique slots")
        slots[role] = slot
    if not 2 <= len(slots) <= 4 or 0 not in slots.values():
        parser.error("--slots requires 2-4 ends including exactly one host at slot 0")
    run = args.run
    out = args.out or run / "ping-display-analysis.json"
    checks = []

    def check(name, ok, evidence):
        checks.append({"name": name, "result": "passed" if ok else "failed", "evidence": evidence})

    roles = {}
    found_roles = {path.name for path in run.iterdir() if path.is_dir() and path.name in ("A", "B", "C", "D")}
    check("expected-roles", found_roles == set(slots),
          "expected=%s found=%s" % (",".join(sorted(slots)), ",".join(sorted(found_roles))))
    for role in sorted(slots):
        role_dir = run / role
        logs = sorted((role_dir / "BepInEx" / "plugins" / "etgm_logs").glob("etgm_pid*.log"))
        if len(logs) != 1:
            check("log-" + role, False, "expected one product log, found %d" % len(logs))
            continue
        roles[role] = read_role(logs[0])
    hosts = [role for role, (tables, huds) in roles.items() if any(kind == "PUBLISH" for _, kind, _ in tables)]
    host_matches = len(hosts) == 1 and slots[hosts[0]] == 0
    check("single-host-publisher", host_matches, "publishers=" + ",".join(hosts))
    if not host_matches:
        return finish(out, checks, roles, slots)
    host = hosts[0]
    published = [(timestamp, values) for timestamp, kind, values in roles[host][0] if kind == "PUBLISH"]
    span = published[-1][0] - published[0][0] if published else 0.0
    check("host-publishes-repeatedly", len(published) >= 6 and span >= 25.0,
          "publishes=%d span=%.1fs" % (len(published), span))
    sequence = [values for _, values in published]
    for role, (tables, huds) in sorted(roles.items()):
        expected_kind = "PUBLISH" if role == host else "RECV"
        check("table-%s-role" % role, bool(tables) and all(kind == expected_kind for _, kind, _ in tables),
              "slot=%d expected=%s" % (slots[role], expected_kind))
        if role == host:
            continue
        received, duplicates, previous = [], 0, None
        for timestamp, kind, values in tables:
            if kind != "RECV":
                continue
            if previous is not None and previous[1] == values and timestamp - previous[0] < 1.0:
                duplicates += 1
                continue
            received.append(values)
            previous = (timestamp, values)
        cursor, matched = 0, 0
        for value in received:
            while cursor < len(sequence) and sequence[cursor] != value:
                cursor += 1
            if cursor == len(sequence):
                break
            matched += 1
            cursor += 1
        check("client-%s-receives-the-published-sequence" % role, matched == len(received) and len(received) >= 6,
              "received=%d matchedInOrder=%d publishedTotal=%d notReceived=%d duplicateDeliveries=%d" % (
                  len(received), matched, len(sequence), len(sequence) - matched, duplicates))
    shown_numbers = {}
    for role, (tables, huds) in sorted(roles.items()):
        kind = "PUBLISH" if role == host else "RECV"
        snapshots = [(timestamp, values) for timestamp, table_kind, values in tables if table_kind == kind]
        expected_role = "host" if slots[role] == 0 else "client"
        check("hud-%s-role" % role, bool(huds) and all(hud_role == expected_role for _, hud_role, *_ in huds),
              "slot=%d expected=%s" % (slots[role], expected_role))
        coverage_times = [timestamp for timestamp, *_ in huds
                          if snapshots and snapshots[0][0] <= timestamp <= snapshots[-1][0]]
        max_gap = None
        if snapshots:
            edges = [snapshots[0][0]] + coverage_times + [snapshots[-1][0]]
            max_gap = max(end - start for start, end in zip(edges, edges[1:]))
        check("hud-%s-covers-table-stream" % role,
              len(coverage_times) >= 3 and max_gap is not None and max_gap <= HUD_COVERAGE_SECONDS,
              "samplesInStream=%d maxGapSeconds=%s limit=6s (5s cadence + 1s scheduling allowance)" % (
                  len(coverage_times), "%.3f" % max_gap if max_gap is not None else "missing"))
        bad, metadata_bad, own_hidden, numbers = [], [], [], 0
        for timestamp, _, shown, visible, own in huds:
            if visible is None or own is None or not 0 <= visible < 16 or own != slots[role]:
                metadata_bad.append("%.3f visible=%s own=%s expectedOwn=%d" % (timestamp, visible, own, slots[role]))
                continue
            if not visible & (1 << own):
                own_hidden.append("%.3f" % timestamp)
            latest = None
            for snapshot_time, snapshot_values in snapshots:
                if snapshot_time <= timestamp:
                    latest = (snapshot_time, snapshot_values)
            if latest is None or timestamp - latest[0] > STALE_SECONDS:
                expected = (None, None, None, None)
            else:
                expected = latest[1]
            if any(shown[slot] != expected[slot] for slot in range(4) if visible & (1 << slot)):
                bad.append("%.3f visible=%d shown=%s expected=%s" % (timestamp, visible, shown, expected))
            if visible & (1 << own) and shown[own] is not None and shown[own] == expected[own]:
                numbers += 1
        shown_numbers[role] = numbers
        check("hud-%s-visibility-metadata" % role, bool(huds) and not metadata_bad,
              "missingOrInvalid=%d; visible/own required; %s" % (len(metadata_bad), "; ".join(metadata_bad[:3])))
        check("hud-%s-own-row-visible" % role, bool(huds) and not metadata_bad and not own_hidden,
              "hiddenOwnRows=%d %s" % (len(own_hidden), "; ".join(own_hidden[:3])))
        check("hud-%s-shows-its-snapshot" % role, len(huds) >= 3 and not metadata_bad and not bad,
              "rows=%d mismatches=%d %s" % (len(huds), len(bad), "; ".join(bad[:3])))
    check("clients-show-own-numeric-values",
          all(shown_numbers.get(role, 0) > 0 for role, slot in slots.items() if slot != 0),
          "ownNumericSamples=" + json.dumps(shown_numbers, sort_keys=True))
    return finish(out, checks, roles, slots)


def finish(out, checks, roles, slots):
    failed = [check for check in checks if check["result"] != "passed"]
    record = {"schema": 2, "verdict": "PASS" if not failed else "FAIL", "checks": checks,
              "expectedSlots": slots,
              "roles": {role: {"slot": slots[role], "tables": len(values[0]), "hudRows": len(values[1])}
                        for role, values in roles.items()},
              "boundary": "Same-source product log consistency only; visible/own are logged metadata, not pixel evidence. "
                          "No independent line RTT accuracy, transport or topology verification; "
                          "no cross-end time-window pairing. Value sequences do not identify individual packets."}
    out.write_text(json.dumps(record, ensure_ascii=False, indent=1), encoding="utf-8")
    for check in checks:
        print(check["result"].upper(), check["name"], check["evidence"])
    print("PING-DISPLAY-NATIVE", record["verdict"], "checks=%d failed=%d" % (len(checks), len(failed)))
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(main())
