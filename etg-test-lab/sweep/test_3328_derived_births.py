"""Independent full-leg controls for generation-qualified derived births."""
import unittest
from sweep_gates import grade_projectile_tail
from test_oracles_3320 import add, registered_trail, registered_trail_end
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
        cap = add(r, "host", "gun_stop", "shot_capture", instance=100+n, borrowGen=n, wire=n, template=10)
        cap["payload"]["nativeFrame"] = cap["frame"]
        add(r, "host", "gun_stop", "shot_derived", actorSlot=0, gun=10,
            parentInstance=parent[0], parentBorrowGen=parent[1], childInstance=100+n, childBorrowGen=n)
        add(r, "client", "tail_begin", "shot_visual", wire=n, visual=-n, template=10,
            ownerSlot=0, phase="fire", drawing=True)["frame"] = fire["frame"]
    return r


def grade(r):
    return grade_projectile_tail(r, 10, "host")


def cross_template(actor):
    r = seed()
    fire = next(x for x in r["client"] if x["payload"].get("phase") == "fire")
    for cap in of(r, "host", "shot_capture"):
        wire = cap["payload"]["wire"]
        cap["payload"]["template"] = 77
        add(r, "host", "gun_stop", "shot_sent", wire=wire)
    for hit in of(r, "client", "client_sync_witness")[4:]:
        p = hit["payload"]
        hit.update(type="shot77_candidate", frame=fire["frame"], payload=dict(caseId="gun_10_host",
                   remoteSlot=0, wire=p["entityId"], template=77, visual=p["visualId"]))
    for draw in of(r, "client", "shot_visual"):
        draw["payload"]["template"] = 77
    return orient(r, actor)


def orient(r, actor):
    if actor == "client":
        r = {"host": r["client"], "client": r["host"]}
        for stream in r.values():
            for row in stream:
                p = row["payload"]
                if "caseId" in p:
                    p["caseId"] = "gun_10_client"
                if "actor" in p:
                    p["actor"] = actor
                for field in ("actorSlot", "ownerSlot", "remoteSlot"):
                    if field in p:
                        p[field] = 1
    return r


