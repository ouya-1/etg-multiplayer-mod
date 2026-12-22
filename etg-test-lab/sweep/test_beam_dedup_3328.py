"""Beam conservation: synthetic two-role legs using RuntimeDiffProbe field shapes."""
import unittest

from sweep_gates import grade_projectile_tail
from test_oracles_3320 import add, ps
from test_perf_outline import gun_rows


def leg(route="shadow_beam", ordinary=0, native_birth=False):
    rows = gun_rows(births=ordinary + int(native_birth), hits=0, provenance=False)
    for kind in ("gun_stop", "owner_quiet"):
        ps(rows, "host", kind)[0].update(beamBirths=1, beamCount=1)
    add(rows, "host", "gun_stop", "beam_enter", instance=-71)
    add(rows, "host", "owner_quiet", "beam_leave", instance=-71)
    def put(role, kind, **fields):
        return add(rows, role, "gun_stop" if role == "host" else "tail_begin", kind, **fields)
    def view(role, inst, obj, kind, renderer=-501):
        phase = "fire"
        frame = next(r["frame"] for r in rows[role] if r["payload"].get("phase") == phase)
        r = put(role, "shot_view", instance=inst, object=obj, renderer=renderer, phase=phase, drawing=True)
        r["payload"]["kind"] = kind
        r["frame"] = frame
        return r
    def hit(route, ent, visual, primary=False):
        return put("client", "client_sync_witness", version=2, pickupObjectId=10, remoteSlot=0,
                   route=route, entityId=ent, visualId=visual, primary=primary)
    if native_birth:
        put("host", "shot_native", instance=-72, gun=10, borrowGen=1)
        view("host", -71, -700, "BasicBeamController")
        view("host", -72, -700, "Projectile")
    fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
    fire["payload"].update(alive=1 + ordinary, drawable=1 + ordinary, shadow=1 + ordinary,
                           mesh79=int(route != "shadow_beam"))
    if route == "shadow_beam":
        hit(route, -11, -501)
        view("client", -11, -100, "BasicBeamController")
    else:
        hit(route, 99, -501, True)
        view("client", -11, -100, "BasicBeamController")
        put("client", "mesh_view", phase="fire", ownerSlot=0, key=99, part=0,
            primary=True, drawing=True, renderer=-501)["frame"] = fire["frame"]
    hit("shadow_projectile", -12, -12)
    projection = view("client", -12, -100, "Projectile")
    for i in range(ordinary):
        hit("shadow_projectile", -20 - i, -20 - i)
        view("client", -20 - i, -200 - i, "Projectile", -600 - i)
    return rows, fire["payload"], projection


def copy_sample(rows, role, source, frame, **changes):
    before = "gun_stop" if role == "host" else "tail_begin"
    row = add(rows, role, before, source["type"])
    row["payload"].update(source["payload"], **changes)
    row["frame"] = frame
    return row


def shared_draw():
    rows, fire, projection = leg("mesh79_primary")
    add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
        pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
    return rows, fire, projection


def p3(rows, kind, *, before="gun_stop", **fields):
    row = add(rows, "host", before, kind)
    p = dict(event=kind, case="gun_10_host", slot=0, frame=row["frame"], **fields)
    if kind == "beam_derived":
        p.update(floor=row["floor"], room=row["room"])
    row["payload"] = p
    return row


def root_view(rows):
    row = add(rows, "host", "gun_stop", "shot_view", instance=-71, object=-700, borrowGen=1,
              renderer=-270, drawing=True, phase="fire")
    row["payload"]["kind"] = "BasicBeamController"
    return row


def bound_leg():
    rows, fire, _ = leg("mesh79_primary")
    root_view(rows)
    p3(rows, "beam_mesh_bind", beamInstance=-71, beamBorrowGen=1,
       meshWire=99, part=0, partRole="main", renderer=-270)
    p3(rows, "beam_mesh_bind", beamInstance=-71, beamBorrowGen=1,
       meshWire=122, part=3, partRole="extra", renderer=-271)
    main = next(r for r in rows["client"] if r["type"] == "mesh_view")
    main["payload"]["vertices"] = 6
    extra = copy_sample(rows, "client", main, main["frame"], key=122, part=3,
                        renderer=-811, primary=False, vertices=8)
    add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
        pickupObjectId=10, route="mesh79_generic", entityId=122, visualId=-811, primary=False)
    fire.update(mesh79=2, drawable=2)
    return rows, main, extra


