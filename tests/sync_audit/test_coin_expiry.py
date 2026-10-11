import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_EXPIRY_SHAPES, coin_expiry_state


class CoinExpiryReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in COIN_EXPIRY_SHAPES}

    def test_current_and_frozen_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-expiry-before-src-20261010-043343-363"
        for newline in ("\n", "\r\n"):
            state = coin_expiry_state({name: text.replace("\n", newline) for name, text in self.sources.items()})
            self.assertEqual(state["state"], "confirmed_expiry_and_identity_safe_retirement_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
            self.assertEqual(coin_expiry_state({name: (before / name).read_text(encoding="utf-8-sig").replace(
                "\n", newline) for name in self.sources})["state"], "original_unchecked_expiry_and_floor_retirement")

    def test_each_marker_has_its_owner(self):
        for name, shapes in COIN_EXPIRY_SHAPES.items():
            for start, end, marker in shapes:
                with self.subTest(name=name, marker=marker):
                    changed = dict(self.sources)
                    prefix, _, rest = changed[name].partition(start)
                    body, _, suffix = rest.partition(end)
                    self.assertIn(marker, body)
                    changed[name] = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                    self.assertEqual(coin_expiry_state(changed)["state"], "unrecognized")

    def test_marker_bag_is_not_implementation(self):
        self.assertEqual(coin_expiry_state({name: "\n".join(row[2] for row in shapes)
                         for name, shapes in COIN_EXPIRY_SHAPES.items()})["state"], "unrecognized")

    def test_publication_before_refusal_not_accepted(self):
        changed = dict(self.sources)
        name = "EtgMultiplayerCurrency.cs"
        changed[name] = changed[name].replace("HostAnnounceCoinRemoval(coin.coinId);", "").replace(
            "if (!complete)", "HostAnnounceCoinRemoval(coin.coinId);\n            if (!complete)")
        self.assertEqual(coin_expiry_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
