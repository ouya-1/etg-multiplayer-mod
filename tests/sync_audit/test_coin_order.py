import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_ORDER_SHAPES, coin_order_state


class CoinOrderReviewTests(unittest.TestCase):
    def setUp(self):
        self.currency = (PROJECT / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")

    def test_current_and_original(self):
        for newline in ("\n", "\r\n"):
            state = coin_order_state(self.currency.replace("\n", newline))
            self.assertEqual(state["state"], "incremental_spawn_remove_order_gate_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-order-before-src-20261009-234148-099/EtgMultiplayerCurrency.cs"
        self.assertEqual(coin_order_state(before.read_text(encoding="utf-8-sig"))["state"],
                         "original_remove_revision_ignored_and_spawn_cut_missing")

    def test_markers_must_remain_in_owner(self):
        for marker in COIN_ORDER_SHAPES:
            with self.subTest(marker=marker):
                self.assertIn(marker, self.currency)
                self.assertEqual(coin_order_state(self.currency.replace(marker, "") + "\n" + marker)["state"],
                                 "unrecognized")

    def test_predicate_mutations(self):
        for old, new in (("revision <= coinTerminals.CutRevision", "revision < coinTerminals.CutRevision"),
                         ("revision <= groundedRevision", "revision < groundedRevision"),
                         ("CoinTerminalState.Expired, revision)", "CoinTerminalState.Expired, 1u)"),
                         ('RequestIncomeBaseline("coin-remove-ledger");', ""),
                         ('recoveryReadiness.CancelInstall("coin-remove-incomplete");', ""),
                         ("if (!IsClient || packet.Length != CoinRemovePacketSize)", "if (false)")):
            with self.subTest(old=old):
                self.assertIn(old, self.currency)
                self.assertEqual(coin_order_state(self.currency.replace(old, new))["state"], "unrecognized")

    def test_destroy_cannot_precede_admission(self):
        marker = COIN_ORDER_SHAPES[3]
        changed = self.currency.replace(marker, "").replace("DestroyCoinReplica(coinId);\n        }",
                                                          "DestroyCoinReplica(coinId);\n" + marker + "\n        }")
        self.assertEqual(coin_order_state(changed)["state"], "unrecognized")

    def test_marker_bag_is_not_a_method(self):
        self.assertEqual(coin_order_state("\n".join(COIN_ORDER_SHAPES))["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
