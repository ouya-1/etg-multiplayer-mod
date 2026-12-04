import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_ADOPT_SHAPES, coin_adopt_state


class CoinAdoptReviewTests(unittest.TestCase):
    def setUp(self):
        self.current = (PROJECT / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")

    def test_current_and_original(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-adopt-before-src-20261010-002734-717/EtgMultiplayerCurrency.cs"
        self.assertEqual(coin_adopt_state(before.read_text(encoding="utf-8-sig"))["state"],
                         "original_adopt_destroys_before_replica_and_forgets_receipt")
        for nl in ("\n", "\r\n"):
            state = coin_adopt_state(self.current.replace("\n", nl))
            self.assertEqual(state["state"], "immutable_floor_receipt_and_confirmed_handoff_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def test_owner_bound(self):
        for start, end, marker in COIN_ADOPT_SHAPES:
            with self.subTest(marker=marker):
                self.assertEqual(coin_adopt_state(marker + self.current.replace(marker, ""))["state"], "unrecognized")

    def test_predicates(self):
        for old, new in (("window.HasConfirmedCut && IsCoinTokenBefore(token, window.ConfirmedCut)", "false"),
                         ("!terminal && !installed", "!terminal || !installed"),
                         ("registeredId == coinId", "true"),
                         ("existing.CoinId, existing.Revision", "0u, 0u")):
            with self.subTest(old=old):
                self.assertEqual(coin_adopt_state(self.current.replace(old, new))["state"], "unrecognized")

    def test_rejection_must_be_recorded_before_valuation(self):
        self.assertEqual(coin_adopt_state(self.current.replace("window.Active[token] = rejected;", ""))["state"], "unrecognized")

    def test_marker_bag(self):
        self.assertEqual(coin_adopt_state("\n".join(x[2] for x in COIN_ADOPT_SHAPES))["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
