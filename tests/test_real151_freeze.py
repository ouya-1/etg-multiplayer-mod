import json
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]


class Real151FreezeTests(unittest.TestCase):
    def setUp(self):
        self.data = json.loads((ROOT / "docs/current/issue695-real151-freeze-20261109.json").read_text(encoding="utf-8-sig"))

    def test_roles_and_detail_coverage_are_separate(self):
        self.assertEqual(self.data["protocol"], 151)
        self.assertEqual(self.data["client"]["ticksWindows"], 407)
        self.assertEqual(self.data["client"]["detailWindows"], 0)
        self.assertEqual(self.data["host"]["ticksWindows"], 409)
        self.assertGreater(self.data["host"]["detailWindows"], 0)

    def test_recovery_reconstruction_is_bounded_and_not_the_pause_claim(self):
        reconstruction = self.data["client"]["reconstructedWorst"]
        self.assertEqual(reconstruction["windows"], 407)
        recovery = reconstruction["by_worst"]["sess:TickClientRecovery"]
        self.assertEqual(recovery["windows"], 347)
        self.assertGreater(recovery["total_ms_min"], 0)
        self.assertLess(recovery["ms_per_frame_max"], 1)
        self.assertIn("not the 80-170 ms pause source", self.data["findings"]["recoveryAbsoluteCost"])

    def test_heap_relation_is_not_promoted_to_causality(self):
        for role in ("host", "client"):
            relation = self.data[role]["heapRelation"]
            self.assertIn("selected", relation["limit"])
            self.assertIn("complete pause population", relation["limit"])
            self.assertIn("gc0-positive", relation["limit"])
        self.assertIn("UNREPRODUCED", self.data["findings"]["heapDominance"])
        self.assertIn("UNCOVERED(phase-share)", self.data["findings"]["phaseShare"])
        slow = self.data["phaseComparison"]["client"]["worst>=150"]
        fast = self.data["phaseComparison"]["client"]["worst<80"]
        self.assertEqual(slow["windows"], 52)
        self.assertEqual(fast["windows"], 211)
        self.assertIn("not per-frame engine coverage", self.data["phaseComparison"]["client"]["scope"])
        self.assertIn("UNCOVERED", self.data["findings"]["fixedWindow"])
        self.assertIn("UNCOVERED", self.data["findings"]["clientSpecificCause"])
        pairs = self.data["sameWallClockProfilePairs"]
        self.assertEqual(pairs["pairs"], 137)
        self.assertEqual(pairs["directions"]["client_ge150_host_lt100"], 7)
        self.assertEqual(pairs["directions"]["client_lt80_host_ge150"], 21)
        self.assertIn("not a causal pair", pairs["scope"])
        self.assertFalse(self.data["productAcceptance"])
        self.assertFalse(self.data["goalComplete"])

    def test_no_external_control_or_product_change_is_claimed(self):
        self.assertFalse(self.data["stateAtRead"]["controlled"])
        self.assertIn("NOT_RUN", self.data["stateAtRead"]["fixedWindowRun"])
        self.assertIn("NOT_RUN", self.data["stateAtRead"]["fullRun"])
        self.assertTrue(self.data["stateAtRead"]["externalEtgObserved"])
        self.assertFalse(self.data["sameTickPairing"])
        self.assertFalse(self.data["windowPairing"])
        self.assertIn("No product", self.data["caveats"][-1])


if __name__ == "__main__":
    unittest.main()
