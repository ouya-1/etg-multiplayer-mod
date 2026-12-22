"""Independent non-tk2d presentation contract; no gun-ID or renderer-name exceptions.

grade(rows) consumes *closed per-borrow observation windows*, one per side. actor,
op, prefab (actual emitted template), borrowGen are the shared evidence key, not
process-local object/playing IDs. Absence is evidence only in a complete window.
Effects are observations, not asset declarations: name/frame/root for animation,
root occurrence for flashes/conditional VFX. Each muzzle birth has a shared cause
within this window and a role-local Unity root; repeated census rows are not births.
An unbound empty muzzle needs complete independent lease samples, not census defaults.
audio entries bind start and terminal callback by local emitter/switch/playingId.
"""
from collections import Counter, defaultdict

KEY = ("actor", "op", "prefab", "borrowGen")
CHANNELS = ("muzzle", "animation", "hit", "death")
GEOMETRY = ("meshVertices", "linePoints", "trailPoints", "drawnParticles")


def token(x):
    return type(x) is str and bool(x.strip())


def pos(x):
    return type(x) is int and x > 0


def count(x):
    return type(x) is int and x >= 0


def unity_id(x):
    return type(x) is int and -(1 << 31) <= x < (1 << 31) and x != 0


def proved_no_muzzle(window, row):
    # Samples are GunNoSpriteWitness.Capture rows for this side's slot across
    # the closed interval. A final empty snapshot alone cannot close that interval.
    evidence = window.get("leaseWindow")
    if not isinstance(evidence, dict) or evidence.get("complete") is not True:
        return False
    samples = evidence.get("samples")
    if not isinstance(samples, list) or not samples or not count(row.get("slot")):
        return False
    for s in samples:
        if (not isinstance(s, dict) or s.get("leaseRead") is not True
                or not count(s.get("slot")) or s["slot"] != row["slot"]
                or not pos(s.get("operationId")) or s["operationId"] != row["op"]
                or s.get("actualPrefab") != row["prefab"]):
            return False
        if s.get("leasePresent") is False:
            if s.get("leaseClaims") is not None or s.get("roots") is not None:
                return False
        elif s.get("leasePresent") is True:
            if (not pos(s.get("leaseOperation")) or s["leaseOperation"] != row["op"]
                    or not count(s.get("leaseClaims")) or s["leaseClaims"] != 0
                    or s.get("roots") != []):
                return False
        else:
            return False
    return True


