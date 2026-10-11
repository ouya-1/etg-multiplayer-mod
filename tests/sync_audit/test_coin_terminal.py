import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_TERMINAL_SHAPES, coin_terminal_state


class CoinTerminalReviewTests(unittest.TestCase):
    def setUp(self):
        self.currency = (PROJECT / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig")
        self.income = (PROJECT / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig")

    def test_current_and_frozen_original(self):
        for newline in ("\n", "\r\n"):
            result = coin_terminal_state(self.currency.replace("\n", newline), self.income.replace("\n", newline))
            self.assertEqual(result["state"], "authoritative_terminal_import_only")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-terminal-before-src-20261009-231614-524"
        self.assertEqual(coin_terminal_state(
            (before / "EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"),
            (before / "EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig"))["state"],
            "original_terminal_revision_reallocated")

    def test_each_marker_must_remain_in_owner(self):
        for index, marker in enumerate(COIN_TERMINAL_SHAPES):
            with self.subTest(index=index):
                currency, income = self.currency, self.income
                if index == 0:
                    if marker not in currency:
                        marker = "coinTerminals.InstallPreparedBaseline(prepared);"
                    currency = currency.replace(marker, "") + "\n" + marker
                else:
                    income = income.replace(marker, "") + "\n" + marker
                self.assertEqual(coin_terminal_state(currency, income)["state"], "unrecognized")

    def test_allocation_guards_and_identity_mutations(self):
        for token in ("record.Revision == revision", "record.State != state",
                      "if (!CanAllocateRevision()) return false;", "record.AuthoritativeTerminal = true;",
                      "revision == uint.MaxValue ? 0u : revision + 1u"):
            with self.subTest(token=token):
                self.assertIn(token, self.income)
                self.assertEqual(coin_terminal_state(self.currency, self.income.replace(token, ""))["state"],
                                 "unrecognized")

    def test_marker_bag_is_not_a_method(self):
        self.assertEqual(coin_terminal_state(COIN_TERMINAL_SHAPES[0], "\n".join(COIN_TERMINAL_SHAPES))["state"],
                         "unrecognized")


if __name__ == "__main__":
    unittest.main()
