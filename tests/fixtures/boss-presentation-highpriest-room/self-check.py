#!/usr/bin/env python3
"""#89 High Priest observer self-check (offline, stdlib only, Python 3.7+).

The native observer (tests/fixtures/boss-presentation-highpriest-room/
RealPlayBossPresentationHighPriest.cs) emits one machine row per sampled change:

    HPROW|<role>|<frame>|<kind>|<k=v;k=v;...>
    kind in {head, amulet, mergo, dark, death, replica}

This script (a) derives exactly one value per PREREG field (N1..N5) from such rows and
(b) runs synthetic phase cases plus negative controls, so nobody has to find out inside a
native window whether the observer is a stub. It never starts the game and never writes
product state.

Missing input is reported as "unobserved(phase-absent)" - never as 0 and never as
"unobserved(not-implemented)". Malformed input raises AnalyzerError (explicit failure).

Usage:
    python self-check.py --self-test            # synthetic cases + negative controls
    python self-check.py --rows <trace.log> --json
Exit codes: 0 = PASS, 1 = FAIL.
"""
import argparse
import json
import sys

ROW_PREFIX = "HPROW|"
KINDS = ("head", "amulet", "mergo", "dark", "death", "replica")
ABSENT = "unobserved(phase-absent)"

REQUIRED_KEYS = {
    "head": ("enabled", "sid", "clip", "ron"),
    "amulet": ("present", "sid", "clip", "ron"),
    "mergo": ("state",),
    "dark": ("dark", "amb", "pl", "pil", "rad", "int"),
    "death": ("isDead", "hzFrame"),
    "replica": ("seen", "headSid", "amuletSid", "dark"),
}
INT_KEYS = ("enabled", "dark", "sid", "ron", "present", "pil", "isDead", "hzFrame", "seen",
            "headSid", "amuletSid")
FLOAT_KEYS = ("amb", "pl", "rad", "int")


class AnalyzerError(Exception):
    def __init__(self, code, detail):
        Exception.__init__(self, code + ": " + detail)
        self.code = code
        self.detail = detail


def _require(condition, code, detail):
    if not condition:
        raise AnalyzerError(code, detail)


def parse_rows(lines):
    """lines -> [dict(role, frame, kind, values, raw)]"""
    rows = []
    last_frame = {}
    for index, line in enumerate(lines):
        text = line.strip()
        if not text.startswith(ROW_PREFIX):
            continue
        parts = text.split("|")
        _require(len(parts) == 5, "row-shape", "line=%d parts=%d" % (index + 1, len(parts)))
        role, frame_text, kind, payload = parts[1], parts[2], parts[3], parts[4]
        _require(role in ("A", "B"), "row-role", "line=%d role=%r" % (index + 1, role))
        _require(kind in KINDS, "row-kind", "line=%d kind=%r" % (index + 1, kind))
        try:
            frame = int(frame_text)
        except ValueError:
            raise AnalyzerError("row-frame", "line=%d frame=%r" % (index + 1, frame_text))
        _require(frame >= 0, "row-frame", "line=%d frame=%d" % (index + 1, frame))
        previous = last_frame.get(role)
        if previous is not None and frame < previous:
            raise AnalyzerError("row-order", "line=%d role=%s frame=%d < previous=%d"
                                % (index + 1, role, frame, previous))
        last_frame[role] = frame
        values = {}
        for token in payload.split(";"):
            if not token:
                continue
            _require("=" in token, "row-payload", "line=%d token=%r" % (index + 1, token))
            key, value = token.split("=", 1)
            _require(key not in values, "row-duplicate-key", "line=%d key=%r" % (index + 1, key))
            values[key] = value
        for key in REQUIRED_KEYS[kind]:
            _require(key in values, "row-missing-key", "line=%d kind=%s key=%s" % (index + 1, kind, key))
        for key in INT_KEYS:
            if key in values:
                try:
                    values[key] = int(values[key])
                except ValueError:
                    raise AnalyzerError("row-type", "line=%d kind=%s key=%s value=%r"
                                        % (index + 1, kind, key, values[key]))
        for key in FLOAT_KEYS:
            if key in values:
                try:
                    values[key] = float(values[key])
                except ValueError:
                    raise AnalyzerError("row-type", "line=%d kind=%s key=%s value=%r"
                                        % (index + 1, kind, key, values[key]))
                _require(values[key] == values[key], "row-type",
                         "line=%d kind=%s key=%s non-finite" % (index + 1, kind, key))
        rows.append({"role": role, "frame": frame, "kind": kind, "values": values, "raw": text})
    return rows


