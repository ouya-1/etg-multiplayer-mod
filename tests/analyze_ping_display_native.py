"""#361/#362: verify from native product logs that every end displays the host's published ping snapshot.

Usage: python -I tests/analyze_ping_display_native.py <run-dir> [--out result.json]

Reads each role's BepInEx/plugins/etgm_logs/etgm_pid*.log under <run-dir>/<role>/ and checks:
  * the host publishes a four-slot table repeatedly (PING-PUBLISH, one line per 5 s window);
  * every client receives the same tables in the same order (PING-RECV); a table lost on the wire is
    reported as a gap, never counted as a match;
  * every HUD-PING row (s0..s3, what the HUD actually drew) equals the latest snapshot that end held at
    that moment, or `--` when that snapshot is older than 15 s;
  * the clients' own non-host rows actually show numbers (a run of only `--` is not a pass).
Missing logs/lines are failures, not zero counts.
"""
import json
import re
import sys
from pathlib import Path

LINE = re.compile(r"^(\d\d):(\d\d):(\d\d)\.(\d+) (.*)$")
TABLE = re.compile(r"PING-(PUBLISH|RECV) table=(\S+)")
HUD = re.compile(r"HUD-PING role=(host|client) s0=(\S+) s1=(\S+) s2=(\S+) s3=(\S+)")
STALE_SECONDS = 15.0


def seconds(match):
    h, m, s, frac = match.group(1), match.group(2), match.group(3), match.group(4)
    return int(h) * 3600 + int(m) * 60 + int(s) + float("0." + frac)


def table_values(text):
    parts = text.split("/")
    if len(parts) != 4:
        raise ValueError("bad table " + text)
    return tuple(None if p == "--" else int(p) for p in parts)


def hud_values(groups):
    out = []
    for g in groups:
        out.append(None if g == "--" else int(g[:-2]) if g.endswith("ms") else int(g))
    return tuple(out)


def read_role(path):
    tables, huds = [], []
    for raw in path.read_text(encoding="utf-8", errors="replace").splitlines():
        m = LINE.match(raw)
        if not m:
            continue
        t, body = seconds(m), m.group(5)
        tm = TABLE.search(body)
        if tm:
            tables.append((t, tm.group(1), table_values(tm.group(2))))
            continue
        hm = HUD.search(body)
        if hm:
            huds.append((t, hm.group(1), hud_values(hm.groups()[1:])))
    return tables, huds


def main():
    run = Path(sys.argv[1])
    out = Path(sys.argv[sys.argv.index("--out") + 1]) if "--out" in sys.argv else run / "ping-display-analysis.json"
    checks = []

    def check(name, ok, evidence):
        checks.append({"name": name, "result": "passed" if ok else "failed", "evidence": evidence})

    roles = {}
    for role_dir in sorted(p for p in run.iterdir() if p.is_dir() and len(p.name) == 1 and p.name in "ABCD"):
        logs = sorted((role_dir / "BepInEx" / "plugins" / "etgm_logs").glob("etgm_pid*.log"))
        if len(logs) != 1:
            check("log-" + role_dir.name, False, "expected one product log, found %d" % len(logs))
            continue
        roles[role_dir.name] = read_role(logs[0])
    hosts = [r for r, (tables, huds) in roles.items() if any(k == "PUBLISH" for _, k, _ in tables)]
    check("single-host-publisher", len(hosts) == 1, "publishers=" + ",".join(hosts))
    if len(hosts) != 1:
        return finish(out, checks, roles)
    host = hosts[0]
    published = [(t, v) for t, k, v in roles[host][0] if k == "PUBLISH"]
    span = published[-1][0] - published[0][0] if published else 0.0
    check("host-publishes-repeatedly", len(published) >= 6 and span >= 25.0,
          "publishes=%d span=%.1fs" % (len(published), span))
    sequence = [v for _, v in published]
    for role, (tables, huds) in sorted(roles.items()):
        if role == host:
            continue
        received, duplicates, previous = [], 0, None
        for t, k, v in tables:
            if k != "RECV":
                continue
            # The emulated link duplicates datagrams (Weak80: 1 %): the same flagged heartbeat delivered
            # twice within a second carries the same four values and changes nothing on screen.
            if previous is not None and previous[1] == v and t - previous[0] < 1.0:
                duplicates += 1
                continue
            received.append(v)
            previous = (t, v)
        # Order-preserving subsequence: each received table must be the next matching published one.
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
                  len(received), matched, len(sequence), len(sequence) - len(received), duplicates))
    shown_numbers = {}
    for role, (tables, huds) in sorted(roles.items()):
        kind = "PUBLISH" if role == host else "RECV"
        snapshots = [(t, v) for t, k, v in tables if k == kind]
        bad, rows, numbers = [], 0, 0
        for t, _, shown in huds:
            rows += 1
            latest = None
            for st, sv in snapshots:
                if st <= t:
                    latest = (st, sv)
            if latest is None or t - latest[0] > STALE_SECONDS:
                expected = (None, None, None, None)
            else:
                expected = latest[1]
            if shown != expected:
                bad.append("%.3f shown=%s expected=%s" % (t, shown, expected))
            numbers += sum(1 for v in shown[1:] if v is not None)
        shown_numbers[role] = numbers
        check("hud-%s-shows-its-snapshot" % role, rows >= 3 and not bad,
              "rows=%d mismatches=%d %s" % (rows, len(bad), "; ".join(bad[:3])))
    check("non-host-rows-show-real-values", all(n > 0 for n in shown_numbers.values()),
          "numericCells=" + json.dumps(shown_numbers, sort_keys=True))
    return finish(out, checks, roles)


def finish(out, checks, roles):
    failed = [c for c in checks if c["result"] != "passed"]
    record = {"schema": 1, "verdict": "PASS" if not failed else "FAIL", "checks": checks,
              "roles": {r: {"tables": len(v[0]), "hudRows": len(v[1])} for r, v in roles.items()},
              "boundary": "same-machine loopback UDP; HUD rows are the product's own bounded HUD-PING log"}
    out.write_text(json.dumps(record, ensure_ascii=False, indent=1), encoding="utf-8")
    for c in checks:
        print(c["result"].upper(), c["name"], c["evidence"])
    print("PING-DISPLAY-NATIVE", record["verdict"], "checks=%d failed=%d" % (len(checks), len(failed)))
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(main())
