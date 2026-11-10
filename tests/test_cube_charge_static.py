import re
import unittest
from pathlib import Path


class CubeChargeStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        root = Path(__file__).resolve().parent.parent
        cls.targets = (root / "src" / "EtgMultiplayerTargets.cs").read_text(
            encoding="utf-8"
        )
        cls.vitals = (root / "src" / "EtgMultiplayerVitals.cs").read_text(
            encoding="utf-8"
        )
        cls.protocol = (root / "src" / "EtgMultiplayerProtocol.cs").read_text(
            encoding="utf-8"
        )

    def test_update_only_adds_remote_check_to_native_tail(self):
        self.assertRegex(
            self.targets,
            r'harmony\.Patch\(AccessTools\.Method\(typeof\(ZeldaChargeBehavior\), "Update"\),'
            r'\s+transpiler: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "RemoteCubeChargeTranspiler"\)\);',
        )
        self.assertIn(
            "instructions[instructions.Count - 2].opcode = OpCodes.Ldarg_0;",
            self.targets,
        )
        self.assertRegex(
            self.targets,
            r'instructions\.Insert\(instructions\.Count - 1, new CodeInstruction\(OpCodes.Call,'
            r'\s+typeof\(EtgMultiplayerPlugin\)\.GetMethod\("TryRemoteCubeCharge"\)\)\);',
        )

    def test_all_live_room_targets_use_native_prediction_and_direction_order(self):
        self.assertIn(
            "foreach (KeyValuePair<int, SpeculativeRigidbody> pair in plugin.remoteTargetBodies)",
            self.targets,
        )
        self.assertIn("!plugin.IsRemoteEnemyTargetInRoom(body, room)", self.targets)
        self.assertIn("(plugin.playerVitals[pair.Key].flags & 2) != 0", self.targets)
        self.assertRegex(
            self.targets,
            r'if \(behavior\.leadAmount > 0f\)\s+'
            r'point = Vector2\.Lerp\(point, point \+ body\.Velocity \* primeTime, behavior\.leadAmount\);',
        )
        directions = re.findall(r"direction = (-?Vector2\.(?:right|up));", self.targets)
        self.assertEqual(
            directions, ["-Vector2.right", "Vector2.right", "-Vector2.up", "Vector2.up"]
        )
        self.assertEqual(self.targets.count("BraveMathCollege.AABBContains("), 4)
        adapter = self.targets.split("public static BehaviorResult TryRemoteCubeCharge(", 1)[
            1
        ].split("public static void RemoteTargetSightPostfix(", 1)[0]
        self.assertNotIn("IsReady(", adapter)
        self.assertNotIn("Viewport", adapter)
        self.assertNotIn("IsLivingLocalRoomOccupant", adapter)
        self.assertLess(
            adapter.index("CubeChargeDirection.SetValue("),
            adapter.index("CubeChargeState.Invoke("),
        )
        self.assertIn("CubeChargeEveryFrame.SetValue(behavior, true);", adapter)
        self.assertIn("return BehaviorResult.RunContinuous;", adapter)
        self.assertIn(
            'AccessTools.PropertySetter(typeof(ZeldaChargeBehavior), "State")', self.targets
        )

    def test_falling_bit_uses_existing_vitals_flow_without_redefining_death(self):
        self.assertIn("| (player.IsFalling ? 2 : 0)", self.vitals)
        self.assertEqual(self.vitals.count("player.IsFalling"), 1)
        self.assertIn("(vitals.flags & ~3) != 0", self.vitals)
        self.assertIn("localVitals.flags != flags", self.vitals)
        self.assertIn("localVitals.flags = flags;", self.vitals)
        self.assertIn("(incoming.flags & 1) != 0", self.vitals)
        self.assertIn("private const int VitalsCoreSize = 56;", self.vitals)
        self.assertIn("private const int VitalsRecordSize = 56 + VitalsEquipBytes;", self.vitals)

    def test_protocol_changes_without_replacing_existing_target_hooks(self):
        revision = re.search(r"public const byte Revision = (\d+);", self.protocol)
        self.assertIsNotNone(revision)
        self.assertGreaterEqual(int(revision.group(1)), 233)
        self.assertIn('typeof(AIBulletBank).GetMethod("PlayerPosition")', self.targets)
        self.assertIn('typeof(AIActor).GetMethod("HasLineOfSightToRigidbody")', self.targets)
        self.assertIn("InstallEnemyViewportHooks(harmony);", self.targets)


if __name__ == "__main__":
    unittest.main()
