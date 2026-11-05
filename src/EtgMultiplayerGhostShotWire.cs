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
        public const byte MsgGhostShotIntent = 0xDA;
        public const byte MsgGhostShotState = 0xDB;
        public const byte MsgGhostShotEnd = 0xDC;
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
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
            data[4] = message;
            data[5] = revision;
            Array.Copy(BitConverter.GetBytes(count), 0, data, 6, 2);
        }

        public static byte[] BuildIntent(byte revision, GhostShotIntent intent)
        {
            byte[] data = new byte[IntentSize];
            WriteHeader(data, MsgGhostShotIntent, revision, 0);
            Array.Copy(BitConverter.GetBytes(intent.Episode), 0, data, 8, 4);
            Array.Copy(BitConverter.GetBytes(intent.RequestSequence), 0, data, 12, 4);
            Array.Copy(BitConverter.GetBytes(intent.Angle), 0, data, 16, 4);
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
            WriteHeader(data, MsgGhostShotState, revision, (ushort)frames.Count);
            Array.Copy(BitConverter.GetBytes(sampleSequence), 0, data, 8, 4);
            for (int frameAt = 0; frameAt < frames.Count; frameAt++)
            {
                GhostShotFrame frame = frames[frameAt];
                int at = StateHeaderSize + StateRecordSize * frameAt;
                Array.Copy(BitConverter.GetBytes(frame.Id), 0, data, at, 4);
                data[at + 4] = (byte)frame.Slot;
                Array.Copy(BitConverter.GetBytes(frame.Episode), 0, data, at + 8, 4);
                Array.Copy(BitConverter.GetBytes(frame.RequestSequence), 0, data, at + 12, 4);
                Array.Copy(BitConverter.GetBytes(frame.X), 0, data, at + 16, 4);
                Array.Copy(BitConverter.GetBytes(frame.Y), 0, data, at + 20, 4);
                Array.Copy(BitConverter.GetBytes(frame.Angle), 0, data, at + 24, 4);
                Array.Copy(BitConverter.GetBytes(frame.Age), 0, data, at + 28, 4);
            }
            return data;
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
            Array.Copy(BitConverter.GetBytes(terminal.SampleSequence), 0, data, 8, 4);
            Array.Copy(BitConverter.GetBytes(terminal.Id), 0, data, 12, 4);
            data[16] = terminal.Outcome;
            data[17] = (byte)terminal.Slot;
            Array.Copy(BitConverter.GetBytes(terminal.X), 0, data, 20, 4);
            Array.Copy(BitConverter.GetBytes(terminal.Y), 0, data, 24, 4);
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
            if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[5] != revision) return false;
            switch (data[4])
            {
                case MsgGhostShotIntent:
                    return data.Length == IntentSize && data[6] == 0 && data[7] == 0
                        && BitConverter.ToInt32(data, 8) > 0
                        && BitConverter.ToUInt32(data, 12) > 0
                        && Finite(BitConverter.ToSingle(data, 16));
                case MsgGhostShotState:
                    {
                        int count = BitConverter.ToUInt16(data, 6);
                        if (count < 1 || count > MaxStateRecords
                            || data.Length != StateHeaderSize + StateRecordSize * count) return false;
                        for (int recordAt = 0; recordAt < count; recordAt++)
                        {
                            int at = StateHeaderSize + StateRecordSize * recordAt;
                            if (BitConverter.ToUInt32(data, at) == 0 || data[at + 4] > 3
                                || data[at + 5] != 0 || data[at + 6] != 0 || data[at + 7] != 0
                                || BitConverter.ToInt32(data, at + 8) <= 0
                                || BitConverter.ToUInt32(data, at + 12) == 0
                                || !Finite(BitConverter.ToSingle(data, at + 16))
                                || !Finite(BitConverter.ToSingle(data, at + 20))
                                || !Finite(BitConverter.ToSingle(data, at + 24))) return false;
                            float age = BitConverter.ToSingle(data, at + 28);
                            if (!Finite(age) || age < 0f || age > MaxAge) return false;
                        }
                        return true;
                    }
                case MsgGhostShotEnd:
                    return data.Length == EndSize && data[6] == 0 && data[7] == 0
                        && BitConverter.ToUInt32(data, 12) > 0
                        && data[16] >= Hit && data[16] <= Cleared
                        && data[17] <= 3 && data[18] == 0 && data[19] == 0
                        && Finite(BitConverter.ToSingle(data, 20))
                        && Finite(BitConverter.ToSingle(data, 24));
                default:
                    return false;
            }
        }
    }
}
