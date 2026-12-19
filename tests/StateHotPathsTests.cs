using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public static class BraveTime { public static float ScaledTimeSinceStartup = 10f; }
    public static class Mathf
    {
        public static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(value, max)); }
    }
    public static class Time { public static float unscaledTime = 10f; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255, mySlot = 1;
        private const int hostFloorCounter = 1;
        private const bool HasManualPeer = true;
        private class FlippableCover { }
        private class DraGunRoomPlaceable { }
        private class Chest { }
        private class ShrineChestResult
        {
            public byte prefab, lootKind, chestType, identifier;
            public ushort flags;
            public float z;
        }
        private class PendingEnvironmentRequest
        {
            public uint txn;
            public PeerHandle source;
            public float receivedAt;
            public byte trapAck;
        }
        private PendingEnvironmentRequest resolvingEnvironmentTrap;
        private long environmentAcksSent, companionRelayed;
        private class PeerHandle { public bool IsValid = true; }
        private class Peer { public int assignedSlot; public uint originBinding; public PeerHandle handle; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly PeerHandle manualPeer = new PeerHandle();
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private byte[] sent, appliedState, appliedEnds;
        private PeerHandle destination;
        private byte meters;
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sent = packet; destination = target; }
        private void HandleCompanionState(byte[] packet) { appliedState = packet; }
        private void HandleCompanionEnds(byte[] packet) { appliedEnds = packet; }
        private void NotePlayerMeters(int slot, byte value) { meters = value; }

        private static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));

        private static long Measure(Action operation)
        {
            for (int index = 0; index < 256; index++) operation();
            long start = Allocated();
            for (int index = 0; index < 10000; index++) operation();
            return Allocated() - start;
        }

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
        }

        private void EnvironmentPackets()
        {
            Vector2 position = new Vector2(-3.25f, 8.5f);
            const uint revision = 0xf1234567u;
            SendTablePushReport(73, 2, revision, position);
            Check(sent[4] == 0x7c && BitConverter.ToUInt32(sent, 12) == revision && sent[24] == 2
                && BitConverter.ToSingle(sent, 16) == position.x, "table push");
            SendEnvironmentAck(manualPeer, 1, revision, 73, 2.5f, 3, 0x12345678);
            Check(sent[4] == 0x85 && BitConverter.ToUInt32(sent, 8) == revision && BitConverter.ToInt32(sent, 12) == 73
                && BitConverter.ToSingle(sent, 16) == 2.5f && sent[20] == 3 && BitConverter.ToInt32(sent, 21) == 0x12345678, "ack");
            byte[] flip = BuildEnvironmentFlipRequestPacket(73, 2, position, revision, true);
            byte[] trap = BuildEnvironmentTrapRequestPacket(74, position, revision, 3);
            Check(flip[26] == 2 && flip[27] == 1 && trap[26] == 3 && BitConverter.ToInt32(trap, 8) == 74, "flip/trap");
            byte[] hit = BuildEnvironmentRequestPacket(73, EnvironmentMajor, 3.25f, position, revision, position, true, true);
            Check(hit[4] == 0x7d && hit[27] == 3 && BitConverter.ToSingle(hit, 28) == 3.25f
                && BitConverter.ToSingle(hit, 32) == position.x && BitConverter.ToSingle(hit, 36) == position.y, "direction");
            EnvironmentState state = new EnvironmentState { id = 73, revision = revision, position = position, hitPoints = 7.5f,
                kind = EnvironmentChest, chestCarrySlot = 2, chestCarryToken = revision };
            byte[] carry = BuildEnvironmentStatePacket(state, EnvironmentChestCarried);
            Check(carry[26] == 2 && BitConverter.ToUInt32(carry, 32) == revision, "carried chest");
            state.kind = EnvironmentTableSpawn;
            state.tableSourceWire = 91;
            byte[] table = BuildEnvironmentStatePacket(state, EnvironmentSpawned);
            Check(BitConverter.ToInt32(table, 8) == 73 && BitConverter.ToInt32(table, 32) == 91, "table source distinct from ID");
            state.kind = EnvironmentChest;
            state.bossRewardChest = new ShrineChestResult { flags = 0x1234, z = -4.25f };
            byte[] birth = BuildEnvironmentStatePacket(state, EnvironmentSpawned);
            Check(birth.Length == 50 && BitConverter.ToSingle(birth, 28) == 7.5f && BitConverter.ToUInt16(birth, 44) == 0x1234
                && BitConverter.ToSingle(birth, 46) == -4.25f, "reward flags and height");
            long packetOnly = Measure(() => sent = new byte[birth.Length]);
            long actual = Measure(() => sent = BuildEnvironmentStatePacket(state, EnvironmentSpawned));
            Check(actual == packetOnly && packetOnly > 0, "environment temporary allocation");
            Console.WriteLine("environment extra={0}", actual - packetOnly);
        }

        private void Equipment()
        {
            const string text = "1001,1002,1003,1004,1005,1006,1007,1008";
            byte[] snapshot = new byte[12 + VitalsRecordSize];
            snapshot[6] = 1;
            ProjectileWire.WriteUInt32(snapshot, 8, 5);
            PlayerVitals vitals = new PlayerVitals { sequence = 1, health = 4, maximum = 4, hitboxSize = new Vector2(1, 1) };
            WriteVitalsCore(snapshot, 12, 2, vitals);
            VitalsEquipmentWire.Write(snapshot, 12 + VitalsCoreSize, text, 1, 0);
            HandleVitalsSnapshot(snapshot);
            Check(!personalSlotSeenPickups.ContainsKey(2), "incomplete page");
            VitalsEquipmentWire.Write(snapshot, 12 + VitalsCoreSize, text, 1, 1);
            HandleVitalsSnapshot(snapshot);
            Check(personalSlotSeenPickups[2].Contains(1008), "same revision completes across page boundary");
            vitals.health = 2; vitals.armor = 1; vitals.curse = 3; vitals.statusBits = 1;
            WriteVitalsCore(snapshot, 12, 2, vitals);
            HandleVitalsSnapshot(snapshot);
            Check(playerVitals[2].health == 2 && playerVitals[2].armor == 1 && playerVitals[2].curse == 3 && meters == 1, "core update");
            long repeat = Measure(() => RecordPersonalSlotEquipmentText(2, text));
            Check(repeat == 0, "identical complete equipment reparsed");
            RecordPersonalSlotEquipmentText(1, text);
            Check(personalSlotSeenPickups[1].Contains(1008), "slot independence");
            ClearSlotVitalsEquipment(2);
            HandleVitalsSnapshot(snapshot);
            Check(recordedSlotEquipment[2] == null && playerVitals[2].equipText == text, "rebind must not record fallback");
            VitalsEquipmentWire.Write(snapshot, 12 + VitalsCoreSize, "44,45", 2, 0);
            HandleVitalsSnapshot(snapshot);
            Check(personalSlotSeenPickups[2].Contains(44) && personalSlotSeenPickups[2].Contains(1008), "history preserved");
            personalRewardRolls["chest"] = new Dictionary<int, int> { { 1, 10 }, { 2, 20 } };
            personalRewardRolls["boss"] = new Dictionary<int, int> { { 2, 30 } };
            ClearSlotVitalsEquipment(2);
            ReleasePersonalLootSlot(2);
            Check(!personalSlotSeenPickups.ContainsKey(2) && personalSlotSeenPickups[1].Contains(1008), "release seen pickups");
            Check(!personalRewardRolls["chest"].ContainsKey(2) && !personalRewardRolls["boss"].ContainsKey(2)
                && personalRewardRolls["chest"][1] == 10, "release only departed seat rolls");
            RecordPersonalSlotEquipmentText(2, "44,45");
            Check(personalSlotSeenPickups[2].SetEquals(new[] { 44, 45 }), "fresh history for reused slot");
            ResetPersonalLootRunHistory();
            RecordPersonalSlotEquipmentText(2, "44,45");
            Check(personalSlotSeenPickups[2].SetEquals(new[] { 44, 45 }), "restore after reset");
            Console.WriteLine("equipment repeat={0}", repeat);
        }

        private void Relay()
        {
            PeerHandle target = new PeerHandle();
            peers[manualPeer] = new Peer { assignedSlot = 2, originBinding = 77, handle = manualPeer };
            peers[target] = new Peer { assignedSlot = 3, handle = target };
            byte[] empty = CompanionsForTest.BuildStateForTest(1, ProtocolRevision, 0, null, null, null, null, null, null, null, null);
            byte[] ends = CompanionsForTest.BuildEndsForTest(1, ProtocolRevision, new uint[] { 19 });
            RelayCompanionPacket(empty, manualPeer, false);
            Check(empty[5] == 2 && appliedState == empty && sent == empty && destination == target, "empty state relay");
            byte[] live = CompanionsForTest.BuildStateForTest(1, ProtocolRevision, 1, new uint[] { 19 },
                new byte[] { CompanionsWire.KindActor }, new byte[] { 2 }, new byte[] { 3 }, new byte[] { 4 }, null, null, null);
            RelayCompanionPacket(live, manualPeer, false);
            Check(live[5] == 2 && appliedState == live && sent == live && destination == target
                && BitConverter.ToUInt32(sent, CompanionsWire.StateHeader) == 19, "nonempty state relay");
            RelayCompanionPacket(ends, manualPeer, true);
            Check(ends[5] == 2 && appliedEnds == ends && sent == ends && destination == target && companionRelayed == 3, "end relay");
            long extra = Measure(() => RelayCompanionPacket(live, manualPeer, false));
            Check(extra == 0, "relay allocation");
            empty[5] = 1; empty[16] = 78; sent = null;
            RelayCompanionPacket(empty, manualPeer, false);
            Check(sent == null && empty[5] == 1, "binding rejection before rewriting");
            Console.WriteLine("relay extra={0}", extra);
        }

        public static void Main()
        {
            EtgMultiplayerPlugin fixture = new EtgMultiplayerPlugin();
            fixture.EnvironmentPackets();
            fixture.Equipment();
            fixture.Relay();
        }
    }

    internal sealed class CompatPickupWireMap { }
    internal static class CompatEquipmentRefs
    {
        internal static string MapText(CompatPickupWireMap map, string text, bool toWire) { return text; }
    }
}
