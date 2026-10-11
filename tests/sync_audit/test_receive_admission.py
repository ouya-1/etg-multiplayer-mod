import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import RECEIVE_ADMISSION_SHAPES, receive_admission_state

CURRENT = "fair_receive_capacity_reserved_native_acceptance_open"


def source():
    return (PROJECT / "src/EtgMultiplayerMod.cs").read_text(encoding="utf-8-sig")


class ReceiveAdmissionTests(unittest.TestCase):
    def test_current_and_crlf_source_only(self):
        for text in (source(), source().replace("\n", "\r\n")):
            result = receive_admission_state(text)
            self.assertEqual(result["state"], CURRENT)
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_frozen_before(self):
        for directory, expected in (
            ("receive-fairness-before-src-20261010-223502-774", "original_deferred_first_can_starve_receive"),
            ("receive-admission-before-src-20261010-231207-450", "fair_receive_capacity_loss_open"),
        ):
            path = PROJECT / "local/sync-implementation-20261009-084000" / directory / "EtgMultiplayerMod.cs"
            self.assertEqual(receive_admission_state(path.read_text(encoding="utf-8-sig"))["state"], expected)

    def test_every_marker_owned(self):
        for key, (start, end, markers) in RECEIVE_ADMISSION_SHAPES.items():
            for marker in markers:
                with self.subTest(key=key, marker=marker):
                    text = source()
                    block = text.partition(start)[2].partition(end)[0]
                    text = text.replace(block, block.replace(marker, "/* removed */")) + "\n" + marker
                    self.assertNotEqual(receive_admission_state(text)["state"], CURRENT)

    def test_count_and_byte_checks_not_interchangeable(self):
        for marker in ("deferredDatagrams.Count < DeferredQueueCapacity",
                       "deferredQueueBytes <= DeferredQueueByteCapacity - nativeMaximum"):
            self.assertNotEqual(receive_admission_state(source().replace(marker, "true"))["state"], CURRENT)

    def test_capacity_guard_precedes_adapter_consumption(self):
        marker = "if (!nativeReady || !nativeRoom)"
        text = source().replace(marker, "if (!nativeReady)").replace(
            "ReceiveResult receivedResult = activeTransport.Receive(out received);",
            "ReceiveResult receivedResult = activeTransport.Receive(out received);\n" + marker)
        self.assertNotEqual(receive_admission_state(text)["state"], CURRENT)

    def test_pressure_cannot_disable_drain(self):
        text = source().replace("(receivePreferDeferred || !nativeReady || !nativeRoom)",
                                "(receivePreferDeferred || !nativeReady)")
        self.assertNotEqual(receive_admission_state(text)["state"], CURRENT)

    def test_empty_or_marker_bags_unrecognized(self):
        for text in ("", "\n".join(marker for row in RECEIVE_ADMISSION_SHAPES.values() for marker in row[2])):
            self.assertEqual(receive_admission_state(text)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
