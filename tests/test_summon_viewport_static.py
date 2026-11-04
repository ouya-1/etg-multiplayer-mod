import unittest
from pathlib import Path


class SummonViewportStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        root = Path(__file__).resolve().parent.parent
        source = (root / "src" / "EtgMultiplayerEnemyViews.cs").read_text(encoding="utf-8")
        cls.hooks = source.split("private void InstallEnemyViewportHooks(", 1)[1].split(
            "public static void EnemyViewportPrefix(", 1
        )[0]

    def test_summon_prepare_spawn_registration(self):
        self.assertIn("typeof(SummonEnemyBehavior)", self.hooks)
        self.assertIn(
            'behavior == typeof(SummonEnemyBehavior) ? "PrepareSpawn" : "DoTeleport"',
            self.hooks,
        )

    def test_existing_scope_hooks_are_reused(self):
        self.assertIn(
            'prefix: new HarmonyMethod(hooks.GetMethod("EnemyViewportPrefix"))', self.hooks
        )
        self.assertIn(
            'finalizer: new HarmonyMethod(hooks.GetMethod("EnemyViewportFinalizer"))',
            self.hooks,
        )

    def test_existing_teleport_registrations_remain(self):
        self.assertIn("typeof(TeleportBehavior)", self.hooks)
        self.assertIn("typeof(SpectreTeleportBehavior)", self.hooks)
        self.assertIn('behavior == typeof(ShelletonRespawnController) ? "Reposition"', self.hooks)


if __name__ == "__main__":
    unittest.main()