def _of(rows, role, kind):
    return [row for row in rows if row["role"] == role and row["kind"] == kind]


def _distinct(rows, key):
    seen = []
    for row in rows:
        value = row["values"].get(key)
        if value in (None, -1, "-"):
            continue
        if value not in seen:
            seen.append(value)
    return seen


def extract(rows):
    """rows -> OrderedDict(field -> value or ABSENT). One value per PREREG field."""
    head = _of(rows, "A", "head")
    amulet = _of(rows, "A", "amulet")
    mergo = _of(rows, "A", "mergo")
    dark = _of(rows, "A", "dark")
    death = _of(rows, "A", "death")
    replica = _of(rows, "B", "replica")
    result = {}

    if head:
        result["N1.head.present"] = True
        result["N1.head.spriteIds"] = _distinct(head, "sid")
        result["N1.head.clips"] = _distinct(head, "clip")
        hidden = [row["frame"] for row in head if row["values"]["enabled"] == 0]
        restored_after_hidden = any(
            head[index - 1]["values"]["enabled"] == 0 and head[index]["values"]["enabled"] == 1
            for index in range(1, len(head)))
        result["N2.head.hiddenFrames"] = hidden
        result["N2.head.recloakRestored"] = restored_after_hidden
    else:
        for name in ("N1.head.present", "N1.head.spriteIds", "N1.head.clips",
                     "N2.head.hiddenFrames", "N2.head.recloakRestored"):
            result[name] = ABSENT

    if amulet:
        result["N1.amulet.present"] = any(row["values"]["present"] == 1 for row in amulet)
        result["N1.amulet.spriteIds"] = _distinct(amulet, "sid")
        result["N1.amulet.clips"] = _distinct(amulet, "clip")
    else:
        for name in ("N1.amulet.present", "N1.amulet.spriteIds", "N1.amulet.clips"):
            result[name] = ABSENT

    if mergo:
        states = []
        for row in mergo:
            state = row["values"]["state"]
            if not states or states[-1] != state:
                states.append(state)
        result["N3.mergo.states"] = states
        result["N3.mergo.transitions"] = max(0, len(states) - 1)
    else:
        result["N3.mergo.states"] = ABSENT
        result["N3.mergo.transitions"] = ABSENT

    if dark:
        on_frame = None
        off_frame = None
        reenter_frame = None
        edges = 0
        previous = None
        ambient_min = None
        baseline = dark[0]["values"]["amb"]
        restored_frame = None
        for row in dark:
            value = row["values"]["dark"]
            if previous is not None and value != previous:
                edges += 1
                if value == 1:
                    if on_frame is None:
                        on_frame = row["frame"]
                    elif reenter_frame is None:
                        reenter_frame = row["frame"]
                elif on_frame is not None and off_frame is None:
                    off_frame = row["frame"]
            previous = value
            if value == 1:
                ambient_min = row["values"]["amb"] if ambient_min is None \
                    else min(ambient_min, row["values"]["amb"])
            elif on_frame is not None and restored_frame is None \
                    and abs(row["values"]["amb"] - baseline) <= 0.02:
                restored_frame = row["frame"]
        result["N3.dark.edges"] = edges
        result["N3.dark.onFrame"] = on_frame if on_frame is not None else ABSENT
        result["N3.dark.offFrame"] = off_frame if off_frame is not None else ABSENT
        result["N3.dark.reenterFrame"] = reenter_frame if reenter_frame is not None else ABSENT
        result["N3.dark.ambientMin"] = ambient_min if ambient_min is not None else ABSENT
        result["N5.ambient.restoredFrame"] = restored_frame if restored_frame is not None else ABSENT
    else:
        for name in ("N3.dark.edges", "N3.dark.onFrame", "N3.dark.offFrame",
                     "N3.dark.reenterFrame", "N3.dark.ambientMin", "N5.ambient.restoredFrame"):
            result[name] = ABSENT

    if death:
        frame = None
        for row in death:
            if row["values"]["isDead"] == 1:
                frame = row["values"]["hzFrame"] if row["values"]["hzFrame"] >= 0 else row["frame"]
                break
        result["N4.death.isDeadSeen"] = frame is not None
        result["N4.death.frame"] = frame if frame is not None else ABSENT
    else:
        result["N4.death.isDeadSeen"] = ABSENT
        result["N4.death.frame"] = ABSENT

    if replica:
        result["N5.replica.seen"] = any(row["values"]["seen"] == 1 for row in replica)
        dark_on = None
        dark_off = None
        for row in replica:
            if row["values"]["dark"] == 1 and dark_on is None:
                dark_on = row["frame"]
            if row["values"]["dark"] == 0 and dark_on is not None and dark_off is None:
                dark_off = row["frame"]
        result["N5.replica.darkOnFrame"] = dark_on if dark_on is not None else ABSENT
        result["N5.replica.darkOffFrame"] = dark_off if dark_off is not None else ABSENT
    else:
        for name in ("N5.replica.seen", "N5.replica.darkOnFrame", "N5.replica.darkOffFrame"):
            result[name] = ABSENT
    return result


