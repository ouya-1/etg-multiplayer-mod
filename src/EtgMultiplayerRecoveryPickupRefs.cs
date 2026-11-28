using System;
using System.IO;

namespace EtgMultiplayer
{
    internal sealed partial class CompatPickupWireMap
    {
        internal EtgMultiplayerPlugin.RecoveryPickupRefs RecoveryWriter;
    }

    public partial class EtgMultiplayerPlugin
    {
        // Top-level recovery bodies start with an identity which was never allowed to be empty.
        // Stock keeps the old body. An empty identity introduces the stable directory, not a player.
        internal sealed class RecoveryPickupRefs
        {
            private readonly CompatPickupWireMap map;
            private readonly bool stable;
            internal readonly Func<int,byte,int> StoreId;
            internal readonly Func<int,int> StoreCardId;
            internal byte[] localTrades, storedTrades;
            internal bool Stamped { get { return stable; } }

            private RecoveryPickupRefs(CompatPickupWireMap map, bool stable)
            {
                this.map = map;
                this.stable = stable;
                StoreId = WriteId;
                StoreCardId = WriteCardId;
            }

            internal static RecoveryPickupRefs WriteHeader(BinaryWriter writer)
            {
                CompatPickupWireMap map = Instance == null ? null : Instance.pickupWireMap;
                RequireRecovery(map != null && !map.HasUnnamedExternal && !map.HasWideLocalIds, "Pickup directory is not ready for recovery.");
                if (map.HasExternal)
                {
                    writer.Write(0UL); writer.Write(0UL);
                    writer.Write(map.CatalogStamp);
                }
                return map.RecoveryWriter ?? (map.RecoveryWriter = new RecoveryPickupRefs(map, map.HasExternal));
            }

            internal static RecoveryPickupRefs ReadHeader(BinaryReader reader)
            {
                long start = reader.BaseStream.Position;
                ulong low = reader.ReadUInt64(), high = reader.ReadUInt64();
                bool marked = low == 0 && high == 0;
                CompatPickupWireMap map = Instance == null ? null : Instance.pickupWireMap;
                RequireRecovery(map != null && !map.HasUnnamedExternal && !map.HasWideLocalIds, "Pickup directory is not ready for recovery.");
                if (marked)
                    RequireRecovery(reader.ReadUInt64() == map.CatalogStamp, "Saved pickup directory does not match this installation.");
                else reader.BaseStream.Position = start;
                return new RecoveryPickupRefs(map, marked);
            }

            internal int WriteId(int localId, byte kind = 0) { return MapId(localId, kind, true); }
            internal int ReadId(int storedId, byte kind = 0) { return MapId(storedId, kind, false); }

            private int MapId(int id, byte kind, bool writing)
            {
                int mapped = writing ? map.ToWirePickupId(id) : map.FromWirePickupId(id);
                // No historical external number (including one in a stock hole) identifies a key.
                RequireRecovery(mapped >= 0 && (stable || (id < CompatPickupWireMap.FirstExternal && mapped == id)),
                    "Unknown or unmarked external pickup in recovery.");
                PickupObject item = PickupObjectDatabase.GetById(writing ? id : mapped);
                RequireRecovery(item != null && (kind == 0 || EquipmentKind(item) == kind), "Wrong pickup kind in recovery.");
                return mapped;
            }

            internal int WriteCardId(int id) { return CardId(id, true); }
            internal int ReadCardId(int id) { return CardId(id, false); }

            private int CardId(int id, bool writing)
            {
                int mapped = CompatEquipmentRefs.MapId(map, id, writing);
                RequireRecovery(mapped >= 0 && (stable || (id < CompatPickupWireMap.FirstExternal && mapped == id)),
                    "Invalid or unmarked equipment in recovery card.");
                return mapped;
            }

            internal string WriteText(string local) { return EquipmentText(local, true); }
            internal string ReadText(string stored) { return EquipmentText(stored, false); }

            private string EquipmentText(string text, bool writing)
            {
                if (string.IsNullOrEmpty(text)) return "";
                string mapped = CompatEquipmentRefs.MapText(map, text, writing, !stable);
                RequireRecovery(mapped != null, "Invalid equipment list in recovery.");
                return mapped;
            }
        }
    }
}
