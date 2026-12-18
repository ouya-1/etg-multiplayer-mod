using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object { }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Color { public float r, g, b, a; }
    public static class Time { public static float unscaledTime = 4f; }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Min(Math.Max(value, minimum), maximum); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}

namespace EtgMultiplayer
{
    internal static class VitalsEquipmentWire { public struct Page { } }

    internal sealed class HotWireWriterTests
    {
        __PRODUCT_MEMBERS__

        private const byte ProtocolRevision = Revision;
        private const int Iterations = 20000;
        private static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        private static int checks, failures;
        private bool IsClient = true;
        private byte mySlot = 3;
        private int myFloor = -91, hostFloorCounter = 47;
        private uint companionSequence = 0xF1020303u;
        private long companionEntryOverflow, companionEntriesSent, companionStatesSent, companionEndsSent;
        private bool companionEmptyFollowup;
        private float companionNextDefinitionAt;
        private object manualPeer;
        private byte[] lastPacket;
        private readonly List<uint> companionRemovedKeys = new List<uint> { 0xFEDCBA98u, 0x80234567u };
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<LocalCompanion> companionPublishable = new List<LocalCompanion>();
        private uint LocalOriginBinding() { return 0xA0B0C0D0u; }
        private void SendWorldPacket(byte[] packet, object peer) { lastPacket = packet; }
        private void BroadcastWorldPacket(byte[] packet) { lastPacket = packet; }

        private static void WriteFooter(byte[] pkt, bool secondaryPresent)
        {
            ushort gunId = 0x9234, angle = 0xFEDC, localOperationId = 0x8A5E;
            int spriteId = 68000;
            byte state = 0x12, lifeOrbStateBits = 0x40, phase = 0x0C, phaseFlags = 0xBC;
            Color overrideColor = default(Color), flatColor = default(Color);
            Vector2 handOffset = new Vector2(-1000f, 1000f);
            ushort secondarySpriteId = 0x9001, secondaryAngle = 0xABCD, localSecondaryOperationId = 0xCDEF;
            byte secondaryState = 0x34, secondaryPhase = 0x17, secondaryPhaseFlags = 0x56;
            Vector2 secondaryHandOffset = new Vector2(-1.25f, 1.5f);
            __WEAPON_FOOTER__
        }