def synthesize(phases=("head", "amulet", "mergo", "dark", "death", "replica")):
    """Build a synthetic row stream; omit the phases not requested."""
    rows = []
    if "head" in phases:
        rows += ["HPROW|A|100|head|enabled=1;sid=10;clip=priest_idle;ron=1",
                 "HPROW|A|120|head|enabled=0;sid=11;clip=gun_appear_intro;ron=1",
                 "HPROW|A|200|head|enabled=1;sid=12;clip=priest_idle;ron=1"]
    if "amulet" in phases:
        rows += ["HPROW|A|100|amulet|present=1;sid=20;clip=vfx_amulet_idle;ron=1",
                 "HPROW|A|140|amulet|present=1;sid=21;clip=vfx_amulet_pulse;ron=1"]
    if "mergo" in phases:
        rows += ["HPROW|A|300|mergo|state=Idle", "HPROW|A|320|mergo|state=OutAnim",
                 "HPROW|A|340|mergo|state=Fading", "HPROW|A|360|mergo|state=Firing",
                 "HPROW|A|420|mergo|state=Unfading", "HPROW|A|440|mergo|state=InAnim",
                 "HPROW|A|460|mergo|state=Idle"]
    if "dark" in phases:
        rows += ["HPROW|A|300|dark|dark=0;amb=0.400;pl=1.000;pil=0;rad=2.000;int=1.000",
                 "HPROW|A|340|dark|dark=1;amb=0.050;pl=0.200;pil=1;rad=3.000;int=2.000",
                 "HPROW|A|420|dark|dark=0;amb=0.400;pl=1.000;pil=0;rad=2.000;int=1.000",
                 "HPROW|A|440|dark|dark=1;amb=0.050;pl=0.200;pil=1;rad=3.000;int=2.000",
                 "HPROW|A|640|dark|dark=0;amb=0.400;pl=1.000;pil=0;rad=2.000;int=1.000"]
    if "death" in phases:
        rows += ["HPROW|A|630|death|isDead=0;hzFrame=-1", "HPROW|A|650|death|isDead=1;hzFrame=648"]
    if "replica" in phases:
        rows += ["HPROW|B|350|replica|seen=1;headSid=12;amuletSid=21;dark=1",
                 "HPROW|B|660|replica|seen=1;headSid=12;amuletSid=21;dark=0"]
    # the native observer emits rows as the frames advance; sort so the stream is monotonic per role
    return sorted(rows, key=lambda row: int(row.split("|")[2]))


def _run_negative(name, lines, expected_code):
    try:
        parse_rows(lines)
    except AnalyzerError as error:
        if error.code == expected_code:
            return None
        return "%s expected=%s actual=%s" % (name, expected_code, error.code)
    return "%s expected=%s actual=<no error>" % (name, expected_code)


