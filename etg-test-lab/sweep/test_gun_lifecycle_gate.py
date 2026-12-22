"""Offline scorer controls and driver emission contract; not game captures."""
import json
from pathlib import Path
import re
import unittest
from gun_lifecycle_gate import score


def case(v="last_round", actor="host"):
    rows = [[], []]
    common = dict(run="test", caseId=v, operation=1, actor=actor, room="r1", variant=v,
                  epoch=3, slot=0 if actor == "host" else 2)
    def add(i, k, **kw):
        role = actor if not i else ("client" if actor == "host" else "host")
        rows[i].append(dict(common, role=role, seq=len(rows[i])+1, kind=k, **kw))
        if not i:
            rows[i][-1]["gun"] = -10
    if v == "last_round":
        add(0, "begin", mechanism="ArtfulDodgerGunController", controller=-1, backup=-11, backupResource=12, ammo=1)
        add(1, "begin")
        for k, d in (("birth", {"object": -9}), ("sent77", {"object": -9, "wire": 47}),
                     ("zero", {"ammo": 0}), ("removed", {"oldPresent": False}), ("equipped", {"current": -11}),
                     ("retired", {"object": -9}), ("reward", {"controller": -1})):
            add(0, k, **d)
        add(1, "draw77", wire=47, drawing=True)
        add(1, "equippedRemote", resource=12)
        add(1, "remoteRetired", wire=47)
        add(0, "end", oldPresent=False, sameRoom=True, current=-11, tailClosed=True,
            coverage="room inventory reward birth wire retire".split())
        add(1, "end", visible=False, tailClosed=True, coverage="draw equip retire".split())
    else:
        add(0, "begin", emitter=-11, heroSword=True, doesntBlank=True, fullHealth=v != "nonfull")
        add(1, "begin", remoteGun=-33, emitter=-22)
        for i, t in enumerate(("arc", "blocked", "offarc")):
            add(0, "target_" + t, target=101+i)
        add(0, "press", ms=1000)
        add(0, "slash", source="HandleSlash", ms=1010)
        add(0, "hit", target=101)
        add(0, "audio", emitter=-11, cue="Play_WPN_blasphemy_shot_01")
        add(1, "phase", remoteGun=-33, phase=7, entered=True)
        add(1, "animation", remoteGun=-33, playing=True, clip="wonderboy_fire")
        add(1, "vfx", remoteGun=-33, visible=True, effect="VFX_Blasphemy_Slash")
        add(1, "audio", remoteGun=-33, emitter=-22, cue="Play_WPN_blasphemy_shot_01")
        if v == "cooldown":
            add(0, "repress", ms=1050)
        if v == "switch":
            add(0, "switched", current=-11, resource=12)
            add(1, "equippedRemote", resource=12)
        add(0, "end", tailClosed=True, coverage="slash input geometry damage birth wire audio".split())
        add(1, "end", tailClosed=True, coverage="phase animation vfx audio birth wire".split())
    return rows


def get(rows, k):
    return next(r for r in rows if r["kind"] == k)


def insert(rows, k, **changes):
    rows.insert(-1, dict(rows[-2], kind=k, **changes))
    for i, r in enumerate(rows):
        r["seq"] = i+1


