using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NetworkRoomApplyLedgerCore
    {
        private float nextTeleporterReconcileLogAt;
        private uint latestClientRoomSequence, clientRoomClearCycle;
        private uint roomStateSequence;
        private bool applyingNetworkRoom;
        private int remoteRoomEntryDepth;

        internal uint LatestClientSequence { get { return latestClientRoomSequence; } }
        internal uint ClientClearCycle { get { return clientRoomClearCycle; } }

        internal void ObserveClientSequence(uint sequence)
        {
            if (latestClientRoomSequence == 0 || unchecked((int)(sequence - latestClientRoomSequence)) > 0)
                latestClientRoomSequence = sequence;
        }

        internal uint AdvanceClientClearCycle() { return ++clientRoomClearCycle; }

        internal void ResetClientRoomEvidence()
        {
            latestClientRoomSequence = clientRoomClearCycle = 0;
        }

        // Hook publications build before deduplication; a rejected signature must not consume a sequence.
        internal uint PeekNextHostSequence() { return roomStateSequence + 1; }
        internal uint AdvanceHostSequence() { return ++roomStateSequence; }

        internal uint AdvancePressureDoorSequence()
        {
            uint sequence = AdvanceHostSequence();
            return sequence == 0 ? AdvanceHostSequence() : sequence;
        }

        internal void ResetHostSequence() { roomStateSequence = 0; }

        internal bool IsApplying { get { return applyingNetworkRoom; } }

        internal bool BeginApply()
        {
            bool previous = applyingNetworkRoom;
            applyingNetworkRoom = true;
            return previous;
        }

        internal void RestoreApply(bool previous) { applyingNetworkRoom = previous; }
        internal bool InRemoteEntry { get { return remoteRoomEntryDepth > 0; } }
        internal void EnterRemoteEntry() { remoteRoomEntryDepth++; }
        internal void LeaveRemoteEntry() { remoteRoomEntryDepth--; }

        internal bool TryLogTeleporterReconcile()
        {
            if (Time.unscaledTime < nextTeleporterReconcileLogAt) return false;
            nextTeleporterReconcileLogAt = Time.unscaledTime + 5f;
            return true;
        }

        internal void ResetTeleporterLog() { nextTeleporterReconcileLogAt = 0f; }
    }
}
