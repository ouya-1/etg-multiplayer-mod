import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SOURCE = (ROOT / "src/EtgMultiplayerSuperhot.cs").read_text(encoding="utf-8-sig")
MOD = (ROOT / "src/EtgMultiplayerMod.cs").read_text(encoding="utf-8-sig")
WORLD = (ROOT / "src/EtgMultiplayerWorld.cs").read_text(encoding="utf-8-sig")
SESSION = (ROOT / "src/EtgMultiplayerSession.cs").read_text(encoding="utf-8-sig")
IDENTITY = (ROOT / "src/EtgMultiplayerIdentity.cs").read_text(encoding="utf-8-sig")
PROTOCOL = (ROOT / "src/EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
POLICY = (ROOT / "src/EtgMultiplayerTransportPolicy.cs").read_text(encoding="utf-8-sig")


def method_body(name, source=SOURCE):
    signature = re.search(r"\b" + re.escape(name) + r"\s*\([^;{}]*\)\s*\{", source)
    if signature is None:
        raise AssertionError("Missing method: " + name)
    depth = 1
    for index in range(signature.end(), len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[signature.end():index]
    raise AssertionError("Unclosed method: " + name)


class SuperhotStaticTests(unittest.TestCase):
    def test_actual_update_hook_preserves_native_base_and_only_redirects_its_set(self):
        install = method_body("InstallSuperhotHooks")
        self.assertIn('AccessTools.Method(typeof(SuperhotItem), "Update")', install)
        self.assertEqual(MOD.count("InstallSuperhotHooks(h);"), 1)
        transpiler = method_body("SuperhotTimeTranspiler")
        self.assertIn('"SetTimeScaleMultiplier"', transpiler)
        self.assertIn("instruction.operand = network;", transpiler)
        self.assertNotIn("instruction.opcode =", transpiler)
        native = method_body("SetNativeSuperhotTimeScale")
        self.assertIn("plugin != null && plugin.sessionStarted", native)
        self.assertNotIn("plugin.hosting", native)
        self.assertNotIn("plugin.HasManualPeer", native)
        self.assertLess(native.index("BraveTime.ClearMultiplier(source);"), native.index("return;"))
        self.assertTrue(native.rstrip().endswith("BraveTime.SetTimeScaleMultiplier(multiplier, source);"))

    def test_samples_real_qualified_owner_and_movement_ratio_not_display_pose_velocity(self):
        tick = method_body("TickSuperhot")
        for requirement in (
            "if (floorEstablished && !ClientRecoveryBlocked)", "!localDowned", "!player.IsGhost", "!player.healthHaver.IsDead",
            "!player.IsFalling", "PlayerInputState.AllInput", "PlayerInputState.OnlyMovement",
            "player.specRigidbody.Velocity.magnitude", "player.stats.MovementSpeed", "Mathf.Clamp01",
            "player.IsDodgeRolling", "foreach (PassiveItem item in player.passiveItems)",
            "item is SuperhotItem && item.PickedUp && item.Owner == player",
        ):
            self.assertIn(requirement, tick)
        self.assertNotIn("TryGetLocalPlayerPosition", tick)
        self.assertNotIn("remotePlayers", tick)
        self.assertNotIn("player.velocity", tick)

    def test_host_uses_all_admitted_connected_floor_peers_and_preserves_each_watch_factor(self):
        tick = method_body("TickSuperhot")
        self.assertIn("foreach (Peer peer in peers.Values)", tick)
        for requirement in ("peer.superhotFloor != hostFloorCounter",
                            "peer.recoveryRequired", "peer.transportRecoveryPending", "peer.lastRx >= PeerTimeout"):
            self.assertIn(requirement, tick)
        self.assertNotIn("peer.loadedFloor", tick)
        report = method_body("HandleSuperhotReport")
        admission = "if (peer.superhotFloor != hostFloorCounter && peer.loadedFloor != hostFloorCounter) return;"
        self.assertIn(admission, report)
        self.assertLess(report.index(admission), report.index("uint sequence ="))
        self.assertLess(report.index(admission), report.index("peer.superhotSequence = sequence;"))
        self.assertIn("peer.superhotFloor = hostFloorCounter;", report)
        self.assertIn("Mathf.Max(movementRatio, peer.superhot.movementRatio)", tick)
        self.assertIn("long watches = local.rolling ? 0 : local.watchCount;", tick)
        self.assertIn("if (!peer.superhot.rolling) watches += peer.superhot.watchCount;", tick)
        self.assertIn("Mathf.Pow(Mathf.Lerp(0.01f, 1f, movementRatio), watches)", tick)
        self.assertNotIn("CurrentRoom", tick)
        self.assertNotIn("RemoteOccupiedRoom", tick)

    def test_idle_cadence_is_gated_before_encoding_without_changing_pose_layout(self):
        tick = method_body("TickSuperhot")
        self.assertIn("SuperhotSample local = new SuperhotSample();", tick)
        self.assertIn("superhotSendTimer -= dt;", tick)
        self.assertIn("1f / Mathf.Max(cfgSendRateHz.Value, 1f)", tick)
        self.assertIn("SendWorldPacket(packet, manualPeer);", tick)
        self.assertIn("BroadcastWorldPacket(packet);", tick)
        self.assertIn("watchesPresent |= peer.superhot.watchCount != 0;", tick)
        self.assertLess(tick.index("superhotBroadcast.ShouldSend(Time.unscaledTime, active)"), tick.index("BuildPacket("))
        self.assertIn("packet[16] = SuperhotCadenceMarker;", tick)
        self.assertIn("packet[16] != SuperhotCadenceMarker || packet[6] != 0", method_body("HandleSuperhotState"))
        self.assertLess(tick.index("if (floorEstablished && !ClientRecoveryBlocked)"),
                        tick.index("superhotSendTimer -= dt;"))
        update = method_body("Update", MOD)
        self.assertIn("float dt = Time.unscaledDeltaTime;", update)
        self.assertEqual(update.count("TickSuperhot(dt);"), 1)
        self.assertLess(update.index("TickSession(dt);"), update.index("TickSuperhot(dt);"))
        self.assertIn("PacketSize + 8 + WeaponFooterSize + RoomFootprintWire.Size", MOD)

    def test_network_source_is_distinct_from_plugin_and_only_its_own_item_is_cleared(self):
        apply = method_body("ApplySuperhotMultiplier")
        self.assertIn('new GameObject("EtgmSuperhotClock")', apply)
        self.assertIn("superhotTimeSource.transform.SetParent(transform, false);", apply)
        self.assertIn("BraveTime.SetTimeScaleMultiplier(multiplier, superhotTimeSource);", apply)
        self.assertIn("if (superhotApplied) BraveTime.ClearMultiplier(superhotTimeSource);", apply)
        self.assertNotIn("Time.timeScale", SOURCE)
        self.assertNotIn("ClearAllMultipliers", SOURCE)
        self.assertNotIn("RegisterTimeScaleMultiplier", SOURCE)
        self.assertNotRegex(SOURCE, r"BraveTime\.(?:SetTimeScaleMultiplier|ClearMultiplier)\([^;]*\bgameObject\b")
        self.assertNotRegex(SOURCE, r"\b(?:try|catch|sha256|SHA256|GetFileHash)\b")

    def test_wire_fields_and_floor_dispatch_do_not_bypass_existing_origin(self):
        self.assertIn("private const byte MsgSuperhotReport = 0xFE;", SOURCE)
        self.assertIn("private const byte MsgSuperhotState = 0xD9;", SOURCE)
        self.assertIn("public const byte Revision = 255;", PROTOCOL)
        compatibility = re.search(r"public const int CompatibilityRevision = (\d+);", PROTOCOL)
        self.assertIsNotNone(compatibility)
        self.assertRegex(MOD, rf'public const string PluginVersion = "0\.{compatibility.group(1)}\.\d+";')
        for opcode, name in (("FE", "Report"), ("D9", "State")):
            self.assertIn(f'Row(0x{opcode}, ChannelId.State, DeliveryKind.UnreliableNoDelay, '
                          f'TransportPolicySource.Audited, "MsgSuperhot{name}")', POLICY)
        self.assertIn("|| type == MsgSuperhotReport || type == MsgSuperhotState", WORLD)
        self.assertIn("packet[4] == MsgSuperhotReport && currentEnvelopeBinding == connection.originBinding", WORLD)
        self.assertIn("HandleSuperhotReport(packet, connection);", WORLD)
        self.assertIn("type == MsgSuperhotState) { if (IsClient) HandleSuperhotState(data); }", MOD)
        validation = method_body("IsCompletePacket", MOD)
        section = validation[validation.index("case MsgSuperhotReport:"):validation.index("case MsgEnemySnap:")]
        for requirement in ("data.Length != PacketSize", "data[7] != ProtocolRevision", "data[6] > 1",
                            "float multiplier = BitConverter.ToSingle(data, 12)", "IsFinite(multiplier)",
                            "multiplier >= 0f && multiplier <= 1f", "BitConverter.ToInt32(data, 16) >= 0"):
            self.assertIn(requirement, section)
        for handler in ("HandleSuperhotReport", "HandleSuperhotState"):
            body = method_body(handler)
            self.assertNotIn("IsCompletePacket", body)
            self.assertNotIn("IsFinite", body)
            self.assertIn("unchecked((int)(sequence -", body)

    def test_floor_session_disconnect_and_rebound_peer_release_clock_and_samples(self):
        for name, source in (("ClearEnemies", MOD), ("ResetRemotePoseState", SESSION),
                             ("ClearPeerState", SESSION), ("DropConnection", SESSION)):
            self.assertIn("ClearSuperhotClock();", method_body(name, source))
        release = method_body("ReleasePeerOrigin", IDENTITY)
        for requirement in ("peer.superhot = new SuperhotSample();", "peer.superhotSequence = 0;",
                            "peer.superhotFloor = 0;"):
            self.assertIn(requirement, release)
        clear = method_body("ClearSuperhotClock")
        self.assertIn("ApplySuperhotMultiplier(1f);", clear)
        self.assertIn("superhotMultiplier = 1f;", clear)
        self.assertIn("superhotReceivedSequence = 0;", clear)
        self.assertNotIn("superhotSendSequence =", clear)
        tick = method_body("TickSuperhot")
        for requirement in ("!sessionStarted || localSessionLeftNatively", "manager.IsLoadingLevel",
                            "manager.IsFoyer", "ClientFloorEstablished()", "hostFloorLoading"):
            self.assertIn(requirement, tick)
        self.assertIn("ApplySuperhotMultiplier(floorEstablished ? superhotMultiplier : 1f);", tick)
        self.assertNotIn("LocalVitalsReady", tick)
        self.assertNotIn("pendingStartSeen", tick)
        self.assertNotIn("followLoadTimer", tick)


if __name__ == "__main__":
    print("SUPERHOT STATIC SOURCE ONLY: no compile, native execution or product acceptance.")
    unittest.main()
