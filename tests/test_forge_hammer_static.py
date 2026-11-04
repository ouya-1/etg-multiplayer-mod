"""Known-baseline red probes for issue #430, not product acceptance tests.

Text/name checks only locate the audited gaps. A green result cannot establish
runtime correctness; comments can satisfy names and other partials can false-fail.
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
        cls.bank_callback = cls.member("EnemyBankProjectileCreated")
        cls.bank_handler = cls.member("HandleTrapBankProjectile")
        cls.replica_create = cls.member("CreateRemoteProjectileCore")

    @classmethod
    def member(cls, name):
        matches = re.findall(
            r"(?ms)^        (?:private|public|internal) [^\r\n]*\b"
            + re.escape(name)
            + r"\([^)]*\).*?^        \}",
            cls.projectiles,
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
        self.assertIn("ProjectileRecordSize = 48;", self.projectiles)
        self.assertIn("MaxProjectileSnapshotRecords = 23;", self.projectiles)
        self.assertIn("public const byte Revision = 151;", self.protocol)
        self.assertLessEqual(16 + 23 * 48, 1200 - 36)
        self.assertIn(
            "return authorityWindowOpen && locallyResolvable;",
            self.member("TrapSuppressionAllowed"),
        )

    def test_gap_forge_hammer_bank_is_admitted_before_turret_filter(self):
        admission = self.bank_handler.split("if (IsClient)", 1)[0]
        admitted_types = re.findall(
            r"GetComponent(?:InParent)?<([A-Za-z][A-Za-z0-9_]*)>", admission
        )
        self.assertIn(
            "ForgeHammerController",
            admitted_types,
            "ForgeHammer root bank returns at the CartTurret/SimpleTurret admission filter",
        )

    def test_gap_client_hammer_does_not_use_short_turret_fail_open_window(self):
        client = self.bank_handler.split("if (IsClient)", 1)[1].split(
            "if (!hosting)", 1
        )[0]
        authority = client.split("bool authorityOpen", 1)[0]
        self.assertRegex(
            authority,
            r"(?i)hammer",
            "No hammer-specific authority decision precedes the turret window",
        )

    def test_gap_hammer_replica_does_not_refresh_global_turret_window(self):
        condition = re.search(
            r"(?s)if \(TrapBulletKindOf\((.*?)trapAuthoritySeenAt =",
            self.replica_create,
        )
        self.assertIsNotNone(condition, "Expected the existing trap-kind authority gate")
        self.assertRegex(
            condition.group(1),
            r"(?i)hammer",
            "The existing bank-kind gate cannot distinguish hammer from turret replicas",
        )

    def test_gap_hammer_phase_has_a_named_environment_adapter(self):
        self.assertIn(
            "ForgeHammerController",
            self.environment,
            "BasicTrap Trigger replay has no ForgeHammer six-state/target/subsprite adapter",
        )


if __name__ == "__main__":
    unittest.main()
