"""Check the S2 source wiring without loading game assemblies or invoking the compiler."""

import re
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]


class GhostInputStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.input_source = (ROOT / "src/EtgMultiplayerGhostInput.cs").read_text(encoding="utf-8-sig")
        cls.lifecycle = (ROOT / "src/EtgMultiplayerLifecycle.cs").read_text(encoding="utf-8-sig")
        cls.blanks = (ROOT / "src/EtgMultiplayerBlanks.cs").read_text(encoding="utf-8-sig")

    def test_blank_prefix_is_connected_to_both_native_uses(self):
        self.assertRegex(self.lifecycle, r'foreach \(string method in new string\[\] \{ "DoGhostBlank", "DoConsumableBlank" \}\)\s*'
                         r'harmony\.Patch\(AccessTools\.Method\(typeof\(PlayerController\), method\),\s*'
                         r'prefix: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "GhostBlankPrefix"\)\)')
        self.assertRegex(self.input_source, r'public static bool GhostBlankPrefix\(PlayerController __instance\)\s*\{\s*'
                         r'EtgMultiplayerPlugin plugin = Instance;\s*'
                         r'if \(plugin == null \|\| !plugin\.sessionStarted \|\| !__instance\.IsGhost\) return true;\s*'
                         r'plugin\.ghostBlankUseBlocked\+\+;\s*return false;\s*\}')

    def test_active_item_use_is_rejected_before_native_consumption(self):
        self.assertIn('harmony.Patch(AccessTools.Method(typeof(PlayerItem), "Use"),', self.lifecycle)
        self.assertIn('prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostActiveItemPrefix")', self.lifecycle)
        self.assertRegex(self.input_source, r'public static bool GhostActiveItemPrefix\(PlayerController user, ref bool __result,\s*'
                         r'ref float destroyTime\)\s*\{\s*EtgMultiplayerPlugin plugin = Instance;\s*'
                         r'if \(plugin == null \|\| !plugin\.sessionStarted \|\| !user\.IsGhost\) return true;\s*'
                         r'plugin\.ghostItemUseBlocked\+\+;\s*destroyTime = -1f;\s*__result = false;\s*return false;\s*\}')

    def test_ghost_item_key_has_a_separate_input_counter(self):
        self.assertRegex(self.lifecycle, r'harmony\.Patch\(AccessTools\.Method\(typeof\(PlayerController\), "HandlePlayerInput"\),\s*'
                         r'prefix: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "GhostItemInputPrefix"\),\s*'
                         r'transpiler: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "CoopInteractionInputTranspiler"\)\)')
        self.assertIn('GungeonActions ___m_activeActions', self.input_source)
        self.assertIn('|| ___m_activeActions == null) return;', self.input_source)
        self.assertIn('if (___m_activeActions.UseItemAction.WasPressed) plugin.ghostItemInputBlocked++;', self.input_source)
        self.assertNotIn('ConsumeButton', self.input_source)

    def test_item_side_effects_are_blocked_before_player_item_use(self):
        self.assertIn('harmony.Patch(AccessTools.Method(typeof(PlayerController), "UseItem"),', self.lifecycle)
        self.assertIn('harmony.Patch(AccessTools.Method(typeof(PlayerSpaceshipController), "FireMissileVolley"),', self.lifecycle)
        self.assertEqual(self.lifecycle.count('prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostItemActionPrefix")'), 2)
        self.assertRegex(self.input_source, r'public static bool GhostItemActionPrefix\(PlayerController __instance\)\s*\{\s*'
                         r'EtgMultiplayerPlugin plugin = Instance;\s*'
                         r'if \(plugin == null \|\| !plugin\.sessionStarted \|\| !__instance\.IsGhost\) return true;\s*'
                         r'plugin\.ghostItemUseBlocked\+\+;\s*return false;\s*\}')

    def test_status_hint_is_single_and_only_while_ghost(self):
        hint = '幽灵状态：不能使用道具与 Blank，等待队友救援'
        self.assertEqual(self.lifecycle.count(hint), 1)
        self.assertRegex(self.lifecycle, r'if \(gm\.PrimaryPlayer != null && gm\.PrimaryPlayer\.IsGhost\)\s*UiSkin\.DrawTip')

    def test_ordinary_blank_replay_and_product_boundaries_are_unchanged(self):
        self.assertNotIn('ForceBlank', self.input_source)
        self.assertNotIn('GhostBlankPrefix', self.blanks)
        for forbidden in ('SaveManager', 'GameStatsManager', 'ForceSetCurrentHealth', 'new GameObject',
                          'SetInputOverride', 'IsGhost =', 'try', 'catch'):
            self.assertNotIn(forbidden, self.input_source)
        self.assertEqual(len(re.findall(r'public static (?:bool|void) Ghost', self.input_source)), 4)


if __name__ == "__main__":
    print("STATIC SOURCE WIRING ONLY: compiler and game not invoked")
    unittest.main()
