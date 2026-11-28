namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] EncodeRecoveryPickupState(PickupState state, RecoveryPickupRefs refs)
        {
            if (refs == null || state == null) return EncodePickupState(state);
            PickupState stored = state.CopyForAcquisition();
            stored.pickupId = refs.WriteId(state.pickupId, state.kind);
            for (int i = 0; i < stored.mergedGunIds.Count; i++)
                stored.mergedGunIds[i] = refs.WriteId(stored.mergedGunIds[i], 1);
            MapRecoveryMetronomeGun(stored, state.pickupId, refs, true);
            return EncodePickupState(stored);
        }

        private static PickupState DecodeRecoveryPickupState(byte[] bytes, RecoveryPickupRefs refs)
        {
            PickupState state = DecodePickupState(bytes, 0, bytes.Length);
            if (refs == null || state == null) return state;
            state.pickupId = refs.ReadId(state.pickupId, state.kind);
            for (int i = 0; i < state.mergedGunIds.Count; i++)
                state.mergedGunIds[i] = refs.ReadId(state.mergedGunIds[i], 1);
            MapRecoveryMetronomeGun(state, state.pickupId, refs, false);
            return state;
        }

        private static void MapRecoveryMetronomeGun(PickupState state, int localId, RecoveryPickupRefs refs, bool writing)
        {
            // Only the native class owns this extra layout: [cached gun ID, sequential kills], or empty.
            if (state.kind != 2 || state.extra.Count == 0
                || PickupObjectDatabase.GetById(localId).GetType() != typeof(MetronomeItem)) return;
            RequireRecovery(state.extra.Count == 2 && state.extra[0] is int && state.extra[1] is int,
                "Invalid saved Metronome gun link.");
            int gunId = (int)state.extra[0];
            state.extra[0] = writing ? refs.WriteId(gunId, 1) : refs.ReadId(gunId, 1);
        }
    }
}