def bound_child_leg():
    rows, main, extra = bound_leg()
    edge = dict(parentInstance=-71,parentBorrowGen=1,childInstance=-73,childBorrowGen=2)
    p3(rows,"beam_derived",reason="reflected_birth",**edge)
    p3(rows,"beam_mesh_bind",beamInstance=-73,beamBorrowGen=2,meshWire=123,part=4,partRole="child",renderer=-901)
    p3(rows,"beam_derived",before="owner_quiet",reason="destroying",**edge)
    copy_sample(rows,"client",extra,main["frame"],key=123,part=4,renderer=-902)
    fire = next(r["payload"] for r in rows["client"] if r["type"] == "shot_census" and r["payload"].get("phase") == "fire")
    fire.update(mesh79=3,drawable=3)
    return rows, fire


class BeamDedup(unittest.TestCase):
    def grade(self, rows):
        return grade_projectile_tail(rows, 10, "host")
    def test_derived_beam_requires_root_scope_generation_and_retirement(self):
        for damage in ("none", "room", "generation", "orphan", "leave", "no_root_gen", "wrong_root_gen",
                       "conflicting_views", "missing_source_bind", "missing_child_draw"):
            rows, _, projection = leg()
            root = root_view(rows)
            if damage == "no_root_gen": del root["payload"]["borrowGen"]
            if damage == "wrong_root_gen": root["payload"]["borrowGen"] = 43
            if damage == "conflicting_views": copy_sample(rows, "host", root, root["frame"], borrowGen=43)
            edge = dict(parentInstance=-71, parentBorrowGen=1, childInstance=-73, childBorrowGen=2)
            child = p3(rows, "beam_derived", reason="subbeam_birth", **edge)
            if damage != "leave":
                p3(rows, "beam_derived", before="owner_quiet", reason="destroying", **edge)
            if damage != "missing_source_bind":
                p3(rows, "beam_mesh_bind", beamInstance=-73, beamBorrowGen=2, meshWire=123, part=4,
                   partRole="child", renderer=-901)
            if damage != "missing_child_draw":
                add(rows, "client", "tail_begin", "mesh_view", key=123, part=4, phase="fire", ownerSlot=0,
                    primary=False, renderer=-902, vertices=6, drawing=True)["frame"] = projection["frame"]
            if damage in ("missing_source_bind", "missing_child_draw"):
                # An unrelated peer beam restores exactly the expected *count*.
                add(rows, "client", "tail_begin", "client_sync_witness", route="shadow_beam", entityId=-18,
                    visualId=-502, version=2, remoteSlot=0, pickupObjectId=10)
            if damage == "room": child["payload"]["room"] = "wrong"
            if damage == "generation": del child["payload"]["childBorrowGen"]
            if damage == "orphan": child["payload"]["parentBorrowGen"] = 99
            z = self.grade(rows)
            self.assertEqual(z["status"] == "GREEN", damage == "none", z["issues"])
            if damage != "none":
                self.assertEqual("RED", z["status"])
                code = ("BEAM_PART_RECEIVER_UNPROVEN" if damage in ("missing_source_bind", "missing_child_draw")
                        else "INVALID_DERIVED_BEAM")
                self.assertIn(code, str(z["issues"]))

    def grade_root_view_at(self, anchor_type, *, after=False):
        rows, _ = bound_child_leg()
        host = rows["host"]
        view, = (r for r in host if r["type"] == "shot_view")
        anchor = next(r for r in host if r["type"] == anchor_type)
        host.remove(view)
        host.insert(host.index(anchor) + int(after), view)
        view["frame"] = anchor["frame"]
        for seq, row in enumerate(host, 1):
            row["seq"] = seq
        return self.grade(rows)

    def test_root_view_same_frame_before_enter_is_not_evidence(self):
        z = self.grade_root_view_at("beam_enter")
        self.assertEqual("RED", z["status"], z["issues"])
        self.assertIn("INVALID_DERIVED_BEAM", str(z["issues"]))
        self.assertFalse(z["witness"].get("verifiedDerivedBeams"))

    def test_root_view_same_frame_after_leave_is_not_evidence(self):
        z = self.grade_root_view_at("beam_leave", after=True)
        self.assertEqual("RED", z["status"], z["issues"])
        self.assertIn("INVALID_DERIVED_BEAM", str(z["issues"]))
        self.assertFalse(z["witness"].get("verifiedDerivedBeams"))

    def test_root_view_after_bind_inside_same_frame_boundary_is_evidence(self):
        # gun_stop shares the enter frame and follows all bindings; beam_leave is the other edge.
        for anchor in ("gun_stop", "beam_leave"):
            with self.subTest(anchor=anchor):
                z = self.grade_root_view_at(anchor)
                self.assertEqual("GREEN", z["status"], z["issues"])
                self.assertEqual([(-73, 2)], z["witness"]["verifiedDerivedBeams"])

    def test_exact_same_frame_draw_is_not_set_deduplicated(self):
        for which in (1, 2):
            rows, *views = bound_leg()
            view = views[which-1]
            copy_sample(rows, "client", view, view["frame"])
            z = self.grade(rows)
            self.assertEqual("RED", z["status"])
            self.assertIn("CONFLICTING_BEAM_PART_DRAW", str(z["issues"]))

    def test_source_verified_receiver_component_and_draw(self):
        rows, main, extra = bound_leg()
        z = self.grade(rows)
        self.assertEqual("GREEN", z["status"], z["issues"])
        self.assertEqual(1, z["witness"]["conservation"]["remoteEntities"])
        fire = next(x["payload"] for x in rows["client"] if x["type"] == "shot_census"
                    and x["payload"].get("phase") == "fire")
        fire["mesh79"] += 1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))

    def test_unbound_or_orphan_or_missing_receiver_does_not_group(self):
        for damage in ("source", "receiver", "renderer", "geometry", "conflict", "root", "wrongpart"):
            with self.subTest(damage=damage):
                rows, main, extra = bound_leg()
                b = next(x for x in rows["host"] if x["type"] == "beam_mesh_bind"
                         and x["payload"]["partRole"] == "extra")
                if damage == "source": rows["host"].remove(b)
                if damage == "receiver": rows["client"].remove(extra)
                if damage == "geometry": extra["payload"]["vertices"] = 0
                if damage == "renderer": extra["payload"].pop("renderer")
                if damage == "conflict": b["payload"]["renderer"] = -270
                if damage == "root": b["payload"]["beamInstance"] = -72
                if damage == "wrongpart": extra["payload"]["part"] = 2
                self.assertEqual("RED", self.grade(rows)["status"])

    def test_nonprimary_child_is_one_distinct_derived_entity(self):
        rows, fire = bound_child_leg()
        z = self.grade(rows)
        self.assertEqual("GREEN",z["status"],z["issues"])
        self.assertEqual((2,2),tuple(z["witness"]["conservation"][k] for k in ("remoteBeams","remoteEntities")))
        fire["mesh79"] += 1
        self.assertEqual("RED",self.grade(rows)["status"])

    def test_concurrent_and_cross_frame_draw_divergence(self):
        for damage in ("duplicate", "fork", "orphan_frame"):
            rows, main, extra = bound_leg()
            frame = main["frame"] + (damage != "duplicate")
            if damage == "fork":
                copy_sample(rows, "client", main, frame)
            copy_sample(rows, "client", extra, frame,
                        renderer=extra["payload"]["renderer"] if damage == "orphan_frame" else -888)
            z = self.grade(rows)
            self.assertEqual("RED", z["status"], z["issues"])
            self.assertGreater(z["witness"]["conservation"]["remoteEntities"], 1)
    def test_same_native_gameobject(self):
        rows, _, _ = leg(native_birth=True)
        result = self.grade(rows)
        self.assertEqual(result["status"], "GREEN", result["issues"])
        c = result["witness"]["conservation"]
        self.assertEqual((1, 1, 1), (c["ownerBeamAliases"], c["remoteBeamAliases"], c["remoteEntities"]))
    def test_mesh_and_ordinary(self):
        for route in ("mesh79_primary", "mesh79_generic", "shadow_beam"):
            with self.subTest(route=route):
                rows, fire, _ = leg(route, ordinary=1)
                result = self.grade(rows)
                self.assertEqual("GREEN", result["status"], result["issues"])
                self.assertEqual(2, result["witness"]["conservation"]["remoteEntities"])
                fire["shot77"] = 1
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))
    def test_distinct_native_object(self):
        rows, _, p = leg()
        p["payload"]["object"] = -101
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))
        self.assertEqual("RED", self.grade(rows)["status"])
    def test_unidentified_or_different_frame(self):
        for field in ("instance", "object", "frame"):
            rows, _, p = leg()
            (p if field == "frame" else p["payload"]).pop(field)
            self.assertEqual("RED", self.grade(rows)["status"])
    def test_two_wires_never_collapse(self):
        rows, fire, _ = leg("mesh79_generic")
        fire["mesh79"] = 2
        for kind in ("client_sync_witness", "mesh_view"):
            old = next(r for r in rows["client"] if r["type"] == kind)
            duplicate = dict(old, payload=dict(old["payload"]))
            duplicate["payload"]["key" if kind == "mesh_view" else "entityId"] = 100
            rows["client"].insert(rows["client"].index(old) + 1, duplicate)
        out = self.grade(rows)
        self.assertEqual("RED", out["status"])
        self.assertEqual(2, out["witness"]["conservation"]["remoteBeams"])
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(out["issues"]))
    def test_two_independent_native_beams(self):
        rows, _, _ = leg()
        add(rows, "client", "tail_begin", "client_sync_witness", route="shadow_beam",
            version=2, pickupObjectId=10, remoteSlot=0, entityId=-41, visualId=-541)
        out = self.grade(rows)
        self.assertEqual("RED", out["status"])
        self.assertIn("BEAM_COUNT_MISMATCH", str(out["issues"]))
        self.assertEqual(2, out["witness"]["conservation"]["remoteBeams"])

    def test_mixed_routes_in_same_census(self):
        rows, fire, _ = leg("shadow_beam", ordinary=1)
        frame = next(r["frame"] for r in rows["client"] if r["payload"] is fire)
        for key, route in ((30, "mesh79_primary"), (31, "mesh79_generic")):
            add(rows, "host", "gun_stop", "beam_enter", instance=key + 700)
            add(rows, "host", "owner_quiet", "beam_leave", instance=key + 700)
            add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
                pickupObjectId=10, route=route, primary=True, entityId=key, visualId=-800-key)
            add(rows, "client", "tail_begin", "mesh_view", key=key, part=0, phase="fire",
                ownerSlot=0, primary=True, drawing=True, renderer=-800-key)["frame"] = frame
        for kind in ("gun_stop", "owner_quiet"):
            ps(rows, "host", kind)[0].update(beamCount=3, beamBirths=3)
        fire.update(mesh79=2, alive=4, drawable=4)
        out = self.grade(rows)
        self.assertEqual("GREEN", out["status"], out["issues"])
        self.assertEqual(4, out["witness"]["conservation"]["remoteEntities"])
        fire["mesh79"] += 1
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(self.grade(rows)["issues"]))

    def test_native_and_mesh_same_draw(self):
        rows, _, _ = leg("mesh79_primary")
        hit = add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
                  pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
        out = self.grade(rows)
        self.assertEqual("GREEN", out["status"], out["issues"])
        self.assertEqual(1, out["witness"]["conservation"]["remoteEntities"])
        hit["payload"]["visualId"] -= 1  # distinct draw, no cross-route credit
        self.assertIn("BEAM_COUNT_MISMATCH", str(self.grade(rows)["issues"]))

    def test_same_then_different_renderer(self):
        for mesh_renderer, expected in ((-501, "GREEN"), (-777, "RED")):
            with self.subTest(mesh_renderer=mesh_renderer):
                rows, fire, _ = leg("mesh79_primary")
                add(rows, "client", "tail_begin", "client_sync_witness", version=2,
                    remoteSlot=0, pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
                original = [r for r in rows["client"] if r["frame"] == 7
                            and r["type"] in ("shot_census", "mesh_view", "shot_view")]
                self.assertEqual(4, len(original))
                for old in original:
                    payload = dict(old["payload"])
                    payload.pop("caseId")
                    if old["type"] == "mesh_view":
                        payload["renderer"] = mesh_renderer
                    if old["type"] == "shot_census" and mesh_renderer != -501:
                        payload.update(alive=2, drawable=2)
                    row = add(rows, "client", "tail_begin", old["type"])
                    row["payload"].update(payload)
                    row["frame"] = 8
                result = self.grade(rows)
                self.assertEqual(expected, result["status"], result["issues"])
                if expected == "RED":
                    self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))
                    self.assertEqual(2, result["witness"]["conservation"]["remoteBeams"])

    def test_hidden_child_is_not_an_additional_draw(self):
        for kind in ("shot_view", "mesh_view"):
            for is_drawing in (False, True):
                with self.subTest(kind=kind, drawing=is_drawing):
                    rows, _, _ = shared_draw()
                    source = next(r for r in rows["client"] if r["type"] == kind)
                    copy_sample(rows, "client", source, source["frame"], renderer=-888, drawing=is_drawing)
                    result = self.grade(rows)
                    self.assertEqual("RED" if is_drawing else "GREEN", result["status"], result["issues"])
                    self.assertEqual(2 if is_drawing else 1, result["witness"]["conservation"]["remoteBeams"])
                    if is_drawing:
                        self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))

    def test_hidden_view_alone_cannot_prove_a_shared_draw(self):
        for kind in ("shot_view", "mesh_view"):
            rows, _, _ = shared_draw()
            source = next(r for r in rows["client"] if r["type"] == kind)
            source["payload"].update(drawing=False, renderer=None)
            result = self.grade(rows)
            self.assertEqual("RED", result["status"], result["issues"])
            self.assertEqual(2, result["witness"]["conservation"]["remoteBeams"])
            self.assertNotIn("INVALID_COUNT_IDENTITY", str(result["issues"]))

    def test_probe_no_renderer_is_inert_and_keeps_peak_caps(self):
        rows, fire, projection = shared_draw()
        control = self.grade(rows)
        self.assertEqual("GREEN", control["status"], control["issues"])
        # TraceNativeView emits only these fields when there are no renderers.
        sample = add(rows, "client", "tail_begin", "shot_view", phase="fire", instance=-312,
                     object=-313, position="(0.0, 0.0, 0.0)", renderer=None)
        sample["payload"]["kind"] = "Projectile"
        sample["frame"] = projection["frame"]
        self.assertNotIn("drawing", sample["payload"])
        result = self.grade(rows)
        self.assertEqual("GREEN", result["status"], result["issues"])
        self.assertEqual(control["witness"]["conservation"], result["witness"]["conservation"])
        for field in ("shadow", "shot77", "mesh79"):
            with self.subTest(cap=field):
                fire[field] += 1
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(result["issues"]))
                fire[field] -= 1

    def test_probe_no_renderer_cannot_establish_shared_draw(self):
        rows, _, _ = shared_draw()
        beam = next(p for p in ps(rows, "client", "shot_view") if p["kind"] == "BasicBeamController")
        beam.update(renderer=None, position="(0.0, 0.0, 0.0)")
        del beam["drawing"]
        result = self.grade(rows)
        self.assertEqual("RED", result["status"], result["issues"])
        self.assertEqual(2, result["witness"]["conservation"]["remoteBeams"])
        self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))
        self.assertNotIn("INVALID_COUNT_IDENTITY", str(result["issues"]))

    def test_view_sentinel_does_not_excuse_malformed_fields(self):
        missing = object()
        controls = [(None, True)] + [(bad, missing) for bad in (0, True, False, [], {}, "17")]
        controls += [(renderer, bad) for renderer in (None, -501, missing)
                     for bad in (None, 0, 1, "false", [], {})]
        for kind in ("shot_view", "mesh_view"):
            for renderer, drawing in controls:
                with self.subTest(kind=kind, renderer=renderer, drawing=drawing):
                    rows, _, _ = shared_draw()
                    source = next(r for r in rows["client"] if r["type"] == kind)
                    sample = copy_sample(rows, "client", source, source["frame"])["payload"]
                    for field, value in (("renderer", renderer), ("drawing", drawing)):
                        if value is missing:
                            sample.pop(field)
                        else:
                            sample[field] = value
                    result = self.grade(rows)
                    self.assertEqual("RED", result["status"], result["issues"])
                    self.assertIn("INVALID_COUNT_IDENTITY", str(result["issues"]))

    def test_integrated_body_and_count_reasons_are_independent(self):
        for field, expected in (("renderer", {"BODY_TRACE_INVALID", "INVALID_COUNT_IDENTITY"}),
                                ("object", {"INVALID_COUNT_IDENTITY"}),
                                ("borrowGen", {"BODY_TRACE_INVALID"})):
            with self.subTest(field=field):
                rows, _, _ = shared_draw()
                ps(rows, "client", "shot_view")[0][field] = []
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                codes = {i["detail"].split()[0] for i in result["issues"] if i["status"] == "RED"}
                self.assertEqual(expected, codes & {"BODY_TRACE_INVALID", "INVALID_COUNT_IDENTITY"})

    def test_independent_shot_view_faults_in_either_order(self):
        for first, second, expected in (
                ("object", "borrowGen", ["INVALID_COUNT_IDENTITY", "BODY_TRACE_INVALID"]),
                ("borrowGen", "object", ["BODY_TRACE_INVALID", "INVALID_COUNT_IDENTITY"])):
            with self.subTest(first=first):
                rows, _, _ = shared_draw()
                a, b = [r for r in rows["client"] if r["type"] == "shot_view"]
                self.assertLess(a["seq"], b["seq"])
                a["payload"][first] = []
                b["payload"][second] = []
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertEqual({}, result["witness"])
                self.assertEqual([{"status": "RED", "detail": f"{code} client shot_view seq={r['seq']}"}
                                  for code, r in zip(expected, (a, b))], result["issues"])

    def test_bad_armed_row_does_not_mask_beam_and_view_faults(self):
        for invalid_seq in (False, True):
            with self.subTest(invalid_seq=invalid_seq):
                rows, _, _ = shared_draw()
                armed = next(r for r in rows["host"] if r["type"] == "gun_armed")
                beam = next(r for r in rows["host"] if r["type"] == "beam_enter")
                self.assertLess(armed["seq"], beam["seq"])
                if invalid_seq:
                    armed["seq"] = []
                else:
                    armed["payload"]["actorSlot"] = []
                beam["payload"]["instance"] = []
                ps(rows, "client", "shot_view")[0]["object"] = []
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertEqual({}, result["witness"])
                where = "invalid seq" if invalid_seq else f"seq={armed['seq']}"
                self.assertEqual([
                    {"status": "RED", "detail": "BODY_TRACE_INVALID host gun_armed " + where},
                    {"status": "RED", "detail": f"INVALID_COUNT_IDENTITY host beam_enter seq={beam['seq']}"},
                    {"status": "RED", "detail": "BEAM_EVENT_MISMATCH host"}], result["issues"])

    def test_scalar_beam_mismatch_and_bad_object_in_either_order(self):
        for field, wrong in (("actor", "client"), ("pickupObjectId", 11), ("actorSlot", 1),
                             ("run", "other-run"), ("roomKey", "other-room")):
            for view_first in (False, True):
                for bad_armed in (False, True):
                    with self.subTest(field=field, view_first=view_first, bad_armed=bad_armed):
                        rows, _, _ = leg(native_birth=True)
                        host = rows["host"]
                        beam = next(r for r in host if r["type"] == "beam_enter")
                        view = next(r for r in host if r["type"] == "shot_view")
                        self.assertEqual(-71, beam["payload"]["instance"])
                        beam["payload"][field] = wrong
                        view["payload"]["object"] = []
                        if view_first:
                            i, j = host.index(beam), host.index(view)
                            host[i], host[j] = view, beam
                            view["seq"], beam["seq"] = beam["seq"], view["seq"]
                        self.assertEqual(view_first, view["seq"] < beam["seq"])
                        expected = ["BEAM_EVENT_MISMATCH host",
                                    f"INVALID_COUNT_IDENTITY host shot_view seq={view['seq']}"]
                        if view_first:
                            expected.reverse()
                        if bad_armed:
                            armed = next(r for r in host if r["type"] == "gun_armed")
                            armed["payload"]["actorSlot"] = []
                            expected.insert(0, f"BODY_TRACE_INVALID host gun_armed seq={armed['seq']}")
                        result = self.grade(rows)
                        self.assertEqual(("RED", {}), (result["status"], result["witness"]))
                        self.assertEqual([{"status": "RED", "detail": e} for e in expected], result["issues"])

    def test_earlier_same_object_does_not_hide_later_split(self):
        for role in ("host", "client"):
            for change in ({}, {"object": -909}, {"renderer": -888}):
                with self.subTest(role=role, change=change):
                    rows, _, _ = leg(ordinary=1, native_birth=True)
                    originals = [r for r in rows[role] if r["type"] == "shot_view"][:2]
                    frame = originals[0]["frame"] + 1
                    for r in originals:
                        copy_sample(rows, role, r, frame, **(change if r["payload"]["kind"] == "Projectile" else {}))
                    if role == "client":
                        census = next(r for r in rows[role] if r["type"] == "shot_census"
                                      and r["payload"].get("phase") == "fire")
                        # A second census inside its raw cap: only identity history
                        # can catch the bogus lifetime discount.
                        copy_sample(rows, role, census, frame, shadow=1, drawable=1, alive=1)
                    result = self.grade(rows)
                    key = "ownerBeamAliases" if role == "host" else "remoteBeamAliases"
                    self.assertEqual(0 if change else 1, result["witness"]["conservation"][key])
                    self.assertEqual("RED" if change else "GREEN", result["status"], result["issues"])
                    if change:
                        self.assertIn("SHOT_COUNT_MISMATCH", str(result["issues"]))

    def test_hidden_identity_values_and_null_sentinel(self):
        fields = (("shot_view", "instance"), ("shot_view", "object"), ("shot_view", "renderer"),
                  ("mesh_view", "key"), ("mesh_view", "renderer"))
        for kind, field in fields:
            for value in ([], {}, False, True, "17", 0, None, -777):
                with self.subTest(kind=kind, field=field, value=value):
                    rows, _, _ = shared_draw()
                    source = next(r for r in rows["client"] if r["type"] == kind)
                    # A separate hidden renderer must not invalidate a good draw.
                    # For object/instance/key, use the actual identity as the valid control.
                    valid = (type(value) is int and value != 0) or (field == "renderer" and value is None)
                    actual = source["payload"][field] if valid and field != "renderer" else value
                    copy_sample(rows, "client", source, source["frame"], drawing=False, **{field: actual})
                    result = self.grade(rows)
                    self.assertEqual("GREEN" if valid else "RED", result["status"], result["issues"])
                    self.assertEqual(not valid, "INVALID_COUNT_IDENTITY" in str(result["issues"]))

    def test_malformed_beam_enter(self):
        for value in (None, [], {}, True, "17", 0):
            with self.subTest(value=value):
                rows, _, _ = leg(native_birth=True)
                ps(rows, "host", "beam_enter")[0]["instance"] = value
                result = self.grade(rows)
                self.assertEqual("RED", result["status"], result["issues"])
                self.assertIn("BEAM_EVENT_MISMATCH", str(result["issues"]))

    def test_malformed_join_fields(self):
        for role, kind, field in (("host", "shot_native", "instance"),
                ("client", "client_sync_witness", "entityId"), ("client", "client_sync_witness", "visualId"),
                ("client", "shot_view", "object"), ("client", "shot_view", "instance"),
                ("client", "shot_view", "renderer"), ("client", "mesh_view", "key"),
                ("client", "mesh_view", "renderer")):
            for value in (None, [], {}, True, "99", 0):
                with self.subTest(role=role, kind=kind, field=field, value=value):
                    rows, _, _ = leg("mesh79_primary", native_birth=True)
                    ps(rows, role, kind)[0][field] = value
                    result = self.grade(rows)
                    self.assertEqual("RED", result["status"], result["issues"])

    def test_generic_without_renderer_cannot_certify_same_draw(self):
        # RuntimeDiffProbe's generic receiver emits mesh_view without renderer.
        rows, _, _ = leg("mesh79_generic")
        ps(rows, "client", "mesh_view")[0].pop("renderer")
        add(rows, "client", "tail_begin", "client_sync_witness", version=2, remoteSlot=0,
            pickupObjectId=10, route="shadow_beam", entityId=-11, visualId=-501)
        result = self.grade(rows)
        self.assertEqual("RED", result["status"], result["issues"])
        self.assertIn("BEAM_COUNT_MISMATCH", str(result["issues"]))

    def test_generic_not_primary(self):
        rows, _, _ = leg("mesh79_generic")
        ps(rows, "client", "client_sync_witness")[0]["primary"] = False
        self.assertEqual("RED", self.grade(rows)["status"])


if __name__ == "__main__":
    unittest.main()
