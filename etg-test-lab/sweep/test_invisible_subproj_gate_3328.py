"""Independent per-wire native/remote evidence; no gun-specific exceptions."""
import unittest

from sweep_gates import grade_projectile_tail, trail_ownership, wire_body_contract
from test_perf_outline import gun_rows
from test_oracles_3320 import add, registered_trail, registered_trail_end


def event(kind, **payload):
    return dict(type=kind, frame=42, payload=payload)


def traced(visible=0):
    owner, peer = [], []
    for i in range(visible + 1):
        draw = i < visible
        w, instance = i + 1, -100 - i
        tm = 43 if draw else -1
        owner.extend([
            event("shot_native", instance=instance, borrowGen=7, gun=43, sprite=draw, drawing=draw),
            event("shot_capture", instance=instance, borrowGen=7, wire=w, template=tm, flags=int(draw)),
            event("shot_sent", wire=w),
            event("shot_view", instance=instance, renderer=100 + i, drawing=True) if draw
            else event("shot_view", instance=instance, renderer=None)])
        peer.append(event("shot_visual", wire=w, template=tm, visual=-w, shell=not draw, drawing=draw))
        if draw:
            peer.append(event("client_sync_witness", route="shot77", entityId=w, visualId=-w))
    return owner, peer


class WireBodies(unittest.TestCase):
    def grade(self, owner, peer, births=1):
        return wire_body_contract(owner, peer, 43, births)

    def test_proven_hidden(self):
        self.assertEqual(self.grade(*traced()), dict(status="GREEN", hiddenWires=[1], expectedVisible=0))

    def test_any_white_sample_fails_even_if_hidden_later(self):
        a, b = traced()
        b.insert(0, event("shot_visual", **dict(b[0]["payload"], drawing=True)))
        self.assertEqual(self.grade(a, b)["reason"], "UNEXPECTED_VISIBLE_BODY")

    def test_visible_child_with_missing_remote(self):
        a, b = traced()
        a[-1]["payload"].update(renderer=71, drawing=True)
        self.assertEqual(self.grade(a, b)["status"], "YELLOW")  # enabled is not geometry
        a[1]["payload"]["flags"] = 1
        self.assertEqual(self.grade(a, b)["reason"], "MISSING_VISIBLE_BODY")  # never excuse lost visible output
        a[0]["payload"].update(sprite=True, drawing=True)
        self.assertEqual(self.grade(a, b)["reason"], "MISSING_VISIBLE_BODY")

    def test_unknown_is_not_zero_or_permission(self):
        for kind, key in [("shot_view", "renderer"), ("shot_capture", "borrowGen"),
                          ("shot_capture", "flags"), ("shot_native", "drawing"),
                          ("shot_visual", "drawing"), ("shot_visual", "shell")]:
            with self.subTest(kind=kind, key=key):
                a, b = traced()
                del next(r["payload"] for r in a + b if r["type"] == kind)[key]
                self.assertEqual(self.grade(a, b)["status"], "YELLOW")
        a, b = traced()
        a[-1]["frame"] -= 1
        a.append(event("shot_census", drawable=0, hidden=1))
        self.assertEqual(self.grade(a, b)["status"], "YELLOW")

    def test_six_visible_plus_hidden_requires_every_visible_wire(self):
        a, b = traced(6)
        self.assertEqual(self.grade(a, b, 7), dict(status="GREEN", hiddenWires=[7], expectedVisible=6))
        b = [r for r in b if r["payload"].get("wire", r["payload"].get("entityId")) != 3]
        self.assertEqual(self.grade(a, b, 7), dict(status="RED", reason="MISSING_VISIBLE_BODY", wire=3))

    def mixed(self, visible=6):
        rows = gun_rows(births=visible + 1, hits=visible, provenance=False)
        a, b = traced(visible)
        for role, extras, anchor in (("host", a, "gun_stop"), ("client", b, "tail_begin")):
            stream = rows[role]
            stream[:] = [r for r in stream if r["type"] != "client_sync_witness"]
            at = next(i for i, r in enumerate(stream) if r["type"] == anchor)
            for r in extras:
                p = r["payload"]
                p.update(caseId="gun_10_host")
                r.update(floor=1, room="room", tMonoMs=stream[at]["tMonoMs"])
                if p.get("gun") == 43:
                    p["gun"] = 10
                if p.get("template") == 43:
                    p["template"] = 10
                if r["type"] == "client_sync_witness":
                    p.update(version=2, remoteSlot=0, pickupObjectId=10)
            stream[at:at] = extras
            for i, r in enumerate(stream):
                r["seq"] = i + 1
        return rows

    def check(self, rows, status, reason=None):
        result = grade_projectile_tail(rows, 10, "host")
        self.assertEqual(result["status"], status, result["issues"])
        if reason:
            self.assertIn(reason, str(result["issues"]))
        return result

    def test_formal_mixed_exact_count_and_tail_veto(self):
        rows = self.mixed()
        result = self.check(rows, "GREEN")
        self.assertEqual(result["witness"]["conservation"]["expectedVisible"], 6)
        next(r for r in rows["client"] if r["payload"].get("phase") == "late")["payload"]["alive"] = 1
        self.check(rows, "RED", "RESIDUAL_PROJECTILE")

    def test_formal_lost_visible_body_not_excused(self):
        rows = self.mixed()
        rows["client"][:] = [r for r in rows["client"] if r["payload"].get("wire", r["payload"].get("entityId")) != 3]
        self.check(rows, "RED", "MISSING_VISIBLE_BODY")

    def drawing_shell(self):
        rows = self.mixed(1)
        p = next(r["payload"] for r in rows["client"] if r["type"] == "shot_visual" and r["payload"]["shell"])
        p["drawing"] = True
        hit = next(r for r in rows["client"] if r["type"] == "client_sync_witness")
        rows["client"].insert(rows["client"].index(hit) + 1, dict(hit, payload=dict(hit["payload"], entityId=2, visualId=-2)))
        for j, r in enumerate(rows["client"]):
            r["seq"] = j + 1
        return rows

    def test_formal_production_cannot_attest_geometry(self):
        rows = self.drawing_shell()
        next(r["payload"] for r in rows["host"] if r["type"] == "shot_capture" and r["payload"]["wire"] == 2)["flags"] = 1
        view = next(r["payload"] for r in rows["host"] if r["type"] == "shot_view" and r["payload"]["renderer"] is None)
        view.update(renderer=90, drawing=True)  # enabled child, no vertex/particle evidence
        self.check(rows, "YELLOW", "BODY_GEOMETRY_UNPROVEN")

    def test_formal_orphan_shell_with_valid_identity(self):
        rows = self.drawing_shell()
        rows["host"][:] = [r for r in rows["host"] if not (r["type"] in ("shot_native","shot_capture","shot_view")
                                                           and r["payload"].get("instance") == -101)]
        self.assertNotEqual(grade_projectile_tail(rows, 10, "host")["status"], "GREEN")
        self.assertIn("BODY_GEOMETRY_UNPROVEN", str(grade_projectile_tail(rows, 10, "host")["issues"]))

    def test_formal_white_shell_dominates_incomplete_data(self):
        for fault in ("incomplete_sample", "missing_other_capture"):
            with self.subTest(fault=fault):
                rows = self.drawing_shell()
                if fault == "incomplete_sample":
                    v = next(r for r in rows["client"] if r["type"]=="shot_visual" and r["payload"]["shell"])
                    rows["client"].insert(rows["client"].index(v), dict(v, payload={k:q for k,q in v["payload"].items() if k!="drawing"}))
                else:
                    rows["host"][:] = [r for r in rows["host"] if not (r["type"]=="shot_capture" and r["payload"]["wire"]==1)]
                self.check(rows, "RED", "UNEXPECTED_VISIBLE_BODY")

    def test_formal_remote_only_neutral_not_skipped(self):
        # A valid source-wire join is identity, not independent source geometry.
        rows = self.drawing_shell()
        for r in rows["host"]:
            if r["type"] == "shot_capture" and r["payload"]["wire"] == 2:
                r["type"] = "shot_source_wire"
                for k in ("template", "flags"):
                    del r["payload"][k]
        rows["host"][:] = [r for r in rows["host"] if not (r["type"] == "shot_view"
                                                            and r["payload"]["instance"] == -101)]
        self.check(rows, "YELLOW", "BODY_GEOMETRY_UNPROVEN")

    def test_formal_visible_count_needs_bound_view(self):
        rows = self.mixed()
        rows["host"][:] = [r for r in rows["host"] if not (r["type"] == "shot_view"
                                                            and r["payload"]["instance"] == -100)]
        self.check(rows, "RED", "SHOT_COUNT_MISMATCH")
        self.assertIn("BODY_GEOMETRY_UNPROVEN", str(grade_projectile_tail(rows, 10, "host")["issues"]))

    def test_formal_invalid_event_envelope(self):
        for bad in (None, [], {}, True, 1.5):
            with self.subTest(bad=bad):
                rows = self.mixed(1)
                next(r for r in rows["host"] if r["type"] == "shot_capture")["payload"] = bad
                if bad == {}:
                    # An untagged empty object is outside the case; other evidence fails closed.
                    self.assertNotEqual(grade_projectile_tail(rows, 10, "host")["status"], "GREEN")
                else:
                    self.check(rows, "RED", "BODY_TRACE_INVALID")

    def test_formal_malformed_types_fail_closed(self):
        fields = [("host","shot_native","instance"), ("host","shot_capture","wire"), ("host","shot_capture","borrowGen"),
                  ("host","shot_capture","flags"), ("host","shot_sent","wire"), ("client","shot_visual","wire"),
                  ("client","shot_visual","visual"), ("client","client_sync_witness","entityId")]
        for role,kind,key in fields:
            for bad in (None, [], {}, True, 1.5, "1"):
                with self.subTest(role=role, kind=kind, key=key, bad=bad):
                    rows = self.mixed(1)
                    next(r["payload"] for r in rows[role] if r["type"]==kind)[key] = bad
                    self.check(rows, "RED", "BODY_TRACE_INVALID")

    @staticmethod
    def pooled(rows, same_frame):
        # Two real, sequential borrows of one Unity object. The older view
        # schema has no generation; the capture and native rows do.
        for r in rows["host"]:
            p = r["payload"]
            if p.get("instance") == -101:
                p["instance"] = -100
                if "borrowGen" in p:
                    p["borrowGen"] += 1
                if not same_frame:
                    r["frame"] += 1
        return rows

    def test_formal_pooled_generations_are_separate(self):
        for same_frame in (False, True):
            with self.subTest(same_frame=same_frame):
                self.check(self.pooled(self.mixed(1), same_frame), "GREEN")
                red = self.check(self.pooled(self.drawing_shell(), same_frame), "RED", "UNEXPECTED_VISIBLE_BODY")
                self.assertEqual(red["witness"]["wireBody"]["wire"], 2)

    def test_formal_late_prior_borrow_does_not_steal_untagged_view(self):
        for missing in ("gun", "drawing", "sprite", None):
            for white in (False, True):
                with self.subTest(missing=missing, white=white):
                    rows = self.pooled(self.drawing_shell() if white else self.mixed(1), True)
                    host = rows["host"]
                    old = next(r for r in host if r["type"] == "shot_native")
                    view = next(r for r in host if r["type"] == "shot_view" and r["payload"]["renderer"] is None)
                    self.assertNotIn("borrowGen", view["payload"])
                    late = dict(old, payload=old["payload"].copy())
                    if missing:
                        del late["payload"][missing]
                    host.insert(host.index(view), late)
                    for n, r in enumerate(host, 1):
                        r["seq"] = n
                    if white:
                        result = self.check(rows, "RED", "UNEXPECTED_VISIBLE_BODY")
                        self.assertEqual(result["witness"]["wireBody"]["wire"], 2)
                    else:
                        # Duplicate/incomplete evidence cannot clear a clean-looking case.
                        self.assertEqual(grade_projectile_tail(rows, 10, "host")["witness"]["wireBody"]["status"], "YELLOW")

    @staticmethod
    def add_receiver_trail(rows, wire):
        fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
        add(rows, "client", "tail_begin", "mesh_view", ownerSlot=0, key=wire, part=2,
            drawing=True, phase="fire", primary=False, epoch=0, vertices=48,
            renderer=-600-wire, generation=8, effectiveIndices=6)["frame"] = fire["frame"]
        add(rows, "client", "tail_begin", "mesh_end", wire=wire, ownerSlot=0, part=2, epoch=1)

    def test_formal_unbound_trail_is_only_diagnostic(self):
        for mixed, rows, source in ((False, gun_rows(), 101), (True, self.mixed(), -100)):
            with self.subTest(mixed=mixed):
                base = self.check(rows, "GREEN")["witness"]["conservation"]
                native = next(r for r in rows["host"] if r["type"] == "shot_native"
                              and r["payload"].get("instance") == source)
                identity = dict(ownerSlot=0, sourceShot=source, borrowGen=native["payload"]["borrowGen"],
                                trail=-730, trailEpoch=17)
                f, trail_filter = native["frame"], -831
                component = dict(identity, birthFrame=f, birthFilter=trail_filter,
                                 birthRenderer=-1600, bodyRenderer=-1601)
                add(rows, "host", "gun_stop", "trail_component_birth", **component, observedFrame=f)
                unbound = dict(identity, wire=0, part=-1, boundWire=0, boundPart=-1, boundFilter=0,
                               currentWire=0, currentPart=-1, bindingState="missing")
                for frame in (f, f+1):
                    add(rows, "host", "gun_stop", "trail_component_frame", **component, observedFrame=frame,
                        currentFilter=trail_filter, sameFilter=True, effectiveIndices=0,
                        destroyed=False, captured=False, competing=False, drawing=False)
                add(rows, "host", "gun_stop", "owned_trail_sample", **unbound, observedFrame=f+1,
                    phase="fire", ownerVerified=False, currentFilter=trail_filter,
                    effectiveIndices=0, vertices=48, drawing=False)
                add(rows, "host", "gun_stop", "trail_component_frame", **component, observedFrame=f+2,
                    currentFilter=0, sameFilter=False, effectiveIndices=-1, destroyed=True,
                    captured=False, competing=False, drawing=False)
                add(rows, "host", "gun_stop", "owned_trail_terminal", **unbound, observedFrame=f+2,
                    phase="settle", currentFilter=0, effectiveIndices=-1, reason="destroyed")
                result = self.check(rows, "GREEN")
                self.assertEqual(result["witness"]["conservation"], base)
                # Even a remote mesh with its own end and matching frame lacks a
                # positive source-wire binding. The diagnostic buys no peak budget.
                fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
                fire["payload"]["mesh79"] = 2 if mixed else 1
                self.add_receiver_trail(rows, 31)
                self.check(rows, "RED", "REMOTE_PEAK_EXCEEDS_BIRTHS")

    def trail_leg(self, sources, meshes=1, *, distinct_wires=False, distinct_trails=False):
        rows = gun_rows()
        fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
        fire["payload"]["mesh79"] = meshes
        # RuntimeDiffProbe.Census: all owned-trail payload fields, identical
        # owner frame and monotonic timestamp, with real, already-born sources.
        # Borrow generations are assigned globally, not per instance.
        for r in rows["host"]:
            if r["type"] in ("shot_native", "shot_source_wire"):
                r["payload"]["borrowGen"] = r["payload"]["instance"] - 100
        live = {}
        for src in sources:
            if src in live:
                # Repeated observations do not create a second birth or registration.
                sample = {k: v for k, v in live[src]["payload"].items() if k != "caseId"}
                add(rows, "host", "gun_stop", "owned_trail_sample", **sample)
            else:
                wire = 32 if distinct_wires and src == 102 else 31
                trail = -729 if distinct_trails and src == 102 else -730
                live[src] = registered_trail(rows, src, src-100, wire, trail)
        for sample in live.values():
            registered_trail_end(rows, sample)
        self.add_receiver_trail(rows, 31)
        if distinct_wires:
            self.add_receiver_trail(rows, 32)
        return rows

    def test_formal_simultaneous_trail_source_conflict(self):
        for sources, want, peak, conflict in (
                ((), "RED", True, False), ((101,), "GREEN", False, False),
                ((102,), "GREEN", False, False), ((101, 101), "GREEN", False, False),
                ((101, 102), "RED", True, True), ((102, 101), "RED", True, True)):
            with self.subTest(sources=sources):
                rows = self.trail_leg(sources)
                result = self.check(rows, want)
                issues = str(result["issues"])
                self.assertEqual("REMOTE_PEAK_EXCEEDS_BIRTHS" in issues, peak)
                self.assertEqual("CONFLICTING_TRAIL_SOURCE" in issues, conflict)
        # The contradictory identity is a fault even below the peak limit.
        result = self.check(self.trail_leg((101, 102), 0), "RED", "CONFLICTING_TRAIL_SOURCE")
        self.assertNotIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(result["issues"]))

    def check_two_wire_trail_conflict(self, sources):
        rows = self.trail_leg(sources, meshes=2, distinct_wires=True)
        fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
        result = self.check(rows, "RED", "CONFLICTING_TRAIL_SOURCE")
        self.assertIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(result["issues"]))
        credits = trail_ownership(rows["host"], rows["client"], 10, 0)
        self.assertEqual(set(credits.conflicts), {(0, 31, 2), (0, 32, 2)})
        self.assertFalse(credits.get((fire["frame"], "fire")))

    def test_formal_two_wire_trail_conflict_a_then_b(self):
        self.check_two_wire_trail_conflict((101, 102))

    def test_formal_two_wire_trail_conflict_b_then_a(self):
        self.check_two_wire_trail_conflict((102, 101))

    def test_formal_trail_conflict_is_scoped(self):
        for independent in ("frame", "tMonoMs", "trail"):
            with self.subTest(independent=independent):
                # Distinct filters bind distinct mesh wires at registration, not after capture.
                rows = self.trail_leg((101, 102), meshes=2, distinct_wires=True,
                                      distinct_trails=independent == "trail")
                if independent != "trail":
                    last = [r for r in rows["host"] if r["type"] == "owned_trail_sample"][-1]
                    last[independent] += 1
                self.check(rows, "GREEN")
        # A conflict on 31/2 must not cancel a separately bound mesh on 32/2.
        rows = self.trail_leg((101, 102))
        registered_trail_end(rows, registered_trail(rows, 101, 1, 32, -731))
        fire = next(r for r in rows["client"] if r["payload"].get("phase") == "fire")
        self.add_receiver_trail(rows, 32)
        result = self.check(rows, "RED", "CONFLICTING_TRAIL_SOURCE")
        self.assertNotIn("REMOTE_PEAK_EXCEEDS_BIRTHS", str(result["issues"]))
        fire["payload"]["mesh79"] = 2
        self.check(rows, "RED", "REMOTE_PEAK_EXCEEDS_BIRTHS")

    def test_formal_unbound_sentinel_requires_exact_domains(self):
        for wire, part, verified in ((0, -1, True), (0, 0, False), (1, -1, True),
                                     (1, -1, False), (-1, -1, False), (False, -1, False),
                                     (0, -1.0, False), (0, -1, 0), (0, -1, None)):
            with self.subTest(wire=wire, part=part, verified=verified):
                rows = gun_rows()
                add(rows, "host", "gun_stop", "owned_trail_sample", sourceShot=101,
                    ownerSlot=0, wire=wire, part=part, ownerVerified=verified)
                self.check(rows, "RED", "BODY_TRACE_INVALID")
        rows = self.mixed(1)
        next(r for r in rows["host"] if r["type"] == "shot_sent")["payload"].update(
            wire=0, part=-1, ownerVerified=False)
        self.check(rows, "RED", "BODY_TRACE_INVALID")

    def test_formal_incomplete_native_does_not_erase_proof(self):
        for missing in ("borrowGen", "drawing", "gun"):
            for bad_shell in (False, True):
                with self.subTest(missing=missing, bad_shell=bad_shell):
                    rows = self.drawing_shell() if bad_shell else self.mixed(1)
                    host = rows["host"]
                    native = next(r for r in host if r["type"] == "shot_native" and not r["payload"]["sprite"])
                    extra = dict(native, payload=native["payload"].copy())
                    del extra["payload"][missing]
                    host.insert(host.index(native), extra)
                    for i, r in enumerate(host, 1):
                        r["seq"] = i
                    if bad_shell:
                        self.check(rows, "RED", "UNEXPECTED_VISIBLE_BODY")
                    else:
                        result = grade_projectile_tail(rows, 10, "host")
                        self.assertEqual(result["witness"]["wireBody"]["status"], "YELLOW")
                        self.assertNotEqual(result["status"], "GREEN")

    def test_formal_drawable_peak_uses_visible_budget(self):
        for phase in ("fire", "drain"):
            for draw in (5, 6, 7, 8):
                with self.subTest(phase=phase, draw=draw):
                    rows = self.mixed()
                    peer = rows["client"]
                    fire = next(r for r in peer if r["payload"].get("phase") == "fire")
                    row = fire
                    if phase == "drain":
                        row = dict(fire, payload=dict(fire["payload"], phase="drain", epoch=1))
                        peer.insert(peer.index(fire) + 1, row)
                        for i, r in enumerate(peer, 1):
                            r["seq"] = i
                    row["payload"].update(drawable=draw, alive=max(7, draw), hidden=1)
                    if draw <= 6:
                        self.check(rows, "GREEN")
                    else:
                        self.check(rows, "RED", "REMOTE_DRAWABLE_PEAK_EXCEEDS_VISIBLE")

    def test_formal_all_participating_sequences_fail_closed(self):
        self.check(self.mixed(1), "GREEN")
        for role in ("host", "client"):
            for kind in {r["type"] for r in self.mixed(1)[role]}:
                for bad in ("missing", None, [], {}, True, 1.5, "1", 0, -1):
                    with self.subTest(role=role, kind=kind, bad=bad):
                        rows = self.mixed(1)
                        row = next(r for r in rows[role] if r["type"] == kind)
                        if bad == "missing":
                            del row["seq"]
                        else:
                            row["seq"] = bad
                        self.check(rows, "RED", "BODY_TRACE_INVALID")

    def test_formal_sequence_order_and_identity_types(self):
        for role, kind in (("host", "shot_capture"), ("client", "client_sync_witness")):
            rows = self.mixed(1)
            row = next(r for r in rows[role] if r["type"] == kind)
            row["seq"] = 1
            self.check(rows, "RED", "unordered seq")
        for role, kind, key, bad in (
                ("host", "shot_view", "borrowGen", []), ("host", "gun_armed", "actorSlot", False),
                ("client", "client_sync_witness", "remoteSlot", False),
                ("client", "client_sync_witness", "version", 2.0),
                ("host", "case_end", "effectivePickupObjectId", 10.0),
                ("client", "shot_census", "phase", [])):
            with self.subTest(kind=kind, key=key):
                rows = self.mixed(1)
                next(r["payload"] for r in rows[role] if r["type"] == kind)[key] = bad
                self.check(rows, "RED", "BODY_TRACE_INVALID")

if __name__ == "__main__":
    unittest.main()