def grade(rows):
    groups, issues = defaultdict(dict), []

    def mark(severity, key, reason):
        issues.append({"status": severity, "key": key, "reason": reason})

    if not isinstance(rows, (tuple, list)) or not rows:
        mark("UNPROVEN", None, "no observation windows")
        rows = []
    for r in rows:
        if not isinstance(r, dict):
            mark("UNPROVEN", None, "malformed row")
            continue
        k = tuple(r.get(f) for f in KEY)
        side = r.get("side")
        if (not token(k[0]) or not pos(k[1]) or k[1] > 65535
                or not token(k[2]) or not pos(k[3])
                or type(r.get("viewBound")) is not bool
                or side not in ("source", "peer")):
            mark("UNPROVEN", None, "incomplete identity")
        elif side in groups[k]:
            mark("UNPROVEN", k, "ambiguous duplicate window")
        else:
            groups[k][side] = r

    for k, pair in groups.items():
        def red(msg):
            mark("RED", k, msg)

        def unknown(msg):
            mark("UNPROVEN", k, msg)

        def bag(window, channel):
            obj = window.get(channel)
            if not isinstance(obj, dict) or not isinstance(obj.get("events"), list):
                unknown(channel + ": missing events")
                return None
            complete = obj.get("complete") is True
            if not complete:
                unknown(channel + ": open observation window")
            if channel in ("muzzle", "hit", "death"):
                residue = obj.get("settledRoots")
                if not count(residue):
                    unknown(channel + ": missing post-settle root census")
                elif residue:
                    red(channel + ": residual root after settle")
            if (channel == "muzzle" and not window["viewBound"] and not obj["events"]
                    and not proved_no_muzzle(obj, window)):
                unknown("muzzle: unbound empty window has no independent zero lease proof")
                return None
            keys, voices = [], {}
            by_cause, by_root = {}, {}
            missing_cause = False
            for ev in obj["events"]:
                if not isinstance(ev, dict):
                    unknown(channel + ": malformed event")
                    return None
                if channel == "audio":
                    action, name, emitter, switch, pid = (ev.get(f) for f in
                        ("action", "name", "emitter", "switch", "playingId"))
                    if not all(token(x) for x in (name, emitter, switch)) or not pos(pid):
                        unknown("audio: unbound identity")
                        return None
                    if action == "start":
                        if pid in voices:
                            red("audio: duplicate playingId")
                        voices[pid] = (name, emitter, switch)
                        keys.append(voices[pid])
                    elif action == "end":
                        if voices.pop(pid, None) != (name, emitter, switch):
                            unknown("audio: unmatched terminal")
                            return None
                    else:
                        unknown("audio: malformed action")
                        return None
                else:
                    name, root = ev.get("name"), ev.get("root")
                    if not token(name) or not unity_id(root):
                        unknown(channel + ": unbound effect")
                        return None
                    if channel == "animation":
                        if not count(ev.get("frame")):
                            unknown("animation: missing held frame")
                            return None
                        keys.append((name, ev["frame"]))
                    elif channel == "muzzle":
                        cause = ev.get("cause")
                        local_name, local_cause = by_root.get(root, (name, None))
                        if not token(cause):
                            unknown("muzzle: missing shared causal birth identity")
                            missing_cause = True
                            cause = None
                        if (local_name != name
                                or cause and local_cause and local_cause != cause
                                or cause in by_cause and by_cause[cause] != (name, root)):
                            red("muzzle: conflicting causal birth and local root identities")
                            return None
                        by_root[root] = (name, local_cause or cause)
                        if cause is not None:
                            by_cause[cause] = (name, root)
                    else:
                        keys.append(name)
            if voices and complete:
                red("audio: residual playingId")
            if not complete:
                return None
            if channel == "muzzle":
                census = Counter(name for name, _ in by_root.values())
                causes = None if missing_cause else {c: v[0] for c, v in by_cause.items()}
                return census, causes
            # Preserve animation frame order.
            return tuple(keys) if channel == "animation" else Counter(keys)

        def body(r):
            obj = r.get("body")
            if not isinstance(obj, dict) or obj.get("complete") is not True:
                unknown("incomplete body observation")
                return None
            for f in ("born", "ended", "settledLive", "peakCopies") + GEOMETRY:
                if not count(obj.get(f)):
                    unknown("body: missing " + f)
                    return None
            for f in ("tk2d", "drawing", "whiteShell"):
                if type(obj.get(f)) is not bool:
                    unknown("body: missing " + f)
                    return None
            if obj["whiteShell"] and obj["drawing"]:
                red("visible anonymous white shell")
            if obj["born"] > 1 or obj["peakCopies"] > 1:
                red("duplicate borrow or drawing")
            if obj["settledLive"] or obj["born"] != obj["ended"]:
                red("residual or incomplete lifecycle in closed window")
            # Presence of an empty renderer is not geometry. Inputs are drawn
            # mesh vertices / line & trail points / emitted, drawn particles.
            modes = tuple(f for f, minimum in zip(GEOMETRY, (3, 2, 2, 1))
                          if obj[f] >= minimum)
            if not obj["drawing"] and (modes or obj["peakCopies"]):
                red("body draw census contradicts hidden state")
            if obj["drawing"] and obj["peakCopies"] == 0:
                unknown("drawing without identified copy")
            if obj["drawing"] and not (modes or obj["tk2d"]):
                red("drawn shell without native geometry")
            return obj, modes if obj["drawing"] else ()

        if set(pair) != {"source", "peer"}:
            unknown("missing matching source/peer identity")
            continue
        src, peer = pair["source"], pair["peer"]
        sb, pb = body(src), body(peer)
        if sb and pb:
            if sb[0]["born"] == 0:
                unknown("no source birth")
            elif pb[0]["born"] != sb[0]["born"]:
                red("missing peer lifecycle")
            if (sb[0]["drawing"], sb[1]) != (pb[0]["drawing"], pb[1]):
                red("flight geometry mismatch")
            if sb[0]["tk2d"]:
                unknown("not a non-tk2d source")
            if pb[0]["tk2d"] and pb[0]["drawing"] and not sb[0]["tk2d"]:
                red("unexpected peer sprite")
        for channel in CHANNELS + ("audio",):
            left, right = bag(src, channel), bag(peer, channel)
            if left is None or right is None:
                continue
            if channel == "muzzle":
                # Different local root counts disprove a bijection even without cause labels.
                mismatch = (left[0] != right[0] or left[1] is not None
                            and right[1] is not None and left[1] != right[1])
            else:
                mismatch = left != right
            if mismatch:
                red(channel + ": missing, duplicate or mismatched peer event")
    status = ("RED" if any(i["status"] == "RED" for i in issues)
              else "UNPROVEN" if issues else "GREEN")
    return {"status": status, "issues": issues, "groups": len(groups)}
