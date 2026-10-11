import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import COIN_GRANT_SHAPES, coin_grant_state


class CoinGrantReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in (*COIN_GRANT_SHAPES, "EtgMultiplayerProtocol.cs")}

    def test_current_and_original(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/coin-grant-before-src-20261010-010000"
        original = {name: (before / name).read_text(encoding="utf-8-sig") for name in self.sources}
        self.assertEqual(coin_grant_state(original)["state"], "original_grant_terminal_revision_absent")
        for newline in ("\n", "\r\n"):
            state = coin_grant_state({name: text.replace("\n", newline) for name, text in self.sources.items()})
            self.assertEqual(state["state"], "authoritative_grant_revision_admission_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def test_owner_bound(self):
        for name, shapes in COIN_GRANT_SHAPES.items():
            for start, end, marker in shapes:
                changed = dict(self.sources)
                changed[name] = marker + "\n" + changed[name].replace(marker, "")
                with self.subTest(marker=marker):
                    self.assertEqual(coin_grant_state(changed)["state"], "unrecognized")

    def test_predicates_and_protocol(self):
        for name, old, new in (
            ("EtgMultiplayerCurrency.cs", "commit.TerminalRevision > coinTerminals.CutRevision", "true"),
            ("EtgMultiplayerCurrency.cs", "if (!alreadyTerminal)", "if (true)"),
            ("EtgMultiplayerCurrency.cs", "CoinGrantPacketSize = 65", "CoinGrantPacketSize = 61"),
            ("EtgMultiplayerIncome.cs", "revision > record.Revision", "revision >= record.Revision"),
            ("EtgMultiplayerIncome.cs", "nextRevision != 0u", "true"),
            ("EtgMultiplayerProtocol.cs", "Revision = 131", "Revision = 124"),
        ):
            changed = dict(self.sources)
            self.assertIn(old, changed[name])
            changed[name] = changed[name].replace(old, new)
            with self.subTest(old=old):
                self.assertEqual(coin_grant_state(changed)["state"], "unrecognized")

    def test_marker_bag(self):
        self.assertEqual(coin_grant_state({name: "\n".join(row[2] for row in shapes)
                                          for name, shapes in COIN_GRANT_SHAPES.items()})["state"], "unrecognized")

    def test_reviewed_protocol_versions_only(self):
        for version in (124, 125, 126, 127, 128, 129, 130, 131, 132, 255):
            changed = dict(self.sources)
            self.assertEqual(changed["EtgMultiplayerProtocol.cs"].count("Revision = 131;"), 1)
            changed["EtgMultiplayerProtocol.cs"] = changed["EtgMultiplayerProtocol.cs"].replace(
                "Revision = 131;", "Revision = " + str(version) + ";")
            self.assertEqual(coin_grant_state(changed)["state"],
                             "authoritative_grant_revision_admission_only" if version in (125, 126, 127, 128, 129, 130, 131) else "unrecognized")


if __name__ == "__main__":
    unittest.main()
