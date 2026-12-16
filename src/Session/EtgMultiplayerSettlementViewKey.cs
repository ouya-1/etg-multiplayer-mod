using System;
using System.Globalization;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly SettlementViewKeyCache settlementViewKeys = new SettlementViewKeyCache();

        private sealed class SettlementViewKeyCache
        {
            public struct Key
            {
                public bool finalized, descending;
                public uint revision, checksum;
                public int tab, sort, selectedSlot, widthBucket, participants;
                public byte integrity;
                public long backlog, roomEvents, bosses, cardUpdates;
                public string damageF1, name0, name1, name2, name3;

                public bool Equals(Key other)
                {
                    return finalized == other.finalized && revision == other.revision && checksum == other.checksum
                        && tab == other.tab && sort == other.sort && descending == other.descending
                        && selectedSlot == other.selectedSlot && widthBucket == other.widthBucket
                        && integrity == other.integrity && backlog == other.backlog && participants == other.participants
                        && roomEvents == other.roomEvents && bosses == other.bosses && cardUpdates == other.cardUpdates
                        && damageF1 == other.damageF1 && name0 == other.name0 && name1 == other.name1
                        && name2 == other.name2 && name3 == other.name3;
                }
            }

            private long damageBits;
            private string damageF1;

            public Key Capture(EtgMultiplayerPlugin game)
            {
                // 只在原始伤害变化时格式化；边界舍入仍由当前运行时的 F1 决定。
                long bits = BitConverter.DoubleToInt64Bits(game.worldUnknownDamage);
                if (damageF1 == null || damageBits != bits)
                {
                    damageBits = bits;
                    damageF1 = game.worldUnknownDamage.ToString("F1", CultureInfo.InvariantCulture);
                }
                return new Key {
                    finalized = game.settlementFinalized, revision = game.settlementRevision, checksum = game.settlementChecksum,
                    tab = game.settlementTab, sort = game.settlementSort, descending = game.settlementSortDescending,
                    selectedSlot = game.settlementSelectedSlot, widthBucket = game.SettlementWidthBucket(),
                    integrity = game.settlementIntegrity, backlog = game.settlementIncompleteBacklog,
                    participants = game.participantHistory.Count, damageF1 = damageF1, roomEvents = game.roomLedgerEvents,
                    bosses = game.settlementFinalized ? game.settlementBossesKilled : game.bossesKilled,
                    cardUpdates = game.statsCardRefreshUpdates,
                    name0 = game.DisplayName(0), name1 = game.DisplayName(1),
                    name2 = game.DisplayName(2), name3 = game.DisplayName(3)
                };
            }
        }
    }
}