class Derived(unittest.TestCase):
    def test_cross_template_nested_capture_first_both_directions(self):
        for actor, peer in (("host", "client"), ("client", "host")):
            r = cross_template(actor)
            fire = next(x for x in r[peer] if x["payload"].get("phase") == "fire")
            import copy
            second = copy.deepcopy(fire)
            second["frame"] += 1
            draws = copy.deepcopy(of(r, peer, "shot_visual"))
            for draw in draws:
                draw["frame"] = second["frame"]
            pos = r[peer].index(of(r, peer, "tail_begin")[0])
            r[peer][pos:pos] = draws + [second]
            for n, row in enumerate(r[peer], 1):
                row["seq"] = n
            z = grade_projectile_tail(r, 10, actor)
            self.assertEqual("GREEN", z["status"], z["issues"])
            self.assertEqual(9, z["witness"]["conservation"]["remoteEntities"])
            self.assertEqual(5, len(z["witness"]["verifiedDerivedCandidates"]))

    def test_pair_envelope_room_agrees_in_both_directions(self):
        for actor, peer in (("host", "client"), ("client", "host")):
            r = cross_template(actor)
            for row in r[peer]:
                row["room"] = "elsewhere"
            z = grade_projectile_tail(r, 10, actor)
            self.assertEqual("RED", z["status"], z["issues"])
            self.assertIn("GUN_PAIR_MISMATCH", str(z["issues"]))
            self.assertFalse(z["witness"].get("verifiedDerivedCandidates"))

    def test_capture_frames_in_owner_window_both_directions(self):
        for actor in ("host", "client"):
            for which in ("envelope", "native", "both", "missing-native"):
                with self.subTest(actor=actor, which=which):
                    r = cross_template(actor)
                    cap = of(r, actor, "shot_capture")[0]
                    if which in ("envelope", "both"): cap["frame"] = 999999
                    if which in ("native", "both"): cap["payload"]["nativeFrame"] = 999999
                    if which == "missing-native": del cap["payload"]["nativeFrame"]
                    z = grade_projectile_tail(r, 10, actor)
                    self.assertEqual("RED", z["status"], z["issues"])
                    self.assertIn("INVALID_DERIVED_CAPTURE", str(z["issues"]))
                    self.assertNotIn(cap["payload"]["wire"],
                                     [p["wire"] for p in z["witness"].get("verifiedDerivedCandidates", ())])

    def test_draw_template_requires_matching_capture_both_routes_and_directions(self):
        for actor, peer in (("host", "client"), ("client", "host")):
            for candidate in (False, True):
                for missing in (False, True):
                    with self.subTest(actor=actor, candidate=candidate, missing=missing):
                        r = cross_template(actor) if candidate else orient(seed(), actor)
                        self.assertEqual("GREEN", grade_projectile_tail(r, 10, actor)["status"])
                        p = of(r, peer, "shot_visual")[0]["payload"]
                        if missing: del p["template"]
                        else: p["template"] = 10 if candidate else 77
                        z = grade_projectile_tail(r, 10, actor)
                        self.assertEqual("RED", z["status"], z["issues"])
                        self.assertIn("INVALID_DERIVED_DRAW", str(z["issues"]))
                        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(z["issues"]))

    def test_formal_derived_witness_frame_both_directions(self):
        for actor, peer in (("host", "client"), ("client", "host")):
            with self.subTest(actor=actor):
                r = orient(seed(), actor)
                self.assertEqual("GREEN", grade_projectile_tail(r, 10, actor)["status"])
                hits = [h for h in of(r, peer, "client_sync_witness")
                        if h["payload"]["route"] == "shot77" and h["payload"]["entityId"] in range(5, 10)]
                self.assertEqual(5, len(hits))
                for h in hits:
                    h["frame"] = 999999
                z = grade_projectile_tail(r, 10, actor)
                self.assertEqual("RED", z["status"], z["issues"])
                self.assertIn("DERIVED_RELAY_UNPROVEN", str(z["issues"]))
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(z["issues"]))
                self.assertEqual(4, z["witness"]["conservation"]["remoteEntities"])
                self.assertEqual(4, z["witness"]["conservation"]["remoteVisuals"])

    def test_candidate_requires_scoped_unique_provenance(self):
        import copy
        for mode in ("no-root", "wrong-gun", "slot", "other-room", "other-leg", "bad-source-template",
                     "sent-only", "draw-only", "no-sent", "one-gen-many", "one-wire-many", "dup", "visual-conflict",
                     "wrong-frame", "wrong-phase", "missing-child", "retired", "late-candidate"):
            with self.subTest(mode=mode):
                r = cross_template("host")
                row = of(r, "client", "shot77_candidate")[0]
                cap = of(r, "host", "shot_capture")[0]
                draw = of(r, "client", "shot_visual")[0]
                if mode == "no-root": r["host"].remove(of(r, "host", "shot_native")[0])
                elif mode == "wrong-gun": of(r, "host", "shot_native")[0]["payload"]["gun"] += 1
                elif mode == "slot": row["payload"]["remoteSlot"] += 1
                elif mode == "other-room": row["room"] = "elsewhere"
                elif mode == "other-leg": row["payload"]["caseId"] = "gun_10_client"
                elif mode == "bad-source-template": cap["payload"]["template"] += 1
                elif mode == "sent-only": r["client"].remove(row); r["client"].remove(draw)
                elif mode == "draw-only": r["client"].remove(row)
                elif mode == "missing-child":
                    r["host"].remove(cap)
                    r["client"].remove(row)
                    r["client"].remove(draw)
                elif mode == "no-sent": r["host"].remove(of(r, "host", "shot_sent")[0])
                elif mode in ("one-gen-many", "one-wire-many"):
                    vals = dict(cap["payload"]); del vals["caseId"]
                    vals["wire" if mode == "one-gen-many" else "borrowGen"] += 200
                    add(r, "host", "gun_stop", "shot_capture", **vals)
                elif mode in ("dup", "visual-conflict"):
                    more = copy.deepcopy(row)
                    if mode == "visual-conflict": more["payload"]["visual"] -= 99
                    r["client"].insert(r["client"].index(row) + 1, more)
                    for n, e in enumerate(r["client"], 1): e["seq"] = n
                elif mode == "wrong-frame": draw["frame"] += 99
                elif mode == "wrong-phase": draw["payload"]["phase"] = "tail"
                elif mode == "late-candidate": row["frame"] += 200
                else: add(r, "client", "shot77_candidate", "shot_visual_retired", wire=5, visual=-5)
                z = grade(r)
                self.assertEqual("RED", z["status"], z["issues"])
                if mode == "one-gen-many": self.assertIn("CONCURRENT_SOURCE_WIRES", str(z["issues"]))

    def test_no_edge_second_wire_is_not_a_birth(self):
        r = gun_rows(births=1, hits=2)
        add(r, "host", "gun_stop", "shot_capture", instance=102, borrowGen=2, wire=2, template=10)
        self.assertEqual("RED", grade(r)["status"])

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
            drawing=True, phase="fire", generation=8, renderer=-600-wire, vertices=36,
            epoch=0, effectiveIndices=6)["frame"] = fire["frame"]
        add(r, "client", "tail_begin", "mesh_end", ownerSlot=0, wire=wire, part=2, epoch=1)
    root_trail = registered_trail(r, 101, 1, 27, -77, filter_id=-45)
    registered_trail_end(r, root_trail)
    return r, fire


