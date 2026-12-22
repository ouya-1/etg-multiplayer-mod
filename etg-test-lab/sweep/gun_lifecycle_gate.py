"""Score one fenced operation from independent owner and observer journals.
Both endpoints must explicitly attest native hook coverage over the whole window.
A missing witness is not a failed mechanism; a contradictory witness is RED.
"""
import argparse
import json
from pathlib import Path

KEY = ("run", "caseId", "operation", "actor", "room", "variant", "epoch")
LEVEL = {"GREEN": 0, "UNPROVEN": 2, "PRECONDITION_MISSING": 3, "RED": 1}
VARIANTS = ("last_round", "full", "nonfull", "cooldown", "switch")


class Verdict(Exception):
    def __init__(self, status, detail):
        self.status, self.detail = status, detail


def need(ok, reason, status="UNPROVEN"):
    if not ok:
        raise Verdict(status, reason)


def field(row, key, typ):
    need(key in row and type(row[key]) is typ, "missing/invalid " + key)
    return row[key]


def eq(row, key, value):
    need(field(row, key, type(value)) == value, key + " disagrees", "RED")


def ident(row, key):
    i = field(row, key, int)
    need(i != 0, "unbound " + key)
    return i


def one(rows, kind):
    found = [r for r in rows if r["kind"] == kind]
    need(len(found) <= 1, "duplicate " + kind, "RED")
    need(found, "no " + kind)
    return found[0]


def ordered(*rs):
    need(all(a["seq"] < b["seq"] for a, b in zip(rs, rs[1:])), "invalid local event order", "RED")


class Observations:
    """After scoping the window, missing witnesses do not mask independent failures."""
    def __init__(self):
        self.missing = None

    def check(self, fn, *args):
        if any(x is None for x in args):
            return None  # A required dependency already recorded its missing evidence.
        try:
            return fn(*args)
        except Verdict as err:
            if err.status != "UNPROVEN":
                raise
            if self.missing is None:
                self.missing = err
            return None

    def order(self, *rows):
        ordered(*(r for r in rows if r is not None))


