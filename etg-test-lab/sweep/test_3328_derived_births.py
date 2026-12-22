"""Independent full-leg controls for generation-qualified derived births."""
import unittest
from sweep_gates import grade_projectile_tail
from test_oracles_3320 import add
from test_perf_outline import gun_rows


def of(r, role, kind):
    return [x for x in r[role] if x["type"] == kind]


def seed():
    r = gun_rows(births=4, hits=9)
    fire = next(x for x in r["client"] if x["payload"].get("phase") == "fire")
    for x in r["host"]:
        if x["type"] in ("shot_native", "shot_source_wire"):
            x["payload"]["borrowGen"] = x["payload"]["instance"] - 100
    for n in range(5, 10):
        parent = (101, 1) if n != 9 else (105, 5)
        add(r, "host", "gun_stop", "shot_capture", instance=100+n, borrowGen=n, wire=n, template=10)
        add(r, "host", "gun_stop", "shot_derived", actorSlot=0, gun=10,
            parentInstance=parent[0], parentBorrowGen=parent[1], childInstance=100+n, childBorrowGen=n)
        add(r, "client", "tail_begin", "shot_visual", wire=n, visual=-n, template=10,
            ownerSlot=0, phase="fire", drawing=True)["frame"] = fire["frame"]
    return r


def grade(r):
    return grade_projectile_tail(r, 10, "host")


