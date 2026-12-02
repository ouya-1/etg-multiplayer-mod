using System;

namespace EtgMultiplayer
{
    public static class BossDeathViewWire
    {
        public const byte MsgBossDeathView = 0xAF;
        public const int Size = 48;
        public const byte Active = 1, Locked = 2;

        // magic/type/flags/reserved/revision/sequence/id/reserved/roomXY,
        // cameraXY/targetZoom/currentZoom/fade/byteRGBA. Floor-scoped, display only.
        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength != Size || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic
                || data[packetOffset + 4] != MsgBossDeathView || (data[packetOffset + 5] != 0 && data[packetOffset + 5] != Active && data[packetOffset + 5] != (Active | Locked))
                || data[packetOffset + 6] != 0 || data[packetOffset + 7] != revision || BitConverter.ToUInt32(data, packetOffset + 8) == 0
                || data[packetOffset + 14] != 0 || data[packetOffset + 15] != 0) return false;
            for (int at = 16; at <= 20; at += 4)
                if (BitConverter.ToInt32(data, packetOffset + at) < -10000 || BitConverter.ToInt32(data, packetOffset + at) > 10000) return false;
            for (int at = 24; at <= 40; at += 4)
            {
                float value = BitConverter.ToSingle(data, packetOffset + at);
                float min = at < 32 ? -10000f : at < 40 ? 0.1f : 0f;
                float max = at < 32 ? 10000f : at < 40 ? 10f : 1f;
                if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max) return false;
            }
            return true;
        }
    }

    // Created only by the reliable gameplay terminal, never by a view packet.
    public sealed class BossDeathViewStream
    {
        public readonly int Id, RoomX, RoomY;
        private readonly BossPresentationLifetime lifetime;
        private uint sequence;
        public byte[] Frame { get; private set; }

        public BossDeathViewStream(int id, int roomX, int roomY, float now, float gameTime)
        {
            Id = id; RoomX = roomX; RoomY = roomY;
            lifetime = new BossPresentationLifetime(true, now, gameTime);
        }

        public bool Accept(byte[] data, byte revision, float now, float gameTime)
        {
            if (!BossDeathViewWire.Valid(data, revision) || BitConverter.ToUInt16(data, 12) != Id
                || BitConverter.ToInt32(data, 16) != RoomX || BitConverter.ToInt32(data, 20) != RoomY
                || !BossChildrenWire.IsNewer(BitConverter.ToUInt32(data, 8), sequence)
                || !lifetime.AcceptFrame(now, gameTime, (data[5] & BossDeathViewWire.Active) != 0)) return false;
            sequence = BitConverter.ToUInt32(data, 8);
            Frame = data;
            return true;
        }

        public bool Finished(float now, float gameTime) { return lifetime.Finished(now, gameTime); }
    }
}
