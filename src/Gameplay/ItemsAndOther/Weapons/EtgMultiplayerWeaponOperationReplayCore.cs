using System;

namespace EtgMultiplayer
{
    internal sealed class WeaponOperationReplayCore
    {
        private ushort localOperationId, localSecondaryOperationId;
        private uint gunVfxOverrideAddress;
        private Gun reloadScenePendingGun;
        private byte reloadScenePendingBits;
        private long remoteGunOperationResets, remoteReloadCancelSkips;
        private Action<int> remoteGunVfxReplay;
        private float weaponFailureLogAt;

        internal ushort PrimaryId { get { return localOperationId; } }
        internal ushort SecondaryId { get { return localSecondaryOperationId; } }
        internal uint OverrideAddress { get { return gunVfxOverrideAddress; } }
        internal byte PendingBits { get { return reloadScenePendingBits; } }
        internal long OperationResets { get { return remoteGunOperationResets; } }
        internal long CancelSkips { get { return remoteReloadCancelSkips; } }
        internal float FailureLogAt { get { return weaponFailureLogAt; } }

        internal void AdvancePrimary()
        {
            unchecked { localOperationId++; }
            if (localOperationId == 0) localOperationId = 1;
        }

        internal void AdvanceSecondary()
        {
            unchecked { localSecondaryOperationId++; }
            if (localSecondaryOperationId == 0) localSecondaryOperationId = 1;
        }

        // The existing ref algorithms can update the id before throwing. Write back
        // even then, without passing a reference to either stored id outside this owner.
        internal byte UpdatePhase(EtgMultiplayerWeaponsState state, bool secondary, byte phase, Gun gun)
        {
            ushort id = secondary ? localSecondaryOperationId : localOperationId;
            try
            {
                return secondary
                    ? EtgMultiplayerPlugin.UpdateOperation(phase, gun, ref id, ref state.lastSecondaryPhase, ref state.secondaryPhaseStartedAt)
                    : EtgMultiplayerPlugin.UpdateOperation(phase, gun, ref id, ref state.lastLocalPhase, ref state.localPhaseStartedAt);
            }
            finally
            {
                if (secondary) localSecondaryOperationId = id;
                else localOperationId = id;
            }
        }

        internal byte SampleShot(EtgMultiplayerWeaponsState state, bool secondary, Gun gun, byte phase, ushort before)
        {
            ushort id = secondary ? localSecondaryOperationId : localOperationId;
            try
            {
                return secondary ? state.secondaryShot.Sample(gun, phase, ref id, before)
                    : state.primaryShot.Sample(gun, phase, ref id, before);
            }
            finally
            {
                if (secondary) localSecondaryOperationId = id;
                else localOperationId = id;
            }
        }

        internal void BeginVfxSample() { gunVfxOverrideAddress = 0u; }
        internal void CaptureFireOverride(uint address) { gunVfxOverrideAddress = address; }

        internal bool PendingFor(Gun gun) { return object.ReferenceEquals(reloadScenePendingGun, gun); }
        internal bool ReplacesPending(Gun gun) { return reloadScenePendingGun != null && !PendingFor(gun); }

        internal bool CaptureReload(Gun gun, byte bit)
        {
            if ((reloadScenePendingBits & bit) != 0) return false;
            reloadScenePendingBits |= bit;
            reloadScenePendingGun = gun;
            return true;
        }

        internal void ClearPendingReload()
        {
            reloadScenePendingGun = null;
            reloadScenePendingBits = 0;
        }

        internal void ClearLocalVfx()
        {
            BeginVfxSample();
            ClearPendingReload();
        }

        internal void BindReplay(Action<int> replay) { remoteGunVfxReplay = replay; }

        internal void Replay(int slot)
        {
            if (remoteGunVfxReplay != null) { try { remoteGunVfxReplay(slot); } catch (Exception) { } }
        }

        internal void RecordOperationReset() { remoteGunOperationResets++; }
        internal void RecordReloadCancelSkip() { remoteReloadCancelSkips++; }
        internal void RecordFailureLog(float now) { weaponFailureLogAt = now + 2f; }
    }
}
