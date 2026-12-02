using System;

namespace EtgMultiplayer
{
    internal static class ProjectileDestroyAudioWire
    {
        internal const byte Message = 0x67;
        internal const int Size = 24;
        internal const string EventName = "Play_BOSS_lichC_zap_01";

        internal static byte[] Build(uint projectileId, float positionX, float positionY, float positionZ, byte revision)
        {
            byte[] packet = new byte[Size];
            Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[6] = 1;
            packet[7] = revision;
            Buffer.BlockCopy(BitConverter.GetBytes(projectileId), 0, packet, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(positionX), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(positionY), 0, packet, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(positionZ), 0, packet, 20, 4);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength != Size
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] != 0 || packet[start + 6] != 1
                || packet[start + 7] != revision || BitConverter.ToUInt32(packet, start + 8) == 0) return false;
            for (int offset = 12; offset < Size; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }
    }

    // Zero-allocation short-window + spatial cell burst limiter for 0x67 destroy audio
    // (same pattern as CompatProjectileImpactVfxBurstLimiter). Uses monotonic seconds
    // so it has zero Unity Time dependency and works identically in offline CLR tests.
    internal sealed class ProjectileDestroyAudioBurstLimiter
    {
        internal const float CellSize = 2f;
        internal const double SpatialCoalesceSeconds = 0.04;
        internal const double WindowSeconds = 0.05;
        internal const int RingCapacity = 16;

        private struct Slot
        {
            internal int CellX;
            internal int CellY;
            internal double At;
            internal bool Active;
        }

        private readonly int maxPerWindow;
        private readonly Slot[] ring = new Slot[RingCapacity];
        private int cursor;
        private double windowStart = double.NegativeInfinity;
        private int windowCount;

        internal ProjectileDestroyAudioBurstLimiter(int maxPerWindow)
        {
            this.maxPerWindow = maxPerWindow > 0 ? maxPerWindow : 1;
        }

        internal static double MonotonicSeconds()
        {
            return System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        }

        internal bool Allow(double nowSeconds, float posX, float posY)
        {
            if (double.IsNaN(nowSeconds) || double.IsInfinity(nowSeconds)) return false;
            if (windowStart == double.NegativeInfinity || nowSeconds < windowStart || nowSeconds - windowStart >= WindowSeconds)
            {
                windowStart = nowSeconds;
                windowCount = 0;
            }
            if (windowCount >= maxPerWindow) return false;

            int cx = (int)Math.Floor((double)(posX / CellSize));
            int cy = (int)Math.Floor((double)(posY / CellSize));
            for (int i = 0; i < RingCapacity; i++)
            {
                if (!ring[i].Active) continue;
                if (ring[i].CellX == cx && ring[i].CellY == cy
                    && nowSeconds >= ring[i].At && (nowSeconds - ring[i].At) < SpatialCoalesceSeconds)
                {
                    return false;
                }
            }

            ring[cursor].CellX = cx;
            ring[cursor].CellY = cy;
            ring[cursor].At = nowSeconds;
            ring[cursor].Active = true;
            cursor = (cursor + 1) % RingCapacity;
            windowCount++;
            return true;
        }

        internal void Clear()
        {
            Array.Clear(ring, 0, ring.Length);
            cursor = 0;
            windowStart = double.NegativeInfinity;
            windowCount = 0;
        }
    }
}
