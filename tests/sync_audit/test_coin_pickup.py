import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_PICKUP_SHAPES, coin_pickup_state


class CoinPickupReviewTests(unittest.TestCase):
    def setUp(self):
        self.source = (PROJECT / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")

    def test_current_and_frozen_before(self):
        for newline in ("\n", "\r\n"):
            state = coin_pickup_state(self.source.replace("\n", newline))
            self.assertEqual(state["state"], "registered_team_pickup_and_retry_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-pickup-before-src-20261010-040128-064"
        self.assertEqual(coin_pickup_state((before / "EtgMultiplayerCurrency.cs").read_text(
            encoding="utf-8-sig"))["state"], "original_unregistered_native_credit_bypass")

    def test_each_marker_belongs_to_prefix(self):
        for marker in COIN_PICKUP_SHAPES:
            with self.subTest(marker=marker):
                self.assertIn(marker, self.source)
                self.assertEqual(coin_pickup_state(self.source.replace(marker, "") + "\n" + marker)["state"],
                                 "unrecognized")

    def test_bare_markers_not_implementation(self):
        self.assertEqual(coin_pickup_state("\n".join(COIN_PICKUP_SHAPES))["state"], "unrecognized")

    def test_grant_before_validation_not_accepted(self):
        marker = COIN_PICKUP_SHAPES[10]
        changed = self.source.replace(marker, "").replace("GameManager gm = GameManager.Instance;",
                    marker + "\nGameManager gm = GameManager.Instance;")
        self.assertEqual(coin_pickup_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
