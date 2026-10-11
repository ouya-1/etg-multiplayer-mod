import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_SNAPSHOT_SHAPES, coin_snapshot_state


class CoinSnapshotReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in (*COIN_SNAPSHOT_SHAPES, "EtgMultiplayerCurrency.cs",
                                     "EtgMultiplayerMod.cs", "EtgMultiplayerProtocol.cs")}

    def test_current_and_original(self):
        for newline in ("\n", "\r\n"):
            state = coin_snapshot_state({name: text.replace("\n", newline) for name, text in self.sources.items()})
            self.assertEqual(state["state"], "bounded_complete_coin_snapshot_path_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-snapshot-before-src-20261009-235901-520/EtgMultiplayerCurrency.cs"
        self.assertEqual(coin_snapshot_state({"EtgMultiplayerCurrency.cs": before.read_text(encoding="utf-8-sig")})["state"],
                         "original_truncated_single_packet")

    def test_markers_inside_owners(self):
        for name, shapes in COIN_SNAPSHOT_SHAPES.items():
            for start, end, marker in shapes:
                changed = dict(self.sources)
                changed[name] = marker + "\n" + changed[name].replace(marker, "")
                with self.subTest(name=name, marker=marker):
                    self.assertEqual(coin_snapshot_state(changed)["state"], "unrecognized")

    def test_wiring_and_prune(self):
        for name, marker in (("EtgMultiplayerCurrency.cs", "QueueCoinBaseline(peer);"),
                             ("EtgMultiplayerCurrency.cs", "TickCoinBaselineTransfers(now);"),
                             ("EtgMultiplayerCurrency.cs", "ResetCoinBaselineTransfers();"),
                             ("EtgMultiplayerCurrency.cs", "if (!replacingCoinNamespace && coinSnapshotApplying\n"
                              "                    && pair.Value.revision > coinSnapshotRevisionBoundary) continue;"),
                             ("EtgMultiplayerMod.cs", "return CoinBaselineWire.Validate(data);"),
                             ("EtgMultiplayerMod.cs", "if (IsClient) HandleCoinBaselineChunk(data);"),
                             ("EtgMultiplayerProtocol.cs", "public const byte Revision = 131;")):
            changed = dict(self.sources)
            self.assertIn(marker, changed[name])
            changed[name] = changed[name].replace(marker, "")
            with self.subTest(marker=marker):
                self.assertEqual(coin_snapshot_state(changed)["state"], "unrecognized")

    def test_reviewed_wire_versions_only(self):
        for version in (122, 123, 124, 125, 126, 127, 128, 129, 130, 131, 132, 255):
            changed = dict(self.sources)
            self.assertEqual(changed["EtgMultiplayerProtocol.cs"].count("public const byte Revision = 131;"), 1)
            changed["EtgMultiplayerProtocol.cs"] = changed["EtgMultiplayerProtocol.cs"].replace(
                "public const byte Revision = 131;", "public const byte Revision = " + str(version) + ";")
            self.assertEqual(coin_snapshot_state(changed)["state"],
                             "bounded_complete_coin_snapshot_path_only" if version in (125, 126, 127, 128, 129, 130, 131) else "unrecognized")
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-namespace-before-src-20261010-055714-493"
        legacy = {name: (before / name).read_text(encoding="utf-8-sig") for name in self.sources}
        for version in (122, 123, 124, 125, 126):
            changed = dict(legacy)
            changed["EtgMultiplayerProtocol.cs"] = changed["EtgMultiplayerProtocol.cs"].replace(
                "public const byte Revision = 124;", "public const byte Revision = " + str(version) + ";")
            self.assertEqual(coin_snapshot_state(changed)["state"],
                             "bounded_complete_coin_snapshot_path_only" if version in (123, 124) else "unrecognized")

    def test_truncation_not_accepted(self):
        changed = dict(self.sources)
        changed["EtgMultiplayerCurrency.cs"] = changed["EtgMultiplayerCurrency.cs"].replace(
            "coins.Add(pair.Value);", "coins.Add(pair.Value); if (coins.Count >= 256) break;")
        self.assertEqual(coin_snapshot_state(changed)["state"], "unrecognized")

    def test_marker_bag_not_source(self):
        self.assertEqual(coin_snapshot_state({name: "\n".join(row[2] for row in shapes)
                                             for name, shapes in COIN_SNAPSHOT_SHAPES.items()})["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
