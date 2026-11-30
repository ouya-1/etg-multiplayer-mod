using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte StatsEquipmentFlag = 128;
        private const int StatsEquipmentOffset = 48;
        private const int StatsEquipmentCapacity = 12 + StatsRecordSize - StatsEquipmentOffset;
        private const int StatsEquipmentPagesPerSend = 2;
        private readonly Dictionary<Guid, int> statsEquipmentPages = new Dictionary<Guid, int>();
        private readonly Dictionary<int, int> settlementEquipmentPages = new Dictionary<int, int>();
        // Current seats, the transmitted retired rows, and the frozen seats can coexist.
        // Cache by list content, not row object: each received record and history clone is short-lived.
        private readonly VitalsEquipmentWire.EncodedText[] statsSendEquipment =
            new VitalsEquipmentWire.EncodedText[2 * (MaxPeers + 1) + StatsMaxHistoryRecords];
        private int nextStatsSendEquipment;

        private string StatsWireEquipment(string text)
        {
            for (int i = 0; i < statsSendEquipment.Length; i++)
                if (statsSendEquipment[i].Matches(pickupWireMap, text)) return statsSendEquipment[i].wire;
            int next = nextStatsSendEquipment;
            nextStatsSendEquipment = (next + 1) % statsSendEquipment.Length;
            return statsSendEquipment[next].Get(pickupWireMap, text);
        }

        private Guid equipmentSettlement;
        private readonly Dictionary<Guid, StatsEquipmentTransfer> statsEquipment =
            new Dictionary<Guid, StatsEquipmentTransfer>();
        private readonly Dictionary<int, StatsEquipmentTransfer> settlementEquipment =
            new Dictionary<int, StatsEquipmentTransfer>();

        private sealed class StatsEquipmentTransfer
        {
            public Guid identity;
            public Guid settlement;
            public uint revision;
            public string text;
            public PlayerRunStats appliedLiveRow;
            public PlayerRunStats appliedHistoryRow;
            public readonly VitalsEquipmentWire.Assembly assembly = new VitalsEquipmentWire.Assembly();
        }

        private void SendStatsEquipment(PlayerRunStats stats, Guid settlement, uint revision, Action<byte[]> send)
        {
            int page;
            if (settlement == Guid.Empty) statsEquipmentPages.TryGetValue(stats.participantId, out page);
            else
            {
                if (equipmentSettlement != settlement)
                {
                    equipmentSettlement = settlement;
                    settlementEquipmentPages.Clear();
                }
                settlementEquipmentPages.TryGetValue(stats.slot, out page);
            }
            string wireText = StatsWireEquipment(stats.cardItemsText);
            if (wireText == null) return; // Unavailable is not an authoritative empty inventory.
            int pages = VitalsEquipmentWire.PageCount(wireText, StatsEquipmentCapacity);
            page %= pages;
            for (int sent = 0; sent < Math.Min(StatsEquipmentPagesPerSend, pages); sent++)
            {
                byte[] packet = new byte[12 + StatsRecordSize];
                Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
                packet[4] = MsgRunStats;
                packet[5] = StatsEquipmentFlag;
                packet[6] = 1;
                packet[7] = ProtocolRevision;
                Array.Copy(stats.participantId.ToByteArray(), 0, packet, 12, 16);
                Array.Copy(settlement.ToByteArray(), 0, packet, 28, 16);
                Array.Copy(BitConverter.GetBytes(stats.slot), 0, packet, 44, 4);
                VitalsEquipmentWire.Write(packet, StatsEquipmentOffset, wireText, revision, page,
                    StatsEquipmentCapacity);
                send(packet);
                page = (page + 1) % pages;
            }
            if (settlement == Guid.Empty) statsEquipmentPages[stats.participantId] = page;
            else settlementEquipmentPages[stats.slot] = page;
        }

        private void WriteRunStatsNetworkRecord(byte[] packet, int offset, int slot, PlayerRunStats stats)
        {
            WriteRunStatsRecord(packet, offset, slot, stats, true);
            Array.Copy(BitConverter.GetBytes(stats.equipmentRevision), 0, packet,
                offset + StatsCardOffset + StatsCardItemsSize, 4);
        }

        private static PlayerRunStats ReadRunStatsNetworkRecord(byte[] packet, int offset)
        {
            PlayerRunStats stats = ReadRunStatsRecord(packet, offset, true);
            if (stats != null)
                stats.equipmentRevision = BitConverter.ToUInt32(packet, offset + StatsCardOffset + StatsCardItemsSize);
            return stats;
        }

        private void PreservePendingStatsEquipment(PlayerRunStats stats)
        {
            uint revision = stats.equipmentRevision;
            StatsEquipmentTransfer transfer;
            PlayerRunStats previous;
            if (statsEquipment.TryGetValue(stats.participantId, out transfer) && transfer.text != null
                && transfer.revision == revision) ApplyCardItemsText(stats, transfer.text);
            else if (runStats.TryGetValue(stats.slot, out previous) && previous.participantId == stats.participantId)
                ApplyCardItemsText(stats, previous.cardItemsText);
            else if (participantHistory.TryGetValue(stats.participantId, out previous))
                ApplyCardItemsText(stats, previous.cardItemsText);
            else ApplyCardItemsText(stats, "");
            stats.equipmentRevision = revision;
        }

        private void HandleStatsEquipment(byte[] packet)
        {
            if (packet[6] != 1) return;
            int slot = BitConverter.ToInt32(packet, 44);
            if (slot < 0 || slot > MaxPeers) return;
            VitalsEquipmentWire.Page page = VitalsEquipmentWire.Read(packet, StatsEquipmentOffset, StatsEquipmentCapacity);
            if (page == null) return;
            Guid identity = ReadParticipantId(packet, 12);
            Guid settlement = ReadParticipantId(packet, 28);
            StatsEquipmentTransfer transfer;
            if (settlement == Guid.Empty)
            {
                if (!statsEquipment.TryGetValue(identity, out transfer))
                    statsEquipment[identity] = transfer = new StatsEquipmentTransfer { identity = identity };
            }
            else
            {
                if (!settlementEquipment.TryGetValue(slot, out transfer) || transfer.settlement != settlement)
                {
                    if (transfer != null && unchecked((int)(page.revision - transfer.revision)) < 0) return;
                    settlementEquipment[slot] = transfer = new StatsEquipmentTransfer {
                        identity = identity, settlement = settlement
                    };
                }
                if (transfer.identity != identity) return;
            }
            if (unchecked((int)(page.revision - transfer.revision)) < 0) return;
            if (page.revision != transfer.revision)
            {
                transfer.revision = page.revision;
                transfer.text = null;
                transfer.appliedLiveRow = null;
                transfer.appliedHistoryRow = null;
            }
            string complete = transfer.assembly.Add(page, pickupWireMap);
            if (complete == null) return;
            transfer.revision = page.revision;
            transfer.text = complete;
            if (settlement == Guid.Empty) ApplyReceivedStatsEquipment(identity);
        }

        private void ApplyReceivedStatsEquipment(Guid identity)
        {
            StatsEquipmentTransfer transfer;
            if (!statsEquipment.TryGetValue(identity, out transfer) || transfer.text == null) return;
            bool nonEmpty = transfer.text.Length > 0;
            foreach (PlayerRunStats stats in runStats.Values)
                if (stats.participantId == identity && stats.equipmentRevision == transfer.revision)
                {
                    if (nonEmpty && object.ReferenceEquals(transfer.appliedLiveRow, stats)
                        && string.Equals(stats.cardItemsText, transfer.text, StringComparison.Ordinal))
                        continue;
                    ApplyCardItemsText(stats, transfer.text);
                    stats.equipmentRevision = transfer.revision;
                    transfer.appliedLiveRow = nonEmpty ? stats : null;
                }
            PlayerRunStats history;
            if (participantHistory.TryGetValue(identity, out history) && history.equipmentRevision == transfer.revision)
            {
                if (!nonEmpty || !object.ReferenceEquals(transfer.appliedHistoryRow, history)
                    || !string.Equals(history.cardItemsText, transfer.text, StringComparison.Ordinal))
                {
                    ApplyCardItemsText(history, transfer.text);
                    history.equipmentRevision = transfer.revision;
                    transfer.appliedHistoryRow = nonEmpty ? history : null;
                }
            }
        }

        private bool ApplySettlementEquipment(Guid settlement, uint revision, int slot, PlayerRunStats stats)
        {
            StatsEquipmentTransfer transfer;
            if (!settlementEquipment.TryGetValue(slot, out transfer) || transfer.settlement != settlement
                || transfer.identity != stats.participantId || transfer.revision != revision || transfer.text == null) return false;
            ApplyCardItemsText(stats, transfer.text);
            return true;
        }

        private void SendSettlementWithEquipment(Action<byte[]> send)
        {
            foreach (PlayerRunStats stats in settlementStats.Values)
                SendStatsEquipment(stats, settlementId, settlementRevision, send);
            send(finalSettlementPacket);
        }
    }
}
