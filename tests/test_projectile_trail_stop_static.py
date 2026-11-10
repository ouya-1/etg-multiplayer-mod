import re
import unittest
from pathlib import Path


class ProjectileTrailStopStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.root = Path(__file__).resolve().parent.parent
        source = cls.root / "src"
        cls.projectiles = (source / "EtgMultiplayerProjectiles.cs").read_text(
            encoding="utf-8"
        )
        cls.reflection = (source / "EtgMultiplayerProjectileReflectionReplicas.cs").read_text(
            encoding="utf-8"
        )
        cls.policy = (source / "EtgMultiplayerBirthGroupPolicy.cs").read_text(
            encoding="utf-8"
        )
        cls.protocol = (source / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8")
        cls.capture = cls.projectiles.split("private void ReadHostProjectile(", 1)[
            1
        ].split("internal static readonly bool legacyReplicaClock", 1)[0]
        cls.decode = cls.projectiles.split("private void HandleProjectileSnapshot(", 1)[
            1
        ].split("private readonly Dictionary<ProjectileResourceKey", 1)[0]
        cls.apply = cls.projectiles.split("private void ApplyProjectileVisual(", 1)[
            1
        ].split("private void HandleProjectileRemove(", 1)[0]

    def test_capture_reads_actual_native_stopping_state(self):
        self.assertIn(
            'typeof(ProjectileTrailRendererController).GetField("isStopping",\n'
            "                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)",
            self.projectiles,
        )
        self.assertIn("state.stoppingTrailLifetime = 0f;", self.capture)
        self.assertIn("projectileTrailStoppingField.GetValue(trailController)", self.capture)
        self.assertIn("state.flags |= 0x10;", self.capture)
        self.assertIn(
            "state.stoppingTrailLifetime = trailController.customTrailRenderer.lifeTime;",
            self.capture,
        )
        self.assertIn(
            "if (trailController.customTrailRenderer.emit) state.flags |= 0x20;",
            self.capture,
        )
        self.assertNotIn("numberOfBounces", self.capture)

    def test_record_and_birth_chunks_fit_datagram_budget(self):
        self.assertIn("ProjectileRecordSize = 52;", self.projectiles)
        self.assertIn("MaxProjectileSnapshotRecords = 22;", self.projectiles)
        self.assertIn("RecordsPerPacket = 22;", self.policy)
        self.assertIn("ProjectileRecordSize = 52;", self.policy)
        self.assertIn(
            "ProjectileWire.WriteSingle(packet, offset + 48, state.stoppingTrailLifetime);",
            self.projectiles,
        )
        self.assertIn("new byte[ProjectileRecordSize]", self.projectiles)
        self.assertIn("WriteProjectileRecord(member.record, 0, state);", self.projectiles)
        self.assertLessEqual(16 + 22 * 52, 1200 - 36)
        self.assertGreater(16 + 23 * 52, 1200 - 36)

    def test_boundary_decodes_and_validates_lifetime_once(self):
        self.assertIn(
            "float stoppingTrailLifetime = BitConverter.ToSingle(packet, offset + 48);",
            self.decode,
        )
        self.assertIn("(flags & ~(15 | 0x10 | 0x20 | 0x80)) != 0", self.decode)
        self.assertEqual(self.decode.count("!IsFinite(stoppingTrailLifetime)"), 1)
        self.assertIn("stoppingTrailLifetime < 0f", self.decode)
        self.assertIn("state.stoppingTrailLifetime = stoppingTrailLifetime;", self.decode)
        self.assertIn("packet[5] != ProtocolRevision", self.decode)
        self.assertIn(
            "packet.Length != ProjectileHeaderSize + packet[6] * ProjectileRecordSize",
            self.decode,
        )
        self.assertIn("!IsProjectileSampleNewer(sequence, previous.sequence)", self.decode)

    def test_every_visual_apply_projects_stop_without_restarting_coroutine(self):
        self.assertIn(
            "if ((state.flags & 0x10) != 0 && trailController != null "
            "&& trailController.customTrailRenderer != null)",
            self.apply,
        )
        self.assertIn("projectileTrailStoppingField.SetValue(trailController, true);", self.apply)
        self.assertIn(
            "trailController.customTrailRenderer.lifeTime = state.stoppingTrailLifetime;",
            self.apply,
        )
        self.assertIn(
            "trailController.customTrailRenderer.emit = (state.flags & 0x20) != 0;",
            self.apply,
        )
        self.assertLess(
            self.apply.index("projectileTrailStoppingField.SetValue"),
            self.apply.index("if (projectile.sprite == null"),
        )
        self.assertNotIn(".Stop()", self.apply)
        self.assertNotIn("projectileTrailStoppingField.GetValue", self.apply)
        self.assertNotIn("IsFinite(stoppingTrailLifetime)", self.apply)
        self.assertEqual(self.projectiles.count("ApplyProjectileVisual(state);"), 3)
        self.assertIn("projectile.specRigidbody.CollideWithTileMap = false;", self.projectiles)

    def test_protocol_advances_past_pre_trail_integration(self):
        revision = re.search(r"public const byte Revision = (\d+);", self.protocol)
        self.assertIsNotNone(revision)
        self.assertGreaterEqual(int(revision.group(1)), 237)

    def test_reflection_snapshot_preserves_world_trail_stop_bits(self):
        self.assertIn("state.flags & (12 | 0x30)", self.reflection)
        self.assertNotIn("state.flags & 12)", self.reflection)

    def test_adjacent_extracted_members_keep_new_native_dependency(self):
        tests = self.root / "tests"
        for name in (
            "test_projectile_creation.ps1",
            "test_projectile_motion.ps1",
            "test_projectile_reflection_authority.ps1",
            "test_projectile_reflection_native.ps1",
            "test_projectile_reflection_client_authority.ps1",
            "test_projectile_reflection_client_authority_memory.ps1",
        ):
            with self.subTest(runner=name):
                self.assertIn(
                    "'projectileTrailStoppingField'",
                    (tests / name).read_text(encoding="utf-8"),
                )
        for name in (
            "ProjectileCreationTests.cs",
            "ProjectileMotionTests.cs",
            "ProjectileReflectionAuthorityTests.cs",
            "ProjectileReflectionNativeTests.cs",
        ):
            with self.subTest(fixture=name):
                fixture = (tests / name).read_text(encoding="utf-8")
                self.assertIn("private bool isStopping;", fixture)
                self.assertIn("public CustomTrailRenderer customTrailRenderer;", fixture)
                self.assertIn("ProjectileTrailRendererController TrailRendererController", fixture)


if __name__ == "__main__":
    unittest.main()
