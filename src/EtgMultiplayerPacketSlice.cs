using System;

namespace EtgMultiplayer
{
    internal struct PacketSlice
    {
        private readonly byte[] data;
        private readonly int offset;
        internal readonly int Length;

        internal PacketSlice(byte[] data) : this(data, 0, data == null ? 0 : data.Length)
        {
        }

        internal PacketSlice(byte[] data, int offset, int length)
        {
            this.data = data;
            this.offset = offset;
            Length = length;
        }

        internal byte this[int index]
        {
            get { return data[AbsoluteIndex(index, 1)]; }
        }

        internal ushort ReadUInt16(int index) { return BitConverter.ToUInt16(data, AbsoluteIndex(index, 2)); }
        internal int ReadInt32(int index) { return BitConverter.ToInt32(data, AbsoluteIndex(index, 4)); }
        internal uint ReadUInt32(int index) { return BitConverter.ToUInt32(data, AbsoluteIndex(index, 4)); }
        internal ulong ReadUInt64(int index) { return BitConverter.ToUInt64(data, AbsoluteIndex(index, 8)); }
        internal float ReadSingle(int index) { return BitConverter.ToSingle(data, AbsoluteIndex(index, 4)); }

        private int AbsoluteIndex(int index, int width)
        {
            if (index < 0 || index > Length - width) throw new IndexOutOfRangeException();
            return offset + index;
        }
    }
}
