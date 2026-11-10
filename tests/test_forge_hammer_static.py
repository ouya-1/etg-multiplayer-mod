"""Product wiring checks for #430; the frozen PR431 red run is not rewritten.

Behavior is exercised by test_forge_hammer_product.ps1, not by these source checks.
"""

import re
import unittest
from pathlib import Path


class ForgeHammerStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.root = Path(__file__).resolve().parent.parent
        cls.projectiles = (cls.root / "src" / "EtgMultiplayerProjectiles.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.environment = (cls.root / "src" / "EtgMultiplayerEnvironment.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.protocol = (cls.root / "src" / "EtgMultiplayerProtocol.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.hammer = (cls.root / "src" / "EtgMultiplayerForgeHammer.cs").read_text(encoding="utf-8-sig")
        cls.wire = (cls.root / "src" / "EtgMultiplayerForgeHammerWire.cs").read_text(encoding="utf-8-sig")
        cls.bank_callback = cls.member("EnemyBankProjectileCreated")
        cls.bank_handler = cls.member("HandleTrapBankProjectile")
        cls.replica_create = cls.member("CreateRemoteProjectileCore")

    @classmethod
    def member(cls, name, source=None):
        source = cls.projectiles if source is None else source
        matches = re.findall(
            r"(?ms)^        (?:private|public|internal) [^\r\n]*\b"
            + re.escape(name)
            + r"\([^)]*\).*?^        \}",
            source,
        )
        if len(matches) != 1:
            raise ValueError(f"Expected one product member: {name}, found {len(matches)}")
        return matches[0]

    def test_control_actual_bank_hook_and_owner_fallback(self):
        hooks = self.member("InstallProjectileHooks")
        capture = self.member("CaptureEnemyProjectile")
        self.assertIn('typeof(AIBulletBank).GetMethod("CreateProjectileFromBank"', hooks)
        self.assertIn('GetMethod("EnemyBankProjectileCreated")', hooks)
        self.assertIn("if (__instance.aiActor == null)", self.bank_callback)
        self.assertIn(
            "plugin.HandleTrapBankProjectile(__instance, bulletName, __result, false);",
            self.bank_callback,
        )
        self.assertIn("AIActor actor = projectile.Owner as AIActor;", capture)
        self.assertIn("actor == null || !TryFindEnemyActor(actor, out owner)", capture)

    def test_control_existing_frame_budget_and_turret_contract(self):
        self.assertIn("ProjectileHeaderSize = 16;", self.projectiles)
        self.assertIn("ProjectileRecordSize = 52;", self.projectiles)
        self.assertIn("MaxProjectileSnapshotRecords = 22;", self.projectiles)
        self.assertLessEqual(16 + 22 * 52, 1200 - 36)
        self.assertIn(
            "return authorityWindowOpen && locallyResolvable;",
            self.member("TrapSuppressionAllowed"),
        )

    def test_forge_hammer_bank_is_admitted_before_turret_filter(self):
        self.assertLess(self.bank_callback.index("TryCaptureForgeHammerProjectile"), self.bank_callback.index("IsLotJBank"))
        capture = self.member("TryCaptureForgeHammerProjectile", self.hammer)
        self.assertIn("bank.GetComponent<ForgeHammerController>()", capture)
        self.assertIn("RegisterHostProjectile(projectile, TrapOwnerFamily, ForgeHammerProjectileKind,", capture)
        self.assertIn("binding.ImpactProjectiles.Add(id)", capture)
        self.assertNotIn("TrapBulletResourceHash", capture)

    def test_client_hammer_does_not_use_short_turret_fail_open_window(self):
        self.assertNotIn("TrapAuthorityWindowSeconds", self.hammer)
        cycle = self.member("ForgeHammerLocalCyclePrefix", self.hammer)
        self.assertIn("!plugin.IsClient", cycle)
        update = self.member("ForgeHammerUpdatePrefix", self.hammer)
        self.assertIn("if (plugin.IsClient) return false;", update)
        apply = self.member("ApplyForgeHammer", self.hammer)
        self.assertIn("frame.Impact > binding.AppliedImpact", apply)
        self.assertIn("overlap.healthHaver.ApplyDamage(0.5f", apply)
        for forbidden in ("Exploder", "AddGoop", "Initialize()", "Random.Range", "DoScreenShake"):
            self.assertNotIn(forbidden, apply)

    def test_hammer_replica_does_not_refresh_global_turret_window(self):
        self.assertIn("if (IsTrapOwner(state.owner) && state.kind != ForgeHammerProjectileKind)", self.replica_create)
        resolver = self.member("ResolveProjectilePrefab")
        self.assertLess(resolver.index("ResolveForgeHammerProjectilePrefab(state)"), resolver.index("ResolveResourceKey"))
        resource = self.member("ResolveResourceKey")
        self.assertIn("state.kind == ForgeHammerProjectileKind", resource)
        self.assertNotIn("trapAuthoritySeenAt", self.hammer)

    def test_hammer_phase_has_a_named_adapter_and_single_decode(self):
        for method in ("InstallForgeHammerHooks", "TickForgeHammers", "HandleForgeHammer", "ClearForgeHammers"):
            self.member(method, self.hammer)
        for animation in ("hammer.spriteAnimator", "hammer.TargetAnimator", "hammer.ShadowAnimator", "hammer.HitEffectAnimator"):
            self.assertIn(animation, self.hammer)
        for phase in ("InitialDelay", "PreSwing", "Swing", "Grounded", "UpSwing", "Gone"):
            self.assertIn(phase, self.wire)
        self.assertEqual(self.hammer.count("ForgeHammerWire.TryRead("), 1)
        self.assertIn("Message = 0xDD;", self.wire)
        self.assertIn("GlobalDungeonData.ValidTilesets.FORGEGEON", self.hammer)


if __name__ == "__main__":
    unittest.main()
