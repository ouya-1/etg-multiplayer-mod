using System;

namespace EtgMultiplayer
{
    // Both C384 offers carry the directory, even for stock games: #1915 also uses 384 but sends short offers.
    // Catalog equality is a compatibility check, not proof of a peer's identity or authority.
    internal static class CompatCatalogHello
    {
        internal const int TrailerBytes = 16;
        internal const ulong Initial = 14695981039346656037UL;

        internal static ulong Mix(ulong hash, int value)
        {
            unchecked
            {
                for (int i = 0; i < 4; i++) { hash = (hash ^ (byte)value) * 1099511628211UL; value >>= 8; }
                return hash;
            }
        }

        internal static ulong AddKey(ulong hash, string key)
        {
            hash = Mix(hash, key.Length);
            unchecked { for (int i = 0; i < key.Length; i++) hash = (hash ^ (byte)key[i]) * 1099511628211UL; }
            return hash;
        }

        internal static void Write(byte[] packet, int offset, ulong catalog, ulong layout)
        {
            for (int i = 0; i < 8; i++)
            {
                packet[offset+i] = (byte)(catalog >> (8*i));
                packet[offset+8+i] = (byte)(layout >> (8*i));
            }
        }

        internal static bool Matches(byte[] packet, int offset, ulong catalog, ulong layout)
        {
            if (packet.Length != offset + TrailerBytes) return false;
            return BitConverter.ToUInt64(packet, offset) == catalog && BitConverter.ToUInt64(packet, offset+8) == layout;
        }
    }
}
