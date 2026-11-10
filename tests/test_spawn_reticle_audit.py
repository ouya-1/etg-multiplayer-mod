import csv
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parent.parent


class SpawnReticleStaticAuditTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with (ROOT / "docs/current/issue513-spawn-reticle-prefabs.tsv").open(
            encoding="utf-8", newline=""
        ) as stream:
            cls.rows = list(csv.DictReader(stream, delimiter="\t"))
        cls.plugin = (ROOT / "src/EtgMultiplayerMod.cs").read_text(encoding="utf-8-sig")
        cls.world = (ROOT / "src/EtgMultiplayerWorld.cs").read_text(encoding="utf-8-sig")
        cls.audio = (ROOT / "src/EtgMultiplayerEnemyScriptAudio.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.delivery = (ROOT / "src/EtgMultiplayerAuthoredAudioDelivery.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.playback = (ROOT / "src/EtgMultiplayerAuthoredAudioPlayback.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.transport = (ROOT / "src/EtgMultiplayerAuthoredAudioTransport.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.vfx = (ROOT / "src/EtgMultiplayerReinforcementVfx.cs").read_text(
            encoding="utf-8-sig"
        )
        cls.wire = (ROOT / "src/EtgMultiplayerReinforcementVfxWire.cs").read_text(
            encoding="utf-8-sig"
        )

    def test_complete_ordinary_prefab_census(self):
        self.assertEqual(len(self.rows), 189)
        self.assertEqual(len({row["GUID"] for row in self.rows}), 189)
        self.assertEqual(len({row["EntryIndex"] for row in self.rows}), 189)
        self.assertEqual(
            {value: sum(row["reinforceType"] == value for row in self.rows)
             for value in ("0", "1", "2")},
            {"0": 179, "1": 1, "2": 9},
        )
        self.assertTrue(all(len(row) == 8 and None not in row for row in self.rows))
        self.assertTrue(all(re.fullmatch(r"[0-9a-f]{32}", row["GUID"]) for row in self.rows))

    def test_instant_and_skip_are_not_missing_red_circles(self):
        self.assertEqual(
            {row["Prefab"] for row in self.rows if row["reinforceType"] == "2"},
            {"Chicken", "Snake", "Zombullet", "Zombullet_Summoned",
             "BossFinalRobot_Critter01", "BossFinalRobot_Critter02", "BossFinalRobot_Critter03",
             "CandleRat", "NormalRat"},
        )
        self.assertEqual(
            [row["Prefab"] for row in self.rows if row["reinforceType"] == "1"],
            ["GrimReaper"],
        )

    def test_custom_reinforcement_is_a_fullvfx_exception(self):
        custom = [row for row in self.rows if row["customReinforceDoer"]]
        self.assertEqual(len(custom), 1)
        self.assertEqual(custom[0]["GUID"], "556e9f2a10f9411cb9dbfd61e0e0f1e1")
        self.assertEqual(custom[0]["reinforceType"], "0")
        self.assertEqual(custom[0]["customReinforceDoer"], "BossFinalConvictHegemonyReinforceDoer")

    def test_audio_override_values_are_not_dropped(self):
        overrides = {
            row["Prefab"]: (row["OverrideSpawnReticleAudio"], row["OverrideSpawnAppearAudio"])
            for row in self.rows
            if row["OverrideSpawnReticleAudio"] or row["OverrideSpawnAppearAudio"]
        }
        self.assertEqual(overrides, {
            "BossFinalMarine_Imp": ("Play_ENM_spawn_reticle_02", "Play_ENM_spawn_appear_02"),
            "BossFinalRobot_Terminator": ("Play_ENM_spawn_reticle_01", "Play_ENM_spawn_appear_01"),
            "Mouser": ("Play_ENM_spawn_reticle_02", "Play_ENM_spawn_appear_02"),
        })

    def test_replica_reads_actual_prefab_without_type_overwrite(self):
        self.assertIn("UnityEngine.Object.Instantiate(prefab.gameObject)", self.plugin)
        self.assertIn("go.AddComponent<NetworkEnemyReplica>()", self.plugin)
        self.assertIn("st.actor = go.GetComponent<AIActor>()", self.plugin)
        self.assertNotRegex(self.plugin, r"reinforceType\s*=(?!=)")

    def test_spawn_definition_is_not_a_birth_timestamp(self):
        definition = self.world.split("private byte[] BuildEnemyDefinition(", 1)[1].split(
            "private void TickEnemyRecovery(", 1
        )[0]
        self.assertIn("new byte[22 + length]", definition)
        self.assertIn("packet[tail + 12] = realBody", definition)
        self.assertNotRegex(definition, r"CreatedMs|TickCount|ScaledTime|clipTime|reinforceType")
        birth_group = (ROOT / "src/EtgMultiplayerBirthGroupPolicy.cs").read_text(
            encoding="utf-8-sig"
        )
        self.assertIn("MessageTypeProjectile = 0x30", birth_group)

    def test_spawn_audio_already_has_a_real_capture_playback_route(self):
        self.assertIn("InstallEnemyScriptAudio(h)", self.plugin)
        self.assertIn("harmony.Patch(AuthoredAudioNativePost", self.audio)
        self.assertIn("plugin.CaptureEnemyScriptAudio(eventName, actor, emitter)", self.audio)
        self.assertIn("origin.createdMs = unchecked((uint)Environment.TickCount)", self.audio)
        self.assertIn("f.CreatedMs = BitConverter.ToUInt32(packet, 60)", self.delivery)
        self.assertIn("if (!ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;", self.playback)
        self.assertIn("AuthoredAudioPlaybackPostEvent(frame.Name, emitter.gameObject)", self.playback)

    def test_spawn_audio_waits_for_actual_phase_and_skips_expired_events(self):
        playback = self.playback.split("private bool ApplyAuthoredAudioPlaybackFrame(", 1)[1].split(
            "private void TickAuthoredAudioPlayback(", 1
        )[0]
        self.assertIn("int reinforcement = ReinforcementAudioDisposition(frame);", playback)
        self.assertIn("if (reinforcement == 2) return ConsumeAuthoredAudioPlayback(stream, frame, held);", playback)
        self.assertIn("if (!held) return HoldAuthoredAudioPlayback(stream, frame, packet);", playback)
        self.assertIn("ReholdAuthoredAudioPlayback(frame.EmitterLease, packet);", playback)
        decision = self.vfx.split("private int ReinforcementAudioDisposition(", 1)[1].split(
            "private void ClearReinforcementVfx(", 1
        )[0]
        self.assertIn("frame.Site != 3", decision)
        self.assertIn("record.AudioSequence != frame.CaptureSequence", decision)
        self.assertIn("phase >= record.Frames / record.Fps", decision)
        self.assertIn("snapshot.HostMs - frame.CreatedMs", decision)
        self.assertIn("new Vector3(frame.X, frame.Y, frame.Z)", playback)
        self.assertIn("if (frame.Kind == AuthoredAudioDeliveryWire.Position) return true;", playback)
        self.assertIn("AuthoredAudioPlaybackPostEvent(frame.Name, emitter.gameObject)", playback)

    def test_audio_emitter_end_is_not_a_reticle_animation_end(self):
        lifecycle = self.transport.split("private void TickAuthoredAudioEmitterLifecycle(", 1)[1].split(
            "private bool TryMakeAuthoredAudioDelivery(", 1
        )[0]
        self.assertIn("ended = !AuthoredAudioEnemyOwnerCurrent(tracked.owner, tracked.owner.actor, 3)", lifecycle)
        self.assertIn("!AuthoredAudioEmitterOwnerCurrent(tracked.emitter, tracked.emitter.emitter)", lifecycle)
        self.assertIn("frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;", lifecycle)
        self.assertNotRegex(lifecycle, r"\b(?:clipTime|DefaultClip|reinforceType)\b")

    def test_identical_wall_age_does_not_determine_remaining_game_phase(self):
        clip_duration = 17.0 / 16.0
        wall_elapsed = 1.2
        paused_phase = 0.2
        normal_phase = wall_elapsed
        paused_remaining = clip_duration - paused_phase
        normal_remaining = max(0.0, clip_duration - normal_phase)
        self.assertAlmostEqual(paused_remaining, 0.8625)
        self.assertEqual(normal_remaining, 0.0)
        self.assertGreater(paused_remaining, normal_remaining)

    def test_actual_instance_observer_preserves_original_birth_flow(self):
        observer = self.vfx.split("public static IEnumerable<CodeInstruction> ObserveReinforcementVfxTranspiler(", 1)[1].split(
            "private static bool ReinforcementAudioName(", 1
        )[0]
        self.assertIn('typeof(AIActor).GetNestedType("<HandleReinforcementFall_CR>c__Iterator1"', self.vfx)
        self.assertIn("yield return instruction;", observer)
        self.assertIn("if (!instruction.Calls(depth)) continue;", observer)
        self.assertIn("new CodeInstruction(OpCodes.Call, observe)", observer)
        self.assertIn("RememberReinforcementAudio(actor, eventName, sequence);", self.audio)
        self.assertIn("actor.reinforceType == AIActor.ReinforceType.FullVfx && actor.IsInReinforcementLayer", self.vfx)
        self.assertNotRegex(self.vfx, r"\.reinforceType\s*=(?!=)|StartCoroutine|HandleReinforcementFallIntoRoom\(")
        self.assertNotIn("PostEvent", self.vfx)
        self.assertEqual(self.vfx.count("UnityEngine.Object.Instantiate("), 1)

    def test_replay_uses_observed_phase_and_original_assets(self):
        self.assertIn("record.Phase = source.animator.clipTime;", self.vfx)
        self.assertIn("record.Fps = source.animator.ClipFps > 0", self.vfx)
        self.assertIn("record.Frames = clip.frames.Length;", self.vfx)
        self.assertIn("record.Paused = source.animator.Paused || tk2dSpriteAnimator.g_Paused", self.vfx)
        self.assertIn("record.Phase / record.Fps + (record.Paused ? 0 : ageSeconds * timeScale)", self.wire)
        self.assertIn("phase >= record.Frames / record.Fps", self.vfx)
        self.assertIn('"Global VFX/VFX_SpawnEnemy_Reticle" : "Global VFX/VFX_Bullet_Spawn"', self.vfx)
        self.assertIn("view.animator.SetFrame((int)(phase * record.Fps), false);", self.vfx)
        self.assertIn("view.animator.clipTime = phase * record.Fps;", self.vfx)
        self.assertIn("view.animator.Paused = rate == 0;", self.vfx)
        self.assertNotIn("PlayFrom(", self.vfx)

    def test_clock_does_not_zero_unknown_first_delivery_age(self):
        self.assertIn("peer.rttMs < 0) return;", self.vfx)
        self.assertIn("- peer.rttMs * 0.5;", self.vfx)
        self.assertIn("reinforcementSnapshotAge + Time.unscaledTime - reinforcementSnapshotArrived", self.vfx)
        self.assertIn("if (snapshot == null || !reinforcementClockSeeded) return -1;", self.vfx)

    def test_room_parent_and_instance_lifetime_are_independent_of_replica(self):
        self.assertIn("effect.transform.parent = room.hierarchyParent;", self.vfx)
        self.assertNotIn("onlyDisable =", self.vfx)
        self.assertNotIn("SpriteAnimatorKiller>().enabled =", self.vfx)
        self.assertIn("sprite.transform.position = new Vector3(record.X, record.Y, record.Z);", self.vfx)
        self.assertIn("sprite.HeightOffGround = record.Height;", self.vfx)
        self.assertIn("sprite.transform.localScale = new Vector3(record.ScaleX, record.ScaleY, record.ScaleZ);", self.vfx)
        self.assertIn("if (!view.created)", self.vfx)
        self.assertIn("view.created = true;", self.vfx)
        self.assertIn("if (live.Contains(sequence)) continue;", self.vfx)
        self.assertIn("UnityEngine.Object.Destroy(view.animator.gameObject);", self.vfx)
        self.assertNotIn("enemyStates", self.vfx)

    def test_additive_world_packet_routes_through_existing_floor_scope(self):
        self.assertIn("public const byte Message = 0xFD;", self.wire)
        self.assertIn("reinforcementReceiver.Accept(chunk, start", self.vfx)
        self.assertIn("BroadcastWorldPacket(ReinforcementVfxWire.Encode(", self.vfx)
        self.assertIn("|| type == ReinforcementVfxWire.Message", self.world)
        self.assertIn("if (IsClient) HandleReinforcementVfx(data);", self.plugin)
        self.assertIn("return ReinforcementVfxWire.Valid(data, ProtocolRevision);", self.plugin)
        self.assertIn("ClearReinforcementVfx();", self.plugin)
        self.assertLess(self.plugin.index("TickReinforcementVfx();"), self.plugin.index("TickAuthoredAudioTransport();"))
        policy = (ROOT / "src/EtgMultiplayerTransportPolicy.cs").read_text(encoding="utf-8-sig")
        self.assertIn('Row(0xFD, ChannelId.State, DeliveryKind.UnreliableNoDelay', policy)

    def test_candidate_revision_and_badge_agree_without_mixed_baseline(self):
        protocol = (ROOT / "src/EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
        revision = re.search(r"public const byte Revision = (\d+);", protocol)
        self.assertIsNotNone(revision)
        self.assertIn(f'public const string PluginVersion = "0.{revision.group(1)}.0";', self.plugin)


if __name__ == "__main__":
    print("STATIC_REPAIR_CONTRACT: source/roster checks and clock model only; native/runtime unverified")
    unittest.main(verbosity=2)
