import sys
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools/sync_audit"))
from review import RECOVERY_COIN_IDENTITY_SHAPES, recovery_coin_identity_state


class CoinIdentityReviewTests(unittest.TestCase):
    def source(self):
        return (
            "private void HandleCoinBaseline(byte[] packet) {\n"
            + RECOVERY_COIN_IDENTITY_SHAPES[0]
            + "\nInstallIncomeBaseline(commitSeq, cumulative, cutRevision, packet, offset, terminalCount,\n"
            "coinOffset, coinCount, branch);\n}\n"
            "private static bool ValidateLiveCoinBaselineRows(byte[] packet, int coinOffset, int coinCount) {\n"
            + "\n".join(RECOVERY_COIN_IDENTITY_SHAPES[1:])
            + "\n}\nprivate void InstallIncomeBaseline() {}\n")

    def test_original_and_candidate_are_source_evidence_only(self):
        source = self.source()
        original = source.replace(RECOVERY_COIN_IDENTITY_SHAPES[0], "").partition(
            "private static bool ValidateLiveCoinBaselineRows(")[0] + "private void InstallIncomeBaseline() {}"
        for text, expected in ((source, "coin_row_identity_preflight_only"),
                               (original, "original_conflicting_coin_rows_accepted")):
            for newlines in (text, text.replace("\n", "\r\n")):
                result = recovery_coin_identity_state(newlines)
                self.assertEqual(result["state"], expected)
                self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_missing_markers_fail_closed(self):
        source = self.source()
        for marker in RECOVERY_COIN_IDENTITY_SHAPES:
            with self.subTest(marker=marker):
                self.assertNotEqual(recovery_coin_identity_state(source.replace(marker, ""))["state"],
                                    "coin_row_identity_preflight_only")
        for source in ("", "\n".join(RECOVERY_COIN_IDENTITY_SHAPES)):
            self.assertEqual(recovery_coin_identity_state(source)["state"], "unrecognized")

    def test_late_gate_or_wrong_method_cannot_promote(self):
        gate = RECOVERY_COIN_IDENTITY_SHAPES[0]
        source = self.source().replace(gate, "")
        changed = source.replace("coinOffset, coinCount, branch);", "coinOffset, coinCount, branch);\n" + gate)
        self.assertEqual(recovery_coin_identity_state(changed)["state"], "unrecognized")
        self.assertEqual(recovery_coin_identity_state(source + gate)["state"], "unrecognized")

    def test_changed_comparison_or_retry_cannot_promote(self):
        for old, new in (
            ("field = 4", "field = 6"),
            ("CoinBaselineCoinSize - 2", "CoinBaselineCoinSize"),
            ("return false;", "return true;"),
            ('RequestIncomeBaseline("conflicting-coin-baseline");', ""),
        ):
            with self.subTest(old=old):
                self.assertEqual(recovery_coin_identity_state(self.source().replace(old, new))["state"],
                                 "unrecognized")


if __name__ == "__main__":
    unittest.main()
