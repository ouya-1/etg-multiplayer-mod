using System;
using System.Collections.Generic;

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

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[HeaderSize + frame.steps.Count * StepSize];
            Array.Copy(BitConverter.GetBytes(0x4D475445), packet, 4);
            packet[4] = Message;
            packet[5] = frame.phase;
            packet[6] = frame.selected;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(frame.sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(frame.targetX), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes(frame.targetY), 0, packet, 14, 2);
            Array.Copy(BitConverter.GetBytes(frame.cellX), 0, packet, 16, 2);
            Array.Copy(BitConverter.GetBytes(frame.cellY), 0, packet, 18, 2);
            Array.Copy(BitConverter.GetBytes(frame.part), 0, packet, 20, 2);
            Array.Copy(BitConverter.GetBytes(frame.parts), 0, packet, 22, 2);
            Array.Copy(BitConverter.GetBytes((ushort)frame.steps.Count), 0, packet, 24, 2);
            packet[26] = frame.members;
            packet[27] = frame.mode;
            Array.Copy(BitConverter.GetBytes(frame.history), 0, packet, 28, 4);
            Array.Copy(frame.participant.ToByteArray(), 0, packet, 32, 16);
            Array.Copy(BitConverter.GetBytes(frame.deaths), 0, packet, 48, 4);
            Array.Copy(BitConverter.GetBytes(frame.topologyCut), 0, packet, 52, 4);
            for (int index = 0; index < frame.steps.Count; index++)
            {
                Step step = frame.steps[index];
                int offset = HeaderSize + index * StepSize;
                Array.Copy(BitConverter.GetBytes(step.x), 0, packet, offset, 2);
                Array.Copy(BitConverter.GetBytes(step.y), 0, packet, offset + 2, 2);
                packet[offset + 4] = step.kind;
                packet[offset + 5] = step.kind == 1 ? (byte)((step.reset ? 1 : 0) | (step.rewarded ? 2 : 0)) : step.spawnKind;
                Array.Copy(BitConverter.GetBytes(step.layer), 0, packet, offset + 6, 2);
                Array.Copy(BitConverter.GetBytes(step.objectIndex), 0, packet, offset + 8, 2);
                Array.Copy(BitConverter.GetBytes(step.variant), 0, packet, offset + 10, 2);
                Array.Copy(BitConverter.GetBytes(step.locationX), 0, packet, offset + 12, 2);
                Array.Copy(BitConverter.GetBytes(step.locationY), 0, packet, offset + 14, 2);
                Array.Copy(BitConverter.GetBytes(step.positionX), 0, packet, offset + 16, 4);
                Array.Copy(BitConverter.GetBytes(step.positionY), 0, packet, offset + 20, 4);
                Array.Copy(BitConverter.GetBytes(step.positionZ), 0, packet, offset + 24, 4);
                Array.Copy(BitConverter.GetBytes(step.objectId), 0, packet, offset + 28, 4);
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
