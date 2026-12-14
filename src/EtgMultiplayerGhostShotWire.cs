using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct GhostShotIntent
    {
        public int Episode;
        public uint RequestSequence;
        public float Angle;
    }

    public struct GhostShotFrame
    {
        public uint Id;
        public int Slot;
        public int Episode;
        public uint RequestSequence;
        public float X, Y, Angle, Age;
    }

    public struct GhostShotTerminal
    {
        public uint SampleSequence, Id;
        public byte Outcome;
        public int Slot;
        public float X, Y;
    }

    public static class GhostShotWire
    {
        public const byte MsgGhostShotIntent = 0xE2;
        public const byte MsgGhostShotState = 0xE3;
        public const byte MsgGhostShotEnd = 0xE4;
        public const int IntentSize = 20;
        public const int StateHeaderSize = 12;
        public const int StateRecordSize = 32;
        public const int EndSize = 28;
        public const int MaxStateRecords = 32;
        public const float MaxAge = 1.5f;
        public const byte Hit = 1, Blocked = 2, Wall = 3, Expired = 4, Cleared = 5;

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void WriteHeader(byte[] data, byte message, byte revision, ushort count)
        {
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = message;
            data[5] = revision;
            ProjectileWire.WriteUInt16(data, 6, count);
        }

        public static byte[] BuildIntent(byte revision, GhostShotIntent intent)
        {
            byte[] data = new byte[IntentSize];
            WriteHeader(data, MsgGhostShotIntent, revision, 0);
            ProjectileWire.WriteUInt32(data, 8, unchecked((uint)intent.Episode));
            ProjectileWire.WriteUInt32(data, 12, intent.RequestSequence);
            ProjectileWire.WriteSingle(data, 16, intent.Angle);
            return data;
        }

        public static GhostShotIntent ReadIntent(byte[] data)
        {
            GhostShotIntent intent = new GhostShotIntent();
            intent.Episode = BitConverter.ToInt32(data, 8);
            intent.RequestSequence = BitConverter.ToUInt32(data, 12);
            intent.Angle = BitConverter.ToSingle(data, 16);
            return intent;
        }

        public static byte[] BuildState(byte revision, uint sampleSequence, List<GhostShotFrame> frames)
        {
            byte[] data = new byte[StateHeaderSize + StateRecordSize * frames.Count];
            WriteState(data, revision, sampleSequence, frames, 0, frames.Count);
            return data;
        }

        internal static void WriteState(byte[] data, byte revision, uint sampleSequence,
            List<GhostShotFrame> frames, int start, int count)
        {
            WriteHeader(data, MsgGhostShotState, revision, (ushort)count);
            ProjectileWire.WriteUInt32(data, 8, sampleSequence);
            for (int frameAt = 0; frameAt < count; frameAt++)
            {
                GhostShotFrame frame = frames[start + frameAt];
                int at = StateHeaderSize + StateRecordSize * frameAt;
                ProjectileWire.WriteUInt32(data, at, frame.Id);
                data[at + 4] = (byte)frame.Slot;
                data[at + 5] = data[at + 6] = data[at + 7] = 0;
                ProjectileWire.WriteUInt32(data, at + 8, unchecked((uint)frame.Episode));
                ProjectileWire.WriteUInt32(data, at + 12, frame.RequestSequence);
                ProjectileWire.WriteSingle(data, at + 16, frame.X);
                ProjectileWire.WriteSingle(data, at + 20, frame.Y);
                ProjectileWire.WriteSingle(data, at + 24, frame.Angle);
                ProjectileWire.WriteSingle(data, at + 28, frame.Age);
            }
        }

        public static GhostShotFrame ReadStateFrame(byte[] data, int index)
        {
            GhostShotFrame frame = new GhostShotFrame();
            int at = StateHeaderSize + StateRecordSize * index;
            frame.Id = BitConverter.ToUInt32(data, at);
            frame.Slot = data[at + 4];
            frame.Episode = BitConverter.ToInt32(data, at + 8);
            frame.RequestSequence = BitConverter.ToUInt32(data, at + 12);
            frame.X = BitConverter.ToSingle(data, at + 16);
            frame.Y = BitConverter.ToSingle(data, at + 20);
            frame.Angle = BitConverter.ToSingle(data, at + 24);
            frame.Age = BitConverter.ToSingle(data, at + 28);
            return frame;
        }

        public static byte[] BuildEnd(byte revision, GhostShotTerminal terminal)
        {
            byte[] data = new byte[EndSize];
            WriteHeader(data, MsgGhostShotEnd, revision, 0);
            ProjectileWire.WriteUInt32(data, 8, terminal.SampleSequence);
            ProjectileWire.WriteUInt32(data, 12, terminal.Id);
            data[16] = terminal.Outcome;
            data[17] = (byte)terminal.Slot;
            ProjectileWire.WriteSingle(data, 20, terminal.X);
            ProjectileWire.WriteSingle(data, 24, terminal.Y);
            return data;
        }

        public static GhostShotTerminal ReadEnd(byte[] data)
        {
            GhostShotTerminal terminal = new GhostShotTerminal();
            terminal.SampleSequence = BitConverter.ToUInt32(data, 8);
            terminal.Id = BitConverter.ToUInt32(data, 12);
            terminal.Outcome = data[16];
            terminal.Slot = data[17];
            terminal.X = BitConverter.ToSingle(data, 20);
            terminal.Y = BitConverter.ToSingle(data, 24);
            return terminal;
        }

        public static bool ValidateShape(byte[] data, byte revision)
        {
            return ValidateShapeSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidateShapeSlice(PacketSlice data, byte revision)
        {
            if (data.Length < 8 || data.ReadUInt32(0) != WireProtocol.Magic
                || data[5] != revision) return false;
            switch (data[4])
            {
                case MsgGhostShotIntent:
                    return data.Length == IntentSize && data[6] == 0 && data[7] == 0
                        && data.ReadInt32(8) > 0
                        && data.ReadUInt32(12) > 0
                        && Finite(data.ReadSingle(16));
                case MsgGhostShotState:
                    {
                        int count = data.ReadUInt16(6);
                        if (count < 1 || count > MaxStateRecords
                            || data.Length != StateHeaderSize + StateRecordSize * count) return false;
                        for (int recordAt = 0; recordAt < count; recordAt++)
                        {
                            int at = StateHeaderSize + StateRecordSize * recordAt;
                            if (data.ReadUInt32(at) == 0 || data[at + 4] > 3
                                || data[at + 5] != 0 || data[at + 6] != 0 || data[at + 7] != 0
                                || data.ReadInt32(at + 8) <= 0
                                || data.ReadUInt32(at + 12) == 0
                                || !Finite(data.ReadSingle(at + 16))
                                || !Finite(data.ReadSingle(at + 20))
                                || !Finite(data.ReadSingle(at + 24))) return false;
                            float age = data.ReadSingle(at + 28);
                            if (!Finite(age) || age < 0f || age > MaxAge) return false;
                        }
                        return true;
                    }
                case MsgGhostShotEnd:
                    return data.Length == EndSize && data[6] == 0 && data[7] == 0
                        && data.ReadUInt32(12) > 0
                        && data[16] >= Hit && data[16] <= Cleared
                        && data[17] <= 3 && data[18] == 0 && data[19] == 0
                        && Finite(data.ReadSingle(20))
                        && Finite(data.ReadSingle(24));
                default:
                    return false;
            }
        }
    }
}
