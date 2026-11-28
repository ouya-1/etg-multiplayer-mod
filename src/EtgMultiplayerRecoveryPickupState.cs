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
            // Only the native class owns this extra layout: [cached gun ID, sequential kills], or empty.
            PickupObject item;
            if (state.kind != 2 || state.extra.Count == 0
                || (item = PickupObjectDatabase.GetById(state.pickupId)) == null || item.GetType() != typeof(MetronomeItem)) return -1;
            RequireRecovery(state.extra.Count == 2 && state.extra[0] is int && state.extra[1] is int,
                "Invalid saved Metronome gun link.");
            int gunId = (int)state.extra[0];
            return writing ? refs.WriteId(gunId, 1) : refs.ReadId(gunId, 1);
        }
    }
}
