namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] EncodeRecoveryPickupState(PickupState state, RecoveryPickupRefs refs)
        {
            if (refs == null || state == null) return EncodePickupState(state);
            return EncodePickupStateCore(state, null, refs.StoreId, RecoveryMetronomeGun(state, refs, true));
        }

        private static PickupState DecodeRecoveryPickupState(byte[] bytes, RecoveryPickupRefs refs)
        {
            PickupState state = DecodePickupState(bytes, 0, bytes.Length);
            if (refs == null || state == null) return state;
            state.pickupId = refs.ReadId(state.pickupId, state.kind);
            for (int i = 0; i < state.mergedGunIds.Count; i++)
                state.mergedGunIds[i] = refs.ReadId(state.mergedGunIds[i], 1);
            int gun = RecoveryMetronomeGun(state, refs, false);
            if (gun >= 0) state.extra[0] = gun;
            return state;
        }

        private static int RecoveryMetronomeGun(PickupState state, RecoveryPickupRefs refs, bool writing)
        {
            int gunId;
            RequireRecovery(TryMetronomeGun(state, out gunId), "Invalid saved Metronome gun link.");
            if (gunId < 0) return -1;
            return writing ? refs.WriteId(gunId, 1) : refs.ReadId(gunId, 1);
        }
    }
}
