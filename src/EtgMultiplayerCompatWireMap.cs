using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Created once per installed content snapshot. No string lookup on gameplay paths.
    internal sealed partial class CompatPickupWireMap
    {
        // Vanilla Objects slots, not a blanket range: 136 of 824 are empty. Source and
        // executable table cross-check: gun-sync-discovery-20261017/resource-verification.json.
        private static readonly byte[] StockSlots = {
            0xFF,0xF7,0xFF,0xFF,0xFB,0xAF,0xFE,0xFF,0xFF,0xF7,0xFF,0xFF,0x5F,0xFF,0xDF,0xFF,
            0xFF,0xD7,0xFE,0xFF,0xFF,0xF7,0xFF,0xCD,0xF2,0xFF,0x77,0xE9,0xFB,0xA5,0xFF,0xFF,
            0xDD,0xE9,0xFF,0xF3,0xFF,0xBF,0xFF,0x5F,0xEF,0xFF,0xFF,0xFF,0xFF,0xFD,0xF7,0xFF,
            0x4B,0xFF,0xDF,0xFE,0xE7,0xAF,0xFF,0xBF,0x7F,0xF7,0xFF,0xFF,0xFF,0xFF,0xFA,0xDF,
            0xFF,0xFB,0xBF,0xFF,0xC7,0x40,0xFC,0xFF,0x1F,0x00,0xFE,0xBF,0xFF,0xFF,0xCF,0x77,
            0xBB,0xDF,0xFF,0xDF,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0xFB,0xFF,0x0F,
            0x00,0x00,0x00,0x00,0xC0,0xFF,0xFF
        };
        internal const int FirstExternal = 824;
        // In ground messages only: distinguishes stable external IDs from raw IDs
        // in pre-PR05 escrow datagrams stored by the client journal.
        internal const byte GroundExternalIdFlag = 0x80;
        // PR05 already stamped templates and merges, but its Metronome extra[0] was still local.
        internal const byte GroundExternalGunLinkFlag = 0x40;
        internal bool HasExternal { get; private set; }
        internal bool HasUnnamedExternal { get; private set; }
        internal bool HasWideLocalIds { get; private set; }
        internal ulong CatalogStamp { get; private set; }
        internal ulong LayoutStamp { get; private set; }
        private readonly Dictionary<int,int> toWire = new Dictionary<int,int>();
        private readonly Dictionary<int,int> fromWire = new Dictionary<int,int>();
        private readonly HashSet<int> localGuns = new HashSet<int>();

        internal static CompatPickupWireMap Build(List<PickupObject> items, CompatPickupCatalog catalog)
        {
            var map = new CompatPickupWireMap();
            ulong stamp = CompatCatalogHello.Initial;
            var external = new SortedDictionary<string,int>(StringComparer.Ordinal);
            for (int i = 0; i < items.Count; i++)
            {
                PickupObject item = items[i];
                if (item == null || item.PickupObjectId != i) continue;
                if (i > ushort.MaxValue || (i == ushort.MaxValue && item is Gun)) map.HasWideLocalIds = true;
                if (item is Gun) map.localGuns.Add(i);
                string key;
                if (i < FirstExternal && (StockSlots[i >> 3] & (1 << (i & 7))) != 0)
                {
                    map.toWire.Add(i, i);
                    map.fromWire.Add(i, i);
                    stamp = CompatCatalogHello.Mix(stamp, i);
                }
                else if (catalog.TryGetKey(i, out key)) external.Add(key, i);
                else map.HasUnnamedExternal = true;
            }
            // 0xffff stays available as a no-pickup sentinel. Never install a partial
            // table: which side truncates must not affect what a received ID means.
            if (external.Count > ushort.MaxValue - FirstExternal) return null;
            // The old fingerprint cannot see missing non-gun stock. Only an intact
            // stock layout (688 occupied slots) is representable by a legacy short offer.
            map.HasExternal = map.toWire.Count != 688 || external.Count != 0 || map.HasUnnamedExternal;
            map.CatalogStamp = CompatCatalogHello.Mix(stamp, external.Count);
            map.LayoutStamp = CompatCatalogHello.Initial;
            int wire = FirstExternal;
            foreach (KeyValuePair<string,int> entry in external)
            {
                map.CatalogStamp = CompatCatalogHello.AddKey(map.CatalogStamp, entry.Key);
                PickupObject item = items[entry.Value];
                map.CatalogStamp = CompatCatalogHello.Mix(map.CatalogStamp, item is Gun ? 1 : 0);
                map.LayoutStamp = CompatCatalogHello.Mix(map.LayoutStamp, entry.Value);
                // These classes select different live handlers. Meta coins pay the local
                // player natively; regular coins go through the team ledger.
                CurrencyPickup coin = item as CurrencyPickup;
                int kind = coin != null ? (coin.IsMetaCurrency ? 4 : 3) : item is PlayerItem ? 1 : item is PassiveItem ? 2 : 0;
                map.LayoutStamp = CompatCatalogHello.Mix(map.LayoutStamp, kind);
                map.toWire.Add(entry.Value, wire);
                map.fromWire.Add(wire++, entry.Value);
            }
            // Under C=383, the extended handshake must distinguish each partial batch
            // from PR04's raw-ID semantics, even on the same installation layout.
            // Bit 0 alone was the unmerged candidate without a directory trailer.
            const ulong groundPickupWireIds = (1UL << 0) | (1UL << 1);
            const ulong weaponWireIds = 1UL << 2; // PR05 still used local gun IDs on these channels.
            const ulong equipmentWireIds = 1UL << 3; // PR06 still published local inventory and active-item IDs.
            // Bit 4 was advertised by a published PR08 draft still sending raw world IDs.
            const ulong worldItemWireIds = (1UL << 4) | (1UL << 5); // NPC, chest/punchout rewards and coins.
            // PR09 first advertised bit 6 for stamped 0x0E bodies; bit 7 adds the ground Metronome gun link.
            const ulong recoveryPickupRefs = (1UL << 6) | (1UL << 7);
            map.LayoutStamp ^= groundPickupWireIds | weaponWireIds | equipmentWireIds | worldItemWireIds | recoveryPickupRefs;
            return map;
        }

        internal int ToWirePickupId(int localId, bool gunOnly = false)
        {
            int wire;
            return toWire.TryGetValue(localId, out wire) && (!gunOnly || localGuns.Contains(localId)) ? wire : -1;
        }

        internal int FromWirePickupId(int wireId, bool gunOnly = false)
        {
            int local;
            return fromWire.TryGetValue(wireId, out local) && (!gunOnly || localGuns.Contains(local)) ? local : -1;
        }
    }
}
