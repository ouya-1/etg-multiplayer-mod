import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_NAMESPACE_SHAPES, coin_namespace_state


class CoinNamespaceReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in COIN_NAMESPACE_SHAPES}

    def test_current_and_before(self):
        for newline in ("\n", "\r\n"):
            result = coin_namespace_state({name: text.replace("\n", newline)
                                           for name, text in self.sources.items()})
            self.assertEqual(result["state"], "versioned_coin_namespace_replacement_only")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-namespace-before-src-20261010-055714-493"
        sources = {name: (before / name).read_text(encoding="utf-8-sig")
                   for name in self.sources if (before / name).exists()}
        self.assertEqual(coin_namespace_state(sources)["state"], "original_exhaustion_without_coin_namespace")

    def test_each_owner_marker(self):
        for name, shapes in COIN_NAMESPACE_SHAPES.items():
            for start, end, marker in shapes:
                with self.subTest(name=name, marker=marker):
                    sources = dict(self.sources)
                    text = sources[name]
                    at = text.index(start)
                    finish = text.index(end, at + len(start))
                    body = text[at:finish]
                    self.assertIn(marker, body)
                    sources[name] = text[:at] + body.replace(marker, "") + text[finish:] + "\n" + marker
                    self.assertEqual(coin_namespace_state(sources)["state"], "unrecognized")

    def test_marker_bag_is_not_implementation(self):
        self.assertEqual(coin_namespace_state({name: "\n".join(row[2] for row in shapes)
                                              for name, shapes in COIN_NAMESPACE_SHAPES.items()})["state"],
                         "unrecognized")

    def test_snapshot_before_authority_change(self):
        sources = dict(self.sources)
        name = "EtgMultiplayerCoinNamespace.cs"
        marker = "coinTerminals.InstallPreparedBaseline(replacement);"
        sources[name] = sources[name].replace(marker, "").replace(
            "CoinBaselineWire.Snapshot snapshot =", marker + "\nCoinBaselineWire.Snapshot snapshot =")
        self.assertEqual(coin_namespace_state(sources)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
