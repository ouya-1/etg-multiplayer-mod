using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] EncodeRecoveryPickupState(PickupState state, RecoveryPickupRefs refs)
        {
            if (refs == null || state == null) return EncodePickupState(state);
            int gun;
            Type layout;
            RequireRecovery(TryMetronomeGun(state, out gun, out layout), "Invalid saved Metronome gun link.");
            if (gun >= 0) gun = refs.WriteId(gun, 1);
            byte[] bytes = EncodePickupStateCore(state, null, refs.StoreId, gun);
            // PR09 already projected the exact native class, but wrote subclasses' extras verbatim.
            if (layout != typeof(MetronomeItem) && gun >= CompatPickupWireMap.FirstExternal)
                bytes[3] |= CompatPickupWireMap.GroundExternalGunLinkFlag;
            return bytes;
        }

        private static PickupState DecodeRecoveryPickupState(byte[] bytes, RecoveryPickupRefs refs)
        {
            PickupState state = DecodePickupStateCore(bytes, 0, bytes.Length, null, refs != null);
            if (refs == null || state == null) return state;
            state.pickupId = refs.ReadId(state.pickupId, state.kind);
            for (int i = 0; i < state.mergedGunIds.Count; i++)
                state.mergedGunIds[i] = refs.ReadId(state.mergedGunIds[i], 1);
            int gun;
            Type layout;
            RequireRecovery(TryMetronomeGun(state, out gun, out layout), "Invalid saved Metronome gun link.");
            bool marked = (bytes[3] & CompatPickupWireMap.GroundExternalGunLinkFlag) != 0;
            // An unmarked PR09 subclass integer may even collide with a valid external wire slot.
            RequireRecovery(marked == (layout != typeof(MetronomeItem) && gun >= CompatPickupWireMap.FirstExternal),
                "Unrecognized saved Metronome subclass gun link.");
            if (gun >= 0) state.extra[0] = refs.ReadId(gun, 1);
            return state;
        }
    }
}
