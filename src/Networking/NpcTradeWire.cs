using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace EtgMultiplayer
{
    internal enum NpcTradeCommand : byte { Reserve = 1, Payment = 2, Result = 3, Claim = 4, Ack = 5, Query = 6, Rejected = 7, CapacityRefused = 8, Deferred = 9 }

    internal static class NpcTradeWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint U32;
            [FieldOffset(0)] internal int I32;
            [FieldOffset(0)] internal ushort U16;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write2(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
            }

            internal void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        public const byte Request = 0xB3, Reply = 0xB4, Version = 1;
        public const int Header = 64, Chunk = 1100;

        public static bool Complete(byte[] packet)
        {
            return packet != null && CompleteRange(packet, 0, packet.Length);
        }

        internal static bool CompleteRange(byte[] packet, int offset, int size)
        {
            if (size < Header + 1 || size > Header + Chunk || BitConverter.ToUInt32(packet, offset) != 0x4D475445u
                || (packet[offset + 4] != Request && packet[offset + 4] != Reply) || packet[offset + 5] != Version
                || packet[offset + 6] < (byte)NpcTradeCommand.Reserve || packet[offset + 6] > (byte)NpcTradeCommand.Deferred
                || (packet[offset + 4] == Request && packet[offset + 6] >= (byte)NpcTradeCommand.Rejected)
                || packet[offset + 7] != 0) return false;
            if ((BitConverter.ToUInt64(packet, offset + 8) | BitConverter.ToUInt64(packet, offset + 16)) == 0) return false;
            int length = BitConverter.ToInt32(packet, offset + 24), index = BitConverter.ToUInt16(packet, offset + 28);
            int count = BitConverter.ToUInt16(packet, offset + 30);
            return length >= 20 && length <= NpcTradeCodec.MaxBytes && count == (length + Chunk - 1) / Chunk
                && index < count && size == Header + Math.Min(Chunk, length - index * Chunk);
        }

        public static byte[] Payload(NpcTrade trade, Guid payment, Func<byte[], bool, byte[]> projectEquipment = null)
        {
            byte[] encoded = NpcTradeCodec.Encode(new List<NpcTrade> { trade }, projectEquipment);
            byte[] result = new byte[16 + encoded.Length];
            Array.Copy(payment.ToByteArray(), 0, result, 0, 16); Array.Copy(encoded, 0, result, 16, encoded.Length);
            NpcTradeCodec.Require(result.Length <= NpcTradeCodec.MaxBytes, "wire capacity");
            return result;
        }

        public static NpcTrade ReadPayload(byte[] payload, out Guid payment, Func<byte[], bool, byte[]> projectEquipment = null)
        {
            NpcTradeCodec.Require(payload != null && payload.Length >= 20 && payload.Length <= NpcTradeCodec.MaxBytes,
                "wire payload length");
            byte[] id = new byte[16]; Array.Copy(payload, id, 16); payment = new Guid(id);
            byte[] body = new byte[payload.Length - 16]; Array.Copy(payload, 16, body, 0, body.Length);
            List<NpcTrade> trades = NpcTradeCodec.Decode(body, projectEquipment);
            NpcTradeCodec.Require(trades.Count == 1, "wire operation count"); return trades[0];
        }

        public static List<byte[]> Encode(byte type, NpcTradeCommand command, byte[] payload)
        {
            NpcTradeCodec.Require((type == Request || type == Reply) && command >= NpcTradeCommand.Reserve
                && command <= NpcTradeCommand.Deferred && (type != Request || command < NpcTradeCommand.Rejected)
                && payload != null && payload.Length >= 20
                && payload.Length <= NpcTradeCodec.MaxBytes, "wire command");
            Guid id = Guid.NewGuid(); byte[] hash;
            using (SHA256 sha = SHA256.Create()) hash = sha.ComputeHash(payload);
            int count = (payload.Length + Chunk - 1) / Chunk;
            List<byte[]> packets = new List<byte[]>();
            for (int index = 0; index < count; index++)
            {
                int length = Math.Min(Chunk, payload.Length - index * Chunk);
                byte[] packet = new byte[Header + length];
                new NativeBytes { U32 = 0x4D475445u }.Write4(packet, 0);
                packet[4] = type; packet[5] = Version; packet[6] = (byte)command;
                Array.Copy(id.ToByteArray(), 0, packet, 8, 16);
                new NativeBytes { I32 = payload.Length }.Write4(packet, 24);
                new NativeBytes { U16 = (ushort)index }.Write2(packet, 28);
                new NativeBytes { U16 = (ushort)count }.Write2(packet, 30);
                Array.Copy(hash, 0, packet, 32, 32);
                Array.Copy(payload, index * Chunk, packet, Header, length); packets.Add(packet);
            }
            return packets;
        }
    }

    // Reassembly is keyed by the authenticated participant AND origin binding. Chunks are
    // never allowed to allocate unbounded queues, mix two commands, or change a transfer.
    internal sealed class NpcTradeInbox
    {
        private sealed class Assembly
        {
            public Guid sender, transfer;
            public uint binding;
            public byte type, command;
            public byte[] bytes, hash;
            public bool[] received;
            public int count;
            public float updated;
        }
        private readonly List<Assembly> entries = new List<Assembly>();
        private const int MaxAssemblies = 8, MaxBufferedBytes = 2 * NpcTradeCodec.MaxBytes;

        public byte[] Accept(Guid sender, uint binding, byte[] packet, float now, out NpcTradeCommand command)
        {
            command = 0;
            if (sender == Guid.Empty || binding == 0 || !NpcTradeWire.Complete(packet)
                || float.IsNaN(now) || float.IsInfinity(now)) return null;
            entries.RemoveAll(delegate(Assembly value) { return now - value.updated > 10f || now < value.updated; });
            byte[] id = new byte[16]; Array.Copy(packet, 8, id, 0, 16); Guid transfer = new Guid(id);
            int length = BitConverter.ToInt32(packet, 24), index = BitConverter.ToUInt16(packet, 28);
            int count = BitConverter.ToUInt16(packet, 30);
            byte[] hash = new byte[32]; Array.Copy(packet, 32, hash, 0, 32);
            Assembly current = null; int used = 0;
            foreach (Assembly value in entries)
            {
                used += value.bytes.Length;
                if (value.sender == sender && value.binding == binding && value.transfer == transfer) current = value;
            }
            if (current == null)
            {
                if (entries.Count >= MaxAssemblies || used + length > MaxBufferedBytes) return null;
                current = new Assembly { sender = sender, binding = binding, transfer = transfer, type = packet[4],
                    command = packet[6], bytes = new byte[length], hash = hash, received = new bool[count], updated = now };
                entries.Add(current);
            }
            if (current.bytes.Length != length || current.received.Length != count || current.type != packet[4]
                || current.command != packet[6] || !NpcTradeCodec.Same(current.hash, hash)) return null;
            int offset = index * NpcTradeWire.Chunk, size = packet.Length - NpcTradeWire.Header;
            if (current.received[index])
            {
                for (int i = 0; i < size; i++) if (current.bytes[offset + i] != packet[NpcTradeWire.Header + i]) return null;
            }
            else
            {
                Array.Copy(packet, NpcTradeWire.Header, current.bytes, offset, size);
                current.received[index] = true; current.count++;
            }
            current.updated = now;
            if (current.count != count) return null;
            entries.Remove(current);
            byte[] actual;
            using (SHA256 sha = SHA256.Create()) actual = sha.ComputeHash(current.bytes);
            if (!NpcTradeCodec.Same(actual, current.hash)) return null;
            command = (NpcTradeCommand)current.command; return current.bytes;
        }

        public void Clear() { entries.Clear(); }
    }
}
