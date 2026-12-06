using System;
using System.IO;
using EtgMultiplayer;

public static class Playtest20261201RegressionTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL: " + name);
    }

    private static string ReadSrc(string root, string file)
    {
        return File.ReadAllText(Path.Combine(root, Path.Combine("src", file)));
    }

    private static void TestSourceContracts(string root)
    {
        string sharing = ReadSrc(root, "EtgMultiplayerSharing.cs");
        string pickups = ReadSrc(root, "EtgMultiplayerPickups.cs");
        string worldLoot = ReadSrc(root, "EtgMultiplayerWorldLoot.cs");
        string mod = ReadSrc(root, "EtgMultiplayerMod.cs");
        string shrines = ReadSrc(root, "EtgMultiplayerShrines.cs");
        string world = ReadSrc(root, "EtgMultiplayerWorld.cs");
        string meduzi = ReadSrc(root, "EtgMultiplayerMeduziProjectileVisuals.cs");
        string projectiles = ReadSrc(root, "EtgMultiplayerProjectiles.cs");

        // #2082: Secret room pre-placed pickup dedup regardless of OpenDoor timing.
        Check(sharing.Contains("private static bool IsSecretRoom(RoomHandler room)"),
            "#2082 IsSecretRoom defined");
        Check(pickups.Contains("if (IsSecretRoom(spawnRoom))")
            && pickups.Contains("RecordClientSecretRoomSpawn(position, state.pickupId);")
            && pickups.Contains("CleanupClientSecretRoomPrePlacedDuplicates(position, state.pickupId, pickup);"),
            "#2082 CreateOwnedSharedPickup uses IsSecretRoom + deferred sweep recording");
        Check(worldLoot.Contains("SweepOpenedClientSecretRooms(clientGm);")
            && worldLoot.Contains("SweepOpenedClientSecretRooms(GameManager gm)"),
            "#2082 Client sweeps newly opened secret rooms for leftover preplaced duplicates");
        Check(worldLoot.Contains("room.hierarchyParent.GetComponentsInChildren<PickupObject>(true)")
            && worldLoot.Contains("TryDestroySecretRoomDuplicateCandidate"),
            "Secret room duplicate cleanup scans inactive room hierarchy children");
        Check(worldLoot.Contains("RoomClearRewardChestTranspiler")
            && worldLoot.Contains("RoomClearRewardChestSpawn"),
            "Room-clear reward chests are replicated to clients via RecordBossRewardChest");

        // #2083: Strict ownership & origin guard in secret room adoption, ground sweep, and local drop.
        Check(worldLoot.Contains("private static bool IsOwnedOrNonGroundPickup(PickupObject pickup)")
            && worldLoot.Contains("m_hasBeenPickedUp")
            && worldLoot.Contains("m_pickedUp")
            && worldLoot.Contains("ammo.pickedUp")
            && worldLoot.Contains("NativeEnemyGuns.ContainsKey(gun)")
            && worldLoot.Contains("GetComponentInParent<PlayerController>() != null")
            && worldLoot.Contains("pos.sqrMagnitude <= 0.0001f"),
            "#2083 IsOwnedOrNonGroundPickup covers equipped/picked-up/origin cases");
        Check(worldLoot.Contains("if (pickup is NPCCellKeyItem || IsOwnedOrNonGroundPickup(pickup)) continue;"),
            "#2083 AdoptOpenedSecretRoomPrePlacedPickups skips NPCCellKeyItem and owned/non-ground pickups");
        Check(worldLoot.Contains("if (IsOwnedOrNonGroundPickup(pickup)) return \"owned-or-non-ground\";")
            && worldLoot.Contains("if (IsOwnedOrNonGroundPickup(original)) return;"),
            "#2083 EvaluateGroundLootVerdict and RegisterPersonalWorldLoot enforce ownership guard");
        Check(pickups.Contains("else if (IsOwnedOrNonGroundPickup(pickup)) gate = \"owned-or-non-ground\";"),
            "#2083 ObserveLocalDrop enforces ownership guard");

        // #2084: Challenge Shrine & ShrineAuthority enabled by default + deregister on consumed replay.
        Check(mod.Contains("Config.Bind(\"Gameplay\", \"ShrineAuthorityV2\", true,"),
            "#2084 ShrineAuthorityV2 defaults true");
        Check(shrines.Contains("public static bool ShrineAuthorityEnabled = true;"),
            "#2084 ShrineAuthorityEnabled defaults true");
        Check(shrines.Contains("ChallengeShrineController challenge = shrine as ChallengeShrineController;")
            && shrines.Contains("if (room != null) room.DeregisterInteractable(challenge);"),
            "#2084 ApplyShrineConsumedLocally deregisters ChallengeShrineController");

        // #2085: Hot-path pooling & dirty gating wiring in Mod / World / Projectiles / Meduzi.
        Check(world.Contains("private readonly byte[][] envelopeBorrowBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];")
            && world.Contains("inner = BorrowEnvelopeInnerBuffer(expandedLength);")
            && world.Contains("ShotRecordLayout.ExpandIntoAt(packet, innerOffset, envelope.InnerLength, innerType, inner);"),
            "#2085 HandleWorldEnvelope borrows buffers and calls ExpandInto");
        Check(mod.Contains("HandlePacket(data, offset, count, from);")
            && mod.Contains("received.Release();") && mod.Contains("deferred.Packet.Release();"),
            "#2096 PumpReceive dispatches valid bytes and returns immediate and deferred leases");
        Check(mod.Contains("Math.Abs(state.actor.GetInstanceID()) & 31")
            && mod.Contains("if (spr != null && spr.FlipX != st.flip) spr.FlipX = st.flip;"),
            "#2085 Staggered enemy visibility refresh and guarded FlipX");
        Check(meduzi.Contains("if (meduziProjectilePending.Count == 0 || projectile == null) return;"),
            "#2085 ApplyMeduziProjectileVisual fast-paths empty pending map");
        Check(projectiles.Contains("RentClientNetworkProjectile")
            && projectiles.Contains("ReturnClientNetworkProjectile")
            && projectiles.Contains("if (state.reflection != null) ApplyProjectileReflectionComponents(state);")
            && projectiles.Contains("if (!state.appliedStoppingTrail)"),
            "#2085 NetworkProjectile pooling and ApplyProjectileVisual dirty gating preserve reflection authority");
    }

    private static void TestShotRecordExpandInto()
    {
        // Both 0x30 (16B header) and 0x77 (24B header) packed forms expand identically via Expand vs ExpandInto.
        foreach (byte type in new byte[] { 0x30, 0x77 })
        {
            int head = type == 0x77 ? 24 : 16;
            int count = 4;
            int prefix = head + 52;
            // Columns 0 (id), 3 (pos.x), 4 (pos.y) vary (mask = 0x19 => stride = 12 bytes)
            ushort mask = 0x0019;
            int stride = 12;
            byte[] packed = new byte[WireProtocol.EnvelopeSize + prefix + 2 + (count - 1) * stride];
            int inner = WireProtocol.EnvelopeSize;
            ProjectileWire.WriteUInt32(packed, inner, 0x4D475445u);
            packed[inner + 4] = type;
            packed[inner + 5] = type == 0x77 ? (byte)1 : WireProtocol.Revision;
            packed[inner + 6] = (byte)(0x80 | count);
            packed[inner + 7] = type == 0x77 ? WireProtocol.Revision : (byte)0;
            for (int i = 8; i < prefix; i++)
                packed[inner + i] = (byte)((i * 17 + type) & 0xff);
            ProjectileWire.WriteUInt16(packed, inner + prefix, mask);
            int src = inner + prefix + 2;
            for (int r = 0; r < (count - 1) * stride; r++)
                packed[src + r] = (byte)((r * 31 + 7) & 0xff);

            int expectedLen = ShotRecordLayout.ExpandedLength(packed, type);
            Check(expectedLen == head + count * 52, "#2085 ExpandedLength matches for 0x" + type.ToString("X2"));
            byte[] viaExpand = ShotRecordLayout.Expand(packed, type);
            byte[] viaInto = new byte[expectedLen];
            ShotRecordLayout.ExpandInto(packed, type, viaInto);
            bool eq = viaExpand.Length == viaInto.Length;
            for (int i = 0; eq && i < viaExpand.Length; i++)
                if (viaExpand[i] != viaInto[i]) eq = false;
            Check(eq, "#2085 ExpandInto byte-identical to Expand for 0x" + type.ToString("X2"));
        }
    }

    private static void TestReceivedPacketPoolAndHybridRouter()
    {
        ReceivedPacketPool pool = new ReceivedPacketPool();
        ReceivedPacket first = pool.Rent(113);
        byte[] firstBuf = first.buffer;
        Check(firstBuf != null && firstBuf.Length == 128 && first.count == 113, "#2096 Rent keeps valid length distinct from capacity");
        first.sender = new System.Net.IPEndPoint(0x0100007fL, 7777);
        first.count = 64;
        first.connectionToken = 999UL;
        first.lane = 2;
        pool.RecycleReceivedPacket(first);
        Check(first.buffer == null && first.sender == null && first.connectionToken == 0UL && first.lane == 0,
            "#2085 RecycleReceivedPacket scrubs all fields and detaches buffer");

        ReceivedPacket second = pool.Rent(121);
        Check(object.ReferenceEquals(first, second) && object.ReferenceEquals(firstBuf, second.buffer),
            "#2096 Rent reuses the same bucket across nearby lengths");
        pool.RecycleReceivedPacket(second);

        ReceivedPacket[] held = new ReceivedPacket[40];
        var initial = new System.Collections.Generic.HashSet<byte[]>();
        for (int index = 0; index < held.Length; index++)
        {
            held[index] = pool.Rent(200);
            initial.Add(held[index].buffer);
        }
        foreach (ReceivedPacket packet in held) packet.Release();
        int reused = 0;
        for (int index = 0; index < held.Length; index++)
        {
            held[index] = pool.Rent(220);
            if (initial.Remove(held[index].buffer)) reused++;
        }
        foreach (ReceivedPacket packet in held) packet.Release();
        Check(reused == 32, "#2096 One bucket retains at most 32 buffers");

        // Verify CompositeHostTransport implements IPacketRecycler without throwing on null/LAN/Steam routing.
        CompositeHostTransport composite = new CompositeHostTransport(null, null);
        IPacketRecycler compositeRecycler = composite as IPacketRecycler;
        Check(compositeRecycler != null, "#2085 CompositeHostTransport implements IPacketRecycler");
        compositeRecycler.RecycleReceivedPacket(null);
    }

    private static void TestPastSceneAssemblerPooling()
    {
        PastSceneWire.Assembler assembler = new PastSceneWire.Assembler();
        for (uint seq = 1; seq <= 8; seq++)
        {
            float[] vals = new float[26];
            vals[0] = seq;
            vals[1] = seq * 2f;
            PastSceneWire.Frame input = new PastSceneWire.Frame
            {
                Kind = PastSceneWire.View,
                Id = 42,
                Sequence = seq,
                Floor = 5,
                Visible = (seq & 1) == 0,
                Source = "view/main",
                Text = "seq-" + seq,
                Values = vals
            };
            byte[][] frags = PastSceneWire.Encode(input, WireProtocol.Revision);
            PastSceneWire.Frame output = null;
            for (int f = frags.Length - 1; f >= 0; f--)
                output = assembler.Accept(frags[f]);
            Check(output != null && output.Sequence == seq && output.Text == "seq-" + seq
                && output.Visible == ((seq & 1) == 0),
                "#2085 PastSceneWire.Assembler decode matches across pooled reuse seq=" + seq);
        }
        assembler.Clear();
    }

    public static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        TestSourceContracts(root);
        TestShotRecordExpandInto();
        TestReceivedPacketPoolAndHybridRouter();
        TestPastSceneAssemblerPooling();
        Console.WriteLine("PLAYTEST_20261201_REGRESSIONS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
