"""Synthetic dual archives test dispatch, not an engine or a desktop result."""
import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest

import analyze_gun_p4 as p4
from test_charged_melee_ledger import fixture
from test_gun_lifecycle_gate import case as life
from test_non_tk2d_contract import make

RUN = "5" * 32


def evidence(which):
    streams = {r: [] for r in p4.ROLES}
    for actor in p4.ROLES:
        peer = "client" if actor == "host" else "host"
        slot = 0 if actor == "host" else 1
        if which == "non_tk2d":
            pairs = [([dict(make("source"), slot=slot)], [dict(make("peer"), slot=slot)])]
        elif which == "charged_melee":
            _, owner, other = fixture(True)
            pairs = [(owner, other)]
            for row in owner + other:
                row["actorSlot"] = slot
                row["gun"] = 456
        else:
            pairs = [life(v, actor) for v in p4.lifecycle.VARIANTS]
        if which == "lifecycle" and actor == "client":
            slot = 2
        common = dict(run=RUN, actor=actor, actorSlot=slot, fixtureIndex=0, fixtureId=456,
                      p4Case=which, fixtureGunInstance=-10 if actor == "host" else -11,
                      caseId="round-" + actor)
        def mark(role, tag, payload, frame=1):
            streams[role].append(dict(role=role, seq=len(streams[role])+1, frame=frame,
                                      type=tag, payload=dict(payload)))
        mark(actor, "p4_fixture_begin", dict(common, observedGunId=456))
        mark(peer, "p4_fixture_begin", common)
        if which == "non_tk2d":
            mark(actor, "shot_native", dict(caseId=common["caseId"], gun=456, instance=-82, borrowGen=3))
            mark(actor, "p4_native_retire", dict(caseId=common["caseId"], actorSlot=slot, role=actor,
                 side="source", instance=-82, borrowGen=3, observedFrame=47), 47)
        for owner, other in pairs:
            for role, rows in ((actor, owner), (peer, other)):
                for r in rows:
                    r = dict(r, **common)
                    frame = r.get("frame", 51)
                    if role == peer:
                        field = {"non_tk2d": "op", "charged_melee": "operationId", "lifecycle": "operation"}[which]
                        mark(peer, "p4_lease_sample", dict(common, slot=slot, effectiveGun=456,
                             operationId=r[field], observedFrame=frame), frame)
                    mark(role, p4.TAG[which], r, frame)
        for role in p4.ROLES:
            mark(role, "p4_fixture_end", dict(common, nativeBirthCount=1) if
                 which == "non_tk2d" and role == actor else common)
    for role, rs in streams.items():
        rs.append(dict(role=role, seq=len(rs)+1, type="driver_milestone",
                       payload={"stage": "scenario_done"}))
    return streams


def archive(path, case, rows):
    meta = dict(scenario="gun_p4", p4Case=case, p4Ids=[456], runId=RUN, seed=11,
                mode="headless", modSha256="a" * 64, residualEtgCount=0,
                roles={r: {"exitCode": 0} for r in p4.ROLES})
    (path / "run.json").write_text(json.dumps(meta))
    for role, events in rows.items():
        (path / (role + ".events.ndjson")).write_text("".join(json.dumps(x) + "\n" for x in events))
        for suffix in ("unity.log", "BepInEx.log"):
            (path / (role + "." + suffix)).write_text("test fixture\n")
    return meta


