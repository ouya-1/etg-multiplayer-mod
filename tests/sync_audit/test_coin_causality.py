import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_CAUSALITY_SHAPES, coin_causality_state


class CoinCausalityReviewTests(unittest.TestCase):
    def setUp(self):
        self.text = (PROJECT / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig")

    def test_current_and_frozen_before(self):
        for newline in ("\n", "\r\n"):
            result = coin_causality_state(self.text.replace("\n", newline))
            self.assertEqual(result["state"], "grounded_to_terminal_causality_only")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-causality-before-src-20261010-052318-652/EtgMultiplayerIncome.cs"
        self.assertEqual(coin_causality_state(before.read_text(encoding="utf-8-sig"))["state"],
                         "original_terminal_writes_without_grounded_order")

    def test_each_marker_in_owner(self):
        for _, _, marker in COIN_CAUSALITY_SHAPES:
            with self.subTest(marker=marker):
                self.assertIn(marker, self.text)
                changed = self.text.replace(marker, "") + "\n" + marker
                self.assertEqual(coin_causality_state(changed)["state"], "unrecognized")

    def test_bag_not_implementation(self):
        self.assertEqual(coin_causality_state("\n".join(row[2] for row in COIN_CAUSALITY_SHAPES))["state"],
                         "unrecognized")

    def test_validation_before_mutation(self):
        for index, write in ((1, "record.State = state;"), (2, "candidate.records[incoming.CoinId] = installed;")):
            with self.subTest(index=index):
                start, end, marker = COIN_CAUSALITY_SHAPES[index]
                begin = self.text.index(start)
                finish = self.text.index(end, begin)
                body = self.text[begin:finish].replace(marker, "")
                body = body.replace(write, write + "\n" + marker)
                self.assertEqual(coin_causality_state(self.text[:begin] + body + self.text[finish:])["state"],
                                 "unrecognized")


if __name__ == "__main__":
    unittest.main()
