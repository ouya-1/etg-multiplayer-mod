using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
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
            byte[] EncodeInventory(T journal, RecoveryPickupRefs refs);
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

        internal static byte[] Encode<T>(T journal, int maxBytes, IPort<T> port) where T : class, IWire
        {
            port.Validate(journal);
            byte[] address = Encoding.ASCII.GetBytes(journal.address);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                RecoveryPickupRefs refs = RecoveryPickupRefs.WriteHeader(writer);
                byte[] inventory = port.EncodeInventory(journal, refs);
                writer.Write(journal.identity.ToByteArray()); writer.Write(journal.host.ToByteArray());
                writer.Write(journal.slot); writer.Write((byte)journal.nativeSaveSlot); writer.Write(journal.ended);
                writer.Write(journal.epoch); writer.Write(journal.floor);
                writer.Write(journal.position.x); writer.Write(journal.position.y);
                writer.Write(journal.hitSequence); writer.Write(journal.nextDrop);
                writer.Write(journal.incomeBranch.ToByteArray());
                writer.Write(journal.incomeCommit); writer.Write(journal.incomeCumulative);
                writer.Write((byte)address.Length); writer.Write(address);
                writer.Write(inventory.Length); writer.Write(inventory);
                port.WriteBody(writer, journal, refs);
                writer.Write(0x314F4941u);
                writer.Write(journal.activeItemUseOrdinal);
                writer.Write(0x31524344u); // DCR1, scoped by this journal's epoch, floor and seat
                writer.Write(journal.damageWire.ToByteArray());
                writer.Write(journal.damageGeneration);
                writer.Write(journal.damageApplied);
                writer.Write(journal.damageSequence);
                RequireRecovery(stream.Length <= maxBytes, "Client recovery journal is too large.");
                return stream.ToArray();
            }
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