class Derived(unittest.TestCase):
    def test_four_plus_five_nested_capture_first(self):
        r = seed()
        first, *_, last = of(r, "host", "shot_derived")
        first["payload"], last["payload"] = last["payload"], first["payload"]
        result = grade(r)
        self.assertEqual("GREEN", result["status"], result["issues"])
        c = result["witness"]["conservation"]
        self.assertEqual((4, 5, 9), (c["directBirths"], c["derivedBirths"], c["ownerBirths"]))

    def test_missing_quiet_does_not_erase_lineage_or_certify_retirement(self):
        r = seed()
        of(r, "host", "owner_quiet")[0]["type"] = "owner_unproven"
        z = grade(r)
        self.assertNotEqual(z["status"], "GREEN")
        self.assertEqual(len(z["witness"]["verifiedDerivedBirths"]), 5)
        self.assertIsNone(z["witness"]["conservation"]["ownerBirths"])
        self.assertIn("OWNER_QUIET_UNPROVEN", str(z["issues"]))
        for code in ("INVALID_DERIVED_EDGE", "SOURCE_GEN_UNPROVEN", "DIRECT_BIRTHS_UNPROVEN"):
            self.assertNotIn(code, str(z["issues"]))
        of(r, "host", "shot_derived")[0]["room"] = "wrong"
        self.assertIn("INVALID_DERIVED_EDGE", str(grade(r)["issues"]))

    def test_missing_relay_or_unknown_substitute(self):
        for swap in (False, True):
            r = seed()
            hit = of(r, "client", "client_sync_witness")[-1]
            if swap:
                hit["payload"]["entityId"] = 199
            else:
                r["client"].remove(hit)
            self.assertEqual("RED", grade(r)["status"])

    def test_same_census_credit_only(self):
        for field, other in (("ownerSlot", 1), ("wire", 99), ("phase", "tail")):
            r = seed()
            of(r, "client", "shot_visual")[-1]["payload"][field] = other
            self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))

    def test_no_edge_no_credit(self):
        r = seed()
        r["host"][:] = [x for x in r["host"] if x["type"] != "shot_derived"]
        result = grade(r)
        self.assertEqual(4, result["witness"]["conservation"]["ownerBirths"])
        self.assertEqual("RED", result["status"])

    def test_edge_types_and_scope(self):
        for field, value in (("actorSlot", False), ("actorSlot", 1), ("gun", True), ("gun", 11),
                             ("parentInstance", []), ("parentInstance", 0), ("parentBorrowGen", 99),
                             ("childBorrowGen", 0), ("childBorrowGen", True), ("childInstance", None),
                             ("caseId", "gun_11_host")):
            with self.subTest(field=field, value=value):
                r = seed()
                of(r, "host", "shot_derived")[0]["payload"][field] = value
                self.assertEqual("RED", grade(r)["status"])

    def test_orphan_cycle_duplicate(self):
        for mode in ("orphan", "cycle", "duplicate"):
            r = seed()
            p = of(r, "host", "shot_derived")[0]["payload"]
            if mode == "duplicate":
                add(r, "host", "gun_stop", "shot_derived", **{k:v for k,v in p.items() if k != "caseId"})
            else:
                p.update(parentInstance=109 if mode == "cycle" else 901, parentBorrowGen=9)
            self.assertEqual("RED", grade(r)["status"])

    def test_overlap_and_same_reference_reborrow(self):
        r = seed()
        for x in of(r, "host", "gun_stop") + of(r, "host", "owner_quiet"):
            x["payload"]["births"] = 5
        add(r, "host", "gun_stop", "shot_native", gun=10, instance=105, borrowGen=5)
        of(r, "host", "shot_derived")[3]["payload"]["childInstance"] = 106
        cp = of(r, "host", "shot_capture")[3]["payload"]
        cp["instance"] = 106
        self.assertEqual(9, grade(r)["witness"]["conservation"]["ownerBirths"])
        self.assertEqual("GREEN", grade(r)["status"])
        cp["borrowGen"] = 6
        self.assertEqual("RED", grade(r)["status"])


    def test_conflicting_child_generation_excludes_both_subtrees(self):
        r = seed()
        of(r, "host", "shot_derived")[1]["payload"]["childBorrowGen"] = 5
        of(r, "host", "shot_capture")[1]["payload"]["borrowGen"] = 5
        result = grade(r)
        self.assertEqual("RED", result["status"])
        self.assertIn("CONFLICTING_CHILD_GENERATION", str(result["issues"]))
        self.assertEqual(6, result["witness"]["conservation"]["ownerBirths"])

    def test_outer_scope(self):
        for field, bad in (("room", "other room"), ("floor", 8)):
            r = seed()
            of(r, "host", "shot_derived")[0][field] = bad
            result = grade(r)
            self.assertEqual("RED", result["status"])
            self.assertEqual(7, result["witness"]["conservation"]["ownerBirths"])

    def test_int32_domain(self):
        for key in ("actorSlot", "gun", "parentInstance", "parentBorrowGen", "childInstance", "childBorrowGen"):
            for bad in (2147483648, -2147483649):
                r = seed()
                of(r, "host", "shot_derived")[0]["payload"][key] = bad
                result = grade(r)
                self.assertEqual("RED", result["status"])
                self.assertIn("INVALID_DERIVED_EDGE", str(result["issues"]))


    def test_root_scope_and_root_child_generation_collision(self):
        for field, bad in (("floor", 8), ("room", "other room")):
            r = seed()
            of(r, "host", "shot_native")[0][field] = bad
            z = grade(r)
            self.assertEqual("RED", z["status"])
            self.assertIn("INVALID_NATIVE_ROOT", str(z["issues"]))
            self.assertLess(z["witness"]["conservation"]["ownerBirths"], 9)
        r = seed()
        of(r, "host", "shot_derived")[0]["payload"]["childBorrowGen"] = 2
        of(r, "host", "shot_capture")[0]["payload"]["borrowGen"] = 2
        of(r, "host", "shot_derived")[-1]["payload"]["parentBorrowGen"] = 2
        self.assertIn("CONFLICTING_CHILD_GENERATION", str(grade(r)["issues"]))
        self.assertEqual("RED", grade(r)["status"])


def attachment_leg():
    r = gun_rows(births=1, hits=1)
    fire = next(x for x in r["client"] if x["payload"].get("phase") == "fire")
    fire["payload"].update(mesh79=2, drawable=3, alive=3)
    add(r, "client", "tail_begin", "shot_visual", wire=1, visual=-1, ownerSlot=0,
        template=10, phase="fire", drawing=True)["frame"] = fire["frame"]
    add(r, "host", "gun_stop", "mesh_source_wire", actorSlot=0, sourceShot=101, borrowGen=1,
        meshWire=71, part=2, filter=-85)
    for wire in (71, 27):
        add(r, "client", "tail_begin", "mesh_view", ownerSlot=0, key=wire, part=2, primary=False,
            drawing=True, phase="fire", generation=8, renderer=-600-wire, vertices=36)["frame"] = fire["frame"]
        add(r, "client", "tail_begin", "mesh_end", ownerSlot=0, wire=wire)
    link = dict(sourceShot=101, borrowGen=1, trail=-77, ownerSlot=0, wire=27, part=2)
    add(r, "host", "gun_stop", "owned_trail_sample", **link, ownerVerified=True)
    add(r, "host", "gun_stop", "owned_trail_terminal", **link, ownerVerified=False)
    return r, fire


