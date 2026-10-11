import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_ADMISSION_SHAPES, coin_admission_state


class CoinAdmissionReviewTests(unittest.TestCase):
    def setUp(self):
        self.currency = (PROJECT / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")

    def test_current_and_original(self):
        for newline in ("\n", "\r\n"):
            state = coin_admission_state(self.currency.replace("\n", newline))
            self.assertEqual(state["state"], "live_ledger_admission_gate_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-live-admission-before-src-20261009-232900-039/EtgMultiplayerCurrency.cs"
        self.assertEqual(coin_admission_state(before.read_text(encoding="utf-8-sig"))["state"],
                         "original_live_ledger_refusal_ignored")

    def test_markers_must_remain_in_owner(self):
        for marker in COIN_ADMISSION_SHAPES:
            with self.subTest(marker=marker):
                self.assertIn(marker, self.currency)
                self.assertEqual(coin_admission_state(self.currency.replace(marker, "") + "\n" + marker)["state"],
                                 "unrecognized")

    def test_control_flow_mutations(self):
        for old, new in (("coinTerminals.MarkGrounded(coinId, revision)", "coinTerminals.MarkGrounded(coinId, 1u)"),
                         ("return complete;", "return true;"),
                         ("coinTerminalCapacityHolds++;", ""),
                         ('RequestIncomeBaseline("live-coin-ledger");', ""),
                         ("bool complete = true;", "bool complete = false;")):
            with self.subTest(old=old):
                self.assertIn(old, self.currency)
                self.assertEqual(coin_admission_state(self.currency.replace(old, new))["state"], "unrecognized")

    def test_admission_cannot_follow_existing_reuse(self):
        marker = COIN_ADMISSION_SHAPES[1]
        changed = self.currency.replace(marker, "").replace("coin.revision = revision;", marker + "\ncoin.revision = revision;")
        self.assertEqual(coin_admission_state(changed)["state"], "unrecognized")

    def test_marker_bag_is_not_a_method(self):
        self.assertEqual(coin_admission_state("\n".join(COIN_ADMISSION_SHAPES))["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