class Attachments(unittest.TestCase):
    def test_l5_chain_needs_admission_unique_receiver_and_exact_parent_route(self):
        for mode in ("shot","shadow","unbound","foreign","reused","no-end","dual","wrong-gen","shadow-no-op","wrong-parent",
                     "split-gen","same-shadow-renderer","same-shot-renderer","empty","no-indices","no-vertices"):
            with self.subTest(mode=mode):
                r,fire=attachment_leg()
                src=of(r,"host","mesh_source_wire")[0]["payload"];src["part"]=33
                view=next(x for x in of(r,"client","mesh_view") if x["payload"]["key"]==71)
                end=next(x for x in of(r,"client","mesh_end") if x["payload"]["wire"]==71)
                view["payload"]["part"]=33;end["payload"]["part"]=33
                of(r,"client","shot_visual")[0]["payload"]["renderer"] = view["payload"]["renderer"] if mode=="same-shot-renderer" else -402
                if mode in ("empty","no-indices"): view["payload"]["effectiveIndices"]=0
                if mode in ("empty","no-vertices"): view["payload"]["vertices"]=0
                if mode!="unbound":
                    add(r,"host","gun_stop","chain_mesh_birth",actorSlot=0,part=33,leaseEpoch=1,
                        sourceShot=101 if mode!="foreign" else 999,borrowGen=1,meshWire=71,filter=-85)
                if mode=="reused":add(r,"host","gun_stop","chain_mesh_conflict",meshWire=71)
                if mode=="no-end":r["client"].remove(end)
                if mode=="dual":
                    cp=dict(view,payload=dict(view["payload"],renderer=-777));r["client"].insert(r["client"].index(end),cp)
                if mode in ("shadow","shadow-no-op","wrong-parent","split-gen","same-shadow-renderer"):
                    r["host"].remove(of(r,"host","shot_source_wire")[0]);r["client"].remove(of(r,"client","shot_visual")[0])
                    of(r,"client","client_sync_witness")[0]["payload"].update(route="shadow_projectile",entityId=-702,visualId=-702)
                    fire["payload"].update(shot77=0,shadow=1)
                    if mode!="shadow-no-op":add(r,"host","gun_stop","chain_source_operation",actorSlot=0,sourceShot=101,borrowGen=1,operationId=7)
                    add(r,"client","tail_begin","chain_shadow_birth",ownerSlot=0,instance=-702,borrowGen=5,operationId=7)
                    q=add(r,"client","tail_begin","shot_view",instance=-702,object=-3702,phase="fire",drawing=True,renderer=-402,
                          chainBorrowGen=4 if mode=="wrong-parent" else 5)
                    q["frame"]=fire["frame"];q["payload"]["kind"]="Projectile"
                    if mode=="same-shadow-renderer": q["payload"]["renderer"]=view["payload"]["renderer"]
                    if mode=="split-gen":
                        alt=add(r,"client","tail_begin","shot_view")
                        alt["frame"]=q["frame"];alt["payload"].update(q["payload"],chainBorrowGen=6)
                if mode=="wrong-gen":view["payload"]["generation"]=0
                got=grade(r)
                self.assertEqual("GREEN" if mode in ("shot","shadow") else "RED",got["status"],got["issues"])
                expected = {"split-gen":"CHAIN_SHADOW_BORROW_CONFLICT",
                            "same-shadow-renderer":"CHAIN_PARENT_RENDERER_UNPROVEN",
                            "same-shot-renderer":"CHAIN_PARENT_RENDERER_UNPROVEN",
                            "empty":"CHAIN_DRAW_GEOMETRY_UNPROVEN","no-indices":"CHAIN_DRAW_GEOMETRY_UNPROVEN",
                            "no-vertices":"CHAIN_DRAW_GEOMETRY_UNPROVEN"}
                if mode in expected:
                    self.assertIn(expected[mode], str(got["issues"]))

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
        lifetime = ("ownerSlot", "sourceShot", "borrowGen", "trail", "trailEpoch", "boundFilter",
                    "boundWire", "boundPart", "currentFilter", "currentWire", "currentPart",
                    "effectiveIndices", "vertices", "drawing")
        mid = {k: sample[k] for k in lifetime}
        mid.update(phase="settle", observedFrame=sample["observedFrame"]+1, bindingState="retained",
                   ownerVerified=False, wire=0, part=-1, sameGen=False, ownerMatch=False,
                   sourceMatch=True, filterMatch=True)
        add(r, "host", "owned_trail_terminal", "owned_trail_sample", **mid)
        result = grade(r)
        self.assertEqual("GREEN", result["status"], result["issues"])
        r["host"].remove(of(r, "host", "owned_trail_sample")[0])
        self.assertEqual("RED", grade(r)["status"])

    def test_resource_revision_advances_without_identity_change(self):
        r, fire = attachment_leg()
        row = add(r, "client", "mesh_end", "mesh_view", ownerSlot=0, key=71, part=2, primary=False,
                  renderer=-671, drawing=True, phase="fire", generation=9, vertices=36, epoch=0, effectiveIndices=6)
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
