using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // One request per plugin. A repeated leave updates the identity without
    // bypassing a recovery-write backoff already in progress.
    internal sealed class PendingRemoteLeave
    {
        internal bool Pending { get; private set; }
        internal string RemovalMessage { get; private set; }
        internal float RetryAt { get; private set; }
        private Guid wire;
        private uint epoch;
        private PeerHandle source;
        private EtgMultiplayerPlugin.Peer peer;

        internal void Capture(Guid wireId, uint sessionEpoch, PeerHandle handle,
            Dictionary<PeerHandle, EtgMultiplayerPlugin.Peer> peers, string removalMessage = null)
        {
            if (RemovalMessage != null && removalMessage == null && IsCurrent(true, wireId, sessionEpoch, handle, peers)) return;
            Pending = true;
            RemovalMessage = removalMessage;
            wire = wireId;
            epoch = sessionEpoch;
            source = handle;
            peers.TryGetValue(handle, out peer);
        }

        internal bool IsCurrent(bool isClient, Guid wireId, uint sessionEpoch, PeerHandle handle,
            Dictionary<PeerHandle, EtgMultiplayerPlugin.Peer> peers)
        {
            EtgMultiplayerPlugin.Peer current;
            // A removal rejection can arrive before a reconnect has recreated the host peer.
            bool awaitingRebind = RemovalMessage != null && peer == null;
            if (!isClient || wireId != wire || sessionEpoch != epoch || !handle.Equals(source)
                || (!awaitingRebind && (!peers.TryGetValue(source, out current) || !ReferenceEquals(current, peer))))
            {
                Clear();
                return false;
            }
            return true;
        }

        internal void DeferUntil(float deadline) { RetryAt = deadline; }

        internal void Clear()
        {
            Pending = false;
            RemovalMessage = null;
            RetryAt = 0f;
        }

        internal static bool ShouldClearRunMidGameSave(bool started, bool settlementPending,
            bool settlementFinalized, int floor, int hostFloor)
        {
            return started || settlementPending || settlementFinalized || floor > 0 || hostFloor > 0;
        }
    }
}
