import re
import unittest
from pathlib import Path


class KeybulletViewportStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        root = Path(__file__).resolve().parent.parent
        cls.source = (root / "src" / "EtgMultiplayerEnemyViews.cs").read_text(
            encoding="utf-8"
        )
        cls.hooks = cls.source.split("private void InstallEnemyViewportHooks(", 1)[
            1
        ].split("public static void EnemyViewportPrefix(", 1)[0]

    def test_update_and_damage_flee_share_existing_scope(self):
        self.assertRegex(
            self.hooks,
            re.compile(
                r'foreach \(string method in new string\[\] \{ "Update", "Flee" \}\)'
                r'\s+harmony\.Patch\(AccessTools\.Method\(typeof\(KeybulletFleeBehavior\), method\),'
                r'\s+prefix: new HarmonyMethod\(hooks\.GetMethod\("EnemyViewportPrefix"\)\),'
                r'\s+finalizer: new HarmonyMethod\(hooks\.GetMethod\("EnemyViewportFinalizer"\)\)\);'
            ),
        )

    def test_flee_point_uses_existing_player_body_transpiler(self):
        self.assertRegex(
            self.hooks,
            r'harmony\.Patch\(AccessTools\.Method\(typeof\(KeybulletFleeBehavior\), "GetFleePoint"\),'
            r'\s+transpiler: new HarmonyMethod\(hooks\.GetMethod\("EnemyTeleportBodyTranspiler"\)\)\);',
        )
        self.assertIn(
            "return scope != null && owner is PlayerController ? scope.target : owner.specRigidbody;",
            self.source,
        )

    def test_native_teleport_hooks_remain(self):
        self.assertIn("typeof(TeleportBehavior)", self.hooks)
        self.assertIn("typeof(SpectreTeleportBehavior)", self.hooks)
        self.assertIn(
            'behavior == typeof(ShelletonRespawnController) ? "Reposition"', self.hooks
        )
        self.assertIn(': "DoTeleport"),', self.hooks)
        self.assertIn(
            'AccessTools.Method(typeof(BraveUtility), "ViewportToWorldpoint")', self.hooks
        )


if __name__ == "__main__":
    unittest.main()