class Attachments(unittest.TestCase):
    def test_projectile_and_two_certified_nonprimary_parts(self):
        r, _ = attachment_leg()
        result = grade(r)
        self.assertEqual("GREEN", result["status"], result["issues"])
        self.assertEqual(1, result["witness"]["conservation"]["remoteEntities"])

    def test_attachment_on_route_without_shot77(self):
        r, fire = attachment_leg()
        r["host"].remove(of(r, "host", "shot_source_wire")[0])
        r["client"].remove(of(r, "client", "shot_visual")[0])
        hit = of(r, "client", "client_sync_witness")[0]
        hit["payload"].update(route="shadow_projectile", entityId=-702, visualId=-703)
        fire["payload"].update(shot77=0, shadow=1)
        self.assertEqual("GREEN", grade(r)["status"], grade(r)["issues"])
        # Reintroducing a counted relay cannot spend either attachment as a projectile.
        fire["payload"]["shot77"] = 1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))

    def test_real_verified_to_retained_is_one_owned_mesh(self):
        r, _ = attachment_leg()
        sample = of(r, "host", "owned_trail_sample")[0]["payload"]
        frozen = dict(boundFilter=-45, boundWire=27, boundPart=2, currentWire=27, currentPart=2,
                      currentFilter=-45, phase="source", observedFrame=11)
        sample.update(**frozen, bindingState="verified", vertices=48, effectiveIndices=6, drawing=True)
        mid = {k:v for k,v in sample.items() if k != "caseId"}
        mid.update(bindingState="retained", ownerVerified=False, wire=0, part=-1, observedFrame=12)
        add(r, "host", "owned_trail_terminal", "owned_trail_sample", **mid)
        end = of(r, "host", "owned_trail_terminal")[0]["payload"]
        end.update(**frozen, bindingState="missing", reason="destroyed", effectiveIndices=0)
        end.update(observedFrame=13, currentWire=0, currentPart=-1)
        result = grade(r)
        self.assertEqual("GREEN", result["status"], result["issues"])
        r["host"].remove(of(r, "host", "owned_trail_sample")[0])
        self.assertEqual("RED", grade(r)["status"])

    def test_resource_revision_advances_without_identity_change(self):
        r, fire = attachment_leg()
        row = add(r, "client", "mesh_end", "mesh_view", ownerSlot=0, key=71, part=2, primary=False,
                  renderer=-671, drawing=True, phase="fire", generation=9)
        row["frame"] = fire["frame"] + 1
        self.assertEqual("GREEN", grade(r)["status"], grade(r)["issues"])
        row["frame"] = fire["frame"]
        row["payload"]["renderer"] = -672
        self.assertIn("CONFLICTING_SHOT_MESH_BINDING", str(grade(r)["issues"]))

    def test_equal_wire_without_source_is_not_an_attachment(self):
        r, _ = attachment_leg()
        r["host"].remove(of(r, "host", "mesh_source_wire")[0])
        of(r, "client", "mesh_view")[0]["payload"]["key"] = 1
        of(r, "client", "mesh_end")[0]["payload"]["wire"] = 1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))

    def test_mesh_wire_and_part_producer_limits(self):
        for wire, part, expected in (
                (2**31, 0, "GREEN"), (2**32 - 1, 255, "GREEN"), (71, 255, "GREEN"),
                (2**32, 2, "RED"), (71, 256, "RED"), (0, 2, "RED"), (-1, 2, "RED"),
                (71, -1, "RED"), (True, 2, "RED"), (71, False, "RED"),
                (71.0, 2, "RED"), (71, 2.0, "RED")):
            with self.subTest(wire=wire, part=part):
                r, _ = attachment_leg()
                source = of(r, "host", "mesh_source_wire")[0]["payload"]
                view = next(x["payload"] for x in of(r, "client", "mesh_view") if x["payload"]["key"] == 71)
                end = next(x["payload"] for x in of(r, "client", "mesh_end") if x["payload"]["wire"] == 71)
                source.update(meshWire=wire, part=part)
                view.update(key=wire, part=part)
                end.update(wire=wire, part=part)
                result = grade(r)
                self.assertEqual(expected, result["status"], result["issues"])
                if expected == "RED":
                    self.assertIn("INVALID_MESH_SOURCE_WIRE", str(result["issues"]))

    def test_invalid_source_bindings(self):
        for field, value in (("actorSlot", True), ("actorSlot", 3), ("part", -1), ("filter", 0),
                             ("filter", 2**31), ("sourceShot", 0), ("meshWire", 0),
                             ("borrowGen", 2**31), ("meshWire", []), ("borrowGen", 99),
                             ("caseId", None), ("extra", 0), ("sourceShot", 999)):
            with self.subTest(field=field, value=value):
                r, _ = attachment_leg()
                of(r, "host", "mesh_source_wire")[0]["payload"][field] = value
                self.assertEqual("RED", grade(r)["status"])
        for field, value in (("floor", 8), ("room", "wrong room")):
            r, _ = attachment_leg()
            of(r, "host", "mesh_source_wire")[0][field] = value
            self.assertEqual("RED", grade(r)["status"])

    def test_orphans_and_scope_mismatch_are_red_even_below_peak(self):
        for field, value in (("caseId", []), ("caseId", "gun_11_host"), ("part", 123),
                             ("meshWire", 999), ("sourceShot", -12), ("borrowGen", 11)):
            r, fire = attachment_leg()
            fire["payload"]["mesh79"] = 0
            of(r, "host", "mesh_source_wire")[0]["payload"][field] = value
            with self.subTest(field=field):
                self.assertEqual("RED", grade(r)["status"])
        r, _ = attachment_leg()
        mesh = of(r, "host", "mesh_source_wire")[0]["payload"]
        del mesh["borrowGen"]
        self.assertEqual("RED", grade(r)["status"])

    def test_no_post_end_clear_for_explicit_attachment(self):
        r, _ = attachment_leg()
        e = of(r, "client", "mesh_end")[0]
        e["frame"] = of(r, "client", "gun_decision")[0]["frame"]
        self.assertIn("SHOT_MESH_POST_END_CLEAR_UNPROVEN", str(grade(r)["issues"]))

    def test_distinct_filters_compete_even_below_peak(self):
        r, fire = attachment_leg()
        fire["payload"]["mesh79"] = 0
        add(r, "host", "gun_stop", "mesh_source_wire", actorSlot=0, sourceShot=101, borrowGen=1,
            meshWire=71, part=2, filter=-999)
        self.assertIn("CONFLICTING_SHOT_MESH_BINDING", str(grade(r)["issues"]))

    def test_unknown_mesh(self):
        r, _ = attachment_leg()
        of(r, "client", "mesh_view")[0]["payload"]["key"] = 77
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))

    def test_conflicting_birth_or_source(self):
        for field in ("borrowGen", "instance"):
            r, _ = attachment_leg()
            q = dict(instance=101, borrowGen=1, wire=1, template=10)
            q[field] += 1
            add(r, "host", "gun_stop", "shot_capture", **q)
            self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))

    def test_second_projectile_not_an_attachment(self):
        r, fire = attachment_leg()
        fire["payload"]["shot77"] = 2
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))

    def test_unproven_trail_gen_and_attachment_window(self):
        for mode in ("gen", "slot", "part", "frame", "phase", "primary", "visual", "missingEnd", "revived"):
            r, fire = attachment_leg()
            mesh = of(r, "client", "mesh_view")[0]
            if mode == "gen":
                of(r, "host", "owned_trail_sample")[0]["payload"]["borrowGen"] = 17
            elif mode == "missingEnd":
                r["client"].remove(of(r, "client", "mesh_end")[0])
            elif mode == "revived":
                add(r, "client", "gun_decision", "mesh_view", ownerSlot=0, key=71, part=2, renderer=-671,
                    primary=False, drawing=True, phase="late")
            elif mode == "frame":
                mesh["frame"] += 1
            elif mode == "visual":
                of(r, "client", "shot_visual")[0]["payload"]["visual"] = 999
            elif mode == "part":
                of(r, "client", "mesh_end")[0]["payload"]["part"] = 3
            else:
                field, v = {"slot": ("ownerSlot", 1), "primary": ("primary", True), "phase": ("phase", "tail")}[mode]
                mesh["payload"][field] = v
            with self.subTest(mode=mode):
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(grade(r)["issues"]))


if __name__ == "__main__":
    unittest.main()
