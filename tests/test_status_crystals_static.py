"""Source routing checks for issue #434, not native rendering acceptance.

The original red baseline remains in Git history. Behavior is exercised by the
separate fixture compiling the complete crystal product sources.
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
        for name in (
            "EnemyStatus", "EnemyChildAnimator", "EnemyVfx", "EnemyDeathDrop", "EnemyShardFx",
            "StatusCrystals", "StatusCrystalsWire",
        ):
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
        self.assertIn("EnemyStatusRecordSize = 12;", self.sources["EnemyStatus"])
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

    def test_capture_uses_selected_native_prefab_and_effect_owned_complete_state(self):
        spawn = self.member("StatusCrystals", "StatusCrystalSpawn")
        self.assertIn("SpawnManager.SpawnVFX(prefab, position, rotation, ignoresPools)", spawn)
        self.assertIn("Array.IndexOf(StatusCrystalResources()", spawn)
        capture = self.member("StatusCrystals", "StatusCrystalEffectTickPostfix")
        self.assertIn("effectData.vfxObjects", capture)
        self.assertIn("actor.IsFrozen : actor.IsCheezen", capture)
        self.assertIn("if (complete)", capture)

    def test_native_pose_and_independent_instance_lifecycle_are_explicit(self):
        capture = self.member("StatusCrystals", "CaptureStatusCrystal")
        self.assertIn("transform.localPosition", capture)
        self.assertIn("transform.localRotation", capture)
        self.assertIn("sprite.attachParent == crystal.actor.sprite", capture)
        self.assertIn("debris.HasBeenTriggered", capture)
        detach = self.member("StatusCrystals", "StatusCrystalDetachPostfix")
        self.assertIn("crystal.effectData == effectData", detach)
        tick = self.member("StatusCrystals", "TickStatusCrystals")
        self.assertIn("CaptureStatusCrystal(crystal)", tick)
        self.assertIn("StatusCrystalPhase.Gone", tick)

    def test_client_draws_host_resource_and_debris_pose_without_gameplay_or_random(self):
        replay = self.member("StatusCrystals", "ApplyStatusCrystal")
        self.assertIn("StatusCrystalResources()[(int)record.kind - 1][record.resource]", replay)
        self.assertIn("actor.transform : SpawnManager.Instance.VFX", replay)
        self.assertIn("AttachRenderer(crystal.sprite)", replay)
        self.assertIn("DetachRenderer(crystal.sprite)", replay)
        self.assertIn("behavior.enabled = false", replay)
        self.assertIn("UnityEngine.Object.Destroy(behavior)", replay)
        self.assertNotRegex(replay, r"ApplyEffect\(|ApplyDamage\(|Trigger\(|Random\.|Goop")
        self.assertNotRegex(self.sources["StatusCrystals"], r"EnemyDeathDrop|EnemyShard|SpawnShardsOnDeath")

    def test_wire_validates_only_at_ingress_and_handler_consumes_typed_records(self):
        wire = self.sources["StatusCrystalsWire"]
        self.assertIn("Message = 0xDE", wire)
        self.assertIn("RecordSize = 74", wire)
        self.assertIn("public static bool Validate", wire)
        receive = self.member("StatusCrystals", "HandleStatusCrystals")
        self.assertIn("StatusCrystalsWire.Read(data, index)", receive)
        self.assertIn("SourceTickCodec.IsNewer(record.sequence, crystal.record.sequence)", receive)
        self.assertNotIn("Validate(", receive)
        self.assertNotRegex(self.sources["StatusCrystals"], r"\btry\b|\bcatch\b|SHA256|nameHash")


if __name__ == "__main__":
    program = unittest.main(exit=False, verbosity=2)
    result = program.result
    print(
        f"STATUS_CRYSTALS_STATIC checks={result.testsRun} failures={len(result.failures)} "
        f"errors={len(result.errors)} native=false"
    )
    sys.exit(0 if result.wasSuccessful() else 1)
