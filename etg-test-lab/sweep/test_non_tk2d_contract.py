"""Synthetic closed-window controls; never starts the engine, receiver or audio."""
import copy
import unittest

from non_tk2d_contract import grade


def complete(events):
    return {"complete": True, "events": events, "settledRoots": 0}


def lease_window(row, present=False):
    # Field names, nulls and empty collections as produced by Capture.
    sample = dict(slot=row["slot"], operationId=row["op"], actualPrefab=row["prefab"],
                  leaseRead=True, leasePresent=present, leaseHandMatches=None,
                  leaseOperation=row["op"] if present else None,
                  leaseClaims=0 if present else None, roots=[] if present else None)
    return {"complete": True, "samples": [sample]}


def make(side):
    i = 1 if side == "source" else 101
    voice = dict(name="shot", emitter="rightHand", switch="weapon:form", playingId=i)
    return dict(side=side, actor="shooter", op=18, prefab="actual-projectile",
                borrowGen=3, viewBound=True, slot=1,
                body=dict(complete=True, born=1, ended=1, settledLive=0, peakCopies=0,
                          tk2d=False, drawing=False, whiteShell=False, meshVertices=0,
                          linePoints=0, trailPoints=0, drawnParticles=0),
                muzzle=complete([dict(name="flash", root=i, cause="trigger/left")]),
                animation=complete([dict(name="fire", root=i+1, frame=2)]),
                hit=complete([dict(name="impact", root=i+2)]),
                death=complete([dict(name="despawn", root=i+3)]),
                audio=complete([dict(voice, action="start"), dict(voice, action="end")]))


