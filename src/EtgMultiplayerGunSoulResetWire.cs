using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class GunSoulResetWire
    {
        internal const byte Message = 0xF0;
        internal const byte AckMessage = 0xF1;
        internal const byte BonfireMessage = 0xF2;
        internal const int HeaderSize = 56;
        internal const int StepsPerPart = 32;
        internal const int StepSize = 32;
        internal const byte Live = 0, History = 1, Retirements = 2, HistoryEnd = 3;

        internal sealed class Step
        {
            public short x, y;
            public bool reset, rewarded;
            public byte kind = 1, spawnKind;
            public short layer = -1, variant = -1, locationX, locationY;
            public ushort objectIndex;
            public float positionX, positionY, positionZ;
            public uint objectId;
        }

        internal sealed class Frame
        {
            public uint sequence;
            public byte phase, selected, members;
            public short targetX, targetY, cellX, cellY;
            public ushort part, parts = 1;
            public byte mode;
            public uint history, topologyCut;
            public Guid participant;
            public int deaths;
            public readonly List<Step> steps = new List<Step>();
        }

        // Overlay each scalar at byte zero to preserve the host's native byte order.
        [StructLayout(LayoutKind.Explicit)]
        private struct Native
        {
            [FieldOffset(0)] public short I16;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] public int I32;
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            public void Write32(byte[] packet, int offset)
            {
                Write16(packet, offset);
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[HeaderSize + frame.steps.Count * StepSize];
            new Native { I32 = 0x4D475445 }.Write32(packet, 0);
            packet[4] = Message;
            packet[5] = frame.phase;
            packet[6] = frame.selected;
            packet[7] = revision;
            new Native { U32 = frame.sequence }.Write32(packet, 8);
            new Native { I16 = frame.targetX }.Write16(packet, 12);
            new Native { I16 = frame.targetY }.Write16(packet, 14);
            new Native { I16 = frame.cellX }.Write16(packet, 16);
            new Native { I16 = frame.cellY }.Write16(packet, 18);
            new Native { U16 = frame.part }.Write16(packet, 20);
            new Native { U16 = frame.parts }.Write16(packet, 22);
            new Native { U16 = (ushort)frame.steps.Count }.Write16(packet, 24);
            packet[26] = frame.members;
            packet[27] = frame.mode;
            new Native { U32 = frame.history }.Write32(packet, 28);
            Array.Copy(frame.participant.ToByteArray(), 0, packet, 32, 16);
            new Native { I32 = frame.deaths }.Write32(packet, 48);
            new Native { U32 = frame.topologyCut }.Write32(packet, 52);
            for (int index = 0; index < frame.steps.Count; index++)
            {
                Step step = frame.steps[index];
                int offset = HeaderSize + index * StepSize;
                new Native { I16 = step.x }.Write16(packet, offset);
                new Native { I16 = step.y }.Write16(packet, offset + 2);
                packet[offset + 4] = step.kind;
                packet[offset + 5] = step.kind == 1 ? (byte)((step.reset ? 1 : 0) | (step.rewarded ? 2 : 0)) : step.spawnKind;
                new Native { I16 = step.layer }.Write16(packet, offset + 6);
                new Native { U16 = step.objectIndex }.Write16(packet, offset + 8);
                new Native { I16 = step.variant }.Write16(packet, offset + 10);
                new Native { I16 = step.locationX }.Write16(packet, offset + 12);
                new Native { I16 = step.locationY }.Write16(packet, offset + 14);
                new Native { F32 = step.positionX }.Write32(packet, offset + 16);
                new Native { F32 = step.positionY }.Write32(packet, offset + 20);
                new Native { F32 = step.positionZ }.Write32(packet, offset + 24);
                new Native { U32 = step.objectId }.Write32(packet, offset + 28);
            }
            return packet;
        }

        internal static bool IsCompletePacket(byte[] packet, byte revision)
        {
            return IsCompleteSlice(new PacketSlice(packet), revision);
        }

        internal static bool IsCompleteSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length < HeaderSize || packet[4] != Message || packet[7] != revision) return false;
            int count = packet.ReadUInt16(24);
            return count <= StepsPerPart && packet.Length == HeaderSize + count * StepSize;
        }

        internal static bool TryRead(byte[] packet, byte revision, out Frame frame)
        {
            frame = null;
            if (packet == null || packet.Length < HeaderSize || packet[4] != Message || packet[7] != revision) return false;
            int count = BitConverter.ToUInt16(packet, 24);
            Frame value = new Frame {
                phase = packet[5], selected = packet[6], sequence = BitConverter.ToUInt32(packet, 8),
                targetX = BitConverter.ToInt16(packet, 12), targetY = BitConverter.ToInt16(packet, 14),
                cellX = BitConverter.ToInt16(packet, 16), cellY = BitConverter.ToInt16(packet, 18),
                part = BitConverter.ToUInt16(packet, 20), parts = BitConverter.ToUInt16(packet, 22), members = packet[26],
                mode = packet[27], history = BitConverter.ToUInt32(packet, 28), deaths = BitConverter.ToInt32(packet, 48),
                topologyCut = BitConverter.ToUInt32(packet, 52)
            };
            byte[] participant = new byte[16];
            Array.Copy(packet, 32, participant, 0, 16);
            value.participant = new Guid(participant);
            if ((value.sequence == 0 && value.mode != HistoryEnd && value.mode != Retirements)
                || value.phase < 1 || value.phase > 3 || value.selected > 3
                || value.members > 15 || (value.members & (1 << value.selected)) == 0 || value.mode > HistoryEnd
                || value.deaths < 0 || ((value.mode == Live || value.mode == History) && value.participant == Guid.Empty)
                || value.targetX < 0 || value.targetY < 0 || value.cellX < 0 || value.cellY < 0
                || value.parts == 0 || value.parts > 128 || value.part >= value.parts
                || count > StepsPerPart || packet.Length != HeaderSize + count * StepSize
                || (value.mode == Live && value.phase != 2 && (count != 0 || value.part != 0 || value.parts != 1))
                || (value.mode == HistoryEnd && (count != 0 || value.part != 0 || value.parts != 1))
                || ((value.mode == History || value.mode == Retirements) && (value.history == 0 || value.phase != 3))) return false;
            for (int index = 0; index < count; index++)
            {
                int offset = HeaderSize + index * StepSize;
                Step step = new Step { x = BitConverter.ToInt16(packet, offset), y = BitConverter.ToInt16(packet, offset + 2),
                    kind = packet[offset + 4], reset = (packet[offset + 5] & 1) != 0, rewarded = (packet[offset + 5] & 2) != 0,
                    spawnKind = packet[offset + 5], layer = BitConverter.ToInt16(packet, offset + 6),
                    objectIndex = BitConverter.ToUInt16(packet, offset + 8), variant = BitConverter.ToInt16(packet, offset + 10),
                    locationX = BitConverter.ToInt16(packet, offset + 12), locationY = BitConverter.ToInt16(packet, offset + 14),
                    positionX = BitConverter.ToSingle(packet, offset + 16), positionY = BitConverter.ToSingle(packet, offset + 20),
                    positionZ = BitConverter.ToSingle(packet, offset + 24), objectId = BitConverter.ToUInt32(packet, offset + 28) };
                if (step.x < 0 || step.y < 0 || step.kind < 1 || step.kind > 4 || packet[offset + 5] > 3
                    || step.layer < -1 || step.variant < -1 || (step.kind == 3 && step.spawnKind == 0)
                    || ((step.kind == 3 || step.kind == 4) && step.objectId == 0)
                    || (value.mode == Retirements ? step.kind != 4 : step.kind == 4)
                    || (step.kind == 4 && step.spawnKind > 2)
                    || float.IsNaN(step.positionX) || float.IsInfinity(step.positionX)
                    || float.IsNaN(step.positionY) || float.IsInfinity(step.positionY)
                    || float.IsNaN(step.positionZ) || float.IsInfinity(step.positionZ)) return false;
                value.steps.Add(step);
            }
            frame = value;
            return true;
        }
    }
}
