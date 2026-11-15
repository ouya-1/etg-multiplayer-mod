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
            if (packet == null || packet.Length < 18 || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[6] != 0 || packet[7] != revision
                || (packet[5] != Report && packet[5] != Snapshot)
                || packet.Length != (packet[5] == Report ? 18 : 40)
                || (packet[5] == Snapshot && (packet[17] != 0 || packet[29] != 0))) return false;
            return Valid(Read(packet));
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
            if (progress.Revision == 0 || progress.Stage > 5 || progress.Flags > 31
                || progress.Requested > 3 || progress.Taken > 3) return false;
            foreach (NpcOxSource source in new[] { progress.Arm, progress.Balloons })
                if (source.State > SourceGone || float.IsNaN(source.X) || float.IsInfinity(source.X)
                    || float.IsNaN(source.Y) || float.IsInfinity(source.Y)
                    || Math.Abs(source.X) > 100000f || Math.Abs(source.Y) > 100000f) return false;
            return true;
        }
    }
}
