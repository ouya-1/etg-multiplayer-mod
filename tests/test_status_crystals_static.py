"""Known-baseline red probes for issue #434, not product acceptance tests.

These text checks locate the audited gaps only. Alternate implementations can
false-fail, and matching names cannot establish rendering or native correctness.
"""

import re
import sys
import unittest
from pathlib import Path


class StatusCrystalsStaticTests(unittest.TestCase):
    maxDiff = 300

    @classmethod
    def setUpClass(cls):
        root = Path(__file__).resolve().parent.parent
        cls.sources = {}
        for name in ("EnemyStatus", "EnemyChildAnimator", "EnemyVfx", "EnemyDeathDrop", "EnemyShardFx"):
            text = (root / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
            cls.sources[name] = re.sub(r"/\*.*?\*/|//[^\r\n]*", "", text, flags=re.S)

    @classmethod
    def member(cls, file, name):
        matches = re.findall(
            r"(?ms)^        (?:private|public|internal) [^\r\n]*\b"
            + re.escape(name)
            + r"\([^)]*\).*?^        \}",
            cls.sources[file],
        )
        if len(matches) != 1:
            raise ValueError(f"Expected one product member: {file}/{name}, found {len(matches)}")
        return matches[0]

    def test_control_existing_status_color_and_overhead_are_present(self):
        self.assertIn("MsgEnemyStatus = 0x8B;", self.sources["EnemyStatus"])
        self.assertIn("EnemyStatusRecordSize = 8;", self.sources["EnemyStatus"])
        self.assertIn('HasSourcedOverrideColor(StatusIdentifiers[2])', self.member("EnemyStatus", "ReadEnemyStatus"))
        apply = self.member("EnemyStatus", "ApplyEnemyStatusToActor")
        self.assertIn("RegisterOverrideColor(tint, StatusIdentifiers[b]);", apply)
        self.assertIn("SyncEnemyStatusVfx(id, actor, flags);", apply)
        self.assertIn("Instantiate(effect.OverheadVFX)", self.member("EnemyStatus", "SyncEnemyStatusVfx"))

    def test_control_child_slots_are_authored_prefab_paths(self):
        table = self.member("EnemyChildAnimator", "BuildEnemyChildTable")
        self.assertIn("ResolveEnemyResourcePrefab(guid)", table)
        self.assertIn("prefab.GetComponentsInChildren<tk2dSpriteAnimator>(true)", table)
        binding = self.member("EnemyChildAnimator", "BindEnemyChildSlot")
        self.assertIn("EnemyChildFind(entity.actor.transform, entity.table.paths[index])", binding)

    def test_control_existing_named_and_death_hooks_are_not_general_spawn_hooks(self):
        vfx = self.member("EnemyVfx", "InstallEnemyVfxHooks")
        self.assertIn("EnemyVfxPlayMethod()", vfx)
        self.assertIn("EnemyVfxStopMethod()", vfx)
        death = self.member("EnemyDeathDrop", "InstallEnemyDeathDropHooks")
        self.assertIn("typeof(HelmetController)", death)
        self.assertIn("typeof(ExplosionDebrisLauncher)", death)
        shards = self.member("EnemyShardFx", "ShardSpawnPostfix")
        self.assertIn("SpawnShardsOnDeath __instance", shards)
        self.assertIn("__instance.shardClusters", shards)

    def test_gap_fully_frozen_state_is_distinguished_from_partial_tint(self):
        capture = self.member("EnemyStatus", "ReadEnemyStatus")
        self.assertTrue("actor.IsFrozen" in capture, "The existing freeze bit reads a tint source, not complete freezing")

    def test_gap_cheese_crystals_have_state_separate_from_other_tint(self):
        capture = self.member("EnemyStatus", "ReadEnemyStatus")
        self.assertTrue("actor.IsCheezen" in capture, "OtherTint does not identify the native cheese crystallization state")

    def test_gap_native_crystal_instance_input_is_captured(self):
        capture_sources = "\n".join(self.sources.values())
        self.assertTrue("RuntimeGameActorEffectData" in capture_sources, "No audited lane captures the effect-owned crystal instance list")
        self.assertTrue("vfxObjects" in capture_sources, "No audited lane consumes the actual effect-owned crystal instances")

    def test_gap_crystal_replay_and_detachment_are_explicit(self):
        replay = self.sources["EnemyStatus"]
        self.assertIsNotNone(re.search(r"FreezeCrystals|CheeseCrystals", replay), "Overhead and fire replay have no native crystal resource path")
        self.assertTrue("DebrisObject" in replay, "Natural crystal removal is not only a Destroy endpoint")


if __name__ == "__main__":
    program = unittest.main(exit=False, verbosity=2)
    result = program.result
    print(
        f"STATUS_CRYSTALS_STATIC checks={result.testsRun} failures={len(result.failures)} "
        f"errors={len(result.errors)} native=false"
    )
    sys.exit(0 if result.wasSuccessful() else 1)