def self_test():
    checked = 0
    failed = []
    full = extract(parse_rows(synthesize()))
    for field, value in full.items():
        checked += 1
        if value == ABSENT:
            failed.append("%s absent on the full synthetic stream" % field)
    expected_states = ["Idle", "OutAnim", "Fading", "Firing", "Unfading", "InAnim", "Idle"]
    checked += 1
    if full["N3.mergo.states"] != expected_states:
        failed.append("N3.mergo.states=%r" % (full["N3.mergo.states"],))
    checked += 1
    if full["N2.head.recloakRestored"] is not True:
        failed.append("N2.head.recloakRestored should be True after enabled=0 -> enabled=1")
    checked += 1
    if full["N3.dark.reenterFrame"] != 440:
        failed.append("N3.dark.reenterFrame=%r" % (full["N3.dark.reenterFrame"],))
    checked += 1
    if full["N4.death.frame"] != 648:
        failed.append("N4.death.frame=%r" % (full["N4.death.frame"],))
    checked += 1
    if full["N5.ambient.restoredFrame"] != 420:
        failed.append("N5.ambient.restoredFrame=%r" % (full["N5.ambient.restoredFrame"],))

    for phase, fields in (
            ("head", ("N1.head.present", "N1.head.spriteIds", "N1.head.clips",
                      "N2.head.hiddenFrames", "N2.head.recloakRestored")),
            ("amulet", ("N1.amulet.present", "N1.amulet.spriteIds", "N1.amulet.clips")),
            ("mergo", ("N3.mergo.states", "N3.mergo.transitions")),
            ("dark", ("N3.dark.edges", "N3.dark.onFrame", "N3.dark.offFrame",
                      "N3.dark.reenterFrame", "N3.dark.ambientMin", "N5.ambient.restoredFrame")),
            ("death", ("N4.death.isDeadSeen", "N4.death.frame")),
            ("replica", ("N5.replica.seen", "N5.replica.darkOnFrame", "N5.replica.darkOffFrame"))):
        phases = [name for name in ("head", "amulet", "mergo", "dark", "death", "replica") if name != phase]
        partial = extract(parse_rows(synthesize(phases)))
        for field in fields:
            checked += 1
            if partial[field] != ABSENT:
                failed.append("%s should be %s when phase %s is absent (got %r)"
                              % (field, ABSENT, phase, partial[field]))
        checked += 1
        leftovers = [name for name, value in partial.items()
                     if value == ABSENT and name not in fields]
        if leftovers:
            failed.append("phase %s absent but unrelated fields went absent: %r" % (phase, leftovers))

    good = synthesize()
    controls = (
        ("unknown-kind", good + ["HPROW|A|700|bogus|state=x"], "row-kind"),
        ("missing-key", good + ["HPROW|A|700|head|enabled=1;sid=3;clip=x"], "row-missing-key"),
        ("bad-number", good + ["HPROW|A|700|dark|dark=0;amb=NaNx;pl=1;pil=0;rad=1;int=1"], "row-type"),
        ("decreasing-frame", good + ["HPROW|A|10|mergo|state=Idle"], "row-order"),
        ("bad-role", good + ["HPROW|C|700|mergo|state=Idle"], "row-role"),
        ("duplicate-key", good + ["HPROW|A|700|mergo|state=Idle;state=Firing"], "row-duplicate-key"),
    )
    for name, lines, code in controls:
        checked += 1
        problem = _run_negative(name, lines, code)
        if problem:
            failed.append(problem)
    return checked, failed


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("--rows", default="")
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--self-test", action="store_true")
    options = parser.parse_args(argv)
    if options.self_test:
        try:
            checked, failed = self_test()
        except AnalyzerError as error:
            # A corrupted synthetic input must fail loudly with a stable code, never look like "no rows".
            payload = {"schema": 1, "mode": "self-test", "checked": 0,
                       "failed": [error.code, error.detail], "status": "FAIL"}
            print(json.dumps(payload) if options.json
                  else "SELF-CHECK checked=0 failed=%s status=FAIL" % json.dumps(payload["failed"]))
            return 1
        payload = {"schema": 1, "mode": "self-test", "checked": checked,
                   "failed": failed, "status": "PASS" if not failed else "FAIL"}
        print(json.dumps(payload) if options.json
              else "SELF-CHECK checked=%d failed=%s status=%s"
                   % (checked, json.dumps(failed), payload["status"]))
        return 0 if not failed else 1
    if not options.rows:
        parser.error("either --self-test or --rows is required")
    with open(options.rows, "r", encoding="utf-8", errors="replace") as handle:
        rows = parse_rows(handle.readlines())
    fields = extract(rows)
    print(json.dumps({"schema": 1, "rows": len(rows), "fields": fields}, indent=2, sort_keys=True))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