class Gate(unittest.TestCase):
    def check(self, rows, expected):
        state, why = score(*rows)
        self.assertEqual(state, expected, why)

    def test_both_actors_all_variants(self):
        for actor in ("client", "host"):
            for v in ("last_round", "full", "nonfull", "cooldown", "switch"):
                with self.subTest(actor=actor, v=v):
                    self.check(case(v, actor), "GREEN")

    def test_early_removal(self):
        x = case()
        x[0][3], x[0][4] = x[0][4], x[0][3]
        for i, r in enumerate(x[0]):
            r["seq"] = i+1
        self.check(x, "RED")

    def test_present_room_reward_retirement(self):
        for name in ("old", "room", "reward", "retirement"):
            x = case()
            if name == "old":
                x[0][-1]["oldPresent"] = True
            elif name == "room":
                insert(x[0], "room_left")
            elif name == "retirement":
                x[1][-1]["visible"] = True
            else:
                insert(x[0], "reward", controller=-1)
            self.check(x, "RED")

    def test_controller_missing(self):
        x = case()
        x[0][0]["kind"] = "prereq_missing"
        self.check(x, "PRECONDITION_MISSING")

    def test_wrong_wire_or_missing_probe(self):
        x = case()
        get(x[1], "draw77")["wire"] = 46
        self.check(x, "RED")
        x = case()
        x[1][-1]["coverage"] = []
        self.check(x, "UNPROVEN")

    def test_extra_shot_cooldown_hits(self):
        for kind, data in (("sent77", {}), ("birth", {}), ("slash", {"source": "HandleSlash"}),
                           ("hit", {"target": 101})):
            x = case("cooldown")
            insert(x[0], kind, **data)
            self.check(x, "RED")
        for bad in (102, 103):
            x = case("full")
            get(x[0], "hit")["target"] = bad
            self.check(x, "RED")

    def test_attack_alone(self):
        x = case("nonfull")
        get(x[0], "slash").update(kind="attack", success=True)
        self.check(x, "UNPROVEN")

    def test_repress_before_only_real_slash(self):
        x = case("cooldown")
        rows = x[0]
        # With no hit witness, the order assertion cannot piggyback on slash/hit ordering.
        rows.remove(get(rows, "hit"))
        slash = get(rows, "slash")
        rows.remove(slash)
        rows.insert(rows.index(get(rows, "repress")) + 1, slash)
        slash["ms"] = 1051
        for i, row in enumerate(rows, 1):
            row["seq"] = i
        self.check(x, "RED")

    def test_sent77_even_without_slash(self):
        x = case("nonfull")
        get(x[0], "slash").update(kind="attack", success=True)
        insert(x[0], "sent77", wire=47)
        self.check(x, "RED")

    def test_blocked_hit_even_without_audio(self):
        x = case("full")
        x[1].remove(get(x[1], "audio"))
        get(x[0], "hit")["target"] = get(x[0], "target_blocked")["target"]
        self.check(x, "RED")

    def test_old_instance_present_even_without_zero(self):
        x = case()
        x[0].remove(get(x[0], "zero"))
        get(x[0], "removed")["oldPresent"] = True
        self.check(x, "RED")

    def test_driver_emits_slash_time_at_native_callback(self):
        driver = (Path(__file__).resolve().parents[1] / "runner" / "GunLifecycleDriver.cs").read_text("utf-8-sig")
        callback = re.search(r"(?ms)^\s*static void LcSlashReturned\([^)]*\)\s*\{(.*?)^\s*\}", driver)
        self.assertIsNotNone(callback, "missing native slash callback")
        # Read the active emission's JSON fields and require a fresh Unity clock read in the call itself.
        literal = r'("(?:\\.|[^"\\])*")'
        clock = r'\(int\)\s*\(\s*Time\.time\s*\*\s*1000\s*\)'
        for code, sink, kind, extra in ((driver, "record", "press", {}),
                                        (callback[1], "lcNativeRecord", "slash", {"source": "HandleSlash"}),
                                        (driver, "record", "repress", {})):
            with self.subTest(kind=kind):
                pattern = rf'(?m)^[ \t]*{sink}\("{kind}",\s*{literal}\s*\+\s*{clock}\s*\);[ \t]*$'
                match = re.search(pattern, code)
                self.assertIsNotNone(match, "missing clock at " + kind + " emission")
                row = json.loads('{"kind":' + json.dumps(kind) + json.loads(match[1]) + '1234}')
                self.assertEqual(row, dict(kind=kind, ms=1234, **extra))

    def test_cooldown_uses_true_slash_time(self):
        for slash_ms, repress_ms, expected in ((1450, 1510, "GREEN"), (1450, 1949, "GREEN"),
                                              (1450, 1950, "RED"), (1050, 1050, "RED"),
                                              (999, 1050, "RED"), (None, 1050, "UNPROVEN")):
            with self.subTest(slash=slash_ms, repress=repress_ms):
                x = case("cooldown")
                if slash_ms is None:
                    del get(x[0], "slash")["ms"]
                else:
                    get(x[0], "slash")["ms"] = slash_ms
                get(x[0], "repress")["ms"] = repress_ms
                self.check(x, expected)

    def test_scope_before_observations(self):
        x = case("nonfull")
        insert(x[0], "sent77", wire=47)
        del get(x[0], "sent77")["slot"]
        self.check(x, "UNPROVEN")
        x = case("nonfull")
        get(x[0], "target_blocked")["target"] = get(x[0], "target_arc")["target"]
        self.check(x, "UNPROVEN")

    def test_attack_only_no_witnesses(self):
        x = case("nonfull")
        x[0] = [r for r in x[0] if r["kind"] in ("begin", "end", "press")]
        x[1] = [r for r in x[1] if r["kind"] in ("begin", "end")]
        insert(x[0], "attack", success=True)
        self.check(x, "UNPROVEN")

    def test_mixed_identity_and_emitter(self):
        x = case("switch")
        get(x[1], "audio")["emitter"] = -11
        self.check(x, "RED")
        x = case("switch")
        get(x[1], "phase")["operation"] += 1
        self.check(x, "RED")


if __name__ == "__main__":
    unittest.main(verbosity=2)