class NonTk2dTests(unittest.TestCase):
    def setUp(self):
        self.a, self.b = make("source"), make("peer")

    def status(self):
        return grade([self.a, self.b])["status"]

    def test_hidden_body_independent_flash_vfx_and_audio(self):
        self.assertEqual(self.status(), "GREEN")

    def test_conditional_not_triggered(self):
        for r in (self.a, self.b):
            r["hit"] = complete([])
        self.assertEqual(self.status(), "GREEN")

    def test_peer_white_shell(self):
        self.b["body"].update(whiteShell=True, drawing=True)
        self.assertEqual(self.status(), "RED")

    def test_source_flash_peer_unbound(self):
        self.b.update(viewBound=False, muzzle=complete([]))
        self.b["muzzle"]["leaseWindow"] = lease_window(self.b)
        self.assertEqual(self.status(), "RED")
        self.b["muzzle"]["complete"] = False
        self.assertEqual(self.status(), "UNPROVEN")

    def test_wrong_identity_cannot_borrow_matching_effect(self):
        for key, bad in (("op", 19), ("actor", "other"), ("prefab", "base"),
                         ("borrowGen", 4)):
            with self.subTest(key=key):
                p = dict(self.b)
                p[key] = bad
                self.assertEqual(grade([self.a, p])["status"], "UNPROVEN")

    def test_wrong_audio_emitter_switch_or_playing_id(self):
        for key, bad in (("emitter", "other"), ("switch", "weapon:other"),
                         ("playingId", 918)):
            with self.subTest(key=key):
                p = copy.deepcopy(self.b)
                p["audio"]["events"][0][key] = bad
                self.assertIn(grade([self.a, p])["status"], ("RED", "UNPROVEN"))
        for ev in self.b["audio"]["events"]:
            ev["emitter"] = "unrelated"
        self.assertEqual(self.status(), "RED")

    def test_missing_audio_and_effects(self):
        for channel in ("muzzle", "animation", "audio", "death", "hit"):
            with self.subTest(channel=channel):
                p = dict(self.b)
                del p[channel]
                self.assertEqual(grade([self.a, p])["status"], "UNPROVEN")
                p[channel] = complete([])
                self.assertEqual(grade([self.a, p])["status"], "RED")

    def test_geometry_requires_actual_draw(self):
        for geom, value in (("meshVertices", 3), ("linePoints", 2), ("trailPoints", 2),
                            ("drawnParticles", 1)):
            with self.subTest(geom=geom):
                a, b = make("source"), make("peer")
                for r in (a, b):
                    r["body"].update(drawing=True, peakCopies=1)
                    r["body"][geom] = value
                self.assertEqual(grade([a, b])["status"], "GREEN")
                b["body"][geom] = 0
                self.assertEqual(grade([a, b])["status"], "RED")

    def test_duplicate_copy_and_residual(self):
        for field, value in (("peakCopies", 2), ("settledLive", 1), ("ended", 0)):
            p = copy.deepcopy(self.b)
            p["body"][field] = value
            self.assertEqual(grade([self.a, p])["status"], "RED")
        self.b["hit"]["events"].append(dict(name="impact", root=999))
        self.assertEqual(self.status(), "RED")

    def test_effect_residue_and_reordered_frames(self):
        self.b["muzzle"]["settledRoots"] = 1
        self.assertEqual(self.status(), "RED")
        self.b = make("peer")
        for window in (self.a, self.b):
            ev = window["animation"]["events"][0]
            window["animation"]["events"].append(dict(ev, frame=3))
        self.b["animation"]["events"].reverse()
        self.assertEqual(self.status(), "RED")

    def test_missing_peer_birth_or_audio_terminal(self):
        self.b["body"].update(born=0, ended=0)
        self.assertEqual(self.status(), "RED")
        self.b = make("peer")
        self.b["audio"]["events"].pop()
        self.assertEqual(self.status(), "RED")

    def test_unbound_unread_lease_is_not_zero(self):
        self.a["muzzle"] = complete([])
        self.b.update(viewBound=False, muzzle=complete([]))
        self.assertEqual(self.status(), "UNPROVEN")
        self.b["muzzle"]["leaseWindow"] = evidence = lease_window(self.b)
        s = evidence["samples"][0]
        for change in (dict(leaseRead=False, leasePresent=None), dict(leaseRead=1),
                       dict(leasePresent=False, leaseClaims=0), dict(operationId=19),
                       dict(slot=True), dict(actualPrefab="other")):
            with self.subTest(change=change):
                evidence["samples"] = [s, dict(s, **change)]
                self.assertEqual(self.status(), "UNPROVEN")
        evidence.update(complete=False, samples=[s])
        self.assertEqual(self.status(), "UNPROVEN")

    def test_independently_proved_zero_lease(self):
        self.a["muzzle"] = complete([])
        self.b.update(viewBound=False, muzzle=complete([]))
        for present in (False, True):
            self.b["muzzle"]["leaseWindow"] = lease_window(self.b, present)
            self.assertEqual(self.status(), "GREEN")
        sample = self.b["muzzle"]["leaseWindow"]["samples"][0]
        for field, value in (("leaseClaims", False), ("leaseOperation", 19),
                             ("roots", [dict(rootId=-56, owned=True)])):
            with self.subTest(field=field):
                old = sample[field]
                sample[field] = value
                self.assertEqual(self.status(), "UNPROVEN")
                sample[field] = old

    def test_causal_root_bijection_and_repeated_observations(self):
        a, b = self.a["muzzle"]["events"], self.b["muzzle"]["events"]
        a.append(dict(a[0], root=-2, cause="trigger/right"))
        b.append(dict(b[0]))
        self.assertEqual(self.status(), "RED")  # one peer root, even with two samples
        unlabelled = copy.deepcopy([self.a, self.b])
        for row in unlabelled:
            for event in row["muzzle"]["events"]:
                del event["cause"]
        self.assertEqual(grade(unlabelled)["status"], "RED")
        b[1]["cause"] = "trigger/right"
        self.assertEqual(self.status(), "RED")  # relabeling that root is not another birth
        b[1]["root"] = -202
        b.reverse()
        b.append(dict(b[0]))
        self.assertEqual(self.status(), "GREEN")  # different local IDs; repeated census
        b[2]["root"] = -203
        self.assertEqual(self.status(), "RED")
        b.pop()
        b[0].pop("cause")
        self.assertEqual(self.status(), "UNPROVEN")

    def test_view_bound_strict_bool(self):
        for invalid in (None, 1, 0, "false", [], {}):
            self.b["viewBound"] = invalid
            self.assertEqual(self.status(), "UNPROVEN")
        self.b.pop("viewBound")
        self.assertEqual(self.status(), "UNPROVEN")

    def test_operation_uint16_nonzero(self):
        for value in (1, 65535, 0, -1, 65536, True, 18.0, "18", None):
            self.a["op"] = self.b["op"] = value
            expected = "GREEN" if type(value) is int and 1 <= value <= 65535 else "UNPROVEN"
            self.assertEqual(self.status(), expected)

    def test_signed_unity_instance_domain(self):
        for channel in ("muzzle", "hit", "death", "animation"):
            for value in (-2147483648, -1, 2147483647, 0, -2147483649,
                          2147483648, False, True, 1.5, "-1", []):
                with self.subTest(channel=channel, value=value):
                    p = copy.deepcopy(self.b)
                    p[channel]["events"][0]["root"] = value
                    expected = ("GREEN" if type(value) is int and
                                -2147483648 <= value <= 2147483647 and value != 0
                                else "UNPROVEN")
                    self.assertEqual(grade([self.a, p])["status"], expected)

    def test_malformed_data(self):
        for sample in (None, {}, [False], [dict(side=[])], [dict(self.b, actor=[])],
                       [self.a, dict(self.b, hit=complete([None]))],
                       [self.a, dict(self.b, body={"complete": True, "born": True})],
                       [self.a, dict(self.b, audio=complete([{"emitter": {}}]))]):
            self.assertEqual(grade(sample)["status"], "UNPROVEN")


if __name__ == "__main__":
    unittest.main(verbosity=2)