        private static void Check(bool condition, string message)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + message);
        }

        private static void Same(byte[] expected, byte[] actual, string message)
        {
            if (actual == null || actual.Length != expected.Length) { Check(false, message + " length"); return; }
            for (int offset = 0; offset < actual.Length; offset++)
            {
                if (expected[offset] == actual[offset]) continue;
                Check(false, message + " at byte " + offset);
                return;
            }
            Check(true, message);
        }

        private static long Measure(Action operation)
        {
            for (int iteration = 0; iteration < 256; iteration++) operation();
            long start = Allocated();
            for (int iteration = 0; iteration < Iterations; iteration++) operation();
            return Allocated() - start;
        }

        private static void Allocation(string name, Action action, long packetBytes, bool legacy)
        {
            long total = Measure(action);
            Console.WriteLine(name + " total=" + total + " packetOnly=" + packetBytes + " extra=" + (total - packetBytes));
            Check(legacy ? total > packetBytes : total == packetBytes, name + " writer allocation");
        }

        private static int Main(string[] arguments)
        {
            bool legacy = arguments.Length == 1 && arguments[0] == "legacy";
            HotWireWriterTests fixture = new HotWireWriterTests();
            byte[] pose = new byte[93];
            pose[31] = pose[74] = 0xD7;
            byte[] expected = (byte[])pose.Clone();
            new byte[] { 0x34, 0x92, 0xFF, 0xFF, 0xDC, 0xFE, 0x52, 0, 0x80, 0xFF, 0x7F, 0x0C, 0x5E, 0x8A, 0xBC }.CopyTo(expected, 33);
            new byte[] { 1, 1, 0x90, 0xCD, 0xAB, 0x34, 0xC0, 0xFE, 0x80, 1, 0x17, 0xEF, 0xCD, 0x56 }.CopyTo(expected, 56);
            WriteFooter(pose, true);
            Same(expected, pose, "weapon footer high IDs, signed offsets and present secondary");
            Array.Clear(expected, 56, 14);
            WriteFooter(pose, false);
            Same(expected, pose, "weapon reuses buffer with no stale secondary");
            Allocation("weapon-footer", () => WriteFooter(pose, true), 0, legacy);
            WriteFooter(pose, false);

            RoomFootprint footprint = new RoomFootprint { Present = true, MinX = -257, MinY = -1048576, MaxX = 1, MaxY = -1048320 };
            expected[91] = pose[91] = 0x77;
            new byte[] { 1, 0xFF, 0xFE, 0xFF, 0xFF, 0, 0, 0xF0, 0xFF, 1, 0, 0, 0, 0, 1, 0xF0, 0xFF }.CopyTo(expected, 74);
            RoomFootprintWire.Write(pose, footprint);
            Same(expected, pose, "footprint signed corners and adjacent bytes");
            RoomFootprint roundTrip;
            Check(RoomFootprintWire.TryRead(pose, out roundTrip) && roundTrip.MinX == -257 && roundTrip.MaxY == -1048320, "footprint reader");
            Array.Clear(expected, 74, 17);
            RoomFootprintWire.Write(pose, new RoomFootprint { Present = true, MinX = 4, MaxX = 3 });
            Same(expected, pose, "invalid footprint clears previous bounds");
            Allocation("room-footprint", () => RoomFootprintWire.Write(pose, footprint), 0, legacy);

            PlayerVitals vitals = new PlayerVitals { sequence = 0xFEDCBA98u, flags = 0xAB, curse = 0x85, statusBits = 0xF1,
                health = -0.0f, maximum = 12.75f, armor = 1.25f, damageTaken = 123456.789012345d,
                armorLost = BitConverter.Int64BitsToDouble(unchecked((long)0x8000000000000000UL)), deaths = int.MinValue,
                hitboxOffset = new Vector2(-0.25f, 0.75f), hitboxSize = new Vector2(1.5f, 2.5f) };
            byte[] core = new byte[62];
            core[2] = core[59] = 0xC4;
            expected = (byte[])core.Clone();
            new byte[] { 3, 0xAB, 0x85, 0x11 }.CopyTo(expected, 3);
            BitConverter.GetBytes(vitals.sequence).CopyTo(expected, 7);
            BitConverter.GetBytes(vitals.health).CopyTo(expected, 11);
            BitConverter.GetBytes(vitals.maximum).CopyTo(expected, 15);
            BitConverter.GetBytes(vitals.armor).CopyTo(expected, 19);
            BitConverter.GetBytes(vitals.damageTaken).CopyTo(expected, 23);
            BitConverter.GetBytes(vitals.armorLost).CopyTo(expected, 31);
            BitConverter.GetBytes(vitals.deaths).CopyTo(expected, 39);
            BitConverter.GetBytes(vitals.hitboxOffset.x).CopyTo(expected, 43);
            BitConverter.GetBytes(vitals.hitboxOffset.y).CopyTo(expected, 47);
            BitConverter.GetBytes(vitals.hitboxSize.x).CopyTo(expected, 51);
            BitConverter.GetBytes(vitals.hitboxSize.y).CopyTo(expected, 55);
            WriteVitalsCore(core, 3, 3, vitals);
            Same(expected, core, "vitals core preserves float and double bit patterns at nonzero offset");
            Allocation("vitals-core", () => WriteVitalsCore(core, 3, 3, vitals), 0, legacy);

            fixture.companionLocalLive.Add(new LocalCompanion { key = 0xFE000007u, kind = CompanionsWire.KindActor,
                position = new Vector2(-21.75f, 8.125f) });
            uint before = unchecked((uint)Environment.TickCount);
            fixture.SendCompanionState();
            uint after = unchecked((uint)Environment.TickCount);
            expected = new byte[] { 0x45, 0x54, 0x47, 0x4D, 0x9E, 3, 1, ProtocolRevision,
                4, 3, 2, 0xF1, 0xA5, 0xFF, 0xFF, 0xFF, 0xD0, 0xC0, 0xB0, 0xA0, 0, 0, 0, 0, 0, 0 };
            uint tick = BitConverter.ToUInt32(fixture.lastPacket, 22);
            Check(unchecked(tick - before) <= unchecked(after - before), "companion sourceTick stored as LE uint32");
            BitConverter.GetBytes(tick).CopyTo(expected, 22);
            byte[] header = new byte[CompanionsWire.StateHeader];
            Array.Copy(fixture.lastPacket, header, header.Length);
            Same(expected, header, "companion client state header");
            Check(fixture.lastPacket.Length == CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize
                && BitConverter.ToUInt32(fixture.lastPacket, CompanionsWire.StateHeader) == 0xFE000007u
                && BitConverter.ToSingle(fixture.lastPacket, CompanionsWire.StateHeader + 10) == -21.75f
                && BitConverter.ToSingle(fixture.lastPacket, CompanionsWire.StateHeader + 14) == 8.125f,
                "live companion unsigned key and world position");
            fixture.IsClient = false;
            fixture.SendCompanionEnds();
            expected = new byte[] { 0x45, 0x54, 0x47, 0x4D, 0x9F, 0, 2, ProtocolRevision,
                5, 3, 2, 0xF1, 0x2F, 0, 0, 0, 0xD0, 0xC0, 0xB0, 0xA0, 0x98, 0xBA, 0xDC, 0xFE, 0x67, 0x45, 0x23, 0x80 };
            Same(expected, fixture.lastPacket, "companion host ends header and high keys");
            long packetOnly = Measure(() => fixture.lastPacket = new byte[CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize]);
            Check(packetOnly > 0, "packet-only allocation positive control");
            Allocation("companion-state-header", fixture.SendCompanionState, packetOnly, legacy);
            packetOnly = Measure(() => fixture.lastPacket = new byte[28]);
            Allocation("companion-ends", fixture.SendCompanionEnds, packetOnly, legacy);
            Console.WriteLine("HOT_WIRE_WRITERS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
