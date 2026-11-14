"""Synthetic product-log fixtures only; no game execution or pixel/RTT acceptance."""

import contextlib
import importlib.util
import io
import json
from pathlib import Path
import re
import tempfile
import unittest


SPEC = importlib.util.spec_from_file_location(
    "ping_display_analysis", Path(__file__).with_name("analyze_ping_display_native.py"))
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class PingDisplayAnalysisTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm-ping-analysis-unit-")
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        self.run_count = 0
        self.slots = {"A": 0, "B": 1}

    def make_events(self, slots=None, unknown_slots=()):
        slots = slots or self.slots
        events = {}
        visible = sum(1 << slot for slot in slots.values())
        for role, own in slots.items():
            events[role] = []
            for index in range(11):
                timestamp = 10 + index * 5
                values = [None if slot == 0 or slot not in slots.values() or slot in unknown_slots
                          else 50 + slot * 10 + index for slot in range(4)]
                table = "/".join("--" if value is None else str(value) for value in values)
                kind = "PUBLISH" if own == 0 else "RECV"
                events[role].append((timestamp, f"PING-{kind} table={table}"))
                hud_role = "host" if own == 0 else "client"
                cells = " ".join(f"s{slot}=" + ("--" if value is None else f"{value}ms")
                                 for slot, value in enumerate(values))
                events[role].append((timestamp, f"HUD-PING role={hud_role} {cells} visible={visible} own={own}"))
        return events

    def run_analysis(self, events, slots=None):
        slots = slots or self.slots
        self.run_count += 1
        run = self.directory / str(self.run_count)
        run.mkdir()
        for role, entries in events.items():
            log_dir = run / role / "BepInEx" / "plugins" / "etgm_logs"
            log_dir.mkdir(parents=True)
            lines = []
            for timestamp, body in sorted(entries, key=lambda entry: entry[0]):
                milliseconds = round(timestamp * 1000)
                hour, remainder = divmod(milliseconds, 3600000)
                minute, remainder = divmod(remainder, 60000)
                second, fraction = divmod(remainder, 1000)
                lines.append(f"{hour:02}:{minute:02}:{second:02}.{fraction:03} {body}")
            (log_dir / "etgm_pid123.log").write_text("\n".join(lines), encoding="utf-8")
        arguments = [str(run), "--slots"] + [f"{role}={slot}" for role, slot in slots.items()]
        with contextlib.redirect_stdout(io.StringIO()):
            code = ANALYSIS.main(arguments)
        record = json.loads((run / "ping-display-analysis.json").read_text(encoding="utf-8"))
        return code, record

    def assert_passes(self, events, slots=None):
        code, record = self.run_analysis(events, slots)
        self.assertEqual(code, 0, record["checks"])
        self.assertEqual(record["verdict"], "PASS")
        return record

    def assert_fails(self, events, check_name, slots=None):
        code, record = self.run_analysis(events, slots)
        self.assertEqual(code, 1)
        self.assertEqual(record["verdict"], "FAIL")
        check = next(check for check in record["checks"] if check["name"] == check_name)
        self.assertEqual(check["result"], "failed", check)
        return record

    def test_valid_two_ends(self):
        record = self.assert_passes(self.make_events())
        self.assertEqual(record["expectedSlots"], self.slots)
        self.assertEqual(set(record["roles"]), {"A", "B"})
        self.assertEqual(record["roles"]["B"]["hudRows"], 11)
        self.assertIn("not pixel evidence", record["boundary"])
        self.assertIn("No independent line RTT accuracy", record["boundary"])
        self.assertIn("no cross-end time-window pairing", record["boundary"])
        self.assertNotIn("same-machine", record["boundary"])
        self.assertNotIn("UDP", record["boundary"])

    def test_valid_four_ends(self):
        slots = {"A": 0, "B": 1, "C": 2, "D": 3}
        record = self.assert_passes(self.make_events(slots), slots)
        self.assertEqual(set(record["roles"]), set(slots))

    def test_slots_are_not_inferred_from_role_names(self):
        slots = {"A": 3, "B": 0, "D": 1}
        record = self.assert_passes(self.make_events(slots), slots)
        self.assertEqual(record["roles"]["B"]["slot"], 0)
        self.assertEqual(record["roles"]["A"]["slot"], 3)

    def test_mapping_is_required(self):
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as raised:
            ANALYSIS.main([str(self.directory)])
        self.assertEqual(raised.exception.code, 2)
        self.assertFalse((self.directory / "ping-display-analysis.json").exists())

    def test_invalid_mappings_are_usage_errors(self):
        for assignments in (("A=0",), ("A=0", "B=0"), ("A=0", "A=1"),
                            ("A=1", "B=2"), ("A=0", "B=4"), ("A=0", "E=1")):
            with self.subTest(assignments=assignments):
                with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as raised:
                    ANALYSIS.main([str(self.directory), "--slots", *assignments])
                self.assertEqual(raised.exception.code, 2)

    def test_host_only_is_not_a_two_end_pass(self):
        events = self.make_events()
        del events["B"]
        self.assert_fails(events, "expected-roles")

    def test_missing_c_and_d_is_not_a_four_end_pass(self):
        slots = {"A": 0, "B": 1, "C": 2, "D": 3}
        events = self.make_events(slots)
        del events["C"]
        del events["D"]
        self.assert_fails(events, "expected-roles", slots)

    def test_unexpected_end_fails(self):
        events = self.make_events({"A": 0, "B": 1, "C": 2})
        self.assert_fails(events, "expected-roles")

    def test_empty_client_log_fails(self):
        events = self.make_events()
        events["B"] = []
        self.assert_fails(events, "table-B-role")

    def test_publisher_must_have_slot_zero(self):
        self.assert_fails(self.make_events(), "single-host-publisher", {"A": 1, "B": 0})

    def test_two_publishers_fail(self):
        events = self.make_events()
        events["B"] = [(timestamp, body.replace("PING-RECV", "PING-PUBLISH"))
                       for timestamp, body in events["B"]]
        self.assert_fails(events, "single-host-publisher")

    def test_host_cannot_receive_client_tables(self):
        events = self.make_events()
        events["A"].append((12, "PING-RECV table=--/60/--/--"))
        self.assert_fails(events, "table-A-role")

    def test_hud_role_must_match_slot(self):
        events = self.make_events()
        events["B"] = [(timestamp, body.replace("role=client", "role=host"))
                       for timestamp, body in events["B"]]
        self.assert_fails(events, "hud-B-role")

    def test_hud_own_must_match_declared_slot(self):
        events = self.make_events()
        events["B"] = [(timestamp, body.replace("own=1", "own=2")) for timestamp, body in events["B"]]
        self.assert_fails(events, "hud-B-visibility-metadata")

    def test_other_slots_cannot_substitute_for_own_numbers(self):
        slots = {"A": 0, "B": 1, "C": 2, "D": 3}
        events = self.make_events(slots, unknown_slots=(1,))
        record = self.assert_fails(events, "clients-show-own-numeric-values", slots)
        snapshot = next(check for check in record["checks"] if check["name"] == "hud-B-shows-its-snapshot")
        self.assertEqual(snapshot["result"], "passed")

    def test_hidden_own_numeric_row_cannot_pass(self):
        events = self.make_events()
        events["B"] = [(timestamp, body.replace("visible=3", "visible=1"))
                       for timestamp, body in events["B"]]
        self.assert_fails(events, "hud-B-own-row-visible")

    def test_first_three_hud_lines_do_not_cover_fifty_seconds(self):
        for role in self.slots:
            with self.subTest(role=role):
                events = self.make_events()
                events[role] = [(timestamp, body) for timestamp, body in events[role]
                                if "HUD-PING" not in body or timestamp <= 20]
                self.assert_fails(events, f"hud-{role}-covers-table-stream")

    def test_middle_hud_gap_fails_despite_both_edges(self):
        events = self.make_events()
        events["B"] = [(timestamp, body) for timestamp, body in events["B"]
                       if "HUD-PING" not in body or timestamp not in (25, 30, 35)]
        self.assert_fails(events, "hud-B-covers-table-stream")

    def test_late_hud_start_fails(self):
        events = self.make_events()
        events["B"] = [(timestamp, body) for timestamp, body in events["B"]
                       if "HUD-PING" not in body or timestamp >= 25]
        self.assert_fails(events, "hud-B-covers-table-stream")

    def test_coverage_allowance_is_six_seconds(self):
        for first_sample, passed in ((16.0, True), (16.001, False)):
            with self.subTest(first_sample=first_sample):
                events = self.make_events()
                events["B"] = [(first_sample if timestamp == 15 and "HUD-PING" in body else timestamp, body)
                               for timestamp, body in events["B"]
                               if timestamp != 10 or "HUD-PING" not in body]
                if passed:
                    self.assert_passes(events)
                else:
                    self.assert_fails(events, "hud-B-covers-table-stream")

    def test_five_second_sampling_with_scheduling_delay_passes(self):
        events = self.make_events()
        events["B"] = [(timestamp + 0.75 if "HUD-PING" in body else timestamp, body)
                       for timestamp, body in events["B"]]
        self.assert_passes(events)

    def test_own_number_first_sampled_after_last_table_counts(self):
        events = self.make_events()
        for role, entries in events.items():
            events[role] = [(timestamp + 0.75 if "HUD-PING" in body else timestamp,
                             re.sub(r"s1=\d+ms", "s1=--", re.sub(r"table=--/\d+/", "table=--/--/", body))
                             if timestamp < 60 else body)
                            for timestamp, body in entries]
        self.assert_passes(events)

    def test_coverage_uses_each_ends_own_clock(self):
        events = self.make_events()
        events["B"] = [(timestamp + 3600, body) for timestamp, body in events["B"]]
        self.assert_passes(events)

    def test_legacy_and_partial_metadata_are_missing_evidence(self):
        for suffix in ("", " visible=3", " own=1", " visible=16 own=1", " visible=-1 own=1"):
            with self.subTest(suffix=suffix):
                events = self.make_events()
                events["B"] = [(timestamp, body.replace(" visible=3 own=1", suffix))
                               for timestamp, body in events["B"]]
                self.assert_fails(events, "hud-B-visibility-metadata")

    def test_hidden_departed_row_can_differ_from_still_held_table(self):
        slots = {"A": 0, "B": 1, "C": 2, "D": 3}
        events = self.make_events(slots)
        events["D"] = [(timestamp, body) for timestamp, body in events["D"] if timestamp <= 35]
        for role in ("A", "B", "C"):
            events[role] = [(timestamp, re.sub(r"s3=\d+ms", "s3=--", body).replace("visible=15", "visible=7")
                            if timestamp >= 40 and "HUD-PING" in body else body)
                            for timestamp, body in events[role]]
        self.assert_passes(events, slots)

    def test_visible_value_mismatch_fails(self):
        events = self.make_events()
        events["B"] = [(timestamp, body.replace("s1=65ms", "s1=999ms")) for timestamp, body in events["B"]]
        self.assert_fails(events, "hud-B-shows-its-snapshot")

    def test_non_own_visible_value_is_also_compared(self):
        slots = {"A": 0, "B": 1, "C": 2, "D": 3}
        events = self.make_events(slots)
        events["B"] = [(timestamp, body.replace("s2=70ms", "s2=999ms")) for timestamp, body in events["B"]]
        self.assert_fails(events, "hud-B-shows-its-snapshot", slots)

    def test_snapshot_is_valid_at_fifteen_seconds_and_blank_after(self):
        events = self.make_events()
        for entries in events.values():
            last_hud = entries[-1][1]
            entries.append((75, last_hud))
            entries.append((75.001, re.sub(r"s([0-3])=\d+ms", r"s\1=--", last_hud)))
        self.assert_passes(events)

    def test_stale_numeric_snapshot_fails(self):
        events = self.make_events()
        events["B"].append((75.001, events["B"][-1][1]))
        self.assert_fails(events, "hud-B-shows-its-snapshot")

    def test_pre_table_hud_can_be_blank(self):
        events = self.make_events()
        for entries in events.values():
            entries.append((9, re.sub(r"s([0-3])=\d+ms", r"s\1=--", entries[1][1])))
        self.assert_passes(events)

    def test_loss_is_reported_as_gap_and_not_a_match(self):
        events = self.make_events()
        previous_hud = None
        received = []
        for timestamp, body in events["B"]:
            if timestamp in (20, 40):
                if "HUD-PING" in body:
                    received.append((timestamp, previous_hud))
            else:
                received.append((timestamp, body))
                if "HUD-PING" in body:
                    previous_hud = body
        events["B"] = received
        record = self.assert_passes(events)
        check = next(check for check in record["checks"] if check["name"] == "client-B-receives-the-published-sequence")
        self.assertIn("received=9 matchedInOrder=9 publishedTotal=11 notReceived=2", check["evidence"])

    def test_duplicate_receive_does_not_inflate_matches(self):
        events = self.make_events()
        events["B"].append((10.1, events["B"][0][1]))
        record = self.assert_passes(events)
        check = next(check for check in record["checks"] if check["name"] == "client-B-receives-the-published-sequence")
        self.assertIn("received=11 matchedInOrder=11", check["evidence"])
        self.assertIn("duplicateDeliveries=1", check["evidence"])

    def test_unpublished_received_value_fails(self):
        events = self.make_events()
        events["B"] = [(timestamp, body.replace("table=--/60/", "table=--/999/"))
                       for timestamp, body in events["B"]]
        self.assert_fails(events, "client-B-receives-the-published-sequence")

    def test_received_order_must_match_publication_order(self):
        events = self.make_events()
        first_table = events["B"][0][1]
        second_table = events["B"][2][1]
        events["B"][0] = (10, second_table)
        events["B"][2] = (15, first_table)
        self.assert_fails(events, "client-B-receives-the-published-sequence")


if __name__ == "__main__":
    unittest.main()
