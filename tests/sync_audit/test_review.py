import sys
from pathlib import Path
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools/sync_audit"))
from audit import digest
from review import (anchor, animator_edge_allowed, RECOVERY_BASELINE_SHAPES, recovery_baseline_state,
                    RECOVERY_DURABILITY_SHAPES, recovery_durability_state,
                    RECOVERY_COIN_SHAPES, recovery_coin_state)


class ReviewTests(unittest.TestCase):
    def test_coin_rule_rejects_missing_method_boundaries(self):
        for source in ("", "\n".join(RECOVERY_COIN_SHAPES)):
            self.assertEqual(recovery_coin_state(source)["state"], "unrecognized")

    def test_coin_rule_recognizes_original_with_source_only_ceiling(self):
        source = ("private void InstallBaselineCoinState() {\n"
                  "ApplyLiveCoinBaseline(packet, coinOffset, coinCount);\n            liveCoinsInstalled = true;\n"
                  "}\nprivate static Guid baselineIdFrom() {}\n"
                  "private void ApplyLiveCoinBaseline() {\nif (worldCoins.ContainsKey(coinId)) continue;\n}")
        for text in (source, source.replace("\n", "\r\n")):
            result = recovery_coin_state(text)
            self.assertEqual(result["state"], "original_coin_missing_but_ready")
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_recovery_pending_adoption_preserves_prerequisite_rule(self):
        source = self.recovery_source().replace("wallet.AdoptBaseline(", "wallet.AdoptPendingBaseline(")
        self.assertEqual(recovery_baseline_state(source)["state"], "prerequisite_gate_only")

    def test_durability_rule_rejects_incomplete_sources(self):
        self.assertEqual(recovery_durability_state({})["state"], "unrecognized")
        current = {name: "\n".join(markers) for name, markers in RECOVERY_DURABILITY_SHAPES.items()}
        self.assertEqual(recovery_durability_state(current)["state"], "unrecognized")

    def recovery_source(self):
        return "\n".join(RECOVERY_BASELINE_SHAPES[:5]) + "\nprivate void InstallIncomeBaseline() {\n" + \
            "\n".join(RECOVERY_BASELINE_SHAPES[5:14]) + \
            "\n}\nprivate void InstallBaselineCoinState() {\n" + RECOVERY_BASELINE_SHAPES[14] + "\n}"

    def test_recovery_prerequisite_shapes_keep_source_only_ceiling(self):
        source = self.recovery_source()
        for text in (source, source.replace("\n", "\r\n")):
            result = recovery_baseline_state(text)
            self.assertEqual(result["state"], "prerequisite_gate_only")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
        original = source.replace(RECOVERY_BASELINE_SHAPES[7], "")
        self.assertEqual(recovery_baseline_state(original)["state"], "original_partial_install_before_ready")
        self.assertEqual(recovery_baseline_state("")["state"], "unrecognized")

    def test_recovery_prerequisite_missing_or_moved_gate_cannot_promote(self):
        source = self.recovery_source()
        for marker in RECOVERY_BASELINE_SHAPES:
            with self.subTest(marker=marker):
                self.assertNotEqual(recovery_baseline_state(source.replace(marker, ""))["state"],
                                    "prerequisite_gate_only")
        gate = RECOVERY_BASELINE_SHAPES[7]
        for after in (RECOVERY_BASELINE_SHAPES[8], RECOVERY_BASELINE_SHAPES[10]):
            changed = source.replace(gate, "").replace(after, after + "\n" + gate)
            self.assertEqual(recovery_baseline_state(changed)["state"], "unrecognized")

    def test_vfx_reachability_is_not_animator_subscription(self):
        self.assertFalse(animator_edge_allowed({"kind": "resource_reference",
            "evidence": {"property": "$.OtherVFX[0].vfxPool.effects[0].effects[0].effect"}}))
        for prop in ("$.ChildAnimator", "$.library"):
            self.assertTrue(animator_edge_allowed({"kind": "resource_reference", "evidence": {"property": prop}}))

    def test_review_drift_and_missing_anchor_fail_closed(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            path = root / "Case.cs"
            path.write_text("class C { int Value = 7; }\n", encoding="utf-8")
            baseline = {str(path): digest(path)}
            self.assertEqual(anchor(root, baseline, "Case.cs", "Value = 7")["lines"], [1])
            with self.assertRaisesRegex(ValueError, "anchor absent"):
                anchor(root, baseline, "Case.cs", "Value = 9")
            path.write_text("class C { int Value = 9; }\n", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "input changed"):
                anchor(root, baseline, "Case.cs", "Value = 9")