class P4Dispatcher(unittest.TestCase):
    def test_raw_native_identity_is_diagnostic_only(self):
        body = {"caseId": "a", "actor": "host", "sourceMatches": True, "actualPrefab": "form", "borrowGen": 3}
        for row, expected in (
            (body, {"p4_body_sample": 1}),
            (dict(body, side="source"), {"p4_body_sample": 1, "sourcePrefabBorrowSamples": 1}),
        ):
            with self.subTest(side=row.get("side")):
                raw = {"host": [dict(role="host", type="p4_body_sample", payload=row)]}
                self.assertEqual(p4.raw_diagnostics(raw)["host"]["a"], expected)
                windows, issues = p4.analyze("non_tk2d", RUN, [456], raw)
                self.assertFalse(windows)
                self.assertTrue(issues)
                self.assertEqual({issue["status"] for issue in issues}, {"UNPROVEN"})

    def test_three_independent_dispatches(self):
        for case in p4.TAG:
            with self.subTest(case=case), tempfile.TemporaryDirectory() as d:
                path = Path(d)
                archive(path, case, evidence(case))
                rep = p4.run_report(path, case, 11, 0)
                self.assertEqual(rep["status"], "GREEN", rep)
                self.assertEqual(len(rep["observations"]), 10 if case == "lifecycle" else 2)
                self.assertIn("UNPROVEN", rep["desktopVisualAndAudibleAcceptance"])

    def test_native_roster_omitted_borrow_is_red(self):
        rows = evidence("non_tk2d")
        host = rows["host"]
        i = next(i for i, e in enumerate(host) if e["type"] == "shot_native")
        host.insert(i + 1, dict(host[i], payload=dict(host[i]["payload"], borrowGen=4)))
        end = next(e for e in host if e["type"] == "p4_fixture_end")
        end["payload"]["nativeBirthCount"] = 2
        _, issues = p4.analyze("non_tk2d", RUN, [456], rows)
        self.assertEqual(sorted(x["reason"] for x in issues if x["status"] == "RED"),
                         ["client: omitted native birth generations [4]", "host: omitted native birth generations [4]"])

    def test_receiver_omits_only_borrow_is_red(self):
        rows = evidence("non_tk2d")
        rows["client"] = [e for e in rows["client"] if e["type"] != "p4_non_tk2d" or
                          e["payload"]["side"] != "peer"]
        _, issues = p4.analyze("non_tk2d", RUN, [456], rows)
        self.assertIn({"status": "RED", "reason": "client: omitted native birth generations [3]"}, issues)

    def test_native_retire_must_precede_close_on_actual_generation(self):
        for change in ({"instance":999}, {"borrowGen":2}, {"observedFrame":46}):
            rows = evidence("non_tk2d")
            ret = next(e for e in rows["host"] if e["type"] == "p4_native_retire")
            ret["payload"].update(change)
            _, issues = p4.analyze("non_tk2d", RUN, [456], rows)
            self.assertTrue(any("before verified native retirement" in x["reason"] for x in issues))

    def test_receiver_native_lease_rejects_conflicting_shared_identity(self):
        for field, wrong in (("actualPrefab", "different clone"), ("sourceBorrowGen", 4)):
            with self.subTest(field=field):
                rows = evidence("non_tk2d")
                lease = next(e["payload"] for e in rows["client"] if e["type"] == "p4_lease_sample")
                source = next(e["payload"] for e in rows["host"] if e["type"] == "p4_non_tk2d")
                lease.update(actualPrefab=source["prefab"], sourceBorrowGen=source["borrowGen"], borrowGen=97)
                reports, issues = p4.analyze("non_tk2d", RUN, [456], rows)
                self.assertFalse(issues)
                self.assertEqual([r["status"] for r in reports], ["GREEN", "GREEN"])

                lease[field] = wrong
                reports, issues = p4.analyze("non_tk2d", RUN, [456], rows)
                self.assertIn({"status": "UNPROVEN", "reason":
                    "client: receiver lease " + field + " conflicts with shared borrow identity"}, issues)
                self.assertEqual({r["identity"][1]: r["status"] for r in reports},
                                 {"host": "UNPROVEN", "client": "GREEN"})

    def test_receiver_requires_explicit_observed_frame_in_all_schemas(self):
        for case in p4.TAG:
            rows = evidence(case)
            next(e for e in rows["client"] if e["type"] == "p4_lease_sample")["payload"].pop("observedFrame")
            _, issues = p4.analyze(case, RUN, [456], rows)
            self.assertTrue(any("receiver witness frame" in x["reason"] for x in issues))

    def test_unverified_birth_roster_never_green(self):
        for mutation in ("raw_deleted", "close_deleted", "bad_gen"):
            rows = evidence("non_tk2d")
            event = next(e for e in rows["host"] if e["type"] == "shot_native")
            if mutation == "raw_deleted":
                rows["host"].remove(event)
            elif mutation == "close_deleted":
                next(e for e in rows["host"] if e["type"] == "p4_fixture_end")["payload"].pop("nativeBirthCount")
            else:
                event["payload"]["borrowGen"] = 0
            _, issues = p4.analyze("non_tk2d", RUN, [456], rows)
            self.assertTrue(any(x["status"] == "UNPROVEN" for x in issues), mutation)

    def test_paired_retirements_do_not_prove_presentation(self):
        rows = evidence("non_tk2d")
        for role in p4.ROLES:
            for e in rows[role]:
                if e["type"] == "p4_non_tk2d":
                    e["payload"]["body"] = {"complete": False, "terminalFrame": 47}
        reports, issues = p4.analyze("non_tk2d", RUN, [456], rows)
        self.assertEqual([r["status"] for r in reports], ["UNPROVEN", "UNPROVEN"])
        self.assertFalse(issues)

    def test_wrong_side_cannot_substitute(self):
        rows = evidence("non_tk2d")
        row = next(x["payload"] for x in rows["client"] if x["type"] == "p4_non_tk2d")
        row["side"] = "source"
        _, issues = p4.analyze("non_tk2d", RUN, [456], rows)
        self.assertTrue(any("wrong side" in x["reason"] for x in issues))

    def test_raw_trace_or_empty_never_a_normalized_window(self):
        for case in p4.TAG:
            rows = {r: [dict(role=r, type="shot_native", payload={"born": 1})] for r in p4.ROLES}
            w, issues = p4.analyze(case, RUN, [456], rows)
            self.assertFalse(w)
            self.assertIn("UNPROVEN", {x["status"] for x in issues})

    def test_no_cross_borrow_or_foreign_run(self):
        for change in ({"borrowGen": 44}, {"run": "0" * 32}, {"fixtureIndex": 1}, {"slot": 1}):
            rows = evidence("non_tk2d")
            next(x["payload"] for x in rows["client"] if x["type"] == "p4_non_tk2d").update(change)
            w, issues = p4.analyze("non_tk2d", RUN, [456], rows)
            self.assertIn("UNPROVEN", {x["status"] for x in w + issues}, change)

    def test_missing_charge_swing_does_not_pass_body_alone(self):
        rows = evidence("charged_melee")
        rows["client"] = [r for r in rows["client"] if r["payload"].get("kind") != "swing"]
        w, _ = p4.analyze("charged_melee", RUN, [456], rows)
        self.assertTrue(any(x["detail"]["A"]["grade"] == "GREEN"
                            and x["detail"]["B"]["grade"] == "RED" for x in w))

    def test_lifecycle_flat_order_and_partial_matrix(self):
        rows = evidence("lifecycle")
        for role, vals in rows.items():
            rows[role] = [v for v in vals if v["type"] != "p4_lifecycle" or v["payload"].get("variant") == "full"]
        ledgers = [v["payload"] for v in rows["client"] if v["type"] == "p4_lifecycle"]
        ledgers[1]["seq"] = ledgers[0]["seq"]
        w, issues = p4.analyze("lifecycle", RUN, [456], rows)
        self.assertIn("RED", {x["status"] for x in w})
        self.assertTrue(any("unobserved lifecycle variant" in x["reason"] for x in issues))

    def test_identity_metadata_exit_and_residue(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d)
            base = archive(p, "non_tk2d", evidence("non_tk2d"))
            for diff, status in [({"residualEtgCount": 2}, "RED"),
                                 ({"seed": 2}, "UNPROVEN"), ({"modSha256": ""}, "UNPROVEN"),
                                 ({"p4Case": "lifecycle"}, "UNPROVEN"),
                                 ({"roles": {"host": {"exitCode": 1}}}, "RED"),
                                 ({"p4Ids": [123, 456]}, "UNPROVEN")]:
                (p / "run.json").write_text(json.dumps(dict(base, **diff)))
                self.assertEqual(p4.run_report(p, "non_tk2d", 11, 0)["status"], status, diff)
            (p / "run.json").write_text(json.dumps(dict(base, p4Ids=[999])))
            self.assertEqual(p4.run_report(p, "non_tk2d", 11, 9)["status"], "RED")
            self.assertEqual(p4.run_report(p, "non_tk2d", 11, 0)["status"], "UNPROVEN")

    def test_independent_receiver_and_gun_instance_required(self):
        for tag, change in (("p4_lease_sample", {"effectiveGun": 457}),
                            ("p4_non_tk2d", {"fixtureGunInstance": -99}),
                            ("p4_fixture_begin", {"fixtureId": 457})):
            rows = evidence("non_tk2d")
            next(x["payload"] for x in rows["client"] if x["type"] == tag).update(change)
            w, faults = p4.analyze("non_tk2d", RUN, [456], rows)
            self.assertIn("UNPROVEN", {x["status"] for x in w + faults})

    def test_receiver_switch_or_stale_operation_cannot_reuse_prior_match(self):
        for case in p4.TAG:
            for change, restore in (({"effectiveGun": 457}, False), ({"effectiveGun": 457}, True),
                                    ({"operationId": 333}, False), ({"observedFrame": 0}, False)):
                with self.subTest(case=case, change=change, restore=restore), tempfile.TemporaryDirectory() as d:
                    rows = evidence(case)
                    events = rows["client"]
                    i = next(i for i, e in enumerate(events) if e["type"] == p4.TAG[case])
                    good = events[i-1]
                    self.assertEqual((good["type"], good["payload"]["effectiveGun"]), ("p4_lease_sample", 456))
                    bad = dict(good, payload=dict(good["payload"], **change))
                    events[i:i] = [bad, dict(good)] if restore else [bad]
                    for seq, e in enumerate(events, 1):
                        e["seq"] = seq
                    archive(Path(d), case, rows)
                    report = p4.run_report(Path(d), case, 11, 0)
                    # An unpaired melee end is independently RED when the view row is rejected.
                    expected = "RED" if case == "charged_melee" and "effectiveGun" not in change else "UNPROVEN"
                    self.assertEqual(report["status"], expected, report)
                    self.assertTrue(any("no current receiver gun/operation/frame" in x["reason"]
                                        for x in report["issues"]), report)

    def test_receiver_witness_outer_frame_cannot_be_backdated(self):
        for case in p4.TAG:
            with self.subTest(case=case), tempfile.TemporaryDirectory() as d:
                rows = evidence(case)
                events = rows["client"]
                i = next(i for i, e in enumerate(events) if e["type"] == p4.TAG[case])
                witness = events[i-1]
                self.assertEqual(witness["type"], "p4_lease_sample")
                self.assertEqual(witness["frame"], events[i]["frame"])
                self.assertEqual(witness["payload"]["observedFrame"], events[i]["frame"])
                witness["frame"] -= 1  # Change only the envelope, not payload or observation.
                archive(Path(d), case, rows)
                report = p4.run_report(Path(d), case, 11, 0)
                self.assertEqual(report["status"], "RED" if case == "charged_melee" else "UNPROVEN")
                self.assertTrue(any("no current receiver gun/operation/frame" in x["reason"]
                                    for x in report["issues"]))

    def test_cli_missing_evidence_reports_nonzero(self):
        with tempfile.TemporaryDirectory() as d, contextlib.redirect_stdout(io.StringIO()):
            args = ["--run-dir", d, "--case", "lifecycle", "--seed", "11", "--launcher-exit", "1"]
            self.assertNotEqual(p4.main(args), 0)
            self.assertEqual(json.loads((Path(d) / "gun_p4_report.json").read_text())["status"], "UNPROVEN")

    def test_diagnostics_veto_even_complete_rows(self):
        rows = evidence("charged_melee")
        rows["host"].insert(0, dict(role="host", type="p4_prereq_missing", payload={"reason": "no observed fixture"}))
        _, issues = p4.analyze("charged_melee", RUN, [456], rows)
        self.assertIn("PRECONDITION_MISSING", {x["status"] for x in issues})


if __name__ == "__main__":
    unittest.main()
