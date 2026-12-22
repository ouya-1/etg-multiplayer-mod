"""Formal projectile-tail controls for continuous muzzle evidence (#3328)."""
import unittest

from sweep_gates import grade_projectile_tail
from test_oracles_3320 import leased, ps
from test_perf_outline import gun_rows


MISSING = object()


def declaration(rows, value):
    p = ps(rows, "host", "gun_armed")[0]
    if value is MISSING:
        p.pop("continuous", None)
    else:
        p["continuous"] = value


def census(rows, role, phase):
    return [p for p in ps(rows, role, "shot_census") if p["phase"] == phase]


def bound_empty_candidate(actor="host"):
    rows = gun_rows(actor)
    peer = "client" if actor == "host" else "host"
    for role, phases in ((actor, ("fire", "settle")), (peer, ("final",))):
        for phase in phases:
            for p in census(rows, role, phase):
                p.update(gunBound=True, continuous=True)
                if role == actor:
                    p.update(muzzleSpawnable=False, muzzlePoolType="All", muzzleEffectCount=0)
    return rows


class MuzzleGateTests(unittest.TestCase):
    def grade(self, rows, continuous_fixture=False, actor="host"):
        return grade_projectile_tail(rows, 177 if continuous_fixture else 10, actor,
                                     regression=continuous_fixture)

    def assert_issue(self, result, code):
        self.assertNotEqual(result["status"], "GREEN")
        self.assertIn(code, [x["detail"].split()[0] for x in result["issues"]])

    def test_declared_continuous_complete(self):
        result = self.grade(leased(), True)
        self.assertEqual("GREEN", result["status"], result["issues"])
        self.assertEqual("muzzle_lease", result["witness"]["conservation"]["mode"])

    def test_explicit_empty_standalone_pool_only(self):
        for value, pool, count, exempt in ((False, "All", 0, True), (False, "None", 0, True),
                (True, "Single", 1, False), (None, "All", None, False), (None,None,None,False),
                (True,"None",1,False), (True,"Single",0,False), (False,"RandomGroups",1,False),
                (False,4,0,False), (False,True,0,False), (False,"All",False,False)):
            r = bound_empty_candidate()
            ps(r, "host", "gun_armed")[0].update(continuous=True, muzzleSpawnable=value,
                                                 muzzlePoolType=pool, muzzleEffectCount=count)
            # A nonempty authored pool agrees across both ends of the owner window;
            # it must fail for lack of presentation, not an unrelated pool conflict.
            if value is True and pool == "Single" and count == 1:
                for phase in ("fire", "settle"):
                    for sample in census(r, "host", phase):
                        sample.update(muzzleSpawnable=value, muzzlePoolType=pool, muzzleEffectCount=count)
            z = self.grade(r)
            self.assertEqual(z["status"] == "GREEN", exempt, z["issues"])
            if value is True and pool == "Single" and count == 1:
                self.assert_issue(z, "CONTINUOUS_MUZZLE_NOT_EXERCISED")
            if exempt:
                r["client"] = [x for x in r["client"] if x["type"] != "tail_end"]
                self.assertNotEqual(self.grade(r)["status"], "GREEN")

    def test_null_capability_is_not_evidence_even_without_muzzle_activity(self):
        for pool in ("RandomGroups", None):
            rows = gun_rows()
            ps(rows,"host","gun_armed")[0].update(continuous=True,muzzleSpawnable=None,muzzlePoolType=pool,muzzleEffectCount=None)
            self.assert_issue(self.grade(rows), "MUZZLE_CAPABILITY_UNPROVEN")

    def test_legacy_null_triplet_is_inapplicable_only_without_activity(self):
        for activity, malformed in ((False, False),(True,False),(False,True)):
            rows = gun_rows()
            samples = [ps(rows,"host","gun_armed")[0], *census(rows,"host","fire"), *census(rows,"host","settle")]
            for p in samples:
                p.update(continuous=False,muzzleSpawnable=None,muzzlePoolType=None,muzzleEffectCount=None)
            if activity: samples[1]["muzzle"] = 1
            if malformed: samples[1]["muzzleEffectCount"] = False
            result = self.grade(rows)
            if activity: self.assert_issue(result, "MUZZLE_CAPABILITY_UNPROVEN")
            elif malformed: self.assert_issue(result, "INVALID_MUZZLE_CAPABILITY")
            else: self.assertEqual("GREEN",result["status"],result["issues"])

    def test_partial_null_triplet_and_unknown_declaration(self):
        for declaration_value, fields in (
                (False,{"muzzleSpawnable":None}), (False,{"muzzlePoolType":"All"}),
                (False,{"muzzleSpawnable":None,"muzzlePoolType":"All","muzzleEffectCount":None}),
                (False,{"muzzlePoolType":"Unknown"}), (False,{"muzzleEffectCount":0}),
                (None,{"muzzleSpawnable":None,"muzzlePoolType":None,"muzzleEffectCount":None})):
            rows = gun_rows()
            ps(rows,"host","gun_armed")[0].update(continuous=declaration_value,**fields)
            self.assertNotEqual("GREEN",self.grade(rows)["status"],fields)

    def test_census_revokes_empty_pool_exemption(self):
        rows = gun_rows()
        ps(rows,"host","gun_armed")[0].update(continuous=True,muzzleSpawnable=False,muzzlePoolType="None",muzzleEffectCount=0)
        census(rows,"host","fire")[0].update(muzzleSpawnable=True,muzzlePoolType="Single",muzzleEffectCount=1)
        self.assert_issue(self.grade(rows), "MUZZLE_CAPABILITY_CONFLICT")
    def test_driver_reason_needs_matching_probe_pool(self):
        for proved in (False, True):
            rows = bound_empty_candidate()
            ps(rows,"host","gun_armed")[0].update(continuous=True,muzzleSpawnable=False,muzzleSpawnableReason="current_pools_explicitly_empty")
            for phase in ("fire", "settle"):
                for sample in census(rows,"host",phase):
                    if proved:
                        sample.update(muzzleSpawnable=False,muzzlePoolType="SequentialGroups",muzzleEffectCount=0)
                    else:
                        for key in ("muzzleSpawnable","muzzlePoolType","muzzleEffectCount"):
                            sample.pop(key)
            result = self.grade(rows)
            self.assertEqual("GREEN" if proved else "YELLOW", result["status"], result["issues"])
            if not proved:
                self.assert_issue(result, "MUZZLE_CAPABILITY_UNPROVEN")

    def test_empty_pool_never_waives_source_gun_binding(self):
        for role, phase, field, wrong in (("host", "fire", "nativeGun", 11),
                ("host", "settle", "gunBound", False), ("host", "fire", "gunBound", MISSING),
                ("host", "fire", "continuous", False), ("client", "final", "gunBound", MISSING)):
            with self.subTest(role=role, phase=phase, field=field, wrong=wrong):
                rows = bound_empty_candidate()
                ps(rows, "host", "gun_armed")[0].update(continuous=True, muzzleSpawnable=False,
                                                        muzzlePoolType="None", muzzleEffectCount=0)
                target = census(rows, role, phase)[0]
                if field == "nativeGun": ps(rows, "host", "shot_native")[0]["gun"] = wrong
                elif wrong is MISSING: target.pop(field)
                else: target[field] = wrong
                self.assert_issue(self.grade(rows), "CONTINUOUS_OWNER_BINDING_UNPROVEN" if role == "host"
                                  else "CONTINUOUS_MUZZLE_UNBOUND")

    def test_no_muzzle_evidence(self):
        for value in (MISSING, None, False):
            with self.subTest(value=value):
                rows = gun_rows()
                declaration(rows, value)
                result = self.grade(rows)
                self.assertEqual("GREEN", result["status"], result["issues"])
                self.assertEqual("per_entity", result["witness"]["conservation"]["mode"])

    def test_owner_activity_without_remote_muzzle(self):
        # Keep both ordinary shot witnesses (the unpatched scorer returned GREEN).
        for value in (MISSING, None, False):
            for field, observed in (("muzzle", 1), ("muzzleSeen", True)):
                with self.subTest(value=value, field=field):
                    rows = gun_rows()
                    declaration(rows, value)
                    census(rows, "host", "fire")[0][field] = observed
                    result = self.grade(rows)
                    self.assert_issue(result, "CONTINUOUS_MUZZLE_UNSEEN")
                    self.assertEqual("RED" if value is False else "YELLOW", result["status"])
                    self.assert_issue(result, "CONTINUOUS_CAPABILITY_UNPROVEN"
                                      if value is not False else "CONTINUOUS_CAPABILITY_CONFLICT")

    def test_remote_census_is_a_trigger_not_a_witness(self):
        rows = gun_rows()
        census(rows, "client", "fire")[0]["muzzleSeen"] = True
        result = self.grade(rows)
        self.assert_issue(result, "CONTINUOUS_MUZZLE_UNSEEN")
        self.assertNotIn("muzzle", result["witness"])

    def test_remote_presentation_does_not_substitute_for_binding_or_retirement(self):
        for value in (MISSING, None, False):
            for defect, code in (("binding", "REMOTE_HAND_BINDING_LOST"),
                                 ("retirement", "RESIDUAL_MUZZLE_VFX")):
                with self.subTest(value=value, defect=defect):
                    rows = leased()
                    declaration(rows, value)
                    if defect == "binding":
                        census(rows, "client", "late")[0].pop("viewBound")
                    else:
                        census(rows, "client", "final")[0]["muzzle"] = 1
                    result = self.grade(rows, True)
                    self.assert_issue(result, code)
                    self.assertEqual("per_entity", result["witness"]["conservation"]["mode"])

    def test_missing_final_sample_with_muzzle_witness(self):
        for value in (MISSING, None, False):
            rows = leased()
            declaration(rows, value)
            rows["client"] = [r for r in rows["client"] if r["payload"].get("phase") != "final"]
            result = self.grade(rows, True)
            self.assert_issue(result, "CONTINUOUS_MUZZLE_UNBOUND")
            self.assert_issue(result, "TAIL_WINDOW_UNPROVEN")

    def test_declared_continuous_without_muzzle_witness(self):
        rows = leased()
        rows["client"] = [r for r in rows["client"] if r["type"] != "client_sync_witness"]
        self.assert_issue(self.grade(rows, True), "CONTINUOUS_MUZZLE_UNSEEN")

    def test_muzzle_route_alone_triggers_checks_not_a_lease(self):
        for route in ("muzzle_lease", "muzzle_beam"):
            with self.subTest(route=route):
                rows = gun_rows()
                hit = ps(rows, "client", "client_sync_witness")[0]
                hit.update(route=route, handId=-51, operationId=5)
                result = self.grade(rows)
                self.assert_issue(result, "CONTINUOUS_MUZZLE_NOT_EXERCISED")
                self.assert_issue(result, "CONTINUOUS_MUZZLE_UNBOUND")
                self.assert_issue(result, "WRONG_REMOTE_WITNESS")
                self.assertEqual("per_entity", result["witness"]["conservation"]["mode"])

    def test_malformed_continuous_matrix(self):
        # One field changes in an otherwise complete leg. Exercise both the
        # ordinary per-entity path and a leg that really qualifies for a lease.
        for actor in ("host", "client"):
            for is_lease, make_rows in ((False, gun_rows), (True, leased)):
                clean = self.grade(make_rows(actor), is_lease, actor)
                self.assertEqual("GREEN", clean["status"], clean["issues"])
                self.assertEqual("muzzle_lease" if is_lease else "per_entity",
                                 clean["witness"]["conservation"]["mode"])
                for role in ("host", "client"):
                    for phase in ("armed", "base", "fire"):
                        code = ("INVALID_CONTINUOUS_CAPABILITY" if phase == "armed"
                                else "INVALID_MUZZLE_CENSUS")
                        for value in ("true", [], {}, 0, 1, 1.5):
                            with self.subTest(actor=actor, lease=is_lease, role=role,
                                              phase=phase, value=value):
                                rows = make_rows(actor)
                                target = (ps(rows, role, "gun_armed") if phase == "armed"
                                          else census(rows, role, phase))
                                target[0]["continuous"] = value
                                result = self.grade(rows, is_lease, actor)
                                self.assert_issue(result, code)
                                self.assertEqual("per_entity", result["witness"]["conservation"]["mode"])

    def test_baseline_and_observer_armed_are_not_activity_or_authority(self):
        for actor, peer in (("host", "client"), ("client", "host")):
            for owner_value in (MISSING, False):
                rows = gun_rows(actor)
                if owner_value is not MISSING:
                    ps(rows, actor, "gun_armed")[0]["continuous"] = owner_value
                ps(rows, peer, "gun_armed")[0]["continuous"] = True
                for role in (actor, peer):
                    census(rows, role, "base")[0].update(continuous=True, muzzleSeen=True)
                clean = self.grade(rows, actor=actor)
                self.assertEqual("GREEN", clean["status"], clean["issues"])
                self.assertEqual("per_entity", clean["witness"]["conservation"]["mode"])
                self.assertNotIn("muzzle", clean["witness"])
                census(rows, actor, "fire")[0]["muzzleSeen"] = True
                active = self.grade(rows, actor=actor)
                self.assert_issue(active, "CONTINUOUS_MUZZLE_UNSEEN")
                self.assert_issue(active, "CONTINUOUS_CAPABILITY_CONFLICT" if owner_value is False
                                  else "CONTINUOUS_CAPABILITY_UNPROVEN")
                self.assertNotIn("muzzle", active["witness"])
                self.assertEqual("per_entity", active["witness"]["conservation"]["mode"])

    def test_l1_undeclared_bound_owner_requires_real_presentation(self):
        for actor in ("host", "client"):
            for omitted in (True, False):
                rows = gun_rows(actor)
                if not omitted:
                    ps(rows, actor, "gun_armed")[0]["continuous"] = None
                clean = self.grade(rows, actor=actor)
                self.assertEqual(clean["status"], "GREEN", clean["issues"])
                for phase in ("fire", "settle"):
                    for p in census(rows, actor, phase):
                        p.update(gunBound=True, continuous=True)
                result = self.grade(rows, actor=actor)
                self.assertEqual(result["status"], "YELLOW", result["issues"])
                self.assert_issue(result, "CONTINUOUS_CAPABILITY_UNPROVEN")
                self.assertEqual(result["witness"]["conservation"]["mode"], "per_entity")

    def test_l1_negative_declaration_vs_each_bound_phase(self):
        for actor in ("host", "client"):
            for phase in ("fire", "settle"):
                rows = gun_rows(actor)
                ps(rows, actor, "gun_armed")[0]["continuous"] = False
                self.assertEqual(self.grade(rows, actor=actor)["status"], "GREEN")
                census(rows, actor, phase)[0].update(gunBound=True, continuous=True)
                result = self.grade(rows, actor=actor)
                self.assert_issue(result, "CONTINUOUS_CAPABILITY_CONFLICT")
                self.assertEqual(result["status"], "RED")

    def test_l1_ordinary_shots_never_prove_either_muzzle(self):
        for actor in ("host", "client"):
            rows = gun_rows(actor)
            ps(rows, actor, "gun_armed")[0].update(continuous=True, muzzleSpawnable=True,
                                                  muzzlePoolType="Single", muzzleEffectCount=1)
            for phase in ("fire", "settle"):
                for p in census(rows, actor, phase):
                    p.update(gunBound=True, continuous=True)
            result = self.grade(rows, actor=actor)
            self.assert_issue(result, "CONTINUOUS_MUZZLE_NOT_EXERCISED")
            self.assert_issue(result, "CONTINUOUS_MUZZLE_UNSEEN")
            self.assertNotIn("muzzle", result["witness"])
            self.assertEqual(self.grade(leased(actor), True, actor)["status"], "GREEN")

    def test_l1_pool_reason_must_agree_even_with_structured_proof(self):
        for actor in ("host", "client"):
            rows = leased(actor)
            cap = ps(rows, actor, "gun_armed")[0]
            cap["muzzleSpawnableReason"] = "authored_drawable_prefab"
            self.assertEqual(self.grade(rows, True, actor)["status"], "GREEN")
            cap["muzzleSpawnableReason"] = "current_pools_explicitly_empty"
            result = self.grade(rows, True, actor)
            self.assert_issue(result, "MUZZLE_CAPABILITY_CONFLICT")
            self.assertEqual(result["status"], "RED")
            cap.update(muzzleSpawnable=False, muzzlePoolType="All", muzzleEffectCount=0)
            self.assert_issue(self.grade(rows, True, actor), "MUZZLE_CAPABILITY_CONFLICT")

    def test_l1_empty_pool_needs_authority_and_phase_consistency(self):
        for actor in ("host", "client"):
            peer = "client" if actor == "host" else "host"
            rows = gun_rows(actor)
            cap = ps(rows, actor, "gun_armed")[0]
            cap.update(continuous=True, muzzleSpawnable=False, muzzleSpawnableReason="current_pools_explicitly_empty")
            for role, phases in ((actor, ("fire", "settle")), (peer, ("final",))):
                for phase in phases:
                    for p in census(rows, role, phase):
                        p.update(gunBound=True, continuous=True)
            empty = dict(muzzleSpawnable=False, muzzlePoolType="All", muzzleEffectCount=0)
            samples = census(rows, actor, "fire") + census(rows, actor, "settle")
            for p in census(rows, actor, "fire"):
                p.update(empty)
            def unproven():
                result = self.grade(rows, actor=actor)
                self.assertEqual(result["status"], "YELLOW", result["issues"])
                self.assert_issue(result, "MUZZLE_CAPABILITY_UNPROVEN")
            unproven()  # fire alone isn't a complete window
            for p in samples:
                p.update(empty)
            p = samples[-1]
            for k in empty:
                del p[k]
            unproven()  # an omitted last row cannot borrow an earlier proof
            for bad in ({"muzzleSpawnable": None}, dict.fromkeys(empty)):
                p.update(bad)
                unproven()
            p.update(empty)
            self.assertEqual(self.grade(rows, actor=actor)["status"], "GREEN")
            cap.update(empty)
            for p in samples:
                for k in empty:
                    del p[k]
            unproven()  # a structured armed declaration alone is not two sampled phases
            cap["muzzleSpawnableReason"] = "authored_drawable_prefab"
            result = self.grade(rows, actor=actor)
            self.assertEqual(result["status"], "RED", result["issues"])
            self.assert_issue(result, "MUZZLE_CAPABILITY_CONFLICT")

    def test_owner_stop_pool_conflict_is_not_a_flash(self):
        for actor in ("host", "client"):
            rows = bound_empty_candidate(actor)
            ps(rows, actor, "gun_armed")[0].update(continuous=True, muzzleSpawnable=False,
                                                  muzzlePoolType="All", muzzleEffectCount=0)
            stop = ps(rows, actor, "gun_stop")[0]
            stop.update(muzzleSpawnable=False, muzzleSpawnableReason="current_pools_explicitly_empty")
            self.assertEqual(self.grade(rows, actor=actor)["status"], "GREEN")
            stop.update(muzzleSpawnable=True, muzzleSpawnableReason="authored_drawable_prefab")
            result = self.grade(rows, actor=actor)
            self.assertEqual(result["status"], "RED", result["issues"])
            self.assert_issue(result, "MUZZLE_CAPABILITY_CONFLICT")
            self.assert_issue(result, "CONTINUOUS_MUZZLE_NOT_EXERCISED")
            self.assertNotIn("muzzle", result["witness"])

    def test_malformed_owner_gun_bound_never_skips_checks(self):
        for actor in ("host", "client"):
            rows = gun_rows(actor)
            ps(rows, actor, "gun_armed")[0]["continuous"] = False
            ps(rows, actor, "gun_stop")[0].update(muzzleSpawnable=None,
                                                 muzzleSpawnableReason="no_complete_current_pool_proof")
            self.assertEqual(self.grade(rows, actor=actor)["status"], "GREEN")
            for value in (1, 0, None, "true"):
                census(rows, actor, "fire")[0].update(continuous=True, gunBound=value)
                result = self.grade(rows, actor=actor)
                self.assertEqual(result["status"], "YELLOW", result["issues"])
                self.assert_issue(result, "INVALID_MUZZLE_CENSUS")

    def test_bad_census_type(self):
        for field, value in (("continuous", {}), ("muzzleSeen", [])):
            with self.subTest(field=field):
                rows = gun_rows()
                census(rows, "host", "fire")[0][field] = value
                self.assert_issue(self.grade(rows), "INVALID_MUZZLE_CENSUS")

    def test_bad_capability_type(self):
        for value in ("true", [], {}, 0, 1):
            with self.subTest(value=value):
                rows = gun_rows()
                declaration(rows, value)
                self.assert_issue(self.grade(rows), "INVALID_CONTINUOUS_CAPABILITY")


if __name__ == "__main__":
    unittest.main()
