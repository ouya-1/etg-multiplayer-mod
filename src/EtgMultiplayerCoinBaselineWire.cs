using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace EtgMultiplayer
{
    // The logical income/coin snapshot is assembled before any wallet or replica mutation.
    internal static class CoinBaselineWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct CoinBaselineWireNative
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal int I;
            [FieldOffset(0)] internal ulong L;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;
            [FieldOffset(4)] private byte b4;
            [FieldOffset(5)] private byte b5;
            [FieldOffset(6)] private byte b6;
            [FieldOffset(7)] private byte b7;

            internal void Copy4(byte[] target, int at)
            {
                target[at + 0] = b0;
                target[at + 1] = b1;
                target[at + 2] = b2;
                target[at + 3] = b3;
            }

            internal void Copy8(byte[] target, int at)
            {
                Copy4(target, at);
                target[at + 4] = b4;
                target[at + 5] = b5;
                target[at + 6] = b6;
                target[at + 7] = b7;
            }
        }

        internal const int Header = 64, Chunk = 1024;
        internal const int MaxBytes = 54 + 4096 * 9 + 1024 * 36;
        internal const byte Message = 0x4B;

        internal sealed class Snapshot
        {
            internal readonly byte[] bytes, digest;
            internal readonly ulong sequence;
            internal readonly int floor;
            internal readonly uint frontier;
            internal int Count { get { return (bytes.Length + Chunk - 1) / Chunk; } }

            internal Snapshot(byte[] payload, ulong id, int generation, uint revision)
            {
                if (!ValidPayload(payload) || id == 0 || generation < 1 || generation > ushort.MaxValue)
                    throw new ArgumentException("Invalid coin snapshot");
                bytes = (byte[])payload.Clone(); sequence = id; floor = generation; frontier = revision;
                using (SHA256 sha = SHA256.Create()) digest = sha.ComputeHash(bytes);
            }

            internal byte[] Packet(int index)
            {
                if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException("index");
                int offset = index * Chunk, count = Math.Min(Chunk, bytes.Length - offset);
                byte[] packet = new byte[Header + count];
                new CoinBaselineWireNative { U = WireProtocol.Magic }.Copy4(packet, 0);
                packet[4] = Message; packet[5] = WireProtocol.Revision;
                new CoinBaselineWireNative { L = sequence }.Copy8(packet, 8);
                new CoinBaselineWireNative { I = bytes.Length }.Copy4(packet, 16);
                new CoinBaselineWireNative { I = offset }.Copy4(packet, 20);
                new CoinBaselineWireNative { I = floor }.Copy4(packet, 24);
                new CoinBaselineWireNative { U = frontier }.Copy4(packet, 28);
                Buffer.BlockCopy(digest, 0, packet, 32, 32);
                Buffer.BlockCopy(bytes, offset, packet, Header, count);
                return packet;
            }
        }

        internal static bool ValidPayload(byte[] data)
        {
            if (data == null || data.Length < 54 || data.Length > MaxBytes
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != Message || data[5] != WireProtocol.Revision) return false;
            int terminals = BitConverter.ToUInt16(data, 42);
            int at = 44 + terminals * 9;
            if (terminals > 4096 || at + 2 > data.Length) return false;
            int coins = BitConverter.ToUInt16(data, at);
            return coins <= 1024 && at + 2 + coins * 36 + 8 == data.Length
                && BitConverter.ToUInt64(data, data.Length - 8) != 0;
        }

        internal static bool Validate(byte[] packet)
        {
            return ValidateSlice(new PacketSlice(packet));
        }

        internal static bool ValidateSlice(PacketSlice packet)
        {
            if (packet.Length < Header || packet.Length > WireProtocol.MaxInnerPayload
                || packet.ReadUInt32(0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] != WireProtocol.Revision
                || packet[6] != 0 || packet[7] != 0 || packet.ReadUInt64(8) == 0) return false;
            int size = packet.ReadInt32(16), offset = packet.ReadInt32(20);
            int floor = packet.ReadInt32(24);
            return size >= 54 && size <= MaxBytes && offset >= 0 && offset < size && offset % Chunk == 0
                && floor >= 1 && floor <= ushort.MaxValue
                && packet.Length == Header + Math.Min(Chunk, size - offset);
        }

        internal enum Result { Ignored, Pending, Complete, Rejected }

        internal sealed class Receiver
        {
            private Guid wire;
            private uint epoch;
            private int floor;
            private ulong newest;
            private byte[] bytes, digest;
            private bool[] chunks;
            private int received;
            private bool finished;
            internal uint Frontier { get; private set; }

            internal Result Accept(byte[] packet, Guid currentWire, uint currentEpoch, int currentFloor,
                out byte[] payload)
            {
                payload = null;
                if (!Validate(packet) || currentWire == Guid.Empty || currentEpoch == 0) return Result.Rejected;
                bool scopeChanged = wire != currentWire || epoch != currentEpoch || floor != currentFloor;
                int packetFloor = BitConverter.ToInt32(packet, 24);
                // Once this floor has started a snapshot, an older floor has nothing left to install or repair.
                if (packetFloor != currentFloor)
                    return !scopeChanged && packetFloor < currentFloor ? Result.Ignored : Result.Rejected;
                if (scopeChanged)
                {
                    wire = currentWire; epoch = currentEpoch; floor = currentFloor;
                    newest = 0; bytes = null; chunks = null; finished = false;
                }
                ulong sequence = BitConverter.ToUInt64(packet, 8);
                if (sequence < newest || (sequence == newest && finished)) return Result.Ignored;
                int size = BitConverter.ToInt32(packet, 16), offset = BitConverter.ToInt32(packet, 20);
                uint frontier = BitConverter.ToUInt32(packet, 28);
                if (sequence > newest)
                {
                    newest = sequence; Frontier = frontier; received = 0; finished = false;
                    bytes = new byte[size]; chunks = new bool[(size + Chunk - 1) / Chunk];
                    digest = new byte[32]; Buffer.BlockCopy(packet, 32, digest, 0, 32);
                }
                bool conflict = size != bytes.Length || frontier != Frontier;
                for (int i = 0; i < 32; i++) conflict |= digest[i] != packet[32 + i];
                int index = offset / Chunk, count = packet.Length - Header;
                if (!conflict && chunks[index])
                    for (int i = 0; i < count; i++) conflict |= bytes[offset + i] != packet[Header + i];
                if (conflict) { finished = true; bytes = null; chunks = null; return Result.Rejected; }
                if (!chunks[index])
                {
                    Buffer.BlockCopy(packet, Header, bytes, offset, count);
                    chunks[index] = true; received++;
                }
                if (received != chunks.Length) return Result.Pending;
                finished = true;
                bool valid = ValidPayload(bytes);
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] actual = sha.ComputeHash(bytes);
                    for (int i = 0; i < 32; i++) valid &= actual[i] == digest[i];
                }
                if (valid) payload = bytes;
                bytes = null; chunks = null;
                return valid ? Result.Complete : Result.Rejected;
            }
        }
    }
}
