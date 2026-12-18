using System;
using System.Collections.Generic;
using System.IO;
using RecoveryPickupRefs = EtgMultiplayer.EtgMultiplayerPlugin.RecoveryPickupRefs;

namespace EtgMultiplayer
{
    internal static class RecoveryPickupStateCodec
    {
        internal static int WriteGunId(int gun, RecoveryPickupRefs refs)
        {
            return gun >= 0 ? refs.WriteId(gun, 1) : gun;
        }

        // PR09 already projected the exact native class, but wrote subclasses' extras verbatim.
        private static bool NeedsExternalGunMark(Type layout, int gun)
        {
            return layout != typeof(MetronomeItem) && gun >= CompatPickupWireMap.FirstExternal;
        }

        internal static void MarkExternalGun(byte[] bytes, Type layout, int gun)
        {
            if (NeedsExternalGunMark(layout, gun))
                bytes[3] |= CompatPickupWireMap.GroundExternalGunLinkFlag;
        }

        internal static void ReadPickupIds(RecoveryPickupRefs refs, ref int pickupId, byte kind, List<int> mergedGunIds)
        {
            pickupId = refs.ReadId(pickupId, kind);
            for (int i = 0; i < mergedGunIds.Count; i++)
                mergedGunIds[i] = refs.ReadId(mergedGunIds[i], 1);
        }

        internal static void ReadGunLink(RecoveryPickupRefs refs, List<object> extra, byte flags, Type layout, int gun)
        {
            bool marked = (flags & CompatPickupWireMap.GroundExternalGunLinkFlag) != 0;
            // An unmarked PR09 subclass integer may even collide with a valid external wire slot.
            if (marked != NeedsExternalGunMark(layout, gun))
                throw new InvalidDataException("Unrecognized saved Metronome subclass gun link.");
            if (gun >= 0) extra[0] = refs.ReadId(gun, 1);
        }
    }
}
