"""Official-entry controls for detached independent-trail termination."""
import unittest

from sweep_gates import grade_projectile_tail
from test_oracles_3320 import add
from test_perf_outline import gun_rows


class TrailTerminal(unittest.TestCase):
    def owner(self, rows, kind="owned_trail_sample", **fields):
        p = dict(ownerSlot=0, wire=2, part=2, sourceShot=101, borrowGen=1,
                 trail=-77, ownerVerified=(kind == "owned_trail_sample"))
        p.update(fields)
        return add(rows, "host", "gun_stop", kind, **p)

    def view(self, rows, before="tail_begin", **fields):
        p = dict(key=2, ownerSlot=0, part=2, primary=False, drawing=True,
                 generation=8, vertices=48, phase="fire")
        p.update(fields)
        return add(rows, "client", before, "mesh_view", **p)

    def end(self, rows, before="tail_begin", **fields):
        p = dict(wire=2, ownerSlot=0)
        p.update(fields)
        return add(rows, "client", before, "mesh_end", **p)

    def leg(self):
        rows = gun_rows()
        self.owner(rows)
        self.owner(rows, "owned_trail_terminal")
        self.view(rows)
        self.end(rows)
        return rows

    def check(self, rows, status, code=None):
        result = grade_projectile_tail(rows, 10, "host")
        self.assertEqual(result["status"], status, result["issues"])
        if code:
            self.assertIn(code, str(result["issues"]))

    def test_complete_same_key(self):
        self.check(self.leg(), "GREEN")
        # mesh_end from the receiving probe has no part. Its prior unique
        # slot/wire mesh_view supplies it; receiver generation 8 != borrowGen 1.

    def test_wrong_wire_wrong_part(self):
        for fields, code in ((dict(wire=1, part=3), "MISSING_TRAIL_MESH_END"),
                             (dict(part=3), "TRAIL_END_WRONG_PART"),
                             (dict(ownerSlot=1), "MISSING_TRAIL_MESH_END")):
            with self.subTest(fields=fields):
                rows = self.leg()
                next(r for r in rows["client"] if r["type"] == "mesh_end")["payload"].update(fields)
                self.view(rows, before="tail_end", phase="final")
                self.check(rows, "RED", code)

    def test_source_generation_not_borrowed(self):
        rows = self.leg()
        end = next(r for r in rows["host"] if r["type"] == "owned_trail_terminal")
        end["payload"]["borrowGen"] = 2
        self.check(rows, "RED", "TRAIL_BORROW_UNPROVEN")

    def test_reborrow_keeps_independent_trails_distinct(self):
        rows = self.leg()
        add(rows, "host", "gun_stop", "shot_native", instance=101, borrowGen=2, gun=10)
        self.owner(rows, borrowGen=2, wire=3, trail=-78)
        self.owner(rows, "owned_trail_terminal", borrowGen=2, wire=3, trail=-78)
        self.view(rows, key=3)
        self.end(rows, wire=3)
        self.check(rows, "GREEN")
        # Leaving only the new borrow's End cannot retire the first wire.
        rows["client"][:] = [r for r in rows["client"] if not
                             (r["type"] == "mesh_end" and r["payload"]["wire"] == 2)]
        self.check(rows, "RED", "MISSING_TRAIL_MESH_END")

    def test_frozen_binding_does_not_move_to_new_wire(self):
        rows = self.leg()
        self.owner(rows, wire=3)
        self.view(rows, key=3)
        self.end(rows, wire=3)
        self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_conflicting_source_for_same_key(self):
        rows = self.leg()
        self.owner(rows, sourceShot=102, trail=-78)
        self.check(rows, "RED", "CONFLICTING_TRAIL_SOURCE")

    def test_legacy_wire_only_end_cannot_identify_two_parts(self):
        rows = self.leg()
        self.view(rows, part=3)
        self.check(rows, "RED", "AMBIGUOUS_TRAIL_PART")

    def test_revives_after_end_then_goes_quiet_again(self):
        rows = self.leg()
        self.view(rows, before="gun_decision", phase="late")
        self.end(rows, before="gun_decision")
        self.check(rows, "RED", "TRAIL_MESH_REVIVED")

    def test_owner_quiet_or_sender_end_is_not_peer_end(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_terminal"]
        add(rows, "host", "gun_stop", "mesh_end", ownerSlot=0, wire=2)
        self.check(rows, "RED", "MISSING_TRAIL_MESH_END")

    def test_no_post_end_clear_frame(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        self.end(rows, before="gun_decision")
        self.check(rows, "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN")

    def test_wrong_epoch_zero_does_not_buy_clear(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        e = self.end(rows, before="gun_decision")
        s = add(rows, "client", "gun_decision", "shot_census", phase="late", epoch=2, alive=0,
                drawable=0, shadow=0, hidden=0, mesh79=0, muzzle=0, shot77=0)
        s["frame"] = e["frame"] + 1
        self.check(rows, "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN")

    def test_missing_view_cannot_infer_part_from_owner(self):
        rows = self.leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_view"]
        self.check(rows, "YELLOW", "TRAIL_REMOTE_BINDING_UNPROVEN")

    def test_malformed_terminal_fields_fail_closed(self):
        for field in ("wire", "ownerSlot", "part", "sourceShot", "trail", "borrowGen"):
            for bad in (True, None, [], {}, 1.5, "2"):
                with self.subTest(field=field, bad=bad):
                    rows = self.leg()
                    next(r for r in rows["host"] if r["type"] == "owned_trail_terminal")["payload"][field] = bad
                    self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def probe_leg(self, state="verified", wire=2):
        rows = gun_rows()
        # RuntimeDiffProbe.ObserveTrails :3710-3728. Case envelope and peer
        # evidence are synthetic; observedFrame belongs to the producer.
        frozen = dict(ownerSlot=0, sourceShot=101, borrowGen=1, trail=-77,
                      boundWire=wire, boundPart=2, boundFilter=-45)
        add(rows, "host", "gun_stop", "owned_trail_sample", phase="first", observedFrame=101,
            **frozen, wire=wire, part=2, currentWire=wire, currentPart=2, currentFilter=-45,
            ownerVerified=True, bindingState=state, effectiveIndices=6, vertices=48, drawing=True)
        end = add(rows, "host", "gun_stop", "owned_trail_terminal", phase="spent", observedFrame=109,
                  **frozen, bindingState="missing", reason="indices_exhausted", effectiveIndices=0,
                  currentWire=0, currentPart=-1, currentFilter=-45, wire=wire, part=2)
        self.view(rows, key=wire)
        self.end(rows, wire=wire)
        return rows, end["payload"]

    def middle_missing(self, rows):
        source = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
        middle = dict(source)
        del middle["caseId"]  # 'add' supplies this envelope field itself
        middle.update(phase="source-loss", observedFrame=105, bindingState="missing",
                      ownerVerified=False, wire=0, part=-1, currentWire=0, currentPart=-1)
        return add(rows, "host", "owned_trail_terminal", "owned_trail_sample", **middle)["payload"]

    def test_verified_missing_terminal_real_fields(self):
        rows, _ = self.probe_leg(wire=13)
        self.middle_missing(rows)
        self.check(rows, "GREEN")
        for k, h in (("boundWire", 18), ("boundPart", 3), ("boundFilter", -46)):
            rows, _ = self.probe_leg(wire=13)
            self.middle_missing(rows)[k] = h
            self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_terminal_diagnostic_conflict_is_not_live_conflict(self):
        for publish_middle in (False, True):
            rows, end = self.probe_leg(wire=13)
            if publish_middle:
                self.middle_missing(rows)
            end.update(bindingState="conflict", currentWire=88, currentPart=9)
            self.check(rows, "GREEN")
            # Diagnostics on a terminal may neither veto nor retire a different key.
            peer_end = next(r["payload"] for r in rows["client"] if r["type"] == "mesh_end")
            peer_end.update(wire=88, part=9)
            self.check(rows, "RED", "MISSING_TRAIL_MESH_END")
            peer_end.update(wire=13, part=2)
            mid = self.middle_missing(rows)
            mid.update(bindingState="conflict", currentWire=88, currentPart=9)
            self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_missing_late_is_a_trace_not_a_state_literal(self):
        rows, end = self.probe_leg(wire=13)
        end.update(phase="late", bindingState="missing", currentWire=0, currentPart=-1)
        self.check(rows, "GREEN")
        for bad in ("missing-late", "bound", "unbound", "Verified", "", "unknown"):
            end["bindingState"] = bad
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
            sample_rows, _ = self.probe_leg(state=bad)
            self.check(sample_rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_native_reason_enum_and_filter_scalar_types(self):
        rows, end = self.probe_leg()
        for good, live_filter, indices in (("destroyed", 0, -1), ("indices_exhausted", -45, 0)):
            end.update(reason=good, currentFilter=live_filter, effectiveIndices=indices)
            self.check(rows, "GREEN")
        for bad in ("other", None, False, 1, [], {}):
            end["reason"] = bad
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
        for field in ("boundFilter", "currentFilter", "effectiveIndices", "bindingState"):
            rows, end = self.probe_leg()
            del end[field]
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_native_terminal_frozen_key_only(self):
        rows, end = self.probe_leg()
        del end["wire"], end["part"]
        self.assertFalse({"wire", "part"}.intersection(end))
        self.check(rows, "GREEN")
        # Another currently bound mesh is not the retired lifetime's identity.
        end.update(bindingState="conflict", currentWire=81, currentPart=7)
        self.check(rows, "GREEN")

    def test_parallel_alias_must_agree_and_current_cannot_substitute(self):
        rows, end = self.probe_leg()
        end.update(wire=2, part=2)
        self.check(rows, "GREEN")
        for aliases in (dict(wire=7, part=2), dict(wire=2, part=3)):
            end.update(aliases)
            self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
        for k in ("wire", "part", "boundWire", "boundPart"):
            del end[k]
        end.update(currentWire=2, currentPart=2)
        self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_native_conflict_without_remote_end(self):
        rows, _ = self.probe_leg()
        rows["client"][:] = [r for r in rows["client"] if r["type"] != "mesh_end"]
        self.middle_missing(rows).update(bindingState="conflict", currentWire=88, currentPart=9,
                                         drawing=True, vertices=48)
        self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_native_field_types_fail_before_hash_or_credit(self):
        rows, end = self.probe_leg()
        sample = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
        for payload in (sample, end):
            for k, good in tuple(payload.items()):
                if k in ("caseId", "phase"):
                    continue
                for bad in ([], {}, None, "1" if type(good) is not str else 1,
                            1 if type(good) is bool else True):
                    with self.subTest(k=k, bad=bad):
                        payload[k] = bad
                        self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
                        payload[k] = good

    def test_terminal_requires_actual_verified_local_sample(self):
        rows, end = self.probe_leg()
        rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_sample"]
        end["ownerVerified"] = True
        self.check(rows, "RED", "TRAIL_TERMINAL_BINDING_UNPROVEN")

    def test_explicit_probe_state_cannot_launder_missing_or_inconsistent_fields(self):
        for field in ("sourceShot", "trail", "borrowGen", "drawing", "vertices", "ownerVerified"):
            with self.subTest(field=field):
                rows, _ = self.probe_leg()
                del next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")[field]
                self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")
        rows, _ = self.probe_leg()
        sample = next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")
        sample.update(bindingState="missing", ownerVerified=False, currentWire=0, currentPart=-1)
        self.check(rows, "RED", "CONFLICTING_TRAIL_BINDING")

    def test_peer_retirement_cannot_substitute_for_native_terminal(self):
        rows, _ = self.probe_leg()
        rows["host"][:] = [r for r in rows["host"] if r["type"] != "owned_trail_terminal"]
        self.check(rows, "RED", "MISSING_TRAIL_LOCAL_TERMINAL")
        # A synthetic flag on a sample cannot impersonate the terminal event.
        next(r["payload"] for r in rows["host"] if r["type"] == "owned_trail_sample")["terminal"] = True
        self.check(rows, "RED", "MISSING_TRAIL_LOCAL_TERMINAL")

    def test_unrecognized_binding_state_is_never_positive_provenance(self):
        rows, _ = self.probe_leg(state="not-a-probe-state")
        self.check(rows, "RED", "INVALID_TRAIL_IDENTITY")

    def test_ordinary_case_not_activated(self):
        self.check(gun_rows(), "GREEN")


if __name__ == "__main__":
    unittest.main()
