import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import GOOP_PLAYER_STEP_SHAPES, goop_player_step_state

CURRENT = "player_step_lifetime_host_only_native_acceptance_open"


def source():
    return (PROJECT / "src/EtgMultiplayerGoop.cs").read_text(encoding="utf-8-sig")


class GoopPlayerStepTests(unittest.TestCase):
    def test_current_and_crlf_source_only(self):
        for text in (source(), source().replace("\n", "\r\n")):
            result = goop_player_step_state(text)
            self.assertEqual(result["state"], CURRENT)
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_frozen_before(self):
        path = PROJECT / "local/sync-implementation-20261009-084000/goop-step-before-src-20261010-220941-413/EtgMultiplayerGoop.cs"
        self.assertEqual(goop_player_step_state(path.read_text(encoding="utf-8-sig"))["state"],
                         "original_local_victim_can_age_goop_cells")

    def test_every_marker_owned(self):
        for key, (start, end, markers) in GOOP_PLAYER_STEP_SHAPES.items():
            for marker in markers:
                with self.subTest(key=key, marker=marker):
                    text = source()
                    block = text.partition(start)[2].partition(end)[0]
                    text = text.replace(block, block.replace(marker, "/* removed */")) + "\n" + marker
                    self.assertNotEqual(goop_player_step_state(text)["state"], CURRENT)

    def test_lifetime_write_guard_not_local_victim_permission(self):
        text = source().replace("plugin.hosting && !plugin.goopNativeInstalling", "!plugin.goopNativeInstalling")
        self.assertNotEqual(goop_player_step_state(text)["state"], CURRENT)

    def test_labels_captured_before_clear(self):
        text = source().replace("gate.labels.AddRange(store.labels);", "").replace(
            "store.labels.Clear();", "store.labels.Clear();\ngate.labels.AddRange(store.labels);")
        self.assertNotEqual(goop_player_step_state(text)["state"], CURRENT)

    def test_pop_pair_and_branch_direction_exact(self):
        for old, new in (("OpCodes.Brtrue, write", "OpCodes.Brfalse, write"),
                         ("new CodeInstruction(OpCodes.Pop), new CodeInstruction(OpCodes.Pop)",
                          "new CodeInstruction(OpCodes.Pop)")):
            self.assertNotEqual(goop_player_step_state(source().replace(old, new))["state"], CURRENT)

    def test_empty_or_marker_bags_unrecognized(self):
        for text in ("", "\n".join(marker for row in GOOP_PLAYER_STEP_SHAPES.values() for marker in row[2])):
            self.assertEqual(goop_player_step_state(text)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
