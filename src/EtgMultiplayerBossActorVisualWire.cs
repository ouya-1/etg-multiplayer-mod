using System;

namespace EtgMultiplayer
{
    // #79/#332: current-state authority for authored boss presentation that cannot be
    // inferred from the body clip. The first kind is BroController's persistent enrage VFX;
    // this is deliberately not a health, movement or behavior command.
    // [0..3] magic | [4] 0xD0 | [5] kind | [6] flags | [7] revision
    // [8..9] enemy id | [10..13] per-entity sequence | [14..15] reserved zero.
    public static class BossActorVisualWire
    {
        public const byte Message = 0xD0;
        public const byte BroEnrage = 1;
        public const byte Active = 1;
        public const int Size = 16;

        public static byte[] Build(byte kind, bool active, ushort id, uint sequence, byte revision)
        {
            byte[] data = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
            data[4] = Message;
            data[5] = kind;
            data[6] = active ? Active : (byte)0;
            data[7] = revision;
            Array.Copy(BitConverter.GetBytes(id), 0, data, 8, 2);
            Array.Copy(BitConverter.GetBytes(sequence), 0, data, 10, 4);
            return data;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return data != null && data.Length == Size
                && BitConverter.ToUInt32(data, 0) == WireProtocol.Magic
                && data[4] == Message && data[5] == BroEnrage && (data[6] & ~Active) == 0
                // Id 0 is a valid enemy id (`EntityIdAllocator`: ids start at 0 and 0 is never a
                // sentinel), so only the sequence must be nonzero here.
                && data[7] == revision && BitConverter.ToUInt32(data, 10) != 0
                && data[14] == 0 && data[15] == 0;
        }

        public static bool IsActive(byte[] data) { return (data[6] & Active) != 0; }
        public static ushort ReadId(byte[] data) { return BitConverter.ToUInt16(data, 8); }
        public static uint ReadSequence(byte[] data) { return BitConverter.ToUInt32(data, 10); }
    }
}
