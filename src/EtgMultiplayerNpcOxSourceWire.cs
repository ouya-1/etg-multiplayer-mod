using System;
using System.IO;

namespace EtgMultiplayer
{
    internal sealed class NpcOxSource
    {
        internal byte State;
        internal ushort Enemy;
        internal float X, Y;

        internal NpcOxSource Copy()
        {
            return new NpcOxSource { State = State, Enemy = Enemy, X = X, Y = Y };
        }
    }

    internal sealed class NpcOxProgress
    {
        internal uint Revision = 1;
        internal byte Stage, Flags, Requested, Taken;
        internal NpcOxSource Arm = new NpcOxSource(), Balloons = new NpcOxSource();

        internal NpcOxProgress Copy()
        {
            return new NpcOxProgress { Revision = Revision, Stage = Stage, Flags = Flags,
                Requested = Requested, Taken = Taken, Arm = Arm.Copy(), Balloons = Balloons.Copy() };
        }
    }

    internal static class NpcOxSourceWire
    {
        internal const byte Message = 0x6A, Report = 1, Snapshot = 2;
        internal const byte Seen = 1, Delivered = 2, Rewarded = 4, Eligible = 8, Completed = 16;
        internal const byte SourceGone = 4;
        internal const int JournalTag = 0x31584F;

        internal static byte[] Write(NpcOxProgress progress, byte kind, byte revision)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(WireProtocol.Magic);
                writer.Write(Message); writer.Write(kind); writer.Write((byte)0); writer.Write(revision);
                WriteProgress(writer, progress, kind == Snapshot);
                return stream.ToArray();
            }
        }

        internal static bool IsValid(byte[] packet, byte revision)
        {
            return packet != null && IsValidRange(packet, 0, packet.Length, revision);
        }

        internal static bool IsValidRange(byte[] packet, int offset, int length, byte revision)
        {
            if (length < 18 || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic
                || packet[offset + 4] != Message || packet[offset + 6] != 0 || packet[offset + 7] != revision
                || !ValidProgress(BitConverter.ToUInt32(packet, offset + 8), packet[offset + 12], packet[offset + 13],
                    packet[offset + 14], packet[offset + 15])) return false;
            if (packet[offset + 5] == Report)
                return length == 18 && packet[offset + 16] <= SourceGone && packet[offset + 17] <= SourceGone;
            return packet[offset + 5] == Snapshot && length == 40 && packet[offset + 17] == 0 && packet[offset + 29] == 0
                && ValidSource(packet[offset + 16], BitConverter.ToSingle(packet, offset + 20), BitConverter.ToSingle(packet, offset + 24))
                && ValidSource(packet[offset + 28], BitConverter.ToSingle(packet, offset + 32), BitConverter.ToSingle(packet, offset + 36));
        }

        internal static NpcOxProgress Read(byte[] packet)
        {
            using (MemoryStream stream = new MemoryStream(packet, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                stream.Position = 8;
                return ReadProgress(reader, packet[5] == Snapshot);
            }
        }

        internal static void WriteProgress(BinaryWriter writer, NpcOxProgress progress, bool sources)
        {
            writer.Write(progress.Revision); writer.Write(progress.Stage); writer.Write(progress.Flags);
            writer.Write(progress.Requested); writer.Write(progress.Taken);
            if (!sources)
            {
                writer.Write(progress.Arm.State); writer.Write(progress.Balloons.State);
                return;
            }
            foreach (NpcOxSource source in new[] { progress.Arm, progress.Balloons })
            {
                writer.Write(source.State); writer.Write((byte)0); writer.Write(source.Enemy);
                writer.Write(source.X); writer.Write(source.Y);
            }
        }

        internal static NpcOxProgress ReadProgress(BinaryReader reader, bool sources)
        {
            NpcOxProgress result = new NpcOxProgress { Revision = reader.ReadUInt32(), Stage = reader.ReadByte(),
                Flags = reader.ReadByte(), Requested = reader.ReadByte(), Taken = reader.ReadByte() };
            if (!sources)
            {
                result.Arm.State = reader.ReadByte(); result.Balloons.State = reader.ReadByte();
                return result;
            }
            foreach (NpcOxSource source in new[] { result.Arm, result.Balloons })
            {
                source.State = reader.ReadByte();
                if (reader.ReadByte() != 0) throw new InvalidDataException("Invalid Ox source padding.");
                source.Enemy = reader.ReadUInt16(); source.X = reader.ReadSingle(); source.Y = reader.ReadSingle();
            }
            return result;
        }

        internal static bool Valid(NpcOxProgress progress)
        {
            return ValidProgress(progress.Revision, progress.Stage, progress.Flags, progress.Requested, progress.Taken)
                && ValidSource(progress.Arm.State, progress.Arm.X, progress.Arm.Y)
                && ValidSource(progress.Balloons.State, progress.Balloons.X, progress.Balloons.Y);
        }

        private static bool ValidProgress(uint revision, byte stage, byte flags, byte requested, byte taken)
        {
            return revision != 0 && stage <= 5 && flags <= 31 && requested <= 3 && taken <= 3;
        }

        private static bool ValidSource(byte state, float x, float y)
        {
            return state <= SourceGone && Math.Abs(x) <= 100000f && Math.Abs(y) <= 100000f;
        }
    }
}
