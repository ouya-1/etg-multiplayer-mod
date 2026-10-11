import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_HOST_CUT_SHAPES, coin_host_cut_state


class CoinHostCutReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in COIN_HOST_CUT_SHAPES}

    def test_current_and_frozen_before(self):
        for newline in ("\n", "\r\n"):
            state = coin_host_cut_state({name: text.replace("\n", newline) for name, text in self.sources.items()})
            self.assertEqual(state["state"], "complete_host_cut_and_immutable_remove_retry_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-host-cut-before-src-20261010-032630-170"
        self.assertEqual(coin_host_cut_state({name: (before / name).read_text(encoding="utf-8-sig")
                                             for name in self.sources})["state"], "original_host_capacity_without_cut")

    def test_each_marker_in_owner(self):
        for name, shapes in COIN_HOST_CUT_SHAPES.items():
            for _, _, marker in shapes:
                with self.subTest(name=name, marker=marker):
                    changed = dict(self.sources)
                    self.assertIn(marker, changed[name])
                    changed[name] = changed[name].replace(marker, "") + "\n" + marker
                    self.assertEqual(coin_host_cut_state(changed)["state"], "unrecognized")

    def test_bare_markers_not_implementation(self):
        self.assertEqual(coin_host_cut_state({name: "\n".join(row[2] for row in shapes)
                                             for name, shapes in COIN_HOST_CUT_SHAPES.items()})["state"], "unrecognized")

    def test_snapshot_must_precede_reclamation(self):
        changed = dict(self.sources)
        name = "EtgMultiplayerCoinBaselineTransfer.cs"
        changed[name] = changed[name].replace("coinTerminals.CompactBehindCut(frontier);", "").replace(
            "byte[] payload = BuildCoinBaseline();",
            "coinTerminals.CompactBehindCut(frontier);\nbyte[] payload = BuildCoinBaseline();", 1)
        self.assertEqual(coin_host_cut_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