def score(owner, peer):
    try:
        need(bool(owner and peer), "both endpoint journals required")
        a = owner[0]
        actor = field(a, "actor", str)
        v = field(a, "variant", str)
        need(actor in ("host", "client") and v in VARIANTS, "unknown actor/variant")
        for k in ("run", "caseId", "room"):
            need(bool(field(a, k, str).strip()), "empty " + k)
        for k in ("operation", "epoch"):
            need(field(a, k, int) > 0, "invalid " + k)
        for rows, role in ((owner, actor), (peer, "client" if actor == "host" else "host")):
            for r in rows:
                for k in KEY:
                    eq(r, k, a[k])
                eq(r, "role", role)
                field(r, "seq", int)
                field(r, "kind", str)
            if any(r["kind"] == "prereq_missing" for r in rows):
                raise Verdict("PRECONDITION_MISSING", "fixture prerequisite absent")
            need(one(rows, "begin") is rows[0] and one(rows, "end") is rows[-1], "window not fenced")
            ordered(*rows)
        gun = ident(a, "gun")
        b = peer[0]
        # The observer uses the actor's session slot, not actor-side Unity instance IDs.
        slot = field(a, "slot", int)
        need(slot in ((0,) if actor == "host" else (1, 2, 3)), "invalid owner slot")
        for r in owner + peer:
            eq(r, "slot", slot)
        for r in owner:
            eq(r, "gun", gun)
        obs = Observations()
        check = obs.check
        if v == "last_round":
            ctrl, backup = ident(a, "controller"), ident(a, "backup")
            backup_type = ident(a, "backupResource")
            need(backup != gun, "no independent backup", "PRECONDITION_MISSING")
            eq(a, "mechanism", "ArtfulDodgerGunController")
            eq(a, "ammo", 1)
            need(not any(r["kind"] == "room_left" for r in owner), "left origin room", "RED")
            native, sent, zero, removed, equip, retired, reward = (
                check(one, owner, k) for k in ("birth", "sent77", "zero", "removed", "equipped", "retired", "reward"))
            obs.order(native, sent, retired)
            obs.order(native, zero, removed, equip)
            obs.order(removed, reward)
            obj, wire = check(ident, native, "object"), check(ident, sent, "wire")
            if wire is not None:
                check(need, wire > 0, "unbound wire")
                if wire < 0:
                    wire = None
            check(eq, sent, "object", obj)
            check(eq, zero, "ammo", 0)
            check(eq, removed, "oldPresent", False)
            check(eq, equip, "current", backup)
            check(eq, reward, "controller", ctrl)
            check(eq, retired, "object", obj)
            draw, re, tail = (check(one, peer, k) for k in ("draw77", "equippedRemote", "remoteRetired"))
            check(eq, draw, "wire", wire)
            check(eq, draw, "drawing", True)
            check(eq, re, "resource", backup_type)
            check(eq, tail, "wire", wire)
            obs.order(draw, tail)
            check(eq, owner[-1], "oldPresent", False)
            check(eq, owner[-1], "sameRoom", True)
            check(eq, owner[-1], "current", backup)
            check(eq, peer[-1], "visible", False)
            oc, pc = {"room", "inventory", "reward", "birth", "wire", "retire"}, {"draw", "equip", "retire"}
        else:
            eq(a, "heroSword", True)
            eq(a, "doesntBlank", True)
            eq(a, "fullHealth", v != "nonfull")
            for r in owner + peer:
                need(r["kind"] not in ("birth", "sent77", "draw77"), "unexpected new projectile/0x77", "RED")
            press, slash = (check(one, owner, k) for k in ("press", "slash"))
            obs.order(press, slash)
            check(eq, slash, "source", "HandleSlash")
            if v == "cooldown":
                re = check(one, owner, "repress")
                obs.order(press, slash, re)
                pms, sms, rms = (check(field, r, "ms", int) for r in (press, slash, re))
                if pms is not None and sms is not None:
                    need(pms <= sms, "slash timestamp precedes press", "RED")
                if sms is not None and rms is not None:
                    need(0 < rms - sms < 500, "repress outside slash cooldown", "RED")
            phase, anim, vfx, sound = (check(one, peer, k) for k in ("phase", "animation", "vfx", "audio"))
            check(eq, phase, "phase", 7)
            check(eq, phase, "entered", True)
            check(eq, anim, "playing", True)
            check(eq, anim, "clip", "wonderboy_fire")
            check(eq, vfx, "visible", True)
            check(eq, vfx, "effect", "VFX_Blasphemy_Slash")
            remote = check(ident, b, "remoteGun")
            for r in (phase, anim, vfx, sound):
                check(eq, r, "remoteGun", remote)
            local_sound = check(one, owner, "audio")
            for r, st in ((local_sound, a), (sound, b)):
                check(eq, r, "cue", "Play_WPN_blasphemy_shot_01")
                check(eq, r, "emitter", check(ident, st, "emitter"))
            ids = [check(ident, check(one, owner, "target_" + n), "target") for n in ("arc", "blocked", "offarc")]
            known = [i for i in ids if i is not None]
            unique = len(set(known)) == len(known)
            check(need, unique, "targets not independent")
            hits = [r for r in owner if r["kind"] == "hit"]
            need(len(hits) <= 1, "duplicate damage", "RED")
            for r in hits:
                target = check(ident, r, "target")
                if unique and target is not None:
                    need(target not in ids[1:] and (ids[0] is None or target == ids[0]),
                         "invalid damage geometry", "RED")
                obs.order(slash, r)
            if v == "switch":
                sw = check(one, owner, "switched")
                obs.order(slash, sw)
                current = check(ident, sw, "current")
                if current is not None:
                    need(current != gun, "gun never switched", "RED")
                check(eq, check(one, peer, "equippedRemote"), "resource", check(ident, sw, "resource"))
            oc, pc = {"slash", "input", "geometry", "damage", "birth", "wire", "audio"}, {"phase", "animation", "vfx", "audio", "birth", "wire"}
        for end, caps in ((owner[-1], oc), (peer[-1], pc)):
            hooks = check(field, end, "coverage", list)
            if hooks is not None:
                check(need, all(type(x) is str for x in hooks) and caps <= set(hooks), "incomplete observation hooks")
            check(eq, end, "tailClosed", True)
        if obs.missing is not None:
            raise obs.missing
        return "GREEN", "all required observations matched"
    except Verdict as e:
        return e.status, e.detail


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("host", type=Path)
    p.add_argument("client", type=Path)
    p.add_argument("--case", required=True)
    p.add_argument("--actor", required=True, choices=("host", "client"))
    a = p.parse_args()
    def read(path, role):
        rows = []
        for line in path.read_text(encoding="utf-8-sig").splitlines():
            x = json.loads(line)
            if type(x) is not dict:
                raise ValueError("not a journal object")
            if x.get("caseId") == a.case:
                if x.get("role") != role:
                    raise ValueError("wrong endpoint file")
                rows.append(x)
        return rows
    try:
        h, c = read(a.host, "host"), read(a.client, "client")
        status, detail = score(h, c) if a.actor == "host" else score(c, h)
    except (OSError, ValueError, TypeError) as e:
        status, detail = "UNPROVEN", str(e)
    print(json.dumps({"status": status, "detail": detail}))
    return LEVEL[status]


if __name__ == "__main__":
    raise SystemExit(main())
