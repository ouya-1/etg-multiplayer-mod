using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal static class StatsEquipmentPageTransfer
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct StatsEquipmentNative
        {
            [FieldOffset(0)] internal uint Word;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;
        }

        internal static void StatsEquipmentWrite32(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException();
            StatsEquipmentNative bytes = new StatsEquipmentNative { Word = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        internal const byte Flag = 128;
        internal const int Offset = 48;
        private const int PagesPerSend = 2;

        internal static string WireText(VitalsEquipmentWire.EncodedText[] cache, ref int nextEntry,
            CompatPickupWireMap map, string text)
        {
            for (int i = 0; i < cache.Length; i++)
                if (cache[i].Matches(map, text)) return cache[i].wire;
            int next = nextEntry;
            nextEntry = (next + 1) % cache.Length;
            return cache[next].Get(map, text);
        }

        internal static int PagesToSend(string wireText, int capacity, ref int page, out int pages)
        {
            pages = VitalsEquipmentWire.PageCount(wireText, capacity);
            page %= pages;
            return Math.Min(PagesPerSend, pages);
        }

        internal static byte[] NextPage(byte opcode, Guid identity, int slot, Guid settlement, uint revision,
            string wireText, int capacity, int pages, ref int page)
        {
            byte[] packet = new byte[Offset + capacity];
            StatsEquipmentWrite32(packet, 0, WireProtocol.Magic);
            packet[4] = opcode;
            packet[5] = Flag;
            packet[6] = 1;
            packet[7] = WireProtocol.Revision;
            Array.Copy(identity.ToByteArray(), 0, packet, 12, 16);
            Array.Copy(settlement.ToByteArray(), 0, packet, 28, 16);
            StatsEquipmentWrite32(packet, 44, unchecked((uint)slot));
            VitalsEquipmentWire.Write(packet, Offset, wireText, revision, page, capacity);
            page = (page + 1) % pages;
            return packet;
        }

        internal sealed class Transfer<TRow> where TRow : class
        {
            internal Guid identity;
            internal Guid settlement;
            internal uint revision;
            internal string text;
            internal TRow appliedLiveRow;
            internal TRow appliedHistoryRow;
            internal readonly VitalsEquipmentWire.Assembly assembly = new VitalsEquipmentWire.Assembly();

            internal bool HasText(uint expectedRevision)
            {
                return text != null && revision == expectedRevision;
            }
        }

        internal static Transfer<TRow> ForSettlement<TRow>(Dictionary<int, Transfer<TRow>> settlements,
            int slot, Guid settlement) where TRow : class
        {
            Transfer<TRow> transfer;
            return settlements.TryGetValue(slot, out transfer) && transfer.settlement == settlement ? transfer : null;
        }

        // Both kinds assemble in place; only a completed live page stream needs its rows refreshed now.
        internal static bool Receive<TRow>(byte[] packet, int capacity, int maxPeers, CompatPickupWireMap map,
            Dictionary<Guid, Transfer<TRow>> live, Dictionary<int, Transfer<TRow>> settlements,
            out Guid liveIdentity) where TRow : class
        {
            liveIdentity = Guid.Empty;
            if (packet[6] != 1) return false;
            int slot = BitConverter.ToInt32(packet, 44);
            if (slot < 0 || slot > maxPeers) return false;
            VitalsEquipmentWire.Page page = VitalsEquipmentWire.Read(packet, Offset, capacity);
            if (page == null) return false;
            Guid identity = EnvelopeCodec.ReadGuid(packet, 12);
            Guid settlement = EnvelopeCodec.ReadGuid(packet, 28);
            Transfer<TRow> transfer;
            if (settlement == Guid.Empty)
            {
                if (!live.TryGetValue(identity, out transfer))
                    live[identity] = transfer = new Transfer<TRow> { identity = identity };
            }
            else
            {
                if (!settlements.TryGetValue(slot, out transfer) || transfer.settlement != settlement)
                {
                    if (transfer != null && unchecked((int)(page.revision - transfer.revision)) < 0) return false;
                    settlements[slot] = transfer = new Transfer<TRow> {
                        identity = identity, settlement = settlement
                    };
                }
                if (transfer.identity != identity) return false;
            }
            if (unchecked((int)(page.revision - transfer.revision)) < 0) return false;
            if (page.revision != transfer.revision)
            {
                transfer.revision = page.revision;
                transfer.text = null;
                transfer.appliedLiveRow = null;
                transfer.appliedHistoryRow = null;
            }
            string complete = transfer.assembly.Add(page, map);
            if (complete == null) return false;
            transfer.revision = page.revision;
            transfer.text = complete;
            if (settlement != Guid.Empty) return false;
            liveIdentity = identity;
            return true;
        }
    }
}
