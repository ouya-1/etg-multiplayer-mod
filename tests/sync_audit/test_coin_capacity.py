import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_CAPACITY_SHAPES, coin_capacity_state


class CoinCapacityReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in COIN_CAPACITY_SHAPES}

    def state(self, sources):
        return coin_capacity_state(sources["EtgMultiplayerCurrency.cs"], sources["EtgMultiplayerIncome.cs"])

    def test_current_and_frozen_before(self):
        for newline in ("\n", "\r\n"):
            result = self.state({name: text.replace("\n", newline) for name, text in self.sources.items()})
            self.assertEqual(result["state"], "validated_coin_baseline_reclamation_only")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-capacity-before-src-20261010-022222-177"
        self.assertEqual(self.state({name: (before / name).read_text(encoding="utf-8-sig")
                                    for name in self.sources})["state"],
                         "original_coin_baseline_compaction_after_admission")

    def test_each_marker_in_owner(self):
        for name, shapes in COIN_CAPACITY_SHAPES.items():
            for start, end, marker in shapes:
                with self.subTest(name=name, marker=marker):
                    changed = dict(self.sources)
                    self.assertIn(marker, changed[name])
                    changed[name] = changed[name].replace(marker, "") + "\n" + marker
                    self.assertEqual(self.state(changed)["state"], "unrecognized")

    def test_bag_not_implementation(self):
        self.assertEqual(self.state({name: "\n".join(marker for _, _, marker in shapes)
                                     for name, shapes in COIN_CAPACITY_SHAPES.items()})["state"], "unrecognized")

    def test_preflight_must_precede_wallet(self):
        changed = dict(self.sources)
        text = changed["EtgMultiplayerCurrency.cs"]
        marker = COIN_CAPACITY_SHAPES["EtgMultiplayerCurrency.cs"][0][2]
        text = text.replace(marker, "if (false)")
        at = text.index("wallet.Reset(", text.index("private void InstallIncomeBaseline("))
        changed["EtgMultiplayerCurrency.cs"] = text[:at] + "wallet.Reset(" + marker + text[at + len("wallet.Reset("):]
        self.assertEqual(self.state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
