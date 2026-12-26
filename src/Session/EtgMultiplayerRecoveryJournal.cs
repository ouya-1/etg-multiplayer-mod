using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class ClientJournalCodecPolicy
    {
        // The native DTO retains its original fields; this view only exposes its wire scalars.
        internal interface IWire
        {
            Guid identity { get; set; }
            Guid host { get; set; }
            byte slot { get; set; }
            SaveManager.SaveSlot nativeSaveSlot { get; set; }
            bool ended { get; set; }
            uint epoch { get; set; }
            uint hitSequence { get; set; }
            uint activeItemUseOrdinal { get; set; }
            Guid damageWire { get; set; }
            byte damageGeneration { get; set; }
            float damageApplied { get; set; }
            uint damageSequence { get; set; }
            int floor { get; set; }
            int nextDrop { get; set; }
            string address { get; set; }
            Vector2 position { get; set; }
            Guid incomeBranch { get; set; }
            ulong incomeCommit { get; set; }
            long incomeCumulative { get; set; }
        }

        internal interface IPort<T> where T : class, IWire
        {
            void Validate(T journal);
            T Create();
            void WriteInventory(BinaryWriter writer, T journal, RecoveryPickupRefs refs);
            void DecodeInventory(T journal, byte[] data, RecoveryPickupRefs refs);
            void WriteBody(BinaryWriter writer, T journal, RecoveryPickupRefs refs);
            void ReadBody(BinaryReader reader, T journal, RecoveryPickupRefs refs);
        }

        internal static uint Reserve(uint durable, uint ordinal)
        {
            if (durable > ordinal && durable - ordinal > 32u) return durable;
            return (uint)Math.Min(uint.MaxValue, (ulong)ordinal + 128u);
        }

        private static void RequireRecovery(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static void ValidateWorld(IWire journal, int maxPeers)
        {
            RequireRecovery(journal != null && journal.identity != Guid.Empty && journal.host != Guid.Empty
                && journal.identity != journal.host && journal.slot > 0 && journal.slot <= maxPeers
                && journal.nativeSaveSlot >= SaveManager.SaveSlot.A && journal.nativeSaveSlot <= SaveManager.SaveSlot.D
                && journal.epoch != 0 && journal.floor > 0 && journal.floor <= ushort.MaxValue
                && journal.nextDrop > 0 && journal.nextDrop < int.MaxValue
                && IsFinite(journal.position.x) && IsFinite(journal.position.y)
                && journal.position.sqrMagnitude < 1e10f, "Invalid client recovery identity or world.");
        }

        internal static void ValidateWatermarks(IWire journal)
        {
            RequireRecovery(journal.incomeBranch != Guid.Empty && journal.incomeCumulative >= 0L,
                "Invalid recovery income watermark.");
            RequireRecovery(IsFinite(journal.damageApplied) && journal.damageApplied >= 0f
                && (journal.damageGeneration != 0 ? journal.damageWire != Guid.Empty
                    : journal.damageApplied == 0f && journal.damageSequence == 0u),
                "Invalid recovery damage credit watermark.");
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct JournalGuid
        {
            [FieldOffset(0)] public Guid value;
            [FieldOffset(0)] private ulong first;
            [FieldOffset(8)] private ulong last;

            public void Write(BinaryWriter writer)
            {
                writer.Write(first);
                writer.Write(last);
            }
        }

        private sealed class EncodingBuffer
        {
            internal readonly MemoryStream stream = new MemoryStream();
            internal readonly BinaryWriter writer;
            internal readonly byte[] address = new byte[64];

            internal EncodingBuffer() { writer = new BinaryWriter(stream, Encoding.UTF8); }
        }

        [ThreadStatic] private static EncodingBuffer spare;

        internal static byte[] Encode<T, TPort>(T journal, int maxBytes, TPort port, byte[] previous = null)
            where T : class, IWire where TPort : IPort<T>
        {
            port.Validate(journal);
            EncodingBuffer buffer = spare ?? new EncodingBuffer();
            spare = null;
            try
            {
                MemoryStream stream = buffer.stream;
                BinaryWriter writer = buffer.writer;
                stream.SetLength(0);
                int addressLength = Encoding.ASCII.GetBytes(journal.address, 0, journal.address.Length, buffer.address, 0);
                RecoveryPickupRefs refs = RecoveryPickupRefs.WriteHeader(writer);
                new JournalGuid { value = journal.identity }.Write(writer);
                new JournalGuid { value = journal.host }.Write(writer);
                writer.Write(journal.slot); writer.Write((byte)journal.nativeSaveSlot); writer.Write(journal.ended);
                writer.Write(journal.epoch); writer.Write(journal.floor);
                writer.Write(journal.position.x); writer.Write(journal.position.y);
                writer.Write(journal.hitSequence); writer.Write(journal.nextDrop);
                new JournalGuid { value = journal.incomeBranch }.Write(writer);
                writer.Write(journal.incomeCommit); writer.Write(journal.incomeCumulative);
                writer.Write((byte)addressLength); writer.Write(buffer.address, 0, addressLength);
                long sizeOffset = stream.Position;
                writer.Write(0);
                port.WriteInventory(writer, journal, refs);
                long bodyOffset = stream.Position;
                stream.Position = sizeOffset;
                writer.Write((int)(bodyOffset - sizeOffset - 4));
                stream.Position = bodyOffset;
                port.WriteBody(writer, journal, refs);
                writer.Write(0x314F4941u);
                writer.Write(journal.activeItemUseOrdinal);
                writer.Write(0x31524344u); // DCR1, scoped by this journal's epoch, floor and seat
                new JournalGuid { value = journal.damageWire }.Write(writer);
                writer.Write(journal.damageGeneration);
                writer.Write(journal.damageApplied);
                writer.Write(journal.damageSequence);
                RequireRecovery(stream.Length <= maxBytes, "Client recovery journal is too large.");
                if (previous == null || previous.Length != stream.Length) return stream.ToArray();
                byte[] bytes = stream.GetBuffer();
                for (int index = 0; index < previous.Length; index++)
                    if (previous[index] != bytes[index]) return stream.ToArray();
                return previous;
            }
            finally { spare = buffer; }
        }

        internal static T Decode<T>(byte[] payload, int maxBytes, IPort<T> port) where T : class, IWire
        {
            if (payload == null || payload.Length > maxBytes) return null;
            try
            {
                using (MemoryStream stream = new MemoryStream(payload, false))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    RecoveryPickupRefs refs = RecoveryPickupRefs.ReadHeader(reader);
                    T journal = port.Create();
                    journal.identity = new Guid(reader.ReadBytes(16)); journal.host = new Guid(reader.ReadBytes(16));
                    journal.slot = reader.ReadByte();
                    journal.nativeSaveSlot = (SaveManager.SaveSlot)reader.ReadByte();
                    byte ended = reader.ReadByte();
                    RequireRecovery(ended <= 1, "Invalid ended flag.");
                    journal.ended = ended == 1;
                    journal.epoch = reader.ReadUInt32(); journal.floor = reader.ReadInt32();
                    journal.position = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    journal.hitSequence = reader.ReadUInt32(); journal.nextDrop = reader.ReadInt32();
                    journal.incomeBranch = new Guid(reader.ReadBytes(16));
                    journal.incomeCommit = reader.ReadUInt64(); journal.incomeCumulative = reader.ReadInt64();
                    RequireRecovery(journal.incomeBranch != Guid.Empty && journal.incomeCumulative >= 0L,
                        "Invalid recovery income watermark.");
                    int size = reader.ReadByte();
                    RequireRecovery(size > 0 && size <= 64, "Invalid recovery address length.");
                    journal.address = Encoding.ASCII.GetString(reader.ReadBytes(size));
                    size = reader.ReadInt32();
                    RequireRecovery(size > 0 && size <= maxBytes && size <= stream.Length - stream.Position,
                        "Invalid recovery inventory length.");
                    port.DecodeInventory(journal, reader.ReadBytes(size), refs);
                    port.ReadBody(reader, journal, refs);
                    if (stream.Position < stream.Length)
                    {
                        RequireRecovery(reader.ReadUInt32() == 0x314F4941u, "Invalid active item journal suffix.");
                        journal.activeItemUseOrdinal = reader.ReadUInt32();
                    }
                    if (stream.Position < stream.Length)
                    {
                        RequireRecovery(reader.ReadUInt32() == 0x31524344u, "Invalid damage credit journal suffix.");
                        journal.damageWire = new Guid(reader.ReadBytes(16));
                        journal.damageGeneration = reader.ReadByte();
                        journal.damageApplied = reader.ReadSingle();
                        journal.damageSequence = reader.ReadUInt32();
                    }
                    RequireRecovery(stream.Position == stream.Length, "Unexpected recovery journal suffix.");
                    port.Validate(journal);
                    return journal;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }
}
